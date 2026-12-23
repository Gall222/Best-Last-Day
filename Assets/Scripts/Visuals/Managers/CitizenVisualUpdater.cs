using Components;
using Visuals.Animation;
using Visuals.Instances;

namespace Visuals.Managers
{
    public sealed class CitizenVisualUpdater
    {
        private readonly CitizenAnimationController _animationController;

        public CitizenVisualUpdater(
            CitizenAnimationController animationController)
        {
            _animationController = animationController;
        }

        public void Update(
            CitizenVisualInstance visual,
            CitizenState state,
            KnockdownTarget bodyState,
            bool showTerrified, CitizenAnimationState locomotion = CitizenAnimationState.None,
            UnityEngine.Vector2 direction = default)
        {
            _animationController.UpdateAnimation(
                visual,
                state,
                bodyState.State,
                bodyState.LyingPose,
                showTerrified, locomotion, direction);
        }
    }
}
