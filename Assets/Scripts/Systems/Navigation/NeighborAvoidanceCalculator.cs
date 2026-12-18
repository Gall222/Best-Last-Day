using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    public static class NeighborAvoidanceCalculator
    {
        private const float MinDistanceSq = 0.0001f;
        private const float MinCorrectionLength = 0.001f;

        // The 3x3 search covers interaction radii up to one cell.
        public static float3 Calculate(float3 position, float3 desiredDirection, float radius,
            in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid) =>
            Calculate(position, desiredDirection, radius, grid, Entity.Null);

        public static float3 Calculate(float3 position, float3 desiredDirection, float radius,
            in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid, Entity excludedEntity)
        {
            int2 currentCell = NeighborSpatialGrid.GetCell(position.xz);
            float3 avoidance = float3.zero;
            float radiusSq = radius * radius;

            // Keep X outermost and preserve the map's iteration order within each cell.
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    int2 cell = currentCell + new int2(x, z);
                    if (!grid.TryGetFirstValue(cell, out var neighbor, out var iterator))
                        continue;

                    do
                    {
                        if (excludedEntity != Entity.Null && neighbor.Entity == excludedEntity)
                            continue;
                        Accumulate(ref avoidance, position, desiredDirection, neighbor, radius, radiusSq);
                    } while (grid.TryGetNextValue(out neighbor, ref iterator));
                }
            }

            float length = math.length(avoidance);
            if (length > MinCorrectionLength)
                avoidance = math.normalizesafe(avoidance) * math.saturate(length);
            return avoidance;
        }

        private static void Accumulate(ref float3 avoidance, float3 position, float3 desiredDirection,
            in NeighborGridEntry neighbor, float radius, float radiusSq)
        {
            float3 offset = neighbor.UseTangent ? neighbor.Position - position : position - neighbor.Position;
            offset.y = 0f;
            float distanceSq = math.lengthsq(offset);
            // The same distance test excludes both the agent itself and coincident neighbors.
            if (distanceSq < MinDistanceSq || distanceSq >= radiusSq)
                return;

            float distance = math.sqrt(distanceSq);
            float weight = 1f - distance / radius;
            if (!neighbor.UseTangent)
            {
                avoidance += offset / distance * weight;
                return;
            }

            desiredDirection.y = 0f;
            float3 toTarget = math.normalizesafe(desiredDirection);
            float3 tangent = math.normalizesafe(new float3(-offset.z, 0f, offset.x));
            if (math.dot(tangent, toTarget) < 0f)
                tangent = -tangent;
            avoidance += tangent * weight;
        }
    }
}
