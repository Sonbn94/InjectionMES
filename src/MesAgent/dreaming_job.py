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
import subprocess
import sys
import time
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

from agent import qc_kakao
from agent.config import load_config, setup_logger
from agent.db import AgentDb
from agent.llm import LlmClient
from agent.memory_io import (
    PRELOAD_MAX_INDEX_BYTES,
    PRELOAD_MAX_MEMORY_BYTES,
    PRELOAD_MAX_MEMORY_LINES,
    MemoryStore,
)
from agent.profiles import run_profiles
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
        "name": "archive_staging_task",
        "description": "Chuyển 1 tệp task ở trạng thái monitoring đã ổn định >= 24h từ tasks/ sang tasks/archive/.",
        "input_schema": {
            "type": "object",
            "properties": {"task_filename": {"type": "string", "description": "Tên tệp .md trong tasks/"}},
            "required": ["task_filename"],
        },
    },
]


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


def snapshot_to_staging(mem: MemoryStore, staging: Path) -> float:
    if staging.exists():
        shutil.rmtree(staging)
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


def _run_llm_dreaming(staging: Path, cfg: dict[str, Any], log) -> list[str]:
    archived_ids: list[str] = []
    llm = LlmClient(cfg, log)
    policy = (staging / "instructions" / "dreaming_policy.md").read_text(encoding="utf-8-sig", errors="ignore")
    metrics = (staging / "daily_metrics.json").read_text(encoding="utf-8-sig", errors="ignore")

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
                if rel == "wiki/profiles" or rel.startswith("wiki/profiles/"):
                    return {"error": f"Không được sửa thư mục tự sinh wiki/profiles/ (từ chối: {rel})"}
                if not (rel == "MEMORY.md" or rel.startswith("wiki/") or rel.startswith("tasks/")):
                    return {"error": f"Dreaming chỉ được ghi MEMORY.md, wiki/* hoặc tasks/* (từ chối: {rel})"}
                p = _safe_staging_path(staging, rel)
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_text(str(args["content"]).rstrip() + "\n", encoding="utf-8", newline="\n")
                return {"ok": True, "path": rel}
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

    user_prompt = (
        f"Hôm nay là {datetime.now().strftime('%Y-%m-%d %H:%M')}. Hãy chạy chu kỳ Dreaming trên _staging/.\n"
        "Trước tiên liệt kê và đọc notes/daily, notes/users, tasks, transcripts mới nhất và đối chiếu với daily_metrics.json dưới đây.\n"
        "Đọc `wiki/profiles/_TONG_HOP.md` và hồ sơ máy/khuôn có vấn đề để rút quy luật đã kiểm chứng vào `wiki/machines/<Code>.md` / `wiki/molds/<Code>.md` (thủ công, `[Verified YYYY-MM-DD]`); KHÔNG sửa `wiki/profiles/` (tự sinh).\n"
        "Các dòng [Phản hồi] Bỏ qua cảnh báo trong notes/daily cho biết cảnh báo người dùng thấy không cần thiết; nếu một loại cảnh báo trên cùng máy bị bỏ qua lặp lại, ghi nhận ngắn vào wiki máy (mục Cảnh báo hay bị bỏ qua) để lượt live cân nhắc mức độ.\n"
        "Sau đó cập nhật wiki/ (kèm [Verified YYYY-MM-DD]), archive các task monitoring ổn định >= 24h và tinh gọn MEMORY.md (<= 150 dòng / <= 15KB).\n\n"
        "```json\n" + metrics[:24000] + "\n```"
    )
    llm.run_tool_loop(
        tier="dreaming",
        system_prompt=policy,
        user_prompt=user_prompt,
        tools=DREAMING_TOOL_SPECS,
        executor=execute_tool,
        max_turns=int(cfg["worker"].get("max_turns_dreaming", 24)),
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
    dm = staging / "daily_metrics.json"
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

    shutil.rmtree(staging, ignore_errors=True)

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


def run_dreaming(config_path: str | Path, archive_min_hours: float = 24.0, inject_bloat_lines: int = 0) -> int:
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
        snapshot_ts = snapshot_to_staging(mem, staging)
        metrics = build_daily_metrics(db, mem_root=mem.root, log=log)
        (staging / "daily_metrics.json").write_text(json.dumps(metrics, ensure_ascii=False, indent=2), encoding="utf-8")

        # 2. Gọi LLM Dreaming (hoặc chế độ mock khi test)
        if str(cfg["llm"].get("provider", "")).lower() == "mock":
            archived_ids = _run_mock_dreaming(staging, today_iso, archive_min_hours)
        else:
            archived_ids = _run_llm_dreaming(staging, cfg, log)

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
            shutil.rmtree(staging, ignore_errors=True)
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
        shutil.rmtree(staging, ignore_errors=True)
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
    args = ap.parse_args()
    return run_dreaming(args.config, archive_min_hours=args.archive_min_hours, inject_bloat_lines=args.inject_bloat_lines)


if __name__ == "__main__":
    sys.exit(main())
