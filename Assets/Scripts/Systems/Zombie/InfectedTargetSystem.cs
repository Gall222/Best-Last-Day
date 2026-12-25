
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
    public partial struct InfectedTargetSystem : ISystem
    {
        private double _nextSearchTime;

        private EntityQuery _citizenQuery;

        public void OnCreate(ref SystemState state)
        {
            _citizenQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.ReadOnly<CitizenHealth>(),
                ComponentType.ReadOnly<CitizenStateComponent>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<KnockdownTarget>(),
                ComponentType.Exclude<InsideBuilding>()
            );

            state.RequireForUpdate<InfectedTarget>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            double currentTime = SystemAPI.Time.ElapsedTime;
            SystemAPI.TryGetSingleton<ZombieVirusConfig>(out var config);
            float radius = config.EffectiveDetectionRadius;

            bool scan = currentTime >= _nextSearchTime;
            var stateLookup = SystemAPI.GetComponentLookup<CitizenStateComponent>(true);
            NativeParallelMultiHashMap<int2, NeighborGridEntry> grid = default;
            if (scan)
            {
                _nextSearchTime = currentTime + config.EffectiveTargetSearchInterval;
                grid = BuildGrid(ref state, stateLookup);
            }

            float dt = SystemAPI.Time.DeltaTime;
            var healthLookup =
                SystemAPI.GetComponentLookup<CitizenHealth>(true);

            var sight = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics)
                ? new LineOfSight(physics.CollisionWorld, SystemAPI.GetComponentLookup<SightTransparent>(true),
                    SystemAPI.GetComponentLookup<LocalTransform>(true), SystemAPI.GetComponentLookup<CharacterBody>(true))
                : default;
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            float exclusionDuration = config.Movement.ExclusionDuration > 0f
                ? config.Movement.ExclusionDuration : InfectedMovementConfig.DefaultExclusion;

            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            foreach (var (target, transform, attack, body, local, progress, excluded, entity) in
                     SystemAPI.Query<RefRW<InfectedTarget>, RefRO<LocalTransform>, RefRO<ZombieAttack>,
                         RefRO<KnockdownTarget>, RefRO<LocalObstacleAvoidance>, RefRO<MovementProgress>,
                         DynamicBuffer<InfectedTargetExclusion>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                ref var pursuit = ref target.ValueRW;
                var origin = transform.ValueRO.Position;
                bool locked = attack.ValueRO.State != ZombieAttackState.None || attack.ValueRO.HitPending != 0;
                if (CharacterControl.Owned(controls, entity))
                {
                    if (!locked) pursuit = default;
                    continue;
                }
                bool standing = body.ValueRO.State == BodyState.Standing;
                bool escaping = standing && local.ValueRO.Phase == ObstacleAvoidancePhase.Escaping;
                bool blocked = standing && !escaping && progress.ValueRO.Blocked != 0;
                Entity victim = pursuit.Target;

                if (victim != Entity.Null && SystemAPI.HasComponent<InsideBuilding>(victim))
                {
                    // Do not infer a door from membership or read the hidden transform.
                    pursuit.Target = victim = Entity.Null;
                }

                // Between broad searches only validate the current victim.
                bool visible = false;
                if (victim != Entity.Null)
                {
                    if (!healthLookup.TryGetComponent(victim, out var health) || health.Current <= 0f ||
                        !stateLookup.TryGetComponent(victim, out var status) || status.Value == CitizenState.Dead ||
                        !positions.TryGetComponent(victim, out var destination))
                    {
                        pursuit = default;
                        if (locked)
                            pursuit.Target = victim;
                    }
                    else if (!scan || locked || escaping || blocked)
                    {
                        float distanceSq = math.distancesq(origin.xz, destination.Position.xz);
                        visible = distanceSq < radius * radius && sight.Visible(entity, victim);
                        if (visible && scan && !locked && blocked &&
                            distanceSq > attack.ValueRO.AttackRange * attack.ValueRO.AttackRange)
                        {
                            excluded.Add(new InfectedTargetExclusion { Victim = victim, Until = currentTime + exclusionDuration });
                            pursuit = default;
                            visible = false;
                        }
                    }
                }

                if (scan && !locked)
                {
                    for (int i = excluded.Length - 1; i >= 0; i--)
                        if (excluded[i].Until <= currentTime)
                            excluded.RemoveAtSwapBack(i);

                    if (!escaping || !visible)
                    {
                        victim = InfectedTargetFinder.FindNearest(entity, origin, radius,
                            grid, ref healthLookup, ref stateLookup, sight, excluded);
                        visible = victim != Entity.Null;
                    }
                }

                if (visible)
                {
                    pursuit = new InfectedTarget
                    {
                        Target = victim,
                        LastKnownPosition = positions[victim].Position,
                        MemoryRemaining = MemoryDuration(config)
                    };
                    continue;
                }

                if (!locked && pursuit.WitnessedEntrance != Entity.Null)
                {
                    var witnessed = pursuit.WitnessedEntrance;
                    pursuit.WitnessedEntrance = Entity.Null;
                    if (witnessed != pursuit.KnownEntrance &&
                        !InfectedTargetFinder.IsExcluded(witnessed, excluded))
                    {
                        pursuit = new InfectedTarget { KnownEntrance = witnessed, MemoryRemaining = MemoryDuration(config) };
                        blocked = false;
                    }
                }

                var entrance = pursuit.KnownEntrance;
                if (entrance != Entity.Null)
                {
                    if (attack.ValueRO.DamagedDoor == entrance)
                        pursuit.MemoryRemaining = MemoryDuration(config);
                    else
                        pursuit.MemoryRemaining -= dt;

                    if (!locked && (!pursuit.HasMemory || blocked ||
                        !SystemAPI.HasComponent<Door>(entrance) ||
                        !SystemAPI.HasComponent<BuildingEntrance>(entrance) ||
                        SystemAPI.GetComponent<BuildingEntrance>(entrance).Available == 0 ||
                        !SystemAPI.HasComponent<Building>(SystemAPI.GetComponent<BuildingEntrance>(entrance).Building)))
                    {
                        if (blocked)
                            excluded.Add(new InfectedTargetExclusion { Victim = entrance, Until = currentTime + exclusionDuration });
                        pursuit = default;
                    }
                    continue;
                }

                UpdateSearch(ref pursuit, origin, dt, config, locked, standing, blocked);
            }
        }

        private static float MemoryDuration(in ZombieVirusConfig config) =>
            config.TargetMemoryDuration > 0f ? config.TargetMemoryDuration : ZombieVirusConfig.DefaultMemory;

        private const float ArrivalTolerance = 0.0001f;

        private static void UpdateSearch(ref InfectedTarget pursuit, float3 origin, float dt,
            in ZombieVirusConfig config, bool locked, bool standing, bool blocked)
        {
            // Only the animation handshake may retain a hidden entity.
            Entity lockedTarget = locked ? pursuit.Target : Entity.Null;
            pursuit.Target = lockedTarget;
            pursuit.PursuitSuspended = (byte)(locked ? 1 : 0);
            if (!pursuit.HasMemory)
                return;

            pursuit.MemoryRemaining -= dt;
            if (!pursuit.HasMemory || (!locked && blocked))
            {
                pursuit = new InfectedTarget { Target = lockedTarget, PursuitSuspended = pursuit.PursuitSuspended };
                return;
            }

            if (locked)
                return;

            if (pursuit.SearchRemaining > 0f)
            {
                pursuit.SearchRemaining -= dt;
                if (pursuit.SearchRemaining <= 0f)
                    pursuit = default;
            }
            else if (standing && math.distance(origin.xz, pursuit.LastKnownPosition.xz) <= config.ArrivalDistance + ArrivalTolerance)
            {
                pursuit.SearchRemaining = config.SearchDuration > 0f
                    ? config.SearchDuration : ZombieVirusConfig.DefaultSearch;
            }
        }

        private NativeParallelMultiHashMap<int2, NeighborGridEntry> BuildGrid(ref SystemState state,
            ComponentLookup<CitizenStateComponent> stateLookup)
        {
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

            CitizenSpatialGrid.Build(
                entities,
                transforms,
                knockdownTargets,
                stateLookup,
                SystemAPI.GetComponentLookup<CharacterBody>(true),
                ref grid
            );
            return grid;
        }
    }
}
