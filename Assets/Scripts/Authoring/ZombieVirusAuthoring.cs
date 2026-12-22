using Components;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    public class ZombieVirusAuthoring : MonoBehaviour
    {
        [Header("Match")]
        [SerializeField] private InfectionFaction infectionFaction = InfectionFaction.Zombies;
        [SerializeField, Min(1)] private int localPlayerId = 1;
        [SerializeField, Tooltip("Сторона локального игрока. None не является игровой стороной.")]
        private Team localPlayerTeam = Team.Survivors;

        private void OnValidate()
        {
            if (localPlayerTeam == Team.None) localPlayerTeam = Team.Survivors;
        }

        [Header("Death")]
        [SerializeField, Min(0.1f)]
        private float skinChangeDuration = 3f;

        [SerializeField, Min(0f)]
        private float reviveDelay = 5f;

        [Header("Zombie")]
        [SerializeField, Min(1f)]
        private float zombieMaxHealth = 150f;

        [SerializeField, Min(0f)]
        private float zombieDamage = 20f;

        [SerializeField, Range(0.5f, 1f)]
        private float attackStopDistanceMultiplier = 0.85f;
        
        [SerializeField, Min(0f)]
        private float zombieSpeed = 1.8f;

        // Preserve the old serialized slerp coefficient without interpreting it as degrees.
        [SerializeField, HideInInspector] private float zombieRotationSpeed;

        [SerializeField, Min(0f)]
        private float zombieAttackRange = 1.8f;

        [SerializeField, Min(0f)]
        private float zombieAttackCooldown = 0.5f;

        [Header("Zombie movement")]
        [SerializeField, Min(1f)] private float maxTurnDegreesPerSecond = InfectedMovementConfig.DefaultTurnDegrees;
        [SerializeField, Range(0.01f, Systems.Navigation.NeighborSpatialGrid.CellSize)]
        private float avoidanceRadius = InfectedMovementConfig.DefaultRadius;
        [SerializeField, Range(0f, 1f)] private float avoidanceStrength = InfectedMovementConfig.DefaultStrength;
        [SerializeField, Min(0.1f)] private float minPredictionDistance = InfectedMovementConfig.DefaultDistance;
        [SerializeField, Min(0.01f)] private float lookAheadTime = InfectedMovementConfig.DefaultLookAhead;
        [SerializeField, Min(0.01f)] private float predictionInterval = InfectedMovementConfig.DefaultInterval;
        [SerializeField, Min(1f)] private float blockedDuration = InfectedMovementConfig.DefaultBlockedDuration;
        [SerializeField, Min(1f)] private float targetExclusionDuration = InfectedMovementConfig.DefaultExclusion;

        [Header("Perception")]
        [SerializeField, Min(0.01f), Tooltip("Радиус обнаружения жертв и наблюдения входа в здание, м.")]
        private float detectionRadius = ZombieVirusConfig.DefaultDetectionRadius;
        [SerializeField, Min(0.01f), Tooltip("Интервал поиска новых целей, с.")]
        private float targetSearchInterval = ZombieVirusConfig.DefaultTargetSearchInterval;

        [Header("Target memory and search")]
        [SerializeField, Min(0.01f)] private float targetMemoryDuration = ZombieVirusConfig.DefaultMemory;
        [SerializeField, Min(0.01f)] private float lastKnownPositionArrivalDistance = ZombieVirusConfig.DefaultArrival;
        [SerializeField, Min(0.01f)] private float searchDuration = ZombieVirusConfig.DefaultSearch;

        [Header("Wandering")]
        [SerializeField, Min(0.1f)] private float wanderSpeed = ZombieWanderSettings.DefaultSpeed;
        [SerializeField, Min(0.1f)] private float wanderDurationMin = ZombieWanderSettings.DefaultMinDuration;
        [SerializeField, Min(0.1f)] private float wanderDurationMax = ZombieWanderSettings.DefaultMaxDuration;
        [SerializeField, Min(0.1f)] private float wanderPauseMin = ZombieWanderSettings.DefaultMinPause;
        [SerializeField, Min(0.1f)] private float wanderPauseMax = ZombieWanderSettings.DefaultMaxPause;

        private class Baker : Baker<ZombieVirusAuthoring>
        {
            public override void Bake(ZombieVirusAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.None);

                AddComponent(entity, new MatchConfig { Faction = authoring.infectionFaction });
                AddComponent(entity, new LocalPlayer
                {
                    PlayerId = Mathf.Max(1, authoring.localPlayerId),
                    Team = authoring.localPlayerTeam == Team.Infection ? Team.Infection : Team.Survivors
                });

                AddComponent(entity, new ZombieVirusConfig
                {
                    DetectionRadius = authoring.detectionRadius,
                    TargetSearchInterval = authoring.targetSearchInterval,
                    SkinChangeDuration = authoring.skinChangeDuration,
                    ReviveDelay = authoring.reviveDelay,
                    ZombieMaxHealth = authoring.zombieMaxHealth,
                    ZombieDamage = authoring.zombieDamage,
                    AttackStopDistanceMultiplier =
                        authoring.attackStopDistanceMultiplier,
                    ZombieSpeed = authoring.zombieSpeed,
                    Wandering = ZombieWanderSettings.Create(authoring.wanderSpeed, authoring.wanderDurationMin,
                        authoring.wanderDurationMax, authoring.wanderPauseMin, authoring.wanderPauseMax),
                    TargetMemoryDuration = authoring.targetMemoryDuration,
                    LastKnownPositionArrivalDistance = authoring.lastKnownPositionArrivalDistance,
                    SearchDuration = authoring.searchDuration,
                    Movement = InfectedMovementConfig.Create(authoring.maxTurnDegreesPerSecond,
                        Mathf.Min(authoring.avoidanceRadius, Systems.Navigation.NeighborSpatialGrid.CellSize),
                        authoring.avoidanceStrength, authoring.minPredictionDistance,
                        authoring.lookAheadTime, authoring.predictionInterval, authoring.blockedDuration,
                        authoring.targetExclusionDuration),
                    ZombieAttackRange = authoring.zombieAttackRange,
                    ZombieAttackCooldown = authoring.zombieAttackCooldown
                });
            }
        }
    }
}
