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

        public const int EntryCandidateLimit = 8;
        public float GraphRetryInterval;
        public float SafetyMargin;
        public int MaxEntryCandidates;
        public float EntryLookAheadDistance;
        public float MinSegmentProgress;
        public float LookAheadTime;
        public float PanicMaxTurnRadiansPerSecond;
        public ObstacleAvoidanceSettings Obstacles;
        public float ProgressCheckInterval;
        public float BlockedDuration;
        public float MinProgressSpeedRatio;
        public float FailedConnectionRetryDelay;
        public float PanicStationaryAnimationDelay;
        public float PanicMovementResumeDelay;
    }
}
