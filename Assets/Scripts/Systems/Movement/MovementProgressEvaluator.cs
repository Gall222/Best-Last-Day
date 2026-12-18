using Components;
using Unity.Mathematics;

namespace Systems.Movement
{
    internal enum MotionObservation : byte
    {
        Skipped,
        Tracking,
        Resumed
    }

    internal static class MovementProgressEvaluator
    {
        private const float MaxLoopEfficiency = 0.5f;

        // Only request the progress axis when a short observation window closes.
        public static bool Accumulate(ref MovementProgress p, in MovementStepResult step,
            float2 start, float2 end, float dt, float speed, uint id, ObstacleAvoidancePhase avoidance,
            in MovementProgressSettings settings, float resumeDelay, out MotionObservation motion)
        {
            motion = MotionObservation.Skipped;
#if UNITY_EDITOR
            p.StepDirection = step.Direction;
            p.RequestedStep = step.Requested;
            p.ActualStep = step.Actual;
            if (step.Fraction >= 0f)
            {
                p.HitFraction = step.Fraction;
                p.HitNormal = step.Normal;
            }
            if (math.isfinite(step.Distance))
                p.ContactDistance = step.Distance;
#endif
            if (dt <= 0f || speed <= 0f)
                return false;

            // Grant one finite turn allowance. Repeated pivots cannot renew it without real movement.
            if (step.PivotTime > 0f)
            {
                if (p.PivotRemaining == 0f)
                    p.PivotRemaining = step.PivotTime;
                if (p.PivotRemaining > 0f)
                {
                    float exempt = math.min(dt, p.PivotRemaining);
                    p.PivotRemaining -= exempt;
                    if (p.PivotRemaining <= 0f)
                        p.PivotRemaining = -1f;
                    dt -= exempt;
                    if (dt <= 0f)
                        return false;
                }
            }

            motion = ObserveMotion(ref p, start, end, dt, speed * settings.MinProgressSpeedRatio, resumeDelay);
            if (p.Blocked != 0 && avoidance == ObstacleAvoidancePhase.Escaping)
                p.Blocked = 0;
            if (p.SampleTime == 0f)
                p.SamplePosition = start;
            if (p.AnchorTime == 0f && p.LoopSuspicion == 0)
                p.AnchorPosition = start;
            p.SampleTime += dt;
            p.AnchorTime += dt;
            p.RequestedDistance += step.Requested;
            p.ActualDistance += step.Actual;
            p.AnchorTravelDistance += step.Actual;
            if (step.FailedCheck && p.FailedLocalChecks < byte.MaxValue)
                p.FailedLocalChecks++;

            // Stagger the first sample without crediting any unobserved time.
            float interval = settings.ProgressCheckInterval;
            if (p.SampleTime == p.AnchorTime && p.LoopSuspicion == 0)
                interval *= 1f - math.hash(new uint2(id, 1)) / (float)uint.MaxValue;
            return p.SampleTime >= interval;
        }

        // Supply a unit axis for longitudinal progress, or zero when there is no preferred axis.
        public static void EvaluateWindow(ref MovementProgress p, float2 end, float2 axis,
            float speed, ObstacleAvoidancePhase avoidance, in MovementProgressSettings settings)
        {
            float2 delta = end - p.SamplePosition;
            float minimum = speed * p.SampleTime * settings.MinProgressSpeedRatio;
            bool limited = p.RequestedDistance > 0f &&
                           p.ActualDistance < p.RequestedDistance * settings.MinProgressSpeedRatio;
            bool waiting = avoidance == ObstacleAvoidancePhase.NoLocalDirection;
            float displacement = math.length(delta);
            bool stationary = (limited || p.ActualDistance < minimum) && displacement < minimum;
            bool previousFailure = p.BlockedTime > 0f;
            if (stationary && (!waiting || p.FailedLocalChecks >= 2))
            {
                p.BlockedTime += p.SampleTime;
                if (previousFailure && p.BlockedTime >= settings.BlockedDuration)
                    p.Blocked = 1;
            }
            else if (!stationary)
            {
                bool forward = math.dot(delta, axis) >= minimum;
                bool detour = avoidance == ObstacleAvoidancePhase.Avoiding ||
                              avoidance == ObstacleAvoidancePhase.Returning;
                p.BlockedTime = forward || (detour && displacement >= minimum)
                    ? 0f : math.max(0f, p.BlockedTime - p.SampleTime);
                if (displacement >= minimum && p.StationaryTime == 0f)
                    p.PivotRemaining = 0f;
                p.FailedLocalChecks = 0;
            }

            p.SampleTime = p.RequestedDistance = p.ActualDistance = 0f;
            if (p.AnchorTime < settings.BlockedDuration)
                return;

            // A long wall can give zero longitudinal gain but substantial net displacement.
            float2 travel = end - p.AnchorPosition;
            float threshold = speed * p.AnchorTime * settings.MinProgressSpeedRatio;
            // Allow for the staggered sample boundary when a loop does not end exactly at the anchor.
            float tolerance = math.min(speed * settings.ProgressCheckInterval,
                p.AnchorTravelDistance * settings.MinProgressSpeedRatio);
            bool circling = p.AnchorTravelDistance >= threshold &&
                            math.dot(travel, axis) < threshold &&
                            math.length(travel) < math.min(p.AnchorTravelDistance * MaxLoopEfficiency,
                                p.AnchorTravelDistance * settings.MinProgressSpeedRatio + tolerance);
            if (circling && p.LoopSuspicion != 0)
                p.Blocked = 1;
            p.LoopSuspicion = (byte)(circling ? 1 : 0);
            p.AnchorTime = p.AnchorTravelDistance = 0f;
        }

        private static MotionObservation ObserveMotion(ref MovementProgress p, float2 start, float2 end,
            float dt, float minimumSpeed, float resumeDelay)
        {
            bool continuing = p.MovingTime > 0f;
            if (!continuing)
                p.MotionOrigin = start;
            if (math.distance(end, start) >= minimumSpeed * dt)
                p.MovingTime += dt;
            else
                p.MovingTime = 0f;

            if (continuing && p.MovingTime >= resumeDelay)
            {
                if (math.distance(end, p.MotionOrigin) >= minimumSpeed * resumeDelay)
                {
                    p.StationaryTime = 0f;
                    p.PivotRemaining = 0f;
                    p.MovingTime = 0f;
                    return MotionObservation.Resumed;
                }
                p.MovingTime = 0f;
            }
            if (p.StationaryTime > 0f || p.MovingTime == 0f)
                p.StationaryTime += dt;
            return MotionObservation.Tracking;
        }
    }
}
