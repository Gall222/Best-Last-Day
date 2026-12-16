using Unity.Mathematics;
using Unity.Physics;

namespace Systems.Movement
{
    // Проверяет шаг персонажа объёмным cast-ом капсулы по статичному окружению.
    // Капсула строится от ступней: LocalTransform.Position соответствует корню модели.
    public readonly partial struct MovementObstacleProbe
    {
        // Радиус капсулы персонажа.
        public const float Radius = 0.3f;

        // Полная высота капсулы персонажа.
        public const float Height = 1.8f;

        // Зазор между низом капсулы и уровнем пола.
        public const float GroundClearance = 0.05f;

        // Зазор до препятствия, чтобы персонаж не прилипал к стене.
        public const float ContactSkin = 0.02f;

        private readonly CollisionWorld _collisionWorld;
        private readonly bool _enabled;

        public static MovementObstacleProbe Disabled => default;

        public MovementObstacleProbe(CollisionWorld collisionWorld)
        {
            _collisionWorld = collisionWorld;
            _enabled = true;
        }

        private static void Capsule(float3 position, out float3 bottom, out float3 top)
        {
            bottom = position + math.up() * (Radius + GroundClearance);
            top = position + math.up() * (Height - Radius);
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
            if (!_collisionWorld.CapsuleCastCustom(bottom, top, Radius,
                    new float3(direction.x, 0f, direction.y), distance, ref collector,
                    CollisionFilter.Default, QueryInteraction.IgnoreTriggers))
                return false;

            var hit = collector.Closest.ClosestHit;
            freeDistance = math.max(0f, hit.Fraction * distance - ContactSkin);
            normal = hit.SurfaceNormal.xz;
            return true;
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

            if (!_collisionWorld.CapsuleCast(
                    point1,
                    point2,
                    Radius,
                    normalizedDirection,
                    step,
                    out hit,
                    CollisionFilter.Default,
                    QueryInteraction.IgnoreTriggers))
            {
                return step;
            }

            return math.max(0f, hit.Fraction * step - ContactSkin);
        }
    }
}
