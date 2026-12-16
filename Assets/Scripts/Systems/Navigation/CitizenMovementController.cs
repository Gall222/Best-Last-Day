using Components;
using Systems.Movement;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Navigation
{
    public struct CitizenStepResult
    {
        public float Requested;
        public float Actual;
        public float PivotTime;
        public bool FailedCheck;
#if UNITY_EDITOR
        public float3 Direction;
        public float Fraction;
        public float3 Normal;
        public float Distance;
#endif
    }

    public static class CitizenMovementController
    {
        private const float AvoidanceStrength = 1.5f;
        private const float OppositeDot = -0.99f;
        private const float EscapeAlignment = 0.9999f;

        internal static float3 Steer(quaternion rotation, float3 desired, float maxAngle, float preference)
        {
            float3 facing = math.forward(rotation);
            facing.y = 0f;
            facing = math.normalizesafe(facing, math.forward());
            float dot = math.dot(facing, desired);
            float angle = math.atan2(math.cross(facing, desired).y, dot);
            // Near 180 degrees the cross product can change sign from rounding alone.
            if (dot < OppositeDot)
                angle = preference < 0f ? math.abs(angle) : -math.abs(angle);
            if (math.abs(angle) <= maxAngle)
                return desired;
            return math.mul(quaternion.RotateY(math.clamp(angle, -maxAngle, maxAngle)), facing);
        }

#if UNITY_EDITOR
        private static void RecordContact(ref CitizenStepResult result, in MovementObstacleProbe.Contacts contacts)
        {
            for (int i = 0; i < contacts.Items.Length; i++)
                result.Distance = math.min(result.Distance, contacts.Items[i].Distance);
        }
#endif

        public static CitizenStepResult Move(
            ref LocalTransform transform,
            in CitizenMovement movement,
            CitizenState currentState,
            float3 targetPosition,
            float3 avoidance,
            float deltaTime,
            in CitizenPanicNavigation route,
            ref CitizenObstacleAvoidance local,
            uint id,
            in CitizenPanicConfig config,
            in MovementObstacleProbe obstacleProbe, float stationaryTime = 0f)
        {
            CitizenStepResult result = default;
            MovementObstacleProbe.Contacts contacts = default;
            bool measured = false;
#if UNITY_EDITOR
            result.Fraction = -1f;
            result.Distance = float.PositiveInfinity;
#endif
            float3 currentPosition = transform.Position;

            float3 direction = targetPosition - currentPosition;
            float distance = math.length(direction);

            if (distance < 0.0001f)
                return result;

            direction /= distance;

            // Формируем горизонтальное направление движения.
            float3 horizontalDirection = new float3(
                direction.x,
                0f,
                direction.z
            );

            horizontalDirection = math.normalizesafe(
                horizontalDirection
            );

            float3 routeDirection = horizontalDirection;

            // Оставляем от уклонения только боковую составляющую.
            // Оно больше не сможет толкать жителя назад или гасить движение вперёд.
            float3 lateralAvoidance =
                avoidance -
                horizontalDirection * math.dot(avoidance, horizontalDirection);

            horizontalDirection = math.normalizesafe(
                horizontalDirection + lateralAvoidance * AvoidanceStrength,
                horizontalDirection
            );

            bool panic = currentState == CitizenState.Panic;
            bool onGraph = panic && route.Phase != PanicRoutePhase.None &&
                           route.Phase != PanicRoutePhase.Fallback;
            bool pivot = false;
            if (panic)
            {
                float turnRate = config.PanicMaxTurnRadiansPerSecond;
                ObstacleEscapeCalculator.Tick(ref local, deltaTime);
                if (ObstacleAvoidanceCalculator.Due(ref local, id, deltaTime, config.Obstacles.CheckInterval))
                {
                    float3 returnDirection = horizontalDirection;
                    if (local.Phase != ObstacleAvoidancePhase.None)
                        returnDirection.xz = ObstacleAvoidanceCalculator.Apply(local, routeDirection.xz,
                            avoidance.xz * AvoidanceStrength);
                    float3 forecast = Steer(transform.Rotation, returnDirection,
                        turnRate * config.Obstacles.CheckInterval, route.LateralPreference);
                    if (!ObstacleEscapeCalculator.Continue(ref local, currentPosition, routeDirection.xz,
                            obstacleProbe, movement.RunSpeed, config.Obstacles.CheckInterval))
                    {
                        float2 facing = math.forward(transform.Rotation).xz;
                        ObstacleAvoidanceCalculator.Check(ref local, config.Obstacles, obstacleProbe,
                            currentPosition, routeDirection.xz, forecast.xz, facing,
                            movement.RunSpeed, turnRate, config.SafetyMargin, route.LateralPreference);
                        bool waiting = local.Phase == ObstacleAvoidancePhase.NoLocalDirection;
                        bool stalled = stationaryTime >= config.ProgressCheckInterval;
                        // A revision preserves the stop clock, but the new route may already be clear.
                        bool searching = local.ClearChecks == 0 &&
                            (waiting || (stalled && local.Phase == ObstacleAvoidancePhase.Avoiding));
                        if (local.EscapeCooldown <= 0f && searching && movement.RunSpeed > 0f &&
                            turnRate > 0f && math.lengthsq(routeDirection) > 0f)
                        {
                            contacts = obstacleProbe.Measure(currentPosition);
                            measured = true;
                            if (stalled || contacts.Items.Length > 0)
                                ObstacleEscapeCalculator.Search(ref local, obstacleProbe, currentPosition,
                                    routeDirection.xz, facing, route.LateralPreference, movement.RunSpeed, config, contacts, avoidance.xz);
                        }
                    }
                    result.FailedCheck = local.Phase == ObstacleAvoidancePhase.NoLocalDirection;
                }

                if (local.Phase == ObstacleAvoidancePhase.NoLocalDirection)
                {
#if UNITY_EDITOR
                    RecordContact(ref result, contacts);
#endif
                    return result;
                }

                bool escaping = local.Phase == ObstacleAvoidancePhase.Escaping;
                bool avoiding = local.Phase == ObstacleAvoidancePhase.Avoiding;
                if (avoiding || local.Phase == ObstacleAvoidancePhase.Returning)
                    horizontalDirection.xz = ObstacleAvoidanceCalculator.Apply(local, avoiding ? local.Direction : routeDirection.xz,
                        avoidance.xz * AvoidanceStrength);

                // Follow the verified ray during the short release leg.
                if (escaping)
                    horizontalDirection.xz = local.Direction;
                float3 desired = horizontalDirection;
                horizontalDirection = Steer(transform.Rotation, desired,
                    turnRate * deltaTime, route.LateralPreference);
                // At the start of flight, turn in place rather than run backwards along the escape vector.
                pivot = avoiding ? math.dot(horizontalDirection, desired) < 0f :
                    (route.Phase == PanicRoutePhase.Entering || !onGraph) &&
                    math.dot(horizontalDirection, direction) < 0f;
                if (escaping)
                    pivot = math.dot(horizontalDirection, desired) < EscapeAlignment;
                if (pivot && !escaping && turnRate > 0f)
                {
                    float2 facing = math.forward(transform.Rotation).xz;
                    float angle = math.acos(math.clamp(math.dot(facing, desired.xz), -1f, 1f));
                    result.PivotTime = angle / turnRate;
                }
            }

            // Сохраняем вертикальную составляющую движения.
            float3 finalDirection = new float3(
                horizontalDirection.x,
                direction.y,
                horizontalDirection.z
            );

            finalDirection = math.normalizesafe(finalDirection);

            // Скорость движения.
            float currentSpeed = panic
                ? movement.RunSpeed
                : movement.Speed;

            float step = currentSpeed * deltaTime;
            if (!onGraph)
                step = math.min(step, distance);
            if (pivot)
                step = 0f;

            result.Requested = step;
            // Ограничиваем шаг статичными препятствиями окружения.
            step = obstacleProbe.LimitStep(currentPosition, finalDirection, step, out var hit);
            if (panic && local.Phase == ObstacleAvoidancePhase.Escaping &&
                result.Requested > 0f && step == 0f && hit.Fraction == 0f)
            {
                if (!measured)
                    contacts = obstacleProbe.Measure(currentPosition);
                if (obstacleProbe.CanRelease(currentPosition, finalDirection, result.Requested, contacts))
                    step = result.Requested;
                else
                {
                    // A changed contact invalidates the committed ray. Do not repeat a failed
                    // distance+sweep sequence every frame while waiting for the next check.
                    local.Phase = ObstacleAvoidancePhase.NoLocalDirection;
                    local.EscapeRemaining = 0f;
                }
            }
#if UNITY_EDITOR
            result.Direction = finalDirection;
            if (math.any(hit.SurfaceNormal != 0f))
            {
                result.Fraction = hit.Fraction;
                result.Normal = hit.SurfaceNormal;
            }
            RecordContact(ref result, contacts);
#endif

            transform.Position += finalDirection * step;
            result.Actual = step;

            // Поворот персонажа.
            float3 rotationDirection = horizontalDirection;

            if (math.lengthsq(rotationDirection) > 0.001f)
            {
                quaternion targetRotation =
                    quaternion.LookRotationSafe(
                        rotationDirection,
                        math.up()
                    );

                transform.Rotation = panic ? targetRotation : math.slerp(
                    transform.Rotation,
                    targetRotation,
                    math.saturate(
                        movement.RotationSpeed * deltaTime
                    )
                );
            }
            return result;
        }
    }
}
