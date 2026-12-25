using Components;
using Systems.Movement;
using Unity.Mathematics;
using Unity.Physics;

namespace Systems
{
    internal static class EntranceAccess
    {
        private const float FacingDot = 0.95f;
        // Allow for float precision after transforming world coordinates.
        private const float ThresholdTolerance = 0.0001f;

        public static bool InReach(in BuildingEntrance entrance, float3 position, float range)
        {
            float depth = math.dot(entrance.Threshold - position, entrance.Inward);
            return entrance.Contains(position) && depth > 0f && depth <= range + ThresholdTolerance;
        }

        public static bool CanStrike(in CollisionWorld world, in BuildingEntrance entrance,
            float3 position, float3 forward, float range, in MovementCapsule body) =>
            entrance.Available != 0 && InReach(entrance, position, range) &&
            math.dot(forward, entrance.Inward) >= FacingDot && ClearApproach(world, entrance, position, body) &&
            ReachesFacade(world, entrance, position, body);

        private static bool ReachesFacade(in CollisionWorld world, in BuildingEntrance entrance, float3 position, in MovementCapsule body)
        {
            float depth = math.dot(entrance.Threshold - position, entrance.Inward);
            var start = position + math.up() * (body.Height * 0.5f);
            var ray = new RaycastInput
            {
                Start = start, End = start + entrance.Inward * depth, Filter = CollisionFilter.Default
            };
            var collector = new StrikeCollector
            {
                FirstStatic = world.NumDynamicBodies,
                Closest = new ClosestHitCollector<RaycastHit>(1f)
            };
            if (!world.CastRay(ray, ref collector))
                return true;

            // A recessed threshold ends at the first front face of this building only.
            var hit = collector.Closest.ClosestHit;
            return hit.Entity == entrance.Building && math.dot(hit.SurfaceNormal, -entrance.Inward) >= FacingDot;
        }

        private struct StrikeCollector : ICollector<RaycastHit>
        {
            public int FirstStatic;
            public ClosestHitCollector<RaycastHit> Closest;
            public bool EarlyOutOnFirstHit => false;
            public float MaxFraction => Closest.MaxFraction;
            public int NumHits => Closest.NumHits;
            public bool AddHit(RaycastHit hit) =>
                hit.RigidBodyIndex >= FirstStatic &&
                hit.Material.CollisionResponse != CollisionResponsePolicy.RaiseTriggerEvents &&
                hit.Fraction <= MaxFraction && Closest.AddHit(hit);
        }

        public static bool ClearApproach(in CollisionWorld world, in BuildingEntrance entrance, float3 position, in MovementCapsule body)
        {
            float3 approach = entrance.ApproachPoint;
            approach.y = position.y;
            float2 offset = approach.xz - position.xz;
            // The threshold can be recessed into the facade. Stop at the exterior marker.
            return Clear(world, position, body) && Clear(world, approach, body) &&
                   !new MovementObstacleProbe(world, body).TryProbe(position, math.normalizesafe(offset),
                       math.length(offset), out _, out _);
        }

        // Width describes the approach area. No lintel height is authored.
        public static bool Fits(in BuildingEntrance entrance, in MovementCapsule body) =>
            entrance.Width >= body.Diameter &&
            math.dot(entrance.Threshold - entrance.ApproachPoint, entrance.Inward) + ThresholdTolerance >=
                body.Radius + body.ContactSkin;

        public static bool Clear(in CollisionWorld world, float3 position, in MovementCapsule body)
        {
            body.Endpoints(position, out var bottom, out var top);
            return !world.CheckCapsule(bottom, top, body.Radius,
                CollisionFilter.Default, QueryInteraction.IgnoreTriggers);
        }
    }
}
