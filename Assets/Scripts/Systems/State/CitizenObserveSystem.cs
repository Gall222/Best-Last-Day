using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDecisionSystem))]
    [UpdateBefore(typeof(Navigation.CitizenNavigationSystem))]
    public partial struct CitizenObserveSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            foreach (var (citizenState, transform, movement, decision, perception)
                     in SystemAPI.Query<
                         RefRW<CitizenStateComponent>,
                         RefRW<LocalTransform>,
                         RefRO<CitizenMovement>,
                         RefRO<AgentDecision>,
                         RefRO<AgentPerception>>()
                         .WithAll<Citizen>())
            {
                if (citizenState.ValueRO.Value == CitizenState.Dead)
                    continue;

                bool shouldObserve =
                    decision.ValueRO.Action == AgentAction.Observe &&
                    perception.ValueRO.HasThreat != 0 &&
                    transformLookup.HasComponent(perception.ValueRO.Threat);

                if (!shouldObserve)
                {
                    if (citizenState.ValueRO.Value == CitizenState.Observing &&
                        decision.ValueRO.Action == AgentAction.None)
                    {
                        citizenState.ValueRW.Value = CitizenState.Walking;
                    }

                    continue;
                }

                float3 direction =
                    transformLookup[perception.ValueRO.Threat].Position -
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

                citizenState.ValueRW.Value = CitizenState.Observing;
            }
        }
    }
}