using UnityEngine;
using Visuals.Instances;
using Random = UnityEngine.Random;

namespace Visuals.Animation
{
    public sealed class CitizenAnimatorDriver
    {
        private static readonly int AnimStateHash =
            Animator.StringToHash("AnimState");

        private static readonly int IdleStateHash =
            Animator.StringToHash("Base Layer.idle");

        private static readonly int WalkingStateHash =
            Animator.StringToHash("Base Layer.walking");

        private static readonly int SlowRunStateHash =
            Animator.StringToHash("Base Layer.slow run");
        
        private static readonly int FallingDownBackHash =
            Animator.StringToHash("Base Layer.Falling Down Back");

        private static readonly int FallingDownFrontHash =
            Animator.StringToHash("Base Layer.Falling Down Front");

        private static readonly int StandUpFromBackHash =
            Animator.StringToHash("Base Layer.Stand Up From Back");

        private static readonly int StandUpFromFaceHash =
            Animator.StringToHash("Base Layer.Stand Up From Face");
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

            Debug.Log(
                $"Play animation: {animationState}, " +
                $"Previous: {visual.LastAnimationState}"
            );
            
            visual.Animator.SetInteger(AnimStateHash, stateValue);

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
                CitizenAnimationState.Idle => IdleStateHash,
                CitizenAnimationState.Walking => WalkingStateHash,
                CitizenAnimationState.SlowRun => SlowRunStateHash,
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
                CitizenAnimationState.FallingDownBack => FallingDownBackHash,
                CitizenAnimationState.FallingDownFront => FallingDownFrontHash,
                CitizenAnimationState.StandUpFromBack => StandUpFromBackHash,
                CitizenAnimationState.StandUpFromFace => StandUpFromFaceHash,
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
    }
}