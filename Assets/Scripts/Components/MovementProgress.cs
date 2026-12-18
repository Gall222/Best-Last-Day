using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct MovementProgress : IComponentData
    {
        public float2 SamplePosition;
        public float2 AnchorPosition;
        public float SampleTime;
        public float AnchorTime;
        public float RequestedDistance;
        public float ActualDistance;
        public float AnchorTravelDistance;
        public float BlockedTime;
        public float PivotRemaining;
        public byte FailedLocalChecks;
        public byte LoopSuspicion;
        public byte Blocked;
        public float StationaryTime;
        public float MovingTime;
        public float2 MotionOrigin;

#if UNITY_EDITOR
        public float3 StepDirection;
        public float RequestedStep;
        public float ActualStep;
        public float HitFraction;
        public float3 HitNormal;
        public float ContactDistance;
#endif

        // A new target invalidates the windows, but does not prove that the agent moved.
        public void ResetWindows()
        {
            SampleTime = AnchorTime = RequestedDistance = ActualDistance = AnchorTravelDistance = BlockedTime = 0f;
            FailedLocalChecks = LoopSuspicion = Blocked = 0;
        }
    }
}
