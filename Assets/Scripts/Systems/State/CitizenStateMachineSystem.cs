using Components;
using Systems.Navigation;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDecisionSystem))]
    [UpdateAfter(typeof(CitizenRecoverySystem))]
    [UpdateBefore(typeof(CitizenPanicSystem))]
    [UpdateBefore(typeof(CitizenObserveSystem))]
    public partial struct CitizenStateMachineSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            bool hasPanicConfig = SystemAPI.TryGetSingleton<CitizenPanicConfig>(
                out var panicConfig
            );

            var perceptionLookup =
                SystemAPI.GetComponentLookup<AgentPerception>(true);
            var recoveryLookup =
                SystemAPI.GetComponentLookup<CitizenRecovery>();
            var navigationLookup =
                SystemAPI.GetComponentLookup<CitizenNavigation>();
            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);
            var zombieLookup =
                SystemAPI.GetComponentLookup<ZombieTag>(true);
            var attackLookup =
                SystemAPI.GetComponentLookup<ZombieAttack>(true);
            var walkPointLookup =
                SystemAPI.GetComponentLookup<WalkPoint>(true);
            var neighbourLookup =
                SystemAPI.GetBufferLookup<WalkPointNeighbour>(true);

            foreach (var (citizenState, decision, entity) in
                     SystemAPI.Query<
                             RefRW<CitizenStateComponent>,
                             RefRO<AgentDecision>>()
                         .WithAll<Citizen>()
                         .WithEntityAccess())
            {
                ref CitizenState currentState = ref citizenState.ValueRW.Value;
                AgentDecision currentDecision = decision.ValueRO;

                // Death and zombie conversion remain owned by their lifecycle systems.
                if (currentState == CitizenState.Dead ||
                    currentState == CitizenState.Zombie)
                {
                    continue;
                }

                AgentPerception perception = default;
                if (perceptionLookup.HasComponent(entity))
                    perception = perceptionLookup[entity];

                bool hasThreat = perception.HasThreat != 0 &&
                                 perception.Threat != Entity.Null &&
                                 zombieLookup.HasComponent(perception.Threat) &&
                                 transformLookup.HasComponent(perception.Threat);

                Entity activeAttacker = Entity.Null;
                if (perception.WitnessedAttack != 0 &&
                    perception.AttackingZombie != Entity.Null &&
                    zombieLookup.HasComponent(perception.AttackingZombie) &&
                    transformLookup.HasComponent(perception.AttackingZombie) &&
                    attackLookup.HasComponent(perception.AttackingZombie))
                {
                    ZombieAttack attack = attackLookup[perception.AttackingZombie];
                    if (attack.State == ZombieAttackState.Starting ||
                        attack.State == ZombieAttackState.Attacking)
                    {
                        activeAttacker = perception.AttackingZombie;
                    }
                }

                bool hasActiveThreat = hasThreat || activeAttacker != Entity.Null;

                // Panic is committed until its escape target is reached safely.
                if (currentState == CitizenState.Panic)
                {
                    if (!hasPanicConfig)
                    {
                        currentState = TryRestoreRoute(
                            entity,
                            ref navigationLookup,
                            ref walkPointLookup,
                            ref neighbourLookup)
                            ? CitizenState.Walking
                            : CitizenState.Idle;
                        continue;
                    }

                    if (!navigationLookup.HasComponent(entity))
                    {
                        currentState = currentDecision.Action == AgentAction.Observe &&
                                       IsValidTarget(currentDecision.Target, ref transformLookup)
                            ? CitizenState.Observing
                            : CitizenState.Idle;
                        continue;
                    }

                    CitizenNavigation navigation = navigationLookup[entity];
                    if (navigation.PanicTargetSet == 0 ||
                        !transformLookup.HasComponent(entity))
                    {
                        continue;
                    }

                    bool reachedEscapeTarget = math.distance(
                        transformLookup[entity].Position,
                        navigation.TargetPosition
                    ) < panicConfig.TargetReachedDistance;

                    if (hasActiveThreat || !reachedEscapeTarget)
                        continue;

                    if (recoveryLookup.HasComponent(entity))
                    {
                        currentState = CitizenState.Recovering;
                        CitizenRecovery recovery = recoveryLookup[entity];
                        recovery.RemainingTime = panicConfig.RecoveryDuration;
                        recoveryLookup[entity] = recovery;
                    }
                    else
                    {
                        currentState = TryRestoreRoute(
                            entity,
                            ref navigationLookup,
                            ref walkPointLookup,
                            ref neighbourLookup)
                            ? CitizenState.Walking
                            : CitizenState.Idle;
                    }

                    continue;
                }

                if (currentDecision.Action == AgentAction.Panic)
                {
                    // Missing or duplicate configuration is diagnosed by the
                    // panic executor; do not enter a state it cannot execute.
                    if (hasPanicConfig &&
                        hasActiveThreat &&
                        navigationLookup.HasComponent(entity))
                    {
                        CitizenNavigation navigation = navigationLookup[entity];
                        navigation.PanicTargetSet = 0;
                        navigation.RouteEnded = 0;
                        navigationLookup[entity] = navigation;
                        currentState = CitizenState.Panic;
                    }

                    continue;
                }

                if (currentDecision.Action == AgentAction.Observe &&
                    IsValidTarget(currentDecision.Target, ref transformLookup))
                {
                    currentState = CitizenState.Observing;
                    continue;
                }

                if (currentState == CitizenState.Observing ||
                    (currentDecision.Action == AgentAction.Observe &&
                     !IsValidTarget(currentDecision.Target, ref transformLookup)))
                {
                    currentState = TryRestoreRoute(
                        entity,
                        ref navigationLookup,
                        ref walkPointLookup,
                        ref neighbourLookup)
                        ? CitizenState.Walking
                        : CitizenState.Idle;
                    continue;
                }

                if (currentState == CitizenState.Recovering &&
                    !hasActiveThreat &&
                    currentDecision.Action == AgentAction.None &&
                    recoveryLookup.HasComponent(entity) &&
                    recoveryLookup[entity].RemainingTime <= 0f)
                {
                    currentState = TryRestoreRoute(
                        entity,
                        ref navigationLookup,
                        ref walkPointLookup,
                        ref neighbourLookup)
                        ? CitizenState.Walking
                        : CitizenState.Idle;
                    continue;
                }

                if (currentState == CitizenState.Walking &&
                    navigationLookup.HasComponent(entity) &&
                    navigationLookup[entity].RouteEnded != 0)
                {
                    currentState = CitizenState.Idle;
                }
            }
        }

        private static bool IsValidTarget(
            Entity target,
            ref ComponentLookup<LocalTransform> transformLookup)
        {
            return target != Entity.Null &&
                   transformLookup.HasComponent(target);
        }

        private static bool TryRestoreRoute(
            Entity entity,
            ref ComponentLookup<CitizenNavigation> navigationLookup,
            ref ComponentLookup<WalkPoint> walkPointLookup,
            ref BufferLookup<WalkPointNeighbour> neighbourLookup)
        {
            if (!navigationLookup.HasComponent(entity))
                return false;

            CitizenNavigation navigation = navigationLookup[entity];
            if (!CitizenRoutePlanner.TryGetNextTarget(
                    navigation.CurrentPoint,
                    ref navigation.Random,
                    navigation.LateralOffset,
                    ref walkPointLookup,
                    ref neighbourLookup,
                    out Entity nextPoint,
                    out float3 nextTargetPosition))
            {
                navigation.RouteEnded = 1;
                navigation.PanicTargetSet = 0;
                navigationLookup[entity] = navigation;
                return false;
            }

            navigation.CurrentPoint = nextPoint;
            navigation.TargetPosition = nextTargetPosition;
            navigation.RouteEnded = 0;
            navigation.PanicTargetSet = 0;
            navigationLookup[entity] = navigation;
            return true;
        }
    }
}
