using System;
using System.Collections.Generic;
using UnityEngine;

namespace CSE377.RTS.Core
{
    public enum ResourceType
    {
        Wood,
        Food,
        Gold
    }

    public enum UnitType
    {
        Worker,
        Spearman,
        Archer,
        Cavalry,
        Swordsman,
        HeavyKnight
    }

    public enum BuildingType
    {
        TownCenter,
        Barracks,
        ArcheryRange,
        Stable
    }

    public enum TechType
    {
        Age2,
        IronWeapons,
        Fletching,
        ScaleArmor
    }

    public enum MapZone
    {
        SouthBase,
        NorthBase,
        NorthGate,
        CenterPlain,
        WestForest,
        EastGoldMine
    }

    [Serializable]
    public struct ResourceCost
    {
        public int wood;
        public int food;
        public int gold;

        public ResourceCost(int wood, int food, int gold)
        {
            this.wood = wood;
            this.food = food;
            this.gold = gold;
        }

        public ResourceCost Multiply(int count)
        {
            return new ResourceCost(wood * count, food * count, gold * count);
        }

        public override string ToString()
        {
            List<string> parts = new List<string>();
            if (wood > 0) parts.Add($"{wood}W");
            if (food > 0) parts.Add($"{food}F");
            if (gold > 0) parts.Add($"{gold}G");
            return parts.Count > 0 ? string.Join(" ", parts) : "Free";
        }
    }

    public class UnitStatsDef
    {
        public UnitType unitType;
        public string id;
        public string displayName;
        public ResourceCost cost;
        public float maxHp;
        public float attackDamage;
        public float armor;
        public float attackRange;
        public float attackCooldown;
        public float moveSpeed;
        public float visionRadius;
        public float trainTime;
        public BuildingType trainedAt;
        public bool requiresAge2;
        public UnitType[] bonusAgainst;
        public float bonusDamage;
    }

    public class BuildingStatsDef
    {
        public BuildingType buildingType;
        public string id;
        public string displayName;
        public ResourceCost cost;
        public float maxHp;
        public float visionRadius;
        public Vector3 size;
        public bool requiresAge2;
        public int popCapBonus;
    }

    public class TechStatsDef
    {
        public TechType techType;
        public string id;
        public string displayName;
        public ResourceCost cost;
        public BuildingType requiredBuilding;
        public bool requiresAge2;
        public string description;
    }

