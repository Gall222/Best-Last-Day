using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct CitizenMeleeConfig : IComponentData
    {
        public float Damage;
        public float Range;
        public float Cooldown;
        public float KnockdownChance;
    }

    public enum MeleePhase : byte { Ready, Starting, Playing, Finished, Turning }

    public struct CitizenMelee : IComponentData
    {
        public Entity Target;
        public MeleePhase Phase;
        public float Cooldown;
        public byte Moving;
        public ulong WindowSequence, AttackId;
        public Entity HitTarget; // Contact recipient, independent of the approach target.
        public int HitWindowIndex, HitGroup;
        public Impact HitContact;
        public byte HitPending;
        public byte HitConsumed;
        public bool FinishBeforeAI;
        public float3 ManualDirection;
        public bool ManualDirectionLocked;
        public readonly bool Manual => math.lengthsq(ManualDirection) > 0f;
        public Entity KnockdownVictim;

        public void EndSwing(float cooldown)
        {
            this = new CitizenMelee { Cooldown = cooldown };
        }
    }
}
