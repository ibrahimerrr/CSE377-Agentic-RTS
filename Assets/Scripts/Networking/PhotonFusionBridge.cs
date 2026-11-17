using CSE377.RTS.Core;
using UnityEngine;

#if FUSION_WEAVER
using Fusion;
#elif PHOTON_UNITY_NETWORKING
using Photon.Pun;
using Photon.Realtime;
#endif

namespace CSE377.RTS.Networking
{
    /// <summary>
    /// CSE-377 Section 4 Multiplayer Bridge for Photon Fusion 2 / Photon PUN 2.
    /// Ensures that both human UI commands and AI-approved ActionPlans pass through
    /// the exact same authoritative network pipeline.
    /// </summary>
    public class PhotonFusionBridge : MonoBehaviour
#if PHOTON_UNITY_NETWORKING
        , MonoBehaviourPunCallbacks
#endif
    {
        public static PhotonFusionBridge Instance { get; private set; }

        [Header("Photon Session Settings")]
        public string sessionRoomName = "CSE377_RTS_Match_01";
        public bool autoConnectPhotonIfSdkPresent = true;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (!autoConnectPhotonIfSdkPresent) return;

#if FUSION_WEAVER
            Debug.Log($"[PhotonFusionBridge] Photon Fusion 2 SDK detected. Starting Host/Client runner for session '{sessionRoomName}'.");
#elif PHOTON_UNITY_NETWORKING
            Debug.Log($"[PhotonFusionBridge] Photon PUN 2 SDK detected. Connecting to region master for room '{sessionRoomName}'.");
            PhotonNetwork.AutomaticallySyncScene = true;
            PhotonNetwork.ConnectUsingSettings();
#endif
        }

        /// <summary>
        /// Unified authoritative request entry point for UI buttons and AI GameActionValidator.
        /// </summary>
        public static bool RequestAuthoritativeAction(RtsNetworkCommand command, out string statusMessage)
        {
            if (RtsNetworkManager.Instance != null)
            {
                RtsNetworkManager.Instance.SendOrExecuteCommand(command, out statusMessage);
                return true;
            }

            statusMessage = "NetworkManager not initialized.";
            return false;
        }
    }
}
