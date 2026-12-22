using Unity.Mathematics;

namespace Components
{
    public struct InfectedMovementConfig
    {
        public const float DefaultTurnDegrees = 180f;
        public const float DefaultRadius = 0.9f;
        public const float DefaultStrength = 0.75f;
        public const float DefaultDistance = 1.5f;
        public const float DefaultLookAhead = 1f;
        public const float DefaultInterval = 0.25f;
        public const float DefaultBlockedDuration = 2f;
        public const float DefaultExclusion = 5f;

        public float AvoidanceRadius;
        public float AvoidanceStrength;
        public float ExclusionDuration;
        public LocalMovementSettings Local;

        public static InfectedMovementConfig Create(float degrees = DefaultTurnDegrees,
            float radius = DefaultRadius, float strength = DefaultStrength,
            float distance = DefaultDistance, float lookAhead = DefaultLookAhead,
            float interval = DefaultInterval, float blocked = DefaultBlockedDuration,
            float exclusion = DefaultExclusion) => new InfectedMovementConfig
        {
            AvoidanceRadius = math.max(0.01f, radius),
            AvoidanceStrength = math.saturate(strength),
            ExclusionDuration = math.max(1f, exclusion),
            Local = new LocalMovementSettings
            {
                TurnRate = math.radians(math.max(1f, degrees)),
                SafetyMargin = 0.2f,
                ResumeDelay = 0.15f,
                Obstacles = new ObstacleAvoidanceSettings
                {
                    MinDistance = math.max(0.1f, distance),
                    LookAheadTime = math.max(0.01f, lookAhead),
                    CheckInterval = math.max(0.01f, interval),
                    AngleStep = math.radians(30f),
                    MaxAngle = math.radians(90f),
                    SideHoldTime = 0.5f
                },
                Progress = new MovementProgressSettings
                {
                    ProgressCheckInterval = 0.5f,
                    BlockedDuration = math.max(1f, blocked),
                    MinProgressSpeedRatio = 0.15f
                }
            }
        };
    }
}