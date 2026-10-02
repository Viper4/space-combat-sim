using FishNet;
using FishNet.Object;
using UnityEngine;

public class KeepActiveWhenOffline : NetworkBehaviour
{
    private void Awake()
    {
        if (InstanceFinder.IsOffline && NetworkObject.GetIsNetworked())
        {
            Debug.Log(GameLog.ObjectLog(this, $"Setting IsNetworked to false to keep GameObject active for Offline mode."));
            NetworkObject.SetIsNetworked(false);
        }
    }
}
