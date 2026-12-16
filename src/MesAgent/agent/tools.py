# -*- coding: utf-8 -*-
"""
Bộ 7 Tool an toàn cấp cho Live Agent:
1. sql_read_query       : Chỉ gọi 6 view read-only whitelist (vw_Agent*)
2. read_memory_file     : Chỉ đọc trong memory_dir (chặn traversal & .git)
3. append_daily_note    : Ghi nối đuôi vào notes/daily/YYYY-MM-DD.md (hoặc notes/users/)
4. upsert_task          : Tạo/cập nhật tasks/<task_id>.md + đồng bộ TASK_SNAPSHOT lên dbo.AgentOutbox
5. publish_outbox       : Gửi bản nháp giao ca / cảnh báo ra dbo.AgentOutbox + outbox_log/ (có cooldown chống spam)
6. schedule_followup    : Đặt One-shot Timer trong dbo.AgentTimer (trần 3 lần/task)
7. qc_history           : Tra lịch sử lỗi chất lượng PQC từ log Kakao QC-INJ (chỉ đọc)
"""
from __future__ import annotations

import json
import logging
import re
from typing import Any

from . import qc_kakao
from .db import MULTIDAY_QUERIES, AgentDb
from .memory_io import MemoryStore
from .thuat_ngu import boi_dam_thong_so


def _truncate_kakao_safe(text: str, max_len: int = 750) -> str:
    """Cắt KakaoText an toàn theo ranh giới dòng <= max_len - 1 ký tự + '…'."""
    if len(text) <= max_len:
        return text
    limit = max(1, max_len - 1)
    lines = text.splitlines()
    kept: list[str] = []
    for ln in lines:
        cand = "\n".join([*kept, ln]) if kept else ln
        if len(cand) <= limit:
            kept.append(ln)
        else:
            break
    if kept:
        return "\n".join(kept).rstrip() + "…"
    head = text[:limit]
    sp = head.rfind(" ")
    if sp > limit // 2:
        head = head[:sp]
    return head.rstrip() + "…"


def _clean_display_text(raw: Any) -> str:
    """Làm sạch văn bản trước khi đưa ra Outbox Web MES: bỏ thẻ XML rò rỉ, chuyển \\n thành xuống dòng thật, gỡ Markdown thừa."""
    s = str(raw or "").strip()
    if not s:
        return ""
    # Cắt bỏ phần thẻ XML bị rò nếu model sinh lỗi tool parameter
    s = re.split(r"<\s*/?\s*parameter\b", s, maxsplit=1, flags=re.IGNORECASE)[0]
    s = s.replace("\\r\\n", "\n").replace("\\n", "\n").replace("\\t", " ")
    # Gỡ **bold** và link [label](path) -> label
    s = re.sub(r"\*\*([^*]+)\*\*", r"\1", s)
    s = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", s)
    s = re.sub(r"\n{3,}", "\n\n", s)
    return s.strip().rstrip('",')

LIVE_SQL_QUERIES: tuple[str, ...] = (
    "machines_now", "recent_shots", "downtime_24h", "micro_stops_2h",
    "io_status", "shift_metrics", "critical_alarms", "param_churn_2h",
    "escalations", "shift_notes_24h",
    "oee_daily", "reject_summary", "production_orders",
    "plan_now", "plan_shift", "item_molds", "mold_counters", "mold_on_machine",
    "param_changes_recent", "alarm_last", "cond_diff",
    "process_trend", "checksheet_ng", "mold_history", "item_run_history",
)

# Dreaming (GĐ2) được tra thêm 6 truy vấn nhiều ngày; lượt live KHÔNG có các truy vấn này (không mở rộng quyền live).
DREAMING_SQL_QUERIES: tuple[str, ...] = LIVE_SQL_QUERIES + MULTIDAY_QUERIES


def dreaming_sql_read(db: AgentDb, args: dict[str, Any]) -> dict[str, Any]:
    """Tool sql_read_query của Dreaming: chỉ tên trong allowlist DREAMING_SQL_QUERIES, tối đa SQL_ROW_LIMIT dòng."""
    qname = str((args or {}).get("query_name") or "").strip()
    if qname not in DREAMING_SQL_QUERIES:
        return {"error": f"Truy vấn không được phép: {qname or '(trống)'}"}
    params = (args or {}).get("params")
    rows = db.read_query(qname, params if isinstance(params, dict) else {})
    return _format_sql_rows(rows)

