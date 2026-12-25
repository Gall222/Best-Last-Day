using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct CitizenSpawnConfig : IComponentData
    {
        public CharacterBody Body;
        public int Count;
        public bool HasSpawned;
        public float Speed;
        public float RunSpeed;
        public float RotationSpeed;
        public float MaxHealth;

        public float2 AggressionRange;
        public float2 CourageRange;
        public float2 FearRange;
        public float2 CuriosityRange;
        public float2 PanicResistanceRange;
        public float2 ClumsinessRange;
    }

    public struct CitizenVisualVariantElement : IBufferElementData
    {
        public int VariantId;
        public int Weight;
    }

    public struct CitizenAppearance : IComponentData
    {
        public int VariantId;
    }
}
