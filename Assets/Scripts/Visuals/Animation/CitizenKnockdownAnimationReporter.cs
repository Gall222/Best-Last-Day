using Components;
using Unity.Entities;
using Visuals.Instances;

namespace Visuals.Animation
{
    public sealed class CitizenKnockdownAnimationReporter
    {
        private readonly CitizenAnimationController _animationController;

        public CitizenKnockdownAnimationReporter(
            CitizenAnimationController animationController)
        {
            _animationController = animationController;
        }

        public void Update(
            EntityManager entityManager,
            Entity entity,
            CitizenVisualInstance visual,
            CitizenState citizenState,
            KnockdownTarget knockdownTarget)
        {
            BodyState bodyState = knockdownTarget.State;

            if (bodyState != BodyState.Falling &&
                bodyState != BodyState.GettingUp)
                return;

            if (visual.LastReportedFinishedAnimation == (int)bodyState)
                return;

            if (!_animationController.IsAnimationFinished(
                    visual,
                    citizenState,
                    bodyState,
                    knockdownTarget.LyingPose))
                return;

            if (bodyState == BodyState.Falling)
                knockdownTarget.FallAnimationFinished = 1;
            else
                knockdownTarget.GetUpAnimationFinished = 1;

            entityManager.SetComponentData(entity, knockdownTarget);

            visual.LastReportedFinishedAnimation = (int)bodyState;
        }
    }
}