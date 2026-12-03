using Components;
using Unity.Mathematics;

namespace Systems.Spawning
{
    public static class CitizenPersonalityFactory
    {
        public static AgentPersonality Create(
            CitizenSpawnConfig config,
            ref Random random)
        {
            return new AgentPersonality
            {
                Aggression = random.NextFloat(
                    config.AggressionRange.x,
                    config.AggressionRange.y),

                Courage = random.NextFloat(
                    config.CourageRange.x,
                    config.CourageRange.y),

                Fear = random.NextFloat(
                    config.FearRange.x,
                    config.FearRange.y),

                Curiosity = random.NextFloat(
                    config.CuriosityRange.x,
                    config.CuriosityRange.y),

                PanicResistance = random.NextFloat(
                    config.PanicResistanceRange.x,
                    config.PanicResistanceRange.y),

                Clumsiness = random.NextFloat(
                    config.ClumsinessRange.x,
                    config.ClumsinessRange.y)
            };
        }
    }
}