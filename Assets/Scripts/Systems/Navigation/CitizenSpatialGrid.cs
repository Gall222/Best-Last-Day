using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Navigation
{
    public static class CitizenSpatialGrid
    {
        public static void Build(
            NativeArray<Entity> entities,
            NativeArray<LocalTransform> transforms,
            NativeArray<KnockdownTarget> knockdownTargets,
            in ComponentLookup<CitizenStateComponent> states,
            ref NativeParallelMultiHashMap<int2, NeighborGridEntry> grid)
        {
            for (int i = 0; i < transforms.Length; i++)
            {
                if (states[entities[i]].Value == CitizenState.Dead)
                    continue;

                // Falling, lying and rising citizens are passed tangentially.
                NeighborSpatialGrid.Add(ref grid, entities[i], transforms[i].Position,
                    knockdownTargets[i].State != BodyState.Standing);
            }
        }
    }
}
