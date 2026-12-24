
using Components;
using Unity.Burst;
#if UNITY_EDITOR
using Unity.Collections;
#endif
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using Systems.Movement;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackSystem))]
    [UpdateAfter(typeof(InfectedMovementSystem))]
    [UpdateAfter(typeof(Systems.Navigation.CitizenNavigationSystem))]
    public partial struct ZombieAttackDamageSystem : ISystem
    {
        private EntityQuery _opponents;

        public void OnCreate(ref SystemState state)
        {
            _opponents = SystemAPI.QueryBuilder().WithAll<Citizen, CharacterTeam, CitizenHealth,
                CitizenStateComponent, LocalTransform>().WithNone<ZombieTag, InsideBuilding>().Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool hasWorld = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics);
            var probe = hasWorld
                ? new Movement.MovementObstacleProbe(physics.CollisionWorld)
                : Movement.MovementObstacleProbe.Disabled;

            var healthLookup =
                SystemAPI.GetComponentLookup<CitizenHealth>();

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            var teams = SystemAPI.GetComponentLookup<CharacterTeam>(true);
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var doors = SystemAPI.GetComponentLookup<Door>();
            foreach (var (attack, entity) in SystemAPI.Query<RefRW<ZombieAttack>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                ref ZombieAttack attackData = ref attack.ValueRW;
                attackData.DamagedDoor = Entity.Null;

                if (attackData.HitPending == 0 ||
                    attackData.HitApplied != 0)
                    continue;

                Entity targetEntity = attackData.HitTarget;
                float hitDistanceSq = attackData.HitDistanceSq;

                attackData.HitPending = 0;
                attackData.HitApplied = 1;
                attackData.HitTarget = Entity.Null;
                attackData.HitDistanceSq = 0f;

                bool manual = attackData.Manual;
                if (manual)
                {
                    float3 facing = attackData.ManualDirection;
                    if (attackData.State == ZombieAttackState.None)
                        attackData.ClearManual();

                    bool validTeam = teams.TryGetComponent(entity, out var team) && team.Value == Team.Infection;
                    bool standing = SystemAPI.GetComponent<KnockdownTarget>(entity).State == BodyState.Standing;
                    bool alive = SystemAPI.GetComponent<InfectedHealth>(entity).Current > 0f;
                    if (!hasWorld || !validTeam || !standing || !alive)
                    {
#if UNITY_EDITOR
                        if (attackData.TraceHit)
                            LogRejected(entity, attackData, positions[entity].Position, facing, hasWorld, validTeam, standing);
#endif
                        continue;
                    }

                    targetEntity = FindManualVictim(entity, attackData, positions[entity].Position, facing,
                        probe, positions, teams, stateLookup, healthLookup);
                    if (targetEntity == Entity.Null) continue;
                }
                else if (doors.TryGetComponent(targetEntity, out var door))
                {
                    // Movement is suspended until this hit is consumed, including the animation's last frame.
                    if (!hasWorld || door.State != DoorState.Closed || attackData.Damage <= 0f ||
                        !SystemAPI.HasComponent<BuildingEntrance>(targetEntity) ||
                        SystemAPI.GetComponent<KnockdownTarget>(entity).State != BodyState.Standing)
                        continue;
                    var entrance = SystemAPI.GetComponent<BuildingEntrance>(targetEntity);
                    var actor = SystemAPI.GetComponent<Unity.Transforms.LocalTransform>(entity);
                    if (!SystemAPI.HasComponent<Building>(entrance.Building) ||
                        !EntranceAccess.CanStrike(physics.CollisionWorld, entrance, actor.Position,
                            math.forward(actor.Rotation), attackData.AttackRange))
                        continue;

                    door.Health = math.max(0f, door.Health - attackData.Damage);
                    if (door.Health == 0f)
                        door.State = DoorState.Destroyed;
                    doors[targetEntity] = door;
                    attackData.DamagedDoor = targetEntity;
                    continue;
                }

                else if (targetEntity == Entity.Null || SystemAPI.HasComponent<InsideBuilding>(targetEntity) ||
                         !healthLookup.HasComponent(targetEntity) ||
                         !stateLookup.HasComponent(targetEntity) ||
                         stateLookup[targetEntity].Value == CitizenState.Dead ||
                         hitDistanceSq > attackData.AttackRange * attackData.AttackRange ||
                         probe.TryProbe(attackData.HitOrigin, math.normalizesafe(attackData.HitOffset),
                             math.sqrt(hitDistanceSq), out _, out _))
                    continue;

                CitizenHealth health = healthLookup[targetEntity];

                health.Current = math.max(
                    0f,
                    health.Current - attackData.Damage
                );

                healthLookup[targetEntity] = health;
                // Detection has already run. Deliver this successful hit on its next update.
                if (attackData.Damage > 0f && health.Current > 0f)
                    attackData.KnockdownVictim = targetEntity;
            }
        }

        private Entity FindManualVictim(Entity attacker, in ZombieAttack attack, float3 origin, float3 facing,
            in MovementObstacleProbe probe,
            in ComponentLookup<LocalTransform> positions, in ComponentLookup<CharacterTeam> teams,
            in ComponentLookup<CitizenStateComponent> states, in ComponentLookup<CitizenHealth> health)
        {
            Entity victim = Entity.Null;
            float nearest = float.PositiveInfinity;
            float range = attack.AttackRange;
#if UNITY_EDITOR
            Entity closest = Entity.Null;
            float closestSq = float.PositiveInfinity;
            float2 closestOffset = default;
#endif
            using var candidates = _opponents.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var candidate in candidates)
            {
                float2 offset = positions[candidate].Position.xz - origin.xz;
                float distanceSq = math.lengthsq(offset);
                bool eligibleDistance = distanceSq <= range * range && distanceSq < nearest;
#if UNITY_EDITOR
                if (!eligibleDistance && (!attack.TraceHit || distanceSq >= closestSq)) continue;
#else
                if (!eligibleDistance) continue;
#endif
                if (teams[candidate].Value != Team.Survivors || health[candidate].Current <= 0f ||
                    states[candidate].Value == CitizenState.Dead)
                    continue;
#if UNITY_EDITOR
                if (attack.TraceHit && distanceSq < closestSq)
                {
                    closest = candidate;
                    closestSq = distanceSq;
                    closestOffset = offset;
                }
#endif
                if (!eligibleDistance || !MeleeGeometry.ClearSector(origin, facing, offset, probe))
                    continue;

                nearest = distanceSq;
                victim = candidate;
            }
