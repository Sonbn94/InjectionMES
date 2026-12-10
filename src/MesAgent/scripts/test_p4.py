# -*- coding: utf-8 -*-
"""Kiểm thử P4 (không cần DB): allowlist chat, khóa ALARM ổn định, trần nạp sẵn, không lặp giờ bàn giao."""
from __future__ import annotations

import logging
import sys
import tempfile
from datetime import datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

import init_memory
from agent.memory_io import PRELOAD_MAX_MEMORY_BYTES, MemoryStore
from agent.runner import read_preload
from agent.tools import CHAT_TOOL_SPECS, LIVE_SQL_QUERIES, ChatToolExecutor
from agent.watcher import AgentWatcher


class _Db:
    def __init__(self, alarms=None):
        self.read_calls = []
        self.events = []
        self.alarms = alarms or []

    def read_query(self, name, params=None):
        self.read_calls.append(name)
        if name == "critical_alarms":
            return self.alarms
        return []

    def enqueue_event(self, **kw):
        self.events.append(kw)
        return len(self.events)


class _ListHandler(logging.Handler):
    def __init__(self):
        super().__init__()
        self.records = []

    def emit(self, record):
        self.records.append(record)


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    ok = total = 0

    def check(name, cond):
        nonlocal ok, total
        total += 1
        ok += 1 if cond else 0
        print(("[OK] " if cond else "[LỖI] ") + name)

    log = logging.getLogger("p4")

    # (a) chat allowlist
    db = _Db()
    exe = ChatToolExecutor(db=db, mem=None, log=log)  # type: ignore[arg-type]
    res = exe.execute("sql_read_query", {"query_name": "self_audit_alerts"})
    check("chat từ chối truy vấn ngoài allowlist", "error" in res)
    check("chat không gọi DB khi bị từ chối", db.read_calls == [])
    check("actions_log ghi ok False", exe.actions_log and exe.actions_log[-1]["ok"] is False)
    q = LIVE_SQL_QUERIES[0]
    res = exe.execute("sql_read_query", {"query_name": q})
    check("chat chấp nhận truy vấn trong allowlist", "error" not in res and db.read_calls == [q])
    spec = [t for t in CHAT_TOOL_SPECS if t["name"] == "sql_read_query"][0]
    enum = spec["input_schema"]["properties"]["query_name"]["enum"] if "input_schema" in spec else spec["parameters"]["properties"]["query_name"]["enum"]
    check("schema chat có enum = LIVE_SQL_QUERIES", list(enum) == list(LIVE_SQL_QUERIES))

    # (b) khóa ALARM ổn định
    w_log = logging.getLogger("p4w")
    now = datetime(2026, 12, 10, 10, 40)
    db2 = _Db()
    wt = AgentWatcher(db2, {"worker": {}}, w_log)  # type: ignore[arg-type]
    for first, last in (("2026-12-10 01:00:00", "2026-12-10 10:30:00"), ("2026-12-10 03:00:00", "2026-12-10 10:35:00")):
        db2.alarms = [{"MachineCode": "A-18", "AlarmCategory": "BATTERY_LOW", "OccurrenceCount": 3,
                       "ActiveCount": 1, "FirstAt": first, "LastAt": last, "AlarmMessage": "x"}]
        wt._scan_critical_alarms(now)
    keys = {e["dedup_key"] for e in db2.events}
    check("2 lần quét cùng khóa ALARM:A-18:BATTERY_LOW", keys == {"ALARM:A-18:BATTERY_LOW"} and len(db2.events) == 2)
    check("dedup_window_min = 720", all(e["dedup_window_min"] == 720 for e in db2.events))
    db3 = _Db(db2.alarms)
    AgentWatcher(db3, {"worker": {"alert_alarm_dedup_min": 10}}, w_log)._scan_critical_alarms(now)  # type: ignore[arg-type]
    check("dedup_min ép tối thiểu 60", db3.events and db3.events[0]["dedup_window_min"] == 60)

    # (c) tầng nạp sẵn
    with tempfile.TemporaryDirectory() as td:
        mem = MemoryStore(Path(td) / "memory")
        mem.root.mkdir(parents=True)
        (mem.root / "MEMORY.md").write_text("a" * (20 * 1024), encoding="utf-8")
        h = _ListHandler()
        lg = logging.getLogger("p4r")
        lg.addHandler(h)
        lg.setLevel(logging.WARNING)
        txt = read_preload(mem, "MEMORY.md", PRELOAD_MAX_MEMORY_BYTES, lg)
        check("MEMORY 20KB -> chuỗi nạp <= 15KB + dòng báo cắt", len(txt.encode("utf-8")) <= PRELOAD_MAX_MEMORY_BYTES + 200 and txt.count("a") == PRELOAD_MAX_MEMORY_BYTES)
        check("có log warning khi vượt trần", any("vượt trần" in r.getMessage() for r in h.records))
        h.records.clear()
        (mem.root / "MEMORY.md").write_text("b" * 1000, encoding="utf-8")
        read_preload(mem, "MEMORY.md", PRELOAD_MAX_MEMORY_BYTES, lg)
        check("không warning khi dưới trần", not h.records)

    # (d) giờ bàn giao
    src = (ROOT / "init_memory.py").read_text(encoding="utf-8")
    check("init_memory không còn giờ bàn giao cứng cũ", ("07:" + "45") not in src and ("19:" + "45") not in src)
    check("tiêu đề shift handover", init_memory.SHIFT_HANDOVER_MD.startswith("# Chỉ thị Xuất Biên Bản Bàn Giao Ca\n"))

    print(f"\nKẾT QUẢ: {ok}/{total}")
    return 0 if ok == total else 1


if __name__ == "__main__":
    sys.exit(main())
