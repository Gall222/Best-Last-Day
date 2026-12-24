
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

            bool configured = SystemAPI.TryGetSingleton<AgentPerceptionConfig>(out var config);
            bool meleeConfigured = SystemAPI.HasSingleton<CitizenMeleeConfig>();
            bool panicConfigured = SystemAPI.HasSingleton<CitizenPanicConfig>();
            var fighters = SystemAPI.GetComponentLookup<CitizenMelee>(true);
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var timers = SystemAPI.GetComponentLookup<CitizenEmotionTimer>(true);
            var movements = SystemAPI.GetComponentLookup<CitizenMovement>(true);
            var zombies = SystemAPI.GetComponentLookup<ZombieTag>(true);
            var attacks = SystemAPI.GetComponentLookup<ZombieAttack>(true);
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
                         .WithAll<Citizen>()
                         .WithNone<ZombieTag, InsideBuilding>()
                         .WithEntityAccess())
            {
                ref var currentDecision = ref decision.ValueRW;
                
                var perceptionData = perception.ValueRO;
                var p = personality.ValueRO;
                bool damaged = perceptionData.Damage.Recent;

                var emotion = citizenState.ValueRO.Value;
                if (CharacterControl.Owned(controls, entity) ||
                    (fighters.TryGetComponent(entity, out var swing) && swing.FinishBeforeAI))
                {
                    currentDecision = new AgentDecision
                    {
                        Cooldown = math.max(0f, currentDecision.Cooldown - deltaTime),
                        Reactions = damaged ? ReactionFlags.Damaged :
                            perceptionData.IsAttackVictim != 0 ? ReactionFlags.Victim :
                            perceptionData.WitnessedAttack != 0 ? ReactionFlags.Witness : ReactionFlags.None
                    };
                    continue;
                }
                if (!configured || emotion == CitizenState.Dead || emotion == CitizenState.Zombie)
                {
                    currentDecision = default;
                    continue;
                }

                bool hasThreat = perceptionData.HasThreat != 0 &&
                    zombies.HasComponent(perceptionData.Threat) && !SystemAPI.HasComponent<InsideBuilding>(perceptionData.Threat) &&
                    transformLookup.HasComponent(perceptionData.Threat);
                Entity attacker = perceptionData.AttackingZombie;
                bool witnessedAttack = perceptionData.WitnessedAttack != 0 &&
                    zombies.HasComponent(attacker) && !SystemAPI.HasComponent<InsideBuilding>(attacker) && transformLookup.HasComponent(attacker) &&
                    attacks.TryGetComponent(attacker, out var attack) &&
                    (attack.State == ZombieAttackState.Starting || attack.State == ZombieAttackState.Attacking);
                if (!damaged && !hasThreat && !witnessedAttack)
                {
                    // An active emotional period is owned by the state machine.
                    currentDecision = default;
                    continue;
                }

                bool isVictim = damaged || perceptionData.IsAttackVictim != 0;
                // Damage alone never authorizes tracking the source through a wall.
                Entity perceivedTarget = hasThreat ? perceptionData.Threat : damaged ? Entity.Null : attacker;
                bool inPanic = emotion == CitizenState.Panic;
                bool terrified = emotion == CitizenState.Terrified;
                // Capability only. No assumption that a route is available.
                bool canFlee = (!damaged || panicConfigured) &&
                    navigationLookup.HasComponent(entity) && timers.HasComponent(entity) &&
                    transformLookup.HasComponent(entity) &&
                    movements.TryGetComponent(entity, out var movement) && movement.RunSpeed > 0f;
                bool expired = (inPanic || terrified) && timers.TryGetComponent(entity, out var timer) &&
                    timer.RemainingTime <= 0f;

                var previous = currentDecision.Reactions;
                var reactions = ReactionFlags.None;
                if (damaged) reactions |= ReactionFlags.Damaged;
                else if (isVictim) reactions |= ReactionFlags.Victim;
                if (witnessedAttack && !isVictim) reactions |= ReactionFlags.Witness;
                if (terrified && expired) reactions |= ReactionFlags.TerrifiedExpired;
                if (!canFlee) reactions |= ReactionFlags.EscapeUnavailable;

                bool changedTarget = perceivedTarget != currentDecision.Target;
                bool urgent = perceptionData.Damage.Urgent || changedTarget || (reactions & ~previous) != 0 ||
                    (inPanic && expired) ||
                    (canFlee && (previous & ReactionFlags.EscapeUnavailable) != 0);
                currentDecision.Reactions = reactions;
                currentDecision.Cooldown -= deltaTime;
                if (!urgent && currentDecision.Cooldown > 0f)
                    continue;

                if (inPanic && !expired)
                {
                    // Keep the target even when escape is unavailable so a persistent
                    // threat does not look like a new arrival on every update.
                    currentDecision.Target = perceivedTarget;
                    currentDecision.Action = canFlee ? AgentAction.Panic : AgentAction.None;
                    currentDecision.Cooldown = config.DecisionCooldown;
                    if (changedTarget)
                        currentDecision.Reactions |= ReactionFlags.RedirectPanic;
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

                // Perception also marks the victim as a witness. Count one reaction.
                if (witnessedAttack && !isVictim)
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
                        // Willingness to approach falls smoothly across the detection radius.
                        float excess = (distance - config.AttackDistance) / config.AttackFalloffDistance;
                        attackDistanceFactor = math.rsqrt(1f + excess);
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
                // A confirmed victim cannot passively observe, even on a zero-score tie.
                AgentAction selectedAction = damaged ? AgentAction.Panic : AgentAction.Observe;
                float bestScore = damaged ? panicScore : observeScore;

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

                if (selectedAction == AgentAction.Attack &&
                    (!meleeConfigured || !fighters.HasComponent(entity)))
                {
                    selectedAction = damaged || panicScore >= observeScore
                        ? AgentAction.Panic
                        : AgentAction.Observe;
                }

                // At expiry, fight only if Attack wins. Otherwise retain the existing
                // response to danger, including waiting when flight is unavailable.
                if (damaged && selectedAction == AgentAction.Panic && !canFlee)
                    selectedAction = AgentAction.Terrified;
                else if ((inPanic || terrified) && selectedAction != AgentAction.Attack)
                    selectedAction = canFlee ? AgentAction.Panic : AgentAction.None;
                else if (selectedAction == AgentAction.Panic && !canFlee)
                    selectedAction = AgentAction.Observe;

                // Сохраняем решение.
                currentDecision.Action = selectedAction;

                currentDecision.Target = perceivedTarget;

                currentDecision.Cooldown = config.DecisionCooldown;

                currentDecision.PanicScore = panicScore;
                currentDecision.AttackScore = attackScore;
                currentDecision.ObserveScore = observeScore;
            }
        }
    }
}
