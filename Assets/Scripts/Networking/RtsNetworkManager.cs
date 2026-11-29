using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using CSE377.RTS.Buildings;
using CSE377.RTS.Core;
using CSE377.RTS.Resources;
using CSE377.RTS.Units;
using UnityEngine;

namespace CSE377.RTS.Networking
{
    public class RtsNetworkManager : MonoBehaviour
    {
        public static RtsNetworkManager Instance { get; private set; }

        [Header("Session & Authority Configuration")]
        public string roomName = "CSE377_RTS_Match_01";
        public bool autoDetectRoleFromRuntime = true;
        public bool isHostAuthority = true;
        [Tooltip("When true and Photon Fusion 2 is installed, all multiplayer traffic uses Photon Fusion Cloud exclusively.")]
        public bool preferPurePhotonFusionTransport = true;

        private const int HostPort = 27377;
        private const int ClientPort = 27378;
        private const float SnapshotBroadcastInterval = 0.08f; // 12.5 Hz single-MTU binary snapshots (~550 bytes)
        private const float HeartbeatInterval = 1.0f;

        private UdpClient _udpClient;
        private IPEndPoint _remoteEndPoint;
        private Thread _receiveThread;
        private volatile bool _isRunning;

        private readonly ConcurrentQueue<byte[]> _incomingByteQueue = new ConcurrentQueue<byte[]>();
        private float _snapshotTimer;
        private float _heartbeatTimer;
        private float _lastPeerMessageTime = -99f;
        private int _tickCounter;
        private int _localUdpSent;
        private int _localUdpRecv;
        private string _pendingClientCmdName;

        public bool IsHostAuthority => isHostAuthority;

        public bool IsUsingPhotonFusion
        {
            get
            {
#if FUSION_WEAVER || FUSION2
                return preferPurePhotonFusionTransport && PhotonFusionBridge.Instance != null;
#else
                return false;
#endif
            }
        }

        public bool IsPeerConnected
        {
            get
            {
                if (PhotonFusionBridge.Instance != null && PhotonFusionBridge.Instance.IsFusionRunnerActive)
                {
                    return PhotonFusionBridge.Instance.HasRemoteFusionPeer;
                }
                return (Time.time - _lastPeerMessageTime) < 3.5f;
            }
        }

        public int ConnectedPlayerCount
        {
            get
            {
                if (PhotonFusionBridge.Instance != null && PhotonFusionBridge.Instance.IsFusionRunnerActive)
                {
                    return Mathf.Max(1, PhotonFusionBridge.Instance.ActiveFusionPlayerCount);
                }
                return IsPeerConnected ? 2 : 1;
            }
        }

        public int PacketsSent => (PhotonFusionBridge.Instance != null ? PhotonFusionBridge.Instance.FusionPacketsSent : 0) + _localUdpSent;
        public int PacketsReceived => (PhotonFusionBridge.Instance != null ? PhotonFusionBridge.Instance.FusionPacketsReceived : 0) + _localUdpRecv;

        public string TransportModeLabel
        {
            get
            {
#if FUSION_WEAVER || FUSION2
                if (PhotonFusionBridge.Instance != null)
                {
                    return PhotonFusionBridge.Instance.ConnectionStatusLabel;
                }
                return "Photon Fusion 2 (Host Authority)";
#else
                return "Local Host-Authority Fallback";
#endif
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
            Application.runInBackground = true;

            DeterminePlayerRole();
        }

        private void Start()
        {
            if (!isHostAuthority && RtsPlayerController.Instance != null)
            {
                RtsPlayerController.Instance.PositionCameraOverBase(1);
            }

            if (!IsUsingPhotonFusion)
            {
                StartLocalUdpFallback();
            }
        }

        private void DeterminePlayerRole()
        {
            if (!autoDetectRoleFromRuntime) return;

            string[] args = Environment.GetCommandLineArgs();
            bool forcePlayer1 = args.Any(a => a.Equals("--player1", StringComparison.OrdinalIgnoreCase));
            bool forcePlayer2 = args.Any(a => a.Equals("--player2", StringComparison.OrdinalIgnoreCase));

            if (forcePlayer2 || (!Application.isEditor && !forcePlayer1))
            {
                isHostAuthority = false;
                if (RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.LocalPlayerId = 1;
                }
            }
            else
            {
                isHostAuthority = true;
                if (RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.LocalPlayerId = 0;
                }
            }
        }

        private void StartLocalUdpFallback()
        {
            try
            {
                int localPort = isHostAuthority ? HostPort : ClientPort;
                int targetPort = isHostAuthority ? ClientPort : HostPort;

                _udpClient = new UdpClient(localPort);
                _udpClient.Client.ReceiveBufferSize = 262144;
                _udpClient.Client.SendBufferSize = 262144;
                _remoteEndPoint = new IPEndPoint(IPAddress.Loopback, targetPort);

                _isRunning = true;
                _receiveThread = new Thread(ReceiveLoop)
                {
                    IsBackground = true,
                    Name = isHostAuthority ? "RTS_Host_NetThread" : "RTS_Client_NetThread"
                };
                _receiveThread.Start();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RtsNetworkManager] Local UDP fallback disabled ({ex.Message}).");
            }
        }

