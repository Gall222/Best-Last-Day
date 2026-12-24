using Settings;
using UnityEngine;

namespace Visuals.Animation
{
    // World-space result. Consumers need no references to Animator or bone transforms.
    public readonly struct AttackSphereSample
    {
        public readonly ulong AttackSequence;
        public readonly int WindowIndex, Frame;
        public readonly Vector3 Previous, Current;
        public readonly float Radius, From, To;
        public readonly bool Started, Ended;

        internal AttackSphereSample(ulong sequence, int index, Vector3 previous, Vector3 current,
            float radius, bool started, bool ended, float from, float to)
        {
            AttackSequence = sequence;
            WindowIndex = index;
            Frame = Time.frameCount;
            Previous = previous;
            Current = current;
            Radius = radius;
            From = from;
            To = to;
            Started = started;
            Ended = ended;
        }
    }

    internal sealed class AttackTrajectorySampler
    {
        private struct Track
        {
            public UnityEngine.Transform Bone;
            public AttackGeometryProfile Geometry;
            public Vector3 Last;
            public bool HasPose, Open, Finished;
            public AttackSphereSample Sample;
#if UNITY_EDITOR
            public Trail History;
#endif
        }

        private Track[] tracks;
        private int count, nextSignal;
        private ulong sequence;
        private float lastTime;
        private int lastFrame;

        internal void Reset()
        {
            for (int i = 0; i < count; i++)
            {
#if UNITY_EDITOR
                tracks[i].History?.Clear();
#endif
                tracks[i].Bone = null;
                tracks[i].Geometry = null;
                tracks[i].Sample = default;
            }
            count = nextSignal = 0;
        }

        internal void Begin(Animator animator, AttackAnimationProfile profile, ulong id)
        {
            Reset();
            if (!animator.isHuman) return;
            sequence = id;
            lastTime = 0f;
            lastFrame = -1;
            count = profile.windows.Count;
            if (tracks == null || tracks.Length < count) tracks = new Track[count];
            for (int i = 0; i < count; i++)
            {
                ref var t = ref tracks[i];
                t.Geometry = profile.windows[i].geometry;
                t.Bone = animator.GetBoneTransform(t.Geometry.bone);
                t.Open = t.Finished = t.HasPose = false;
            }
        }

        internal bool HasBone(int index) => index >= 0 && index < count && tracks[index].Bone;

        internal bool TryGet(int index, out AttackSphereSample sample)
        {
            sample = index >= 0 && index < count ? tracks[index].Sample : default;
            return sample.AttackSequence != 0 && sample.Frame == Time.frameCount;
        }

        internal void Capture(System.Collections.Generic.IReadOnlyList<AttackAnimationEventReceiver.Signal> signals,
            bool draw, float normalizedTime)
        {
            for (int i = 0; i < count; i++)
            {
                ref var t = ref tracks[i];
                if (t.Finished || !t.Bone || !t.Geometry) continue;
                bool start = false, end = false;
                float from = 0f, to = 1f;
                for (int j = nextSignal; j < signals.Count; j++)
                {
                    var edge = signals[j];
                    if (edge.AttackSequence != sequence || edge.WindowIndex != i) continue;
                    if (edge.Forced) { Reset(); return; }
                    float fraction = normalizedTime > lastTime
                        ? Mathf.Clamp01((edge.ClipTime - lastTime) / (normalizedTime - lastTime)) : 1f;
                    if (edge.Start) { start = true; from = fraction; }
                    else { end = true; to = fraction; }
                }

                var center = t.Bone.TransformPoint(t.Geometry.localOffset);
                // Keep the preceding pose even before Start. Both edges may arrive in one evaluation.
                if (start || t.Open)
                {
                    if (!t.HasPose || lastFrame != Time.frameCount - 1) from = to = 1f;
                    from = Mathf.Min(from, to);
                    t.Sample = new AttackSphereSample(sequence, i, Vector3.Lerp(t.Last, center, from),
                        Vector3.Lerp(t.Last, center, to), t.Geometry.radius, start, end, from, to);
                    t.Open = !end;
                    t.Finished = end;
#if UNITY_EDITOR
                    if (draw) (t.History ??= new Trail()).Add(t.Sample);
#endif
                }
                t.Last = center;
                t.HasPose = true;
            }
            lastFrame = Time.frameCount;
            lastTime = normalizedTime;
            nextSignal = signals.Count;
        }

#if UNITY_EDITOR
        internal void Draw()
        {
            var saved = Gizmos.color;
            for (int i = 0; i < count; i++) tracks[i].History?.Draw();
            Gizmos.color = saved;
        }

        private sealed class Trail
        {
            private const int Capacity = 24;
            private const float HoldSeconds = 0.75f;
            private readonly AttackSphereSample[] samples = new AttackSphereSample[Capacity];
            private int size, cursor;
            private float until;

            public void Clear() => size = cursor = 0;

            public void Add(AttackSphereSample sample)
            {
                samples[cursor] = sample;
                cursor = (cursor + 1) % Capacity;
                if (size < Capacity) size++;
                until = Time.unscaledTime + HoldSeconds;
            }

            public void Draw()
            {
                if (size == 0 || Time.unscaledTime > until) return;
                var last = samples[(cursor + Capacity - 1) % Capacity];
                Gizmos.color = Color.cyan;
                for (int i = 0; i < size; i++) Gizmos.DrawLine(samples[i].Previous, samples[i].Current);
                Gizmos.DrawWireSphere(last.Previous, last.Radius);
                Gizmos.color = last.Ended ? Color.yellow : Color.green;
                Gizmos.DrawLine(last.Previous, last.Current);
                Gizmos.DrawWireSphere(last.Current, last.Radius);
            }
        }
#endif
    }
}
