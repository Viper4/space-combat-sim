using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using FishNet;
using FishNet.Object;

/// <summary>
/// All the important stuff like instantiating new torpedo or reloading torpedo can only be synchronized by server.
/// So even if client hacks this and spawns/reloads torpedos, it wont match with what the server's got.
/// </summary>
public class TorpedoPoint : MonoBehaviour
{
    private MeshRenderer _staticMesh;

    [SerializeField]
    private ScaledTransform _parent;
    [SerializeField]
    private ScaledRigidbody _parentRB;
    [SerializeField]
    private Collider[] _parentColliders;
    [SerializeField]
    private GameObject _torpedoPrefab;
    [SerializeField]
    private Vector3d _launchVelocity;
    [SerializeField]
    private float _activateDelay;

    public bool hasTorpedo = true;

    private void Awake()
    {
        _staticMesh = GetComponent<MeshRenderer>();
    }

    internal void SetLoaded(bool value)
    {
        hasTorpedo = value;
        _staticMesh.enabled = value;
    }

    public Torpedo LaunchTorpedo(Vector3d initialVelocity, Vector3 initialAngularVelocity, RadarTarget target, int index, string team)
    {
        if (!hasTorpedo || !StatSystem.HasCombatAuthority)
        {
            return null;
        }

        GameObject torpedoGO = Instantiate(_torpedoPrefab);
        torpedoGO.transform.rotation = transform.rotation;
        Torpedo torpedo = torpedoGO.GetComponent<Torpedo>();
        torpedo.GetComponent<ScaledTransform>().realPosition = _parent.TransformRenderPoint(transform.position);

        ScaledRigidbody torpedoRB = torpedo.GetComponent<ScaledRigidbody>();
        double globalX = (transform.right.x * _launchVelocity.x) + (transform.up.x * _launchVelocity.y) + (transform.forward.x * _launchVelocity.z);
        double globalY = (transform.right.y * _launchVelocity.x) + (transform.up.y * _launchVelocity.y) + (transform.forward.y * _launchVelocity.z);
        double globalZ = (transform.right.z * _launchVelocity.x) + (transform.up.z * _launchVelocity.y) + (transform.forward.z * _launchVelocity.z);
        torpedoRB.velocity = initialVelocity + new Vector3d(globalX, globalY, globalZ);
        torpedoRB.angularVelocity = initialAngularVelocity;

        RadarTarget torpedoTarget = torpedo.GetComponent<RadarTarget>();
        torpedo.name = _torpedoPrefab.name + " " + (index + 1);
        torpedoTarget.team = team;
        if (InstanceFinder.ServerManager != null && !InstanceFinder.IsOffline)
        {
            InstanceFinder.ServerManager.Spawn(torpedoGO.GetComponent<NetworkObject>()); // ScaledRigidbodySync handles the ScaledRB for us
        }

        torpedo.Activate(target, _activateDelay, _parentRB, _parentColliders);
        SetLoaded(false);
        return torpedo;
    }
}