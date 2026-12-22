using Unity.Entities;

namespace Components
{
    public struct CitizenMeleeConfig : IComponentData
    {
        public float Damage;
        public float Range;
        public float Cooldown;
        public float KnockdownChance;
    }

    public enum MeleePhase : byte { Ready, Starting, Playing, Finished }

    public struct CitizenMelee : IComponentData
    {
        public Entity Target;
        public MeleePhase Phase;
        public float Cooldown;
        public byte Moving;
        public byte HitPending;
        public byte HitConsumed;
        public bool FinishBeforeAI;
        public Entity KnockdownVictim;

        public void EndSwing(float cooldown)
        {
            this = new CitizenMelee { Cooldown = cooldown };
        }
    }
}
