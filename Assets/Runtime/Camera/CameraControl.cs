using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;

/// <summary>
/// Master script for the camera: owns the transform, the follow behavior, GUI-mode
/// cursor toggling, mouse-look while in _guiMode, FOV syncing, and all inertial
/// offset state (shake/push/tilt). InertialEffects computes those offsets from ship
/// acceleration and pushes them here via SetPushAndTilt/AddShakeImpulse — CameraControl
/// holds no reference to InertialEffects and is the single place that writes to transform.
/// </summary>
public class CameraControl : MonoBehaviour
{
    [Header("Camera References")]
[FormerlySerializedAs("lockedPoint")]
    [SerializeField]
    private Transform _lockedPoint;
[FormerlySerializedAs("freePoints")]
    [SerializeField]
    private Transform[] _freePoints;

    // Tracked in the ship's local space so world velocity cannot cause drift.
[FormerlySerializedAs("shipTransform")]
    [SerializeField]
    private Transform _shipTransform;

    [Header("Follow")]
[FormerlySerializedAs("lerpSpeed")]
    [SerializeField]
    private float _lerpSpeed  = 5f;
[FormerlySerializedAs("slerpSpeed")]
    [SerializeField]
    private float _slerpSpeed = 10f;

    [Header("Inertial Offsets")]
[FormerlySerializedAs("shakeDecaySpeed")]
    [SerializeField]
    private float _shakeDecaySpeed = 12f;

    [Header("Mouse Look")]
[FormerlySerializedAs("maxMouseLookTilt")]
    [SerializeField]
    [Tooltip("Max tilt (degrees) on each local axis from mouse look")]
    private Vector2 _maxMouseLookTilt = new Vector2(15f, 20f);
[FormerlySerializedAs("maxMouseLookOffset")]
    [SerializeField]
    [Tooltip("Max positional offset (m) on each local axis from mouse look")]
    private Vector2 _maxMouseLookOffset = new Vector2(0.5f, 0.5f);
[FormerlySerializedAs("mouseLookReturnSpeed")]
    [SerializeField]
    [Tooltip("How quickly mouse-look offset returns to zero after leaving GUI mode")]
    private float _mouseLookReturnSpeed = 3f;
[FormerlySerializedAs("mouseLookFollowSpeed")]
    [SerializeField]
    [Tooltip("How quickly mouse-look offset follows the mouse's current screen position")]
    private float _mouseLookFollowSpeed = 8f;

    [Header("Runtime State")]
    private int _currentFreePoint;
    private Vector3 _baseLocalPos;
    private Quaternion _baseLocalRot;
    private Vector3 _shakeOffset;      // world-space additive, decays each FixedUpdate
    private Vector3 _localPushOffset;  // ship local-space, set directly by InertialEffects
    private Vector3 _tiltEulerOffset;  // ship local-space Euler degrees, set directly by InertialEffects
    private Vector3 _mouseLookTiltOffset;   // local Euler degrees, holds at the mouse's current screen position
    private Vector3 _mouseLookPosOffset;    // local-space meters, holds at the mouse's current screen position

    private bool _guiMode = false;

    private Camera[] _cameras;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        _currentFreePoint = _freePoints.Length / 2;

        GameManager.Instance.AddRangedSettingListener("Field of View", OnFOVUpdated);

        if (_shipTransform != null)
        {
            _baseLocalPos = _shipTransform.InverseTransformPoint(_lockedPoint.position);
            _baseLocalRot = Quaternion.Inverse(_shipTransform.rotation) * _lockedPoint.rotation;
        }
        else
        {
            // Camera is not a child of the ship — fall back to world space.
            _baseLocalPos = _lockedPoint.position;
            _baseLocalRot = _lockedPoint.rotation;
        }

