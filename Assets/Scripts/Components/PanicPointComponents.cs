using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct PanicPoint : IComponentData
    {
        public float3 Position;
        public float ArrivalRadius;
    }

    public struct PanicPointConnection : IBufferElementData
    {
        public Entity Target;
        public float Width;
        public float Length;
        public float BaseCost;
        public byte Enabled;
    }
}
