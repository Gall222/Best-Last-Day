using System.Collections.Generic;
using Components;
using Settings;
using Systems;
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

        private void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            foreach (var visual in _visuals.Values)
                if (visual.LastAiming == true)
                    CitizenAnimatorDriver.SetAiming(visual, false);
        }
        private World _visualWorld;
        private EntityQuery _citizenQuery;

        private readonly Dictionary<Entity, CitizenVisualInstance> _visuals = new();
        private readonly HashSet<Entity> _activeEntities = new();
        private readonly List<Entity> _entitiesToRemove = new();
        private readonly Dictionary<Entity, CitizenVisualInstance> _pendingVisuals = new();

        private CitizenSkinController _skinController;
        private CitizenEntityVisualUpdater _entityVisualUpdater;

        private CitizenVisualFactory _visualFactory;

        private bool _initialized;
        private readonly List<(Entity Entity, CitizenVisualInstance Visual)> _attacks = new();
        private readonly List<MeleeSweep> _sweeps = new();
        private MeleeHitDetectionSystem _contacts;
        private bool _sampleBodies;
#if UNITY_EDITOR
        private enum TrajectoryView { Off, Controlled, HierarchySelection }
        private enum BodyView { Off, Controlled, HierarchySelection, All }
        [SerializeField] private TrajectoryView attackTrajectories;
        [SerializeField] private BodyView combatBodyGizmos;
        private AttackAnimationEventReceiver _preview;

        private AttackAnimationEventReceiver _contactActor;
        private MeleeContact _contact;
        private MeleeSweep _segment;
        private float _showUntil;

        private bool Controlled(Entity entity) =>
            _entityManager.HasComponent<CharacterControl>(entity) &&
            _entityManager.GetComponentData<CharacterControl>(entity).PlayerId != 0;

        private static bool Selected(CitizenVisualInstance visual) =>
            UnityEditor.Selection.activeTransform is UnityEngine.Transform selected &&
            selected.IsChildOf(visual.Transform);

        private static void DrawCapsule(Vector3 bottom, Vector3 top, float radius)
        {
            Gizmos.DrawWireSphere(bottom, radius);
            Gizmos.DrawWireSphere(top, radius);
            if (bottom == top) return;
            var rotation = Quaternion.FromToRotation(Vector3.up, top - bottom);
            for (int i = 0; i < 8; i++)
            {
                var offset = rotation * (Quaternion.Euler(0, i * 45, 0) * Vector3.forward) * radius;
                Gizmos.DrawLine(bottom + offset, top + offset);
            }
        }

        private void DrawCombatBodies()
        {
            if (!_initialized || !_visualWorld.IsCreated) return;
            Color saved = Gizmos.color;
            Gizmos.color = Color.cyan;
            foreach (var (entity, visual) in _visuals)
            {
                if (!Visible(visual) || !_entityManager.Exists(entity) ||
                    (combatBodyGizmos == BodyView.Controlled && !Controlled(entity)) ||
                    (combatBodyGizmos == BodyView.HierarchySelection && !Selected(visual)) ||
                    _entityManager.HasComponent<InsideBuilding>(entity) ||
                    !_entityManager.HasComponent<LocalTransform>(entity) ||
                    !_entityManager.HasComponent<KnockdownTarget>(entity) ||
                    !_entityManager.HasComponent<CharacterBody>(entity) ||
                    !_entityManager.HasComponent<CharacterTeam>(entity) ||
                    _entityManager.GetComponentData<CharacterTeam>(entity).Value == Team.None ||
                    !_entityManager.HasComponent<CitizenStateComponent>(entity) ||
                    _entityManager.GetComponentData<CitizenStateComponent>(entity).Value == CitizenState.Dead)
                    continue;

                var root = _entityManager.GetComponentData<LocalTransform>(entity);
                var posture = _entityManager.GetComponentData<KnockdownTarget>(entity);
                var body = new MeleeBody(_entityManager.GetComponentData<CharacterBody>(entity), posture, root);
                DrawCapsule(body.Bottom, body.Top, body.Radius);
                Vector3 upper = (Vector3)body.Top + Vector3.up * body.Radius;
                const float markerRadius = 0.025f;
                Gizmos.DrawSphere((Vector3)body.Bottom - Vector3.up * body.Radius, markerRadius);
                Gizmos.DrawSphere(upper, markerRadius);
                if (combatBodyGizmos != BodyView.All)
                    UnityEditor.Handles.Label(upper, $"H {body.Height:0.###} m   R {body.Radius:0.###} m   {posture.State}");
            }
            Gizmos.color = saved;
        }

        private void OnDrawGizmos()
        {
            if (combatBodyGizmos != BodyView.Off && Camera.current && Camera.current.cameraType == CameraType.SceneView)
                DrawCombatBodies();

            if (attackTrajectories != TrajectoryView.Off && _preview && _preview.isActiveAndEnabled)
            {
                _preview.DrawTrajectory();
                if (_preview != _contactActor || _segment.Sequence != _preview.AttackSequence ||
                    Time.unscaledTime > _showUntil) return;
                Color saved = Gizmos.color;
                Gizmos.color = Color.magenta;
                DrawCapsule(_contact.Bottom, _contact.Top, _contact.BodyRadius);
                Gizmos.color = Color.white;
                Gizmos.DrawLine(_segment.Start, _contact.Center);
                Gizmos.DrawSphere(_contact.Point, 0.035f);
                Gizmos.color = saved;
            }
        }
