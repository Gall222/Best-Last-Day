using Components;
using Systems.Movement;
using Systems.Navigation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Zombie
{
    internal struct ZombieWanderPlanner
    {
        public EntityQuery Nodes;
        public ComponentLookup<PanicPoint> Points;
        public BufferLookup<PanicPointConnection> Links;
        public MovementCapsule Capsule;
        public float Margin;
        public float Ahead;
        public ZombieWanderSettings Settings;
        private NativeArray<Entity> _nodes;

        public bool TryGuide(ref ZombieWanderState route, Entity entity, float3 position, float dt,
            bool blocked, out float3 goal)
        {
            goal = position;
            if (route.Random.state == 0)
            {
                route.Random = Random.CreateFromIndex((uint)entity.Index);
                route.Preference = route.Random.NextFloat(-1f, 1f);
            }

            route.Remaining -= dt;
            if (route.Paused && route.Remaining > 0f)
                return false;

            if (route.Remaining <= 0f)
            {
                if (!route.Paused && route.To != Entity.Null && !blocked)
                    return Pause(ref route);

                route.Paused = false;
                route.Remaining = route.Random.NextFloat(Settings.MinDuration, Settings.MaxDuration);
            }

            if (route.To == Entity.Null || blocked)
            {
                Entity avoid = blocked ? route.To : Entity.Null;
                if (!TryJoin(ref route, position, avoid))
                {
                    route.From = route.To = Entity.Null;
                    return Pause(ref route);
                }
            }

            if (!TrySegment(position, route.From, route.LinkIndex, out var segment, out var end) ||
                Links[route.From][route.LinkIndex].Target != route.To)
            {
                route.From = route.To = Entity.Null;
                return Pause(ref route);
            }

            goal = segment.Target(route.Preference, Ahead);
            float radius = segment.Window(math.min(Ahead, end.ArrivalRadius));
            if (segment.Remaining > radius || math.distance(position.xz, goal.xz) > radius)
                return true;

            if (!TryExit(ref route, position, out goal))
                return Pause(ref route);

            return true;
        }

        private bool Pause(ref ZombieWanderState route)
        {
            route.Paused = true;
            route.Remaining = route.Random.NextFloat(Settings.MinPause, Settings.MaxPause);
            return false;
        }

        private bool TrySegment(float3 position, Entity from, int index, out PanicRouteGeometry segment,
            out PanicPoint end)
        {
            segment = default;
            end = default;
            if (!Points.TryGetComponent(from, out var start) || !Links.HasBuffer(from))
                return false;

            var links = Links[from];
            if (index >= links.Length)
                return false;

            var link = links[index];
            return Points.TryGetComponent(link.Target, out end) &&
                   PanicRouteGeometry.TryProject(position, start.Position, end.Position,
                       link, Capsule, Margin, out segment);
        }

        private bool TryJoin(ref ZombieWanderState route, float3 position, Entity avoid)
        {
            // Materialize the graph once per update, only when someone needs an entry.
            if (!_nodes.IsCreated)
                _nodes = Nodes.ToEntityArray(Allocator.Temp);

            float best = float.MaxValue;
            int ties = 0;
            foreach (var from in _nodes)
            {
                var links = Links[from];
                var start = Points[from].Position;
                for (int i = 0; i < links.Length; i++)
                {
                    var to = links[i].Target;
                    if (to == avoid || !TrySegment(position, from, i, out var segment, out var end) ||
                        segment.Remaining <= segment.Window(end.ArrivalRadius))
                        continue;

                    float distance = PanicRouteGeometry.DistanceToLeg(position.xz, start.xz, end.Position.xz);
                    if (distance > best)
                        continue;
                    if (distance < best)
                        ties = 0;
                    if (route.Random.NextInt(++ties) != 0)
                        continue;

                    best = distance;
                    route.From = from;
                    route.To = to;
                    route.LinkIndex = i;
                }
            }
            return ties > 0;
        }

        private bool TryExit(ref ZombieWanderState route, float3 position, out float3 goal)
        {
            goal = position;
            var junction = route.To;
            if (!Links.HasBuffer(junction))
                return false;

            var links = Links[junction];
            int selected = -1;
            int forward = 0;
            for (int i = 0; i < links.Length; i++)
            {
                if (!TrySegment(position, junction, i, out var segment, out _))
                    continue;

                // Reservoir sampling among forward exits. Reverse only at a dead end.
                if (links[i].Target == route.From ? forward != 0 : route.Random.NextInt(++forward) != 0)
                    continue;

                selected = i;
                goal = segment.Target(route.Preference, Ahead);
            }

            if (selected < 0)
                return false;

            route.From = junction;
            route.To = links[selected].Target;
            route.LinkIndex = selected;
            return true;
        }
    }
}
