using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;

/// <summary>
/// Orbits a camera around a _target transform.
/// - Optional automatic orbit around a configurable world-space axis.
/// - Click-and-drag orbiting via the new Input System.
/// - Scroll wheel zoom with _distance clamping.
/// </summary>
[AddComponentMenu("Camera-Control/Orbit Camera")]
public class OrbitCamera : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Transform the camera orbits around.")]
[FormerlySerializedAs("target")]
    [SerializeField]
    private Transform _target;
    [Tooltip("Local offset from the _target's position used as the orbit pivot.")]
[FormerlySerializedAs("targetOffset")]
    [SerializeField]
    private Vector3 _targetOffset = Vector3.zero;

    [Header("Auto Orbit")]
[FormerlySerializedAs("autoOrbit")]
    [SerializeField]
    private bool _autoOrbit = false;
    [Tooltip("Degrees per second the camera auto-orbits when enabled.")]
[FormerlySerializedAs("autoOrbitSpeed")]
    [SerializeField]
    private float _autoOrbitSpeed = 10f;
    [Tooltip("World-space axis the auto-orbit rotates around.")]
[FormerlySerializedAs("autoOrbitAxis")]
    [SerializeField]
    private Vector3 _autoOrbitAxis = Vector3.up;

    [Header("Drag Rotation")]
[FormerlySerializedAs("allowDragRotation")]
    [SerializeField]
    private bool _allowDragRotation = true;
    [Tooltip("Degrees per pixel of pointer movement.")]
[FormerlySerializedAs("dragSensitivity")]
    [SerializeField]
    private float _dragSensitivity = 0.25f;
[FormerlySerializedAs("invertX")]
    [SerializeField]
    private bool _invertX = false;
[FormerlySerializedAs("invertY")]
    [SerializeField]
    private bool _invertY = false;
    [Tooltip("Clamp the vertical orbit angle to avoid flipping over the poles.")]
[FormerlySerializedAs("clampPitch")]
    [SerializeField]
    private bool _clampPitch = true;
[FormerlySerializedAs("minPitch")]
    [SerializeField]
    private float _minPitch = -89f;
[FormerlySerializedAs("maxPitch")]
    [SerializeField]
    private float _maxPitch = 89f;

    [Header("Zoom")]
[FormerlySerializedAs("allowZoom")]
    [SerializeField]
    private bool _allowZoom = true;
[FormerlySerializedAs("zoomSensitivity")]
    [SerializeField]
    private float _zoomSensitivity = 1f;
[FormerlySerializedAs("minDistance")]
    [SerializeField]
    private float _minDistance = 2f;
[FormerlySerializedAs("maxDistance")]
    [SerializeField]
    private float _maxDistance = 50f;
[FormerlySerializedAs("zoomSmoothTime")]
    [SerializeField]
    private float _zoomSmoothTime = 0.1f;

    [Header("Initial State")]
[FormerlySerializedAs("startDistance")]
    [SerializeField]
    private float _startDistance = 10f;
[FormerlySerializedAs("startYaw")]
    [SerializeField]
    private float _startYaw = 0f;
