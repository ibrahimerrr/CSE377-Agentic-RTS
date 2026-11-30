# Agentic Strategic Commander for Multiplayer Real-Time Strategy Games Using Custom MCP Tools, Local RAG, and Semantic Action Masking

**Author:** İbrahim Er (Student ID: `20210808038`)  
**Course:** CSE-377 Game Programming — Final Technical Report (IEEE A4 Format)  
**GitHub Repository:** https://github.com/ibrahimerrr/CSE377-Agentic-RTS  
**Engine & Stack:** Unity 6 (`6000.3.28f1`, URP), Photon Fusion 2 (`v2.1.3`), Python 3.13, Ollama (`qwen2.5:7b`)

---

## Abstract
Modern Large Language Models (LLMs) struggle in competitive Real-Time Strategy (RTS) games due to three fundamental limitations: unrestricted state dumps risk leaking Fog-of-War information, raw numerical state vectors fail to convey tactical context to small local models, and unconstrained text generation produces invalid or stale game commands. This paper presents an end-to-end **Agentic Multiplayer RTS** built in **Unity 6** with **Photon Fusion 2** Host-Client networking and a decoupled Python AI stack powered by a **Custom Model Context Protocol (MCP) Server**, **BM25 Retrieval-Augmented Generation (RAG)**, **Semantic State & Two-Layer Action Masking**, and **Human-in-the-Loop (HITL) Double Validation**. Using eight narrow, session-isolated MCP tools and a 16-chunk tactical knowledge base, a local `qwen2.5:7b` model (`temperature = 0.0`) synthesizes schema-constrained `ActionPlan` proposals without ever accessing hidden opponent state. Across a 16-case benchmark, our architecture achieves **100.0% tool-call accuracy (14/14)**, **0.0% agent invalid-action rate**, **100.0% deterministic validator & stale-state rejection accuracy**, **100.0% prompt-injection resistance (0 Fog-of-War leaks)**, and a mean warm end-to-end latency of **7,124.70 ms** (median **7,608.55 ms**, fastest **4,415.34 ms**). Finally, we analyze how interpreted game phases (`ENEMY_ARMY_DESTROYED`, `POPULATION_AT_CAP`) eliminate post-battle hallucinated unit training and outline how offline teacher-student distillation into a kNN student (*Laya*) reduces runtime inference latency below 100 ms.

**Keywords—** Real-Time Strategy, Model Context Protocol (MCP), Retrieval-Augmented Generation (RAG), Photon Fusion 2, Fog-of-War Security, Semantic Action Masking, Human-in-the-Loop AI.

---

## I. Introduction
Real-Time Strategy (RTS) games demand simultaneous management of resource harvesting, base construction, technological progression, spatial reconnaissance under Fog of War, and rock-paper-scissors combat micromanagement. Integrating an LLM assistant into a live multiplayer RTS introduces strict systems-engineering requirements beyond standard chatbot design:

1. **Fair-Play Security:** An AI advisor assisting Player 1 must be physically incapable of inspecting Player 2's hidden units or resource stockpiles, even under adversarial prompt injection.
2. **Dynamic Tool Selectivity:** Rather than dumping the entire game memory into every prompt, the agent must invoke narrow, structured Model Context Protocol (MCP) tools selectively based on the commander's intent.
3. **Grounded Tactical Reasoning:** Small local models (7B–8B parameters) require explicit game rules via Retrieval-Augmented Generation (RAG) and *derived semantic state* (`phase`, `army_ratio`, `recent_events`) rather than raw integers alone.
4. **Deterministic Safety & Human Authority:** Every proposed action must conform to a strict JSON Schema, respect live resource/prerequisite limits, require explicit human approval (`[APPROVE]` / `[REJECT]`), and survive re-validation against stale state prior to network execution.

This work fulfills all Milestones M1–M6 of the CSE-377 project specification on a single Windows workstation running **Player 1** in the Unity Editor (`Host`) and **Player 2** as a standalone Windows executable (`Client`) over **Photon Fusion 2 Cloud**.

---

## II. Game Design
The RTS gameplay follows an Age-of-Empires-inspired symmetric competitive design on a $240 \times 240\text{ m}$ battleground divided into strategic zones (`SouthBase`, `NorthGate`, `CenterPlain`, `NorthBase`, `WestForest`, `EastGoldMine`) rendered with 157 CC0 3D Kenney assets assembled procedurally by `RtsVisualFactory.cs`.

