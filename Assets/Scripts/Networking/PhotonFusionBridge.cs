using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSE377.RTS.Core;
using UnityEngine;

#if FUSION_WEAVER || FUSION2
using Fusion;
using Fusion.Photon.Realtime;
using Fusion.Sockets;
#endif

namespace CSE377.RTS.Networking
{
    [Serializable]
    public class LocalPhotonConfigDto
    {
        public string appIdFusion;
        public string fixedRegion = "eu";
        public string appVersion = "1.0.0";
    }

    /// <summary>
    /// Official Photon Fusion 2 (Host-Authority) Multiplayer Transport Bridge for CSE-377 Agentic RTS.
    /// Connects Player 1 (Unity Editor -> GameMode.Host) and Player 2 (Standalone .exe -> GameMode.Client)
    /// to the same Photon Cloud session ("CSE377_RTS_Match_01") using pure Fusion NetworkRunner channels
    /// at full 32 Hz ReliableDataSendRate with single-MTU binary snapshots.
    /// </summary>
    public class PhotonFusionBridge : MonoBehaviour
#if FUSION_WEAVER || FUSION2
        , INetworkRunnerCallbacks
#endif
    {
        public static PhotonFusionBridge Instance { get; private set; }

        [Header("Photon Fusion 2 Session Configuration")]
        public string sessionRoomName = "CSE377_RTS_Match_01";
        public bool autoConnectPhotonOnStart = true;
        public float clientRetryIntervalSec = 2.5f;

        private string _configuredRegion = "eu";
        private string _configuredAppVersion = "1.0.0";
        private string _loadedAppId = string.Empty;
        private int _cmdSeq;
        private int _snapSeq;
        private bool _isShuttingDownApp;
        private bool _isStartingRunner;

#if FUSION_WEAVER || FUSION2
        private NetworkRunner _runner;
        private GameObject _runnerObject;
#endif

        public string ConnectionStatusLabel { get; private set; } = "Initializing Photon Fusion 2...";
        public int FusionPacketsSent { get; private set; }
        public int FusionPacketsReceived { get; private set; }

        public bool IsFusionRunnerActive
        {
            get
            {
#if FUSION_WEAVER || FUSION2
                return _runner != null && _runner.IsRunning;
#else
                return false;
#endif
            }
        }

        public int ActiveFusionPlayerCount
        {
            get
            {
#if FUSION_WEAVER || FUSION2
                if (_runner != null && _runner.IsRunning && _runner.ActivePlayers != null)
                {
                    return _runner.ActivePlayers.Count();
                }
#endif
                return 0;
            }
        }

        public bool HasRemoteFusionPeer => IsFusionRunnerActive && ActiveFusionPlayerCount >= 2;

        public string ActiveRegion
        {
            get
            {
#if FUSION_WEAVER || FUSION2
                if (_runner != null && _runner.IsRunning && _runner.SessionInfo != null && _runner.SessionInfo.IsValid &&
                    !string.IsNullOrEmpty(_runner.SessionInfo.Region))
                {
                    return _runner.SessionInfo.Region;
                }
#endif
                return _configuredRegion;
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (!autoConnectPhotonOnStart) return;

#if FUSION_WEAVER || FUSION2
            if (RtsNetworkManager.Instance != null)
            {
                sessionRoomName = RtsNetworkManager.Instance.roomName;
            }
            LoadLocalPhotonCredentials();
            StartCoroutine(ConnectFusionLoopCoroutine());
#else
            ConnectionStatusLabel = "Photon Fusion SDK not present (Local fallback)";
#endif
        }

        private void LoadLocalPhotonCredentials()
        {
            string[] candidatePaths =
            {
                Path.Combine(Directory.GetCurrentDirectory(), "PhotonAppSettings.local.json"),
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", "PhotonAppSettings.local.json")),
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "PhotonAppSettings.local.json"))
            };

            foreach (string path in candidatePaths)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    LocalPhotonConfigDto dto = JsonUtility.FromJson<LocalPhotonConfigDto>(raw);
                    if (dto != null && !string.IsNullOrWhiteSpace(dto.appIdFusion) &&
                        !dto.appIdFusion.Contains("YOUR_PHOTON"))
                    {
                        _loadedAppId = dto.appIdFusion.Trim();
                        if (!string.IsNullOrWhiteSpace(dto.fixedRegion))
                        {
                            _configuredRegion = dto.fixedRegion.Trim();
                        }
                        if (!string.IsNullOrWhiteSpace(dto.appVersion))
                        {
                            _configuredAppVersion = dto.appVersion.Trim();
                        }
                        Debug.Log($"[PhotonFusionBridge] Loaded Fusion AppId from git-ignored config (Region: {_configuredRegion}).");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[PhotonFusionBridge] Failed reading {path}: {ex.Message}");
                }
            }

#if FUSION_WEAVER || FUSION2
            if (PhotonAppSettings.TryGetGlobal(out PhotonAppSettings globalSettings) &&
                globalSettings != null &&
                !string.IsNullOrWhiteSpace(globalSettings.AppSettings.AppIdFusion))
            {
                _loadedAppId = globalSettings.AppSettings.AppIdFusion.Trim();
                if (!string.IsNullOrWhiteSpace(globalSettings.AppSettings.FixedRegion))
                {
                    _configuredRegion = globalSettings.AppSettings.FixedRegion.Trim();
                }
            }
#endif
        }

