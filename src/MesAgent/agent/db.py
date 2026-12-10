# -*- coding: utf-8 -*-
"""
Lớp truy cập SQL Server an toàn cho Always-on MES Agent:
- Chỉ kết nối bằng mes_agent_ro (hoặc Trusted Connection khi chạy thử MES_THU).
- Khóa độc quyền sp_getapplock 'MesAgentWorker' (Single-worker serialization).
- Lease + Crash recovery trên dbo.AgentEventInbox.
- Whitelist cứng 6 truy vấn đọc từ dbo.vw_Agent* (không nhận SQL tự do).
"""
from __future__ import annotations

import json
from datetime import date, datetime, timedelta
from decimal import Decimal
from typing import Any

import pyodbc

from .config import get_secret_env


def _json_val(v: Any) -> Any:
    if isinstance(v, (datetime, date)):
        return v.strftime("%Y-%m-%d %H:%M:%S") if isinstance(v, datetime) else v.strftime("%Y-%m-%d")
    if isinstance(v, Decimal):
        return float(v)
    return v


# Truy vấn nhiều ngày (chỉ SELECT, tham số hóa) dùng cho bản tóm tắt ngày + Dreaming sâu.
MULTIDAY_QUERIES: tuple[str, ...] = (
    "kpi_machine_day", "downtime_machine_day", "alarm_machine_day",
    "reject_mold_day", "param_change_day", "mold_machine_day",
)
MULTIDAY_TIMEOUT_SEC = 60
_MULTIDAY_DEFAULT_LIMIT = {
    "kpi_machine_day": 2000, "downtime_machine_day": 3000, "alarm_machine_day": 2000,
    "reject_mold_day": 3000, "param_change_day": 3000, "mold_machine_day": 3000,
}


def _rows_to_dicts(cur: pyodbc.Cursor) -> list[dict[str, Any]]:
    cols = [d[0] for d in cur.description] if cur.description else []
    out: list[dict[str, Any]] = []
    for r in cur.fetchall():
        out.append({cols[i]: _json_val(r[i]) for i in range(len(cols))})
    return out


