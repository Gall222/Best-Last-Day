using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Navigation
{
    internal enum WalkExit : byte { Selected, End, Excluded, Invalid }

    // One instance per navigation update. Only recovery needs the complete node list.
    internal struct CitizenRoutePlanner
    {
        private const float ArrivalDistance = 0.15f;
        public static bool Arrived(float3 position, float3 target) => math.distance(position, target) < ArrivalDistance;

        private readonly ComponentLookup<WalkPoint> _points;
        private readonly BufferLookup<WalkPointNeighbour> _edges;
        private readonly EntityQuery _query;
        private readonly Allocator _allocator;
        private NativeArray<Entity> _nodes;
        private bool _loaded;

        public CitizenRoutePlanner(ComponentLookup<WalkPoint> points, BufferLookup<WalkPointNeighbour> edges,
            EntityQuery query, Allocator allocator)
        {
            _points = points;
            _edges = edges;
            _query = query;
            _allocator = allocator;
            _nodes = default;
            _loaded = false;
        }

        public bool Valid(Entity point) => _points.TryGetComponent(point, out var node) &&
            math.all(math.isfinite(node.Position));

        private bool Usable(Entity from, Entity to) => from != to && Valid(to) &&
            math.any(_points[from].Position.xz != _points[to].Position.xz);

        private static float3 Approach(float3 from, float3 to, float offset)
        {
            float2 direction = math.normalizesafe(to.xz - from.xz);
            return to + new float3(-direction.y, 0f, direction.x) * offset;
        }

        private static void Assign(ref CitizenNavigation nav, Entity point, float3 target)
        {
            nav.CurrentPoint = point;
            nav.TargetPosition = target;
            nav.RouteEnded = nav.PanicTargetSet = 0;
            nav.Recovery.WaitingForRoute = WalkRouteWait.None;
        }

        public WalkExit Advance(ref CitizenNavigation nav)
        {
            Entity from = nav.CurrentPoint;
            if (!_edges.TryGetBuffer(from, out var edges))
                return WalkExit.Invalid;
            if (edges.Length == 0)
                return WalkExit.End;

            int count = 0;
            bool excluded = false;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity to = edges[i].Entity;
                if (!Usable(from, to))
                    continue;
                if (nav.Recovery.Excludes(to))
                    excluded = true;
                else
                    count++;
            }
            if (count == 0)
                return excluded ? WalkExit.Excluded : WalkExit.Invalid;

            int selected = nav.Random.NextInt(0, count);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity to = edges[i].Entity;
                if (!Usable(from, to) || nav.Recovery.Excludes(to) || selected-- != 0)
                    continue;
                Assign(ref nav, to, Approach(_points[from].Position, _points[to].Position, nav.LateralOffset));
                return WalkExit.Selected;
            }
            return WalkExit.Invalid;
        }

        private bool HasExit(Entity point, in WalkingRecovery recovery)
        {
            if (!_edges.TryGetBuffer(point, out var edges))
                return false;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity to = edges[i].Entity;
                if (!recovery.Excludes(to) && Usable(point, to))
                    return true;
            }
            return false;
        }

        public bool Join(ref CitizenNavigation nav, float3 position, bool alternative)
        {
            if (!_loaded)
            {
                _nodes = _query.ToEntityArray(_allocator);
                _loaded = true;
            }

            Entity best = Entity.Null;
            float3 target = default;
            float nearest = float.PositiveInfinity;
            foreach (Entity node in _nodes)
            {
                if (nav.Recovery.Excludes(node) || !Valid(node))
                    continue;
                float3 center = _points[node].Position;
                float distance = math.distancesq(position, center);
                if (!math.isfinite(distance) || distance > nearest ||
                    (distance == nearest && node.Index >= best.Index))
                    continue;

                float3 approach = Approach(position, center, nav.LateralOffset);
                if (!math.all(math.isfinite(approach)) ||
                    (alternative && Arrived(position, approach)) ||
                    !HasExit(node, nav.Recovery))
                    continue;
                best = node;
                nearest = distance;
                target = approach;
            }
            if (best == Entity.Null)
                return false;
            Assign(ref nav, best, target);
            return true;
        }
    }
}