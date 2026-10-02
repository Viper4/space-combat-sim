using System;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.Serialization;
using System.Collections.Generic;

public class AlertSystem : MonoBehaviour
{
[FormerlySerializedAs("radar")]
    [SerializeField]
    private Radar _radar;


[FormerlySerializedAs("lockAudioSource")]
    [SerializeField]
    private AudioSource _lockAudioSource;
[FormerlySerializedAs("contactAudioSource")]
    [SerializeField]
    private AudioSource _contactAudioSource;
[FormerlySerializedAs("radarLockClip")]
    [SerializeField]
    private AudioClip _radarLockClip;
[FormerlySerializedAs("missileLockClip")]
    [SerializeField]
    private AudioClip _missileLockClip;
[FormerlySerializedAs("contactClip")]
    [SerializeField]
    private AudioClip _contactClip;
[FormerlySerializedAs("specialContactClip")]
    [SerializeField]
    private AudioClip _specialContactClip;


[FormerlySerializedAs("alertButtons")]
    [SerializeField]
    private Button[] _alertButtons;
    private bool[] _alertMutes;
    private Dictionary<string, int> alertMap = new Dictionary<string, int>();

[FormerlySerializedAs("unmutedColor")]
    [SerializeField]
    private Color _unmutedColor = Color.red;
[FormerlySerializedAs("mutedColor")]
    [SerializeField]
    private Color _mutedColor = Color.softRed;

    private void Awake()
    {
        _radar.OnRadarLockChange += UpdateRadarLock;
        _radar.OnMissileLockChange += UpdateMissileLock;

        _alertMutes = new bool[_alertButtons.Length];
        foreach (Button button in _alertButtons)
        {
            int index = Array.IndexOf(_alertButtons, button);
            alertMap.Add(button.name, index);
            button.onClick.AddListener(() => OnClickAlertButton(index));
        }
    }

    private void OnDestroy()
    {
        _radar.OnRadarLockChange -= UpdateRadarLock;
        _radar.OnMissileLockChange -= UpdateMissileLock;
        alertMap.Clear();
        for(int i = 0; i < _alertButtons.Length; i++)
        {
            _alertButtons[i].onClick.RemoveAllListeners();
        }
    }

    public void NewContact()
    {
        if (!_radar.IsEnabled)
            return;
        _contactAudioSource.Stop();
        _contactAudioSource.clip = _contactClip;
        _contactAudioSource.Play();
    }

    public void NewSpecialContact()
    {
        if (!_radar.IsEnabled)
            return;
        _contactAudioSource.Stop();
        _contactAudioSource.clip = _specialContactClip;
        _contactAudioSource.Play();
    }

    private void UpdateRadarLock()
    {
        if (!_radar.IsEnabled)
            return;
        if (_radar.radarLocks > 0)
        {
            if (_lockAudioSource.clip != _radarLockClip)
                _lockAudioSource.clip = _radarLockClip;
            if (alertMap.TryGetValue("Radar Lock", out int index))
            {
                _alertButtons[index].gameObject.SetActive(true);
                _lockAudioSource.mute = _alertMutes[index];
            }
            if (!_lockAudioSource.mute && !_lockAudioSource.isPlaying)
                _lockAudioSource.Play();
        }
        else if (_radar.radarLocks <= 0)
        {
            if (_radar.missileLocks <= 0)
            {
                _lockAudioSource.Stop();
            }
            else
            {
                UpdateMissileLock(); // Shouldn't cause stack overflow since it will take the >0 path
            }
            if (alertMap.TryGetValue("Radar Lock", out int index))
            {
                _alertButtons[index].gameObject.SetActive(false);
            }
        }
    }

    private void UpdateMissileLock()
    {
        if (!_radar.IsEnabled)
            return;
        if (_radar.missileLocks > 0)
        {
            if (_lockAudioSource.clip != _missileLockClip)
                _lockAudioSource.clip = _missileLockClip;
            if (alertMap.TryGetValue("Missile Lock", out int index))
            {
                _alertButtons[index].gameObject.SetActive(true);
                _lockAudioSource.mute = _alertMutes[index];
            }
            if (!_lockAudioSource.mute && !_lockAudioSource.isPlaying)
                _lockAudioSource.Play();
        }
        else if (_radar.missileLocks <= 0)
        {
            if (_radar.radarLocks <= 0)
            {
                _lockAudioSource.Stop();
            }
            else
            {
                UpdateRadarLock(); // Shouldn't cause stack overflow since it will take the >0 path
            }
            if (alertMap.TryGetValue("Missile Lock", out int index))
            {
                _alertButtons[index].gameObject.SetActive(false);
            }
        }
    }

    public void SetAlert(string name, bool value)
    {
        if (alertMap.TryGetValue(name, out int index))
        {
            if (_alertButtons[index].gameObject.activeSelf != value)
            {
                _alertButtons[index].gameObject.SetActive(value);
                if (_alertButtons[index].TryGetComponent<AudioSource>(out var alertAudioSource))
                {
                    if (alertAudioSource.isActiveAndEnabled && !alertAudioSource.isPlaying)
                    {
                        alertAudioSource.Play();
                    }
                }
            }
        }
    }

    private void OnClickAlertButton(int index)
    {
        if (index < 0 || index >= _alertButtons.Length)
            return;
        _alertMutes[index] = !_alertMutes[index];
        _alertButtons[index].image.color = _alertMutes[index] ? _mutedColor : _unmutedColor;
        switch (_alertButtons[index].name)
        {
            case "Radar Lock":
                _lockAudioSource.mute = _alertMutes[index];
                break;
            case "Missile Lock":
                _lockAudioSource.mute = _alertMutes[index];
                break;
            default:
                if (_alertButtons[index].TryGetComponent<AudioSource>(out var alertAudioSource))
                {
                    alertAudioSource.mute = _alertMutes[index];
                }
                break;
        }
    }
}