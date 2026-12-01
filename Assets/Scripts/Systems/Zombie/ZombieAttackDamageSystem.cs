
using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackSystem))]
    public partial struct ZombieAttackDamageSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var healthLookup =
                SystemAPI.GetComponentLookup<CitizenHealth>();

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            foreach (var (attack, target, transform)
                     in SystemAPI.Query<
                             RefRW<ZombieAttack>,
                             RefRO<ZombieTarget>,
                             RefRO<LocalTransform>>()
                         .WithAll<ZombieTag>())
            {
                ref ZombieAttack attackData = ref attack.ValueRW;

                if (attackData.HitPending == 0 ||
                    attackData.HitApplied != 0)
                    continue;

                attackData.HitPending = 0;
                attackData.HitApplied = 1;

                Entity targetEntity = target.ValueRO.Target;

                if (targetEntity == Entity.Null ||
                    !healthLookup.HasComponent(targetEntity) ||
                    !stateLookup.HasComponent(targetEntity) ||
                    !transformLookup.HasComponent(targetEntity))
                    continue;

                if (stateLookup[targetEntity].Value == CitizenState.Dead)
                    continue;

                float distanceSq = math.distancesq(
                    transform.ValueRO.Position.xz,
                    transformLookup[targetEntity].Position.xz
                );

                if (distanceSq > attackData.AttackRange * attackData.AttackRange)
                    continue;

                CitizenHealth health = healthLookup[targetEntity];

                health.Current = math.max(
                    0f,
                    health.Current - attackData.Damage
                );

                healthLookup[targetEntity] = health;
            }
        }
    }
}
