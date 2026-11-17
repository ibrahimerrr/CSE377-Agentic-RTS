# CSE-377 Agentic Multiplayer RTS

**Engine:** Unity 6 (`6000.3.28f1`)  
**Networking:** Photon Fusion 2  
**AI Architecture:** Custom Python MCP Server + Ollama (`qwen2.5:7b`) LLM Agent + Local RAG + JSON Schema Action Validator  
**Multiplayer Demo Setup (Single PC):**
- **Player 1:** Unity Editor (`player_id: player_1`)
- **Player 2:** Standalone Windows Build `.exe` (`player_id: player_2`)

## Repository Structure

```text
RTS/
├── Assets/
│   └── Scripts/
│       ├── Core/
│       ├── Units/
│       ├── Buildings/
│       ├── Resources/
│       ├── Combat/
│       ├── Networking/
│       ├── AI/
│       └── UI/
├── ai/
│   ├── mcp-server/       # Custom MCP Server & Session-Isolated Game State Store
│   ├── agent/            # Ollama LLM Agent & ActionPlan JSON Schema
│   └── rag/              # Game Knowledge Base (Units, Tech, Rules) & Retriever
├── evaluation/           # Test Prompts, Latency/Accuracy Results & Security Tests
├── docs/                 # Architecture, M1 Design Brief & IEEE Report
└── Builds/               # Ignored by Git (Local Standalone .exe for Player 2 testing)
```
