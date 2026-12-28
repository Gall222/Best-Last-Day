using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum CombatIncidentKind : byte { Damage, Attempt }

    // Snapshot at launch or contact. Position is the world-space contact point for damage only.
    public struct Impact
    {
        public float3 Origin, Position, Direction;
        public float3 SourceSightPoint;
    }

    public struct CombatIncident : IBufferElementData
    {
        public ulong Id, AttackId, AttackSequence;
        public Entity Source, Victim;
        public Team SourceTeam;
        public CombatIncidentKind Kind;
        public Impact Contact;
        public int HitGroup;
        public float Damage;
    }

    // One counter per world. Visual sequences are metadata, not the identity of a damage event.
    public struct CombatIncidentStream : IComponentData
    {
        private ulong lastId;

        // Main-thread observer at the stream's single consumption point, also for Burst producers.
        internal static event System.Action<World, Entity> DamageDelivered;

        internal static void DeliverDamage(World world, in CombatIncident incident)
        {
            if (incident.Damage > 0f)
                DamageDelivered?.Invoke(world, incident.Victim);
        }

        public static void Ensure(EntityManager em)
        {
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<CombatIncidentStream>());
            if (!query.IsEmptyIgnoreFilter) return;
            var entity = em.CreateEntity();
            em.AddComponentData(entity, default(CombatIncidentStream));
            em.AddBuffer<CombatIncident>(entity);
        }

        // The attempt's world-local ID stays on the ECS swing across visual rebindings.
        public ulong Attempt(DynamicBuffer<CombatIncident> buffer, Entity source, Team team,
            float3 origin, float3 sourceSightPoint, float3 direction, ulong sequence)
        {
            ulong id = ++lastId;
            buffer.Add(new CombatIncident
            {
                Id = id, AttackId = id, AttackSequence = sequence, Source = source, SourceTeam = team,
                Kind = CombatIncidentKind.Attempt, Contact = new Impact { Origin = origin, SourceSightPoint = sourceSightPoint, Direction = direction }
            });
            return id;
        }

        public void Publish(DynamicBuffer<CombatIncident> buffer, Entity source, Entity victim,
            Team team, in Impact contact, ulong sequence, int group, float before, float after, ulong attackId = 0)
        {
            if (!(after < before)) return;
            ulong id = ++lastId;
            buffer.Add(new CombatIncident
            {
                Id = id, AttackId = attackId == 0 ? id : attackId, Source = source, Victim = victim, SourceTeam = team,
                Kind = CombatIncidentKind.Damage, Contact = contact,
                AttackSequence = sequence, HitGroup = group, Damage = before - after
            });
        }
    }

    public struct DamageAwareness
    {
        public Entity Source;
        public ulong LastEventId;
        public float Remaining;
        private float pendingDamage;
        private bool reviewOnRise;
        public bool Urgent;
        public bool Recent => Remaining > 0f;
        public bool NeedsTick => pendingDamage > 0f || Recent || Urgent || reviewOnRise;

        public void Receive(in CombatIncident incident)
        {
            if (incident.Id <= LastEventId || incident.Damage <= 0f) return;
            LastEventId = incident.Id;
            Source = incident.Source;
            pendingDamage += incident.Damage;
        }

        public void Tick(float deltaTime, float duration, bool standing)
        {
            bool damaged = pendingDamage > 0f;
            pendingDamage = 0f;
            Urgent = damaged || (standing && reviewOnRise);
            if (damaged) Remaining = duration;
            else Remaining = math.max(0f, Remaining - deltaTime);
            if (standing) reviewOnRise = false;
            else if (Recent) reviewOnRise = true;
            if (!Recent) Source = Entity.Null;
        }
    }
}
