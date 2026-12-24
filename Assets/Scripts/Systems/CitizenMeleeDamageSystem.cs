using Components;
using Systems.Knockdown;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
    // Consume the visual signal before either side moves again.
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenDeathStartSystem))]
    [UpdateBefore(typeof(KnockdownDetectionSystem))]
    public partial struct CitizenMeleeDamageSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => CombatIncidentStream.Ensure(state.EntityManager);

        public void OnUpdate(ref SystemState state)
        {
            bool configured = SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var config);
            var stream = SystemAPI.GetSingletonRW<CombatIncidentStream>();
            var incidents = SystemAPI.GetSingletonBuffer<CombatIncident>();
            var zombies = SystemAPI.GetComponentLookup<ZombieTag>(true);
            var health = SystemAPI.GetComponentLookup<InfectedHealth>();
            var teams = SystemAPI.GetComponentLookup<CharacterTeam>(true);
            var states = SystemAPI.GetComponentLookup<CitizenStateComponent>(true);
            foreach (var (melee, status, body, life, entity) in
                     SystemAPI.Query<RefRW<CitizenMelee>, RefRO<CitizenStateComponent>, RefRO<KnockdownTarget>,
                         RefRO<CitizenHealth>>().WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                ref var swing = ref melee.ValueRW;
                swing.KnockdownVictim = Entity.Null;
                if (swing.HitPending == 0)
                    continue;

                Entity victim = swing.HitTarget;
                swing.HitTarget = Entity.Null;
                swing.HitPending = 0;
                // A short window can fire during the blend before the next Animator acknowledgement.
                if (swing.HitConsumed != 0 || swing.WindowSequence == 0 ||
                    (swing.Phase != MeleePhase.Starting && swing.Phase != MeleePhase.Playing &&
                     swing.Phase != MeleePhase.Finished))
                    continue;
                swing.HitConsumed = 1;
                if (!configured || status.ValueRO.Value != CitizenState.Fighting || life.ValueRO.Current <= 0f ||
                    body.ValueRO.State != BodyState.Standing)
                    continue;

                if (!teams.TryGetComponent(entity, out var team) || team.Value != Team.Survivors ||
                    victim == entity || !zombies.HasComponent(victim) || SystemAPI.HasComponent<InsideBuilding>(victim) ||
                    !teams.TryGetComponent(victim, out var opponent) || opponent.Value != Team.Infection ||
                    !states.TryGetComponent(victim, out var stateData) || stateData.Value == CitizenState.Dead ||
                    !health.TryGetComponent(victim, out var hp) || hp.Current <= 0f)
                    continue;

                float before = hp.Current;
                hp.Current = math.max(0f, hp.Current - config.Damage);
                health[victim] = hp;
                stream.ValueRW.Publish(incidents, entity, victim, Team.Survivors, swing.HitContact,
                    swing.WindowSequence, swing.HitGroup, before, hp.Current, swing.AttackId);
                if (hp.Current > 0f && config.Damage > 0f && config.KnockdownChance > 0f)
                    swing.KnockdownVictim = victim;
            }
        }
    }
}