[FormerlySerializedAs("startPitch")]
    [SerializeField]
    private float _startPitch = 20f;

    private float _yaw;
    private float _pitch;
    private float _distance;
    private float _targetDistance;
    private float _zoomVelocity;

    private bool _isDragging;
    private Vector2 _lastPointerPosition;

    private InputAction _pointAction;
    private InputAction _dragAction;
    private InputAction _scrollAction;

    private void Awake()
    {
        _yaw = _startYaw;
        _pitch = _startPitch;
        _distance = Mathf.Clamp(_startDistance, _minDistance, _maxDistance);
        _targetDistance = _distance;

        // Built with the new Input System's generic pointer actions so this
        // works across mouse, pen, and touch without extra setup.
        _pointAction = new InputAction("OrbitCameraPoint", binding: "<Pointer>/position");
        _dragAction = new InputAction("OrbitCameraDrag", binding: "<Mouse>/leftButton");
        _scrollAction = new InputAction("OrbitCameraScroll", binding: "<Mouse>/scroll/y");
    }

    private void OnEnable()
    {
        _pointAction.Enable();
        _dragAction.Enable();
        _scrollAction.Enable();

        _dragAction.started += OnDragStarted;
        _dragAction.canceled += OnDragEnded;
    }

    private void OnDisable()
    {
        _dragAction.started -= OnDragStarted;
        _dragAction.canceled -= OnDragEnded;

        _pointAction.Disable();
        _dragAction.Disable();
        _scrollAction.Disable();

        _isDragging = false;
    }

    private void OnDragStarted(InputAction.CallbackContext ctx)
    {
        if (!_allowDragRotation) return;

        _isDragging = true;
        _lastPointerPosition = _pointAction.ReadValue<Vector2>();
    }

    private void OnDragEnded(InputAction.CallbackContext ctx)
    {
        _isDragging = false;
    }

    private void Update()
    {
        if (_target == null) return;

        HandleAutoOrbit();
        HandleDragRotation();
        HandleZoom();
        ApplyTransform();
    }

    private void HandleAutoOrbit()
    {
        if (!_autoOrbit) return;

        // Auto-orbit rotates the _yaw/_pitch representation by rotating a
        // direction vector around the given world axis, then re-deriving
        // _yaw/_pitch so it composes cleanly with drag input and arbitrary axes.
        Quaternion currentRot = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 currentDir = currentRot * Vector3.back; // direction from _target to camera

        Quaternion autoRot = Quaternion.AngleAxis(_autoOrbitSpeed * Time.deltaTime, _autoOrbitAxis.normalized);
        Vector3 newDir = autoRot * currentDir;

        DirectionToYawPitch(newDir, out _yaw, out _pitch);
    }

    private void HandleDragRotation()
    {
        if (!_allowDragRotation || !_isDragging) return;

        Vector2 currentPointerPosition = _pointAction.ReadValue<Vector2>();
        Vector2 delta = currentPointerPosition - _lastPointerPosition;
        _lastPointerPosition = currentPointerPosition;

        float xSign = _invertX ? -1f : 1f;
        float ySign = _invertY ? 1f : -1f;

        _yaw += delta.x * _dragSensitivity * xSign;
        _pitch += delta.y * _dragSensitivity * ySign;

        if (_clampPitch)
        {
            _pitch = Mathf.Clamp(_pitch, _minPitch, _maxPitch);
        }
    }

    private void HandleZoom()
    {
        if (!_allowZoom) return;

        float scroll = _scrollAction.ReadValue<float>();
        if (Mathf.Abs(scroll) > Mathf.Epsilon)
        {
            _targetDistance -= scroll * _zoomSensitivity;
            _targetDistance = Mathf.Clamp(_targetDistance, _minDistance, _maxDistance);
        }

        _distance = _zoomSmoothTime > 0f
            ? Mathf.SmoothDamp(_distance, _targetDistance, ref _zoomVelocity, _zoomSmoothTime)
            : _targetDistance;
    }

    private void ApplyTransform()
    {
        Vector3 pivot = _target.position + _targetOffset;
        Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 offset = rotation * new Vector3(0f, 0f, -_distance);

        transform.position = pivot + offset;
        transform.rotation = rotation;
    }

    /// <summary>
    /// Converts a direction (from _target to camera) into _yaw/_pitch angles
    /// consistent with Quaternion.Euler(_pitch, _yaw, 0) * Vector3.back.
    /// </summary>
    private static void DirectionToYawPitch(Vector3 direction, out float yawOut, out float pitchOut)
    {
        direction = direction.normalized;
        pitchOut = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
        yawOut = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg + 180f;
    }

    /// <summary>Sets the orbit _target at runtime.</summary>
    public void SetTarget(Transform newTarget)
    {
        _target = newTarget;
    }

    /// <summary>Enables or disables auto-orbit at runtime.</summary>
    public void SetAutoOrbit(bool enabled, float speed = -1f, Vector3? axis = null)
    {
        _autoOrbit = enabled;
        if (speed >= 0f) _autoOrbitSpeed = speed;
        if (axis.HasValue) _autoOrbitAxis = axis.Value;
    }
}