
using Components;
using Systems.Zombie;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenDeathProgressSystem))]
    public partial struct CitizenReviveSystem : ISystem
    {
        private EntityQuery _configQuery;

        public void OnCreate(ref SystemState state)
        {
            _configQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<ZombieVirusConfig>()
            );
        }

        public void OnUpdate(ref SystemState state)
        {
            // Конфигурация должна существовать в единственном экземпляре.
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            var navigationLookup =
                SystemAPI.GetComponentLookup<CitizenNavigation>(true);
            var panicRoutes = SystemAPI.GetComponentLookup<CitizenPanicNavigation>(true);

            ZombieVirusConfig config =
                _configQuery.GetSingleton<ZombieVirusConfig>();

            float deltaTime = SystemAPI.Time.DeltaTime;

            EntityCommandBuffer ecb =
                new EntityCommandBuffer(Allocator.Temp);

            foreach (var (deathProgress, movement, entity) in
                SystemAPI.Query<
                    RefRW<CitizenDeathProgress>,
                    RefRO<CitizenMovement>>()
                    .WithAll<Citizen>()
                    .WithNone<ZombieTag>()
                    .WithEntityAccess())
            {
                // Сначала персонаж должен полностью изменить цвет кожи.
                if (deathProgress.ValueRO.Amount < 1f)
                    continue;

                // После этого начинается отсчёт времени до превращения.
                deathProgress.ValueRW.ReviveElapsedTime += deltaTime;

                if (deathProgress.ValueRO.ReviveElapsedTime <
                    math.max(0f, config.ReviveDelay))
                {
                    continue;
                }

                if (SystemAPI.HasComponent<InsideBuilding>(entity))
                {
                    var inside = SystemAPI.GetComponent<InsideBuilding>(entity);
                    inside.ClearTarget();
                    ecb.SetComponent(entity, inside);
                }

                InfectedComponentFactory.AddComponents(
                    ecb,
                    entity,
                    config);

                // Меняем состояние, не создавая новую сущность.
                ecb.SetComponent(entity, new CitizenStateComponent
                {
                    Value = CitizenState.Zombie
                });
                
                ecb.RemoveComponent<Citizen>(entity);
                ecb.RemoveComponent<CitizenLifeMode>(entity);
                ecb.RemoveComponent<CitizenIntent>(entity);
                ecb.RemoveComponent<CitizenHealth>(entity);
                ecb.RemoveComponent<CitizenMelee>(entity);
                ecb.RemoveComponent<CitizenMovement>(entity);
                if (navigationLookup.HasComponent(entity))
                    ecb.RemoveComponent<CitizenNavigation>(entity);
                if (panicRoutes.HasComponent(entity))
                    ecb.RemoveComponent<CitizenPanicNavigation>(entity);
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
    }
}
