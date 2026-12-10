# -*- coding: utf-8 -*-
"""
Bản tóm tắt ngày do Python dựng (0 token) cho Dreaming.

Mục đích: đưa cho Dreaming ĐỦ số liệu (mọi máy, so với trung bình 7 / 30 ngày trước) thay vì một tệp JSON bị cắt giữa chừng.
Dreaming chỉ việc đọc và rút quy luật; việc đếm, tính Δ% và gắn cờ ▲/▼ do code làm (không dùng LLM cho phát hiện).

- build_day_summary(db, mem_root, day, log, ...) : truy vấn nhiều ngày + dựng dict tóm tắt.
- summarize(raw, day, ...)                        : phần tính thuần (không DB) — dùng cho test.
- render_summary_md(summary)                      : markdown gọn, <= SUMMARY_MAX_CHARS; KHÔNG bao giờ cắt bảng mỗi máy.
- save_day_summary(mem, summary)                  : ghi notes/metrics/<ngày>.summary.json (atomic, trong khóa bộ nhớ).
- phase2_active(cfg, mem_root)                    : GĐ2 (Dreaming tự điều tra) bật khi có >= 7 bản tóm tắt ngày.
"""
from __future__ import annotations

import json
import logging
import re
import time
from datetime import date, datetime, timedelta
from pathlib import Path
from typing import Any

SUMMARY_MAX_CHARS = 60000
SUMMARY_SUFFIX = ".summary.json"
PHASE2_MIN_DAYS = 7
MIN_BASE_DAYS = 3  # TB7 / TB30 chỉ để so khi máy có >= 3 ngày dữ liệu trong cửa sổ
SUMMARY_KEEP_DAYS = 45
DEFAULT_DRIFT_PCT = 15.0
DEFAULT_DAY_START_MIN = 480  # 08:00 = đầu ca ngày; ngày ca = 08:00 -> 08:00 hôm sau

_SUMMARY_FILE_RE = re.compile(r"^(\d{4}-\d{2}-\d{2})\.summary\.json$")

# Số dòng tối đa cho mỗi truy vấn khi dựng tóm tắt (cao hơn mặc định để không cắt ngày cũ của kỳ 30 ngày)
_FETCH_LIMITS = {
    "kpi_machine_day": 4000,
    "downtime_machine_day": 10000,
    "alarm_machine_day": 6000,
    "reject_mold_day": 6000,
    "param_change_day": 10000,
    "mold_machine_day": 6000,
}


def _num(x: Any) -> float | None:
    if x is None:
        return None
    try:
        return float(x)
    except (TypeError, ValueError):
        return None


def _nat_key(code: str) -> list[Any]:
    return [int(t) if t.isdigit() else t.lower() for t in re.split(r"(\d+)", str(code))]


def _d10(v: Any) -> str:
    return str(v or "")[:10]


def pick_summary_day(now: datetime | None = None, day_start_min: int = DEFAULT_DAY_START_MIN) -> str:
    """Ngày ca ĐÃ ĐỦ gần nhất. Ngày ca D chạy 08:00 -> 08:00 hôm sau: lúc Dreaming chạy (02:30) ngày hôm qua còn dở ca đêm
    nên lấy ngày kia; từ 08:30 trở đi mới lấy hôm qua. Tránh so ngày dở dang với trung bình ngày đủ (báo ▼ giả hàng loạt)."""
    now = now or datetime.now()
    cutoff = day_start_min + 30
    back = 1 if (now.hour * 60 + now.minute) >= cutoff else 2
    return (now.date() - timedelta(days=back)).isoformat()


# ----------------------------------------------------------------------------- tính thuần
def _mean(vals: list[float]) -> float | None:
    return sum(vals) / len(vals) if vals else None


def _delta(cur: float | None, base: float | None) -> float | None:
    if cur is None or base is None or base == 0:
        return None
    return (cur - base) / abs(base) * 100.0


def _flag(d7: float | None, d30: float | None, thr: float) -> str:
    """▲/▼ khi |Δ| >= thr (ưu tiên so TB7, sau đó TB30); rỗng nếu không vượt."""
    for d in (d7, d30):
        if d is not None and abs(d) >= thr:
            return "▲" if d > 0 else "▼"
    return ""


