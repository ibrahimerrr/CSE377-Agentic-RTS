using System.Collections.Generic;
using UnityEngine;

namespace CSE377.RTS.Core
{
    /// <summary>
    /// Builds rich 3D visuals for all 6 RTS units, 4 buildings, 3 resource types, and the map environment
    /// using imported Kenney CC0 3D models (Assets/Resources/KenneyArt/*) with URP-safe textured materials
    /// and multi-part stylized accents.
    /// </summary>
    public static class RtsVisualFactory
    {
        private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();
        private static readonly Dictionary<string, Texture2D> TextureCache = new Dictionary<string, Texture2D>();

        public static GameObject SpawnKenneyModel(
            string kitFolder,
            string modelName,
            Transform parent,
            Vector3 localPos,
            float targetHeight,
            float yawDeg = 0f,
            string textureName = "colormap",
            Color? tintOverride = null)
        {
            string resPath = $"KenneyArt/{kitFolder}/{modelName}";
            if (!PrefabCache.TryGetValue(resPath, out GameObject prefab) || prefab == null)
            {
                prefab = UnityEngine.Resources.Load<GameObject>(resPath);
                PrefabCache[resPath] = prefab;
            }

            if (prefab == null)
            {
                return null;
            }

            string texPath = $"KenneyArt/{kitFolder}/Textures/{textureName}";
            if (!TextureCache.TryGetValue(texPath, out Texture2D tex) || tex == null)
            {
                tex = UnityEngine.Resources.Load<Texture2D>(texPath);
                TextureCache[texPath] = tex;
            }

            GameObject instance = Object.Instantiate(prefab);
            instance.name = $"Kenney_{modelName}";

            // Strip any child colliders so parent entity collider handles selection cleanly
            Collider[] childColliders = instance.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < childColliders.Length; i++)
            {
                Object.Destroy(childColliders[i]);
            }

            // Apply URP-safe textured material to all renderers
            Color tint = tintOverride ?? Color.white;
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                RtsCatalog.ApplyTextureAndColor(renderers[i], tex, tint);
            }

            // Normalize scale and ground at Y=0 before parenting
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            if (renderers.Length > 0 && targetHeight > 0.05f)
            {
                Bounds combined = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    combined.Encapsulate(renderers[i].bounds);
                }

                float rawHeight = Mathf.Max(0.05f, combined.size.y);
                float scaleFactor = targetHeight / rawHeight;
                instance.transform.localScale = Vector3.one * scaleFactor;

