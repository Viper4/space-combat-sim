using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(AudioSource))]
public class AudioManipulation : MonoBehaviour
{
[FormerlySerializedAs("setPitchOnAwake")]
    [SerializeField]
    private bool _setPitchOnAwake = true;
[FormerlySerializedAs("setVolumeOnAwake")]
    [SerializeField]
    private bool _setVolumeOnAwake = true;
[FormerlySerializedAs("pitchRange")]
    [SerializeField]
    private float[] _pitchRange = new float[] { 1, 1 };
[FormerlySerializedAs("volumeRange")]
    [SerializeField]
    private float[] _volumeRange = new float[] { 1, 1 };
    private AudioSource _audioSource;

    private void Awake()
    {
        _audioSource = GetComponent<AudioSource>();
        if (_setPitchOnAwake)
            _audioSource.pitch = Random.Range(_pitchRange[0], _pitchRange[1]);
        if (_setVolumeOnAwake)
            _audioSource.volume = Random.Range(_volumeRange[0], _volumeRange[1]);
    }

    public void ChangePitch()
    {
        _audioSource.pitch = Random.Range(_pitchRange[0], _pitchRange[1]);
    }

    public void ChangeVolume()
    {
        _audioSource.volume = Random.Range(_volumeRange[0], _volumeRange[1]);
    }

    public void ResetPlay(bool change)
    {
        if (_audioSource.isPlaying)
            _audioSource.Stop();
        if (change)
        {
            ChangePitch();
            ChangeVolume();
        }
        _audioSource.Play();
    }

    public void TryPlay(bool change)
    {
        if (_audioSource.isPlaying)
            return;
        if (change)
        {
            ChangePitch();
            ChangeVolume();
        }
        _audioSource.Play();
    }
}