
using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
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

            UpdateAttack(entityManager, entity, visual);
        }

        private void UpdateAttack(
            EntityManager entityManager,
            Entity entity,
            CitizenVisualInstance visual)
        {
            if (!entityManager.HasComponent<ZombieAttack>(entity))
                return;

            var attack = entityManager.GetComponentData<ZombieAttack>(entity);

            if (attack.State == ZombieAttackState.Starting)
            {
                _animationController.PlayZombieAttack(
                    visual,
                    attack.AttackType);

                attack.State = ZombieAttackState.Attacking;
                entityManager.SetComponentData(entity, attack);
            }
            else if (attack.State == ZombieAttackState.Attacking)
            {
                if (attack.HitApplied == 0 &&
                    _animationController.IsZombieAttackHitTime(visual))
                {
                    attack.HitPending = 1;
                }

                if (!_animationController.UpdateZombieAttack(visual))
                {
                    entityManager.SetComponentData(entity, attack);
                    return;
                }

                attack.State = ZombieAttackState.None;
                attack.AttackType = 0;
                attack.HitPending = 0;
                attack.HitApplied = 0;

                entityManager.SetComponentData(entity, attack);
            }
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
