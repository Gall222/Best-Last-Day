using Unity.Mathematics;

namespace Systems.Movement
{
    public struct MovementStepResult
    {
        public float Requested;
        public float Actual;
        public float PivotTime;
        public bool FailedCheck;
#if UNITY_EDITOR
        public float3 Direction;
        public float Fraction;
        public float3 Normal;
        public float Distance;
#endif
    }
}
