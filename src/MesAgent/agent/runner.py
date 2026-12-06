# -*- coding: utf-8 -*-
"""
Vòng chạy Live Agent (Startup Context tối giản -> Tool Loop -> Tự ghi Transcript).
Tuân thủ phân tầng bộ nhớ của Lance Martin & vòng ngủ-thức của William Hu.
"""
from __future__ import annotations

import json
import logging
from datetime import datetime
from typing import Any

from .db import AgentDb
from .filter import should_skip_llm
from .llm import LlmClient
from .memory_io import MemoryStore
from .tools import LIVE_TOOL_SPECS, LiveToolExecutor


class LiveAgentRunner:
    def __init__(self, db: AgentDb, mem: MemoryStore, llm: LlmClient, cfg: dict[str, Any], log: logging.Logger):
        self.db = db
        self.mem = mem
        self.llm = llm
        self.cfg = cfg["worker"]
        self.log = log

    def handle_batch(self, events: list[dict[str, Any]]) -> str:
        """Trả trạng thái cuối của batch: 'DONE' hoặc 'SKIPPED'."""
        if not events:
            return "SKIPPED"

        # 1. Bộ lọc 0-token trước khi gọi LLM
        skip, why = should_skip_llm(events)
        if skip:
            for ev in events:
                self.mem.append_transcript(
                    {
                        "event_id": ev["EventId"],
                        "event_type": ev["EventType"],
                        "machine_code": ev.get("MachineCode"),
                        "actor": ev.get("ActorName"),
                        "decision": "SKIPPED_NO_LLM",
                        "reason": why,
                        "payload": json.loads(ev.get("PayloadJson") or "{}"),
                    }
                )
            self.log.info("Bỏ qua LLM (0 token) cho %d sự kiện thường ngày (%s).", len(events), why)
            return "SKIPPED"

        # 2. Xác định tier model (handover dùng model mạnh; sự kiện trực ca dùng model nhẹ)
        ev_type = str(events[-1].get("EventType") or "")
        is_handover = ev_type == "SHIFT_HANDOVER"
        tier = "handover" if is_handover else "live"
        max_turns = int(self.cfg["max_turns_handover"] if is_handover else self.cfg["max_turns_live"])

        # 3. Nạp Startup Context gọn nhẹ (chỉ những gì cần cho phiên này)
        memory_md = self.mem.read_file("MEMORY.md")
        index_md = self.mem.read_file("INDEX.md")
        live_policy = self.mem.read_file("instructions/live_policy.md")
        extra_instr = ""
        if is_handover:
            extra_instr = self.mem.read_file("instructions/shift_handover.md")
        elif ev_type in ("MICRO_STOP_CLUSTER", "IO_OFFLINE", "CRITICAL_ALARM", "PARAM_CHURN", "STOP_ESCALATION"):
            extra_instr = self.mem.read_file("instructions/alert_policy.md")

        mc = events[-1].get("MachineCode")
        ref_task = events[-1].get("RefTaskId")
        machine_wiki = self.mem.read_file(f"wiki/machines/{mc}.md") if mc else ""
        task_md = self.mem.read_file(f"tasks/{ref_task}.md") if ref_task else ""
        machine_snap = self.db.read_query("machines_now", {"machine_code": mc}) if mc else []
        open_tasks = self.mem.list_open_tasks()
        handover_bundle = None
        if is_handover:
            all_m = self.db.read_query("machines_now")
            sm = self.db.read_query("shift_metrics")
            latest_key = (sm[0]["ShiftDate"], sm[0]["ShiftId"]) if sm else None
            cur_sm = [r for r in sm if (r["ShiftDate"], r["ShiftId"]) == latest_key] if latest_key else []
            dt24 = self.db.read_query("downtime_24h", {"limit": 15})
            crit_alarms = []
            try:
                crit_alarms = self.db.read_query("critical_alarms")[:10]
            except Exception:
                crit_alarms = []
            active_escs = []
            try:
                active_escs = self.db.read_query("escalations")[:10]
            except Exception:
                active_escs = []
            wd_names = ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"]
            now_dt = datetime.now()
            handover_bundle = {
                "day_of_week": wd_names[now_dt.weekday()],
                "is_sunday": now_dt.weekday() == 6,
                "machines_summary": {
                    "total": len(all_m),
                    "running": sum(1 for x in all_m if int(x.get("Status") or 0) == 1),
                    "idle": sum(1 for x in all_m if int(x.get("Status") or 0) == 2),
                    "alarm": sum(1 for x in all_m if int(x.get("Status") or 0) == 3),
                    "offline": sum(1 for x in all_m if int(x.get("Status") or 0) == 0),
                    "stopped_or_alarm_sample": [
                        {"code": x["Code"], "status": x["StatusName"], "stopMin": x["StopMin"], "alarm": x.get("AlarmText")}
                        for x in all_m if int(x.get("Status") or 0) != 1
                    ][:10],
                },
                "latest_shift": {
                    "shiftDate": latest_key[0] if latest_key else None,
                    "shiftId": latest_key[1] if latest_key else None,
                    "shiftName": cur_sm[0].get("ShiftName") if cur_sm else None,
                    "totalShots": sum(int(x.get("Shots") or 0) for x in cur_sm),
                    "totalParts": sum(int(x.get("TotalParts") or 0) for x in cur_sm),
                    "rejectParts": sum(int(x.get("RejectParts") or 0) for x in cur_sm),
                    "machineCount": len(cur_sm),
                },
                "recent_downtime_24h": [
                    {
                        "machine": d["MachineCode"],
                        "stopMin": d["StopMin"],
                        "reason": d.get("ReasonCode"),
                        "isPlanned": d.get("IsPlanned"),
                        "workflow": d.get("WorkflowStatus"),
                        "note": d.get("Note"),
                    }
                    for d in dt24
                ],
                "critical_alarms_24h": [
                    {
                        "machine": a["MachineCode"],
                        "category": a["AlarmCategory"],
                        "message": a["AlarmMessage"],
                        "count": a["OccurrenceCount"],
                        "active": a["ActiveCount"],
                    }
                    for a in crit_alarms
                ],
                "active_escalations": [
                    {
                        "machine": x["MachineCode"],
                        "kind": x["EscKind"],
                        "level": x["EscLevel"],
                        "stopMin": x["StopMin"],
                        "reason": x.get("ReasonCode"),
                        "workflow": x.get("WorkflowStatus"),
                        "detailMissing": x.get("DetailMissing"),
                    }
                    for x in active_escs
                ],
            }

        system_prompt = "\n\n---\n\n".join(
            p for p in [live_policy, extra_instr, "## MEMORY.md (Ngữ cảnh sống)\n" + memory_md, "## INDEX.md\n" + index_md] if p.strip()
        )
        user_payload = {
            "now": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
            "batch_count": len(events),
            "events": [
                {
                    "EventId": e["EventId"],
                    "Source": e["Source"],
                    "EventType": e["EventType"],
                    "MachineCode": e.get("MachineCode"),
                    "RefTaskId": e.get("RefTaskId"),
                    "ActorName": e.get("ActorName"),
                    "ActorRole": e.get("ActorRole"),
                    "CreatedAt": e.get("CreatedAt"),
                    "Payload": json.loads(e.get("PayloadJson") or "{}"),
                }
                for e in events
            ],
            "machine_snapshot": machine_snap,
            "handover_sql_bundle": handover_bundle,
            "open_tasks": open_tasks,
            "machine_wiki": machine_wiki[:4000] if machine_wiki else None,
            "ref_task_content": task_md[:4000] if task_md else None,
        }
        extra_hint = (
            "Số liệu SQL ca hiện tại đã được nạp sẵn đầy đủ trong `handover_sql_bundle`; "
            "KHÔNG cần gọi lại `sql_read_query` trừ khi thật sự cần tra thêm 1 máy cụ thể. "
            "Hãy gọi ngay `publish_outbox(kind='SHIFT_HANDOVER', ...)` với đủ `title`, `body_md` và `kakao_text` gọn dễ đọc.\n"
            if is_handover
            else ""
        )
        user_prompt = (
            "Hãy xử lý gói sự kiện MES sau theo đúng chỉ thị và gọi các tool cần thiết.\n"
            + extra_hint
            + "```json\n" + json.dumps(user_payload, ensure_ascii=False, indent=2) + "\n```"
        )

        # 4. Chạy Tool Loop
        executor = LiveToolExecutor(self.db, self.mem, int(self.cfg.get("outbox_cooldown_min", 60)), self.log)
        res = self.llm.run_tool_loop(
            tier=tier,
            system_prompt=system_prompt,
            user_prompt=user_prompt,
            tools=LIVE_TOOL_SPECS,
            executor=executor.execute,
            max_turns=max_turns,
            mock_context={"events": events, "open_tasks": open_tasks},
        )

        # 4b. Khi nhận AGENT_FEEDBACK: tự dọn thẻ ALERT cũ đang NEW của máy/task tương ứng để tab Cảnh báo luôn gọn
        if ev_type == "AGENT_FEEDBACK":
            try:
                dismissed = self.db.dismiss_outbox_for_feedback(mc, ref_task)
                if dismissed:
                    self.log.info("Đã tự động đóng %d thẻ cảnh báo cũ sau AGENT_FEEDBACK (mc=%s, task=%s).", dismissed, mc, ref_task)
            except Exception as exc:
                self.log.warning("Không đóng được thẻ cảnh báo cũ sau AGENT_FEEDBACK: %s", exc)

        # 5. Tự động ghi Transcript bất biến ở tầng hạ tầng (không phụ thuộc LLM có nhớ gọi hay không)
        self.mem.append_transcript(
            {
                "event_ids": [e["EventId"] for e in events],
                "event_type": ev_type,
                "machine_code": mc,
                "provider": res.get("provider"),
                "model": res.get("model"),
                "in_tokens": res.get("in_tokens", 0),
                "out_tokens": res.get("out_tokens", 0),
                "tools_called": executor.actions_log,
                "summary": (res.get("summary") or "")[:600],
            }
        )
        self.log.info(
            "Xong %s (Events=%s, model=%s, tools=%d, tok=%d/%d).",
            ev_type,
            [e["EventId"] for e in events],
            res.get("model"),
            len(executor.actions_log),
            res.get("in_tokens", 0),
            res.get("out_tokens", 0),
        )
        return "DONE"