#endif

        private void LateUpdate()
        {
            // Animator has evaluated the blended pose and dispatched this frame's events.
            if (!_initialized || !_visualWorld.IsCreated) return;
            foreach (var (actor, visual) in _attacks)
            {
                var receiver = visual.AttackEvents;
                if (!receiver) continue;
                bool draw = false;
#if UNITY_EDITOR
                draw = receiver == _preview;
#endif
                receiver.CapturePose(draw);
                if (visual.HitMode != AttackHitMode.HitWindows || !visual.AttackProfile) continue;
                _sweeps.Clear();
                var windows = visual.AttackProfile.windows;
                for (int i = 0; i < windows.Count; i++)
                {
                    if (!receiver.TryGetSample(i, out var s) || s.AttackSequence != receiver.AttackSequence ||
                        windows[i] == null || windows[i].maxTargets < 1) continue;
                    _sweeps.Add(new MeleeSweep { Sequence = s.AttackSequence, Window = s.WindowIndex,
                        Group = windows[i].hitGroup, Start = s.Previous, End = s.Current, Radius = s.Radius,
                        From = s.From, To = s.To });
                }
                // A valid window can precede the next Update's Animator acknowledgement.
                if (_sweeps.Count == 0 && !visual.UpperBodyAttackStarted) continue;
                bool trace = false;
#if UNITY_EDITOR
                trace = animationVariantSettings.logManualZombieHits;
#endif
                _contacts.Resolve(actor, receiver.AttackSequence, _sweeps, trace, out var contact, out var segment);
#if UNITY_EDITOR
                if (draw && segment.Sequence != 0)
                {
                    _contactActor = receiver;
                    _contact = contact;
                    _segment = segment;
                    _showUntil = Time.unscaledTime + 0.75f;
                }
#endif
            }
            _attacks.Clear();
        }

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

            _visualWorld = world;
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
            if (!_initialized || !_visualWorld.IsCreated)
                return;

#if UNITY_EDITOR
            _preview = null;
#endif
            _sampleBodies = false;
            _attacks.Clear();
            UpdateVisuals();
            if (_sampleBodies)
            {
                _contacts ??= _visualWorld.GetOrCreateSystemManaged<MeleeHitDetectionSystem>();
                _contacts.Update();
            }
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

            var receiver = visual.AttackEvents;
            if (receiver == null) return;
            if (receiver.IsSampling)
            {
                _attacks.Add((entity, visual));
                _sampleBodies |= visual.HitMode == AttackHitMode.HitWindows;
            }
#if UNITY_EDITOR
            if ((attackTrajectories == TrajectoryView.Controlled && Controlled(entity)) ||
                (attackTrajectories == TrajectoryView.HierarchySelection && Selected(visual)))
                _preview = receiver;
#endif
        }

        private static bool Visible(CitizenVisualInstance visual) =>
            !visual.HiddenIndoors && visual.Transform != null && visual.GameObject.activeInHierarchy &&
            (visual.SkinRenderer == null || (visual.SkinRenderer.enabled &&
                !visual.SkinRenderer.forceRenderingOff && visual.SkinRenderer.gameObject.activeInHierarchy));

        internal bool TryGetVisibleTransform(World world, Entity entity, out UnityEngine.Transform root)
        {
            root = null;
            if (!_initialized || world != _visualWorld || !world.IsCreated ||
                !_visuals.TryGetValue(entity, out var visual) || !Visible(visual) ||
                !_entityManager.Exists(entity) || _entityManager.HasComponent<InsideBuilding>(entity))
                return false;
            root = visual.Transform;
            return true;
        }

        internal IEnumerable<(Entity entity, UnityEngine.Transform root)> VisibleCharacters(World world)
        {
            foreach (var entity in _visuals.Keys)
                if (TryGetVisibleTransform(world, entity, out var root))
                    yield return (entity, root);
        }

        internal Entity PickCharacter(World world, Ray ray, float limit, Entity viewer = default)
        {
            if (!_initialized || world != _visualWorld || !world.IsCreated) return Entity.Null;
            Entity nearest = Entity.Null;
            bool aiming = viewer != Entity.Null;
            var reader = new SelectionInfoReader(world);
            foreach (var pair in _visuals)
            {
                var visual = pair.Value;
                if (pair.Key == viewer || !Visible(visual)) continue;
                if (!CharacterPickVolume.TryGet(_entityManager, pair.Key, out var volume, aiming)) continue;
                float distance = volume.Distance(ray, limit);
                if (distance >= limit || (aiming && !HealthRings.Alive(reader, pair.Key))) continue;
                limit = distance;
                nearest = pair.Key;
            }
            return nearest;
        }

        private void RemoveUnusedVisuals()
        {
            _entitiesToRemove.Clear();

            foreach (var pair in _visuals)
            {
                if (_activeEntities.Contains(pair.Key))
                    continue;

                if (pair.Value.AttackEvents) pair.Value.AttackEvents.ResetBinding();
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
                if (visual.AttackEvents) visual.AttackEvents.ResetBinding();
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
                AttackEvents =
                    AttackAnimationEventReceiver.GetOrAdd(animator),
                SkinRenderer = gameObject.GetComponentInChildren<SkinnedMeshRenderer>(true),
                IsExternal = true
            };

            _pendingVisuals.Add(entity, visual);

            return true;
        }

    }
}
