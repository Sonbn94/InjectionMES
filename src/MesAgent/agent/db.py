# -*- coding: utf-8 -*-
"""
Lớp truy cập SQL Server an toàn cho Always-on MES Agent:
- Chỉ kết nối bằng mes_agent_ro (hoặc Trusted Connection khi chạy thử MES_THU).
- Khóa độc quyền sp_getapplock 'MesAgentWorker' (Single-worker serialization).
- Lease + Crash recovery trên dbo.AgentEventInbox.
- Tách module theo miền: db_outbox.py (Outbox/Timers), db_queries.py (Read whitelist), db_chat.py (AgentChat).
"""
from __future__ import annotations

import json
from datetime import date, datetime, timedelta
from decimal import Decimal
from typing import Any

import pyodbc

from .config import get_secret_env
from .db_chat import ChatDbMixin
from .db_outbox import OutboxDbMixin
from .db_queries import (
    MULTIDAY_QUERIES,
    MULTIDAY_TIMEOUT_SEC,
    QueryDbMixin,
    _MULTIDAY_DEFAULT_LIMIT,
    _json_val,
    _rows_to_dicts,
)


class AgentDb(OutboxDbMixin, QueryDbMixin, ChatDbMixin):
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
        params: list[Any] = []
        if only_event_types:
            ph = ",".join("?" for _ in only_event_types)
            type_filter = f" AND e.EventType IN ({ph})"
            params.extend(only_event_types)
        params.append(max(0, debounce_sec))  # dấu ? của DATEADD nằm SAU bộ lọc EventType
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

