using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDecisionSystem))]
    [UpdateBefore(typeof(CitizenStateMachineSystem))]
    public partial struct CitizenRecoverySystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            var perceptionLookup =
                SystemAPI.GetComponentLookup<AgentPerception>(true);

            foreach (var (citizenState, recovery, decision, entity) in
                     SystemAPI.Query<
                             RefRO<CitizenStateComponent>,
                             RefRW<CitizenRecovery>,
                             RefRO<AgentDecision>>()
                         .WithAll<Citizen>()
                         .WithEntityAccess())
            {
                if (citizenState.ValueRO.Value != CitizenState.Recovering)
                    continue;

                bool hasNewThreat = false;

                if (perceptionLookup.HasComponent(entity))
                {
                    AgentPerception perception = perceptionLookup[entity];
                    hasNewThreat = perception.HasThreat != 0 ||
                                   perception.WitnessedAttack != 0;
                }

                // Прерываем таймер; состояние установит единая система переходов.
                if (decision.ValueRO.Action != AgentAction.None || hasNewThreat)
                {
                    recovery.ValueRW.RemainingTime = 0f;
                    continue;
                }

                recovery.ValueRW.RemainingTime = math.max(
                    0f,
                    recovery.ValueRO.RemainingTime - deltaTime
                );
            }
        }
    }
}