class AgentDb:
    def __init__(self, sql_cfg: dict[str, Any]):
        self.cfg = sql_cfg
        self._lock_conn: pyodbc.Connection | None = None

    def _conn_str(self) -> str:
        s = self.cfg
        parts = [
            f"DRIVER={{{s['driver']}}}",
            f"SERVER={s['server']}",
            f"DATABASE={s['database']}",
            f"Encrypt={s.get('encrypt', 'yes')}",
            f"TrustServerCertificate={s.get('trust_server_certificate', 'yes')}",
        ]
        if s.get("trusted_connection"):
            parts.append("Trusted_Connection=yes")
        else:
            pwd = get_secret_env(s.get("password_env", "MES_AGENT_SQL_PASSWORD"))
            parts.append(f"UID={s['username']}")
            parts.append(f"PWD={pwd}")
        return ";".join(parts)

    def connect(self) -> pyodbc.Connection:
        return pyodbc.connect(self._conn_str(), timeout=int(self.cfg.get("timeout_sec", 15)))

    # ------------------------------------------------------------------ Single-worker lock
    def acquire_worker_lock(self, resource: str = "MesAgentWorker") -> bool:
        if self._lock_conn is None:
            self._lock_conn = self.connect()
            self._lock_conn.autocommit = True
        cur = self._lock_conn.cursor()
        cur.execute(
            "DECLARE @rc int; EXEC @rc = sp_getapplock @Resource=?, @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=0; SELECT @rc;",
            (resource,),
        )
        rc = cur.fetchone()[0]
        return rc >= 0

    def release_worker_lock(self, resource: str = "MesAgentWorker") -> None:
        if self._lock_conn is not None:
            try:
                cur = self._lock_conn.cursor()
                cur.execute("EXEC sp_releaseapplock @Resource=?, @LockOwner='Session';", (resource,))
            except Exception:
                pass
            try:
                self._lock_conn.close()
            except Exception:
                pass
            self._lock_conn = None

    def ensure_worker_lock(self, resource: str = "MesAgentWorker") -> str:
        """Kiểm tra phiên khóa sp_getapplock còn sống; nếu mất (SQL restart) thì đóng và lấy lại."""
        if self._lock_conn is not None:
            try:
                cur = self._lock_conn.cursor()
                cur.execute("SELECT APPLOCK_MODE('public', ?, 'Session')", (resource,))
                row = cur.fetchone()
                if row is not None and row[0] == "Exclusive":
                    return "OK"
            except Exception:
                pass
            self.release_worker_lock(resource)
        try:
            if self.acquire_worker_lock(resource):
                return "REACQUIRED"
            self.release_worker_lock(resource)
            return "CONFLICT"
        except Exception:
            self.release_worker_lock(resource)
            raise

    # ------------------------------------------------------------------ Inbox & Crash Recovery
    def reclaim_stale_leases(self, max_retries: int = 3) -> tuple[int, int]:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentEventInbox "
                "SET Status = CASE WHEN RetryCount + 1 >= ? THEN 'ERROR' ELSE 'PENDING' END, "
                "    RetryCount = RetryCount + 1, LockedBy = NULL, LockedUntil = NULL, "
                "    ErrorText = ISNULL(ErrorText, N'Hết hạn lease (worker ngắt đột ngột)') "
                "WHERE Status = 'PROCESSING' AND LockedUntil IS NOT NULL AND LockedUntil < SYSDATETIME()",
                (max_retries,),
            )
            reclaimed = cur.rowcount
            cn.commit()
            return reclaimed, 0

    def extend_lease(self, event_ids: list[int], lease_sec: int = 300) -> None:
        if not event_ids:
            return
        placeholders = ",".join("?" for _ in event_ids)
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET LockedUntil = DATEADD(second, ?, SYSDATETIME()) "
                f"WHERE Status = 'PROCESSING' AND EventId IN ({placeholders})",
                [max(30, int(lease_sec)), *event_ids],
            )
            cn.commit()

    def requeue_budget_errors(self) -> tuple[int, int]:
        """Đưa sự kiện ERROR do hết ngân sách trong 24h qua về PENDING (trừ quá hạn -> SKIPPED)."""
        budget_cond = (
            "Status = 'ERROR' "
            "AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME()) "
            "AND ErrorText LIKE N'%Đã chạm trần ngân sách token ngày%'"
        )
        expired_cond = (
            "((EventType = 'SHIFT_HANDOVER' AND CreatedAt < DATEADD(hour, -6, SYSDATETIME())) "
            "OR (EventType = 'FOLLOWUP_CHECK' AND CreatedAt < DATEADD(hour, -2, SYSDATETIME())))"
        )
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET Status = 'SKIPPED', ProcessedAt = SYSDATETIME(), LockedBy = NULL, LockedUntil = NULL "
                f"WHERE {budget_cond} AND {expired_cond}"
            )
            skipped = int(cur.rowcount or 0)
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET Status = 'PENDING', RetryCount = 0, LockedBy = NULL, LockedUntil = NULL, ErrorText = NULL "
                f"WHERE {budget_cond} AND NOT {expired_cond}"
            )
            requeued = int(cur.rowcount or 0)
            cn.commit()
            return requeued, skipped

    def enqueue_event(
        self,
        source: str,
        event_type: str,
        payload: dict[str, Any],
        machine_code: str | None = None,
        ref_task_id: str | None = None,
        dedup_key: str | None = None,
        dedup_window_min: int = 60,
        actor_name: str = "SYSTEM",
        actor_role: str = "SYSTEM",
    ) -> int | None:
        with self.connect() as cn:
            cur = cn.cursor()
            if dedup_key:
                cur.execute(
                    "SELECT TOP (1) EventId FROM dbo.AgentEventInbox "
                    "WHERE DedupKey = ? AND CreatedAt >= DATEADD(minute, -?, SYSDATETIME())",
                    (dedup_key, max(1, dedup_window_min)),
                )
                if cur.fetchone() is not None:
                    return None
            cur.execute(
                "INSERT INTO dbo.AgentEventInbox "
                "(Source, EventType, MachineCode, RefTaskId, DedupKey, ActorName, ActorRole, PayloadJson) "
                "OUTPUT INSERTED.EventId VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                (
                    source,
                    event_type,
                    machine_code,
                    ref_task_id,
                    dedup_key,
                    actor_name,
                    actor_role,
                    json.dumps(payload, ensure_ascii=False),
                ),
            )
            eid = int(cur.fetchone()[0])
            cn.commit()
            return eid

    def claim_next_batch(
        self,
        worker_id: str,
        debounce_sec: int = 45,
        lease_sec: int = 300,
        only_event_types: tuple[str, ...] | None = None,
    ) -> list[dict[str, Any]]:
        """Claim 1 sự kiện (hoặc 1 batch DOWNTIME_SUBMIT cùng máy đã qua ngưỡng debounce_sec)."""
        type_filter = ""
        params: list[Any] = [max(0, debounce_sec)]
        if only_event_types:
            ph = ",".join("?" for _ in only_event_types)
            type_filter = f" AND e.EventType IN ({ph})"
            params.extend(only_event_types)
        with self.connect() as cn:
            cur = cn.cursor()
            # Tìm sự kiện PENDING cũ nhất đủ điều kiện (DOWNTIME_SUBMIT chờ đủ debounce kể từ sự kiện mới nhất cùng máy)
            cur.execute(
                f"""
                SELECT TOP (1) e.EventId, e.EventType, e.MachineCode
                FROM dbo.AgentEventInbox e WITH (UPDLOCK, READPAST)
                WHERE e.Status = 'PENDING'{type_filter}
                  AND (
                      e.EventType <> 'DOWNTIME_SUBMIT'
                      OR e.MachineCode IS NULL
                      OR NOT EXISTS (
                          SELECT 1 FROM dbo.AgentEventInbox n
                          WHERE n.Status = 'PENDING'
                            AND n.EventType = 'DOWNTIME_SUBMIT'
                            AND n.MachineCode = e.MachineCode
                            AND n.CreatedAt > DATEADD(second, -?, SYSDATETIME())
                      )
                  )
                ORDER BY
                  CASE
                      WHEN e.EventType = 'SHIFT_HANDOVER' AND e.Source IN ('WEB_MES', 'WEB') THEN 0
                      WHEN e.EventType = 'SHIFT_HANDOVER' THEN 1
                      WHEN e.EventType = 'IO_OFFLINE' THEN 2
                      WHEN e.EventType = 'AGENT_FEEDBACK' THEN 3
                      ELSE 4
                  END,
                  e.CreatedAt ASC, e.EventId ASC
                """,
                tuple(params),
            )
            head = cur.fetchone()
            if not head:
                cn.commit()
                return []

            head_id, ev_type, m_code = int(head[0]), str(head[1]), head[2]
            if ev_type == "DOWNTIME_SUBMIT" and m_code:
                cur.execute(
                    """
                    UPDATE dbo.AgentEventInbox
                    SET Status = 'PROCESSING', LockedBy = ?, LockedUntil = DATEADD(second, ?, SYSDATETIME())
                    OUTPUT INSERTED.EventId, INSERTED.Source, INSERTED.EventType, INSERTED.MachineCode,
                           INSERTED.RefTaskId, INSERTED.DedupKey, INSERTED.ActorName, INSERTED.ActorRole,
                           INSERTED.PayloadJson, INSERTED.CreatedAt
                    WHERE Status = 'PENDING' AND EventType = 'DOWNTIME_SUBMIT' AND MachineCode = ?
                    """,
                    (worker_id, lease_sec, m_code),
                )
            else:
                cur.execute(
                    """
                    UPDATE dbo.AgentEventInbox
                    SET Status = 'PROCESSING', LockedBy = ?, LockedUntil = DATEADD(second, ?, SYSDATETIME())
                    OUTPUT INSERTED.EventId, INSERTED.Source, INSERTED.EventType, INSERTED.MachineCode,
                           INSERTED.RefTaskId, INSERTED.DedupKey, INSERTED.ActorName, INSERTED.ActorRole,
                           INSERTED.PayloadJson, INSERTED.CreatedAt
                    WHERE EventId = ? AND Status = 'PENDING'
                    """,
                    (worker_id, lease_sec, head_id),
                )
            rows = _rows_to_dicts(cur)
            cn.commit()
            rows.sort(key=lambda x: x["EventId"])
            return rows

    def finish_events(self, event_ids: list[int], status: str, error_text: str | None = None) -> None:
        if not event_ids:
            return
        placeholders = ",".join("?" for _ in event_ids)
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET Status = ?, ProcessedAt = SYSDATETIME(), LockedBy = NULL, LockedUntil = NULL, ErrorText = ? "
                f"WHERE EventId IN ({placeholders})",
                [status, (error_text[:400] if error_text else None), *event_ids],
            )
            cn.commit()

    def release_for_retry(self, event_ids: list[int], error_text: str, max_retries: int = 3) -> list[dict[str, Any]]:
        if not event_ids:
            return []
        placeholders = ",".join("?" for _ in event_ids)
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET Status = CASE WHEN RetryCount + 1 >= ? THEN 'ERROR' ELSE 'PENDING' END, "
                f"    RetryCount = RetryCount + 1, LockedBy = NULL, LockedUntil = NULL, ErrorText = ? "
                f"OUTPUT INSERTED.EventId, INSERTED.EventType, INSERTED.MachineCode, INSERTED.Status "
                f"WHERE EventId IN ({placeholders})",
                [max_retries, error_text[:400], *event_ids],
            )
            rows = _rows_to_dicts(cur)
            cn.commit()
            return [r for r in rows if str(r.get("Status") or "").upper() == "ERROR"]

    def release_without_penalty(self, event_ids: list[int], note_text: str) -> None:
        """Trả sự kiện về PENDING khi chạm trần token mà không tăng RetryCount / không chuyển thành ERROR."""
        if not event_ids:
            return
        placeholders = ",".join("?" for _ in event_ids)
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET Status = 'PENDING', LockedBy = NULL, LockedUntil = NULL, ErrorText = ? "
                f"WHERE EventId IN ({placeholders})",
                [note_text[:400], *event_ids],
            )
            cn.commit()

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
    ) -> dict[str, Any] | None:
        """Tìm ALERT mở (NEW/ACK trong 12h) cùng máy và cùng nhóm <EVTYPE>|...; nếu có thì gộp và cập nhật."""
        if not machine_code or not ev_group:
            return None
        sev_rank = {"INFO": 0, "WARN": 1, "HIGH": 2}
        new_sev = severity.upper() if severity.upper() in sev_rank else "INFO"
        like_pat = self._escape_like_prefix(f"{ev_group}|") + "%"
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                r"SELECT TOP (1) OutboxId, Severity, Status "
                r"FROM dbo.AgentOutbox "
                r"WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND MachineCode = ? "
                r"AND CreatedAt >= DATEADD(hour, -?, SYSDATETIME()) "
                r"AND DedupKey LIKE ? ESCAPE '\' "
                r"ORDER BY OutboxId DESC",
                (machine_code, max(1, int(hours)), like_pat),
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
                "SET Title = ?, BodyMd = ?, Severity = ?, Status = ?, UpdatedAt = SYSDATETIME() "
                "WHERE OutboxId = ?",
                (title[:160], body_md, merged_sev, new_status, oid),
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
                    "WHERE Kind = 'SHIFT_HANDOVER' AND Status = 'NEW' AND CreatedAt >= DATEADD(hour, -18, SYSDATETIME())"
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

    @staticmethod
    def _multiday_args(query_name: str, p: dict[str, Any]) -> tuple[int, str, int, int]:
        """Chuẩn hóa tham số chung: days 1..35, machine (rỗng = mọi máy), limit, day_start_min (mặc định 480 = 08:00 đầu ca ngày).
        days / limit / day_start_min đã ép int + kẹp khoảng nên nhúng thẳng vào câu lệnh (tránh lệch tham số giữa SELECT và GROUP BY)."""
        try:
            days = max(1, min(35, int(p.get("days", 7))))
        except (TypeError, ValueError):
            days = 7
        mc = str(p.get("machine") or p.get("machine_code") or "").strip()
        dflt = _MULTIDAY_DEFAULT_LIMIT.get(query_name, 2000)
        try:
            limit = max(1, min(10000, int(p.get("limit", dflt))))
        except (TypeError, ValueError):
            limit = dflt
        try:
            off = max(0, min(720, int(p.get("day_start_min", 480))))
        except (TypeError, ValueError):
            off = 480
        return days, mc, limit, off

    def _read_multiday(self, query_name: str, p: dict[str, Any]) -> list[dict[str, Any]]:
        """6 truy vấn theo ngày x máy. "Ngày" của sự kiện = ngày ca (lùi `day_start_min` phút) để khớp ShiftDate của OEE."""
        days, mc, limit, off = self._multiday_args(query_name, p)
        with self.connect() as cn:
            cn.timeout = MULTIDAY_TIMEOUT_SEC
            cur = cn.cursor()
            # mốc bắt đầu: day_start_min của ngày hiện tại lùi `days` ngày
            from_sql = f"DATEADD(minute, {off}, DATEADD(day, -{days}, CAST(CAST(SYSDATETIME() AS date) AS datetime2(0))))"
            mach_sql = " AND m.Code = ?" if mc else ""
            mach_args: tuple[Any, ...] = (mc,) if mc else ()

            if query_name == "kpi_machine_day":
                cur.execute(
                    f"SELECT TOP ({limit}) ShiftDate, MachineCode, MAX(Area) AS Area, "
                    "SUM(Shots) AS Shots, SUM(TotalParts) AS TotalParts, SUM(RejectParts) AS RejectParts, "
                    "SUM(PlannedSec) AS PlannedSec, SUM(RunSec) AS RunSec, SUM(AlarmSec) AS AlarmSec, SUM(OfflineSec) AS OfflineSec, "
                    "CAST(CASE WHEN SUM(CASE WHEN OEE IS NOT NULL THEN PlannedSec ELSE 0 END) > 0 "
                    "THEN SUM(CAST(OEE AS float) * PlannedSec) / SUM(CASE WHEN OEE IS NOT NULL THEN PlannedSec ELSE 0 END) "
                    "ELSE AVG(CAST(OEE AS float)) END AS decimal(6,4)) AS OEE "
                    "FROM dbo.vw_AgentOeeDaily "
                    f"WHERE ShiftDate >= DATEADD(day, -{days}, CAST(SYSDATETIME() AS date))"
                    + (" AND MachineCode = ?" if mc else "")
                    + " GROUP BY ShiftDate, MachineCode ORDER BY ShiftDate DESC, MachineCode",
                    mach_args,
                )
                return _rows_to_dicts(cur)

            day_expr = f"CAST(DATEADD(minute, -{off}, %s) AS date)"

            if query_name == "downtime_machine_day":
                reason_expr = "CASE WHEN r.Name IS NOT NULL THEN r.Name WHEN x.Status = 0 THEN N'Mất kết nối' ELSE N'Chưa khai' END"
                tally = ",".join(f"({i})" for i in range(36))
                # Mỗi khoảng dừng được cắt theo ranh giới ngày ca (w0..w1) -> không dồn quá 1440 phút/ngày.
                # Events = số lần bắt đầu dừng (chuyển từ chạy sang không chạy), tính ở ngày ca chứa thời điểm bắt đầu.
                cur.execute(
                    "WITH e AS ("
                    " SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.ReasonCode,"
                    "  LAG(e.Status) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) AS PrevStatus,"
                    "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime"
                    " FROM dbo.StatusEvent e"
                    f" WHERE e.StartTime >= {from_sql}"
                    "), c AS ("
                    " SELECT e.*, DATEADD(minute, " + str(off) + ", CAST(CAST(DATEADD(minute, -" + str(off) + ", e.StartTime) AS date) AS datetime2(3))) AS S0"
                    " FROM e WHERE e.Status <> 1"
                    "), w AS ("
                    " SELECT c.MachineId, c.StartTime, c.Status, c.ReasonCode, c.PrevStatus, t.n AS K,"
                    "  DATEADD(day, t.n, c.S0) AS W0, DATEADD(day, t.n + 1, c.S0) AS W1, c.EndTime"
                    " FROM c CROSS APPLY (VALUES " + tally + ") AS t(n)"
                    " WHERE DATEADD(day, t.n, c.S0) < c.EndTime"
                    ") "
                    f"SELECT TOP ({limit}) CAST(x.W0 AS date) AS Day, m.Code AS MachineCode, "
                    f"{reason_expr} AS Reason, "
                    "SUM(CASE WHEN x.K = 0 AND ISNULL(x.PrevStatus, 1) = 1 THEN 1 ELSE 0 END) AS Events, "
                    "CAST(SUM(CASE WHEN DATEDIFF(second, CASE WHEN x.StartTime > x.W0 THEN x.StartTime ELSE x.W0 END, "
                    "CASE WHEN x.EndTime < x.W1 THEN x.EndTime ELSE x.W1 END) > 0 THEN "
                    "DATEDIFF(second, CASE WHEN x.StartTime > x.W0 THEN x.StartTime ELSE x.W0 END, "
                    "CASE WHEN x.EndTime < x.W1 THEN x.EndTime ELSE x.W1 END) ELSE 0 END) / 60.0 AS decimal(12,1)) AS Minutes "
                    "FROM w x JOIN dbo.Machine m ON m.MachineId = x.MachineId "
                    "LEFT JOIN dbo.StopReason r ON r.Code = x.ReasonCode "
                    f"WHERE m.Enabled = 1{mach_sql} "
                    f"GROUP BY CAST(x.W0 AS date), m.Code, {reason_expr} "
                    "ORDER BY Day DESC, Minutes DESC",
                    mach_args,
                )
                return _rows_to_dicts(cur)

            if query_name == "alarm_machine_day":
                # AlarmNo chưa được cấp quyền cột cho mes_agent_ro -> nhóm theo Message
                cur.execute(
                    f"SELECT TOP ({limit}) {day_expr % 'a.StartTime'} AS Day, m.Code AS MachineCode, "
                    "a.Message, COUNT(*) AS Cnt, "
                    "CAST(SUM(CASE WHEN a.EndTime IS NOT NULL AND a.EndTime > a.StartTime THEN DATEDIFF(second, a.StartTime, a.EndTime) END) / 60.0 AS decimal(12,1)) AS Minutes "
                    "FROM dbo.AlarmLog a JOIN dbo.Machine m ON m.MachineId = a.MachineId "
                    f"WHERE a.StartTime >= {from_sql} AND m.Enabled = 1{mach_sql} "
                    f"GROUP BY {day_expr % 'a.StartTime'}, m.Code, a.Message "
                    "ORDER BY Day DESC, Cnt DESC",
                    mach_args,
                )
                return _rows_to_dicts(cur)

            if query_name == "reject_mold_day":
                cur.execute(
                    f"SELECT TOP ({limit}) ShiftDate, MachineCode, ISNULL(MoldCode, N'(không rõ)') AS MoldCode, "
                    "ISNULL(DefectType, N'(Chưa phân loại)') AS DefectType, Kind, SUM(Qty) AS Qty "
                    "FROM dbo.vw_AgentRejectDaily "
                    f"WHERE ShiftDate >= DATEADD(day, -{days}, CAST(SYSDATETIME() AS date))"
                    + (" AND MachineCode = ?" if mc else "")
                    + " GROUP BY ShiftDate, MachineCode, ISNULL(MoldCode, N'(không rõ)'), ISNULL(DefectType, N'(Chưa phân loại)'), Kind "
                    "ORDER BY ShiftDate DESC, Qty DESC",
                    mach_args,
                )
                return _rows_to_dicts(cur)

            if query_name == "param_change_day":
                cur.execute(
                    f"SELECT TOP ({limit}) {day_expr % 'pc.Ts'} AS Day, m.Code AS MachineCode, pc.ParamName, COUNT(*) AS Cnt "
                    "FROM dbo.ParamChange pc JOIN dbo.Machine m ON m.MachineId = pc.MachineId "
                    f"WHERE pc.Ts >= {from_sql} AND m.Enabled = 1{mach_sql} "
                    f"GROUP BY {day_expr % 'pc.Ts'}, m.Code, pc.ParamName "
                    "ORDER BY Day DESC, Cnt DESC",
                    mach_args,
                )
                return _rows_to_dicts(cur)

            if query_name == "mold_machine_day":
                # Giờ chạy từng khuôn trên máy theo ngày ca: cắt khoảng [StartTime, EndTime) của lịch sử thay khuôn theo từng ngày.
                cur.execute(
                    "SELECT MachineCode, MoldCode, StartTime, ISNULL(EndTime, SYSDATETIME()) AS EndTime "
                    "FROM dbo.vw_AgentMoldHistory "
                    f"WHERE ISNULL(EndTime, SYSDATETIME()) >= {from_sql} AND MoldCode IS NOT NULL"
                    + (" AND MachineCode = ?" if mc else ""),
                    mach_args,
                )
                spans = cur.fetchall()
                now = datetime.now()
                today0 = datetime(now.year, now.month, now.day)
                first = today0 - timedelta(days=days)
                agg: dict[tuple[str, str, str], float] = {}
                for r in spans:
                    st, en = r[2], r[3]
                    if not isinstance(st, datetime) or not isinstance(en, datetime):
                        continue
                    d = first
                    while d <= today0:
                        w0 = d + timedelta(minutes=off)
                        w1 = w0 + timedelta(days=1)
                        lo, hi = max(st, w0), min(en, w1)
                        if hi > lo:
                            key = (d.strftime("%Y-%m-%d"), str(r[0]), str(r[1]))
                            agg[key] = agg.get(key, 0.0) + (hi - lo).total_seconds() / 3600.0
                        d += timedelta(days=1)
                rows = [
                    {"Day": k[0], "MachineCode": k[1], "MoldCode": k[2], "Hours": round(v, 1)}
                    for k, v in agg.items() if v >= 0.05
                ]
                rows.sort(key=lambda x: (x["Day"], x["Hours"]), reverse=True)
                return rows[:limit]

            raise ValueError(f"Truy vấn nhiều ngày không hợp lệ: {query_name}")

    def read_query(self, query_name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        p = params or {}
        if query_name in MULTIDAY_QUERIES:
            return self._read_multiday(query_name, p)
        with self.connect() as cn:
            cur = cn.cursor()
            if query_name == "machines_now":
                mc = (p.get("machine_code") or "").strip()
                if mc:
                    cur.execute("SELECT * FROM dbo.vw_AgentMachineNow WHERE Code = ?", (mc,))
                else:
                    cur.execute("SELECT * FROM dbo.vw_AgentMachineNow ORDER BY SortOrder, Code")
                return _rows_to_dicts(cur)

            if query_name == "recent_shots":
                mc = (p.get("machine_code") or "").strip()
                since = p.get("since")
                clauses: list[str] = []
                args: list[Any] = []
                if mc:
                    clauses.append("MachineCode = ?")
                    args.append(mc)
                if since:
                    since_val = since.strftime("%Y-%m-%d %H:%M:%S") if isinstance(since, datetime) else str(since).strip()
                    if since_val:
                        clauses.append("Ts >= TRY_CAST(? AS datetime2(3))")
                        args.append(since_val)
                where_sql = (" WHERE " + " AND ".join(clauses)) if clauses else ""
                raw_limit = p.get("limit")
                if raw_limit is not None:
                    limit = max(1, min(5000, int(raw_limit)))
                    top_sql = f"TOP ({limit}) "
                elif mc:
                    top_sql = "TOP (15) "
                else:
                    top_sql = "TOP (200) "
                cur.execute(
                    f"SELECT {top_sql}Id, MachineId, MachineCode, Ts, ShotCount, ShotDelta, CycleTimeSec "
                    f"FROM dbo.vw_AgentRecentShots{where_sql} ORDER BY Ts DESC",
                    tuple(args),
                )
                return _rows_to_dicts(cur)

            if query_name == "downtime_24h":
                mc = (p.get("machine_code") or "").strip()
                limit = max(1, min(500, int(p.get("limit", 30))))
                if mc:
                    cur.execute(
                        f"SELECT TOP ({limit}) * FROM dbo.vw_AgentDowntime24h WHERE MachineCode = ? ORDER BY StartTime DESC",
                        (mc,),
                    )
                else:
                    cur.execute(f"SELECT TOP ({limit}) * FROM dbo.vw_AgentDowntime24h ORDER BY StartTime DESC")
                return _rows_to_dicts(cur)

            if query_name == "micro_stops_2h":
                mc = (p.get("machine_code") or "").strip()
                if mc:
                    cur.execute("SELECT * FROM dbo.vw_AgentMicroStops2h WHERE MachineCode = ?", (mc,))
                else:
                    cur.execute("SELECT * FROM dbo.vw_AgentMicroStops2h ORDER BY MicroStopCount DESC")
                return _rows_to_dicts(cur)

            if query_name == "io_status":
                mc = (p.get("machine_code") or "").strip()
                if mc:
                    cur.execute("SELECT * FROM dbo.vw_AgentIoStatus WHERE MachineCode = ?", (mc,))
                else:
                    cur.execute("SELECT * FROM dbo.vw_AgentIoStatus ORDER BY LiveStatus ASC, OfflineMin DESC, MachineCode")
                return _rows_to_dicts(cur)

            if query_name == "shift_metrics":
                sdate = (p.get("shift_date") or "").strip()
                sid = p.get("shift_id")
                if sdate and sid is not None:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentShiftMetrics WHERE ShiftDate = ? AND ShiftId = ? ORDER BY MachineCode",
                        (sdate, int(sid)),
                    )
                else:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentShiftMetrics ORDER BY ShiftStart DESC, MachineCode"
                    )
                return _rows_to_dicts(cur)

            if query_name == "critical_alarms":
                mc = (p.get("machine_code") or "").strip()
                if mc:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentCriticalAlarms WHERE MachineCode = ? ORDER BY LastAt DESC",
                        (mc,),
                    )
                else:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentCriticalAlarms ORDER BY ActiveCount DESC, OccurrenceCount DESC, LastAt DESC"
                    )
                return _rows_to_dicts(cur)

            if query_name == "alarm_last":
                mc = (p.get("machine_code") or "").strip()
                clauses_al = ["m.Enabled = 1"]
                args_al: list[Any] = []
                if mc:
                    clauses_al.append("m.Code = ?")
                    args_al.append(mc)
                raw_likes = p.get("likes")
                like_list: list[str] = []
                if isinstance(raw_likes, (list, tuple)):
                    like_list = [str(x).strip() for x in raw_likes if str(x or "").strip()]
                elif p.get("like"):
                    like_list = [str(p.get("like")).strip()]
                if like_list:
                    or_parts = ["UPPER(ISNULL(a.Message, N'')) LIKE UPPER(?)" for _ in like_list]
                    clauses_al.append("(" + " OR ".join(or_parts) + ")")
                    args_al.extend(like_list)
                where_al = " AND ".join(clauses_al)
                if mc:
                    cur.execute(
                        "SELECT MAX(a.StartTime) AS LastAt, "
                        "ISNULL(SUM(CASE WHEN a.EndTime IS NULL AND a.StartTime >= DATEADD(hour, -24, SYSDATETIME()) THEN 1 ELSE 0 END), 0) AS ActiveCount "
                        "FROM dbo.AlarmLog a "
                        "JOIN dbo.Machine m ON m.MachineId = a.MachineId "
                        f"WHERE {where_al}",
                        tuple(args_al),
                    )
                else:
                    cur.execute(
                        "SELECT TOP (50) m.Code AS MachineCode, MAX(a.StartTime) AS LastAt, "
                        "ISNULL(SUM(CASE WHEN a.EndTime IS NULL AND a.StartTime >= DATEADD(hour, -24, SYSDATETIME()) THEN 1 ELSE 0 END), 0) AS ActiveCount "
                        "FROM dbo.AlarmLog a "
                        "JOIN dbo.Machine m ON m.MachineId = a.MachineId "
                        f"WHERE {where_al} "
                        "GROUP BY m.Code "
                        "ORDER BY MAX(a.StartTime) DESC",
                        tuple(args_al),
                    )
                return _rows_to_dicts(cur)

            if query_name == "param_churn_2h":
                mc = (p.get("machine_code") or "").strip()
                min_cnt = max(1, int(p.get("min_changes", 1)))
                if mc:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentParamChurn2h WHERE MachineCode = ? AND ChangeCount2h >= ?",
                        (mc, min_cnt),
                    )
                else:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentParamChurn2h WHERE ChangeCount2h >= ? ORDER BY ChangeCount2h DESC",
                        (min_cnt,),
                    )
                return _rows_to_dicts(cur)

            if query_name == "escalations":
                mc = (p.get("machine_code") or "").strip()
                if mc:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentEscalations WHERE MachineCode = ? ORDER BY CASE EscLevel WHEN 'HIGH' THEN 0 ELSE 1 END, StopMin DESC",
                        (mc,),
                    )
                else:
                    cur.execute(
                        "SELECT * FROM dbo.vw_AgentEscalations ORDER BY CASE EscLevel WHEN 'HIGH' THEN 0 ELSE 1 END, StopMin DESC"
                    )
                return _rows_to_dicts(cur)

            if query_name == "shift_notes_24h":
                limit = max(1, min(30, int(p.get("limit", 30))))
                since = p.get("since")
                if since:
                    cur.execute(
                        f"SELECT TOP ({limit}) "
                        "COALESCE(MachineCode, JSON_VALUE(PayloadJson, '$.machineCode')) AS MachineCode, "
                        "CreatedAt, "
                        "JSON_VALUE(PayloadJson, '$.note') AS Note, "
                        "UPPER(ISNULL(JSON_VALUE(PayloadJson, '$.priority'), 'NORMAL')) AS Priority, "
                        "CASE WHEN UPPER(ISNULL(JSON_VALUE(PayloadJson, '$.priority'), 'NORMAL')) = 'HIGH' "
                        "     THEN N'chỉ thị ưu tiên' ELSE N'thường' END AS PriorityLabel, "
                        "ActorName AS Sender "
                        "FROM dbo.AgentEventInbox "
                        "WHERE EventType = 'SHIFT_NOTE' "
                        "  AND CreatedAt >= CASE WHEN TRY_CAST(? AS datetime2(0)) > DATEADD(hour, -24, SYSDATETIME()) "
                        "                        THEN TRY_CAST(? AS datetime2(0)) ELSE DATEADD(hour, -24, SYSDATETIME()) END "
                        "ORDER BY CreatedAt DESC, EventId DESC",
                        (str(since), str(since)),
                    )
                else:
                    cur.execute(
                        f"SELECT TOP ({limit}) "
                        "COALESCE(MachineCode, JSON_VALUE(PayloadJson, '$.machineCode')) AS MachineCode, "
                        "CreatedAt, "
                        "JSON_VALUE(PayloadJson, '$.note') AS Note, "
                        "UPPER(ISNULL(JSON_VALUE(PayloadJson, '$.priority'), 'NORMAL')) AS Priority, "
                        "CASE WHEN UPPER(ISNULL(JSON_VALUE(PayloadJson, '$.priority'), 'NORMAL')) = 'HIGH' "
                        "     THEN N'chỉ thị ưu tiên' ELSE N'thường' END AS PriorityLabel, "
                        "ActorName AS Sender "
                        "FROM dbo.AgentEventInbox "
                        "WHERE EventType = 'SHIFT_NOTE' "
                        "  AND CreatedAt >= COALESCE("
                        "      (SELECT CASE WHEN MAX(ShiftStart) > DATEADD(hour, -24, SYSDATETIME()) "
                        "                   THEN MAX(ShiftStart) ELSE DATEADD(hour, -24, SYSDATETIME()) END "
                        "       FROM dbo.vw_AgentShiftMetrics), "
                        "      DATEADD(hour, -24, SYSDATETIME())"
                        "  ) "
                        "ORDER BY CreatedAt DESC, EventId DESC"
                    )
                return _rows_to_dicts(cur)

            if query_name == "param_changes_recent":
                mc = (p.get("machine_code") or "").strip()
                since = p.get("since")
                clauses_pc: list[str] = []
                args_pc: list[Any] = []
                if mc:
                    clauses_pc.append("MachineCode = ?")
                    args_pc.append(mc)
                if since:
                    since_val = since.strftime("%Y-%m-%d %H:%M:%S") if isinstance(since, datetime) else str(since).strip()
                    if since_val:
                        clauses_pc.append("Ts >= TRY_CAST(? AS datetime2(3))")
                        args_pc.append(since_val)
                where_pc = (" WHERE " + " AND ".join(clauses_pc)) if clauses_pc else ""
                cur.execute(
                    "SELECT MachineId, MachineCode, Ts, ParamName, OldValue, NewValue, ShotsPrev15Min, MinSinceMount "
                    f"FROM dbo.vw_AgentParamChangeRecent{where_pc} ORDER BY MachineCode, Ts",
                    tuple(args_pc),
                )
                return _rows_to_dicts(cur)

            if query_name == "shots_since_count":
                mc = (p.get("machine_code") or "").strip()
                since = p.get("since")
                if not mc or not since:
                    raise ValueError("shots_since_count yêu cầu tham số machine_code và since")
                since_val = since.strftime("%Y-%m-%d %H:%M:%S") if isinstance(since, datetime) else str(since).strip()
                if not since_val:
                    raise ValueError("shots_since_count yêu cầu tham số machine_code và since")
                cur.execute(
                    "SELECT COUNT(*) AS N FROM dbo.vw_AgentRecentShots "
                    "WHERE MachineCode = ? AND Ts > TRY_CAST(? AS datetime2(3)) AND ISNULL(ShotDelta, 1) > 0",
                    (mc, since_val),
                )
                return _rows_to_dicts(cur)

            if query_name == "cond_diff":
                mc = (p.get("machine_code") or "").strip()
                if not mc:
                    raise ValueError("cond_diff yêu cầu tham số machine_code")
                before = p.get("before")
                if isinstance(before, datetime):
                    before_val = before.strftime("%Y-%m-%d %H:%M:%S")
                elif before is not None and str(before).strip():
                    before_val = str(before).strip()
                else:
                    before_val = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
                cur.execute(
                    "SELECT * FROM dbo.fn_AgentCondDiff(?, TRY_CAST(? AS datetime2(0)))",
                    (mc, before_val),
                )
                return _rows_to_dicts(cur)

            if query_name == "oee_daily":
                mc = (p.get("machine_code") or "").strip()
                try:
                    days = max(1, min(31, int(p.get("days", 7))))
                except (TypeError, ValueError):
                    days = 7
                group_by = str(p.get("group_by") or "").strip().lower()
                if group_by not in ("shift", "day", "machine", "machine_day"):
                    group_by = "day" if mc else "machine"
                clauses_oee = ["ShiftDate >= DATEADD(day, -?, CAST(SYSDATETIME() AS date))"]
                args_oee: list[Any] = [days]
                if mc:
                    clauses_oee.append("MachineCode = ?")
                    args_oee.append(mc)
                where_oee = " AND ".join(clauses_oee)
                if group_by == "shift":
                    cur.execute(
                        f"SELECT TOP (400) ShiftDate, ShiftId, ShiftName, MachineCode, Area, "
                        f"Shots, TotalParts, RejectParts, PlannedSec, RunSec, AlarmSec, OfflineSec, "
                        f"Availability, Performance, Quality, OEE "
                        f"FROM dbo.vw_AgentOeeDaily WHERE {where_oee} "
                        f"ORDER BY ShiftDate DESC, ShiftId DESC, MachineCode",
                        tuple(args_oee),
                    )
                else:
                    # Cộng sản lượng/thời gian, A/P/Q/OEE tính trung bình trọng số theo PlannedSec (fallback AVG)
                    wavg_cols = ", ".join(
                        f"CAST(CASE WHEN SUM(CASE WHEN {col} IS NOT NULL THEN PlannedSec ELSE 0 END) > 0 "
                        f"THEN SUM(CAST({col} AS float) * PlannedSec) / SUM(CASE WHEN {col} IS NOT NULL THEN PlannedSec ELSE 0 END) "
                        f"ELSE AVG(CAST({col} AS float)) END AS decimal(6,4)) AS {col}"
                        for col in ("Availability", "Performance", "Quality", "OEE")
                    )
                    agg_cols = (
                        f"MAX(Area) AS Area, "
                        f"SUM(Shots) AS Shots, SUM(TotalParts) AS TotalParts, SUM(RejectParts) AS RejectParts, "
                        f"SUM(PlannedSec) AS PlannedSec, SUM(RunSec) AS RunSec, SUM(AlarmSec) AS AlarmSec, SUM(OfflineSec) AS OfflineSec, "
                        f"{wavg_cols}"
                    )
                    if group_by == "machine":
                        cur.execute(
                            f"SELECT TOP (400) * FROM ("
                            f"SELECT MachineCode, COUNT(DISTINCT ShiftDate) AS Days, {agg_cols} "
                            f"FROM dbo.vw_AgentOeeDaily WHERE {where_oee} "
                            f"GROUP BY MachineCode"
                            f") AS t ORDER BY CASE WHEN OEE IS NULL THEN 1 ELSE 0 END, OEE ASC, MachineCode",
                            tuple(args_oee),
                        )
                    else:
                        cur.execute(
                            f"SELECT TOP (400) ShiftDate, MachineCode, {agg_cols} "
                            f"FROM dbo.vw_AgentOeeDaily WHERE {where_oee} "
                            f"GROUP BY ShiftDate, MachineCode "
                            f"ORDER BY ShiftDate DESC, MachineCode",
                            tuple(args_oee),
                        )
                return _rows_to_dicts(cur)

            if query_name == "reject_summary":
                mc = (p.get("machine_code") or "").strip()
                try:
                    days = max(1, min(31, int(p.get("days", 7))))
                except (TypeError, ValueError):
                    days = 7
                group_by = str(p.get("group_by") or "").strip().lower()
                by_day = group_by == "day" or bool(p.get("by_day"))
                clauses_rej = ["ShiftDate >= DATEADD(day, -?, CAST(SYSDATETIME() AS date))"]
                args_rej: list[Any] = [days]
                if mc:
                    clauses_rej.append("MachineCode = ?")
                    args_rej.append(mc)
                where_rej = " AND ".join(clauses_rej)
                if by_day:
                    cur.execute(
                        f"SELECT TOP (400) ShiftDate, MachineCode, ISNULL(DefectType, N'(Chưa phân loại)') AS DefectType, "
                        f"Kind, SUM(Qty) AS TotalQty, COUNT(*) AS EntryCount "
                        f"FROM dbo.vw_AgentRejectDaily WHERE {where_rej} "
                        f"GROUP BY ShiftDate, MachineCode, ISNULL(DefectType, N'(Chưa phân loại)'), Kind "
                        f"ORDER BY ShiftDate DESC, TotalQty DESC, MachineCode",
                        tuple(args_rej),
                    )
                else:
                    cur.execute(
                        f"SELECT TOP (100) MachineCode, ISNULL(DefectType, N'(Chưa phân loại)') AS DefectType, "
                        f"Kind, SUM(Qty) AS TotalQty, COUNT(*) AS EntryCount "
                        f"FROM dbo.vw_AgentRejectDaily WHERE {where_rej} "
                        f"GROUP BY MachineCode, ISNULL(DefectType, N'(Chưa phân loại)'), Kind "
                        f"ORDER BY TotalQty DESC, MachineCode",
                        tuple(args_rej),
                    )
                return _rows_to_dicts(cur)

            if query_name == "production_orders":
                mc = (p.get("machine_code") or "").strip()
                ic = (p.get("item_code") or "").strip()
                scope = str(p.get("scope") or "running").strip().lower()
                try:
                    limit = max(1, min(500, int(p.get("limit", 50))))
                except (TypeError, ValueError):
                    limit = 50
                clauses_po = ["Status <> 'Removed'"]
                args_po: list[Any] = []
                if scope == "running":
                    clauses_po.append("Status = 'Active' AND StartDate <= CAST(SYSDATETIME() AS date)")
                elif scope == "upcoming":
                    clauses_po.append("StartDate > CAST(SYSDATETIME() AS date)")
                elif scope == "overdue":
                    clauses_po.append(
                        "Status <> 'Done' AND DueDate IS NOT NULL "
                        "AND DueDate < CAST(SYSDATETIME() AS date) AND Produced < PlanQty"
                    )
                if mc:
                    clauses_po.append(r"(MachineCode = ? OR (',' + REPLACE(ISNULL(MachinesRunning, N''), N' ', N'') + N',') LIKE ? ESCAPE '\')")
                    args_po.append(mc)
                    args_po.append(f"%,{self._escape_like_prefix(mc)},%")
                if ic:
                    clauses_po.append(r"ItemCode LIKE ? ESCAPE '\'")
                    args_po.append(f"%{self._escape_like_prefix(ic)}%")
                where_po = " AND ".join(clauses_po)
                order_po = (
                    "ORDER BY DueDate ASC, StartDate ASC, PlanCode"
                    if scope == "overdue"
                    else "ORDER BY CASE Status WHEN 'Active' THEN 0 ELSE 1 END, StartDate ASC, PlanCode"
                )
                cur.execute(
                    f"SELECT TOP ({limit}) PlanCode, ItemCode, ItemName, MachineCode, PlanQty, "
                    f"StartDate, DueDate, Status, Produced, MachinesRunning, Parts2h "
                    f"FROM dbo.vw_AgentPlanProgress WHERE {where_po} "
                    f"{order_po}",
                    tuple(args_po),
                )
                return _rows_to_dicts(cur)

            if query_name == "plan_now":
                ic = (p.get("item_code") or "").strip()
                if ic:
                    cur.execute(
                        r"SELECT TOP (100) ItemCode, ShiftDate, ShiftId, ShiftPlan, ShiftProduced, "
                        r"WeekStart, WeekProduced, PoWeek, ShiftFrac, WeekFrac, UpdatedAt "
                        r"FROM dbo.vw_AgentPlanNow WHERE ItemCode LIKE ? ESCAPE '\' "
                        r"ORDER BY ShiftPlan DESC, ItemCode",
                        (f"%{self._escape_like_prefix(ic)}%",),
                    )
                else:
                    cur.execute(
                        "SELECT TOP (100) ItemCode, ShiftDate, ShiftId, ShiftPlan, ShiftProduced, "
                        "WeekStart, WeekProduced, PoWeek, ShiftFrac, WeekFrac, UpdatedAt "
                        "FROM dbo.vw_AgentPlanNow ORDER BY ShiftPlan DESC, ItemCode"
                    )
                return _rows_to_dicts(cur)

            if query_name == "mold_counters":
                mold_code = (p.get("mold_code") or "").strip()
                only_due = bool(p.get("only_due"))
                clauses_mc = ["Active = 1"]
                args_mc: list[Any] = []
                if mold_code:
                    pat = f"%{self._escape_like_prefix(mold_code)}%"
                    clauses_mc.append(r"(Code LIKE ? ESCAPE '\' OR Model LIKE ? ESCAPE '\' OR Item LIKE ? ESCAPE '\')")
                    args_mc.extend([pat, pat, pat])
                if only_due:
                    clauses_mc.append("MaintLevel >= 1")
                where_mc = " AND ".join(clauses_mc)
                cur.execute(
                    f"SELECT TOP (100) Code, Model, Item, ProductName, Cavity, Active, NoCounter, "
                    f"MaintIntervalShots, EstValue, ShotsSinceMaint, MaintPct, MaintLevel, "
                    f"MountedMachineCode, MountedSince "
                    f"FROM dbo.vw_AgentMoldCounter WHERE {where_mc} "
                    f"ORDER BY MaintPct DESC, Code",
                    tuple(args_mc),
                )
                return _rows_to_dicts(cur)

            if query_name == "mold_on_machine":
                mc = (p.get("machine_code") or "").strip()
                if mc:
                    cur.execute(
                        "SELECT MachineCode, MoldCode, ProductName, MoldModel, MoldItem, MoldStart, "
                        "ItemCode, DeclaredItemCode, ItemShots "
                        "FROM dbo.vw_AgentMoldOnMachine WHERE MachineCode = ?",
                        (mc,),
                    )
                else:
                    cur.execute(
                        "SELECT MachineCode, MoldCode, ProductName, MoldModel, MoldItem, MoldStart, "
                        "ItemCode, DeclaredItemCode, ItemShots "
                        "FROM dbo.vw_AgentMoldOnMachine ORDER BY MachineCode"
                    )
                return _rows_to_dicts(cur)

            if query_name == "self_audit_alerts":
                try:
                    hours = max(1, min(72, int(p.get("hours", 12))))
                except (TypeError, ValueError):
                    hours = 12
                cur.execute(
                    "SELECT OutboxId, CreatedAt, Status, MachineCode, DedupKey, Title, BodyMd "
                    "FROM dbo.AgentOutbox "
                    "WHERE Kind = 'ALERT' AND CreatedAt >= DATEADD(hour, -?, SYSDATETIME()) "
                    "ORDER BY CreatedAt ASC, OutboxId ASC",
                    (hours,),
                )
                return _rows_to_dicts(cur)

            if query_name == "self_audit_stuck_events":
                try:
                    mins = max(1, min(10080, int(p.get("minutes", 30))))
                except (TypeError, ValueError):
                    mins = 30
                before = p.get("before")
                if isinstance(before, datetime):
                    before_val = before.strftime("%Y-%m-%d %H:%M:%S")
                elif before is not None and str(before).strip():
                    before_val = str(before).strip()
                else:
                    before_val = ""
                if before_val:
                    cond_sql = (
                        "Status IN ('PENDING', 'PROCESSING') "
                        "AND CreatedAt < TRY_CAST(? AS datetime2(0)) "
                        "AND (ErrorText IS NULL OR ErrorText NOT LIKE N'%trần ngân sách token%')"
                    )
                    cond_args: tuple[Any, ...] = (before_val, before_val)
                else:
                    cond_sql = (
                        "Status IN ('PENDING', 'PROCESSING') "
                        "AND CreatedAt < DATEADD(minute, -?, SYSDATETIME()) "
                        "AND (ErrorText IS NULL OR ErrorText NOT LIKE N'%trần ngân sách token%')"
                    )
                    cond_args = (mins, mins)
                cur.execute(
                    f"SELECT g.EventType, g.StuckCount, g.OldestAt, g.MaxEventId, "
                    f"  STUFF((SELECT TOP (5) N', ' + CAST(i.EventId AS nvarchar(20)) + N'(' + i.Status + N')' "
                    f"         FROM dbo.AgentEventInbox i "
                    f"         WHERE i.EventType = g.EventType AND {cond_sql} "
                    f"         ORDER BY i.EventId DESC "
                    f"         FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS SampleIds "
                    f"FROM ("
                    f"  SELECT EventType, COUNT(*) AS StuckCount, MIN(CreatedAt) AS OldestAt, MAX(EventId) AS MaxEventId "
                    f"  FROM dbo.AgentEventInbox "
                    f"  WHERE {cond_sql} "
                    f"  GROUP BY EventType"
                    f") g "
                    f"ORDER BY g.OldestAt ASC",
                    cond_args,
                )
                return _rows_to_dicts(cur)

            if query_name == "process_trend":
                mc = (p.get("machine_code") or "").strip()
                if not mc:
                    raise ValueError("process_trend yêu cầu tham số machine_code")
                try:
                    hours = max(1, min(24, int(p.get("hours", 4))))
                except (TypeError, ValueError):
                    hours = 4
                src = str(p.get("source") or "").strip().upper()
                try:
                    limit = max(1, min(200, int(p.get("limit", 60))))
                except (TypeError, ValueError):
                    limit = 60
                args_pt: list[Any] = [mc, hours]
                where_pt = ""
                if src in ("SAMPLE", "SHOT"):
                    where_pt = " WHERE Source = ?"
                    args_pt.append(src)
                cur.execute(
                    f"SELECT TOP ({limit}) * FROM dbo.fn_AgentProcessTrend(?, ?){where_pt} "
                    f"ORDER BY ABS(ISNULL(DriftPct, 0)) DESC, Source, ParamName",
                    tuple(args_pt),
                )
                return _rows_to_dicts(cur)

            if query_name == "checksheet_ng":
                mc = (p.get("machine_code") or "").strip()
                try:
                    days = max(1, min(31, int(p.get("days", 7))))
                except (TypeError, ValueError):
                    days = 7
                only_open = bool(p.get("only_open"))
                try:
                    limit = max(1, min(300, int(p.get("limit", 80))))
                except (TypeError, ValueError):
                    limit = 80
                clauses_cs = ["(WorkDate >= DATEADD(day, -?, CAST(SYSDATETIME() AS date)) OR ActionStatus IN ('New', 'Doing'))"]
                args_cs: list[Any] = [days]
                if mc:
                    clauses_cs.append("MachineCode = ?")
                    args_cs.append(mc)
                if only_open:
                    clauses_cs.append("ActionStatus IN ('New', 'Doing')")
                where_cs = " AND ".join(clauses_cs)
                cur.execute(
                    f"SELECT TOP ({limit}) * FROM dbo.vw_AgentCheckSheetNg "
                    f"WHERE {where_cs} "
                    f"ORDER BY WorkDate DESC, FilledAt DESC",
                    tuple(args_cs),
                )
                return _rows_to_dicts(cur)

            if query_name == "mold_history":
                mc = (p.get("machine_code") or "").strip()
                mold_code = (p.get("mold_code") or "").strip()
                try:
                    days = max(1, min(180, int(p.get("days", 60))))
                except (TypeError, ValueError):
                    days = 60
                try:
                    limit = max(1, min(300, int(p.get("limit", 60))))
                except (TypeError, ValueError):
                    limit = 60
                clauses_mh = ["StartTime >= DATEADD(day, -?, SYSDATETIME())"]
                args_mh: list[Any] = [days]
                if mc:
                    clauses_mh.append("MachineCode = ?")
                    args_mh.append(mc)
                if mold_code:
                    clauses_mh.append(r"MoldCode LIKE ? ESCAPE '\'")
                    args_mh.append(f"{self._escape_like_prefix(mold_code)}%")
                where_mh = " AND ".join(clauses_mh)
                cur.execute(
                    f"SELECT TOP ({limit}) * FROM dbo.vw_AgentMoldHistory "
                    f"WHERE {where_mh} "
                    f"ORDER BY StartTime DESC",
                    tuple(args_mh),
                )
                return _rows_to_dicts(cur)

            if query_name == "item_run_history":
                mc = (p.get("machine_code") or "").strip()
                ic = (p.get("item_code") or "").strip()
                try:
                    days = max(1, min(180, int(p.get("days", 60))))
                except (TypeError, ValueError):
                    days = 60
                try:
                    limit = max(1, min(300, int(p.get("limit", 60))))
                except (TypeError, ValueError):
                    limit = 60
                clauses_ir = ["StartTime >= DATEADD(day, -?, SYSDATETIME())"]
                args_ir: list[Any] = [days]
                if mc:
                    clauses_ir.append("MachineCode = ?")
                    args_ir.append(mc)
                if ic:
                    clauses_ir.append(r"ItemCode LIKE ? ESCAPE '\'")
                    args_ir.append(f"{self._escape_like_prefix(ic)}%")
                where_ir = " AND ".join(clauses_ir)
                cur.execute(
                    f"SELECT TOP ({limit}) * FROM dbo.vw_AgentItemRunHistory "
                    f"WHERE {where_ir} "
                    f"ORDER BY StartTime DESC",
                    tuple(args_ir),
                )
                return _rows_to_dicts(cur)

            if query_name == "process_drift_scan":
                try:
                    hours_pd = max(1, min(6, int(p.get("hours", 2))))
                except (TypeError, ValueError):
                    hours_pd = 2
                try:
                    min_n_pd = max(10, min(500, int(p.get("min_n", 30))))
                except (TypeError, ValueError):
                    min_n_pd = 30
                cur.execute(
                    "SELECT t.MachineCode, t.Source, t.ParamName, t.Label, t.N, t.AvgBase, t.AvgLast30m, "
                    "t.LastValue, t.StdevV, t.DriftPct "
                    "FROM dbo.vw_AgentMachineNow m CROSS APPLY dbo.fn_AgentProcessTrend(m.Code, ?) t "
                    "WHERE t.N >= ? AND ABS(t.AvgBase) >= 1 AND t.AvgLast30m IS NOT NULL",
                    (hours_pd, min_n_pd),
                )
                return _rows_to_dicts(cur)

            if query_name == "setpoints_now":
                cur.execute(
                    "SELECT m.Code AS MachineCode, pc.ParamName, pc.Value "
                    "FROM dbo.ParamCurrent pc JOIN dbo.Machine m ON m.MachineId = pc.MachineId "
                    "WHERE m.Enabled = 1 AND pc.Kind = 'Setpoint' AND pc.ParamName LIKE 'Temp%' AND pc.Value IS NOT NULL"
                )
                return _rows_to_dicts(cur)

            if query_name == "setpoint_changes_window":
                try:
                    hours_sc = max(1, min(6, int(p.get("hours", 2))))
                except (TypeError, ValueError):
                    hours_sc = 2
                cur.execute(
                    "SELECT m.Code AS MachineCode, pc.Ts, pc.ParamName FROM dbo.ParamChange pc "
                    "JOIN dbo.Machine m ON m.MachineId = pc.MachineId "
                    "WHERE m.Enabled = 1 AND pc.Ts >= DATEADD(hour, -?, SYSDATETIME())",
                    (hours_sc,),
                )
                return _rows_to_dicts(cur)

            if query_name == "run_start":
                mc_rs = str(p.get("machine_code") or "").strip()
                try:
                    gap_rs = max(5, min(120, int(p.get("gap_min", 15))))
                except (TypeError, ValueError):
                    gap_rs = 15
                cur.execute(
                    "WITH s AS (SELECT Ts, LAG(Ts) OVER (ORDER BY Ts) AS PrevTs "
                    "FROM dbo.vw_AgentRecentShots WHERE MachineCode = ? AND ISNULL(ShotDelta, 1) > 0) "
                    "SELECT (SELECT TOP 1 Ts FROM s WHERE PrevTs IS NOT NULL AND DATEDIFF(second, PrevTs, Ts) > ? * 60 "
                    "ORDER BY Ts DESC) AS RunStart, (SELECT MIN(Ts) FROM s) AS FirstTs",
                    (mc_rs, gap_rs),
                )
                return _rows_to_dicts(cur)

            if query_name == "param_changes_since":
                mc_pc = str(p.get("machine_code") or "").strip()
                cur.execute(
                    "SELECT TOP (15) pc.Ts, pc.ParamName, pc.OldValue, pc.NewValue FROM dbo.ParamChange pc "
                    "JOIN dbo.Machine m ON m.MachineId = pc.MachineId "
                    "WHERE m.Code = ? AND pc.Ts >= TRY_CAST(? AS datetime2(0)) ORDER BY pc.Ts DESC",
                    (mc_pc, str(p.get("since") or "")),
                )
                return _rows_to_dicts(cur)

            raise ValueError(f"Truy vấn không nằm trong whitelist cho phép: {query_name}")

    def run_cleanup(self, keep_days: int = 90) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute("EXEC dbo.usp_AgentCleanup @KeepDays = ?", (keep_days,))
            cn.commit()

    # ------------------------------------------------------------------ AgentChat (Hỏi đáp Trợ lý AI)
    def reclaim_stale_chat(self, max_retries: int = 2) -> int:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentChat "
                "SET Status = CASE WHEN RetryCount + 1 > ? THEN 'ERROR' ELSE 'PENDING' END, "
                "    RetryCount = RetryCount + 1, LockedUntil = NULL, "
                "    ErrorText = CASE WHEN RetryCount + 1 > ? THEN N'Quá thời gian xử lý câu hỏi' ELSE ErrorText END, "
                "    AnsweredAt = CASE WHEN RetryCount + 1 > ? THEN SYSDATETIME() ELSE AnsweredAt END "
                "WHERE Status = 'RUNNING' AND LockedUntil IS NOT NULL AND LockedUntil < SYSDATETIME()",
                (int(max_retries), int(max_retries), int(max_retries)),
            )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def claim_next_chat(self, lease_sec: int = 120) -> dict[str, Any] | None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "WITH next_q AS ("
                "  SELECT TOP (1) Id FROM dbo.AgentChat WITH (READPAST, UPDLOCK, ROWLOCK) "
                "  WHERE Status = 'PENDING' ORDER BY CreatedAt ASC, Id ASC"
                ") "
                "UPDATE c SET Status = 'RUNNING', LockedUntil = DATEADD(second, ?, SYSDATETIME()) "
                "OUTPUT INSERTED.Id, INSERTED.ThreadId, INSERTED.UserName, INSERTED.UserRole, "
                "       INSERTED.Question, INSERTED.PageCtx, INSERTED.CreatedAt "
                "FROM dbo.AgentChat c JOIN next_q n ON n.Id = c.Id",
                (max(30, int(lease_sec)),),
            )
            rows = _rows_to_dicts(cur)
            cn.commit()
            if not rows:
                return None
            rows[0]["ThreadId"] = str(rows[0]["ThreadId"])
            return rows[0]

    def get_chat_thread_history(
        self, thread_id: str, user_name: str, before_id: int, limit: int = 6
    ) -> list[dict[str, Any]]:
        lim = max(1, min(10, int(limit)))
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"SELECT TOP ({lim}) Id, Question, Answer, CreatedAt "
                "FROM dbo.AgentChat "
                "WHERE ThreadId = ? AND UserName = ? AND Id < ? AND Status = 'DONE' AND Answer IS NOT NULL "
                "ORDER BY Id DESC",
                (str(thread_id), str(user_name), int(before_id)),
            )
            rows = _rows_to_dicts(cur)
            rows.reverse()
            return rows

    def finish_chat(self, chat_id: int, answer: str, tokens_in: int, tokens_out: int) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentChat "
                "SET Status = 'DONE', Answer = ?, TokensIn = ?, TokensOut = ?, "
                "    ErrorText = NULL, LockedUntil = NULL, AnsweredAt = SYSDATETIME() "
                "WHERE Id = ?",
                (answer, max(0, int(tokens_in)), max(0, int(tokens_out)), int(chat_id)),
            )
            cn.commit()

    def fail_chat(self, chat_id: int, error_text: str, answer: str | None = None) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentChat "
                "SET Status = 'ERROR', Answer = ?, ErrorText = ?, LockedUntil = NULL, AnsweredAt = SYSDATETIME() "
                "WHERE Id = ?",
                (answer, (error_text or "")[:500], int(chat_id)),
            )
            cn.commit()
