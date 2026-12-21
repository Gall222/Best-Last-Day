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

    public struct InsideBuilding : IComponentData
    {
        public Entity Building;
        public Entity Entrance;
    }

    // One-shot request. Null selects the original entrance.
    public struct BuildingExitRequest : IComponentData
    {
        public Entity Entrance;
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

        public readonly float3 Inward => -math.forward(Rotation);

        public readonly bool Contains(float3 position)
        {
            float3 local = math.rotate(math.inverse(Rotation), position - Position);
            return math.abs(local.x) <= Width * 0.5f && math.abs(local.z) <= Depth * 0.5f &&
                   math.abs(local.y) <= CitizenShelterConfig.HeightTolerance;
        }
    }
}
