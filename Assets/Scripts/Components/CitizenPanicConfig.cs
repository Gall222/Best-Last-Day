using Unity.Entities;

namespace Components
{
    public struct CitizenPanicConfig : IComponentData
    {
        public float PanicDistance;
        public float TargetReachedDistance;
        public float RecoveryDuration;
    }
}