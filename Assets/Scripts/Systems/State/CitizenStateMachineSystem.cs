using Components;
using Unity.Entities;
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
                if (currentDecision.Action == AgentAction.Attack &&
                    IsValidTarget(currentDecision.Target, ref transformLookup))
                {
                    if ((inPanic || terrified) && timers.TryGetComponent(entity, out var activeTimer))
                    {
                        if (inPanic && activeTimer.RemainingTime > 0f)
                            continue;
                        timers[entity] = default;
                    }
                    currentState = CitizenState.Fighting;
                    continue;
                }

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
                        if (navigationLookup.TryGetComponent(entity, out var route))
                        {
                            // Panic overwrote the destination. Navigation will rejoin from the
                            // actual position once Standing, even if config or timer disappeared.
                            route.Recovery = new WalkingRecovery { WaitingForRoute = WalkRouteWait.Restore };
                            route.CurrentPoint = Entity.Null;
                            route.TargetPosition = default;
                            route.PanicTargetSet = route.RouteEnded = 0;
                            navigationLookup[entity] = route;
                            currentState = CitizenState.Walking;
                        }
                        else
                            currentState = CitizenState.Idle;
                    }
                    continue;
                }

                if (currentState == CitizenState.Fighting)
                {
                    currentState = CitizenState.Idle;
                    if (navigationLookup.TryGetComponent(entity, out var navigation))
                    {
                        navigation.Recovery = new WalkingRecovery { WaitingForRoute = WalkRouteWait.Restore };
                        navigation.CurrentPoint = Entity.Null;
                        navigation.RouteEnded = 0;
                        navigationLookup[entity] = navigation;
                        currentState = CitizenState.Walking;
                    }
                }

                if (currentDecision.Action == AgentAction.Observe &&
                    IsValidTarget(currentDecision.Target, ref transformLookup))
                {
                    currentState = CitizenState.Observing;
                    continue;
                }

                // Observing only rotated the body. Resume the saved destination or wait.
                // A stale Observe decision must not restart recovery every frame.
                if (currentState == CitizenState.Observing)
                    currentState = navigationLookup.HasComponent(entity) ? CitizenState.Walking : CitizenState.Idle;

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
            navigation.Recovery = default;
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
    }
}
