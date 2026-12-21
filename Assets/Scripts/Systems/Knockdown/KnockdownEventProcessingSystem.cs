using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Knockdown
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(Knockdown.KnockdownDetectionSystem))]
    [UpdateAfter(typeof(Systems.CitizenDeathStartSystem))]
    public partial class KnockdownEventProcessingSystem : SystemBase
    {
        private EntityQuery _configQuery;

        protected override void OnCreate()
        {
            _configQuery = GetEntityQuery(
                ComponentType.ReadOnly<KnockdownConfig>(),
                ComponentType.ReadWrite<KnockdownEvent>()
            );

            RequireForUpdate(_configQuery);
        }

        protected override void OnUpdate()
        {
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            Entity configEntity = _configQuery.GetSingletonEntity();

            DynamicBuffer<KnockdownEvent> events =
                EntityManager.GetBuffer<KnockdownEvent>(configEntity);
            
            for (int i = 0; i < events.Length; i++)
            {
                KnockdownEvent knockdownEvent = events[i];

                Entity target = knockdownEvent.Target;

                if (!EntityManager.Exists(target) || EntityManager.HasComponent<InsideBuilding>(target) ||
                    EntityManager.HasComponent<InsideBuilding>(knockdownEvent.Source))
                    continue;

                if (!EntityManager.HasComponent<KnockdownTarget>(target))
                    continue;

                KnockdownTarget knockdownTarget =
                    EntityManager.GetComponentData<KnockdownTarget>(target);

                if (EntityManager.HasComponent<CitizenStateComponent>(target) &&
                    EntityManager.GetComponentData<CitizenStateComponent>(target).Value ==
                    CitizenState.Dead)
                {
                    continue;
                }

                // Персонаж уже падает или лежит.
                if (knockdownTarget.State != BodyState.Standing)
                    continue;

                // Создаём воспроизводимый генератор случайных чисел.
                uint seed = (uint)(
                    target.Index * 73856093 ^
                    knockdownEvent.Source.Index * 19349663 ^
                    (int)(SystemAPI.Time.ElapsedTime * 1000.0)
                );

                if (seed == 0)
                    seed = 1;

                var random = Random.CreateFromIndex(seed);

                // Проверяем вероятность падения.
                if (random.NextFloat(0f, 1f) > knockdownEvent.Chance)
                    continue;

                knockdownEvent.LyingPose = KnockdownDirectionResolver.Resolve(
                    EntityManager,
                    knockdownEvent.Source,
                    target,
                    random
                );

                knockdownEvent.Accepted = 1;
                events[i] = knockdownEvent;
            }
        }
    }
}