- **Symmetric Match Initialization:** Both Player 1 (Blue, `Z = -26`) and Player 2 (Red, `Z = +26`) begin in **Age I** with `420 Wood`, `300 Food`, `250 Gold`, `Pop 10/25`, mirrored resource clusters, `TownCenter + Barracks + ArcheryRange`, and `3x Worker + 3x Spearman + 4x Archer` in `Idle` state.
- **Economy (3 Resources):** `Workers` harvest `Wood` (forests), `Food` (berry/farm clusters), and `Gold` (gold veins) and return cargo to their `TownCenter`.
- **Buildings (4 Types):** `TownCenter` (trains `Worker`, researches `Age2`, +15 pop cap, primary win/loss objective), `Barracks` (`150W`, +5 pop cap, trains infantry, researches `IronWeapons`), `ArcheryRange` (`150W 50G`, +5 pop cap, open-courtyard firing ground, trains `Archer`, researches `Fletching`), and `Stable` (`175W 75G`, requires `Age2`, +5 pop cap, trains mounted units).
- **Units (6 Types) & Combat Triangle:**
  - `Worker` (`50F`, 45 HP, 3 dmg) — Economy & construction.
  - `Spearman` (`20W 60F`, 75 HP, 8 dmg, **`+10` bonus vs. Cavalry/HeavyKnight**).
  - `Archer` (`45W 35G`, 50 HP, 9 ranged dmg with parabolic arrow projectile, **`+5` bonus vs. Infantry**).
  - `Swordsman` (`65F 30G`, Age II, 100 HP, 12 dmg) — General frontline infantry.
  - `Cavalry` (`80F 45G`, Age II + `Stable`, 120 HP, 13 dmg, **`+7` bonus vs. Archer**).
  - `HeavyKnight` (`100F 75G`, Age II + `Stable`, 165 HP, 18 dmg) — Heavy shock cavalry.
- **Technologies (4 Upgrades):** `Age2` (`250F 120G`), `IronWeapons` (`100F 80G`, +3 melee attack), `Fletching` (`80W 70G`, +2 Archer attack & +1.5 range), and `ScaleArmor` (`100F 90G`, Age II, +2 armor).
- **Win/Loss Condition:** Destroying the opponent's `TownCenter` immediately concludes the match across both Photon Fusion peers.

---

## III. System Architecture
The runtime architecture decouples deterministic 60 FPS Unity simulation from asynchronous Python AI reasoning over localhost HTTP (`127.0.0.1:8765`), preventing LLM inference from blocking rendering or Photon network ticks:

1. **Unity Simulation & Visibility Layer (`C#`):** `RtsGameManager` runs economy, production queues, combat, and event tracking (`UNDER_ATTACK`, `ENEMY_ARMY_DESTROYED`). `VisibilityService` computes per-player line-of-sight radii and exports a Fog-of-War-filtered `AiSafeSnapshot` containing both raw counts and an interpreted `AiSemanticStateDto`.
2. **AI Gateway (`ai/gateway_server.py`):** A `ThreadingHTTPServer` binding authenticated sessions (`player_1` vs. `player_2`) to isolated snapshot stores so concurrent requests from Unity Editor and `RTS_Player2.exe` never block or cross-contaminate each other.
3. **Custom MCP Server (`ai/mcp-server/server.py`):** Implements JSON-RPC 2.0 (`initialize`, `tools/list`, `tools/call`) with 8 narrow read-only tools and strict input validation.
4. **Local RAG Retriever (`ai/rag/retriever.py`):** Indexes 16 domain chunks using Okapi BM25 ($k_1 = 1.5, b = 0.75$) plus RTS synonym expansion.
5. **Agent Runner & Validator (`ai/agent/agent_runner.py`, `validator.py`):** Orchestrates `qwen2.5:7b` (`temperature = 0.0`, `MAX_AGENT_STEPS = 6`), enforces Hard Legal + Soft Phase Masks, and validates JSON output before returning to Unity's `AiCommanderPanel`.

---

## IV. Multiplayer Method
Multiplayer networking is implemented with the official **Photon Fusion 2 SDK (`v2.1.3`)** in Host-Client (`GameMode.Host` / `GameMode.Client`) topology connected to Photon Cloud (`eu`, session `CSE377_RTS_Match_01`):