                // Recompute bounds after scaling so bottom touches localPos.y
                Bounds scaledBounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    scaledBounds.Encapsulate(renderers[i].bounds);
                }

                float bottomOffset = -scaledBounds.min.y;
                float centerOffsetX = -scaledBounds.center.x;
                float centerOffsetZ = -scaledBounds.center.z;

                GameObject wrapper = new GameObject($"Model_{modelName}");
                wrapper.transform.SetParent(parent, false);
                wrapper.transform.localPosition = localPos;
                wrapper.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

                instance.transform.SetParent(wrapper.transform, false);
                instance.transform.localPosition = new Vector3(centerOffsetX, bottomOffset, centerOffsetZ);
                return wrapper;
            }

            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = localPos;
            instance.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            return instance;
        }

        public static GameObject CreatePart(
            PrimitiveType type,
            Transform parent,
            string name,
            Vector3 localPos,
            Vector3 localScale,
            Vector3 localEuler,
            Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;
            RtsCatalog.ApplyColor(go.GetComponent<Renderer>(), color);
            return go;
        }

        // =====================================================================
        // 1. BUILDINGS (TownCenter, Barracks, ArcheryRange, Stable)
        // =====================================================================
        public static void BuildBuildingVisual(GameObject root, BuildingType type, BuildingStatsDef def, Color teamColor, int playerId)
        {
            Color stoneColor = new Color(0.76f, 0.75f, 0.72f);
            Color woodColor = new Color(0.46f, 0.31f, 0.18f);
            Color goldColor = new Color(0.95f, 0.78f, 0.20f);

            // Team-colored foundation border & courtyard slab
            CreatePart(PrimitiveType.Cube, root.transform, "TeamFoundationBorder",
                new Vector3(0f, 0.08f, 0f),
                new Vector3(def.size.x + 0.6f, 0.16f, def.size.z + 0.6f),
                Vector3.zero,
                Color.Lerp(teamColor, Color.black, 0.25f));

            CreatePart(PrimitiveType.Cube, root.transform, "CourtyardSlab",
                new Vector3(0f, 0.18f, 0f),
                new Vector3(def.size.x + 0.2f, 0.12f, def.size.z + 0.2f),
                Vector3.zero,
                stoneColor);

            string bannerModel = playerId == 0 ? "banner-green" : "banner-red";
            Color bannerTint = playerId == 0 ? new Color(0.45f, 0.75f, 1.0f) : Color.white;

            switch (type)
            {
                case BuildingType.TownCenter:
                {
                    // Central Keep + 4 Corner Castle Towers + Front Gate + Team Flags
                    GameObject keep = SpawnKenneyModel("Hexagon", "building-castle", root.transform, new Vector3(0f, 0.2f, 0f), 3.6f, 0f);
                    if (keep == null)
                    {
                        CreatePart(PrimitiveType.Cube, root.transform, "KeepFallback", new Vector3(0f, 1.6f, 0f), new Vector3(3.2f, 2.8f, 3.2f), Vector3.zero, stoneColor);
                    }

                    float corner = 1.65f;
                    SpawnKenneyModel("Castle", "tower-square-roof", root.transform, new Vector3(-corner, 0.2f, -corner), 2.9f, 0f);
                    SpawnKenneyModel("Castle", "tower-square-roof", root.transform, new Vector3(corner, 0.2f, -corner), 2.9f, 90f);
                    SpawnKenneyModel("Castle", "tower-square-roof", root.transform, new Vector3(-corner, 0.2f, corner), 2.9f, 180f);
                    SpawnKenneyModel("Castle", "tower-square-roof", root.transform, new Vector3(corner, 0.2f, corner), 2.9f, 270f);

                    SpawnKenneyModel("Castle", "gate", root.transform, new Vector3(0f, 0.2f, -1.85f), 2.1f, 0f);
                    SpawnKenneyModel("Town", bannerModel, root.transform, new Vector3(-1.2f, 0.2f, -2.05f), 1.6f, 0f, "colormap", bannerTint);
                    SpawnKenneyModel("Town", bannerModel, root.transform, new Vector3(1.2f, 0.2f, -2.05f), 1.6f, 0f, "colormap", bannerTint);

                    // Tall Team Banner Flagpole on top of the Town Center
                    CreatePart(PrimitiveType.Cylinder, root.transform, "FlagPole", new Vector3(0f, 3.6f, 0f), new Vector3(0.10f, 1.2f, 0.10f), Vector3.zero, goldColor);
                    CreatePart(PrimitiveType.Cube, root.transform, "TeamFlag", new Vector3(0.48f, 4.35f, 0f), new Vector3(0.95f, 0.55f, 0.08f), Vector3.zero, teamColor);
                    break;
                }

                case BuildingType.Barracks:
                {
                    // Fortified Garrison Hall + Weapon Rack + Anvil + Team Banners
                    GameObject hall = SpawnKenneyModel("Castle", "tower-square-arch", root.transform, new Vector3(-0.35f, 0.2f, 0.2f), 2.8f, 0f);
                    SpawnKenneyModel("Castle", "wall-doorway", root.transform, new Vector3(0.75f, 0.2f, 0.2f), 2.3f, 0f);
                    SpawnKenneyModel("Dungeon", "wood-structure", root.transform, new Vector3(0f, 0.2f, -0.75f), 1.8f, 0f);
                    SpawnKenneyModel("Survival", "workbench-anvil", root.transform, new Vector3(-1.05f, 0.2f, -1.05f), 0.9f, 30f);
                    SpawnKenneyModel("Dungeon", "shield-round", root.transform, new Vector3(0.85f, 1.0f, -1.1f), 0.75f, 0f);
                    SpawnKenneyModel("Dungeon", "weapon-spear", root.transform, new Vector3(1.15f, 0.2f, -1.1f), 1.5f, 15f);
                    SpawnKenneyModel("Town", bannerModel, root.transform, new Vector3(-1.35f, 0.2f, -1.35f), 1.6f, 0f, "colormap", bannerTint);

                    if (hall == null)
                    {
                        CreatePart(PrimitiveType.Cube, root.transform, "BarracksFallback", new Vector3(0f, 1.3f, 0f), new Vector3(2.8f, 2.2f, 2.8f), Vector3.zero, stoneColor);
                    }

                    // Team Roof Crest
                    CreatePart(PrimitiveType.Cube, root.transform, "TeamCrest", new Vector3(-0.35f, 3.05f, 0.2f), new Vector3(1.5f, 0.28f, 1.5f), Vector3.zero, teamColor);
                    break;
                }

                case BuildingType.ArcheryRange:
                {
                    // Open-courtyard Archery Lodge + Square Watchtower + Pavilion + Dual Bullseye Targets (no hexagon outer wall)
                    string stallModel = playerId == 0 ? "stall-green" : "stall-red";
                    GameObject lodge = SpawnKenneyModel("Hexagon", "unit-house", root.transform, new Vector3(-0.45f, 0.2f, 0.45f), 2.35f, 0f);
                    SpawnKenneyModel("Castle", "tower-square-roof", root.transform, new Vector3(-1.05f, 0.2f, 0.85f), 2.75f, 0f);
                    SpawnKenneyModel("Town", stallModel, root.transform, new Vector3(0.75f, 0.2f, 0.55f), 1.65f, 180f, "colormap", bannerTint);
                    SpawnKenneyModel("Dungeon", "barrel", root.transform, new Vector3(-1.15f, 0.2f, -0.85f), 0.72f, 0f);
                    SpawnKenneyModel("Town", bannerModel, root.transform, new Vector3(-1.35f, 0.2f, -1.25f), 1.55f, 0f, "colormap", bannerTint);

                    if (lodge == null)
                    {
                        CreatePart(PrimitiveType.Cube, root.transform, "RangeFallback", new Vector3(-0.3f, 1.1f, 0.3f), new Vector3(2.2f, 1.8f, 2.0f), Vector3.zero, woodColor);
                    }

                    // Dual Archery Bullseye Targets in Open Courtyard
                    float[] targetXs = { 0.35f, 1.15f };
                    foreach (float tx in targetXs)
                    {
                        CreatePart(PrimitiveType.Cylinder, root.transform, "TargetStand", new Vector3(tx, 0.65f, -1.05f), new Vector3(0.11f, 0.52f, 0.11f), new Vector3(-15f, 0f, 0f), woodColor);
                        CreatePart(PrimitiveType.Cylinder, root.transform, "TargetOuter", new Vector3(tx, 0.95f, -1.12f), new Vector3(0.60f, 0.06f, 0.60f), new Vector3(90f, 0f, 0f), Color.white);
                        CreatePart(PrimitiveType.Cylinder, root.transform, "TargetRedRing", new Vector3(tx, 0.95f, -1.15f), new Vector3(0.38f, 0.07f, 0.38f), new Vector3(90f, 0f, 0f), new Color(0.9f, 0.2f, 0.2f));
                        CreatePart(PrimitiveType.Cylinder, root.transform, "TargetBullseye", new Vector3(tx, 0.95f, -1.18f), new Vector3(0.16f, 0.08f, 0.16f), new Vector3(90f, 0f, 0f), goldColor);
                    }

                    CreatePart(PrimitiveType.Cube, root.transform, "TeamBannerTop", new Vector3(-1.05f, 3.05f, 0.85f), new Vector3(0.75f, 0.35f, 0.12f), Vector3.zero, teamColor);
                    break;
                }

                case BuildingType.Stable:
                {
                    // Cavalry Barn + Wooden Corral Fences + Cart + Hay Bales + Team Roof
                    GameObject barn = SpawnKenneyModel("Hexagon", "building-farm", root.transform, new Vector3(-0.35f, 0.2f, 0.25f), 2.5f, 0f);
                    SpawnKenneyModel("Town", "cart", root.transform, new Vector3(1.05f, 0.2f, -0.85f), 0.95f, 35f);
                    SpawnKenneyModel("Town", "fence", root.transform, new Vector3(0.85f, 0.2f, 1.25f), 0.75f, 0f);
                    SpawnKenneyModel("Town", "fence", root.transform, new Vector3(1.45f, 0.2f, 0.35f), 0.75f, 90f);
                    SpawnKenneyModel("Town", "fence-gate", root.transform, new Vector3(-0.15f, 0.2f, -1.35f), 0.8f, 0f);

                    if (barn == null)
                    {
                        CreatePart(PrimitiveType.Cube, root.transform, "StableFallback", new Vector3(-0.35f, 1.2f, 0.25f), new Vector3(2.4f, 2.0f, 2.4f), Vector3.zero, woodColor);
                    }

                    // Hay Bales & Team Roof Banner
                    CreatePart(PrimitiveType.Cube, root.transform, "HayBale1", new Vector3(-1.15f, 0.45f, -0.95f), new Vector3(0.65f, 0.42f, 0.45f), new Vector3(0f, 18f, 0f), goldColor);
                    CreatePart(PrimitiveType.Cube, root.transform, "HayBale2", new Vector3(-0.95f, 0.82f, -0.95f), new Vector3(0.55f, 0.36f, 0.42f), new Vector3(0f, -12f, 0f), goldColor);
                    CreatePart(PrimitiveType.Cube, root.transform, "TeamPennant", new Vector3(-0.35f, 2.95f, 0.25f), new Vector3(0.95f, 0.42f, 0.12f), Vector3.zero, teamColor);
                    break;
                }
            }
        }

        // =====================================================================
        // 2. UNITS (Worker, Spearman, Archer, Cavalry, Swordsman, HeavyKnight)
        // =====================================================================
        public static void BuildUnitVisual(GameObject root, UnitType type, Color teamColor, int playerId, out GameObject selectionRing)
        {
            bool isMounted = type == UnitType.Cavalry || type == UnitType.HeavyKnight;

            // 1. Subtle permanent Team Pedestal Disc so Blue vs Red is crystal clear at any zoom
            CreatePart(PrimitiveType.Cylinder, root.transform, "TeamPedestal",
                new Vector3(0f, 0.04f, 0f),
                isMounted ? new Vector3(1.25f, 0.04f, 1.55f) : new Vector3(0.92f, 0.04f, 0.92f),
                Vector3.zero,
                Color.Lerp(teamColor, Color.black, 0.15f));

            // 2. Bright green Selection Ring (active when selected by player)
            selectionRing = CreatePart(PrimitiveType.Cylinder, root.transform, "SelectionRing",
                new Vector3(0f, 0.07f, 0f),
                isMounted ? new Vector3(1.55f, 0.05f, 1.85f) : new Vector3(1.22f, 0.05f, 1.22f),
                Vector3.zero,
                new Color(0.20f, 1.0f, 0.35f));
            selectionRing.SetActive(false);

            // Model pivot container for smooth walk bobbing / combat swing
            GameObject visualRoot = new GameObject("VisualModelRoot");
            visualRoot.transform.SetParent(root.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;

            Color steelColor = new Color(0.82f, 0.85f, 0.90f);
            Color darkSteel = new Color(0.32f, 0.35f, 0.40f);
            Color woodColor = new Color(0.48f, 0.32f, 0.16f);
            Color goldColor = new Color(0.96f, 0.80f, 0.22f);

            switch (type)
            {
                case UnitType.Worker:
                {
                    string charTex = playerId == 0 ? "texture-a" : "texture-b";
                    GameObject body = SpawnKenneyModel("Characters", "character-a", visualRoot.transform, new Vector3(0f, 0.06f, 0f), 1.45f, 0f, charTex);
                    if (body == null)
                    {
                        CreatePart(PrimitiveType.Capsule, visualRoot.transform, "BodyFallback", new Vector3(0f, 0.8f, 0f), new Vector3(0.65f, 0.75f, 0.65f), Vector3.zero, teamColor);
                    }

                    // Worker Straw Hat + Team Band + Pickaxe in Right Hand + Wood Pack on Back
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "WorkerHatBrim", new Vector3(0f, 1.52f, 0f), new Vector3(0.68f, 0.04f, 0.68f), Vector3.zero, new Color(0.88f, 0.76f, 0.42f));
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "WorkerHatTeamBand", new Vector3(0f, 1.58f, 0f), new Vector3(0.42f, 0.08f, 0.42f), Vector3.zero, teamColor);
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "BackPack", new Vector3(0f, 0.88f, -0.26f), new Vector3(0.38f, 0.42f, 0.22f), Vector3.zero, woodColor);

                    GameObject pickaxe = SpawnKenneyModel("Survival", "tool-pickaxe", visualRoot.transform, new Vector3(0.38f, 0.68f, 0.25f), 0.78f, 0f);
                    if (pickaxe != null)
                    {
                        pickaxe.transform.localRotation = Quaternion.Euler(35f, 0f, -15f);
                    }
                    break;
                }

                case UnitType.Spearman:
                {
                    GameObject body = SpawnKenneyModel("Dungeon", "character-human", visualRoot.transform, new Vector3(0f, 0.06f, 0f), 1.58f, 0f);
                    if (body == null)
                    {
                        CreatePart(PrimitiveType.Capsule, visualRoot.transform, "BodyFallback", new Vector3(0f, 0.85f, 0f), new Vector3(0.7f, 0.8f, 0.7f), Vector3.zero, teamColor);
                    }

                    // Team Tunic Tabard & Helmet Plume
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "TeamTabard", new Vector3(0f, 0.85f, 0f), new Vector3(0.52f, 0.56f, 0.36f), Vector3.zero, teamColor);
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "HelmetPlume", new Vector3(0f, 1.68f, -0.02f), new Vector3(0.12f, 0.22f, 0.38f), Vector3.zero, teamColor);

                    // Round Shield on Left Arm + Long Anti-Cavalry Spear in Right Hand
                    GameObject shield = SpawnKenneyModel("Dungeon", "shield-round", visualRoot.transform, new Vector3(-0.38f, 0.72f, 0.18f), 0.68f, -25f);
                    if (shield == null)
                    {
                        CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "ShieldFallback", new Vector3(-0.38f, 0.9f, 0.18f), new Vector3(0.55f, 0.06f, 0.55f), new Vector3(90f, -25f, 0f), teamColor);
                    }

                    GameObject spear = SpawnKenneyModel("Dungeon", "weapon-spear", visualRoot.transform, new Vector3(0.38f, 0.35f, 0.35f), 1.95f, 0f);
                    if (spear != null)
                    {
                        spear.transform.localRotation = Quaternion.Euler(48f, 0f, 0f);
                    }
                    else
                    {
                        CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "SpearShaft", new Vector3(0.38f, 1.0f, 0.45f), new Vector3(0.07f, 1.1f, 0.07f), new Vector3(55f, 0f, 0f), woodColor);
                    }
                    break;
                }

                case UnitType.Archer:
                {
                    string charTex = playerId == 0 ? "texture-c" : "texture-d";
                    GameObject body = SpawnKenneyModel("Characters", "character-c", visualRoot.transform, new Vector3(0f, 0.06f, 0f), 1.52f, 0f, charTex);
                    if (body == null)
                    {
                        CreatePart(PrimitiveType.Capsule, visualRoot.transform, "BodyFallback", new Vector3(0f, 0.85f, 0f), new Vector3(0.65f, 0.8f, 0.65f), Vector3.zero, teamColor);
                    }

                    // Team Ranger Hood/Cape + Quiver on Back + Recurve Bow in Front
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "TeamCloak", new Vector3(0f, 0.88f, -0.22f), new Vector3(0.52f, 0.72f, 0.10f), new Vector3(8f, 0f, 0f), teamColor);
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "Quiver", new Vector3(0.18f, 1.05f, -0.28f), new Vector3(0.16f, 0.32f, 0.16f), new Vector3(0f, 0f, -18f), woodColor);

                    // Sculpted Bow & Drawn Arrow
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "BowUpperLimb", new Vector3(0f, 1.15f, 0.45f), new Vector3(0.06f, 0.35f, 0.06f), new Vector3(-22f, 0f, 0f), woodColor);
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "BowLowerLimb", new Vector3(0f, 0.68f, 0.45f), new Vector3(0.06f, 0.35f, 0.06f), new Vector3(22f, 0f, 0f), woodColor);
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "BowString", new Vector3(0f, 0.92f, 0.32f), new Vector3(0.02f, 0.52f, 0.02f), Vector3.zero, Color.white);
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "ReadiedArrow", new Vector3(0f, 0.92f, 0.48f), new Vector3(0.03f, 0.36f, 0.03f), new Vector3(90f, 0f, 0f), goldColor);
                    break;
                }

                case UnitType.Swordsman:
                {
                    GameObject body = SpawnKenneyModel("Dungeon", "character-human", visualRoot.transform, new Vector3(0f, 0.06f, 0f), 1.65f, 0f);
                    if (body == null)
                    {
                        CreatePart(PrimitiveType.Capsule, visualRoot.transform, "BodyFallback", new Vector3(0f, 0.88f, 0f), new Vector3(0.75f, 0.85f, 0.75f), Vector3.zero, teamColor);
                    }

                    // Heavy Breastplate + Team Pauldrons + Broadsword + Heater Shield
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "Breastplate", new Vector3(0f, 0.90f, 0f), new Vector3(0.56f, 0.58f, 0.38f), Vector3.zero, steelColor);
                    CreatePart(PrimitiveType.Sphere, visualRoot.transform, "LeftPauldron", new Vector3(-0.36f, 1.12f, 0f), new Vector3(0.28f, 0.24f, 0.28f), Vector3.zero, teamColor);
                    CreatePart(PrimitiveType.Sphere, visualRoot.transform, "RightPauldron", new Vector3(0.36f, 1.12f, 0f), new Vector3(0.28f, 0.24f, 0.28f), Vector3.zero, teamColor);

                    SpawnKenneyModel("Dungeon", "shield-rectangle", visualRoot.transform, new Vector3(-0.42f, 0.62f, 0.20f), 0.78f, -20f);
                    GameObject sword = SpawnKenneyModel("Dungeon", "weapon-sword", visualRoot.transform, new Vector3(0.42f, 0.68f, 0.26f), 1.15f, 0f);
                    if (sword != null)
                    {
                        sword.transform.localRotation = Quaternion.Euler(25f, 0f, 0f);
                    }
                    break;
                }

                case UnitType.Cavalry:
                {
                    // Sculpted Warhorse Mount + Team Saddle Blanket + Mounted Rider + Lance
                    Color horseCoat = new Color(0.46f, 0.28f, 0.14f);
                    BuildHorseMount(visualRoot.transform, horseCoat, teamColor, armoredBarding: false);

                    GameObject rider = SpawnKenneyModel("Dungeon", "character-human", visualRoot.transform, new Vector3(0f, 0.92f, -0.05f), 1.35f, 0f);
                    if (rider == null)
                    {
                        CreatePart(PrimitiveType.Capsule, visualRoot.transform, "RiderFallback", new Vector3(0f, 1.55f, -0.05f), new Vector3(0.55f, 0.6f, 0.55f), Vector3.zero, teamColor);
                    }

                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "RiderCape", new Vector3(0f, 1.55f, -0.28f), new Vector3(0.46f, 0.58f, 0.08f), new Vector3(14f, 0f, 0f), teamColor);
                    SpawnKenneyModel("Dungeon", "shield-round", visualRoot.transform, new Vector3(-0.36f, 1.32f, 0.05f), 0.62f, -30f);

                    GameObject lance = SpawnKenneyModel("Dungeon", "weapon-spear", visualRoot.transform, new Vector3(0.36f, 1.15f, 0.35f), 1.85f, 0f);
                    if (lance != null)
                    {
                        lance.transform.localRotation = Quaternion.Euler(62f, 0f, 0f);
                    }
                    break;
                }

                case UnitType.HeavyKnight:
                {
                    // Armored Barded Warhorse + Plumed Great-Helm Knight + Heavy Sword & Tower Shield + Back Pennant
                    BuildHorseMount(visualRoot.transform, darkSteel, teamColor, armoredBarding: true);

                    GameObject knight = SpawnKenneyModel("Dungeon", "character-orc", visualRoot.transform, new Vector3(0f, 0.96f, -0.05f), 1.48f, 0f);
                    if (knight == null)
                    {
                        CreatePart(PrimitiveType.Capsule, visualRoot.transform, "KnightFallback", new Vector3(0f, 1.65f, -0.05f), new Vector3(0.62f, 0.65f, 0.62f), Vector3.zero, steelColor);
                    }

                    // Golden Crown/Plume & Team Shoulder Armor
                    CreatePart(PrimitiveType.Sphere, visualRoot.transform, "LeftKnightPauldron", new Vector3(-0.38f, 1.78f, -0.05f), new Vector3(0.32f, 0.28f, 0.32f), Vector3.zero, goldColor);
                    CreatePart(PrimitiveType.Sphere, visualRoot.transform, "RightKnightPauldron", new Vector3(0.38f, 1.78f, -0.05f), new Vector3(0.32f, 0.28f, 0.32f), Vector3.zero, goldColor);
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "KnightPlume", new Vector3(0f, 2.42f, -0.08f), new Vector3(0.16f, 0.28f, 0.44f), Vector3.zero, teamColor);

                    SpawnKenneyModel("Dungeon", "shield-rectangle", visualRoot.transform, new Vector3(-0.42f, 1.35f, 0.08f), 0.82f, -25f);
                    GameObject heavySword = SpawnKenneyModel("Dungeon", "weapon-sword", visualRoot.transform, new Vector3(0.44f, 1.32f, 0.28f), 1.32f, 0f);
                    if (heavySword != null)
                    {
                        heavySword.transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
                    }

                    // Back Banner Pennant
                    CreatePart(PrimitiveType.Cylinder, visualRoot.transform, "BackPole", new Vector3(0f, 2.15f, -0.35f), new Vector3(0.05f, 0.65f, 0.05f), Vector3.zero, goldColor);
                    CreatePart(PrimitiveType.Cube, visualRoot.transform, "BackBanner", new Vector3(0f, 2.52f, -0.62f), new Vector3(0.06f, 0.36f, 0.52f), Vector3.zero, teamColor);
                    break;
                }
            }
        }

        private static void BuildHorseMount(Transform parent, Color bodyColor, Color teamColor, bool armoredBarding)
        {
            Color hoofColor = new Color(0.18f, 0.16f, 0.15f);
            Color goldColor = new Color(0.95f, 0.78f, 0.20f);

            // Horse Torso
            CreatePart(PrimitiveType.Cube, parent, "HorseBody", new Vector3(0f, 0.76f, 0f), new Vector3(0.66f, 0.52f, 1.38f), Vector3.zero, bodyColor);

            // Team Saddle Blanket / Barding
            CreatePart(PrimitiveType.Cube, parent, "HorseBarding",
                new Vector3(0f, 0.80f, -0.02f),
                armoredBarding ? new Vector3(0.72f, 0.48f, 1.15f) : new Vector3(0.70f, 0.32f, 0.72f),
                Vector3.zero,
                teamColor);

            if (armoredBarding)
            {
                CreatePart(PrimitiveType.Cube, parent, "GoldTrim", new Vector3(0f, 0.62f, 0f), new Vector3(0.74f, 0.08f, 1.18f), Vector3.zero, goldColor);
            }

            // 4 Horse Legs
            CreatePart(PrimitiveType.Cylinder, parent, "LegFL", new Vector3(-0.22f, 0.34f, 0.46f), new Vector3(0.15f, 0.34f, 0.15f), Vector3.zero, bodyColor);
            CreatePart(PrimitiveType.Cylinder, parent, "LegFR", new Vector3(0.22f, 0.34f, 0.46f), new Vector3(0.15f, 0.34f, 0.15f), Vector3.zero, bodyColor);
            CreatePart(PrimitiveType.Cylinder, parent, "LegBL", new Vector3(-0.22f, 0.34f, -0.46f), new Vector3(0.16f, 0.34f, 0.16f), Vector3.zero, bodyColor);
            CreatePart(PrimitiveType.Cylinder, parent, "LegBR", new Vector3(0.22f, 0.34f, -0.46f), new Vector3(0.16f, 0.34f, 0.16f), Vector3.zero, bodyColor);

            // Neck, Head, and Tail
            CreatePart(PrimitiveType.Cube, parent, "HorseNeck", new Vector3(0f, 1.15f, 0.58f), new Vector3(0.32f, 0.56f, 0.36f), new Vector3(28f, 0f, 0f), bodyColor);
            CreatePart(PrimitiveType.Cube, parent, "HorseHead", new Vector3(0f, 1.38f, 0.82f), new Vector3(0.28f, 0.28f, 0.48f), new Vector3(22f, 0f, 0f), armoredBarding ? goldColor : bodyColor);
            CreatePart(PrimitiveType.Cube, parent, "HorseTail", new Vector3(0f, 0.72f, -0.78f), new Vector3(0.16f, 0.48f, 0.16f), new Vector3(-25f, 0f, 0f), hoofColor);
        }

        // =====================================================================
        // 3. RESOURCE NODES (Wood, Food, Gold)
        // =====================================================================
        public static GameObject BuildResourceVisual(ResourceType type, Vector3 worldPos, int entityId)
        {
            GameObject root = new GameObject($"Resource_{type}_{entityId}");
            root.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.1f, 0f);
            col.size = new Vector3(2.2f, 2.2f, 2.2f);

            float randomYaw = (entityId * 67f) % 360f;

            if (type == ResourceType.Wood)
            {
                string[] treeModels = { "tree-tall", "tree" };
                string chosen = treeModels[entityId % treeModels.Length];
                GameObject tree = SpawnKenneyModel("Survival", chosen, root.transform, Vector3.zero, 3.2f, randomYaw);
                if (tree == null)
                {
                    tree = SpawnKenneyModel("Castle", "tree-large", root.transform, Vector3.zero, 3.2f, randomYaw);
                }
                SpawnKenneyModel("Survival", "resource-wood", root.transform, new Vector3(0.65f, 0f, -0.45f), 0.55f, randomYaw + 40f);

                if (tree == null)
                {
                    CreatePart(PrimitiveType.Cylinder, root.transform, "Trunk", new Vector3(0f, 0.8f, 0f), new Vector3(0.45f, 0.8f, 0.45f), Vector3.zero, new Color(0.45f, 0.28f, 0.14f));
                    CreatePart(PrimitiveType.Sphere, root.transform, "Leaves", new Vector3(0f, 2.1f, 0f), new Vector3(1.8f, 1.8f, 1.8f), Vector3.zero, new Color(0.16f, 0.58f, 0.22f));
                }
            }
            else if (type == ResourceType.Food)
            {
                // Lush Berry Bush Cluster + Harvest Basket
                GameObject bush = SpawnKenneyModel("Town", "hedge", root.transform, new Vector3(0f, 0f, 0f), 1.15f, randomYaw);
                SpawnKenneyModel("Dungeon", "barrel", root.transform, new Vector3(0.75f, 0f, 0.45f), 0.65f, 0f);

                if (bush == null)
                {
                    CreatePart(PrimitiveType.Sphere, root.transform, "BushBase", new Vector3(0f, 0.65f, 0f), new Vector3(1.5f, 1.1f, 1.5f), Vector3.zero, new Color(0.20f, 0.62f, 0.24f));
                }

                // Bright Red Berries on top so Food nodes pop visually
                Color berryColor = new Color(0.95f, 0.20f, 0.28f);
                CreatePart(PrimitiveType.Sphere, root.transform, "Berry1", new Vector3(-0.32f, 1.05f, 0.25f), new Vector3(0.32f, 0.32f, 0.32f), Vector3.zero, berryColor);
                CreatePart(PrimitiveType.Sphere, root.transform, "Berry2", new Vector3(0.28f, 1.12f, -0.18f), new Vector3(0.34f, 0.34f, 0.34f), Vector3.zero, berryColor);
                CreatePart(PrimitiveType.Sphere, root.transform, "Berry3", new Vector3(0.05f, 1.18f, 0.30f), new Vector3(0.28f, 0.28f, 0.28f), Vector3.zero, berryColor);
                CreatePart(PrimitiveType.Sphere, root.transform, "Berry4", new Vector3(-0.22f, 0.95f, -0.32f), new Vector3(0.30f, 0.30f, 0.30f), Vector3.zero, berryColor);
            }
            else
            {
                // Gold Mine Vein: Dark Rock Outcrop + Gleaming Gold Crystals + Treasure Chest
                GameObject rock = SpawnKenneyModel("Survival", "resource-stone-large", root.transform, Vector3.zero, 1.45f, randomYaw);
                SpawnKenneyModel("Dungeon", "chest", root.transform, new Vector3(0.82f, 0f, -0.45f), 0.62f, -30f);

                if (rock == null)
                {
                    CreatePart(PrimitiveType.Sphere, root.transform, "RockBase", new Vector3(0f, 0.55f, 0f), new Vector3(1.6f, 1.1f, 1.6f), Vector3.zero, new Color(0.38f, 0.38f, 0.42f));
                }

                Color goldOre = new Color(1.0f, 0.84f, 0.12f);
                CreatePart(PrimitiveType.Cube, root.transform, "GoldCrystal1", new Vector3(0f, 1.15f, 0f), new Vector3(0.55f, 0.85f, 0.55f), new Vector3(18f, 25f, -15f), goldOre);
                CreatePart(PrimitiveType.Cube, root.transform, "GoldCrystal2", new Vector3(-0.42f, 0.88f, 0.28f), new Vector3(0.45f, 0.68f, 0.45f), new Vector3(-22f, 10f, 24f), goldOre);
                CreatePart(PrimitiveType.Cube, root.transform, "GoldCrystal3", new Vector3(0.38f, 0.92f, 0.22f), new Vector3(0.42f, 0.65f, 0.42f), new Vector3(15f, -35f, -20f), goldOre);
            }

            return root;
        }

        // =====================================================================
        // 4. MAP ENVIRONMENT (North Gate Fortress, Roads, Cliffs, Border Forests)
        // =====================================================================
        public static void DecorateMapEnvironment(Dictionary<MapZone, Vector3> zonePositions)
        {
            GameObject ground = GameObject.Find("RTS_Ground");
            if (ground == null)
            {
                ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "RTS_Ground";
                ground.transform.position = Vector3.zero;
                RtsCatalog.ApplyColor(ground.GetComponent<Renderer>(), new Color(0.25f, 0.42f, 0.21f));
            }
            ground.transform.localScale = new Vector3(24f, 1f, 24f);

            GameObject existingGate = GameObject.Find("NorthGate_Markers");
            if (existingGate != null)
            {
                return;
            }

            GameObject envRoot = new GameObject("NorthGate_Markers");
            envRoot.transform.position = Vector3.zero;

            Vector3 gateCenter = zonePositions[MapZone.NorthGate];

            // 1. Cobblestone / Dirt Main Road from SouthBase (Z=-24) through NorthGate (Z=-6) to NorthBase (Z=+26)
            Color roadColor = new Color(0.56f, 0.48f, 0.36f);
            for (float z = -23f; z <= 25f; z += 4.0f)
            {
                CreatePart(PrimitiveType.Cube, envRoot.transform, $"MainRoad_{z:F0}",
                    new Vector3(0f, 0.02f, z),
                    new Vector3(3.6f, 0.04f, 3.8f),
                    Vector3.zero,
                    roadColor);
            }

            // 2. Grand Fortified North Gate Castle Chokepoint (at Z = -6)
            // Central Gatehouse Archway Towers (leaving X in [-4.5, +4.5] clear for armies to march through)
            SpawnKenneyModel("Castle", "tower-square", envRoot.transform, gateCenter + new Vector3(-5.8f, 0f, 0f), 5.2f, 0f);
            SpawnKenneyModel("Castle", "tower-square-roof", envRoot.transform, gateCenter + new Vector3(-5.8f, 4.6f, 0f), 2.4f, 0f);

            SpawnKenneyModel("Castle", "tower-square", envRoot.transform, gateCenter + new Vector3(5.8f, 0f, 0f), 5.2f, 0f);
            SpawnKenneyModel("Castle", "tower-square-roof", envRoot.transform, gateCenter + new Vector3(5.8f, 4.6f, 0f), 2.4f, 0f);

            // West & East Castle Curtain Walls extending across the chokepoint
            float[] wallOffsets = { -9.2f, -12.4f, -15.6f, 9.2f, 12.4f, 15.6f };
            foreach (float xOff in wallOffsets)
            {
                GameObject w = SpawnKenneyModel("Castle", "wall", envRoot.transform, gateCenter + new Vector3(xOff, 0f, 0f), 3.6f, 0f);
                if (w == null)
                {
                    CreatePart(PrimitiveType.Cube, envRoot.transform, $"WallFallback_{xOff}", gateCenter + new Vector3(xOff, 1.6f, 0f), new Vector3(3.2f, 3.2f, 1.8f), Vector3.zero, new Color(0.55f, 0.54f, 0.52f));
                }
            }

            // Outer Bastion Towers + Siege Weapons guarding North Gate
            SpawnKenneyModel("Castle", "tower-hexagon-base", envRoot.transform, gateCenter + new Vector3(-18.8f, 0f, 0f), 4.2f, 0f);
            SpawnKenneyModel("Castle", "tower-hexagon-base", envRoot.transform, gateCenter + new Vector3(18.8f, 0f, 0f), 4.2f, 0f);
            SpawnKenneyModel("Castle", "siege-ballista", envRoot.transform, gateCenter + new Vector3(-7.5f, 0f, -2.6f), 1.4f, 0f);
            SpawnKenneyModel("Castle", "siege-catapult", envRoot.transform, gateCenter + new Vector3(7.5f, 0f, 2.6f), 1.6f, 180f);
            SpawnKenneyModel("Survival", "campfire-pit", envRoot.transform, gateCenter + new Vector3(-4.6f, 0f, -2.2f), 0.65f, 0f);
            SpawnKenneyModel("Survival", "campfire-pit", envRoot.transform, gateCenter + new Vector3(4.6f, 0f, 2.2f), 0.65f, 0f);

            // 3. Decorative Border Rocks, Cliffs & Perimeter Forest Trees (outside combat lanes)
            Vector3[] rockPositions =
            {
                new Vector3(-30f, 0f, -30f), new Vector3(-32f, 0f, -8f), new Vector3(-30f, 0f, 12f), new Vector3(-28f, 0f, 32f),
                new Vector3(30f, 0f, -30f), new Vector3(32f, 0f, -8f), new Vector3(30f, 0f, 12f), new Vector3(28f, 0f, 32f),
                new Vector3(-22f, 0f, 0f), new Vector3(22f, 0f, 0f)
            };

            for (int i = 0; i < rockPositions.Length; i++)
            {
                string rockModel = (i % 2 == 0) ? "rocks-large" : "rocks-small";
                SpawnKenneyModel("Castle", rockModel, envRoot.transform, rockPositions[i], 2.4f + (i % 3) * 0.6f, i * 45f);
            }

            Vector3[] borderTrees =
            {
                new Vector3(-28f, 0f, -20f), new Vector3(-29f, 0f, -16f), new Vector3(-27f, 0f, -25f),
                new Vector3(28f, 0f, -22f), new Vector3(29f, 0f, -18f),
                new Vector3(-28f, 0f, 18f), new Vector3(-29f, 0f, 22f),
                new Vector3(28f, 0f, 20f), new Vector3(29f, 0f, 25f),
                new Vector3(-14f, 0f, 4f), new Vector3(14f, 0f, 4f)
            };

            for (int i = 0; i < borderTrees.Length; i++)
            {
                string treeModel = (i % 2 == 0) ? "tree-high" : "tree-high-round";
                SpawnKenneyModel("Town", treeModel, envRoot.transform, borderTrees[i], 3.5f + (i % 3) * 0.4f, i * 55f);
            }
        }

        // =====================================================================
        // 5. ARCHER PROJECTILE VISUAL (Parabolic Flying Arrow)
        // =====================================================================
        public static void SpawnArrowProjectile(Vector3 startWorldPos, Vector3 targetWorldPos)
        {
            GameObject arrowRoot = new GameObject("ArrowProjectileVisual");
            Vector3 p0 = startWorldPos + new Vector3(0f, 1.18f, 0f);
            Vector3 p1 = targetWorldPos + new Vector3(0f, 1.05f, 0f);
            arrowRoot.transform.position = p0;

            // Shaft
            CreatePart(PrimitiveType.Cylinder, arrowRoot.transform, "Shaft",
                Vector3.zero, new Vector3(0.045f, 0.42f, 0.045f), new Vector3(90f, 0f, 0f),
                new Color(0.76f, 0.58f, 0.30f));

            // Golden Arrowhead
            CreatePart(PrimitiveType.Cube, arrowRoot.transform, "Tip",
                new Vector3(0f, 0f, 0.44f), new Vector3(0.09f, 0.09f, 0.16f), Vector3.zero,
                new Color(1.0f, 0.88f, 0.25f));

            RtsArrowProjectile proj = arrowRoot.AddComponent<RtsArrowProjectile>();
            proj.Initialize(p0, p1, 0.28f);
        }
    }

    public class RtsArrowProjectile : MonoBehaviour
    {
        private Vector3 _start;
        private Vector3 _end;
        private float _duration;
        private float _elapsed;

        public void Initialize(Vector3 start, Vector3 end, float duration)
        {
            _start = start;
            _end = end;
            _duration = Mathf.Max(0.08f, duration);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);

            Vector3 flat = Vector3.Lerp(_start, _end, t);
            float arc = Mathf.Sin(t * Mathf.PI) * 1.15f;
            Vector3 nextPos = flat + new Vector3(0f, arc, 0f);

            Vector3 dir = nextPos - transform.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(dir.normalized);
            }
            transform.position = nextPos;

            if (t >= 1f)
            {
                Destroy(gameObject);
            }
        }
    }
}
