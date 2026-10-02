using System.Collections;
using System.Collections.Generic;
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


[FormerlySerializedAs("parent")]
    [SerializeField]
    private ScaledTransform _parent;
[FormerlySerializedAs("parentRB")]
    [SerializeField]
    private ScaledRigidbody _parentRB;
[FormerlySerializedAs("parentColliders")]
    [SerializeField]
    private Collider[] _parentColliders;
[FormerlySerializedAs("torpedoPrefab")]
    [SerializeField]
    private GameObject _torpedoPrefab;
[FormerlySerializedAs("launchVelocity")]
    [SerializeField]
    private Vector3d _launchVelocity;
[FormerlySerializedAs("activateDelay")]
    [SerializeField]
    private float _activateDelay;

    public bool hasTorpedo = true;

    void Start()
    {
        _staticMesh = GetComponent<MeshRenderer>();
    }

    public void ReloadTorpedo()
    {
        hasTorpedo = true;
        _staticMesh.enabled = true;
    }

    public Torpedo LaunchTorpedo(Vector3d initialVelocity, Vector3 initialAngularVelocity, RadarTarget target, int index, string team)
    {
        hasTorpedo = false;
        _staticMesh.enabled = false;
        GameObject torpedoGO = Instantiate(_torpedoPrefab);
        torpedoGO.transform.rotation = transform.rotation;
        Torpedo torpedo = torpedoGO.GetComponent<Torpedo>();
        torpedo.GetComponent<ScaledTransform>().realPosition = _parent.TransformRenderPoint(transform.position);

        ScaledRigidbody torpedoRB = torpedo.GetComponent<ScaledRigidbody>();
        double globalX = transform.right.x * _launchVelocity.x + transform.up.x * _launchVelocity.y + transform.forward.x * _launchVelocity.z;
        double globalY = transform.right.y * _launchVelocity.x + transform.up.y * _launchVelocity.y + transform.forward.y * _launchVelocity.z;
        double globalZ = transform.right.z * _launchVelocity.x + transform.up.z * _launchVelocity.y + transform.forward.z * _launchVelocity.z;
        torpedoRB.velocity = initialVelocity + new Vector3d(globalX, globalY, globalZ);
        torpedoRB.angularVelocity = initialAngularVelocity;

        RadarTarget torpedoTarget = torpedo.GetComponent<RadarTarget>();
        torpedo.name = _torpedoPrefab.name + " " + (index + 1);
        torpedoTarget.team = team;
        if (InstanceFinder.ServerManager != null && !InstanceFinder.IsOffline)
            InstanceFinder.ServerManager.Spawn(torpedoGO.GetComponent<NetworkObject>()); // ScaledRigidbodySync handles the ScaledRB for us

        torpedo.Activate(target, _activateDelay, _parentRB, _parentColliders);
        return torpedo;
    }
}