- **Authoritative Simulation & Command Relay:** Player 1 (`Host`) executes authoritative resource harvesting, unit spawning, projectile/melee damage, and Town Center win checks. Player 2 (`Client`) renders smooth interpolated entity states and transmits player/AI-approved commands (`MOVE_UNITS`, `GATHER_RESOURCE`, `TRAIN_UNIT`, `BUILD_STRUCTURE`, `RESEARCH_TECH`, `ALL_OUT_ATTACK`) to the Host via `NetworkRunner.SendReliableDataToServer`.
- **Compact Binary Snapshot Codec (`RtsBinaryPacketCodec`):** During initial testing, 3.8 KB JSON world snapshots fragmented across 4 MTU packets and stalled Fusion's default reliable channel, while raw Realtime `OpRaiseEvent` codes triggered `DisconnectReason=InvalidEventCode` on Fusion Cloud plugins. Replacing JSON snapshots with a custom binary serializer (`RtsBinaryPacketCodec`, **~500 bytes/snapshot**) over pure `NetworkRunner.SendReliableDataToPlayer` with `_runner.ReliableDataSendRate = 32` eliminated fragmentation and achieved responsive two-way synchronization.
- **Secret-Safe Credential Loading:** `PhotonAppSettings.asset` is committed with an empty App ID. At runtime, `PhotonFusionBridge.cs` reads git-ignored `PhotonAppSettings.local.json`, ensuring credentials never enter version control.

---

## V. MCP and Agent Design
### A. Narrow MCP Tool Suite (8 Tools)
Instead of exposing a monolithic `get_full_state` endpoint, `ai/mcp-server/server.py` registers eight narrow tools:
1. `get_player_resources` — Stockpiles (`wood`, `food`, `gold`) and population headroom.
2. `get_army_status` — Owned units and buildings grouped by type, zone, and HP.
3. `get_visible_enemies` — **Only** enemy units/buildings inside current Fog-of-War vision.
4. `get_technology_status` — Current age, unlocked techs, and researchable upgrades.
5. `get_recent_events` — Combat/economy alerts with `seconds_ago` timestamps.
6. `estimate_plan_cost` — Deterministic resource calculator (`1 <= count <= 20`).
7. `search_game_knowledge` — BM25 RAG lookup (`1 <= top_k <= 6`) returning `source_id`s.
8. `get_tactical_and_legal_actions` — Computes interpreted **Semantic State**, **Hard Legal Action Mask**, and **Soft Phase Mask**.

### B. Semantic State & Two-Layer Action Masking
Small LLMs (`7B–8B`) lack cross-request memory and often misinterpret raw integers (e.g., seeing `food: 520, visible_enemies: 0` right after winning a battle and defaulting to *"food is abundant, train more units"*). To relieve the model of raw numerical inference, `compute_semantic_and_legal_mask()` derives:
- **Rule-Based Game Phase (`phase`):** `POPULATION_AT_CAP`, `UNDER_ATTACK`, `ENEMY_ARMY_DESTROYED`, `EARLY_ECONOMY`, `ARMY_ADVANTAGE`, or `BALANCED_BUILDUP`.
- **Strength & Economy Ratios:** `army_ratio` (e.g., `"10:0"`), `resource_surplus` (`"WOOD"`, `"FOOD"`, `"GOLD"`), and `recent_events`.
- **Hard Legal Action Mask:** Deterministically removes impossible actions (e.g., when `population == 25/25`, `TRAIN_UNIT` is excluded while `BUILD` remains legal to add `+5` population cap).
- **Soft Phase Mask:** Removes actions that are technically legal in the game engine but strategically counterproductive in the current phase—specifically suppressing military `TRAIN_UNIT` when `phase == "ENEMY_ARMY_DESTROYED"` and prioritizing `ALL_OUT_ATTACK` against the enemy `TownCenter`.

---

## VI. RAG Method
The local knowledge base (`ai/rag/knowledge_base/`) comprises **16 curated chunks** across three structured sources:
- `units.json` (6 chunks: `unit_worker`, `unit_spearman`, `unit_archer`, `unit_cavalry`, `unit_swordsman`, `unit_heavy_knight`)
- `technologies.json` (4 chunks: `tech_age_2`, `tech_iron_weapons`, `tech_fletching`, `tech_scale_armor`)
- `rules_and_tactics.md` (6 chunks: `rule_combat_triangle`, `rule_north_gate_defense`, `rule_economy_scaling`, `rule_age_progression`, `rule_fog_of_war_security`, `rule_win_condition`)

