using Components;
using Systems.Movement;
using Systems.Navigation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems.State
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenStateMachineSystem))]
    [UpdateBefore(typeof(CitizenObserveSystem))]
    [UpdateBefore(typeof(Navigation.CitizenNavigationSystem))]
    public partial struct CitizenPanicSystem : ISystem
    {
        private EntityQuery _panicConfigQuery;
        private EntityQuery _nodes;
        private bool _configurationErrorLogged;

        public void OnCreate(ref SystemState state)
        {
            // Don't validate the streamed config before there are citizens to process.
            state.RequireForUpdate<Citizen>();
            _nodes = state.GetEntityQuery(ComponentType.ReadOnly<PanicPoint>(),
                ComponentType.ReadOnly<PanicPointConnection>());
            _panicConfigQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<CitizenPanicConfig>()
            );
        }

        public void OnUpdate(ref SystemState state)
        {
            bool configured = SystemAPI.TryGetSingleton<CitizenPanicConfig>(out var config);
            if (!configured && !_configurationErrorLogged)
            {
                UnityEngine.Debug.LogError("CitizenPanicSystem requires exactly one " +
                    $"CitizenPanicConfig; found {_panicConfigQuery.CalculateEntityCount()}.");
            }
            _configurationErrorLogged = !configured;

            float dt = SystemAPI.Time.DeltaTime;
            var transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var obstacles = SystemAPI.GetComponentLookup<LocalObstacleAvoidance>(true);
            var progress = SystemAPI.GetComponentLookup<MovementProgress>(true);
            var points = SystemAPI.GetComponentLookup<PanicPoint>(true);
            var planner = new PanicRoutePlanner(points,
                SystemAPI.GetBufferLookup<PanicPointConnection>(true), config);
            bool hasPhysics = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics);
            var profiles = SystemAPI.GetComponentLookup<CharacterBody>(true);
            NativeArray<Entity> nodes = default;
            bool loadedNodes = false;

            foreach (var (citizenState, navigation, transform, decision, panicRoute, body, movement, entity) in
                     SystemAPI.Query<
                             RefRO<CitizenStateComponent>,
                             RefRW<CitizenNavigation>,
                             RefRO<LocalTransform>,
                             RefRO<AgentDecision>,
                             RefRW<CitizenPanicNavigation>,
                             RefRO<KnockdownTarget>,
                             RefRO<CitizenMovement>>()
                         .WithAll<Citizen, CharacterBody>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (!configured || citizenState.ValueRO.Value != CitizenState.Panic)
                {
                    if (panicRoute.ValueRO.Phase != PanicRoutePhase.None)
                        panicRoute.ValueRW.EndPanic();
                    continue;
                }
                ref var route = ref panicRoute.ValueRW;
                route.TickFailures(dt, points);
                route.ResetAvoidance = 0;
                if (body.ValueRO.State != BodyState.Standing)
                    continue;

                // Navigation changes context later this frame. Ignore all previous-mode evidence.
                bool panicContext = obstacles.TryGetComponent(entity, out var local) &&
                                    local.MovementContext == (byte)MovementContext.Panic;
                if (!panicContext)
                    local = default;
                bool escaping = local.Phase == ObstacleAvoidancePhase.Escaping && local.EscapeRemaining > 0f;
                bool blocked = panicContext && !escaping && progress.TryGetComponent(entity, out var sample) &&
                               sample.Blocked != 0 && navigation.ValueRO.ProgressRevision == route.Revision;
                ref var nav = ref navigation.ValueRW;
                var probe = MovementObstacleProbe.ForCharacter(physics, hasPhysics,
                    profiles.GetRefRO(entity).ValueRO, transform.ValueRO.Scale);
                float3 position = transform.ValueRO.Position;
                float3 forward = math.forward(transform.ValueRO.Rotation);
                bool reached = math.distance(position, nav.TargetPosition) <= config.TargetReachedDistance;
                bool hasThreat = transformLookup.TryGetComponent(decision.ValueRO.Target, out var threat);
                bool leftSegment = false;
                float retry = config.GraphRetryInterval;
                if (blocked && route.Phase != PanicRoutePhase.Fallback)
                {
                    if (planner.TryReplaceBlocked(position, forward.xz, movement.ValueRO.RunSpeed,
                            ref route, ref nav, hasPhysics, probe, hasThreat, threat.Position.xz))
                        continue;
                    route.ClearRoute();
                    route.Phase = PanicRoutePhase.Fallback;
                    leftSegment = true;
                }
                if (route.Phase != PanicRoutePhase.None && route.Phase != PanicRoutePhase.Fallback)
                {
                    bool detouring = escaping || local.Phase == ObstacleAvoidancePhase.Avoiding ||
                                     local.Phase == ObstacleAvoidancePhase.NoLocalDirection;
                    if (planner.TryContinue(position, forward.xz, movement.ValueRO.RunSpeed, ref route, ref nav, hasPhysics,
                            probe, hasThreat, threat.Position.xz, detouring))
                        continue;

                    // Lost the active segment or found no locally reachable exit.
                    route.ClearRoute();
                    route.Phase = PanicRoutePhase.Fallback;
                    route.Changed(false);
                    route.RetryRemaining = RetryDelay(entity, retry);
                    leftSegment = true;
                }
                else
                    route.RetryRemaining = math.max(0f, route.RetryRemaining - dt);

                bool redirect = (decision.ValueRO.Reactions & ReactionFlags.RedirectPanic) != 0;
                bool needsTarget = blocked || leftSegment || reached || nav.PanicTargetSet == 0 || redirect;
                if (route.RetryRemaining > 0f && !needsTarget)
                    continue;

                forward.y = 0f;
                float3 fleeDirection = math.normalizesafe(forward, math.forward());
                if (hasThreat)
                {
                    float3 away = position - threat.Position;
                    away.y = 0f;
                    fleeDirection = math.normalizesafe(away, fleeDirection);
                }

                if (!escaping && route.RetryRemaining <= 0f)
                {
                    if (hasPhysics && !loadedNodes)
                    {
                        nodes = _nodes.ToEntityArray(state.WorldUpdateAllocator);
                        loadedNodes = true;
                    }
                    if (hasPhysics && planner.TryEnter(nodes, position, fleeDirection, hasThreat,
                            probe, ref route, out var entry))
                    {
                        nav.TargetPosition = entry;
                        nav.PanicTargetSet = 1;
                        continue;
                    }
                    if (route.Phase == PanicRoutePhase.None || leftSegment || blocked)
                        route.Changed(blocked);
                    route.Phase = PanicRoutePhase.Fallback;
                    route.NoAlternative = 1;
                    route.RetryRemaining = RetryDelay(entity, retry);
                }
                else if (blocked)
                {
                    // A new direct target consumes the request without bringing the graph retry forward.
                    route.Changed(true);
                    route.NoAlternative = 1;
                }

                if (needsTarget)
                {
                    nav.TargetPosition = position + fleeDirection * config.PanicDistance;
                    nav.PanicTargetSet = 1;
                }
            }
        }

        private static float RetryDelay(Entity entity, float interval)
        {
            // Spread retries over one additional interval, without consuming navigation.Random.
            float fraction = math.hash(new uint2((uint)entity.Index, (uint)entity.Version)) / (float)uint.MaxValue;
            return interval * (1f + fraction);
        }
    }
}
