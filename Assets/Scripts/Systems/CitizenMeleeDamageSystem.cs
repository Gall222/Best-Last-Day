using Components;
using Systems.Knockdown;
using Systems.Movement;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    // Consume the visual signal before either side moves again.
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenDeathStartSystem))]
    [UpdateBefore(typeof(KnockdownDetectionSystem))]
    public partial struct CitizenMeleeDamageSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            bool configured = SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var config);
            var zombies = SystemAPI.GetComponentLookup<ZombieTag>(true);
            var health = SystemAPI.GetComponentLookup<InfectedHealth>();
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var probe = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics)
                ? new MovementObstacleProbe(physics.CollisionWorld) : MovementObstacleProbe.Disabled;

            foreach (var (melee, status, body, transform, life) in
                     SystemAPI.Query<RefRW<CitizenMelee>, RefRO<CitizenStateComponent>, RefRO<KnockdownTarget>,
                         RefRO<LocalTransform>, RefRO<CitizenHealth>>().WithAll<Citizen>().WithNone<InsideBuilding>())
            {
                ref var swing = ref melee.ValueRW;
                swing.KnockdownVictim = Entity.Null;
                if (swing.HitPending == 0)
                    continue;

                swing.HitPending = 0;
                if (swing.HitConsumed != 0 ||
                    (swing.Phase != MeleePhase.Playing && swing.Phase != MeleePhase.Finished))
                    continue;
                swing.HitConsumed = 1;
                Entity victim = swing.Target;
                if (!configured || status.ValueRO.Value != CitizenState.Fighting || life.ValueRO.Current <= 0f ||
                    body.ValueRO.State != BodyState.Standing || !zombies.HasComponent(victim) ||
                    SystemAPI.HasComponent<InsideBuilding>(victim) ||
                    !health.TryGetComponent(victim, out var hp) || hp.Current <= 0f ||
                    !positions.TryGetComponent(victim, out var target) ||
                    !CitizenMeleeSystem.CanStrike(transform.ValueRO, target.Position, config.Range, probe))
                    continue;

                hp.Current = math.max(0f, hp.Current - config.Damage);
                health[victim] = hp;
                if (hp.Current > 0f && config.Damage > 0f && config.KnockdownChance > 0f)
                    swing.KnockdownVictim = victim;
            }
        }
    }
}