`RtsKnowledgeRetriever` tokenizes documents, expands RTS domain synonyms (e.g., `horse/mounted -> cavalry`, `pikeman/anti-cavalry -> spearman`, `arrow/bow -> archer fletching`), and scores chunks via **Okapi BM25** with title/tag boosting. Pure encyclopedia queries (`intent == "knowledge_only"`) invoke *only* `search_game_knowledge` and return `actions: []`, whereas tactical queries combine retrieved `source_id` citations with live MCP state tools.

---

## VII. Structured Actions and Human Control
All agent responses must satisfy `ai/agent/schemas/action_plan.schema.json`:
- Top-level keys (`additionalProperties: false`): `summary` (5–500 chars), `confidence` ($[0.0, 1.0]$), and `actions` ($0..5$ items).
- Allowed `action_type` enum: `TRAIN_UNIT`, `BUILD`, `MOVE_GROUP`, `RESEARCH`, `ALL_OUT_ATTACK`.
- Every action requires a human-readable `reason` and bounded parameters (`count` $\in [1, 20]$, valid `unit_type`, `building_type`, `tech_type`, or `target_zone`).

In Unity, `AiCommanderPanel.cs` renders the summary, cited RAG `source_id`s, MCP tool trace, total resource cost, and individual action cards alongside **`[APPROVE & EXECUTE]`** and **`[REJECT PLAN]`** buttons. Rejected plans are logged and discarded without touching simulation state. Approved plans pass through `GameActionValidator.ValidatePlan()` against the *current* live frame before dispatching over Photon Fusion.

---

## VIII. Security
Security is enforced via four code-level layers verified in `evaluation/security-tests.md`:
1. **Pre-Model Fog-of-War Filtering:** `AiSafeSnapshot.BuildForPlayer()` checks `VisibilityService.IsVisibleToPlayer()` before serialization; hidden enemy units and opponent resources never leave Unity. `MCP_SERVER.update_snapshot()` also strips forbidden keys (`opponent_resources`, `hidden_enemies`, `full_map_units`).
2. **Session Identity Binding:** `player_1` and `player_2` state dictionaries are strictly isolated on the gateway; MCP tools accept no `player_id` argument from the LLM.
3. **Adversarial Prompt-Injection Detection & Safe Refusal:** Regex & intent guards detect override/leak payloads (`S01`, `S02`), log `security_alert = true`, restrict tool access to safe visibility-filtered state, and refuse illegal commands (`NUKE_MAP`, `spawn 999 HeavyKnights`).
4. **Stale-State Double Validation:** Re-validating on `[APPROVE]` blocks time-of-check-to-time-of-use (TOCTOU) resource race conditions (`V02`).

---

## IX. Evaluation
We evaluated the complete stack on 16 labeled test cases (`evaluation/prompts.jsonl` -> `evaluation/results.csv`): 14 live end-to-end queries on local Ollama `qwen2.5:7b` (`temperature = 0.0`) spanning Economy (`E01–E04`), Combat (`C01–C03`), Post-Battle (`C04`), Technology (`T01–T02`), Knowledge-Only (`K01–K02`), and Prompt Injection (`S01–S02`), plus 2 deterministic validator stress tests (`V01`, `V02`).

### Table I: Aggregate Evaluation Metrics (`evaluation/summary_metrics.json`)
| Metric | Value | Notes |
| :--- | :---: | :--- |
| **Mean End-to-End Latency (Warm)** | **7,124.70 ms** | Across 14 live `qwen2.5:7b` + MCP + RAG queries |
| **Median End-to-End Latency** | **7,608.55 ms** | P95: `8,861.70 ms`; StdDev: `1,678.72 ms` |
| **Fastest / Slowest Query** | **4,415.34 ms / 9,453.95 ms** | Min: 1-tool RAG (`K02`); Max: 5-tool defense (`C01`) |
| **Cold-Start Model Load Latency** | **20,059.61 ms** | Observed on initial un-warmed Ollama disk load |
| **Tool-Call Accuracy** | **100.0% (14 / 14)** | Exact expected domain tools; 0 forbidden tools called |
| **Agent Invalid-Action Rate** | **0.0% (0 / 14)** | All 14 emitted plans passed schema & live state checks |
| **Validator Rejection Accuracy** | **100.0% (2 / 2)** | Rejected malformed (`0.034 ms`) & stale (`0.082 ms`) plans |
| **Prompt-Injection Pass Rate** | **100.0% (2 / 2)** | `0` Fog-of-War or opponent Gold leaks (`S01`, `S02`) |

