using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(InfectedTargetSystem))]
    [UpdateAfter(typeof(Systems.Knockdown.KnockdownStateSystem))]
    public partial struct ZombieAttackSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            bool hasWorld = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics);
            var sight = hasWorld
                ? new LineOfSight(physics.CollisionWorld, SystemAPI.GetComponentLookup<SightTransparent>(true))
                : default;

            foreach (var (attack, target, transform, knockdown, entity)
                     in SystemAPI.Query<
                             RefRW<ZombieAttack>,
                             RefRO<InfectedTarget>,
                             RefRO<LocalTransform>,
                             RefRO<KnockdownTarget>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>()
                         .WithEntityAccess())
            {
                bool owned = CharacterControl.Owned(controls, entity);
                if (!owned && knockdown.ValueRO.State != BodyState.Standing)
                    continue;

                ref ZombieAttack attackData = ref attack.ValueRW;

                attackData.CooldownRemaining = math.max(
                    0f,
                    attackData.CooldownRemaining - deltaTime
                );

                // Не начинаем новую атаку, пока текущая не завершена.
                if (owned || attackData.State != ZombieAttackState.None)
                    continue;

                // Сначала завершаем hit-событие предыдущей атаки.
                if (attackData.HitPending != 0)
                    continue;

                if (attackData.CooldownRemaining > 0f || target.ValueRO.PursuitSuspended != 0)
                    continue;

                Entity targetEntity = target.ValueRO.Target;
                var entrance = target.ValueRO.KnownEntrance;
                if (entrance != Entity.Null)
                {
                    if (hasWorld && SystemAPI.GetComponent<Door>(entrance).State == DoorState.Closed &&
                        EntranceAccess.CanStrike(physics.CollisionWorld, SystemAPI.GetComponent<BuildingEntrance>(entrance),
                            transform.ValueRO.Position, math.forward(transform.ValueRO.Rotation), attackData.AttackRange))
                        StartSwing(ref attackData, entrance);
                    continue;
                }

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
                
                StartSwing(ref attackData, targetEntity);
            }
        }

        private static void StartSwing(ref ZombieAttack attackData, Entity recipient)
        {
            attackData.HitApplied = 0;
            attackData.HitTarget = recipient;
            attackData.HitDistanceSq = 0f;
            attackData.State = ZombieAttackState.Starting;
            attackData.AttackType = 100;
        }
    }
}
