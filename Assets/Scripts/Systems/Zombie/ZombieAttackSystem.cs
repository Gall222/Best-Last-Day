using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(InfectedTargetSystem))]
    [UpdateAfter(typeof(Systems.Knockdown.KnockdownStateSystem))]
    public partial struct ZombieAttackSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var inputs = SystemAPI.GetComponentLookup<CharacterInput>();
            SystemAPI.TryGetSingleton<LocalPlayer>(out var player);

            var stateLookup =
                SystemAPI.GetComponentLookup<CitizenStateComponent>(true);

            var transformLookup =
                SystemAPI.GetComponentLookup<LocalTransform>(true);

            bool hasWorld = SystemAPI.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics);
            var sight = hasWorld
                ? new LineOfSight(physics.CollisionWorld, SystemAPI.GetComponentLookup<SightTransparent>(true),
                    SystemAPI.GetComponentLookup<LocalTransform>(true), SystemAPI.GetComponentLookup<CharacterBody>(true))
                : default;

            foreach (var (attack, target, transform, knockdown, entity)
                     in SystemAPI.Query<
                             RefRW<ZombieAttack>,
                             RefRO<InfectedTarget>,
                             RefRO<LocalTransform>,
                             RefRO<KnockdownTarget>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>()
                         .WithEntityAccess())
            {
                bool owned = CharacterControl.Owned(controls, entity);
                if (!owned && knockdown.ValueRO.State != BodyState.Standing)
                    continue;

                ref ZombieAttack attackData = ref attack.ValueRW;

                attackData.CooldownRemaining = math.max(
                    0f,
                    attackData.CooldownRemaining - deltaTime
                );

                // Не начинаем новую атаку, пока текущая не завершена.
                if (owned || attackData.Manual)
                {
                    CharacterInput input = default;
                    if (owned && controls[entity].PlayerId == player.PlayerId &&
                        inputs.TryGetComponent(entity, out input) && input.AttackRequested)
                    {
                        var consumed = input;
                        consumed.AttackRequested = false;
                        inputs[entity] = consumed;
                    }

                    UpdateManual(ref attackData, input, math.forward(transform.ValueRO.Rotation),
                        knockdown.ValueRO.State == BodyState.Standing);
                    continue;
                }
                if (attackData.State != ZombieAttackState.None)
                    continue;

                // Сначала завершаем hit-событие предыдущей атаки.
                if (attackData.HitPending != 0)
                    continue;

                if (attackData.CooldownRemaining > 0f || target.ValueRO.PursuitSuspended != 0)
                    continue;

                Entity targetEntity = target.ValueRO.Target;
                var entrance = target.ValueRO.KnownEntrance;
                if (entrance != Entity.Null)
                {
                    if (hasWorld && SystemAPI.GetComponent<Door>(entrance).State == DoorState.Closed &&
                        EntranceAccess.CanStrike(physics.CollisionWorld, SystemAPI.GetComponent<BuildingEntrance>(entrance),
                            transform.ValueRO.Position, math.forward(transform.ValueRO.Rotation), attackData.AttackRange,
                            Movement.MovementCapsule.FromBody(SystemAPI.GetComponent<CharacterBody>(entity), transform.ValueRO.Scale)))
                        StartSwing(ref attackData, entrance, door: true);
                    continue;
                }

                if (targetEntity == Entity.Null || SystemAPI.HasComponent<InsideBuilding>(targetEntity) ||
                    !stateLookup.HasComponent(targetEntity) ||
                    !transformLookup.HasComponent(targetEntity))
                    continue;

                if (stateLookup[targetEntity].Value == CitizenState.Dead)
                    continue;

                float distanceSq = math.distancesq(
                    transform.ValueRO.Position.xz,
                    transformLookup[targetEntity].Position.xz
                );

                if (distanceSq > attackData.AttackRange *
                    attackData.AttackRange)
                    continue;

                float3 directionToTarget =
                    transformLookup[targetEntity].Position -
                    transform.ValueRO.Position;

                directionToTarget.y = 0f;

                if (math.lengthsq(directionToTarget) < 0.0001f)
                    continue;

                directionToTarget = math.normalize(directionToTarget);

                float3 forward = math.forward(transform.ValueRO.Rotation);

                float dot = math.dot(forward, directionToTarget);

                // Ждём, пока зомби повернётся достаточно близко к цели.
                if (dot < 0.95f || !sight.Visible(entity, targetEntity))
                    continue;
                
                StartSwing(ref attackData, targetEntity);
            }
        }

        private static void UpdateManual(ref ZombieAttack attack, in CharacterInput input, float3 facing, bool standing)
        {
            // Preserve an inherited AI attack and any swing already sent to the Animator.
            if (attack.ManualDirectionLocked || attack.HitPending != 0 ||
                (!attack.Manual && attack.State != ZombieAttackState.None))
                return;

            if (!attack.Manual && (!input.AttackRequested || attack.CooldownRemaining > 0f))
                return;

            float3 direction = input.AimDirection(attack.AttackRange);
            float alignment = math.dot(facing, direction);
            if (!standing || alignment < MeleeGeometry.FacingThreshold)
            {
                attack.ClearManual();
                attack.State = ZombieAttackState.None;
                attack.AttackType = 0;
                return;
            }

            bool ready = MeleeGeometry.CaughtUp(facing, attack.ManualDirection, alignment);
            attack.ManualDirection = direction;
            if (ready)
                StartSwing(ref attack, Entity.Null);
            else
                attack.State = ZombieAttackState.None;
        }

        private static void StartSwing(ref ZombieAttack attackData, Entity recipient, bool door = false)
        {
            attackData.HitApplied = 0;
            attackData.HitTarget = recipient;
            attackData.DoorStrike = door;
            attackData.WindowSequence = 0;
            attackData.AttackId = 0;
            attackData.State = ZombieAttackState.Starting;
            attackData.AttackType = 100;
        }
    }
}
