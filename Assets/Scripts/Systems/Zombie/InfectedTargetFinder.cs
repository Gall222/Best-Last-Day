
using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Systems.Navigation;

namespace Systems.Zombie
{
    public static class InfectedTargetFinder
    {
        internal static Entity FindNearest(
            Entity viewer,
            float3 position,
            float searchRadius,
            in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid,
            ref ComponentLookup<CitizenHealth> healthLookup,
            ref ComponentLookup<CitizenStateComponent> stateLookup,
            in LineOfSight sight,
            in DynamicBuffer<InfectedTargetExclusion> exclusions)
        {
            if (searchRadius <= 0f)
                return Entity.Null;

            float searchRadiusSq = searchRadius * searchRadius;

            int2 minCell = NeighborSpatialGrid.GetCell(position.xz - searchRadius);
            int2 maxCell = NeighborSpatialGrid.GetCell(position.xz + searchRadius);

            Entity nearestTarget = Entity.Null;
            float nearestDistanceSq = searchRadiusSq;

            for (int x = minCell.x; x <= maxCell.x; x++)
            {
                for (int z = minCell.y; z <= maxCell.y; z++)
                {
                    int2 cell = new int2(x, z);

                    if (!grid.TryGetFirstValue(
                            cell,
                            out NeighborGridEntry entry,
                            out var iterator))
                    {
                        continue;
                    }

                    do
                    {
                        Entity candidate = entry.Entity;

                        if (!healthLookup.HasComponent(candidate) ||
                            !stateLookup.HasComponent(candidate))
                        {
                            continue;
                        }

                        if (healthLookup[candidate].Current <= 0f ||
                            stateLookup[candidate].Value == CitizenState.Dead)
                        {
                            continue;
                        }

                        float distanceSq = math.distancesq(
                            position.xz,
                            entry.Position.xz
                        );

                        if (distanceSq >= nearestDistanceSq || IsExcluded(candidate, exclusions) ||
                            !sight.Visible(viewer, candidate))
                            continue;

                        nearestDistanceSq = distanceSq;
                        nearestTarget = candidate;

                    } while (grid.TryGetNextValue(
                        out entry,
                        ref iterator
                    ));
                }
            }

            return nearestTarget;
        }

        internal static bool IsExcluded(Entity candidate, in DynamicBuffer<InfectedTargetExclusion> exclusions)
        {
            for (int i = 0; i < exclusions.Length; i++)
                if (exclusions[i].Victim == candidate)
                    return true;
            return false;
        }
    }
}
