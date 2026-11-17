using System;
using System.Collections.Generic;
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
}
