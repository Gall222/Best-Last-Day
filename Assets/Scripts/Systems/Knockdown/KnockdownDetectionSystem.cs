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

        protected override void OnCreate()
        {
            _configQuery = GetEntityQuery(
                ComponentType.ReadOnly<KnockdownConfig>(),
                ComponentType.ReadWrite<KnockdownEvent>()
            );

            _citizenQuery = GetEntityQuery(
                ComponentType.ReadOnly<KnockdownSource>(),
                ComponentType.ReadWrite<KnockdownTarget>(),
                ComponentType.ReadOnly<CitizenStateComponent>(),
                ComponentType.ReadOnly<LocalTransform>()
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

            // Создаём пространственную сетку.
            var grid = new NativeParallelMultiHashMap<int2, Entity>(
                math.max(1, entityCount),
                Allocator.Temp
            );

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

            // The collision buffer has just been cleared. Append confirmed hand hits once.
            if (SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var meleeConfig))
            {
                foreach (var (melee, source, entity) in SystemAPI.Query<RefRO<CitizenMelee>,
                             RefRO<KnockdownSource>>().WithAll<Citizen>().WithEntityAccess())
                {
                    Entity victim = melee.ValueRO.KnockdownVictim;
                    if (victim == Entity.Null || source.ValueRO.Enabled == 0 ||
                        !zombieLookup.HasComponent(victim) || !targetLookup.TryGetComponent(victim, out var body) ||
                        body.State != BodyState.Standing)
                        continue;

                    float chance = KnockdownCollisionCalculator.CalculateChance(meleeConfig.KnockdownChance,
                        source.ValueRO.AttackModifier, body.Susceptibility);
                    if (chance > 0f)
                        events.Add(new KnockdownEvent { Source = entity, Target = victim, Chance = chance });
                }
            }

            float deltaTime = SystemAPI.Time.DeltaTime;

            // Сначала обновляем cooldown всех жителей.
            foreach (var target in
                     SystemAPI.Query<RefRW<KnockdownTarget>>()
                         .WithAll<
                             KnockdownSource,
                             CitizenStateComponent,
                             LocalTransform
                         >())
            {
                target.ValueRW.CollisionCooldown = math.max(
                    0f,
                    target.ValueRO.CollisionCooldown - deltaTime
                );
            }
            
            if (entityCount < 2)
                return;

            // Этап 1. Строим пространственную сетку.
            KnockdownSpatialGrid.Build(
                _citizenQuery,
                ref grid
            );

            // Этап 2. Проверяем соседние ячейки.
            KnockdownCollisionDetector.Detect(
                _citizenQuery,
                ref grid,
                sourceLookup,
                targetLookup,
                stateLookup,
                transformLookup,
                zombieLookup,
                config,
                events
            );

            grid.Dispose();
        }
    }
}