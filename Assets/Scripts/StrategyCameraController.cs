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

    private enum ManualView { ThirdPerson, TopDown }
    [Header("Manual Camera")]
    [SerializeField] private ManualView manualView = ManualView.TopDown;
    [Header("Top Down")]
    [SerializeField, Range(1, 89)] private float topDownPitch = 65;
    [SerializeField, Min(.1f)] private float topDownDistance = 12;
    [SerializeField, Min(.1f)] private float topDownMinDistance = 6;
    [SerializeField, Min(.1f)] private float topDownMaxDistance = 20;
    [SerializeField, Range(1, 179)] private float topDownFieldOfView = 45;
    [Header("Top Down Interaction")]
    [SerializeField, Min(0f)] private float interactionDistance = 2f;
    [SerializeField, Min(0f)] private float interactionSwitchMargin = .05f;

    private ManualView _activeView;
    private bool _blockPress, _returning;
    private float _strategyFov, _startFov, _transition;
    private Pose _returnPose;
    internal bool TopDown => InThirdPerson && _activeView == ManualView.TopDown;
    internal bool ShowReticle => TopDown ? _focused && !Cursor.visible : IsAiming;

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
    private InputAction _walk, _look, _sprint, _attack, _aim, _interact;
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
        _interact = _playerMap?.FindAction("Interact", true);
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
        if (_returning)
        {
            _returning = false;
            _camera.fieldOfView = _strategyFov;
            ApplyPose();
        }
        _cameraMap.Disable();
        if (_restorePlayer) _playerMap.Enable();
        _cameraMap = null;
    }

    private void OnApplicationFocus(bool focused)
    {
        _focused = focused;
        if (!InThirdPerson) return;
        if (!focused)
        {
            ClearCommand();
            _blockPress = true;
            if (TopDown) Cursor.visible = true;
        }
        else SetCursor();
    }

    private void SetCursor()
    {
        Cursor.lockState = TopDown ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = TopDown;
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
        _returning = TopDown || !Mathf.Approximately(_camera.fieldOfView, _strategyFov);
        _returnPose = new Pose(transform.position, transform.rotation);
        _startFov = _camera.fieldOfView;
        _transition = 0;
        if (_world is { IsCreated: true }) _physics.Dispose();
        _world = null;
        _subject = Entity.Null;
        _playerMap.Disable();
        _rotate.Disable();
        _cameraMap.Enable();
        if (_camera) _camera.nearClipPlane = _strategyNearClip;
        Cursor.lockState = _cursorLock;
        Cursor.visible = _cursorVisible;
        _focus = _targetFocus = ClampFocus(new Vector2(_lastPosition.x, _lastPosition.z));
        _focusVelocity = Vector2.zero;
        _targetDistance = _distance;
        _targetYaw = _yaw;
        _yawVelocity = _zoomVelocity = 0;
        if (!_returning) ApplyPose();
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
            if (!_returning) _strategyFov = _camera.fieldOfView;
            // Keep the swept near plane smaller than the character capsule at a wall.
            _strategyNearClip = _camera.nearClipPlane;
            _camera.nearClipPlane = Mathf.Min(_strategyNearClip, OrbitNearClip);
            _cameraMap.Disable();
            _playerMap.Enable();
            _cursorLock = Cursor.lockState;
            _cursorVisible = Cursor.visible;
            BeginView(true);
        }
        else if (_activeView != manualView) BeginView();
        return system;
    }

    private void BeginView(bool entering = false)
    {
        _activeView = manualView;
        ClearCommand();
        _rotate.Disable();
        _blockPress = _attack.IsPressed() || Mouse.current?.leftButton.isPressed == true;
        var heading = transform.eulerAngles.y;
        var elevation = Mathf.DeltaAngle(0, transform.eulerAngles.x);
        float range = entering && !_returning ? _distance : Vector3.Distance(transform.position, _lastPosition);
        var center = transform.position + transform.forward * range;
        _startFov = _camera.fieldOfView;
        _transition = 0;
        _returning = false;
        if (TopDown)
        {
            _rotate.Enable();
            thirdPerson.BeginTopDown(center, heading, elevation, range, topDownPitch, topDownDistance);
        }
        else thirdPerson.Begin(center, heading, elevation, range);
        if (_focused) SetCursor();
    }

    private float Transition(float dt)
    {
        _transition += dt;
        float duration = thirdPerson.TransitionDuration;
        return duration <= 0 ? 1 : Mathf.SmoothStep(0, 1, _transition / duration);
    }

    private void ReadTopDown(ref CharacterInput input, bool standing)
    {
        var mouse = Mouse.current;
        bool blocked = mouse == null || !_camera.pixelRect.Contains(mouse.position.ReadValue()) ||
            StrategySelectionController.OverUI(mouse) || StrategyInfoPanel.BlocksManualPointer(mouse.position.ReadValue());
        if (blocked && (_attack.IsPressed() || _attack.WasPressedThisFrame())) _blockPress = true;
        blocked |= _blockPress;
        Cursor.visible = blocked || !standing;
        float wheel = blocked ? 0 : WheelTicks(mouse.scroll.y.ReadValue());
        thirdPerson.RotateAndZoom(_rotate.ReadValue<float>() * rotationSpeed * Time.unscaledDeltaTime,
            wheel * zoomStep, topDownMinDistance, topDownMaxDistance);
        var move = Vector2.ClampMagnitude(_walk.ReadValue<Vector2>(), 1);
        input.Direction = Quaternion.Euler(0, transform.eulerAngles.y, 0) * new Vector3(move.x, 0, move.y);
        input.FreeAim = true;
        input.AimOffset = 0;
        input.AimHeld = standing && !blocked;
        if (!input.AimHeld) return;
        input.Interaction = new InteractionInput
        {
            Range = interactionDistance,
            SwitchMargin = interactionSwitchMargin,
            Pressed = _interact.WasPressedThisFrame()
        };
        var ray = AimRay();
        if (!_physics.TryGetSingleton<PhysicsWorldSingleton>(out var physics) || physics.NumBodies == 0 ||
            !TryCursorHeading(ray, physics.CollisionWorld, ref input.Interaction, out var direction))
        {
            input.AimHeld = false;
            return;
        }
        input.AimForward = direction;
    }

    internal UnityEngine.Ray AimRay() => TopDown && Mouse.current != null
        ? _camera.ScreenPointToRay(Mouse.current.position.ReadValue())
        : _camera.ViewportPointToRay(new Vector3(.5f, .5f));

    private bool TryCursorHeading(UnityEngine.Ray ray, in CollisionWorld collision,
        ref InteractionInput interaction, out Vector3 direction)
    {
        direction = default;
        float limit = _camera.farClipPlane - _camera.nearClipPlane;
        // Ignore the projection of our own body, including the head above the feet.
        bool overSelf = Visuals.CharacterPickVolume.TryGet(_world.EntityManager, _subject, out var body, true) &&
            body.Distance(ray, limit) < limit;
        var floor = new UnityEngine.Plane(Vector3.up, _lastPosition);
        if (!floor.Raycast(ray, out float distance) || distance > limit) return false;
        // Stop at a wall before the ground plane. Never snap to a target.
        StrategyBoxPicker.FirstSolid(collision, ray, ref distance);
        var point = ray.GetPoint(distance);
        interaction.Point = point;
        interaction.HasPoint = true;
        if (overSelf) return false;
        direction = Vector3.ProjectOnPlane(point - _lastPosition, Vector3.up).normalized;
        return direction != Vector3.zero;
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
        var input = _world.EntityManager.GetComponentData<CharacterInput>(_subject);
        input.Interaction = default;
        bool standing = _world.EntityManager.GetComponentData<KnockdownTarget>(_subject).State == BodyState.Standing;
        if (!_attack.IsPressed() && !_attack.WasPressedThisFrame()) _blockPress = false;
        if (TopDown) ReadTopDown(ref input, standing);
        else
        {
            if (Cursor.lockState != CursorLockMode.Locked) SetCursor();
            input.AimHeld = _aim.IsPressed() && standing;
            input.Direction = thirdPerson.Direction(_walk.ReadValue<Vector2>(), _look.ReadValue<Vector2>(),
                WheelTicks(Mouse.current?.scroll.y.ReadValue() ?? 0f), input.AimHeld, out var heading);
            if (input.AimHeld)
            {
                var ray = AimRay();
                // Preserve the displayed shoulder offset with this frame's new heading.
                var displayedForward = Vector3.ProjectOnPlane(ray.direction, Vector3.up).normalized;
                input.AimForward = heading;
                input.AimOffset = Vector3.Dot(ray.origin - _lastPosition, Vector3.Cross(Vector3.up, displayedForward));
            }
        }
        input.Sprint = _isCitizen && (_sprint.IsPressed() || Keyboard.current?.rightShiftKey.isPressed == true);
        input.AttackRequested = input.AimHeld && !_blockPress &&
            (_attack.WasPressedThisFrame() || _attack.IsPressed());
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
                _camera.fieldOfView = Mathf.Lerp(_startFov, TopDown ? topDownFieldOfView : _strategyFov, Transition(dt));
                var pose = thirdPerson.Evaluate(_world.EntityManager.GetComponentData<LocalTransform>(_subject),
                    _world.EntityManager.GetComponentData<CharacterBody>(_subject), dt, _camera, physics.CollisionWorld, _subject, !TopDown && IsAiming);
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
        var position = center - rotation * Vector3.forward * _distance;
        if (_returning)
        {
            float t = Transition(Time.unscaledDeltaTime);
            position = Vector3.Lerp(_returnPose.position, position, t);
            rotation = Quaternion.Slerp(_returnPose.rotation, rotation, t);
            _camera.fieldOfView = Mathf.Lerp(_startFov, _strategyFov, t);
            _returning = t < 1;
        }
        transform.SetPositionAndRotation(position, rotation);
    }

    private Vector2 ClampFocus(Vector2 point) => Vector2.Max(minBoundsXZ, Vector2.Min(maxBoundsXZ, point));

    private void OnValidate() => ValidateSettings();

    private void ValidateSettings()
    {
        thirdPerson.Validate();
        topDownMaxDistance = Mathf.Max(topDownMinDistance, topDownMaxDistance);
        topDownDistance = Mathf.Clamp(topDownDistance, topDownMinDistance, topDownMaxDistance);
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
