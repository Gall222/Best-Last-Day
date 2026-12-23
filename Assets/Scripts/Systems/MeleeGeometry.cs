using Systems.Movement;
using Unity.Mathematics;

namespace Systems
{
    internal static class MeleeGeometry
    {
        internal const float FacingThreshold = 0.95f;

        // Navigation steered to the preceding sample. Allow continuous mouse movement
        // while the current aim is still within the accepted sector.
        internal static bool CaughtUp(float3 facing, float3 previous, float alignment)
        {
            const float aligned = .9999f;
            return math.dot(facing, previous) >= aligned || alignment >= aligned;
        }

        internal static bool ClearSector(float3 origin, float3 facing, float2 offset,
            in MovementObstacleProbe probe)
        {
            float distance = math.length(offset);
            if (distance < math.EPSILON) return false;
            float2 direction = offset / distance;
            return math.dot(facing.xz, direction) >= FacingThreshold &&
                   !probe.TryProbe(origin, direction, distance, out _, out _);
        }
    }
}
