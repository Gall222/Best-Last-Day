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
        private const float ArrivalDistance = 0.15f;

        // Радиус обнаружения соседних жителей.
        private const float AvoidanceRadius = 1.2f;

        // Сила отклонения от соседних жителей.
        private const float AvoidanceStrength = 1.5f;

        private EntityQuery _citizenQuery;
        
        public void OnCreate(ref SystemState state)
        {
            _citizenQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<KnockdownTarget>()
            );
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

            var entities = _citizenQuery.ToEntityArray(
                state.WorldUpdateAllocator
            );
            
            var pointLookup =
                SystemAPI.GetComponentLookup<WalkPoint>(true);

            var neighbourLookup =
                SystemAPI.GetBufferLookup<WalkPointNeighbour>(true);

            // Получаем позиции всех жителей.
            var transforms = _citizenQuery.ToComponentDataArray<LocalTransform>(
                state.WorldUpdateAllocator
            );

            var knockdownTargets = _citizenQuery.ToComponentDataArray<KnockdownTarget>(
                state.WorldUpdateAllocator
            );

            // Создаём пространственную сетку.
            var grid = new NativeParallelMultiHashMap<int2, CitizenGridEntry>(
                math.max(1, transforms.Length),
                state.WorldUpdateAllocator
            );

            CitizenSpatialGrid.Build(
                entities,
                transforms,
                knockdownTargets,
                ref grid
            );

            foreach (var (
                         transform,
                         movement,
                         navigation,
                         citizenState,
                         knockdownTarget
                         ) in SystemAPI.Query<
                         RefRW<LocalTransform>,
                         RefRO<CitizenMovement>,
                         RefRW<CitizenNavigation>,
                         RefRO<CitizenStateComponent>,
                         RefRO<KnockdownTarget>>())
            {
                CitizenState currentState = citizenState.ValueRO.Value;
                
                if (knockdownTarget.ValueRO.State != BodyState.Standing)
                    continue;
                
                if (currentState != CitizenState.Walking &&
                    currentState != CitizenState.Panic)
                    continue;

                float3 currentPosition = transform.ValueRO.Position;
                float3 targetPosition = navigation.ValueRO.TargetPosition;

                float3 direction = targetPosition - currentPosition;
                float distance = math.length(direction);

                // Достигли текущей точки.
                if (distance < ArrivalDistance)
                {
                    if (currentState != CitizenState.Walking)
                        continue;

                    Entity currentPoint = navigation.ValueRO.CurrentPoint;

                    if (!CitizenRoutePlanner.TryGetNextTarget(
                            currentPoint,
                            ref navigation.ValueRW.Random,
                            navigation.ValueRO.LateralOffset,
                            ref pointLookup,
                            ref neighbourLookup,
                            out Entity nextPoint,
                            out float3 nextTargetPosition))
                    {
                        navigation.ValueRW.RouteEnded = 1;
                        continue;
                    }

                    navigation.ValueRW.TargetPosition = nextTargetPosition;
                    navigation.ValueRW.CurrentPoint = nextPoint;
                    navigation.ValueRW.RouteEnded = 0;
                    navigation.ValueRW.PanicTargetSet = 0;

                    continue;
                }
                float3 avoidance = CitizenAvoidanceCalculator.Calculate(
                    currentPosition,
                    targetPosition,
                    grid
                );

                CitizenMovementController.Move(
                    ref transform.ValueRW,
                    movement.ValueRO,
                    currentState,
                    targetPosition,
                    avoidance,
                    deltaTime,
                    obstacleProbe
                );
            }
        }
    }
}
