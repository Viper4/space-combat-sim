using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Computes camera-relative offsets caused by the ship's linear/angular acceleration:
/// shake (impulse jitter), push (inertial drift), tilt (angular inertia), and
/// G-force blackout/redout fade values. CameraControl is the master script — it owns
/// the transform and all offset state; InertialEffects pushes its computed results
/// into CameraControl via SetPushAndTilt/AddShakeImpulse each FixedUpdate.
/// </summary>
public class InertialEffects : MonoBehaviour
{
[FormerlySerializedAs("cameraControl")]
    [SerializeField]
    private CameraControl _cameraControl;
[FormerlySerializedAs("alertSystem")]
    [SerializeField]
    private AlertSystem _alertSystem;

    [Header("Shake")]
[FormerlySerializedAs("shakeThreshold")]
    [SerializeField]
    [Tooltip("Linear acceleration (m/s²) below which no shake is applied")]
    private float _shakeThreshold  = 39.2f;   // ~4 G
    private float _invSqrShakeThreshold;
[FormerlySerializedAs("shakeFactor")]
    [SerializeField]
    [Tooltip("Shake displacement (m) per m/s² above the threshold")]
    private float _shakeFactor     = 0.005f;

    [Header("Push (Linear)")]
[FormerlySerializedAs("pushFactor")]
    [SerializeField]
    [Tooltip("Camera displacement (m) per m/s² of linear acceleration")]
    private float _pushFactor    = 0.02f;
[FormerlySerializedAs("maxPushOffset")]
    [SerializeField]
    private float _maxPushOffset = 2f;
[FormerlySerializedAs("pushLerpSpeed")]
    [SerializeField]
    private float _pushLerpSpeed = 4f;

    [Header("Tilt (Angular)")]
[FormerlySerializedAs("tiltFactor")]
    [SerializeField]
    [Tooltip("Camera tilt (degrees) per rad/s² of angular acceleration")]
    private float _tiltFactor    = 5f;
[FormerlySerializedAs("tiltLerpSpeed")]
    [SerializeField]
    private float _tiltLerpSpeed = 4f;

    // Local running state used to lerp toward each new target each FixedUpdate.
    // (CameraControl owns the offsets actually applied to the transform; these are
    // InertialEffects' own working copies so it can smoothly interpolate them.)
    private Vector3 _localPushOffset;
    private Vector3 _tiltEulerOffset;

    [Header("Fade Effects")]
[FormerlySerializedAs("minimumPositiveGForces")]
    [SerializeField]
    [Tooltip("Minimum G force to start updating fade timer for these axes in the positive direction.")]
    private Vector3 _minimumPositiveGForces;
[FormerlySerializedAs("minimumNegativeGForces")]
    [SerializeField]
    [Tooltip("Minimum G force to start updating fade timer for these axes in the negative direction.")]
    private Vector3 _minimumNegativeGForces;
[FormerlySerializedAs("fadeSpeedSlopes")]
    [SerializeField]
    [Tooltip("Slopes of the functions to calculate _fadeTimer increment speed based on gForce for each axis.")]
    private Vector3 _fadeSpeedSlopes;
[FormerlySerializedAs("recoverSpeed")]
    [SerializeField]
    [Tooltip("How fast the fade effects (blackout/redout) go back to normal.")]
    private float _recoverSpeed = 0.05f;
    private float _fadeTimer;
    private float _fadeSpeed;

    public float FadeTimer => _fadeTimer;

    private void Start()
    {
        _invSqrShakeThreshold = 1f / (_shakeThreshold * _shakeThreshold);
    }

    private void FixedUpdate()
    {
        // Apply G Force effects
        _fadeTimer += _fadeSpeed * Time.fixedDeltaTime;
        _fadeTimer = Mathf.Clamp(_fadeTimer, -2f, 2f);

        if (_fadeTimer > 0f)
        {
            // Blackout
            GameManager.Instance.vignette.intensity.value = _fadeTimer;
            GameManager.Instance.colorAdjustments.colorFilter.value = Color.Lerp(Color.white, Color.black, _fadeTimer - 0.75f);
            GameManager.Instance.colorAdjustments.saturation.value = Mathf.Lerp(0f, -100f, _fadeTimer);
            GameManager.Instance.screenBlur.strength.value = _fadeTimer;
            GameManager.Instance.volumeMultiplier = Mathf.Max(0f, 1f - _fadeTimer);

            if (_fadeSpeed <= 0f)
                _fadeTimer = Mathf.Max(0, _fadeTimer - _recoverSpeed * Time.fixedDeltaTime);
        }
        else if (_fadeTimer < 0f)
        {
            // Redout
            GameManager.Instance.vignette.intensity.value = 0f;
            GameManager.Instance.colorAdjustments.colorFilter.value = Color.Lerp(Color.white, Color.red, -_fadeTimer);
            GameManager.Instance.colorAdjustments.saturation.value = 0f;
            GameManager.Instance.screenBlur.strength.value = -_fadeTimer * 1.2f;
            GameManager.Instance.volumeMultiplier = 1f;

            if (_fadeSpeed >= 0f)
                _fadeTimer = Mathf.Min(0, _fadeTimer + _recoverSpeed * Time.fixedDeltaTime);
        }
    }

