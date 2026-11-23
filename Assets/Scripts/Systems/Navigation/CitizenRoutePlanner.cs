using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    public static class CitizenRoutePlanner
    {
        public static bool TryGetNextTarget(
            Entity currentPoint,
            ref Unity.Mathematics.Random random,
            float lateralOffset,
            ref Unity.Entities.ComponentLookup<WalkPoint> pointLookup,
            ref Unity.Entities.BufferLookup<WalkPointNeighbour> neighbourLookup,
            out Entity nextPoint,
            out float3 targetPosition)
        {
            nextPoint = Entity.Null;
            targetPosition = float3.zero;

            if (!pointLookup.HasComponent(currentPoint))
                return false;

            if (!neighbourLookup.HasBuffer(currentPoint))
                return false;

            var neighbours = neighbourLookup[currentPoint];

            if (neighbours.Length == 0)
                return false;

            // Выбираем случайную соседнюю точку.
            int index = random.NextInt(0, neighbours.Length);

            nextPoint = neighbours[index].Entity;

            if (!pointLookup.HasComponent(nextPoint))
                return false;

            float3 currentPosition = pointLookup[currentPoint].Position;
            float3 nextPosition = pointLookup[nextPoint].Position;

            // Направление между точками маршрута.
            float3 segmentDirection = nextPosition - currentPosition;
            segmentDirection.y = 0f;

            segmentDirection = math.normalizesafe(segmentDirection);

            // Перпендикуляр к маршруту.
            float3 perpendicular = new float3(
                -segmentDirection.z,
                0f,
                segmentDirection.x
            );

            // Индивидуальное боковое смещение.
            targetPosition =
                nextPosition + perpendicular * lateralOffset;

            return true;
        }
    }
}