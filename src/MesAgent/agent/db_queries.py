# -*- coding: utf-8 -*-
"""Truy vấn đọc whitelist (vw_Agent* và tổng hợp nhiều ngày) cho MesAgent."""
from __future__ import annotations

import json
from datetime import date, datetime, timedelta
from decimal import Decimal
from typing import Any

import pyodbc

from .thuat_ngu import TEN_THAM_SO, ten_tham_so

_KHONG_THONG_SO_TAY = "ParamName NOT IN ('ManRecPos','ManBackPress','ManScrewRpm')"


def _chuan_hoa_label(rows: list[dict[str, Any]]) -> list[dict[str, Any]]:
    for r in rows:
        pn = r.get("ParamName")
        key = str(pn).strip() if pn is not None else ""
        if key in TEN_THAM_SO:
            r["Label"] = ten_tham_so(key)
    return rows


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



class QueryDbMixin:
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
                    f"WHERE pc.Ts >= {from_sql} AND m.Enabled = 1 AND pc.{_KHONG_THONG_SO_TAY}{mach_sql} "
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
                clauses_pc: list[str] = [_KHONG_THONG_SO_TAY]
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

            if query_name == "rd_trial_windows":
                try:
                    hours_rd = max(1, min(168, int(p.get("hours", 48))))
                except (TypeError, ValueError):
                    hours_rd = 48
                cur.execute(
                    "WITH e AS ("
                    "  SELECT e.MachineId, e.StartTime, e.ReasonCode,"
                    "         ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime"
                    "  FROM dbo.StatusEvent e"
                    "  WHERE e.StartTime >= DATEADD(hour, -?, SYSDATETIME())"
                    ") "
                    "SELECT m.Code AS MachineCode, e.StartTime, e.EndTime "
                    "FROM e JOIN dbo.Machine m ON m.MachineId = e.MachineId "
                    "WHERE e.ReasonCode = 'THUKHUON' "
                    "ORDER BY m.Code, e.StartTime",
                    (hours_rd,),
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
                    f"SELECT * FROM dbo.fn_AgentCondDiff(?, TRY_CAST(? AS datetime2(0))) WHERE {_KHONG_THONG_SO_TAY}",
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
                mdl = (p.get("model") or "").strip()
                only_unmounted = bool(p.get("only_unmounted"))
                clauses_pn: list[str] = []
                args_pn: list[Any] = []
                if ic:
                    clauses_pn.append(r"ItemCode LIKE ? ESCAPE '\'")
                    args_pn.append(f"%{self._escape_like_prefix(ic)}%")
                if mdl:
                    pat_m = f"%{self._escape_like_prefix(mdl)}%"
                    clauses_pn.append(r"(Model LIKE ? ESCAPE '\' OR Item LIKE ? ESCAPE '\' OR MappedMolds LIKE ? ESCAPE '\')")
                    args_pn.extend([pat_m, pat_m, pat_m])
                if only_unmounted:
                    clauses_pn.append("MappedMolds IS NOT NULL AND MountedMachines IS NULL")
                where_pn = (" WHERE " + " AND ".join(clauses_pn)) if clauses_pn else ""
                cur.execute(
                    "SELECT TOP (150) ItemCode, Vendor, Model, Item, Color, Cavity, PlanSource, "
                    "ShiftDate, ShiftId, ShiftPlan, ShiftProduced, "
                    "WeekStart, WeekProduced, PoWeek, ShiftFrac, WeekFrac, "
                    "MappedMolds, MountedMachines, UpdatedAt "
                    f"FROM dbo.vw_AgentPlanNow{where_pn} "
                    "ORDER BY ShiftPlan DESC, ItemCode",
                    tuple(args_pn),
                )
                return _rows_to_dicts(cur)

            if query_name == "plan_shift":
                sdate = str(p.get("shift_date") or "").strip()
                sid = p.get("shift_id")
                ic = (p.get("item_code") or "").strip()
                mdl = (p.get("model") or "").strip()
                only_unmounted = bool(p.get("only_unmounted"))
                clauses_ps: list[str] = []
                args_ps: list[Any] = []
                if sdate:
                    clauses_ps.append("ShiftDate = TRY_CAST(? AS date)")
                    args_ps.append(sdate)
                else:
                    clauses_ps.append("ShiftDate = CAST(DATEADD(HOUR, -8, SYSDATETIME()) AS date)")
                if str(sid).strip() in ("1", "2"):
                    clauses_ps.append("ShiftId = ?")
                    args_ps.append(int(sid))
                if ic:
                    clauses_ps.append(r"ItemCode LIKE ? ESCAPE '\'")
                    args_ps.append(f"%{self._escape_like_prefix(ic)}%")
                if mdl:
                    pat_m = f"%{self._escape_like_prefix(mdl)}%"
                    clauses_ps.append(r"(Model LIKE ? ESCAPE '\' OR Item LIKE ? ESCAPE '\' OR MappedMolds LIKE ? ESCAPE '\')")
                    args_ps.extend([pat_m, pat_m, pat_m])
                if only_unmounted:
                    clauses_ps.append("MappedMolds IS NOT NULL AND MountedMachines IS NULL")
                where_ps = " WHERE " + " AND ".join(clauses_ps)
                cur.execute(
                    "SELECT TOP (150) ShiftDate, ShiftId, ItemCode, Vendor, Model, Item, Color, "
                    "Cavity, CycleSec, Machines, PlanQty, MappedMolds, MountedMachines, UpdatedAt "
                    f"FROM dbo.vw_AgentPlanShift{where_ps} "
                    "ORDER BY ShiftDate DESC, ShiftId ASC, PlanQty DESC, ItemCode",
                    tuple(args_ps),
                )
                return _rows_to_dicts(cur)

            if query_name == "item_molds":
                ic = (p.get("item_code") or "").strip()
                mold_code = (p.get("mold_code") or "").strip()
                mdl = (p.get("model") or "").strip()
                only_unmounted = bool(p.get("only_unmounted"))
                only_active = p.get("only_active", True)
                clauses_im: list[str] = []
                args_im: list[Any] = []
                if only_active:
                    clauses_im.append("MoldActive = 1")
                if ic:
                    clauses_im.append(r"ItemCode LIKE ? ESCAPE '\'")
                    args_im.append(f"%{self._escape_like_prefix(ic)}%")
                if mold_code:
                    pat_mc = f"%{self._escape_like_prefix(mold_code)}%"
                    clauses_im.append(r"(MoldCode LIKE ? ESCAPE '\' OR MoldModel LIKE ? ESCAPE '\' OR MoldItem LIKE ? ESCAPE '\')")
                    args_im.extend([pat_mc, pat_mc, pat_mc])
                if mdl:
                    pat_md = f"%{self._escape_like_prefix(mdl)}%"
                    clauses_im.append(r"(MoldModel LIKE ? ESCAPE '\' OR MoldItem LIKE ? ESCAPE '\' OR PlanModel LIKE ? ESCAPE '\' OR PlanItem LIKE ? ESCAPE '\')")
                    args_im.extend([pat_md, pat_md, pat_md, pat_md])
                if only_unmounted:
                    clauses_im.append("MountedMachineCode IS NULL")
                where_im = (" WHERE " + " AND ".join(clauses_im)) if clauses_im else ""
                cur.execute(
                    "SELECT TOP (150) ItemCode, MoldCode, MoldModel, MoldItem, ProductName, Cavity, "
                    "MoldActive, MountedMachineCode, MountedSince, PlanModel, PlanItem, PlanVendor, PlanColor "
                    f"FROM dbo.vw_AgentItemMold{where_im} "
                    "ORDER BY ItemCode, MoldCode",
                    tuple(args_im),
                )
                return _rows_to_dicts(cur)

            if query_name == "mold_counters":
                mold_code = (p.get("mold_code") or "").strip()
                ic = (p.get("item_code") or "").strip()
                only_due = bool(p.get("only_due"))
                try:
                    limit_mc = max(1, min(300, int(p.get("limit", 150))))
                except (TypeError, ValueError):
                    limit_mc = 150
                clauses_mc = ["Active = 1"]
                args_mc: list[Any] = []
                if mold_code:
                    pat = f"%{self._escape_like_prefix(mold_code)}%"
                    clauses_mc.append(r"(Code LIKE ? ESCAPE '\' OR Model LIKE ? ESCAPE '\' OR Item LIKE ? ESCAPE '\' OR MappedItemCodes LIKE ? ESCAPE '\')")
                    args_mc.extend([pat, pat, pat, pat])
                if ic:
                    clauses_mc.append(r"MappedItemCodes LIKE ? ESCAPE '\'")
                    args_mc.append(f"%{self._escape_like_prefix(ic)}%")
                if only_due:
                    clauses_mc.append("MaintLevel >= 1")
                where_mc = " AND ".join(clauses_mc)
                cur.execute(
                    f"SELECT TOP ({limit_mc}) Code, Model, Item, ProductName, Cavity, Active, NoCounter, "
                    f"MaintIntervalShots, EstValue, ShotsSinceMaint, MaintPct, MaintLevel, "
                    f"MountedMachineCode, MountedSince, MappedItemCodes "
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
                        "ItemCode, DeclaredItemCode, MappedItemCodes, ItemShots "
                        "FROM dbo.vw_AgentMoldOnMachine WHERE MachineCode = ?",
                        (mc,),
                    )
                else:
                    cur.execute(
                        "SELECT MachineCode, MoldCode, ProductName, MoldModel, MoldItem, MoldStart, "
                        "ItemCode, DeclaredItemCode, MappedItemCodes, ItemShots "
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
                try:
                    gap_min = max(2, min(60, int(p.get("gap_min", 5))))
                except (TypeError, ValueError):
                    gap_min = 5
                try:
                    skip_shots = max(0, min(50, int(p.get("skip_shots", 5))))
                except (TypeError, ValueError):
                    skip_shots = 5
                args_pt: list[Any] = [mc, hours, gap_min, skip_shots]
                where_pt = ""
                if src in ("SAMPLE", "SHOT"):
                    where_pt = " WHERE Source = ?"
                    args_pt.append(src)
                cur.execute(
                    f"SELECT TOP ({limit}) * FROM dbo.fn_AgentProcessTrendRun(?, ?, ?, ?){where_pt} "
                    f"ORDER BY ABS(ISNULL(DriftPct, 0)) DESC, Source, ParamName",
                    tuple(args_pt),
                )
                return _chuan_hoa_label(_rows_to_dicts(cur))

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
                try:
                    gap_min_pd = max(2, min(60, int(p.get("gap_min", 5))))
                except (TypeError, ValueError):
                    gap_min_pd = 5
                try:
                    skip_shots_pd = max(0, min(50, int(p.get("skip_shots", 5))))
                except (TypeError, ValueError):
                    skip_shots_pd = 5
                cur.execute(
                    "SELECT t.MachineCode, t.Source, t.ParamName, t.Label, t.N, t.AvgBase, t.AvgLast30m, "
                    "t.LastValue, t.StdevV, t.DriftPct "
                    "FROM dbo.vw_AgentMachineNow m CROSS APPLY dbo.fn_AgentProcessTrendRun(m.Code, ?, ?, ?) t "
                    "WHERE t.N >= ? AND ABS(t.AvgBase) >= 1 AND t.AvgLast30m IS NOT NULL",
                    (hours_pd, gap_min_pd, skip_shots_pd, min_n_pd),
                )
                return _chuan_hoa_label(_rows_to_dicts(cur))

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
                    f"WHERE m.Code = ? AND pc.Ts >= TRY_CAST(? AS datetime2(0)) AND pc.{_KHONG_THONG_SO_TAY} ORDER BY pc.Ts DESC",
                    (mc_pc, str(p.get("since") or "")),
                )
                return _rows_to_dicts(cur)

            raise ValueError(f"Truy vấn không nằm trong whitelist cho phép: {query_name}")

    def run_cleanup(self, keep_days: int = 90) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute("EXEC dbo.usp_AgentCleanup @KeepDays = ?", (keep_days,))
            cn.commit()

