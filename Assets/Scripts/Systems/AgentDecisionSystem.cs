using Components;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(AgentPerceptionSystem))]
public partial struct AgentDecisionSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        
        if (!SystemAPI.TryGetSingleton<AgentPerceptionConfig>(
                out var config))
        {
            return;
        }
        
        foreach (var (decision, perception, personality) in
                 SystemAPI.Query<
                     RefRW<AgentDecision>,
                     RefRO<AgentPerception>,
                     RefRO<AgentPersonality>>()
                     .WithNone<ZombieTag>())
        {
            ref var currentDecision = ref decision.ValueRW;

            // Если угрозы больше нет — сразу забываем о ней.
            if (perception.ValueRO.HasThreat == 0)
            {
                currentDecision.Action = AgentAction.None;
                currentDecision.Target = Entity.Null;
                currentDecision.Cooldown = 0f;

                currentDecision.PanicScore = 0f;
                currentDecision.AttackScore = 0f;
                currentDecision.ObserveScore = 0f;

                continue;
            }

            // Пока решение действует, не пересматриваем его.
            currentDecision.Cooldown -= deltaTime;

            if (currentDecision.Cooldown > 0f)
                continue;

            var p = personality.ValueRO;
            float distance = perception.ValueRO.ThreatDistance;

            // Чем ближе зомби, тем выше опасность.
            float proximity = math.saturate(
                1f - distance / config.DetectionRadius
            );

            // Паника — базовая реакция большинства жителей.
            float panicScore =
                config.PanicBaseScore +
                p.Fear * config.PanicFearWeight +
                (1f - p.Courage) * config.PanicLowCourageWeight +
                (1f - p.PanicResistance) * config.PanicLowResistanceWeight +
                proximity * config.PanicProximityWeight;

            // Атаковать будут преимущественно смелые и агрессивные.
            float attackScore =
                p.Aggression * config.AttackAggressionWeight +
                p.Courage * config.AttackCourageWeight +
                (1f - p.Fear) * config.AttackLowFearWeight;

            float attackDistanceFactor = 0f;
            if (distance <= config.AttackDistance)
            {
                attackDistanceFactor = 1f;
            }
            else if (config.AttackFalloffDistance > 0f)
            {
                attackDistanceFactor = math.saturate(
                    1f - (distance - config.AttackDistance) /
                    config.AttackFalloffDistance
                );
            }

            attackScore *= attackDistanceFactor;

            // Наблюдение — для любопытных и устойчивых к панике.
            float observeScore =
                p.Curiosity * config.ObserveCuriosityWeight +
                p.PanicResistance * config.ObservePanicResistanceWeight +
                p.Courage * config.ObserveCourageWeight;

            // Выбираем действие с наибольшей оценкой.
            AgentAction selectedAction = AgentAction.Observe;

            float bestScore = observeScore;

            if (panicScore > bestScore)
            {
                bestScore = panicScore;
                selectedAction = AgentAction.Panic;
            }

            if (attackScore > bestScore)
            {
                bestScore = attackScore;
                selectedAction = AgentAction.Attack;
            }

            // Сохраняем результат.
            currentDecision.Action = selectedAction;
            currentDecision.Target = perception.ValueRO.Threat;
            currentDecision.Cooldown = config.DecisionCooldown;

            currentDecision.PanicScore = panicScore;
            currentDecision.AttackScore = attackScore;
            currentDecision.ObserveScore = observeScore;
        }
    }
}
}