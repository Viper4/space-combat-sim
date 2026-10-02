using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;

public class RadarUI : MonoBehaviour
{
[FormerlySerializedAs("radar")]
    [SerializeField]
    private Radar _radar;
[FormerlySerializedAs("ship")]
    [SerializeField]
    private Ship _ship;


[FormerlySerializedAs("iconRadii")]
    [SerializeField]
    private float[] _iconRadii;
[FormerlySerializedAs("iconParent")]
    [SerializeField]
    private GameObject _iconParent;
[FormerlySerializedAs("passiveEmissionIndicator")]
    [SerializeField]
    private GameObject _passiveEmissionIndicator;
[FormerlySerializedAs("activeRadarIndicator")]
    [SerializeField]
    private GameObject _activeRadarIndicator;
[FormerlySerializedAs("hologramScale")]
    [SerializeField]
    private Vector3 _hologramScale;


[FormerlySerializedAs("shipIcon")]
    [SerializeField]
    private GameObject _shipIcon;
[FormerlySerializedAs("friendlyShipColor")]
    [SerializeField]
    private Color _friendlyShipColor;
[FormerlySerializedAs("friendlyShipEmission")]
    [SerializeField]
    private Color _friendlyShipEmission;
[FormerlySerializedAs("hostileShipColor")]
    [SerializeField]
    private Color _hostileShipColor;
[FormerlySerializedAs("hostileShipEmission")]
    [SerializeField]
    private Color _hostileShipEmission;


[FormerlySerializedAs("pointIcon")]
    [SerializeField]
    private GameObject _pointIcon;


[FormerlySerializedAs("friendlyProjectileColor")]
    [SerializeField]
    private Color _friendlyProjectileColor;
[FormerlySerializedAs("friendlyProjectileEmission")]
    [SerializeField]
    private Color _friendlyProjectileEmission;
[FormerlySerializedAs("hostileProjectileColor")]
    [SerializeField]
    private Color _hostileProjectileColor;
[FormerlySerializedAs("hostileProjectileEmission")]
    [SerializeField]
    private Color _hostileProjectileEmission;


[FormerlySerializedAs("realScaleIcon")]
    [SerializeField]
    private GameObject _realScaleIcon;
[FormerlySerializedAs("celestialBodyColor")]
    [SerializeField]
    private Color _celestialBodyColor;
[FormerlySerializedAs("celestialBodyEmission")]
    [SerializeField]
    private Color _celestialBodyEmission;

[FormerlySerializedAs("activeAnimationSpeed")]
    [SerializeField]
    private float _activeAnimationSpeed = 0.5f;

    private void Start()
    {
        if (_ship != null)
        {
            RadarIcon newIcon = Instantiate(_shipIcon, _iconParent.transform).GetComponent<RadarIcon>();
            newIcon.Init(_iconParent.transform.position, transform.rotation, _friendlyShipColor, _friendlyShipEmission, "", true);
            _ship.radarTarget.radarIcon = newIcon;
        }
    }

