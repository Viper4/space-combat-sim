using FishNet.Object;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using System.Collections;

[RequireComponent(typeof(Ship), typeof(TargetingSystem))]
public class TurretSystem : MonoBehaviour
{
    private Ship _ship;
    private TargetingSystem _targetingSystem;


[FormerlySerializedAs("radar")]
    [SerializeField]
    private Radar _radar;
    
    [SerializeField]
    SliderIndicator ammoIndicator;
[FormerlySerializedAs("turretPoints")]
    [SerializeField]
    private Transform[] _turretPoints;
    [HideInInspector]
    public Turret[] turrets;
[FormerlySerializedAs("turretCrosshairPrefab")]
    [SerializeField]
    private GameObject _turretCrosshairPrefab;
    private Transform[] _turretCrosshairs;
    private Image[] _turretCrosshairImages;

    public bool manualControl = false;


[FormerlySerializedAs("manualControlCrosshair")]
    [SerializeField]
    private Image _manualControlCrosshair;


[FormerlySerializedAs("crosshairNormalColor")]
    [SerializeField]
    private Color _crosshairNormalColor;
[FormerlySerializedAs("crosshairHoverColor")]
    [SerializeField]
    private Color _crosshairHoverColor;
[FormerlySerializedAs("crosshairTriggerColor")]
    [SerializeField]
    private Color _crosshairTriggerColor;


[FormerlySerializedAs("turretNormalSprite")]
    [SerializeField]
    private Sprite _turretNormalSprite;
[FormerlySerializedAs("turretBlockedSprite")]
    [SerializeField]
    private Sprite _turretBlockedSprite;
[FormerlySerializedAs("turretNormalColor")]
    [SerializeField]
    private Color _turretNormalColor;
[FormerlySerializedAs("turretHoverColor")]
    [SerializeField]
    private Color _turretHoverColor;
[FormerlySerializedAs("turretBlockedColor")]
    [SerializeField]
    private Color _turretBlockedColor;


[FormerlySerializedAs("offensiveTags")]
    [SerializeField]
    [Tooltip("Tags of RadarTargets to use offensive strategy when targeting")]
    private string[] _offensiveTags;
    private HashSet<string> _offensiveTagsSet = new HashSet<string>();
[FormerlySerializedAs("defensiveTags")]
    [SerializeField]
    [Tooltip("tags of RadarTargets to use defensive strategy when targeting")]
    private string[] _defensiveTags;
    private HashSet<string> _defensiveTagsSet = new HashSet<string>();

    public Action StartTargetSearch;
    public Action<RadarTarget, bool> CheckTarget;
    public Action OnManualControlChanged;

    private bool _triggerHeld;

    public bool initialized {get; private set;}
    private int _shootTurn = 0; // index of the turret whose turn it is to shoot next
[FormerlySerializedAs("staggerTime")]
    [SerializeField]
    private float _staggerTime = 0.05f;
    private float _lastShotTime = 0f;

    private IEnumerator Start()
    {
        yield return new WaitWhile(() => HUDSystem.Instance == null);
        Init();
    }

    /// <summary>
    /// Should only be called for Owner or in Offline mode.
    /// </summary>
    private void Init()
    {
        if (initialized)
            return;

        _ship = GetComponent<Ship>();
        _targetingSystem = GetComponent<TargetingSystem>();
        for (int i = 0; i < _offensiveTags.Length; i++)
        {
            _offensiveTagsSet.Add(_offensiveTags[i]);
        }
        for (int i = 0; i < _defensiveTags.Length; i++)
        {
            _defensiveTagsSet.Add(_defensiveTags[i]);
        }
        Collider[] shipColliders = _ship.scaledRigidbody.scaledTransform.CloneTrackedColliders();

        turrets = new Turret[_turretPoints.Length];
        _turretCrosshairs = new Transform[_turretPoints.Length];
        _turretCrosshairImages = new Image[_turretPoints.Length];
        for (int i = 0; i < _turretPoints.Length; i++)
        {
            turrets[i] = _turretPoints[i].GetChild(0).GetComponent<Turret>();
            turrets[i].turnIndex = i;
            for(int j = 0; j < shipColliders.Length; j++)
            {
                turrets[i].AddIgnoredCollider(shipColliders[j]);
            }
            GameObject newCrosshair = Instantiate(_turretCrosshairPrefab, HUDSystem.Instance.combatPanel);
            _turretCrosshairs[i] = newCrosshair.transform;
            _turretCrosshairImages[i] = newCrosshair.GetComponent<Image>();
        }
        
        _targetingSystem.SetCrosshairActive(!manualControl);
        _manualControlCrosshair.gameObject.SetActive(manualControl);
        GameManager.Instance.inputActions.Player.Primary.performed += StartTrigger;
        GameManager.Instance.inputActions.Player.Primary.canceled += StopTrigger;

        initialized = true;
    }

    private void OnDestroy()
    {
        if (!initialized)
            return;
        GameManager.Instance.inputActions.Player.Primary.performed -= StartTrigger;
        GameManager.Instance.inputActions.Player.Primary.canceled -= StopTrigger;
    }

