# -*- coding: utf-8 -*-
"""
Watcher chạy thuần SQL (0 token LLM):
1. Bắn các One-shot Timer đã tới hạn trong dbo.AgentTimer.
2. Kiểm tra Standing Timers (giờ theo cấu hình `handover_times`) để chèn sự kiện SHIFT_HANDOVER (chống trùng theo ngày/giờ).
3. Mỗi 15 phút kiểm tra cụm dừng ngắn (MICRO_STOP_CLUSTER) và rớt cụm I/O (IO_OFFLINE).
"""
from __future__ import annotations

import fnmatch
import logging
from collections import Counter, defaultdict
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

from .db import AgentDb
from .memory_io import MemoryStore
from .self_audit import SelfAuditor
from .thuat_ngu import hang_may, ten_tham_so


def _parse_ts(val: Any) -> datetime | None:
    if isinstance(val, datetime):
        return val.replace(tzinfo=None) if val.tzinfo else val
    if not val:
        return None
    s = str(val).strip().replace("T", " ")
    for sub in (s, s[:19]):
        try:
            return datetime.fromisoformat(sub)
        except ValueError:
            pass
    return None


def _fmt_num(val: Any) -> str:
    if val is None:
        return "–"
    try:
        return f"{float(val):g}"
    except (TypeError, ValueError):
        return str(val)


def _in_rd_window(wins: list[tuple[datetime, datetime]], t1: datetime, t2: datetime) -> bool:
    """True nếu đoạn [t1, t2] giao với bất kỳ cửa sổ thử khuôn nào (datetime naive cùng múi UTC+7)."""
    if t2 < t1:
        t1, t2 = t2, t1
    return any(t1 <= w_end and t2 >= w_start for w_start, w_end in wins)


def group_param_bursts(
    rows: list[dict[str, Any]],
    gap_min: float,
    run_shots: int,
) -> dict[str, list[dict[str, Any]]]:
    """Tách các lần đổi thông số (đã sắp theo máy + Ts) thành từng đợt cách nhau >= gap_min phút."""
    gap_sec = max(0.0, float(gap_min)) * 60.0
    min_run = int(run_shots)
    grouped_rows: dict[str, list[tuple[datetime, dict[str, Any]]]] = defaultdict(list)
    for r in rows:
        mc = str(r.get("MachineCode") or "").strip()
        ts = _parse_ts(r.get("Ts"))
        if not mc or ts is None:
            continue
        grouped_rows[mc].append((ts, r))

    result: dict[str, list[dict[str, Any]]] = {}
    for mc, items in grouped_rows.items():
        items.sort(key=lambda x: x[0])
        bursts: list[dict[str, Any]] = []
        for ts, r in items:
            pname = str(r.get("ParamName") or "").strip()
            if not bursts or (ts - bursts[-1]["last_at"]).total_seconds() >= gap_sec:
                msm = r.get("MinSinceMount")
                after_mount = (msm is not None) and (float(msm) < 45.0)
                running = int(r.get("ShotsPrev15Min") or 0) >= min_run
                c: Counter[str] = Counter()
                if pname:
                    c[pname] += 1
                bursts.append(
                    {
                        "first_at": ts,
                        "last_at": ts,
                        "changes": 1,
                        "params": c,
                        "running": running,
                        "after_mount": after_mount,
                    }
                )
            else:
                cur = bursts[-1]
                cur["last_at"] = ts
                cur["changes"] += 1
                if pname:
                    cur["params"][pname] += 1
        result[mc] = bursts
    return result


_DRIFT_PARAMS_DEFAULT = "Temp*,Cushion_mm,InjPressPeak,HoldPressPeak,ChargeTime_s,InjTime_s,VpTime_s"


def _drift_num(val: Any, nd: int = 3) -> float | None:
    try:
        return round(float(val), nd)
    except (TypeError, ValueError):
        return None


_SUMI_TEMP_SETPOINT: dict[str, str] = {
    "TempH305": "TempN1",
    "TempH304": "TempN2",
    "TempH303": "TempN3",
    "TempH302": "TempN4",
    "TempH301": "TempN5",
    "TempH306": "TempNozzle",
    "TempH307": "TempHopper",
    "TempMold1": "TempMoldSet1",
    "TempMold2": "TempMoldSet2",
}
_SUMI_TEMP_SETPOINT_LOWER: dict[str, str] = {k.lower(): v for k, v in _SUMI_TEMP_SETPOINT.items()}


def _drift_setpoint_name(pname: str) -> str | None:
    sp = _SUMI_TEMP_SETPOINT_LOWER.get(pname.lower())
    if sp:
        return sp
    if pname.lower().endswith("act") and len(pname) > 3:
        return pname[:-3]
    return None