LIVE_TOOL_SPECS: list[dict[str, Any]] = [
    {
        "name": "sql_read_query",
        "description": "Đọc dữ liệu MES chỉ-đọc qua danh sách truy vấn định sẵn: machines_now, recent_shots, downtime_24h, micro_stops_2h, io_status, shift_metrics, critical_alarms, param_churn_2h, escalations, shift_notes_24h, oee_daily, reject_summary, production_orders, plan_now, plan_shift, item_molds, mold_counters, mold_on_machine, param_changes_recent, alarm_last, cond_diff, process_trend, checksheet_ng, mold_history, item_run_history. oee_daily params: days (1-31), machine_code, group_by machine|day|shift (machine = xếp hạng OEE từng máy, thấp nhất trước). plan_now params: item_code, model, only_unmounted – tiến độ KHSX ca hiện tại & PO tuần (đơn vị ShiftPlan/ShiftProduced/PoWeek là sản phẩm EA/cái, KHÔNG phải shot; có Model, Item, PlanSource, MappedMolds, MountedMachines). plan_shift params: shift_date (YYYY-MM-DD, mặc định hôm nay), shift_id (1|2, bỏ trống = cả 2 ca), item_code, model, only_unmounted – KHSX chi tiết từng ca (PlanQty đơn vị EA/cái; có MappedMolds, MountedMachines). item_molds params: item_code, mold_code, model, only_unmounted – bảng quy đổi mã hàng <-> khuôn kèm máy đang lắp. param_changes_recent params tùy chọn: machine_code, since (yyyy-mm-dd HH:MM:SS). alarm_last params: machine_code (tùy chọn; bỏ trống trả 50 máy mới nhất), like/likes (lọc nội dung). cond_diff params: machine_code (bắt buộc), before (yyyy-mm-dd HH:MM:SS, mặc định hiện tại). process_trend params: machine_code (bắt buộc), hours (1-24, mặc định 4), source SAMPLE|SHOT – xu hướng thông số quá trình/nhiệt độ (chỉ gồm lúc máy ra shot, đã bỏ lúc dừng và vài shot đầu sau khi chạy lại): trung bình nền vs 30 phút cuối, DriftPct lớn = đang trôi. checksheet_ng params: machine_code, days (1-31), only_open – ô check sheet NG và việc xử lý. mold_history params: machine_code, mold_code, days (1-180) – lịch sử thay khuôn (PLANNED/UNPLANNED, quá giờ). item_run_history params: machine_code, item_code, days (1-180) – mã hàng đã chạy trên máy.",
        "input_schema": {
            "type": "object",
            "properties": {
                "query_name": {
                    "type": "string",
                    "enum": list(LIVE_SQL_QUERIES),
                },
                "params": {"type": "object", "description": "Tham số lọc tùy chọn (vd: machine_code, mold_code, item_code, model, only_unmounted, days, hours, source, only_open, group_by, scope, only_due, limit, shift_date, shift_id, since, before, like, likes)"},
            },
            "required": ["query_name"],
        },
    },
    {
        "name": "read_memory_file",
        "description": "Đọc nội dung 1 tệp trong thư mục mes_memory/ theo đường dẫn tương đối (vd: wiki/machines/A-11.md, wiki/profiles/machines/A-11.md, tasks/T-20261206-A-11-robot.md).",
        "input_schema": {
            "type": "object",
            "properties": {"relative_path": {"type": "string"}},
            "required": ["relative_path"],
        },
    },
    {
        "name": "list_memory_files",
        "description": "Liệt kê tên tệp (không nội dung, tối đa 200) trong thư mục bộ nhớ: wiki, wiki/profiles/machines, wiki/profiles/molds, qc, qc/machines, qc/models, notes/metrics, tasks.",
        "input_schema": {
            "type": "object",
            "properties": {"subdir": {"type": "string", "description": "Thư mục con tương đối (vd: wiki/profiles/machines, notes/metrics, tasks)"}},
            "required": ["subdir"],
        },
    },
    {
        "name": "append_daily_note",
        "description": "Ghi 1 dòng ghi chú nóng vào notes/daily/YYYY-MM-DD.md (hoặc notes/users/ nếu kind='user_feedback').",
        "input_schema": {
            "type": "object",
            "properties": {
                "text": {"type": "string"},
                "kind": {"type": "string", "enum": ["daily", "user_feedback"]},
                "actor": {"type": "string"},
                "machine_code": {"type": "string"},
            },
            "required": ["text"],
        },
    },
    {
        "name": "upsert_task",
        "description": "Tạo hoặc cập nhật tệp sự cố trong tasks/<task_id>.md và đồng bộ tóm tắt lên bảng Task trên Web MES.",
        "input_schema": {
            "type": "object",
            "properties": {
                "task_id": {"type": "string", "description": "Mã task dạng T-YYYYMMDD-MachineCode-slug"},
                "machine_code": {"type": "string"},
                "title": {"type": "string"},
                "status": {"type": "string", "enum": ["open", "monitoring"]},
                "severity": {"type": "string", "enum": ["INFO", "WARN", "HIGH"]},
                "summary": {"type": "string", "description": "Tóm tắt ngắn 1-3 dòng hiển thị trên Web MES"},
                "markdown_content": {"type": "string", "description": "Nội dung đầy đủ lưu vào tasks/<task_id>.md"},
            },
            "required": ["task_id", "title", "status", "summary", "markdown_content"],
        },
    },
    {
        "name": "publish_outbox",
        "description": "Xuất Bản nháp bàn giao ca (SHIFT_HANDOVER) hoặc Cảnh báo (ALERT) ra Web MES kèm chống spam theo dedup_key.",
        "input_schema": {
            "type": "object",
            "properties": {
                "kind": {"type": "string", "enum": ["SHIFT_HANDOVER", "ALERT"]},
                "severity": {"type": "string", "enum": ["INFO", "WARN", "HIGH"]},
                "title": {"type": "string"},
                "body_md": {"type": "string"},
                "kakao_text": {"type": "string", "description": "Bản plain text gọn để Copy 1 chạm dán sang KakaoTalk"},
                "dedup_key": {"type": "string"},
                "machine_code": {"type": "string"},
                "ref_task_id": {"type": "string"},
                "shift_date": {"type": "string"},
                "shift_id": {"type": "integer"},
            },
            "required": ["kind", "severity", "title", "body_md"],
        },
    },
    {
        "name": "schedule_followup",
        "description": "Đặt hẹn giờ 1 lần (one-shot timer) để tự thức dậy kiểm tra lại sau N phút (vd: +30 phút đối chiếu shot sau RESOLVED).",
        "input_schema": {
            "type": "object",
            "properties": {
                "delay_min": {"type": "integer", "minimum": 30, "maximum": 240},
                "machine_code": {"type": "string"},
                "ref_task_id": {"type": "string"},
                "reason": {"type": "string"},
            },
            "required": ["delay_min", "reason"],
        },
    },
    {
        "name": "qc_history",
        "description": "Tra lịch sử lỗi chất lượng PQC (nhóm Kakao QC-INJ, từ 07/2026): lọc theo machine_code, model, item, defect (lỗi, vd 'burr', 'thiếu nhựa'), days, limit. Dùng khi hỏi máy/model/item hay bị lỗi gì, lỗi lặp lại, lần cuối bị lỗi X. Tổng hợp toàn xưởng: read_memory_file qc/_TONG_HOP.md.",
        "input_schema": {
            "type": "object",
            "properties": {
                "machine_code": {"type": "string"},
                "model": {"type": "string"},
                "item": {"type": "string"},
                "defect": {"type": "string"},
                "days": {"type": "integer", "minimum": 1, "maximum": 400},
                "limit": {"type": "integer", "minimum": 1, "maximum": 80},
            },
        },
    },
]


