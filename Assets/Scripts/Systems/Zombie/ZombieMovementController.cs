using Components;
using Systems.Movement;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    public static class ZombieMovementController
    {
        public static void Move(
            ref LocalTransform transform,
            in ZombieMovement movement,
            float3 targetPosition,
            float stopDistance,
            float deltaTime,
            in MovementObstacleProbe obstacleProbe)
        {
            float3 direction = targetPosition - transform.Position;
            direction.y = 0f;

            float distance = math.length(direction);

            if (distance < 0.0001f)
                return;

            float3 horizontalDirection = direction / distance;

            // Поворачиваемся к цели даже без перемещения.
            quaternion targetRotation = quaternion.LookRotationSafe(
                horizontalDirection,
                math.up()
            );

            transform.Rotation = math.slerp(
                transform.Rotation,
                targetRotation,
                math.saturate(movement.RotationSpeed * deltaTime)
            );

            // Если достигли дистанции атаки, остаёмся на месте.
            if (distance <= stopDistance)
                return;

            float step = math.min(
                movement.Speed * deltaTime,
                distance - stopDistance
            );

            // Ограничиваем шаг статичными препятствиями окружения.
            step = obstacleProbe.LimitStep(
                transform.Position,
                horizontalDirection,
                step
            );

            transform.Position += horizontalDirection * step;
        }
    }
}