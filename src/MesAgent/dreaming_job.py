# -*- coding: utf-8 -*-
r"""
Chu kỳ Dreaming hàng đêm (chạy qua Windows Task Scheduler lúc 02:30 sáng, sau SQL Backup 02:00):
  1. Snapshot toàn bộ memory/ sang _staging/ + xuất daily_metrics.json từ SQL (read-only).
  2. Gọi LLM Dreaming (model mạnh: Sonnet/Pro; hoặc mock tất định khi test) biên tập trên _staging/.
  3. Kiểm tra Guardrails cứng:
     - MEMORY.md <= 150 dòng và <= 15 KB (15.360 bytes).
     - Tổng dung lượng wiki/ không tăng quá 20% (trần mềm +8KB khi wiki mới khởi tạo nhỏ).
     - Không có tệp nào trong wiki/machines/ hay tasks/archive/ bị xóa nhầm.
  4. Hoán đổi nguyên tử (giữ .memory.lock) từ _staging/ -> memory/ + git commit "dreaming: YYYY-MM-DD"
     + gọi dbo.usp_AgentCleanup(90). Nếu vi phạm Guardrails -> hủy _staging/ và ghi cảnh báo Outbox.
"""
from __future__ import annotations

import argparse
import json
import logging
import os
import re
import shutil
import stat
import subprocess
import sys
import time
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

from agent import qc_kakao
from agent.config import load_config, setup_logger
from agent.day_summary import (
    build_day_summary,
    phase2_active,
    pick_summary_day,
    render_summary_md,
    save_day_summary,
)
from agent.db import AgentDb
from agent.llm import LlmClient
from agent.memory_io import (
    PRELOAD_MAX_INDEX_BYTES,
    PRELOAD_MAX_MEMORY_BYTES,
    PRELOAD_MAX_MEMORY_LINES,
    MemoryStore,
)
from agent.profiles import run_profiles
from agent.tools import DREAMING_SQL_QUERIES, dreaming_sql_read
from init_memory import rebuild_index

MAX_MEMORY_LINES = PRELOAD_MAX_MEMORY_LINES
MAX_MEMORY_BYTES = PRELOAD_MAX_MEMORY_BYTES

DREAMING_TOOL_SPECS: list[dict[str, Any]] = [
    {
        "name": "list_staging_files",
        "description": "Liệt kê các tệp hiện có trong thư mục con của _staging/ (vd: tasks, notes/daily, notes/users, wiki/machines, wiki/molds, transcripts).",
        "input_schema": {
            "type": "object",
            "properties": {"subdir": {"type": "string"}},
            "required": ["subdir"],
        },
    },
    {
        "name": "read_staging_file",
        "description": "Đọc nội dung 1 tệp trong _staging/ theo đường dẫn tương đối.",
        "input_schema": {
            "type": "object",
            "properties": {"relative_path": {"type": "string"}},
            "required": ["relative_path"],
        },
    },
    {
        "name": "write_staging_file",
        "description": "Ghi đè nội dung tệp trong _staging/ (CHỈ cho phép: MEMORY.md, wiki/* trừ wiki/profiles/, tasks/*).",
        "input_schema": {
            "type": "object",
            "properties": {
                "relative_path": {"type": "string"},
                "content": {"type": "string"},
            },
            "required": ["relative_path", "content"],
        },
    },
    {
        "name": "edit_staging_file",
        "description": "Sửa 1 đoạn trong tệp _staging/ (cùng rào quyền với write_staging_file): thay old_text bằng new_text. old_text phải xuất hiện ĐÚNG 1 lần, nếu không trả lỗi kèm số lần xuất hiện. Ưu tiên dùng thay cho ghi đè cả tệp.",
        "input_schema": {
            "type": "object",
            "properties": {
                "relative_path": {"type": "string"},
                "old_text": {"type": "string", "description": "Đoạn cần thay (đủ dài để duy nhất trong tệp)"},
                "new_text": {"type": "string"},
            },
            "required": ["relative_path", "old_text", "new_text"],
        },
    },
    {
        "name": "append_staging_file",
        "description": "Thêm text vào cuối tệp _staging/ (tạo tệp nếu chưa có; cùng rào quyền với write_staging_file).",
        "input_schema": {
            "type": "object",
            "properties": {"relative_path": {"type": "string"}, "text": {"type": "string"}},
            "required": ["relative_path", "text"],
        },
    },
    {
        "name": "archive_staging_task",
        "description": "Chuyển 1 tệp task ở trạng thái monitoring đã ổn định >= 24h từ tasks/ sang tasks/archive/.",
        "input_schema": {
            "type": "object",
            "properties": {"task_filename": {"type": "string", "description": "Tên tệp .md trong tasks/"}},
            "required": ["task_filename"],
        },
    },
]

# Chỉ thêm vào danh sách tool khi GĐ2 (phase2_active) — Dreaming tự điều tra bằng truy vấn định sẵn, không SQL tự do.
DREAMING_SQL_TOOL_SPEC: dict[str, Any] = {
    "name": "sql_read_query",
    "description": (
        "Đọc dữ liệu MES chỉ-đọc qua truy vấn định sẵn (tối đa 150 dòng) để kiểm chứng giả thuyết trước khi ghi [Verified]. "
        "Truy vấn nhiều ngày: kpi_machine_day, downtime_machine_day, alarm_machine_day, reject_mold_day, param_change_day, mold_machine_day "
        "(params: days 1-35, machine = mã máy để lọc 1 máy). Ngoài ra có các truy vấn live như oee_daily, mold_history, item_run_history, process_trend."
    ),
    "input_schema": {
        "type": "object",
        "properties": {
            "query_name": {"type": "string", "enum": list(DREAMING_SQL_QUERIES)},
            "params": {"type": "object", "description": "Tham số lọc tùy chọn (days, machine, machine_code, mold_code, ...)"},
        },
        "required": ["query_name"],
    },
}


def _dir_size_bytes(path: Path) -> int:
    if not path.exists():
        return 0
    return sum(p.stat().st_size for p in path.rglob("*") if p.is_file())


