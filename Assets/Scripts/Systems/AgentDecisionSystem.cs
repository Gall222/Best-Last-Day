
using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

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

            var navigationLookup =
                SystemAPI.GetComponentLookup<CitizenNavigation>(true);
            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            foreach (var (decision, perception, personality, citizenState, entity) in
                     SystemAPI.Query<
                             RefRW<AgentDecision>,
                             RefRO<AgentPerception>,
                             RefRO<AgentPersonality>,
                             RefRO<CitizenStateComponent>>()
                         .WithNone<ZombieTag>()
                         .WithEntityAccess())
            {
                ref var currentDecision = ref decision.ValueRW;
                
                var perceptionData = perception.ValueRO;
                var p = personality.ValueRO;

                bool hasThreat = perceptionData.HasThreat != 0;
                bool isVictim = perceptionData.IsAttackVictim != 0;
                bool witnessedAttack =
                    perceptionData.WitnessedAttack != 0;

                if (citizenState.ValueRO.Value == CitizenState.Dead ||
                    citizenState.ValueRO.Value == CitizenState.Zombie)
                {
                    currentDecision.Action = AgentAction.None;
                    currentDecision.Target = Entity.Null;
                    currentDecision.Cooldown = 0f;
                    currentDecision.PanicScore = 0f;
                    currentDecision.AttackScore = 0f;
                    currentDecision.ObserveScore = 0f;
                    continue;
                }

                // Намерение прекращается, когда факты больше не подтверждают угрозу.
                // CitizenPanicSystem продолжает бегство по CitizenState.
                if (!hasThreat && !witnessedAttack)
                {
                    currentDecision.Action = AgentAction.None;
                    currentDecision.Target = Entity.Null;
                    currentDecision.Cooldown = 0f;

                    currentDecision.PanicScore = 0f;
                    currentDecision.AttackScore = 0f;
                    currentDecision.ObserveScore = 0f;

                    continue;
                }

                // Panic остается зафиксированным до безопасного выхода из точки.
                if (citizenState.ValueRO.Value == CitizenState.Panic)
                {
                    Entity target = perceptionData.HasThreat != 0
                        ? perceptionData.Threat
                        : perceptionData.AttackingZombie;

                    if (!navigationLookup.HasComponent(entity))
                    {
                        currentDecision.Action = target != Entity.Null &&
                                                 transformLookup.HasComponent(target)
                            ? AgentAction.Observe
                            : AgentAction.None;
                        if (currentDecision.Action == AgentAction.None)
                            target = Entity.Null;
                    }
                    else
                    {
                        currentDecision.Action = AgentAction.Panic;
                    }

                    currentDecision.Target = target;
                    currentDecision.Cooldown = 0f;
                    continue;
                }

                if (currentDecision.Action == AgentAction.Attack)
                {
                    currentDecision.Action =
                        currentDecision.PanicScore >= currentDecision.ObserveScore
                            ? AgentAction.Panic
                            : AgentAction.Observe;
                    currentDecision.Cooldown = 0f;
                }

                Entity perceivedTarget = perceptionData.HasThreat != 0
                    ? perceptionData.Threat
                    : perceptionData.AttackingZombie;
                if (currentDecision.Action == AgentAction.Observe &&
                    (perceivedTarget == Entity.Null ||
                     !transformLookup.HasComponent(perceivedTarget)))
                {
                    currentDecision.Action = AgentAction.None;
                    currentDecision.Target = Entity.Null;
                    currentDecision.Cooldown = 0f;
                    currentDecision.PanicScore = 0f;
                    currentDecision.AttackScore = 0f;
                    currentDecision.ObserveScore = 0f;
                    continue;
                }

                // Жертва и свидетель должны реагировать немедленно.
                bool urgentReaction = isVictim || witnessedAttack ||
                    (citizenState.ValueRO.Value == CitizenState.Recovering &&
                     hasThreat);
                
                if (isVictim || witnessedAttack ||
                    citizenState.ValueRO.Value == CitizenState.Panic)
                {
                    UnityEngine.Debug.Log(
                        $"[Decision] Action={currentDecision.Action}, " +
                        $"State={citizenState.ValueRO.Value}, " +
                        $"HasThreat={hasThreat}, " +
                        $"Victim={isVictim}, " +
                        $"Witnessed={witnessedAttack}, " +
                        $"AttackingZombie={perceptionData.AttackingZombie}, " +
                        $"Cooldown={currentDecision.Cooldown:F2}"
                    );
                }
                
                currentDecision.Cooldown -= deltaTime;

                if (currentDecision.Cooldown > 0f &&
                    !urgentReaction)
                {
                    continue;
                }

                float distance = perceptionData.ThreatDistance;

                float proximity = 0f;

                if (hasThreat && config.DetectionRadius > 0f)
                {
                    proximity = math.saturate(
                        1f - distance / config.DetectionRadius
                    );
                }

                // Базовая оценка паники.
                float panicScore =
                    config.PanicBaseScore +
                    p.Fear * config.PanicFearWeight +
                    (1f - p.Courage) *
                    config.PanicLowCourageWeight +
                    (1f - p.PanicResistance) *
                    config.PanicLowResistanceWeight +
                    proximity * config.PanicProximityWeight;

                // Реакция на увиденное нападение.
                if (witnessedAttack)
                {
                    panicScore +=
                        config.WitnessedAttackPanicWeight;
                }

                // Непосредственная жертва сильнее склонна к панике,
                // но не лишается возможности защищаться.
                if (isVictim)
                {
                    panicScore += config.VictimPanicWeight;
                }

                // Учитываем количество зомби.
                int additionalZombies = math.max(
                    0,
                    perceptionData.NearbyZombieCount - 1
                );

                panicScore +=
                    additionalZombies *
                    config.PanicPerAdditionalZombieWeight;

                // Базовая оценка атаки.
                float attackScore =
                    p.Aggression *
                    config.AttackAggressionWeight +
                    p.Courage *
                    config.AttackCourageWeight +
                    (1f - p.Fear) *
                    config.AttackLowFearWeight;

                // Если напали непосредственно на жителя,
                // появляется дополнительная мотивация защищаться.
                if (isVictim)
                {
                    attackScore += config.VictimAttackWeight;
                }

                // Чем больше зомби, тем опаснее вступать в бой.
                attackScore -=
                    additionalZombies *
                    config.AttackPerAdditionalZombiePenalty;

                attackScore = math.max(0f, attackScore);

                // Учитываем расстояние до угрозы.
                float attackDistanceFactor = 0f;

                if (hasThreat)
                {
                    if (distance <= config.AttackDistance)
                    {
                        attackDistanceFactor = 1f;
                    }
                    else if (config.AttackFalloffDistance > 0f)
                    {
                        attackDistanceFactor = math.saturate(
                            1f -
                            (distance - config.AttackDistance) /
                            config.AttackFalloffDistance
                        );
                    }
                }

                attackScore *= attackDistanceFactor;

                // Наблюдение.
                float observeScore =
                    p.Curiosity *
                    config.ObserveCuriosityWeight +
                    p.PanicResistance *
                    config.ObservePanicResistanceWeight +
                    p.Courage *
                    config.ObserveCourageWeight;

                if (isVictim)
                {
                    observeScore = 0f;
                }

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

                // Исполнителя атаки жителей пока нет. Сохраняем выбор
                // лучшей из поддерживаемых безопасных реакций.
                if (selectedAction == AgentAction.Attack)
                {
                    selectedAction = panicScore >= observeScore
                        ? AgentAction.Panic
                        : AgentAction.Observe;
                }

                if (selectedAction == AgentAction.Panic &&
                    !navigationLookup.HasComponent(entity))
                {
                    Entity target = perceptionData.HasThreat != 0
                        ? perceptionData.Threat
                        : perceptionData.AttackingZombie;
                    selectedAction = target != Entity.Null &&
                                     transformLookup.HasComponent(target)
                        ? AgentAction.Observe
                        : AgentAction.None;
                }

                // Сохраняем решение.
                currentDecision.Action = selectedAction;

                currentDecision.Target = selectedAction == AgentAction.None
                    ? Entity.Null
                    : perceivedTarget;

                currentDecision.Cooldown = config.DecisionCooldown;

                currentDecision.PanicScore = panicScore;
                currentDecision.AttackScore = attackScore;
                currentDecision.ObserveScore = observeScore;
            }
        }
    }
}
