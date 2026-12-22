using System;
using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Visuals;
using Visuals.Managers;
using Ray = UnityEngine.Ray;
using Material = UnityEngine.Material;
using Hit = Unity.Physics.RaycastHit;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera), typeof(StrategyCameraController))]
public sealed class StrategySelectionController : MonoBehaviour
{
    [SerializeField] private CitizenVisualManager visuals;

    [Header("Character selection volumes (metres)")]
    [SerializeField, Min(0.01f)] private float pickRadius = 0.35f;
    [SerializeField, Min(0.02f)] private float standingHeight = 1.8f;
    [SerializeField, Min(0.02f)] private float lyingLength = 1.8f;

    [Header("Selection marker")]
    [SerializeField, Min(0.01f)] private float characterRingRadius = 0.55f;
    [SerializeField, Range(8, 128)] private int ringSegments = 40;
    [SerializeField, Min(0.001f)] private float lineWidth = 0.06f;
    [Tooltip("Минимальная мировая высота покрытия под индикатором до добавления Ground Offset.")]
    [SerializeField] private float minimumGroundY = 0.25f;
    [SerializeField, Min(0f)] private float groundOffset = 0.04f;
    [SerializeField, Min(0f)] private float buildingPadding = 0.15f;
    [SerializeField, ColorUsage(false)] private Color selectionColor = Color.cyan;

    public Entity SelectedEntity { get; private set; }
    public World SelectedWorld { get; private set; }
    public event Action<Entity> SelectionChanged;

    private Camera _camera;
    private StrategyCameraController _strategy;
    private InputAction _point, _click;
    private LineRenderer _line;
    private Material _material;
    private bool _geometryDirty;
    private World _queryWorld;
    private EntityQuery _physicsQuery;

    private void Awake()
    {
        _camera = GetComponent<Camera>();
        _strategy = GetComponent<StrategyCameraController>();
        if (!visuals) visuals = FindAnyObjectByType<CitizenVisualManager>();
        if (!visuals) Debug.LogWarning("Assign CitizenVisualManager to enable character picking.", this);

        var shader = Resources.Load<Shader>("Materials/Shaders/StrategySelection");
        if (!shader)
        {
            Debug.LogError("Strategy selection shader not found.", this);
            return;
        }

        _material = new Material(shader);
        _line = new GameObject("Selection marker").AddComponent<LineRenderer>();
        _line.sharedMaterial = _material;
        _line.useWorldSpace = false;
        _line.loop = true;
        _line.shadowCastingMode = ShadowCastingMode.Off;
        _line.receiveShadows = false;
        _line.enabled = false;
    }

    private void OnEnable()
    {
        var ui = InputSystem.actions?.FindActionMap("UI");
        _point = ui?.FindAction("Point");
        _click = ui?.FindAction("Click");
        if (_point == null || _click == null)
            Debug.LogError("Missing project-wide UI/Point or UI/Click action.", this);
        _geometryDirty = true;
    }

    private void OnDisable()
    {
        if (_line) _line.enabled = false;
    }

    private void OnDestroy()
    {
        if (_queryWorld is { IsCreated: true }) _physicsQuery.Dispose();
        if (_line) Destroy(_line.gameObject);
        if (_material) Destroy(_material);
    }

    private void OnValidate()
    {
        standingHeight = Mathf.Max(standingHeight, 2f * pickRadius);
        lyingLength = Mathf.Max(lyingLength, 2f * pickRadius);
        _geometryDirty = true;
    }

    // The caller supplies the owning world; Entity indices alone can coincide across worlds.
    public bool TrySelect(World world, Entity entity)
    {
        if (world == null || !world.IsCreated || world != World.DefaultGameObjectInjectionWorld ||
            entity == Entity.Null) return false;
        var em = world.EntityManager;
        if (!em.Exists(entity) || (!em.HasComponent<Building>(entity) &&
            !(em.HasComponent<CitizenAppearance>(entity) && em.HasComponent<CitizenStateComponent>(entity))))
            return false;
        if (SelectedWorld == world && SelectedEntity == entity) return true;
        SelectedWorld = world;
        SelectedEntity = entity;
        _geometryDirty = true;
        SelectionChanged?.Invoke(entity);
        return true;
    }

    public void ClearSelection()
    {
        if (SelectedEntity == Entity.Null) return;
        SelectedEntity = Entity.Null;
        SelectedWorld = null;
        if (_line) _line.enabled = false;
        SelectionChanged?.Invoke(Entity.Null);
    }

