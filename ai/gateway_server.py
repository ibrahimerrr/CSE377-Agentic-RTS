import json
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any, Dict
from urllib.parse import parse_qs, urlparse

AI_ROOT = Path(__file__).resolve().parent
MCP_DIR = AI_ROOT / "mcp-server"
RAG_DIR = AI_ROOT / "rag"
AGENT_DIR = AI_ROOT / "agent"
for p in (str(MCP_DIR), str(RAG_DIR), str(AGENT_DIR)):
    if p not in sys.path:
        sys.path.insert(0, p)

from agent_runner import DEFAULT_MODEL, run_agent_query  # noqa: E402
from server import MCP_SERVER  # noqa: E402
from validator import validate_action_plan_against_snapshot, validate_action_plan_schema  # noqa: E402

HOST = "127.0.0.1"
PORT = 8765


class RtsAiGatewayHandler(BaseHTTPRequestHandler):
    def log_message(self, fmt: str, *args: Any) -> None:
        # Keep console output concise and readable
        sys.stdout.write(f"[AI-Gateway] {self.address_string()} - {fmt % args}\n")
        sys.stdout.flush()

    def _send_json(self, status_code: int, payload: Dict[str, Any]) -> None:
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(status_code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        self.wfile.write(body)

    def _read_json_body(self) -> Dict[str, Any]:
        length = int(self.headers.get("Content-Length", "0"))
        if length <= 0:
            return {}
        raw = self.rfile.read(length).decode("utf-8")
        return json.loads(raw) if raw else {}

    def do_OPTIONS(self) -> None:
        self.send_response(200)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "GET, POST, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "Content-Type")
        self.end_headers()

    def do_GET(self) -> None:
        parsed = urlparse(self.path)
        if parsed.path == "/api/health":
            self._send_json(200, {
                "status": "ok",
                "service": "CSE-377 Agentic RTS AI Gateway + MCP Server",
                "model": DEFAULT_MODEL,
                "mcp_tools": [t["function"]["name"] for t in MCP_SERVER.list_tools()],
                "active_sessions": ["player_1", "player_2"]
            })
            return

        if parsed.path == "/api/logs":
            qs = parse_qs(parsed.query)
            limit = int(qs.get("limit", ["25"])[0])
            self._send_json(200, {
                "status": "ok",
                "logs": MCP_SERVER.get_recent_logs(limit=limit)
            })
            return

        if parsed.path == "/api/snapshot":
            qs = parse_qs(parsed.query)
            session_id = qs.get("session_id", ["player_1"])[0]
            self._send_json(200, {
                "status": "ok",
                "snapshot": MCP_SERVER.get_snapshot(session_id)
            })
            return

        self._send_json(404, {"status": "error", "message": f"Unknown endpoint {parsed.path}"})

    def do_POST(self) -> None:
        parsed = urlparse(self.path)
        try:
            body = self._read_json_body()
        except Exception as exc:
            self._send_json(400, {"status": "error", "message": f"Invalid JSON body: {exc}"})
            return

        if parsed.path == "/api/snapshot":
            session_id = str(body.get("session_id", "player_1"))
            snap = body.get("snapshot", body)
            updated = MCP_SERVER.update_snapshot(session_id=session_id, snapshot=snap)
            self._send_json(200, {"status": "ok", "session_id": updated["session_id"]})
            return

        if parsed.path == "/api/mcp/call":
            session_id = str(body.get("session_id", "player_1"))
            tool_name = str(body.get("tool", ""))
            args = body.get("arguments") or {}
            res = MCP_SERVER.call_tool(session_id=session_id, tool_name=tool_name, arguments=args)
            self._send_json(200, res)
            return

        if parsed.path == "/api/validate":
            session_id = str(body.get("session_id", "player_1"))
            plan = body.get("action_plan")
            snap = body.get("snapshot") or MCP_SERVER.get_snapshot(session_id)
            schema_ok, schema_errs = validate_action_plan_schema(plan)
            state_ok, state_errs = validate_action_plan_against_snapshot(plan, snap) if schema_ok else (False, schema_errs)
            self._send_json(200, {
                "status": "ok",
                "schema_valid": schema_ok,
                "state_valid": state_ok,
                "errors": state_errs
            })
            return

        if parsed.path == "/api/ask":
            prompt = str(body.get("prompt", "")).strip()
            if not prompt:
                self._send_json(400, {"status": "error", "message": "Prompt is required."})
                return

            session_id = str(body.get("session_id", "player_1"))
            snapshot = body.get("snapshot")
            model = str(body.get("model", DEFAULT_MODEL))

            response_payload = run_agent_query(
                prompt=prompt,
                session_id=session_id,
                snapshot=snapshot,
                model=model
            )
            self._send_json(200, response_payload)
            return

        self._send_json(404, {"status": "error", "message": f"Unknown endpoint {parsed.path}"})


def main() -> None:
    server = ThreadingHTTPServer((HOST, PORT), RtsAiGatewayHandler)
    print(f"============================================================")
    print(f" CSE-377 RTS AI Gateway & MCP Server listening on http://{HOST}:{PORT}")
    print(f" Local LLM Model: {DEFAULT_MODEL} (via Ollama)")
    print(f" Registered MCP Tools ({len(MCP_SERVER.list_tools())}):")
    for t in MCP_SERVER.list_tools():
        print(f"   * {t['function']['name']}")
    print(f"============================================================")
    sys.stdout.flush()
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\n[AI-Gateway] Shutting down...")
        server.server_close()


if __name__ == "__main__":
    main()
