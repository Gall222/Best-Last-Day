using Components;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace Visuals
{
    internal readonly struct CharacterPickVolume
    {
        internal readonly Vector3 Start, End;
        private readonly float _radius;

        private CharacterPickVolume(in LocalTransform root, in CharacterBody profile, in KnockdownTarget body, bool aiming)
        {
            if (aiming)
            {
                var capsule = new Systems.MeleeBody(profile, body, root);
                Start = capsule.Bottom;
                End = capsule.Top;
                _radius = capsule.Radius;
                return;
            }
            var shape = body.State == BodyState.Lying ? profile.PronePick.ForFall(body.LyingPose) : profile.Pick;
            shape.ToWorld(root, out var a, out var b, out _radius);
            Start = a;
            End = b;
        }

        internal static bool TryGet(EntityManager em, Entity entity, out CharacterPickVolume volume, bool aiming = false)
        {
            volume = default;
            if (!em.HasComponent<CharacterBody>(entity) || !em.HasComponent<LocalTransform>(entity) ||
                !em.HasComponent<KnockdownTarget>(entity) || em.HasComponent<InsideBuilding>(entity))
                return false;
            volume = new CharacterPickVolume(em.GetComponentData<LocalTransform>(entity),
                em.GetComponentData<CharacterBody>(entity), em.GetComponentData<KnockdownTarget>(entity), aiming);
            return true;
        }

        public float Distance(Ray ray, float limit)
        {
            Vector3 offset = ray.origin - Start;
            Vector3 segment = End - Start;
            float length = segment.magnitude;
            float tClosest = Mathf.Clamp(-Vector3.Dot(offset, ray.direction), 0f, limit);
            float reach = length + _radius;
            if ((offset + ray.direction * tClosest).sqrMagnitude > reach * reach)
                return float.PositiveInfinity;
            Vector3 axis = length > 0f ? segment / length : Vector3.up;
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
