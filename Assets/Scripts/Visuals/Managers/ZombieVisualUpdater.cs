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

            bool isMoving = IsMoving(visual, currentPosition);

            _animationController.UpdateZombieAnimation(
                visual,
                bodyState.State,
                bodyState.LyingPose,
                isMoving);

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
                if (attack.State != ZombieAttackState.None ||
                    visual.UpperBodyAttackStarted ||
                    visual.UpperBodyAttackFinishing ||
                    visual.UpperBodyAttackRequested)
                {
                    _animationController.CancelUpperBodyAttack(visual);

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
                    attack.AttackType);

                if (startStatus == CitizenAnimatorDriver.AttackStartStatus.Waiting)
                    return;

                if (startStatus == CitizenAnimatorDriver.AttackStartStatus.Unavailable)
                {
                    CancelUnavailableAttack(entityManager, entity, attack, visual);
                    return;
                }

                attack.State = ZombieAttackState.Attacking;
                entityManager.SetComponentData(entity, attack);
            }
            else if (attack.State == ZombieAttackState.Attacking)
            {
                if (visual == null || visual.Animator == null)
                {
                    CancelUnavailableAttack(entityManager, entity, attack, visual);
                    return;
                }

                if (attack.HitApplied == 0 &&
                    _animationController.IsZombieAttackHitTime(visual))
                {
                    attack.HitPending = 1;
                    attack.HitTarget = Entity.Null;
                    attack.HitDistanceSq = float.MaxValue;

                    if (entityManager.HasComponent<ZombieTarget>(entity))
                    {
                        Entity targetEntity = entityManager
                            .GetComponentData<ZombieTarget>(entity)
                            .Target;

                        if (targetEntity != Entity.Null &&
                            entityManager.Exists(targetEntity) &&
                            !entityManager.HasComponent<InsideBuilding>(targetEntity) &&
                            entityManager.HasComponent<LocalTransform>(
                                targetEntity
                            ))
                        {
                            float3 zombiePosition = entityManager
                                .GetComponentData<LocalTransform>(entity)
                                .Position;
                            float3 targetPosition = entityManager
                                .GetComponentData<LocalTransform>(targetEntity)
                                .Position;

                            attack.HitTarget = targetEntity;
                            attack.HitOrigin = zombiePosition;
                            attack.HitOffset = targetPosition.xz - zombiePosition.xz;
                            attack.HitDistanceSq = math.distancesq(
                                zombiePosition.xz,
                                targetPosition.xz
                            );
                        }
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
            attack.State = ZombieAttackState.None;
            attack.AttackType = 0;
            attack.CooldownRemaining = attack.AttackCooldown;
            if (attack.HitPending == 0)
            {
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
