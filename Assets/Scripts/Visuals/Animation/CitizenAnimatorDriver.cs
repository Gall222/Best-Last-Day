using Settings;
using UnityEngine;
using Visuals.Instances;
using Random = UnityEngine.Random;
using Visuals.Animation.Constants;

namespace Visuals.Animation
{
    public sealed class CitizenAnimatorDriver
    {
        private static readonly int AimHash = Animator.StringToHash("IsAiming");

        internal static void SetAiming(CitizenVisualInstance visual, bool aiming)
        {
            if (visual.LastAiming == aiming || !visual.Animator || !visual.Animator.runtimeAnimatorController)
                return;

            visual.LastAiming = aiming;
            // Some external visuals use controllers without the optional aim parameter.
            for (int i = 0; i < visual.Animator.parameterCount; i++)
            {
                var parameter = visual.Animator.GetParameter(i);
                if (parameter.nameHash != AimHash || parameter.type != AnimatorControllerParameterType.Bool)
                    continue;
                visual.Animator.SetBool(AimHash, aiming);
                return;
            }
        }

        internal const int HumanHand = 1;
        private const int ZombieHand = 100;
        private const int AttackLayer = 1;
        private static readonly int EmptyPath = Animator.StringToHash("UpperBodyAttack.Empty");

        private static readonly int FightIdlePath = Animator.StringToHash("UpperBodyAttack.Fight Idle");

        private static bool Ready(AnimatorStateInfo state, int attackType) =>
            state.shortNameHash == AnimatorStateHashes.UpperBodyAttackEmpty ||
            (attackType == HumanHand && state.fullPathHash == FightIdlePath);

        public static bool EnteringHandAttack(Animator animator) =>
            animator.GetCurrentAnimatorStateInfo(AttackLayer).shortNameHash == AnimatorStateHashes.HumanHandAttack ||
            (animator.IsInTransition(AttackLayer) &&
             animator.GetNextAnimatorStateInfo(AttackLayer).shortNameHash == AnimatorStateHashes.HumanHandAttack);

        public enum AttackStartStatus : byte
        {
            Waiting,
            Started,
            Unavailable
        }

        private readonly AnimationVariantSettings _variantSettings;
        private readonly AnimationVariantSettings.Binding _human, _zombie;

        public CitizenAnimatorDriver(AnimationVariantSettings variantSettings)
        {
            _variantSettings = variantSettings;
            if (!variantSettings) return;
            if (variantSettings.humanHand?.Ready() == true) _human = variantSettings.humanHand;
            if (variantSettings.zombieHand?.Ready() == true) _zombie = variantSettings.zombieHand;
            if (_human == null || _zombie == null)
                Debug.LogError("Проверьте наборы атак и выполните Tools → Combat → Synchronize Attack Animations.", variantSettings);
        }

        // Zero is the inactive sentinel. Ordinary locomotion uses the forward child.
        private static void UpdateDirection(CitizenVisualInstance visual, Vector2 direction)
        {
            const float smoothingSeconds = 0.045f;
            bool reset = visual.LastAnimationState == -1;
            if (direction == Vector2.zero)
            {
                if (!reset && visual.BlendDirection == Vector2.zero) return;
                visual.BlendDirection = Vector2.zero;
                direction = Vector2.up;
            }
            else
            {
                if (!reset && visual.BlendDirection != Vector2.zero)
                {
                    float weight = 1f - Mathf.Exp(-Time.deltaTime / smoothingSeconds);
                    direction = Vector2.Lerp(visual.BlendDirection, direction, weight);
                }
                visual.BlendDirection = direction;
            }
            visual.Animator.SetFloat(AnimatorStateHashes.MoveX, direction.x);
            visual.Animator.SetFloat(AnimatorStateHashes.MoveY, direction.y);
        }

        public void Play(
            CitizenVisualInstance visual,
            CitizenAnimationState animationState,
            Vector2 direction = default)
        {
            if (visual == null || visual.Animator == null)
                return;

            bool moving = animationState == CitizenAnimationState.Walking ||
                          animationState == CitizenAnimationState.SlowRun ||
                          animationState == CitizenAnimationState.ZombieWalk;
            UpdateDirection(visual, moving ? direction : default);

            if (animationState == CitizenAnimationState.None)
            {
                visual.LastAnimationState = (int)animationState;
                return;
            }

            int stateValue = (int)animationState;

            if (visual.LastAnimationState == stateValue)
                return;

            visual.LastReportedFinishedAnimation = -1;

            bool isFirstAnimation = visual.LastAnimationState == -1;

            visual.Animator.SetInteger(AnimatorStateHashes.AnimState, stateValue);

            if (isFirstAnimation)
                PlayRandomAnimationPhase(visual.Animator, animationState);

            visual.LastAnimationState = stateValue;
        }

