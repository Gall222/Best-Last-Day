using Components;
using Settings;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    public class AgentPerceptionAuthoring : MonoBehaviour
    {
        public AgentPerceptionSettings settings;

        [Header("Citizen melee")]
        [Min(0f)] public float handDamage = 10f;
        [Min(0.1f)] public float handRange = 1f;
        [Min(0f)] public float handCooldown = 0.5f;
        [Range(0f, 1f)] public float handKnockdownChance = 0.15f;

        [Header("Virtual Building Combat")]
        [Min(0.01f)] public float simulationInterval = 0.25f;
        [Min(0f)] public float virtualAttackDuration = 1f;
        [Range(0f, 1f)] public float resistanceThreshold = 0.6f;
        [Min(0f)] public float hiddenTargetSearchDelay = 2f;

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

                AddComponent(entity, new VirtualBuildingCombatConfig
                {
                    SimulationInterval = Mathf.Max(0.01f, authoring.simulationInterval),
                    VirtualAttackDuration = Mathf.Max(0f, authoring.virtualAttackDuration),
                    ResistanceThreshold = Mathf.Clamp01(authoring.resistanceThreshold),
                    HiddenTargetSearchDelay = Mathf.Max(0f, authoring.hiddenTargetSearchDelay)
                });

                AddComponent(entity, new CitizenMeleeConfig
                {
                    Damage = Mathf.Max(0f, authoring.handDamage),
                    Range = Mathf.Max(0.1f, authoring.handRange),
                    Cooldown = Mathf.Max(0f, authoring.handCooldown),
                    KnockdownChance = Mathf.Clamp01(authoring.handKnockdownChance)
                });

                AddComponent(entity, new AgentPerceptionConfig
                {
                    DetectionRadius = authoring.settings.detectionRadius,
                    ForgetThreatRadius = authoring.settings.forgetThreatRadius,
                    AttackDistance = authoring.settings.attackDistance,
                    DecisionCooldown = authoring.settings.decisionCooldown,
                    RecentDamageDuration = Mathf.Max(0.01f, authoring.settings.recentDamageDuration),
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
                    SwingDangerRadius = authoring.settings.swingDangerRadius,
                    SwingDangerCosine = Mathf.Cos(authoring.settings.swingDangerHalfAngle * Mathf.Deg2Rad),
                });
            }
        }
    }
}
