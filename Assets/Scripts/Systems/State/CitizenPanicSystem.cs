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
            var planner = new PanicRoutePlanner(SystemAPI.GetComponentLookup<PanicPoint>(true),
                SystemAPI.GetBufferLookup<PanicPointConnection>(true), config);
            bool hasPhysics = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics);
            var probe = hasPhysics ? new MovementObstacleProbe(physics.CollisionWorld) : MovementObstacleProbe.Disabled;
            NativeArray<Entity> nodes = default;
            bool loadedNodes = false;

            foreach (var (citizenState, navigation, transform, decision, panicRoute, body) in
                     SystemAPI.Query<
                             RefRO<CitizenStateComponent>,
                             RefRW<CitizenNavigation>,
                             RefRO<LocalTransform>,
                             RefRO<AgentDecision>,
                             RefRW<CitizenPanicNavigation>,
                             RefRO<KnockdownTarget>>()
                         .WithAll<Citizen>())
            {
                if (!configured || citizenState.ValueRO.Value != CitizenState.Panic)
                {
                    if (panicRoute.ValueRO.Phase != PanicRoutePhase.None)
                        panicRoute.ValueRW.ClearRoute();
                    continue;
                }
                if (body.ValueRO.State != BodyState.Standing)
                    continue;

                ref var route = ref panicRoute.ValueRW;
                ref var nav = ref navigation.ValueRW;
                float3 position = transform.ValueRO.Position;
                bool reached = math.distance(position, nav.TargetPosition) <= config.TargetReachedDistance;
                bool leftSegment = false;
                if (route.Phase == PanicRoutePhase.Entering || route.Phase == PanicRoutePhase.Following)
                {
                    if (planner.TryContinue(position, ref route, ref nav, reached))
                        continue;

                    // Until junction selection is implemented, leave the graph for one retry interval.
                    route.ClearRoute();
                    route.Phase = PanicRoutePhase.Fallback;
                    route.RetryRemaining = config.GraphRetryInterval;
                    leftSegment = true;
                }
                else
                    route.RetryRemaining = math.max(0f, route.RetryRemaining - dt);

                bool redirect = (decision.ValueRO.Reactions & ReactionFlags.RedirectPanic) != 0;
                bool needsTarget = leftSegment || reached || nav.PanicTargetSet == 0 || redirect;
                if (route.RetryRemaining > 0f && !needsTarget)
                    continue;

                float3 forward = math.forward(transform.ValueRO.Rotation);
                forward.y = 0f;
                float3 fleeDirection = math.normalizesafe(forward, math.forward());
                bool hasThreat = transformLookup.TryGetComponent(decision.ValueRO.Target, out var threat);
                if (hasThreat)
                {
                    float3 away = position - threat.Position;
                    away.y = 0f;
                    fleeDirection = math.normalizesafe(away, fleeDirection);
                }

                if (route.RetryRemaining <= 0f)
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
                    route.Phase = PanicRoutePhase.Fallback;
                    route.RetryRemaining = config.GraphRetryInterval;
                }

                if (needsTarget)
                {
                    nav.TargetPosition = position + fleeDirection * config.PanicDistance;
                    nav.PanicTargetSet = 1;
                }
            }
        }
    }
}
