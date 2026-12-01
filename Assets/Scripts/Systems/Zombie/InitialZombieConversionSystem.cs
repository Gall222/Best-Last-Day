using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(ZombieTargetSystem))]
    [UpdateBefore(typeof(ZombieMovementSystem))]
    [UpdateBefore(typeof(ZombieAttackSystem))]
    public partial struct InitialZombieConversionSystem : ISystem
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
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            ZombieVirusConfig config =
                _configQuery.GetSingleton<ZombieVirusConfig>();

            var navigationLookup =
                SystemAPI.GetComponentLookup<CitizenNavigation>(true);

            EntityCommandBuffer ecb =
                new EntityCommandBuffer(Allocator.Temp);

            foreach (var (movement, entity) in
                     SystemAPI.Query<RefRO<CitizenMovement>>()
                         .WithAll<InitialZombieTag, Citizen>()
                         .WithEntityAccess())
            {
                ZombieComponentFactory.AddComponents(
                    ecb,
                    entity,
                    config);

                ecb.SetComponent(entity, new CitizenStateComponent
                {
                    Value = CitizenState.Zombie
                });

                ecb.SetComponent(entity, new AgentDecision
                {
                    Action = AgentAction.None,
                    Target = Entity.Null,
                    Cooldown = 0f,
                    PanicScore = 0f,
                    AttackScore = 0f,
                    ObserveScore = 0f
                });

                ecb.RemoveComponent<Citizen>(entity);
                ecb.RemoveComponent<CitizenHealth>(entity);
                ecb.RemoveComponent<CitizenMovement>(entity);
                ecb.RemoveComponent<InitialZombieTag>(entity);

                if (navigationLookup.HasComponent(entity))
                    ecb.RemoveComponent<CitizenNavigation>(entity);
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
    }
}