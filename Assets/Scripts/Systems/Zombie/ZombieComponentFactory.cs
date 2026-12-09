
using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Zombie
{
    public static class ZombieComponentFactory
    {
        public static void AddComponents(
            EntityManager entityManager,
            Entity entity,
            ZombieVirusConfig config)
        {
            entityManager.AddComponent<ZombieTag>(entity);

            entityManager.AddComponentData(entity, new ZombieMovement
            {
                Speed = config.ZombieSpeed,
                RotationSpeed = config.ZombieRotationSpeed
            });

            entityManager.AddComponentData(entity, new ZombieTarget
            {
                Target = Entity.Null
            });

            entityManager.AddComponentData(entity, new ZombieAttack
            {
                Damage = config.ZombieDamage,
                AttackRange = config.ZombieAttackRange,
                AttackCooldown = config.ZombieAttackCooldown,
                CooldownRemaining = 0f,
                HitTarget = Entity.Null
            });

            entityManager.AddComponentData(entity, new ZombieHealth
            {
                Current = math.max(1f, config.ZombieMaxHealth),
                Max = math.max(1f, config.ZombieMaxHealth)
            });
        }

        public static void AddComponents(
            EntityCommandBuffer ecb,
            Entity entity,
            ZombieVirusConfig config)
        {
            ecb.AddComponent<ZombieTag>(entity);

            ecb.AddComponent(entity, new ZombieMovement
            {
                Speed = config.ZombieSpeed,
                RotationSpeed = config.ZombieRotationSpeed
            });

            ecb.AddComponent(entity, new ZombieTarget
            {
                Target = Entity.Null
            });

            ecb.AddComponent(entity, new ZombieAttack
            {
                Damage = config.ZombieDamage,
                AttackRange = config.ZombieAttackRange,
                AttackCooldown = config.ZombieAttackCooldown,
                CooldownRemaining = 0f,
                HitTarget = Entity.Null
            });

            ecb.AddComponent(entity, new ZombieHealth
            {
                Current = config.ZombieMaxHealth,
                Max = config.ZombieMaxHealth
            });
        }
    }
}
