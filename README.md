# CSE-377 Agentic Multiplayer Real-Time Strategy (RTS)

**Student:** İbrahim Er (`20210808038`)  
**GitHub Repository:** https://github.com/ibrahimerrr/CSE377-Agentic-RTS  
**Course:** CSE-377 Game Programming — Term Project (Milestones M1–M6 Complete)  
**Engine:** Unity 6 (`6000.3.28f1`, URP, New Input System `1.20.1`)  
**Networking:** Photon Fusion 2 (`v2.1.3`) — Host-Authoritative Multiplayer (`GameMode.Host` + `GameMode.Client`)  
**AI Architecture:** Custom Python MCP Server (8 Tools) + Semantic State & Legal/Soft Action Mask + Local BM25 RAG (16 Chunks) + Local Ollama LLM (`qwen2.5:7b`, `temperature: 0.0`) + Human-in-the-Loop Double Validator  

---

## Key Features Implemented

1. **Symmetric 3D Multiplayer RTS (`Photon Fusion 2`):**
   - **Player 1 (Blue, South Base `Z = -26`)** in Unity Editor (`Host`) vs. **Player 2 (Red, North Base `Z = +26`)** in Standalone `.exe` (`Client`), connected via Photon Cloud (`eu`, session `CSE377_RTS_Match_01`) using a custom ~500-byte binary snapshot codec (`RtsBinaryPacketCodec`) at `32 Hz`.
   - **3 Resources** (`Wood`, `Food`, `Gold`), **4 Buildings** (`TownCenter`, `Barracks`, `ArcheryRange`, `Stable`), **6 Units** (`Worker`, `Spearman`, `Archer` with parabolic arrow projectiles, `Swordsman`, `Cavalry`, `HeavyKnight`), **4 Technologies** (`Age2`, `IronWeapons`, `Fletching`, `ScaleArmor`), and **Town Center Destruction** win/loss synchronization.
   - 157 CC0 3D models from 6 Kenney packs assembled dynamically via [`RtsVisualFactory.cs`](file:///c:/UnityProjects/RTS/Assets/Scripts/Core/RtsVisualFactory.cs).

2. **Custom MCP Server & Semantic Decision Architecture (`ai/mcp-server/server.py`):**
   - **8 Narrow Read-Only MCP Tools:** `get_player_resources`, `get_army_status`, `get_visible_enemies`, `get_technology_status`, `get_recent_events`, `estimate_plan_cost`, `search_game_knowledge`, and `get_tactical_and_legal_actions`.
   - **Derived Semantic State + Two-Layer Action Masking:** Computes game `phase` (`EARLY_ECONOMY`, `UNDER_ATTACK`, `ENEMY_ARMY_DESTROYED`, `POPULATION_AT_CAP`), `army_ratio`, Hard Legal Action Mask, and Soft Phase Mask so the 7B LLM presses the advantage (`ALL_OUT_ATTACK`) instead of training redundant units after an enemy wipe.

3. **Local RAG Knowledge Base (`ai/rag/`):**
   - 16 indexed chunks across `units.json`, `technologies.json`, and `rules_and_tactics.md` retrieved via BM25 + tactical synonym expansion with explicit `source_id` citations.

4. **Security, Fog-of-War Isolation & Human-in-the-Loop Control:**
   - Pre-model Fog-of-War filtering in [`AiSafeSnapshot.cs`](file:///c:/UnityProjects/RTS/Assets/Scripts/AI/AiSafeSnapshot.cs) + session binding (`player_1` vs. `player_2`) + prompt-injection refusal.
   - Strict JSON Schema validation (`action_plan.schema.json`), interactive `[APPROVE]` / `[REJECT]` UI in [`AiCommanderPanel.cs`](file:///c:/UnityProjects/RTS/Assets/Scripts/UI/AiCommanderPanel.cs), and stale-state re-validation in [`GameActionValidator.cs`](file:///c:/UnityProjects/RTS/Assets/Scripts/AI/GameActionValidator.cs).

---

## Repository Structure

```text
RTS/
├── Assets/
│   ├── Photon/                        # Official Photon Fusion 2 SDK (v2.1.3)
│   ├── Resources/KenneyArt/           # CC0 3D FBX models & colormap textures
│   └── Scripts/
│       ├── AI/                        # AiSafeSnapshot, VisibilityService, GameActionValidator, AiGatewayClient
│       ├── Buildings/                 # RtsBuilding production queues & population cap bonuses
│       ├── Core/                      # RtsGameManager, RtsPlayerController, RtsVisualFactory
│       ├── Networking/                # PhotonFusionBridge, RtsNetworkManager, RtsBinaryPacketCodec
│       ├── Resources/                 # RtsResourceNode (Wood, Food, Gold)
│       ├── UI/                        # RtsHudController, AiCommanderPanel
│       └── Units/                     # RtsUnit (harvesting, combat triangle, arrow projectiles)
├── ai/
│   ├── gateway_server.py              # Multithreaded HTTP AI Gateway (http://127.0.0.1:8765)
│   ├── mcp-server/                    # Custom 8-tool MCP Server & test suite (tests/test_mcp_tools.py)
│   ├── agent/                         # Ollama agent_runner.py, validator.py & schemas/action_plan.schema.json
│   └── rag/                           # Knowledge base (units.json, technologies.json, rules_and_tactics.md) & BM25 retriever
├── evaluation/                        # prompts.jsonl, run_evaluation.py, results.csv, summary_metrics.json, security-tests.md
├── docs/
│   ├── setup.md                       # Complete setup, secret-safe AppID config, & demo run instructions
│   ├── architecture.md                # System architecture, Mermaid diagrams, & MCP specification
│   └── report/                        # IEEE A4 Technical Report (.md + printable 2-column .html) & Live Demo Guide
├── PhotonAppSettings.local.example.json # Template for local git-ignored PhotonAppSettings.local.json
└── Builds/                            # Git-ignored standalone build output (RTS_Player2.exe)
```

---

## Quick Start

See [**docs/setup.md**](file:///c:/UnityProjects/RTS/docs/setup.md) for step-by-step instructions:
1. Copy `PhotonAppSettings.local.example.json` to `PhotonAppSettings.local.json` and insert your Photon Fusion 2 App ID.
2. Ensure Ollama has `qwen2.5:7b` (`ollama pull qwen2.5:7b`) and start the AI Gateway:
   ```powershell
   python ai/gateway_server.py
   ```
3. Press **Play** in Unity Editor (**Player 1 Host**) and launch `Builds/RTS_Player2.exe` (**Player 2 Client**).
4. Run automated verification & evaluation:
   ```powershell
   python ai/mcp-server/tests/test_mcp_tools.py
   python evaluation/run_evaluation.py
   ```
