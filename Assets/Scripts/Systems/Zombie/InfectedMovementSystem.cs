using Components;
using Systems.Movement;
using Systems.Navigation;
using Unity.Collections;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackSystem))]
    public partial struct InfectedMovementSystem : ISystem
    {
        private EntityQuery _neighbors;
        private EntityQuery _nodes;

        public void OnCreate(ref SystemState state)
        {
            _nodes = state.GetEntityQuery(ComponentType.ReadOnly<PanicPoint>(),
                ComponentType.ReadOnly<PanicPointConnection>());
            _neighbors = SystemAPI.QueryBuilder().WithAll<LocalTransform, KnockdownTarget, CitizenStateComponent>()
                .WithAny<Citizen, ZombieTag>().WithNone<InsideBuilding>().Build();
        }

        private NativeParallelMultiHashMap<int2, NeighborGridEntry> BuildGrid(ref SystemState state, out float largest)
        {
            largest = 0f;
            var grid = new NativeParallelMultiHashMap<int2, NeighborGridEntry>(
                _neighbors.CalculateEntityCount(), state.WorldUpdateAllocator);

            // Revived zombies retain CitizenDeathProgress. Only the current state determines death.
            foreach (var (position, body, status, dimensions, entity) in SystemAPI.Query<RefRO<LocalTransform>,
                         RefRO<KnockdownTarget>, RefRO<CitizenStateComponent>, RefRO<CharacterBody>>().WithAny<Citizen, ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (status.ValueRO.Value == CitizenState.Dead)
                    continue;

                float radius = dimensions.ValueRO.WorldCollisionRadius(position.ValueRO.Scale);
                largest = math.max(largest, radius);
                NeighborSpatialGrid.Add(ref grid, entity, position.ValueRO.Position,
                    body.ValueRO.State != BodyState.Standing, radius);
            }
            return grid;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // Один раз за кадр получаем физический мир для проверки препятствий.
            bool hasWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld);
            var profiles = SystemAPI.GetComponentLookup<CharacterBody>(true);

            bool hasVirusConfig = SystemAPI.TryGetSingleton<ZombieVirusConfig>(
                out var virusConfig
            );

            var config = virusConfig.Movement.Local.TurnRate > 0f
                ? virusConfig.Movement : InfectedMovementConfig.Create();
            ref readonly var settings = ref config.Local;
            var planner = new ZombieWanderPlanner
            {
                Nodes = _nodes,
                Points = SystemAPI.GetComponentLookup<PanicPoint>(true),
                Links = SystemAPI.GetBufferLookup<PanicPointConnection>(true),
                Margin = settings.SafetyMargin,
                Ahead = settings.Obstacles.MinDistance,
                Settings = virusConfig.Wandering.Speed > 0f ? virusConfig.Wandering : ZombieWanderSettings.Create()
            };
            NativeParallelMultiHashMap<int2, NeighborGridEntry> grid = default;
            float largest = 0f;
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var inputs = SystemAPI.GetComponentLookup<CharacterInput>(true);
            var motions = SystemAPI.GetComponentLookup<CharacterMotion>();
            SystemAPI.TryGetSingleton<LocalPlayer>(out var player);
            foreach (var (transform, movement, target, attack, knockdown, obstacles, progress, entity)
                     in SystemAPI.Query<RefRW<LocalTransform>, RefRW<InfectedMovement>, RefRO<InfectedTarget>,
                             RefRO<ZombieAttack>, RefRO<KnockdownTarget>, RefRW<LocalObstacleAvoidance>,
                             RefRW<MovementProgress>>().WithAll<ZombieTag, CharacterBody>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                ref readonly var profile = ref profiles.GetRefRO(entity).ValueRO;
                float radius = profile.WorldCollisionRadius(transform.ValueRO.Scale);
                var obstacleProbe = MovementObstacleProbe.ForCharacter(physicsWorld, hasWorld,
                    profile, transform.ValueRO.Scale);
                planner.Capsule = obstacleProbe.Geometry;
                if (CharacterControl.Owned(controls, entity))
                {
                    if (!motions.HasComponent(entity)) continue;
                    motions[entity] = default;
                    // Only a manual swing permits direct movement during the attack.
                    if (controls[entity].PlayerId != player.PlayerId ||
                        knockdown.ValueRO.State != BodyState.Standing ||
                        (!attack.ValueRO.Manual && (attack.ValueRO.State != ZombieAttackState.None ||
                            attack.ValueRO.HitPending != 0)) ||
                        !inputs.TryGetComponent(entity, out var input))
                        continue;

                    if (!grid.IsCreated && math.lengthsq(input.Direction) > 0f)
                        grid = BuildGrid(ref state, out largest);
                    motions[entity] = InfectedMovementController.MoveDirect(ref transform.ValueRW,
                        movement.ValueRO.Speed, attack.ValueRO, input, deltaTime, config,
                        obstacleProbe, grid, radius, largest, entity);
                    continue;
                }
                // Release must not let pursuit or wandering rotate a committed manual swing.
                if (attack.ValueRO.Manual) continue;
                ref var local = ref obstacles.ValueRW;
                ref var sample = ref progress.ValueRW;
                ref var mover = ref movement.ValueRW;
                ref readonly var pursuit = ref target.ValueRO;
                Entity victim = pursuit.Target;
                bool atDoor = pursuit.KnownEntrance != Entity.Null;
                bool wander = !pursuit.HasMemory && victim == Entity.Null &&
                    attack.ValueRO.State == ZombieAttackState.None && attack.ValueRO.HitPending == 0;
                ref var route = ref mover.Wander;
                if (!wander && (route.To != Entity.Null || route.Paused))
                {
                    route.Interrupt();
                    Stop(ref local, ref sample);
                }

                if (knockdown.ValueRO.State != BodyState.Standing || pursuit.PursuitSuspended != 0 ||
                    (atDoor && (attack.ValueRO.State != ZombieAttackState.None || attack.ValueRO.HitPending != 0)) ||
                    attack.ValueRO.State == ZombieAttackState.Starting || pursuit.SearchRemaining > 0f ||
                    (!wander && !pursuit.HasMemory))
                {
                    Stop(ref local, ref sample);
                    continue;
                }

                bool investigating = victim == Entity.Null;
                float speed = mover.Speed;
                float3 goal = pursuit.LastKnownPosition;
                float stopDistance = investigating ? virusConfig.ArrivalDistance : attack.ValueRO.AttackRange;
                if (atDoor)
                {
                    victim = pursuit.KnownEntrance;
                    if (mover.LastTarget != victim)
                        ChangeTarget(ref local, ref sample);
                    var entrance = SystemAPI.GetComponent<BuildingEntrance>(victim);
                    var position = transform.ValueRO.Position;
                    bool closed = SystemAPI.GetComponent<Door>(victim).State == DoorState.Closed;
                    goal = entrance.ApproachPoint;
                    stopDistance = 0f;
                    if (hasWorld && entrance.Contains(position))
                    {
                        if ((!closed || EntranceAccess.InReach(entrance, position, attack.ValueRO.AttackRange)) &&
                            EntranceAccess.ClearApproach(physicsWorld.CollisionWorld, entrance, position, obstacleProbe.Geometry))
                        {
                            // Use the controller's facing-only path while waiting for a swing or admission.
                            goal = position + entrance.Inward;
                            stopDistance = math.distance(goal.xz, position.xz);
                        }
                        else if (closed && math.distance(goal.xz, entrance.Threshold.xz) > attack.ValueRO.AttackRange)
                        {
                            // Limit obstacle prediction to the exterior strike point, never to the facade.
                            goal = entrance.Threshold - entrance.Inward * attack.ValueRO.AttackRange;
                        }
                    }
                }
                else if (wander)
                {
                    if (route.To == Entity.Null && !route.Paused)
                        Stop(ref local, ref sample);

                    bool blocked = sample.Blocked != 0 && local.Phase != ObstacleAvoidancePhase.Escaping;
                    Entity previous = route.To;
                    if (!planner.TryGuide(ref route, entity, transform.ValueRO.Position, deltaTime, blocked, out goal))
                    {
                        mover.LastTarget = Entity.Null;
                        Stop(ref local, ref sample);
                        continue;
                    }
                    if (previous != route.To)
                        ChangeTarget(ref local, ref sample);
                    speed = planner.Settings.Speed;
                    stopDistance = 0f;
                }
                else
                {
                    if (mover.LastTarget != victim)
                        ChangeTarget(ref local, ref sample);
                    if (!investigating && attack.ValueRO.CooldownRemaining <= 0f && hasVirusConfig)
                        stopDistance *= virusConfig.AttackStopDistanceMultiplier;
                }
                mover.LastTarget = victim;

                // No positions have changed before the first eligible pursuer.
                if (!grid.IsCreated)
                    grid = BuildGrid(ref state, out largest);

                uint id = (uint)entity.Index;
                float2 start = transform.ValueRO.Position.xz;
                if (!InfectedMovementController.Move(ref transform.ValueRW, speed, goal,
                        stopDistance, investigating ? stopDistance : attack.ValueRO.AttackRange, deltaTime, id, config, obstacleProbe, ref local,
                        sample.StationaryTime, grid, radius, largest, victim, out var step))
                {
                    Stop(ref local, ref sample);
                    continue;
                }

                local.MovementContext = (byte)MovementContext.Zombie;
                float2 end = transform.ValueRO.Position.xz;
                bool due = MovementProgressEvaluator.Accumulate(ref sample, step, start, end, deltaTime,
                    speed, id, local.Phase, settings.Progress, settings.ResumeDelay, out var motion);
                if (motion == MotionObservation.Resumed && sample.Blocked != 0 && sample.LoopSuspicion == 0)
                    sample.ResetWindows();
                else if (due)
                    MovementProgressEvaluator.EvaluateWindow(ref sample, end, default, mover.Speed,
                        local.Phase, settings.Progress);
                if (sample.StationaryTime == 0f && step.Actual > 0f)
                    ObstacleEscapeCalculator.ConfirmProgress(ref local, end, obstacleProbe.Geometry);
            }
        }

        private static void Stop(ref LocalObstacleAvoidance local, ref MovementProgress sample)
        {
            if (local.MovementContext == (byte)MovementContext.None && sample.Blocked == 0)
                return;
            local = default;
            sample = default;
        }

        private static void ChangeTarget(ref LocalObstacleAvoidance local, ref MovementProgress sample)
        {
            // A blocked probe has no committed ray to discard. Keep its scheduled retry.
            if (local.Phase == ObstacleAvoidancePhase.Avoiding ||
                local.Phase == ObstacleAvoidancePhase.Returning)
                local.ResetDirection();

            // A confirmed failure belongs to the previous pursuit, not its replacement.
            if (sample.Blocked != 0)
            {
                sample.ResetWindows();
                return;
            }

            // The short window measures our own displacement, independent of the victim.
            // Discard only the old pursuit's loop evidence, even on rapid target swaps.
            sample.AnchorTime = sample.AnchorTravelDistance = 0f;
            sample.LoopSuspicion = 0;
        }
    }
}
