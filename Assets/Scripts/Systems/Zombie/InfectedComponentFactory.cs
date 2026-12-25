
using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Zombie
{
    public static class InfectedComponentFactory
    {
        public static void AddComponents(
            EntityManager entityManager,
            Entity entity,
            ZombieVirusConfig config,
            in CharacterBody body)
        {
            entityManager.AddComponentData(entity, body);
            entityManager.AddComponent<ZombieTag>(entity);
            entityManager.AddComponentData(entity, new CharacterTeam { Value = Team.Infection });
            entityManager.AddComponentData(entity, default(CharacterControl));
            entityManager.AddComponentData(entity, default(LocalObstacleAvoidance));
            entityManager.AddComponentData(entity, default(MovementProgress));

            entityManager.AddComponentData(entity, new InfectedMovement
            {
                Speed = config.ZombieSpeed
            });

            entityManager.AddBuffer<InfectedTargetExclusion>(entity);
            entityManager.AddComponentData(entity, new InfectedTarget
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

            entityManager.AddComponentData(entity, new InfectedHealth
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
            ecb.AddComponent(entity, new CharacterTeam { Value = Team.Infection });
            // Both conversion paths preserve CharacterBody and the released CharacterControl.
            // Add with a value also overwrites a former citizen's state at playback.
            ecb.AddComponent(entity, default(LocalObstacleAvoidance));
            ecb.AddComponent(entity, default(MovementProgress));

            ecb.AddComponent(entity, new InfectedMovement
            {
                Speed = config.ZombieSpeed
            });

            ecb.AddBuffer<InfectedTargetExclusion>(entity);
            ecb.AddComponent(entity, new InfectedTarget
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

            ecb.AddComponent(entity, new InfectedHealth
            {
                Current = config.ZombieMaxHealth,
                Max = config.ZombieMaxHealth
            });
        }
    }
}
