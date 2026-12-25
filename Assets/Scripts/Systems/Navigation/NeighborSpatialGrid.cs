using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    public struct NeighborGridEntry
    {
        public Entity Entity;
        public float3 Position;
        public bool UseTangent;
        public float CollisionRadius;
    }

    public static class NeighborSpatialGrid
    {
        public const float CellSize = 1.5f;

        public static int2 GetCell(float2 position, float cellSize = CellSize) => (int2)math.floor(position / cellSize);

        public static void Add(ref NativeParallelMultiHashMap<int2, NeighborGridEntry> grid,
            Entity entity, float3 position, bool useTangent, float collisionRadius)
        {
            grid.Add(GetCell(position.xz), new NeighborGridEntry
            {
                Entity = entity,
                Position = position,
                CollisionRadius = collisionRadius,
                UseTangent = useTangent
            });
        }
    }
}
