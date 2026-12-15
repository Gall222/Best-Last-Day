namespace Visuals.Animation
{
    public enum CitizenAnimationState
    {
        None = -1,
        
        Idle = 0,
        Walking = 1,
        Talking = 2,
        InjuredWalk = 3,
        SlowRun = 4,
        FastRun = 5,

        FallingDownBack = 6,
        FallingDownFront = 7,

        StandUpFromBack = 8,
        StandUpFromFace = 9,
        Terrified = 10,
        
        
        ZombieIdle = 100,
        ZombieCrawl = 101,
        ZombieWalk = 102,
        ZombieRun = 103
    }
}