# -*- coding: utf-8 -*-
"""Kiểm thử ghép bộ nhớ Dreaming không ghi đè dữ liệu worker (không cần DB thật)."""
from __future__ import annotations

import logging
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from agent.memory_io import MemoryStore
from dreaming_job import atomic_swap_and_commit, snapshot_to_staging
from init_memory import rebuild_index


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")

    checks: list[tuple[str, bool]] = []

    def check(name: str, cond: bool) -> None:
        checks.append((name, bool(cond)))
        if not cond:
            print(f"  [FAIL] {name}")
        else:
            print(f"  [PASS] {name}")

    with tempfile.TemporaryDirectory() as tmp:
        mem_dir = Path(tmp) / "memory"
        staging = mem_dir / "_staging"
        for sub in (
            "instructions",
            "tasks/archive",
            "wiki/machines",
            "wiki/profiles",
            "wiki/infrastructure",
            "wiki/molds",
            "transcripts",
            "notes/daily",
            "notes/users",
            "outbox_log",
        ):
            (mem_dir / sub).mkdir(parents=True, exist_ok=True)

        (mem_dir / "MEMORY.md").write_text("# MEMORY OLD\n", encoding="utf-8", newline="\n")
        (mem_dir / "INDEX.md").write_text("# INDEX OLD\n", encoding="utf-8", newline="\n")
        (mem_dir / "instructions" / "live_policy.md").write_text("# Policy\n", encoding="utf-8", newline="\n")
        (mem_dir / "wiki" / "machines" / "A.md").write_text("# A OLD\n", encoding="utf-8", newline="\n")
        (mem_dir / "wiki" / "profiles" / "p.md").write_text("# PROFILE LIVE\n", encoding="utf-8", newline="\n")
        (mem_dir / "tasks" / "t1.md").write_text("# T1 monitoring\n", encoding="utf-8", newline="\n")
        (mem_dir / "tasks" / "t2.md").write_text("# T2 initial\n", encoding="utf-8", newline="\n")
        (mem_dir / "tasks" / "t3.md").write_text("# T3 initial\n", encoding="utf-8", newline="\n")
        (mem_dir / "transcripts" / "x.jsonl").write_text('{"seq":1}\n', encoding="utf-8", newline="\n")
        (mem_dir / "notes" / "daily" / "d.md").write_text("- old note\n", encoding="utf-8", newline="\n")
        (mem_dir / "outbox_log" / "o.jsonl").write_text('{"outbox_id":1}\n', encoding="utf-8", newline="\n")

        mem = MemoryStore(mem_dir)
        snapshot_ts = snapshot_to_staging(mem, staging)

        # Sửa trong staging: MEMORY.md, wiki/machines/A.md, archive t1 & t3, sửa t2, xóa nhầm profile trên staging
        (staging / "MEMORY.md").write_text("# MEMORY STAGING\n", encoding="utf-8", newline="\n")
        (staging / "wiki" / "machines" / "A.md").write_text("# A STAGING [Verified]\n", encoding="utf-8", newline="\n")
        (staging / "tasks" / "t2.md").write_text("# T2 STAGING\n", encoding="utf-8", newline="\n")
        (staging / "tasks" / "t1.md").replace(staging / "tasks" / "archive" / "t1.md")
        (staging / "tasks" / "t3.md").replace(staging / "tasks" / "archive" / "t3.md")
        (staging / "wiki" / "profiles" / "p.md").write_text("# PROFILE STAGING OVERWRITE\n", encoding="utf-8", newline="\n")
        rebuild_index(staging)

        # Sau snapshot: giả lập worker ghi thêm dữ liệu trong lúc Dreaming chạy
        time.sleep(0.05)
        with (mem_dir / "transcripts" / "x.jsonl").open("a", encoding="utf-8", newline="\n") as f:
            f.write('{"seq":2,"worker":"new"}\n')
        (mem_dir / "notes" / "daily" / "new.md").write_text("- worker note new\n", encoding="utf-8", newline="\n")
        (mem_dir / "tasks" / "t2.md").write_text("# T2 WORKER NEWER\n", encoding="utf-8", newline="\n")
        (mem_dir / "tasks" / "t3.md").write_text("# T3 WORKER UPDATED\n", encoding="utf-8", newline="\n")
        (mem_dir / "tasks" / "t_worker.md").write_text("# Task Worker Mới\n", encoding="utf-8", newline="\n")
        (mem_dir / "outbox_log" / "new.jsonl").write_text('{"outbox_id":2}\n', encoding="utf-8", newline="\n")

        fake_log = logging.getLogger("test_dreaming_merge")
        committed, archived_done = atomic_swap_and_commit(
            mem, staging, "2026-12-10", fake_log, snapshot_ts=snapshot_ts, do_git=False
        )

        check("do_git=False trả committed=False", committed is False)
        check("transcripts/x.jsonl giữ đủ 2 dòng worker", '{"seq":2,"worker":"new"}' in (mem_dir / "transcripts" / "x.jsonl").read_text(encoding="utf-8"))
        check("notes/daily/d.md giữ nguyên", (mem_dir / "notes" / "daily" / "d.md").is_file())
        check("notes/daily/new.md mới còn nguyên", (mem_dir / "notes" / "daily" / "new.md").is_file())
        check("outbox_log/new.jsonl mới còn nguyên", (mem_dir / "outbox_log" / "new.jsonl").is_file())
        check("MEMORY.md là bản staging", (mem_dir / "MEMORY.md").read_text(encoding="utf-8") == "# MEMORY STAGING\n")
        check("wiki/machines/A.md là bản staging", "[Verified]" in (mem_dir / "wiki" / "machines" / "A.md").read_text(encoding="utf-8"))
        check("t1 đã sang tasks/archive/t1.md", (mem_dir / "tasks" / "archive" / "t1.md").is_file() and not (mem_dir / "tasks" / "t1.md").exists())
        check("t2 giữ bản worker mới hơn", (mem_dir / "tasks" / "t2.md").read_text(encoding="utf-8") == "# T2 WORKER NEWER\n")
        check("t3 sửa sau snapshot được giữ live và không archive", (mem_dir / "tasks" / "t3.md").is_file() and not (mem_dir / "tasks" / "archive" / "t3.md").exists())
        check("archived_done chỉ chứa ['t1']", archived_done == ["t1"])
        check("wiki/profiles/p.md không bị đè bởi staging", (mem_dir / "wiki" / "profiles" / "p.md").read_text(encoding="utf-8") == "# PROFILE LIVE\n")
        idx_txt = (mem_dir / "INDEX.md").read_text(encoding="utf-8")
        check("INDEX.md phản ánh file task worker mới tạo (tasks/t_worker.md)", "tasks/t_worker.md" in idx_txt and "tasks/t1.md" not in idx_txt)
        check("Đã dọn _staging", not staging.exists())

    passed = sum(1 for _, ok in checks if ok)
    total = len(checks)
    if passed == total:
        print(f"KẾT QUẢ: ĐẠT {passed}/{total}")
        return 0
    failed = [n for n, ok in checks if not ok]
    print(f"KẾT QUẢ: LỖI {passed}/{total} ({', '.join(failed)})")
    return 1


if __name__ == "__main__":
    sys.exit(main())
