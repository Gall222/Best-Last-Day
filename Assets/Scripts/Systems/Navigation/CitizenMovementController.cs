using Components;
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
            float deltaTime)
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

            horizontalDirection += avoidance * AvoidanceStrength;

            horizontalDirection = math.normalizesafe(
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
