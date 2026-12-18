using Components;
using Unity.Mathematics;

namespace Systems.Movement
{
    internal static class ObstacleAvoidanceCalculator
    {
        private const int MaxStepsPerSide = 3;
        private const float SimilarDirection = 0.98f;
        private const float ComparableAlignment = 0.1f;
        private const float AlignmentEpsilon = 1e-6f;
        private const float MaxCrowdCorrection = 0.2f;
        private const float MinNormalSq = 1e-6f;
        private const int RequiredClearChecks = 2;

        public static bool Due(ref LocalObstacleAvoidance state, uint id, float dt, float interval)
        {
            if (!(dt > 0f) || !(interval > 0f) || !math.isfinite(interval))
                return false;

            // Zero is a fresh component. A negative deadline requests a check after standing up.
            if (state.CheckRemaining == 0f)
                state.CheckRemaining = interval * (math.hash(new uint2(id, 0)) / (float)uint.MaxValue);

            state.SideHoldRemaining = math.max(0f, state.SideHoldRemaining - dt);
            float remaining = state.CheckRemaining - dt;
            if (remaining > 0f)
            {
                state.CheckRemaining = remaining;
                return false;
            }

            // Preserve the schedule across frame boundaries, discard missed cycles.
            state.CheckRemaining = interval + remaining % interval;
            return true;
        }

        public static void Check(ref LocalObstacleAvoidance state, in ObstacleAvoidanceSettings settings,
            in MovementObstacleProbe probe, float3 position, float2 route, float2 forecast,
            float2 facing, float speed, float turnRate, float margin, float preference,
            float targetDistance = float.PositiveInfinity)
        {
            if (!settings.IsValid || !(turnRate > 0f) || !(speed > 0f) || math.lengthsq(route) < MinNormalSq)
                return;

            float turningDistance = speed / turnRate + speed * settings.CheckInterval + margin;
            float range = math.max(turningDistance, math.max(settings.MinDistance, speed * settings.LookAheadTime));
            if (!math.isfinite(range))
                return;

            bool blocked = probe.TryProbe(position, route, math.min(range, targetDistance),
                out float free, out float2 normal);
            if (!blocked && math.dot(route, forecast) < SimilarDirection)
                blocked = probe.TryProbe(position, forecast, math.min(turningDistance, targetDistance), out free, out normal);

            if (!blocked)
            {
                CheckReturn(ref state, probe, position, range, facing, route);
                return;
            }

            state.ClearChecks = 0;
            float normalSq = math.lengthsq(normal);
            normal = math.isfinite(normalSq) && normalSq > MinNormalSq
                ? normal * math.rsqrt(normalSq) : float2.zero;

            // Preserve the preferred side on symmetric approaches despite quaternion rounding.
            // Unbounded forecasts retain the original strict comparison in tight spaces.
            float tolerance = free < turningDistance
                ? (math.isfinite(targetDistance) ? AlignmentEpsilon : 0f)
                : ComparableAlignment;
            FindDirection(ref state, settings, probe, position, route, facing, normal,
                range, preference, tolerance);
        }

        private static void CheckReturn(ref LocalObstacleAvoidance state, in MovementObstacleProbe probe,
            float3 position, float range, float2 facing, float2 route)
        {
            if (state.Phase == ObstacleAvoidancePhase.None)
                return;
            if (state.Phase == ObstacleAvoidancePhase.Returning)
            {
                if (state.SideHoldRemaining <= 0f && math.dot(facing, route) >= SimilarDirection)
                {
                    float deadline = state.CheckRemaining;
                    state.ResetDirection();
                    state.CheckRemaining = deadline;
                }
                return;
            }

            if (++state.ClearChecks >= RequiredClearChecks)
            {
                state.Phase = ObstacleAvoidancePhase.Returning;
                return;
            }

            // One clear sample is insufficient. Do not follow a stale tangent into another wall.
            if (state.Phase == ObstacleAvoidancePhase.Avoiding &&
                probe.TryProbe(position, state.Direction, range, out _, out _))
                state.Phase = ObstacleAvoidancePhase.NoLocalDirection;
        }

        private static void FindDirection(ref LocalObstacleAvoidance state, in ObstacleAvoidanceSettings settings,
            in MovementObstacleProbe probe, float3 position, float2 route, float2 facing, float2 normal,
            float range, float preference, float tolerance)
        {
            sbyte first = state.Side != 0 ? state.Side : (sbyte)(preference < 0f ? -1 : 1);
            float step = math.max(settings.AngleStep, settings.MaxAngle / MaxStepsPerSide);
            float2 lateral = new float2(-route.y, route.x);
            // Once committed, exhaust this side before considering a reversal.
            for (int pass = 0; pass < (state.Side == 0 ? 1 : 2); pass++)
            {
                for (int i = 1; i <= MaxStepsPerSide; i++)
                {
                    float angle = math.min(settings.MaxAngle, i * step);
                    math.sincos(angle, out float sin, out float cos);
                    float bestAlignment = float.NegativeInfinity;
                    float2 best = default;
                    sbyte chosen = 0;
                    for (int j = 0; j < (state.Side == 0 ? 2 : 1); j++)
                    {
                        sbyte side = (sbyte)(pass + j == 0 ? first : -first);
                        float2 candidate = route * cos + lateral * (side * sin);
                        // Substitute a wall tangent for the outer ray, without adding a cast.
                        if (angle == settings.MaxAngle && math.any(normal != 0f))
                        {
                            float2 tangent = new float2(-normal.y, normal.x);
                            if (math.dot(tangent, lateral) * side < 0f)
                                tangent = -tangent;
                            // Lateral route correction can put the wall just outside the fan.
                            if (math.max(math.dot(tangent, route), math.dot(tangent, facing)) >= cos)
                                candidate = tangent;
                        }

                        float alignment = math.dot(candidate, facing);
                        // Prefer a smaller achievable heading change when clearance is tight.
                        if (chosen != 0 && alignment <= bestAlignment + tolerance)
                            continue;
                        if (probe.TryProbe(position, candidate, range, out _, out _))
                            continue;
                        chosen = side;
                        best = candidate;
                        bestAlignment = alignment;
                    }

                    if (chosen != 0)
                    {
                        if (state.Side != chosen)
                            state.SideHoldRemaining = settings.SideHoldTime;
                        state.Side = chosen;
                        state.Direction = best;
                        state.Phase = ObstacleAvoidancePhase.Avoiding;
                        return;
                    }
                    if (angle == settings.MaxAngle)
                        break;
                }
            }
            state.Phase = ObstacleAvoidancePhase.NoLocalDirection;
        }

        public static float2 Apply(in LocalObstacleAvoidance state, float2 direction, float2 crowd)
        {
            float2 outward = new float2(-direction.y, direction.x) * state.Side;
            float correction = math.clamp(math.dot(outward, crowd), 0f, MaxCrowdCorrection);
            return math.normalizesafe(direction + outward * correction, direction);
        }
    }
}
