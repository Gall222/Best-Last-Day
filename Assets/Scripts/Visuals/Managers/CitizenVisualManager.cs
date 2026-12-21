using System.Collections.Generic;
using Components;
using Settings;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using Visuals.Animation;
using Visuals.Factory;
using Visuals.Instances;
using Visuals.Skin;

namespace Visuals.Managers
{
    public class CitizenVisualManager : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] private CitizenSpawnSettings settings;
        [SerializeField] private AnimationVariantSettings animationVariantSettings;

        [Header("Visuals")] [SerializeField] private UnityEngine.Transform visualsRoot;

        private EntityManager _entityManager;
        private EntityQuery _citizenQuery;

        private readonly Dictionary<Entity, CitizenVisualInstance> _visuals = new();
        private readonly HashSet<Entity> _activeEntities = new();
        private readonly List<Entity> _entitiesToRemove = new();
        private readonly Dictionary<Entity, CitizenVisualInstance> _pendingVisuals = new();

        private CitizenSkinController _skinController;
        private CitizenEntityVisualUpdater _entityVisualUpdater;

        private CitizenVisualFactory _visualFactory;

        private bool _initialized;

        private void Start()
        {
            Initialize();
        }

        private void Initialize()
        {
            if (settings == null ||
                animationVariantSettings == null ||
                visualsRoot == null)
            {
                Debug.LogError(
                    "CitizenVisualManager: Settings, AnimationVariantSettings или VisualsRoot не назначен!",
                    this
                );

                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;

            if (world == null || !world.IsCreated)
            {
                Debug.LogError(
                    "CitizenVisualManager: ECS World не найден!",
                    this
                );

                return;
            }

            _entityManager = world.EntityManager;

            _citizenQuery = _entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<CitizenAppearance>(),
                ComponentType.ReadOnly<CitizenStateComponent>(),
                ComponentType.ReadOnly<KnockdownTarget>(),
                ComponentType.ReadOnly<LocalTransform>()
            );

            _visualFactory = new CitizenVisualFactory(
                settings,
                visualsRoot
            );

            _skinController = new CitizenSkinController();

            var animationController = new CitizenAnimationController(
                animationVariantSettings
            );

            _entityVisualUpdater = new CitizenEntityVisualUpdater(
                _skinController,
                animationController);

            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized)
                return;

            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            _activeEntities.Clear();

            using var entities =
                _citizenQuery.ToEntityArray(Allocator.Temp);

            foreach (Entity entity in entities)
            {
                _activeEntities.Add(entity);

                if (_entityManager.HasComponent<InsideBuilding>(entity))
                {
                    // Keep both registered and pending models. No animation events while indoors.
                    if (_visuals.TryGetValue(entity, out var model) || _pendingVisuals.TryGetValue(entity, out model))
                    {
                        if (model.GameObject != null && model.GameObject.activeSelf)
                        {
                            model.GameObject.SetActive(false);
                            model.HiddenIndoors = true;
                        }
                    }
                    continue;
                }

                UpdateCitizen(entity);
            }

            RemoveUnusedVisuals();
        }


        private void UpdateCitizen(Entity entity)
        {
            var appearance =
                _entityManager.GetComponentData<CitizenAppearance>(entity);

            if (!_visuals.TryGetValue(entity, out CitizenVisualInstance visual))
            {
                if (_pendingVisuals.TryGetValue(entity, out visual))
                {
                    _pendingVisuals.Remove(entity);
                }
                else
                {
                    visual = _visualFactory.Create(entity, appearance.VariantId);

                    if (visual == null)
                    {
                        _entityVisualUpdater.UpdateWithoutVisual(
                            _entityManager,
                            entity);
                        return;
                    }
                }

                _skinController.Initialize(visual);
                _visuals.Add(entity, visual);
            }

            if (visual.HiddenIndoors)
            {
                visual.HiddenIndoors = false;
                visual.HasPreviousEntityPosition = false;
                visual.LastAnimationState = visual.LastBodyAnimationState = -1;
                visual.GameObject.SetActive(true);
            }

            _entityVisualUpdater.Update(
                _entityManager,
                entity,
                visual);
        }

        private void RemoveUnusedVisuals()
        {
            _entitiesToRemove.Clear();

            foreach (var pair in _visuals)
            {
                if (_activeEntities.Contains(pair.Key))
                    continue;

                if (!pair.Value.IsExternal && pair.Value.GameObject != null)
                    Destroy(pair.Value.GameObject);

                _entitiesToRemove.Add(pair.Key);
            }

            foreach (Entity entity in _entitiesToRemove)
                _visuals.Remove(entity);
        }

        private void OnDestroy()
        {
            foreach (var visual in _visuals.Values)
            {
                if (!visual.IsExternal && visual.GameObject != null)
                    Destroy(visual.GameObject);
            }

            _visuals.Clear();

            _initialized = false;
        }

        [ContextMenu("Test Skin Death")]
        private void TestSkinDeath()
        {
            foreach (var pair in _visuals)
            {
                _skinController.SetDeathAmount(pair.Value, 1f);
                Debug.Log("TestSkinDeath");
                break;
            }
        }

        [ContextMenu("Reset Skin")]
        private void TestSkinReset()
        {
            foreach (var pair in _visuals)
            {
                _skinController.ResetDeathAmount(pair.Value);
                Debug.Log("TestSkinReset");
                break;
            }
        }
        

        public bool RegisterExistingVisual(Entity entity, GameObject gameObject)
        {
            if (gameObject == null ||
                _visuals.ContainsKey(entity) ||
                _pendingVisuals.ContainsKey(entity))
                return false;

            Animator animator = gameObject.GetComponentInChildren<Animator>(true);

            var visual = new CitizenVisualInstance
            {
                GameObject = gameObject,
                Transform = gameObject.transform,
                Animator = animator,
                ZombieAnimationEvents =
                    ZombieAnimationEventReceiver.GetOrAdd(animator),
                SkinRenderer = gameObject.GetComponentInChildren<SkinnedMeshRenderer>(true),
                IsExternal = true
            };

            _pendingVisuals.Add(entity, visual);

            return true;
        }

    }
}
