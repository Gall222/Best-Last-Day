using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(Systems.Zombie.ZombieAttackSystem))]
    public partial struct AgentPerceptionSystem : ISystem
    {
        private const int SightGroups = 4;
        private int _group;

        private struct Incident
        {
            public Entity Attacker;
            public float3 Origin;
            public float3 VictimPosition;
        }

        public void OnCreate(ref SystemState state) => CombatIncidentStream.Ensure(state.EntityManager);

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<AgentPerceptionConfig>(out var config))
                return;

            var sight = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics)
                ? new LineOfSight(physics.CollisionWorld, SystemAPI.GetComponentLookup<SightTransparent>(true))
                : default;
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var attacks = SystemAPI.GetComponentLookup<ZombieAttack>(true);
            var targets = SystemAPI.GetComponentLookup<InfectedTarget>(true);
            var states = SystemAPI.GetComponentLookup<CitizenStateComponent>(true);
            var bodies = SystemAPI.GetComponentLookup<KnockdownTarget>(true);
            var events = SystemAPI.GetSingletonBuffer<CombatIncident>();
            if (!events.IsEmpty)
            {
                // Address recipients directly. No LOS, target or current attacker state is required.
                var recipients = SystemAPI.GetComponentLookup<AgentPerception>();
                for (int i = 0; i < events.Length; i++)
                {
                    var hit = events[i];
                    Entity victim = hit.Victim;
                    if (hit.Kind != CombatIncidentKind.Damage ||
                        !recipients.TryGetComponent(victim, out var recipient) ||
                        !SystemAPI.HasComponent<Citizen>(victim) || SystemAPI.HasComponent<ZombieTag>(victim) ||
                        SystemAPI.HasComponent<InsideBuilding>(victim) ||
                        !states.TryGetComponent(victim, out var status) || status.Value == CitizenState.Dead ||
                        status.Value == CitizenState.Zombie || !SystemAPI.HasComponent<CitizenHealth>(victim) ||
                        SystemAPI.GetComponent<CitizenHealth>(victim).Current <= 0f) continue;
                    recipient.Damage.Receive(hit);
                    recipients[victim] = recipient;
                }
            }
            float radius = math.max(config.DetectionRadius, config.ForgetThreatRadius);
            float witnessRadius = math.max(config.WitnessAttackRadius, config.DetectionRadius);
            float cellSize = math.max(Navigation.NeighborSpatialGrid.CellSize, radius);
            float incidentCellSize = math.max(Navigation.NeighborSpatialGrid.CellSize, witnessRadius);

            using var threats = new NativeParallelMultiHashMap<int2, Navigation.NeighborGridEntry>(1, Allocator.Temp);
            using var incidents = new NativeParallelMultiHashMap<int2, Incident>(1, Allocator.Temp);
            using var victims = new NativeHashMap<Entity, Entity>(1, Allocator.Temp);
            foreach (var (transform, zombie) in SystemAPI.Query<RefRO<LocalTransform>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                var origin = transform.ValueRO.Position;
                threats.Add(Navigation.NeighborSpatialGrid.GetCell(origin.xz, cellSize),
                    new Navigation.NeighborGridEntry { Entity = zombie, Position = origin });

                if (!attacks.TryGetComponent(zombie, out var attack) || attack.State == ZombieAttackState.None ||
                    !targets.TryGetComponent(zombie, out var target) ||
                    SystemAPI.HasComponent<InsideBuilding>(target.Target) ||
                    !positions.TryGetComponent(target.Target, out var victim))
                    continue;

                victims.TryAdd(target.Target, zombie);
                incidents.Add(Navigation.NeighborSpatialGrid.GetCell(victim.Position.xz, incidentCellSize),
                    new Incident { Attacker = zombie, Origin = origin, VictimPosition = victim.Position });
            }

            _group = (_group + 1) % SightGroups;
            foreach (var (perception, transform, citizen) in SystemAPI.Query<RefRW<AgentPerception>, RefRO<LocalTransform>>()
                         .WithAll<Citizen>().WithNone<ZombieTag, InsideBuilding>().WithEntityAccess())
            {
                if (states.TryGetComponent(citizen, out var status) && status.Value == CitizenState.Dead)
                    continue;

                ref var data = ref perception.ValueRW;
                if (data.Damage.NeedsTick)
                {
                    bool standing = !bodies.TryGetComponent(citizen, out var body) || body.State == BodyState.Standing;
                    data.Damage.Tick(SystemAPI.Time.DeltaTime, config.RecentDamageDuration, standing);
                }
                if (data.HasThreatSighting != 0)
                    data.ThreatSightAge += SystemAPI.Time.DeltaTime;
                bool direct = victims.TryGetValue(citizen, out var attacker);
                // Direct attacks and their end bypass the staggered visual scan.
                if (!data.Damage.Urgent && data.SightInitialized != 0 && citizen.Index % SightGroups != _group &&
                    direct == (data.IsAttackVictim != 0))
                {
                    if (direct)
                        data.AttackingZombie = attacker;
                    continue;
                }

                data.SightInitialized = 1;
                var position = transform.ValueRO.Position;
                ScanThreats(ref data, position, cellSize, config, threats, sight);
                data.IsAttackVictim = (byte)(direct ? 1 : 0);
                data.AttackingZombie = direct ? attacker : FindIncident(position, incidentCellSize,
                    witnessRadius * witnessRadius, incidents, sight);
                data.WitnessedAttack = (byte)(data.AttackingZombie != Entity.Null ? 1 : 0);

                // Direct victim notifications can bypass sight. Only snapshot a confirmed sighting.
                Entity seen = data.HasThreat != 0 ? data.Threat : direct ? Entity.Null : data.AttackingZombie;
                if (seen != Entity.Null)
                {
                    data.LastSeenThreatPosition = positions[seen].Position.xz;
                    data.ThreatSightAge = 0f;
                    data.HasThreatSighting = 1;
                }
            }
            if (!events.IsEmpty) events.Clear();
        }

        private static void ScanThreats(ref AgentPerception data, float3 position, float cellSize,
            in AgentPerceptionConfig config, in NativeParallelMultiHashMap<int2, Navigation.NeighborGridEntry> grid,
            in LineOfSight sight)
        {
            var center = Navigation.NeighborSpatialGrid.GetCell(position.xz, cellSize);
            float detectSq = config.DetectionRadius * config.DetectionRadius;
            float retainSq = config.ForgetThreatRadius * config.ForgetThreatRadius;
            float nearestSq = float.MaxValue;
            Entity nearest = Entity.Null;
            data.NearbyZombieCount = 0;
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                foreach (var entry in grid.GetValuesForKey(center + new int2(x, z)))
                {
                    float distanceSq = math.distancesq(position, entry.Position);
                    if (distanceSq > detectSq && (entry.Entity != data.Threat || distanceSq > retainSq))
                        continue;
                    if (!sight.Visible(position, entry.Position))
                        continue;

                    if (distanceSq <= detectSq)
                        data.NearbyZombieCount++;
                    if (distanceSq < nearestSq || (distanceSq == nearestSq && entry.Entity == data.Threat))
                    {
                        nearestSq = distanceSq;
                        nearest = entry.Entity;
                    }
                }
            }

            data.Threat = nearest;
            data.HasThreat = (byte)(nearest != Entity.Null ? 1 : 0);
            data.ThreatDistance = nearest == Entity.Null ? float.MaxValue : math.sqrt(nearestSq);
        }

        private static Entity FindIncident(float3 position, float cellSize, float rangeSq,
            in NativeParallelMultiHashMap<int2, Incident> grid, in LineOfSight sight)
        {
            if (grid.IsEmpty)
                return Entity.Null;

            var center = Navigation.NeighborSpatialGrid.GetCell(position.xz, cellSize);
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                foreach (var incident in grid.GetValuesForKey(center + new int2(x, z)))
                    if (math.distancesq(position, incident.VictimPosition) <= rangeSq &&
                        sight.Visible(position, incident.Origin) && sight.Visible(position, incident.VictimPosition))
                        return incident.Attacker;
            }
            return Entity.Null;
        }
    }
}
