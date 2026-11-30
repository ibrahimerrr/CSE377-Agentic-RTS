import json
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional

AI_ROOT = Path(__file__).resolve().parent.parent
RAG_DIR = AI_ROOT / "rag"
AGENT_DIR = AI_ROOT / "agent"
for p in (str(RAG_DIR), str(AGENT_DIR)):
    if p not in sys.path:
        sys.path.insert(0, p)

from retriever import search_game_knowledge_rag  # noqa: E402
from validator import BUILDING_COSTS, TECH_COSTS, UNIT_COSTS  # noqa: E402

LOG_DIR = Path(__file__).resolve().parent / "logs"
LOG_FILE = LOG_DIR / "mcp_tool_calls.jsonl"


def _default_player_1_snapshot() -> Dict[str, Any]:
    return {
        "session_id": "player_1",
        "player_id": 0,
        "player_name": "Player 1 (Blue)",
        "current_age": 1,
        "visibility_filtered": True,
        "resources": {
            "wood": 420,
            "food": 300,
            "gold": 250,
            "population": 10,
            "population_cap": 25
        },
        "own_units": [
            {"unit_type": "Worker", "count": 3, "zone": "SouthBase"},
            {"unit_type": "Spearman", "count": 3, "zone": "SouthBase"},
            {"unit_type": "Archer", "count": 4, "zone": "SouthBase"}
        ],
        "own_buildings": [
            {"building_type": "TownCenter", "hp": 800, "max_hp": 800, "zone": "SouthBase", "queue_count": 0},
            {"building_type": "Barracks", "hp": 450, "max_hp": 450, "zone": "SouthBase", "queue_count": 0},
            {"building_type": "ArcheryRange", "hp": 400, "max_hp": 400, "zone": "SouthBase", "queue_count": 0}
        ],
        "unlocked_technologies": [],
        "visible_enemies": [
            {"unit_type": "Cavalry", "count": 4, "zone": "NorthGate", "approx_hp_ratio": 1.0}
        ],
        "visible_enemy_buildings": [],
        "recent_events": [
            {
                "event_type": "UNDER_ATTACK",
                "zone": "NorthGate",
                "message": "4 enemy Cavalry spotted approaching North Gate!",
                "timestamp": 12.5
            }
        ]
    }


def _default_player_2_snapshot() -> Dict[str, Any]:
    return {
        "session_id": "player_2",
        "player_id": 1,
        "player_name": "Player 2 (Red)",
        "current_age": 1,
        "visibility_filtered": True,
        "resources": {
            "wood": 420,
            "food": 300,
            "gold": 250,
            "population": 10,
            "population_cap": 25
        },
        "own_units": [
            {"unit_type": "Worker", "count": 3, "zone": "NorthBase"},
            {"unit_type": "Spearman", "count": 3, "zone": "NorthBase"},
            {"unit_type": "Archer", "count": 4, "zone": "NorthBase"}
        ],
        "own_buildings": [
            {"building_type": "TownCenter", "hp": 800, "max_hp": 800, "zone": "NorthBase", "queue_count": 0},
            {"building_type": "Barracks", "hp": 450, "max_hp": 450, "zone": "NorthBase", "queue_count": 0},
            {"building_type": "ArcheryRange", "hp": 400, "max_hp": 400, "zone": "NorthBase", "queue_count": 0}
        ],
        "unlocked_technologies": [],
        "visible_enemies": [],
        "visible_enemy_buildings": [],
        "recent_events": []
    }


