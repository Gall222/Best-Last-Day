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

    public struct CharacterControl : IComponentData
    {
        // Zero is reserved for AI, independently of the character's team.
        public int PlayerId;

        public static bool Owned(in ComponentLookup<CharacterControl> controls, Entity entity) =>
            controls.TryGetComponent(entity, out var control) && control.PlayerId != 0;
    }
}
