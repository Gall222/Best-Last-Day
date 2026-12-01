using UnityEngine;
using Visuals.Instances;
using Random = UnityEngine.Random;
using Visuals.Animation.Constants;

namespace Visuals.Animation
{
    public sealed class CitizenAnimatorDriver
    {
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

            int attackType = visual.Animator.GetInteger(
                AnimatorStateHashes.UpperBodyAttack);

            if (attackType == 0)
                return false;

            const int attackLayer = 1;

            Animator animator = visual.Animator;

            AnimatorStateInfo stateInfo =
                animator.GetCurrentAnimatorStateInfo(attackLayer);

            var clips = animator.GetCurrentAnimatorClipInfo(attackLayer);

            bool isAttackClip = false;

            foreach (var clipInfo in clips)
            {
                if (clipInfo.clip.name == "zombie attack")
                {
                    isAttackClip = true;
                    break;
                }
            }

            if (isAttackClip)
                visual.UpperBodyAttackStarted = true;

            if (visual.UpperBodyAttackStarted &&
                isAttackClip &&
                !animator.IsInTransition(attackLayer) &&
                stateInfo.normalizedTime >= 1f)
            {
                ResetUpperBodyAttack(visual);
                visual.UpperBodyAttackStarted = false;
                return true;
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
    }
}