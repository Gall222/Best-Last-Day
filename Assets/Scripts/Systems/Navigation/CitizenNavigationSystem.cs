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
                .WithAny<Citizen, ZombieTag>().WithNone<InsideBuilding>().Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            var inputs = SystemAPI.GetComponentLookup<CharacterInput>(true);
            var motions = SystemAPI.GetComponentLookup<CharacterMotion>();
            var swings = SystemAPI.GetComponentLookup<CitizenMelee>();
            SystemAPI.TryGetSingleton<LocalPlayer>(out var player);
            SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var aimConfig);
            var navigationLookup = SystemAPI.GetComponentLookup<CitizenNavigation>();
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var entrances = SystemAPI.GetComponentLookup<BuildingEntrance>(true);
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
            bool hasPhysics = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld);
            var profiles = SystemAPI.GetComponentLookup<CharacterBody>(true);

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

            float largest = CitizenSpatialGrid.Build(
                entities,
                transforms,
                knockdownTargets,
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true),
                profiles, ref grid
            );

            foreach (var (
                         transform,
                         movement,
                         intent,
                         citizenState,
                         knockdownTarget,
                         obstacles,
                         progress,
                         entity
                         ) in SystemAPI.Query<
                         RefRW<LocalTransform>,
                         RefRO<CitizenMovement>,
                         RefRO<CitizenIntent>,
                         RefRO<CitizenStateComponent>,
                         RefRO<KnockdownTarget>,
                         RefRW<LocalObstacleAvoidance>,
                         RefRW<MovementProgress>>().WithAll<CharacterBody>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                ref readonly var profile = ref profiles.GetRefRO(entity).ValueRO;
                float radius = profile.WorldCollisionRadius(transform.ValueRO.Scale);
                var obstacleProbe = MovementObstacleProbe.ForCharacter(physicsWorld, hasPhysics,
                    profile, transform.ValueRO.Scale);
                bool owned = CharacterControl.Owned(controls, entity);
                CitizenMelee swing = default;
                bool manual = (owned || citizenState.ValueRO.Value == CitizenState.Fighting) &&
                    swings.TryGetComponent(entity, out swing) && swing.Manual;
                if (owned || manual)
                {
                    CharacterInput input = default;
                    bool localControl = owned && controls[entity].PlayerId == player.PlayerId &&
                        inputs.TryGetComponent(entity, out input);
                    bool standing = knockdownTarget.ValueRO.State == BodyState.Standing &&
                        citizenState.ValueRO.Value != CitizenState.Dead;
                    bool aiming = localControl && standing && input.AimHeld && aimConfig.Range > 0f;
                    bool combat = manual || aiming;
                    if (combat && standing)
                    {
                        float turn = movement.ValueRO.RotationSpeed;
                        float3 facing = manual ? swing.ManualDirection : input.AimDirection(aimConfig.Range);
                        float3 heading = MovementSteering.Steer(transform.ValueRO.Rotation, facing,
                            (turn > 0f ? turn : walkingSettings.TurnRate) * deltaTime, 1f);
                        transform.ValueRW.Rotation = quaternion.LookRotationSafe(heading, math.up());
                    }
                    if (!owned) continue; // MoveFighters handles AI. A released manual swing only turns.
                    if (motions.HasComponent(entity))
                    {
                        combat |= localControl && standing && input.FreeAim;
                        var motion = new CharacterMotion { Aiming = aiming, Combat = combat };
                        if (manual || (aiming && !input.FreeAim)) input.Sprint = false;
                        if (localControl && standing &&
                            (citizenState.ValueRO.Value == CitizenState.Idle || manual) &&
                            math.lengthsq(input.Direction) > 0f)
                        {
                            var correction = NeighborAvoidanceCalculator.Calculate(transform.ValueRO.Position,
                                input.Direction, AvoidanceRadius, grid, radius, largest, entity);
                            motion.LocalDirection = CitizenMovementController.MoveDirect(ref transform.ValueRW,
                                movement.ValueRO, input, correction, deltaTime, obstacleProbe, combat);
                            motion.Running = motion.Moved && input.Sprint;
                        }
                        motions[entity] = motion;
                        if (manual)
                        {
                            swing.Moving = (byte)(motion.Moved ? 1 : 0);
                            swings[entity] = swing;
                        }
                    }
                    continue;
                }
                CitizenState currentState = citizenState.ValueRO.Value;
                ref var local = ref obstacles.ValueRW;
                ref var sample = ref progress.ValueRW;
                var plan = intent.ValueRO;
                BuildingEntrance door = default;
                bool shelter = currentState == CitizenState.Idle && plan.Type == CitizenIntentType.SeekShelter &&
                    plan.Suspended == 0 && entrances.TryGetComponent(plan.TargetEntrance, out door) &&
                    door.Available != 0;
                if (shelter && door.Contains(transform.ValueRO.Position))
                {
                    if (knockdownTarget.ValueRO.State == BodyState.Standing)
                    {
                        float3 facing = MovementSteering.Steer(transform.ValueRO.Rotation, door.Inward,
                            walkingSettings.TurnRate * deltaTime, (entity.Index & 1) == 0 ? 1f : -1f);
                        transform.ValueRW.Rotation = quaternion.LookRotationSafe(facing, math.up());
                    }
                    shelter = false;
                }
                // Authoring without a start point has no WalkPoints data, but can still seek shelter.
                bool hasRoute = navigationLookup.TryGetRefRW(entity, out var navigation);
                if (currentState == CitizenState.Fighting || (!hasRoute && !shelter))
                {
                    if (local.MovementContext == (byte)MovementContext.Shelter)
                    {
                        local = default;
                        sample = default;
                    }
                    continue;
                }
                CitizenNavigation unused = default;
                ref var nav = ref (hasRoute ? ref navigation.ValueRW : ref unused);
                bool panic = currentState == CitizenState.Panic;
                var context = shelter ? MovementContext.Shelter : panic ? MovementContext.Panic :
                    currentState == CitizenState.Walking ? MovementContext.Walking : MovementContext.None;
                bool entering = local.MovementContext != (byte)context ||
                    (shelter && local.ShelterEntrance != plan.TargetEntrance);
                if (entering)
                {
                    sample = default;
                    local = new LocalObstacleAvoidance { MovementContext = (byte)context };
                    if (shelter)
                        local.ShelterEntrance = plan.TargetEntrance;
                    nav.ProgressRevision = 0;
                    nav.ShowTerrified = 0;
                }
                if (currentState == CitizenState.Walking || currentState == CitizenState.Observing)
                    WalkingRouteRecovery.Tick(ref nav.Recovery, deltaTime, ref planner);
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
                if (!panic && !shelter && !WalkingRouteRecovery.CanMove(ref nav, ref sample, ref local,
                        ref planner, currentPosition, entity, entering))
                    continue;

                float3 targetPosition = shelter ? door.ApproachPoint : nav.TargetPosition;
                if (shelter)
                    targetPosition.y = currentPosition.y;
                float3 direction = targetPosition - currentPosition;
                float3 avoidance = NeighborAvoidanceCalculator.Calculate(
                    currentPosition, direction, AvoidanceRadius, grid, radius, largest);

                CitizenPanicNavigation route = default;
                if (currentState == CitizenState.Panic && routes.TryGetComponent(entity, out route) &&
                    nav.ProgressRevision != route.Revision)
                {
                    sample.ResetWindows();
                    nav.ProgressRevision = route.Revision;
                    if (route.ResetAvoidance != 0)
                        local.ResetDirection();
                }

                ref readonly var settings = ref (panic ? ref panicSettings : ref walkingSettings);
                var locomotion = movement.ValueRO;
                if (shelter)
                    locomotion.Speed = locomotion.RunSpeed;
                MovementStepResult step = CitizenMovementController.Move(
                    ref transform.ValueRW,
                    locomotion,
                    currentState,
                    targetPosition,
                    avoidance,
                    deltaTime,
                    route,
                    ref local,
                    (uint)entity.Index,
                    settings,
                    nav.LateralOffset,
                    obstacleProbe,
                    sample.StationaryTime
                );
                if (shelter)
                    local.ShelterMoving = (byte)(step.Actual > 0f && !door.Contains(transform.ValueRO.Position) ? 1 : 0);
                if (!panic || route.Phase != PanicRoutePhase.None)
                {
                    ObserveProgress(ref sample, ref nav, step, currentPosition.xz,
                        transform.ValueRO.Position.xz, deltaTime, panic ? locomotion.RunSpeed : locomotion.Speed,
                        (uint)entity.Index, local.Phase, route, settings, panicConfig.PanicStationaryAnimationDelay, panicPoints);
                    if (sample.StationaryTime == 0f && step.Actual > 0f)
                        ObstacleEscapeCalculator.ConfirmProgress(ref local, transform.ValueRO.Position.xz, obstacleProbe.Geometry);
                }
            }

            MoveFighters(ref state, grid, largest, walkingSettings, physicsWorld, hasPhysics, deltaTime);
        }

        // Combat does not require a WalkPoint. Keep all displacement in this system.
        private void MoveFighters(ref SystemState state, in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid, float largest,
            in LocalMovementSettings walkingSettings, in PhysicsWorldSingleton physics, bool hasPhysics, float deltaTime)
        {
            if (!SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var meleeConfig))
                return;
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            foreach (var (transform, movement, melee, status, obstacles, progress, dimensions, entity) in
                     SystemAPI.Query<RefRW<LocalTransform>, RefRO<CitizenMovement>, RefRW<CitizenMelee>,
                         RefRO<CitizenStateComponent>, RefRW<LocalObstacleAvoidance>, RefRW<MovementProgress>, RefRO<CharacterBody>>()
                         .WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (status.ValueRO.Value != CitizenState.Fighting || CharacterControl.Owned(controls, entity))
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
                float3 offset = destination.Position - start;
                float3 direction = new float3(offset.x, 0f, offset.z);
                if (MeleeGeometry.InGroundRange(offset, meleeConfig.Range, dimensions.ValueRO, transform.ValueRO.Scale))
                {
                    if (math.lengthsq(direction) > math.EPSILON)
                    {
                        float3 facing = MovementSteering.Steer(transform.ValueRO.Rotation, math.normalize(direction),
                            walkingSettings.TurnRate * deltaTime, (entity.Index & 1) == 0 ? 1f : -1f);
                        transform.ValueRW.Rotation = quaternion.LookRotationSafe(facing, math.up());
                    }
                    continue;
                }

                var obstacleProbe = MovementObstacleProbe.ForCharacter(physics, hasPhysics,
                    dimensions.ValueRO, transform.ValueRO.Scale);
                float3 crowd = NeighborAvoidanceCalculator.Calculate(start, direction, AvoidanceRadius,
                    grid, dimensions.ValueRO.WorldCollisionRadius(transform.ValueRO.Scale), largest, melee.ValueRO.Target);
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