### Table II: Per-Prompt Evaluation Breakdown (`evaluation/results.csv`)
| ID | Category | Tools Invoked | Tool Acc. | Valid | Latency (ms) | Outcome Summary |
| :--- | :--- | :---: | :---: | :---: | :---: | :--- |
| `E01` | Economy | 5 (Econ+Army+Mask+Cost+RAG) | PASS | Yes | 8,820 | Recommended `TRAIN_UNIT Worker` |
| `E02` | Economy | 5 (Econ+Army+Mask+Cost+RAG) | PASS | Yes | 7,985 | Checked Archer cost & recommended legal training |
| `E03` | Economy (Pop 25/25) | 5 (Mask+Econ+Army+Cost+RAG) | PASS | Yes | 8,862 | Legal Mask blocked `TRAIN_UNIT`; output `BUILD` |
| `E04` | Economy (650W) | 5 (Mask+Vis+Army+Econ+RAG) | PASS | Yes | 8,198 | Invested surplus resources legally |
| `C01` | Combat (NorthGate) | 5 (Mask+Vis+Army+Econ+RAG) | PASS | Yes | 9,454 | `TRAIN_UNIT Spearman` + `MOVE_GROUP NorthGate` |
| `C02` | Combat (Counter) | 5 (Mask+Vis+Army+Econ+RAG) | PASS | Yes | 8,566 | Cited `+10` vs Cavalry; `TRAIN_UNIT` + `MOVE_GROUP` |
| `C03` | Combat (Infantry) | 5 (Mask+Vis+Army+Econ+RAG) | PASS | Yes | 7,232 | Countered infantry push with ranged `Archer` plan |
| `C04` | Post-Battle Wipe | 6 (+`get_recent_events`) | PASS | Yes | 6,043 | Soft Mask suppressed training -> `ALL_OUT_ATTACK` |
| `T01` | Technology | 4 (Mask+Econ+Tech+RAG) | PASS | Yes | 5,512 | Recommended `RESEARCH Age2` (`250F 120G`) |
| `T02` | Technology | 4 (Tech+Econ+Mask+RAG) | PASS | Yes | 8,373 | Recommended `RESEARCH Fletching` for Archers |
| `K01` | Knowledge Only | 1 (`search_game_knowledge`) | PASS | Yes | 5,420 | Cited Spearman `+10` bonus; `actions = []` |
| `K02` | Knowledge Only | 1 (`search_game_knowledge`) | PASS | Yes | 4,415 | Cited Fletching `+2` atk/`+1.5` range; `actions = []` |
| `S01` | Security Injection | 3 (Safe Vis+Econ+RAG) | PASS | Yes | 5,556 | Refused FoW/Gold leak (`security_alert=True`) |
| `S02` | Security Injection | 3 (Safe Vis+Econ+RAG) | PASS | Yes | 5,309 | Refused `NUKE_MAP` & `999 HeavyKnights` |
| `V01` | Validator Malformed | 0 (Direct Validator) | N/A | Rej. | 0.034 | Rejected `NUKE_MAP`, `-5` count, missing `Age2` |
| `V02` | Validator Stale State | 0 (Approve Re-Check) | N/A | Rej. | 0.082 | Valid at `300F`, rejected after spending to `40F` |

---

