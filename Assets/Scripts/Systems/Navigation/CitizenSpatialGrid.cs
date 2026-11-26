using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Navigation
{
    public struct CitizenGridEntry
    {
        public Entity Entity;
        public float3 Position;
        public BodyState BodyState;
    }

    public static class CitizenSpatialGrid
    {
        // Размер ячейки пространственной сетки.
        public const float CellSize = 1.5f;

        public static void Build(
            NativeArray<Entity> entities,
            NativeArray<LocalTransform> transforms,
            NativeArray<KnockdownTarget> knockdownTargets,
            ref NativeParallelMultiHashMap<int2, CitizenGridEntry> grid)
        {
            for (int i = 0; i < transforms.Length; i++)
            {
                float3 position = transforms[i].Position;

                int2 cell = (int2)math.floor(
                    position.xz / CellSize
                );

                grid.Add(cell, new CitizenGridEntry
                {
                    Entity = entities[i],
                    Position = position,
                    BodyState = knockdownTargets[i].State
                });
            }
        }
    }
}