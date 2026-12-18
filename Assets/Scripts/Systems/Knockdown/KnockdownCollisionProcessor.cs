using Components;
using Unity.Entities;

namespace Systems.Knockdown
{
    public static class KnockdownCollisionProcessor
    {
        private const float CollisionCooldownDuration = 0.5f;
        public static void ProcessPair(
            Entity entityA,
            Entity entityB,
            KnockdownSource sourceA,
            KnockdownSource sourceB,
            ref KnockdownTarget targetA,
            ref KnockdownTarget targetB,
            CitizenState stateA,
            CitizenState stateB,
            bool fromA,
            bool fromB,
            bool zombieA,
            bool zombieB,
            in KnockdownConfig config,
            DynamicBuffer<KnockdownEvent> events)
        {
            bool panicCollision =
                stateA == CitizenState.Panic ||
                stateB == CitizenState.Panic;

            // A сбивает B.
            bool canAffectB = fromA &&
                KnockdownCollisionCalculator.CanAffectTarget(
                    sourceA.Enabled != 0,
                    targetA.State,
                    targetB.State,
                    targetB.CollisionCooldown
                );

            // B сбивает A.
            bool canAffectA = fromB &&
                KnockdownCollisionCalculator.CanAffectTarget(
                    sourceB.Enabled != 0,
                    targetB.State,
                    targetA.State,
                    targetA.CollisionCooldown
                );

            if (canAffectB)
            {
                float baseChance =
                    KnockdownCollisionCalculator.GetBaseChance(
                        zombieA,
                        panicCollision,
                        config
                    );

                float chance =
                    KnockdownCollisionCalculator.CalculateChance(
                        baseChance,
                        sourceA.CollisionModifier,
                        targetB.Susceptibility
                    );

                if (chance > 0f)
                {
                    events.Add(new KnockdownEvent
                    {
                        Source = entityA,
                        Target = entityB,
                        Chance = chance,
                        Accepted = 0
                    });

                    targetB.CollisionCooldown = CollisionCooldownDuration;
                }
            }

            if (canAffectA)
            {
                float baseChance =
                    KnockdownCollisionCalculator.GetBaseChance(
                        zombieB,
                        panicCollision,
                        config
                    );

                float chance =
                    KnockdownCollisionCalculator.CalculateChance(
                        baseChance,
                        sourceB.CollisionModifier,
                        targetA.Susceptibility
                    );

                if (chance > 0f)
                {
                    events.Add(new KnockdownEvent
                    {
                        Source = entityB,
                        Target = entityA,
                        Chance = chance,
                        Accepted = 0
                    });

                    targetA.CollisionCooldown = CollisionCooldownDuration;
                }
            }
        }
    }
}
