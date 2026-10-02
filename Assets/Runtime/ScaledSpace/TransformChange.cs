using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class TransformChange : MonoBehaviour
{
    public delegate void TransformChangeEvent();
    public event TransformChangeEvent OnTransformChange;
    public event TransformChangeEvent OnPositionChange;
    public event TransformChangeEvent OnRotationChange;


[FormerlySerializedAs("trackPosition")]
    [SerializeField]
    private bool _trackPosition;
[FormerlySerializedAs("trackRotation")]
    [SerializeField]
    private bool _trackRotation;

    private Vector3 _lastPosition;
    private Quaternion _lastRotation;

    public virtual void TransformChanged()
    {
        OnTransformChange?.Invoke();
    }

    public virtual void PositionChanged()
    {
        OnPositionChange?.Invoke();
    }

    public virtual void RotationChanged()
    {
        OnRotationChange?.Invoke();
    }

    private void Start()
    {
        _lastPosition = transform.position;
        _lastRotation = transform.rotation;
    }

    private void FixedUpdate()
    {
        bool differentPosition = _trackPosition && (transform.position - _lastPosition).sqrMagnitude > 0.001f;
        bool differentRotation = _trackRotation && transform.rotation != _lastRotation;
        if(differentPosition || differentRotation)
        {
            TransformChanged();
        }
        if(differentPosition)
        {
            _lastPosition = transform.position;
            PositionChanged();
        }
        if(differentRotation)
        {
            _lastRotation = transform.rotation;
            RotationChanged();
        }
    }

    private void OnDestroy()
    {
        OnTransformChange = null;
        OnPositionChange = null;
        OnRotationChange = null;
    }
}