        _cameras = GetComponentsInChildren<Camera>();
    }

    private void OnDestroy()
    {
        GameManager.Instance.RemoveRangedSettingListener("Field of View", OnFOVUpdated);
    }

    // ── Public API for InertialEffects ───────────────────────────────────────
    // InertialEffects computes these from ship acceleration each FixedUpdate and
    // pushes the results in here; CameraControl composes them into the final transform.

    /// <summary>Ship-local-space push offset (inertial drift) and tilt (angular inertia), in degrees.</summary>
    public void SetPushAndTilt(Vector3 _localPushOffset, Vector3 tiltEulerOffsetDegrees)
    {
        this._localPushOffset = _localPushOffset;
        this._tiltEulerOffset = tiltEulerOffsetDegrees;
    }

    /// <summary>
    /// Adds a world-space shake impulse. Overwrites rather than accumulates, matching
    /// the original single-impulse-per-threshold-breach behavior; shake decays on its
    /// own each FixedUpdate.
    /// </summary>
    public void AddShakeImpulse(Vector3 worldShakeOffset)
    {
        _shakeOffset = worldShakeOffset;
    }

    /// <summary>Current ship-local camera position, for InertialEffects to use as its lever arm.</summary>
    public Vector3 GetCameraLocalPosition() => _baseLocalPos;

    private void Update()
    {
        if (GameManager.Instance.IsPaused)
            return;

        // ── Cursor lock toggle ──────────────────────────────────────────────
        if (GameManager.Instance.inputActions.Player.GUIToggle.WasPressedThisFrame())
        {
            _guiMode = !_guiMode;
            if (_guiMode)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible   = true;
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible   = false;
            }
        }

        // ── Mouse look while in GUI mode ─────────────────────────────────────
        // Uses absolute mouse position on screen (not per-frame delta), normalized
        // to [-1, 1] from screen center, so the camera HOLDS wherever the mouse is
        // rather than reverting to center the instant the mouse stops moving.
        // Moving the mouse left/right tilts+pans the camera left/right (yaw, +X pan),
        // moving up/down tilts+pans the camera up/down (pitch, +Y pan).
        if (_guiMode)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            Vector2 normalized = new Vector2(
                Mathf.Clamp(mousePos.x / Screen.width, 0f, 1f),
                Mathf.Clamp(mousePos.y / Screen.height, 0f, 1f)
            );

            Vector3 targetTilt = new Vector3(
                Mathf.Lerp(-_maxMouseLookTilt.x, _maxMouseLookTilt.x, 1f - normalized.y), // mouse toward top of screen -> tilt up
                Mathf.Lerp(-_maxMouseLookTilt.y, _maxMouseLookTilt.y, normalized.x), // mouse toward right of screen -> tilt right
                0f
            );

            Vector3 targetPos = new Vector3(
                Mathf.Lerp(-_maxMouseLookOffset.x, _maxMouseLookOffset.x, normalized.x),
                Mathf.Lerp(-_maxMouseLookOffset.y, _maxMouseLookOffset.y, normalized.y),
                0f
            );

            // Always ease toward the target derived from current mouse position —
            // when the mouse stops moving, normalized stays constant, so the offset
            // settles at that position instead of reverting to center.
            _mouseLookTiltOffset = Vector3.Lerp(_mouseLookTiltOffset, targetTilt, _mouseLookFollowSpeed * Time.deltaTime);
            _mouseLookPosOffset  = Vector3.Lerp(_mouseLookPosOffset,  targetPos,  _mouseLookFollowSpeed * Time.deltaTime);

            if (GameManager.Instance.inputActions.Player.GUILeft.WasPressedThisFrame())
            {
                _currentFreePoint = Mathf.Max(_currentFreePoint-1, 0);
            }

            if (GameManager.Instance.inputActions.Player.GUIRight.WasPressedThisFrame())
            {
                _currentFreePoint = Mathf.Min(_currentFreePoint+1, _freePoints.Length-1);
            }
        }
        else
        {
            // Not in GUI mode — ease any residual mouse-look offset back to zero.
            _mouseLookTiltOffset = Vector3.Lerp(_mouseLookTiltOffset, Vector3.zero, _mouseLookReturnSpeed * Time.deltaTime);
            _mouseLookPosOffset  = Vector3.Lerp(_mouseLookPosOffset,  Vector3.zero, _mouseLookReturnSpeed * Time.deltaTime);
        }
    }

    private void FixedUpdate()
    {
        // ── Resolve target in ship local space ──────────────────────────────
        Vector3    targetWorldPos;
        Quaternion targetWorldRot;
        if (_guiMode)
            _freePoints[_currentFreePoint].GetPositionAndRotation(out targetWorldPos, out targetWorldRot);
        else
            _lockedPoint.GetPositionAndRotation(out targetWorldPos, out targetWorldRot);

        Vector3    targetLocalPos;
        Quaternion targetLocalRot;
        if (_shipTransform != null)
        {
            targetLocalPos = _shipTransform.InverseTransformPoint(targetWorldPos);
            targetLocalRot = Quaternion.Inverse(_shipTransform.rotation) * targetWorldRot;
        }
        else
        {
            targetLocalPos = targetWorldPos;
            targetLocalRot = targetWorldRot;
        }

        // ── Lerp base pose in local space ────────────────────────────────────
        // Ship translation does not change local-space positions, so no matter
        // how fast the ship is moving the camera cannot drift out of the hull.
        _baseLocalPos = Vector3.Lerp   (_baseLocalPos, targetLocalPos, _lerpSpeed  * Time.fixedDeltaTime);
        _baseLocalRot = Quaternion.Slerp(_baseLocalRot, targetLocalRot, _slerpSpeed * Time.fixedDeltaTime);

        // ── Shake decays per fixed step ──────────────────────────────────────
        _shakeOffset = Vector3.Lerp(_shakeOffset, Vector3.zero, _shakeDecaySpeed * Time.fixedDeltaTime);

        // ── Compose final world transform ────────────────────────────────────
        // _localPushOffset/_tiltEulerOffset/mouse-look offsets are all in ship or
        // camera local space, so they're summed/right-multiplied before the
        // local→world conversion — they stay aligned to the ship's/camera's own
        // axes regardless of world orientation.
        //
        // _shakeOffset is world-space and added last (small jitter; direction irrelevant).
        Vector3 localPos = _baseLocalPos + _localPushOffset + _mouseLookPosOffset;
        Quaternion localRot = _baseLocalRot
            * Quaternion.Euler(_tiltEulerOffset)
            * Quaternion.Euler(_mouseLookTiltOffset);

        if (_shipTransform != null)
        {
            transform.SetPositionAndRotation(
                _shipTransform.TransformPoint(localPos) + _shakeOffset,
                _shipTransform.rotation * localRot
            );
        }
        else
        {
            transform.SetPositionAndRotation(
                localPos + _shakeOffset,
                localRot
            );
        }
    }

    private void OnFOVUpdated()
    {
        float fov = GameManager.Instance.GetRangedSettingValue("Field of View");
        foreach (Camera camera in _cameras)
        {
            camera.fieldOfView = fov;
        }
    }
}