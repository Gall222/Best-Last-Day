using System.Collections.Generic;
using Settings;
using UnityEngine;
using Visuals.Animation.Constants;

namespace Visuals.Animation
{
    // Animation callbacks only record edges. The attack mode determines how contacts are resolved.
    public sealed class AttackAnimationEventReceiver : UnityEngine.MonoBehaviour
    {
        public readonly struct Signal
        {
            public readonly ulong AttackSequence;
            public readonly int WindowIndex;
            public readonly bool Start;
            public readonly bool Forced;
            public readonly int Frame;
            public readonly float ClipTime;

            internal Signal(ulong sequence, int index, bool start, bool forced, float clipTime)
            {
                ClipTime = clipTime;
                AttackSequence = sequence;
                WindowIndex = index;
                Start = start;
                Forced = forced;
                Frame = Time.frameCount;
            }
        }

        private enum Phase : byte { Pending, Open, Closed }

        private Animator animator;
        private AnimationVariantSettings settings;
        private AttackAnimationProfile profile;
        private AnimationClip clip;
        private int layer, stateHash, variant, windowCount;
        private Phase[] phases;
        private List<Signal> signals;
        private bool active;
        private AttackTrajectorySampler sampler;
        internal bool IsSampling => active;
        public bool TryGetSample(int windowIndex, out AttackSphereSample sample)
        {
            sample = default;
            return sampler != null && sampler.TryGet(windowIndex, out sample);
        }

        internal void CapturePose(bool draw)
        {
            if (!active) return;
            if (!animator || !animator.isActiveAndEnabled)
            {
                Interrupt();
                return;
            }
            var state = animator.GetCurrentAnimatorStateInfo(layer);
            if (state.shortNameHash != stateHash && animator.IsInTransition(layer))
                state = animator.GetNextAnimatorStateInfo(layer);
            if (state.shortNameHash == stateHash)
                sampler.Capture(Signals, draw, state.normalizedTime);
        }

#if UNITY_EDITOR
        internal void DrawTrajectory() => sampler?.Draw();
#endif

        public ulong AttackSequence { get; private set; }
        public IReadOnlyList<Signal> Signals => signals ?? (IReadOnlyList<Signal>)System.Array.Empty<Signal>();

        public static AttackAnimationEventReceiver GetOrAdd(Animator animator)
        {
            if (!animator) return null;
            if (!animator.TryGetComponent<AttackAnimationEventReceiver>(out var receiver))
                receiver = animator.gameObject.AddComponent<AttackAnimationEventReceiver>();
            receiver.ResetBinding();
            receiver.animator = animator;
            return receiver;
        }

        internal void Begin(AnimationVariantSettings config, int type, int selectedVariant,
            int attackLayer, int expectedState, AttackAnimationProfile selectedProfile)
        {
            Close("новая атака");
            sampler?.Reset();
            signals?.Clear();
            AttackSequence++;
            settings = config;
            variant = selectedVariant;
            layer = attackLayer;
            stateHash = expectedState;
            profile = selectedProfile;
            if (!profile && type == 101) return; // Neck bite has its own timing.
            clip = profile ? profile.clip : null;
            if (!profile || !profile.IsValid)
            {
                if (settings && settings.logAttackWindows)
                    Debug.LogWarning($"[AttackWindow] AttackSequence={AttackSequence} type={type} variant={variant} — профиль отсутствует, неоднозначен или некорректен", this);
                return;
            }

            windowCount = profile.windows.Count;
            if (phases == null || phases.Length < windowCount) phases = new Phase[windowCount];
            else System.Array.Clear(phases, 0, windowCount);
            signals ??= new List<Signal>(windowCount * 2);
            (sampler ??= new AttackTrajectorySampler()).Begin(animator, profile, AttackSequence);
            active = true;
        }

        public void OnHitWindowStart(AnimationEvent animationEvent) => Receive(animationEvent, true);
        public void OnHitWindowEnd(AnimationEvent animationEvent) => Receive(animationEvent, false);

        private void Receive(AnimationEvent evt, bool start)
        {
            int index = evt?.intParameter ?? -1;
            string rejection = ValidateSource(evt, index);
            if (rejection == null)
            {
                var required = start ? Phase.Pending : Phase.Open;
                if (phases[index] != required)
                    rejection = "повтор или нарушение порядка";
                else
                {
                    var geometry = profile.windows[index]?.geometry;
                    if (!geometry || !geometry.IsValid || !sampler.HasBone(index))
                        rejection = "недоступна кость или геометрия";
                    else
                        Record(index, start, false, evt.time / clip.length);
                }
            }

            if (settings && settings.logAttackWindows)
            {
                var source = evt != null && evt.isFiredByAnimator ? evt.animatorClipInfo.clip : null;
                Debug.Log($"[AttackWindow] {(start ? "Start" : "End")} AttackSequence={AttackSequence} window={index} clip={source?.name} variant={variant} — {rejection ?? "принято"}", this);
            }
        }

        private string ValidateSource(AnimationEvent evt, int index)
        {
            if (!active || !isActiveAndEnabled || !animator || !animator.isActiveAndEnabled)
                return "нет активной атаки";
            if (evt == null || !evt.isFiredByAnimator) return "источник не Animator";
            if (!profile || !clip || evt.animatorClipInfo.clip != clip || evt.animatorClipInfo.weight <= 0f)
                return "посторонний клип или нулевой вес";
            if (index < 0 || index >= windowCount || index >= profile.windows.Count) return "неверный индекс";
            if (!Mathf.Approximately(animator.GetFloat(AnimatorStateHashes.AttackVariant), variant))
                return "другой вариант";
            var source = evt.animatorStateInfo;
            if (source.shortNameHash != stateHash || layer >= animator.layerCount)
                return "другое состояние";
            var current = animator.GetCurrentAnimatorStateInfo(layer);
            if (current.fullPathHash != source.fullPathHash &&
                (!animator.IsInTransition(layer) ||
                 animator.GetNextAnimatorStateInfo(layer).fullPathHash != source.fullPathHash))
                return "состояние вне активного слоя";
            return null;
        }

        private void Record(int index, bool start, bool forced, float clipTime = 0f)
        {
            phases[index] = start ? Phase.Open : Phase.Closed;
            signals.Add(new Signal(AttackSequence, index, start, forced, clipTime));
        }

        internal void Close(string reason)
        {
            if (!active) return;
            active = false;
            for (int i = 0; i < windowCount; i++)
            {
                if (phases[i] != Phase.Open) continue;
                Record(i, false, true);
                sampler.Reset();
                if (settings && settings.logAttackWindows)
                    Debug.Log($"[AttackWindow] End AttackSequence={AttackSequence} window={i} clip={clip?.name} variant={variant} — принудительно, {reason}", this);
            }
        }

        internal void Interrupt()
        {
            Close("прерывание атаки");
            sampler?.Reset();
        }

        internal void ResetBinding()
        {
            Close("смена визуального представления");
            sampler?.Reset();
            signals?.Clear();
            profile = null;
            clip = null;
            settings = null;
        }

        private void OnDisable()
        {
            Close("отключение визуального представления");
            sampler?.Reset();
        }
    }
}
