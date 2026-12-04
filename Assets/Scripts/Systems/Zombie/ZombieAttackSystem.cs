using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct ZombieAttackSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            foreach (var (attack, target, transform, knockdown, entity)
                     in SystemAPI.Query<
                             RefRW<ZombieAttack>,
                             RefRO<ZombieTarget>,
                             RefRO<LocalTransform>,
                             RefRO<KnockdownTarget>>()
                         .WithAll<ZombieTag>()
                         .WithEntityAccess())
            {
                if (knockdown.ValueRO.State != BodyState.Standing)
                    continue;

                ref ZombieAttack attackData = ref attack.ValueRW;

                attackData.CooldownRemaining = math.max(
                    0f,
                    attackData.CooldownRemaining - deltaTime
                );

                // Не начинаем новую атаку, пока текущая не завершена.
                if (attackData.State != ZombieAttackState.None)
                    continue;

                if (attackData.CooldownRemaining > 0f)
                    continue;

                Entity targetEntity = target.ValueRO.Target;

                if (targetEntity == Entity.Null ||
                    !stateLookup.HasComponent(targetEntity) ||
                    !transformLookup.HasComponent(targetEntity))
                    continue;

                if (stateLookup[targetEntity].Value == CitizenState.Dead)
                    continue;

                float distanceSq = math.distancesq(
                    transform.ValueRO.Position.xz,
                    transformLookup[targetEntity].Position.xz
                );

                if (distanceSq > attackData.AttackRange *
                    attackData.AttackRange)
                    continue;

                float3 directionToTarget =
                    transformLookup[targetEntity].Position -
                    transform.ValueRO.Position;

                directionToTarget.y = 0f;

                if (math.lengthsq(directionToTarget) < 0.0001f)
                    continue;

                directionToTarget = math.normalize(directionToTarget);

                float3 forward = math.forward(transform.ValueRO.Rotation);

                float dot = math.dot(forward, directionToTarget);

                // Ждём, пока зомби повернётся достаточно близко к цели.
                if (dot < 0.95f)
                    continue;
                UnityEngine.Debug.Log(
                    $"NEW ATTACK: Entity={entity.Index}, " +
                    $"Cooldown={attackData.CooldownRemaining:F3}, " +
                    $"State={attackData.State}"
                );
                // Запускаем анимацию обычной атаки верхней частью тела.
                attackData.State = ZombieAttackState.Starting;
                attackData.AttackType = 100;
            }
        }
    }
}