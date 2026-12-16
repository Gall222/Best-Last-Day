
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

            if (entityManager.HasComponent<ZombieTag>(entity))
            {
                _zombieVisualUpdater.Update(
                    entityManager,
                    entity,
                    visual,
                    bodyState);
            }
            else
            {
                _citizenVisualUpdater.Update(
                    visual,
                    state.Value,
                    bodyState,
                    state.Value == CitizenState.Panic && entityManager.HasComponent<CitizenPanicProgress>(entity) &&
                    entityManager.GetComponentData<CitizenPanicProgress>(entity).ShowTerrified != 0);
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
            if (!entityManager.HasComponent<ZombieTag>(entity) ||
                !entityManager.HasComponent<KnockdownTarget>(entity))
                return;

            _zombieVisualUpdater.HandleMissingVisual(
                entityManager,
                entity);
        }
    }
}
