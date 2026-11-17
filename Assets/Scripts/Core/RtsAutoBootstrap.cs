using CSE377.RTS.AI;
using CSE377.RTS.Combat;
using CSE377.RTS.Networking;
using CSE377.RTS.UI;
using UnityEngine;

namespace CSE377.RTS.Core
{
    public static class RtsAutoBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureRtsSystemsInScene()
        {
            RtsGameManager existing = Object.FindFirstObjectByType<RtsGameManager>();
            GameObject systemRoot = existing != null ? existing.gameObject : new GameObject("CSE377_RTS_Systems");

            if (systemRoot.GetComponent<RtsGameManager>() == null) systemRoot.AddComponent<RtsGameManager>();
            if (systemRoot.GetComponent<RtsNetworkManager>() == null) systemRoot.AddComponent<RtsNetworkManager>();
            if (systemRoot.GetComponent<PhotonFusionBridge>() == null) systemRoot.AddComponent<PhotonFusionBridge>();
            if (systemRoot.GetComponent<FogOfWarManager>() == null) systemRoot.AddComponent<FogOfWarManager>();
            if (systemRoot.GetComponent<RtsPlayerController>() == null) systemRoot.AddComponent<RtsPlayerController>();
            if (systemRoot.GetComponent<RtsHudController>() == null) systemRoot.AddComponent<RtsHudController>();
            if (systemRoot.GetComponent<AiCommanderPanel>() == null) systemRoot.AddComponent<AiCommanderPanel>();
        }
    }
}
