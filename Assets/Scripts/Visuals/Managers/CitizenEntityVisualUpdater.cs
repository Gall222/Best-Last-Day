
using Components;
using Unity.Entities;
using Unity.Transforms;
using Visuals.Animation;
using Visuals.Instances;
using Visuals.Skin;
using Visuals.Transform;

namespace Visuals.Managers
{
    public sealed class CitizenEntityVisualUpdater
    {
        private readonly CitizenAnimationController _animations;
        private readonly CitizenSkinController _skinController;
        private readonly CitizenTransformController _transformController;
        private readonly CitizenVisualUpdater _citizenVisualUpdater;
        private readonly ZombieVisualUpdater _zombieVisualUpdater;
        private readonly CitizenKnockdownAnimationReporter _knockdownReporter;

        public CitizenEntityVisualUpdater(
            CitizenSkinController skinController,
            CitizenAnimationController animationController)
        {
            _skinController = skinController;
            _animations = animationController;
            
            _transformController = new CitizenTransformController();
            _citizenVisualUpdater = new CitizenVisualUpdater(animationController);
            _zombieVisualUpdater = new ZombieVisualUpdater(animationController);
            _knockdownReporter =
                new CitizenKnockdownAnimationReporter(animationController);
        }

        public void Update(
            EntityManager entityManager,
            Entity entity,
            CitizenVisualInstance visual)
        {
            var transform =
                entityManager.GetComponentData<LocalTransform>(entity);

            var state =
                entityManager.GetComponentData<CitizenStateComponent>(entity);

            var bodyState =
                entityManager.GetComponentData<KnockdownTarget>(entity);

            _transformController.UpdateTransform(visual, transform);

            if ((state.Value == CitizenState.Dead || bodyState.State != BodyState.Standing) && visual.AttackEvents)
                visual.AttackEvents.Interrupt();

            bool fighting = state.Value == CitizenState.Fighting && bodyState.State == BodyState.Standing;
            if (visual.UpperBodyAttackType != 0 &&
                (state.Value == CitizenState.Dead ||
                 (!fighting && visual.UpperBodyAttackType == CitizenAnimatorDriver.HumanHand)))
                _animations.CancelUpperBodyAttack(visual);

            bool zombie = entityManager.HasComponent<ZombieTag>(entity);
            bool direct = !zombie && bodyState.State == BodyState.Standing && state.Value != CitizenState.Dead &&
                entityManager.HasComponent<CharacterMotion>(entity);
            var motion = direct ? entityManager.GetComponentData<CharacterMotion>(entity) : default;
            bool aiming = motion.Aiming && UnityEngine.Application.isFocused;
            CitizenAnimatorDriver.SetAiming(visual, aiming);
            if (zombie)
            {
                _zombieVisualUpdater.Update(
                    entityManager,
                    entity,
                    visual,
                    bodyState);
            }
            else
            {
                var visualState = state.Value;
                bool showTerrified = false;
                if (fighting && entityManager.HasComponent<CitizenMelee>(entity))
                {
                    var swing = entityManager.GetComponentData<CitizenMelee>(entity);
                    visualState = swing.Moving != 0 ? CitizenState.Walking : CitizenState.Idle;
                    if (swing.Phase == MeleePhase.Starting || swing.Phase == MeleePhase.Playing)
                    {
                        _animations.UpdateHandAttack(visual, ref swing, aiming);
                        entityManager.SetComponentData(entity, swing);
                    }
                    else if (visual.UpperBodyAttackType == CitizenAnimatorDriver.HumanHand)
                        _animations.CancelUpperBodyAttack(visual);
                }
                if ((visualState == CitizenState.Panic || visualState == CitizenState.Walking) &&
                    entityManager.HasComponent<CitizenNavigation>(entity))
                {
                    var navigation = entityManager.GetComponentData<CitizenNavigation>(entity);
                    showTerrified = visualState == CitizenState.Panic && navigation.ShowTerrified != 0;
                    if (visualState == CitizenState.Walking && navigation.Recovery.ShowIdle != 0)
                        visualState = CitizenState.Idle;
                }
                if (state.Value == CitizenState.Idle && bodyState.State == BodyState.Standing &&
                    entityManager.HasComponent<LocalObstacleAvoidance>(entity))
                {
                    var local = entityManager.GetComponentData<LocalObstacleAvoidance>(entity);
                    if (local.MovementContext == (byte)MovementContext.Shelter && local.ShelterMoving != 0)
                        visualState = CitizenState.Panic; // Existing SlowRun clip, visual only.
                }
                var locomotion = CitizenAnimationState.None;
                UnityEngine.Vector2 direction = default;
                if (direct)
                {
                    if (motion.Combat) direction = motion.LocalDirection;
                    if (!fighting)
                        locomotion = !motion.Moved ? CitizenAnimationState.Idle :
                            motion.Running ? CitizenAnimationState.SlowRun : CitizenAnimationState.Walking;
                }
                _citizenVisualUpdater.Update(visual, visualState, bodyState, showTerrified, locomotion, direction);
            }

            _knockdownReporter.Update(
                entityManager,
                entity,
                visual,
                state.Value,
                bodyState);

            float deathAmount = 0f;

            if (entityManager.HasComponent<CitizenDeathProgress>(entity))
            {
                deathAmount = entityManager
                    .GetComponentData<CitizenDeathProgress>(entity)
                    .Amount;
            }

            _skinController.UpdateDeathAmount(visual, deathAmount);
        }

        public void UpdateWithoutVisual(
            EntityManager entityManager,
            Entity entity)
        {
            if (entityManager.HasComponent<CitizenMelee>(entity))
            {
                var swing = entityManager.GetComponentData<CitizenMelee>(entity);
                if (swing.Phase == MeleePhase.Starting || swing.Phase == MeleePhase.Playing)
                {
                    swing.Phase = MeleePhase.Finished;
                    entityManager.SetComponentData(entity, swing);
                }
                return;
            }
            if (!entityManager.HasComponent<ZombieTag>(entity) ||
                !entityManager.HasComponent<KnockdownTarget>(entity))
                return;

            _zombieVisualUpdater.HandleMissingVisual(
                entityManager,
                entity);
        }
    }
}
