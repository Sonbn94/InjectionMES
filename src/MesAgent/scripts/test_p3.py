# -*- coding: utf-8 -*-
"""Kiểm thử P3 (không cần DB): dọn dữ liệu cũ + ALERT_DISMISSED 0-token."""
from __future__ import annotations

import json
import logging
import sys
import tempfile
from datetime import datetime, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from agent.memory_io import MemoryStore
from agent.runner import LiveAgentRunner
from dreaming_job import prune_old_files


class _NoLlm:
    def __getattr__(self, name):
        raise AssertionError(f"Không được gọi LLM ({name})")


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    log = logging.getLogger("t")
    ok = 0
    total = 0

    def check(name: str, cond: bool) -> None:
        nonlocal ok, total
        total += 1
        ok += 1 if cond else 0
        print(("[OK] " if cond else "[LỖI] ") + name)

    with tempfile.TemporaryDirectory() as td:
        base = Path(td)
        mem = MemoryStore(base / "memory")
        logs = base / "logs"
        logs.mkdir()
        old = (datetime.now() - timedelta(days=100))
        new = (datetime.now() - timedelta(days=10))
        files = {}
        for rel, tmpl in (("transcripts", "{d}.jsonl"), ("notes/daily", "{d}.md"), ("outbox_log", "{d}.jsonl")):
            (mem.root / rel).mkdir(parents=True, exist_ok=True)
            for tag, dt in (("old", old), ("new", new)):
                p = mem.root / rel / tmpl.format(d=dt.strftime("%Y-%m-%d"))
                p.write_text("x", encoding="utf-8")
                files[(rel, tag)] = p
        keep = mem.root / "notes/daily/README.md"
        keep.write_text("x", encoding="utf-8")
        lo = logs / f"worker_{old.strftime('%Y%m%d')}.log"
        ln = logs / f"worker_{new.strftime('%Y%m%d')}.log"
        uo = logs / f"chatusage_{old.strftime('%Y%m%d')}.json"
        for p in (lo, ln, uo):
            p.write_text("x", encoding="utf-8")
        n = prune_old_files(mem, logs, 90, log)
        check("xóa 5 tệp cũ (3 memory + log + usage)", n == 5)
        check("tệp 100 ngày bị xóa", not any(files[(r, "old")].exists() for r in ("transcripts", "notes/daily", "outbox_log")) and not lo.exists() and not uo.exists())
        check("tệp 10 ngày được giữ", all(files[(r, "new")].exists() for r in ("transcripts", "notes/daily", "outbox_log")) and ln.exists())
        check("tệp tên không ngày được giữ", keep.exists())

        mem2 = MemoryStore(base / "memory2")
        runner = LiveAgentRunner(None, mem2, _NoLlm(), {"worker": {}}, log)
        ev = {
            "EventId": 7,
            "EventType": "ALERT_DISMISSED",
            "MachineCode": "A-01",
            "PayloadJson": json.dumps({"outboxId": 55, "machineCode": "A-01", "title": "Máy dừng lâu", "dedupKey": "DOWNTIME|A-01", "by": "Son"}, ensure_ascii=False),
        }
        res = runner.handle_batch([ev])
        daily = (mem2.root / "notes/daily" / f"{datetime.now().strftime('%Y-%m-%d')}.md").read_text(encoding="utf-8")
        check("handle_batch trả SKIPPED, không gọi LLM", res == "SKIPPED")
        check("daily note có [Phản hồi] Bỏ qua cảnh báo #55 DOWNTIME máy A-01", "[Phản hồi] Bỏ qua cảnh báo #55 DOWNTIME máy A-01: Máy dừng lâu" in daily)
        tr = (mem2.root / "transcripts" / f"{datetime.now().strftime('%Y-%m-%d')}.jsonl").read_text(encoding="utf-8")
        check("transcript ALERT_DISMISSED_NO_LLM", "ALERT_DISMISSED_NO_LLM" in tr)

    print(f"KẾT QUẢ: {'ĐẠT' if ok == total else 'LỖI'} {ok}/{total}")
    return 0 if ok == total else 1


if __name__ == "__main__":
    sys.exit(main())
