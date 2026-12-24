
using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackSystem))]
    [UpdateAfter(typeof(InfectedMovementSystem))]
    [UpdateAfter(typeof(Systems.Navigation.CitizenNavigationSystem))]
    public partial struct ZombieAttackDamageSystem : ISystem
    {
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
                ulong sequence = attackData.WindowSequence;
                if (manual)
                {
                    // Contact geometry and obstacles were evaluated on the synchronized pose pair.
                    // Revalidate both participants here without re-testing range on a later frame.
                    bool locked = attackData.ManualDirectionLocked;
                    bool finished = attackData.State == ZombieAttackState.None;
                    if (finished) attackData.ClearManual();
                    if (sequence == 0 || !locked || (!finished && attackData.AttackType != 100) ||
                        !teams.TryGetComponent(entity, out var team) || team.Value != Team.Infection ||
                        SystemAPI.GetComponent<KnockdownTarget>(entity).State != BodyState.Standing ||
                        SystemAPI.GetComponent<InfectedHealth>(entity).Current <= 0f ||
                        !stateLookup.TryGetComponent(entity, out var attacker) || attacker.Value == CitizenState.Dead ||
                        targetEntity == entity || !teams.TryGetComponent(targetEntity, out var targetTeam) ||
                        targetTeam.Value != Team.Survivors || SystemAPI.HasComponent<InsideBuilding>(targetEntity) ||
                        SystemAPI.HasComponent<ZombieTag>(targetEntity) ||
                        !healthLookup.TryGetComponent(targetEntity, out var life) || life.Current <= 0f ||
                        !stateLookup.TryGetComponent(targetEntity, out var status) || status.Value == CitizenState.Dead)
                        continue;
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
#if UNITY_EDITOR
                if (manual && attackData.TraceHit)
                    LogApplied(entity, targetEntity, sequence, attackData.HitWindowIndex, attackData.HitGroup, health.Current);
#endif
                // Detection has already run. Deliver this successful hit on its next update.
                if (attackData.Damage > 0f && health.Current > 0f)
                    attackData.KnockdownVictim = targetEntity;
            }
        }
#if UNITY_EDITOR
        private static void LogApplied(Entity actor, Entity victim, ulong sequence, int window, int group, float health) =>
            UnityEngine.Debug.Log($"[Melee] {actor.Index}:{actor.Version} seq={sequence} window={window} group={group} victim={victim.Index}:{victim.Version} health={health}");
#endif
    }
}
