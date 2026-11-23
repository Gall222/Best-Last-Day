using Components;

namespace Visuals.Animation
{
    public sealed class CitizenAnimationSelector
    {
        public CitizenAnimationState GetAnimationState(CitizenState state)
        {
            return state switch
            {
                CitizenState.Idle => CitizenAnimationState.Idle,
                CitizenState.Walking => CitizenAnimationState.Walking,
                CitizenState.Talking => CitizenAnimationState.Talking,
                CitizenState.Injured => CitizenAnimationState.InjuredWalk,
                CitizenState.Panic => CitizenAnimationState.SlowRun,

                // Смерть пока не привязываем к AnimState:
                // для неё позже предусмотрим отдельную анимационную логику.
                CitizenState.Dead => CitizenAnimationState.Idle,

                _ => CitizenAnimationState.Idle
            };
        }
        
        public CitizenAnimationState GetAnimationState(
            CitizenState citizenState,
            BodyState bodyState,
            FallDirection fallDirection)
        {
            switch (bodyState)
            {
                case BodyState.Falling:
                    return fallDirection == FallDirection.Back
                        ? CitizenAnimationState.FallingDownBack
                        : CitizenAnimationState.FallingDownFront;

                case BodyState.Lying:
                    return CitizenAnimationState.None;

                case BodyState.GettingUp:
                    return fallDirection == FallDirection.Back
                        ? CitizenAnimationState.StandUpFromBack
                        : CitizenAnimationState.StandUpFromFace;

                case BodyState.Standing:
                default:
                    return GetAnimationState(citizenState);
            }
        }
    }
}