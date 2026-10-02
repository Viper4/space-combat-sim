using System;
using FishNet;
using FishNet.Object;
using UnityEngine;
using UnityEngine.Serialization;

public class NetworkObjectDestroyer : NetworkBehaviour
{
    [Header("Non-Owner")]
[FormerlySerializedAs("nonOwnerGOsToDestroy")]
    [SerializeField]
    private GameObject[] _nonOwnerGOsToDestroy;
[FormerlySerializedAs("nonOwnerBehaviorsToDestroy")]
    [SerializeField]
    private Behaviour[] _nonOwnerBehaviorsToDestroy;

    [Header("Non-Server")]
[FormerlySerializedAs("nonServerGOsToDestroy")]
    [SerializeField]
    private GameObject[] _nonServerGOsToDestroy;
[FormerlySerializedAs("nonServerBehaviorsToDestroy")]
    [SerializeField]
    private Behaviour[] _nonServerBehaviorsToDestroy;

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        HideCriticalObjects();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        Initialize();
    }

    public void HideCriticalObjects()
    {
        Debug.Log(GameLog.ObjectLog(this, $"Hid critical objects on {name}"));
        // Keep everything disabled for safety until client starts
        for(int i = 0; i < _nonOwnerGOsToDestroy.Length; i++)
        {
            _nonOwnerGOsToDestroy[i].SetActive(false);
        }
        for(int i = 0; i < _nonOwnerBehaviorsToDestroy.Length; i++)
        {
            _nonOwnerBehaviorsToDestroy[i].enabled = false;
        }

        for(int i = 0; i < _nonServerGOsToDestroy.Length; i++)
        {
            _nonServerGOsToDestroy[i].SetActive(false);
        }
        for(int i = 0; i < _nonServerBehaviorsToDestroy.Length; i++)
        {
            _nonServerBehaviorsToDestroy[i].enabled = false;
        }
    }

    private void ShowOwnerObjects()
    {
        Debug.Log(GameLog.ObjectLog(this, $"Showing Owner objects on {name}."));
        for(int i = 0; i < _nonOwnerGOsToDestroy.Length; i++)
        {
            _nonOwnerGOsToDestroy[i].SetActive(true);
        }
        for(int i = 0; i < _nonOwnerBehaviorsToDestroy.Length; i++)
        {
            _nonOwnerBehaviorsToDestroy[i].enabled = true;
        }
    }

    private void ShowServerObjects()
    {
        Debug.Log(GameLog.ObjectLog(this, $"Showing Server objects on {name}."));
        for(int i = 0; i < _nonServerGOsToDestroy.Length; i++)
        {
            _nonServerGOsToDestroy[i].SetActive(true);
        }
        for(int i = 0; i < _nonServerBehaviorsToDestroy.Length; i++)
        {
            _nonServerBehaviorsToDestroy[i].enabled = true;
        }
    }

    public void Initialize()
    {
        if (IsOffline)
        {
            ShowOwnerObjects();
            ShowServerObjects();
            return;
        }

        if (!IsOwner)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Destroying non-owner objects for {name}."));
            for(int i = 0; i < _nonOwnerGOsToDestroy.Length; i++)
            {
                Destroy(_nonOwnerGOsToDestroy[i]);
            }
            for(int i = 0; i < _nonOwnerBehaviorsToDestroy.Length; i++)
            {
                Destroy(_nonOwnerBehaviorsToDestroy[i]);
            }
        }
        else
        {
            ShowOwnerObjects();
        }

        if (!IsServerInitialized)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Destroying non-server objects for {name}."));
            for(int i = 0; i < _nonServerGOsToDestroy.Length; i++)
            {
                Destroy(_nonServerGOsToDestroy[i]);
            }
            for(int i = 0; i < _nonServerBehaviorsToDestroy.Length; i++)
            {
                Destroy(_nonServerBehaviorsToDestroy[i]);
            }
        }
        else
        {
            ShowServerObjects();
        }
    }
}