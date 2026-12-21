using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum BuildingType : byte
    {
        Other = 0,
        Residential = 1,
        Commercial = 2,
        Public = 3,
        Industrial = 4
    }

    public struct Building : IComponentData
    {
        public Hash128 BuildingId;
        public FixedString128Bytes Name;
        public BuildingType Type;
        public int Capacity;
        public byte CanShelter;
    }

    public struct BuildingEntrance : IComponentData
    {
        public Hash128 EntranceId;
        public Entity Building;
        public float3 Position;
        public quaternion Rotation;
        public float Width;
        public float Depth;
        public float3 ApproachPoint;
        public byte Available;
    }
}
