# -*- coding: utf-8 -*-
"""Quản lý Outbox alerts, follow-up timers, task snapshots và self-issue cho MesAgent."""
from __future__ import annotations

import json
from datetime import date, datetime, timedelta
from typing import Any

import pyodbc

from .db_queries import _json_val, _rows_to_dicts


class OutboxDbMixin:
    # ------------------------------------------------------------------ One-shot Timers & Outbox Alerts
    @staticmethod
    def _escape_like_prefix(prefix: str) -> str:
        return (
            prefix.replace("\\", "\\\\")
            .replace("%", "\\%")
            .replace("_", "\\_")
            .replace("[", "\\[")
        )

    def last_outbox_created_at(
        self, machine_code: str, dedup_prefix: str, hours: int = 24
    ) -> datetime | None:
        """Lấy thời điểm CreatedAt mới nhất của ALERT theo tiền tố DedupKey trong `hours` giờ gần nhất (mọi Status)."""
        if not machine_code or not dedup_prefix:
            return None
        like_pat = f"{self._escape_like_prefix(dedup_prefix)}%"
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                r"SELECT MAX(CreatedAt) FROM dbo.AgentOutbox "
                r"WHERE Kind = 'ALERT' AND MachineCode = ? "
                r"AND DedupKey LIKE ? ESCAPE '\' "
                r"AND CreatedAt >= DATEADD(hour, -?, SYSDATETIME())",
                (machine_code, like_pat, max(1, int(hours))),
            )
            row = cur.fetchone()
            if not row or row[0] is None:
                return None
            val = row[0]
            if isinstance(val, datetime):
                return val.replace(tzinfo=None) if val.tzinfo else val
            return datetime.fromisoformat(str(val).strip().replace("T", " ")[:19])

    def has_recent_alert_for_machine(
        self, machine_code: str, cooldown_min: int = 120, dedup_prefix: str | None = None
    ) -> bool:
        """Kiểm tra trong cooldown_min phút qua đã có thẻ ALERT đang mở (NEW/ACK) cho máy này (hoặc cùng loại dedup_prefix) chưa."""
        if not machine_code:
            return False
        with self.connect() as cn:
            cur = cn.cursor()
            sql = (
                "SELECT TOP (1) OutboxId FROM dbo.AgentOutbox "
                "WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND MachineCode = ? "
                "AND CreatedAt >= DATEADD(minute, -?, SYSDATETIME())"
            )
            params: list[Any] = [machine_code, max(5, int(cooldown_min))]
            if dedup_prefix:
                sql += r" AND DedupKey LIKE ? ESCAPE '\'"
                params.append(f"{self._escape_like_prefix(dedup_prefix)}%")
            cur.execute(sql, tuple(params))
            return cur.fetchone() is not None

    def get_open_alert_for_machine(self, machine_code: str, hours: int = 12) -> dict[str, Any] | None:
        """Tìm 1 thẻ ALERT đang mở (NEW/ACK) trong `hours` giờ gần nhất của máy này."""
        if not machine_code:
            return None
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT TOP (1) OutboxId, Severity, Status, Title, BodyMd, DedupKey "
                "FROM dbo.AgentOutbox "
                "WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND MachineCode = ? "
                "AND CreatedAt >= DATEADD(hour, -?, SYSDATETIME()) "
                "ORDER BY OutboxId DESC",
                (machine_code, max(1, int(hours))),
            )
            row = cur.fetchone()
            if not row:
                return None
            return {
                "OutboxId": int(row[0]),
                "Severity": str(row[1] or "INFO"),
                "Status": str(row[2] or "NEW"),
                "Title": str(row[3] or ""),
                "BodyMd": str(row[4] or ""),
                "DedupKey": str(row[5] or ""),
            }

    def update_alert_body(self, outbox_id: int, body_md: str) -> None:
        """Cập nhật BodyMd + UpdatedAt cho ALERT mở (không tạo mới, không đổi trạng thái/push)."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentOutbox SET BodyMd = ?, UpdatedAt = SYSDATETIME() WHERE OutboxId = ?",
                (body_md, int(outbox_id)),
            )
            cn.commit()

    def merge_open_alert_by_group(
        self,
        machine_code: str,
        ev_group: str,
        title: str,
        body_md: str,
        severity: str,
        hours: int = 12,
        kakao_text: str | None = None,
        dedup_exact: str | None = None,
    ) -> dict[str, Any] | None:
        """Tìm ALERT mở (NEW/ACK trong 12h) cùng máy theo DedupKey chính xác hoặc nhóm <EVTYPE>|...; nếu có thì gộp và cập nhật."""
        if not machine_code or not ev_group:
            return None
        sev_rank = {"INFO": 0, "WARN": 1, "HIGH": 2}
        new_sev = severity.upper() if severity.upper() in sev_rank else "INFO"
        dedup_cond = "DedupKey = ?" if dedup_exact else r"DedupKey LIKE ? ESCAPE '\'"
        dedup_param = dedup_exact if dedup_exact else self._escape_like_prefix(f"{ev_group}|") + "%"
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                r"SELECT TOP (1) OutboxId, Severity, Status "
                r"FROM dbo.AgentOutbox "
                r"WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND MachineCode = ? "
                r"AND CreatedAt >= DATEADD(hour, -?, SYSDATETIME()) "
                f"AND {dedup_cond} "
                r"ORDER BY OutboxId DESC",
                (machine_code, max(1, int(hours)), dedup_param),
            )
            row = cur.fetchone()
            if not row:
                return None
            oid = int(row[0])
            old_sev = str(row[1] or "INFO").upper()
            old_status = str(row[2] or "NEW").upper()
            merged_sev = new_sev if sev_rank[new_sev] >= sev_rank.get(old_sev, 0) else old_sev
            escalated_to_high = old_sev != "HIGH" and merged_sev == "HIGH"
            new_status = "NEW" if escalated_to_high else old_status
            cur.execute(
                "UPDATE dbo.AgentOutbox "
                "SET Title = ?, BodyMd = ?, KakaoText = ?, Severity = ?, Status = ?, UpdatedAt = SYSDATETIME() "
                "WHERE OutboxId = ?",
                (title[:160], body_md, kakao_text, merged_sev, new_status, oid),
            )
            cn.commit()
            return {
                "outbox_id": oid,
                "old_severity": old_sev,
                "severity": merged_sev,
                "escalated_to_high": escalated_to_high,
            }

    def get_outbox_meta(self, outbox_id: int) -> dict[str, Any] | None:
        """Lấy metadata ngắn của 1 bản ghi AgentOutbox phục vụ phân loại AGENT_FEEDBACK."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT TOP (1) OutboxId, Kind, Severity, MachineCode, DedupKey, Title "
                "FROM dbo.AgentOutbox WHERE OutboxId = ?",
                (int(outbox_id),),
            )
            row = cur.fetchone()
            if not row:
                return None
            return {
                "OutboxId": int(row[0]),
                "Kind": str(row[1] or ""),
                "Severity": str(row[2] or ""),
                "MachineCode": str(row[3] or "") or None,
                "DedupKey": str(row[4] or "") or None,
                "Title": str(row[5] or ""),
            }

    def count_recent_followups(self, machine_code: str | None, ref_task_id: str | None) -> int:
        """Đếm số lần follow-up đã tạo trong 24h gần nhất theo RefTaskId (hoặc theo MachineCode)."""
        if not ref_task_id and not machine_code:
            return 0
        with self.connect() as cn:
            cur = cn.cursor()
            if ref_task_id:
                cur.execute(
                    "SELECT COUNT(*) FROM dbo.AgentTimer WHERE RefTaskId = ? AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME())",
                    (ref_task_id,),
                )
            else:
                cur.execute(
                    "SELECT COUNT(*) FROM dbo.AgentTimer WHERE MachineCode = ? AND RefTaskId IS NULL AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME())",
                    (machine_code,),
                )
            return int(cur.fetchone()[0])

    def schedule_followup(
        self,
        delay_min: int,
        machine_code: str | None,
        ref_task_id: str | None,
        reason: str,
        max_per_task: int = 3,
    ) -> dict[str, Any]:
        delay = max(30, min(240, int(delay_min)))
        with self.connect() as cn:
            cur = cn.cursor()
            if ref_task_id:
                cur.execute(
                    "SELECT COUNT(*) FROM dbo.AgentTimer WHERE RefTaskId = ? AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME())",
                    (ref_task_id,),
                )
                cnt = int(cur.fetchone()[0])
                if cnt >= max_per_task:
                    return {"scheduled": False, "reason": f"Đã đạt giới hạn {max_per_task} lần hẹn kiểm tra cho task {ref_task_id}"}
            elif machine_code:
                cur.execute(
                    "SELECT COUNT(*) FROM dbo.AgentTimer WHERE MachineCode = ? AND RefTaskId IS NULL AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME())",
                    (machine_code,),
                )
                cnt = int(cur.fetchone()[0])
                if cnt >= max_per_task:
                    return {"scheduled": False, "reason": f"Đã đạt giới hạn {max_per_task} lần hẹn kiểm tra cho máy {machine_code}"}
            dedup = f"FU:{ref_task_id or machine_code or 'ALL'}"
            cur.execute(
                "SELECT TOP (1) TimerId FROM dbo.AgentTimer WHERE Status = 'SCHEDULED' AND DedupKey = ?",
                (dedup,),
            )
            if cur.fetchone() is not None:
                return {"scheduled": False, "reason": "Đã có lịch hẹn kiểm tra đang chờ cho mục này"}
            payload = {"reason": reason, "machineCode": machine_code, "refTaskId": ref_task_id, "delayMin": delay}
            cur.execute(
                "INSERT INTO dbo.AgentTimer (TimerKind, EventType, MachineCode, RefTaskId, DedupKey, PayloadJson, FireAt) "
                "OUTPUT INSERTED.TimerId, INSERTED.FireAt "
                "VALUES ('ONESHOT', 'FOLLOWUP_CHECK', ?, ?, ?, ?, DATEADD(minute, ?, SYSDATETIME()))",
                (machine_code, ref_task_id, dedup, json.dumps(payload, ensure_ascii=False), delay),
            )
            row = cur.fetchone()
            cn.commit()
            return {"scheduled": True, "timerId": int(row[0]), "fireAt": _json_val(row[1])}

    def fire_due_timers(self) -> int:
        fired = 0
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentTimer SET Status = 'FIRED', FiredAt = SYSDATETIME() "
                "OUTPUT INSERTED.TimerId, INSERTED.EventType, INSERTED.MachineCode, INSERTED.RefTaskId, INSERTED.PayloadJson "
                "WHERE Status = 'SCHEDULED' AND FireAt <= SYSDATETIME()"
            )
            due = _rows_to_dicts(cur)
            for t in due:
                cur.execute(
                    "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, RefTaskId, DedupKey, ActorName, ActorRole, PayloadJson) "
                    "VALUES ('TIMER', ?, ?, ?, ?, 'TIMER', 'SYSTEM', ?)",
                    (
                        t["EventType"],
                        t["MachineCode"],
                        t["RefTaskId"],
                        f"TIMER:{t['TimerId']}",
                        t["PayloadJson"],
                    ),
                )
                fired += 1
            cn.commit()
        return fired

    # ------------------------------------------------------------------ Outbox
    def publish_outbox(
        self,
        kind: str,
        severity: str,
        title: str,
        body_md: str,
        kakao_text: str | None = None,
        dedup_key: str | None = None,
        machine_code: str | None = None,
        ref_task_id: str | None = None,
        shift_date: str | None = None,
        shift_id: int | None = None,
    ) -> int:
        k = kind.upper()
        sev = severity.upper() if severity.upper() in ("INFO", "WARN", "HIGH") else "INFO"
        with self.connect() as cn:
            cur = cn.cursor()
            if k == "TASK_SNAPSHOT" and ref_task_id:
                cur.execute(
                    "SELECT TOP (1) OutboxId FROM dbo.AgentOutbox WHERE Kind = 'TASK_SNAPSHOT' AND RefTaskId = ? ORDER BY OutboxId DESC",
                    (ref_task_id,),
                )
                ex = cur.fetchone()
                if ex is not None:
                    oid = int(ex[0])
                    cur.execute(
                        "UPDATE dbo.AgentOutbox SET Severity = ?, MachineCode = ?, Title = ?, BodyMd = ?, "
                        "UpdatedAt = SYSDATETIME() "
                        "WHERE OutboxId = ?",
                        (sev, machine_code, title[:160], body_md, oid),
                    )
                    cn.commit()
                    return oid
            if k == "SHIFT_HANDOVER":
                cur.execute(
                    "UPDATE dbo.AgentOutbox SET Status = 'DISMISSED', UpdatedAt = SYSDATETIME() "
                    "WHERE Kind = 'SHIFT_HANDOVER' AND Status = 'NEW'"
                )
            elif k == "ALERT" and machine_code and dedup_key and "|" in dedup_key:
                ev_prefix = dedup_key.split("|", 1)[0].strip().upper()
                if ev_prefix in ("PARAM_DIFF", "MICRO_STOP_CLUSTER", "PARAM_CHURN"):
                    cur.execute(
                        "UPDATE dbo.AgentOutbox "
                        "SET Status = 'RESOLVED', UpdatedAt = SYSDATETIME(), "
                        "    BodyMd = BodyMd + CHAR(10) + CHAR(10) + N'*(Đã tự đóng khi có cảnh báo mới cùng loại)*' "
                        "WHERE Kind = 'ALERT' AND Status IN ('NEW', 'ACK') "
                        "AND MachineCode = ? AND DedupKey LIKE ? ESCAPE '\\'",
                        (machine_code, f"{self._escape_like_prefix(ev_prefix + '|')}%"),
                    )
            cur.execute(
                "INSERT INTO dbo.AgentOutbox "
                "(Kind, Severity, MachineCode, RefTaskId, DedupKey, ShiftDate, ShiftId, Title, BodyMd, KakaoText) "
                "OUTPUT INSERTED.OutboxId VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                (k, sev, machine_code, ref_task_id, dedup_key, shift_date, shift_id, title[:160], body_md, kakao_text),
            )
            oid = int(cur.fetchone()[0])
            cn.commit()
            return oid

    def resolve_followup_alerts(self, machine_code: str) -> int:
        """Đóng (RESOLVED) các ALERT đang mở (NEW/ACK) của máy do follow-up tạo/cập nhật."""
        if not machine_code:
            return 0
        p1 = self._escape_like_prefix("STOP_ESCALATION|FOLLOWUP:") + "%"
        p2 = self._escape_like_prefix("FOLLOWUP:") + "%"
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                r"UPDATE dbo.AgentOutbox "
                r"SET Status = 'RESOLVED', UpdatedAt = SYSDATETIME() "
                r"WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND MachineCode = ? "
                r"AND (DedupKey LIKE ? ESCAPE '\' OR DedupKey LIKE ? ESCAPE '\')",
                (machine_code, p1, p2),
            )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def resolve_task_snapshot(self, ref_task_id: str) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentOutbox SET Status = 'RESOLVED', UpdatedAt = SYSDATETIME() "
                "WHERE Kind = 'TASK_SNAPSHOT' AND RefTaskId = ? AND Status <> 'RESOLVED'",
                (ref_task_id,),
            )
            cn.commit()

    def open_task_snapshots(self) -> list[dict[str, Any]]:
        """Lấy các TASK_SNAPSHOT đang mở (không RESOLVED/DISMISSED) có mã máy."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT OutboxId, RefTaskId, MachineCode, Title, CreatedAt, UpdatedAt "
                "FROM dbo.AgentOutbox "
                "WHERE Kind = 'TASK_SNAPSHOT' AND Status NOT IN ('RESOLVED','DISMISSED') AND MachineCode IS NOT NULL"
            )
            return _rows_to_dicts(cur)

    def resolve_task_snapshot_by_id(self, outbox_id: int) -> int:
        """Đóng (RESOLVED) một TASK_SNAPSHOT đang mở theo OutboxId."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentOutbox SET Status = 'RESOLVED', UpdatedAt = SYSDATETIME() "
                "WHERE OutboxId = ? AND Kind = 'TASK_SNAPSHOT' AND Status NOT IN ('RESOLVED','DISMISSED')",
                (int(outbox_id),),
            )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def open_alerts(self) -> list[dict[str, Any]]:
        """Lấy danh sách ALERT đang mở (NEW/ACK)."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT OutboxId, MachineCode, DedupKey, Title, CreatedAt, UpdatedAt "
                "FROM dbo.AgentOutbox "
                "WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK')"
            )
            return _rows_to_dicts(cur)

    def resolve_alert(self, outbox_id: int, note: str = "") -> int:
        """Đóng (RESOLVED) một thẻ ALERT đang mở theo OutboxId."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentOutbox SET Status = 'RESOLVED', UpdatedAt = SYSDATETIME() "
                "WHERE OutboxId = ? AND Status IN ('NEW','ACK')",
                (int(outbox_id),),
            )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def dismiss_outbox_for_feedback(self, outbox_id: int | None, ref_task_id: str | None) -> int:
        """Đóng (DISMISSED) đúng thẻ ALERT khi admin gửi Sửa sai AI theo OutboxId hoặc RefTaskId."""
        oid = int(outbox_id) if outbox_id else None
        tid = (ref_task_id or "").strip() or None
        if not oid and not tid:
            return 0
        with self.connect() as cn:
            cur = cn.cursor()
            if oid:
                cur.execute(
                    "UPDATE dbo.AgentOutbox SET Status = 'DISMISSED', UpdatedAt = SYSDATETIME() "
                    "WHERE OutboxId = ? AND Kind = 'ALERT' AND Status IN ('NEW','ACK')",
                    (oid,),
                )
            elif tid:
                cur.execute(
                    "UPDATE dbo.AgentOutbox SET Status = 'DISMISSED', UpdatedAt = SYSDATETIME() "
                    "WHERE Kind = 'ALERT' AND Status = 'NEW' AND RefTaskId = ?",
                    (tid,),
                )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def dismiss_outbox_duplicate(self, outbox_id: int) -> int:
        """Tự đóng (DISMISSED) một thẻ ALERT trùng lặp còn trạng thái NEW."""
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentOutbox "
                "SET Status = 'DISMISSED', AckBy = N'agent-tukiem', AckAt = SYSDATETIME(), UpdatedAt = SYSDATETIME() "
                "WHERE OutboxId = ? AND Status = 'NEW'",
                (int(outbox_id),),
            )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def report_self_issue(
        self,
        signature: str,
        kind: str,
        title: str,
        detail: str,
        evidence: str,
    ) -> tuple[int, bool]:
        """Gọi dbo.usp_AgentReportIssue ghi/cộng dồn hồ sơ lỗi tự kiểm theo Signature."""
        sig = (signature or "").strip()[:200]
        k = (kind or "logic").strip()[:20]
        ttl = (title or "").strip()[:190]
        dtl = (detail or "").strip()[:2000]
        evd = (evidence or "")[:60000]
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SET NOCOUNT ON; "
                "DECLARE @Id int, @IsNew bit; "
                "EXEC dbo.usp_AgentReportIssue ?, ?, ?, ?, ?, @Id OUTPUT, @IsNew OUTPUT; "
                "SELECT @Id, @IsNew;",
                (sig, k, ttl, dtl, evd),
            )
            row = cur.fetchone()
            cn.commit()
            if not row or row[0] is None:
                raise RuntimeError("usp_AgentReportIssue không trả về @Id")
            return int(row[0]), bool(row[1])

    def get_self_issue_done_at(self, signature: str) -> datetime | None:
        """Lấy thời điểm DoneAt gần nhất của hồ sơ lỗi tự kiểm đã đóng (DaSua/DaCai)."""
        sig = (signature or "").strip()[:200]
        if not sig:
            return None
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT MAX(DoneAt) FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature = ? "
                "AND Status IN (N'DaSua', N'DaCai') AND DoneAt IS NOT NULL",
                (sig,),
            )
            row = cur.fetchone()
        val = row[0] if row else None
        if isinstance(val, datetime):
            return val.replace(tzinfo=None) if val.tzinfo else val
        return None

    def read_outbox_history(
        self,
        machine_code: str | None = None,
        days: int = 7,
        kind: str | None = None,
        limit: int = 50,
    ) -> list[dict[str, Any]]:
        """Tra lịch sử AgentOutbox (không trả AckBy)."""
        try:
            d = max(1, min(31, int(days if days is not None else 7)))
        except (TypeError, ValueError):
            d = 7
        try:
            lim = max(1, min(200, int(limit if limit is not None else 50)))
        except (TypeError, ValueError):
            lim = 50
        clauses = ["CreatedAt >= DATEADD(day, -?, SYSDATETIME())"]
        args: list[Any] = [d]
        mc = (machine_code or "").strip()
        if mc:
            clauses.append("MachineCode = ?")
            args.append(mc)
        kd = (kind or "").strip().upper()
        if kd:
            clauses.append("Kind = ?")
            args.append(kd)
        where_sql = " AND ".join(clauses)
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"SELECT TOP ({lim}) OutboxId, Kind, Severity, MachineCode, Title, Status, CreatedAt, AckAt "
                f"FROM dbo.AgentOutbox WHERE {where_sql} "
                f"ORDER BY CreatedAt DESC, OutboxId DESC",
                tuple(args),
            )
            return _rows_to_dicts(cur)

    # ------------------------------------------------------------------ Whitelisted Read-Only Queries
    def outbox_exists(self, dedup_key: str, hours: int = 24) -> bool:
        """Đã có AgentOutbox cùng DedupKey trong `hours` giờ gần nhất chưa."""
        with self.connect() as cn:
            row = cn.cursor().execute(
                "SELECT TOP (1) 1 FROM dbo.AgentOutbox WHERE DedupKey = ? AND CreatedAt >= DATEADD(hour, -?, SYSDATETIME())",
                (dedup_key, int(hours)),
            ).fetchone()
            return row is not None

    def outbox_closed_recently(self, dedup_key: str, minutes: int) -> bool:
        """Kiểm tra có AgentOutbox cùng DedupKey vừa được đóng/bỏ qua trong `minutes` phút qua."""
        if not dedup_key or int(minutes) <= 0:
            return False
        with self.connect() as cn:
            row = cn.cursor().execute(
                "SELECT TOP (1) 1 FROM dbo.AgentOutbox "
                "WHERE DedupKey = ? AND Status IN ('RESOLVED','DISMISSED') "
                "AND UpdatedAt >= DATEADD(minute, -?, SYSDATETIME())",
                (dedup_key, int(minutes)),
            ).fetchone()
            return row is not None

