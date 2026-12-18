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
    public partial struct ZombieMovementSystem : ISystem
    {
        private EntityQuery _neighbors;

        public void OnCreate(ref SystemState state)
        {
            _neighbors = SystemAPI.QueryBuilder().WithAll<LocalTransform, KnockdownTarget, CitizenStateComponent>()
                .WithAny<Citizen, ZombieTag>().Build();
        }

        private NativeParallelMultiHashMap<int2, NeighborGridEntry> BuildGrid(ref SystemState state)
        {
            var grid = new NativeParallelMultiHashMap<int2, NeighborGridEntry>(
                _neighbors.CalculateEntityCount(), state.WorldUpdateAllocator);

            // Revived zombies retain CitizenDeathProgress. Only the current state determines death.
            foreach (var (position, body, status, entity) in SystemAPI.Query<RefRO<LocalTransform>,
                         RefRO<KnockdownTarget>, RefRO<CitizenStateComponent>>().WithAny<Citizen, ZombieTag>().WithEntityAccess())
            {
                if (status.ValueRO.Value == CitizenState.Dead)
                    continue;

                NeighborSpatialGrid.Add(ref grid, entity, position.ValueRO.Position,
                    body.ValueRO.State != BodyState.Standing);
            }
            return grid;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;

            // Один раз за кадр получаем физический мир для проверки препятствий.
            var obstacleProbe = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(
                out var physicsWorld)
                ? new MovementObstacleProbe(physicsWorld.CollisionWorld)
                : MovementObstacleProbe.Disabled;

            bool hasVirusConfig = SystemAPI.TryGetSingleton<ZombieVirusConfig>(
                out var virusConfig
            );

            var config = virusConfig.Movement.Local.TurnRate > 0f
                ? virusConfig.Movement : ZombieMovementConfig.Create();
            ref readonly var settings = ref config.Local;
            NativeParallelMultiHashMap<int2, NeighborGridEntry> grid = default;
            foreach (var (transform, movement, target, attack, knockdown, obstacles, progress, entity)
                     in SystemAPI.Query<RefRW<LocalTransform>, RefRW<ZombieMovement>, RefRO<ZombieTarget>,
                             RefRO<ZombieAttack>, RefRO<KnockdownTarget>, RefRW<LocalObstacleAvoidance>,
                             RefRW<MovementProgress>>().WithAll<ZombieTag>().WithEntityAccess())
            {
                ref var local = ref obstacles.ValueRW;
                ref var sample = ref progress.ValueRW;
                ref var mover = ref movement.ValueRW;
                ref readonly var pursuit = ref target.ValueRO;
                Entity victim = pursuit.Target;
                bool investigating = victim == Entity.Null;
                if (!pursuit.HasMemory || pursuit.SearchRemaining > 0f)
                {
                    mover.LastTarget = Entity.Null;
                    Stop(ref local, ref sample);
                    continue;
                }

                // Attacking and cooldown still allow pursuit.
                if (pursuit.PursuitSuspended != 0 ||
                    knockdown.ValueRO.State != BodyState.Standing ||
                    attack.ValueRO.State == ZombieAttackState.Starting)
                {
                    Stop(ref local, ref sample);
                    continue;
                }

                if (mover.LastTarget != victim)
                    ChangeTarget(ref local, ref sample);
                mover.LastTarget = victim;

                float stopDistance = investigating ? virusConfig.ArrivalDistance : attack.ValueRO.AttackRange;
                if (!investigating && attack.ValueRO.CooldownRemaining <= 0f && hasVirusConfig)
                    stopDistance *= virusConfig.AttackStopDistanceMultiplier;

                // No positions have changed before the first eligible pursuer.
                if (!grid.IsCreated)
                    grid = BuildGrid(ref state);

                uint id = (uint)entity.Index;
                float2 start = transform.ValueRO.Position.xz;
                if (!ZombieMovementController.Move(ref transform.ValueRW, mover.Speed, pursuit.LastKnownPosition,
                        stopDistance, investigating ? stopDistance : attack.ValueRO.AttackRange, deltaTime, id, config, obstacleProbe, ref local,
                        sample.StationaryTime, grid, victim, out var step))
                {
                    Stop(ref local, ref sample);
                    continue;
                }

                local.MovementContext = (byte)MovementContext.Zombie;
                float2 end = transform.ValueRO.Position.xz;
                bool due = MovementProgressEvaluator.Accumulate(ref sample, step, start, end, deltaTime,
                    mover.Speed, id, local.Phase, settings.Progress, settings.ResumeDelay, out var motion);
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