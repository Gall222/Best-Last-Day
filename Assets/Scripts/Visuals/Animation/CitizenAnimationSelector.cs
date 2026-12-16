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
                
                CitizenState.Terrified => CitizenAnimationState.Terrified,
                
                _ => CitizenAnimationState.Idle
            };
        }
        
        public CitizenAnimationState GetAnimationState(
            CitizenState citizenState,
            BodyState bodyState,
            LyingPose lyingPose,
            bool showTerrified = false)
        {
            switch (bodyState)
            {
                case BodyState.Falling:
                    return lyingPose == LyingPose.Back
                        ? CitizenAnimationState.FallingDownBack
                        : CitizenAnimationState.FallingDownFront;

                case BodyState.Lying:
                    return CitizenAnimationState.None;

                case BodyState.GettingUp:
                    return lyingPose == LyingPose.Back
                        ? CitizenAnimationState.StandUpFromBack
                        : CitizenAnimationState.StandUpFromFace;

                case BodyState.Standing:
                default:
                    return showTerrified && citizenState == CitizenState.Panic
                        ? CitizenAnimationState.Terrified
                        : GetAnimationState(citizenState);
            }
        }
        
        public CitizenAnimationState GetZombieAnimationState(
            bool isMoving,
            bool isRunning,
            bool isCrawling = false)
        {
            if (isCrawling)
                return CitizenAnimationState.ZombieCrawl;

            if (!isMoving)
                return CitizenAnimationState.ZombieIdle;

            return isRunning
                ? CitizenAnimationState.ZombieRun
                : CitizenAnimationState.ZombieWalk;
        }
    }
}