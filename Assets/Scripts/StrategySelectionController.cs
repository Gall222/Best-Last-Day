using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Unity.Transforms;
using Visuals;
using Visuals.Managers;
using Ray = UnityEngine.Ray;
using Material = UnityEngine.Material;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera), typeof(StrategyCameraController))]
public sealed class StrategySelectionController : MonoBehaviour
{
    [SerializeField] private CitizenVisualManager visuals;

    [Header("Selection marker")]
    [SerializeField, Range(8, 128)] private int ringSegments = 40;
    [SerializeField, Min(0.001f)] private float lineWidth = 0.06f;
    [Tooltip("Минимальная мировая высота покрытия под индикатором до добавления Ground Offset.")]
    [SerializeField] private float minimumGroundY = 0.25f;
    [Tooltip("Минимальная высота покрытия у входов в мировых координатах. Учитывает приподнятые тротуары LilHouses.")]
    [SerializeField] private float entranceSurfaceY = 0.84f;
    [SerializeField, Min(0f)] private float groundOffset = 0.04f;
    [SerializeField, Min(0f)] private float buildingPadding = 0.15f;
    [SerializeField, ColorUsage(false)] private Color selectionColor = Color.cyan;

    [SerializeField] private HealthRings healthRings = new();
    private const float AimSearchInterval = .1f;
    private float _nextAimSearch;
    private int _usedRings;

    private const float DragThreshold = 6f;
    private readonly List<Entity> _selected = new();
    private readonly List<LineRenderer> _rings = new();
    private Vector3[] _circle;
    private ReadOnlyCollection<Entity> _view;
    private World _gestureWorld;
    private Vector2 _start;
    private bool _dragging, _group;