    private void LateUpdate()
    {
        if (!_radar.IsEnabled)
        {
            if (_iconParent.activeSelf)
                _iconParent.SetActive(false);
            return;
        }

        if (!_iconParent.activeSelf)
            _iconParent.SetActive(true);
        
        double radarRange = _radar.GetCurrentRange();
        double passiveEmissionRadius = _ship.radarTarget.GetEmissionTriggerRadius();
        if (passiveEmissionRadius <= 0.0 && _passiveEmissionIndicator.activeSelf)
        {
            _passiveEmissionIndicator.SetActive(false);
        }
        else
        {
            if (!_passiveEmissionIndicator.activeSelf)
                _passiveEmissionIndicator.SetActive(true);
            _passiveEmissionIndicator.transform.localScale = (float)(passiveEmissionRadius / radarRange) * Vector3.one;
        }

        if (_radar.IsActive)
        {
            _activeRadarIndicator.transform.localScale += _activeAnimationSpeed * Time.deltaTime * Vector3.one;
            if (_activeRadarIndicator.transform.localScale.sqrMagnitude > 3) // (1, 1, 1)
                _activeRadarIndicator.transform.localScale = Vector3.zero;
        }

        foreach(RadarTarget radarTarget in _radar.GetAllDetectedTargets())
        {
            Vector3d relativePosition = radarTarget.scaledRigidbody.scaledTransform.realPosition - _ship.scaledRigidbody.scaledTransform.realPosition;
            double distance = relativePosition.magnitude;
            Vector3d direction = relativePosition / distance;
            
            // Display on _radar hologram
            Vector3 offset = direction.ToVector3() * (float)(distance / radarRange * 0.5);
            offset.x *= _hologramScale.x;
            offset.y *= _hologramScale.y;
            offset.z *= _hologramScale.z;
            Vector3 iconScale = 2 * _iconRadii[_radar.emitLevel] * Vector3.one;
            string iconText = "";

            if (radarTarget.radarIcon != null)
            {
                switch (radarTarget.tag)
                {
                    case "Ship":
                        iconText = radarTarget.transform.name + "\n" + SpaceMath.DistanceToFormattedString(distance, "F2");
                        break;
                    case "Projectile":
                        iconText = "PRJ\n" + SpaceMath.DistanceToFormattedString(distance, "F2");
                        break;
                    case "Torpedo":
                        iconText = "TRP\n" + SpaceMath.DistanceToFormattedString(distance, "F2");
                        break;
                    case "CelestialBody":
                        Vector3d realScale = radarTarget.scaledRigidbody.scaledTransform.realScale;
                        iconScale = new Vector3(
                            (float)(realScale.x / radarRange * _hologramScale.x),
                            (float)(realScale.y / radarRange * _hologramScale.y),
                            (float)(realScale.z / radarRange * _hologramScale.z)
                        );
                        break;
                }
                radarTarget.radarIcon.UpdateIcon(
                    _iconParent.transform.position + offset, 
                    radarTarget.transform.rotation, 
                    iconText);
                radarTarget.radarIcon.model.localScale = iconScale;
            }
            else
            {
                RadarIcon newIcon;
                Color iconColor;
                Color iconEmission;
                switch (radarTarget.tag)
                {
                    case "Ship":
                        iconText = radarTarget.transform.name + "\n" + SpaceMath.DistanceToFormattedString(distance, "F2");
                        newIcon = Instantiate(_shipIcon, _iconParent.transform).GetComponent<RadarIcon>();
                        if (radarTarget.team == _ship.radarTarget.team)
                        {
                            iconColor = _friendlyShipColor;
                            iconEmission = _friendlyShipEmission;
                        }
                        else
                        {
                            iconColor = _hostileShipColor;
                            iconEmission = _hostileShipEmission;
                        }
                        break;
                    case "Projectile":
                        iconText = "PRJ\n" + SpaceMath.DistanceToFormattedString(distance, "F2");
                        newIcon = Instantiate(_pointIcon, _iconParent.transform).GetComponent<RadarIcon>();
                        if (radarTarget.team == _ship.radarTarget.team)
                        {
                            iconColor = _friendlyProjectileColor;
                            iconEmission = _friendlyProjectileEmission;
                        }
                        else
                        {
                            iconColor = _hostileProjectileColor;
                            iconEmission = _hostileProjectileEmission;
                        }
                        break;
                    case "Torpedo":
                        iconText = "TRP\n" + SpaceMath.DistanceToFormattedString(distance, "F2");
                        newIcon = Instantiate(_pointIcon, _iconParent.transform).GetComponent<RadarIcon>();
                        if (radarTarget.team == _ship.radarTarget.team)
                        {
                            iconColor = _friendlyProjectileColor;
                            iconEmission = _friendlyProjectileEmission;
                        }
                        else
                        {
                            iconColor = _hostileProjectileColor;
                            iconEmission = _hostileProjectileEmission;
                        }
                        break;
                    case "CelestialBody":
                        newIcon = Instantiate(_realScaleIcon, _iconParent.transform).GetComponent<RadarIcon>();
                        iconColor = _celestialBodyColor;
                        iconEmission = _celestialBodyEmission;
                        Vector3d realScale = radarTarget.scaledRigidbody.scaledTransform.realScale;
                        iconScale = new Vector3(
                            (float)(realScale.x / radarRange * _hologramScale.x),
                            (float)(realScale.y / radarRange * _hologramScale.y),
                            (float)(realScale.z / radarRange * _hologramScale.z)
                        );
                        break;
                    default:
                        newIcon = Instantiate(_realScaleIcon, _iconParent.transform).GetComponent<RadarIcon>();
                        iconColor = Color.white;
                        iconEmission = Color.white;
                        double realRadius = radarTarget.scaledRigidbody.scaledTransform.realRadius;
                        iconScale = new Vector3(
                            (float)(realRadius / radarRange * _hologramScale.x),
                            (float)(realRadius / radarRange * _hologramScale.y),
                            (float)(realRadius / radarRange * _hologramScale.z)
                        );
                        break;
                }
                newIcon.model.localScale = iconScale;

                newIcon.Init(
                    _iconParent.transform.position + offset, 
                    radarTarget.transform.rotation, 
                    iconColor, 
                    iconEmission, 
                    iconText,
                    false
                );
                radarTarget.radarIcon = newIcon;
            }

            if (HUDSystem.Instance.radarHudActive)
            {
                Vector3d relativeAcceleration = radarTarget.scaledRigidbody.acceleration - _ship.scaledRigidbody.acceleration;
                Vector3d relativeVelocity = radarTarget.scaledRigidbody.velocity - _ship.scaledRigidbody.velocity;
                // Negative closing => moving away, Positive closing => coming closer
                double closingVelocity = -Vector3d.Dot(relativeVelocity, direction);
                double closingAcceleration = -Vector3d.Dot(relativeAcceleration, direction);

                double arrivalTime = SpaceMath.CalculateArrivalTime(distance, closingVelocity, closingAcceleration);

                string ETA = arrivalTime < 0.0 ? "Never" : SpaceMath.SecondsToFormattedString(arrivalTime, "F2");
                string details = "<b>" + radarTarget.name + "</b>" +
                    "\nDST " + SpaceMath.DistanceToFormattedString(distance, "F2") +
                    "\nSPD " + SpaceMath.SpeedToFormattedString((float)radarTarget.scaledRigidbody.velocity.magnitude, "F2") +
                    "\nCLS " + SpaceMath.SpeedToFormattedString(closingVelocity, "F2") +
                    "\nETA " + ETA;

                double predictTime = arrivalTime < 0.0 ? distance * 0.0025f : arrivalTime;
                Vector3d predictedPosition = radarTarget.scaledRigidbody.scaledTransform.realPosition + 
                                             radarTarget.scaledRigidbody.velocity * predictTime + 
                                             0.5 * predictTime * predictTime * radarTarget.scaledRigidbody.acceleration;

                if (!HUDSystem.Instance.UpdateObject(radarTarget, details, predictedPosition))
                {
                    HUDObject newHUDObject = HUDSystem.Instance.CreateObject(radarTarget, details, predictedPosition);
                    switch (radarTarget.transform.tag)
                    {
                        case "Ship":
                            if (radarTarget.team == _ship.radarTarget.team)
                            {
                                newHUDObject.SetColor(_friendlyShipColor);
                            }
                            else
                            {
                                newHUDObject.SetColor(_hostileShipColor);
                            }
                            break;
                        case "Projectile":
                            if (radarTarget.team == _ship.radarTarget.team)
                            {
                                newHUDObject.SetColor(_friendlyProjectileColor);
                            }
                            else
                            {
                                newHUDObject.SetColor(_hostileProjectileColor);
                            }
                            break;
                        case "Torpedo":
                            if (radarTarget.team == _ship.radarTarget.team)
                            {
                                newHUDObject.SetColor(_friendlyProjectileColor);
                            }
                            else
                            {
                                newHUDObject.SetColor(_hostileProjectileColor);
                            }
                            break;
                        case "CelestialBody":
                            newHUDObject.SetColor(_celestialBodyColor);
                            break;
                        default:
                            newHUDObject.SetColor(Color.white);
                            break;
                    }
                }
            }
        }
    }

    public void SetRange()
    {
        _activeRadarIndicator.SetActive(_radar.IsActive);
        _ship.radarTarget.radarIcon.model.gameObject.SetActive(_radar.IsActive);
        _ship.radarTarget.radarIcon.model.localScale = 2 * _iconRadii[_radar.emitLevel] * Vector3.one;
    }
}