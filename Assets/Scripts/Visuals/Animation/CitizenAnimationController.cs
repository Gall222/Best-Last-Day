using Components;
using Visuals.Instances;

namespace Visuals.Animation
{
    public sealed class CitizenAnimationController
    {
        private readonly CitizenAnimationSelector _selector;
        private readonly CitizenAnimatorDriver _animatorDriver;

        public CitizenAnimationController()
        {
            _selector = new CitizenAnimationSelector();
            _animatorDriver = new CitizenAnimatorDriver();
        }

        public void UpdateAnimation(
            CitizenVisualInstance visual,
            CitizenState citizenState,
            BodyState bodyState,
            LyingPose lyingPose)
        {
            if (visual == null || visual.Animator == null)
                return;

            CitizenAnimationState animationState =
                _selector.GetAnimationState(
                    citizenState,
                    bodyState,
                    lyingPose
                );

            _animatorDriver.Play(visual, animationState);
        }
        
        public bool IsAnimationFinished(
            CitizenVisualInstance visual,
            CitizenState citizenState,
            BodyState bodyState,
            LyingPose lyingPose)
        {
            if (bodyState != BodyState.Falling &&
                bodyState != BodyState.GettingUp)
                return false;

            CitizenAnimationState animationState =
                _selector.GetAnimationState(
                    citizenState,
                    bodyState,
                    lyingPose
                );

            return _animatorDriver.IsAnimationFinished(
                visual,
                animationState
            );
        }
    }
}