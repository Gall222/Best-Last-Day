using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenStateMachineSystem))]
    [UpdateBefore(typeof(CitizenObserveSystem))]
    [UpdateBefore(typeof(Navigation.CitizenNavigationSystem))]
    public partial struct CitizenPanicSystem : ISystem
    {
        private EntityQuery _panicConfigQuery;
        private bool _configurationErrorLogged;

        public void OnCreate(ref SystemState state)
        {
            _panicConfigQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<CitizenPanicConfig>()
            );
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<CitizenPanicConfig>(
                    out var config))
            {
                if (!_configurationErrorLogged)
                {
                    UnityEngine.Debug.LogError(
                        "CitizenPanicSystem requires exactly one " +
                        $"CitizenPanicConfig; found {_panicConfigQuery.CalculateEntityCount()}. " +
                        "Panic transitions are paused until configuration is fixed."
                    );
                    _configurationErrorLogged = true;
                }

                return;
            }

            _configurationErrorLogged = false;

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);
            foreach (var (citizenState, navigation, transform, decision) in
                     SystemAPI.Query<
                             RefRO<CitizenStateComponent>,
                             RefRW<CitizenNavigation>,
                             RefRO<LocalTransform>,
                             RefRO<AgentDecision>>()
                         .WithAll<Citizen>())
            {
                if (citizenState.ValueRO.Value != CitizenState.Panic)
                    continue;

                float3 position = transform.ValueRO.Position;
                bool reachedTarget = navigation.ValueRO.PanicTargetSet != 0 &&
                    math.distance(position, navigation.ValueRO.TargetPosition) <
                    config.TargetReachedDistance;

                bool shouldChooseTarget = navigation.ValueRO.PanicTargetSet == 0 ||
                                          reachedTarget ||
                                          (decision.ValueRO.Reactions & ReactionFlags.RedirectPanic) != 0;
                if (!shouldChooseTarget)
                    continue;

                float3 forward = math.forward(transform.ValueRO.Rotation);
                forward.y = 0f;
                float3 fleeDirection = math.normalizesafe(forward, math.forward());
                if (transformLookup.TryGetComponent(decision.ValueRO.Target, out var threat))
                {
                    float3 away = position - threat.Position;
                    away.y = 0f;
                    fleeDirection = math.normalizesafe(away, fleeDirection);
                }

                navigation.ValueRW.TargetPosition =
                    position + fleeDirection * config.PanicDistance;
                navigation.ValueRW.PanicTargetSet = 1;
            }
        }
    }
}
