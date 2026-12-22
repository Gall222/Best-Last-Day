using Unity.Mathematics;
using Unity.Physics;

namespace Systems.Movement
{
    // Проверяет шаг персонажа объёмным cast-ом капсулы по статичному окружению.
    // Капсула строится от ступней: LocalTransform.Position соответствует корню модели.
    public readonly partial struct MovementObstacleProbe
    {
        public readonly MovementCapsule Geometry;

        private readonly CollisionWorld _collisionWorld;
        private readonly bool _enabled;

        public static MovementObstacleProbe Disabled => new MovementObstacleProbe(default, MovementCapsule.Default, false);

        public MovementObstacleProbe(CollisionWorld collisionWorld)
            : this(collisionWorld, MovementCapsule.Default) { }

        public MovementObstacleProbe(CollisionWorld collisionWorld, in MovementCapsule geometry, bool enabled = true)
        {
            _collisionWorld = collisionWorld;
            Geometry = geometry;
            _enabled = enabled;
        }

        private void Capsule(float3 position, out float3 bottom, out float3 top)
        {
            bottom = position + math.up() * (Geometry.Radius + Geometry.GroundClearance);
            top = position + math.up() * (Geometry.Height - Geometry.Radius);
        }

        private struct StaticCollector : ICollector<ColliderCastHit>
        {
            public int FirstStatic;
            public ClosestHitCollector<ColliderCastHit> Closest;
            public bool EarlyOutOnFirstHit => false;
            public float MaxFraction => Closest.MaxFraction;
            public int NumHits => Closest.NumHits;

            // Dynamic hits must never shorten the remaining search distance.
            public bool AddHit(ColliderCastHit hit) =>
                hit.RigidBodyIndex >= FirstStatic && hit.Fraction <= MaxFraction && Closest.AddHit(hit);
        }

        // Direction is a unit vector in XZ. Ignore dynamic bodies only for prediction.
        public bool TryProbe(float3 position, float2 direction, float distance,
            out float freeDistance, out float2 normal)
        {
            freeDistance = distance;
            normal = default;
            if (!_enabled || distance <= 0f)
                return false;

            Capsule(position, out var bottom, out var top);
            var collector = new StaticCollector
            {
                FirstStatic = _collisionWorld.NumDynamicBodies,
                Closest = new ClosestHitCollector<ColliderCastHit>(1f)
            };
            if (!_collisionWorld.CapsuleCastCustom(bottom, top, Geometry.Radius,
                    new float3(direction.x, 0f, direction.y), distance, ref collector,
                    CollisionFilter.Default, QueryInteraction.IgnoreTriggers))
                return false;

            var hit = collector.Closest.ClosestHit;
            freeDistance = math.max(0f, hit.Fraction * distance - Geometry.ContactSkin);
            normal = hit.SurfaceNormal.xz;
            return true;
        }

        private struct StepCollector : ICollector<ColliderCastHit>
        {
            public int FirstStatic;
            public float3 Direction;
            public ClosestHitCollector<ColliderCastHit> Closest;
            public bool EarlyOutOnFirstHit => false;
            public float MaxFraction => Closest.MaxFraction;
            public int NumHits => Closest.NumHits;

            public bool AddHit(ColliderCastHit hit)
            {
                // Unity reports fraction zero within its cast tolerance even when leaving.
                // A tangent or outward translation cannot deepen contact with this convex
                // leaf. Continue the sweep so every other wall/compound leaf still blocks.
                if (hit.Fraction == 0f && hit.RigidBodyIndex >= FirstStatic &&
                    Unit(hit.SurfaceNormal) && math.dot(Direction, hit.SurfaceNormal) >= 0f)
                    return false;

                return hit.Fraction <= MaxFraction && Closest.AddHit(hit);
            }
        }

        // Возвращает допустимую длину шага, не пересекающую окружение.
        public float LimitStep(
            float3 position,
            float3 direction,
            float step) => LimitStep(position, direction, step, out _);

        internal float LimitStep(float3 position, float3 direction, float step, out ColliderCastHit hit)
        {
            hit = default;
            if (!_enabled || step <= 0f)
                return step;

            float directionLengthSq = math.lengthsq(direction);

            if (directionLengthSq < 1e-8f)
                return step;

            float3 normalizedDirection =
                direction * math.rsqrt(directionLengthSq);

            Capsule(position, out float3 point1, out float3 point2);

            var collector = new StepCollector
            {
                Direction = normalizedDirection,
                FirstStatic = _collisionWorld.NumDynamicBodies,
                Closest = new ClosestHitCollector<ColliderCastHit>(1f)
            };
            if (!_collisionWorld.CapsuleCastCustom(
                    point1,
                    point2,
                    Geometry.Radius,
                    normalizedDirection,
                    step,
                    ref collector,
                    CollisionFilter.Default,
                    QueryInteraction.IgnoreTriggers))
            {
                return step;
            }

            hit = collector.Closest.ClosestHit;
            return math.max(0f, hit.Fraction * step - Geometry.ContactSkin);
        }
    }
}
