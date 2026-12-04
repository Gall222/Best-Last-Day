using Settings;
using UnityEngine;
using Visuals.Instances;
using Random = UnityEngine.Random;
using Visuals.Animation.Constants;

namespace Visuals.Animation
{
    public sealed class CitizenAnimatorDriver
    {
        private readonly AnimationVariantSettings _variantSettings;
        
        private static readonly int[] AttackStateHashes =
        {
            Animator.StringToHash("HumanHandAttack"),
            Animator.StringToHash("ZombieHandAttack"),
            Animator.StringToHash("ZombieNeckBite")
        };
        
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
        
        public void PlayUpperBodyAttack(
            CitizenVisualInstance visual,
            int attackType)
        {
            if (visual == null || visual.Animator == null)
                return;

            if (attackType <= 0)
                return;

            if (visual.Animator.GetInteger(
                    AnimatorStateHashes.UpperBodyAttack) == attackType)
                return;
            
            visual.UpperBodyAttackStarted = false;
            visual.UpperBodyAttackHitReported = false;
            visual.UpperBodyAttackFinishing = false;
            SetRandomAttackVariant(visual.Animator, attackType);
            
            visual.Animator.SetInteger(
                AnimatorStateHashes.UpperBodyAttack,
                attackType
            );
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
        
        public bool UpdateUpperBodyAttack(CitizenVisualInstance visual)
        {
            if (visual == null || visual.Animator == null)
                return false;

            const int attackLayer = 1;

            Animator animator = visual.Animator;

            if (visual.UpperBodyAttackFinishing)
            {
                if (animator.IsInTransition(attackLayer))
                    return false;

                AnimatorStateInfo currentState =
                    animator.GetCurrentAnimatorStateInfo(attackLayer);

                if (!IsAttackState(currentState))
                {
                    visual.UpperBodyAttackFinishing = false;
                    visual.UpperBodyAttackStarted = false;
                    return true;
                }

                return false;
            }

            int attackType = animator.GetInteger(
                AnimatorStateHashes.UpperBodyAttack);

            if (attackType == 0)
                return false;

            AnimatorStateInfo stateInfo =
                animator.GetCurrentAnimatorStateInfo(attackLayer);

            if (IsAttackState(stateInfo))
                visual.UpperBodyAttackStarted = true;

            if (visual.UpperBodyAttackStarted &&
                IsAttackState(stateInfo) &&
                !animator.IsInTransition(attackLayer) &&
                stateInfo.normalizedTime >= 1f)
            {
                visual.UpperBodyAttackFinishing = true;

                ResetUpperBodyAttack(visual);

                return false;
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
                stateInfo.normalizedTime < 0.5f)
                return false;

            visual.UpperBodyAttackHitReported = true;
            
            return true;
        }
        
        private static bool IsAttackState(AnimatorStateInfo stateInfo)
        {
            foreach (int stateHash in AttackStateHashes)
            {
                if (stateInfo.shortNameHash == stateHash)
                    return true;
            }

            return false;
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