using Unity.Entities;

namespace Components
{
    public struct CitizenPanicConfig : IComponentData
    {
        public float PanicDistance;
        public float TargetReachedDistance;
        public float PanicDurationMin;
        public float PanicDurationMax;
        public float TerrifiedDurationMin;
        public float TerrifiedDurationMax;
    }
}