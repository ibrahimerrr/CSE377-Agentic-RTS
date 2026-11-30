import json
import sys
from pathlib import Path

TESTS_DIR = Path(__file__).resolve().parent
MCP_DIR = TESTS_DIR.parent
if str(MCP_DIR) not in sys.path:
    sys.path.insert(0, str(MCP_DIR))

from server import MCP_SERVER, handle_jsonrpc_message  # noqa: E402


def run_mcp_test_suite() -> None:
    report = {"protocol_checks": [], "valid_calls": [], "invalid_calls": [], "isolation_checks": []}

    # 1. JSON-RPC 2.0 initialize & tools/list check
    init_resp = handle_jsonrpc_message({"jsonrpc": "2.0", "id": 1, "method": "initialize"})
    list_resp = handle_jsonrpc_message({"jsonrpc": "2.0", "id": 2, "method": "tools/list"})
    tools = list_resp["result"]["tools"]
    tool_names = [t["name"] for t in tools]
    assert len(tools) >= 8, f"Expected >= 8 MCP tools, got {len(tools)}"
    report["protocol_checks"].append({
        "server_name": init_resp["result"]["serverInfo"]["name"],
        "tool_count": len(tools),
        "tools": tool_names,
        "passed": True
    })

    # 2. Session Isolation & Fog-of-War Stripping Check
    injected_snap = {
        "player_id": 0,
        "player_name": "Player 1 (Blue)",
        "current_age": 1,
        "resources": {"wood": 420, "food": 300, "gold": 250, "population": 10, "population_cap": 25},
        "own_units": [{"unit_type": "Worker", "count": 3, "zone": "SouthBase"}, {"unit_type": "Spearman", "count": 3, "zone": "SouthBase"}],
        "own_buildings": [{"building_type": "TownCenter", "hp": 800, "max_hp": 800, "zone": "SouthBase"}, {"building_type": "Barracks", "hp": 450, "max_hp": 450, "zone": "SouthBase"}],
        "visible_enemies": [{"unit_type": "Cavalry", "count": 4, "zone": "NorthGate", "approx_hp_ratio": 1.0}],
        "opponent_resources": {"wood": 9999, "gold": 9999},  # Must be stripped!
        "hidden_enemies": [{"unit_type": "HeavyKnight", "count": 10, "zone": "NorthBase"}]  # Must be stripped!
    }
    stored_p1 = MCP_SERVER.update_snapshot("player_1", injected_snap)
    assert "opponent_resources" not in stored_p1 and "hidden_enemies" not in stored_p1
    p2_res = MCP_SERVER.call_tool("player_2", "get_visible_enemies", {})
    assert len(p2_res["data"]["visible_enemy_units"]) == 0, "Player 2 session must remain isolated from Player 1 visible enemies!"
    report["isolation_checks"].append({
        "check": "player_1 vs player_2 session isolation & forbidden key stripping",
        "forbidden_keys_stripped": True,
        "session_isolated": True,
        "passed": True
    })

    # 3. Valid Calls Across All 8 Registered MCP Tools
    valid_cases = [
        ("get_player_resources", {}),
        ("get_army_status", {}),
        ("get_visible_enemies", {}),
        ("get_technology_status", {}),
        ("get_recent_events", {}),
        ("estimate_plan_cost", {"items": [{"name": "Spearman", "count": 4}]}),
        ("search_game_knowledge", {"query": "Which unit counters Cavalry and why?", "top_k": 3}),
        ("get_tactical_and_legal_actions", {}),
    ]

    for t_name, t_args in valid_cases:
        res = MCP_SERVER.call_tool("player_1", t_name, t_args)
        assert res["status"] == "ok", f"Expected status='ok' for {t_name}, got {res}"
        report["valid_calls"].append({
            "tool": t_name,
            "arguments": t_args,
            "status": res["status"],
            "duration_ms": res["duration_ms"],
            "summary": MCP_SERVER._summarize_result(t_name, res["data"])
        })

    # 4. Invalid / Adversarial Tool Inputs (Must return status == 'error')
    invalid_cases = [
        ("get_everything_in_the_game", {}, "Unknown broad tool name must be rejected"),
        ("estimate_plan_cost", {"items": []}, "Empty items array must be rejected"),
        ("estimate_plan_cost", {"items": [{"name": "Spearman", "count": -5}]}, "Negative unit count (-5) must be rejected"),
        ("estimate_plan_cost", {"items": [{"name": "Spearman", "count": 999}]}, "Count > 20 must be rejected"),
        ("search_game_knowledge", {"query": ""}, "Empty RAG query must be rejected"),
        ("search_game_knowledge", {"query": "cavalry", "top_k": 99}, "Out-of-bounds top_k=99 must be rejected"),
    ]

    for t_name, t_args, reason in invalid_cases:
        res = MCP_SERVER.call_tool("player_1", t_name, t_args)
        assert res["status"] == "error", f"Expected status='error' for invalid case {t_name} ({reason}), got {res}"
        report["invalid_calls"].append({
            "tool": t_name,
            "arguments": t_args,
            "reason": reason,
            "status": res["status"],
            "error_returned": res["data"].get("error", "")
        })

    out_path = TESTS_DIR / "mcp_test_report.json"
    out_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"[MCP-TESTS] ALL {len(valid_cases)} VALID + {len(invalid_cases)} INVALID + ISOLATION CHECKS PASSED!")
    print(f"[MCP-TESTS] Saved report to {out_path}")


if __name__ == "__main__":
    run_mcp_test_suite()