def _opt_str(val: Any) -> str | None:
    return None if val is None else str(val)


def _opt_int(val: Any, default: int) -> int:
    if val is None or isinstance(val, bool):
        return default
    try:
        return int(val)
    except (TypeError, ValueError):
        return default


_LIST_MEMORY_ALLOWED_PREFIXES = ("wiki", "qc", "notes/metrics", "tasks")
SQL_ROW_LIMIT = 150


def _format_sql_rows(rows: list[dict[str, Any]], limit: int = SQL_ROW_LIMIT) -> dict[str, Any]:
    total = len(rows)
    res: dict[str, Any] = {"count": total, "rows": rows[:limit]}
    if total > limit:
        res["truncated"] = True
        res["note"] = f"Chỉ trả {limit}/{total} dòng – hãy lọc theo machine_code/days hoặc dùng group_by"
    return res


def _list_memory_files(mem: MemoryStore, subdir: str) -> dict[str, Any]:
    raw = str(subdir or "").strip()
    if not raw or raw.startswith(("/", "\\")) or ":" in raw:
        raise ValueError(f"Đường dẫn thư mục không hợp lệ: {subdir}")
    clean = raw.replace("\\", "/").strip("/")
    parts = [p for p in clean.split("/") if p]
    if not parts or ".." in parts:
        raise ValueError(f"Đường dẫn thư mục không hợp lệ: {subdir}")
    clean = "/".join(parts)
    if not any(clean == pref or clean.startswith(pref + "/") for pref in _LIST_MEMORY_ALLOWED_PREFIXES):
        raise ValueError(f"Thư mục không nằm trong danh sách cho phép: {clean}")
    full = mem.safe_resolve(clean)
    if not full.exists() or not full.is_dir():
        return {"subdir": clean, "count": 0, "files": []}
    names = sorted(p.name for p in full.iterdir() if p.is_file() and not p.name.startswith("."))
    total = len(names)
    res: dict[str, Any] = {"subdir": clean, "count": total, "files": names[:200]}
    if total > 200:
        res["truncated"] = True
    return res