#if FUSION_WEAVER || FUSION2
        private IEnumerator ConnectFusionLoopCoroutine()
        {
            yield return null;

            if (string.IsNullOrWhiteSpace(_loadedAppId))
            {
                ConnectionStatusLabel = "Missing AppId in PhotonAppSettings.local.json!";
                Debug.LogError("[PhotonFusionBridge] No Fusion AppId found in PhotonAppSettings.local.json or PhotonAppSettings.asset.");
                yield break;
            }

            while (!_isShuttingDownApp)
            {
                if (!IsFusionRunnerActive && !_isStartingRunner)
                {
                    yield return StartSingleFusionAttemptCoroutine();
                }

                yield return new WaitForSeconds(clientRetryIntervalSec);
            }
        }

        private IEnumerator StartSingleFusionAttemptCoroutine()
        {
            _isStartingRunner = true;
            CleanupRunnerObject();

            bool isHost = RtsNetworkManager.Instance == null || RtsNetworkManager.Instance.IsHostAuthority;
            GameMode mode = isHost ? GameMode.Host : GameMode.Client;

            // Root GameObject required so Fusion's DontDestroyOnLoad succeeds without warnings
            _runnerObject = new GameObject(isHost ? "PhotonFusionRunner_Host" : "PhotonFusionRunner_Client");

            _runner = _runnerObject.AddComponent<NetworkRunner>();
            _runner.ProvideInput = !isHost;
            _runner.AddCallbacks(this);

            NetworkSceneManagerDefault sceneManager = _runnerObject.AddComponent<NetworkSceneManagerDefault>();
            NetworkObjectProviderDefault objectProvider = _runnerObject.AddComponent<NetworkObjectProviderDefault>();

            FusionAppSettings appSettings = PhotonAppSettings.TryGetGlobal(out PhotonAppSettings globalAsset) && globalAsset != null
                ? globalAsset.AppSettings.GetCopy()
                : new FusionAppSettings();

            appSettings.AppIdFusion = _loadedAppId;
            appSettings.FixedRegion = _configuredRegion;
            appSettings.AppVersion = _configuredAppVersion;
            appSettings.UseNameServer = true;

            ConnectionStatusLabel = $"Connecting Fusion {mode} ({_configuredRegion})...";
            RtsGameManager.Instance?.SetNotification($"[Photon Fusion 2] Connecting as {mode} to session '{sessionRoomName}' (Region: {_configuredRegion})...");

            StartGameArgs startArgs = new StartGameArgs
            {
                GameMode = mode,
                SessionName = sessionRoomName,
                PlayerCount = 2,
                CustomPhotonAppSettings = appSettings,
                SceneManager = sceneManager,
                ObjectProvider = objectProvider
            };

            var startTask = _runner.StartGame(startArgs);
            while (!startTask.IsCompleted)
            {
                yield return null;
            }

            _isStartingRunner = false;

            if (startTask.IsFaulted || startTask.Result == null || !startTask.Result.Ok)
            {
                string reason = startTask.Result != null ? startTask.Result.ShutdownReason.ToString() : "Faulted";
                ConnectionStatusLabel = isHost
                    ? $"Fusion Host Retry ({reason})"
                    : $"Waiting for Host room '{sessionRoomName}' ({reason})...";

                if (!isHost)
                {
                    RtsGameManager.Instance?.SetNotification(
                        $"[Photon Fusion 2] Waiting for Host (Unity Editor) to create session '{sessionRoomName}' ({reason})...");
                }
                else
                {
                    Debug.LogWarning($"[PhotonFusionBridge] Host StartGame returned {reason}. Will retry.");
                }

                CleanupRunnerObject();
                yield break;
            }

            // Boost Fusion's native ReliableDataSendRate to full 32 Hz simulation speed after StartGame completes
            try
            {
                _runner.ReliableDataSendRate = 32;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PhotonFusionBridge] Could not set ReliableDataSendRate: {ex.Message}");
            }

            ConnectionStatusLabel = $"Fusion {mode} Online [{ActiveRegion}] ({ActiveFusionPlayerCount}/2)";
            RtsGameManager.Instance?.SetNotification(
                $"[Photon Fusion 2] Connected to '{sessionRoomName}' [{ActiveRegion}] as {mode}! Players in room: {ActiveFusionPlayerCount}/2");
        }

        private void CleanupRunnerObject()
        {
            if (_runner != null)
            {
                try
                {
                    _runner.RemoveCallbacks(this);
                }
                catch
                {
                    // Ignore cleanup errors on already shut down runner
                }
                _runner = null;
            }

            if (_runnerObject != null)
            {
                Destroy(_runnerObject);
                _runnerObject = null;
            }
        }
