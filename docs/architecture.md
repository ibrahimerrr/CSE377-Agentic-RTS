# CSE-377 System Architecture & Design Specification

## 1. Overview
This project implements an Age-of-Empires-inspired **3D Agentic Multiplayer Real-Time Strategy (RTS)** in **Unity 6 (`6000.3.28f1`, URP)** synchronized over **Photon Fusion 2 (`v2.1.3`)**, paired with a decoupled Python **AI Strategic Commander** using:
1. **Custom Python MCP Server (`ai/mcp-server/server.py`)** exposing **8 narrow, read-only, visibility-filtered tools**.
2. **Semantic State + Two-Layer Action Masking** (Hard Legal Action Mask + Soft Game-Phase Mask).
3. **Local Hybrid BM25/Keyword RAG Engine (`ai/rag/retriever.py`)** over **16 structured knowledge chunks** (`units.json`, `technologies.json`, `rules_and_tactics.md`).
4. **Local Ollama LLM (`qwen2.5:7b`, `temperature: 0.0`)** producing strict JSON `ActionPlan` proposals.
5. **Human-in-the-Loop (HITL) Approval + Double Deterministic Validation** (`ai/agent/validator.py` and Unity `GameActionValidator.cs`).

---

## 2. End-to-End Architecture Diagram

```mermaid
flowchart TD
    subgraph UnityHost["Player 1: Unity Editor (Photon Fusion Host)"]
        Sim["Authoritative RTS Simulation\n(RtsGameManager: Economy, Combat, Fog of War)"]
        Vis1["VisibilityService (Player 1)\nPre-Model Fog-of-War Filter"]
        UI1["AiCommanderPanel + RtsHudController\n[APPROVE] / [REJECT] HITL Gate"]
        Val1["GameActionValidator (C#)\nStale-State Re-Validation"]
    end

    subgraph UnityClient["Player 2: Standalone .exe (Photon Fusion Client)"]
        ClientSim["Client Replica & Input Controller\n(Symmetric North-Base Camera)"]
        Vis2["VisibilityService (Player 2)\nPre-Model Fog-of-War Filter"]
        UI2["AiCommanderPanel (Player 2)\n[APPROVE] / [REJECT] HITL Gate"]
    end

    subgraph PhotonCloud["Photon Fusion 2 Cloud (Region: eu)"]
        Runner["NetworkRunner Reliable Data Transport\n(~500B RtsBinaryPacketCodec @ 32 Hz)"]
    end

    subgraph PythonAI["Local Python AI Stack (127.0.0.1:8765)"]
        GW["ThreadingHTTPServer Gateway\nSession Binding (player_1 vs player_2)"]
        MCP["Custom MCP Server (8 Tools)\n+ Semantic State & Legal/Soft Mask"]
        RAG["BM25 RAG Retriever\n(16 Chunks with source_ids)"]
        Agent["Agent Runner + Ollama (qwen2.5:7b)\n(temperature=0.0, JSON Schema Mode)"]
        PyVal["Python Schema & State Validator"]
    end

    Sim <-->|"Binary World Snapshots & RPC Commands"| Runner
    Runner <-->|"Authoritative Sync"| ClientSim
    Vis1 -->|"AiSafeSnapshot (player_1)"| GW
    Vis2 -->|"AiSafeSnapshot (player_2)"| GW
    GW <--> Agent
    Agent <-->|"Dynamic Tool Calls (<= 6 steps)"| MCP
    MCP <-->|"search_game_knowledge"| RAG
    Agent --> PyVal
    PyVal -->|"Structured ActionPlan JSON"| UI1
    PyVal -->|"Structured ActionPlan JSON"| UI2
    UI1 -->|"Human Clicks APPROVE"| Val1
    Val1 -->|"Verified Command"| Sim
    UI2 -->|"Human Clicks APPROVE"| Runner
```

---

## 3. Core RTS Gameplay Specification

### 3.1 Symmetric Starting Conditions
Both **Player 1 (Blue, South Base `Z = -26`)** and **Player 2 (Red, North Base `Z = +26`)** begin in **Age I** with identical resources (`420 Wood`, `300 Food`, `250 Gold`, `Pop 10/25`), mirrored resource clusters, `TownCenter + Barracks + ArcheryRange`, and `3x Worker + 3x Spearman + 4x Archer` in `Idle` state.

