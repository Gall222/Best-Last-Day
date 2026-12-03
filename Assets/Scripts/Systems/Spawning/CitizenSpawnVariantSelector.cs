using Components;
using Unity.Collections;
using Unity.Mathematics;

namespace Systems.Spawning
{
    public static class CitizenSpawnVariantSelector
    {
        public static int Select(
            NativeArray<CitizenVisualVariantElement> variants,
            ref Random random)
        {
            int totalWeight = 0;

            for (int i = 0; i < variants.Length; i++)
            {
                totalWeight += math.max(1, variants[i].Weight);
            }

            if (totalWeight <= 0)
                return -1;

            int value = random.NextInt(0, totalWeight);

            for (int i = 0; i < variants.Length; i++)
            {
                value -= math.max(1, variants[i].Weight);

                if (value < 0)
                    return variants[i].VariantId;
            }

            return -1;
        }
    }
}