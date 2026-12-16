using Components;
using Unity.Mathematics;

namespace Systems.Movement
{
    internal static class ObstacleEscapeCalculator
    {
        internal const int AttemptLimit = 2;
        private const int RearSteps = 3;
        private const float Clearance = 2f * MovementObstacleProbe.Radius;
        private const float Similar = 0.98f;
        private const float FacingWeight = 0.5f;
        private const float FailedDirectionPenalty = 3f;
        private const float CrowdWeight = 0.2f;

        public static void Tick(ref CitizenObstacleAvoidance state, float dt)
        {
            state.EscapeCooldown = math.max(0f, state.EscapeCooldown - dt);
            if (state.Phase == ObstacleAvoidancePhase.Escaping)
                state.EscapeRemaining = math.max(0f, state.EscapeRemaining - dt);
        }

        // Called only on a scheduled obstacle check. Keep steering until the short leg
        // is complete or no longer safe. Return to the usual two-sample check afterwards.
        public static bool Continue(ref CitizenObstacleAvoidance state, float3 position,
            float2 route, in MovementObstacleProbe probe, float speed, float interval)
        {
            if (state.Phase != ObstacleAvoidancePhase.Escaping)
                return false;

            float2 offset = position.xz - state.EscapeOrigin;
            float distance = math.length(offset);
            if (distance >= Clearance && math.dot(offset, route) > -distance * Similar)
            {
                state.Phase = ObstacleAvoidancePhase.Avoiding;
                state.ClearChecks = 0;
                return false;
            }

            if (state.EscapeRemaining > 0f)
            {
                float range = math.max(MovementObstacleProbe.Radius, speed * interval);
                if (!probe.TryProbe(position, state.Direction, range, out float free, out _) || free == 0f)
                    return true;
            }

            state.Phase = ObstacleAvoidancePhase.NoLocalDirection;
            state.ClearChecks = 0;
            return false;
        }

        public static void Search(ref CitizenObstacleAvoidance state, in MovementObstacleProbe probe,
            float3 position, float2 route, float2 facing, float preference, float speed,
            in CitizenPanicConfig config, in MovementObstacleProbe.Contacts contacts, float2 crowd = default)
        {
            var settings = config.Obstacles;
            float range = math.max(Clearance, MovementObstacleProbe.Radius + speed * settings.CheckInterval);
            int first = state.Side != 0 ? state.Side : preference < 0f ? -1 : 1;
            float2 lateral = new float2(-route.y, route.x);
            float2 best = default;
            float score = float.NegativeInfinity;
            bool exhausted = state.EscapeAttempts >= AttemptLimit;
            byte open = 0;
            sbyte side = 0;

            // Two short side rays, up to two rear pairs and a single opposite ray.
            float increment = math.max(settings.AngleStep, (math.PI - settings.MaxAngle) / RearSteps);
            for (int i = 0; i <= RearSteps; i++)
            {
                float angle = i == RearSteps ? math.PI : math.min(math.PI, settings.MaxAngle + i * increment);
                bool opposite = angle >= math.PI - 1e-5f;
                math.sincos(angle, out float sin, out float cos);
                for (int j = 0; j < (opposite ? 1 : 2); j++)
                {
                    int sign = j == 0 ? first : -first;
                    float2 candidate = opposite ? -route : route * cos + lateral * (sign * sin);
                    float3 direction = new float3(candidate.x, 0f, candidate.y);
                    if (!probe.ClearRelease(position, direction, range, contacts))
                        continue;

                    int bit = 2 * i + (opposite || sign > 0 ? 0 : 1);
                    open |= (byte)(1 << bit);
                    if (exhausted && (state.OpenDirections & (1 << bit)) != 0)
                        continue;
                    // Crowd pressure breaks ties without bending the physically checked escape ray.
                    float value = math.dot(route, candidate) + FacingWeight * math.dot(facing, candidate) +
                                  CrowdWeight * math.dot(crowd, candidate);
                    if (state.EscapeAttempts != 0 && math.dot(candidate, state.LastEscape) >= Similar)
                        value -= FailedDirectionPenalty;
                    if (value <= score)
                        continue;
                    score = value;
                    best = candidate;
                    side = (sbyte)sign;
                }
                if (opposite)
                    break;
            }

            // At the limit only a newly passable direction permits another attempt.
            bool opened = (open & ~state.OpenDirections) != 0;
            state.OpenDirections = open;
            state.EscapeCooldown = exhausted ? config.BlockedDuration : config.ProgressCheckInterval;
            if (exhausted && !opened)
                return;
            if (state.EscapeAttempts == 0)
                state.EscapeOrigin = position.xz;
            if (!exhausted)
                state.EscapeAttempts++;
            if (open == 0)
                return;

            state.Side = side;
            state.Direction = state.LastEscape = best;
            state.Phase = ObstacleAvoidancePhase.Escaping;
            state.ClearChecks = 0;
            float angleToTurn = math.acos(math.clamp(math.dot(facing, best), -1f, 1f));
            state.EscapeRemaining = angleToTurn / config.PanicMaxTurnRadiansPerSecond +
                                    range / speed + config.ProgressCheckInterval;
        }

        public static void ConfirmProgress(ref CitizenObstacleAvoidance state, float2 position)
        {
            if (state.EscapeAttempts == 0 || (state.Phase != ObstacleAvoidancePhase.Returning &&
                state.Phase != ObstacleAvoidancePhase.None) ||
                math.distance(position, state.EscapeOrigin) < Clearance)
                return;
            state.EscapeAttempts = state.OpenDirections = 0;
            state.LastEscape = default;
            state.EscapeCooldown = 0f;
        }
    }
}
