using Components;
using Systems.Zombie;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(InitialZombieConversionSystem))]
    [UpdateBefore(typeof(CitizenDeathStartSystem))]
    public partial struct VirtualBuildingCombatSystem : ISystem
    {
        private EntityQuery _residents;
        private Random _random;
        private double _nextStep;

        public void OnCreate(ref SystemState state)
        {
            _residents = SystemAPI.QueryBuilder().WithAll<InsideBuilding, CitizenStateComponent>().Build();
            state.RequireForUpdate(_residents);
            state.RequireForUpdate<VirtualBuildingCombatConfig>();
            state.RequireForUpdate<CitizenMeleeConfig>();
            _random = Random.CreateFromIndex((uint)state.WorldUnmanaged.SequenceNumber);
        }

        public void OnUpdate(ref SystemState state)
        {
            // Street systems skip these entities. Keep the exact remaining delay even on a mid-step exit.
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var melee in SystemAPI.Query<RefRW<CitizenMelee>>().WithAll<InsideBuilding, Citizen>())
                melee.ValueRW.Cooldown = math.max(0f, melee.ValueRO.Cooldown - dt);
            foreach (var attack in SystemAPI.Query<RefRW<ZombieAttack>>().WithAll<InsideBuilding, ZombieTag>())
                attack.ValueRW.CooldownRemaining = math.max(0f, attack.ValueRO.CooldownRemaining - dt);

            double now = SystemAPI.Time.ElapsedTime;
            if (now < _nextStep) return;
            var config = SystemAPI.GetSingleton<VirtualBuildingCombatConfig>();
            var meleeConfig = SystemAPI.GetSingleton<CitizenMeleeConfig>();
            _nextStep = now + config.SimulationInterval;

            var em = state.EntityManager;
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            int count = _residents.CalculateEntityCount();
            using var groups = new NativeParallelMultiHashMap<Entity, Entity>(count, Allocator.Temp);
            using var buildings = new NativeList<Entity>(Allocator.Temp);
            foreach (var (inside, entity) in SystemAPI.Query<RefRO<InsideBuilding>>()
                         .WithAll<CitizenStateComponent>().WithEntityAccess())
            {
                var building = inside.ValueRO.Building;
                if (!em.HasComponent<Building>(building)) continue;
                if (!groups.ContainsKey(building)) buildings.Add(building);
                groups.Add(building, entity);
            }

            using var fighters = new NativeList<Entity>(Allocator.Temp);
            using var defenders = new NativeList<Entity>(Allocator.Temp);
            using var hiding = new NativeList<Entity>(Allocator.Temp);
            using var monsters = new NativeList<Entity>(Allocator.Temp);
            foreach (var building in buildings)
            {
                fighters.Clear();
                defenders.Clear();
                hiding.Clear();
                monsters.Clear();
                foreach (var entity in groups.GetValuesForKey(building))
                {
                    bool monster = em.HasComponent<ZombieTag>(entity);
                    if (!Alive(em, entity, building, monster)) continue;
                    if (monster)
                        monsters.Add(entity);
                    else if (Resists(em, entity, config))
                        defenders.Add(entity);
                    else
                    {
                        hiding.Add(entity);
                        continue;
                    }
                    if (!CharacterControl.Owned(controls, entity)) fighters.Add(entity);
                }

                if (monsters.IsEmpty || (defenders.IsEmpty && hiding.IsEmpty))
                    fighters.Clear();

                // Random draw without replacement. A lethal hit cancels the victim's later turn.
                while (fighters.Length > 0)
                {
                    int index = _random.NextInt(fighters.Length);
                    var actor = fighters[index];
                    fighters.RemoveAtSwapBack(index);
                    bool monster = em.HasComponent<ZombieTag>(actor);
                    if (!Alive(em, actor, building, monster)) continue;
                    var inside = em.GetComponentData<InsideBuilding>(actor);
                    var target = Select(em, building, monster ? defenders : monsters, !monster,
                        inside.IndoorTarget, config, false);
                    bool hidden = monster && target == Entity.Null;
                    if (hidden)
                        target = Select(em, building, hiding, false, inside.IndoorTarget, config, true);

                    if (target != inside.IndoorTarget || (!hidden && inside.SearchUntil > 0))
                    {
                        inside.IndoorTarget = target;
                        inside.SearchUntil = hidden && target != Entity.Null ? now + config.HiddenTargetSearchDelay : 0;
                        em.SetComponentData(actor, inside);
                    }
                    if (target != Entity.Null && now >= inside.SearchUntil)
                        Strike(em, actor, target, monster, config.VirtualAttackDuration, meleeConfig);
                }

                // Clear all references to casualties before death and conversion systems run.
                foreach (var entity in groups.GetValuesForKey(building))
                {
                    var inside = em.GetComponentData<InsideBuilding>(entity);
                    if (inside.IndoorTarget == Entity.Null) continue;
                    bool monster = em.HasComponent<ZombieTag>(entity);
                    if (Alive(em, entity, building, monster) && Alive(em, inside.IndoorTarget, building, !monster) &&
                        (monster || Resists(em, entity, config))) continue;
                    inside.ClearTarget();
                    em.SetComponentData(entity, inside);
                }
            }
        }

        private static bool Alive(EntityManager em, Entity entity, Entity building, bool monster)
        {
            if (!em.HasComponent<InsideBuilding>(entity) ||
                em.GetComponentData<InsideBuilding>(entity).Building != building ||
                !em.HasComponent<CitizenStateComponent>(entity) ||
                em.GetComponentData<CitizenStateComponent>(entity).Value == CitizenState.Dead ||
                em.HasComponent<ZombieTag>(entity) != monster)
                return false;

            return monster
                ? em.HasComponent<InfectedHealth>(entity) && em.GetComponentData<InfectedHealth>(entity).Current > 0f
                : em.HasComponent<Citizen>(entity) && em.HasComponent<CitizenHealth>(entity) &&
                  em.GetComponentData<CitizenHealth>(entity).Current > 0f;
        }

        internal static bool Resists(EntityManager em, Entity entity, in VirtualBuildingCombatConfig config) =>
            em.HasComponent<AgentPersonality>(entity) && config.Resists(em.GetComponentData<AgentPersonality>(entity));

        private Entity Select(EntityManager em, Entity building, NativeList<Entity> candidates, bool monster,
            Entity current, in VirtualBuildingCombatConfig config, bool hidden)
        {
            if (current != Entity.Null && Alive(em, current, building, monster) &&
                (monster || Resists(em, current, config) != hidden))
                return current;

            // Remove casualties lazily, at most once per group, without rescanning the list per attacker.
            while (candidates.Length > 0)
            {
                int index = _random.NextInt(candidates.Length);
                var target = candidates[index];
                if (Alive(em, target, building, monster)) return target;
                candidates.RemoveAtSwapBack(index);
            }
            return Entity.Null;
        }

        private static void Strike(EntityManager em, Entity actor, Entity victim, bool monster,
            float duration, in CitizenMeleeConfig config)
        {
            if (monster)
            {
                var attack = em.GetComponentData<ZombieAttack>(actor);
                if (attack.CooldownRemaining > 0f) return;
                var hp = em.GetComponentData<CitizenHealth>(victim);
                hp.Current = math.max(0f, hp.Current - attack.Damage);
                attack.CooldownRemaining = attack.AttackCooldown + duration;
                em.SetComponentData(actor, attack);
                em.SetComponentData(victim, hp);
            }
            else
            {
                var melee = em.GetComponentData<CitizenMelee>(actor);
                if (melee.Cooldown > 0f) return;
                var hp = em.GetComponentData<InfectedHealth>(victim);
                hp.Current = math.max(0f, hp.Current - config.Damage);
                melee.Cooldown = config.Cooldown + duration;
                em.SetComponentData(actor, melee);
                em.SetComponentData(victim, hp);
            }
        }
    }
}
