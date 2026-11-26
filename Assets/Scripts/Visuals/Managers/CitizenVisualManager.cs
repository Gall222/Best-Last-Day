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
using Visuals.Transform;

namespace Visuals.Managers
{
    public class CitizenVisualManager : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] private CitizenSpawnSettings settings;

        [Header("Visuals")]
        [SerializeField] private UnityEngine.Transform visualsRoot;

        private EntityManager _entityManager;
        private EntityQuery _citizenQuery;

        private readonly Dictionary<Entity, CitizenVisualInstance> _visuals = new();
        private readonly HashSet<Entity> _activeEntities = new();
        private readonly List<Entity> _entitiesToRemove = new();
        
        private CitizenVisualFactory _visualFactory;
        private CitizenSkinController _skinController;
        private CitizenAnimationController _animationController;
        private CitizenTransformController _transformController;
        
        private CitizenKnockdownAnimationReporter _knockdownAnimationReporter;
        
        private bool _initialized;

        private void Start()
        {
            Initialize();
        }

        private void Initialize()
        {
            if (settings == null || visualsRoot == null)
            {
                Debug.LogError(
                    "CitizenVisualManager: Settings или VisualsRoot не назначен!",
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
            _animationController = new CitizenAnimationController();
            _knockdownAnimationReporter =
                new CitizenKnockdownAnimationReporter(_animationController);
            _transformController = new CitizenTransformController();
            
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

                UpdateCitizen(entity);
            }

            RemoveUnusedVisuals();
        }

        private void UpdateCitizen(Entity entity)
        {
            var appearance =
                _entityManager.GetComponentData<CitizenAppearance>(entity);

            var transform =
                _entityManager.GetComponentData<LocalTransform>(entity);

            var state =
                _entityManager.GetComponentData<CitizenStateComponent>(entity);
            
            var bodyState =
                _entityManager.GetComponentData<KnockdownTarget>(entity);

            if (!_visuals.TryGetValue(entity, out CitizenVisualInstance visual))
            {
                visual = _visualFactory.Create(entity, appearance.VariantId);

                if (visual == null)
                    return;

                _skinController.Initialize(visual);

                _visuals.Add(entity, visual);
            }

            _transformController.UpdateTransform(visual, transform);
            _animationController.UpdateAnimation(
                visual,
                state.Value,
                bodyState.State,
                bodyState.LyingPose
            );
            
            _knockdownAnimationReporter.Update(
                _entityManager,
                entity,
                visual,
                state.Value,
                bodyState
            );

            float deathAmount = 0f;

            if (_entityManager.HasComponent<CitizenDeathProgress>(entity))
            {
                deathAmount = _entityManager
                    .GetComponentData<CitizenDeathProgress>(entity)
                    .Amount;
            }

            _skinController.UpdateDeathAmount(visual, deathAmount);
        }
        
        private void RemoveUnusedVisuals()
        {
            _entitiesToRemove.Clear();

            foreach (var pair in _visuals)
            {
                if (_activeEntities.Contains(pair.Key))
                    continue;

                if (pair.Value.GameObject != null)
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
                if (visual.GameObject != null)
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
    }
}
