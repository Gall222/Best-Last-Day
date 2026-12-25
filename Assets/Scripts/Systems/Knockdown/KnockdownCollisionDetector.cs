using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Knockdown
{
    public static class KnockdownCollisionDetector
    {
        public static void Detect(
            EntityQuery citizenQuery,
            ref NativeParallelMultiHashMap<int2, Entity> grid,
            ComponentLookup<KnockdownSource> sourceLookup,
            ComponentLookup<KnockdownTarget> targetLookup,
            ComponentLookup<CitizenStateComponent> stateLookup,
            ComponentLookup<LocalTransform> transformLookup,
            in ComponentLookup<CharacterBody> bodies, float largest,
            ComponentLookup<ZombieTag> zombieLookup,
            float stepTime,
            in KnockdownConfig config,
            DynamicBuffer<KnockdownEvent> events)
        {
            using var entities = citizenQuery.ToEntityArray(Allocator.Temp);

            foreach (Entity entityA in entities)
            {
                var sourceA = sourceLookup[entityA];
                var targetA = targetLookup[entityA];

                if (targetA.State != BodyState.Standing || sourceA.HasPreviousPosition == 0)
                    continue;

                float3 positionA3 = transformLookup[entityA].Position;

                float2 positionA = new float2(
                    positionA3.x,
                    positionA3.z
                );

                int2 cellA = KnockdownSpatialGrid.GetCell(positionA3);
                float radiusA = bodies.GetRefRO(entityA).ValueRO.WorldCollisionRadius(transformLookup[entityA].Scale);
                float reach = radiusA + largest;
                int2 min = cellA - 1, max = cellA + 1;
                if (reach > KnockdownSpatialGrid.CellSize)
                {
                    min = KnockdownSpatialGrid.GetCell(positionA3 - reach);
                    max = KnockdownSpatialGrid.GetCell(positionA3 + reach);
                }

                for (int x = min.x; x <= max.x; x++)
                {
                    for (int z = min.y; z <= max.y; z++)
                    {
                        int2 neighborCell = new int2(x, z);

                        if (!grid.TryGetFirstValue(
                                neighborCell,
                                out Entity entityB,
                                out NativeParallelMultiHashMapIterator<int2> iterator))
                        {
                            continue;
                        }

                        do
                        {
                            // Каждую пару проверяем только один раз.
                            if (entityA.Index >= entityB.Index)
                                continue;

                            var sourceB = sourceLookup[entityB];
                            var targetB = targetLookup[entityB];

                            float3 positionB3 =
                                transformLookup[entityB].Position;

                            float2 positionB = new float2(
                                positionB3.x,
                                positionB3.z
                            );

                            float radiusB = bodies.GetRefRO(entityB).ValueRO.WorldCollisionRadius(transformLookup[entityB].Scale);

                            if (!KnockdownCollisionCalculator.IsOverlapping(
                                    positionA,
                                    positionB,
                                    radiusA,
                                    radiusB))
                            {
                                continue;
                            }

                            if (targetB.State != BodyState.Standing ||
                                !KnockdownCollisionCalculator.TryImpact(sourceA, sourceB, positionA, positionB,
                                    radiusA + radiusB, stepTime, config.MinImpactSpeed, out bool fromA, out bool fromB))
                                continue;

                            var stateA = stateLookup[entityA].Value;
                            var stateB = stateLookup[entityB].Value;
                            if (stateA == CitizenState.Dead || stateB == CitizenState.Dead)
                                continue;

                            KnockdownCollisionProcessor.ProcessPair(
                                entityA,
                                entityB,
                                sourceA,
                                sourceB,
                                ref targetA,
                                ref targetB,
                                stateA,
                                stateB,
                                fromA,
                                fromB,
                                zombieLookup.HasComponent(entityA),
                                zombieLookup.HasComponent(entityB),
                                config,
                                events
                            );

                            // Сохраняем изменения cooldown.
                            targetLookup[entityA] = targetA;
                            targetLookup[entityB] = targetB;

                        } while (grid.TryGetNextValue(
                                     out entityB,
                                     ref iterator
                                 ));
                    }
                }
            }
        }
    }
}
