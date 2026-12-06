# -*- coding: utf-8 -*-
"""
Bộ lọc 0-token trước khi gọi LLM:
- Nếu toàn bộ batch sự kiện DOWNTIME_SUBMIT thuộc nhóm có kế hoạch (KHONGKH, BAOTRI, KHUONKH, NHANSU)
  và không có ghi chú/trạng thái kỹ thuật bất thường -> code thuần tự ghi 1 dòng vào transcripts/
  và đánh SKIPPED (tốn 0 token LLM).
"""
from __future__ import annotations

import json
import re
from typing import Any

PLANNED_CODES = {"KHONGKH", "BAOTRI", "KHUONKH", "NHANSU"}
ABNORMAL_HINT_RE = re.compile(
    r"(hỏng|lỗi|rò|kẹt|cháy|bavia|sửa|gấp|khẩn|robot|cảm biến|mất tín hiệu|nguy hiểm|cảnh báo)",
    re.IGNORECASE,
)


def should_skip_llm(events: list[dict[str, Any]]) -> tuple[bool, str]:
    if not events:
        return True, "empty_batch"
    for ev in events:
        if ev.get("EventType") != "DOWNTIME_SUBMIT":
            return False, ""
        try:
            pl = json.loads(ev.get("PayloadJson") or "{}")
        except Exception:
            return False, ""
        code = str(pl.get("reason") or "").upper()
        is_planned = bool(pl.get("isPlanned")) or code in PLANNED_CODES
        wf = str(pl.get("workflowStatus") or "").upper()
        l2 = pl.get("reasonL2") or []
        note = str(pl.get("note") or "").strip()

        if not is_planned:
            return False, ""
        if wf in ("REPORTED_TECH", "WAITING_REPAIR", "WAITING_QC", "WAITING_PARTS"):
            return False, ""
        if l2:
            return False, ""
        if note and ABNORMAL_HINT_RE.search(note):
            return False, ""
    return True, "planned_routine_downtime"
