using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(Systems.Zombie.ZombieAttackSystem))]
    public partial struct AgentPerceptionSystem : ISystem
    {
        private EntityQuery _zombieQuery;
        
        public void OnCreate(ref SystemState state)
        {
            _zombieQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<ZombieTag>(),
                ComponentType.ReadOnly<LocalTransform>()
            );
        }

        public void OnUpdate(ref SystemState state)
        {
            using var zombies = _zombieQuery.ToEntityArray(Allocator.Temp);
            //Debug.Log($"[Perception] Zombies found: {zombies.Length}");
            
            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);
            var zombieLookup =
                SystemAPI.GetComponentLookup<ZombieTag>(true);
            var attackLookup =
                SystemAPI.GetComponentLookup<ZombieAttack>(true);
            var targetLookup =
                SystemAPI.GetComponentLookup<ZombieTarget>(true);
            
            if (!SystemAPI.TryGetSingleton<AgentPerceptionConfig>(
                    out var config))
            {
                return;
            }
            
            float detectionRadiusSq =
                config.DetectionRadius * config.DetectionRadius;
            float forgetThreatRadiusSq =
                config.ForgetThreatRadius * config.ForgetThreatRadius;
            float witnessAttackRadius = math.max(
                config.WitnessAttackRadius,
                config.DetectionRadius
            );
            float witnessAttackRadiusSq =
                witnessAttackRadius * witnessAttackRadius;

            foreach (var (perception, transform, citizenEntity) in
                     SystemAPI.Query<
                             RefRW<AgentPerception>,
                             RefRO<LocalTransform>>()
                         .WithAll<Citizen>()
                         .WithNone<ZombieTag>()
                         .WithEntityAccess())
            {
                float3 citizenPosition = transform.ValueRO.Position;
                int nearbyZombieCount = 0;
                byte witnessedAttack = 0;
                byte isAttackVictim = 0;
                Entity attackingZombie = Entity.Null;
                Entity nearestThreat = Entity.Null;
                float nearestDistanceSq = detectionRadiusSq;

                // Сначала проверяем, не находится ли прежняя угроза
                // всё ещё в радиусе сохранения.
                Entity previousThreat = perception.ValueRO.Threat;

                if (previousThreat != Entity.Null &&
                    zombieLookup.HasComponent(previousThreat) &&
                    transformLookup.HasComponent(previousThreat))
                {
                    float distanceSq = math.distancesq(
                        citizenPosition,
                        transformLookup[previousThreat].Position
                    );

                    if (distanceSq <= forgetThreatRadiusSq)
                    {
                        nearestThreat = previousThreat;
                        nearestDistanceSq = distanceSq;
                    }
                }

                // Всегда проверяем всех зомби:
                // угрозу, количество зомби и активные нападения.
                for (int i = 0; i < zombies.Length; i++)
                {
                    Entity zombie = zombies[i];
                    float3 zombiePosition = transformLookup[zombie].Position;

                    float distanceSq = math.distancesq(
                        citizenPosition,
                        zombiePosition
                    );

                    // Считаем зомби в радиусе обнаружения.
                    if (distanceSq <= detectionRadiusSq)
                        nearbyZombieCount++;

                    // Ищем ближайшую угрозу, если прежняя не сохранилась.
                    if (nearestThreat == Entity.Null &&
                        distanceSq < nearestDistanceSq)
                    {
                        nearestDistanceSq = distanceSq;
                        nearestThreat = zombie;
                    }

                    // Проверяем активное нападение.
                    if (attackLookup.HasComponent(zombie) &&
                        targetLookup.HasComponent(zombie))
                    {
                        ZombieAttack attack = attackLookup[zombie];
                        Entity victim = targetLookup[zombie].Target;

                        bool isAttacking =
                            attack.State == ZombieAttackState.Starting ||
                            attack.State == ZombieAttackState.Attacking;

                        if (isAttacking &&
                            victim != Entity.Null &&
                            transformLookup.HasComponent(victim))
                        {
                            // Если нападают непосредственно на этого жителя.
                            if (victim == citizenEntity)
                            {
                                isAttackVictim = 1;
                                witnessedAttack = 1;
                            }
                            
                            float distanceToVictimSq = math.distancesq(
                                citizenPosition,
                                transformLookup[victim].Position
                            );

                            if (nearestThreat == zombie ||
                                distanceToVictimSq <= witnessAttackRadiusSq)
                            {
                                witnessedAttack = 1;
                            }
                            if (victim == citizenEntity ||
                                nearestThreat == zombie ||
                                distanceToVictimSq <= witnessAttackRadiusSq)
                            {
                                witnessedAttack = 1;

                                if (attackingZombie == Entity.Null)
                                {
                                    attackingZombie = zombie;
                                }
                            }
                        }
                    }
                }

                perception.ValueRW.Threat = nearestThreat;

                if (nearestThreat != Entity.Null)
                {
                    perception.ValueRW.HasThreat = 1;
                    perception.ValueRW.ThreatDistance =
                        math.sqrt(nearestDistanceSq);
                }
                else
                {
                    perception.ValueRW.HasThreat = 0;
                    perception.ValueRW.ThreatDistance = float.MaxValue;
                }
                perception.ValueRW.NearbyZombieCount = nearbyZombieCount;
                perception.ValueRW.WitnessedAttack = witnessedAttack;
                perception.ValueRW.IsAttackVictim = isAttackVictim;
                perception.ValueRW.AttackingZombie = attackingZombie;
            }
        }
    }
}