#endif

        public bool SendCommandBytesToHost(byte[] bytes)
        {
#if FUSION_WEAVER || FUSION2
            if (!IsFusionRunnerActive || _runner.IsServer || bytes == null || bytes.Length == 0) return false;
            try
            {
                ReliableKey key = ReliableKey.FromInts(1, ++_cmdSeq, 0, 0);
                _runner.SendReliableDataToServer(key, bytes);
                FusionPacketsSent++;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PhotonFusionBridge] SendCommandBytesToHost error: {ex.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        public bool BroadcastSnapshotBytesFromHost(byte[] bytes)
        {
#if FUSION_WEAVER || FUSION2
            if (!IsFusionRunnerActive || !_runner.IsServer || bytes == null || bytes.Length == 0) return false;
            if (ActiveFusionPlayerCount < 2) return true;

            try
            {
                ReliableKey key = ReliableKey.FromInts(2, ++_snapSeq, 0, 0);
                foreach (PlayerRef player in _runner.ActivePlayers)
                {
                    if (player == _runner.LocalPlayer) continue;
                    _runner.SendReliableDataToPlayer(player, key, bytes);
                    FusionPacketsSent++;
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PhotonFusionBridge] BroadcastSnapshotBytesFromHost error: {ex.Message}");
                return false;
            }
#else
            return false;
#endif
        }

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

        private void OnApplicationQuit()
        {
            _isShuttingDownApp = true;
        }

        private void OnDestroy()
        {
            _isShuttingDownApp = true;
#if FUSION_WEAVER || FUSION2
            if (_runner != null && _runner.IsRunning)
            {
                _runner.Shutdown();
            }
            CleanupRunnerObject();
#endif
        }

#if FUSION_WEAVER || FUSION2
        // =====================================================================
        // INetworkRunnerCallbacks Implementation (Photon Fusion 2.1)
        // =====================================================================
        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            int count = ActiveFusionPlayerCount;
            ConnectionStatusLabel = $"Fusion Online [{ActiveRegion}] ({count}/2 Players)";

            if (player != runner.LocalPlayer)
            {
                RtsGameManager.Instance?.SetNotification(
                    $"[Photon Fusion 2] Peer Player Joined '{sessionRoomName}' [{ActiveRegion}]! ({count}/2 Synchronized)");

                if (runner.IsServer && RtsNetworkManager.Instance != null)
                {
                    RtsNetworkManager.Instance.ForceImmediateSnapshotBroadcast();
                }
            }
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            int count = ActiveFusionPlayerCount;
            ConnectionStatusLabel = $"Fusion Online [{ActiveRegion}] ({count}/2 Players)";
            RtsGameManager.Instance?.SetNotification($"[Photon Fusion 2] Remote player left session ({count}/2 active).");
        }

        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
            if (data.Length == 0) return;
            FusionPacketsReceived++;
            byte[] copied = data.ToArray();
            RtsNetworkManager.Instance?.EnqueueExternalBytes(copied);
        }

        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            if (_isShuttingDownApp) return;
            ConnectionStatusLabel = $"Fusion Disconnected ({shutdownReason})";
            CleanupRunnerObject();
        }

        void INetworkRunnerCallbacks.OnConnectedToServer(NetworkRunner runner)
        {
            ConnectionStatusLabel = $"Fusion Cloud Connected [{ActiveRegion}]";
        }

        void INetworkRunnerCallbacks.OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            ConnectionStatusLabel = $"Fusion Disconnected ({reason})";
        }

        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            request.Accept();
        }

        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            ConnectionStatusLabel = $"Fusion Connect Failed ({reason})";
        }

        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
#pragma warning disable CS0618
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
#pragma warning restore CS0618
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
#endif
    }
}
