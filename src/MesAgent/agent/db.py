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
from datetime import date, datetime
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

    def claim_next_batch(self, worker_id: str, debounce_sec: int = 45, lease_sec: int = 300) -> list[dict[str, Any]]:
        """Claim 1 sự kiện (hoặc 1 batch DOWNTIME_SUBMIT cùng máy đã qua ngưỡng debounce_sec)."""
        with self.connect() as cn:
            cur = cn.cursor()
            # Tìm sự kiện PENDING cũ nhất đủ điều kiện (DOWNTIME_SUBMIT chờ đủ debounce kể từ sự kiện mới nhất cùng máy)
            cur.execute(
                """
                SELECT TOP (1) e.EventId, e.EventType, e.MachineCode
                FROM dbo.AgentEventInbox e WITH (UPDLOCK, READPAST)
                WHERE e.Status = 'PENDING'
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
                  CASE e.EventType
                      WHEN 'SHIFT_HANDOVER' THEN 0
                      WHEN 'IO_OFFLINE' THEN 1
                      WHEN 'AGENT_FEEDBACK' THEN 2
                      ELSE 3
                  END,
                  e.CreatedAt ASC, e.EventId ASC
                """,
                (max(0, debounce_sec),),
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

    def release_for_retry(self, event_ids: list[int], error_text: str, max_retries: int = 3) -> None:
        if not event_ids:
            return
        placeholders = ",".join("?" for _ in event_ids)
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"UPDATE dbo.AgentEventInbox "
                f"SET Status = CASE WHEN RetryCount + 1 >= ? THEN 'ERROR' ELSE 'PENDING' END, "
                f"    RetryCount = RetryCount + 1, LockedBy = NULL, LockedUntil = NULL, ErrorText = ? "
                f"WHERE EventId IN ({placeholders})",
                [max_retries, error_text[:400], *event_ids],
            )
            cn.commit()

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

    # ------------------------------------------------------------------ One-shot Timers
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
                sql += " AND DedupKey LIKE ?"
                params.append(f"{dedup_prefix}%")
            cur.execute(sql, tuple(params))
            return cur.fetchone() is not None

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
                        "Status = CASE WHEN Status = 'RESOLVED' THEN 'NEW' ELSE Status END, UpdatedAt = SYSDATETIME() "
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

    def resolve_task_snapshot(self, ref_task_id: str) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentOutbox SET Status = 'RESOLVED', UpdatedAt = SYSDATETIME() "
                "WHERE Kind = 'TASK_SNAPSHOT' AND RefTaskId = ? AND Status <> 'RESOLVED'",
                (ref_task_id,),
            )
            cn.commit()

    def dismiss_outbox_for_feedback(self, machine_code: str | None, ref_task_id: str | None) -> int:
        """Tự động đóng (DISMISSED) các thẻ ALERT cũ đang NEW khớp RefTaskId hoặc MachineCode khi admin gửi Sửa sai AI."""
        if not ref_task_id and not machine_code:
            return 0
        with self.connect() as cn:
            cur = cn.cursor()
            if ref_task_id:
                cur.execute(
                    "UPDATE dbo.AgentOutbox SET Status = 'DISMISSED', UpdatedAt = SYSDATETIME() "
                    "WHERE Kind = 'ALERT' AND Status = 'NEW' AND RefTaskId = ?",
                    (ref_task_id,),
                )
            elif machine_code:
                cur.execute(
                    "UPDATE dbo.AgentOutbox SET Status = 'DISMISSED', UpdatedAt = SYSDATETIME() "
                    "WHERE Kind = 'ALERT' AND Status = 'NEW' AND MachineCode = ? "
                    "AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME())",
                    (machine_code,),
                )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    # ------------------------------------------------------------------ Whitelisted Read-Only Queries
    def read_query(self, query_name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        p = params or {}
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
                if not mc:
                    raise ValueError("recent_shots yêu cầu tham số machine_code")
                limit = max(1, min(50, int(p.get("limit", 15))))
                cur.execute(
                    f"SELECT TOP ({limit}) Id, MachineId, MachineCode, Ts, ShotCount, ShotDelta, CycleTimeSec "
                    "FROM dbo.vw_AgentRecentShots WHERE MachineCode = ? ORDER BY Ts DESC",
                    (mc,),
                )
                return _rows_to_dicts(cur)

            if query_name == "downtime_24h":
                mc = (p.get("machine_code") or "").strip()
                limit = max(1, min(100, int(p.get("limit", 30))))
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

            raise ValueError(f"Truy vấn không nằm trong whitelist cho phép: {query_name}")

    def run_cleanup(self, keep_days: int = 90) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute("EXEC dbo.usp_AgentCleanup @KeepDays = ?", (keep_days,))
            cn.commit()
