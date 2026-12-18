using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    internal static class WalkingRouteRecovery
    {
        private const float ExclusionDuration = 8f;
        private const float RetryInterval = 1f;
        private const float RetrySpread = 0.5f;
        private const float IdleDelay = 2f;

        private static void TickSlot(ref Entity point, ref float remaining, float dt, ref CitizenRoutePlanner planner)
        {
            if (point == Entity.Null)
                return;
            remaining -= dt;
            if (remaining <= 0f || !planner.Valid(point))
            {
                point = Entity.Null;
                remaining = 0f;
            }
        }

        public static void Tick(ref WalkingRecovery r, float dt, ref CitizenRoutePlanner planner)
        {
            TickSlot(ref r.FailedPointA, ref r.RemainingA, dt, ref planner);
            TickSlot(ref r.FailedPointB, ref r.RemainingB, dt, ref planner);
            r.RetryRemaining = math.max(0f, r.RetryRemaining - dt);
        }

        private static bool Exclude(ref WalkingRecovery r, Entity point)
        {
            if (r.Excludes(point))
                return true;
            if (r.FailedPointA == Entity.Null)
            {
                r.FailedPointA = point;
                r.RemainingA = ExclusionDuration;
            }
            else if (r.FailedPointB == Entity.Null)
            {
                r.FailedPointB = point;
                r.RemainingB = ExclusionDuration;
            }
            else
                return false;
            return true;
        }

        // Only called for standing walkers. A false result consumes this update without a movement query.
        public static bool CanMove(ref CitizenNavigation nav, ref MovementProgress sample,
            ref LocalObstacleAvoidance local, ref CitizenRoutePlanner planner, float3 position,
            Entity agent, bool entering)
        {
            ref var r = ref nav.Recovery;
            if (nav.RouteEnded != 0)
                return false;
            if (r.WaitingForRoute != WalkRouteWait.None && r.RetryRemaining > 0f)
                return false;

            if (r.WaitingForRoute == WalkRouteWait.None || r.WaitingForRoute == WalkRouteWait.Neighbours)
            {
                if (!planner.Valid(nav.CurrentPoint) || !math.all(math.isfinite(nav.TargetPosition)))
                    r.WaitingForRoute = WalkRouteWait.Restore;
                else if (CitizenRoutePlanner.Arrived(position, nav.TargetPosition))
                {
                    var exit = planner.Advance(ref nav);
                    if (exit == WalkExit.End)
                    {
                        nav.RouteEnded = 1;
                        r.WaitingForRoute = WalkRouteWait.None;
                        return false;
                    }
                    if (exit == WalkExit.Selected)
                    {
                        sample.ResetWindows();
                        if (!entering)
                            local.ResetDirection();
                        return false;
                    }
                    r.WaitingForRoute = exit == WalkExit.Excluded ? WalkRouteWait.Neighbours : WalkRouteWait.Restore;
                }
                else
                {
                    r.WaitingForRoute = WalkRouteWait.None;
                    if (sample.Blocked == 0)
                        return true;
                    if (sample.StationaryTime >= IdleDelay)
                        r.ShowIdle = 1;
                    if (local.Phase == ObstacleAvoidancePhase.Escaping || r.RetryRemaining > 0f)
                        return true;
                    r.WaitingForRoute = WalkRouteWait.PendingExclusion;
                }
            }

            // Keep the third failure in CurrentPoint until a slot expires. Never evict an active exclusion.
            if (r.WaitingForRoute == WalkRouteWait.PendingExclusion &&
                (!planner.Valid(nav.CurrentPoint) || Exclude(ref r, nav.CurrentPoint)))
                r.WaitingForRoute = WalkRouteWait.Alternative;

            sample.ResetWindows();
            local.ResetDirection();
            if ((r.WaitingForRoute == WalkRouteWait.Alternative || r.WaitingForRoute == WalkRouteWait.Restore) &&
                planner.Join(ref nav, position, r.WaitingForRoute == WalkRouteWait.Alternative))
            {
                r.RetryRemaining = RetryInterval;
                return true;
            }

            r.ShowIdle = 1;
            sample.MovingTime = 0f;
            r.RetryRemaining = RetryInterval + RetrySpread *
                (math.hash(new uint2((uint)agent.Index, (uint)agent.Version)) / (float)uint.MaxValue);
            return false;
        }
    }
}