_DRIFT_RELATED_DEFAULT: dict[str, list[str]] = {
    "chargetime*": ["screwrpm*", "backpress*", "manbackpress", "recpos*", "recstroke", "recswitchpos", "recsteps", "decompress", "decompspeed", "prerec*", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5"],
    "chargeend*": ["screwrpm*", "backpress*", "manbackpress", "recpos*", "recstroke", "recswitchpos", "recsteps", "decompress", "decompspeed", "prerec*", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5"],
    "plast*": ["screwrpm*", "backpress*", "manbackpress", "recpos*", "recstroke", "recswitchpos", "recsteps", "decompress", "decompspeed", "prerec*", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5"],
    "backflow*": ["screwrpm*", "backpress*", "manbackpress", "recpos*", "recstroke", "recswitchpos", "recsteps", "decompress", "decompspeed", "prerec*", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5"],
    "injtime*": ["injspeed*", "injpos*", "injsteps", "injaccel*", "vppos", "switchmode", "recpos*", "recstroke", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5"],
    "vptime*": ["injspeed*", "injpos*", "injsteps", "injaccel*", "vppos", "switchmode", "recpos*", "recstroke", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5"],
    "injpress*": ["injspeed*", "injpos*", "injsteps", "injaccel*", "vppos", "switchmode", "recpos*", "recstroke", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5", "injpressmax", "backpress*"],
    "vppress*": ["injspeed*", "injpos*", "injsteps", "injaccel*", "vppos", "switchmode", "recpos*", "recstroke", "tempnozzle", "tempn1", "tempn2", "tempn3", "tempn4", "tempn5", "injpressmax", "backpress*"],
    "holdpress*": ["holdpress*", "holdtime*", "holdsteps", "holdspeedmax", "vppos", "switchmode"],
    "cushion*": ["holdpress*", "holdtime*", "holdsteps", "vppos", "switchmode", "recpos*", "recstroke", "decompress", "injpos*", "injspeed*", "backpress*"],
    "cycletime*": ["cooltime", "holdtime*", "injdelay", "moldopen*", "moldclose*", "eject*", "screwrpm*", "recpos*", "prerec*"],
    "temph301": ["tempn5"],
    "temph302": ["tempn4"],
    "temph303": ["tempn3"],
    "temph304": ["tempn2"],
    "temph305": ["tempn1"],
    "temph306": ["tempnozzle"],
    "temph307": ["temphopper"],
    "tempmold1": ["tempmoldset1"],
    "tempmold2": ["tempmoldset2"],
}


def _drift_related_hits(pname: str, changed: set[str], table: dict[str, list[str]]) -> list[str]:
    """Tên setting (chữ thường) đã đổi trong cửa sổ mà liên quan thông số trôi pname; rỗng nếu không có."""
    low = pname.lower()
    pats: list[str] = []
    sp = _drift_setpoint_name(low)
    if sp:
        pats.append(sp.lower())
    for key, vals in table.items():
        if fnmatch.fnmatchcase(low, str(key).lower()):
            pats.extend(str(v).lower() for v in vals)
    return sorted(n for n in changed if any(fnmatch.fnmatchcase(n, pt) for pt in pats))


def build_drift_events(
    rows: list[dict[str, Any]],
    running: set[str],
    mount_min: dict[str, float],
    cfg: dict[str, Any],
    setpoints: dict[tuple[str, str], float] | None = None,
    run_min: dict[str, float] | None = None,
    changes: dict[str, set[str]] | None = None,
    skipped: list | None = None,
) -> list[dict[str, Any]]:
    """Từ các dòng fn_AgentProcessTrend (đã lọc N) dựng sự kiện PROCESS_DRIFT: cụm (nhiều máy cùng trôi 1 thông số) và theo máy."""
    thr = float(cfg.get("drift_pct", 10))
    pats = [
        x.strip().lower()
        for x in str(cfg.get("drift_params") or _DRIFT_PARAMS_DEFAULT).split(",")
        if x.strip()
    ] or [x.lower() for x in _DRIFT_PARAMS_DEFAULT.split(",")]
    cluster_min = max(2, int(cfg.get("drift_cluster_min", 3)))
    after_mount = float(cfg.get("drift_after_mount_min", 45))
    window_h = int(cfg.get("drift_window_h", 2))
    sp_tol = float(cfg.get("drift_sp_tol", 5.0))
    rel_cfg = cfg.get("drift_related")
    rel_table: dict[str, list[str]] = rel_cfg if isinstance(rel_cfg, dict) else _DRIFT_RELATED_DEFAULT

    picked: list[dict[str, Any]] = []
    for r in rows:
        mc = str(r.get("MachineCode") or "").strip()
        pname = str(r.get("ParamName") or "").strip()
        if not mc or not pname or mc not in running:
            continue
        if not any(fnmatch.fnmatchcase(pname.lower(), pt) for pt in pats):
            continue
        try:
            drift = float(r.get("DriftPct"))
        except (TypeError, ValueError):
            continue
        if drift != drift or abs(drift) < thr:  # bỏ NaN
            continue
        mm = mount_min.get(mc)
        if mm is not None and mm < after_mount:
            continue
        if run_min is not None and str(r.get("Source") or "").strip().upper() == "SAMPLE":
            rm = run_min.get(mc)
            if rm is not None and rm < window_h * 60:
                continue  # máy mới chạy lại: nền còn lẫn số đo lúc máy dừng
        if changes and changes.get(mc):
            hits = _drift_related_hits(pname, changes[mc], rel_table)
            if hits:
                if skipped is not None:
                    skipped.append((mc, pname, hits))
                continue  # trôi do thợ vừa chỉnh setting liên quan
        set_val: float | None = None
        dev_set: float | None = None
        sp_name = _drift_setpoint_name(pname)
        if setpoints and sp_name:
            sp = setpoints.get((mc, sp_name))
            avg30 = _drift_num(r.get("AvgLast30m"))
            if sp is not None and sp > 0 and avg30 is not None:
                set_val = float(sp)
                dev_set = avg30 - set_val
                if abs(dev_set) <= sp_tol:
                    continue  # đang bám setpoint, không phải trôi
        item: dict[str, Any] = {
            "mc": mc,
            "param": pname,
            "label": str(r.get("Label") or pname),
            "avgBase": _drift_num(r.get("AvgBase")),
            "avgLast30m": _drift_num(r.get("AvgLast30m")),
            "lastValue": _drift_num(r.get("LastValue")),
            "stdev": _drift_num(r.get("StdevV")),
            "drift": drift,
        }
        if set_val is not None and dev_set is not None:
            item["setValue"] = round(set_val, 1)
            item["devFromSet"] = round(dev_set, 1)
        picked.append(item)

    events: list[dict[str, Any]] = []
    by_param: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for it in picked:
        by_param[it["param"]].append(it)
    clustered: set[str] = set()
    for pname in sorted(by_param):
        items = by_param[pname]
        if len({it["mc"] for it in items}) < cluster_min:
            continue
        clustered.add(pname)
        items = sorted(items, key=lambda x: -abs(x["drift"]))
        events.append(
            {
                "machine_code": None,
                "dedup_key": f"PDRIFT_CL:{pname}",
                "payload": {
                    "scope": "cluster",
                    "paramName": pname,
                    "TenThongSo": ten_tham_so(pname),
                    "label": items[0]["label"],
                    "windowH": window_h,
                    "thresholdPct": thr,
                    "machines": [
                        {
                            "machineCode": it["mc"],
                            "avgBase": it["avgBase"],
                            "avgLast30m": it["avgLast30m"],
                            "lastValue": it["lastValue"],
                            "driftPct": round(it["drift"], 1),
                            **({"setValue": it["setValue"], "devFromSet": it["devFromSet"]} if "setValue" in it else {}),
                        }
                        for it in items
                    ],
                },
            }
        )

    by_mc: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for it in picked:
        if it["param"] not in clustered:
            by_mc[it["mc"]].append(it)
    for mc in sorted(by_mc):
        items = sorted(by_mc[mc], key=lambda x: -abs(x["drift"]))[:6]
        mm = mount_min.get(mc)
        events.append(
            {
                "machine_code": mc,
                "dedup_key": f"PDRIFT:{mc}",
                "payload": {
                    "scope": "machine",
                    "machineCode": mc,
                    "windowH": window_h,
                    "thresholdPct": thr,
                    "minSinceMount": round(mm) if mm is not None else None,
                    "params": [
                        {
                            "paramName": it["param"],
                            "TenThongSo": ten_tham_so(it["param"]),
                            "label": it["label"],
                            "avgBase": it["avgBase"],
                            "avgLast30m": it["avgLast30m"],
                            "lastValue": it["lastValue"],
                            "stdev": it["stdev"],
                            "driftPct": round(it["drift"], 1),
                            **({"setValue": it["setValue"], "devFromSet": it["devFromSet"]} if "setValue" in it else {}),
                        }
                        for it in items
                    ],
                },
            }
        )
    return events


class AgentWatcher:
    def __init__(self, db: AgentDb, cfg: dict[str, Any], log: logging.Logger, mem: MemoryStore | None = None):
        self.db = db
        self.cfg = cfg["worker"]
        self.log = log
        self.mem = mem or (MemoryStore(cfg["memory_dir"]) if cfg.get("memory_dir") else None)
        self._last_scan: datetime | None = None
        self._started_at: datetime = datetime.now()
        self._log_dir: Path | None = Path(cfg["log_dir"]) if cfg.get("log_dir") else None
        self._last_self_audit: datetime | None = None
        self.self_auditor = SelfAuditor(self.db, self.cfg, self.log, self._log_dir)
        self._pdiff_done: set[str] = set()
        self._warned_param_view = False
        self._warned_drift = False
        self._warned_drift_sp = False
        self._warned_drift_chg = False
        self._warned_cond_diff = False
        self._warned_shots_count = False
        self._warned_outbox_hw = False
        self._warned_rd_trial = False

    def reload_config(self, cfg: dict[str, Any]) -> None:
        self.cfg = cfg["worker"]
        if self.mem is None and cfg.get("memory_dir"):
            self.mem = MemoryStore(cfg["memory_dir"])
        if self._log_dir is None and cfg.get("log_dir"):
            self._log_dir = Path(cfg["log_dir"])
        self.self_auditor.cfg = self.cfg
        if self.self_auditor.log_dir is None and self._log_dir is not None:
            self.self_auditor.log_dir = self._log_dir

    def tick(self, force_scan: bool = False) -> dict[str, int]:
        stats = {
            "timers_fired": 0,
            "handovers": 0,
            "micro_stops": 0,
            "io_offline": 0,
            "critical_alarms": 0,
            "param_churn": 0,
            "process_drift": 0,
            "escalations": 0,
            "auto_resolved": 0,
            "tasks_resolved": 0,
            "self_audit": 0,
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
        try:
            stats["auto_resolved"] = self._sweep_auto_resolve(now)
        except Exception as exc:
            self.log.warning("Lỗi quét tự đóng cảnh báo: %s", exc)
        try:
            stats["tasks_resolved"] = self._sweep_auto_resolve_tasks(now)
        except Exception as exc:
            self.log.warning("Lỗi quét tự đóng task theo dõi: %s", exc)
        stats["param_churn"] = self._scan_param_churn(now)
        try:
            stats["process_drift"] = self._scan_process_drift(now)
        except Exception as exc:
            self.log.warning("Lỗi quét thông số quá trình đang trôi: %s", exc)
        stats["escalations"] = self._scan_escalations(now)
        try:
            if self.cfg.get("self_audit_enabled", True):
                sa_interval_sec = max(1, int(self.cfg.get("self_audit_interval_min", 30))) * 60
                if self._last_self_audit is None:
                    due_sa = force_scan or (now - self._started_at).total_seconds() >= 300
                else:
                    due_sa = force_scan or (now - self._last_self_audit).total_seconds() >= sa_interval_sec
                if due_sa:
                    self._last_self_audit = now
                    stats["self_audit"] = self.self_auditor.run(now)
        except Exception as exc:
            self.log.warning("[TuKiem] Lỗi chạy tự kiểm định kỳ: %s", exc)
        return stats

    def _scan_micro_stops(self, now: datetime) -> int:
        thresh = int(self.cfg.get("micro_stop_threshold", 5))
        rows = self.db.read_query("micro_stops_2h")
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
                dedup_key=f"MSTOP:{mc}",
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
                    dedup_key=f"IO_CLUSTER:{ip}",
                    dedup_window_min=240,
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
                since_dt = _parse_ts(r.get("StatusSince"))
                io_dk = f"IO_SINGLE:{mc}:{since_dt:%Y%m%d%H%M}" if since_dt is not None else f"IO_SINGLE:{mc}"
                eid = self.db.enqueue_event(
                    source="WATCHER",
                    event_type="IO_OFFLINE",
                    machine_code=mc,
                    dedup_key=io_dk,
                    dedup_window_min=240,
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

    def _rd_trial_windows(self) -> dict[str, list[tuple[datetime, datetime]]]:
        try:
            rows = self.db.read_query("rd_trial_windows", {"hours": 48})
        except Exception as exc:
            if not self._warned_rd_trial:
                self._warned_rd_trial = True
                self.log.warning("Bỏ qua đọc cửa sổ thử khuôn THUKHUON: %s", exc)
            return {}
        raw_m = self.cfg.get("rd_trial_margin_h", 4)
        try:
            margin_h = max(0.0, float(4 if raw_m is None else raw_m))
        except (TypeError, ValueError):
            margin_h = 4.0
        margin = timedelta(hours=margin_h)
        out: dict[str, list[tuple[datetime, datetime]]] = defaultdict(list)
        for r in rows:
            mc = str(r.get("MachineCode") or "").strip().upper()
            st = _parse_ts(r.get("StartTime"))
            en = _parse_ts(r.get("EndTime"))
            if not mc or st is None or en is None:
                continue
            out[mc].append((st - margin, en + margin))
        return dict(out)

    def _scan_critical_alarms(self, now: datetime) -> int:
        """Lọc lỗi PLC nghiêm trọng 24h (BATTERY_LOW, POWER_PHASE, OVERTRAVEL...) bỏ nhiễu EMERGENCY và DI2 Moxa."""
        try:
            rows = self.db.read_query("critical_alarms")
        except Exception as exc:
            self.log.warning("Bỏ qua quét critical_alarms (có thể chưa chạy 73_AgentMes_NangCao.sql): %s", exc)
            return 0
        stale_min = max(1, int(self.cfg.get("alert_alarm_stale_min", 120)))
        dedup_min = max(60, int(self.cfg.get("alert_alarm_dedup_min", 720)))
        added = 0
        for r in rows:
            mc = str(r["MachineCode"])
            cat = str(r.get("AlarmCategory") or "OTHER_CRITICAL")
            msg_up = str(r.get("AlarmMessage") or "").upper()
            # Góp ý 14/12: Moxa DI2 ON khi máy dừng là tín hiệu báo lỗi bình thường, không phát CRITICAL_ALARM suy diễn lỗi Moxa
            if cat == "OTHER_CRITICAL" and ("DI2" in msg_up or "DI02" in msg_up):
                continue
            cnt = int(r.get("OccurrenceCount") or 0)
            active = int(r.get("ActiveCount") or 0)
            last_dt = _parse_ts(r.get("LastAt"))
            if active == 0 and last_dt is not None and (now - last_dt).total_seconds() > stale_min * 60:
                continue
            # Với OTHER_CRITICAL chỉ báo khi đang active hoặc lặp >= 2 lần; BATTERY_LOW / POWER_PHASE / OVERTRAVEL báo ngay
            if cat == "OTHER_CRITICAL" and active == 0 and cnt < 2:
                continue
            eid = self.db.enqueue_event(
                source="WATCHER",
                event_type="CRITICAL_ALARM",
                machine_code=mc,
                dedup_key=f"ALARM:{mc}:{cat}",
                dedup_window_min=dedup_min,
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

    def _sweep_auto_resolve(self, now: datetime) -> int:
        """Tự đóng (RESOLVED) các cảnh báo mở khi máy đã chạy ổn định, có dữ liệu lại hoặc cảnh báo không gắn máy hết hạn."""
        alerts = self.db.open_alerts()
        if not alerts:
            return 0
        machines = {
            str(m.get("Code") or "").strip(): m
            for m in self.db.read_query("machines_now")
            if m.get("Code")
        }
        stop_th = float(self.cfg.get("alert_resolve_stop_min", 15))
        alarm_th = float(self.cfg.get("alert_resolve_alarm_min", 30))
        bat_hours = float(self.cfg.get("alert_resolve_battery_hours", 48))
        bat_min_th = bat_hours * 60.0
        stable_th = float(self.cfg.get("alert_resolve_stable_min", 60))
        io_th = float(self.cfg.get("alert_resolve_io_min", 15))
        drift_th = float(self.cfg.get("alert_resolve_drift_min", 270))
        nomc_hours = float(self.cfg.get("alert_resolve_nomc_hours", 12))
        nomc_min_th = nomc_hours * 60.0
        stale_hours = float(self.cfg.get("alert_resolve_stale_hours", 36))
        stale_min_th = stale_hours * 60.0

        bat_hints = ("battery", "pin thấp", "pin thap", "pin plc", "pin yếu", "pin yeu")
        resolved = 0
        for a in alerts:
            oid = int(a["OutboxId"])
            mc = str(a.get("MachineCode") or "").strip()
            dk = str(a.get("DedupKey") or "")
            title = str(a.get("Title") or "")
            created_dt = _parse_ts(a.get("CreatedAt"))
            if created_dt is None:
                continue
            updated_dt = _parse_ts(a.get("UpdatedAt"))
            ref_dt = max(created_dt, updated_dt) if updated_dt is not None else created_dt
            age_min = (now - ref_dt).total_seconds() / 60.0

            note = ""
            alert_type = dk.split("|", 1)[0].strip().upper() if "|" in dk else (dk.strip().upper() or "-")
            if not mc or "|" not in dk:
                if age_min >= nomc_min_th:
                    note = f"hết hạn sau {int(nomc_hours)} giờ không cập nhật"
            else:
                m = machines.get(mc)
                last_upd = _parse_ts(m.get("LastUpdate")) if m is not None else None
                is_fresh = (last_upd is not None) and ((now - last_upd).total_seconds() <= 300.0)
                is_running = (m is not None) and int(m.get("Status") or 0) == 1 and is_fresh
                status_min = 0.0
                if is_running and m is not None:
                    since_dt = _parse_ts(m.get("StatusSince"))
                    if since_dt is not None:
                        status_min = (now - since_dt).total_seconds() / 60.0

                if alert_type in ("STOP_ESCALATION", "DOWNTIME_SUBMIT"):
                    if age_min >= stop_th and is_running and status_min >= stop_th:
                        note = f"máy đã chạy lại {int(status_min)} phút"
                    elif age_min >= stale_min_th:
                        note = f"hết hạn sau {int(stale_hours)} giờ không cập nhật"
                elif alert_type == "CRITICAL_ALARM":
                    haystack = f"{dk}\n{title}".lower()
                    if any(k in haystack for k in bat_hints):
                        if age_min >= bat_min_th:
                            try:
                                al_rows = self.db.read_query(
                                    "alarm_last",
                                    {"machine_code": mc, "likes": ["%BATTER%", "%Pin thấp%", "%Pin thap%"]},
                                )
                            except Exception as exc:
                                self.log.warning("Lỗi kiểm tra alarm_last cho máy %s: %s", mc, exc)
                                continue
                            row = al_rows[0] if al_rows else {}
                            active_cnt = int(row.get("ActiveCount") or 0)
                            last_at = _parse_ts(row.get("LastAt"))
                            if active_cnt == 0 and (last_at is None or (now - last_at).total_seconds() >= bat_min_th * 60.0):
                                note = f"không tái diễn alarm BATTERY trong {int(bat_hours)} giờ"
                    elif age_min >= alarm_th and is_running and status_min >= alarm_th:
                        try:
                            crit_rows = self.db.read_query("critical_alarms", {"machine_code": mc})
                        except Exception as exc:
                            self.log.warning("Lỗi kiểm tra critical_alarms cho máy %s: %s", mc, exc)
                            continue
                        if not any(int(r.get("ActiveCount") or 0) > 0 for r in crit_rows):
                            note = f"máy đã chạy ổn định {int(status_min)} phút"
                elif alert_type == "IO_OFFLINE":
                    if is_fresh and age_min >= io_th:
                        note = "máy đã có dữ liệu trở lại"
                elif alert_type == "PROCESS_DRIFT":
                    if age_min >= drift_th and is_running:
                        note = f"không tái diễn trôi thông số {int(age_min)} phút"
                elif alert_type in ("MICRO_STOP_CLUSTER", "PARAM_CHURN", "PARAM_DIFF"):
                    if age_min >= stable_th and is_running and status_min >= stable_th:
                        note = f"máy đã chạy ổn định {int(status_min)} phút"
                    elif age_min >= stale_min_th:
                        note = f"hết hạn sau {int(stale_hours)} giờ không cập nhật"

            if not note:
                continue
            if self.db.resolve_alert(oid, note) > 0:
                resolved += 1
                mc_label = f"máy {mc}" if mc else "không gắn máy"
                if self.mem is not None:
                    self.mem.append_daily_note(f"[Auto 0-token] Tự đóng cảnh báo {oid} {mc_label} [{alert_type}]: {note}.")
                self.log.info("Tự đóng cảnh báo %s %s [%s]: %s", oid, mc_label, alert_type, note)
        return resolved

    def _sweep_auto_resolve_tasks(self, now: datetime) -> int:
        """Tự đóng (RESOLVED) các TASK_SNAPSHOT đang mở khi máy đã chạy ổn định qua ngưỡng."""
        tasks = self.db.open_task_snapshots()
        if not tasks:
            return 0
        machines = {
            str(m.get("Code") or "").strip(): m
            for m in self.db.read_query("machines_now")
            if m.get("Code")
        }
        th = float(self.cfg.get("task_resolve_stable_min", 60))
        resolved = 0
        for t in tasks:
            oid = int(t["OutboxId"])
            ref = str(t.get("RefTaskId") or "").strip()
            mc = str(t.get("MachineCode") or "").strip()
            created_dt = _parse_ts(t.get("CreatedAt"))
            if not mc or created_dt is None:
                continue
            m = machines.get(mc)
            if m is None:
                continue
            updated_dt = _parse_ts(t.get("UpdatedAt"))
            ref_dt = max(created_dt, updated_dt) if updated_dt is not None else created_dt
            age_min = (now - ref_dt).total_seconds() / 60.0

            last_upd = _parse_ts(m.get("LastUpdate"))
            is_fresh = (last_upd is not None) and ((now - last_upd).total_seconds() <= 300.0)
            is_running = int(m.get("Status") or 0) == 1 and is_fresh
            status_min = 0.0
            if is_running:
                since_dt = _parse_ts(m.get("StatusSince"))
                if since_dt is not None:
                    status_min = (now - since_dt).total_seconds() / 60.0

            if not (age_min >= th and is_running and status_min >= th):
                continue
            if self.db.resolve_task_snapshot_by_id(oid) > 0:
                resolved += 1
                if self.mem is not None:
                    if ref:
                        try:
                            old = self.mem.read_file(f"tasks/{ref}.md")
                            if old:
                                md = old.replace("`open`", "`monitoring`").rstrip() + (
                                    f"\n- Tự đóng: máy chạy ổn định {int(status_min)} phút -> chuyển `monitoring`.\n"
                                )
                                self.mem.upsert_task(ref, md)
                        except Exception as exc:
                            self.log.warning("Lỗi cập nhật file task %s: %s", ref, exc)
                    try:
                        self.mem.append_daily_note(
                            f"[Auto 0-token] Tự đóng task {ref or oid} máy {mc}: máy chạy ổn định {int(status_min)} phút."
                        )
                    except Exception as exc:
                        self.log.warning("Lỗi ghi daily note tự đóng task %s: %s", ref or oid, exc)
                self.log.info(
                    "Tự đóng task %s (outbox %s) máy %s: chạy ổn định %d phút",
                    ref,
                    oid,
                    mc,
                    int(status_min),
                )
        return resolved

    def _scan_process_drift(self, now: datetime) -> int:
        """Cảnh báo sớm thông số quá trình đang trôi (0 token): so TB 30 phút cuối với khoảng trước, chỉ máy đang chạy."""
        if not self.cfg.get("drift_enabled", True):
            return 0
        try:
            rows = self.db.read_query(
                "process_drift_scan",
                {
                    "hours": self.cfg.get("drift_window_h", 2),
                    "gap_min": self.cfg.get("drift_stop_gap_min", 5),
                    "skip_shots": self.cfg.get("drift_skip_shots", 5),
                },
            )
        except Exception as exc:
            if not self._warned_drift:
                self._warned_drift = True
                self.log.warning("Bỏ qua quét process_drift_scan (có thể chưa chạy 93_AgentDuLieuMoRong.sql): %s", exc)
            return 0
        if not rows:
            return 0
        running: set[str] = set()
        for m in self.db.read_query("machines_now"):
            mc = str(m.get("Code") or "").strip()
            if not mc:
                continue
            last_upd = _parse_ts(m.get("LastUpdate"))
            is_fresh = (last_upd is not None) and ((now - last_upd).total_seconds() <= 300.0)
            if int(m.get("Status") or 0) == 1 and is_fresh:
                running.add(mc)
        if not running:
            return 0
        mount_min: dict[str, float] = {}
        latest: dict[str, datetime] = {}
        try:
            for r in self.db.read_query("mold_history", {"days": 1, "limit": 300}):
                mc = str(r.get("MachineCode") or "").strip()
                st = _parse_ts(r.get("StartTime"))
                if mc and st is not None and (mc not in latest or st > latest[mc]):
                    latest[mc] = st
            mount_min = {mc: max(0.0, (now - st).total_seconds() / 60.0) for mc, st in latest.items()}
        except Exception as exc:
            self.log.warning("Không đọc được lịch sử lắp khuôn cho quét thông số trôi: %s", exc)
        setpoints: dict[tuple[str, str], float] | None = None
        try:
            setpoints = {}
            for r in self.db.read_query("setpoints_now"):
                v = _drift_num(r.get("Value"), 3)
                smc = str(r.get("MachineCode") or "").strip()
                spn = str(r.get("ParamName") or "").strip()
                if smc and spn and v is not None:
                    setpoints[(smc, spn)] = v
        except Exception as exc:
            setpoints = None
            if not self._warned_drift_sp:
                self._warned_drift_sp = True
                self.log.warning("Không đọc được setpoint cho quét thông số trôi (có thể chưa chạy 98_AgentQuyenSetpoint.sql): %s", exc)
        changes: dict[str, set[str]] | None = None
        try:
            changes = {}
            for r in self.db.read_query("setpoint_changes_window", {"hours": self.cfg.get("drift_window_h", 2)}):
                cmc = str(r.get("MachineCode") or "").strip()
                cpn = str(r.get("ParamName") or "").strip().lower()
                if cmc and cpn:
                    changes.setdefault(cmc, set()).add(cpn)
        except Exception as exc:
            changes = None
            if not self._warned_drift_chg:
                self._warned_drift_chg = True
                self.log.warning("Không đọc được thay đổi setting cho quét thông số trôi: %s", exc)
        gap_min = int(self.cfg.get("drift_run_gap_min", 15))
        run_min: dict[str, float] = {}
        for mc in sorted({str(r.get("MachineCode") or "").strip() for r in rows} & running):
            try:
                rs = self.db.read_query("run_start", {"machine_code": mc, "gap_min": gap_min})
                row0 = rs[0] if rs else {}
                start = _parse_ts(row0.get("RunStart"))
                if start is None:
                    first = _parse_ts(row0.get("FirstTs"))
                    if first is not None and first > now - timedelta(hours=4) + timedelta(minutes=max(5, min(120, gap_min))):
                        start = first
                if start is not None:
                    run_min[mc] = max(0.0, (now - start).total_seconds() / 60.0)
            except Exception as exc:
                self.log.debug("Không đọc được run_start máy %s: %s", mc, exc)
        added = 0
        skipped: list = []
        drift_events = build_drift_events(rows, running, mount_min, self.cfg, setpoints, run_min, changes, skipped)
        by_skip: dict[str, list[str]] = {}
        for smc, spn, shits in skipped:
            by_skip.setdefault(smc, []).append(f"{spn} <- {','.join(shits)}")
        for smc in sorted(by_skip):
            self.log.info("PROCESS_DRIFT bỏ qua máy %s: thông số trôi do chỉnh setting liên quan (%s)", smc, "; ".join(by_skip[smc]))
        for ev in drift_events:
            if ev["payload"].get("scope") == "machine" and ev["machine_code"]:
                try:
                    since = latest.get(ev["machine_code"]) or (now - timedelta(hours=12))
                    chg = self.db.read_query(
                        "param_changes_since",
                        {"machine_code": ev["machine_code"], "since": since.strftime("%Y-%m-%d %H:%M:%S")},
                    )
                    lines = []
                    for c in chg:
                        cts = _parse_ts(c.get("Ts"))
                        lines.append(
                            {
                                "ts": cts.strftime("%d/%m %H:%M") if cts else None,
                                "paramName": c.get("ParamName"),
                                "TenThongSo": ten_tham_so(c.get("ParamName")),
                                "oldValue": _drift_num(c.get("OldValue")),
                                "newValue": _drift_num(c.get("NewValue")),
                            }
                        )
                    if lines:
                        ev["payload"]["paramChangesSinceMount"] = lines[:15]
                except Exception as exc:
                    self.log.debug("Không đọc được param_changes_since máy %s: %s", ev["machine_code"], exc)
            eid = self.db.enqueue_event(
                source="WATCHER",
                event_type="PROCESS_DRIFT",
                machine_code=ev["machine_code"],
                dedup_key=ev["dedup_key"],
                dedup_window_min=int(self.cfg.get("drift_dedup_min", 240)),
                payload=ev["payload"],
            )
            if eid is None:
                continue
            added += 1
            pl = ev["payload"]
            if pl.get("scope") == "cluster":
                self.log.info(
                    "PROCESS_DRIFT cụm %s: %d máy (EventId=%d).",
                    pl.get("paramName"),
                    len(pl.get("machines") or []),
                    eid,
                )
            else:
                top = (pl.get("params") or [{}])[0]
                self.log.info(
                    "PROCESS_DRIFT máy %s: %d thông số, cao nhất %s %+.1f%% (EventId=%d).",
                    ev["machine_code"],
                    len(pl.get("params") or []),
                    top.get("paramName"),
                    float(top.get("driftPct") or 0),
                    eid,
                )
        return added

    def _scan_param_churn(self, now: datetime) -> int:
        """Phát hiện chỉnh thông số theo ngữ cảnh: tách đợt (chạy báo PARAM_CHURN, dừng chỉ log, chạy lại đối chiếu điều kiện đúc)."""
        try:
            rows = self.db.read_query("param_changes_recent")
        except Exception as exc:
            if not self._warned_param_view:
                self._warned_param_view = True
                self.log.warning("Bỏ qua quét param_changes_recent (có thể chưa chạy 84_AgentThongSoKhuon.sql): %s", exc)
            return 0

        gap_min = float(self.cfg.get("param_burst_gap_min", 5))
        burst_thresh = int(self.cfg.get("param_burst_threshold", 4))
        run_shots = int(self.cfg.get("param_run_shots_15", 3))
        stable_shots = int(self.cfg.get("cond_stable_shots", 20))
        pdiff_lookback_h = max(8, int(self.cfg.get("param_diff_lookback_h", 24)))
        by_machine = group_param_bursts(rows, gap_min, run_shots)

        cutoff_2h = now - timedelta(hours=2)
        rd_wins = self._rd_trial_windows()
        require_std = bool(self.cfg.get("param_diff_require_std", True))
        added = 0
        stopped_bursts_cnt = 0
        restart_candidates: list[dict[str, Any]] = []

        for mc, bursts in by_machine.items():
            wins = rd_wins.get(mc.upper())
            if wins:
                bursts = [b for b in bursts if not _in_rd_window(wins, b["first_at"], b["last_at"])]
                if not bursts:
                    continue
            # Quy tắc 3: đang chạy (bỏ qua trong 45 phút đầu sau lắp khuôn)
            run_bursts = [b for b in bursts if b["running"] and not b["after_mount"] and b["last_at"] >= cutoff_2h]
            if len(run_bursts) >= burst_thresh:
                change_cnt = sum(b["changes"] for b in run_bursts)
                combined: Counter[str] = Counter()
                for b in run_bursts:
                    combined.update(b["params"])
                parts: list[str] = []
                cur_len = 0
                for pname, pcnt in combined.most_common():
                    item = f"{pname}({pcnt})"
                    add_len = len(item) + (2 if parts else 0)
                    if cur_len + add_len > 300:
                        break
                    parts.append(item)
                    cur_len += add_len
                top_params = ", ".join(parts) if parts else ""
                if not top_params and combined:
                    pname, pcnt = combined.most_common(1)[0]
                    top_params = f"{pname}({pcnt})"[:300]
                first_at = min(b["first_at"] for b in run_bursts)
                last_at = max(b["last_at"] for b in run_bursts)
                eid = self.db.enqueue_event(
                    source="WATCHER",
                    event_type="PARAM_CHURN",
                    machine_code=mc,
                    dedup_key=f"PCHN:{mc}",
                    dedup_window_min=240,
                    payload={
                        "machineCode": mc,
                        "burstCount2h": len(run_bursts),
                        "changeCount2h": change_cnt,
                        "distinctParams": len(combined),
                        "topParams": top_params,
                        "TenThongSo": ", ".join(f"{ten_tham_so(p)}({c})" for p, c in combined.most_common()[:10]),
                        "topParamDetails": [
                            {"paramName": p, "TenThongSo": ten_tham_so(p), "count": c}
                            for p, c in combined.most_common()[:10]
                        ],
                        "firstAt": first_at.strftime("%Y-%m-%d %H:%M:%S"),
                        "lastAt": last_at.strftime("%Y-%m-%d %H:%M:%S"),
                        "mode": "RUNNING",
                    },
                )
                if eid is not None:
                    added += 1
                    self.log.info("Phát hiện chỉnh thông số khi đang chạy máy %s (%d đợt, %d lần / 2h) -> EventId=%d", mc, len(run_bursts), change_cnt, eid)

            # Quy tắc 4: đếm đợt chỉnh lúc đang dừng (không tạo sự kiện/cảnh báo)
            stopped_bursts_cnt += sum(1 for b in bursts if not b["running"])

            # Quy tắc 5: tìm chuỗi burst dừng liên tiếp cuối cùng của máy (không xen burst running, bỏ nếu có after_mount)
            seq: list[dict[str, Any]] = []
            for b in reversed(bursts):
                if not b["running"]:
                    seq.append(b)
                elif seq:
                    break
            seq.reverse()
            if seq and not any(b["after_mount"] for b in seq):
                try:
                    hw = self.db.last_outbox_created_at(mc, "PARAM_DIFF|", hours=pdiff_lookback_h)
                except Exception as exc:
                    if not self._warned_outbox_hw:
                        self._warned_outbox_hw = True
                        self.log.warning("Bỏ qua kiểm tra mốc PARAM_DIFF đã báo: %s", exc)
                    continue
                if hw is not None:
                    seq = [b for b in seq if b["first_at"] > hw]
                if not seq:
                    continue
                ep_first = seq[0]["first_at"]
                ep_last = seq[-1]["last_at"]
                dk = f"PARAM_DIFF|{mc}|{ep_last:%Y%m%d%H%M}"
                if dk not in self._pdiff_done:
                    restart_candidates.append(
                        {
                            "mc": mc,
                            "ep_first": ep_first,
                            "ep_last": ep_last,
                            "dedup_key": dk,
                            "truncated_head": (ep_first - (now - timedelta(hours=6))).total_seconds() < gap_min * 60.0,
                        }
                    )

        if stopped_bursts_cnt:
            self.log.info("Ghi nhận %d đợt chỉnh thông số lúc máy đang dừng (không phát cảnh báo).", stopped_bursts_cnt)

        if restart_candidates:
            hang_by_mc: dict[str, str] = {}
            try:
                for mr in self.db.read_query("machines_now"):
                    m_code = str(mr.get("Code") or "").strip()
                    if m_code:
                        hang_by_mc[m_code] = hang_may(mr.get("TemplateCode"))
            except Exception:
                pass
            for cand in restart_candidates:
                mc = cand["mc"]
                ep_first = cand["ep_first"]
                ep_last = cand["ep_last"]
                dk = cand["dedup_key"]
                if dk in self._pdiff_done:
                    continue
                try:
                    cnt_rows = self.db.read_query("shots_since_count", {"machine_code": mc, "since": ep_last})
                except Exception as exc:
                    if not self._warned_shots_count:
                        self._warned_shots_count = True
                        self.log.warning("Bỏ qua đối chiếu shot sau chỉnh thông số: %s", exc)
                    continue
                shot_cnt = int((cnt_rows[0].get("N") if cnt_rows else 0) or 0)
                if shot_cnt < stable_shots:
                    continue
                if dk in self._pdiff_done or self.db.outbox_exists(dk):
                    self._pdiff_done.add(dk)
                    continue
                try:
                    diff_rows = self.db.read_query("cond_diff", {"machine_code": mc, "before": ep_first})
                except Exception as exc:
                    if not self._warned_cond_diff:
                        self._warned_cond_diff = True
                        self.log.warning("Bỏ qua fn_AgentCondDiff (có thể chưa chạy 84_AgentThongSoKhuon.sql): %s", exc)
                    continue
                self._pdiff_done.add(dk)
                if not diff_rows:
                    self.log.info("Máy %s chạy lại sau chỉnh dừng (%d shot): thông số đã trả về như bản cũ.", mc, shot_cnt)
                    continue

                n = len(diff_rows)
                mold_code = str(diff_rows[0].get("MoldCode") or "-")
                ref_is_std = bool(diff_rows[0].get("RefIsStd"))
                if require_std and not ref_is_std:
                    self.log.info("Bỏ qua PARAM_DIFF máy %s (%d thông số): khuôn %s chưa có bản chuẩn duyệt (RefIsStd=0).", mc, n, mold_code)
                    continue
                ref_ts = _parse_ts(diff_rows[0].get("RefTs"))
                ref_ts_str = ref_ts.strftime("%d/%m %H:%M") if ref_ts else str(diff_rows[0].get("RefTs") or "-")
                ref_kind = "bản chuẩn" if ref_is_std else "bản gần nhất"
                ep_range = (
                    f"{ep_first:%H:%M}–{ep_last:%H:%M}"
                    if ep_first.date() == ep_last.date()
                    else f"{ep_first:%d/%m %H:%M}–{ep_last:%d/%m %H:%M}"
                )
                header = [
                    f"Khuôn: {mold_code} | Chỉnh lúc máy dừng: {ep_range}",
                    f"So với {ref_kind} ({ref_ts_str}): khác {n} thông số, đã chạy {shot_cnt} shot.",
                ]
                if cand.get("truncated_head"):
                    header.append(f"(Có thể đã chỉnh từ trước {ep_first:%H:%M}.)")
                diff_lines = [
                    f"- **{ten_tham_so(r.get('ParamName'))}**: {_fmt_num(r.get('RefValue'))} → {_fmt_num(r.get('CurValue'))}"
                    for r in diff_rows[:15]
                ]
                if n > 15:
                    diff_lines.append(f"... và {n - 15} thông số khác.")
                footer = "Việc cần làm: QC kiểm sản phẩm đầu; nếu thông số mới là đúng thì đặt làm bản chuẩn ở trang Điều kiện đúc."
                body_md = "\n".join(header + diff_lines + [footer])
                while len(body_md) > 1500 and len(diff_lines) > 1:
                    diff_lines.pop()
                    body_md = "\n".join(header + diff_lines + [footer])
                body_md = body_md[:1500]
                hang = hang_by_mc.get(mc, "")
                mc_title = f"{mc} ({hang})" if hang else mc
                title = f"{mc_title}: chạy lại sau khi chỉnh {n} thông số"
                oid = self.db.publish_outbox(
                    kind="ALERT",
                    severity="WARN",
                    title=title,
                    body_md=body_md,
                    dedup_key=dk,
                    machine_code=mc,
                )
                if self.mem is not None:
                    self.mem.append_outbox_log(
                        {
                            "outbox_id": oid,
                            "kind": "ALERT",
                            "severity": "WARN",
                            "dedup_key": dk,
                            "machine_code": mc,
                            "ref_task_id": None,
                            "title": title[:160],
                        }
                    )
                added += 1
                self.log.info("Cảnh báo PARAM_DIFF máy %s (%d thông số khác %s) -> OutboxId=%d", mc, n, ref_kind, oid)

        return added

    def _scan_escalations(self, now: datetime) -> int:
        """Leo thang các tình huống dừng kéo dài / thiếu chi tiết / RESOLVED nhưng vẫn dừng / dừng nhấp nhả."""
        try:
            rows = self.db.read_query("escalations")
        except Exception as exc:
            self.log.warning("Bỏ qua quét escalations (có thể chưa chạy 74_AgentMes_LeoThang.sql): %s", exc)
            return 0
        added = 0
        for r in rows:
            mc = str(r["MachineCode"])
            kind = str(r.get("EscKind") or "DETAIL_MISSING_LONG")
            lvl = str(r.get("EscLevel") or "WARN").upper()
            reason_up = str(r.get("ReasonCode") or "").strip().upper()
            if kind in ("STALE_INCIDENT", "DETAIL_MISSING_LONG") and reason_up in ("NHANSU", "THUKHUON"):
                continue
            ev_id = r.get("EventId")
            if kind == "INTERMITTENT_STOP":
                dk = f"ESC:INTERMITTENT_STOP:{mc}"
                win = 240
            else:
                # Mỗi đợt dừng (EventId) chỉ nhắc tối đa 1 lần ở WARN và leo thang đúng 1 lần khi chạm HIGH
                dk = f"ESC:{kind}:{lvl}:{mc}:{ev_id}"
                win = 2880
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
