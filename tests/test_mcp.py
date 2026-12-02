"""Black-box stdio MCP integration tests. Uses only Python's standard library.

All generated data is isolated under this repository's .build/test-output directory.
Run after scripts/build.ps1: python tests/test_mcp.py [path/to/Qing.Mcp.exe]
"""
import concurrent.futures
import json
import pathlib
import queue
import subprocess
import sys
import threading
import time
import uuid

ROOT = pathlib.Path(__file__).resolve().parents[1]
EXE = pathlib.Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / ".build/app/Qing.Mcp.exe"
DATA = ROOT / ".build" / "test-output" / ("mcp-" + uuid.uuid4().hex)
DATA.mkdir(parents=True)
checks = 0


def check(condition, description):
    global checks
    assert condition, description
    checks += 1
    print("PASS", description)


class Client:
    def __init__(self, data=DATA, initialize=True, protocol="2025-11-25"):
        self.proc = subprocess.Popen(
            [str(EXE), "--data-dir", str(data)], stdin=subprocess.PIPE,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, encoding="utf-8",
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
        self.messages = queue.Queue()
        self.reader = threading.Thread(target=self._read, daemon=True)
        self.reader.start()
        self.counter = 0
        if initialize:
            response = self.request("initialize", {"protocolVersion": protocol, "capabilities": {}, "clientInfo": {"name": "qing-tests", "version": "1"}})
            assert response["result"]["protocolVersion"] == protocol
            self.notify("notifications/initialized")

    def _read(self):
        for line in self.proc.stdout:
            try:
                self.messages.put(json.loads(line))
            except Exception as exc:
                self.messages.put(exc)

    def raw(self, line):
        self.proc.stdin.write(line + "\n")
        self.proc.stdin.flush()
        response = self.messages.get(timeout=20)
        if isinstance(response, Exception):
            raise response
        return response

    def request(self, method, params=None):
        self.counter += 1
        payload = {"jsonrpc": "2.0", "id": self.counter, "method": method}
        if params is not None:
            payload["params"] = params
        response = self.raw(json.dumps(payload, ensure_ascii=False))
        assert response["id"] == self.counter, response
        return response

    def notify(self, method):
        self.proc.stdin.write(json.dumps({"jsonrpc": "2.0", "method": method}) + "\n")
        self.proc.stdin.flush()

    def call(self, name, args=None, error=False):
        response = self.request("tools/call", {"name": name, "arguments": args or {}})
        if error:
            assert "error" in response or response["result"].get("isError"), response
            return response
        assert "error" not in response, response
        result = response["result"]
        assert not result.get("isError"), result
        decoded = json.loads(result["content"][0]["text"])
        assert decoded == result["structuredContent"]
        return decoded

    def close(self):
        self.proc.stdin.close()
        self.proc.wait(timeout=15)
        errors = self.proc.stderr.read()
        assert self.proc.returncode == 0 and not errors, errors
        self.proc.stdout.close()
        self.proc.stderr.close()


def main():
    client = Client(initialize=False)
    check(client.request("tools/list")["error"]["code"] == -32002, "tool requests require initialization")
    check(client.raw("{broken")["error"]["code"] == -32700, "malformed JSON reports parse error")
    check(client.raw("[]")["error"]["code"] == -32600, "batch request rejected clearly")
    check(client.raw('{"jsonrpc":"2.0","id":{},"method":"ping"}')["error"]["code"] == -32600, "invalid request ID rejected")
    check(client.raw("x" * 131100)["error"]["code"] == -32700, "oversized input bounded and drained")
    check("result" in client.request("ping"), "server recovers after malformed and oversized requests")
    init = client.request("initialize", {"protocolVersion": "2025-11-25", "capabilities": {}, "clientInfo": {"name": "test", "version": "1"}})
    check(init["result"]["protocolVersion"] == "2025-11-25", "protocol revision negotiated")
    client.notify("notifications/initialized")
    client.notify("notifications/cancelled")
    tools = client.request("tools/list")["result"]["tools"]
    check(len(tools) == 8 and all(t["inputSchema"]["additionalProperties"] is False for t in tools), "eight tools expose strict input schemas")
    check(client.request("unknown")["error"]["code"] == -32601, "unknown method rejected")
    check(client.request("tools/call", {"name": "missing"})["error"]["code"] == -32602, "unknown tool rejected")
    check(client.request("initialize", {"protocolVersion": "2025-11-25"})["error"]["code"] == -32600, "duplicate initialization rejected")
    check(client.call("list_tasks")["total"] == 0, "empty store starts with no sample tasks")
    goal = client.call("add_goal", {"title": "长期计划", "kind": "long", "due_date": "2027-03-01"})["goal"]
    task = client.call("add_task", {"title": "写一页书 🌱", "notes": "第一行\nsecond line", "date": "2024-02-29", "priority": 1, "goal_id": goal["id"]})["task"]
    check(task["title"] == "写一页书 🌱" and task["date"] == "2024-02-29", "Chinese, emoji, historical date round-trip")
    updated = client.call("update_task", {"id": task["id"], "completed": True})["task"]
    check(updated["completed"] and updated["created_at"] == task["created_at"] and updated["notes"] == task["notes"], "partial update preserves task metadata")
    check(client.call("list_tasks", {"date": "2024-02-29", "query": "SECOND", "completed": True})["total"] == 1, "combined date, text and status filters")
    check(client.call("list_goals", {"kind": "long"})["goals"][0]["completed_tasks"] == 1, "goal progress follows linked task")
    updated_goal = client.call("update_goal", {"id": goal["id"], "title": "新标题", "completed": True})["goal"]
    check(updated_goal["kind"] == "long" and updated_goal["completed"], "goal update preserves unspecified fields")
    before = (DATA / "qing.json").read_bytes()
    invalid_cases = [
        ("add_task", {}), ("add_task", {"title": " "}),
        ("add_task", {"title": "x", "date": "2025-02-29"}),
        ("add_task", {"title": "x", "priority": "1"}),
        ("add_task", {"title": "x", "priority": 1.5}),
        ("add_task", {"title": "x", "priority": 9}),
        ("add_task", {"title": "x", "completed": 1}),
        ("add_task", {"title": "x", "goal_id": "missing"}),
        ("add_task", {"title": "x", "surprise": True}),
        ("add_task", {"title": "x" * 201}),
        ("add_task", {"title": "x", "notes": "x" * 4001}),
        ("add_task", {"title": None}),
        ("update_task", {"id": task["id"]}),
        ("update_task", {"id": "missing", "title": "x"}),
        ("add_goal", {"title": "x", "kind": "medium"}),
        ("update_goal", {"id": goal["id"]}),
        ("list_tasks", {"limit": 0}), ("list_tasks", {"offset": -1}),
        ("list_goals", {"kind": "medium"}),
    ]
    for name, arguments in invalid_cases:
        client.call(name, arguments, error=True)
    check((DATA / "qing.json").read_bytes() == before, "19 invalid operations rejected without altering stored data")
    client.call("delete_goal", {"id": goal["id"]})
    check(client.call("list_tasks")["tasks"][0]["goal_id"] == "" and client.call("list_goals")["goals"] == [], "deleting goal unlinks and preserves tasks")
    client.call("delete_task", {"id": task["id"]})
    check(client.call("list_tasks")["total"] == 0, "task deletion persisted")
    client.close()
    old = Client(protocol="2025-03-26")
    check("result" in old.request("ping"), "2025-03-26 protocol supported")
    old.close()

    def writer(index):
        worker = Client()
        for i in range(20):
            worker.call("add_task", {"title": "writer-%s-%s" % (index, i), "date": "2026-12-02"})
        worker.close()

    started = time.perf_counter()
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(writer, range(4)))
    elapsed = time.perf_counter() - started
    client = Client()
    all_tasks = client.call("list_tasks", {"limit": 200})
    check(all_tasks["total"] == 80 and len({t["title"] for t in all_tasks["tasks"]}) == 80, "four concurrent writers preserve all 80 distinct tasks")
    page = client.call("list_tasks", {"offset": 75, "limit": 10})
    check(len(page["tasks"]) == 5 and page["total"] == 80, "pagination returns bounded page with total")
    backup = json.loads((DATA / "qing.json.bak").read_text(encoding="utf-8"))
    check(len(backup["Tasks"]) == 79, "backup contains previous committed transaction")
    (DATA / "qing.json").write_text("{corrupt", encoding="utf-8")
    client.call("add_task", {"title": "must not write"}, error=True)
    check((DATA / "qing.json").read_text() == "{corrupt", "corrupt storage cannot be silently overwritten")
    client.close()
    print("METRICS concurrent MCP: 80 writes / 4 processes in %.3fs" % elapsed)
    print("PASS %s MCP integration checks; isolated data: %s" % (checks, DATA))


if __name__ == "__main__":
    main()
