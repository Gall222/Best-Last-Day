using Unity.Collections;
using Unity.Mathematics;

namespace Systems.Navigation
{
    public static class CitizenAvoidanceCalculator
    {
        private const float AvoidanceRadius = 1.2f;

        public static float3 Calculate(
            float3 currentPosition,
            float3 targetPosition,
            in NativeParallelMultiHashMap<int2, CitizenGridEntry> grid)
        {
            int2 currentCell = (int2)math.floor(
                currentPosition.xz / CitizenSpatialGrid.CellSize
            );

            float3 avoidance = float3.zero;

            float avoidanceRadiusSq = AvoidanceRadius * AvoidanceRadius;

            // Проверяем текущую и восемь соседних ячеек.
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    int2 cell = currentCell + new int2(x, z);

                    if (!grid.TryGetFirstValue(
                            cell,
                            out CitizenGridEntry neighbourEntry,
                            out var iterator))
                    {
                        continue;
                    }

                    do
                    {
                        float3 away =
                            currentPosition - neighbourEntry.Position;
                        
                        // Лежащие, падающие и встающие жители — препятствия.
                        if (neighbourEntry.BodyState != Components.BodyState.Standing)
                        {
                            float3 obstacleDirection = neighbourEntry.Position - currentPosition;
                            obstacleDirection.y = 0f;

                            float obstacleDistanceSq = math.lengthsq(obstacleDirection);

                            if (obstacleDistanceSq < 0.0001f ||
                                obstacleDistanceSq >= avoidanceRadiusSq)
                            {
                                continue;
                            }

                            float obstacleDistance = math.sqrt(obstacleDistanceSq);
                            float3 toTarget = targetPosition - currentPosition;
                            toTarget.y = 0f;
                            toTarget = math.normalizesafe(toTarget);

                            // Перпендикуляр к направлению на препятствие.
                            float3 tangent = new float3(
                                -obstacleDirection.z,
                                0f,
                                obstacleDirection.x
                            );

                            tangent = math.normalizesafe(tangent);

                            // Выбираем сторону обхода, которая лучше совпадает
                            // с направлением к целевой точке.
                            if (math.dot(tangent, toTarget) < 0f)
                                tangent = -tangent;

                            float downWeight = 1f - obstacleDistance / AvoidanceRadius;

                            avoidance += tangent * downWeight;

                            continue;
                        }
                        
                        // Учитываем только горизонтальное расстояние.
                        away.y = 0f;

                        float distanceSq = math.lengthsq(away);

                        if (distanceSq < 0.0001f ||
                            distanceSq >= avoidanceRadiusSq)
                        {
                            continue;
                        }

                        float neighbourDistance = math.sqrt(distanceSq);

                        // Чем ближе сосед, тем сильнее отклонение.
                        float weight =
                            1f - neighbourDistance / AvoidanceRadius;

                        avoidance +=
                            away / neighbourDistance * weight;

                    } while (grid.TryGetNextValue(
                                 out neighbourEntry,
                                 ref iterator
                             ));
                }
            }

            // Ограничиваем силу отклонения.
            float avoidanceLength = math.length(avoidance);

            if (avoidanceLength > 0.001f)
            {
                avoidance =
                    math.normalizesafe(avoidance) *
                    math.saturate(avoidanceLength);
            }

            return avoidance;
        }
    }
}
