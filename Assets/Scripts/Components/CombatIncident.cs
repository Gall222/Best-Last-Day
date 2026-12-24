using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum CombatIncidentKind : byte { Damage }

    // Captured at contact, before movement and the damage pass can change either transform.
    public struct Impact
    {
        public float3 Origin, Position, Direction;
    }

    public struct CombatIncident : IBufferElementData
    {
        public ulong Id, AttackSequence;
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

        public static void Ensure(EntityManager em)
        {
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<CombatIncidentStream>());
            if (!query.IsEmptyIgnoreFilter) return;
            var entity = em.CreateEntity();
            em.AddComponentData(entity, default(CombatIncidentStream));
            em.AddBuffer<CombatIncident>(entity);
        }

        public void Publish(DynamicBuffer<CombatIncident> buffer, Entity source, Entity victim,
            Team team, in Impact contact, ulong sequence, int group, float before, float after)
        {
            if (!(after < before)) return;
            buffer.Add(new CombatIncident
            {
                Id = ++lastId, Source = source, Victim = victim, SourceTeam = team,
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
