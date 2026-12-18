using Unity.Mathematics;

namespace Systems.Movement
{
    internal static class MovementSteering
    {
        private const float OppositeDot = -0.99f;

        internal static float3 Steer(quaternion rotation, float3 desired, float maxAngle, float preference)
        {
            float3 facing = math.forward(rotation);
            facing.y = 0f;
            facing = math.normalizesafe(facing, math.forward());
            float dot = math.dot(facing, desired);
            float angle = math.atan2(math.cross(facing, desired).y, dot);
            // Near 180 degrees the cross product can change sign from rounding alone.
            if (dot < OppositeDot)
                angle = preference < 0f ? math.abs(angle) : -math.abs(angle);
            if (math.abs(angle) <= maxAngle)
                return desired;
            return math.mul(quaternion.RotateY(math.clamp(angle, -maxAngle, maxAngle)), facing);
        }
    }
}