        private void PlayRandomAnimationPhase(
            Animator animator,
            CitizenAnimationState animationState)
        {
            int stateHash = animationState switch
            {
                CitizenAnimationState.Idle => AnimatorStateHashes.Idle,
                CitizenAnimationState.Walking => AnimatorStateHashes.Walking,
                CitizenAnimationState.SlowRun => AnimatorStateHashes.SlowRun,

                CitizenAnimationState.ZombieIdle => AnimatorStateHashes.ZombieIdle,
                CitizenAnimationState.ZombieCrawl => AnimatorStateHashes.ZombieCrawl,
                CitizenAnimationState.ZombieWalk => AnimatorStateHashes.ZombieWalk,
                CitizenAnimationState.ZombieRun => AnimatorStateHashes.ZombieRun,

                _ => 0
            };

            if (stateHash == 0)
                return;

            animator.Play(stateHash, 0, Random.value);
        }

        public bool IsCurrentAnimationFinished(CitizenVisualInstance visual)
        {
            if (visual == null || visual.Animator == null)
                return false;

            AnimatorStateInfo stateInfo =
                visual.Animator.GetCurrentAnimatorStateInfo(0);

            return !visual.Animator.IsInTransition(0) &&
                   stateInfo.normalizedTime >= 1f;
        }

        public bool IsAnimationFinished(
            CitizenVisualInstance visual,
            CitizenAnimationState animationState)
        {
            if (visual == null || visual.Animator == null)
                return false;

            int expectedHash = animationState switch
            {
                CitizenAnimationState.FallingDownBack => AnimatorStateHashes.FallingDownBack,
                CitizenAnimationState.FallingDownFront => AnimatorStateHashes.FallingDownFront,
                CitizenAnimationState.StandUpFromBack => AnimatorStateHashes.StandUpFromBack,
                CitizenAnimationState.StandUpFromFace => AnimatorStateHashes.StandUpFromFace,
                _ => 0
            };

            if (expectedHash == 0)
                return false;

            Animator animator = visual.Animator;

            if (animator.IsInTransition(0))
                return false;

            AnimatorStateInfo stateInfo =
                animator.GetCurrentAnimatorStateInfo(0);

            return stateInfo.fullPathHash == expectedHash &&
                   stateInfo.normalizedTime >= 1f;
        }

        public AttackStartStatus UpdateUpperBodyAttackStart(
            CitizenVisualInstance visual,
            int attackType, bool manualZombie = false)
        {
            if (visual == null || visual.Animator == null)
                return AttackStartStatus.Unavailable;

            if (attackType <= 0)
                return AttackStartStatus.Unavailable;

            Animator animator = visual.Animator;
            int expectedStateHash = GetAttackStateHash(attackType);
            if (expectedStateHash == 0)
                return AttackStartStatus.Unavailable;

            if (!visual.UpperBodyAttackRequested &&
                !visual.UpperBodyAttackStarted)
            {
                if (animator.IsInTransition(AttackLayer) ||
                    !Ready(animator.GetCurrentAnimatorStateInfo(AttackLayer), attackType) ||
                    animator.GetInteger(AnimatorStateHashes.UpperBodyAttack) != 0)
                    return AttackStartStatus.Waiting;

                AttackAnimationProfile selected = null;
                int variant = 0;
                if (attackType == HumanHand || attackType == ZombieHand)
                {
                    var binding = attackType == HumanHand ? _human : _zombie;
                    if (binding == null || !binding.TryPick(out selected, out variant))
                        return AttackStartStatus.Unavailable;
                    animator.SetFloat(AnimatorStateHashes.AttackVariant, variant);
                }
                visual.AttackProfile = selected;
                visual.AttackVariant = variant;
                visual.UpperBodyAttackHitReported = false;
                visual.UpperBodyAttackFinishing = false;
                visual.UpperBodyAttackType = attackType;
                visual.UpperBodyAttackRequested = true;

                visual.HitMode = manualZombie && attackType == ZombieHand
                    ? AttackHitMode.HitWindows : AttackHitMode.NormalizedTime;
                if (visual.AttackEvents)
                    visual.AttackEvents.Begin(_variantSettings, attackType, variant, AttackLayer, expectedStateHash, selected);
                animator.SetInteger(AnimatorStateHashes.UpperBodyAttack, attackType);
                return AttackStartStatus.Waiting;
            }

            if (visual.UpperBodyAttackType != attackType)
                return AttackStartStatus.Waiting;

            if (!animator.IsInTransition(AttackLayer) &&
                animator.GetCurrentAnimatorStateInfo(AttackLayer).shortNameHash == expectedStateHash)
            {
                visual.UpperBodyAttackRequested = false;
                visual.UpperBodyAttackStarted = true;
                // Both human return transitions test the parameter at exit time 1.
                if (attackType == HumanHand)
                    ResetUpperBodyAttack(visual);
                return AttackStartStatus.Started;
            }

            return AttackStartStatus.Waiting;
        }

        public void ResetUpperBodyAttack(CitizenVisualInstance visual)
        {
            if (visual == null || visual.Animator == null)
                return;

            visual.Animator.SetInteger(
                AnimatorStateHashes.UpperBodyAttack,
                0
            );
        }

