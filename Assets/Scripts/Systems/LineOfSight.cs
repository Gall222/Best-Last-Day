using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    internal readonly struct LineOfSight
    {
        private readonly ComponentLookup<LocalTransform> _roots;
        private readonly ComponentLookup<CharacterBody> _profiles;
        private readonly bool _enabled;
        private readonly CollisionWorld _world;
        private readonly ComponentLookup<SightTransparent> _transparent;

        public LineOfSight(CollisionWorld world, ComponentLookup<SightTransparent> transparent,
            ComponentLookup<LocalTransform> roots, ComponentLookup<CharacterBody> profiles)
        {
            _roots = roots;
            _profiles = profiles;
            _world = world;
            _enabled = true;
            _transparent = transparent;
        }

        // Call only after the range test. An absent physics world has no occluders.
        public bool Visible(Entity viewer, Entity target) =>
            !_enabled || VisiblePoint(viewer, _roots[target].TransformPoint(_profiles.GetRefRO(target).ValueRO.SightTarget));

        public bool VisiblePoint(Entity viewer, float3 to)
        {
            if (!_enabled || _world.NumStaticBodies == 0) return true;
            return VisibleBetween(_roots[viewer].TransformPoint(_profiles.GetRefRO(viewer).ValueRO.EyePoint), to);
        }

        public bool VisibleBetween(float3 from, float3 to)
        {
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