def summarize(raw: dict[str, list[dict[str, Any]]], day: str, drift_pct: float = DEFAULT_DRIFT_PCT, deep: bool = False) -> dict[str, Any]:
    """Tính toàn bộ số liệu tóm tắt từ các dòng truy vấn nhiều ngày. Không truy cập DB."""
    d0 = date.fromisoformat(day)
    have_dt = raw.get("downtime") is not None
    have_al = raw.get("alarms") is not None
    have_pc = raw.get("params") is not None

    def iso(n: int) -> str:
        return (d0 - timedelta(days=n)).isoformat()

    w7 = [iso(i) for i in range(1, 8)]
    w30 = [iso(i) for i in range(1, 31)]

    kpi: dict[tuple[str, str], dict[str, float]] = {}
    for r in raw.get("kpi") or []:
        key = (str(r.get("MachineCode")), _d10(r.get("ShiftDate")))
        cur = kpi.setdefault(key, {"shots": 0.0, "parts": 0.0, "rej": 0.0, "planned": 0.0, "run": 0.0, "oee_w": 0.0, "oee_p": 0.0, "oee_n": 0.0, "oee_s": 0.0})
        cur["shots"] += _num(r.get("Shots")) or 0.0
        cur["parts"] += _num(r.get("TotalParts")) or 0.0
        cur["rej"] += _num(r.get("RejectParts")) or 0.0
        pl = _num(r.get("PlannedSec")) or 0.0
        cur["planned"] += pl
        cur["run"] += _num(r.get("RunSec")) or 0.0
        o = _num(r.get("OEE"))
        if o is not None:
            cur["oee_w"] += o * pl
            cur["oee_p"] += pl
            cur["oee_s"] += o
            cur["oee_n"] += 1

    def _oee_of(k: dict[str, float]) -> float | None:
        if k["oee_p"] > 0:
            return k["oee_w"] / k["oee_p"] * 100.0
        if k["oee_n"] > 0:
            return k["oee_s"] / k["oee_n"] * 100.0
        return None

    dt: dict[tuple[str, str], float] = {}
    dtr: dict[tuple[str, str], dict[str, float]] = {}
    for r in raw.get("downtime") or []:
        key = (str(r.get("MachineCode")), _d10(r.get("Day")))
        mins = _num(r.get("Minutes")) or 0.0
        dt[key] = dt.get(key, 0.0) + mins
        rs = dtr.setdefault(key, {})
        reason = str(r.get("Reason") or "Chưa khai")
        rs[reason] = rs.get(reason, 0.0) + mins

    al: dict[tuple[str, str], int] = {}
    al_day: dict[tuple[str, str], dict[str, float]] = {}  # (msg, "") -> theo máy của ngày đang xét
    for r in raw.get("alarms") or []:
        key = (str(r.get("MachineCode")), _d10(r.get("Day")))
        cnt = int(_num(r.get("Cnt")) or 0)
        al[key] = al.get(key, 0) + cnt
        if key[1] == day:
            e = al_day.setdefault((str(r.get("Message") or "?"), key[0]), {"cnt": 0, "min": 0.0})
            e["cnt"] += cnt
            e["min"] += _num(r.get("Minutes")) or 0.0

    pc: dict[tuple[str, str], int] = {}
    for r in raw.get("params") or []:
        key = (str(r.get("MachineCode")), _d10(r.get("Day")))
        pc[key] = pc.get(key, 0) + int(_num(r.get("Cnt")) or 0)

    # --- danh sách máy của ngày đang xét (ĐỦ mọi máy có dữ liệu)
    mset = {k[0] for k in kpi if k[1] == day}
    mset |= {k[0] for k in dt if k[1] == day} | {k[0] for k in al if k[1] == day} | {k[0] for k in pc if k[1] == day}
    machines_sorted = sorted(mset, key=_nat_key)

    def day_metrics(m: str, d: str) -> dict[str, float | None]:
        k = kpi.get((m, d))
        oee = _oee_of(k) if k else None
        parts = k["parts"] if k else None
        return {
            "oee": oee,
            "shots": k["shots"] if k else None,
            "rej_pct": (k["rej"] / k["parts"] * 100.0) if (k and k["parts"] > 0) else (0.0 if k else None),
            "dt_min": dt.get((m, d), 0.0) if have_dt else None,
            "alarms": float(al.get((m, d), 0)) if have_al else None,
            "params": float(pc.get((m, d), 0)) if have_pc else None,
            "parts": parts,
        }

    def win_metrics(m: str, days: list[str]) -> dict[str, float | None]:
        act = [d for d in days if (m, d) in kpi]
        n = len(act)
        if n < MIN_BASE_DAYS:  # quá ít ngày dữ liệu -> không so (máy mới / vừa có lại dữ liệu)
            return {"oee": None, "shots": None, "rej_pct": None, "dt_min": None, "alarms": None, "params": None, "parts": None, "n": n}
        oees = [o for o in (_oee_of(kpi[(m, d)]) for d in act) if o is not None]
        parts = sum(kpi[(m, d)]["parts"] for d in act)
        rej = sum(kpi[(m, d)]["rej"] for d in act)
        return {
            "oee": _mean(oees),
            "shots": sum(kpi[(m, d)]["shots"] for d in act) / n,
            "rej_pct": (rej / parts * 100.0) if parts > 0 else 0.0,
            "dt_min": (sum(dt.get((m, d), 0.0) for d in act) / n) if have_dt else None,
            "alarms": (sum(al.get((m, d), 0) for d in act) / n) if have_al else None,
            "params": (sum(pc.get((m, d), 0) for d in act) / n) if have_pc else None,
            "parts": parts / n,
            "n": n,
        }

    keys = ("oee", "shots", "rej_pct", "dt_min", "alarms", "params")
    mach_rows: list[dict[str, Any]] = []
    for m in machines_sorted:
        cur = day_metrics(m, day)
        b7 = win_metrics(m, w7)
        b30 = win_metrics(m, w30)
        d7 = {k: _delta(cur[k], b7[k]) for k in keys}
        d30 = {k: _delta(cur[k], b30[k]) for k in keys}
        fl = {k: _flag(d7[k], d30[k], drift_pct) for k in keys}
        mach_rows.append({"code": m, "day": cur, "b7": b7, "b30": b30, "d7": d7, "d30": d30, "flag": fl})

    # --- tổng xưởng
    def totals_of(days: list[str]) -> dict[str, float | None]:
        per: list[dict[str, float]] = []
        for d in days:
            ks = [(m, kk) for (m, dd), kk in kpi.items() if dd == d]
            if not ks:
                continue
            planned = sum(kk["oee_p"] for _, kk in ks)
            oee = (sum(kk["oee_w"] for _, kk in ks) / planned * 100.0) if planned > 0 else None
            parts = sum(kk["parts"] for _, kk in ks)
            rej = sum(kk["rej"] for _, kk in ks)
            ms = {m for m, _ in ks}
            per.append({
                "oee": oee if oee is not None else float("nan"),
                "shots": sum(kk["shots"] for _, kk in ks),
                "parts": parts,
                "rej": rej,
                "dt_min": sum(v for (m, dd), v in dt.items() if dd == d and m in ms) if have_dt else float("nan"),
                "alarms": float(sum(v for (m, dd), v in al.items() if dd == d and m in ms)) if have_al else float("nan"),
                "params": float(sum(v for (m, dd), v in pc.items() if dd == d and m in ms)) if have_pc else float("nan"),
            })
        if not per:
            return {"oee": None, "shots": None, "parts": None, "rej_pct": None, "dt_min": None, "alarms": None, "params": None, "n": 0}
        oees = [p["oee"] for p in per if p["oee"] == p["oee"]]
        tp = sum(p["parts"] for p in per)
        tr = sum(p["rej"] for p in per)
        n = len(per)
        return {
            "oee": _mean(oees),
            "shots": sum(p["shots"] for p in per) / n,
            "parts": tp / n,
            "rej_pct": (tr / tp * 100.0) if tp > 0 else 0.0,
            "dt_min": (sum(p["dt_min"] for p in per) / n) if have_dt else None,
            "alarms": (sum(p["alarms"] for p in per) / n) if have_al else None,
            "params": (sum(p["params"] for p in per) / n) if have_pc else None,
            "n": n,
        }

    tot = {"day": totals_of([day]), "b7": totals_of(w7), "b30": totals_of(w30)}

    # --- top 3 lý do dừng mỗi máy hôm qua + so TB7 của chính lý do
    top_dt: dict[str, list[dict[str, Any]]] = {}
    for m in machines_sorted:
        rs = dtr.get((m, day)) or {}
        act7 = [d for d in w7 if (m, d) in kpi]
        n7 = len(act7)
        lst = []
        for reason, mins in sorted(rs.items(), key=lambda kv: kv[1], reverse=True)[:3]:
            b = (sum((dtr.get((m, d)) or {}).get(reason, 0.0) for d in act7) / n7) if n7 else None
            lst.append({"reason": reason, "min": round(mins, 1), "b7": None if b is None else round(b, 1)})
        if lst:
            top_dt[m] = lst

    # --- báo động toàn xưởng hôm qua
    by_msg: dict[str, dict[str, Any]] = {}
    for (msg, m), e in al_day.items():
        t = by_msg.setdefault(msg, {"message": msg, "cnt": 0, "min": 0.0, "machines": {}})
        t["cnt"] += e["cnt"]
        t["min"] += e["min"]
        t["machines"][m] = t["machines"].get(m, 0) + e["cnt"]
    top_alarms = []
    for t in sorted(by_msg.values(), key=lambda x: (-x["cnt"], -x["min"])):
        ms = sorted(t["machines"].items(), key=lambda kv: -kv[1])[:4]
        top_alarms.append({"message": t["message"], "cnt": t["cnt"], "min": round(t["min"], 1), "machines": [f"{a}x{b}" for a, b in ms], "n_machines": len(t["machines"])})
    top_alarms = top_alarms[:25]

    # --- phế theo khuôn x máy x lỗi (hôm qua) + TB30 của cặp
    rj_day: dict[tuple[str, str, str, str], float] = {}
    rj_30: dict[tuple[str, str, str, str], float] = {}
    for r in raw.get("reject") or []:
        d = _d10(r.get("ShiftDate"))
        key = (str(r.get("MachineCode")), str(r.get("MoldCode")), str(r.get("DefectType")), str(r.get("Kind") or ""))
        q = _num(r.get("Qty")) or 0.0
        if d == day:
            rj_day[key] = rj_day.get(key, 0.0) + q
        elif d in w30:
            rj_30[key] = rj_30.get(key, 0.0) + q
    reject_pairs = []
    for key, q in sorted(rj_day.items(), key=lambda kv: -kv[1]):
        n30 = len([d for d in w30 if (key[0], d) in kpi]) or 30
        reject_pairs.append({"machine": key[0], "mold": key[1], "defect": key[2], "kind": key[3], "qty": q, "b30": round(rj_30.get(key, 0.0) / n30, 1)})

    # --- khuôn x máy (hôm qua)
    mm_rows = [r for r in (raw.get("molds") or []) if _d10(r.get("Day")) == day]
    mold_machine = [{"machine": str(r.get("MachineCode")), "mold": str(r.get("MoldCode")), "hours": _num(r.get("Hours")) or 0.0}
                    for r in sorted(mm_rows, key=lambda r: (_nat_key(str(r.get("MachineCode"))), -(_num(r.get("Hours")) or 0.0)))]

    summary: dict[str, Any] = {
        "day": day,
        "drift_pct": drift_pct,
        "n_machines": len(machines_sorted),
        "totals": tot,
        "machines": mach_rows,
        "top_downtime": top_dt,
        "top_alarms": top_alarms,
        "reject_pairs": reject_pairs,
        "mold_machine": mold_machine,
        "have": {"kpi": raw.get("kpi") is not None, "downtime": have_dt, "alarms": have_al, "reject": raw.get("reject") is not None,
                 "params": have_pc, "molds": raw.get("molds") is not None},
        "deep": None,
    }
    if deep:
        summary["deep"] = _deep_section(d0, raw, kpi, dt, al, pc, _oee_of, totals_of)
    return summary


