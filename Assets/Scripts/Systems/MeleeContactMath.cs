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

        public MeleeBody(in CharacterBody body, BodyState posture, in LocalTransform root)
        {
            var shape = posture == BodyState.Lying ? body.ProneCombat : body.Combat;
            shape.ToWorld(root, out var a, out var b, out Radius);
            // Supported shapes have vertical axes (including a zero-length axis).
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
            const float low = 0f;
            float high = body.Top.y - body.Bottom.y;
            float3 nearest = math.up() * math.clamp(a.y, low, high);
            float t = 0f;
            if (math.distancesq(a, nearest) > r * r)
            {
                float side = Entry(new float3(a.x, 0, a.z), new float3(v.x, 0, v.z), r);
                float y = a.y + side * v.y;
                t = y >= low && y <= high ? side : 2f;
                t = math.min(t, Entry(a - math.up() * low, v, r));
                t = math.min(t, Entry(a - math.up() * high, v, r));
                if (t > 1f) return false;
            }

            contact.Time = math.lerp(sweep.From, sweep.To, t);
            contact.Center = math.lerp(sweep.Start, sweep.End, t);
            float3 root = math.lerp(previousBottom, body.Bottom, contact.Time);
            contact.BodyRadius = radius;
            contact.Bottom = root;
            contact.Top = root + math.up() * high;
            contact.Axis = root + math.up() * math.clamp(contact.Center.y - root.y, low, high);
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
