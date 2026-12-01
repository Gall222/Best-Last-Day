using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct ZombieMovementSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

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
                
                // Не меняем положение и направление во время атаки.
                if (attack.ValueRO.State != ZombieAttackState.None)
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

                ZombieMovementController.Move(
                    ref transform.ValueRW,
                    movement.ValueRO,
                    targetPosition,
                    attack.ValueRO.AttackRange * 0.85f,
                    deltaTime
                );
            }
        }
    }
}