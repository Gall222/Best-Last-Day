
using Components;
using Systems.Navigation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(Systems.Knockdown.KnockdownStateSystem))]
    public partial struct ZombieTargetSystem : ISystem
    {
        private const float SearchRadius = 15f;
        private const double SearchInterval = 0.5;

        private double _nextSearchTime;

        private EntityQuery _citizenQuery;

        public void OnCreate(ref SystemState state)
        {
            _citizenQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.ReadOnly<CitizenHealth>(),
                ComponentType.ReadOnly<CitizenStateComponent>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<KnockdownTarget>()
            );

            state.RequireForUpdate<ZombieTarget>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            double currentTime = SystemAPI.Time.ElapsedTime;

            if (currentTime < _nextSearchTime)
                return;

            _nextSearchTime = currentTime + SearchInterval;

            var entities = _citizenQuery.ToEntityArray(
                state.WorldUpdateAllocator
            );

            var transforms = _citizenQuery.ToComponentDataArray<LocalTransform>(
                state.WorldUpdateAllocator
            );

            var knockdownTargets =
                _citizenQuery.ToComponentDataArray<KnockdownTarget>(
                    state.WorldUpdateAllocator
                );

            var grid = new NativeParallelMultiHashMap<int2, NeighborGridEntry>(
                math.max(1, entities.Length),
                state.WorldUpdateAllocator
            );

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            CitizenSpatialGrid.Build(
                entities,
                transforms,
                knockdownTargets,
                stateLookup,
                ref grid
            );

            var healthLookup =
                SystemAPI.GetComponentLookup<CitizenHealth>(true);

            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            float exclusionDuration = SystemAPI.TryGetSingleton<ZombieVirusConfig>(out var config) &&
                config.Movement.ExclusionDuration > 0f
                ? config.Movement.ExclusionDuration : ZombieMovementConfig.DefaultExclusion;

            foreach (var (target, transform, attack, body, local, progress, excluded) in
                     SystemAPI.Query<RefRW<ZombieTarget>, RefRO<LocalTransform>, RefRO<ZombieAttack>,
                         RefRO<KnockdownTarget>, RefRO<LocalObstacleAvoidance>, RefRO<MovementProgress>,
                         DynamicBuffer<ZombieTargetExclusion>>()
                         .WithAll<ZombieTag>())
            {
                // The visual hit event still reads the current target during an attack.
                if (attack.ValueRO.State != ZombieAttackState.None || attack.ValueRO.HitPending != 0)
                    continue;

                ref var pursuit = ref target.ValueRW;
                for (int i = excluded.Length - 1; i >= 0; i--)
                    if (excluded[i].Until <= currentTime)
                        excluded.RemoveAtSwapBack(i);

                var victim = pursuit.Target;
                if (body.ValueRO.State == BodyState.Standing &&
                    healthLookup.TryGetComponent(victim, out var health) && health.Current > 0f &&
                    positions.TryGetComponent(victim, out var destination))
                {
                    if (local.ValueRO.Phase == ObstacleAvoidancePhase.Escaping)
                        continue;

                    float range = attack.ValueRO.AttackRange;
                    if (progress.ValueRO.Blocked != 0 &&
                        math.distancesq(transform.ValueRO.Position.xz, destination.Position.xz) > range * range)
                    {
                        excluded.Add(new ZombieTargetExclusion
                        {
                            Victim = victim,
                            Until = currentTime + exclusionDuration
                        });
                    }
                }

                pursuit.Target = ZombieTargetFinder.FindNearest(transform.ValueRO.Position, SearchRadius,
                    grid, ref healthLookup, ref stateLookup, excluded);
            }
        }
    }
}
