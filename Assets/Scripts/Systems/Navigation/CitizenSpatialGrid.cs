using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Navigation
{
    public static class CitizenSpatialGrid
    {
        public static float Build(
            NativeArray<Entity> entities,
            NativeArray<LocalTransform> transforms,
            NativeArray<KnockdownTarget> knockdownTargets,
            in ComponentLookup<CitizenStateComponent> states,
            in ComponentLookup<CharacterBody> profiles,
            ref NativeParallelMultiHashMap<int2, NeighborGridEntry> grid)
        {
            float largest = 0f;
            for (int i = 0; i < transforms.Length; i++)
            {
                if (states[entities[i]].Value == CitizenState.Dead)
                    continue;

                // Falling, lying and rising citizens are passed tangentially.
                float radius = profiles.GetRefRO(entities[i]).ValueRO.WorldCollisionRadius(transforms[i].Scale);
                largest = math.max(largest, radius);
                NeighborSpatialGrid.Add(ref grid, entities[i], transforms[i].Position,
                    knockdownTargets[i].State != BodyState.Standing, radius);
            }
            return largest;
        }
    }
}