def _deep_section(d0: date, raw: dict[str, list[dict[str, Any]]], kpi, dt, al, pc, oee_of, totals_of) -> dict[str, Any]:
    """Dreaming sâu hằng tuần: xu hướng 4 tuần + 30 ngày theo khuôn x máy."""
    def iso(n: int) -> str:
        return (d0 - timedelta(days=n)).isoformat()

    weeks = []
    for w in range(4):  # w=0 là 7 ngày kết thúc ở `day`
        days = [iso(w * 7 + i) for i in range(0, 7)]
        t = totals_of(days)
        weeks.append({"from": days[-1], "to": days[0], **{k: (None if v is None else round(float(v), 2)) for k, v in t.items()}})
    weeks.reverse()  # cũ -> mới

    days30 = [iso(i) for i in range(0, 30)]
    set30 = set(days30)
    # khuôn chạy nhiều giờ nhất trên máy theo từng ngày -> gán dừng/báo động/chỉnh thông số của máy-ngày đó cho khuôn đó
    hours: dict[tuple[str, str, str], float] = {}
    dom: dict[tuple[str, str], tuple[str, float]] = {}
    for r in raw.get("molds") or []:
        d = _d10(r.get("Day"))
        if d not in set30:
            continue
        m, mo, h = str(r.get("MachineCode")), str(r.get("MoldCode")), _num(r.get("Hours")) or 0.0
        hours[(m, mo, d)] = hours.get((m, mo, d), 0.0) + h
    for (m, mo, d), h in hours.items():
        if (m, d) not in dom or h > dom[(m, d)][1]:
            dom[(m, d)] = (mo, h)
    pair: dict[tuple[str, str], dict[str, float]] = {}
    for (m, mo, d), h in hours.items():
        e = pair.setdefault((m, mo), {"days": 0, "hours": 0.0, "dt": 0.0, "al": 0.0, "pc": 0.0, "rej": 0.0, "parts": 0.0})
        e["hours"] += h
        if dom.get((m, d), ("", 0))[0] == mo:
            e["days"] += 1
            e["dt"] += dt.get((m, d), 0.0)
            e["al"] += al.get((m, d), 0)
            e["pc"] += pc.get((m, d), 0)
            k = kpi.get((m, d))
            if k:
                e["parts"] += k["parts"]
    for r in raw.get("reject") or []:
        if _d10(r.get("ShiftDate")) in set30:
            key = (str(r.get("MachineCode")), str(r.get("MoldCode")))
            if key in pair:
                pair[key]["rej"] += _num(r.get("Qty")) or 0.0
    rows = []
    for (m, mo), e in sorted(pair.items(), key=lambda kv: -kv[1]["hours"]):
        nd = max(1, int(e["days"]))
        rows.append({
            "machine": m, "mold": mo, "days": int(e["days"]), "hours": round(e["hours"], 1),
            "rej": round(e["rej"], 0), "rej_pct": round(e["rej"] / e["parts"] * 100.0, 2) if e["parts"] > 0 else None,
            "dt_per_day": round(e["dt"] / nd, 1), "alarms_per_day": round(e["al"] / nd, 1), "params_per_day": round(e["pc"] / nd, 1),
        })
    return {"weeks": weeks, "mold_machine_30d": rows[:150], "n_pairs": len(rows)}


