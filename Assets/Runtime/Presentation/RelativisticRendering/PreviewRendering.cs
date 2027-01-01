using UnityEngine;
using UnityEngine.Serialization;

public class PreviewRendering : MonoBehaviour
{
    [SerializeField, FormerlySerializedAs("start")]
    private Transform _start;
    [SerializeField, FormerlySerializedAs("end")]
    private Transform _end;
    [SerializeField, FormerlySerializedAs("transformLerpSpeed")]
    private float _transformLerpSpeed = 1f;
    [SerializeField, FormerlySerializedAs("lerpTransforms")]
    private bool _lerpTransforms = true;

    [SerializeField, FormerlySerializedAs("speedOfLight")]
    private float _speedOfLight = 1f;
    [SerializeField, FormerlySerializedAs("startSpeed")]
    private float _startSpeed = -1f;
    [SerializeField, FormerlySerializedAs("endSpeed")]
    private float _endSpeed = 1f;
    [SerializeField, FormerlySerializedAs("velocityLerpSpeed")]
    private float _velocityLerpSpeed = 0.5f;
    [SerializeField, FormerlySerializedAs("changeSkyboxMaterial")]
    private bool _changeSkyboxMaterial;

    [Tooltip("Seconds spent easing position direction when the velocity sign flips.")]
    [SerializeField, FormerlySerializedAs("directionTransitionTime")]
    private float _directionTransitionTime = 1f;

    // Position along the _start->_end path, wrapping in [0, 1).
    private float _transformT;
    // -1..1 signed speed multiplier for position movement; smoothly eased
    // whenever the velocity's sign changes.
    private float _currentDirection = 1f;
    private float _directionVelocity;

    // Drives the smoothly oscillating relative-velocity value.
    private float _velocityPhase;
    private float _previousVelocitySign = 1f;

    private Transform[] _children;
    private Material[] _childMaterials;
    private Vector3 _velocityDir;

    private Material _skyboxMaterial;

    private void Start()
    {
        if (_start == null || _end == null)
        {
            enabled = false;
            return;
        }

        _children = new Transform[transform.childCount];
        _childMaterials = new Material[transform.childCount];
        for (int i = 0; i < transform.childCount; i++)
        {
            _children[i] = transform.GetChild(i);
            _childMaterials[i] = _children[i].GetComponent<MeshRenderer>().material;
            _childMaterials[i].SetFloat(ScaledSpaceVisuals.SpeedOfLightID, _speedOfLight);
        }
        _velocityDir = (_end.position - _start.position).normalized;
        if (RenderSettings.skybox != null)
        {
            _skyboxMaterial = Instantiate(RenderSettings.skybox);
            RenderSettings.skybox = _skyboxMaterial;
        }
    }

    private void OnDestroy()
    {
        if (_childMaterials == null)
        {
            return;
        }

        foreach (Material material in _childMaterials)
        {
            Destroy(material);
        }
    }

    private void Update()
    {
        _velocityPhase += Time.deltaTime * _velocityLerpSpeed;
        float velocityT = (Mathf.Sin(_velocityPhase) + 1f) * 0.5f;

        // Signed speed the velocity is currently moving at (matches the
        // Lerp used for the material vector below): negative while easing
        // toward _startSpeed, positive while easing toward _endSpeed.
        float signedVelocity = Mathf.Lerp(_startSpeed, _endSpeed, velocityT);
        float velocitySign = signedVelocity >= 0f ? 1f : -1f;

        // Whenever the velocity's sign flips, retarget the position
        // direction to match it. SmoothDamp eases the change instead of
        // snapping, so it doesn't look abrupt even on an instant flip.
        if (velocitySign != _previousVelocitySign)
        {
            _previousVelocitySign = velocitySign;
        }

        if (_lerpTransforms)
        {
            _currentDirection = Mathf.SmoothDamp(_currentDirection, velocitySign, ref _directionVelocity, _directionTransitionTime);
            _transformT += Time.deltaTime * _transformLerpSpeed * _currentDirection; // flip current direction since its relativeVelocity
            // Wrap into [0, 1) rather than clamping/bouncing.
            _transformT = Mathf.Repeat(_transformT, 1f);
        }

        int childCount = _children.Length;
        for (int i = 0; i < childCount; i++)
        {
            // Spread _children evenly around the loop and let each wrap
            // independently once it reaches the _end of the path.
            float phaseOffset = childCount > 0 ? (i / (float)childCount) : 0f;
            float childT = Mathf.Repeat(_transformT + phaseOffset, 1f);

            _children[i].SetPositionAndRotation(
                Vector3.Lerp(_start.position, _end.position, childT),
                Quaternion.Slerp(_start.rotation, _end.rotation, childT));

            _childMaterials[i].SetVector(ScaledSpaceVisuals.ObserverVelocityID, _velocityDir * signedVelocity);
        }
        if (_changeSkyboxMaterial && _skyboxMaterial != null)
        {
            _skyboxMaterial.SetFloat(ScaledSpaceVisuals.SpeedOfLightID, _speedOfLight);
            _skyboxMaterial.SetVector(ScaledSpaceVisuals.ObserverVelocityID, _velocityDir * signedVelocity);
        }
    }
}
