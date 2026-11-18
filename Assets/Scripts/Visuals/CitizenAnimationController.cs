
using Components;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Visuals
{
    public sealed class CitizenAnimationController
    {
        private static readonly int AnimStateHash =
            Animator.StringToHash("AnimState");

        private static readonly int IdleStateHash =
            Animator.StringToHash("Base Layer.idle");

        private static readonly int WalkingStateHash =
            Animator.StringToHash("Base Layer.walking");

        private static readonly int SlowRunStateHash =
            Animator.StringToHash("Base Layer.slow run");

        public void UpdateAnimation(
            CitizenVisualInstance visual,
            CitizenState state)
        {
            if (visual.Animator == null)
                return;

            int animationState = GetAnimationState(state);

            if (visual.LastAnimationState == animationState)
                return;

            bool isFirstAnimation = visual.LastAnimationState == -1;

            visual.Animator.SetInteger(
                AnimStateHash,
                animationState
            );

            if (isFirstAnimation)
            {
                PlayRandomAnimationPhase(
                    visual.Animator,
                    animationState
                );
            }

            visual.LastAnimationState = animationState;
        }

        private void PlayRandomAnimationPhase(
            Animator animator,
            int animationState)
        {
            int stateHash = animationState switch
            {
                0 => IdleStateHash,
                1 => WalkingStateHash,
                4 => SlowRunStateHash,
                _ => 0
            };

            if (stateHash == 0)
                return;

            animator.Play(
                stateHash,
                0,
                Random.value
            );
        }

        private int GetAnimationState(CitizenState state)
        {
            return state switch
            {
                CitizenState.Idle => 0,
                CitizenState.Walking => 1,
                CitizenState.Talking => 2,
                CitizenState.Injured => 3,
                CitizenState.Panic => 4,
                CitizenState.Dead => 6,
                _ => 0
            };
        }
    }
}
