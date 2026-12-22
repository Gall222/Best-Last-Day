using Components;
using Systems.Knockdown;
using Unity.Collections;
using Unity.Entities;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenMeleeDamageSystem))]
    [UpdateAfter(typeof(InitialZombieConversionSystem))]
    [UpdateBefore(typeof(KnockdownDetectionSystem))]
    public partial struct InfectedDeathSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (health, status, entity) in
                     SystemAPI.Query<RefRO<InfectedHealth>, RefRW<CitizenStateComponent>>()
                         .WithAll<ZombieTag>().WithEntityAccess())
            {
                if (health.ValueRO.Current > 0f)
                    continue;

                status.ValueRW.Value = CitizenState.Dead;
                if (SystemAPI.HasComponent<CharacterControl>(entity))
                    commands.SetComponent(entity, default(CharacterControl));
                // ZombieTag denotes an active threat. Keep appearance, skin and physical state.
                commands.RemoveComponent<ZombieTag>(entity);
                commands.RemoveComponent<InfectedTarget>(entity);
                commands.RemoveComponent<InfectedTargetExclusion>(entity);
                commands.RemoveComponent<ZombieAttack>(entity);
            }
            if (!commands.IsEmpty)
                commands.Playback(state.EntityManager);
        }
    }
}