        private void ReceiveLoop()
        {
            IPEndPoint anyEp = new IPEndPoint(IPAddress.Any, 0);
            while (_isRunning)
            {
                try
                {
                    byte[] data = _udpClient.Receive(ref anyEp);
                    if (data != null && data.Length > 0)
                    {
                        _incomingByteQueue.Enqueue(data);
                    }
                }
                catch
                {
                    Thread.Sleep(15);
                }
            }
        }

        public void EnqueueExternalBytes(byte[] packetBytes)
        {
            if (packetBytes == null || packetBytes.Length == 0) return;
            _incomingByteQueue.Enqueue(packetBytes);
        }

        private void Update()
        {
            ProcessIncomingMessages();

            if (!IsUsingPhotonFusion)
            {
                _heartbeatTimer -= Time.deltaTime;
                if (_heartbeatTimer <= 0f)
                {
                    _heartbeatTimer = HeartbeatInterval;
                    SendLocalUdpBytes(Encoding.UTF8.GetBytes("PING"));
                }
            }

            if (isHostAuthority)
            {
                _snapshotTimer -= Time.deltaTime;
                if (_snapshotTimer <= 0f)
                {
                    _snapshotTimer = SnapshotBroadcastInterval;
                    BroadcastAuthoritativeSnapshot();
                }
            }
        }

        private void ProcessIncomingMessages()
        {
            while (_incomingByteQueue.TryDequeue(out byte[] rawBytes))
            {
                if (rawBytes == null || rawBytes.Length == 0) continue;

                if (!IsUsingPhotonFusion)
                {
                    _localUdpRecv++;
                }
                _lastPeerMessageTime = Time.time;

                // 1. Check for compact binary world snapshot (0xB5 magic header)
                if (rawBytes[0] == RtsBinaryPacketCodec.BinarySnapshotMagic)
                {
                    if (!isHostAuthority && RtsGameManager.Instance != null)
                    {
                        RtsNetworkWorldSnapshot snap = RtsBinaryPacketCodec.DecodeSnapshot(rawBytes);
                        if (snap != null)
                        {
                            RtsGameManager.Instance.ApplyAuthoritativeSnapshot(snap);
                            if (!string.IsNullOrEmpty(_pendingClientCmdName))
                            {
                                RtsGameManager.Instance.SetNotification(
                                    $"[Photon Fusion 2] '{_pendingClientCmdName}' Executed & Synchronized! (Tick #{snap.tick})");
                                _pendingClientCmdName = null;
                            }
                        }
                    }
                    continue;
                }

                // 2. Otherwise decode UTF-8 command packet ("CMD:..." or "PING")
                string packet = Encoding.UTF8.GetString(rawBytes);
                if (packet == "PING") continue;

                if (packet.StartsWith("CMD:", StringComparison.Ordinal))
                {
                    if (isHostAuthority)
                    {
                        string cmdJson = packet.Substring(4);
                        RtsNetworkCommand cmd = JsonUtility.FromJson<RtsNetworkCommand>(cmdJson);
                        if (cmd != null)
                        {
                            string hostFeedback = ExecuteCommandOnHost(cmd);
                            if (!string.IsNullOrEmpty(hostFeedback))
                            {
                                RtsGameManager.Instance?.SetNotification($"[Host Sync P{cmd.senderPlayerId + 1}] {hostFeedback}");
                            }
                            BroadcastAuthoritativeSnapshot();
                        }
                    }
                }
            }
        }

        private void SendLocalUdpBytes(byte[] bytes)
        {
            if (_udpClient == null || _remoteEndPoint == null || bytes == null) return;
            try
            {
                _udpClient.Send(bytes, bytes.Length, _remoteEndPoint);
                _localUdpSent++;
            }
            catch
            {
                // Ignore transient send errors when offline
            }
        }

        public void ForceImmediateSnapshotBroadcast()
        {
            if (!isHostAuthority) return;
            BroadcastAuthoritativeSnapshot();
        }

        private void BroadcastAuthoritativeSnapshot()
        {
            if (RtsGameManager.Instance == null) return;

            if (IsUsingPhotonFusion)
            {
                if (PhotonFusionBridge.Instance == null || !PhotonFusionBridge.Instance.HasRemoteFusionPeer)
                {
                    return;
                }

                _tickCounter++;
                RtsNetworkWorldSnapshot fusionSnap = RtsGameManager.Instance.CaptureAuthoritativeSnapshot(_tickCounter, roomName);
                byte[] compactBytes = RtsBinaryPacketCodec.EncodeSnapshot(fusionSnap);
                PhotonFusionBridge.Instance.BroadcastSnapshotBytesFromHost(compactBytes);
                return;
            }

            _tickCounter++;
            RtsNetworkWorldSnapshot snap = RtsGameManager.Instance.CaptureAuthoritativeSnapshot(_tickCounter, roomName);
            SendLocalUdpBytes(RtsBinaryPacketCodec.EncodeSnapshot(snap));
        }

