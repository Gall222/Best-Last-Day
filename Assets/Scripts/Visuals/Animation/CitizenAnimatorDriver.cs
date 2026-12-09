using Settings;
using UnityEngine;
using Visuals.Instances;
using Random = UnityEngine.Random;
using Visuals.Animation.Constants;

namespace Visuals.Animation
{
    public sealed class CitizenAnimatorDriver
    {
        public enum AttackStartStatus : byte
        {
            Waiting,
            Started,
            Unavailable
        }

        private readonly AnimationVariantSettings _variantSettings;

        public CitizenAnimatorDriver(AnimationVariantSettings variantSettings)
        {
            _variantSettings = variantSettings;
        }

        public void Play(
            CitizenVisualInstance visual,
            CitizenAnimationState animationState)
        {
            if (visual == null || visual.Animator == null)
                return;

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
            int attackType)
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
                if (animator.IsInTransition(1) ||
                    animator.GetCurrentAnimatorStateInfo(1).shortNameHash !=
                    AnimatorStateHashes.UpperBodyAttackEmpty ||
                    animator.GetInteger(AnimatorStateHashes.UpperBodyAttack) != 0)
                    return AttackStartStatus.Waiting;

                visual.UpperBodyAttackHitReported = false;
                visual.UpperBodyAttackFinishing = false;
                visual.UpperBodyAttackType = attackType;
                visual.UpperBodyAttackRequested = true;
                SetRandomAttackVariant(animator, attackType);
                animator.SetInteger(AnimatorStateHashes.UpperBodyAttack, attackType);
                return AttackStartStatus.Waiting;
            }

            if (visual.UpperBodyAttackType != attackType)
                return AttackStartStatus.Waiting;

            if (!animator.IsInTransition(1) &&
                animator.GetCurrentAnimatorStateInfo(1).shortNameHash == expectedStateHash)
            {
                visual.UpperBodyAttackRequested = false;
                visual.UpperBodyAttackStarted = true;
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

            ResetUpperBodyAttack(visual);
            visual.UpperBodyAttackRequested = false;
            visual.UpperBodyAttackStarted = false;
            visual.UpperBodyAttackFinishing = false;
            visual.UpperBodyAttackHitReported = false;
            visual.UpperBodyAttackType = 0;
        }

        public bool UpdateUpperBodyAttack(CitizenVisualInstance visual)
        {
            if (visual == null || visual.Animator == null)
                return false;

            const int attackLayer = 1;

            Animator animator = visual.Animator;

            if (!visual.UpperBodyAttackStarted)
                return false;

            if (visual.UpperBodyAttackFinishing)
            {
                AnimatorStateInfo currentState =
                    animator.GetCurrentAnimatorStateInfo(attackLayer);

                if (animator.IsInTransition(attackLayer))
                    return false;

                if (currentState.shortNameHash ==
                    AnimatorStateHashes.UpperBodyAttackEmpty)
                {
                    visual.UpperBodyAttackFinishing = false;
                    visual.UpperBodyAttackStarted = false;
                    visual.UpperBodyAttackHitReported = false;
                    visual.UpperBodyAttackType = 0;
                    return true;
                }

                return false;
            }

            AnimatorStateInfo stateInfo =
                animator.GetCurrentAnimatorStateInfo(attackLayer);

            if (IsAttackState(stateInfo, visual.UpperBodyAttackType) &&
                !animator.IsInTransition(attackLayer) &&
                stateInfo.normalizedTime >= 1f)
            {
                visual.UpperBodyAttackFinishing = true;
                ResetUpperBodyAttack(visual);
            }

            return false;
        }

        public bool IsUpperBodyAttackHitTime(CitizenVisualInstance visual)
        {
            if (visual == null || visual.Animator == null ||
                visual.UpperBodyAttackHitReported)
                return false;

            const int attackLayer = 1;

            Animator animator = visual.Animator;

            if (animator.IsInTransition(attackLayer))
                return false;

            AnimatorStateInfo stateInfo =
                animator.GetCurrentAnimatorStateInfo(attackLayer);

            if (!visual.UpperBodyAttackStarted ||
                !IsAttackState(stateInfo, visual.UpperBodyAttackType) ||
                stateInfo.normalizedTime < 0.5f)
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
                1 => AnimatorStateHashes.HumanHandAttack,
                100 => AnimatorStateHashes.ZombieHandAttack,
                101 => AnimatorStateHashes.ZombieNeckBite,
                _ => 0
            };
        }

        private void SetRandomAttackVariant(
            Animator animator,
            int attackType)
        {
            int variantCount = attackType switch
            {
                1 => _variantSettings.humanHandAttackVariants,
                100 => _variantSettings.zombieHandAttackVariants,
                _ => 0
            };

            if (variantCount <= 0)
                return;

            int variant = Random.Range(0, variantCount);

            animator.SetFloat(
                AnimatorStateHashes.AttackVariant,
                variant
            );
        }
    }
}