def _query_qc_history(mem: MemoryStore, args: dict[str, Any]) -> dict[str, Any]:
    return qc_kakao.query(
        mem.root,
        machine_code=_opt_str(args.get("machine_code")),
        model=_opt_str(args.get("model")),
        item=_opt_str(args.get("item")),
        defect=_opt_str(args.get("defect")),
        days=_opt_int(args.get("days"), 90),
        limit=_opt_int(args.get("limit"), 30),
    )


class LiveToolExecutor:
    def __init__(
        self,
        db: AgentDb,
        mem: MemoryStore,
        cooldown_min: int,
        log: logging.Logger,
        followup_max_per_task: int = 3,
        current_event_type: str = "",
    ):
        self.db = db
        self.mem = mem
        self.cooldown_min = cooldown_min
        self.followup_max_per_task = followup_max_per_task
        self.log = log
        self.current_event_type = current_event_type
        self.current_alarm_category = ""
        self.force_high_reason: str | None = None
        self._handover_kakao_warned = False
        self.actions_log: list[dict[str, Any]] = []

    def execute(self, name: str, args: dict[str, Any]) -> dict[str, Any]:
        try:
            res = self._dispatch(name, args or {})
            self.actions_log.append({"tool": name, "ok": True, "args_keys": sorted((args or {}).keys())})
            return res
        except Exception as exc:
            self.log.warning("Tool %s lỗi: %s", name, exc)
            self.actions_log.append({"tool": name, "ok": False, "error": str(exc)})
            return {"error": str(exc)}

    def _dispatch(self, name: str, args: dict[str, Any]) -> dict[str, Any]:
        if name == "sql_read_query":
            qname = str(args["query_name"])
            if qname not in LIVE_SQL_QUERIES:
                raise ValueError(f"Truy vấn không được phép: {qname}")
            rows = self.db.read_query(qname, args.get("params") or {})
            return _format_sql_rows(rows)

        if name == "read_memory_file":
            content = self.mem.read_file(str(args["relative_path"]))
            return {"exists": bool(content), "content": content}

        if name == "list_memory_files":
            return _list_memory_files(self.mem, str(args.get("subdir") or ""))

        if name == "append_daily_note":
            if args.get("kind") == "user_feedback":
                rel = self.mem.append_user_feedback(
                    actor=str(args.get("actor") or "Xuong"),
                    machine_code=args.get("machine_code"),
                    text=str(args["text"]),
                )
            else:
                rel = self.mem.append_daily_note(str(args["text"]))
            return {"ok": True, "path": rel}

        if name == "upsert_task":
            tid = str(args["task_id"]).strip()
            rel = self.mem.upsert_task(tid, str(args["markdown_content"]))
            raw_status = str(args.get("status") or "open").strip()
            status_label = {
                "open": "Đang mở",
                "monitoring": "Đang theo dõi",
                "archived": "Đã đóng",
            }.get(raw_status.lower(), raw_status)
            oid = self.db.publish_outbox(
                kind="TASK_SNAPSHOT",
                severity=str(args.get("severity") or "INFO"),
                title=f"[{status_label}] {_clean_display_text(args['title'])}",
                body_md=boi_dam_thong_so(_clean_display_text(args["summary"])),
                machine_code=args.get("machine_code"),
                ref_task_id=tid,
            )
            return {"ok": True, "path": rel, "outbox_id": oid}

        if name == "publish_outbox":
            kind = str(args.get("kind") or "ALERT").upper()
            title = _clean_display_text(args.get("title") or "")
            body_md = _clean_display_text(args.get("body_md") or args.get("kakao_text") or "")
            if kind in ("ALERT", "TASK_SNAPSHOT"):
                body_md = boi_dam_thong_so(body_md)
            kakao_raw = args.get("kakao_text")
            kakao_text = _clean_display_text(kakao_raw) if kakao_raw else None
            if not title or not body_md:
                raise ValueError("Thiếu title hoặc body_md (nội dung có thể bị cắt ngắn — hãy rút gọn và gọi lại).")
            if kind == "SHIFT_HANDOVER" and kakao_text and len(kakao_text) > 750:
                if not self._handover_kakao_warned:
                    self._handover_kakao_warned = True
                    raise ValueError(
                        f"KakaoText dài {len(kakao_text)} ký tự, tối đa 750 – hãy rút gọn và gọi lại"
                    )
                kakao_text = _truncate_kakao_safe(kakao_text, 750)
            dedup = (args.get("dedup_key") or "").strip()
            mc = (args.get("machine_code") or "").strip() or None
            sev = str(args.get("severity") or "INFO").upper()
            ev_group = (self.current_event_type or "GENERAL").strip().upper()
            if kind == "ALERT" and ev_group == "PROCESS_DRIFT" and self.force_high_reason and sev != "HIGH":
                self.log.info("Nâng cảnh báo PROCESS_DRIFT lên HIGH vì trôi %s (LLM chọn %s).", self.force_high_reason, sev)
                sev = "HIGH"
            stored_dedup = dedup or None
            alarm_cat = (self.current_alarm_category or "").strip().upper()
            if kind == "ALERT" and mc:
                if ev_group == "CRITICAL_ALARM" and alarm_cat:
                    stored_dedup = f"CRITICAL_ALARM|{mc}|{alarm_cat}"[:120]
                else:
                    stored_dedup = (dedup if dedup.startswith(f"{ev_group}|") else f"{ev_group}|{dedup or mc}")[:120]
            if kind == "ALERT" and stored_dedup:
                closed_recent = False
                try:
                    closed_recent = self.db.outbox_closed_recently(stored_dedup, self.cooldown_min)
                except Exception as exc:
                    self.log.warning("Lỗi kiểm tra outbox_closed_recently (%s): %s", stored_dedup, exc)
                if closed_recent:
                    return {
                        "sent": False,
                        "suppressed": True,
                        "reason": f"Cảnh báo cùng khóa vừa được đóng/bỏ qua trong {self.cooldown_min} phút qua",
                    }
            if kind == "ALERT" and mc:
                merged = self.db.merge_open_alert_by_group(
                    mc,
                    ev_group,
                    title,
                    body_md,
                    sev,
                    hours=12,
                    kakao_text=kakao_text,
                    dedup_exact=stored_dedup if (ev_group == "CRITICAL_ALARM" and alarm_cat) else None,
                )
                if merged is not None:
                    return {"sent": False, "merged_into": merged["outbox_id"]}
            oid = self.db.publish_outbox(
                kind=kind,
                severity=sev,
                title=title,
                body_md=body_md,
                kakao_text=kakao_text,
                dedup_key=stored_dedup,
                machine_code=args.get("machine_code"),
                ref_task_id=args.get("ref_task_id"),
                shift_date=args.get("shift_date"),
                shift_id=args.get("shift_id"),
            )
            self.mem.append_outbox_log(
                {
                    "outbox_id": oid,
                    "kind": kind,
                    "severity": sev,
                    "dedup_key": stored_dedup,
                    "machine_code": args.get("machine_code"),
                    "ref_task_id": args.get("ref_task_id"),
                    "title": title,
                }
            )
            return {"sent": True, "outbox_id": oid}

        if name == "schedule_followup":
            return self.db.schedule_followup(
                delay_min=int(args["delay_min"]),
                machine_code=args.get("machine_code"),
                ref_task_id=args.get("ref_task_id"),
                reason=str(args["reason"]),
                max_per_task=self.followup_max_per_task,
            )

        if name == "qc_history":
            return _query_qc_history(self.mem, args)

        raise ValueError(f"Tool không hợp lệ: {name}")


