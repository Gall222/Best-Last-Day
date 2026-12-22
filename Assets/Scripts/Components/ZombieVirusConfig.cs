using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct ZombieVirusConfig : IComponentData
    {
        // Время изменения цвета кожи.
        public float SkinChangeDuration;

        // Задержка перед превращением в зомби.
        public float ReviveDelay;

        // Максимальное здоровье зомби.
        public float ZombieMaxHealth;

        // Урон зомби.
        public float ZombieDamage;

        // Множитель расстояния остановки перед атакой.
        public float AttackStopDistanceMultiplier;
        
        public float ZombieSpeed;
        public InfectedMovementConfig Movement;
        public ZombieWanderSettings Wandering;

        public const float DefaultDetectionRadius = 15f;
        public const float DefaultTargetSearchInterval = 0.5f;
        public float DetectionRadius;
        public float TargetSearchInterval;

        // Shared by target acquisition, tracking and witnessing an entrance.
        public readonly float EffectiveDetectionRadius =>
            DetectionRadius > 0f && math.isfinite(DetectionRadius) ? DetectionRadius : DefaultDetectionRadius;
        public readonly float EffectiveTargetSearchInterval =>
            TargetSearchInterval > 0f && math.isfinite(TargetSearchInterval) ? TargetSearchInterval : DefaultTargetSearchInterval;

        public const float DefaultMemory = 15f;
        public const float DefaultArrival = 0.5f;
        public const float DefaultSearch = 3f;
        public float TargetMemoryDuration;
        public float LastKnownPositionArrivalDistance;
        public float SearchDuration;
        public float ArrivalDistance => LastKnownPositionArrivalDistance > 0f
            ? LastKnownPositionArrivalDistance : DefaultArrival;

        public float ZombieAttackRange;
        public float ZombieAttackCooldown;
    }

    public struct ZombieWanderSettings
    {
        public const float DefaultSpeed = 0.9f;
        public const float DefaultMinDuration = 10f;
        public const float DefaultMaxDuration = 30f;
        public const float DefaultMinPause = 2f;
        public const float DefaultMaxPause = 5f;

        public float Speed;
        public float MinDuration;
        public float MaxDuration;
        public float MinPause;
        public float MaxPause;

        public static ZombieWanderSettings Create(float speed = DefaultSpeed, float minDuration = DefaultMinDuration,
            float maxDuration = DefaultMaxDuration, float minPause = DefaultMinPause, float maxPause = DefaultMaxPause)
        {
            minDuration = math.max(0.1f, minDuration);
            minPause = math.max(0.1f, minPause);
            return new ZombieWanderSettings
            {
                Speed = math.max(0.1f, speed),
                MinDuration = minDuration,
                MaxDuration = math.max(minDuration, maxDuration),
                MinPause = minPause,
                MaxPause = math.max(minPause, maxPause)
            };
        }
    }
}