    public static class RtsCatalog
    {
        private static readonly Dictionary<UnitType, UnitStatsDef> Units = new Dictionary<UnitType, UnitStatsDef>
        {
            {
                UnitType.Worker, new UnitStatsDef
                {
                    unitType = UnitType.Worker,
                    id = "unit_worker",
                    displayName = "Worker",
                    cost = new ResourceCost(0, 50, 0),
                    maxHp = 45f,
                    attackDamage = 3f,
                    armor = 0f,
                    attackRange = 1.8f,
                    attackCooldown = 1.2f,
                    moveSpeed = 4.2f,
                    visionRadius = 12f,
                    trainTime = 3.5f,
                    trainedAt = BuildingType.TownCenter,
                    requiresAge2 = false,
                    bonusAgainst = Array.Empty<UnitType>(),
                    bonusDamage = 0f
                }
            },
            {
                UnitType.Spearman, new UnitStatsDef
                {
                    unitType = UnitType.Spearman,
                    id = "unit_spearman",
                    displayName = "Spearman",
                    cost = new ResourceCost(20, 60, 0),
                    maxHp = 75f,
                    attackDamage = 8f,
                    armor = 1f,
                    attackRange = 2.1f,
                    attackCooldown = 1.1f,
                    moveSpeed = 4.0f,
                    visionRadius = 13f,
                    trainTime = 4.0f,
                    trainedAt = BuildingType.Barracks,
                    requiresAge2 = false,
                    bonusAgainst = new[] { UnitType.Cavalry, UnitType.HeavyKnight },
                    bonusDamage = 10f
                }
            },
            {
                UnitType.Archer, new UnitStatsDef
                {
                    unitType = UnitType.Archer,
                    id = "unit_archer",
                    displayName = "Archer",
                    cost = new ResourceCost(45, 0, 35),
                    maxHp = 55f,
                    attackDamage = 9f,
                    armor = 0f,
                    attackRange = 7.5f,
                    attackCooldown = 1.25f,
                    moveSpeed = 4.2f,
                    visionRadius = 15f,
                    trainTime = 4.5f,
                    trainedAt = BuildingType.ArcheryRange,
                    requiresAge2 = false,
                    bonusAgainst = new[] { UnitType.Spearman, UnitType.Swordsman },
                    bonusDamage = 5f
                }
            },
            {
                UnitType.Cavalry, new UnitStatsDef
                {
                    unitType = UnitType.Cavalry,
                    id = "unit_cavalry",
                    displayName = "Cavalry",
                    cost = new ResourceCost(0, 80, 45),
                    maxHp = 115f,
                    attackDamage = 12f,
                    armor = 2f,
                    attackRange = 2.2f,
                    attackCooldown = 1.1f,
                    moveSpeed = 6.2f,
                    visionRadius = 15f,
                    trainTime = 5.0f,
                    trainedAt = BuildingType.Stable,
                    requiresAge2 = true,
                    bonusAgainst = new[] { UnitType.Archer, UnitType.Worker },
                    bonusDamage = 7f
                }
            },
            {
                UnitType.Swordsman, new UnitStatsDef
                {
                    unitType = UnitType.Swordsman,
                    id = "unit_swordsman",
                    displayName = "Swordsman",
                    cost = new ResourceCost(0, 65, 30),
                    maxHp = 95f,
                    attackDamage = 11f,
                    armor = 2f,
                    attackRange = 2.0f,
                    attackCooldown = 1.05f,
                    moveSpeed = 4.1f,
                    visionRadius = 13f,
                    trainTime = 4.5f,
                    trainedAt = BuildingType.Barracks,
                    requiresAge2 = false,
                    bonusAgainst = new[] { UnitType.Spearman },
                    bonusDamage = 5f
                }
            },
            {
                UnitType.HeavyKnight, new UnitStatsDef
                {
                    unitType = UnitType.HeavyKnight,
                    id = "unit_knight",
                    displayName = "Heavy Knight",
                    cost = new ResourceCost(0, 100, 75),
                    maxHp = 155f,
                    attackDamage = 16f,
                    armor = 3f,
                    attackRange = 2.3f,
                    attackCooldown = 1.15f,
                    moveSpeed = 5.4f,
                    visionRadius = 15f,
                    trainTime = 6.0f,
                    trainedAt = BuildingType.Stable,
                    requiresAge2 = true,
                    bonusAgainst = new[] { UnitType.Swordsman, UnitType.Archer },
                    bonusDamage = 6f
                }
            }
        };

        private static readonly Dictionary<BuildingType, BuildingStatsDef> Buildings = new Dictionary<BuildingType, BuildingStatsDef>
        {
            {
                BuildingType.TownCenter, new BuildingStatsDef
                {
                    buildingType = BuildingType.TownCenter,
                    id = "building_town_center",
                    displayName = "Town Center",
                    cost = new ResourceCost(300, 0, 100),
                    maxHp = 800f,
                    visionRadius = 20f,
                    size = new Vector3(4.2f, 3.0f, 4.2f),
                    requiresAge2 = false,
                    popCapBonus = 15
                }
            },
            {
                BuildingType.Barracks, new BuildingStatsDef
                {
                    buildingType = BuildingType.Barracks,
                    id = "building_barracks",
                    displayName = "Barracks",
                    cost = new ResourceCost(150, 0, 0),
                    maxHp = 450f,
                    visionRadius = 15f,
                    size = new Vector3(3.2f, 2.2f, 3.2f),
                    requiresAge2 = false,
                    popCapBonus = 5
                }
            },
            {
                BuildingType.ArcheryRange, new BuildingStatsDef
                {
                    buildingType = BuildingType.ArcheryRange,
                    id = "building_archery_range",
                    displayName = "Archery Range",
                    cost = new ResourceCost(150, 0, 50),
                    maxHp = 400f,
                    visionRadius = 15f,
                    size = new Vector3(3.2f, 2.0f, 3.2f),
                    requiresAge2 = false,
                    popCapBonus = 5
                }
            },
            {
                BuildingType.Stable, new BuildingStatsDef
                {
                    buildingType = BuildingType.Stable,
                    id = "building_stable",
                    displayName = "Stable",
                    cost = new ResourceCost(175, 0, 75),
                    maxHp = 480f,
                    visionRadius = 15f,
                    size = new Vector3(3.4f, 2.3f, 3.4f),
                    requiresAge2 = true,
                    popCapBonus = 5
                }
            }
        };

