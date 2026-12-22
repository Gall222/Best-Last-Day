using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(InfectedTargetSystem))]
    [UpdateBefore(typeof(InfectedMovementSystem))]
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
            var panicRoutes = SystemAPI.GetComponentLookup<CitizenPanicNavigation>(true);
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);

            EntityCommandBuffer ecb =
                new EntityCommandBuffer(Allocator.Temp);

            foreach (var (movement, entity) in
                     SystemAPI.Query<RefRO<CitizenMovement>>()
                         .WithAll<InitialZombieTag, Citizen>()
                         .WithEntityAccess())
            {
                // A pending initial conversion cannot be claimed. Wait for release if already owned.
                if (CharacterControl.Owned(controls, entity)) continue;
                InfectedComponentFactory.AddComponents(
                    ecb,
                    entity,
                    config);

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
                ecb.RemoveComponent<InitialZombieTag>(entity);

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