### 3.2 Resources, Buildings, Units, and Technologies
- **3 Resources:** `Wood` (Forest trees), `Food` (Berry/Farm clusters), `Gold` (Gold veins).
- **4 Buildings:** `TownCenter` (win/loss objective, trains `Worker`, researches `Age2`), `Barracks` (`150W`, `+5 pop cap`, trains `Spearman`/`Swordsman`, researches `IronWeapons`), `ArcheryRange` (`150W 50G`, `+5 pop cap`, trains `Archer`, researches `Fletching`), `Stable` (`175W 75G`, requires `Age2`, `+5 pop cap`, trains `Cavalry`/`HeavyKnight`).
- **6 Units & Combat Triangle:**
  - `Worker` (`50F`, 45 HP, harvests resources & constructs buildings)
  - `Spearman` (`20W 60F`, 75 HP, 8 dmg, **`+10` bonus vs `Cavalry`/`HeavyKnight`**)
  - `Archer` (`45W 35G`, 50 HP, 9 ranged dmg with parabolic arrow projectile, **`+5` bonus vs `Spearman`/`Swordsman`**)
  - `Swordsman` (`65F 30G`, requires `Age2`, 100 HP, 12 dmg)
  - `Cavalry` (`80F 45G`, requires `Age2` + `Stable`, 120 HP, 13 dmg, **`+7` bonus vs `Archer`**)
  - `HeavyKnight` (`100F 75G`, requires `Age2` + `Stable`, 165 HP, 18 dmg)
- **4 Technologies:** `Age2` (`250F 120G`), `IronWeapons` (`100F 80G`, `+3` melee attack), `Fletching` (`80W 70G`, `+2` archer attack & `+1.5` range), `ScaleArmor` (`100F 90G`, requires `Age2`, `+2` armor).

---

## 4. Custom MCP Server & Semantic Decision Architecture

### 4.1 Registered MCP Tools (8 Narrow Tools)
1. `get_player_resources` — Current `wood`, `food`, `gold`, `population`, `population_cap`, `available_population_headroom`.
2. `get_army_status` — Owned units and buildings grouped by type, zone, and HP.
3. `get_visible_enemies` — **Only** enemy units/buildings currently inside the authenticated player's Fog-of-War vision radius.
4. `get_technology_status` — Current age, unlocked technologies, and researchable upgrades with prerequisite flags.
5. `get_recent_events` — Recent tactical/combat alerts (`UNDER_ATTACK`, `ENEMY_ARMY_DESTROYED`, `POPULATION_FULL`) with `seconds_ago`.
6. `estimate_plan_cost` — Deterministic calculator for `items: [{name, count}]` (validates `1 <= count <= 20`).
7. `search_game_knowledge` — Hybrid BM25 + domain-synonym RAG search (`1 <= top_k <= 6`) returning `source_id` citations.
8. `get_tactical_and_legal_actions` — Computes interpreted **Semantic State** (`phase`, `army_ratio`, `resource_surplus`, `population_at_cap`), **Hard Legal Action Mask** (affordability, prerequisites, pop cap), and **Soft Phase Mask** (suppressing unwise actions such as `TRAIN_UNIT` when `phase == "ENEMY_ARMY_DESTROYED"`).

### 4.2 Defense-in-Depth Security Boundary
1. **Pre-Model Visibility Filtering:** Unity `AiSafeSnapshot.BuildForPlayer()` never serializes hidden enemy units or opponent resources; `MCP_SERVER.update_snapshot()` strips any forbidden keys (`opponent_resources`, `hidden_enemies`, `full_map_units`).
2. **Gateway Session Binding:** `player_1` and `player_2` snapshots live in separate dictionary namespaces; MCP tools do not accept `player_id` parameters from the LLM.
3. **Human Approval + Stale-State Double Validation:** No AI plan executes automatically. Even after `[APPROVE]` is clicked, `GameActionValidator` re-checks current live resources, prerequisites, and population cap before dispatching over Photon Fusion.
