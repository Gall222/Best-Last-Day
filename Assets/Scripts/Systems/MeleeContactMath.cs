using Components;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems
{
    // One linear sweep clipped to the event interval of a single pose pair.
    internal struct MeleeSweep
    {
        public ulong Sequence;
        public int Window, Group;
        public float From, To, Radius;
        public float3 Start, End;
    }

    internal struct MeleeContact
    {
        public float Time, BodyRadius;
        public float3 Center, Point, Axis, Bottom, Top;
    }

    internal readonly struct MeleeBody
    {
        public readonly float3 Bottom, Top;
        public readonly float Radius;
        public float Height => Top.y - Bottom.y + 2f * Radius;

        public MeleeBody(in CharacterBody body, in KnockdownTarget posture, in LocalTransform root)
        {
            var shape = posture.State == BodyState.Lying ? body.ProneCombat.ForFall(posture.LyingPose) : body.Combat;
            shape.ToWorld(root, out var a, out var b, out Radius);
            Bottom = a.y <= b.y ? a : b;
            Top = a.y <= b.y ? b : a;
        }
    }

    internal static class MeleeContactMath
    {
        // In the moving body's frame this is a point against a capsule expanded by the fist radius.
        public static bool First(in MeleeSweep sweep, float3 previousBottom,
            in MeleeBody body, out MeleeContact contact)
        {
            contact = default;
            float3 a = sweep.Start - math.lerp(previousBottom, body.Bottom, sweep.From);
            float3 b = sweep.End - math.lerp(previousBottom, body.Bottom, sweep.To);
            float3 v = b - a;
            float radius = body.Radius;
            float r = radius + sweep.Radius;
            float3 segment = body.Top - body.Bottom;
            bool vertical = segment.x == 0f && segment.z == 0f;
            float length = vertical ? segment.y : math.length(segment);
            float3 axis = vertical ? math.up() : segment / length;
            float along = vertical ? a.y : math.dot(a, axis);
            float3 nearest = axis * math.clamp(along, 0f, length);
            float t = 0f;
            if (math.distancesq(a, nearest) > r * r)
            {
                // Project onto the plane normal to the axis. Vertical bodies retain the XZ fast path.
                float slope = vertical ? v.y : math.dot(v, axis);
                float side = vertical
                    ? Entry(new float3(a.x, 0, a.z), new float3(v.x, 0, v.z), r)
                    : Entry(a - axis * along, v - axis * slope, r);
                float h = along + side * slope;
                t = h >= 0f && h <= length ? side : 2f;
                t = math.min(t, Entry(a, v, r));
                t = math.min(t, Entry(a - segment, v, r));
                if (t > 1f) return false;
            }

            contact.Time = math.lerp(sweep.From, sweep.To, t);
            contact.Center = math.lerp(sweep.Start, sweep.End, t);
            float3 root = math.lerp(previousBottom, body.Bottom, contact.Time);
            contact.BodyRadius = radius;
            contact.Bottom = root;
            contact.Top = root + segment;
            float projection = vertical ? contact.Center.y - root.y : math.dot(contact.Center - root, axis);
            contact.Axis = root + axis * math.clamp(projection, 0f, length);
            float3 delta = contact.Center - contact.Axis;
            contact.Point = contact.Axis + math.normalizesafe(delta) * math.min(radius, math.length(delta));
            return true;
        }

        // Return a finite sentinel outside [0,1] for a missed sphere.
        private static float Entry(float3 a, float3 v, float radius)
        {
            float speedSq = math.lengthsq(v);
            float dot = math.dot(a, v);
            float c = math.lengthsq(a) - radius * radius;
            float discriminant = dot * dot - speedSq * c;
            if (speedSq == 0f || dot >= 0f || discriminant < 0f || c < 0f) return 2f;
            return c / (-dot + math.sqrt(discriminant));
        }
    }
}
