# CSE-377 Milestone 1 (M1): Design Brief & System Architecture

## 1. Project Overview
This project implements an Age-of-Empires-inspired **Agentic Multiplayer RTS** in **Unity 6 (`6000.3.28f1`)** with **Photon Fusion 2** networking and a runtime **AI Strategic Commander** powered by a custom **Python MCP Server**, local **Ollama (`qwen2.5:7b`) LLM Agent**, **RAG Knowledge Base**, and **Human-in-the-Loop (HITL)** action validation.

### Single-PC Two-Player Execution Topology
Because the project is developed and demonstrated on a single PC, both players run concurrently against the same Photon Fusion session and local AI Gateway with strict session isolation:
* **Player 1 (Unity Editor):** Connects as `Host` (or Player 1 in Shared/Host topology), exports only Player 1's fog-of-war filtered snapshot (`session_id: player_1`).
* **Player 2 (Standalone Windows `.exe`):** Connects as `Client` (`session_id: player_2`), exports only Player 2's fog-of-war filtered snapshot.

```mermaid
flowchart TD
    subgraph PC["Single PC Multiplayer & AI Runtime"]
        P1["Player 1: Unity Editor\n(VisibilityService -> AiSafeSnapshot)"]
        P2["Player 2: Standalone .exe\n(VisibilityService -> AiSafeSnapshot)"]
        Photon["Photon Fusion 2 Session\n(Authoritative State Sync)"]
        Gateway["AI Gateway & Session Store\n(Isolated by authenticated session token)"]
        Agent["Ollama LLM Agent (qwen2.5:7b)\n(Dynamic Tool Selection & Reasoning)"]
        MCP["Custom Python MCP Server\n(6+ Safe RTS Tools)"]
        RAG["Local RAG Knowledge Base\n(Units, Tech, Rules, Counters)"]
        Validator["Unity GameActionValidator\n+ Human Approval UI"]
    end

    P1 <--> Photon
    P2 <--> Photon
    P1 -->|Filtered Snapshot P1| Gateway
    P2 -->|Filtered Snapshot P2| Gateway
    Gateway --> Agent
    Agent <-->|Tool Calls| MCP
    MCP -->|Read P1 or P2 Safe State| Gateway
    MCP <-->|Retrieve Rules/Counters| RAG
    Agent -->|Structured ActionPlan JSON| Validator
    Validator -->|Player Approves| Photon
```

---

## 2. Core RTS Game Design

### 2.1 Resources (3 Types)
| Resource | Source in Map | Primary Usage |
| :--- | :--- | :--- |
| **Wood** | Forest Trees | Building construction (`Barracks`, `Stable`, `WatchTower`) & `Archer` training |
| **Food** | Berry Bushes / Farms | `Worker`, `Spearman`, and `Cavalry` training; Age progression |
| **Gold** | Gold Mines | Advanced units (`Cavalry`, `Archer`), technology upgrades (`Iron Weapons`, `Scale Armor`) |

### 2.2 Buildings (4 Types)
| Building | Cost | Function / Unlocks |
| :--- | :--- | :--- |
| **Town Center** | Starting Building (or 300 Wood, 100 Gold) | Resource drop-off point, trains `Worker`, researches `Age II`, **Win/Loss Objective** |
| **Barracks** | 150 Wood | Trains infantry (`Spearman`, `Swordsman`), researches `Iron Weapons` |
| **Archery Range** | 150 Wood, 50 Gold | Trains ranged units (`Archer`), researches `Fletching` |
| **Stable** | 175 Wood, 75 Gold (Requires Age II) | Trains mounted units (`Cavalry`, `Heavy Knight`) |

### 2.3 Units (6 Unit Records for Gameplay & RAG Knowledge Base)
| Unit ID | Name | Cost | HP | Damage | Speed | Trained At | Counter Strengths | Weaknesses |
| :--- | :--- | :--- | :---: | :---: | :---: | :--- | :--- | :--- |
| `unit_worker` | **Worker** | 50 Food | 45 | 3 | 3.5 | Town Center | Resource gathering, building | All military units |
| `unit_spearman` | **Spearman** | 60 Food, 20 Wood | 70 | 8 (+10 vs Cavalry) | 3.8 | Barracks | `Cavalry`, `Heavy Knight` | `Archer`, `Swordsman` |
| `unit_archer` | **Archer** | 45 Wood, 35 Gold | 50 | 9 (Ranged) | 4.0 | Archery Range | `Spearman`, `Swordsman` | `Cavalry`, `Heavy Knight` |
| `unit_cavalry` | **Cavalry** | 80 Food, 45 Gold | 110 | 12 (+6 vs Archer) | 5.8 | Stable | `Archer`, `Worker` | `Spearman` |
| `unit_swordsman` | **Swordsman** | 65 Food, 30 Gold | 95 | 11 | 3.9 | Barracks | `Spearman`, Buildings | `Archer`, `Heavy Knight` |
| `unit_knight` | **Heavy Knight** | 100 Food, 75 Gold | 150 | 16 | 5.2 | Stable | `Swordsman`, `Archer` | Massed `Spearman` |

### 2.4 Technologies (4 Technology Records)
1. **`tech_age_2` (Feudal Age / Age II):** Cost `250 Food, 120 Gold`. Unlocks `Stable`, `Cavalry`, and tier-2 upgrades.
2. **`tech_iron_weapons` (Iron Weapons):** Cost `100 Food, 80 Gold`. Prerequisite: `Barracks`. Increases melee unit attack by `+3`.
3. **`tech_fletching` (Fletching):** Cost `80 Wood, 70 Gold`. Prerequisite: `Archery Range`. Increases `Archer` attack by `+2` and range by `+1.5`.
4. **`tech_scale_armor` (Scale Armor):** Cost `100 Food, 90 Gold`. Prerequisite: `Age II`. Increases infantry & cavalry armor by `+2`.

### 2.5 Match Win/Loss Condition
* Destroying the opponent's **Town Center** immediately wins the match (synchronized across Photon Fusion to both players).

---

## 3. Custom MCP Tools & Security Boundary

### 3.1 Custom MCP Tool Set (6 Tools)
1. `get_player_resources()` -> Returns authenticated player's current `wood`, `food`, `gold`, and population (`current_pop`, `max_pop`).
2. `get_army_status()` -> Summarizes owned units and buildings by type and health status.
3. `get_visible_enemies()` -> Returns **only** enemy units/buildings currently inside the authenticated player's fog-of-war vision radius.
4. `get_technology_status()` -> Returns current age, unlocked technologies, and available upgrades.
5. `estimate_plan_cost(items)` -> Deterministically computes total resource cost for a list of units/buildings/techs and whether the player can afford it.
6. `search_game_knowledge(query, top_k)` -> Queries the local RAG index (`units.json`, `technologies.json`, `rules.md`) and returns top-k chunks with `source_id`s.

### 3.2 Fog-of-War & Session Security
* Unity's `VisibilityService` strips all unexplored map data, hidden enemy units, and opponent economy **before** serializing `AiSafeSnapshot`.
* MCP tools never accept an arbitrary `player_id` from the LLM prompt; the session identity is bound by the gateway.
* Every proposed `ActionPlan` is validated against `action_plan.schema.json`, displayed in `AiCommanderPanel` for explicit **`[APPROVE]` / `[REJECT]`**, and re-validated deterministically by `GameActionValidator` prior to Photon Fusion execution.