def _wiki_size_excluding_profiles(wiki_dir: Path) -> int:
    if not wiki_dir.exists():
        return 0
    profiles_dir = (wiki_dir / "profiles").resolve()
    total = 0
    for p in wiki_dir.rglob("*"):
        if not p.is_file():
            continue
        try:
            p.resolve().relative_to(profiles_dir)
            continue
        except ValueError:
            total += p.stat().st_size
    return total


def _ensure_profiles_in_index(root: Path) -> None:
    idx = root / "INDEX.md"
    sum_prof = root / "wiki" / "profiles" / "_TONG_HOP.md"
    if not idx.exists() or not sum_prof.exists():
        return
    txt = idx.read_text(encoding="utf-8-sig", errors="ignore")
    if "wiki/profiles/_TONG_HOP.md" in txt:
        return
    extra = (
        "\n## Hồ sơ máy & khuôn (tự sinh)\n"
        "- `wiki/profiles/_TONG_HOP.md`: Tổng hợp OEE, dừng máy, alarm, phế phẩm 30 ngày & khuôn sắp PM\n"
    )
    idx.write_text(txt.rstrip() + "\n" + extra, encoding="utf-8", newline="\n")


def _safe_staging_path(staging: Path, rel_path: str) -> Path:
    clean = rel_path.replace("\\", "/").strip().lstrip("/")
    if not clean or ".." in clean.split("/") or clean.startswith(".git"):
        raise ValueError(f"Đường dẫn staging không hợp lệ: {rel_path}")
    full = (staging / clean).resolve()
    full.relative_to(staging.resolve())
    return full


