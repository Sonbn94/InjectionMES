# -*- coding: utf-8 -*-
"""
Watcher chạy thuần SQL (0 token LLM):
1. Bắn các One-shot Timer đã tới hạn trong dbo.AgentTimer.
2. Kiểm tra Standing Timers (07:45 và 19:45) để chèn sự kiện SHIFT_HANDOVER (chống trùng theo ngày/giờ).
3. Mỗi 15 phút kiểm tra cụm dừng ngắn (MICRO_STOP_CLUSTER) và rớt cụm I/O (IO_OFFLINE).
"""
from __future__ import annotations

import logging
from collections import defaultdict
from datetime import datetime
from typing import Any

from .db import AgentDb


class AgentWatcher:
    def __init__(self, db: AgentDb, cfg: dict[str, Any], log: logging.Logger):
        self.db = db
        self.cfg = cfg["worker"]
        self.log = log
        self._last_scan: datetime | None = None

    def reload_config(self, cfg: dict[str, Any]) -> None:
        self.cfg = cfg["worker"]

    def tick(self, force_scan: bool = False) -> dict[str, int]:
        stats = {
            "timers_fired": 0,
            "handovers": 0,
            "micro_stops": 0,
            "io_offline": 0,
            "critical_alarms": 0,
            "param_churn": 0,
            "escalations": 0,
        }
        now = datetime.now()

        # 1. Bắn one-shot timers tới hạn
        fired = self.db.fire_due_timers()
        stats["timers_fired"] = fired
        if fired:
            self.log.info("Đã bắn %d one-shot timer tới hạn vào AgentEventInbox.", fired)

        # 2. Kiểm tra standing handover times trong cửa sổ bù 0..handover_catchup_min phút
        catchup_min = max(0, int(self.cfg.get("handover_catchup_min", 180)))
        catchup_sec = catchup_min * 60
        dedup_win = catchup_min + 60
        for hhmm in self.cfg.get("handover_times", ["07:50", "19:50"]):
            try:
                hh, mm = map(int, hhmm.split(":"))
            except Exception:
                continue
            target = now.replace(hour=hh, minute=mm, second=0, microsecond=0)
            diff_sec = (now - target).total_seconds()
            if 0 <= diff_sec <= catchup_sec:
                dk = f"HO:{now.strftime('%Y-%m-%d')}:{hh:02d}{mm:02d}"
                payload: dict[str, Any] = {"scheduledTime": hhmm, "shiftDate": now.strftime("%Y-%m-%d")}
                late_min = int(diff_sec // 60)
                if diff_sec > 600:
                    payload["lateMin"] = late_min
                eid = self.db.enqueue_event(
                    source="TIMER",
                    event_type="SHIFT_HANDOVER",
                    payload=payload,
                    dedup_key=dk,
                    dedup_window_min=dedup_win,
                )
                if eid is not None:
                    stats["handovers"] += 1
                    if diff_sec > 600:
                        self.log.info("Đã kích hoạt bù giao ca trễ %d phút cho mốc %s (EventId=%d).", late_min, hhmm, eid)
                    else:
                        self.log.info("Đã kích hoạt lịch bàn giao ca %s (EventId=%d).", hhmm, eid)

        # 3. Quét định kỳ mỗi watcher_interval_sec (mặc định 15 phút)
        interval = int(self.cfg.get("watcher_interval_sec", 900))
        if not force_scan and self._last_scan is not None and (now - self._last_scan).total_seconds() < interval:
            return stats
        self._last_scan = now

        stats["micro_stops"] = self._scan_micro_stops(now)
        stats["io_offline"] = self._scan_io_offline(now)
        stats["critical_alarms"] = self._scan_critical_alarms(now)
        stats["param_churn"] = self._scan_param_churn(now)
        stats["escalations"] = self._scan_escalations(now)
        return stats

    def _scan_micro_stops(self, now: datetime) -> int:
        thresh = int(self.cfg.get("micro_stop_threshold", 5))
        rows = self.db.read_query("micro_stops_2h")
        bucket = f"{now.strftime('%Y-%m-%d')}-B{now.hour // 2:02d}"
        added = 0
        for r in rows:
            cnt = int(r.get("MicroStopCount") or 0)
            if cnt < thresh:
                continue
            mc = str(r["MachineCode"])
            eid = self.db.enqueue_event(
                source="WATCHER",
                event_type="MICRO_STOP_CLUSTER",
                machine_code=mc,
                dedup_key=f"MSTOP:{mc}:{bucket}",
                dedup_window_min=120,
                payload={
                    "machineCode": mc,
                    "microStopCount": cnt,
                    "totalStopSec": int(r.get("TotalStopSec") or 0),
                    "firstAt": r.get("FirstAt"),
                    "lastAt": r.get("LastAt"),
                },
            )
            if eid is not None:
                added += 1
                self.log.info("Phát hiện cụm dừng ngắn máy %s (%d lần / 2h) -> EventId=%d", mc, cnt, eid)
        return added

    def _scan_io_offline(self, now: datetime) -> int:
        cluster_min = int(self.cfg.get("io_offline_cluster_min", 2))
        single_min = int(self.cfg.get("io_offline_single_min", 10))
        rows = self.db.read_query("io_status")
        hour_bucket = now.strftime("%Y-%m-%d-%H")
        by_ip: dict[str, list[dict[str, Any]]] = defaultdict(list)
        added = 0

        for r in rows:
            if int(r.get("LiveStatus") or 0) == 0:
                ip = (r.get("IpAddress") or "").strip()
                if ip:
                    by_ip[ip].append(r)

        reported_machines: set[str] = set()
        # Ưu tiên phát hiện rớt nguyên cụm IO chung IP (>= 2 máy)
        for ip, group in by_ip.items():
            if len(group) >= cluster_min:
                codes = [str(x["MachineCode"]) for x in group]
                reported_machines.update(codes)
                eid = self.db.enqueue_event(
                    source="WATCHER",
                    event_type="IO_OFFLINE",
                    machine_code=codes[0],
                    dedup_key=f"IO_CLUSTER:{ip}:{hour_bucket}",
                    dedup_window_min=60,
                    payload={
                        "scope": "CLUSTER",
                        "ipAddress": ip,
                        "machines": codes,
                        "count": len(codes),
                        "maxOfflineMin": max(int(x.get("OfflineMin") or 0) for x in group),
                        "sampleError": group[0].get("LastError"),
                    },
                )
                if eid is not None:
                    added += 1
                    self.log.info("Phát hiện rớt cụm I/O %s (%d máy) -> EventId=%d", ip, len(codes), eid)

        # Máy đơn offline kéo dài có tín hiệu lỗi truyền thông (tránh báo máy tắt nguồn có kế hoạch: chỉ báo khi LastError rõ)
        for r in rows:
            mc = str(r["MachineCode"])
            if mc in reported_machines:
                continue
            off_min = int(r.get("OfflineMin") or 0)
            fail_pct = float(r.get("FailPct30m") or 0.0)
            if int(r.get("LiveStatus") or 0) == 0 and off_min >= single_min and fail_pct >= 80.0:
                eid = self.db.enqueue_event(
                    source="WATCHER",
                    event_type="IO_OFFLINE",
                    machine_code=mc,
                    dedup_key=f"IO_SINGLE:{mc}:{hour_bucket}",
                    dedup_window_min=90,
                    payload={
                        "scope": "SINGLE",
                        "machineCode": mc,
                        "ipAddress": r.get("IpAddress"),
                        "offlineMin": off_min,
                        "failPct30m": fail_pct,
                        "lastError": r.get("LastError"),
                    },
                )
                if eid is not None:
                    added += 1
        return added

    def _scan_critical_alarms(self, now: datetime) -> int:
        """Lọc lỗi PLC nghiêm trọng 24h (BATTERY_LOW, POWER_PHASE, OVERTRAVEL...) bỏ nhiễu EMERGENCY."""
        try:
            rows = self.db.read_query("critical_alarms")
        except Exception as exc:
            self.log.warning("Bỏ qua quét critical_alarms (có thể chưa chạy 73_AgentMes_NangCao.sql): %s", exc)
            return 0
        day_bucket = now.strftime("%Y-%m-%d")
        added = 0
        for r in rows:
            mc = str(r["MachineCode"])
            cat = str(r.get("AlarmCategory") or "OTHER_CRITICAL")
            cnt = int(r.get("OccurrenceCount") or 0)
            active = int(r.get("ActiveCount") or 0)
            # Với OTHER_CRITICAL chỉ báo khi đang active hoặc lặp >= 2 lần; BATTERY_LOW / POWER_PHASE / OVERTRAVEL báo ngay
            if cat == "OTHER_CRITICAL" and active == 0 and cnt < 2:
                continue
            eid = self.db.enqueue_event(
                source="WATCHER",
                event_type="CRITICAL_ALARM",
                machine_code=mc,
                dedup_key=f"ALARM:{mc}:{cat}:{day_bucket}",
                dedup_window_min=720,
                payload={
                    "machineCode": mc,
                    "alarmCategory": cat,
                    "alarmMessage": r.get("AlarmMessage"),
                    "occurrenceCount24h": cnt,
                    "activeCount": active,
                    "firstAt": r.get("FirstAt"),
                    "lastAt": r.get("LastAt"),
                },
            )
            if eid is not None:
                added += 1
                self.log.info("Phát hiện lỗi PLC nghiêm trọng máy %s [%s] (%d lần/24h) -> EventId=%d", mc, cat, cnt, eid)
        return added

    def _scan_param_churn(self, now: datetime) -> int:
        """Phát hiện máy bị chỉnh thông số dồn dập trong 2h (đã loại trừ máy vừa thay khuôn 45 phút)."""
        thresh = int(self.cfg.get("param_churn_threshold_2h", 25))
        try:
            rows = self.db.read_query("param_churn_2h", {"min_changes": thresh})
        except Exception as exc:
            self.log.warning("Bỏ qua quét param_churn_2h (có thể chưa chạy 73_AgentMes_NangCao.sql): %s", exc)
            return 0
        bucket = f"{now.strftime('%Y-%m-%d')}-B{now.hour // 4:02d}"
        added = 0
        for r in rows:
            mc = str(r["MachineCode"])
            cnt = int(r.get("ChangeCount2h") or 0)
            if cnt < thresh:
                continue
            eid = self.db.enqueue_event(
                source="WATCHER",
                event_type="PARAM_CHURN",
                machine_code=mc,
                dedup_key=f"PCHN:{mc}:{bucket}",
                dedup_window_min=240,
                payload={
                    "machineCode": mc,
                    "changeCount2h": cnt,
                    "distinctParams": int(r.get("DistinctParams") or 0),
                    "topParams": r.get("TopParams"),
                    "firstAt": r.get("FirstAt"),
                    "lastAt": r.get("LastAt"),
                },
            )
            if eid is not None:
                added += 1
                self.log.info("Phát hiện chỉnh thông số dồn dập máy %s (%d lần / 2h) -> EventId=%d", mc, cnt, eid)
        return added

    def _scan_escalations(self, now: datetime) -> int:
        """Leo thang các tình huống dừng kéo dài / thiếu chi tiết / RESOLVED nhưng vẫn dừng / dừng nhấp nhả."""
        try:
            rows = self.db.read_query("escalations")
        except Exception as exc:
            self.log.warning("Bỏ qua quét escalations (có thể chưa chạy 74_AgentMes_LeoThang.sql): %s", exc)
            return 0
        bucket4h = f"{now.strftime('%Y-%m-%d')}-B{now.hour // 4:02d}"
        added = 0
        for r in rows:
            mc = str(r["MachineCode"])
            kind = str(r.get("EscKind") or "DETAIL_MISSING_LONG")
            lvl = str(r.get("EscLevel") or "WARN").upper()
            ev_id = r.get("EventId")
            if kind == "INTERMITTENT_STOP":
                dk = f"ESC:{kind}:{mc}:{bucket4h}"
                win = 240
            else:
                # Mỗi đợt dừng (EventId) chỉ nhắc tối đa 1 lần ở WARN và leo thang đúng 1 lần khi chạm HIGH
                dk = f"ESC:{kind}:{lvl}:{mc}:{ev_id}"
                win = 720
            eid = self.db.enqueue_event(
                source="WATCHER",
                event_type="STOP_ESCALATION",
                machine_code=mc,
                dedup_key=dk,
                dedup_window_min=win,
                payload={
                    "machineCode": mc,
                    "escKind": kind,
                    "escLevel": lvl,
                    "statusEventId": ev_id,
                    "startTime": r.get("StartTime"),
                    "stopMin": int(r.get("StopMin") or 0),
                    "reasonCode": r.get("ReasonCode"),
                    "workflowStatus": r.get("WorkflowStatus"),
                    "detailMissing": int(r.get("DetailMissing") or 0),
                    "alarmText": r.get("AlarmText"),
                    "note": r.get("Note"),
                    "stopCount3h": int(r.get("StopCount3h") or 1),
                    "totalStopMin3h": int(r.get("TotalStopMin3h") or 0),
                },
            )
            if eid is not None:
                added += 1
                self.log.info("Leo thang %s [%s] máy %s (%d phút) -> EventId=%d", kind, lvl, mc, int(r.get("StopMin") or 0), eid)
        return added
