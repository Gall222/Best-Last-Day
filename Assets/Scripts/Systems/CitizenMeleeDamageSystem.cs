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
        private EntityQuery _opponents;

        public void OnCreate(ref SystemState state)
        {
            _opponents = SystemAPI.QueryBuilder().WithAll<ZombieTag, CharacterTeam, InfectedHealth,
                CitizenStateComponent, LocalTransform>().WithNone<InsideBuilding>().Build();
        }

        public void OnUpdate(ref SystemState state)
        {
            bool configured = SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var config);
            var zombies = SystemAPI.GetComponentLookup<ZombieTag>(true);
            var health = SystemAPI.GetComponentLookup<InfectedHealth>();
            var teams = SystemAPI.GetComponentLookup<CharacterTeam>(true);
            var states = SystemAPI.GetComponentLookup<CitizenStateComponent>(true);
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var probe = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics)
                ? new MovementObstacleProbe(physics.CollisionWorld) : MovementObstacleProbe.Disabled;

            foreach (var (melee, status, body, transform, life, entity) in
                     SystemAPI.Query<RefRW<CitizenMelee>, RefRO<CitizenStateComponent>, RefRO<KnockdownTarget>,
                         RefRO<LocalTransform>, RefRO<CitizenHealth>>().WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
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
                if (!configured || status.ValueRO.Value != CitizenState.Fighting || life.ValueRO.Current <= 0f ||
                    body.ValueRO.State != BodyState.Standing)
                    continue;

                Entity victim = swing.Target;
                if (swing.Manual)
                {
                    if (!teams.TryGetComponent(entity, out var team) || team.Value != Team.Survivors)
                        continue;
                    // Only on the hit signal. No target is acquired or tracked during the wind-up.
                    float3 origin = transform.ValueRO.Position;
                    float closest = float.PositiveInfinity;
                    victim = Entity.Null;
                    using var candidates = _opponents.ToEntityArray(Unity.Collections.Allocator.Temp);
                    foreach (var candidate in candidates)
                    {
                        float3 point = positions[candidate].Position;
                        float distanceSq = math.distancesq(point, origin);
                        if (distanceSq >= closest || teams[candidate].Value != Team.Infection ||
                            states[candidate].Value == CitizenState.Dead || health[candidate].Current <= 0f ||
                            !CitizenMeleeSystem.CanStrike(origin, swing.ManualDirection, point, config.Range, probe))
                            continue;
                        closest = distanceSq;
                        victim = candidate;
                    }
                    swing.Target = victim;
                }
                else if (!zombies.HasComponent(victim) || SystemAPI.HasComponent<InsideBuilding>(victim) ||
                         !positions.TryGetComponent(victim, out var target) ||
                         !CitizenMeleeSystem.CanStrike(transform.ValueRO, target.Position, config.Range, probe))
                    continue;
                if (!health.TryGetComponent(victim, out var hp) || hp.Current <= 0f)
                    continue;

                hp.Current = math.max(0f, hp.Current - config.Damage);
                health[victim] = hp;
                if (hp.Current > 0f && config.Damage > 0f && config.KnockdownChance > 0f)
                    swing.KnockdownVictim = victim;
            }
        }
    }
}
