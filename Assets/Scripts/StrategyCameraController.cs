using Components;
using Systems;
using Unity.Entities;
using Unity.Transforms;
using Unity.Physics;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class StrategyCameraController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField, Min(0f)] private float moveSpeed = 15f;
    [SerializeField, Min(1f)] private float boostMultiplier = 2.5f;
    [SerializeField, Min(0f)] private float rotationSpeed = 90f;

    [Header("View")]
    [SerializeField, Range(1f, 90f)] private float cameraPitch = 55f;
    [SerializeField] private float initialYaw;
    [SerializeField, Min(0.1f)] private float initialDistance = 25f;
    [SerializeField, Min(0.1f)] private float minDistance = 5f;
    [SerializeField, Min(0.1f)] private float maxDistance = 80f;
    [SerializeField, Min(0f)] private float zoomStep = 3f;

    [Header("Smoothing (seconds)")]
    [SerializeField, Min(0f)] private float movementSmoothTime = 0.15f;
    [SerializeField, Min(0f)] private float zoomSmoothTime = 0.2f;
    [SerializeField, Min(0f)] private float rotationSmoothTime = 0.12f;

    [Header("Territory (X, Z)")]
    [SerializeField] private Vector2 initialFocusPoint;
    [SerializeField] private Vector2 minBoundsXZ = new Vector2(-50f, -50f);
    [SerializeField] private Vector2 maxBoundsXZ = new Vector2(50f, 50f);
    [SerializeField] private float groundHeight;

    [SerializeField] private ThirdPersonOrbit thirdPerson = new();
    public bool InThirdPerson => _subject != Entity.Null;
    internal Entity ControlledCharacter => _subject;

    private World _world;
    private Entity _subject;
    private EntityQuery _physics;
    private Camera _camera;
    private Vector3 _lastPosition;
    private bool _isCitizen;
    private bool _focused = true, _cursorVisible;
    private CursorLockMode _cursorLock;
    private float _strategyNearClip;
    private const float OrbitNearClip = .1f;
    private InputAction _walk, _look, _sprint, _attack, _aim;
    public bool IsAiming { get; private set; }
    private InputActionMap _cameraMap;
    private InputActionMap _playerMap;
    private InputAction _move, _rotate, _zoom, _boost;
    private bool _restorePlayer;
    private Vector2 _focus, _targetFocus, _focusVelocity;
    private float _distance, _targetDistance, _zoomVelocity;
    private float _yaw, _targetYaw, _yawVelocity;

    private void OnEnable()
    {
        var actions = InputSystem.actions;
        _cameraMap = actions?.FindActionMap("StrategyCamera");
        _playerMap = actions?.FindActionMap("Player");
        _camera = GetComponent<Camera>();
        _walk = _playerMap?.FindAction("Move", true);
        _look = _playerMap?.FindAction("Look", true);
        _sprint = _playerMap?.FindAction("Sprint", true);
        _attack = _playerMap?.FindAction("Attack", true);
        _aim = _playerMap?.FindAction("Aim", true);
        _move = _cameraMap?.FindAction("Move");
        _rotate = _cameraMap?.FindAction("Rotate");
        _zoom = _cameraMap?.FindAction("Zoom");
        _boost = _cameraMap?.FindAction("Boost");
        if (_playerMap == null || _move == null || _rotate == null || _zoom == null || _boost == null)
        {
            Debug.LogError("Check Player and StrategyCamera actions in the project-wide Input Actions.", this);
            _cameraMap = null;
            enabled = false;
            return;
        }

        // The project-wide asset starts with all maps enabled. Leave UI independent.
        _restorePlayer = _playerMap.enabled;
        _playerMap.Disable();
        _cameraMap.Enable();

        ValidateSettings();
        GetComponent<Camera>().orthographic = false;
        _focus = _targetFocus = initialFocusPoint;
        _yaw = _targetYaw = initialYaw;
        _distance = _targetDistance = initialDistance;
        _focusVelocity = Vector2.zero;
        _yawVelocity = _zoomVelocity = 0f;
        ApplyPose();
    }

    private void OnDisable()
    {
        if (_cameraMap == null) return;
        if (InThirdPerson) ExitThirdPerson();
        _cameraMap.Disable();
        if (_restorePlayer) _playerMap.Enable();
        _cameraMap = null;
    }

    private void OnApplicationFocus(bool focused)
    {
        _focused = focused;
        if (!InThirdPerson) return;
        if (!focused) ClearCommand();
        else LockCursor();
    }

    private static void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void ClearCommand()
    {
        IsAiming = false;
        if (_world is { IsCreated: true } && _world.EntityManager.HasComponent<CharacterInput>(_subject))
            _world.EntityManager.SetComponentData(_subject, default(CharacterInput));
    }

    private void ExitThirdPerson()
    {
        ClearCommand();
        if (_world is { IsCreated: true }) _physics.Dispose();
        _world = null;
        _subject = Entity.Null;
        _playerMap.Disable();
        _cameraMap.Enable();
        if (_camera) _camera.nearClipPlane = _strategyNearClip;
        Cursor.lockState = _cursorLock;
        Cursor.visible = _cursorVisible;
        _focus = _targetFocus = ClampFocus(new Vector2(_lastPosition.x, _lastPosition.z));
        _focusVelocity = Vector2.zero;
        _targetDistance = _distance;
        _targetYaw = _yaw;
        _yawVelocity = _zoomVelocity = 0;
        ApplyPose();
    }

    // Update reads input before simulation. LateUpdate also observes transitions
    // committed during this frame, including death and destruction.
    private CharacterControlSystem SyncMode()
    {
        var world = World.DefaultGameObjectInjectionWorld;
        var system = world is { IsCreated: true } ? world.GetExistingSystemManaged<CharacterControlSystem>() : null;
        var subject = system?.LocalCharacter ?? Entity.Null;
        if (InThirdPerson && _world is { IsCreated: true } &&
            _world.EntityManager.HasComponent<LocalTransform>(_subject))
            _lastPosition = _world.EntityManager.GetComponentData<LocalTransform>(_subject).Position;
        if (subject != Entity.Null && (!world.EntityManager.HasComponent<LocalTransform>(subject) ||
            !world.EntityManager.HasComponent<CharacterBody>(subject) ||
            !world.EntityManager.HasComponent<CharacterInput>(subject) ||
            system.Available(subject, out _) != CharacterControlSystem.Action.Release))
            subject = Entity.Null;
        if (InThirdPerson && (_world != world || _subject != subject)) ExitThirdPerson();
        if (subject == Entity.Null) return null;
        if (!InThirdPerson)
        {
            _world = world;
            _subject = subject;
            _isCitizen = world.EntityManager.HasComponent<Citizen>(subject);
            _lastPosition = world.EntityManager.GetComponentData<LocalTransform>(subject).Position;
            _physics = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PhysicsWorldSingleton>());
            thirdPerson.Begin(new Vector3(_focus.x, groundHeight, _focus.y), _yaw, cameraPitch, _distance);
            // Keep the swept near plane smaller than the character capsule at a wall.
            _strategyNearClip = _camera.nearClipPlane;
            _camera.nearClipPlane = Mathf.Min(_strategyNearClip, OrbitNearClip);
            _cameraMap.Disable();
            _playerMap.Enable();
            _cursorLock = Cursor.lockState;
            _cursorVisible = Cursor.visible;
            if (_focused) LockCursor();
        }
        return system;
    }

    private void ReadCommand(CharacterControlSystem system)
    {
        if (!_focused) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            ClearCommand();
            system.Request(_world.EntityManager.GetComponentData<CharacterControl>(_subject).PlayerId,
                _subject, CharacterControlSystem.Action.Release);
            return;
        }
        if (Cursor.lockState != CursorLockMode.Locked) LockCursor();
        var input = _world.EntityManager.GetComponentData<CharacterInput>(_subject);
        input.AimHeld = _aim.IsPressed() &&
            _world.EntityManager.GetComponentData<KnockdownTarget>(_subject).State == BodyState.Standing;
        input.Direction = thirdPerson.Direction(_walk.ReadValue<Vector2>(), _look.ReadValue<Vector2>(),
            WheelTicks(Mouse.current?.scroll.y.ReadValue() ?? 0f), input.AimHeld, out var heading);
        input.Sprint = _isCitizen && (_sprint.IsPressed() || Keyboard.current?.rightShiftKey.isPressed == true);
        input.AttackRequested = input.AimHeld && (_attack.WasPressedThisFrame() || _attack.IsPressed());
        if (input.AimHeld)
        {
            var ray = _camera.ViewportPointToRay(new Vector3(.5f, .5f));
            // Measure the resolved shoulder offset in the displayed frame, then rotate it
            // with this input sample. The camera transform receives the new yaw in LateUpdate.
            var displayedForward = Vector3.ProjectOnPlane(ray.direction, Vector3.up).normalized;
            input.AimForward = heading;
            input.AimOffset = Vector3.Dot(ray.origin - _lastPosition, Vector3.Cross(Vector3.up, displayedForward));
        }
        _world.EntityManager.SetComponentData(_subject, input);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        var system = SyncMode();
        if (system != null)
        {
            ReadCommand(system);
            return;
        }
        Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
        Vector3 direction = Quaternion.Euler(0f, _yaw, 0f) * new Vector3(input.x, 0f, input.y);
        float speed = moveSpeed * (_distance / initialDistance) * (_boost.IsPressed() ? boostMultiplier : 1f);
        _targetFocus = ClampFocus(_targetFocus + new Vector2(direction.x, direction.z) * (speed * dt));
        _targetYaw = Mathf.Repeat(_targetYaw + _rotate.ReadValue<float>() * rotationSpeed * dt, 360f);

        // Scroll is the accumulated delta for this input update, not a rate.
        float ticks = _zoom.ReadValue<float>();
        if (ticks != 0f && StrategyInfoPanel.BlocksPointer()) return;
        _targetDistance = Mathf.Clamp(_targetDistance - WheelTicks(ticks) * zoomStep, minDistance, maxDistance);
    }

    private static float WheelTicks(float ticks)
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        const float WindowsWheelDelta = 120f;
        if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange)
            ticks /= WindowsWheelDelta;