    private void FixedUpdate()
    {
        if (!initialized || !_ship.isStarted)
            return;
        if (manualControl)
        {
            if (_triggerHeld)
            {
                _manualControlCrosshair.color = _crosshairTriggerColor;
            }
            else if (_targetingSystem.CrosshairIsHovering())
            {
                _manualControlCrosshair.color = _crosshairHoverColor;
            }
            else
            {
                _manualControlCrosshair.color = _crosshairNormalColor;
            }
            
            for (int i = 0; i < turrets.Length; i++)
            {
                Turret turret = turrets[i];
                turret.SetTarget(_targetingSystem.LockedTarget);
                if (_targetingSystem.LockedTarget == null)
                    turret.aimDirection = _targetingSystem.GetAimPoint() - turret.firePoint.position;
                UpdateTurretOnHUD(i);
            }
        }
        else if (_radar != null && _radar.IsEnabled)
        {
            StartTargetSearch?.Invoke();
            foreach (RadarTarget radarTarget in _radar.GetAllDetectedTargets())
            {
                if (radarTarget.team == _ship.radarTarget.team)
                    continue;
                double sqrDistance = (radarTarget.scaledRigidbody.scaledTransform.realPosition - _ship.scaledRigidbody.scaledTransform.realPosition).sqrMagnitude;
                double killRadius = _radar.GetKillRadius(radarTarget.tag, 500.0);
                bool inKillRadius = _radar.IsKillOn(radarTarget.tag) && sqrDistance < killRadius * killRadius;
                CheckTarget?.Invoke(radarTarget, inKillRadius);
            }

            if (HUDSystem.Instance.combatHudActive)
            {
                for (int i = 0; i < turrets.Length; i++)
                {
                    UpdateTurretOnHUD(i);
                }
            }
        }
        UpdateTotalAmmoIndicator();
    }

    private void StartTrigger(InputAction.CallbackContext context)
    {
        if (GameManager.Instance.IsPaused || !_ship.isStarted)
            return;
        _triggerHeld = true;
        if (!manualControl)
            return;
        for (int i = 0; i < turrets.Length; i++)
        {
            turrets[i].SetShootDesire(_triggerHeld);
        }
    }

    private void StopTrigger(InputAction.CallbackContext context)
    {
        if (GameManager.Instance.IsPaused)
            return;
        _triggerHeld = false;
        if (!manualControl)
            return;
        for (int i = 0; i < turrets.Length; i++)
        {
            turrets[i].SetShootDesire(_triggerHeld);
        }
    }

    private void UpdateTurretOnHUD(int i)
    {
        Turret turret = turrets[i];
        if (!turret.GetActive())
        {
            if (_turretCrosshairImages[i].gameObject.activeSelf)
                _turretCrosshairImages[i].gameObject.SetActive(false);
            return;
        }
        if (!_turretCrosshairImages[i].gameObject.activeSelf)
            _turretCrosshairImages[i].gameObject.SetActive(true);
        Vector3 screenHit;
        bool gotHit = turret.GetRaycastHit(out RaycastHit turretHit);
        if (gotHit)
        {
            if (turretHit.transform != _ship.transform)
            {
                _turretCrosshairImages[i].sprite = _turretNormalSprite;
                _turretCrosshairImages[i].color = _turretHoverColor;
                screenHit = Camera.main.WorldToScreenPoint(turretHit.point);
                
                if (turret.WantsToShoot)
                    _turretCrosshairImages[i].color = _crosshairTriggerColor;
            }
            else
            {
                _turretCrosshairImages[i].sprite = _turretBlockedSprite;
                _turretCrosshairImages[i].color = _turretBlockedColor;
                screenHit = Camera.main.WorldToScreenPoint(turret.firePoint.position + turret.firePoint.forward * 50f);
            }
        }
        else
        {
            _turretCrosshairImages[i].sprite = _turretNormalSprite;
            _turretCrosshairImages[i].color = _turretNormalColor;
            screenHit = Camera.main.WorldToScreenPoint(turret.firePoint.position + turret.firePoint.forward * 1000f);
            if (screenHit.z <= 0)
            {
                _turretCrosshairImages[i].color = Color.clear;
                return;
            }
            if (turret.WantsToShoot)
                _turretCrosshairImages[i].color = _crosshairTriggerColor;
        }
        
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(HUDSystem.Instance.combatPanel, screenHit, Camera.main, out Vector3 turretCrosshairPos))
        {
            _turretCrosshairs[i].position = turretCrosshairPos;
        }
    }

    public bool IsOffensive(RadarTarget target)
    {
        return _offensiveTagsSet.Contains(target.tag);
    }

    public bool IsDefensive(RadarTarget target)
    {
        return _defensiveTagsSet.Contains(target.tag);
    }

    public void ToggleManualControl(int state)
    {
        if (GameManager.Instance.IsPaused)
            return;
        manualControl = state == 1;
        
        _targetingSystem.SetCrosshairActive(!manualControl);
        _manualControlCrosshair.gameObject.SetActive(manualControl);
        if (!manualControl)
        {
            for(int i = 0; i < turrets.Length; i++)
            {
                turrets[i].SetTarget(null);
                turrets[i].SetShootDesire(false);
            }
        }
        else
        {
            for(int i = 0; i < turrets.Length; i++)
            {
                turrets[i].SetShootDesire(_triggerHeld);
            }
        }
        OnManualControlChanged?.Invoke();
    }

    private void UpdateTotalAmmoIndicator()
    {
        int totalAmmo = 0;
        int totalMaxAmmo = 0;
        for (int i = 0; i < turrets.Length; i++)
        {
            totalAmmo += turrets[i].GetCurrentAmmo();
            totalMaxAmmo += turrets[i].GetMaxAmmo();
        }

        ammoIndicator.UpdateUI(totalAmmo, totalMaxAmmo);
    }

    public bool RequestToShoot(int index)
    {
        if (Time.time - _lastShotTime < _staggerTime)
            return false;
        if (_shootTurn != index && turrets[_shootTurn].WantsToShoot && turrets[_shootTurn].CanShoot())
            return false;

        _shootTurn++;
        if (_shootTurn >= turrets.Length)
            _shootTurn = 0;

        _lastShotTime = Time.time;
        return true;
    }
}