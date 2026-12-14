using Components;
using Systems.Movement;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackSystem))]
    public partial struct ZombieMovementSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // Один раз за кадр получаем физический мир для проверки препятствий.
            var obstacleProbe = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(
                out var physicsWorld)
                ? new MovementObstacleProbe(physicsWorld.CollisionWorld)
                : MovementObstacleProbe.Disabled;

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);
            bool hasVirusConfig = SystemAPI.TryGetSingleton<ZombieVirusConfig>(
                out var virusConfig
            );

            foreach (var (transform, movement, target, attack, knockdown)
                     in SystemAPI.Query<
                             RefRW<LocalTransform>,
                             RefRO<ZombieMovement>,
                             RefRW<ZombieTarget>,
                             RefRO<ZombieAttack>,
                             RefRO<KnockdownTarget>>()
                         .WithAll<ZombieTag>())
            {
                // Не двигаемся, пока зомби падает или встаёт.
                if (knockdown.ValueRO.State != BodyState.Standing)
                    continue;
                
                // Даём визуальному слою начать атаку, но преследуем цель,
                // пока атакующая анимация уже проигрывается.
                if (attack.ValueRO.State == ZombieAttackState.Starting)
                    continue;

                Entity targetEntity = target.ValueRO.Target;

                if (targetEntity == Entity.Null)
                    continue;

                // Проверяем, что цель ещё существует и имеет Transform.
                if (!transformLookup.HasComponent(targetEntity))
                {
                    target.ValueRW.Target = Entity.Null;
                    continue;
                }

                float3 targetPosition =
                    transformLookup[targetEntity].Position;

                float stopDistance = attack.ValueRO.AttackRange;

                if (attack.ValueRO.CooldownRemaining <= 0f &&
                    hasVirusConfig)
                {
                    stopDistance *=
                        virusConfig.AttackStopDistanceMultiplier;
                }

                ZombieMovementController.Move(
                    ref transform.ValueRW,
                    movement.ValueRO,
                    targetPosition,
                    stopDistance,
                    deltaTime,
                    obstacleProbe
                );
            }
        }
    }
}