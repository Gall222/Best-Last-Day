using Components;
using Systems.Movement;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems.Navigation
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(Systems.State.CitizenPanicSystem))]
    [UpdateAfter(typeof(Systems.State.CitizenObserveSystem))]
    public partial struct CitizenNavigationSystem : ISystem
    {
        private EntityQuery _walkPoints;

        // Радиус обнаружения соседних жителей.
        private const float AvoidanceRadius = 1.2f;

        private EntityQuery _neighbors;
        
        public void OnCreate(ref SystemState state)
        {
            _walkPoints = state.GetEntityQuery(ComponentType.ReadOnly<WalkPoint>());
            _neighbors = SystemAPI.QueryBuilder().WithAll<LocalTransform, KnockdownTarget, CitizenStateComponent>()
                .WithAny<Citizen, ZombieTag>().Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            var routes = SystemAPI.GetComponentLookup<CitizenPanicNavigation>(true);
            var panicPoints = SystemAPI.GetComponentLookup<PanicPoint>(true);
            SystemAPI.TryGetSingleton<CitizenPanicConfig>(out var panicConfig);
            var walkingSettings = SystemAPI.TryGetSingleton<CitizenWalkingConfig>(out var walking)
                ? walking.Movement : CitizenWalkingConfig.Create();
            var panicSettings = new LocalMovementSettings
            {
                TurnRate = panicConfig.PanicMaxTurnRadiansPerSecond,
                SafetyMargin = panicConfig.SafetyMargin,
                ResumeDelay = panicConfig.PanicMovementResumeDelay,
                Obstacles = panicConfig.Obstacles,
                Progress = panicConfig.Progress
            };

            // Один раз за кадр получаем физический мир для проверки препятствий.
            var obstacleProbe = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(
                out var physicsWorld)
                ? new MovementObstacleProbe(physicsWorld.CollisionWorld)
                : MovementObstacleProbe.Disabled;

            var entities = _neighbors.ToEntityArray(
                state.WorldUpdateAllocator
            );
            
            var pointLookup =
                SystemAPI.GetComponentLookup<WalkPoint>(true);

            var neighbourLookup =
                SystemAPI.GetBufferLookup<WalkPointNeighbour>(true);

            var planner = new CitizenRoutePlanner(pointLookup, neighbourLookup, _walkPoints, state.WorldUpdateAllocator);

            // Получаем позиции всех жителей.
            var transforms = _neighbors.ToComponentDataArray<LocalTransform>(
                state.WorldUpdateAllocator
            );

            var knockdownTargets = _neighbors.ToComponentDataArray<KnockdownTarget>(
                state.WorldUpdateAllocator
            );

            // Создаём пространственную сетку.
            var grid = new NativeParallelMultiHashMap<int2, NeighborGridEntry>(
                math.max(1, transforms.Length),
                state.WorldUpdateAllocator
            );

            CitizenSpatialGrid.Build(
                entities,
                transforms,
                knockdownTargets,
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true),
                ref grid
            );

            foreach (var (
                         transform,
                         movement,
                         navigation,
                         citizenState,
                         knockdownTarget,
                         obstacles,
                         progress,
                         entity
                         ) in SystemAPI.Query<
                         RefRW<LocalTransform>,
                         RefRO<CitizenMovement>,
                         RefRW<CitizenNavigation>,
                         RefRO<CitizenStateComponent>,
                         RefRO<KnockdownTarget>,
                         RefRW<LocalObstacleAvoidance>,
                         RefRW<MovementProgress>>().WithEntityAccess())
            {
                CitizenState currentState = citizenState.ValueRO.Value;
                if (currentState == CitizenState.Fighting)
                    continue;
                
                ref var local = ref obstacles.ValueRW;
                ref var sample = ref progress.ValueRW;
                bool panic = currentState == CitizenState.Panic;
                var context = panic ? MovementContext.Panic :
                    currentState == CitizenState.Walking ? MovementContext.Walking : MovementContext.None;
                bool entering = local.MovementContext != (byte)context;
                if (entering)
                {
                    sample = default;
                    local = new LocalObstacleAvoidance { MovementContext = (byte)context };
                    navigation.ValueRW.ProgressRevision = 0;
                    navigation.ValueRW.ShowTerrified = 0;
                }
                if (currentState == CitizenState.Walking || currentState == CitizenState.Observing)
                    WalkingRouteRecovery.Tick(ref navigation.ValueRW.Recovery, deltaTime, ref planner);
                if (context == MovementContext.None)
                    continue;

                if (knockdownTarget.ValueRO.State != BodyState.Standing)
                {
                    sample.ResetWindows();
                    sample.MovingTime = 0f;
                    if (!panic || local.Phase == ObstacleAvoidancePhase.Escaping)
                        local.ResetDirection();
                    local.CheckRemaining = -1f;
                    local.ClearChecks = 0;
                    continue;
                }

                float3 currentPosition = transform.ValueRO.Position;
                if (!panic && !WalkingRouteRecovery.CanMove(ref navigation.ValueRW, ref sample, ref local,
                        ref planner, currentPosition, entity, entering))
                    continue;

                float3 targetPosition = navigation.ValueRO.TargetPosition;
                float3 direction = targetPosition - currentPosition;
                float3 avoidance = NeighborAvoidanceCalculator.Calculate(
                    currentPosition, direction, AvoidanceRadius, grid);

                CitizenPanicNavigation route = default;
                if (currentState == CitizenState.Panic && routes.TryGetComponent(entity, out route) &&
                    navigation.ValueRO.ProgressRevision != route.Revision)
                {
                    sample.ResetWindows();
                    navigation.ValueRW.ProgressRevision = route.Revision;
                    if (route.ResetAvoidance != 0)
                        local.ResetDirection();
                }

                ref readonly var settings = ref (panic ? ref panicSettings : ref walkingSettings);
                MovementStepResult step = CitizenMovementController.Move(
                    ref transform.ValueRW,
                    movement.ValueRO,
                    currentState,
                    targetPosition,
                    avoidance,
                    deltaTime,
                    route,
                    ref local,
                    (uint)entity.Index,
                    settings,
                    navigation.ValueRO.LateralOffset,
                    obstacleProbe,
                    sample.StationaryTime
                );
                if (!panic || route.Phase != PanicRoutePhase.None)
                {
                    ObserveProgress(ref sample, ref navigation.ValueRW, step, currentPosition.xz,
                        transform.ValueRO.Position.xz, deltaTime, panic ? movement.ValueRO.RunSpeed : movement.ValueRO.Speed,
                        (uint)entity.Index, local.Phase, route, settings, panicConfig.PanicStationaryAnimationDelay, panicPoints);
                    if (sample.StationaryTime == 0f && step.Actual > 0f)
                        ObstacleEscapeCalculator.ConfirmProgress(ref local, transform.ValueRO.Position.xz, obstacleProbe.Geometry);
                }
            }

            MoveFighters(ref state, grid, walkingSettings, obstacleProbe, deltaTime);
        }

        // Combat does not require a WalkPoint. Keep all displacement in this system.
        private void MoveFighters(ref SystemState state, in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid,
            in LocalMovementSettings walkingSettings, in MovementObstacleProbe obstacleProbe, float deltaTime)
        {
            if (!SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var meleeConfig))
                return;
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            foreach (var (transform, movement, melee, status, obstacles, progress, entity) in
                     SystemAPI.Query<RefRW<LocalTransform>, RefRO<CitizenMovement>, RefRW<CitizenMelee>,
                         RefRO<CitizenStateComponent>, RefRW<LocalObstacleAvoidance>, RefRW<MovementProgress>>()
                         .WithAll<Citizen>().WithEntityAccess())
            {
                if (status.ValueRO.Value != CitizenState.Fighting)
                    continue;
                ref var local = ref obstacles.ValueRW;
                ref var sample = ref progress.ValueRW;
                bool pursuing = melee.ValueRO.Phase == MeleePhase.Ready && melee.ValueRO.Target != Entity.Null;
                if (local.MovementContext != (byte)MovementContext.Melee || !pursuing)
                {
                    local = new LocalObstacleAvoidance { MovementContext = (byte)MovementContext.Melee };
                    sample = default;
                }
                if (!pursuing || !positions.TryGetComponent(melee.ValueRO.Target, out var destination))
                    continue;

                float3 start = transform.ValueRO.Position;
                float3 direction = destination.Position - start;
                direction.y = 0f;
                if (math.lengthsq(direction) <= meleeConfig.Range * meleeConfig.Range)
                {
                    if (math.lengthsq(direction) > math.EPSILON)
                    {
                        float3 facing = MovementSteering.Steer(transform.ValueRO.Rotation, math.normalize(direction),
                            walkingSettings.TurnRate * deltaTime, (entity.Index & 1) == 0 ? 1f : -1f);
                        transform.ValueRW.Rotation = quaternion.LookRotationSafe(facing, math.up());
                    }
                    continue;
                }

                float3 crowd = NeighborAvoidanceCalculator.Calculate(start, direction, AvoidanceRadius,
                    grid, melee.ValueRO.Target);
                const float approachFraction = 0.95f;
                var step = CitizenMovementController.Move(ref transform.ValueRW, movement.ValueRO,
                    CitizenState.Fighting, start + direction, crowd, deltaTime, default, ref local,
                    (uint)entity.Index, walkingSettings, 0f, obstacleProbe, sample.StationaryTime,
                    meleeConfig.Range * approachFraction);
                melee.ValueRW.Moving = (byte)(step.Actual > 0f ? 1 : 0);
                float2 end = transform.ValueRO.Position.xz;
                if (MovementProgressEvaluator.Accumulate(ref sample, step, start.xz, end, deltaTime,
                        movement.ValueRO.Speed, (uint)entity.Index, local.Phase, walkingSettings.Progress,
                        walkingSettings.ResumeDelay, out _))
                    MovementProgressEvaluator.EvaluateWindow(ref sample, end, default, movement.ValueRO.Speed,
                        local.Phase, walkingSettings.Progress);
                if (step.Actual > 0f && sample.StationaryTime == 0f)
                    ObstacleEscapeCalculator.ConfirmProgress(ref local, end, obstacleProbe.Geometry);
            }
        }

        private static void ObserveProgress(ref MovementProgress sample, ref CitizenNavigation navigation,
            in MovementStepResult step, float2 start, float2 end, float dt, float speed, uint id,
            ObstacleAvoidancePhase phase, in CitizenPanicNavigation route, in LocalMovementSettings settings, float stationaryDelay,
            in ComponentLookup<PanicPoint> points)
        {
            bool due = MovementProgressEvaluator.Accumulate(ref sample, step, start, end, dt, speed, id,
                phase, settings.Progress, settings.ResumeDelay, out var motion);
            bool panic = route.Phase != PanicRoutePhase.None;
            if (panic)
            {
                if (motion == MotionObservation.Resumed)
                    navigation.ShowTerrified = 0;
                else if (motion == MotionObservation.Tracking && sample.StationaryTime >= stationaryDelay)
                    navigation.ShowTerrified = 1;
            }

            if (due)
                MovementProgressEvaluator.EvaluateWindow(ref sample, end, panic ? ProgressAxis(route, points) : default,
                    speed, phase, settings.Progress);

            if (!panic && motion == MotionObservation.Resumed)
                navigation.Recovery.ShowIdle = 0;
        }

        private static float2 ProgressAxis(in CitizenPanicNavigation route, in ComponentLookup<PanicPoint> points)
        {
            bool turning = route.Phase == PanicRoutePhase.Turning;
            Entity from = turning ? route.ToNode : route.FromNode;
            Entity to = turning ? route.NextNode : route.ToNode;
            return from != Entity.Null && points.TryGetComponent(from, out var a) &&
                points.TryGetComponent(to, out var b) ? math.normalizesafe(b.Position.xz - a.Position.xz) : default;
        }
    }
}
