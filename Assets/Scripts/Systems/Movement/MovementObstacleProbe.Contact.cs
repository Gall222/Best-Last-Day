using Unity.Collections;
using Unity.Mathematics;
using Unity.Physics;

namespace Systems.Movement
{
    public readonly partial struct MovementObstacleProbe
    {
        private const float SeparationEpsilon = 1e-5f;

        internal struct Contact
        {
            public int Body;
            public ColliderKey Key;
            public float Distance;
            public float3 Normal;
        }

        internal struct Contacts : ICollector<DistanceHit>
        {
            public FixedList128Bytes<Contact> Items;
            public float ContactSkin;
            public bool Invalid;
            public bool EarlyOutOnFirstHit => false;
            public float MaxFraction => 0f;
            public int NumHits => Items.Length;

            public bool AddHit(DistanceHit hit)
            {
                // The query capsule is inflated by the skin to include exact touches.
                float distance = hit.Distance + ContactSkin;
                if (!math.isfinite(distance) || distance < -ContactSkin ||
                    !Unit(hit.SurfaceNormal) || Items.Length == Items.Capacity ||
                    Index(hit.RigidBodyIndex, hit.ColliderKey) >= 0)
                {
                    Invalid = true;
                    return false;
                }
                Items.Add(new Contact { Body = hit.RigidBodyIndex, Key = hit.ColliderKey,
                    Distance = distance, Normal = hit.SurfaceNormal });
                return true;
            }

            public int Index(int body, ColliderKey key)
            {
                for (int i = 0; i < Items.Length; i++)
                    if (Items[i].Body == body && Items[i].Key.Equals(key))
                        return i;
                return -1;
            }

            public bool Separates(float3 direction)
            {
                if (Invalid)
                    return false;
                for (int i = 0; i < Items.Length; i++)
                {
                    var contact = Items[i];
                    if (contact.Distance <= SeparationEpsilon &&
                        math.dot(direction, contact.Normal) <= SeparationEpsilon)
                        return false;
                }
                return true;
            }

            public bool Improved(in Contacts end)
            {
                if (Invalid || end.Invalid || Items.Length == 0)
                    return false;
                for (int i = 0; i < end.Items.Length; i++)
                {
                    var after = end.Items[i];
                    int index = Index(after.Body, after.Key);
                    if (index < 0)
                    {
                        if (after.Distance <= SeparationEpsilon)
                            return false;
                        continue;
                    }
                    var before = Items[index];
                    if (after.Distance <= before.Distance + SeparationEpsilon)
                        return false;
                }
                return true;
            }
        }

        private static bool Unit(float3 v) =>
            math.all(math.isfinite(v)) && math.abs(math.lengthsq(v) - 1f) < 0.01f;

        private struct ReleaseCast : ICollector<ColliderCastHit>
        {
            public Contacts Start;
            public float3 Direction;
            public int FirstStatic;
            public bool EarlyOutOnFirstHit => true;
            public float MaxFraction => 1f;
            public int NumHits { get; private set; }

            public bool AddHit(ColliderCastHit hit)
            {
                // A separating supporting plane protects the entire translation for this
                // convex leaf. Other keys of the very same compound still block the sweep.
                if (hit.Fraction == 0f && hit.RigidBodyIndex >= FirstStatic && Unit(hit.SurfaceNormal))
                {
                    int index = Start.Index(hit.RigidBodyIndex, hit.ColliderKey);
                    if (index >= 0)
                    {
                        var normal = Start.Items[index].Normal;
                        if (math.dot(normal, hit.SurfaceNormal) > 0.99f &&
                            math.dot(normal, Direction) > SeparationEpsilon &&
                            math.dot(hit.SurfaceNormal, Direction) > SeparationEpsilon)
                            return false;
                    }
                }
                NumHits = 1;
                return true;
            }
        }

        internal Contacts Measure(float3 position)
        {
            var contacts = new Contacts { ContactSkin = Geometry.ContactSkin };
            if (!_enabled)
                return contacts;
            Capsule(position, out var a, out var b);
            _collisionWorld.OverlapCapsuleCustom(a, b, Geometry.Radius + Geometry.ContactSkin, ref contacts,
                CollisionFilter.Default, QueryInteraction.IgnoreTriggers);
            return contacts;
        }

        internal bool ClearRelease(float3 position, float3 direction, float distance, in Contacts contacts)
        {
            if (!_enabled || !Unit(direction) || !(distance > 0f) || !contacts.Separates(direction))
                return false;
            Capsule(position, out var a, out var b);
            var collector = new ReleaseCast { Start = contacts, Direction = direction,
                FirstStatic = _collisionWorld.NumDynamicBodies };
            return !_collisionWorld.CapsuleCastCustom(a, b, Geometry.Radius, direction, distance + Geometry.ContactSkin,
                ref collector, CollisionFilter.Default, QueryInteraction.IgnoreTriggers);
        }

        internal bool CanRelease(float3 position, float3 direction, float step, in Contacts contacts)
        {
            if (contacts.Items.Length == 0 || !ClearRelease(position, direction, step, contacts))
                return false;
            return contacts.Improved(Measure(position + direction * step));
        }
    }
}
