using Components;
using Unity.Entities;

namespace Systems.Spawning
{
    public static class CitizenSpawnComponentsFactory
    {
        public static CitizenStateComponent CreateState()
        {
            return new CitizenStateComponent
            {
                Value = CitizenState.Walking
            };
        }

        public static CitizenMovement CreateMovement(
            CitizenSpawnConfig config)
        {
            return new CitizenMovement
            {
                Speed = config.Speed,
                RunSpeed = config.RunSpeed,
                RotationSpeed = config.RotationSpeed
            };
        }

        public static AgentPerception CreatePerception()
        {
            return new AgentPerception
            {
                Threat = Entity.Null,
                ThreatDistance = float.MaxValue,
                HasThreat = 0
            };
        }

        public static AgentDecision CreateDecision()
        {
            return new AgentDecision
            {
                Action = AgentAction.None,
                Target = Entity.Null,
                Cooldown = 0f
            };
        }
        
        public static KnockdownSource CreateKnockdownSource()
        {
            return new KnockdownSource
            {
                CollisionModifier = 1f,
                AttackModifier = 1f,
                Enabled = 1
            };
        }

        public static KnockdownTarget CreateKnockdownTarget(
            KnockdownConfig config,
            AgentPersonality personality)
        {
            return new KnockdownTarget
            {
                Susceptibility =
                    config.CitizenSusceptibility *
                    (1f + personality.Clumsiness),

                State = BodyState.Standing,
                LyingPose = LyingPose.Back,
                Timer = 0f,
                CollisionCooldown = 0f
            };
        }
    }
}