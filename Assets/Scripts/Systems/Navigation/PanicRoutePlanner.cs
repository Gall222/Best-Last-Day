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

        public bool TryContinue(float3 position, ref CitizenPanicNavigation route,
            ref CitizenNavigation navigation, bool reached)
        {
            if (!TryGetSegment(position, route, out var segment) ||
                segment.Remaining <= _config.TargetReachedDistance)
                return false;

            // Do not turn back to the entry target after passing it during avoidance.
            if (route.Phase == PanicRoutePhase.Following || reached ||
                segment.PassedEntry(position, navigation.TargetPosition))
            {
                route.Phase = PanicRoutePhase.Following;
                navigation.TargetPosition = segment.Target(route.LateralPreference, segment.Remaining);
            }

            // BeginPeriod resets only the flag. Keep the existing segment across periods.
            navigation.PanicTargetSet = 1;
            return true;
        }

        private bool TryGetSegment(float3 position, in CitizenPanicNavigation route,
            out PanicRouteGeometry segment)
        {
            segment = default;
            if (!_points.TryGetComponent(route.FromNode, out var from) ||
                !_points.TryGetComponent(route.ToNode, out var to) ||
                !_links.HasBuffer(route.FromNode))
                return false;

            var links = _links[route.FromNode];
            for (int i = 0; i < links.Length; i++)
            {
                var link = links[i];
                if (link.Target == route.ToNode)
                    return PanicRouteGeometry.TryProject(position, from.Position, to.Position,
                        link, _config.SafetyMargin, out segment);
            }
            return false;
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
                    if (!_points.TryGetComponent(link.Target, out var to) ||
                        !PanicRouteGeometry.TryProject(position, start, to.Position, link,
                            _config.SafetyMargin, out var segment) ||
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
                float3 delta = candidate.Entry - position;
                float distance = math.length(delta);
                if (probe.LimitStep(position, delta, distance) < distance)
                    continue;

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
