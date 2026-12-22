using Components;
using UnityEngine;

namespace Visuals
{
    // A capsule in visual space. Its dimensions are independent of movement and knockdown.
    internal readonly struct CharacterPickVolume
    {
        private readonly float _radius;
        private readonly float _height;
        private readonly float _length;

        public CharacterPickVolume(float radius, float height, float length)
        {
            _radius = radius;
            _height = height;
            _length = length;
        }

        public bool MayHit(Ray ray, Vector3 feet, float limit)
        {
            float t = Mathf.Clamp(Vector3.Dot(feet - ray.origin, ray.direction), 0f, limit);
            float reach = Mathf.Max(_height, _length) + _radius;
            return (ray.GetPoint(t) - feet).sqrMagnitude <= reach * reach;
        }

        internal void Segment(Vector3 feet, UnityEngine.Transform root, in KnockdownTarget body,
            out Vector3 start, out Vector3 axis, out float length)
        {
            bool prone = body.State == BodyState.Lying;
            axis = prone ? root.forward * (body.LyingPose == LyingPose.Front ? 1f : -1f) : Vector3.up;
            start = feet + Vector3.up * _radius;
            length = Mathf.Max(0f, (prone ? _length : _height) - 2f * _radius);
        }

        public float Distance(Ray ray, Vector3 feet, UnityEngine.Transform root, in KnockdownTarget body)
        {
            Segment(feet, root, body, out var start, out var axis, out float length);
            Vector3 offset = ray.origin - start;
            float along = Vector3.Dot(offset, axis);
            float slope = Vector3.Dot(ray.direction, axis);
            float radiusSq = _radius * _radius;
            if ((offset - axis * Mathf.Clamp(along, 0f, length)).sqrMagnitude <= radiusSq)
                return 0f;

            // Intersect the cylinder perpendicular to its axis, then the two round caps.
            Vector3 d = ray.direction - slope * axis;
            Vector3 p = offset - along * axis;
            float a = d.sqrMagnitude;
            float b = Vector3.Dot(p, d);
            float discriminant = b * b - a * (p.sqrMagnitude - radiusSq);
            if (a > Mathf.Epsilon && discriminant >= 0f)
            {
                float t = (-b - Mathf.Sqrt(discriminant)) / a;
                float h = along + t * slope;
                if (t >= 0f && h >= 0f && h <= length) return t;
            }

            return Mathf.Min(Sphere(offset, ray.direction, radiusSq),
                Sphere(offset - axis * length, ray.direction, radiusSq));
        }

        private static float Sphere(Vector3 offset, Vector3 direction, float radiusSq)
        {
            float depth = -Vector3.Dot(offset, direction);
            float delta = radiusSq - (offset + depth * direction).sqrMagnitude;
            return depth >= 0f && delta >= 0f ? depth - Mathf.Sqrt(delta) : float.PositiveInfinity;
        }
    }
}
