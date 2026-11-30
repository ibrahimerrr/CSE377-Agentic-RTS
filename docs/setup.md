# CSE-377 Agentic Multiplayer RTS — Setup & Execution Guide

This document provides exact, reproducible setup and execution instructions for running the **Unity 6 + Photon Fusion 2 Multiplayer RTS** alongside the **Python MCP Server, Local RAG Index, and Ollama (`qwen2.5:7b`) Strategic Commander** on a single Windows PC.

---

## 1. Prerequisites

| Component | Tested Version | Purpose |
| :--- | :--- | :--- |
| **Operating System** | Windows 10 / 11 (x64) | Host OS for Unity Editor + Standalone Player 2 `.exe` |
| **Unity Engine** | Unity 6 (`6000.3.28f1`, URP) | Core 3D RTS client/host engine & New Input System (`1.20.1`) |
| **Photon Fusion 2 SDK** | `v2.1.3` (installed in `Assets/Photon/`) | Authoritative Host-Client multiplayer networking |
| **Python** | Python `3.11+` (tested on `3.13.13`) | Runs AI Gateway (`:8765`), Custom MCP Server, RAG, and Evaluation Suite |
| **Ollama** | Latest Windows release | Local LLM inference runtime (`http://127.0.0.1:11434`) |
| **Local LLM Model** | `qwen2.5:7b` | Tool-calling strategic commander (`temperature: 0.0`) |

> **Zero External Python Dependencies Required:** The Python AI stack (`ai/gateway_server.py`, `ai/mcp-server/server.py`, `ai/rag/retriever.py`, `ai/agent/agent_runner.py`, and `ai/agent/validator.py`) uses pure Python Standard Library modules (`http.server`, `urllib.request`, `json`, `math`, `threading`, `re`) so it runs immediately without `pip install` conflicts.

---

## 2. Secret-Safe Photon Fusion 2 Configuration

To comply with course security requirements, **no Photon App IDs or credentials are committed to Git** (`PhotonAppSettings.asset` is intentionally left blank in version control).

1. Copy the template file at the repository root:
   ```powershell
   Copy-Item PhotonAppSettings.local.example.json PhotonAppSettings.local.json
   ```
2. Open `PhotonAppSettings.local.json` (which is ignored by `.gitignore`) and paste your Photon Fusion 2 App ID:
   ```json
   {
     "appIdFusion": "<YOUR_FUSION_APP_ID>",
     "fixedRegion": "eu"
   }
   ```
3. At runtime, `PhotonFusionBridge.cs` automatically loads `PhotonAppSettings.local.json` from the project root (in Unity Editor) or parent workspace directory (for `Builds/RTS_Player2.exe`) and injects the App ID in memory without modifying tracked Unity assets.

---

## 3. Starting Ollama & AI Gateway

### Step 3.1 — Pull and Verify Local LLM (`qwen2.5:7b`)
Open PowerShell and run:
```powershell
ollama pull qwen2.5:7b
ollama list
```
Ensure Ollama is listening on `http://127.0.0.1:11434`.

### Step 3.2 — Start the Multithreaded AI Gateway + MCP + RAG Server
From `c:\UnityProjects\RTS`:
```powershell
python ai/gateway_server.py
```
Expected startup log:
```text
[AI-GATEWAY] Starting CSE-377 RTS AI Gateway on http://127.0.0.1:8765
[AI-GATEWAY] Custom MCP Tools: 8 registered | RAG Chunks Indexed: 16
```
Verify health endpoint in a second terminal:
```powershell
Invoke-RestMethod -Uri "http://127.0.0.1:8765/api/health"
```

---

## 4. Running a Two-Player Multiplayer Match on One PC

The project supports simultaneous 2-player multiplayer testing on one machine:
- **Player 1 (Blue — South Base, `Z = -26`):** Runs inside the **Unity Editor** as `GameMode.Host` (`session_id: player_1`).
- **Player 2 (Red — North Base, `Z = +26`):** Runs as a **Standalone Windows `.exe`** (`Builds/RTS_Player2.exe`, `1600x900` resizable window) as `GameMode.Client` (`session_id: player_2`).

### Step 4.1 — Build Player 2 Standalone Client (If Not Already Built)
Inside Unity Editor:
1. Open `Assets/Scenes/SampleScene.unity`.
2. Use menu **RTS -> Build Player 2 Standalone (.exe)** (or `BuildPipeline` via `RtsStandaloneBuilder.cs`), which outputs `Builds/RTS_Player2.exe`.

### Step 4.2 — Launch Match
1. Press **Play** in the **Unity Editor** (starts Photon Fusion 2 `Host` in session `CSE377_RTS_Match_01`, region `eu`).
2. Launch `Builds/RTS_Player2.exe` (connects automatically as `Client` to `CSE377_RTS_Match_01`; top-right HUD confirms `Players in room: 2/2`).
3. Both players start symmetrically in **Age I** with `TownCenter + Barracks + ArcheryRange` and `3x Worker + 3x Spearman + 4x Archer` (all `Idle`, awaiting player or approved AI orders).

---

## 5. Running Automated Tests & M6 Evaluation Suite

### 5.1 Custom MCP Tool Protocol & Isolation Unit Tests
Validates JSON-RPC `initialize`, `tools/list` (8 tools), valid inputs, 6 invalid/adversarial inputs, and `player_1` vs `player_2` Fog-of-War session isolation:
```powershell
python ai/mcp-server/tests/test_mcp_tools.py
```
Outputs `ai/mcp-server/tests/mcp_test_report.json`.

### 5.2 End-to-End Evaluation Suite (16 Labeled Prompts)
Runs 14 live queries through `qwen2.5:7b` + MCP + RAG + Action Validator plus 2 deterministic malformed/stale-state validator stress tests:
```powershell
python evaluation/run_evaluation.py
```
Outputs:
- `evaluation/results.csv` — Per-prompt latency, expected vs. observed MCP tools, schema/state validity, and notes.
- `evaluation/summary_metrics.json` — Aggregate mean/median/min/max/p95 latency, tool-call accuracy, invalid-action rate, validator rejection accuracy, and prompt-injection pass rate.
- `evaluation/detailed_logs.json` — Complete JSON traces of every tool call, retrieved RAG chunk, and validated `ActionPlan`.
