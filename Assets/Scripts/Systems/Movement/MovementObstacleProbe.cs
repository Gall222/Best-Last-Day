using Unity.Mathematics;
using Unity.Physics;

namespace Systems.Movement
{
    // Проверяет шаг персонажа объёмным cast-ом капсулы по статичному окружению.
    // Капсула строится от ступней: LocalTransform.Position соответствует корню модели.
    public readonly struct MovementObstacleProbe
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

        // Возвращает допустимую длину шага, не пересекающую окружение.
        public float LimitStep(
            float3 position,
            float3 direction,
            float step)
        {
            if (!_enabled || step <= 0f)
                return step;

            float directionLengthSq = math.lengthsq(direction);

            if (directionLengthSq < 1e-8f)
                return step;

            float3 normalizedDirection =
                direction * math.rsqrt(directionLengthSq);

            // Нижняя точка капсулы чуть выше ступней, верхняя — на уровне головы.
            float3 point1 = position +
                            math.up() * (Radius + GroundClearance);

            float3 point2 = position +
                            math.up() * (Height - Radius);

            if (!_collisionWorld.CapsuleCast(
                    point1,
                    point2,
                    Radius,
                    normalizedDirection,
                    step,
                    out ColliderCastHit hit,
                    CollisionFilter.Default,
                    QueryInteraction.IgnoreTriggers))
            {
                return step;
            }

            return math.max(0f, hit.Fraction * step - ContactSkin);
        }
    }
}
