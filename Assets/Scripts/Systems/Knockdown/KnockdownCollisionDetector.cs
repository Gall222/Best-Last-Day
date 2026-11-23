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
            ComponentLookup<ZombieTag> zombieLookup,
            in KnockdownConfig config,
            DynamicBuffer<KnockdownEvent> events)
        {
            using var entities = citizenQuery.ToEntityArray(Allocator.Temp);

            foreach (Entity entityA in entities)
            {
                var sourceA = sourceLookup[entityA];
                var targetA = targetLookup[entityA];

                float3 positionA3 = transformLookup[entityA].Position;

                float2 positionA = new float2(
                    positionA3.x,
                    positionA3.z
                );

                int2 cellA = KnockdownSpatialGrid.GetCell(positionA3);

                for (int x = -1; x <= 1; x++)
                {
                    for (int z = -1; z <= 1; z++)
                    {
                        int2 neighborCell = cellA + new int2(x, z);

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

                            float radiusA = math.max(
                                sourceA.Radius,
                                targetA.Radius
                            );

                            float radiusB = math.max(
                                sourceB.Radius,
                                targetB.Radius
                            );

                            if (!KnockdownCollisionCalculator.IsOverlapping(
                                    positionA,
                                    positionB,
                                    radiusA,
                                    radiusB))
                            {
                                continue;
                            }

                            var stateA = stateLookup[entityA].Value;
                            var stateB = stateLookup[entityB].Value;

                            bool zombieA =
                                zombieLookup.HasComponent(entityA);

                            bool zombieB =
                                zombieLookup.HasComponent(entityB);

                            if (!KnockdownCollisionCalculator.CanCauseKnockdown(
                                    stateA,
                                    stateB,
                                    zombieA,
                                    zombieB))
                            {
                                continue;
                            }

                            KnockdownCollisionProcessor.ProcessPair(
                                entityA,
                                entityB,
                                sourceA,
                                sourceB,
                                ref targetA,
                                ref targetB,
                                stateA,
                                stateB,
                                zombieA,
                                zombieB,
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
