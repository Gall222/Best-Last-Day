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
            in PanicPointConnection link, float margin, out PanicRouteGeometry geometry)
        {
            geometry = default;
            float halfWidth = link.Width * 0.5f - MovementObstacleProbe.Radius - margin;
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
            float2 relative = position.xz - start.xz;
            geometry._progress = math.dot(relative, geometry.Direction);
            geometry._lateral = math.dot(relative, geometry.Side);
            return true;
        }

        public bool PassedEntry(float3 position, float3 entry) =>
            math.abs(_lateral) <= _halfWidth &&
            math.dot(position.xz - entry.xz, Direction) >= 0f;

        public float3 Target(float preference, float ahead)
        {
            float along = math.min(_length, math.max(0f, _progress) + ahead);
            float change = MaxLateralSlope * (along - _progress);
            float desired = preference * _halfWidth;
            float offset = _lateral + math.clamp(desired - _lateral, -change, change);
            // Outside the corridor, join at the near boundary before drifting across.
            offset = math.clamp(offset, -_halfWidth, _halfWidth);
            float3 target = math.lerp(_start, _end, along / _length);
            target.xz += Side * offset;
            return target;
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
