using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;
using System;
using System.Collections.Generic;

public class ScaledTransform : MonoBehaviour
{
    [Header("World Transform")]
    private ScaledRigidbody _scaledRigidbody;
    private FloatingWorldOrigin _physicsOrigin;
    private Vector3d _unityStartRealPosition;
    private Vector3d _unityFrameDisplacement;
    private Vector3 _unityStartPosition;
    private bool _unityStepPending;
    private long _sampledPhysicsStep = -1;
    private Vector3d _stepStartRealPosition;
    private double _physicsRadiusAtAwake;
    private double _scaleAtAwake;
    private double _terrainRadiusMultiplier;

    internal bool UsesLocalPhysicsFrame { get; private set; }
    internal bool HasLocalCollisionGeometry
    {
        get
        {
            if (!UsesLocalPhysicsFrame || (_scaledRigidbody != null && !_scaledRigidbody.attachedRigidbody.detectCollisions))
            {
                return false;
            }

            foreach (Collider collider in trackedColliders)
            {
                if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy)
                {
                    return true;
                }
            }
            return false;
        }
    }
    internal double PhysicsRadius => _terrainRadiusMultiplier > 0.0
        ? MaxScale * _terrainRadiusMultiplier
        : (_scaleAtAwake > 0.0 ? _physicsRadiusAtAwake * (MaxScale / _scaleAtAwake) : realRadius);

    private double MaxScale => Math.Max(_realScale.x, Math.Max(_realScale.y, _realScale.z));

    [SerializeField]
    private Vector3d _realPosition; // Actual world position
    public Vector3d realPosition
    {
        get
        {
            return _realPosition;
        }
        set
        {
            if (!double.IsFinite(value.x) || !double.IsFinite(value.y) || !double.IsFinite(value.z))
            {
                return;
            }

            _realPosition = value;
            if (!UsesLocalPhysicsFrame || _physicsOrigin == null)
            {
                return;
            }

            WriteLocalPose(_physicsOrigin.scaledTransform.realPosition);
            if (_unityStepPending)
            {
                _unityStartRealPosition = _realPosition - _unityFrameDisplacement;
                _unityStartPosition = _scaledRigidbody.attachedRigidbody.position;
            }
        }
    }
    [SerializeField]
    private Vector3d _realScale = Vector3d.one; // Actual world scale
    public Vector3d realScale
    {
        get
        {
            return _realScale;
        }
        set
        {
            if (!double.IsFinite(value.x) || !double.IsFinite(value.y) || !double.IsFinite(value.z)
                || value.x <= 0.0 || value.y <= 0.0 || value.z <= 0.0
                || Math.Max(value.x, Math.Max(value.y, value.z)) > float.MaxValue)
            {
                return;
            }

            _realScale = value;
        }
    }
    [Header("Visual Scaling")]
    [SerializeField]
    private bool _useRealScaleForRadius = false;
    [SerializeField]
    private Renderer[] _worldSpaceOnlyRenderers = Array.Empty<Renderer>();
    [SerializeField]
    [Tooltip("Distant renderers and render-space query colliders are disabled at screen sizes below this")]
    private float _minScreenPixelSize = 3f;
    [SerializeField]
    private double _scaleFactor = 1.0;

    [Header("Scaled-Space Settings")]
    [HideInInspector]
    public int index = -1;
    [HideInInspector]
    public bool visible = true;
    [HideInInspector]
    public Collider[] trackedColliders;
    [HideInInspector]
    public Renderer[] trackedRenderers;
    private int[] _originalColliderLayers;
    private int[] _originalRendererLayers;

    public int scaledSpaceLayer = 3;
    public bool inScaledSpace = false;
    public float worldSpaceThreshold = 3900;
    public float scaledSpaceThreshold = 4100;
    public double realRadius = -1.0;

    public Action<double> OnChangeScaleFactor;

    private void Awake()
    {
        TryGetComponent(out _scaledRigidbody);

        ResetVisualComponents();
        SetTrackedComponentsActive(visible);
        UpdateRealRadius();
        _physicsRadiusAtAwake = realRadius;
        _scaleAtAwake = MaxScale;
        SelectPhysicsFrame(FloatingWorldOrigin.Instance);
        UpdateVisualComponents();
    }

    private void OnEnable()
    {
        if (ScaledSpacePhysics.Instance != null)
        {
            ScaledSpacePhysics.Instance.RegisterTransform(this);
        }

        if (ScaledSpaceVisuals.Instance != null)
        {
            ScaledSpaceVisuals.Instance.RegisterScaledTransform(this);
        }
    }

    private void OnDisable()
    {
        _unityStepPending = false;
        if (ScaledSpacePhysics.Instance != null)
        {
            ScaledSpacePhysics.Instance.UnregisterTransform(this);
        }

        if (ScaledSpaceVisuals.Instance != null)
        {
            ScaledSpaceVisuals.Instance.UnregisterScaledTransform(this);
        }
    }

    private void Start()
    {
        if (index < 0 && ScaledSpaceVisuals.Instance != null)
        {
            ScaledSpaceVisuals.Instance.RegisterScaledTransform(this);
        }
    }

    private void OnValidate()
    {
        if (trackedColliders == null || trackedRenderers == null)
        {
            GetVisualComponents();
        }

        if (Camera.main != null)
        {
            UpdateTransformEditor();
        }
    }

    private void GetVisualComponents()
    {
        Transform[] allChildren = GetComponentsInChildren<Transform>(true);
        List<Collider> tempColliders = new List<Collider>();
        List<Renderer> tempRenderers = new List<Renderer>();

        for (int i = 0; i < allChildren.Length; i++)
        {
            Collider[] colliders = allChildren[i].GetComponents<Collider>();
            Renderer[] renderers = allChildren[i].GetComponents<Renderer>();
            if (colliders.Length > 0)
            {
                for (int j = 0; j < colliders.Length; j++)
                {
                    if (!colliders[j].isTrigger)
                    {
                        tempColliders.Add(colliders[j]);
                    }
                }
            }
            if (renderers.Length > 0)
            {
                tempRenderers.AddRange(renderers);
            }
        }

        trackedColliders = tempColliders.ToArray();
        trackedRenderers = tempRenderers.ToArray();
    }

    public void ResetVisualComponents(int originalLayer = -1)
    {
        GetVisualComponents();
        _originalColliderLayers = new int[trackedColliders.Length];
        _originalRendererLayers = new int[trackedRenderers.Length];

        if (originalLayer < 0)
        {
            for (int i = 0; i < trackedColliders.Length; i++)
            {
                _originalColliderLayers[i] = trackedColliders[i].gameObject.layer;
            }
            for (int i = 0; i < trackedRenderers.Length; i++)
            {
                _originalRendererLayers[i] = trackedRenderers[i].gameObject.layer;
            }
        }
        else
        {
            for (int i = 0; i < trackedColliders.Length; i++)
            {
                _originalColliderLayers[i] = originalLayer;
            }
            for (int i = 0; i < trackedRenderers.Length; i++)
            {
                _originalRendererLayers[i] = originalLayer;
            }
        }
    }

    private void SetTrackedComponentsActive(bool value)
    {
        // Disable/enable colliders
        for (int i = 0; i < trackedColliders.Length; i++)
        {
            if (trackedColliders[i] == null)
            {
                continue;
            }

            trackedColliders[i].enabled = value;
        }

        // Disable/enable renderers
        for (int i = 0; i < trackedRenderers.Length; i++)
        {
            if (trackedRenderers[i] == null)
            {
                continue;
            }

            trackedRenderers[i].enabled = value;
        }

        visible = value;
    }

    private void FixedUpdate()
    {
        PreparePhysicsStep();
    }

    internal void PreparePhysicsStep()
    {
        if (_physicsOrigin == null || ScaledSpacePhysics.Instance == null)
        {
            return;
        }

        Vector3d frameEnd = _physicsOrigin.scaledTransform.realPosition;
        bool integratesInUnity = _scaledRigidbody != null && !_scaledRigidbody.active && !_scaledRigidbody.isKinematic;
        if (!integratesInUnity)
        {
            WriteLocalPose(frameEnd);
            return;
        }

        Vector3d frameStart = ScaledSpacePhysics.Instance.FrameStart;
        _unityStartRealPosition = _realPosition;
        _unityFrameDisplacement = frameEnd - frameStart;
        WriteLocalPose(frameStart);
        _unityStartPosition = _scaledRigidbody.attachedRigidbody.position;
        _scaledRigidbody.PrepareUnityVelocity(_physicsOrigin.scaledRigidbody.velocity);
        _unityStepPending = true;
    }

    internal void SampleStepStart(long step)
    {
        _sampledPhysicsStep = step;
        _stepStartRealPosition = _realPosition;
    }

    internal Vector3d GetStepStartRealPosition()
    {
        ScaledSpacePhysics physics = ScaledSpacePhysics.Instance;
        return physics != null && _sampledPhysicsStep == physics.ContactStep ? _stepStartRealPosition : _realPosition;
    }

    private void LateUpdate()
    {
        if (inScaledSpace && FloatingWorldOrigin.Instance != null && FloatingWorldOrigin.Instance.scaledTransform != this)
        {
            UpdateInScaledSpace(FloatingWorldOrigin.Instance.scaledTransform.realPosition);
        }
    }

    private void UpdateTransformEditor()
    {
        // Assume main camera is the origin while in editor
        if (Camera.main.transform == transform)
        {
            return;
        }

        Vector3d originPosition = Camera.main.transform.position.ToVector3d();
        // Dont do switching logic in editor since we dont have floating world origin
        if (inScaledSpace)
        {
            UpdateInScaledSpace(originPosition);
        }
        else
        {
            WriteLocalPose(originPosition);
        }
        UpdateRealRadius();
    }

    internal void CapturePhysicsPose()
    {
        if (!_unityStepPending)
        {
            return;
        }

        // Keep the exact start pose and add PhysX's change in local meters plus the origin's motion.
        Vector3d unityDisplacement = _scaledRigidbody.attachedRigidbody.position.ToVector3d() - _unityStartPosition.ToVector3d();
        _realPosition = _unityStartRealPosition + (_unityFrameDisplacement + unityDisplacement);
        _scaledRigidbody.CaptureUnityVelocity();
        _unityStepPending = false;
    }

    internal void SelectPhysicsFrame(FloatingWorldOrigin origin)
    {
        bool isOrigin = origin != null && origin.scaledTransform == this;
        double boundary = UsesLocalPhysicsFrame ? Math.Max(worldSpaceThreshold, scaledSpaceThreshold) : worldSpaceThreshold;
        boundary = double.IsFinite(boundary) ? Math.Max(0.0, boundary) : 0.0;
        if (_terrainRadiusMultiplier > 0.0)
        {
            boundary += PhysicsRadius;
        }

        bool local = origin != null && (isOrigin
            || (_realPosition - origin.scaledTransform.realPosition).sqrMagnitude <= boundary * boundary);

        bool changed = local != UsesLocalPhysicsFrame || local == inScaledSpace || (local && _physicsOrigin != origin);
        UsesLocalPhysicsFrame = local;
        _physicsOrigin = local ? origin : null;
        if (_scaledRigidbody != null)
        {
            _scaledRigidbody.SelectPhysicsFrame(local, isOrigin);
        }

        if (!changed)
        {
            return;
        }

        inScaledSpace = !local;
        if (local)
        {
            if (!visible)
            {
                SetTrackedComponentsActive(true);
            }

            WriteLocalPose(origin.scaledTransform.realPosition);
        }
        UpdateVisualComponents();
    }

    internal void UseTerrainSurface(double radiusMultiplier)
    {
        if (double.IsFinite(radiusMultiplier) && radiusMultiplier > 0.0)
        {
            _terrainRadiusMultiplier = radiusMultiplier;
        }
    }

    private void CheckVisibility(double sqrDistance)
    {
        double sqrPixelSize = SpaceMath.CalculateSquarePixelSize(sqrDistance, realRadius);
        if (sqrPixelSize < _minScreenPixelSize * _minScreenPixelSize)
        {
            if (visible)
            {
                SetTrackedComponentsActive(false);
            }

            transform.position = Vector3.zero; // Reduce risk of floating point errors
            return;
        }

        if (!visible)
        {
            SetTrackedComponentsActive(true);
            if (ScaledSpaceVisuals.Instance != null)
            {
                ScaledSpaceVisuals.Instance.UpdateScaleFactors();
            }
        }
    }

    private void UpdateInScaledSpace(Vector3d originPosition)
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }
        // visualPosition = renderCamPos + scaledOffset
        // scaledOffset = (realPosition - realCamPos) / scale
        Vector3d renderCamPos = camera.transform.position.ToVector3d();
        Vector3d offset = (_realPosition - originPosition) - renderCamPos;

        CheckVisibility(offset.sqrMagnitude);
        if (visible)
        {
            transform.position = (renderCamPos + (offset / _scaleFactor)).ToVector3();
            transform.localScale = (_realScale / _scaleFactor).ToVector3();
        }
    }

    private void WriteLocalPose(Vector3d originPosition)
    {
        transform.localScale = _realScale.ToVector3();
        Vector3 localPosition = (_realPosition - originPosition).ToVector3();
        if (_scaledRigidbody != null && Application.isPlaying && !_scaledRigidbody.attachedRigidbody.position.Equals(localPosition))
        {
            _scaledRigidbody.attachedRigidbody.position = localPosition;
        }

        if (!transform.position.Equals(localPosition))
        {
            transform.position = localPosition;
        }
    }

    public void UpdateVisualComponents()
    {
        if (inScaledSpace)
        {
            for (int i = 0; i < trackedColliders.Length; i++)
            {
                if (trackedColliders[i] == null)
                {
                    continue;
                }

                trackedColliders[i].gameObject.layer = scaledSpaceLayer;
            }
            for (int i = 0; i < trackedRenderers.Length; i++)
            {
                if (trackedRenderers[i] == null)
                {
                    continue;
                }

                trackedRenderers[i].gameObject.layer = scaledSpaceLayer;
            }
        }
        else
        {
            for (int i = 0; i < trackedColliders.Length; i++)
            {
                if (trackedColliders[i] == null)
                {
                    continue;
                }

                trackedColliders[i].gameObject.layer = _originalColliderLayers[i];
            }
            for (int i = 0; i < trackedRenderers.Length; i++)
            {
                if (trackedRenderers[i] == null)
                {
                    continue;
                }

                trackedRenderers[i].gameObject.layer = _originalRendererLayers[i];
            }
        }

        if (_worldSpaceOnlyRenderers == null)
        {
            return;
        }

        foreach (Renderer renderer in _worldSpaceOnlyRenderers)
        {
            if (renderer != null)
            {
                renderer.enabled = !inScaledSpace;
            }
        }
    }

    public void UpdateRealRadius()
    {
        // Update realRadius
        if (trackedRenderers.Length > 0 && !_useRealScaleForRadius)
        {
            bool boundsSet = false;
            Bounds combinedBounds = new Bounds();
            for (int i = 0; i < trackedRenderers.Length; i++)
            {
                if (trackedRenderers[i] == null || !trackedRenderers[i].enabled)
                {
                    continue;
                }

                // Update realRadius
                if (!boundsSet)
                {
                    combinedBounds = trackedRenderers[i].bounds;
                    boundsSet = true;
                }
                else
                {
                    combinedBounds.Encapsulate(trackedRenderers[i].bounds);
                }
            }
            if (boundsSet)
            {
                realRadius = Mathf.Max(combinedBounds.extents.x, combinedBounds.extents.y, combinedBounds.extents.z);
                if (inScaledSpace && _scaleFactor > 0.0)
                {
                    realRadius *= _scaleFactor;
                }
            }
        }
        else
        {
            realRadius = Math.Max(Math.Max(_realScale.x, _realScale.y), _realScale.z) * 0.5; // Good enough estimate
        }
    }

    public Renderer[] CloneTrackedRenderers()
    {
        return (Renderer[])trackedRenderers.Clone();
    }

    public Collider[] CloneTrackedColliders()
    {
        return (Collider[])trackedColliders.Clone();
    }

    /// <summary>
    /// Transforms position from render space to real space for this ScaledTransform.
    /// </summary>
    /// <param name="renderPoint"></param>
    /// <returns>Vector3d realPoint</returns>
    public Vector3d TransformRenderPoint(Vector3 renderPoint)
    {
        Vector3d offset = (renderPoint - transform.position).ToVector3d();
        if (inScaledSpace)
        {
            offset *= _scaleFactor;
        }

        return _realPosition + offset;
    }

    /// <summary>
    /// Transforms position from real space to render space for this ScaledTransform.
    /// </summary>
    /// <param name="realPoint"></param>
    /// <returns>Vector3 renderPoint</returns>
    public Vector3 TransformRealPoint(Vector3d realPoint)
    {
        Vector3d offset = realPoint - _realPosition;
        if (inScaledSpace)
        {
            offset /= _scaleFactor;
        }

        return transform.position + offset.ToVector3();
    }

    public double GetScaleFactor()
    {
        return _scaleFactor;
    }

    public void SetScaleFactor(double _scaleFactor)
    {
        if (!double.IsFinite(_scaleFactor) || _scaleFactor <= 0.0)
        {
            return;
        }

        this._scaleFactor = _scaleFactor;
        OnChangeScaleFactor?.Invoke(_scaleFactor);
    }
}
