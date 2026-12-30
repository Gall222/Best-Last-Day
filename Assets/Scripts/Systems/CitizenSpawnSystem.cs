using Components;
using Systems.Spawning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial struct CitizenSpawnSystem : ISystem
    {
        private EntityQuery _configQuery;
        private EntityQuery _walkPointsQuery;
        private EntityQuery _citizensQuery;
        private EntityQuery _knockdownConfigQuery;

        private EntityArchetype _citizenArchetype;

        private Random _random;
        
        public void OnCreate(ref SystemState state)
        {
            _configQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<CitizenSpawnConfig>(),
                ComponentType.ReadOnly<ItemDefinition>(),
                ComponentType.ReadOnly<CitizenVisualVariantElement>()
            );
            
            _knockdownConfigQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<KnockdownConfig>()
            );

            _walkPointsQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<WalkPoint>()
            );

            // Все существующие жители, в том числе ручные.
            _citizensQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.ReadOnly<LocalTransform>()
            );

            // Описание структуры новой ECS-сущности.
            _citizenArchetype = state.EntityManager.CreateArchetype(
                ComponentType.ReadWrite<Citizen>(),
                ComponentType.ReadWrite<CharacterBody>(),
                ComponentType.ReadWrite<CharacterTeam>(),
                ComponentType.ReadWrite<CharacterControl>(),
                ComponentType.ReadWrite<CharacterEquipment>(),
                ComponentType.ReadWrite<ResourceStack>(),
                ComponentType.ReadWrite<CitizenLifeMode>(),
                ComponentType.ReadWrite<CitizenIntent>(),
                ComponentType.ReadWrite<CitizenStateComponent>(),
                ComponentType.ReadWrite<CitizenMovement>(),
                ComponentType.ReadWrite<CitizenHealth>(),
                ComponentType.ReadWrite<CitizenMelee>(),
                ComponentType.ReadWrite<CitizenNavigation>(),
                ComponentType.ReadWrite<CitizenPanicNavigation>(),
                ComponentType.ReadWrite<LocalObstacleAvoidance>(),
                ComponentType.ReadWrite<MovementProgress>(),
                ComponentType.ReadWrite<CitizenAppearance>(),
                ComponentType.ReadWrite<LocalTransform>(),
                ComponentType.ReadWrite<AgentPersonality>(),
                ComponentType.ReadWrite<AgentPerception>(),
                ComponentType.ReadWrite<AgentDecision>(),
                ComponentType.ReadWrite<KnockdownSource>(),
                ComponentType.ReadWrite<KnockdownTarget>(),
                ComponentType.ReadWrite<CitizenEmotionTimer>()
            );

            _random = Random.CreateFromIndex(12345);
        }

        public void OnUpdate(ref SystemState state)
        {
            if (_configQuery.CalculateEntityCount() != 1)
                return;
            
            if (_knockdownConfigQuery.CalculateEntityCount() != 1)
            {
                UnityEngine.Debug.LogError(
                    "CitizenSpawnSystem: KnockdownConfig не найден или их несколько!"
                );
                return;
            }

            var knockdownConfig = _knockdownConfigQuery.GetSingleton<KnockdownConfig>();

            EntityManager entityManager = state.EntityManager;

            Entity configEntity = _configQuery.GetSingletonEntity();

            var config = entityManager
                .GetComponentData<CitizenSpawnConfig>(configEntity);

            if (config.HasSpawned)
                return;

            if (config.Count <= 0)
            {
                config.HasSpawned = true;
                entityManager.SetComponentData(configEntity, config);
                return;
            }

            // Получаем точки маршрутов.
            using var walkPointEntities =
                _walkPointsQuery.ToEntityArray(Allocator.Temp);

            using var walkPoints =
                _walkPointsQuery.ToComponentDataArray<WalkPoint>(
                    Allocator.Temp
                );

            if (walkPointEntities.Length == 0)
            {
                UnityEngine.Debug.LogError(
                    "CitizenSpawnSystem: WalkPoint не найдены!"
                );
                return;
            }

            // Получаем визуальные варианты.
            var variantBuffer = entityManager
                .GetBuffer<CitizenVisualVariantElement>(
                    configEntity,
                    true
                );

            using var variants =
                variantBuffer.ToNativeArray(Allocator.Temp);

            if (variants.Length == 0)
            {
                UnityEngine.Debug.LogError(
                    "CitizenSpawnSystem: список визуальных вариантов пуст!"
                );
                return;
            }

            // Запоминаем позиции уже существующих жителей.
            using var existingTransforms =
                _citizensQuery.ToComponentDataArray<LocalTransform>(
                    Allocator.Temp
                );

            using var occupiedPositions =
                new NativeList<float3>(Allocator.Temp);

            foreach (var transform in existingTransforms)
            {
                occupiedPositions.Add(transform.Position);
            }

            // CreateEntity invalidates buffer handles. Snapshot the catalog once per batch.
            using var definitions = entityManager.GetBuffer<ItemDefinition>(configEntity, true)
                .ToNativeArray(Allocator.Temp);
            int createdCount = 0;

            for (int i = 0; i < config.Count; i++)
            {
                // Ищем свободную позицию для жителя.
                if (!CitizenSpawnPlacement.TryFindPosition(
                        walkPointEntities,
                        walkPoints,
                        occupiedPositions,
                        ref _random,
                        out float3 spawnPosition,
                        out Entity startPoint))
                {
                    UnityEngine.Debug.LogWarning(
                        "CitizenSpawnSystem: не удалось найти " +
                        $"свободное место для жителя {i + 1}."
                    );

                    continue;
                }

                // Выбираем визуальный вариант с учётом веса.
                int selectedVariantId = CitizenSpawnVariantSelector.Select(
                    variants,
                    ref _random
                );

                if (selectedVariantId < 0)
                    continue;
                
                // Создаём жителя и заполняем его компоненты.
                CitizenSpawnFactory.Create(
                    entityManager,
                    _citizenArchetype,
                    spawnPosition,
                    startPoint,
                    config,
                    knockdownConfig,
                    definitions,
                    selectedVariantId,
                    i,
                    ref _random
                );

                // Занимаем найденное место.
                occupiedPositions.Add(spawnPosition);

                createdCount++;
            }

            config.HasSpawned = true;

            entityManager.SetComponentData(
                configEntity,
                config
            );

            UnityEngine.Debug.Log(
                $"CitizenSpawnSystem: создано {createdCount} " +
                $"из {config.Count} жителей."
            );
        }
    }
}
