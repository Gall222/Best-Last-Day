using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(
        fileName = "AgentPerceptionSettings",
        menuName = "Game/Settings/Agent Perception"
    )]
    public class AgentPerceptionSettings : ScriptableObject
    {
        [Header("Threat Detection")]
        [Min(0f)]
        public float detectionRadius = 12f;

        [Min(0f)]
        public float forgetThreatRadius = 15f;
        
        [Header("Agent Decisions")]
        [Min(0f)]
        public float attackDistance = 3f;

        [Min(0f)]
        public float decisionCooldown = 1.5f;

        [Tooltip("Сколько секунд после подтверждённого урона житель исключает пассивное наблюдение.")]
        [Min(0.01f)] public float recentDamageDuration = 2f;
        
        [Header("Panic Decision")]
        [Min(0f)]
        public float panicBaseScore = 0.10f;

        [Min(0f)]
        public float panicFearWeight = 0.25f;

        [Min(0f)]
        public float panicLowCourageWeight = 0.15f;

        [Min(0f)]
        public float panicLowResistanceWeight = 0.15f;

        [Min(0f)]
        public float panicProximityWeight = 0.15f;

        [Header("Witness Reaction")]
        [Min(0f)]
        public float witnessedAttackPanicWeight = 0.35f;

        [Header("Victim Reaction")]
        [Min(0f)]
        public float victimPanicWeight = 0.35f;

        [Min(0f)]
        public float victimAttackWeight = 0.30f;

        [Header("Multiple Zombies")]
        [Min(0f)]
        public float panicPerAdditionalZombieWeight = 0.10f;

        [Min(0f)]
        public float attackPerAdditionalZombiePenalty = 0.15f;

        [Header("Attack Decision")]
        [Min(0f)]
        public float attackAggressionWeight = 0.45f;

        [Min(0f)]
        public float attackCourageWeight = 0.40f;

        [Min(0f)]
        public float attackLowFearWeight = 0.25f;

        [Min(0f)]
        [Tooltip("Beyond Attack Distance the score scales by 1 / sqrt(1 + extra metres / falloff). Zero disables distant attacks.")]
        public float attackFalloffDistance = 6f;


        [Header("Observe Decision")]
        [Min(0f)]
        public float observeCuriosityWeight = 0.35f;

        [Min(0f)]
        public float observePanicResistanceWeight = 0.30f;

        [Min(0f)]
        public float observeCourageWeight = 0.25f;
        
        [Min(0f)]
        public float witnessAttackRadius = 20f;

        [Header("Perceived swing danger (perception only)")]
        [Min(0f)] public float swingDangerRadius = 2f;
        [Range(0f, 90f)] public float swingDangerHalfAngle = 60f;
        
    }
}
