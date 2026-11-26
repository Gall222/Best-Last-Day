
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

            var grid = new NativeParallelMultiHashMap<int2, CitizenGridEntry>(
                math.max(1, entities.Length),
                state.WorldUpdateAllocator
            );

            CitizenSpatialGrid.Build(
                entities,
                transforms,
                knockdownTargets,
                ref grid
            );

            var healthLookup =
                SystemAPI.GetComponentLookup<CitizenHealth>(true);

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            foreach (var (target, transform) in
                     SystemAPI.Query<
                         RefRW<ZombieTarget>,
                         RefRO<LocalTransform>>()
                         .WithAll<ZombieTag>())
            {
                target.ValueRW.Target = ZombieTargetFinder.FindNearest(
                    transform.ValueRO.Position,
                    SearchRadius,
                    grid,
                    ref healthLookup,
                    ref stateLookup
                );
            }
        }
    }
}
