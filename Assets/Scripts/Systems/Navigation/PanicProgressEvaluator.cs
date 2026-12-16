using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    internal static class PanicProgressEvaluator
    {
        private const float MaxLoopEfficiency = 0.5f;

        public static void Observe(ref CitizenPanicProgress p, in CitizenStepResult step,
            float2 start, float2 end, float dt, float speed, uint id, ObstacleAvoidancePhase avoidance,
            in CitizenPanicNavigation route, in CitizenPanicConfig config, in ComponentLookup<PanicPoint> points)
        {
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
                return;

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
                        return;
                }
            }

            ObserveMotion(ref p, start, end, dt, speed, config);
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
            float interval = config.ProgressCheckInterval;
            if (p.SampleTime == p.AnchorTime && p.LoopSuspicion == 0)
                interval *= 1f - math.hash(new uint2(id, 1)) / (float)uint.MaxValue;
            if (p.SampleTime < interval)
                return;

            float2 axis = Axis(route, points);
            float2 delta = end - p.SamplePosition;
            float minimum = speed * p.SampleTime * config.MinProgressSpeedRatio;
            bool limited = p.RequestedDistance > 0f &&
                           p.ActualDistance < p.RequestedDistance * config.MinProgressSpeedRatio;
            bool waiting = avoidance == ObstacleAvoidancePhase.NoLocalDirection;
            float displacement = math.length(delta);
            bool stationary = (limited || p.ActualDistance < minimum) && displacement < minimum;
            bool previousFailure = p.BlockedTime > 0f;
            if (stationary && (!waiting || p.FailedLocalChecks >= 2))
            {
                p.BlockedTime += p.SampleTime;
                if (previousFailure && p.BlockedTime >= config.BlockedDuration)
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
            if (p.AnchorTime < config.BlockedDuration)
                return;

            // A long wall can give zero longitudinal gain but substantial net displacement.
            float2 travel = end - p.AnchorPosition;
            float threshold = speed * p.AnchorTime * config.MinProgressSpeedRatio;
            // Allow for the staggered sample boundary when a loop does not end exactly at the anchor.
            float tolerance = math.min(speed * config.ProgressCheckInterval,
                p.AnchorTravelDistance * config.MinProgressSpeedRatio);
            bool circling = p.AnchorTravelDistance >= threshold &&
                            math.dot(travel, axis) < threshold &&
                            math.length(travel) < math.min(p.AnchorTravelDistance * MaxLoopEfficiency,
                                p.AnchorTravelDistance * config.MinProgressSpeedRatio + tolerance);
            if (circling && p.LoopSuspicion != 0)
                p.Blocked = 1;
            p.LoopSuspicion = (byte)(circling ? 1 : 0);
            p.AnchorTime = p.AnchorTravelDistance = 0f;
        }

        private static void ObserveMotion(ref CitizenPanicProgress p, float2 start, float2 end,
            float dt, float speed, in CitizenPanicConfig config)
        {
            float minimumSpeed = speed * config.MinProgressSpeedRatio;
            bool continuing = p.MovingTime > 0f;
            if (!continuing)
                p.MotionOrigin = start;
            if (math.distance(end, start) >= minimumSpeed * dt)
                p.MovingTime += dt;
            else
                p.MovingTime = 0f;

            if (continuing && p.MovingTime >= config.PanicMovementResumeDelay)
            {
                if (math.distance(end, p.MotionOrigin) >= minimumSpeed * config.PanicMovementResumeDelay)
                {
                    p.StationaryTime = 0f;
                    p.ShowTerrified = 0;
                    p.PivotRemaining = 0f;
                    p.MovingTime = 0f;
                    return;
                }
                p.MovingTime = 0f;
            }
            if (p.StationaryTime > 0f || p.MovingTime == 0f)
                p.StationaryTime += dt;
            if (p.StationaryTime >= config.PanicStationaryAnimationDelay)
                p.ShowTerrified = 1;
        }

        private static float2 Axis(in CitizenPanicNavigation route, in ComponentLookup<PanicPoint> points)
        {
            bool turning = route.Phase == PanicRoutePhase.Turning;
            Entity from = turning ? route.ToNode : route.FromNode;
            Entity to = turning ? route.NextNode : route.ToNode;
            return from != Entity.Null && points.TryGetComponent(from, out var a) &&
                points.TryGetComponent(to, out var b) ? math.normalizesafe(b.Position.xz - a.Position.xz) : default;
        }
    }
}
