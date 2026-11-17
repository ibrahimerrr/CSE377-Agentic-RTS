using System;
using System.Collections.Generic;
using UnityEngine;

namespace CSE377.RTS.Core
{
    [Serializable]
    public class GameEventRecord
    {
        public string eventType;
        public string zone;
        public string message;
        public float timestamp;
    }

    [Serializable]
    public class PlayerFactionState
    {
        public int playerId;
        public string playerName;
        public Color factionColor;
        public int wood = 420;
        public int food = 300;
        public int gold = 250;
        public int currentPop = 0;
        public int maxPop = 15;
        public int currentAge = 1;

        private readonly HashSet<TechType> _unlockedTechs = new HashSet<TechType>();
        private readonly List<GameEventRecord> _recentEvents = new List<GameEventRecord>();

        public PlayerFactionState(int playerId, string playerName, Color factionColor)
        {
            this.playerId = playerId;
            this.playerName = playerName;
            this.factionColor = factionColor;
        }

        public IReadOnlyCollection<TechType> UnlockedTechs => _unlockedTechs;
        public IReadOnlyList<GameEventRecord> RecentEvents => _recentEvents;

        public bool HasTech(TechType tech) => _unlockedTechs.Contains(tech);

        public void UnlockTech(TechType tech)
        {
            if (_unlockedTechs.Add(tech))
            {
                if (tech == TechType.Age2)
                {
                    currentAge = 2;
                }
            }
        }

        public bool CanAfford(ResourceCost cost)
        {
            return wood >= cost.wood && food >= cost.food && gold >= cost.gold;
        }

        public bool Spend(ResourceCost cost)
        {
            if (!CanAfford(cost)) return false;
            wood -= cost.wood;
            food -= cost.food;
            gold -= cost.gold;
            return true;
        }

        public void AddResource(ResourceType type, int amount)
        {
            if (amount <= 0) return;
            switch (type)
            {
                case ResourceType.Wood:
                    wood += amount;
                    break;
                case ResourceType.Food:
                    food += amount;
                    break;
                case ResourceType.Gold:
                    gold += amount;
                    break;
            }
        }

        public void RecordEvent(string eventType, string zone, string message)
        {
            _recentEvents.Add(new GameEventRecord
            {
                eventType = eventType,
                zone = zone,
                message = message,
                timestamp = Time.time
            });

            if (_recentEvents.Count > 20)
            {
                _recentEvents.RemoveAt(0);
            }
        }
    }
}
