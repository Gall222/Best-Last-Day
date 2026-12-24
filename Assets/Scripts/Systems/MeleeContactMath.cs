using Unity.Mathematics;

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
        public float Time;
        public float3 Center, Point, Axis, Bottom, Top;
    }

    internal static class MeleeContactMath
    {
        // In the moving body's frame this is a point against a capsule expanded by the fist radius.
        public static bool First(in MeleeSweep sweep, float3 previousFeet, float3 feet,
            float height, float radius, out MeleeContact contact)
        {
            contact = default;
            float3 a = sweep.Start - math.lerp(previousFeet, feet, sweep.From);
            float3 b = sweep.End - math.lerp(previousFeet, feet, sweep.To);
            float3 v = b - a;
            float r = radius + sweep.Radius;
            float low = radius, high = height - radius;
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
            float3 root = math.lerp(previousFeet, feet, contact.Time);
            contact.Bottom = root + math.up() * low;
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