# ----------------------------------------------------------------------------- dựng từ DB
def _fetch(db: Any, name: str, days: int, log: Any, missing: list[str], timing: dict[str, Any], warnings: list[str] | None = None) -> list[dict[str, Any]] | None:
    """Trả None khi truy vấn lỗi (để chỉ số tương ứng là '–', không phải 0)."""
    limit = _FETCH_LIMITS.get(name, 3000)
    t0 = time.time()
    try:
        rows = db.read_query(name, {"days": days, "limit": limit})
    except Exception as exc:
        low = str(exc).lower()
        hint = " (không đủ quyền SQL cho mes_agent_ro)" if ("permission" in low or "229" in low or "denied" in low) else ""
        if log:
            log.warning("Tóm tắt ngày: thiếu dữ liệu %s%s: %s", name, hint, exc)
        missing.append(f"{name}{hint}")
        timing[name] = {"error": str(exc)[:200]}
        return None
    ms = int((time.time() - t0) * 1000)
    timing[name] = {"rows": len(rows), "ms": ms}
    if len(rows) >= limit:
        if log:
            log.warning("Tóm tắt ngày: %s chạm trần %d dòng — các ngày cũ nhất có thể thiếu.", name, limit)
        (warnings if warnings is not None else missing).append(f"{name} chạm trần {limit} dòng (ngày cũ nhất có thể thiếu)")
    return rows


