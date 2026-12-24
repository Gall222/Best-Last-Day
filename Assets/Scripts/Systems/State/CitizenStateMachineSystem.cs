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
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var fighters = SystemAPI.GetComponentLookup<CitizenMelee>(true);
            var navigationLookup =
                SystemAPI.GetComponentLookup<CitizenNavigation>();
            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);
            foreach (var (citizenState, life, decision, entity) in
                     SystemAPI.Query<
                             RefRW<CitizenStateComponent>,
                             RefRW<CitizenLifeMode>,
                             RefRO<AgentDecision>>()
                         .WithAll<Citizen>().WithNone<InsideBuilding>()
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
                ref var mode = ref life.ValueRW.Value;
                bool damaged = (currentDecision.Reactions & ReactionFlags.Damaged) != 0;
                bool incident = damaged || (currentDecision.Reactions &
                    (ReactionFlags.DangerousSwing | ReactionFlags.Witness)) != 0;
                if (incident)
                    EnterSurvival(entity, ref mode, currentState, ref navigationLookup);

                bool finishing = fighters.TryGetComponent(entity, out var swing) && swing.FinishBeforeAI;
                if (CharacterControl.Owned(controls, entity) || finishing)
                {
                    currentState = finishing ? CitizenState.Fighting : CitizenState.Idle;
                    continue;
                }
                if (mode == LifeMode.Normal && currentState == CitizenState.Idle &&
                    navigationLookup.TryGetComponent(entity, out var resume) &&
                    resume.Recovery.WaitingForRoute == WalkRouteWait.Restore)
                    currentState = CitizenState.Walking;

                if (mode == LifeMode.Survival && currentState == CitizenState.Walking)
                    currentState = CitizenState.Idle;

                if (currentDecision.Action == AgentAction.Attack &&
                    IsValidTarget(currentDecision.Target, ref transformLookup))
                {
                    if ((inPanic || terrified) && timers.TryGetComponent(entity, out var activeTimer))
                    {
                        if (inPanic && activeTimer.RemainingTime > 0f)
                            continue;
                        timers[entity] = default;
                    }
                    EnterSurvival(entity, ref mode, currentState, ref navigationLookup);
                    currentState = CitizenState.Fighting;
                    continue;
                }

                if (currentDecision.Action == AgentAction.Terrified)
                {
                    if (terrified || (inPanic && timers.TryGetComponent(entity, out var period) &&
                        period.RemainingTime > 0f)) continue;
                    if (hasPanicConfig && timers.HasComponent(entity) && navigationLookup.HasComponent(entity))
                        BeginPeriod(entity, CitizenState.Terrified, ref currentState, panicConfig,
                            ref timers, ref navigationLookup);
                    else
                        currentState = CitizenState.Terrified;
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
                        if ((incident || threatened) && wantsPanic)
                        {
                            EnterSurvival(entity, ref mode, currentState, ref navigationLookup);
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
                        ClearDestination(entity, ref navigationLookup);
                        currentState = CitizenState.Idle;
                    }
                    continue;
                }

                if (currentState == CitizenState.Fighting)
                    currentState = CitizenState.Idle;

                if (currentDecision.Action == AgentAction.Observe &&
                    IsValidTarget(currentDecision.Target, ref transformLookup))
                {
                    currentState = CitizenState.Observing;
                    continue;
                }

                // Observing only rotated the body. Resume the saved destination or wait.
                // A stale Observe decision must not restart recovery every frame.
                if (currentState == CitizenState.Observing)
                    currentState = mode == LifeMode.Normal && navigationLookup.HasComponent(entity)
                        ? CitizenState.Walking : CitizenState.Idle;

                if (currentState == CitizenState.Walking &&
                    navigationLookup.HasComponent(entity) &&
                    navigationLookup[entity].RouteEnded != 0)
                {
                    currentState = CitizenState.Idle;
                }
            }
        }

        private static void EnterSurvival(Entity entity, ref LifeMode mode, CitizenState state,
            ref ComponentLookup<CitizenNavigation> navigation)
        {
            if (mode == LifeMode.Survival)
                return;

            mode = LifeMode.Survival;
            if (state != CitizenState.Panic && state != CitizenState.Fighting)
                ClearDestination(entity, ref navigation);
        }

        private static void ClearDestination(Entity entity, ref ComponentLookup<CitizenNavigation> navigation)
        {
            if (!navigation.TryGetComponent(entity, out var route))
                return;

            // Keep the individual random stream and movement preferences.
            route.Recovery = default;
            route.CurrentPoint = Entity.Null;
            route.TargetPosition = default;
            route.PanicTargetSet = route.RouteEnded = 0;
            navigation[entity] = route;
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
