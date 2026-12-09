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
            var zombieLookup =
                SystemAPI.GetComponentLookup<ZombieTag>(true);
            var attackLookup =
                SystemAPI.GetComponentLookup<ZombieAttack>(true);

            foreach (var (citizenState, navigation, transform, perception) in
                     SystemAPI.Query<
                             RefRO<CitizenStateComponent>,
                             RefRW<CitizenNavigation>,
                             RefRO<LocalTransform>,
                             RefRO<AgentPerception>>()
                         .WithAll<Citizen>())
            {
                if (citizenState.ValueRO.Value != CitizenState.Panic)
                    continue;

                float3 position = transform.ValueRO.Position;
                Entity threatEntity = Entity.Null;
                bool hasThreat = perception.ValueRO.HasThreat != 0 &&
                                 perception.ValueRO.Threat != Entity.Null &&
                                 zombieLookup.HasComponent(perception.ValueRO.Threat) &&
                                 transformLookup.HasComponent(perception.ValueRO.Threat);

                if (hasThreat)
                {
                    threatEntity = perception.ValueRO.Threat;
                }
                else if (perception.ValueRO.WitnessedAttack != 0 &&
                         perception.ValueRO.AttackingZombie != Entity.Null &&
                         zombieLookup.HasComponent(perception.ValueRO.AttackingZombie) &&
                         transformLookup.HasComponent(perception.ValueRO.AttackingZombie) &&
                         attackLookup.HasComponent(perception.ValueRO.AttackingZombie))
                {
                    ZombieAttack attack = attackLookup[perception.ValueRO.AttackingZombie];
                    if (attack.State == ZombieAttackState.Starting ||
                        attack.State == ZombieAttackState.Attacking)
                    {
                        threatEntity = perception.ValueRO.AttackingZombie;
                        hasThreat = true;
                    }
                }

                bool reachedTarget = navigation.ValueRO.PanicTargetSet != 0 &&
                    math.distance(position, navigation.ValueRO.TargetPosition) <
                    config.TargetReachedDistance;

                bool shouldChooseTarget = navigation.ValueRO.PanicTargetSet == 0 ||
                                          (reachedTarget && hasThreat);
                if (!shouldChooseTarget)
                    continue;

                float3 fleeDirection;
                if (hasThreat)
                {
                    float3 threatPosition =
                        transformLookup[threatEntity].Position;
                    fleeDirection = position - threatPosition;
                    fleeDirection.y = 0f;
                    fleeDirection = math.normalizesafe(
                        fleeDirection,
                        new float3(1f, 0f, 0f)
                    );
                }
                else
                {
                    // If the threat vanished before the first escape target
                    // was assigned, continue along the former route direction.
                    fleeDirection = navigation.ValueRO.TargetPosition - position;
                    fleeDirection.y = 0f;
                    fleeDirection = math.normalizesafe(
                        fleeDirection,
                        new float3(1f, 0f, 0f)
                    );
                }

                navigation.ValueRW.TargetPosition =
                    position + fleeDirection * config.PanicDistance;
                navigation.ValueRW.PanicTargetSet = 1;
            }
        }
    }
}
