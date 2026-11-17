using CSE377.RTS.Core;
using UnityEngine;

namespace CSE377.RTS.Resources
{
    public class ResourceNode : MonoBehaviour
    {
        public ResourceType resourceType = ResourceType.Wood;
        public int remainingAmount = 800;
        public int harvestPerCycle = 10;
        public MapZone mapZone = MapZone.SouthBase;

        public bool IsDepleted => remainingAmount <= 0;

        public int Harvest(int requestedAmount)
        {
            if (IsDepleted) return 0;
            int taken = Mathf.Min(requestedAmount, remainingAmount);
            remainingAmount -= taken;

            if (remainingAmount <= 0)
            {
                gameObject.SetActive(false);
            }

            return taken;
        }
    }
}
