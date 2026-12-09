using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Spawning
{
    public static class CitizenNavigationFactory
    {
        private const float MaxLateralOffset = 0.4f;

        public static CitizenNavigation Create(
            Entity startPoint,
            float3 spawnPosition,
            int index,
            ref Random random)
        {
            return new CitizenNavigation
            {
                CurrentPoint = startPoint,
                TargetPosition = spawnPosition,

                LateralOffset = random.NextFloat(
                    -MaxLateralOffset,
                    MaxLateralOffset
                ),

                Random = Random.CreateFromIndex((uint)(index + 1000)),
                RouteEnded = 0,
                PanicTargetSet = 0
            };
        }
    }
}