        private static readonly Dictionary<TechType, TechStatsDef> Techs = new Dictionary<TechType, TechStatsDef>
        {
            {
                TechType.Age2, new TechStatsDef
                {
                    techType = TechType.Age2,
                    id = "tech_age_2",
                    displayName = "Age II (Feudal Age)",
                    cost = new ResourceCost(0, 250, 120),
                    requiredBuilding = BuildingType.TownCenter,
                    requiresAge2 = false,
                    description = "Advances civilization to Age II. Unlocks Stable, Cavalry, Heavy Knight, and Scale Armor."
                }
            },
            {
                TechType.IronWeapons, new TechStatsDef
                {
                    techType = TechType.IronWeapons,
                    id = "tech_iron_weapons",
                    displayName = "Iron Weapons",
                    cost = new ResourceCost(0, 100, 80),
                    requiredBuilding = BuildingType.Barracks,
                    requiresAge2 = false,
                    description = "Increases attack damage of melee units (Spearman, Swordsman, Cavalry, Heavy Knight) by +3."
                }
            },
            {
                TechType.Fletching, new TechStatsDef
                {
                    techType = TechType.Fletching,
                    id = "tech_fletching",
                    displayName = "Fletching",
                    cost = new ResourceCost(80, 0, 70),
                    requiredBuilding = BuildingType.ArcheryRange,
                    requiresAge2 = false,
                    description = "Increases Archer attack damage by +2 and attack range by +1.5."
                }
            },
            {
                TechType.ScaleArmor, new TechStatsDef
                {
                    techType = TechType.ScaleArmor,
                    id = "tech_scale_armor",
                    displayName = "Scale Armor",
                    cost = new ResourceCost(0, 100, 90),
                    requiredBuilding = BuildingType.Barracks,
                    requiresAge2 = true,
                    description = "Increases armor of all military units by +2 (requires Age II)."
                }
            }
        };

        public static UnitStatsDef GetUnit(UnitType type) => Units[type];
        public static BuildingStatsDef GetBuilding(BuildingType type) => Buildings[type];
        public static TechStatsDef GetTech(TechType type) => Techs[type];

        public static IEnumerable<UnitStatsDef> AllUnits => Units.Values;
        public static IEnumerable<BuildingStatsDef> AllBuildings => Buildings.Values;
        public static IEnumerable<TechStatsDef> AllTechs => Techs.Values;

        private static Material _cachedBaseMaterial;
        private static readonly Dictionary<int, Material> _cachedTexturedMaterials = new Dictionary<int, Material>();

        public static Material GetBaseUrpMaterial()
        {
            if (_cachedBaseMaterial == null)
            {
                _cachedBaseMaterial = UnityEngine.Resources.Load<Material>("RTS_URP_BaseMaterial");
                if (_cachedBaseMaterial == null && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null)
                {
                    _cachedBaseMaterial = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultMaterial;
                }
                if (_cachedBaseMaterial == null && QualitySettings.renderPipeline != null)
                {
                    _cachedBaseMaterial = QualitySettings.renderPipeline.defaultMaterial;
                }
            }
            return _cachedBaseMaterial;
        }

        public static void ApplyColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;

            Material baseMat = GetBaseUrpMaterial();
            Material mat = baseMat != null ? new Material(baseMat) : renderer.material;
            if (mat == null) return;

            mat.color = color;
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness", 0.2f);
            }
            renderer.sharedMaterial = mat;
        }

        public static void ApplyTextureAndColor(Renderer renderer, Texture2D texture, Color tint)
        {
            if (renderer == null) return;
            if (texture == null)
            {
                ApplyColor(renderer, tint);
                return;
            }

            int cacheKey = (texture.GetInstanceID() * 397) ^ tint.GetHashCode();
            if (!_cachedTexturedMaterials.TryGetValue(cacheKey, out Material mat) || mat == null)
            {
                Material baseMat = GetBaseUrpMaterial();
                mat = baseMat != null ? new Material(baseMat) : new Material(renderer.sharedMaterial);
                mat.mainTexture = texture;
                mat.color = tint;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", texture);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
                _cachedTexturedMaterials[cacheKey] = mat;
            }

            renderer.sharedMaterial = mat;
        }
    }
}
