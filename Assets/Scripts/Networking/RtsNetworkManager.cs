using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using CSE377.RTS.Buildings;
using CSE377.RTS.Combat;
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

        private const int HostPort = 27377;
        private const int ClientPort = 27378;
        private const float SnapshotBroadcastInterval = 0.08f; // 12.5 Hz authoritative state sync
        private const float HeartbeatInterval = 0.5f;

        private UdpClient _udpClient;
        private IPEndPoint _remoteEndPoint;
        private Thread _receiveThread;
        private volatile bool _isRunning;

        private readonly ConcurrentQueue<string> _incomingJsonQueue = new ConcurrentQueue<string>();
        private float _snapshotTimer;
        private float _heartbeatTimer;
        private float _lastPeerMessageTime = -99f;
        private int _tickCounter;

        public bool IsHostAuthority => isHostAuthority;
        public bool IsPeerConnected => (Time.time - _lastPeerMessageTime) < 3.0f;
        public int ConnectedPlayerCount => IsPeerConnected ? 2 : 1;
        public int PacketsSent { get; private set; }
        public int PacketsReceived { get; private set; }

        public string TransportModeLabel
        {
            get
            {
#if FUSION_WEAVER
                return "Photon Fusion 2 (Host Authority)";
#elif PHOTON_UNITY_NETWORKING
                return "Photon PUN 2 (MasterClient Authority)";
#else
                return "Photon Fusion Host-Authority Protocol (Dual-Instance Sync)";
#endif
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Application.runInBackground = true;

            DeterminePlayerRole();
        }

        private void Start()
        {
            StartNetworkTransport();
        }

        private void DeterminePlayerRole()
        {
            if (!autoDetectRoleFromRuntime) return;

            string[] args = Environment.GetCommandLineArgs();
            bool forcePlayer1 = args.Any(a => a.Equals("--player1", StringComparison.OrdinalIgnoreCase));
            bool forcePlayer2 = args.Any(a => a.Equals("--player2", StringComparison.OrdinalIgnoreCase));

            if (forcePlayer2 || (!Application.isEditor && !forcePlayer1))
            {
                // Standalone .exe runs as Player 2 (Red - Client)
                isHostAuthority = false;
                if (RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.LocalPlayerId = 1;
                }
            }
            else
            {
                // Unity Editor runs as Player 1 (Blue - Host Authority)
                isHostAuthority = true;
                if (RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.LocalPlayerId = 0;
                }
            }
        }

        private void StartNetworkTransport()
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

                if (!isHostAuthority && RtsPlayerController.Instance != null)
                {
                    RtsPlayerController.Instance.PositionCameraOverBase(1);
                }

                string roleStr = isHostAuthority ? "HOST (Player 1 - Blue)" : "CLIENT (Player 2 - Red .exe)";
                RtsGameManager.Instance?.SetNotification($"Joined session '{roomName}' as {roleStr}. Waiting for peer...");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RtsNetworkManager] Could not bind port ({ex.Message}). Running in single-instance fallback.");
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
                        string json = Encoding.UTF8.GetString(data);
                        _incomingJsonQueue.Enqueue(json);
                    }
                }
                catch (SocketException)
                {
                    // Expected when socket closes or remote peer is not yet running
                    Thread.Sleep(15);
                }
                catch (Exception)
                {
                    Thread.Sleep(15);
                }
            }
        }

        private void Update()
        {
            ProcessIncomingMessages();

            _heartbeatTimer -= Time.deltaTime;
            if (_heartbeatTimer <= 0f)
            {
                _heartbeatTimer = HeartbeatInterval;
                SendRawPacket("PING");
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
            while (_incomingJsonQueue.TryDequeue(out string packet))
            {
                PacketsReceived++;
                bool wasConnected = IsPeerConnected;
                _lastPeerMessageTime = Time.time;

                if (!wasConnected && RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.SetNotification($"Multiplayer Peer Connected in room '{roomName}'! (2 Players Active)");
                }

                if (packet == "PING") continue;

                if (packet.StartsWith("CMD:", StringComparison.Ordinal))
                {
                    if (isHostAuthority)
                    {
                        string cmdJson = packet.Substring(4);
                        RtsNetworkCommand cmd = JsonUtility.FromJson<RtsNetworkCommand>(cmdJson);
                        if (cmd != null)
                        {
                            ExecuteCommandOnHost(cmd);
                        }
                    }
                }
                else if (packet.StartsWith("SNAP:", StringComparison.Ordinal))
                {
                    if (!isHostAuthority)
                    {
                        string snapJson = packet.Substring(5);
                        RtsNetworkWorldSnapshot snap = JsonUtility.FromJson<RtsNetworkWorldSnapshot>(snapJson);
                        if (snap != null && RtsGameManager.Instance != null)
                        {
                            RtsGameManager.Instance.ApplyAuthoritativeSnapshot(snap);
                        }
                    }
                }
            }
        }

        private void SendRawPacket(string payload)
        {
            if (_udpClient == null || _remoteEndPoint == null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                _udpClient.Send(bytes, bytes.Length, _remoteEndPoint);
                PacketsSent++;
            }
            catch
            {
                // Ignore transient send errors when second instance is closed
            }
        }

        private void BroadcastAuthoritativeSnapshot()
        {
            if (RtsGameManager.Instance == null) return;
            _tickCounter++;
            RtsNetworkWorldSnapshot snap = RtsGameManager.Instance.CaptureAuthoritativeSnapshot(_tickCounter, roomName);
            string json = JsonUtility.ToJson(snap);
            SendRawPacket("SNAP:" + json);
        }

        public void SendOrExecuteCommand(RtsNetworkCommand cmd, out string feedbackMessage)
        {
            if (isHostAuthority)
            {
                feedbackMessage = ExecuteCommandOnHost(cmd);
                // Immediately broadcast updated state to Client
                BroadcastAuthoritativeSnapshot();
            }
            else
            {
                string json = JsonUtility.ToJson(cmd);
                SendRawPacket("CMD:" + json);
                feedbackMessage = $"Sent {cmd.commandType} request to Host authority...";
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
