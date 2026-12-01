
using Settings;
using Unity.Entities;
using UnityEngine;
using Visuals.Animation;
using Visuals.Instances;
using Random = UnityEngine.Random;

namespace Visuals.Factory
{
    public sealed class CitizenVisualFactory
    {
        private readonly CitizenSpawnSettings _settings;
        private readonly UnityEngine.Transform _visualsRoot;

        public CitizenVisualFactory(
            CitizenSpawnSettings settings,
            UnityEngine.Transform visualsRoot)
        {
            _settings = settings;
            _visualsRoot = visualsRoot;
        }

        public CitizenVisualInstance Create(Entity entity, int variantId)
        {
            if (variantId < 0 || variantId >= _settings.prefabs.Count)
            {
                Debug.LogError(
                    $"CitizenVisualFactory: неправильный VariantId: {variantId}"
                );

                return null;
            }

            GameObject prefab = _settings.prefabs[variantId].prefab;

            if (prefab == null)
            {
                Debug.LogError(
                    $"CitizenVisualFactory: префаб {variantId} не назначен!"
                );

                return null;
            }

            GameObject gameObject = Object.Instantiate(
                prefab,
                _visualsRoot
            );

            Animator animator =
                gameObject.GetComponentInChildren<Animator>(true);

            ZombieAnimationEventReceiver animationEvents = null;

            if (animator == null)
            {
                Debug.LogError(
                    $"CitizenVisualFactory: у жителя {entity} не найден Animator!",
                    gameObject
                );
            }
            else
            {
                animator.speed = Random.Range(0.9f, 1.0f);

                animationEvents =
                    ZombieAnimationEventReceiver.GetOrAdd(animator);
            }

            return new CitizenVisualInstance
            {
                GameObject = gameObject,
                Transform = gameObject.transform,
                Animator = animator,
                ZombieAnimationEvents = animationEvents,
                SkinRenderer =
                    gameObject.GetComponentInChildren<SkinnedMeshRenderer>(true)
            };
        }
    }
}