#endif
        return ticks;
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        if (SyncMode() != null)
        {
            if (_physics.TryGetSingleton<PhysicsWorldSingleton>(out var physics) && physics.NumBodies > 0)
            {
                IsAiming = _focused && _world.EntityManager.GetComponentData<CharacterInput>(_subject).AimHeld &&
                    _world.EntityManager.GetComponentData<CharacterMotion>(_subject).Aiming;
                var pose = thirdPerson.Evaluate(_world.EntityManager.GetComponentData<LocalTransform>(_subject),
                    _world.EntityManager.GetComponentData<CharacterBody>(_subject), dt, _camera, physics.CollisionWorld, _subject, IsAiming);
                transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
            return;
        }
        _focus = ClampFocus(Vector2.SmoothDamp(_focus, _targetFocus, ref _focusVelocity,
            movementSmoothTime, Mathf.Infinity, dt));
        _distance = Mathf.Clamp(Mathf.SmoothDamp(_distance, _targetDistance, ref _zoomVelocity,
            zoomSmoothTime, Mathf.Infinity, dt), minDistance, maxDistance);
        _yaw = Mathf.Repeat(Mathf.SmoothDampAngle(_yaw, _targetYaw, ref _yawVelocity,
            rotationSmoothTime, Mathf.Infinity, dt), 360f);
        ApplyPose();
    }

    private void ApplyPose()
    {
        var rotation = Quaternion.Euler(cameraPitch, _yaw, 0f);
        var center = new Vector3(_focus.x, groundHeight, _focus.y);
        transform.SetPositionAndRotation(center - rotation * Vector3.forward * _distance, rotation);
    }

    private Vector2 ClampFocus(Vector2 point) => Vector2.Max(minBoundsXZ, Vector2.Min(maxBoundsXZ, point));

    private void OnValidate() => ValidateSettings();

    private void ValidateSettings()
    {
        thirdPerson.Validate();
        moveSpeed = Mathf.Max(0f, moveSpeed);
        boostMultiplier = Mathf.Max(1f, boostMultiplier);
        rotationSpeed = Mathf.Max(0f, rotationSpeed);
        cameraPitch = Mathf.Clamp(cameraPitch, 1f, 90f);
        initialYaw = Mathf.Repeat(initialYaw, 360f);
        minDistance = Mathf.Max(0.1f, minDistance);
        maxDistance = Mathf.Max(minDistance, maxDistance);
        initialDistance = Mathf.Clamp(initialDistance, minDistance, maxDistance);
        zoomStep = Mathf.Max(0f, zoomStep);
        movementSmoothTime = Mathf.Max(0f, movementSmoothTime);
        rotationSmoothTime = Mathf.Max(0f, rotationSmoothTime);
        zoomSmoothTime = Mathf.Max(0f, zoomSmoothTime);
        var min = Vector2.Min(minBoundsXZ, maxBoundsXZ);
        maxBoundsXZ = Vector2.Max(minBoundsXZ, maxBoundsXZ);
        minBoundsXZ = min;
        initialFocusPoint = ClampFocus(initialFocusPoint);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        var previous = Gizmos.color;
        Gizmos.color = Color.cyan;
        var center = (minBoundsXZ + maxBoundsXZ) * 0.5f;
        var size = maxBoundsXZ - minBoundsXZ;
        Gizmos.DrawWireCube(new Vector3(center.x, groundHeight, center.y), new Vector3(size.x, 0f, size.y));
        Gizmos.color = previous;
    }
#endif
}