    public ReadOnlyCollection<Entity> SelectedEntities => _view ??= _selected.AsReadOnly();
    public Entity SelectedEntity => _selected.Count == 0 ? Entity.Null : _selected[0];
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
        _line = CreateLine();
    }

    private LineRenderer CreateLine()
    {
        var line = new GameObject("Selection marker").AddComponent<LineRenderer>();
        line.sharedMaterial = _material;
        line.useWorldSpace = false;
        line.loop = true;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    private void OnEnable()
    {
        CombatIncidentStream.DamageDelivered += healthRings.Damaged;
        var ui = InputSystem.actions?.FindActionMap("UI");
        _point = ui?.FindAction("Point");
        _click = ui?.FindAction("Click");
        if (_point == null || _click == null)
            Debug.LogError("Missing project-wide UI/Point or UI/Click action.", this);
        _geometryDirty = true;
    }

    private void OnDisable()
    {
        CombatIncidentStream.DamageDelivered -= healthRings.Damaged;
        healthRings.Reset();
        _nextAimSearch = 0f;
        CancelGesture();
        HideMarkers();
    }

    private void OnDestroy()
    {
        if (_queryWorld is { IsCreated: true }) _physicsQuery.Dispose();
        if (_line) Destroy(_line.gameObject);
        foreach (var ring in _rings)
            if (ring) Destroy(ring.gameObject);
        if (_material) Destroy(_material);
    }

    private void OnValidate()
    {
        _circle = null;
        _geometryDirty = true;
    }

    // The caller supplies the owning world; Entity indices alone can coincide across worlds.
    public bool InThirdPerson => _strategy && _strategy.InThirdPerson;
    internal bool TopDown => _strategy && _strategy.TopDown;
    internal bool ShowReticle => _strategy && _strategy.ShowReticle;
    internal string InteractionHint { get; private set; }
    private Unity.Collections.FixedString128Bytes _hintBuilding;
    private string _entranceHint;
    public bool IsAiming => _strategy && _strategy.IsAiming;

    public bool TrySelect(World world, Entity entity)
    {
        if (InThirdPerson || world == null || !world.IsCreated || world != World.DefaultGameObjectInjectionWorld ||
            entity == Entity.Null) return false;
        var em = world.EntityManager;
        if (!em.Exists(entity) || (!em.HasComponent<Building>(entity) &&
            !(em.HasComponent<CitizenAppearance>(entity) && em.HasComponent<CitizenStateComponent>(entity))))
            return false;
        if (SelectedWorld == world && SelectedEntity == entity && !_group) return true;
        _selected.Clear();
        _selected.Add(entity);
        Publish(world, false);
        return true;
    }

    public void ClearSelection()
    {
        if (_selected.Count == 0) return;
        _selected.Clear();
        Publish(null, false);
    }

    private void Publish(World world, bool group)
    {
        SelectedWorld = _selected.Count > 0 ? world : null;
        _group = group && _selected.Count > 0;
        HideMarkers();
        _geometryDirty = true;
        SelectionChanged?.Invoke(SelectedEntity);
    }

    private void ValidateSelection(World world)
    {
        if (_selected.Count == 0) return;
        if (world == null || !world.IsCreated || world != SelectedWorld) { ClearSelection(); return; }
        var em = world.EntityManager;
        if (!_group)
        {
            if (!em.Exists(SelectedEntity)) ClearSelection();
            return;
        }

        int kept = 0;
        for (int i = 0; i < _selected.Count; i++)
        {
            var e = _selected[i];
            if (em.Exists(e) && StrategyBoxPicker.LiveAlly(em, e)) _selected[kept++] = e;
        }
        if (kept == _selected.Count) return;
        _selected.RemoveRange(kept, _selected.Count - kept);
        Publish(world, true);
    }

    private void LateUpdate()
    {
        InteractionHint = null;
        var world = World.DefaultGameObjectInjectionWorld;
        ValidateSelection(world);
        if (world == null || !world.IsCreated)
        {
            CancelGesture();
            healthRings.Reset();
            HideMarkers();
            return;
        }
        if (!InThirdPerson && _strategy.isActiveAndEnabled && _camera.isActiveAndEnabled &&
            _point != null && _point.enabled && _click != null && _click.enabled && Mouse.current is { } mouse)
            HandlePointer(world, mouse);
        else CancelGesture();

        if (!_line) return;
        bool building = !InThirdPerson && SelectedEntity != Entity.Null &&
            world.EntityManager.HasComponent<Building>(SelectedEntity);
        _line.enabled = building ? UpdateBuilding() : TopDown && DrawInteraction(world);
        var viewer = _strategy.ControlledCharacter;
        healthRings.SetSubject(world, viewer);
        float now = Time.unscaledTime;
        var aimed = AimTarget(world, viewer, now);
        healthRings.Collect(aimed, !InThirdPerson && !building ? _selected : null, now);
        UpdateRings(world);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) CancelGesture();
    }

    private void CancelGesture()
    {
        if (_dragging) StrategyInfoPanel.ShowBox(null);
        _gestureWorld = null;
        _dragging = false;
    }

    internal static bool OverUI(Mouse mouse) => StrategyInfoPanel.BlocksSelection() ||
        (EventSystem.current && EventSystem.current.IsPointerOverGameObject(mouse.deviceId));

    private void HandlePointer(World world, Mouse mouse)
    {
        var button = mouse.leftButton;
        bool pressed = button.wasPressedThisFrame && _click.WasPressedThisFrame();
        bool released = button.wasReleasedThisFrame;
        if (!pressed && _gestureWorld == null) return;
        ProcessPointer(world, _point.ReadValue<Vector2>(), pressed, button.isPressed, released,
            (pressed || released) && OverUI(mouse));
    }

    private void ProcessPointer(World world, Vector2 pixel, bool pressed, bool held, bool released, bool overUI)
    {
        if (pressed)
        {
            CancelGesture();
            if (overUI) return;
            _start = pixel;
            if (_camera.pixelRect.Contains(_start)) _gestureWorld = world;
        }
        if (_gestureWorld == null) return;
        if (_gestureWorld != world || (!held && !released))
        {
            CancelGesture();
            return;
        }

        _dragging |= (pixel - _start).sqrMagnitude > DragThreshold * DragThreshold;
        if (!released)
        {
            if (_dragging) StrategyInfoPanel.ShowBox(StrategyBoxPicker.Bounds(_start, pixel));
            return;
        }

        bool box = _dragging;
        CancelGesture();
        if (overUI || !_camera.pixelRect.Contains(pixel)) return;
        if (box)
        {
            if (!TryPhysics(world, out var physics)) return;
            if (StrategyBoxPicker.Collect(world, _camera, visuals, physics, _start, pixel, _selected))
                Publish(world, _selected.Count > 1);
        }
        else
        {
            var ray = _camera.ScreenPointToRay(_start);
            float range = (_camera.farClipPlane - _camera.nearClipPlane) / Vector3.Dot(transform.forward, ray.direction);
            Pick(world, ray, range);
        }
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
        var hit = StrategyBoxPicker.FirstSolid(physics.CollisionWorld, ray, ref range);
        Entity result = hit != Entity.Null && em.HasComponent<Building>(hit) ? hit : Entity.Null;

        if (visuals)
        {
            var person = visuals.PickCharacter(world, ray, range);
            if (person != Entity.Null) result = person;
        }
        if (result == Entity.Null) ClearSelection();
        else TrySelect(world, result);
    }

    private Entity AimTarget(World world, Entity viewer, float now)
    {
        if (viewer == Entity.Null || !_strategy.IsAiming || !_camera.isActiveAndEnabled ||
            !visuals || !TryPhysics(world, out var physics))
        {
            _nextAimSearch = 0f;
            return Entity.Null;
        }

        var ray = _strategy.AimRay();
        float range = _camera.farClipPlane - _camera.nearClipPlane;
        StrategyBoxPicker.FirstSolid(physics.CollisionWorld, ray, ref range);
        if (now >= _nextAimSearch)
        {
            _nextAimSearch = now + AimSearchInterval;
            return visuals.PickCharacter(world, ray, range, viewer);
        }

        // Revalidate the previous candidate every frame, even between broad searches.
        Entity e = healthRings.Target;
        return e != Entity.Null && e != viewer && visuals.TryGetVisibleTransform(world, e, out _) &&
            HealthRings.Alive(new SelectionInfoReader(world), e) &&
            CharacterPickVolume.TryGet(world.EntityManager, e, out var volume, true) &&
            volume.Distance(ray, range) < range ? e : Entity.Null;
    }

    private void HideMarkers()
    {
        InteractionHint = null;
        if (_line) _line.enabled = false;
        HideUnusedRings(0);
    }

    private void HideUnusedRings(int used)
    {
        // Scene teardown can destroy marker objects before the camera is disabled.
        while (_usedRings > used)
        {
            var ring = _rings[--_usedRings];
            if (ring) ring.enabled = false;
        }
        _usedRings = used;
    }

    private Vector3 MarkerPosition(Vector3 position)
    {
        position.y = Mathf.Max(position.y, minimumGroundY) + groundOffset;
        return position;
    }

    private bool UpdateBuilding()
    {
        if (!_geometryDirty) return true;
        _line.startColor = _line.endColor = selectionColor;
        _line.widthMultiplier = lineWidth;
        if (!DrawBuilding()) return false;
        _geometryDirty = false;
        return true;
    }

    private void UpdateRings(World world)
    {
        int used = 0;
        var em = world.EntityManager;
        var reader = new SelectionInfoReader(world);
        foreach (var pair in healthRings.Opacity)
        {
            Entity e = pair.Key;
            if (!visuals || !visuals.TryGetVisibleTransform(world, e, out var root) ||
                !em.HasComponent<CharacterBody>(e) || !em.HasComponent<LocalTransform>(e)) continue;
            if (_circle == null)
            {
                _circle = new Vector3[ringSegments];
                for (int j = 0; j < ringSegments; j++)
                {
                    float angle = j * 2f * Mathf.PI / ringSegments;
                    _circle[j] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                }
            }
            if (used == _rings.Count) _rings.Add(CreateLine());
            else if (!_rings[used]) _rings[used] = CreateLine();
            var line = _rings[used++];
            float radius = em.GetComponentData<CharacterBody>(e).RingRadius *
                math.abs(em.GetComponentData<LocalTransform>(e).Scale);
            if (line.positionCount != ringSegments || line.GetPosition(0).x != radius)
            {
                line.positionCount = ringSegments;
                for (int j = 0; j < ringSegments; j++) line.SetPosition(j, _circle[j] * radius);
            }
            line.widthMultiplier = lineWidth;
            line.startColor = line.endColor = healthRings.Tint(reader, e, pair.Value);
            line.transform.SetPositionAndRotation(MarkerPosition(root.position), Quaternion.identity);
            line.enabled = true;
        }
        HideUnusedRings(used);
    }

    private bool DrawInteraction(World world)
    {
        var em = world.EntityManager;
        var actor = _strategy.ControlledCharacter;
        if (!_strategy.isActiveAndEnabled || !_camera.isActiveAndEnabled ||
            !em.HasComponent<InteractionTarget>(actor) || !em.HasComponent<CharacterInput>(actor) ||
            em.GetComponentData<CharacterInput>(actor).Interaction.Range <= 0 ||
            em.HasComponent<InsideBuilding>(actor)) return false;
        var focus = em.GetComponentData<InteractionTarget>(actor);
        if (focus.Kind != InteractionKind.Entrance || !em.HasComponent<BuildingEntrance>(focus.Object))
            return false;
        var door = em.GetComponentData<BuildingEntrance>(focus.Object);
        if (door.Available == 0 || !em.HasComponent<Building>(door.Building)) return false;

        var buildingName = em.GetComponentData<Building>(door.Building).Name;
        if (_entranceHint == null || !_hintBuilding.Equals(buildingName))
        {
            _hintBuilding = buildingName;
            _entranceHint = $"Проверить вход (F) · {buildingName}";
        }
        InteractionHint = focus.CheckedUntil > world.Time.ElapsedTime
            ? "Вход проверен · управление внутри пока недоступно"
            : _entranceHint;
        _geometryDirty = true; // Restore the selected building rectangle on return to RTS.
        _line.startColor = _line.endColor = selectionColor;
        _line.widthMultiplier = lineWidth;
        // The authored threshold can be below the visible pavement. Keep the
        // lower edge of the camera-facing line clear, even at shallow angles.
        Vector3 center = door.Position;
        center.y = Mathf.Max(Mathf.Max(center.y, minimumGroundY), entranceSurfaceY) + lineWidth * .5f;
        DrawRectangle(center, door.Rotation, new float2(door.Width, door.Depth) * .5f);
        return true;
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
        DrawRectangle(math.transform(pose, center), pose.rot, half);
        return true;
    }

    private void DrawRectangle(Vector3 center, Quaternion rotation, float2 half)
    {
        _line.transform.SetPositionAndRotation(MarkerPosition(center), rotation);
        _line.positionCount = 4;
        _line.SetPosition(0, new Vector3(-half.x, 0f, -half.y));
        _line.SetPosition(1, new Vector3(half.x, 0f, -half.y));
        _line.SetPosition(2, new Vector3(half.x, 0f, half.y));
        _line.SetPosition(3, new Vector3(-half.x, 0f, half.y));
    }
}
