using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Visuals.Animation;
using Visuals.Instances;

namespace Visuals.Managers
{
    public sealed class ZombieVisualUpdater
    {
        private readonly CitizenAnimationController _animationController;

        public ZombieVisualUpdater(
            CitizenAnimationController animationController)
        {
            _animationController = animationController;
        }

        public void Update(
            EntityManager entityManager,
            Entity entity,
            CitizenVisualInstance visual,
            KnockdownTarget bodyState)
        {
            float3 currentPosition =
                entityManager.GetComponentData<LocalTransform>(entity).Position;

            // Keep the position sample current for the first AI frame after release.
            bool isMoving = IsMoving(visual, currentPosition);
            Vector2 direction = default;
            if (entityManager.HasComponent<CharacterMotion>(entity))
            {
                var motion = entityManager.GetComponentData<CharacterMotion>(entity);
                isMoving = motion.Moved;
                if (motion.Combat && isMoving)
                    direction = motion.LocalDirection;
            }

            _animationController.UpdateZombieAnimation(
                visual,
                bodyState.State,
                bodyState.LyingPose,
                isMoving,
                direction);

            UpdateAttack(entityManager, entity, visual, bodyState.State);
        }

        private void UpdateAttack(
            EntityManager entityManager,
            Entity entity,
            CitizenVisualInstance visual,
            BodyState bodyState)
        {
            if (!entityManager.HasComponent<ZombieAttack>(entity))
                return;

            var attack = entityManager.GetComponentData<ZombieAttack>(entity);

            if (bodyState != BodyState.Standing)
            {
                if (attack.Manual || attack.State != ZombieAttackState.None ||
                    visual.UpperBodyAttackStarted ||
                    visual.UpperBodyAttackFinishing ||
                    visual.UpperBodyAttackRequested)
                {
                    _animationController.CancelUpperBodyAttack(visual);

                    attack.ClearManual();
                    attack.State = ZombieAttackState.None;
                    attack.AttackType = 0;
                    attack.HitPending = 0;
                    attack.HitApplied = 0;
                    attack.HitTarget = Entity.Null;
                    attack.HitDistanceSq = 0f;
                    attack.CooldownRemaining = attack.AttackCooldown;

                    entityManager.SetComponentData(entity, attack);
                }

                return;
            }
            
            if (attack.State == ZombieAttackState.Starting)
            {
                var startStatus = _animationController.UpdateZombieAttackStart(
                    visual,
                    attack.AttackType, attack.Manual);

                if (startStatus == CitizenAnimatorDriver.AttackStartStatus.Waiting)
                {
                    if (attack.Manual && !attack.ManualDirectionLocked && visual.UpperBodyAttackRequested)
                    {
                        attack.ManualDirectionLocked = true;
                        attack.WindowSequence = visual.AttackEvents ? visual.AttackEvents.AttackSequence : 0;
                        entityManager.SetComponentData(entity, attack);
                    }
                    return;
                }

                if (startStatus == CitizenAnimatorDriver.AttackStartStatus.Unavailable)
                {
                    CancelUnavailableAttack(entityManager, entity, attack, visual);
                    return;
                }

                attack.State = ZombieAttackState.Attacking;
                if (!attack.Manual)
                {
                    entityManager.SetComponentData(entity, attack);
                    return;
                }
            }
            if (attack.State == ZombieAttackState.Attacking)
            {
                if (visual == null || visual.Animator == null)
                {
                    CancelUnavailableAttack(entityManager, entity, attack, visual);
                    return;
                }

                if (!attack.Manual && attack.HitApplied == 0 &&
                    _animationController.IsZombieAttackHitTime(visual))
                {
                    attack.HitPending = 1;
                    attack.HitDistanceSq = float.MaxValue;
                    var targetEntity = attack.HitTarget;
                    if (!attack.Manual && entityManager.Exists(targetEntity) &&
                        !entityManager.HasComponent<InsideBuilding>(targetEntity) &&
                        entityManager.HasComponent<LocalTransform>(targetEntity))
                    {
                        attack.HitOrigin = entityManager.GetComponentData<LocalTransform>(entity).Position;
                        var destination = entityManager.GetComponentData<LocalTransform>(targetEntity).Position;
                        attack.HitOffset = destination.xz - attack.HitOrigin.xz;
                        attack.HitDistanceSq = math.lengthsq(attack.HitOffset);
                    }
                }

                if (!_animationController.UpdateZombieAttack(visual))
                {
                    entityManager.SetComponentData(entity, attack);
                    return;
                }

                attack.State = ZombieAttackState.None;
                attack.AttackType = 0;
                // Оставляем ожидающий hit для ZombieAttackDamageSystem:
                // визуальный слой обновляется после ECS-систем в этом кадре.
                if (attack.HitPending == 0)
                {
                    attack.ClearManual();
                    attack.HitTarget = Entity.Null;
                    attack.HitDistanceSq = 0f;
                }
                attack.HitApplied = 0;
                attack.CooldownRemaining = attack.AttackCooldown;

                entityManager.SetComponentData(entity, attack);
            }
        }

        public void HandleMissingVisual(
            EntityManager entityManager,
            Entity entity)
        {
            if (!entityManager.HasComponent<ZombieAttack>(entity))
                return;

            ZombieAttack attack = entityManager.GetComponentData<ZombieAttack>(entity);
            if (attack.State == ZombieAttackState.None)
                return;

            CancelUnavailableAttack(entityManager, entity, attack, null);
        }

        private void CancelUnavailableAttack(
            EntityManager entityManager,
            Entity entity,
            ZombieAttack attack,
            CitizenVisualInstance visual)
        {
            _animationController.CancelUpperBodyAttack(visual);
            if (attack.Manual) attack.HitPending = 0;
            attack.State = ZombieAttackState.None;
            attack.AttackType = 0;
            attack.CooldownRemaining = attack.AttackCooldown;
            if (attack.HitPending == 0)
            {
                attack.ClearManual();
                attack.HitTarget = Entity.Null;
                attack.HitDistanceSq = 0f;
            }
            entityManager.SetComponentData(entity, attack);
        }

        private bool IsMoving(
            CitizenVisualInstance visual,
            float3 currentPosition)
        {
            if (!visual.HasPreviousEntityPosition)
            {
                visual.LastEntityPosition = currentPosition;
                visual.HasPreviousEntityPosition = true;
                return false;
            }

            float distanceSq = math.distancesq(
                currentPosition,
                visual.LastEntityPosition);

            visual.LastEntityPosition = currentPosition;

            return distanceSq > 0.000001f;
        }
    }
}
