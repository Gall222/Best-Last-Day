using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct LocalMovementSettings
    {
        public float TurnRate;
        public float SafetyMargin;
        public float ResumeDelay;
        public ObstacleAvoidanceSettings Obstacles;
        public MovementProgressSettings Progress;
    }

    // Optional singleton. Scene citizens can use the same defaults without a spawner.
    public struct CitizenWalkingConfig : IComponentData
    {
        public const float DefaultTurnDegrees = 120f;
        public const float DefaultInterval = 0.25f;
        public const float DefaultDistance = 1.5f;

        public LocalMovementSettings Movement;

        public static LocalMovementSettings Create(float turnDegrees = DefaultTurnDegrees,
            float interval = DefaultInterval, float distance = DefaultDistance)
        {
            return new LocalMovementSettings
            {
                TurnRate = math.radians(turnDegrees),
                SafetyMargin = 0.2f,
                ResumeDelay = 0.15f,
                Obstacles = new ObstacleAvoidanceSettings
                {
                    LookAheadTime = 1f,
                    MinDistance = distance,
                    AngleStep = math.radians(30f),
                    MaxAngle = math.radians(90f),
                    CheckInterval = interval,
                    SideHoldTime = 0.5f
                },
                Progress = new MovementProgressSettings
                {
                    ProgressCheckInterval = 0.5f,
                    BlockedDuration = 2f,
                    MinProgressSpeedRatio = 0.15f
                }
            };
        }
    }
}