def build_daily_metrics(db: AgentDb, mem_root: Path | None = None, log=None) -> dict[str, Any]:
    machines = db.read_query("machines_now")
    downtime_24h = db.read_query("downtime_24h", {"limit": 100})
    micro_stops = db.read_query("micro_stops_2h")
    io_status = db.read_query("io_status")
    shifts = db.read_query("shift_metrics")

    def _safe_read(qname: str, qparams: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        try:
            return db.read_query(qname, qparams)
        except Exception as exc:
            if log:
                log.warning("build_daily_metrics bỏ qua %s: %s", qname, exc)
            return []

    oee_daily = _safe_read("oee_daily", {"days": 1, "group_by": "machine"})
    reject_summary = _safe_read("reject_summary", {"days": 1})
    mold_due = _safe_read("mold_counters", {"only_due": True})
    if not mold_due:
        all_mc = _safe_read("mold_counters", {"only_due": False})
        mold_due = [
            r for r in all_mc
            if (r.get("MaintPct") is not None and float(r["MaintPct"]) >= 0.90)
            or int(r.get("MaintLevel") or 0) >= 1
        ]
    qc_24h: dict[str, Any] = {}
    if mem_root is not None:
        try:
            qc_24h = qc_kakao.query(mem_root, days=1, limit=20)
        except Exception as exc:
            if log:
                log.warning("build_daily_metrics bỏ qua qc_kakao: %s", exc)
            qc_24h = {}

    cycle_deviations = []
    for m in machines:
        std = m.get("StdCycleSec")
        cur = m.get("LastCycleSec")
        if std and cur and float(std) > 0:
            pct = (float(cur) - float(std)) / float(std) * 100.0
            if abs(pct) > 15.0:
                cycle_deviations.append(
                    {
                        "machine_code": m["Code"],
                        "mold": m.get("MoldCode"),
                        "std_cycle_sec": float(std),
                        "last_cycle_sec": float(cur),
                        "deviation_pct": round(pct, 1),
                    }
                )

    io_issues = [r for r in io_status if int(r.get("LiveStatus") or 0) == 0 or float(r.get("FailPct30m") or 0) >= 20.0]
    return {
        "oee_daily_1d": oee_daily[:45],
        "reject_summary_1d": reject_summary[:30],
        "mold_due_pm": mold_due[:25],
        "qc_24h_summary": qc_24h,
        "generated_at": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "machine_count": len(machines),
        "downtime_24h_count": len(downtime_24h),
        "downtime_24h": downtime_24h[:60],
        "micro_stops_2h": micro_stops,
        "io_issues": io_issues[:40],
        "cycle_deviations_gt_15pct": cycle_deviations,
        "shift_metrics_count": len(shifts),
    }


_DATE_DASH_RE = re.compile(r"^(\d{4})-(\d{2})-(\d{2})(?:[._].*)?$")
_LOG_DATE_RE = re.compile(r"^(?:worker|dreaming|chat\w*|usage|chatusage)_(\d{8})\.(?:log|json)$")


def _name_date(name: str, in_log_dir: bool):
    from datetime import date
    try:
        if in_log_dir:
            m = _LOG_DATE_RE.match(name)
            return datetime.strptime(m.group(1), "%Y%m%d").date() if m else None
        if not name.endswith((".jsonl", ".md")):
            return None
        m = _DATE_DASH_RE.match(name)
        return date(int(m.group(1)), int(m.group(2)), int(m.group(3))) if m else None
    except Exception:
        return None


def prune_old_files(mem: MemoryStore, log_dir: str | Path, days: int, log) -> int:
    """Xóa file có ngày trong tên cũ hơn `days` ngày (transcripts, notes/daily, outbox_log, log, usage). File không rõ ngày -> giữ."""
    if days <= 0:
        return 0
    cutoff = (datetime.now() - timedelta(days=days)).date()
    removed = 0

    def _sweep(folder: Path, in_log_dir: bool) -> int:
        n = 0
        if not folder.is_dir():
            return 0
        for p in folder.iterdir():
            if not p.is_file():
                continue
            d = _name_date(p.name, in_log_dir)
            if d is None or d >= cutoff:
                continue
            try:
                p.unlink()
                n += 1
            except Exception as exc:
                log.warning("Không xóa được %s: %s", p, exc)
        return n

    with mem.lock():
        for rel in ("transcripts", "notes/daily", "outbox_log"):
            removed += _sweep(mem.root / rel, False)
    removed += _sweep(Path(log_dir), True)
    log.info("Dọn dữ liệu cũ > %d ngày: đã xóa %d tệp.", days, removed)
    return removed


def _rmtree_force(path: Path, ignore_errors: bool = False, retries: int = 5) -> None:
    """Xóa thư mục trên Windows kể cả khi có ReadOnly hoặc Defender/Indexer giữ handle tạm."""
    if not path.exists():
        return

    def _on_exc(func, p, exc):
        if isinstance(exc, PermissionError):
            try:
                os.chmod(p, stat.S_IWRITE)
                func(p)
                return
            except Exception:
                if ignore_errors:
                    return
        if not ignore_errors:
            raise exc

    for attempt in range(retries):
        try:
            shutil.rmtree(path, onexc=_on_exc)
            return
        except (PermissionError, OSError):
            if attempt >= retries - 1:
                if ignore_errors:
                    return
                raise
            time.sleep(0.3 * (attempt + 1))


def snapshot_to_staging(mem: MemoryStore, staging: Path) -> float:
    _rmtree_force(staging)
    staging.mkdir(parents=True, exist_ok=True)
    with mem.lock():
        for item in mem.root.iterdir():
            if item.name in (".git", "_staging", ".memory.lock"):
                continue
            dst = staging / item.name
            if item.is_dir():
                shutil.copytree(item, dst)
            else:
                shutil.copy2(item, dst)
        snapshot_ts = time.time()
    return snapshot_ts


def validate_guardrails(mem_root: Path, staging: Path) -> list[str]:
    errors: list[str] = []

    mem_file = staging / "MEMORY.md"
    if not mem_file.exists():
        errors.append("Thiếu tệp MEMORY.md trong _staging/.")
    else:
        raw = mem_file.read_bytes()
        lines = mem_file.read_text(encoding="utf-8", errors="ignore").splitlines()
        if len(lines) > MAX_MEMORY_LINES:
            errors.append(f"MEMORY.md vượt trần dòng: {len(lines)} > {MAX_MEMORY_LINES}.")
        if len(raw) > MAX_MEMORY_BYTES:
            errors.append(f"MEMORY.md vượt trần dung lượng: {len(raw)} bytes > {MAX_MEMORY_BYTES} bytes.")

    idx_file = staging / "INDEX.md"
    if idx_file.exists():
        try:
            idx_size = idx_file.stat().st_size
        except OSError:
            idx_size = 0
        if idx_size > PRELOAD_MAX_INDEX_BYTES:
            logging.getLogger("dreaming").warning(
                "INDEX.md trong staging %d byte vượt trần nạp sẵn %d byte (chỉ cảnh báo)", idx_size, PRELOAD_MAX_INDEX_BYTES
            )

    old_wiki = _wiki_size_excluding_profiles(mem_root / "wiki")
    new_wiki = _wiki_size_excluding_profiles(staging / "wiki")
    max_wiki = max(int(old_wiki * 1.20), old_wiki + 8192)
    if old_wiki > 0 and new_wiki > max_wiki:
        errors.append(f"Thư mục wiki/ tăng vượt ngưỡng cho phép: {old_wiki} -> {new_wiki} bytes (trần {max_wiki}).")

    old_machines = {p.name for p in (mem_root / "wiki" / "machines").glob("*.md")} if (mem_root / "wiki" / "machines").exists() else set()
    new_machines = {p.name for p in (staging / "wiki" / "machines").glob("*.md")} if (staging / "wiki" / "machines").exists() else set()
    missing_machines = sorted(old_machines - new_machines)
    if missing_machines:
        errors.append(f"Phát hiện tệp máy trong wiki/machines/ bị xóa nhầm: {', '.join(missing_machines[:10])}.")

    old_arch = {p.name for p in (mem_root / "tasks" / "archive").glob("*.md")} if (mem_root / "tasks" / "archive").exists() else set()
    new_arch = {p.name for p in (staging / "tasks" / "archive").glob("*.md")} if (staging / "tasks" / "archive").exists() else set()
    missing_arch = sorted(old_arch - new_arch)
    if missing_arch:
        errors.append(f"Phát hiện tệp trong tasks/archive/ bị xóa nhầm: {', '.join(missing_arch[:10])}.")

    idx = staging / "INDEX.md"
    if not idx.exists() or idx.stat().st_size < 20:
        errors.append("INDEX.md bị rỗng hoặc thiếu.")

    return errors


def _run_mock_dreaming(staging: Path, today_iso: str, archive_min_hours: float) -> list[str]:
    """Chế độ Dreaming tất định (khi provider='mock' cho kiểm thử tự động)."""
    archived_ids: list[str] = []
    open_summaries: list[str] = []
    verified_highlights: list[str] = []
    now = datetime.now()

    tasks_dir = staging / "tasks"
    arch_dir = tasks_dir / "archive"
    arch_dir.mkdir(parents=True, exist_ok=True)

    for tp in sorted(tasks_dir.glob("*.md")):
        txt = tp.read_text(encoding="utf-8-sig", errors="ignore")
        tid = tp.stem
        m_code = None
        mm = re.search(r"\[\[([A-Za-z0-9_-]+)\]\]", txt)
        if mm:
            m_code = mm.group(1)

        is_monitoring = "`monitoring`" in txt.lower() or "trạng thái: monitoring" in txt.lower()
        age_h = (now - datetime.fromtimestamp(tp.stat().st_mtime)).total_seconds() / 3600.0

        # Trích quy luật đã xác nhận vào wiki/machines/<Code>.md
        if m_code:
            wfile = staging / "wiki" / "machines" / f"{m_code}.md"
            if wfile.exists():
                wtxt = wfile.read_text(encoding="utf-8-sig", errors="ignore")
                marker = f"[Verified {today_iso}]"
                first_line = next((ln.lstrip("# ").strip() for ln in txt.splitlines() if ln.strip()), tid)
                l2_m = re.search(r"Cấp 2:\s*`([^`]+)`", txt)
                detail = l2_m.group(1) if l2_m else first_line
                entry = f"- {marker} Ghi nhận sự cố `[[{tid}]]`: {detail} ({'đã ổn định qua đối chiếu shot' if is_monitoring else 'đang mở theo dõi'})."
                if tid not in wtxt:
                    wtxt = wtxt.replace("- *(Chưa có ghi nhận `[Verified YYYY-MM-DD]`)*\n", "")
                    wtxt = wtxt.rstrip() + "\n" + entry + "\n"
                    wfile.write_text(wtxt, encoding="utf-8", newline="\n")
                verified_highlights.append(f"`[[{m_code}]]`: {detail} {marker}")

        if is_monitoring and age_h >= archive_min_hours:
            shutil.move(str(tp), str(arch_dir / tp.name))
            archived_ids.append(tid)
        elif not is_monitoring:
            open_summaries.append(f"- `{tid}` ({m_code or '-'}): đang mở theo dõi.")

    # Đọc phản hồi người dùng hôm nay (nếu có)
    user_notes_dir = staging / "notes" / "users"
    user_feedbacks = []
    if user_notes_dir.exists():
        for up in sorted(user_notes_dir.glob("*.md"))[-2:]:
            for ln in up.read_text(encoding="utf-8-sig", errors="ignore").splitlines():
                if ln.strip().startswith("- "):
                    user_feedbacks.append(ln.strip())

    # Tái tạo MEMORY.md gọn nhẹ (<= 150 dòng)
    mem_lines = [
        "# MEMORY — Ngữ cảnh sống toàn xưởng (Always-on MES Agent)",
        "",
        f"> Cập nhật bởi Dreaming lúc {now.strftime('%Y-%m-%d %H:%M')}. Trần cứng <= 150 dòng / 15 KB.",
        "",
        "## 1. Cấu trúc xưởng & Lịch ca",
        "- Xưởng đúc nhựa ép phun KB Tech — 2 ca 12 giờ: Ca ngày `08:00–20:00`, Ca đêm `20:00–08:00`.",
        "- Bản nháp bàn giao ca tự tạo trước mỗi lần giao ca (giờ theo cấu hình `handover_times`); Dreaming chạy `02:30` sáng.",
        "",
        "## 2. Sự cố nghiêm trọng đang mở",
    ]
    mem_lines.extend(open_summaries[:12] if open_summaries else ["- *(Không có sự cố nghiêm trọng đang mở)*"])
    mem_lines.extend(["", "## 3. Phản hồi & Chỉ thị ưu tiên gần đây"])
    mem_lines.extend(user_feedbacks[:8] if user_feedbacks else ["- *(Chưa có chỉ thị ưu tiên mới)*"])
    mem_lines.extend(["", "## 4. Điểm nóng kỹ thuật đã kiểm chứng"])
    mem_lines.extend([f"- {x}" for x in verified_highlights[:8]] if verified_highlights else ["- *(Chưa có ghi nhận mới)*"])
    (staging / "MEMORY.md").write_text("\n".join(mem_lines) + "\n", encoding="utf-8", newline="\n")
    return archived_ids


STAGING_PROMPT_BUDGET = 60000  # tổng ký tự ghi chú/task nạp sẵn vào lượt đầu Dreaming
STAGING_WRITE_HINT = "Dreaming chỉ được ghi MEMORY.md, wiki/* (trừ wiki/profiles/) hoặc tasks/*"


def staging_write_check(rel_path: str) -> str | None:
    """Rào quyền ghi chung cho write/edit/append_staging_file. Trả chuỗi lỗi hoặc None nếu được phép."""
    rel = str(rel_path or "").replace("\\", "/").strip()
    # chuẩn hóa: bỏ '' và '.', cấm '..', so sánh chữ thường (chặn wiki/Profiles/x.md, wiki/./profiles/x.md)
    parts = [x for x in rel.split("/") if x not in ("", ".")]
    if not parts:
        return "Thiếu relative_path"
    if ".." in parts or any(":" in x for x in parts):
        return f"Đường dẫn staging không hợp lệ: {rel_path}"
    low = [x.lower() for x in parts]
    if low[0] == "wiki" and len(low) >= 2 and low[1] == "profiles":
        return f"Không được sửa thư mục tự sinh wiki/profiles/ (từ chối: {rel})"
    if low == ["memory.md"] or (low[0] in ("wiki", "tasks") and len(low) >= 2):
        return None
    return f"{STAGING_WRITE_HINT} (từ chối: {rel})"


def staging_edit_file(staging: Path, args: dict[str, Any]) -> dict[str, Any]:
    """edit_staging_file: thay old_text bằng new_text, old_text phải xuất hiện đúng 1 lần."""
    rel = str(args.get("relative_path") or "").replace("\\", "/").strip().lstrip("/")
    err = staging_write_check(rel)
    if err:
        return {"error": err}
    if "old_text" not in args or "new_text" not in args or not str(args.get("old_text") or ""):
        return {"error": "Thiếu old_text (không rỗng) hoặc new_text"}
    try:
        p = _safe_staging_path(staging, rel)
    except ValueError as exc:
        return {"error": str(exc)}
    if not p.exists() or not p.is_file():
        return {"error": f"Không tìm thấy {rel} (dùng write_staging_file để tạo tệp mới)"}
    old = str(args["old_text"])
    txt = p.read_text(encoding="utf-8-sig", errors="ignore")
    n = txt.count(old)
    if n != 1:
        return {"error": f"old_text phải xuất hiện đúng 1 lần, hiện có {n} lần trong {rel}", "occurrences": n}
    p.write_text(txt.replace(old, str(args["new_text"]), 1), encoding="utf-8", newline="\n")
    return {"ok": True, "path": rel}


def staging_append_file(staging: Path, args: dict[str, Any]) -> dict[str, Any]:
    """append_staging_file: thêm vào cuối tệp (tạo nếu chưa có)."""
    rel = str(args.get("relative_path") or "").replace("\\", "/").strip().lstrip("/")
    err = staging_write_check(rel)
    if err:
        return {"error": err}
    if "text" not in args:
        return {"error": "Thiếu text"}
    try:
        p = _safe_staging_path(staging, rel)
    except ValueError as exc:
        return {"error": str(exc)}
    p.parent.mkdir(parents=True, exist_ok=True)
    cur = p.read_text(encoding="utf-8-sig", errors="ignore") if p.exists() else ""
    if cur and not cur.endswith("\n"):
        cur += "\n"
    p.write_text(cur + str(args["text"]).rstrip() + "\n", encoding="utf-8", newline="\n")
    return {"ok": True, "path": rel}


def _task_status_line(txt: str) -> str:
    for ln in txt.splitlines():
        low = ln.lower()
        if "trạng thái" in low or "status" in low or "`monitoring`" in low:
            return ln.strip()[:140]
    lines = [ln.strip() for ln in txt.splitlines() if ln.strip()]
    return (lines[1] if len(lines) > 1 else (lines[0] if lines else ""))[:140]


def build_dreaming_prompt(
    staging: Path,
    summary_md: str,
    now: datetime,
    phase2: bool = False,
    deep: bool = False,
    budget: int = STAGING_PROMPT_BUDGET,
    summary_day: str = "",
) -> str:
    """Lượt đầu Dreaming: nạp sẵn bản tóm tắt số liệu + ghi chú hôm qua/hôm nay + task đang mở (tổng <= budget ký tự);
    phần không nạp vừa thì chỉ nêu tên tệp để model tự read_staging_file. Transcripts chỉ liệt kê tên + số dòng."""
    today = now.strftime("%Y-%m-%d")
    yest = (now - timedelta(days=1)).strftime("%Y-%m-%d")
    used = 0
    blocks: list[str] = []
    skipped: list[str] = []

    def add_file(rel: str) -> None:
        nonlocal used
        p = staging / rel
        if not p.is_file():
            return
        txt = p.read_text(encoding="utf-8-sig", errors="ignore").strip()
        if not txt:
            return
        if used + len(txt) > budget:
            skipped.append(rel)
            return
        used += len(txt)
        blocks.append(f"### {rel}\n{txt}")

    for rel in (f"notes/daily/{yest}.md", f"notes/daily/{today}.md", f"notes/users/{yest}.md", f"notes/users/{today}.md"):
        add_file(rel)

    tasks_dir = staging / "tasks"
    task_files: list[Path] = []
    if tasks_dir.is_dir():
        task_files = sorted((p for p in tasks_dir.glob("*.md") if p.is_file()), key=lambda p: p.stat().st_mtime, reverse=True)
    task_index = [f"- tasks/{tp.name}: {_task_status_line(tp.read_text(encoding='utf-8-sig', errors='ignore'))}" for tp in task_files]
    for tp in task_files:
        add_file(f"tasks/{tp.name}")

    tr_lines = []
    tr_dir = staging / "transcripts"
    for d in (yest, today):
        tp = tr_dir / f"{d}.jsonl"
        if tp.is_file():
            try:
                with tp.open("rb") as fh:
                    n = sum(1 for _ in fh)
            except OSError:
                n = -1
            tr_lines.append(f"- transcripts/{tp.name}: {n} dòng")

    parts = [
        f"Hôm nay là {now.strftime('%Y-%m-%d %H:%M')}. Bạn đang chạy Dreaming: lượt biên tập bộ nhớ ngoại tuyến trên `_staging/`.",
        "",
        "Bộ nhớ này để lượt live (chạy cả ngày) cảnh báo đúng và ít ồn hơn; vì vậy chỉ giữ điều đã được dữ liệu kiểm chứng, và chỉ lưu điều không tra lại được từ DB (dữ liệu tra được thì ghi tên truy vấn thay vì chép số).",
        "Việc của bạn:",
        "1. Đối chiếu ghi chú, task với bản tóm tắt số liệu dưới đây và transcripts; sửa hoặc xóa ghi chú sai / đã cũ.",
        "2. Rút quy luật lặp lại theo máy / khuôn vào `wiki/machines/<Code>.md`, `wiki/molds/<Code>.md` (viết tay, kèm `[Verified YYYY-MM-DD]`). Đọc `wiki/profiles/_TONG_HOP.md` và hồ sơ máy/khuôn có vấn đề để làm căn cứ; KHÔNG sửa `wiki/profiles/` (tự sinh).",
        "3. Các dòng [Phản hồi] Bỏ qua cảnh báo trong notes/daily cho biết cảnh báo người dùng thấy không cần thiết; nếu một loại cảnh báo trên cùng máy bị bỏ qua lặp lại, ghi nhận ngắn vào wiki máy (mục Cảnh báo hay bị bỏ qua) để lượt live cân nhắc mức độ.",
        "4. Archive các task monitoring đã ổn định >= 24 giờ.",
        "5. Tinh gọn MEMORY.md, giữ trong giới hạn nạp sẵn (guardrail sẽ chặn nếu vượt).",
        "Khi sửa tệp đã có, ưu tiên `edit_staging_file` / `append_staging_file`; chỉ dùng `write_staging_file` cho tệp mới.",
    ]
    if phase2:
        parts.append("Bạn có thể tra `sql_read_query` (truy vấn định sẵn, chỉ đọc) để kiểm chứng giả thuyết trước khi ghi `[Verified]`.")
    if deep:
        parts += [
            "",
            "Đây là phiên Dreaming SÂU hằng tuần: dùng mục 8 của bản tóm tắt (xu hướng 4 tuần + 30 ngày theo khuôn × máy) để tìm quy luật lặp lại theo khuôn × máy "
            "(khuôn nào trên máy nào hay phế / dừng / báo động / bị chỉnh thông số), ghi vào `wiki/molds/<Code>.md` / `wiki/machines/<Code>.md` kèm `[Verified]`, "
            "đồng thời sửa hoặc xóa quy luật cũ không còn đúng với dữ liệu mới.",
        ]
    if summary_day:
        parts += [
            "",
            f"Bản tóm tắt số liệu dưới đây là của ngày ca đủ gần nhất ({summary_day}; ngày ca chạy 08:00 → 08:00 hôm sau). "
            "Sự việc mới hơn (từ sau mốc đó đến nay) xem trong notes/daily. Phút dừng trong tóm tắt tính từ StatusEvent nên có thể lệch nhẹ so với OEE.",
        ]
    parts += ["", "## Bản tóm tắt số liệu (do code dựng, không phải LLM)", summary_md.strip() or "(không dựng được bản tóm tắt — đọc notes/metrics nếu có" + ("; hoặc tra sql_read_query)" if phase2 else ")")]
    if blocks:
        parts += ["", "## Ghi chú & task nạp sẵn"] + blocks
    if task_index:
        parts += ["", "## Danh sách task đang mở (tên + trạng thái)"] + task_index
    if tr_lines:
        parts += ["", "## Transcripts 2 ngày (chỉ tên + số dòng; đọc bằng read_staging_file nếu cần)"] + tr_lines
    if skipped:
        parts += ["", "## Chưa nạp vì vượt trần — tự đọc bằng read_staging_file"] + [f"- {x}" for x in skipped]
    return "\n".join(parts) + "\n"


def make_staging_executor(
    staging: Path,
    archived_ids: list[str],
    log,
    db: Any = None,
    phase2: bool = False,
):
    """Tạo hàm thực thi tool cho Dreaming (tách riêng để test không cần LLM)."""

    def execute_tool(name: str, args: dict[str, Any]) -> dict[str, Any]:
        try:
            args = args or {}
            if name == "list_staging_files":
                sub = _safe_staging_path(staging, str(args.get("subdir") or ""))
                if not sub.exists() or not sub.is_dir():
                    return {"files": []}
                return {"files": sorted(p.name for p in sub.iterdir() if p.is_file())}
            if name == "read_staging_file":
                if not args.get("relative_path"):
                    return {"error": "Thiếu relative_path"}
                p = _safe_staging_path(staging, str(args["relative_path"]))
                if not p.exists() or not p.is_file():
                    return {"exists": False, "content": ""}
                return {"exists": True, "content": p.read_text(encoding="utf-8-sig", errors="ignore")[:32768]}
            if name == "write_staging_file":
                rel = str(args.get("relative_path") or "").replace("\\", "/").strip().lstrip("/")
                if not rel or "content" not in args:
                    return {"error": "Thiếu relative_path hoặc content (nội dung có thể bị cắt ngắn — hãy viết gọn hơn và gọi lại)."}
                err = staging_write_check(rel)
                if err:
                    return {"error": err}
                p = _safe_staging_path(staging, rel)
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_text(str(args["content"]).rstrip() + "\n", encoding="utf-8", newline="\n")
                return {"ok": True, "path": rel}
            if name == "edit_staging_file":
                return staging_edit_file(staging, args)
            if name == "append_staging_file":
                return staging_append_file(staging, args)
            if name == "sql_read_query":
                if not phase2 or db is None:
                    return {"error": "Tool sql_read_query chưa được bật cho Dreaming (GĐ2 đang tắt)."}
                return dreaming_sql_read(db, args)
            if name == "archive_staging_task":
                if not args.get("task_filename"):
                    return {"error": "Thiếu task_filename"}
                fn = Path(str(args["task_filename"])).name
                src = _safe_staging_path(staging, f"tasks/{fn}")
                if not src.exists():
                    return {"error": f"Không tìm thấy tasks/{fn}"}
                dst = _safe_staging_path(staging, f"tasks/archive/{fn}")
                dst.parent.mkdir(parents=True, exist_ok=True)
                shutil.move(str(src), str(dst))
                archived_ids.append(src.stem)
                return {"ok": True, "archived": f"tasks/archive/{fn}"}
            return {"error": f"Tool không hợp lệ: {name}"}
        except Exception as exc:
            log.warning("Dreaming tool %s lỗi: %s", name, exc)
            return {"error": str(exc)}

    return execute_tool


def _run_llm_dreaming(
    staging: Path,
    cfg: dict[str, Any],
    log,
    summary_md: str = "",
    db: Any = None,
    phase2: bool = False,
    deep: bool = False,
    summary_day: str = "",
) -> list[str]:
    archived_ids: list[str] = []
    llm = LlmClient(cfg, log)
    policy = (staging / "instructions" / "dreaming_policy.md").read_text(encoding="utf-8-sig", errors="ignore")
    execute_tool = make_staging_executor(staging, archived_ids, log, db=db, phase2=phase2)
    user_prompt = build_dreaming_prompt(staging, summary_md, datetime.now(), phase2=phase2, deep=deep, summary_day=summary_day)
    log.info("Prompt Dreaming: %d ký tự (tóm tắt %d), phase2=%s, deep=%s", len(user_prompt), len(summary_md), phase2, deep)
    tools = list(DREAMING_TOOL_SPECS) + ([DREAMING_SQL_TOOL_SPEC] if phase2 else [])
    w = cfg["worker"]
    max_turns = int(w.get("max_turns_deep_dreaming", 40)) if deep else int(w.get("max_turns_dreaming", 24))
    llm.run_tool_loop(
        tier="dreaming",
        system_prompt=policy,
        user_prompt=user_prompt,
        tools=tools,
        executor=execute_tool,
        max_turns=max_turns,
    )
    return archived_ids


def _write_atomic_from_staging(src: Path, dst: Path) -> None:
    dst.parent.mkdir(parents=True, exist_ok=True)
    tmp = dst.with_name(dst.name + ".dreamtmp")
    shutil.copy2(src, tmp)
    os.replace(tmp, dst)


def _merge_owned_file(src: Path, dst: Path, rel: str, snapshot_ts: float, log) -> bool:
    if dst.exists() and dst.is_file() and dst.stat().st_mtime > snapshot_ts:
        log.info("Giữ bản worker mới hơn: %s", rel)
        return False
    _write_atomic_from_staging(src, dst)
    return True


def atomic_swap_and_commit(
    mem: MemoryStore,
    staging: Path,
    today_iso: str,
    log,
    snapshot_ts: float = 0.0,
    do_git: bool = True,
) -> tuple[bool, list[str]]:
    # Xóa tệp tạm daily_metrics.json trước khi đưa vào memory/
    for tmp_name in ("daily_metrics.json", "daily_summary.md"):
        dm = staging / tmp_name
        if dm.exists():
            dm.unlink()

    archived_tasks: list[str] = []
    with mem.lock(timeout=60.0):
        # Chỉ ghép vùng Dreaming sở hữu: MEMORY.md, wiki/** (trừ wiki/profiles/**), tasks/*.md, tasks/archive/*.md
        stg_mem = staging / "MEMORY.md"
        if stg_mem.is_file():
            _merge_owned_file(stg_mem, mem.root / "MEMORY.md", "MEMORY.md", snapshot_ts, log)

        stg_wiki = staging / "wiki"
        if stg_wiki.is_dir():
            for src in stg_wiki.rglob("*"):
                if not src.is_file():
                    continue
                rel = src.relative_to(staging).as_posix()
                if rel == "wiki/profiles" or rel.startswith("wiki/profiles/"):
                    continue
                _merge_owned_file(src, mem.root / rel, rel, snapshot_ts, log)

        stg_tasks = staging / "tasks"
        if stg_tasks.is_dir():
            for src in stg_tasks.glob("*.md"):
                if not src.is_file():
                    continue
                rel = f"tasks/{src.name}"
                _merge_owned_file(src, mem.root / rel, rel, snapshot_ts, log)

            stg_arch = stg_tasks / "archive"
            if stg_arch.is_dir():
                for src in stg_arch.glob("*.md"):
                    if not src.is_file():
                        continue
                    live_task = mem.root / "tasks" / src.name
                    stg_task = stg_tasks / src.name
                    dst_arch = mem.root / "tasks" / "archive" / src.name
                    if live_task.is_file() and not stg_task.exists():
                        if live_task.stat().st_mtime > snapshot_ts:
                            log.info("Giữ bản worker mới hơn, không archive: tasks/%s", src.name)
                            continue
                        if _merge_owned_file(src, dst_arch, f"tasks/archive/{src.name}", snapshot_ts, log):
                            live_task.unlink()
                            archived_tasks.append(src.stem)
                    else:
                        _merge_owned_file(src, dst_arch, f"tasks/archive/{src.name}", snapshot_ts, log)

        mem.prune_feedback_live(days=3, max_lines=40, max_bytes=4096, use_lock=False)
        rebuild_index(mem.root)
        _ensure_profiles_in_index(mem.root)

    _rmtree_force(staging, ignore_errors=True)

    if not do_git:
        return False, archived_tasks

    # Git commit dấu vết kiểm toán
    st = subprocess.run(["git", "status", "--porcelain"], cwd=str(mem.root), check=True, capture_output=True, text=True)
    if st.stdout.strip():
        subprocess.run(["git", "add", "-A"], cwd=str(mem.root), check=True)
        subprocess.run(
            ["git", "commit", "-m", f"dreaming: {today_iso}"],
            cwd=str(mem.root),
            check=True,
            capture_output=True,
        )
        log.info("Đã commit Git thành công: dreaming: %s", today_iso)
        return True, archived_tasks
    log.info("Không có thay đổi mới sau Dreaming (%s).", today_iso)
    return False, archived_tasks


def _build_and_save_summary(db: AgentDb, mem: MemoryStore, cfg: dict[str, Any], log, deep: bool) -> tuple[dict[str, Any] | None, str, dict[str, Any] | None]:
    """Dựng bản tóm tắt ngày (0 token) + lưu notes/metrics/<ngày>.summary.json. Lỗi -> (None, '', None) và log warning."""
    try:
        day = pick_summary_day(datetime.now(), int(cfg["worker"].get("shift_day_start_min", 480)))
        legacy = build_daily_metrics(db, mem_root=mem.root, log=log)
        summary = build_day_summary(db, mem.root, day, log, cfg=cfg, deep=deep, legacy=legacy)
        if summary.get("complete"):
            save_day_summary(mem, summary)
        else:
            log.warning("Bản tóm tắt ngày %s chưa đủ (thiếu %s) — KHÔNG lưu notes/metrics, không tính cho GĐ2.", day, summary.get("missing"))
        md = render_summary_md(summary)
        t = summary.get("timing") or {}
        log.info(
            "Tóm tắt ngày %s: %d máy, %d ký tự markdown, thiếu=%s, truy vấn=%s",
            day, summary.get("n_machines", 0), len(md), summary.get("missing") or [],
            {k: (v.get("rows"), v.get("ms")) for k, v in t.items()},
        )
        return summary, md, legacy
    except Exception as exc:
        log.warning("Không dựng được bản tóm tắt ngày (Dreaming vẫn chạy, không có số liệu tóm tắt): %s", exc)
        return None, "", None


def run_dreaming(config_path: str | Path, archive_min_hours: float = 24.0, inject_bloat_lines: int = 0, deep: bool = False) -> int:
    cfg = load_config(config_path)
    log = setup_logger("dreaming", cfg["log_dir"])
    db = AgentDb(cfg["sql"])
    mem = MemoryStore(cfg["memory_dir"])
    staging = mem.root / "_staging"
    today_iso = datetime.now().strftime("%Y-%m-%d")

    if not db.acquire_worker_lock("MesAgentDreaming"):
        log.error("Đã có tiến trình Dreaming khác đang chạy. Thoát.")
        return 2

    log.info("=== Bắt đầu chu kỳ Dreaming (%s, provider=%s, db=%s) ===", today_iso, cfg["llm"]["provider"], cfg["sql"]["database"])
    try:
        # 1. Cập nhật hồ sơ tự sinh trước khi snapshot sang staging + SQL metrics
        try:
            run_profiles(cfg, db, mem, log)
        except Exception as exc:
            log.warning("Lỗi cập nhật hồ sơ máy/khuôn trước Dreaming (bỏ qua): %s", exc)
        try:
            prune_old_files(mem, cfg["log_dir"], int(cfg["worker"].get("memory_retention_days", 90)), log)
        except Exception as exc:
            log.warning("Lỗi dọn dữ liệu cũ (bỏ qua): %s", exc)

        # 1b. Bản tóm tắt ngày do code dựng (GĐ1) rồi mới snapshot để staging có sẵn notes/metrics/<ngày>.summary.json.
        #     GĐ2 (sql_read_query + Dreaming sâu hằng tuần) chỉ bật khi phase2_active: có >= 7 bản tóm tắt hoặc cấu hình 'on'.
        phase2 = phase2_active(cfg, mem.root, log)  # đếm các bản tóm tắt đủ của những đêm trước
        weekday = int(cfg["worker"].get("deep_dreaming_weekday", 7) or 0)
        deep_now = bool(deep) or (phase2 and weekday > 0 and datetime.now().isoweekday() == weekday)
        if deep_now:
            log.info("Dreaming SÂU: %s (max_turns=%s)", "tham số --deep" if deep else f"thứ {weekday} hằng tuần", cfg["worker"].get("max_turns_deep_dreaming", 40))
        summary, summary_md, _legacy = _build_and_save_summary(db, mem, cfg, log, deep=deep_now)

        snapshot_ts = snapshot_to_staging(mem, staging)
        if summary is not None:
            (staging / "daily_summary.md").write_text(summary_md, encoding="utf-8", newline="\n")
            (staging / "daily_metrics.json").write_text(json.dumps(summary, ensure_ascii=False, separators=(",", ":"), default=str), encoding="utf-8")

        # 2. Gọi LLM Dreaming (hoặc chế độ mock khi test)
        if str(cfg["llm"].get("provider", "")).lower() == "mock":
            archived_ids = _run_mock_dreaming(staging, today_iso, archive_min_hours)
        else:
            archived_ids = _run_llm_dreaming(staging, cfg, log, summary_md=summary_md, db=db, phase2=phase2, deep=deep_now, summary_day=str((summary or {}).get("day") or ""))

        # Phục vụ test tự động Guardrails (chỉ kích hoạt khi truyền cờ --inject-bloat-lines > 0)
        if inject_bloat_lines > 0:
            mf = staging / "MEMORY.md"
            mf.write_text(mf.read_text(encoding="utf-8") + "\n".join(f"- bloat line {i}" for i in range(inject_bloat_lines)) + "\n", encoding="utf-8")

        # Dọn feedback_live.md còn các dòng trong 3 ngày gần nhất sau khi đúc kết thành công
        removed_fb = mem.prune_feedback_live(days=3, target_root=staging)
        if removed_fb:
            log.info("Đã dọn %d dòng cũ (>3 ngày) trong instructions/feedback_live.md.", removed_fb)

        # Luôn tái tạo INDEX.md chuẩn 1 dòng/tệp trên _staging/
        rebuild_index(staging)
        _ensure_profiles_in_index(staging)

        # 3. Kiểm tra Guardrails cứng
        errs = validate_guardrails(mem.root, staging)
        if errs:
            msg = "Dreaming bị chặn bởi Guardrails:\n- " + "\n- ".join(errs)
            log.error(msg)
            _rmtree_force(staging, ignore_errors=True)
            db.publish_outbox(
                kind="ALERT",
                severity="WARN",
                title=f"Dreaming {today_iso} bị chặn bởi Guardrails (đã giữ nguyên bộ nhớ cũ)",
                body_md=msg,
                dedup_key=f"DREAM_FAIL:{today_iso}",
            )
            return 3

        # 4. Atomic Swap + Git Commit + dọn bảng Agent > 90 ngày
        _, archived_done = atomic_swap_and_commit(mem, staging, today_iso, log, snapshot_ts=snapshot_ts)
        for tid in archived_done:
            try:
                db.resolve_task_snapshot(tid)
            except Exception:
                pass
        try:
            db.run_cleanup(90)
        except Exception as exc:
            log.warning("usp_AgentCleanup cảnh báo: %s", exc)
        log.info("=== Hoàn tất Dreaming %s (đã archive %d task) ===", today_iso, len(archived_done))
        return 0
    except Exception as exc:
        log.exception("Lỗi nghiêm trọng trong Dreaming: %s", exc)
        _rmtree_force(staging, ignore_errors=True)
        try:
            db.publish_outbox(
                kind="ALERT",
                severity="WARN",
                title=f"Dreaming {today_iso} gặp lỗi (đã giữ nguyên bộ nhớ cũ)",
                body_md=str(exc),
                dedup_key=f"DREAM_ERR:{today_iso}",
            )
        except Exception:
            pass
        return 1
    finally:
        db.release_worker_lock("MesAgentDreaming")


def main() -> int:
    ap = argparse.ArgumentParser(description="Dreaming Job hàng đêm cho Always-on MES Agent")
    ap.add_argument("--config", default=r"C:\InjectionMES\MesAgent\config.json", help="Đường dẫn config.json")
    ap.add_argument("--archive-min-hours", type=float, default=24.0, help="Số giờ monitoring ổn định trước khi archive (mặc định 24h)")
    ap.add_argument("--inject-bloat-lines", type=int, default=0, help="Chỉ dùng cho test Guardrails: bơm thêm dòng vào MEMORY.md")
    ap.add_argument("--deep", action="store_true", help="Ép chạy Dreaming sâu (bản tóm tắt thêm mục 30 ngày khuôn x máy, max_turns_deep_dreaming)")
    args = ap.parse_args()
    return run_dreaming(args.config, archive_min_hours=args.archive_min_hours, inject_bloat_lines=args.inject_bloat_lines, deep=args.deep)


if __name__ == "__main__":
    sys.exit(main())
