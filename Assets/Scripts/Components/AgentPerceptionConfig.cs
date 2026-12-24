using Unity.Entities;

namespace Components
{
    public struct AgentPerceptionConfig : IComponentData
    {
        public float DetectionRadius;
        public float ForgetThreatRadius;
        public float AttackDistance;
        public float DecisionCooldown;
        public float RecentDamageDuration;
        
        // Panic
        public float PanicBaseScore;
        public float PanicFearWeight;
        public float PanicLowCourageWeight;
        public float PanicLowResistanceWeight;
        public float PanicProximityWeight;
        
        // Witness Reaction
        public float WitnessedAttackPanicWeight;

        // Victim Reaction
        public float VictimPanicWeight;
        public float VictimAttackWeight;

        // Multiple Zombies
        public float PanicPerAdditionalZombieWeight;
        public float AttackPerAdditionalZombiePenalty;

        // Attack
        public float AttackAggressionWeight;
        public float AttackCourageWeight;
        public float AttackLowFearWeight;
        public float AttackFalloffDistance;

        // Observe
        public float ObserveCuriosityWeight;
        public float ObservePanicResistanceWeight;
        public float ObserveCourageWeight;
        public float WitnessAttackRadius;
        public float SwingDangerRadius, SwingDangerCosine;
    }
}