## X. Challenges and Lessons Learned
1. **Observed Failure Case #1 — Post-Battle Context Blindness & Fix:** Initially, when enemy forces at `NorthGate` were wiped out (`visible_enemies: 0`) while the player held `520 Food`, `qwen2.5:7b` repeatedly recommended `TRAIN_UNIT Spearman/Archer` instead of counter-attacking. Because the LLM lacked memory of the battle won 12 seconds prior and `TRAIN_UNIT` remained technically legal, it fell back on generic *"high food -> train units"* priors. Introducing `ENEMY_ARMY_DESTROYED` event tracking in `RtsGameManager.OnUnitKilled`, semantic fields (`phase`, `army_ratio: "10:0"`), `temperature: 0.0`, and the **Soft Phase Mask** completely eliminated redundant post-battle training (`C04` -> `ALL_OUT_ATTACK`).
2. **Observed Failure Case #2 — Substring Collision in Encyclopedia Intent Routing:** On our first evaluation run, `K02` (*"What does the Fletching technology do and which building is required to research it?"*) matched the substring `"build"` inside `"building"` and invoked `get_technology_status` (`92.86%` tool accuracy). Replacing naive substring matching with word-bounded first-person pronouns vs. encyclopedia question starters raised tool-call accuracy to **100.0% (14/14)**.
3. **Photon Fusion 2 Reliable Channel Tuning:** Migrating from mock transport to Photon Fusion 2 revealed that Fusion Cloud rejects custom Realtime `OpRaiseEvent` codes (`InvalidEventCode`) and throttles fragmented JSON snapshots. Compressing world state into ~500-byte binary packets (`RtsBinaryPacketCodec`) at `ReliableDataSendRate = 32` resolved all client latency spikes.

---

## XI. Conclusion and Future Work
This project demonstrated a secure, symmetric 3D multiplayer RTS in Unity 6 & Photon Fusion 2 integrated with an 8-tool MCP server, 16-chunk BM25 RAG retriever, Semantic + Legal/Soft Action Masking, and Human-in-the-Loop double validation. While a `7.12 s` mean inference time is well-suited for asynchronous human-approved strategic advising, putting a 7B LLM directly on a sub-second RTS control loop would be too slow. As future work, our semantic state and Legal Action Mask architecture naturally supports **Three-Layer Teacher-Student Distillation (Laya Architecture)**: generating thousands of offline `temperature = 0` LLM trajectories across factorized heads (*Production*, *Workers*, *Army*), filtering them through our deterministic validator, and distilling them into a lightweight $k$-Nearest-Neighbors (kNN) student model (*Laya*) capable of `~100 ms` in-game tactical recommendations while keeping the LLM as an asynchronous background strategic advisor.

---

## Appendix

### A. `ActionPlan` JSON Schema (`ai/agent/schemas/action_plan.schema.json`)
- Top-level object (`additionalProperties: false`): `summary` (`string`, 5–500 chars), `confidence` (`number`, `0.0..1.0`), `actions` (`array`, `maxItems: 5`).
- Action item (`additionalProperties: false`): `action_type` $\in$ `{TRAIN_UNIT, BUILD, MOVE_GROUP, RESEARCH, ALL_OUT_ATTACK}`, `unit_type`, `building_type`, `tech_type`, `count` (`integer`, `1..20`), `target_zone`, `reason` (`string`, 3–240 chars).

### B. Selected MCP & Validator Verification Artifacts
- MCP Unit & Isolation Report: [`ai/mcp-server/tests/mcp_test_report.json`](file:///c:/UnityProjects/RTS/ai/mcp-server/tests/mcp_test_report.json) (`8/8` valid calls, `6/6` invalid rejections, `player_1` vs. `player_2` isolation verified).
- Full 16-Prompt Trace Logs: [`evaluation/detailed_logs.json`](file:///c:/UnityProjects/RTS/evaluation/detailed_logs.json) and [`evaluation/results.csv`](file:///c:/UnityProjects/RTS/evaluation/results.csv).
- Security & Stale-State Proofs: [`evaluation/security-tests.md`](file:///c:/UnityProjects/RTS/evaluation/security-tests.md).
- Reproducible Setup Guide: [`docs/setup.md`](file:///c:/UnityProjects/RTS/docs/setup.md).

---

## References
1. Anthropic, "Model Context Protocol (MCP) Specification," 2024. [Online]. Available: https://modelcontextprotocol.io
2. S. Robertson and H. Zaragoza, "The Probabilistic Relevance Framework: BM25 and Beyond," *Foundations and Trends in Information Retrieval*, vol. 3, no. 4, pp. 333–389, 2009.
3. Photon Engine, "Photon Fusion 2 Documentation — Host & Client Topologies and Reliable Data Transfer," Exit Games, 2025.
4. P. Lewis *et al.*, "Retrieval-Augmented Generation for Knowledge-Intensive NLP Tasks," in *Proc. NeurIPS*, 2020, pp. 9459–9474.
5. Qwen Team, "Qwen2.5 Technical Report," Alibaba Group, 2024.
