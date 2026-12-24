using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;

namespace Systems
{
    internal readonly struct LineOfSight
    {
        private const float EyeHeight = 1.5f;
        private readonly bool _enabled;
        private readonly CollisionWorld _world;
        private readonly ComponentLookup<SightTransparent> _transparent;

        public LineOfSight(CollisionWorld world, ComponentLookup<SightTransparent> transparent)
        {
            _world = world;
            _enabled = true;
            _transparent = transparent;
        }

        // Call only after the range test. An absent physics world has no occluders.
        public bool Visible(float3 from, float3 to) => VisiblePoint(from, to + math.up() * EyeHeight);

        public bool VisiblePoint(float3 from, float3 to)
        {
            from += math.up() * EyeHeight;
            if (!_enabled || _world.NumStaticBodies == 0 || math.all(from == to))
                return true;

            var ray = new RaycastInput { Start = from, End = to, Filter = CollisionFilter.Default };
            var collector = new Occluder { FirstStatic = _world.NumDynamicBodies, Transparent = _transparent };
            return !_world.CastRay(ray, ref collector);
        }

        private struct Occluder : ICollector<RaycastHit>
        {
            public int FirstStatic;
            public ComponentLookup<SightTransparent> Transparent;
            public bool EarlyOutOnFirstHit => true;
            public float MaxFraction => 1f;
            public int NumHits { get; private set; }

            public bool AddHit(RaycastHit hit)
            {
                if (hit.RigidBodyIndex < FirstStatic ||
                    hit.Material.CollisionResponse == CollisionResponsePolicy.RaiseTriggerEvents ||
                    Transparent.HasComponent(hit.Entity))
                    return false;

                NumHits++;
                return true;
            }
        }
    }
}