def _compact_row(r: dict[str, Any], skip: tuple[str, ...] = ()) -> str:
    parts = []
    for k, v in r.items():
        if k in skip or v is None or v == "":
            continue
        s = str(v)
        parts.append(f"{k}={s[:80]}")
    return "; ".join(parts)[:260]


def _legacy_lines(db: Any, legacy: dict[str, Any] | None, log: Any, missing: list[str]) -> list[str]:
    """Phần cũ của daily_metrics còn giá trị: báo động nghiêm trọng, leo thang, khuôn đến hạn PM, lệnh sản xuất, IO, QC Kakao, lệch chu kỳ."""
    out: list[str] = []
    legacy = legacy or {}

    def safe(name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        try:
            return db.read_query(name, params)
        except Exception as exc:
            if log:
                log.warning("Tóm tắt ngày: bỏ qua %s: %s", name, exc)
            missing.append(name)
            return []

    ca = safe("critical_alarms")
    out.append(f"**Báo động nghiêm trọng đang có** ({len(ca)}):")
    out.extend(f"- {_compact_row(r)}" for r in ca[:15])
    esc = safe("escalations")
    out.append(f"**Leo thang** ({len(esc)}):")
    out.extend(f"- {_compact_row(r)}" for r in esc[:15])
    due = legacy.get("mold_due_pm") or []
    out.append(f"**Khuôn đến hạn / sắp đến hạn bảo dưỡng** ({len(due)}):")
    out.extend(f"- {_compact_row(r)}" for r in due[:25])
    po = safe("production_orders", {"scope": "running", "limit": 40})
    out.append(f"**Lệnh sản xuất đang chạy** ({len(po)}):")
    out.extend(f"- {_compact_row(r)}" for r in po[:30])
    io = legacy.get("io_issues") or []
    out.append(f"**IO / kết nối bất thường** ({len(io)}):")
    out.extend(f"- {_compact_row(r)}" for r in io[:20])
    cyc = legacy.get("cycle_deviations_gt_15pct") or []
    out.append(f"**Chu kỳ lệch > 15% so chuẩn** ({len(cyc)}):")
    out.extend(f"- {c.get('machine_code')} ({c.get('mold')}): chuẩn {c.get('std_cycle_sec')}s, hiện {c.get('last_cycle_sec')}s ({c.get('deviation_pct')}%)" for c in cyc[:25])
    qc = legacy.get("qc_24h_summary")
    if qc:
        out.append("**QC Kakao 24h:** " + json.dumps(qc, ensure_ascii=False, default=str)[:2500])
    return out


def build_day_summary(
    db: Any,
    mem_root: Path | str | None,
    day: str,
    log: Any = None,
    cfg: dict[str, Any] | None = None,
    deep: bool = False,
    legacy: dict[str, Any] | None = None,
) -> dict[str, Any]:
    """Truy vấn nhiều ngày (6 truy vấn chỉ-đọc) rồi tính tóm tắt. Lỗi 1 truy vấn -> bỏ mục đó, ghi vào summary['missing']."""
    w = (cfg or {}).get("worker") or {}
    try:
        drift = float(w.get("summary_drift_pct", DEFAULT_DRIFT_PCT))
    except (TypeError, ValueError):
        drift = DEFAULT_DRIFT_PCT
    try:
        off = int(w.get("shift_day_start_min", DEFAULT_DAY_START_MIN))
    except (TypeError, ValueError):
        off = DEFAULT_DAY_START_MIN
    d0 = date.fromisoformat(day)
    days_back = max(1, min(35, (datetime.now().date() - d0).days + 30))  # đủ phủ day-30
    missing: list[str] = []
    warnings: list[str] = []
    timing: dict[str, Any] = {}

    def fetch(name: str) -> list[dict[str, Any]] | None:
        t0 = time.time()
        rows = _fetch(_DbWithOffset(db, off), name, days_back, log, missing, timing, warnings)
        timing.setdefault(name, {})["total_ms"] = int((time.time() - t0) * 1000)
        return rows

    raw = {
        "kpi": fetch("kpi_machine_day"),
        "downtime": fetch("downtime_machine_day"),
        "alarms": fetch("alarm_machine_day"),
        "reject": fetch("reject_mold_day"),
        "params": fetch("param_change_day"),
        "molds": fetch("mold_machine_day"),
    }
    summary = summarize(raw, day, drift_pct=drift, deep=deep)
    summary["generated_at"] = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    summary["legacy_lines"] = _legacy_lines(db, legacy, log, missing)
    summary["missing"] = missing
    summary["warnings"] = warnings
    summary["timing"] = timing
    # Đủ = có cả kpi_machine_day và downtime_machine_day; chỉ bản đủ mới được lưu / tính cho GĐ2.
    summary["complete"] = not any(x.startswith(("kpi_machine_day", "downtime_machine_day")) for x in missing)
    return summary


class _DbWithOffset:
    """Bọc db để mọi truy vấn nhiều ngày dùng cùng day_start_min cấu hình."""

    def __init__(self, db: Any, off: int):
        self._db = db
        self._off = off

    def read_query(self, name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        p = dict(params or {})
        p.setdefault("day_start_min", self._off)
        return self._db.read_query(name, p)


# ----------------------------------------------------------------------------- render markdown
def _fmt(v: float | None, kind: str) -> str:
    if v is None:
        return "–"
    if kind == "pct":
        return f"{v:.1f}%"
    if kind == "int":
        return f"{v:.0f}"
    return f"{v:.1f}"


def _cell(v: float | None, d7: float | None, d30: float | None, flag: str, kind: str) -> str:
    s = _fmt(v, kind)
    if v is None:
        return s
    if d7 is None and d30 is None:
        return s
    a = "–" if d7 is None else f"{d7:+.0f}"
    b = "–" if d30 is None else f"{d30:+.0f}"
    return f"{s}{flag}({a}/{b})"


_COLS = (("oee", "OEE", "pct"), ("shots", "Shot", "int"), ("rej_pct", "%Phế", "pct"), ("dt_min", "Dừng ph", "int"), ("alarms", "BĐ", "int"), ("params", "ChỉnhTS", "int"))


def _sec_totals(s: dict[str, Any]) -> list[str]:
    t = s["totals"]
    lines = ["## 1. Tổng xưởng", "| Chỉ số | Ngày | TB7 | TB30 |", "|---|---|---|---|"]
    rows = (("OEE", "oee", "pct"), ("Shot", "shots", "int"), ("Sản lượng", "parts", "int"), ("% phế", "rej_pct", "pct"),
            ("Phút dừng", "dt_min", "int"), ("Số báo động", "alarms", "int"), ("Lần chỉnh thông số", "params", "int"))
    for label, k, kind in rows:
        lines.append(f"| {label} | {_fmt(t['day'].get(k), kind)} | {_fmt(t['b7'].get(k), kind)} | {_fmt(t['b30'].get(k), kind)} |")
    lines.append(f"(số máy có dữ liệu ngày này: {s['n_machines']}; TB7 = trung bình 7 ngày trước, TB30 = 30 ngày trước, không tính ngày đang xét)")
    return lines


def _sec_machines(s: dict[str, Any]) -> list[str]:
    thr = s.get("drift_pct", DEFAULT_DRIFT_PCT)
    lines = [
        "## 2. Từng máy (đủ mọi máy)",
        f"Ô = giá trị ngày (Δ% so TB7 / Δ% so TB30); ▲▼ = lệch ≥ {thr:g}%; '–' = không có dữ liệu (không phải 0). Chỉ so TB khi máy có ≥ {MIN_BASE_DAYS} ngày dữ liệu; cột Nền = số ngày dữ liệu trong 7/30 ngày trước, 'mới' = máy mới.",
        "Dừng ph = tổng phút ngừng/mất kết nối tính từ StatusEvent (cắt theo ngày ca), có thể lệch nhẹ so với OEE; BĐ = số báo động; ChỉnhTS = số lần chỉnh thông số.",
        "| Máy | " + " | ".join(c[1] for c in _COLS) + " | Nền |",
        "|---|" + "---|" * (len(_COLS) + 1),
    ]
    for m in s["machines"]:
        cells = [_cell(m["day"][k], m["d7"][k], m["d30"][k], m["flag"][k], kind) for k, _, kind in _COLS]
        n7, n30 = int(m["b7"].get("n", 0)), int(m["b30"].get("n", 0))
        base = "mới" if n30 < MIN_BASE_DAYS else f"{n7}/{n30}"
        lines.append(f"| {m['code']} | " + " | ".join(cells) + f" | {base} |")
    return lines


def _sec_downtime(s: dict[str, Any]) -> list[str]:
    lines = ["## 3. Top lý do dừng mỗi máy (phút; TB7 của chính lý do)"]
    for m in s["machines"]:
        lst = s["top_downtime"].get(m["code"])
        if not lst:
            continue
        lines.append(f"- {m['code']}: " + "; ".join(f"{x['reason']} {x['min']:.0f}ph (TB7 {_fmt(x['b7'], 'int')})" for x in lst))
    if len(lines) == 1:
        lines.append("- (thiếu dữ liệu)" if not s.get("have", {}).get("downtime", True) else "- (không có)")
    return lines


def _sec_alarms(s: dict[str, Any]) -> list[str]:
    lines = ["## 4. Báo động toàn xưởng (top 25)"]
    for a in s["top_alarms"]:
        lines.append(f"- {a['message']}: {a['cnt']} lần, {a['min']:.0f}ph, {a['n_machines']} máy ({', '.join(a['machines'])})")
    if len(lines) == 1:
        lines.append("- (thiếu dữ liệu)" if not s.get("have", {}).get("alarms", True) else "- (không có)")
    return lines


def _sec_reject(s: dict[str, Any]) -> list[str]:
    lines = ["## 5. Phế phẩm: máy × khuôn × lỗi (SL ngày | TB30/ngày của cặp)"]
    rp = s["reject_pairs"]
    for r in rp[:60]:
        lines.append(f"- {r['machine']} | {r['mold']} | {r['defect']} ({r['kind']}): {r['qty']:.0f} | TB30 {r['b30']:.1f}")
    if len(rp) > 60:
        lines.append(f"- … còn {len(rp) - 60} dòng nhỏ hơn")
    if not rp:
        lines.append("- (thiếu dữ liệu)" if not s.get("have", {}).get("reject", True) else "- (không có)")
    return lines


def _sec_mold(s: dict[str, Any]) -> list[str]:
    lines = ["## 6. Khuôn chạy trên máy (giờ trong ngày ca)"]
    by: dict[str, list[str]] = {}
    for r in s["mold_machine"]:
        by.setdefault(r["machine"], []).append(f"{r['mold']} {r['hours']:.1f}h")
    for m, lst in by.items():
        lines.append(f"- {m}: " + "; ".join(lst))
    if len(lines) == 1:
        lines.append("- (không có dữ liệu)")
    return lines


def _sec_legacy(s: dict[str, Any]) -> list[str]:
    return ["## 7. Tình trạng hiện tại (lúc dựng bản tóm tắt)"] + list(s.get("legacy_lines") or [])


def _sec_deep(s: dict[str, Any]) -> list[str]:
    dp = s.get("deep")
    if not dp:
        return []
    lines = ["## 8. Dreaming sâu: xu hướng tuần + 30 ngày theo khuôn × máy", "Xu hướng 4 tuần (mỗi dòng = 7 ngày, TB theo ngày):",
             "| Tuần | OEE | Shot/ngày | %Phế | Dừng ph/ngày | BĐ/ngày | ChỉnhTS/ngày |", "|---|---|---|---|---|---|---|"]
    for w in dp["weeks"]:
        lines.append(f"| {w['from']}→{w['to']} | {_fmt(w.get('oee'), 'pct')} | {_fmt(w.get('shots'), 'int')} | {_fmt(w.get('rej_pct'), 'pct')} | "
                     f"{_fmt(w.get('dt_min'), 'int')} | {_fmt(w.get('alarms'), 'int')} | {_fmt(w.get('params'), 'int')} |")
    lines += ["", f"30 ngày theo khuôn × máy ({dp['n_pairs']} cặp; dừng/BĐ/chỉnh TS tính trên các ngày khuôn đó là khuôn chạy chính của máy):",
              "| Máy | Khuôn | Ngày | Giờ | Phế | %Phế | Dừng ph/ngày | BĐ/ngày | ChỉnhTS/ngày |", "|---|---|---|---|---|---|---|---|---|"]
    for r in dp["mold_machine_30d"]:
        lines.append(f"| {r['machine']} | {r['mold']} | {r['days']} | {r['hours']:.0f} | {r['rej']:.0f} | {_fmt(r['rej_pct'], 'pct')} | "
                     f"{r['dt_per_day']:.0f} | {r['alarms_per_day']:.1f} | {r['params_per_day']:.1f} |")
    return lines


def render_summary_md(s: dict[str, Any], max_chars: int = SUMMARY_MAX_CHARS) -> str:
    """Markdown tóm tắt. Vượt `max_chars` thì rút bớt các mục phụ (7,6,5,4, rồi 8, 3) và ghi dòng 'đã rút gọn';
    KHÔNG BAO GIỜ cắt mục 1–2 (tổng xưởng + bảng mỗi máy)."""
    head = [f"# Tóm tắt ngày ca {s['day']} (ngày ca = 08:00 → 08:00 hôm sau; sinh bởi code lúc {s.get('generated_at', '')})"]
    if s.get("missing"):
        head += ["**CẢNH BÁO: bản tóm tắt thiếu dữ liệu; ô '–' nghĩa là không có số liệu, KHÔNG phải 0.**"]
        head += [f"- thiếu dữ liệu: {x}" for x in s["missing"]]
    head += [f"- lưu ý: {x}" for x in (s.get("warnings") or [])]
    secs: dict[str, list[str]] = {
        "1": _sec_totals(s), "2": _sec_machines(s), "3": _sec_downtime(s), "4": _sec_alarms(s),
        "5": _sec_reject(s), "6": _sec_mold(s), "7": _sec_legacy(s), "8": _sec_deep(s),
    }
    order = ["1", "2", "3", "8", "4", "5", "6", "7"]
    dropped: list[str] = []
    names = {"3": "mục 3 (lý do dừng)", "4": "mục 4 (báo động)", "5": "mục 5 (phế)", "6": "mục 6 (khuôn × máy)", "7": "mục 7 (tình trạng hiện tại)", "8": "mục 8 (Dreaming sâu)"}

    def build() -> str:
        parts = list(head)
        if dropped:
            parts.append("- đã rút gọn: " + ", ".join(dropped) + " (đọc `notes/metrics/" + s["day"] + ".summary.json` hoặc dùng sql_read_query nếu cần)")
        for k in order:
            if k in secs and secs[k]:
                parts += [""] + secs[k]
        return "\n".join(parts) + "\n"

    text = build()
    for k in ("7", "6", "5", "4", "8", "3"):
        if len(text) <= max_chars:
            break
        if secs.get(k):
            dropped.append(names[k])
            secs[k] = []
            text = build()
    return text


# ----------------------------------------------------------------------------- lưu / đếm / GĐ2
def save_day_summary(mem: Any, summary: dict[str, Any]) -> Path:
    """Ghi notes/metrics/<ngày>.summary.json (atomic, trong khóa bộ nhớ) và dọn tệp tóm tắt > 45 ngày."""
    from .profiles import _atomic_write_text  # dùng lại ghi nguyên tử của profiles

    if not summary.get("complete", False):
        raise ValueError("Bản tóm tắt chưa đủ (thiếu kpi_machine_day hoặc downtime_machine_day) — không lưu")

    root = Path(mem) if isinstance(mem, (str, Path)) else Path(mem.root)
    mdir = root / "notes" / "metrics"
    out = mdir / f"{summary['day']}{SUMMARY_SUFFIX}"
    payload = json.dumps(summary, ensure_ascii=False, separators=(",", ":"), default=str) + "\n"

    def _write() -> None:
        mdir.mkdir(parents=True, exist_ok=True)
        _atomic_write_text(out, payload)
        cutoff = datetime.now().date() - timedelta(days=SUMMARY_KEEP_DAYS)
        for p in mdir.glob("*" + SUMMARY_SUFFIX):
            m = _SUMMARY_FILE_RE.match(p.name)
            if not m:
                continue
            try:
                if datetime.strptime(m.group(1), "%Y-%m-%d").date() < cutoff:
                    p.unlink()
            except Exception:
                pass

    if hasattr(mem, "lock"):
        with mem.lock():
            _write()
    else:
        _write()
    return out


def count_summaries(mem_root: Path | str) -> int:
    d = Path(mem_root) / "notes" / "metrics"
    if not d.is_dir():
        return 0
    n = 0
    for p in d.iterdir():
        if not (p.is_file() and _SUMMARY_FILE_RE.match(p.name)):
            continue
        try:
            if json.loads(p.read_text(encoding="utf-8-sig")).get("complete") is True:
                n += 1
        except Exception:
            continue
    return n


def phase2_active(cfg: dict[str, Any], mem_root: Path | str, log: Any = None) -> bool:
    """GĐ2 (sql_read_query + Dreaming sâu): 'on' -> True; 'off' -> False; 'auto' (mặc định) -> True khi có >= 7 bản tóm tắt ngày."""
    mode = str(((cfg or {}).get("worker") or {}).get("dreaming_phase2", "auto") or "auto").strip().lower()
    n = count_summaries(mem_root)
    if mode == "on":
        res, why = True, "cấu hình bật"
    elif mode == "off":
        res, why = False, "cấu hình tắt"
    else:
        res = n >= PHASE2_MIN_DAYS
        why = f"tự động: {n}/{PHASE2_MIN_DAYS} bản tóm tắt ngày"
    if log:
        log.info("Phase2=%s (%s, số ngày tóm tắt=%d)", "on" if res else "off", why, n)
    return res
