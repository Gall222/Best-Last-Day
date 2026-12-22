using Components;
using Systems.Navigation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenStateMachineSystem))]
    [UpdateBefore(typeof(CitizenNavigationSystem))]
    public partial struct CitizenIntentSystem : ISystem
    {
        private EntityQuery _entrances;
        private EntityQuery _residents;

        public void OnCreate(ref SystemState state)
        {
            _residents = SystemAPI.QueryBuilder().WithAll<InsideBuilding, CitizenStateComponent>().Build();
            _entrances = state.GetEntityQuery(ComponentType.ReadOnly<BuildingEntrance>());
            state.RequireForUpdate<CitizenIntent>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            if (!SystemAPI.TryGetSingleton<CitizenShelterConfig>(out var config))
                config = CitizenShelterConfig.Create();

            using var population = BuildingPopulation.Collect(state.EntityManager, _residents);
            var doors = SystemAPI.GetComponentLookup<BuildingEntrance>(true);
            var buildings = SystemAPI.GetComponentLookup<Building>(true);
            var locals = SystemAPI.GetComponentLookup<LocalObstacleAvoidance>(true);
            var progress = SystemAPI.GetComponentLookup<MovementProgress>(true);
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var demand = new NativeHashMap<Entity, int>(math.max(1, _entrances.CalculateEntityCount()),
                state.WorldUpdateAllocator);

            // Count committed approaches across all doors, not reservations or actual occupants.
            foreach (var (intent, life, status, body, entity) in
                     SystemAPI.Query<RefRO<CitizenIntent>, RefRO<CitizenLifeMode>,
                         RefRO<CitizenStateComponent>, RefRO<KnockdownTarget>>().WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (CharacterControl.Owned(controls, entity)) continue;
                if (life.ValueRO.Value == LifeMode.Survival && status.ValueRO.Value == CitizenState.Idle &&
                    body.ValueRO.State == BodyState.Standing && intent.ValueRO.Suspended == 0 &&
                    doors.TryGetComponent(intent.ValueRO.TargetEntrance, out var door))
                    Count(ref demand, door.Building);
            }

            NativeArray<Entity> candidates = default;
            foreach (var (intent, life, status, body, transform, perception, entity) in
                     SystemAPI.Query<RefRW<CitizenIntent>, RefRO<CitizenLifeMode>, RefRO<CitizenStateComponent>,
                         RefRO<KnockdownTarget>, RefRO<LocalTransform>, RefRO<AgentPerception>>()
                         .WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (CharacterControl.Owned(controls, entity)) continue;
                ref var plan = ref intent.ValueRW;
                if (life.ValueRO.Value != LifeMode.Survival || status.ValueRO.Value == CitizenState.Dead ||
                    status.ValueRO.Value == CitizenState.Zombie)
                {
                    if (plan.Type != CitizenIntentType.None)
                        plan = default;
                    continue;
                }

                plan.ExclusionRemaining = math.max(0f, plan.ExclusionRemaining - dt);
                if (plan.ExclusionRemaining == 0f)
                    plan.ExcludedEntrance = Entity.Null;
                if (status.ValueRO.Value != CitizenState.Idle || body.ValueRO.State != BodyState.Standing)
                {
                    if (plan.Type == CitizenIntentType.SeekShelter)
                        plan.Suspended = 1;
                    continue;
                }

                var position = transform.ValueRO.Position;
                plan.Type = CitizenIntentType.SeekShelter;
                bool resume = plan.Suspended != 0;
                plan.Suspended = 0;
                if (plan.TargetEntrance != Entity.Null)
                {
                    if (doors.TryGetComponent(plan.TargetEntrance, out var current))
                    {
                        bool blocked = !resume && locals.TryGetComponent(entity, out var local) &&
                            local.ShelterEntrance == plan.TargetEntrance &&
                            local.Phase != ObstacleAvoidancePhase.Escaping &&
                            progress.TryGetComponent(entity, out var sample) && sample.Blocked != 0 &&
                            !current.Contains(position);
                        if (blocked)
                        {
                            plan.ExcludedEntrance = plan.TargetEntrance;
                            plan.ExclusionRemaining = config.ExclusionDuration;
                        }
                        else if (!resume && Eligible(current, position, perception.ValueRO, config, buildings, population, out _))
                            continue;

                        if (!resume)
                            demand[current.Building]--;
                    }
                    plan.TargetEntrance = Entity.Null;
                }
                else if (!resume && (plan.RetryRemaining -= dt) > 0f)
                    continue;

                if (!candidates.IsCreated)
                    candidates = _entrances.ToEntityArray(state.WorldUpdateAllocator);

                float best = float.MaxValue;
                foreach (var candidate in candidates)
                {
                    var door = doors[candidate];
                    if (candidate == plan.ExcludedEntrance ||
                        !Eligible(door, position, perception.ValueRO, config, buildings, population, out int capacity))
                        continue;

                    demand.TryGetValue(door.Building, out int incoming);
                    float cost = math.distance(position.xz, door.ApproachPoint.xz) +
                                 config.CrowdCost * incoming / capacity;
                    if (cost >= best)
                        continue;

                    best = cost;
                    plan.TargetEntrance = candidate;
                }

                plan.RetryRemaining = 0f;
                if (plan.TargetEntrance != Entity.Null)
                    Count(ref demand, doors[plan.TargetEntrance].Building);
                else
                {
                    // Spread retries after a mass panic or a temporarily unloaded World.
                    float jitter = Random.CreateFromIndex((uint)entity.Index).NextFloat(0.8f, 1.2f);
                    plan.RetryRemaining = config.RetryInterval * jitter;
                }
            }
        }

        private static void Count(ref NativeHashMap<Entity, int> demand, Entity building)
        {
            demand.TryGetValue(building, out int count);
            demand[building] = count + 1;
        }

        private static bool Eligible(in BuildingEntrance door, float3 position, in AgentPerception perception,
            in CitizenShelterConfig config, in ComponentLookup<Building> buildings,
            in NativeHashMap<Entity, BuildingPopulation> population, out int capacity)
        {
            capacity = 0;
            if (door.Available == 0 || !buildings.TryGetComponent(door.Building, out var building) ||
                building.CanShelter == 0 || building.Capacity <= 0 ||
                math.abs(position.y - door.Position.y) > CitizenShelterConfig.HeightTolerance)
                return false;

            population.TryGetValue(door.Building, out var occupants);
            capacity = building.Capacity - occupants.Humans;
            if (capacity <= 0)
                return false;
            return perception.HasThreatSighting == 0 || perception.ThreatSightAge >= config.DangerMemory ||
                   math.distancesq(door.ApproachPoint.xz, perception.LastSeenThreatPosition) >=
                   config.DangerRadius * config.DangerRadius;
        }
    }
}
