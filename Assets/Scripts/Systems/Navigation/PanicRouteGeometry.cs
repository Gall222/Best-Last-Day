using Components;
using Systems.Movement;
using Unity.Mathematics;

namespace Systems.Navigation
{
    // Projection of one citizen onto a directed corridor, in metres.
    internal struct PanicRouteGeometry
    {
        // Limit the desired lateral change to one metre per four metres forward.
        private const float MaxLateralSlope = 0.25f;

        private float3 _start;
        private float3 _end;
        private float _length;
        private float _halfWidth;
        private float _lateral;
        private float _progress;
        public float2 Direction { get; private set; }
        public float Remaining => _length - _progress;
        private float2 Side => new float2(-Direction.y, Direction.x);

        public static bool TryProject(float3 position, float3 start, float3 end,
            in PanicPointConnection link, in MovementCapsule capsule, float margin, out PanicRouteGeometry geometry)
        {
            geometry = default;
            float halfWidth = link.Width * 0.5f - capsule.Radius - margin;
            float2 delta = end.xz - start.xz;
            float length = math.length(delta);
            if (link.Enabled == 0 || !math.isfinite(halfWidth) || halfWidth < 0f ||
                !math.isfinite(length) || length <= 0f)
                return false;

            geometry._start = start;
            geometry._end = end;
            geometry._length = length;
            geometry._halfWidth = halfWidth;
            geometry.Direction = delta / length;
            geometry.Project(position);
            return true;
        }

        private void Project(float3 position)
        {
            float2 relative = position.xz - _start.xz;
            _progress = math.dot(relative, Direction);
            _lateral = math.dot(relative, Side);
        }

        public float3 ApproachFrom(float3 position, float preference)
        {
            var leg = this;
            leg.Project(position);
            return leg.PointAt(_length, preference, _halfWidth);
        }

        public bool PassedEntry(float3 position, float3 entry) =>
            math.dot(position.xz - entry.xz, Direction) >= 0f;

        public float OffsetOf(float3 point) => math.dot(point.xz - _start.xz, Side);

        // Reserve the first half of short segments for actual travel, even with overlapping radii.
        public float Window(float distance) => math.min(distance, _length * 0.5f);

        public bool OnExit(float2 facing, float minimumProgress) =>
            _progress >= Window(minimumProgress) && math.dot(facing, Direction) >= 1f / math.SQRT2;

        public float3 Guide(float3 position, float ahead, float offset)
        {
            // Guide by direction even if the projection has already passed a short leg's end.
            float travel = Window(ahead);
            float limit = travel * MaxLateralSlope;
            float correction = math.clamp(offset - _lateral, -limit, limit);
            float3 goal = position;
            goal.xz += Direction * travel + Side * correction;
            goal.y = math.lerp(_start.y, _end.y, math.saturate((_progress + travel) / _length));
            return goal;
        }

        public float3 Follow(float3 position, float ahead, float preference) =>
            Guide(position, ahead, preference * _halfWidth);

        public float3 Target(float preference, float ahead)
        {
            float along = math.min(_length, math.max(0f, _progress) + ahead);
            return PointAt(along, preference, _halfWidth);
        }

        private float3 PointAt(float along, float preference, float widthLimit)
        {
            float change = MaxLateralSlope * math.max(0f, along - _progress);
            float desired = preference * widthLimit;
            float offset = _lateral + math.clamp(desired - _lateral, -change, change);
            offset = math.clamp(offset, -widthLimit, widthLimit);
            float3 target = math.lerp(_start, _end, along / _length);
            target.xz += Side * offset;
            return target;
        }


        public static float DistanceToLeg(float2 point, float2 start, float2 end)
        {
            float2 leg = end - start;
            float lengthSq = math.lengthsq(leg);
            float t = lengthSq > 0f ? math.saturate(math.dot(point - start, leg) / lengthSq) : 0f;
            return math.distance(point, start + leg * t);
        }

        public bool TryEntry(float preference, in CitizenPanicConfig config, out float3 entry)
        {
            entry = default;
            if (math.min(Remaining, _length) < config.MinSegmentProgress)
                return false;

            entry = Target(preference, config.EntryLookAheadDistance);
            return true;
        }
    }
}