    private void LateUpdate()
    {
        var world = World.DefaultGameObjectInjectionWorld;
        if (SelectedEntity != Entity.Null && (SelectedWorld != world || !SelectedWorld.IsCreated ||
            !SelectedWorld.EntityManager.Exists(SelectedEntity)))
            ClearSelection();

        // EventSystem.Update and the strategy camera's LateUpdate have already run.
        if (world != null && world.IsCreated && _strategy.isActiveAndEnabled && _camera.isActiveAndEnabled &&
            _point != null && _point.enabled && _click != null && _click.WasPressedThisFrame() &&
            Mouse.current is { } mouse && mouse.leftButton.wasPressedThisFrame &&
            !StrategyInfoPanel.BlocksSelection() &&
            (!EventSystem.current || !EventSystem.current.IsPointerOverGameObject(mouse.deviceId)))
        {
            var pixel = _point.ReadValue<Vector2>();
            if (_camera.pixelRect.Contains(pixel))
            {
                var ray = _camera.ScreenPointToRay(pixel);
                float range = (_camera.farClipPlane - _camera.nearClipPlane) / Vector3.Dot(transform.forward, ray.direction);
                Pick(world, ray, range);
            }
        }

        if (_line && SelectedEntity != Entity.Null) UpdateMarker();
    }

    internal bool TryPhysics(World world, out PhysicsWorldSingleton physics)
    {
        var em = world.EntityManager;
        if (_queryWorld != world)
        {
            if (_queryWorld is { IsCreated: true }) _physicsQuery.Dispose();
            _physicsQuery = em.CreateEntityQuery(ComponentType.ReadOnly<PhysicsWorldSingleton>());
            _queryWorld = world;
        }
        em.CompleteDependencyBeforeRO<PhysicsWorldSingleton>();
        return _physicsQuery.TryGetSingleton(out physics) && physics.NumBodies > 0 &&
               (physics.NumBodies > 1 || physics.CollisionWorld.Bodies[0].Collider.IsCreated);
    }

    private void Pick(World world, Ray ray, float range)
    {
        var em = world.EntityManager;
        if (!TryPhysics(world, out var physics)) return;
        var input = new RaycastInput { Start = ray.origin, End = ray.GetPoint(range), Filter = CollisionFilter.Default };
        var collector = new SolidHit { Closest = new ClosestHitCollector<Hit>(1f) };
        Entity result = Entity.Null;
        if (physics.CollisionWorld.CastRay(input, ref collector))
        {
            var hit = collector.Closest.ClosestHit;
            range *= hit.Fraction;
            if (em.HasComponent<Building>(hit.Entity)) result = hit.Entity;
        }

        if (visuals)
        {
            var volume = new CharacterPickVolume(pickRadius, standingHeight, lyingLength);
            var person = visuals.PickCharacter(world, ray, range, volume);
            if (person != Entity.Null) result = person;
        }
        if (result == Entity.Null) ClearSelection();
        else TrySelect(world, result);
    }

    private struct SolidHit : ICollector<Hit>
    {
        public ClosestHitCollector<Hit> Closest;
        public bool EarlyOutOnFirstHit => false;
        public float MaxFraction => Closest.MaxFraction;
        public int NumHits => Closest.NumHits;
        public bool AddHit(Hit hit) =>
            hit.Material.CollisionResponse != CollisionResponsePolicy.RaiseTriggerEvents &&
            hit.Fraction <= MaxFraction && Closest.AddHit(hit);
    }

    private Vector3 MarkerPosition(Vector3 position)
    {
        position.y = Mathf.Max(position.y, minimumGroundY) + groundOffset;
        return position;
    }

    private void UpdateMarker()
    {
        var em = SelectedWorld.EntityManager;
        if (_geometryDirty)
        {
            _line.enabled = false;
            _line.startColor = _line.endColor = selectionColor;
            _line.widthMultiplier = lineWidth;
            if (em.HasComponent<Building>(SelectedEntity))
            {
                if (!DrawBuilding()) return;
            }
            else
            {
                _line.positionCount = ringSegments;
                for (int i = 0; i < ringSegments; i++)
                {
                    float angle = i * 2f * Mathf.PI / ringSegments;
                    _line.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * characterRingRadius);
                }
            }
            _geometryDirty = false;
        }

        if (!em.HasComponent<Building>(SelectedEntity))
        {
            if (!visuals || !visuals.TryGetVisibleTransform(SelectedWorld, SelectedEntity, out var root))
            {
                _line.enabled = false;
                return;
            }
            _line.transform.SetPositionAndRotation(MarkerPosition(root.position), Quaternion.identity);
        }
        _line.enabled = true;
    }

    private bool DrawBuilding()
    {
        if (!TryPhysics(SelectedWorld, out var physics)) return false;
        int index = physics.GetRigidBodyIndex(SelectedEntity);
        if (index < 0) return false;
        var body = physics.CollisionWorld.Bodies[index];
        if (!body.Collider.IsCreated) return false;
        var pose = body.WorldFromBody;
        body.WorldFromBody = RigidTransform.identity;
        var bounds = body.CalculateAabb();
        var center = bounds.Center;
        center.y = bounds.Min.y;
        var half = bounds.Extents.xz * 0.5f + buildingPadding;
        _line.transform.SetPositionAndRotation(MarkerPosition(math.transform(pose, center)), pose.rot);
        _line.positionCount = 4;
        _line.SetPosition(0, new Vector3(-half.x, 0f, -half.y));
        _line.SetPosition(1, new Vector3(half.x, 0f, -half.y));
        _line.SetPosition(2, new Vector3(half.x, 0f, half.y));
        _line.SetPosition(3, new Vector3(-half.x, 0f, half.y));
        return true;
    }
}
