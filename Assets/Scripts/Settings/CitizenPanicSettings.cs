using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(
        fileName = "CitizenPanicSettings",
        menuName = "Game/Settings/Citizen Panic"
    )]
    public class CitizenPanicSettings : ScriptableObject
    {
        [Header("Panic Movement")]
        [Min(0f)]
        public float panicDistance = 25f;

        [Min(0.01f)]
        public float targetReachedDistance = 0.15f;
        
        [Header("Panic Duration")]
        [Min(0.01f)] public float panicDurationMin = 10f;
        [Min(0.01f)] public float panicDurationMax = 20f;

        [Header("Terrified Duration")]
        [Min(0.01f)] public float terrifiedDurationMin = 5f;
        [Min(0.01f)] public float terrifiedDurationMax = 10f;

        [Header("Panic Graph Navigation")]
        [Min(0.01f)] public float graphRetryInterval = 1f;
        [Min(0f)] public float safetyMargin = 0.2f;
        [Range(1, Components.CitizenPanicConfig.EntryCandidateLimit)]
        public int maxEntryCandidates = 3;
        [Min(0.01f)] public float entryLookAheadDistance = 2f;
        [Tooltip("Минимальный остаток пути вдоль соединения для входа, в метрах.")]
        [Min(0.01f)] public float minSegmentProgress = 0.5f;
        [Tooltip("Упреждение движения по графу, секунды.")]
        [Min(0.01f)] public float lookAheadTime = 1f;
        [Tooltip("Предельная угловая скорость в Panic, градусов в секунду.")]
        [Min(0.01f)] public float panicMaxTurnSpeed = 150f;

        [Header("Panic Obstacle Avoidance")]
        [Min(0.01f)] public float obstacleLookAheadTime = 1f;
        [Min(0.01f)] public float minObstacleProbeDistance = 2f;
        [Min(0.01f)] public float obstacleAvoidanceAngleStep = 30f;
        [Min(0.01f)] public float obstacleAvoidanceMaxAngle = 90f;
        [Min(0.01f)] public float obstacleCheckInterval = 0.15f;
        [Min(0.01f)] public float obstacleSideHoldTime = 0.5f;

        [Header("Panic Blockage Detection")]
        [Min(0.01f)] public float progressCheckInterval = 0.5f;
        [Min(0.01f)] public float blockedDuration = 2f;
        [Range(0.01f, 1f)] public float minProgressSpeedRatio = 0.15f;
        [Min(0.01f)] public float failedConnectionRetryDelay = 10f;

        [Header("Panic Movement Animation")]
        [Tooltip("Сколько секунд неподвижности в Panic ждать перед показом Terrified.")]
        [Min(0.01f)] public float panicStationaryAnimationDelay = 0.75f;
        [Tooltip("Сколько секунд устойчивого движения нужно для возврата к анимации бега.")]
        [Min(0.01f)] public float panicMovementResumeDelay = 0.15f;
    }
}
