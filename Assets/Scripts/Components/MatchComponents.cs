using Unity.Entities;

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
        public Unity.Mathematics.float3 AttackDirection;
    }

    // Direct movement result. The command remains unchanged when a strike caps speed.
    public struct CharacterMotion : IComponentData
    {
        public Unity.Mathematics.float2 LocalDirection;
        public bool Running;
        public bool Combat;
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
