using Components;
using Systems.Movement;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    internal struct PanicRoutePlanner
    {
        private struct Candidate
        {
            public Entity From;
            public Entity To;
            public float3 Entry;
            public float Cost;
        }

        private ComponentLookup<PanicPoint> _points;
        private BufferLookup<PanicPointConnection> _links;
        private readonly CitizenPanicConfig _config;

        public PanicRoutePlanner(ComponentLookup<PanicPoint> points,
            BufferLookup<PanicPointConnection> links, in CitizenPanicConfig config)
        {
            _points = points;
            _links = links;
            _config = config;
        }

        public bool TryContinue(float3 position, float2 facing, float speed, ref CitizenPanicNavigation route,
            ref CitizenNavigation navigation, bool hasPhysics,
            in MovementObstacleProbe probe, bool hasThreat, float2 threat, bool detouring)
        {
            if (!TryGetSegment(position, probe.Geometry, route.FromNode, route.ToNode, out var segment, out var junction))
                return false;

            float ahead = math.max(_config.MinSegmentProgress, speed * _config.LookAheadTime);
            navigation.PanicTargetSet = 1;
            if (route.Phase == PanicRoutePhase.Entering)
            {
                // Only the initial graph entry has a fixed, physically checked join point.
                float2 join = navigation.TargetPosition.xz - position.xz;
                if (!segment.PassedEntry(position, navigation.TargetPosition) &&
                    (math.length(join) > segment.Window(ahead) || math.dot(facing, join) < 0f))
                    return true;
                route.Phase = PanicRoutePhase.Following;
            }

            float prepare = segment.Window(math.max(ahead, junction.ArrivalRadius));
            // A lateral detour can project past a junction before the citizen is following the exit.
            if (!detouring && route.NextNode == Entity.Null && route.Phase == PanicRoutePhase.Following &&
                segment.Remaining <= prepare)
            {
                if (!hasPhysics || !TrySelectExit(position, segment.Direction, junction,
                        hasThreat, threat, probe, ref route))
                    route.Phase = PanicRoutePhase.Finishing;
            }

            if (route.NextNode != Entity.Null)
            {
                if (!TryGetSegment(position, probe.Geometry, route.ToNode, route.NextNode, out var exit, out _))
                    return false;

                // Latch the turn: after a shortcut or U-turn the incoming projection can recede.
                if (route.Phase == PanicRoutePhase.Turning || segment.Remaining <= segment.Window(ahead))
                {
                    if (!detouring && route.Phase == PanicRoutePhase.Turning && exit.OnExit(facing, _config.MinSegmentProgress))
                    {
                        route.Changed(false);
                        route.FromNode = route.ToNode;
                        route.ToNode = route.NextNode;
                        route.ClearExit();
                        route.Phase = PanicRoutePhase.Following;
                        segment = exit;
                    }
                    else
                    {
                        route.Phase = PanicRoutePhase.Turning;
                        navigation.TargetPosition = exit.Guide(position, ahead, route.ExitOffset);
                        return true;
                    }
                }
            }

            if (!detouring && route.Phase == PanicRoutePhase.Finishing && segment.Remaining <= _config.TargetReachedDistance)
                return false;
            navigation.TargetPosition = segment.Follow(position, ahead, route.LateralPreference);
            return true;
        }

        // Called only for a confirmed failure of the current route revision.
        public bool TryReplaceBlocked(float3 position, float2 facing, float speed,
            ref CitizenPanicNavigation route, ref CitizenNavigation navigation, bool hasPhysics,
            in MovementObstacleProbe probe, bool hasThreat, float2 threat)
        {
            if (!TryGetSegment(position, probe.Geometry, route.FromNode, route.ToNode, out var incoming, out var junction))
                return false;
            if (route.Phase == PanicRoutePhase.Finishing && incoming.Remaining <= _config.TargetReachedDistance)
                return false;

            if (route.Phase == PanicRoutePhase.Turning)
            {
                if (!TryGetSegment(position, probe.Geometry, route.ToNode, route.NextNode, out var exit, out _))
                    return false;

                float ahead = math.max(_config.MinSegmentProgress, speed * _config.LookAheadTime);
                float radius = math.max(junction.ArrivalRadius, incoming.Window(ahead));
                bool near = math.distance(position.xz, junction.Position.xz) <= radius;
                bool committed = incoming.Remaining <= _config.MinSegmentProgress ||
                    exit.OnExit(facing, _config.MinSegmentProgress) ||
                    (incoming.Remaining <= incoming.Window(ahead) &&
                     math.dot(facing, exit.Direction) >= math.dot(facing, incoming.Direction));
                if (committed)
                {
                    route.Exclude(route.ToNode, route.NextNode, _config.FailedConnectionRetryDelay);
                    route.ClearExit();
                    if (!near || !hasPhysics || !TrySelectExit(position, incoming.Direction, junction,
                            hasThreat, threat, probe, ref route) ||
                        !TryGetSegment(position, probe.Geometry, route.ToNode, route.NextNode, out var replacement, out _))
                        return false;

                    route.Changed(true);
                    navigation.TargetPosition = replacement.Guide(position, ahead, route.ExitOffset);
                    navigation.PanicTargetSet = 1;
                    return true;
                }
            }

            route.Exclude(route.FromNode, route.ToNode, _config.FailedConnectionRetryDelay);
            return false;
        }

        private bool TryGetSegment(float3 position, in MovementCapsule capsule, Entity source, Entity destination,
            out PanicRouteGeometry segment, out PanicPoint to)
        {
            segment = default;
            to = default;
            if (!_points.TryGetComponent(source, out var from) ||
                !_points.TryGetComponent(destination, out to) ||
                !_links.HasBuffer(source))
                return false;

            var links = _links[source];
            for (int i = 0; i < links.Length; i++)
            {
                var link = links[i];
                if (link.Target == destination)
                    return PanicRouteGeometry.TryProject(position, from.Position, to.Position,
                        link, capsule, _config.SafetyMargin, out segment);
            }
            return false;
        }

        private struct Exit
        {
            public Entity To;
            public float Offset;
            public float Safety;
            public float Score;
        }

        private bool TrySelectExit(float3 position, float2 incoming, in PanicPoint junction,
            bool hasThreat, float2 threat, in MovementObstacleProbe probe,
            ref CitizenPanicNavigation route)
        {
            if (!_links.HasBuffer(route.ToNode))
                return false;

            Exit best = default;
            Exit reverse = default;
            float safestForward = float.NegativeInfinity;
            var exits = _links[route.ToNode];
            for (int i = 0; i < exits.Length; i++)
            {
                var link = exits[i];
                if (route.IsExcluded(route.ToNode, link.Target) || !(link.Length > 0f) || !math.isfinite(link.Length) ||
                    !_points.TryGetComponent(link.Target, out var end) ||
                    !PanicRouteGeometry.TryProject(position, junction.Position, end.Position,
                        link, probe.Geometry, _config.SafetyMargin, out var outgoing))
                    continue;

                float multiplier = link.BaseCost / link.Length;
                if (!math.isfinite(multiplier) || multiplier < 0f ||
                    !TryCross(position, outgoing, route.LateralPreference, probe, out var target))
                    continue;

                float safety = hasThreat
                    ? ExitSafety(position, target, outgoing, route.LateralPreference, threat)
                    : 0f;
                float continuity = math.dot(incoming, outgoing.Direction);
                // Bound the cost penalty so expensive streets cannot overwhelm threat clearance.
                float penalty = multiplier / (1f + multiplier);
                float score = safety + _config.MinSegmentProgress * (continuity - penalty);
                var candidate = new Exit { To = link.Target, Offset = outgoing.OffsetOf(target), Safety = safety, Score = score };
                if (link.Target == route.FromNode)
                    reverse = candidate;
                else
                {
                    safestForward = math.max(safestForward, safety);
                    if (best.To == Entity.Null || score > best.Score)
                        best = candidate;
                }
            }

            if (best.To == Entity.Null || (reverse.To != Entity.Null && hasThreat &&
                reverse.Safety > safestForward + _config.EntryLookAheadDistance))
                best = reverse;
            if (best.To == Entity.Null)
                return false;

            route.NextNode = best.To;
            route.ExitOffset = best.Offset;
            return true;
        }

        private float ExitSafety(float3 position, float3 target,
            in PanicRouteGeometry leg, float preference, float2 threat)
        {
            // Predict following from the checked entry, including any reduced turn offset.
            float3 goal = leg.ApproachFrom(target, preference);
            float clearance = math.min(
                PanicRouteGeometry.DistanceToLeg(threat, position.xz, target.xz),
                PanicRouteGeometry.DistanceToLeg(threat, target.xz, goal.xz));
            float2 away = math.normalizesafe(position.xz - threat);
            return clearance + math.dot(away, leg.Direction) * _config.EntryLookAheadDistance;
        }

        private bool TryCross(float3 position, in PanicRouteGeometry outgoing,
            float preference, in MovementObstacleProbe probe, out float3 target)
        {
            target = outgoing.Target(preference, _config.EntryLookAheadDistance);
            if (Clear(position, target, probe))
                return true;

            // One narrower attempt, never modify the citizen's persistent preference.
            float3 first = target;
            target = outgoing.Target(0f, _config.EntryLookAheadDistance);
            return math.distancesq(first, target) > 0f && Clear(position, target, probe);
        }

        private static bool Clear(float3 position, float3 target, in MovementObstacleProbe probe)
        {
            float3 delta = target - position;
            float distance = math.length(delta);
            return probe.LimitStep(position, delta, distance) >= distance;
        }

        public bool TryEnter(NativeArray<Entity> nodes, float3 position, float3 escapeDirection,
            bool hasThreat, in MovementObstacleProbe probe, ref CitizenPanicNavigation route,
            out float3 target)
        {
            target = default;
            FixedList512Bytes<Candidate> best = default;
            for (int n = 0; n < nodes.Length; n++)
            {
                Entity source = nodes[n];
                float3 start = _points[source].Position;
                var links = _links[source];
                for (int i = 0; i < links.Length; i++)
                {
                    var link = links[i];
                    if (route.IsExcluded(source, link.Target) ||
                        !_points.TryGetComponent(link.Target, out var to) ||
                        !PanicRouteGeometry.TryProject(position, start, to.Position, link,
                            probe.Geometry, _config.SafetyMargin, out var segment) ||
                        !segment.TryEntry(route.LateralPreference, _config, out var entry))
                        continue;

                    float2 firstStep = entry.xz - position.xz;
                    float distance = math.length(firstStep);
                    // Keep entry local even if a distant street points directly away.
                    if (distance > _config.PanicDistance || distance <= _config.TargetReachedDistance)
                        continue;

                    float initial = math.dot(firstStep / distance, escapeDirection.xz);
                    float onward = math.dot(segment.Direction, escapeDirection.xz);
                    if (hasThreat && (initial < 0f || onward < 0f))
                        continue;

                    // Compare extra entry distance with progress along the preferred heading.
                    float cost = distance - (initial + onward) * _config.EntryLookAheadDistance;
                    KeepBest(ref best, new Candidate
                    {
                        From = source, To = link.Target, Entry = entry, Cost = cost
                    }, _config.MaxEntryCandidates);
                }
            }

            for (int i = 0; i < best.Length; i++)
            {
                Candidate candidate = best[i];
                if (!Clear(position, candidate.Entry, probe))
                    continue;

                route.Changed(route.Phase == PanicRoutePhase.Fallback);
                route.FromNode = candidate.From;
                route.ToNode = candidate.To;
                route.Phase = PanicRoutePhase.Entering;
                route.RetryRemaining = 0f;
                target = candidate.Entry;
                return true;
            }
            return false;
        }

        private static void KeepBest(ref FixedList512Bytes<Candidate> best, Candidate candidate, int limit)
        {
            int insert = best.Length;
            while (insert > 0 && candidate.Cost < best[insert - 1].Cost)
                insert--;
            if (insert >= limit)
                return;
            if (best.Length < limit)
                best.Add(default);
            for (int i = best.Length - 1; i > insert; i--)
                best[i] = best[i - 1];
            best[insert] = candidate;
        }
    }
}