#if UNITY_EDITOR
            if (attack.TraceHit)
                LogSelection(attacker, attack, origin, facing, closest, closestOffset, victim);
#endif
            return victim;
        }

#if UNITY_EDITOR
        private static FixedString512Bytes TraceHeader(Entity entity, in ZombieAttack attack, float3 origin, float3 facing) =>
            $"[Zombie hit] Entity={entity.Index}:{entity.Version} AttackVariant={attack.HitVariant} normalizedTime={attack.HitNormalizedTime} position={origin} direction={facing} range={attack.AttackRange}";

        private static void LogRejected(Entity entity, in ZombieAttack attack, float3 origin, float3 facing,
            bool hasWorld, bool validTeam, bool standing)
        {
            FixedString64Bytes reason;
            if (!hasWorld) reason = "нет PhysicsWorld";
            else if (!validTeam) reason = "неверная команда";
            else if (!standing) reason = "атакующий не стоит";
            else reason = "атакующий погиб";
            var header = TraceHeader(entity, attack, origin, facing);
            UnityEngine.Debug.Log($"{header} — {reason}, цель и препятствия не проверялись");
        }

        private static void LogSelection(Entity entity, in ZombieAttack attack, float3 origin, float3 facing,
            Entity closest, float2 offset, Entity victim)
        {
            var header = TraceHeader(entity, attack, origin, facing);
            if (closest == Entity.Null)
            {
                UnityEngine.Debug.Log($"{header} — промах, нет живых противников на улице, препятствия не проверялись");
                return;
            }

            float distance = math.length(offset);
            float dot = distance < math.EPSILON ? 0f : math.dot(facing.xz, offset / distance);
            FixedString64Bytes angle;
            if (distance < math.EPSILON) angle = "—";
            else angle = $"{math.degrees(math.acos(math.clamp(dot, -1f, 1f)))}°";

            // The first nearest candidate wins ties. If eligible but rejected, its cast was blocked.
            FixedString128Bytes check;
            if (math.lengthsq(offset) > attack.AttackRange * attack.AttackRange)
                check = "вне дальности, препятствия не проверялись";
            else if (distance < math.EPSILON)
                check = "совпадают позиции, препятствия не проверялись";
            else if (dot < MeleeGeometry.FacingThreshold)
                check = "вне сектора, препятствия не проверялись";
            else if (closest == victim) check = "путь свободен";
            else check = "мешает препятствие";

            FixedString128Bytes result;
            if (victim == Entity.Null) result = "промах";
            else result = $"попадание по {victim.Index}:{victim.Version}, путь свободен";
            UnityEngine.Debug.Log($"{header} closest={closest.Index}:{closest.Version} distance={distance} м angle={angle} ({check}) — {result}");
        }
#endif
    }
}
