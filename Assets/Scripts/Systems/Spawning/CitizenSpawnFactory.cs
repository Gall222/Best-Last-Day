using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Spawning
{
    public static class CitizenSpawnFactory
    {
        public static Entity Create(
            EntityManager entityManager,
            EntityArchetype archetype,
            float3 spawnPosition,
            Entity startPoint,
            CitizenSpawnConfig config,
            KnockdownConfig knockdownConfig,
            NativeArray<ItemDefinition> definitions,
            int selectedVariantId,
            int index,
            ref Random random)
        {
            Entity citizen = entityManager.CreateEntity(archetype);
            var stocks = entityManager.GetBuffer<ResourceStack>(citizen);
            foreach (var type in definitions)
                ResourceStack.InitializeType(stocks, type);

            entityManager.SetComponentData(citizen, config.Body);
            entityManager.SetComponentData(citizen, new CharacterTeam { Value = Team.Survivors });
            // The archetype initializes CharacterControl.PlayerId to zero (AI).

            entityManager.SetComponentData(
                citizen,
                LocalTransform.FromPositionRotationScale(
                    spawnPosition,
                    quaternion.identity,
                    1f
                )
            );

            entityManager.SetComponentData(
                citizen,
                CitizenSpawnComponentsFactory.CreateState()
            );

            entityManager.SetComponentData(
                citizen,
                CitizenSpawnComponentsFactory.CreateMovement(config)
            );

            // Генерируем личность жителя.
            var personality = CitizenPersonalityFactory.Create(
                config,
                ref random
            );

            entityManager.SetComponentData(citizen, personality);

            entityManager.SetComponentData(
                citizen,
                CitizenSpawnComponentsFactory.CreateKnockdownSource()
            );

            entityManager.SetComponentData(
                citizen,
                CitizenSpawnComponentsFactory.CreateKnockdownTarget(
                    knockdownConfig,
                    personality
                )
            );

            entityManager.SetComponentData(
                citizen,
                CitizenSpawnComponentsFactory.CreatePerception()
            );

            entityManager.SetComponentData(
                citizen,
                new CitizenHealth
                {
                    Current = config.MaxHealth,
                    Max = config.MaxHealth
                }
            );

            entityManager.SetComponentData(
                citizen,
                new CitizenAppearance
                {
                    VariantId = selectedVariantId
                }
            );

            // Настраиваем навигацию жителя.
            CitizenNavigation navigation = CitizenNavigationFactory.Create(
                startPoint,
                spawnPosition,
                index,
                ref random
            );

            entityManager.SetComponentData(citizen, CitizenPanicNavigation.Create(ref navigation.Random));
            entityManager.SetComponentData(citizen, navigation);

            entityManager.SetComponentData(
                citizen,
                new CitizenEmotionTimer
                {
                    RemainingTime = 0f
                }
            );

            return citizen;
        }
    }
}
