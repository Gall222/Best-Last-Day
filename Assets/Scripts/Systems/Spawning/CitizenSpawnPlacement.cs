using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Spawning
{
    public static class CitizenSpawnPlacement
    {
        private const float MinSpawnDistance = 1.8f;
        private const float SpawnRadius = 1.5f;
        private const int MaxPlacementAttempts = 50;

        public static bool TryFindPosition(
            NativeArray<Entity> walkPointEntities,
            NativeArray<WalkPoint> walkPoints,
            NativeList<float3> occupiedPositions,
            ref Random random,
            out float3 spawnPosition,
            out Entity startPoint)
        {
            spawnPosition = float3.zero;
            startPoint = Entity.Null;

            float minDistanceSq = MinSpawnDistance * MinSpawnDistance;

            for (int attempt = 0; attempt < MaxPlacementAttempts; attempt++)
            {
                int pointIndex = random.NextInt(0, walkPoints.Length);

                float3 pointPosition = walkPoints[pointIndex].Position;

                float angle = random.NextFloat(0f, math.PI * 2f);
                float radius = math.sqrt(random.NextFloat()) * SpawnRadius;

                float3 candidatePosition = pointPosition + new float3(
                    math.cos(angle) * radius,
                    0f,
                    math.sin(angle) * radius
                );

                bool isFree = true;

                for (int i = 0; i < occupiedPositions.Length; i++)
                {
                    float3 delta = candidatePosition - occupiedPositions[i];
                    delta.y = 0f;

                    if (math.lengthsq(delta) < minDistanceSq)
                    {
                        isFree = false;
                        break;
                    }
                }

                if (!isFree)
                    continue;

                spawnPosition = candidatePosition;
                startPoint = walkPointEntities[pointIndex];

                return true;
            }

            return false;
        }
    }
}