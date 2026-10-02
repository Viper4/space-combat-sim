using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using TMPro;
using UnityEngine.InputSystem;
using System;

public class TargetingSystem : MonoBehaviour
{
[FormerlySerializedAs("radar")]
    [SerializeField]
    private Radar _radar;
[FormerlySerializedAs("ship")]
    [SerializeField]
    private Ship _ship;
[FormerlySerializedAs("centralCrosshair")]
    [SerializeField]
    private Transform _centralCrosshair;
[FormerlySerializedAs("ignoreLayers")]
    [SerializeField]
    private LayerMask _ignoreLayers;
[FormerlySerializedAs("modelMaterial")]
    [SerializeField]
    private Material _modelMaterial;
[FormerlySerializedAs("targetModelParent")]
    [SerializeField]
    private Transform _targetModelParent;
[FormerlySerializedAs("targetName")]
    [SerializeField]
    private TextMeshProUGUI _targetName;
[FormerlySerializedAs("targetDirectionPivot")]
    [SerializeField]
    private Transform _targetDirectionPivot;
    private Transform _targetModel;
    public RadarTarget LockedTarget {get; private set;}

    private Vector3 _aimPoint;
    private bool _crosshairHovering;

    public Action OnTargetChange;

    private void Start()
    {
        GameManager.Instance.inputActions.Player.LockTarget.performed += LockTarget;
    }

    private void OnDestroy()
    {
        GameManager.Instance.inputActions.Player.LockTarget.performed -= LockTarget;
        RemoveTarget();
    }

    private void FixedUpdate()
    {
        Vector3 crosshairDirection = _centralCrosshair.position - Camera.main.transform.position;

        if (Physics.Raycast(_centralCrosshair.position, crosshairDirection, out RaycastHit crosshairHit, Mathf.Infinity, ~_ignoreLayers, QueryTriggerInteraction.Ignore))
        {
            if (crosshairHit.transform.TryGetComponent<ScaledTransform>(out var scaledTransform))
            {
                // Convert hit point to real position and back to transform position (position relative to world origin)
                _aimPoint = (scaledTransform.TransformRenderPoint(crosshairHit.point) - FloatingWorldOrigin.Instance.scaledTransform.realPosition).ToVector3();
            }
            else
            {
                _aimPoint = crosshairHit.point;
            }
            _crosshairHovering = true;
        }
        else
        {
            _aimPoint = Camera.main.transform.position + crosshairDirection.normalized * 5000f;
            _crosshairHovering = false;
        }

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
                _targetDirectionPivot.rotation = Quaternion.LookRotation(LockedTarget.scaledRigidbody.velocity.ToVector3(), transform.up);

            HUDSystem.Instance.UpdateTargetDirectionMarker(LockedTarget.scaledRigidbody.scaledTransform.realPosition);
        }
        else if (_targetModel != null)
        {
            RemoveTarget();
        }
    }

    private void RemoveTarget()
    {
        HUDSystem.Instance.SetTargetDirectionMarkerActive(false);
        if (LockedTarget != null)
        {
            if (LockedTarget.attachedRadar != null)
                LockedTarget.attachedRadar.IncrementRadarLock(-1);
            LockedTarget = null;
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
            return;

        RadarTarget newTarget = HUDSystem.Instance.GetClosestTarget();
        if (newTarget == null || newTarget == LockedTarget)
        {
            RemoveTarget();
            OnTargetChange?.Invoke();
            return;
        }
        if (!newTarget.passivelyDetected && !newTarget.activelyDetected)
            return;
        RemoveTarget();
        LockedTarget = newTarget;
        if (LockedTarget.attachedRadar != null)
            LockedTarget.attachedRadar.IncrementRadarLock(1);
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