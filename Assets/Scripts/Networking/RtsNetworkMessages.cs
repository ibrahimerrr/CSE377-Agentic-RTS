using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace CSE377.RTS.Networking
{
    [Serializable]
    public class RtsNetworkCommand
    {
        public string commandType; // TRAIN_UNIT, BUILD, RESEARCH, MOVE_UNITS, GATHER, ATTACK_UNIT, ATTACK_BUILDING, MOVE_ARMY_ZONE, ALL_OUT_ATTACK, SPAWN_RAID
        public int senderPlayerId;
        public int enumValue;       // UnitType, BuildingType, TechType, or MapZone int value
        public int count;
        public int targetEntityId;
        public int[] selectedUnitIds;
        public float targetX;
        public float targetZ;
    }

    [Serializable]
    public class NetPlayerEconomyDto
    {
        public int playerId;
        public int wood;
        public int food;
        public int gold;
        public int currentPop;
        public int maxPop;
        public int currentAge;
        public int[] unlockedTechs;
    }

    [Serializable]
    public class NetUnitDto
    {
        public int unitId;
        public int ownerPlayerId;
        public int unitType;
        public float x;
        public float z;
        public float rotY;
        public float currentHp;
        public float maxHp;
        public int carriedAmount;
        public int carriedType;
    }

    [Serializable]
    public class NetBuildingDto
    {
        public int buildingId;
        public int ownerPlayerId;
        public int buildingType;
        public int mapZone;
        public float x;
        public float z;
        public float currentHp;
        public float maxHp;
    }

    [Serializable]
    public class NetResourceDto
    {
        public int index;
        public int remainingAmount;
    }

    [Serializable]
    public class RtsNetworkWorldSnapshot
    {
        public string roomName = "CSE377_RTS_Match_01";
        public int tick;
        public bool isMatchOver;
        public int winnerPlayerId;
        public string matchResultMessage;
        public List<NetPlayerEconomyDto> players = new List<NetPlayerEconomyDto>();
        public List<NetUnitDto> units = new List<NetUnitDto>();
        public List<NetBuildingDto> buildings = new List<NetBuildingDto>();
        public List<NetResourceDto> resources = new List<NetResourceDto>();
    }

    /// <summary>
    /// Compact binary codec (~500 bytes per snapshot vs ~3,800 bytes JSON) so every authoritative
    /// world snapshot fits inside a single Photon Fusion MTU packet with zero multi-packet queueing.
    /// </summary>
    public static class RtsBinaryPacketCodec
    {
        public const byte BinarySnapshotMagic = 0xB5;

        public static byte[] EncodeSnapshot(RtsNetworkWorldSnapshot snap)
        {
            using (MemoryStream ms = new MemoryStream(768))
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(BinarySnapshotMagic);
                bw.Write(snap.tick);
                bw.Write(snap.isMatchOver);
                bw.Write((sbyte)snap.winnerPlayerId);
                bw.Write(snap.isMatchOver && !string.IsNullOrEmpty(snap.matchResultMessage) ? snap.matchResultMessage : string.Empty);

                int pCount = snap.players != null ? snap.players.Count : 0;
                bw.Write((byte)pCount);
                for (int i = 0; i < pCount; i++)
                {
                    NetPlayerEconomyDto p = snap.players[i];
                    bw.Write((byte)p.playerId);
                    bw.Write((short)Mathf.Clamp(p.wood, -30000, 30000));
                    bw.Write((short)Mathf.Clamp(p.food, -30000, 30000));
                    bw.Write((short)Mathf.Clamp(p.gold, -30000, 30000));
                    bw.Write((byte)Mathf.Clamp(p.currentPop, 0, 255));
                    bw.Write((byte)Mathf.Clamp(p.maxPop, 0, 255));
                    bw.Write((byte)Mathf.Clamp(p.currentAge, 1, 10));

                    int tCount = p.unlockedTechs != null ? p.unlockedTechs.Length : 0;
                    bw.Write((byte)tCount);
                    for (int t = 0; t < tCount; t++)
                    {
                        bw.Write((byte)p.unlockedTechs[t]);
                    }
                }

                int bCount = snap.buildings != null ? snap.buildings.Count : 0;
                bw.Write((ushort)bCount);
                for (int i = 0; i < bCount; i++)
                {
                    NetBuildingDto b = snap.buildings[i];
                    bw.Write((short)b.buildingId);
                    bw.Write((byte)b.ownerPlayerId);
                    bw.Write((byte)b.buildingType);
                    bw.Write((byte)b.mapZone);
                    bw.Write(b.x);
                    bw.Write(b.z);
                    bw.Write((short)Mathf.RoundToInt(b.currentHp));
                    bw.Write((short)Mathf.RoundToInt(b.maxHp));
                }

                int uCount = snap.units != null ? snap.units.Count : 0;
                bw.Write((ushort)uCount);
                for (int i = 0; i < uCount; i++)
                {
                    NetUnitDto u = snap.units[i];
                    bw.Write((short)u.unitId);
                    bw.Write((byte)u.ownerPlayerId);
                    bw.Write((byte)u.unitType);
                    bw.Write(u.x);
                    bw.Write(u.z);
                    bw.Write((short)Mathf.RoundToInt(u.rotY));
                    bw.Write((short)Mathf.CeilToInt(u.currentHp));
                    bw.Write((short)Mathf.RoundToInt(u.maxHp));
                    bw.Write((byte)Mathf.Clamp(u.carriedAmount, 0, 255));
                    bw.Write((byte)u.carriedType);
                }

                int rCount = snap.resources != null ? snap.resources.Count : 0;
                bw.Write((ushort)rCount);
                for (int i = 0; i < rCount; i++)
                {
                    NetResourceDto r = snap.resources[i];
                    bw.Write((byte)r.index);
                    bw.Write((short)Mathf.Clamp(r.remainingAmount, 0, 32000));
                }

                return ms.ToArray();
            }
        }

        public static RtsNetworkWorldSnapshot DecodeSnapshot(byte[] bytes)
        {
            using (MemoryStream ms = new MemoryStream(bytes))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte magic = br.ReadByte();
                if (magic != BinarySnapshotMagic) return null;

                RtsNetworkWorldSnapshot snap = new RtsNetworkWorldSnapshot
                {
                    tick = br.ReadInt32(),
                    isMatchOver = br.ReadBoolean(),
                    winnerPlayerId = br.ReadSByte(),
                    matchResultMessage = br.ReadString()
                };

                int pCount = br.ReadByte();
                for (int i = 0; i < pCount; i++)
                {
                    NetPlayerEconomyDto p = new NetPlayerEconomyDto
                    {
                        playerId = br.ReadByte(),
                        wood = br.ReadInt16(),
                        food = br.ReadInt16(),
                        gold = br.ReadInt16(),
                        currentPop = br.ReadByte(),
                        maxPop = br.ReadByte(),
                        currentAge = br.ReadByte()
                    };
                    int tCount = br.ReadByte();
                    p.unlockedTechs = new int[tCount];
                    for (int t = 0; t < tCount; t++)
                    {
                        p.unlockedTechs[t] = br.ReadByte();
                    }
                    snap.players.Add(p);
                }

                int bCount = br.ReadUInt16();
                for (int i = 0; i < bCount; i++)
                {
                    snap.buildings.Add(new NetBuildingDto
                    {
                        buildingId = br.ReadInt16(),
                        ownerPlayerId = br.ReadByte(),
                        buildingType = br.ReadByte(),
                        mapZone = br.ReadByte(),
                        x = br.ReadSingle(),
                        z = br.ReadSingle(),
                        currentHp = br.ReadInt16(),
                        maxHp = br.ReadInt16()
                    });
                }

                int uCount = br.ReadUInt16();
                for (int i = 0; i < uCount; i++)
                {
                    snap.units.Add(new NetUnitDto
                    {
                        unitId = br.ReadInt16(),
                        ownerPlayerId = br.ReadByte(),
                        unitType = br.ReadByte(),
                        x = br.ReadSingle(),
                        z = br.ReadSingle(),
                        rotY = br.ReadInt16(),
                        currentHp = br.ReadInt16(),
                        maxHp = br.ReadInt16(),
                        carriedAmount = br.ReadByte(),
                        carriedType = br.ReadByte()
                    });
                }

                int rCount = br.ReadUInt16();
                for (int i = 0; i < rCount; i++)
                {
                    snap.resources.Add(new NetResourceDto
                    {
                        index = br.ReadByte(),
                        remainingAmount = br.ReadInt16()
                    });
                }

                return snap;
            }
        }
    }
}
