using System.Collections.Generic;
using Components;
using Systems.Knockdown;
using Systems.Zombie;
using Unity.Entities;

namespace Systems
{
    // Requests and Entity handles belong to this World only. A future authority can
    // resolve the authenticated player here instead of the local singleton.
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(InfectedDeathSystem))]
    [UpdateBefore(typeof(KnockdownDetectionSystem))]
    [UpdateBefore(typeof(CitizenReviveSystem))]
    public partial class CharacterControlSystem : SystemBase
    {
        public enum Action { Unavailable, Take, Release }

        private readonly Queue<(int player, Entity character, Action action)> requests = new();
        public Entity LocalCharacter { get; private set; }
        private EntityQuery players;
        private EntityQuery characters;

        protected override void OnCreate()
        {
            players = GetEntityQuery(ComponentType.ReadOnly<LocalPlayer>());
            characters = GetEntityQuery(ComponentType.ReadOnly<CharacterControl>());
        }

        public void Request(int playerId, Entity character, Action action)
        {
            if (playerId > 0 && character != Entity.Null && action != Action.Unavailable)
                requests.Enqueue((playerId, character, action));
        }

        public Action Available(Entity character, out LocalPlayer player)
        {
            if (!players.TryGetSingleton(out player) || player.PlayerId <= 0 ||
                !EntityManager.HasComponent<CharacterControl>(character)) return Action.Unavailable;
            int owner = EntityManager.GetComponentData<CharacterControl>(character).PlayerId;
            if (owner == player.PlayerId) return Action.Release;
            if (owner != 0 || !StreetCharacter(character) ||
                EntityManager.GetComponentData<CharacterTeam>(character).Value != player.Team)
                return Action.Unavailable;

            using var controls = characters.ToComponentDataArray<CharacterControl>(Unity.Collections.Allocator.Temp);
            foreach (var control in controls)
                if (control.PlayerId == player.PlayerId) return Action.Unavailable;
            return Action.Take;
        }

        private bool StreetCharacter(Entity e)
        {
            var em = EntityManager;
            if (!em.HasComponent<CharacterTeam>(e) || !em.HasComponent<CitizenStateComponent>(e) ||
                em.GetComponentData<CitizenStateComponent>(e).Value == CitizenState.Dead ||
                em.HasComponent<InsideBuilding>(e) || em.HasComponent<InitialZombieTag>(e)) return false;

            return em.GetComponentData<CharacterTeam>(e).Value switch
            {
                Team.Survivors => em.HasComponent<Citizen>(e) && !em.HasComponent<CitizenDeathProgress>(e) &&
                    em.HasComponent<CitizenHealth>(e) && em.GetComponentData<CitizenHealth>(e).Current > 0f,
                Team.Infection => em.HasComponent<ZombieTag>(e) && em.HasComponent<InfectedHealth>(e) &&
                    em.GetComponentData<InfectedHealth>(e).Current > 0f,
                _ => false
            };
        }

        protected override void OnUpdate()
        {
            // Death has been resolved, but no corpse has been revived yet.
            foreach (var (control, e) in SystemAPI.Query<RefRW<CharacterControl>>().WithEntityAccess())
                if (control.ValueRO.PlayerId != 0 && !StreetCharacter(e))
                    control.ValueRW.PlayerId = 0;

            if (LocalCharacter != Entity.Null && Available(LocalCharacter, out _) != Action.Release)
                DetachInput();

            while (requests.Count > 0)
            {
                var (id, e, action) = requests.Dequeue();
                if (Available(e, out var player) != action || player.PlayerId != id) continue;
                bool take = action == Action.Take;
                EntityManager.SetComponentData(e, new CharacterControl { PlayerId = take ? id : 0 });
                ResetAutonomy(e, take);
                if (!take) DetachInput();
                else
                {
                    LocalCharacter = e;
                    EntityManager.AddComponentData(e, default(CharacterInput));
                    EntityManager.AddComponentData(e, default(InteractionTarget));
                    EntityManager.AddBuffer<InteractionPreview>(e);
                    EntityManager.AddComponentData(e, default(CharacterMotion));
                }
            }
        }

        private void DetachInput()
        {
            if (EntityManager.HasBuffer<InteractionPreview>(LocalCharacter))
                EntityManager.RemoveComponent<InteractionPreview>(LocalCharacter);
            if (EntityManager.HasComponent<InteractionTarget>(LocalCharacter))
                EntityManager.RemoveComponent<InteractionTarget>(LocalCharacter);
            if (EntityManager.HasComponent<CharacterInput>(LocalCharacter))
                EntityManager.RemoveComponent<CharacterInput>(LocalCharacter);
            if (EntityManager.HasComponent<CharacterMotion>(LocalCharacter))
                EntityManager.RemoveComponent<CharacterMotion>(LocalCharacter);
            LocalCharacter = Entity.Null;
        }

        private void ResetAutonomy(Entity e, bool take)
        {
            var em = EntityManager;
            if (em.HasComponent<LocalObstacleAvoidance>(e)) em.SetComponentData(e, default(LocalObstacleAvoidance));
            if (em.HasComponent<MovementProgress>(e)) em.SetComponentData(e, default(MovementProgress));
            if (em.HasComponent<InfectedTarget>(e))
            {
                // Preserve the AI intention for perception. The active swing keeps its own contact state.
                var target = default(InfectedTarget);
                if (em.HasComponent<ZombieAttack>(e) &&
                    em.GetComponentData<ZombieAttack>(e).State != ZombieAttackState.None)
                    target.Target = em.GetComponentData<InfectedTarget>(e).Target; // Perception of the ongoing attack.
                em.SetComponentData(e, target);
                if (em.HasComponent<InfectedMovement>(e))
                {
                    var mover = em.GetComponentData<InfectedMovement>(e);
                    mover.LastTarget = Entity.Null;
                    mover.Wander.Interrupt();
                    em.SetComponentData(e, mover);
                }
                return;
            }

            if (em.HasComponent<CitizenIntent>(e)) em.SetComponentData(e, default(CitizenIntent));
            if (em.HasComponent<CitizenEmotionTimer>(e)) em.SetComponentData(e, default(CitizenEmotionTimer));
            if (em.HasComponent<AgentDecision>(e))
            {
                var decision = em.GetComponentData<AgentDecision>(e);
                em.SetComponentData(e, new AgentDecision { Cooldown = decision.Cooldown });
            }
            if (!take && em.HasComponent<AgentPerception>(e))
            {
                var perception = em.GetComponentData<AgentPerception>(e);
                perception.SightInitialized = 0;
                em.SetComponentData(e, perception);
            }
            if (em.HasComponent<CitizenNavigation>(e))
            {
                var nav = em.GetComponentData<CitizenNavigation>(e);
                var clean = new CitizenNavigation { Random = nav.Random, LateralOffset = nav.LateralOffset };
                if (!take) clean.Recovery.WaitingForRoute = WalkRouteWait.Restore;
                em.SetComponentData(e, clean);
            }
            if (em.HasComponent<CitizenPanicNavigation>(e))
            {
                var route = em.GetComponentData<CitizenPanicNavigation>(e);
                route.EndPanic();
                em.SetComponentData(e, route);
            }
            if (em.HasComponent<CitizenMelee>(e))
            {
                var swing = em.GetComponentData<CitizenMelee>(e);
                swing.Moving = 0;
                if (swing.Phase == MeleePhase.Ready) swing.Target = Entity.Null;
                else swing.FinishBeforeAI = true;
                em.SetComponentData(e, swing);
            }
        }
    }
}
