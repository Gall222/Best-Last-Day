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
        
        // Normal speeds are measured along the line of centres at the start of the step.
        // A new contact requires previous separation, so a failed roll cannot repeat in place.
        internal static bool TryImpact(in KnockdownSource a, in KnockdownSource b,
            float2 positionA, float2 positionB, float combinedRadius, float stepTime,
            float threshold, out bool fromA, out bool fromB)
        {
            fromA = fromB = false;
            if (a.HasPreviousPosition == 0 || b.HasPreviousPosition == 0 || stepTime <= 0f)
                return false;

            float2 separation = b.PreviousPosition - a.PreviousPosition;
            float distanceSq = math.lengthsq(separation);
            if (distanceSq <= combinedRadius * combinedRadius)
                return false;

            float2 normal = separation * math.rsqrt(distanceSq);
            float speedA = math.dot(positionA - a.PreviousPosition, normal) / stepTime;
            float speedB = math.dot(positionB - b.PreviousPosition, -normal) / stepTime;
            if (speedA + speedB < threshold)
                return false;

            fromA = speedA > 0f && speedA >= threshold;
            fromB = speedB > 0f && speedB >= threshold;
            return fromA || fromB;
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