    /// <summary>
    /// Called every FixedUpdate from Ship. Both vectors are in the ship's local frame.
    ///   localLinAcc : a = F/m       (m/s²,   local space)
    ///   localAngAcc : α = I⁻¹ · τ  (rad/s², local space)
    /// Passing zero vectors causes push/tilt to decay back to neutral (shake never
    /// re-fires when linAcc is zero, since it only triggers above _shakeThreshold).
    /// Pulls the camera's current local position from CameraControl to use as the
    /// lever arm for tangential/centripetal acceleration, then pushes the computed
    /// push/tilt/shake offsets back into CameraControl.
    /// </summary>
    public void UpdateEffects(Vector3 localLinAcc, Vector3 localAngAcc, Vector3 angularVelocity)
    {
        float dt = Time.fixedDeltaTime;
        Vector3 cameraLocalPos = _cameraControl.GetCameraLocalPosition();

        Vector3 tangentialAccel = Vector3.Cross(localAngAcc, cameraLocalPos);
        Vector3 centripetalAccel = Vector3.Cross(angularVelocity, Vector3.Cross(angularVelocity, cameraLocalPos));

        Vector3 rotationalAccel = tangentialAccel + centripetalAccel;
        Vector3 totalLinearAcceleration = localLinAcc + rotationalAccel;

        // Shake: random impulse noise above the acceleration threshold.
        float linSqrMag = localLinAcc.sqrMagnitude;
        if (linSqrMag > _shakeThreshold * _shakeThreshold)
        {
            Vector3 shake = Random.insideUnitSphere * (linSqrMag * _invSqrShakeThreshold * _shakeFactor);
            _cameraControl.AddShakeImpulse(shake);
        }
        // Decay of the existing shake offset is handled inside CameraControl.

        // Push: camera drifts opposite to total linear acceleration.
        _localPushOffset = Vector3.Lerp(_localPushOffset, -totalLinearAcceleration * _pushFactor, _pushLerpSpeed * dt);
        _localPushOffset.x = Mathf.Clamp(_localPushOffset.x, -_maxPushOffset, _maxPushOffset);
        _localPushOffset.y = Mathf.Clamp(_localPushOffset.y, -_maxPushOffset, _maxPushOffset);
        _localPushOffset.z = Mathf.Clamp(_localPushOffset.z, -_maxPushOffset, _maxPushOffset);

        // Tilt: camera tilts opposite to local angular acceleration.
        // _tiltFactor acts as (degrees) / (rad/s²), so 5 means 1 rad/s² → 5° of tilt.
        _tiltEulerOffset = Vector3.Lerp(_tiltEulerOffset, -localAngAcc * _tiltFactor, _tiltLerpSpeed * dt);

        _cameraControl.SetPushAndTilt(_localPushOffset, _tiltEulerOffset);

        // Calculate fade speed for G force blackout/redout effects
        Vector3 g = totalLinearAcceleration / 9.81f;
        _fadeSpeed = 0f;
        // Pushing left and right (both blackout)
        _fadeSpeed += Mathf.Max(0f, _fadeSpeedSlopes.x * (g.x - _minimumPositiveGForces.x));
        _fadeSpeed += Mathf.Max(0f, -_fadeSpeedSlopes.x * (g.x + _minimumPositiveGForces.x));

        _fadeSpeed += Mathf.Max(0f, _fadeSpeedSlopes.y * (g.y - _minimumPositiveGForces.y)); // Pushing blood head->feet (blackout)
        _fadeSpeed -= Mathf.Max(0f, -_fadeSpeedSlopes.y * (g.y + _minimumNegativeGForces.y)); // Pushing blood feet->head (redout)

        // Pushing forward and backward (both blackout)
        _fadeSpeed += Mathf.Max(0f, _fadeSpeedSlopes.z * (g.z - _minimumPositiveGForces.z));
        _fadeSpeed += Mathf.Max(0f, -_fadeSpeedSlopes.z * (g.z + _minimumPositiveGForces.z));
        _alertSystem.SetAlert("Over G", (_fadeSpeed > 0f && _fadeTimer > 0.05f) || (_fadeSpeed < 0f && _fadeTimer < -0.025f));
    }
}