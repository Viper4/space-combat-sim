using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using TMPro;
using UnityEngine.InputSystem;
using System;

public class TargetingSystem : MonoBehaviour
{
    [SerializeField]
    private Radar _radar;
    [SerializeField]
    private Ship _ship;
    [SerializeField]
    private Transform _centralCrosshair;
    [SerializeField]
    private LayerMask _ignoreLayers;
    [SerializeField]
    private Material _modelMaterial;
    [SerializeField]
    private Transform _targetModelParent;
    [SerializeField]
    private TextMeshProUGUI _targetName;
    [SerializeField]
    private Transform _targetDirectionPivot;
    private Transform _targetModel;
    public RadarTarget LockedTarget { get; private set; }

    private Vector3 _aimPoint;
    private bool _crosshairHovering;
    private InputAction _lockTargetAction;

    public Action OnTargetChange;

    private void Start()
    {
        if (GameManager.Instance != null && GameManager.Instance.inputActions != null)
        {
            _lockTargetAction = GameManager.Instance.inputActions.Player.LockTarget;
            _lockTargetAction.performed += LockTarget;
        }
    }

    private void OnDestroy()
    {
        if (_lockTargetAction != null)
        {
            _lockTargetAction.performed -= LockTarget;
        }

        if (LockedTarget != null || _targetModel != null)
        {
            RemoveTarget();
        }
    }

    private void FixedUpdate()
    {
        Camera camera = Camera.main;
        UpdateCrosshair(camera);

        if (LockedTarget != null)
        {
            if (!LockedTarget.passivelyDetected && !LockedTarget.activelyDetected)
            {
                RemoveTarget();
                return;
            }
            _targetName.text = LockedTarget.name;
            _targetModel.rotation = LockedTarget.transform.rotation;
            if (LockedTarget.scaledRigidbody.velocity != Vector3d.zero)
            {
                _targetDirectionPivot.rotation = Quaternion.LookRotation(LockedTarget.scaledRigidbody.velocity.ToVector3(), transform.up);
            }

            if (camera != null && FloatingWorldOrigin.Instance != null && HUDSystem.Instance != null)
            {
                HUDSystem.Instance.UpdateTargetDirectionMarker(LockedTarget.scaledRigidbody.scaledTransform.realPosition);
            }
        }
        else if (_targetModel != null)
        {
            RemoveTarget();
        }
    }

    private void UpdateCrosshair(Camera camera)
    {
        if (camera == null || _centralCrosshair == null)
        {
            _crosshairHovering = false;
            return;
        }

        Vector3 cameraPosition = camera.transform.position;
        Vector3 crosshairPosition = _centralCrosshair.position;
        Vector3 crosshairDirection = crosshairPosition - cameraPosition;
        if (Physics.Raycast(crosshairPosition, crosshairDirection, out RaycastHit hit, Mathf.Infinity, ~_ignoreLayers, QueryTriggerInteraction.Ignore))
        {
            FloatingWorldOrigin origin = FloatingWorldOrigin.Instance;
            _aimPoint = origin != null && hit.transform.TryGetComponent<ScaledTransform>(out var scaledTransform)
                ? (scaledTransform.TransformRenderPoint(hit.point) - origin.scaledTransform.realPosition).ToVector3()
                : hit.point;
            _crosshairHovering = true;
        }
        else
        {
            _aimPoint = cameraPosition + (crosshairDirection.normalized * 5000f);
            _crosshairHovering = false;
        }
    }

    private void RemoveTarget()
    {
        if (HUDSystem.Instance != null)
        {
            HUDSystem.Instance.SetTargetDirectionMarkerActive(false);
        }

        if (LockedTarget != null || _targetModel != null)
        {
            LockedTarget = null;
            _radar.RequestRadarLock(null);
        }
        if (_targetModel != null)
        {
            Destroy(_targetModel.gameObject);
            _targetName.text = "NO TARGET";
            _targetModelParent.gameObject.SetActive(false);
            _targetModel = null;
        }
    }

    private void LockTarget(InputAction.CallbackContext context)
    {
        if (!HUDSystem.Instance.radarHudActive)
        {
            return;
        }

        RadarTarget newTarget = HUDSystem.Instance.GetClosestTarget();
        if (newTarget == null || newTarget == LockedTarget)
        {
            RemoveTarget();
            OnTargetChange?.Invoke();
            return;
        }
        if (!newTarget.passivelyDetected && !newTarget.activelyDetected)
        {
            return;
        }

        RemoveTarget();
        LockedTarget = newTarget;
        _radar.RequestRadarLock(LockedTarget);
        _targetModelParent.gameObject.SetActive(LockedTarget != null);

        GameObject newTargetModel;
        if (LockedTarget.CompareTag("Ship"))
        {
            newTargetModel = Instantiate(LockedTarget.GetComponent<Ship>().hologramPrefab, _targetModelParent, false);
        }
        else
        {
            newTargetModel = SpaceMath.GenerateModel(LockedTarget.gameObject, 2, _modelMaterial, 1); // 2 is Ignore Raycast layer
            newTargetModel.transform.localScale = LockedTarget.transform.localScale.normalized * 0.05f;
        }

        newTargetModel.name = "Target Model";
        _targetModel = newTargetModel.transform;
        _targetModel.SetParent(_targetModelParent);
        _targetModel.localPosition = Vector3.zero;
        _targetName.text = LockedTarget.name;
        OnTargetChange?.Invoke();
    }

    public void SetCrosshairActive(bool active)
    {
        _centralCrosshair.gameObject.SetActive(active);
    }

    public Vector3 GetAimPoint()
    {
        return _aimPoint;
    }

    public bool CrosshairIsHovering()
    {
        return _crosshairHovering;
    }
}
