using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Knockdown
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(Systems.CitizenDeathStartSystem))]
    public partial class KnockdownDetectionSystem : SystemBase
    {
        private EntityQuery _configQuery;
        private EntityQuery _citizenQuery;
        private float _previousStepTime;

        protected override void OnCreate()
        {
            _configQuery = GetEntityQuery(
                ComponentType.ReadOnly<KnockdownConfig>(),
                ComponentType.ReadWrite<KnockdownEvent>()
            );

            _citizenQuery = GetEntityQuery(
                ComponentType.ReadOnly<CharacterBody>(),
                ComponentType.ReadOnly<KnockdownSource>(),
                ComponentType.ReadWrite<KnockdownTarget>(),
                ComponentType.ReadOnly<CitizenStateComponent>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.Exclude<InsideBuilding>()
            );

            RequireForUpdate(_configQuery);
        }

        protected override void OnUpdate()
        {
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            var configEntity = _configQuery.GetSingletonEntity();

            var config = EntityManager.GetComponentData<KnockdownConfig>(
                configEntity
            );

            var events = EntityManager.GetBuffer<KnockdownEvent>(
                configEntity
            );

            // События предыдущего кадра больше не нужны.
            events.Clear();

            int entityCount = _citizenQuery.CalculateEntityCount();

            var sourceLookup =
                SystemAPI.GetComponentLookup<KnockdownSource>(true);

            var targetLookup =
                SystemAPI.GetComponentLookup<KnockdownTarget>(false);

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            var zombieLookup =
                SystemAPI.GetComponentLookup<ZombieTag>(true);

            if (SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var meleeConfig))
            {
                foreach (var (melee, source, entity) in SystemAPI.Query<RefRW<CitizenMelee>,
                             RefRO<KnockdownSource>>().WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
                {
                    Entity victim = melee.ValueRO.KnockdownVictim;
                    if (victim == Entity.Null)
                        continue;
                    melee.ValueRW.KnockdownVictim = Entity.Null;
                    if (!SystemAPI.HasComponent<InsideBuilding>(victim) && zombieLookup.HasComponent(victim))
                        AddAttack(entity, victim, source.ValueRO, meleeConfig.KnockdownChance,
                            targetLookup, stateLookup, events);
                }
            }

            foreach (var (attack, source, entity) in SystemAPI.Query<RefRW<ZombieAttack>,
                         RefRO<KnockdownSource>>().WithAll<ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                Entity victim = attack.ValueRO.KnockdownVictim;
                if (victim == Entity.Null)
                    continue;
                attack.ValueRW.KnockdownVictim = Entity.Null;
                if (!SystemAPI.HasComponent<InsideBuilding>(victim) && !zombieLookup.HasComponent(victim))
                    AddAttack(entity, victim, source.ValueRO, config.ZombieAttackKnockdownChance,
                        targetLookup, stateLookup, events);
            }

            float deltaTime = SystemAPI.Time.DeltaTime;

            // Сначала обновляем cooldown всех жителей.
            foreach (var target in
                     SystemAPI.Query<RefRW<KnockdownTarget>>()
                         .WithAll<
                             KnockdownSource,
                             CitizenStateComponent,
                             LocalTransform
                         >().WithNone<InsideBuilding>())
            {
                target.ValueRW.CollisionCooldown = math.max(
                    0f,
                    target.ValueRO.CollisionCooldown - deltaTime
                );
            }
            
            if (entityCount >= 2 && _previousStepTime > 0f)
            {
                var grid = new NativeParallelMultiHashMap<int2, Entity>(entityCount, Allocator.Temp);
                var bodies = SystemAPI.GetComponentLookup<CharacterBody>(true);
                float largest = KnockdownSpatialGrid.Build(bodies, _citizenQuery, ref grid);
                KnockdownCollisionDetector.Detect(_citizenQuery, ref grid, sourceLookup, targetLookup,
                    stateLookup, transformLookup, bodies, largest, zombieLookup, _previousStepTime, config, events);
                grid.Dispose();
            }

            // Both movement systems run later. Their displacement belongs to this delta time.
            _previousStepTime = deltaTime;
            foreach (var (source, transform, body, status) in SystemAPI.Query<RefRW<KnockdownSource>,
                         RefRO<LocalTransform>, RefRO<KnockdownTarget>, RefRO<CitizenStateComponent>>().WithNone<InsideBuilding>())
            {
                source.ValueRW.PreviousPosition = transform.ValueRO.Position.xz;
                source.ValueRW.HasPreviousPosition = (byte)(body.ValueRO.State == BodyState.Standing &&
                    status.ValueRO.Value != CitizenState.Dead ? 1 : 0);
            }
        }

        private static void AddAttack(Entity attacker, Entity victim, in KnockdownSource source,
            float baseChance, in ComponentLookup<KnockdownTarget> bodies,
            in ComponentLookup<CitizenStateComponent> states, DynamicBuffer<KnockdownEvent> events)
        {
            if (source.Enabled == 0 || !bodies.TryGetComponent(victim, out var body) ||
                body.State != BodyState.Standing || !states.TryGetComponent(victim, out var status) ||
                status.Value == CitizenState.Dead || states[attacker].Value == CitizenState.Dead)
                return;

            float chance = KnockdownCollisionCalculator.CalculateChance(baseChance,
                source.AttackModifier, body.Susceptibility);
            if (chance > 0f)
                events.Add(new KnockdownEvent
                {
                    Source = attacker, Target = victim, Chance = chance, FromAttack = 1
                });
        }
    }
}