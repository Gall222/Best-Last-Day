using Components;
using Unity.Mathematics;

namespace Systems.Knockdown
{
    public static class KnockdownCollisionCalculator
    {
        public static float CalculateChance(
            float baseChance,
            float collisionModifier,
            float susceptibility)
        {
            return math.saturate(
                baseChance *
                collisionModifier *
                susceptibility
            );
        }

        public static float GetBaseChance(
            bool isZombie,
            bool panicCollision,
            in KnockdownConfig config)
        {
            if (isZombie)
                return config.ZombieCollisionChance;

            return panicCollision
                ? config.PanicCollisionChance
                : config.CitizenCollisionChance;
        }
        
        public static bool CanAffectTarget(
            bool sourceEnabled,
            BodyState sourceState,
            BodyState targetState,
            float targetCooldown)
        {
            return sourceEnabled &&
                   sourceState == BodyState.Standing &&
                   targetState == BodyState.Standing &&
                   targetCooldown <= 0f;
        }
        
        public static bool CanCauseKnockdown(
            CitizenState stateA,
            CitizenState stateB,
            bool zombieA,
            bool zombieB)
        {
            if (stateA == CitizenState.Dead || stateB == CitizenState.Dead)
                return false;

            bool panicCollision =
                stateA == CitizenState.Panic ||
                stateB == CitizenState.Panic;

            return panicCollision || zombieA || zombieB;
        }
        
        public static bool IsOverlapping(
            float2 positionA,
            float2 positionB,
            float radiusA,
            float radiusB)
        {
            float combinedRadius = radiusA + radiusB;

            return math.distancesq(positionA, positionB) <=
                   combinedRadius * combinedRadius;
        }
    }
}