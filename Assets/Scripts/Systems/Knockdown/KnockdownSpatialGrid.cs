using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Knockdown
{
    public static class KnockdownSpatialGrid
    {
        public const float CellSize = 2f;

        public static int2 GetCell(float3 position)
        {
            return (int2)math.floor(
                new float2(position.x, position.z) / CellSize
            );
        }

        public static void Build(
            EntityQuery citizenQuery,
            ref NativeParallelMultiHashMap<int2, Entity> grid)
        {
            using var entities = citizenQuery.ToEntityArray(Allocator.Temp);
            using var transforms = citizenQuery.ToComponentDataArray<LocalTransform>(
                Allocator.Temp
            );

            for (int i = 0; i < entities.Length; i++)
            {
                int2 cell = GetCell(transforms[i].Position);
                grid.Add(cell, entities[i]);
            }
        }
    }
}