using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum Team : byte { None = 0, Survivors = 1, Infection = 2 }
    public enum InfectionFaction : byte { Zombies = 0 }

    public struct MatchConfig : IComponentData
    {
        public InfectionFaction Faction;
    }

    public struct LocalPlayer : IComponentData
    {
        public int PlayerId;
        public Team Team;
    }

    public struct CharacterTeam : IComponentData
    {
        public Team Value;
    }

    // Present only on the local character with direct movement support.
    public struct CharacterInput : IComponentData
    {
        public Unity.Mathematics.float3 Direction;
        public bool Sprint;
        public bool AttackRequested;
        public InteractionInput Interaction;
        public bool AimHeld;
        // Cursor-relative locomotion keeps facing independent of sprint and pointer capture.
        public bool FreeAim;
        public float3 AimForward;
        public float AimOffset;

        // Intersect the horizontal reticle ray with the plane one melee reach ahead.
        public readonly float3 AimDirection(float range)
        {
            if (!AimHeld || range <= 0f) return default;
            return math.normalizesafe(AimForward * range + math.cross(math.up(), AimForward) * AimOffset);
        }
    }

    // Direct movement result. The command remains unchanged when a strike caps speed.
    public struct CharacterMotion : IComponentData
    {
        public Unity.Mathematics.float2 LocalDirection;
        public bool Running;
        public bool Combat;
        public bool Aiming;
        public readonly bool Moved => Unity.Mathematics.math.lengthsq(LocalDirection) > 0f;
    }

    public struct CharacterControl : IComponentData
    {
        // Zero is reserved for AI, independently of the character's team.
        public int PlayerId;

        public static bool Owned(in ComponentLookup<CharacterControl> controls, Entity entity) =>
            controls.TryGetComponent(entity, out var control) && control.PlayerId != 0;
    }
}
