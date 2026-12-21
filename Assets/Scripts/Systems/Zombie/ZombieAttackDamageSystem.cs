
using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackSystem))]
    [UpdateAfter(typeof(ZombieMovementSystem))]
    [UpdateAfter(typeof(Systems.Navigation.CitizenNavigationSystem))]
    public partial struct ZombieAttackDamageSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var probe = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics)
                ? new Movement.MovementObstacleProbe(physics.CollisionWorld)
                : Movement.MovementObstacleProbe.Disabled;

            var healthLookup =
                SystemAPI.GetComponentLookup<CitizenHealth>();

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            foreach (var attack in SystemAPI.Query<RefRW<ZombieAttack>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>())
            {
                ref ZombieAttack attackData = ref attack.ValueRW;

                if (attackData.HitPending == 0 ||
                    attackData.HitApplied != 0)
                    continue;

                Entity targetEntity = attackData.HitTarget;
                float hitDistanceSq = attackData.HitDistanceSq;

                attackData.HitPending = 0;
                attackData.HitApplied = 1;
                attackData.HitTarget = Entity.Null;
                attackData.HitDistanceSq = 0f;

                if (targetEntity == Entity.Null || SystemAPI.HasComponent<InsideBuilding>(targetEntity) ||
                    !healthLookup.HasComponent(targetEntity) ||
                    !stateLookup.HasComponent(targetEntity))
                    continue;

                if (stateLookup[targetEntity].Value == CitizenState.Dead)
                    continue;

                if (hitDistanceSq >
                    attackData.AttackRange * attackData.AttackRange)
                    continue;

                // Use the animation event positions, before either character could move again.
                if (probe.TryProbe(attackData.HitOrigin, math.normalizesafe(attackData.HitOffset),
                        math.sqrt(hitDistanceSq), out _, out _))
                    continue;

                CitizenHealth health = healthLookup[targetEntity];

                health.Current = math.max(
                    0f,
                    health.Current - attackData.Damage
                );

                healthLookup[targetEntity] = health;
                // Detection has already run. Deliver this successful hit on its next update.
                if (attackData.Damage > 0f && health.Current > 0f)
                    attackData.KnockdownVictim = targetEntity;
            }
        }
    }
}
