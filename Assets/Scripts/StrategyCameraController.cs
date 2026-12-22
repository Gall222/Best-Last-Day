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
        _cameraMap.Disable();
        if (_restorePlayer) _playerMap.Enable();
        _cameraMap = null;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        Vector2 input = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
        Vector3 direction = Quaternion.Euler(0f, _yaw, 0f) * new Vector3(input.x, 0f, input.y);
        float speed = moveSpeed * (_distance / initialDistance) * (_boost.IsPressed() ? boostMultiplier : 1f);
        _targetFocus = ClampFocus(_targetFocus + new Vector2(direction.x, direction.z) * (speed * dt));
        _targetYaw = Mathf.Repeat(_targetYaw + _rotate.ReadValue<float>() * rotationSpeed * dt, 360f);

        // Scroll is the accumulated delta for this input update, not a rate.
        float ticks = _zoom.ReadValue<float>();
        if (ticks != 0f && StrategyInfoPanel.BlocksPointer()) return;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        const float WindowsWheelDelta = 120f;
        if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange)
            ticks /= WindowsWheelDelta;
#endif
        _targetDistance = Mathf.Clamp(_targetDistance - ticks * zoomStep, minDistance, maxDistance);
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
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
