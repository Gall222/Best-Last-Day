using Unity.Entities;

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
        public ZombieMovementConfig Movement;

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
}