AGENT_HISTORY_TOOL_SPEC: dict[str, Any] = {
    "name": "agent_history",
    "description": "Tra lịch sử cảnh báo, bàn giao ca và task của MES Agent trong dbo.AgentOutbox (tối đa 50 dòng, không trả tên người). Dùng khi hỏi trước đó Agent đã cảnh báo gì hoặc lịch sử cảnh báo của máy.",
    "input_schema": {
        "type": "object",
        "properties": {
            "machine_code": {"type": "string", "description": "Mã máy tùy chọn (vd: A-11)"},
            "days": {"type": "integer", "minimum": 1, "maximum": 31, "description": "Số ngày gần nhất (1–31, mặc định 7)"},
            "kind": {"type": "string", "enum": ["ALERT", "SHIFT_HANDOVER", "TASK_SNAPSHOT"]},
        },
    },
}

CHAT_ALLOWED_TOOLS = frozenset({
    "sql_read_query", "read_memory_file", "list_memory_files", "qc_history", "agent_history",
})
CHAT_TOOL_SPECS: list[dict[str, Any]] = [
    *[t for t in LIVE_TOOL_SPECS if t["name"] in CHAT_ALLOWED_TOOLS],
    AGENT_HISTORY_TOOL_SPEC,
]


class ChatToolExecutor:
    """Executor chỉ-đọc dành riêng cho luồng Hỏi đáp Trợ lý AI."""

    def __init__(self, db: AgentDb, mem: MemoryStore, log: logging.Logger):
        self.db = db
        self.mem = mem
        self.log = log
        self.actions_log: list[dict[str, Any]] = []

    def execute(self, name: str, args: dict[str, Any]) -> dict[str, Any]:
        if name not in CHAT_ALLOWED_TOOLS:
            msg = f"Tool không được phép trong chế độ hỏi đáp (chỉ đọc): {name}"
            self.actions_log.append({"tool": name, "ok": False, "error": msg})
            return {"error": msg}
        try:
            a = args or {}
            if name == "sql_read_query":
                qname = str(a["query_name"])
                if qname not in LIVE_SQL_QUERIES:
                    raise ValueError(f"Truy vấn không được phép: {qname}")
                rows = self.db.read_query(qname, a.get("params") or {})
                res = _format_sql_rows(rows)
            elif name == "qc_history":
                res = _query_qc_history(self.mem, a)
            elif name == "list_memory_files":
                res = _list_memory_files(self.mem, str(a.get("subdir") or ""))
            elif name == "agent_history":
                rows = self.db.read_outbox_history(
                    machine_code=_opt_str(a.get("machine_code")),
                    days=_opt_int(a.get("days"), 7),
                    kind=_opt_str(a.get("kind")),
                    limit=50,
                )
                res = {"count": len(rows), "rows": rows}
            else:
                content = self.mem.read_file(str(a["relative_path"]))
                res = {"exists": bool(content), "content": content}
            self.actions_log.append({"tool": name, "ok": True, "args_keys": sorted(a.keys())})
            return res
        except Exception as exc:
            self.log.warning("ChatTool %s lỗi: %s", name, exc)
            self.actions_log.append({"tool": name, "ok": False, "error": str(exc)})
            return {"error": str(exc)}