        public void CancelUpperBodyAttack(CitizenVisualInstance visual)
        {
            if (visual == null)
                return;

            if (visual.Animator != null && visual.Animator.isActiveAndEnabled && visual.UpperBodyAttackType != 0 &&
                (visual.Animator.IsInTransition(AttackLayer) ||
                 visual.Animator.GetCurrentAnimatorStateInfo(AttackLayer).shortNameHash != AnimatorStateHashes.UpperBodyAttackEmpty))
                visual.Animator.Play(EmptyPath, AttackLayer, 0f);
            if (visual.AttackEvents) visual.AttackEvents.Interrupt();
            ClearAttack(visual);
        }

        private void ClearAttack(CitizenVisualInstance visual)
        {
            if (visual.AttackEvents) visual.AttackEvents.Close("завершение анимации");
            ResetUpperBodyAttack(visual);
            visual.UpperBodyAttackRequested = false;
            visual.UpperBodyAttackStarted = false;
            visual.UpperBodyAttackFinishing = false;
            visual.UpperBodyAttackHitReported = false;
            visual.AttackProfile = null;
            visual.UpperBodyAttackType = 0;
        }

        public bool UpdateUpperBodyAttack(CitizenVisualInstance visual)
        {
            if (visual == null || visual.Animator == null)
                return false;

            Animator animator = visual.Animator;

            if (!visual.UpperBodyAttackStarted)
                return false;

            if (visual.UpperBodyAttackType == HumanHand)
            {
                if (animator.IsInTransition(AttackLayer))
                    return false;
                var current = animator.GetCurrentAnimatorStateInfo(AttackLayer);
                if (!Ready(current, HumanHand))
                {
                    if (current.normalizedTime < 1f)
                        return false;
                    // A long frame can skip the exit condition.
                    animator.Play(visual.LastAiming == true ? FightIdlePath : EmptyPath, AttackLayer, 0f);
                }
                ClearAttack(visual);
                return true;
            }

            if (visual.UpperBodyAttackFinishing)
            {
                AnimatorStateInfo currentState =
                    animator.GetCurrentAnimatorStateInfo(AttackLayer);

                if (animator.IsInTransition(AttackLayer))
                    return false;

                if (currentState.shortNameHash ==
                    AnimatorStateHashes.UpperBodyAttackEmpty)
                {
                    if (visual.AttackEvents) visual.AttackEvents.Close("завершение анимации");
                    visual.UpperBodyAttackFinishing = false;
                    visual.UpperBodyAttackStarted = false;
                    visual.UpperBodyAttackHitReported = false;
                    visual.AttackProfile = null;
                    visual.UpperBodyAttackType = 0;
                    return true;
                }

                return false;
            }

            AnimatorStateInfo stateInfo =
                animator.GetCurrentAnimatorStateInfo(AttackLayer);

            if (IsAttackState(stateInfo, visual.UpperBodyAttackType) &&
                !animator.IsInTransition(AttackLayer) &&
                stateInfo.normalizedTime >= 1f)
            {
                visual.UpperBodyAttackFinishing = true;
                ResetUpperBodyAttack(visual);
            }

            return false;
        }

        public bool IsUpperBodyAttackHitTime(CitizenVisualInstance visual) =>
            IsUpperBodyAttackHitTime(visual, out _, out _);

        internal bool IsUpperBodyAttackHitTime(CitizenVisualInstance visual, out int variant, out float normalizedTime)
        {
            variant = 0;
            normalizedTime = 0f;
            if (visual == null || visual.Animator == null || !visual.UpperBodyAttackStarted ||
                visual.HitMode != AttackHitMode.NormalizedTime || visual.UpperBodyAttackHitReported)
                return false;

            Animator animator = visual.Animator;
            bool human = visual.UpperBodyAttackType == HumanHand;
            if (!human && animator.IsInTransition(AttackLayer))
                return false;

            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(AttackLayer);
            if (!IsAttackState(stateInfo, visual.UpperBodyAttackType))
                return false;

            normalizedTime = stateInfo.normalizedTime;
            float contact;
            if (human || visual.UpperBodyAttackType == ZombieHand)
            {
                if (!visual.AttackProfile) return false;
                variant = visual.AttackVariant;
                contact = visual.AttackProfile.normalizedHitTime;
            }
            else
                contact = 0.5f; // Preserve the existing ZombieNeckBite timing.

            if (normalizedTime < contact)
                return false;

            visual.UpperBodyAttackHitReported = true;

            return true;
        }

        private static bool IsAttackState(
            AnimatorStateInfo stateInfo,
            int attackType)
        {
            return stateInfo.shortNameHash == GetAttackStateHash(attackType);
        }

        private static int GetAttackStateHash(int attackType)
        {
            return attackType switch
            {
                HumanHand => AnimatorStateHashes.HumanHandAttack,
                ZombieHand => AnimatorStateHashes.ZombieHandAttack,
                101 => AnimatorStateHashes.ZombieNeckBite,
                _ => 0
            };
        }


    }
}
