using Components;
using Systems.Navigation;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDecisionSystem))]
    [UpdateBefore(typeof(CitizenPanicSystem))]
    [UpdateBefore(typeof(CitizenObserveSystem))]
    public partial struct CitizenStateMachineSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            bool hasPanicConfig = SystemAPI.TryGetSingleton<CitizenPanicConfig>(
                out var panicConfig
            );

            var timers = SystemAPI.GetComponentLookup<CitizenEmotionTimer>();
            var navigationLookup =
                SystemAPI.GetComponentLookup<CitizenNavigation>();
            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);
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

                bool inPanic = currentState == CitizenState.Panic;
                bool terrified = currentState == CitizenState.Terrified;
                bool wantsPanic = currentDecision.Action == AgentAction.Panic;
                if (inPanic || terrified || wantsPanic)
                {
                    bool hasTimer = timers.TryGetComponent(entity, out var timer);
                    if (hasPanicConfig && hasTimer && navigationLookup.HasComponent(entity))
                    {
                        // Only expiry can end a committed panic period.
                        if (inPanic && timer.RemainingTime > 0f)
                            continue;

                        bool threatened = IsValidTarget(currentDecision.Target, ref transformLookup);
                        if (threatened && wantsPanic)
                        {
                            BeginPeriod(entity, CitizenState.Panic, ref currentState, panicConfig,
                                ref timers, ref navigationLookup);
                            continue;
                        }

                        if (inPanic)
                        {
                            BeginPeriod(entity, CitizenState.Terrified, ref currentState, panicConfig,
                                ref timers, ref navigationLookup);
                            continue;
                        }

                        // With no escape, hold at zero until a later decision or threat loss.
                        if (terrified && (timer.RemainingTime > 0f || threatened))
                            continue;
                    }

                    if (inPanic || terrified)
                    {
                        if (hasTimer)
                            timers[entity] = default;
                        currentState = TryRestoreRoute(entity, ref navigationLookup,
                            ref walkPointLookup, ref neighbourLookup)
                            ? CitizenState.Walking
                            : CitizenState.Idle;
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

                if (currentState == CitizenState.Walking &&
                    navigationLookup.HasComponent(entity) &&
                    navigationLookup[entity].RouteEnded != 0)
                {
                    currentState = CitizenState.Idle;
                }
            }
        }

        private static void BeginPeriod(
            Entity entity,
            CitizenState nextState,
            ref CitizenState currentState,
            in CitizenPanicConfig config,
            ref ComponentLookup<CitizenEmotionTimer> timers,
            ref ComponentLookup<CitizenNavigation> navigationLookup)
        {
            var navigation = navigationLookup[entity];
            float duration = nextState == CitizenState.Panic
                ? navigation.Random.NextFloat(config.PanicDurationMin, config.PanicDurationMax)
                : navigation.Random.NextFloat(config.TerrifiedDurationMin, config.TerrifiedDurationMax);
            navigation.PanicTargetSet = 0;
            navigation.RouteEnded = 0;
            navigationLookup[entity] = navigation;
            timers[entity] = new CitizenEmotionTimer { RemainingTime = duration };
            currentState = nextState;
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
