using UnityEngine;
using SpaceStuff;
using FishNet.Object;
using FishNet;

[RequireComponent(typeof(ScaledRigidbody), typeof(ScaledTransform))]
public class FloatingWorldOrigin : NetworkBehaviour
{
    public static FloatingWorldOrigin Instance { get; private set; }

    public ScaledRigidbody scaledRigidbody { get; private set; }
    public ScaledTransform scaledTransform { get; private set; }

    private void Awake()
    {
        scaledRigidbody = GetComponent<ScaledRigidbody>();
        scaledTransform = GetComponent<ScaledTransform>();

        if (InstanceFinder.IsOffline)
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Debug.Log(GameLog.ObjectLog(this, $"Instance already exists in Offline mode, destroying the component on {name}."));
                Destroy(this);
            }
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (IsOwner)
        {
            Instance = this;
            scaledTransform.SelectPhysicsFrame(this);
            if (ScaledSpaceVisuals.Instance != null)
            {
                ScaledSpaceVisuals.Instance.UpdateScaleFactors();
            }
        }
        else
        {
            Destroy(this);
        }
    }

    public override void OnStopClient()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        base.OnStopClient();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public Vector3d GetRealCameraPosition()
    {
        Camera camera = Camera.main;
        return scaledTransform.realPosition + (camera == null ? Vector3d.zero : camera.transform.position.ToVector3d());
    }
}
