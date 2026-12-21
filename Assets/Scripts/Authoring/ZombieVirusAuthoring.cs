using Components;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    public class ZombieVirusAuthoring : MonoBehaviour
    {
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
        [SerializeField, Min(1f)] private float maxTurnDegreesPerSecond = ZombieMovementConfig.DefaultTurnDegrees;
        [SerializeField, Range(0.01f, Systems.Navigation.NeighborSpatialGrid.CellSize)]
        private float avoidanceRadius = ZombieMovementConfig.DefaultRadius;
        [SerializeField, Range(0f, 1f)] private float avoidanceStrength = ZombieMovementConfig.DefaultStrength;
        [SerializeField, Min(0.1f)] private float minPredictionDistance = ZombieMovementConfig.DefaultDistance;
        [SerializeField, Min(0.01f)] private float lookAheadTime = ZombieMovementConfig.DefaultLookAhead;
        [SerializeField, Min(0.01f)] private float predictionInterval = ZombieMovementConfig.DefaultInterval;
        [SerializeField, Min(1f)] private float blockedDuration = ZombieMovementConfig.DefaultBlockedDuration;
        [SerializeField, Min(1f)] private float targetExclusionDuration = ZombieMovementConfig.DefaultExclusion;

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

                AddComponent(entity, new ZombieVirusConfig
                {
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
                    Movement = ZombieMovementConfig.Create(authoring.maxTurnDegreesPerSecond,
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