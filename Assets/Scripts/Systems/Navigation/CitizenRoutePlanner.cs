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

            int validNeighbourCount = 0;
            for (int i = 0; i < neighbours.Length; i++)
            {
                if (pointLookup.HasComponent(neighbours[i].Entity))
                    validNeighbourCount++;
            }

            if (validNeighbourCount == 0)
                return false;

            // Выбираем случайный индекс только среди валидных соседей.
            int selectedValidIndex = random.NextInt(0, validNeighbourCount);
            for (int i = 0; i < neighbours.Length; i++)
            {
                Entity candidate = neighbours[i].Entity;
                if (!pointLookup.HasComponent(candidate))
                    continue;

                if (selectedValidIndex-- == 0)
                {
                    nextPoint = candidate;
                    break;
                }
            }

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
