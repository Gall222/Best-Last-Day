
using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Systems.Navigation;

namespace Systems.Zombie
{
    public static class ZombieTargetFinder
    {
        public static Entity FindNearest(
            float3 position,
            float searchRadius,
            in NativeParallelMultiHashMap<int2, CitizenGridEntry> grid,
            ref ComponentLookup<CitizenHealth> healthLookup,
            ref ComponentLookup<CitizenStateComponent> stateLookup)
        {
            if (searchRadius <= 0f)
                return Entity.Null;

            float searchRadiusSq = searchRadius * searchRadius;

            int2 minCell = (int2)math.floor(
                (position.xz - searchRadius) / CitizenSpatialGrid.CellSize
            );

            int2 maxCell = (int2)math.floor(
                (position.xz + searchRadius) / CitizenSpatialGrid.CellSize
            );

            Entity nearestTarget = Entity.Null;
            float nearestDistanceSq = searchRadiusSq;

            for (int x = minCell.x; x <= maxCell.x; x++)
            {
                for (int z = minCell.y; z <= maxCell.y; z++)
                {
                    int2 cell = new int2(x, z);

                    if (!grid.TryGetFirstValue(
                            cell,
                            out CitizenGridEntry entry,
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

                        if (distanceSq >= nearestDistanceSq)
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
    }
}
