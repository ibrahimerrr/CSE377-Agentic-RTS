using CSE377.RTS.Combat;
using CSE377.RTS.UI;
using UnityEngine;

namespace CSE377.RTS.Core
{
    public static class RtsAutoBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureRtsSystemsInScene()
        {
            if (Object.FindFirstObjectByType<RtsGameManager>() != null)
            {
                return;
            }

            GameObject systemRoot = new GameObject("CSE377_RTS_Systems");
            systemRoot.AddComponent<RtsGameManager>();
            systemRoot.AddComponent<FogOfWarManager>();
            systemRoot.AddComponent<RtsPlayerController>();
            systemRoot.AddComponent<RtsHudController>();
        }
    }
}
