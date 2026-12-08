# -*- coding: utf-8 -*-
"""
Tự động chụp số liệu hằng ngày (notes/metrics/YYYY-MM-DD.json) và tổng hợp
hồ sơ máy/khuôn bằng Python (0 token LLM) vào wiki/profiles/.
"""
from __future__ import annotations

import json
import os
import re
from collections import Counter, defaultdict
from datetime import date, datetime, timedelta
from decimal import Decimal
from pathlib import Path
from typing import Any

from . import qc_kakao
from .filter import PLANNED_CODES
from .memory_io import MemoryStore

MAX_PROFILE_BYTES = 8 * 1024
MAX_SUMMARY_BYTES = 6 * 1024
SNAPSHOT_KEEP_DAYS = 45
STALE_PROFILE_DAYS = 60

_DAY_FILE_RE = re.compile(r"^(\d{4}-\d{2}-\d{2})\.json$")


def _safe_name(name: str) -> str:
    s = re.sub(r"[^A-Za-z0-9_.-]", "_", (name or "").strip()).strip(".")
    return s or "UNKNOWN"


def _atomic_write_text(path: Path, content: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(f".{path.name}.tmp.{os.getpid()}")
    tmp.write_text(content, encoding="utf-8", newline="\n")
    os.replace(tmp, path)


def _json_default(obj: Any) -> Any:
    if isinstance(obj, Decimal):
        return float(obj)
    if isinstance(obj, datetime):
        return obj.strftime("%Y-%m-%d %H:%M:%S")
    if isinstance(obj, date):
        return obj.strftime("%Y-%m-%d")
    return str(obj)


def _as_float(val: Any) -> float | None:
    if val is None:
        return None
    try:
        return float(val)
    except (TypeError, ValueError):
        return None


def _as_int(val: Any, default: int = 0) -> int:
    if val is None or isinstance(val, bool):
        return default
    try:
        return int(round(float(val)))
    except (TypeError, ValueError):
        return default


def _fmt_pct(ratio: Any, digits: int = 1) -> str:
    v = _as_float(ratio)
    if v is None:
        return "-"
    return f"{v * 100.0:.{digits}f}%"


def _fmt_num(val: Any, digits: int = 2) -> str:
    v = _as_float(val)
    if v is None:
        return "-"
    s = f"{v:.{digits}f}".rstrip("0").rstrip(".")
    return s or "0"


def _snap_rows(snap: dict[str, Any], key: str) -> list[dict[str, Any]]:
    val = snap.get(key)
    return val if isinstance(val, list) else []


def _clip_reason_label(label: str, max_len: int = 50) -> str:
    s = (label or "").strip()
    if len(s) <= max_len:
        return s
    cut = s[:max_len]
    if max_len < len(s) and s[max_len] != " " and " " in cut:
        cut = cut.rsplit(" ", 1)[0]
    cut = cut.rstrip(" /-,;:(")
    if cut.count("(") > cut.count(")"):
        return cut + "…)"
    return cut + "…"


def _fit_utf8_bytes(header: list[str], sections: list[list[str]], max_bytes: int) -> str:
    def _render(secs: list[list[str]]) -> str:
        blocks = [header, *[s for s in secs if s]]
        return "\n\n".join("\n".join(blk) for blk in blocks).rstrip() + "\n"

    text = _render(sections)
    if len(text.encode("utf-8")) <= max_bytes:
        return text

    work = [list(s) for s in sections if s]
    while work:
        # Cắt từ cuối mục dưới cùng lên trên
        last = work[-1]
        if len(last) > 2:
            last.pop()
        else:
            work.pop()
        cand = _render(work)
        if len(cand.encode("utf-8")) <= max_bytes:
            return cand

    raw = "\n".join(header).encode("utf-8")[: max(16, max_bytes - 32)]
    return raw.decode("utf-8", errors="ignore").rstrip() + "\n...[đã rút gọn]\n"


def _read_qc_head(path: Path, max_lines: int = 15) -> list[str]:
    if not path.exists() or not path.is_file():
        return []
    lines = path.read_text(encoding="utf-8-sig", errors="ignore").splitlines()
    return [ln.rstrip() for ln in lines[:max_lines] if ln.strip()]


def _load_qc_model_heads(mem_root: Path) -> dict[str, list[str]]:
    mdir = mem_root / "qc" / "models"
    out: dict[str, list[str]] = {}
    if not mdir.exists() or not mdir.is_dir():
        return out
    for p in sorted(mdir.glob("*.md")):
        head = _read_qc_head(p, 15)
        if not head:
            continue
        out[p.stem.upper()] = head
        out[_safe_name(p.stem).upper()] = head
    return out


def save_daily_snapshot(db, mem_root: Path | MemoryStore, day_iso: str) -> Path:
    """Chụp số liệu hằng ngày ra notes/metrics/<day_iso>.json và dọn ảnh cũ > 45 ngày."""
    mem_obj = mem_root if hasattr(mem_root, "lock") else MemoryStore(Path(mem_root))
    mroot = Path(mem_obj.root)
    metrics_dir = mroot / "notes" / "metrics"
    out_path = metrics_dir / f"{_safe_name(day_iso)}.json"

    today_date = datetime.now().date()
    today_iso = today_date.strftime("%Y-%m-%d")
    is_today = day_iso == today_iso
    try:
        target_date = datetime.strptime(day_iso, "%Y-%m-%d").date()
        days_back = max(2, min(31, (today_date - target_date).days + 1))
    except ValueError:
        days_back = 2

    snap: dict[str, Any] = {
        "day": day_iso,
        "saved_at": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
    }

    dated_queries: list[tuple[str, str, dict[str, Any]]] = [
        ("oee_daily", "oee_daily", {"days": days_back, "group_by": "machine_day"}),
        ("reject_summary", "reject_summary", {"days": days_back, "group_by": "day"}),
    ]
    for key, qname, qparams in dated_queries:
        try:
            rows = db.read_query(qname, qparams)
            snap[key] = [r for r in rows if str(r.get("ShiftDate") or "")[:10] == day_iso]
        except Exception as exc:
            snap[key] = {"error": str(exc)}

    if is_today:
        dt_limit = 500
        try:
            dt_rows = db.read_query("downtime_24h", {"limit": dt_limit})
            snap["downtime_24h"] = dt_rows
            if isinstance(dt_rows, list) and len(dt_rows) == dt_limit:
                snap["downtime_24h_truncated"] = True
        except Exception as exc:
            snap["downtime_24h"] = {"error": str(exc)}

        today_only_queries: list[tuple[str, str, dict[str, Any] | None]] = [
            ("critical_alarms", "critical_alarms", None),
            ("escalations", "escalations", None),
            ("mold_counters", "mold_counters", {"only_due": False}),
            ("mold_on_machine", "mold_on_machine", None),
            ("production_orders", "production_orders", {"scope": "all"}),
        ]
        for key, qname, qparams in today_only_queries:
            try:
                snap[key] = db.read_query(qname, qparams)
            except Exception as exc:
                snap[key] = {"error": str(exc)}
    else:
        # Khóa cửa sổ tương đối chỉ lưu ở snapshot hôm nay; hôm qua đặt null nếu file chưa có
        snap["downtime_24h"] = None
        snap["critical_alarms"] = None
        snap["escalations"] = None

    with mem_obj.lock():
        metrics_dir.mkdir(parents=True, exist_ok=True)
        if not is_today and out_path.exists():
            try:
                prev_obj = json.loads(out_path.read_text(encoding="utf-8-sig"))
            except Exception:
                prev_obj = None
            if isinstance(prev_obj, dict):
                for keep_k in (
                    "downtime_24h",
                    "downtime_24h_truncated",
                    "critical_alarms",
                    "escalations",
                    "mold_counters",
                    "mold_on_machine",
                    "production_orders",
                ):
                    if keep_k in prev_obj:
                        snap[keep_k] = prev_obj[keep_k]

        _atomic_write_text(out_path, json.dumps(snap, ensure_ascii=False, indent=2, default=_json_default) + "\n")

        cutoff = datetime.now().date() - timedelta(days=SNAPSHOT_KEEP_DAYS)
        for p in metrics_dir.glob("*.json"):
            m = _DAY_FILE_RE.match(p.name)
            if not m:
                continue
            try:
                d = datetime.strptime(m.group(1), "%Y-%m-%d").date()
            except ValueError:
                continue
            if d < cutoff:
                try:
                    p.unlink()
                except Exception:
                    pass
    return out_path


def _load_recent_snapshots(mem_root: Path, days: int, log) -> list[tuple[str, dict[str, Any]]]:
    metrics_dir = mem_root / "notes" / "metrics"
    if not metrics_dir.exists() or not metrics_dir.is_dir():
        return []
    dated: list[tuple[str, Path]] = []
    for p in metrics_dir.glob("*.json"):
        m = _DAY_FILE_RE.match(p.name)
        if m:
            dated.append((m.group(1), p))
    dated.sort(key=lambda x: x[0])
    chosen = dated[-max(1, int(days)) :]
    out: list[tuple[str, dict[str, Any]]] = []
    for day_str, p in chosen:
        try:
            obj = json.loads(p.read_text(encoding="utf-8-sig"))
            if isinstance(obj, dict):
                out.append((day_str, obj))
        except Exception as exc:
            if log:
                log.warning("Lỗi đọc snapshot %s (bỏ qua): %s", p.name, exc)
    return out


def _prune_stale_profiles(profiles_dir: Path, active_files: dict[str, set[str]], log) -> None:
    cutoff_ts = (datetime.now() - timedelta(days=STALE_PROFILE_DAYS)).timestamp()
    for sub in ("machines", "molds"):
        d = profiles_dir / sub
        if not d.exists() or not d.is_dir():
            continue
        keep = active_files.get(sub, set())
        for p in d.glob("*.md"):
            if p.name in keep:
                continue
            try:
                if p.stat().st_mtime < cutoff_ts:
                    p.unlink()
            except Exception as exc:
                if log:
                    log.warning("Không xóa được hồ sơ cũ %s: %s", p, exc)


def build_profiles(db, mem, log, days: int = 30) -> dict[str, int]:
    """Đọc tối đa `days` snapshot + dữ liệu SQL hiện tại để sinh hồ sơ máy/khuôn (0 token)."""
    mem_root = mem.root if hasattr(mem, "root") else Path(mem)
    now_dt = datetime.now()
    now_str = now_dt.strftime("%Y-%m-%d %H:%M")
    today_iso = now_dt.strftime("%Y-%m-%d")
    snapshots = _load_recent_snapshots(mem_root, days, log)
    snap_count = len(snapshots)

    today_hhmm = now_str[11:16]
    any_dt_truncated = False
    for d_str, s_obj in snapshots:
        if d_str == today_iso and isinstance(s_obj.get("saved_at"), str):
            sa = s_obj["saved_at"].strip()
            if len(sa) >= 16:
                today_hhmm = sa[11:16]
        if bool(s_obj.get("downtime_24h_truncated")):
            any_dt_truncated = True
    today_note = f"số liệu ngày hôm nay tạm tính tới {today_hhmm}"
    dt_trunc_note = " (có thể thiếu – > 500 sự kiện/24h)" if any_dt_truncated else ""

    def _safe_query(qname: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        try:
            return db.read_query(qname, params)
        except Exception as exc:
            if log:
                log.warning("build_profiles bỏ qua query %s: %s", qname, exc)
            return []

    machines_now = _safe_query("machines_now")
    mold_on_now = _safe_query("mold_on_machine")
    mold_counters_now = _safe_query("mold_counters", {"only_due": False})
    oee_7d_rows = _safe_query("oee_daily", {"days": 7, "group_by": "machine_day"})

    # oee_daily dùng >= DATEADD(day, -7, today) nên có thể trả 8 ngày; lọc ShiftDate > hôm nay - 7
    cutoff_7d_iso = (now_dt.date() - timedelta(days=7)).strftime("%Y-%m-%d")
    oee7_raw_by_m: dict[str, list[dict[str, Any]]] = defaultdict(list)
    oee7_by_m: dict[str, dict[str, Any]] = {}
    for r in oee_7d_rows:
        mc = str(r.get("MachineCode") or "").strip()
        if not mc:
            continue
        if "ShiftDate" in r and r.get("ShiftDate") is not None:
            s_date = str(r.get("ShiftDate") or "")[:10]
            if s_date > cutoff_7d_iso:
                oee7_raw_by_m[mc].append(r)
        else:
            r_copy = dict(r)
            r_copy["Days"] = min(7, _as_int(r.get("Days")))
            oee7_by_m[mc] = r_copy

    for mc, rows_m in oee7_raw_by_m.items():
        valid_dates = sorted({str(r.get("ShiftDate") or "")[:10] for r in rows_m})[-7:]
        valid_set = set(valid_dates)
        kept = [r for r in rows_m if str(r.get("ShiftDate") or "")[:10] in valid_set]
        agg: dict[str, Any] = {
            "MachineCode": mc,
            "Days": len(valid_dates),
            "TotalParts": sum(_as_int(r.get("TotalParts")) for r in kept),
            "RejectParts": sum(_as_int(r.get("RejectParts")) for r in kept),
        }
        for col in ("Availability", "Performance", "Quality", "OEE"):
            vals = [
                (_as_float(r.get(col)), _as_float(r.get("PlannedSec")) or 0.0)
                for r in kept
                if _as_float(r.get(col)) is not None
            ]
            if not vals:
                agg[col] = None
            else:
                w_sum = sum(w for _, w in vals)
                agg[col] = (
                    sum(v * w for v, w in vals) / w_sum
                    if w_sum > 0
                    else sum(v for v, _ in vals) / len(vals)
                )
        oee7_by_m[mc] = agg

    mom_by_m = {str(r.get("MachineCode") or "").strip(): r for r in mold_on_now if r.get("MachineCode")}
    mc_now_by_code = {str(r.get("Code") or "").strip(): r for r in mold_counters_now if r.get("Code")}
    qc_model_heads = _load_qc_model_heads(mem_root)

    # Tổng hợp số liệu 30 ngày từ các snapshot (khử trùng theo ngày / khóa duy nhất, ưu tiên snapshot mới nhất)
    oee_by_m_day: dict[str, dict[str, float | None]] = defaultdict(dict)
    dt_dedup: dict[tuple[str, str], dict[str, Any]] = {}
    alarm_dedup: dict[tuple[str, ...], dict[str, Any]] = {}
    alarms_by_m: dict[str, dict[tuple[str, str], dict[str, Any]]] = defaultdict(dict)
    reject_by_m: dict[str, dict[tuple[str, str], dict[str, Any]]] = defaultdict(dict)
    esc_by_m: dict[str, list[tuple[str, dict[str, Any]]]] = defaultdict(list)

    mold_meta: dict[str, dict[str, Any]] = {}
    mold_machines: dict[str, dict[str, str]] = defaultdict(dict)
    mold_rejects: dict[str, dict[tuple[str, str], int]] = defaultdict(Counter)
    m_to_mold_by_day: dict[str, dict[str, tuple[str, str]]] = {}
    reject_by_sdate: dict[str, tuple[list[dict[str, Any]], dict[str, tuple[str, str]]]] = {}

    plant_dt: dict[str, dict[str, Any]] = {}
    plant_alarms: dict[str, dict[str, Any]] = {}
    plant_defects: Counter[str] = Counter()

    for day_str, snap in snapshots:
        for r in _snap_rows(snap, "oee_daily"):
            mc = str(r.get("MachineCode") or "").strip()
            s_date = str(r.get("ShiftDate") or day_str)[:10]
            if mc and s_date:
                oee_by_m_day[mc][s_date] = _as_float(r.get("OEE"))

        for d in _snap_rows(snap, "downtime_24h"):
            mc = str(d.get("MachineCode") or "").strip()
            if not mc:
                continue
            ev_id = d.get("FirstEventId")
            dk = (mc, f"id:{ev_id}" if ev_id is not None else f"ts:{d.get('StartTime') or day_str}")
            prev = dt_dedup.get(dk)
            if prev is None or (_as_float(d.get("StopSec")) or 0.0) >= (_as_float(prev.get("StopSec")) or 0.0):
                dt_dedup[dk] = d

        for a in _snap_rows(snap, "critical_alarms"):
            mc = str(a.get("MachineCode") or "").strip()
            if not mc:
                continue
            cat = str(a.get("AlarmCategory") or "OTHER")
            msg = str(a.get("AlarmMessage") or "").strip() or cat
            aid = a.get("Id") or a.get("AlarmId") or a.get("EventId")
            ts_raw = str(a.get("LastAt") or a.get("FirstAt") or a.get("StartTime") or "").strip()
            ak: tuple[str, ...] = (
                (mc, f"id:{aid}") if aid is not None else (mc, ts_raw or day_str, cat, msg)
            )
            cnt = _as_int(a.get("OccurrenceCount"), 1)
            occ_day = ts_raw[:10] if len(ts_raw) >= 10 and ts_raw[4:5] == "-" else day_str
            prev_a = alarm_dedup.get(ak)
            if prev_a is None:
                alarm_dedup[ak] = {
                    "mc": mc,
                    "cat": cat,
                    "msg": msg,
                    "count": cnt,
                    "days": {occ_day},
                    "last": occ_day,
                }
            else:
                if cnt > prev_a["count"]:
                    prev_a["count"] = cnt
                prev_a["days"].add(occ_day)
                if occ_day > prev_a["last"]:
                    prev_a["last"] = occ_day

        # Map máy -> khuôn tại ngày snapshot để nối phế phẩm theo máy
        day_m_to_mold: dict[str, tuple[str, str]] = {}
        for mm in _snap_rows(snap, "mold_on_machine"):
            m_code = str(mm.get("MachineCode") or "").strip()
            mold_c = str(mm.get("MoldCode") or "").strip()
            item_c = str(mm.get("ItemCode") or mm.get("MoldItem") or "").strip()
            if mold_c:
                if m_code:
                    day_m_to_mold[m_code] = (mold_c, item_c)
                    mold_machines[mold_c][m_code] = max(mold_machines[mold_c].get(m_code, ""), day_str)
                mold_meta.setdefault(
                    mold_c,
                    {
                        "Code": mold_c,
                        "Model": mm.get("MoldModel"),
                        "Item": item_c,
                        "ProductName": mm.get("ProductName"),
                    },
                )

        for mc_row in _snap_rows(snap, "mold_counters"):
            mold_c = str(mc_row.get("Code") or "").strip()
            if not mold_c:
                continue
            mold_meta[mold_c] = mc_row
            mounted_m = str(mc_row.get("MountedMachineCode") or "").strip()
            if mounted_m:
                mold_machines[mold_c][mounted_m] = max(mold_machines[mold_c].get(mounted_m, ""), day_str)
                day_m_to_mold.setdefault(mounted_m, (mold_c, str(mc_row.get("Item") or "")))

        if day_m_to_mold:
            m_to_mold_by_day[day_str] = day_m_to_mold

        rj_by_sdate: dict[str, list[dict[str, Any]]] = defaultdict(list)
        for rj in _snap_rows(snap, "reject_summary"):
            s_date = str(rj.get("ShiftDate") or day_str)[:10]
            if s_date:
                rj_by_sdate[s_date].append(rj)
        for s_date, rj_list in rj_by_sdate.items():
            m_map = day_m_to_mold or m_to_mold_by_day.get(s_date) or {}
            reject_by_sdate[s_date] = (rj_list, m_map)

        for es in _snap_rows(snap, "escalations"):
            mc = str(es.get("MachineCode") or "").strip()
            if mc:
                esc_by_m[mc].append((day_str, es))

    oee_trend: dict[str, list[tuple[str, float | None]]] = {
        mc: sorted(dmap.items()) for mc, dmap in oee_by_m_day.items()
    }

    for item in alarm_dedup.values():
        mc, cat, msg = item["mc"], item["cat"], item["msg"]
        st = alarms_by_m[mc].setdefault((cat, msg), {"count": 0, "days": set(), "last": ""})
        st["count"] += item["count"]
        st["days"].update(item["days"])
        if item["last"] > st["last"]:
            st["last"] = item["last"]

        pa = plant_alarms.setdefault(f"{cat}: {msg}", {"count": 0, "machines": set()})
        pa["count"] += item["count"]
        pa["machines"].add(mc)

    for s_date in sorted(reject_by_sdate):
        rj_list, m_map = reject_by_sdate[s_date]
        for rj in rj_list:
            mc = str(rj.get("MachineCode") or "").strip()
            df = str(rj.get("DefectType") or "(Chưa phân loại)").strip()
            kd = str(rj.get("Kind") or "").strip()
            qty = _as_int(rj.get("TotalQty"), 0)
            cnt = _as_int(rj.get("EntryCount"), 1)
            if mc:
                rs = reject_by_m[mc].setdefault((df, kd), {"qty": 0, "entries": 0})
                rs["qty"] += qty
                rs["entries"] += cnt
                if mc in m_map:
                    mold_c, item_c = m_map[mc]
                    mold_rejects[mold_c][(item_c or "-", df)] += qty
            plant_defects[df] += qty

    # Gộp downtime đã lọc trùng theo máy (tách sự cố / có kế hoạch) và chất lượng dữ liệu
    dt_unplanned_by_m: dict[str, dict[str, dict[str, Any]]] = defaultdict(dict)
    dt_planned_by_m: dict[str, dict[str, dict[str, Any]]] = defaultdict(dict)
    dq_by_m: dict[str, dict[str, Any]] = defaultdict(
        lambda: {"missing_min": 0.0, "missing_n": 0, "khac_min": 0.0, "khac_n": 0}
    )
    dq_plant = {"missing_min": 0.0, "missing_n": 0, "khac_min": 0.0, "khac_n": 0}
    for (mc, _), d in dt_dedup.items():
        rc = str(d.get("ReasonCode") or "").strip()
        rn = str(d.get("ReasonName") or "").strip()
        rc_upper = rc.upper()
        is_planned = bool(d.get("IsPlanned") or d.get("isPlanned")) or (rc_upper in PLANNED_CODES)
        is_missing = not rc and (not rn or rn.lower() in ("chưa nhập lý do", "(chưa nhập lý do)"))
        label = f"{rc} ({rn})" if rc and rn else (rn or rc or "Chưa nhập lý do")
        mins = (_as_float(d.get("StopSec")) or 0.0) / 60.0
        st_time = str(d.get("StartTime") or "")

        if is_planned:
            p_key = rc_upper or rn or "KẾ HOẠCH"
            pst = dt_planned_by_m[mc].setdefault(p_key, {"min": 0.0, "n": 0})
            pst["min"] += mins
            pst["n"] += 1
        else:
            ust = dt_unplanned_by_m[mc].setdefault(label, {"min": 0.0, "n": 0, "last": ""})
            ust["min"] += mins
            ust["n"] += 1
            if st_time > ust["last"]:
                ust["last"] = st_time

            pd = plant_dt.setdefault(label, {"min": 0.0, "n": 0, "machines": set()})
            pd["min"] += mins
            pd["n"] += 1
            pd["machines"].add(mc)

        if is_missing:
            dq_by_m[mc]["missing_min"] += mins
            dq_by_m[mc]["missing_n"] += 1
            dq_plant["missing_min"] += mins
            dq_plant["missing_n"] += 1
        elif rc_upper == "KHAC":
            dq_by_m[mc]["khac_min"] += mins
            dq_by_m[mc]["khac_n"] += 1
            dq_plant["khac_min"] += mins
            dq_plant["khac_n"] += 1

    # Cập nhật thông tin khuôn hiện tại
    for mm in mold_on_now:
        mold_c = str(mm.get("MoldCode") or "").strip()
        m_code = str(mm.get("MachineCode") or "").strip()
        if mold_c:
            if m_code:
                mold_machines[mold_c][m_code] = now_str[:10]
            if mold_c not in mold_meta:
                mold_meta[mold_c] = {
                    "Code": mold_c,
                    "Model": mm.get("MoldModel"),
                    "Item": mm.get("ItemCode") or mm.get("MoldItem"),
                    "ProductName": mm.get("ProductName"),
                }
    for mold_c, mc_row in mc_now_by_code.items():
        mold_meta[mold_c] = mc_row
        mounted_m = str(mc_row.get("MountedMachineCode") or "").strip()
        if mounted_m:
            mold_machines[mold_c][mounted_m] = now_str[:10]

    # Chuẩn bị sinh file
    profiles_dir = mem_root / "wiki" / "profiles"
    machines_dir = profiles_dir / "machines"
    molds_dir = profiles_dir / "molds"
    written_machines: set[str] = set()
    written_molds: set[str] = set()
    summary_machine_rows: list[tuple[int, float, float, str, str]] = []
    inactive_machines: list[str] = []

    machine_files_content: list[tuple[Path, str]] = []
    for m in machines_now:
        code = str(m.get("Code") or "").strip()
        if not code:
            continue
        fname = f"{_safe_name(code)}.md"
        written_machines.add(fname)

        mom = mom_by_m.get(code) or {}
        mold_code = str(mom.get("MoldCode") or m.get("MoldCode") or "-").strip() or "-"
        item_code = str(mom.get("ItemCode") or mom.get("MoldItem") or "").strip()
        o7 = oee7_by_m.get(code) or {}

        header = [
            f"# Hồ sơ máy {code} (tự sinh {now_str}, nguồn: {snap_count} ngày snapshot; {today_note})",
            f"- Khu vực: `{m.get('Area') or '-'}` | Trạng thái: `{m.get('StatusName') or '-'}`"
            + (f" ({_as_int(m.get('StopMin'))}p)" if _as_int(m.get("StopMin")) > 0 else ""),
            f"- Khuôn đang lắp: `{mold_code}`" + (f" · Item `{item_code}`" if item_code else "")
            + (f" · Cycle: `{_fmt_num(m.get('LastCycleSec'), 2)}s` / chuẩn `{_fmt_num(m.get('StdCycleSec'), 2)}s`"
               if m.get("LastCycleSec") or m.get("StdCycleSec") else ""),
        ]
        if m.get("AlarmText"):
            header.append(f"- Alarm hiện tại: {str(m['AlarmText'])[:120]}")

        sec_oee = ["## OEE 7 ngày & xu hướng"]
        if o7:
            sec_oee.append(
                f"- TB 7 ngày ({_as_int(o7.get('Days'))} ngày): OEE **{_fmt_pct(o7.get('OEE'))}** "
                f"(A {_fmt_pct(o7.get('Availability'))} · P {_fmt_pct(o7.get('Performance'))} · Q {_fmt_pct(o7.get('Quality'))}), "
                f"SP {_as_int(o7.get('TotalParts')):,} / Phế {_as_int(o7.get('RejectParts')):,}"
            )
        else:
            sec_oee.append("- TB 7 ngày: chưa có số liệu OEE.")
        trend_pts = [f"{d[5:]}:{_fmt_pct(v)}" for d, v in oee_trend.get(code, [])[-14:] if v is not None]
        if trend_pts:
            sec_oee.append("- Xu hướng ngày: " + " | ".join(trend_pts))

        dt_unplanned_sorted = sorted(
            dt_unplanned_by_m.get(code, {}).items(),
            key=lambda kv: (-kv[1]["min"], -kv[1]["n"], kv[0]),
        )[:5]
        dt_planned_sorted = sorted(
            dt_planned_by_m.get(code, {}).items(),
            key=lambda kv: (-kv[1]["min"], -kv[1]["n"], kv[0]),
        )
        sec_dt = [f"## Top lý do dừng sự cố (30 ngày){dt_trunc_note}"]
        if dt_unplanned_sorted:
            for lbl, st in dt_unplanned_sorted:
                sec_dt.append(f"- {lbl}: {st['min']:.0f} phút ({st['n']} lần, gần nhất {st['last'][:16]})")
        else:
            sec_dt.append("- Chưa ghi nhận dừng sự cố trong snapshot.")
        if dt_planned_sorted:
            planned_total = sum(st["min"] for _, st in dt_planned_sorted)
            planned_detail = ", ".join(f"{pk}: {st['min']:.0f} phút" for pk, st in dt_planned_sorted)
            sec_dt.append(f"- Dừng có kế hoạch: tổng {planned_total:.0f} phút ({planned_detail})")
        else:
            sec_dt.append("- Dừng có kế hoạch: tổng 0 phút")

        al_sorted = sorted(alarms_by_m.get(code, {}).items(), key=lambda kv: (-kv[1]["count"], kv[0][1]))[:5]
        sec_al = ["## Alarm nghiêm trọng lặp (30 ngày)"]
        if al_sorted:
            for (cat, msg), st in al_sorted:
                sec_al.append(f"- [{cat}] {msg[:90]}: {st['count']} lần/{len(st['days'])} ngày (cuối {st['last']})")
        else:
            sec_al.append("- Không có alarm nghiêm trọng.")

        rj_sorted = sorted(reject_by_m.get(code, {}).items(), key=lambda kv: (-kv[1]["qty"], kv[0][0]))[:5]
        sec_rj = ["## Phế phẩm top lỗi (30 ngày)"]
        if rj_sorted:
            for (df, kd), st in rj_sorted:
                kd_tag = f" ({kd})" if kd else ""
                sec_rj.append(f"- {df}{kd_tag}: {st['qty']:,} sp ({st['entries']} lượt)")
        else:
            sec_rj.append("- Chưa ghi nhận phế phẩm trong snapshot.")

        sec_esc = ["## Leo thang gần đây"]
        esc_recent = sorted(esc_by_m.get(code, []), key=lambda x: x[0], reverse=True)[:5]
        if esc_recent:
            for day_s, es in esc_recent:
                sec_esc.append(
                    f"- {day_s}: [{es.get('EscLevel') or '-'}] {es.get('EscKind') or '-'} "
                    f"({_as_int(es.get('StopMin'))}p, {es.get('ReasonCode') or '-'})"
                )
        else:
            sec_esc.append("- Không có leo thang gần đây.")

        qc_head = _read_qc_head(mem_root / "qc" / "machines" / f"{qc_kakao._safe_filename(code)}.md", 15)
        if not qc_head:
            qc_head = _read_qc_head(mem_root / "qc" / "machines" / f"{_safe_name(code)}.md", 15)
        sec_qc: list[str] = []
        if qc_head:
            sec_qc = ["## Trích QC Kakao (tối đa 15 dòng)", *qc_head]

        content = _fit_utf8_bytes(header, [sec_oee, sec_dt, sec_al, sec_rj, sec_esc, sec_qc], MAX_PROFILE_BYTES)
        machine_files_content.append((machines_dir / fname, content))

        # Chuẩn bị dòng _TONG_HOP.md
        oee_val = _as_float(o7.get("OEE"))
        tot_parts = _as_int(o7.get("TotalParts"))
        rej_parts = _as_int(o7.get("RejectParts"))
        if not o7 or tot_parts <= 0:
            inactive_machines.append(code)
            continue

        rej_pct_s = f"{(rej_parts * 100.0 / tot_parts):.1f}%"
        top1_dt_lbl, top1_dt_st = dt_unplanned_sorted[0] if dt_unplanned_sorted else ("-", {"min": 0.0})
        al_total = sum(st["count"] for st in alarms_by_m.get(code, {}).values())
        dt_total_min = sum(st["min"] for st in dt_unplanned_by_m.get(code, {}).values())
        top1_short = f"{_clip_reason_label(top1_dt_lbl)} ({top1_dt_st['min']:.0f}p)" if dt_unplanned_sorted else "-"
        line_sum = (
            f"- {code}: OEE 7n {_fmt_pct(oee_val)} | Dừng #1: {top1_short} | "
            f"Alarm: {al_total} | Phế: {rej_pct_s}"
        )
        summary_machine_rows.append(
            (0 if oee_val is not None else 1, oee_val if oee_val is not None else 999.0, -dt_total_min, code, line_sum)
        )

    mold_files_content: list[tuple[Path, str]] = []
    for mold_code in sorted(mold_meta):
        info = mold_meta[mold_code]
        fname = f"{_safe_name(mold_code)}.md"
        written_molds.add(fname)

        model = str(info.get("Model") or "-").strip() or "-"
        item = str(info.get("Item") or "-").strip() or "-"
        pname = str(info.get("ProductName") or "").strip()
        maint_pct = _as_float(info.get("MaintPct"))
        shots_pm = info.get("ShotsSinceMaint")
        interval = info.get("MaintIntervalShots")
        mounted_now = str(info.get("MountedMachineCode") or "-").strip() or "-"

        header = [
            f"# Hồ sơ khuôn {mold_code} (tự sinh {now_str}, nguồn: {snap_count} ngày snapshot; {today_note})",
            f"- Model: `{model}` | Item: `{item}`" + (f" | SP: {pname}" if pname else ""),
            f"- Bảo dưỡng (PM): **{_fmt_pct(maint_pct)}** ({_as_int(shots_pm):,} / {_as_int(interval):,} shot)"
            if maint_pct is not None else "- Bảo dưỡng (PM): chưa có số bộ đếm",
            f"- Máy đang lắp: `{mounted_now}`",
        ]

        m_hist = mold_machines.get(mold_code, {})
        sec_mach = ["## Máy đã/đang lắp (30 ngày)"]
        if m_hist:
            for mc_c, last_d in sorted(m_hist.items(), key=lambda kv: (kv[1], kv[0]), reverse=True):
                sec_mach.append(f"- `{mc_c}` (ghi nhận đến {last_d})")
        else:
            sec_mach.append("- Chưa ghi nhận lắp máy trong 30 ngày qua.")

        sec_rj = ["## Phế phẩm theo item/lỗi (nối qua máy lắp khuôn, 30 ngày)"]
        mrj = mold_rejects.get(mold_code)
        if mrj:
            for (itm_c, df), qty in mrj.most_common(8):
                sec_rj.append(f"- Item `{itm_c}` · {df}: {qty:,} sp")
        else:
            sec_rj.append("- Chưa nối được dữ liệu phế phẩm cho khuôn này.")

        qc_head = qc_model_heads.get(model.upper()) or qc_model_heads.get(_safe_name(model).upper()) or []
        sec_qc: list[str] = []
        if qc_head:
            sec_qc = [f"## Trích QC model {model} (tối đa 15 dòng)", *qc_head]

        content = _fit_utf8_bytes(header, [sec_mach, sec_rj, sec_qc], MAX_PROFILE_BYTES)
        mold_files_content.append((molds_dir / fname, content))

    # Tạo _TONG_HOP.md (<= 6 KB)
    summary_machine_rows.sort(key=lambda x: (x[0], x[1], x[2], x[3]))
    day_range = f"{snapshots[0][0]} → {snapshots[-1][0]}" if snapshots else "chưa có"
    sum_header = [
        f"# Tổng hợp hồ sơ máy & khuôn (tự sinh {now_str}, nguồn: {snap_count} ngày snapshot: {day_range}; {today_note})",
    ]
    sec_sum_m = ["## Xếp hạng máy (tệ nhất trước)", *[x[4] for x in summary_machine_rows]]
    if inactive_machines:
        sec_sum_m.append(f"- Không chạy / chưa có dữ liệu 7 ngày: {', '.join(sorted(inactive_machines))}")
    if not summary_machine_rows and not inactive_machines:
        sec_sum_m.append("- Chưa có danh sách máy.")

    due_molds = [
        mc_row for mc_row in mold_counters_now
        if (_as_float(mc_row.get("MaintPct")) or 0.0) >= 0.90 or _as_int(mc_row.get("MaintLevel"), 0) >= 1
    ]
    due_molds.sort(key=lambda r: -(_as_float(r.get("MaintPct")) or 0.0))
    sec_sum_pm = ["## Khuôn sắp / quá hạn PM (>= 90%)"]
    if due_molds:
        for r in due_molds[:20]:
            sec_sum_pm.append(
                f"- {r.get('Code')}: {_fmt_pct(r.get('MaintPct'))} "
                f"({_as_int(r.get('ShotsSinceMaint')):,}/{_as_int(r.get('MaintIntervalShots')):,}) "
                f"— máy {r.get('MountedMachineCode') or 'chưa lắp'}"
            )
    else:
        sec_sum_pm.append("- Không có khuôn nào >= 90% PM.")

    issues: list[tuple[float, str]] = []
    for lbl, st in plant_dt.items():
        issues.append((st["min"], f"[Dừng] {lbl}: {st['min']:.0f}p ({st['n']} lần, {len(st['machines'])} máy)"))
    for lbl, st in plant_alarms.items():
        issues.append((st["count"] * 30.0, f"[Alarm] {lbl[:65]}: {st['count']} lần ({len(st['machines'])} máy)"))
    for df, qty in plant_defects.items():
        issues.append((float(qty), f"[Phế] {df}: {qty:,} sp"))
    issues.sort(key=lambda x: -x[0])
    sec_sum_iss = [f"## 5 vấn đề lặp nhiều nhất toàn xưởng (30 ngày){dt_trunc_note}"]
    if issues:
        for _, line in issues[:5]:
            sec_sum_iss.append(f"- {line}")
    else:
        sec_sum_iss.append("- Chưa đủ dữ liệu snapshot.")

    dq_rows = [
        (st["missing_min"] + st["khac_min"], st["missing_n"] + st["khac_n"], mc, st)
        for mc, st in dq_by_m.items()
        if (st["missing_n"] + st["khac_n"]) > 0
    ]
    dq_rows.sort(key=lambda x: (-x[0], -x[1], x[2]))
    sec_sum_dq = [f"## Chất lượng dữ liệu (30 ngày){dt_trunc_note}"]
    if dq_rows:
        sec_sum_dq.append(
            f"- Toàn xưởng: Chưa nhập lý do {dq_plant['missing_min']:.0f} phút ({dq_plant['missing_n']} lần) | "
            f"KHAC {dq_plant['khac_min']:.0f} phút ({dq_plant['khac_n']} lần)"
        )
        for _, _, mc, st in dq_rows[:5]:
            parts_dq: list[str] = []
            if st["missing_n"] > 0:
                parts_dq.append(f"Chưa nhập lý do {st['missing_min']:.0f}p ({st['missing_n']} lần)")
            if st["khac_n"] > 0:
                parts_dq.append(f"KHAC {st['khac_min']:.0f}p ({st['khac_n']} lần)")
            sec_sum_dq.append(f"- {mc}: " + ", ".join(parts_dq))
    else:
        sec_sum_dq.append('- Không ghi nhận dừng "Chưa nhập lý do" hoặc `KHAC` trong snapshot.')

    summary_content = _fit_utf8_bytes(sum_header, [sec_sum_pm, sec_sum_iss, sec_sum_dq, sec_sum_m], MAX_SUMMARY_BYTES)

    def _write_all() -> None:
        for fpath, txt in machine_files_content:
            _atomic_write_text(fpath, txt)
        for fpath, txt in mold_files_content:
            _atomic_write_text(fpath, txt)
        _atomic_write_text(profiles_dir / "_TONG_HOP.md", summary_content)
        _prune_stale_profiles(profiles_dir, {"machines": written_machines, "molds": written_molds}, log)

    if hasattr(mem, "lock"):
        with mem.lock():
            _write_all()
    else:
        _write_all()

    return {
        "machines": len(written_machines),
        "molds": len(written_molds),
        "snapshot_days": snap_count,
    }


def run_profiles(cfg: dict[str, Any], db, mem, log) -> dict[str, int]:
    """Chụp snapshot hôm qua (nếu thiếu) + hôm nay (ghi đè), rồi dựng hồ sơ máy/khuôn."""
    mem_root = mem.root if hasattr(mem, "root") else Path(mem)
    prof_cfg = cfg.get("profiles") or {}
    days = max(1, _as_int(prof_cfg.get("days"), 30))

    today = datetime.now().date()
    yesterday_iso = (today - timedelta(days=1)).strftime("%Y-%m-%d")
    today_iso = today.strftime("%Y-%m-%d")

    y_path = mem_root / "notes" / "metrics" / f"{yesterday_iso}.json"
    if not y_path.exists():
        try:
            save_daily_snapshot(db, mem, yesterday_iso)
        except Exception as exc:
            if log:
                log.warning("Lỗi chụp snapshot hôm qua (%s): %s", yesterday_iso, exc)

    try:
        save_daily_snapshot(db, mem, today_iso)
    except Exception as exc:
        if log:
            log.warning("Lỗi chụp snapshot hôm nay (%s): %s", today_iso, exc)

    try:
        return build_profiles(db, mem, log, days=days)
    except Exception as exc:
        if log:
            log.warning("Lỗi build_profiles: %s", exc)
        return {"machines": 0, "molds": 0, "snapshot_days": 0}
