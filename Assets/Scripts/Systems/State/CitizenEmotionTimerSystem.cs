using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AgentPerceptionSystem))]
    [UpdateBefore(typeof(AgentDecisionSystem))]
    public partial struct CitizenEmotionTimerSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            foreach (var (citizenState, timer) in SystemAPI.Query<
                         RefRO<CitizenStateComponent>, RefRW<CitizenEmotionTimer>>()
                         .WithAll<Citizen>().WithNone<ZombieTag, InsideBuilding>())
            {
                var emotion = citizenState.ValueRO.Value;
                if (emotion != CitizenState.Panic && emotion != CitizenState.Terrified)
                    continue;

                timer.ValueRW.RemainingTime = math.max(0f, timer.ValueRO.RemainingTime - deltaTime);
            }
        }
    }
}
