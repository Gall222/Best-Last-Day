using Components;
using Settings;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    public class AgentPerceptionAuthoring : MonoBehaviour
    {
        public AgentPerceptionSettings settings;

        class Baker : Baker<AgentPerceptionAuthoring>
        {
            public override void Bake(AgentPerceptionAuthoring authoring)
            {
                if (authoring.settings == null)
                {
                    Debug.LogError(
                        "AgentPerceptionSettings not assigned!",
                        authoring
                    );
                    return;
                }

                DependsOn(authoring.settings);

                Entity entity = GetEntity(TransformUsageFlags.None);

                AddComponent(entity, new AgentPerceptionConfig
                {
                    DetectionRadius = authoring.settings.detectionRadius,
                    ForgetThreatRadius = authoring.settings.forgetThreatRadius,
                    AttackDistance = authoring.settings.attackDistance,
                    DecisionCooldown = authoring.settings.decisionCooldown,
                    // Panic
                    PanicBaseScore = authoring.settings.panicBaseScore,
                    PanicFearWeight = authoring.settings.panicFearWeight,
                    PanicLowCourageWeight = authoring.settings.panicLowCourageWeight,
                    PanicLowResistanceWeight = authoring.settings.panicLowResistanceWeight,
                    PanicProximityWeight = authoring.settings.panicProximityWeight,
                    WitnessedAttackPanicWeight =
                        authoring.settings.witnessedAttackPanicWeight,
                    // Victim Reaction
                    VictimPanicWeight = authoring.settings.victimPanicWeight,
                    VictimAttackWeight = authoring.settings.victimAttackWeight,

                    // Multiple Zombies
                    PanicPerAdditionalZombieWeight =
                        authoring.settings.panicPerAdditionalZombieWeight,
                    AttackPerAdditionalZombiePenalty =
                        authoring.settings.attackPerAdditionalZombiePenalty,
                    // Attack
                    AttackAggressionWeight = authoring.settings.attackAggressionWeight,
                    AttackCourageWeight = authoring.settings.attackCourageWeight,
                    AttackLowFearWeight = authoring.settings.attackLowFearWeight,
                    AttackFalloffDistance = authoring.settings.attackFalloffDistance,
                    // Observe
                    ObserveCuriosityWeight = authoring.settings.observeCuriosityWeight,
                    ObservePanicResistanceWeight = authoring.settings.observePanicResistanceWeight,
                    ObserveCourageWeight = authoring.settings.observeCourageWeight,
                    WitnessAttackRadius = authoring.settings.witnessAttackRadius,
                });
            }
        }
    }
}