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

        private struct Observation : System.IEquatable<Observation>
        {
            public Entity Viewer, Source;
            public ulong AttackId;
            public bool Equals(Observation other) => Viewer == other.Viewer && AttackId == other.AttackId;
            public override int GetHashCode() => Viewer.GetHashCode() ^ AttackId.GetHashCode();
        }

        private NativeHashSet<Observation> _seen;
        private NativeList<Observation> _pending;

        public void OnCreate(ref SystemState state)
        {
            CombatIncidentStream.Ensure(state.EntityManager);
            _seen = new NativeHashSet<Observation>(1, Allocator.Persistent);
            _pending = new NativeList<Observation>(Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            _seen.Dispose();
            _pending.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<AgentPerceptionConfig>(out var config))
                return;

            bool hasPhysics = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics);
            var sight = hasPhysics
                ? new LineOfSight(physics.CollisionWorld, SystemAPI.GetComponentLookup<SightTransparent>(true),
                    SystemAPI.GetComponentLookup<LocalTransform>(true), SystemAPI.GetComponentLookup<CharacterBody>(true))
                : default;
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var teams = SystemAPI.GetComponentLookup<CharacterTeam>(true);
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
                    if (hit.Kind != CombatIncidentKind.Damage) continue;
                    CombatIncidentStream.DeliverDamage(state.World, hit);
                    if (!recipients.TryGetComponent(victim, out var recipient) ||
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
            float witnessRadius = math.max(config.WitnessAttackRadius, config.SwingDangerRadius);
            float cellSize = math.max(Navigation.NeighborSpatialGrid.CellSize, radius);
            float incidentCellSize = math.max(Navigation.NeighborSpatialGrid.CellSize, witnessRadius);

            using var threats = new NativeParallelMultiHashMap<int2, Navigation.NeighborGridEntry>(1, Allocator.Temp);
            using var incidents = events.IsEmpty ? default :
                new NativeParallelMultiHashMap<int2, CombatIncident>(events.Length, Allocator.Temp);
            for (int i = 0; i < events.Length; i++)
            {
                var entry = events[i];
                incidents.Add(Navigation.NeighborSpatialGrid.GetCell(entry.Contact.Origin.xz, incidentCellSize), entry);
            }

            foreach (var (transform, zombie) in SystemAPI.Query<RefRO<LocalTransform>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                var origin = transform.ValueRO.Position;
                threats.Add(Navigation.NeighborSpatialGrid.GetCell(origin.xz, cellSize),
                    new Navigation.NeighborGridEntry { Entity = zombie, Position = origin });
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
                var position = transform.ValueRO.Position;
                data.DangerousSwing = data.WitnessedAttack = 0;
                if (hasPhysics && incidents.IsCreated && teams.TryGetComponent(citizen, out var team) && team.Value != Team.None)
                    Observe(ref data, citizen, team.Value, position, incidentCellSize, config, incidents, sight);

                if (!data.Damage.Urgent && data.DangerousSwing == 0 && data.SightInitialized != 0 &&
                    citizen.Index % SightGroups != _group) continue;

                data.SightInitialized = 1;
                ScanThreats(ref data, citizen, position, cellSize, config, threats, sight);
                Entity seen = data.Threat;
                if (seen != Entity.Null)
                {
                    data.LastSeenThreatPosition = positions[seen].Position.xz;
                    data.ThreatSightAge = 0f;
                    data.HasThreatSighting = 1;
                }
            }
            if (events.IsEmpty) return;
            events.Clear();
            // Retain only pending attempt/impact pairs. Cleanup follows delivery, including final-frame hits.
            var infected = SystemAPI.GetComponentLookup<ZombieAttack>(true);
            var humans = SystemAPI.GetComponentLookup<CitizenMelee>(true);
            for (int i = _pending.Length - 1; i >= 0; i--)
            {
                var key = _pending[i];
                if ((infected.TryGetComponent(key.Source, out var attack) && attack.AttackId == key.AttackId &&
                     attack.HitApplied == 0 && (attack.HitPending != 0 || attack.WindowSequence != 0)) ||
                    (humans.TryGetComponent(key.Source, out var swing) && swing.AttackId == key.AttackId &&
                     swing.HitConsumed == 0 && swing.WindowSequence != 0)) continue;
                _seen.Remove(key);
                _pending.RemoveAtSwapBack(i);
            }
        }

        private static void ScanThreats(ref AgentPerception data, Entity viewer, float3 position, float cellSize,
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
                    if (!sight.Visible(viewer, entry.Entity))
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

        private void Observe(ref AgentPerception data, Entity viewer, Team team, float3 position, float cellSize,
            in AgentPerceptionConfig config, in NativeParallelMultiHashMap<int2, CombatIncident> grid,
            in LineOfSight sight)
        {
            var center = Navigation.NeighborSpatialGrid.GetCell(position.xz, cellSize);
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            foreach (var entry in grid.GetValuesForKey(center + new int2(x, z)))
            {
                if (entry.SourceTeam == Team.None || entry.SourceTeam == team ||
                    entry.Source == viewer || entry.Victim == viewer) continue;
                var key = new Observation { Viewer = viewer, Source = entry.Source, AttackId = entry.AttackId };
                bool attempt = entry.Kind == CombatIncidentKind.Attempt;
                if (!attempt && _seen.Contains(key)) continue;

                float3 delta = position - entry.Contact.Origin;
                float distanceSq = math.lengthsq(delta);
                float rangeSq = config.WitnessAttackRadius * config.WitnessAttackRadius;
                bool danger = attempt && distanceSq <= config.SwingDangerRadius * config.SwingDangerRadius &&
                    math.dot(math.normalizesafe(delta.xz), math.normalizesafe(entry.Contact.Direction.xz))
                    >= config.SwingDangerCosine;
                if (!danger && distanceSq > rangeSq) continue;
                if (!attempt && math.distancesq(position, entry.Contact.Position) > rangeSq) continue;
                if (!sight.VisiblePoint(viewer, entry.Contact.SourceSightPoint) ||
                    (!attempt && !sight.VisiblePoint(viewer, entry.Contact.Position))) continue;

                if (attempt)
                {
                    if (!_seen.Add(key)) continue;
                    _pending.Add(key);
                }
                if (danger) data.DangerousSwing = 1;
                else data.WitnessedAttack = 1;
                if (data.HasThreat == 0)
                {
                    data.LastSeenThreatPosition = entry.Contact.Origin.xz;
                    data.ThreatSightAge = 0f;
                    data.HasThreatSighting = 1;
                }
            }
        }
    }
}
