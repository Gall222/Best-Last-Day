using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenStateMachineSystem))]
    [UpdateBefore(typeof(Navigation.CitizenNavigationSystem))]
    public partial struct CitizenObserveSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            foreach (var (citizenState, transform, movement, decision)
                     in SystemAPI.Query<
                         RefRO<CitizenStateComponent>,
                         RefRW<LocalTransform>,
                         RefRO<CitizenMovement>,
                         RefRO<AgentDecision>>()
                         .WithAll<Citizen>())
            {
                if (citizenState.ValueRO.Value == CitizenState.Dead)
                    continue;

                bool shouldObserve =
                    decision.ValueRO.Action == AgentAction.Observe &&
                    decision.ValueRO.Target != Entity.Null &&
                    transformLookup.HasComponent(decision.ValueRO.Target);

                if (!shouldObserve)
                    continue;

                float3 direction =
                    transformLookup[decision.ValueRO.Target].Position -
                    transform.ValueRO.Position;

                direction.y = 0f;
                direction = math.normalizesafe(direction);

                if (math.lengthsq(direction) <= 0f)
                    continue;

                quaternion targetRotation =
                    quaternion.LookRotationSafe(direction, math.up());

                transform.ValueRW.Rotation = math.slerp(
                    transform.ValueRO.Rotation,
                    targetRotation,
                    math.saturate(
                        movement.ValueRO.RotationSpeed * deltaTime
                    )
                );

            }
        }
    }
}
