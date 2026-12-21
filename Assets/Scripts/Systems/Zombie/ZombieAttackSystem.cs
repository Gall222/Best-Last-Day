using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieTargetSystem))]
    [UpdateAfter(typeof(Systems.Knockdown.KnockdownStateSystem))]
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

            var sight = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics)
                ? new LineOfSight(physics.CollisionWorld, SystemAPI.GetComponentLookup<SightTransparent>(true))
                : default;

            foreach (var (attack, target, transform, knockdown, entity)
                     in SystemAPI.Query<
                             RefRW<ZombieAttack>,
                             RefRO<ZombieTarget>,
                             RefRO<LocalTransform>,
                             RefRO<KnockdownTarget>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>()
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

                // Сначала завершаем hit-событие предыдущей атаки.
                if (attackData.HitPending != 0)
                    continue;

                if (attackData.CooldownRemaining > 0f || target.ValueRO.PursuitSuspended != 0)
                    continue;

                Entity targetEntity = target.ValueRO.Target;

                if (targetEntity == Entity.Null || SystemAPI.HasComponent<InsideBuilding>(targetEntity) ||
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
                if (dot < 0.95f || !sight.Visible(transform.ValueRO.Position, transformLookup[targetEntity].Position))
                    continue;
                
                // Запускаем анимацию обычной атаки верхней частью тела.
                attackData.HitApplied = 0;
                attackData.HitTarget = Entity.Null;
                attackData.HitDistanceSq = 0f;
                attackData.State = ZombieAttackState.Starting;
                attackData.AttackType = 100;
            }
        }
    }
}