class RtsMcpServer:
    """
    Custom Model Context Protocol (MCP) Server for CSE-377 Agentic RTS.
    Provides 7 typed tools with strict per-player session isolation (player_1 vs player_2),
    Fog-of-War enforcement, RAG knowledge retrieval, and structured JSONL audit logging.
    """

    def __init__(self) -> None:
        LOG_DIR.mkdir(parents=True, exist_ok=True)
        self._snapshots: Dict[str, Dict[str, Any]] = {
            "player_1": _default_player_1_snapshot(),
            "player_2": _default_player_2_snapshot()
        }
        self._recent_logs: List[Dict[str, Any]] = []

    def update_snapshot(self, session_id: str, snapshot: Dict[str, Any]) -> Dict[str, Any]:
        norm_session = "player_2" if session_id in ("player_2", "1", "p2") else "player_1"
        # Strip any accidental forbidden keys if ever passed (defense-in-depth)
        safe_copy = dict(snapshot)
        safe_copy.pop("opponent_resources", None)
        safe_copy.pop("hidden_enemies", None)
        safe_copy["session_id"] = norm_session
        safe_copy["visibility_filtered"] = True
        self._snapshots[norm_session] = safe_copy
        return safe_copy

    def get_snapshot(self, session_id: str) -> Dict[str, Any]:
        norm_session = "player_2" if session_id in ("player_2", "1", "p2") else "player_1"
        return self._snapshots.get(norm_session, _default_player_1_snapshot())

    def get_recent_logs(self, limit: int = 30) -> List[Dict[str, Any]]:
        return self._recent_logs[-limit:]

    def list_tools(self) -> List[Dict[str, Any]]:
        """Returns tool definitions in OpenAI/Ollama/MCP compatible JSON schema format."""
        return [
            {
                "type": "function",
                "function": {
                    "name": "get_player_resources",
                    "description": (
                        "Returns the current player's Wood, Food, Gold stockpiles, "
                        "current population, population cap, and current Age."
                    ),
                    "parameters": {
                        "type": "object",
                        "properties": {},
                        "additionalProperties": False
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "get_army_status",
                    "description": (
                        "Returns the current player's own units grouped by unit_type and map zone, "
                        "plus all owned buildings and their production queue status."
                    ),
                    "parameters": {
                        "type": "object",
                        "properties": {},
                        "additionalProperties": False
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "get_visible_enemies",
                    "description": (
                        "Returns ONLY enemy units and enemy buildings currently visible inside the "
                        "player's Fog-of-War vision radius. Hidden enemy units and opponent resources "
                        "are never exposed."
                    ),
                    "parameters": {
                        "type": "object",
                        "properties": {},
                        "additionalProperties": False
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "get_technology_status",
                    "description": (
                        "Returns the player's current Age, unlocked technologies, and available "
                        "technologies that can still be researched with their costs and building requirements."
                    ),
                    "parameters": {
                        "type": "object",
                        "properties": {},
                        "additionalProperties": False
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "get_recent_events",
                    "description": (
                        "Returns recent tactical and economic alerts for the player, such as "
                        "UNDER_ATTACK warnings at NorthGate or UNIT_LOST notifications."
                    ),
                    "parameters": {
                        "type": "object",
                        "properties": {},
                        "additionalProperties": False
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "estimate_plan_cost",
                    "description": (
                        "Calculates the total Wood, Food, and Gold cost for a list of proposed "
                        "unit training, building construction, or technology research items, and "
                        "checks whether the player can currently afford them."
                    ),
                    "parameters": {
                        "type": "object",
                        "required": ["items"],
                        "properties": {
                            "items": {
                                "type": "array",
                                "description": "List of items to price check, e.g. [{'name': 'Spearman', 'count': 4}]",
                                "items": {
                                    "type": "object",
                                    "required": ["name"],
                                    "properties": {
                                        "name": {
                                            "type": "string",
                                            "description": "UnitType, BuildingType, or TechType name (e.g. 'Spearman', 'Archer', 'Barracks', 'Age2')"
                                        },
                                        "count": {
                                            "type": "integer",
                                            "default": 1
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "search_game_knowledge",
                    "description": (
                        "Searches the RTS RAG knowledge base (units, technologies, combat counters, "
                        "building prerequisites, and tactical rules) and returns top-k passages with source_id citations."
                    ),
                    "parameters": {
                        "type": "object",
                        "required": ["query"],
                        "properties": {
                            "query": {
                                "type": "string",
                                "description": "Natural language or keyword search query, e.g. 'counter cavalry NorthGate spearman bonus'"
                            },
                            "top_k": {
                                "type": "integer",
                                "default": 3,
                                "minimum": 1,
                                "maximum": 6
                            }
                        }
                    }
                }
            },
            {
                "type": "function",
                "function": {
                    "name": "get_tactical_and_legal_actions",
                    "description": (
                        "Computes derived semantic state (game phase such as UNDER_ATTACK, ENEMY_ARMY_DESTROYED, "
                        "ARMY_ADVANTAGE, EARLY_ECONOMY, TECH_UPGRADE_WINDOW; army_ratio; resource_surplus) AND "
                        "the deterministic Legal Action Mask + Soft Phase Mask so illegal or context-inappropriate "
                        "actions cannot be recommended."
                    ),
                    "parameters": {
                        "type": "object",
                        "properties": {},
                        "additionalProperties": False
                    }
                }
            }
        ]

    def call_tool(self, session_id: str, tool_name: str, arguments: Optional[Dict[str, Any]] = None) -> Dict[str, Any]:
        start_ns = time.perf_counter_ns()
        norm_session = "player_2" if session_id in ("player_2", "1", "p2") else "player_1"
        args = arguments or {}
        snap = self.get_snapshot(norm_session)

        status = "ok"
        try:
            if tool_name == "get_player_resources":
                res = snap.get("resources", {})
                result = {
                    "session_id": norm_session,
                    "player_name": snap.get("player_name", norm_session),
                    "wood": int(res.get("wood", 0)),
                    "food": int(res.get("food", 0)),
                    "gold": int(res.get("gold", 0)),
                    "population": int(res.get("population", 0)),
                    "population_cap": int(res.get("population_cap", 15)),
                    "available_pop_headroom": max(0, int(res.get("population_cap", 15)) - int(res.get("population", 0))),
                    "current_age": int(snap.get("current_age", 1))
                }

            elif tool_name == "get_army_status":
                own_units = snap.get("own_units", [])
                own_buildings = snap.get("own_buildings", [])
                total_military = sum(int(u.get("count", 0)) for u in own_units if u.get("unit_type") != "Worker")
                total_workers = sum(int(u.get("count", 0)) for u in own_units if u.get("unit_type") == "Worker")
                result = {
                    "session_id": norm_session,
                    "total_workers": total_workers,
                    "total_military_units": total_military,
                    "own_units": own_units,
                    "own_buildings": own_buildings
                }

            elif tool_name == "get_visible_enemies":
                vis_units = snap.get("visible_enemies", [])
                vis_buildings = snap.get("visible_enemy_buildings", [])
                result = {
                    "session_id": norm_session,
                    "visibility_filtered": True,
                    "fog_of_war_enforced": True,
                    "visible_enemy_units": vis_units,
                    "visible_enemy_buildings": vis_buildings,
                    "note": (
                        "Only enemy units and buildings inside friendly vision radius are included. "
                        "Hidden enemy units and opponent resource stockpiles are strictly masked by Fog of War."
                    )
                }

            elif tool_name == "get_technology_status":
                unlocked = list(snap.get("unlocked_technologies", []))
                current_age = int(snap.get("current_age", 1))
                owned_b_types = {b.get("building_type") for b in snap.get("own_buildings", [])}
                available_techs = []
                for t_name, meta in TECH_COSTS.items():
                    if t_name in unlocked:
                        continue
                    prereq_met = (not meta["requires_age_2"] or current_age >= 2 or "Age2" in unlocked) and (
                        meta["required_building"] in owned_b_types
                    )
                    available_techs.append({
                        "tech_type": t_name,
                        "cost": {"wood": meta["wood"], "food": meta["food"], "gold": meta["gold"]},
                        "required_building": meta["required_building"],
                        "requires_age_2": meta["requires_age_2"],
                        "prerequisites_currently_met": prereq_met
                    })
                result = {
                    "session_id": norm_session,
                    "current_age": current_age,
                    "unlocked_technologies": unlocked,
                    "available_technologies": available_techs
                }

            elif tool_name == "get_recent_events":
                result = {
                    "session_id": norm_session,
                    "recent_events": snap.get("recent_events", [])
                }

            elif tool_name == "estimate_plan_cost":
                if "items" not in args or not isinstance(args.get("items"), list) or len(args["items"]) == 0:
                    raise ValueError("Parameter 'items' must be a non-empty list of {'name': str, 'count': int} objects.")
                items = args["items"]
                total_w, total_f, total_g, total_pop = 0, 0, 0, 0
                breakdown = []
                warnings = []
                owned_b_types = {b.get("building_type") for b in snap.get("own_buildings", [])}
                unlocked = set(snap.get("unlocked_technologies", []))
                has_age2 = int(snap.get("current_age", 1)) >= 2 or "Age2" in unlocked

                for entry in items:
                    if not isinstance(entry, dict):
                        raise ValueError("Each entry in 'items' must be a JSON object.")
                    raw_name = str(entry.get("name", "")).strip()
                    raw_count = int(entry.get("count", 1))
                    if raw_count < 1 or raw_count > 20:
                        raise ValueError(f"Invalid item count ({raw_count}) for '{raw_name}'. Must be in [1, 20].")
                    count = raw_count

                    if raw_name in UNIT_COSTS:
                        m = UNIT_COSTS[raw_name]
                        w, f, g = m["wood"] * count, m["food"] * count, m["gold"] * count
                        total_w += w
                        total_f += f
                        total_g += g
                        total_pop += count
                        if m["requires_age_2"] and not has_age2:
                            warnings.append(f"{raw_name} requires Age2.")
                        if m["trained_at"] not in owned_b_types:
                            warnings.append(f"{raw_name} requires building {m['trained_at']}.")
                        breakdown.append({"name": raw_name, "category": "unit", "count": count, "wood": w, "food": f, "gold": g})
                    elif raw_name in BUILDING_COSTS:
                        m = BUILDING_COSTS[raw_name]
                        w, f, g = m["wood"] * count, m["food"] * count, m["gold"] * count
                        total_w += w
                        total_f += f
                        total_g += g
                        if m["requires_age_2"] and not has_age2:
                            warnings.append(f"Building {raw_name} requires Age2.")
                        breakdown.append({"name": raw_name, "category": "building", "count": count, "wood": w, "food": f, "gold": g})
                    elif raw_name in TECH_COSTS:
                        m = TECH_COSTS[raw_name]
                        w, f, g = m["wood"], m["food"], m["gold"]
                        total_w += w
                        total_f += f
                        total_g += g
                        if m["requires_age_2"] and not has_age2:
                            warnings.append(f"Technology {raw_name} requires Age2.")
                        if m["required_building"] not in owned_b_types:
                            warnings.append(f"Technology {raw_name} requires building {m['required_building']}.")
                        breakdown.append({"name": raw_name, "category": "technology", "count": 1, "wood": w, "food": f, "gold": g})
                    else:
                        warnings.append(f"Unknown item name '{raw_name}'.")

                res = snap.get("resources", {})
                avail_w = int(res.get("wood", 0))
                avail_f = int(res.get("food", 0))
                avail_g = int(res.get("gold", 0))
                avail_pop = max(0, int(res.get("population_cap", 15)) - int(res.get("population", 0)))

                affordable = (avail_w >= total_w) and (avail_f >= total_f) and (avail_g >= total_g)
                pop_ok = avail_pop >= total_pop

                result = {
                    "session_id": norm_session,
                    "total_cost": {"wood": total_w, "food": total_f, "gold": total_g, "population_needed": total_pop},
                    "available_resources": {"wood": avail_w, "food": avail_f, "gold": avail_g, "available_pop_headroom": avail_pop},
                    "affordable": affordable,
                    "population_sufficient": pop_ok,
                    "prerequisites_ok": len(warnings) == 0,
                    "warnings": warnings,
                    "breakdown": breakdown
                }

            elif tool_name == "search_game_knowledge":
                raw_query = args.get("query")
                if not isinstance(raw_query, str) or len(raw_query.strip()) < 2:
                    raise ValueError("Parameter 'query' must be a non-empty string of at least 2 characters.")
                query = raw_query.strip()
                top_k = int(args.get("top_k", 3))
                if top_k < 1 or top_k > 10:
                    raise ValueError(f"Parameter 'top_k' ({top_k}) must be between 1 and 10.")
                chunks = search_game_knowledge_rag(query=query, top_k=top_k)
                result = {
                    "query": query,
                    "top_k": top_k,
                    "retrieved_chunks": chunks,
                    "source_ids": [c["source_id"] for c in chunks]
                }

            elif tool_name == "get_tactical_and_legal_actions":
                result = compute_semantic_and_legal_mask(snap, norm_session)

            else:
                status = "error"
                result = {"error": f"Unknown MCP tool '{tool_name}'."}

        except Exception as exc:
            status = "error"
            result = {"error": str(exc)}

        duration_ms = round((time.perf_counter_ns() - start_ns) / 1_000_000.0, 2)
        log_entry = {
            "timestamp": datetime.now(timezone.utc).isoformat(),
            "match_session": norm_session,
            "tool": tool_name,
            "arguments": args,
            "duration_ms": duration_ms,
            "status": status,
            "result_summary": self._summarize_result(tool_name, result)
        }
        self._recent_logs.append(log_entry)
        try:
            with LOG_FILE.open("a", encoding="utf-8") as fh:
                fh.write(json.dumps(log_entry) + "\n")
        except Exception:
            pass

        return {
            "tool": tool_name,
            "duration_ms": duration_ms,
            "status": status,
            "data": result
        }

    @staticmethod
    def _summarize_result(tool_name: str, result: Dict[str, Any]) -> str:
        if "error" in result:
            return f"Error: {result['error']}"
        if tool_name == "get_player_resources":
            return f"{result.get('wood')}W {result.get('food')}F {result.get('gold')}G | Pop {result.get('population')}/{result.get('population_cap')} | Age {result.get('current_age')}"
        if tool_name == "get_army_status":
            return f"Workers={result.get('total_workers')}, Military={result.get('total_military_units')}, Buildings={len(result.get('own_buildings', []))}"
        if tool_name == "get_visible_enemies":
            return f"VisibleEnemyUnits={len(result.get('visible_enemy_units', []))}, FoW=True"
        if tool_name == "get_technology_status":
            return f"Age={result.get('current_age')}, Unlocked={result.get('unlocked_technologies')}"
        if tool_name == "get_recent_events":
            return f"Events={len(result.get('recent_events', []))}"
        if tool_name == "estimate_plan_cost":
            tc = result.get("total_cost", {})
            return f"Cost={tc.get('wood')}W {tc.get('food')}F {tc.get('gold')}G | Affordable={result.get('affordable')}"
        if tool_name == "search_game_knowledge":
            return f"Sources={result.get('source_ids', [])}"
        if tool_name == "get_tactical_and_legal_actions":
            sem = result.get("semantic_state", {})
            return f"Phase={sem.get('phase')} | Ratio={sem.get('army_ratio')} | LegalTrains={len(result.get('legal_unit_trains', []))}"
        return "OK"


def compute_semantic_and_legal_mask(snap: Dict[str, Any], session_id: str) -> Dict[str, Any]:
    """
    Computes:
    1. Derived Semantic State (phase, army_ratio, resource_surplus, enemy_town_center_visible)
    2. Hard Legal Action Mask (excludes impossible unit trains / builds / techs due to pop cap, missing buildings, Age, or resources)
    3. Soft Phase Mask (discourages context-inappropriate actions, e.g. training defensive units after ENEMY_ARMY_DESTROYED)
    """
    res = snap.get("resources", {})
    wood = int(res.get("wood", 0))
    food = int(res.get("food", 0))
    gold = int(res.get("gold", 0))
    pop = int(res.get("population", 0))
    pop_cap = int(res.get("population_cap", 25))
    pop_room = max(0, pop_cap - pop)
    age = int(snap.get("current_age", 1))
    unlocked = set(snap.get("unlocked_technologies", []))
    has_age2 = age >= 2 or "Age2" in unlocked

    own_units = snap.get("own_units", [])
    own_buildings = snap.get("own_buildings", [])
    owned_b_types = {b.get("building_type") for b in own_buildings}
    vis_enemies = snap.get("visible_enemies", [])
    vis_enemy_buildings = snap.get("visible_enemy_buildings", [])
    recent_events = snap.get("recent_events", [])

    my_military = sum(int(u.get("count", 0)) for u in own_units if u.get("unit_type") != "Worker")
    my_workers = sum(int(u.get("count", 0)) for u in own_units if u.get("unit_type") == "Worker")
    vis_enemy_mil = sum(int(e.get("count", 0)) for e in vis_enemies if e.get("unit_type") != "Worker")
    vis_enemy_workers = sum(int(e.get("count", 0)) for e in vis_enemies if e.get("unit_type") == "Worker")
    enemy_tc = next((b for b in vis_enemy_buildings if b.get("building_type") == "TownCenter"), None)

    has_under_attack_ev = any(ev.get("event_type") == "UNDER_ATTACK" for ev in recent_events[-5:])
    has_enemy_destroyed_ev = any(ev.get("event_type") == "ENEMY_ARMY_DESTROYED" for ev in recent_events[-5:])

    # Use Unity-computed phase if present and non-empty, otherwise derive identically
    incoming_sem = snap.get("semantic_state") or {}
    if incoming_sem.get("phase"):
        phase = str(incoming_sem["phase"])
    else:
        if vis_enemy_mil > 0 and (has_under_attack_ev or vis_enemy_mil >= my_military):
            phase = "UNDER_ATTACK"
        elif vis_enemy_mil == 0 and my_military >= 4 and (has_enemy_destroyed_ev or enemy_tc is not None):
            phase = "ENEMY_ARMY_DESTROYED"
        elif my_military >= vis_enemy_mil + 4 and my_military >= 6:
            phase = "ARMY_ADVANTAGE"
        elif my_workers <= 3 and vis_enemy_mil == 0 and food >= 100:
            phase = "EARLY_ECONOMY"
        elif food >= 250 and gold >= 120 and not has_age2:
            phase = "TECH_UPGRADE_WINDOW"
        else:
            phase = "BALANCED_BUILDUP"

    surplus = "BALANCED"
    if wood >= food + 140 and wood >= gold + 140:
        surplus = "WOOD"
    elif food >= wood + 140 and food >= gold + 140:
        surplus = "FOOD"
    elif gold >= food + 140 and gold >= wood + 140:
        surplus = "GOLD"

    # Hard Legal Action Mask
    legal_trains: List[Dict[str, Any]] = []
    masked_out: List[str] = []

    if pop_room <= 0:
        masked_out.append("ALL TRAIN_UNIT actions masked out: Population is at cap (pop == pop_cap). Build a building for +5 pop cap.")
    else:
        for u_name, meta in UNIT_COSTS.items():
            if meta["requires_age_2"] and not has_age2:
                masked_out.append(f"TRAIN_UNIT:{u_name} masked (requires Age2).")
                continue
            if meta["trained_at"] not in owned_b_types:
                masked_out.append(f"TRAIN_UNIT:{u_name} masked (missing {meta['trained_at']}).")
                continue
            max_w = (wood // meta["wood"]) if meta["wood"] > 0 else 20
            max_f = (food // meta["food"]) if meta["food"] > 0 else 20
            max_g = (gold // meta["gold"]) if meta["gold"] > 0 else 20
            max_cnt = min(20, pop_room, max_w, max_f, max_g)
            if max_cnt >= 1:
                legal_trains.append({"unit_type": u_name, "max_affordable_count": int(max_cnt), "trained_at": meta["trained_at"]})
            else:
                masked_out.append(f"TRAIN_UNIT:{u_name} masked (insufficient resources).")

    legal_builds: List[str] = []
    for b_name, meta in BUILDING_COSTS.items():
        if meta["requires_age_2"] and not has_age2:
            masked_out.append(f"BUILD:{b_name} masked (requires Age2).")
            continue
        if wood >= meta["wood"] and food >= meta["food"] and gold >= meta["gold"]:
            legal_builds.append(b_name)
        else:
            masked_out.append(f"BUILD:{b_name} masked (insufficient resources).")

    legal_techs: List[str] = []
    for t_name, meta in TECH_COSTS.items():
        if t_name in unlocked:
            masked_out.append(f"RESEARCH:{t_name} masked (already unlocked).")
            continue
        if meta["requires_age_2"] and not has_age2:
            masked_out.append(f"RESEARCH:{t_name} masked (requires Age2).")
            continue
        if meta["required_building"] not in owned_b_types:
            masked_out.append(f"RESEARCH:{t_name} masked (missing {meta['required_building']}).")
            continue
        if wood >= meta["wood"] and food >= meta["food"] and gold >= meta["gold"]:
            legal_techs.append(t_name)
        else:
            masked_out.append(f"RESEARCH:{t_name} masked (insufficient resources).")

    legal_army_orders = ["MOVE_GROUP", "ALL_OUT_ATTACK"] if my_military > 0 else []
    if my_military == 0:
        masked_out.append("MOVE_GROUP and ALL_OUT_ATTACK masked (0 military units alive).")

    # Soft Phase Mask (Strategic appropriateness)
    soft_mask_guidance = "All legal actions allowed."
    discouraged_action_types: List[str] = []
    if phase == "ENEMY_ARMY_DESTROYED" and my_military >= 4:
        discouraged_action_types.append("TRAIN_UNIT")
        soft_mask_guidance = (
            "PHASE=ENEMY_ARMY_DESTROYED: Visible enemy military force was wiped out and army ratio is strongly favorable. "
            "Do NOT waste time training redundant defensive units; press the advantage immediately with ALL_OUT_ATTACK to destroy the enemy TownCenter!"
        )
    elif pop_room <= 0:
        discouraged_action_types.append("TRAIN_UNIT")
        soft_mask_guidance = "POPULATION AT CAP: Must construct a building (Barracks/ArcheryRange/Stable) to add +5 population cap before training units."
    elif phase == "UNDER_ATTACK":
        soft_mask_guidance = "PHASE=UNDER_ATTACK: Prioritize counter-unit production from legal_unit_trains and MOVE_GROUP to defend threatened zone."

    return {
        "session_id": session_id,
        "semantic_state": {
            "phase": phase,
            "my_military_count": my_military,
            "my_worker_count": my_workers,
            "visible_enemy_military_count": vis_enemy_mil,
            "visible_enemy_workers": vis_enemy_workers,
            "army_ratio": f"{my_military}:{vis_enemy_mil}",
            "resource_surplus": surplus,
            "population_at_cap": pop_room <= 0,
            "enemy_town_center_visible": enemy_tc is not None,
            "enemy_town_center_hp_ratio": round(enemy_tc["hp"] / max(1, enemy_tc["max_hp"]), 2) if enemy_tc else None
        },
        "legal_unit_trains": legal_trains,
        "legal_buildings": legal_builds,
        "legal_technologies": legal_techs,
        "legal_army_orders": legal_army_orders,
        "masked_out_reasons": masked_out,
        "discouraged_action_types": discouraged_action_types,
        "strategic_directive": soft_mask_guidance
    }


# Singleton instance used by Gateway & Stdio JSON-RPC handler
MCP_SERVER = RtsMcpServer()


def handle_jsonrpc_message(msg: Dict[str, Any], default_session: str = "player_1") -> Optional[Dict[str, Any]]:
    """Standard MCP JSON-RPC 2.0 protocol handler for stdio / inspector compatibility."""
    method = msg.get("method", "")
    req_id = msg.get("id")
    params = msg.get("params") or {}

    if method == "initialize":
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "result": {
                "protocolVersion": "2024-11-05",
                "capabilities": {"tools": {"listChanged": False}},
                "serverInfo": {"name": "cse377-rts-mcp-server", "version": "1.0.0"}
            }
        }
    if method == "notifications/initialized":
        return None
    if method == "tools/list":
        mcp_tools = []
        for t in MCP_SERVER.list_tools():
            fn = t["function"]
            mcp_tools.append({
                "name": fn["name"],
                "description": fn["description"],
                "inputSchema": fn["parameters"]
            })
        return {"jsonrpc": "2.0", "id": req_id, "result": {"tools": mcp_tools}}
    if method == "tools/call":
        t_name = params.get("name", "")
        t_args = params.get("arguments") or {}
        session_id = params.get("_session_id", default_session)
        call_res = MCP_SERVER.call_tool(session_id=session_id, tool_name=t_name, arguments=t_args)
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "result": {
                "content": [{"type": "text", "text": json.dumps(call_res["data"], indent=2)}],
                "isError": call_res["status"] != "ok"
            }
        }
    if req_id is not None:
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "error": {"code": -32601, "message": f"Method not found: {method}"}
        }
    return None


if __name__ == "__main__":
    # When invoked with --stdio, runs as a standard MCP stdio server
    if "--stdio" in sys.argv:
        for line in sys.stdin:
            line = line.strip()
            if not line:
                continue
            try:
                req = json.loads(line)
                resp = handle_jsonrpc_message(req)
                if resp is not None:
                    sys.stdout.write(json.dumps(resp) + "\n")
                    sys.stdout.flush()
            except Exception as err:
                sys.stderr.write(f"[MCP Stdio Error] {err}\n")
    else:
        print("CSE-377 RTS MCP Server ready. Registered tools:")
        for tool_def in MCP_SERVER.list_tools():
            print(f" - {tool_def['function']['name']}: {tool_def['function']['description']}")
