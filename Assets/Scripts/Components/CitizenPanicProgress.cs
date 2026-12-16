using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct CitizenPanicProgress : IComponentData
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
        public byte Revision;
        public byte FailedLocalChecks;
        public byte LoopSuspicion;
        public byte Blocked;
        public float StationaryTime;
        public float MovingTime;
        public float2 MotionOrigin;
        public byte ShowTerrified;

#if UNITY_EDITOR
        public float3 StepDirection;
        public float RequestedStep;
        public float ActualStep;
        public float HitFraction;
        public float3 HitNormal;
        public float ContactDistance;
#endif

        public void ResetRoute(byte revision)
        {
            Revision = revision;
            SampleTime = AnchorTime = RequestedDistance = ActualDistance = AnchorTravelDistance = BlockedTime = 0f;
            FailedLocalChecks = LoopSuspicion = Blocked = 0;
        }
    }
}
