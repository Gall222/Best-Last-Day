using Components;
using Systems.Movement;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Navigation
{
    public static class CitizenMovementController
    {
        private const float AvoidanceStrength = 1.5f;

        public static void Move(
            ref LocalTransform transform,
            in CitizenMovement movement,
            CitizenState currentState,
            float3 targetPosition,
            float3 avoidance,
            float deltaTime,
            in MovementObstacleProbe obstacleProbe)
        {
            float3 currentPosition = transform.Position;

            float3 direction = targetPosition - currentPosition;
            float distance = math.length(direction);

            if (distance < 0.0001f)
                return;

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

            // Оставляем от уклонения только боковую составляющую.
            // Оно больше не сможет толкать жителя назад или гасить движение вперёд.
            float3 lateralAvoidance =
                avoidance -
                horizontalDirection * math.dot(avoidance, horizontalDirection);

            horizontalDirection = math.normalizesafe(
                horizontalDirection + lateralAvoidance * AvoidanceStrength,
                horizontalDirection
            );

            // Сохраняем вертикальную составляющую движения.
            float3 finalDirection = new float3(
                horizontalDirection.x,
                direction.y,
                horizontalDirection.z
            );

            finalDirection = math.normalizesafe(finalDirection);

            // Скорость движения.
            float currentSpeed = currentState == CitizenState.Panic
                ? movement.RunSpeed
                : movement.Speed;

            float step = math.min(
                currentSpeed * deltaTime,
                distance
            );

            // Ограничиваем шаг статичными препятствиями окружения.
            step = obstacleProbe.LimitStep(
                transform.Position,
                finalDirection,
                step
            );

            transform.Position += finalDirection * step;

            // Поворот персонажа.
            float3 rotationDirection = horizontalDirection;

            if (math.lengthsq(rotationDirection) > 0.001f)
            {
                quaternion targetRotation =
                    quaternion.LookRotationSafe(
                        rotationDirection,
                        math.up()
                    );

                transform.Rotation = math.slerp(
                    transform.Rotation,
                    targetRotation,
                    math.saturate(
                        movement.RotationSpeed * deltaTime
                    )
                );
            }
        }
    }
}