        public void SendOrExecuteCommand(RtsNetworkCommand cmd, out string feedbackMessage)
        {
            if (isHostAuthority)
            {
                feedbackMessage = ExecuteCommandOnHost(cmd);
                BroadcastAuthoritativeSnapshot();
            }
            else
            {
                byte[] cmdBytes = Encoding.UTF8.GetBytes("CMD:" + JsonUtility.ToJson(cmd));
                if (IsUsingPhotonFusion)
                {
                    if (PhotonFusionBridge.Instance != null && PhotonFusionBridge.Instance.SendCommandBytesToHost(cmdBytes))
                    {
                        _pendingClientCmdName = cmd.commandType;
                        feedbackMessage = $"[Photon Fusion 2] Sending {cmd.commandType} to Host...";
                    }
                    else
                    {
                        feedbackMessage = "[Photon Fusion 2] Waiting for room connection to finish...";
                    }
                }
                else
                {
                    _pendingClientCmdName = cmd.commandType;
                    SendLocalUdpBytes(cmdBytes);
                    feedbackMessage = $"Sent {cmd.commandType} request to Host authority...";
                }

                RtsGameManager.Instance?.SetNotification(feedbackMessage);
            }
        }

        private string ExecuteCommandOnHost(RtsNetworkCommand cmd)
        {
            if (RtsGameManager.Instance == null) return "GameManager unavailable.";

            string msg = string.Empty;
            switch (cmd.commandType)
            {
                case "TRAIN_UNIT":
                    RtsGameManager.Instance.TryTrainUnit(cmd.senderPlayerId, (UnitType)cmd.enumValue, Mathf.Max(1, cmd.count), out msg);
                    break;

                case "BUILD":
                    RtsGameManager.Instance.TryConstructBuilding(cmd.senderPlayerId, (BuildingType)cmd.enumValue, out msg);
                    break;

                case "RESEARCH":
                    RtsGameManager.Instance.TryResearchTech(cmd.senderPlayerId, (TechType)cmd.enumValue, out msg);
                    break;

                case "MOVE_ARMY_ZONE":
                    RtsGameManager.Instance.TryMoveArmyToZone(cmd.senderPlayerId, (MapZone)cmd.enumValue, out msg);
                    break;

                case "ALL_OUT_ATTACK":
                    RtsGameManager.Instance.TryCommandAllOutAttack(cmd.senderPlayerId, out msg);
                    break;

                case "SPAWN_RAID":
                    RtsGameManager.Instance.SpawnEnemyCavalryRaidAtNorthGate();
                    msg = "Spawned 4 Cavalry raid at North Gate.";
                    break;

                case "MOVE_UNITS":
                    List<RtsUnit> moveUnits = RtsGameManager.Instance.GetUnitsByIds(cmd.senderPlayerId, cmd.selectedUnitIds);
                    RtsGameManager.Instance.CommandUnitsMoveInFormation(moveUnits, new Vector3(cmd.targetX, 0f, cmd.targetZ));
                    msg = $"Moved {moveUnits.Count} unit(s).";
                    break;

                case "GATHER":
                    List<RtsUnit> gatherWorkers = RtsGameManager.Instance.GetUnitsByIds(cmd.senderPlayerId, cmd.selectedUnitIds);
                    ResourceNode node = RtsGameManager.Instance.GetResourceByIndex(cmd.targetEntityId);
                    if (node != null)
                    {
                        foreach (RtsUnit u in gatherWorkers)
                        {
                            if (u.unitType == UnitType.Worker) u.CommandGather(node);
                            else u.CommandMove(node.transform.position);
                        }
                    }
                    msg = "Assigned workers to gather resource.";
                    break;

                case "ATTACK_UNIT":
                    List<RtsUnit> attackersU = RtsGameManager.Instance.GetUnitsByIds(cmd.senderPlayerId, cmd.selectedUnitIds);
                    RtsUnit targetU = RtsGameManager.Instance.GetUnitById(cmd.targetEntityId);
                    if (targetU != null)
                    {
                        foreach (RtsUnit u in attackersU) u.CommandAttackUnit(targetU);
                    }
                    msg = "Ordered units to attack enemy unit.";
                    break;

                case "ATTACK_BUILDING":
                    List<RtsUnit> attackersB = RtsGameManager.Instance.GetUnitsByIds(cmd.senderPlayerId, cmd.selectedUnitIds);
                    RtsBuilding targetB = RtsGameManager.Instance.GetBuildingById(cmd.targetEntityId);
                    if (targetB != null)
                    {
                        foreach (RtsUnit u in attackersB) u.CommandAttackBuilding(targetB);
                    }
                    msg = "Ordered units to attack enemy building.";
                    break;
            }

            return msg;
        }

        private void OnDestroy()
        {
            _isRunning = false;
            try
            {
                _udpClient?.Close();
            }
            catch
            {
                // Ignore on shutdown
            }
        }
    }
}
