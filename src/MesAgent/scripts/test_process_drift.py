# -*- coding: utf-8 -*-
"""Test build_drift_events (không DB, không mạng). Chạy: MesAgent\\.venv\\Scripts\\python.exe test_process_drift.py"""
from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from agent.watcher import build_drift_events  # noqa: E402

CFG = {
    "drift_pct": 10,
    "drift_params": "Temp*,Cushion_mm,InjPressPeak,HoldPressPeak,ChargeTime_s,InjTime_s,VpTime_s",
    "drift_cluster_min": 3,
    "drift_after_mount_min": 45,
    "drift_window_h": 2,
}
MACHINES = ["B-06", "B-07", "B-08", "B-09", "B-10"]


def row(mc, p, drift, base=100.0):
    return {
        "MachineCode": mc, "Source": "SAMPLE", "ParamName": p, "Label": p, "N": 60,
        "AvgBase": base, "AvgLast30m": base * (1 + drift / 100.0), "LastValue": base * (1 + drift / 100.0),
        "StdevV": 1.5, "DriftPct": drift,
    }


def base_rows():
    rows = [row(mc, "TempH307", d) for mc, d in zip(MACHINES, (25, 28, 31, 34, 36))]
    rows.append(row("B-07", "Cushion_mm", 32, 5.0))
    rows.append(row("B-07", "CycleTime_s", 215, 20.0))
    rows.append(row("B-06", "ScrewTorqueAct", 29, 50.0))
    return rows


def t1():
    ev = build_drift_events(base_rows(), set(MACHINES), {}, CFG)
    cl = [e for e in ev if e["dedup_key"] == "PDRIFT_CL:TempH307"]
    return len(cl) == 1 and cl[0]["machine_code"] is None and len(cl[0]["payload"]["machines"]) == 5 \
        and cl[0]["payload"]["scope"] == "cluster"


def t2():
    ev = build_drift_events(base_rows(), set(MACHINES), {}, CFG)
    m = [e for e in ev if e["dedup_key"] == "PDRIFT:B-07"]
    if len(m) != 1:
        return False
    names = [x["paramName"] for x in m[0]["payload"]["params"]]
    return "Cushion_mm" in names and "TempH307" not in names


def t3():
    ev = build_drift_events(base_rows(), set(MACHINES), {}, CFG)
    txt = repr(ev)
    return "CycleTime_s" not in txt and "ScrewTorqueAct" not in txt


def t4():
    rows = base_rows()
    # B-10 không chạy, B-09 mới lắp khuôn 20 phút -> chỉ còn 3 máy trong cụm
    ev = build_drift_events(rows, set(MACHINES) - {"B-10"}, {"B-09": 20.0}, CFG)
    cl = [e for e in ev if e["dedup_key"] == "PDRIFT_CL:TempH307"]
    ok_a = len(cl) == 1 and sorted(x["machineCode"] for x in cl[0]["payload"]["machines"]) == ["B-06", "B-07", "B-08"]
    ev2 = build_drift_events([row("B-06", "Temp1", 8.0)], {"B-06"}, {}, CFG)
    return ok_a and ev2 == []


def t5():
    cfg = dict(CFG, drift_cluster_min=6)
    ev = build_drift_events(base_rows(), set(MACHINES), {}, cfg)
    keys = {e["dedup_key"] for e in ev}
    if any(k.startswith("PDRIFT_CL:") for k in keys):
        return False
    b7 = [e for e in ev if e["dedup_key"] == "PDRIFT:B-07"][0]
    return keys == {"PDRIFT:" + m for m in MACHINES} and "TempH307" in [x["paramName"] for x in b7["payload"]["params"]]


def sp_row(avg30, src="SAMPLE", p="TempNozzleAct", mc="A-23"):
    r = row(mc, p, 0.0, 235.2)
    r.update({"Source": src, "AvgLast30m": avg30, "LastValue": avg30, "DriftPct": (avg30 - 235.2) / 235.2 * 100.0})
    return r


def t6():
    ev = build_drift_events([sp_row(320.0)], {"A-23"}, {}, CFG, {("A-23", "TempNozzle"): 320.0}, {"A-23": 200})
    return not [e for e in ev if e["machine_code"] == "A-23"]


def t7():
    ev = build_drift_events([sp_row(290.0)], {"A-23"}, {}, CFG, {("A-23", "TempNozzle"): 320.0}, {"A-23": 200})
    if len(ev) != 1:
        return False
    it = ev[0]["payload"]["params"][0]
    return it.get("setValue") == 320.0 and it.get("devFromSet") == -30.0


def t8():
    rm = {"A-23": 60}
    a = build_drift_events([sp_row(290.0, "SAMPLE", "TempH307")], {"A-23"}, {}, CFG, None, rm)
    b = build_drift_events([sp_row(290.0, "SHOT", "TempH307")], {"A-23"}, {}, CFG, None, rm)
    c = build_drift_events([sp_row(290.0, "SAMPLE", "TempH307")], {"A-23"}, {}, CFG, None, {})
    return not a and len(b) == 1 and "setValue" not in b[0]["payload"]["params"][0] and len(c) == 1


def t9():
    rows = [row("A-22", "ChargeTime_s", 27, 10.0), row("A-22", "InjTime_s", 97, 2.0), row("A-22", "Cushion_mm", 15, 5.0)]
    for r in rows:
        r["Source"] = "SHOT"
    sk: list = []
    ev = build_drift_events(rows, {"A-22"}, {}, CFG, None, None, {"A-22": {"screwrpm1"}}, sk)
    names = [x["paramName"] for x in ev[0]["payload"]["params"]] if ev else []
    return len(ev) == 1 and set(names) == {"InjTime_s", "Cushion_mm"} and sk == [("A-22", "ChargeTime_s", ["screwrpm1"])]


def t10():
    rows = [row("A-23", "TempNozzleAct", -12, 280.0)]
    a = build_drift_events(rows, {"A-23"}, {}, CFG, None, None, {"A-23": {"tempnozzle"}})
    b = build_drift_events(rows, {"A-23"}, {}, CFG, None, None, {"A-23": {"cooltime"}})
    return not a and len(b) == 1


def t11():
    rows = [row("A-22", "ChargeTime_s", 27, 10.0), row("A-22", "InjTime_s", 97, 2.0)]
    a = build_drift_events(rows, {"A-22"}, {}, CFG, None, None, None)
    b = build_drift_events(rows, {"A-22"}, {}, CFG)
    return len(a) == 1 and len(a[0]["payload"]["params"]) == 2 and a == b


def t12():
    # TempH302 bám TempN4 (lệch <= 5) -> bỏ; TempH301 lệch TempN5 > 5 -> giữ kèm setValue/devFromSet
    rows = [sp_row(210.0, "SHOT", "TempH302", "B-01"), sp_row(210.0, "SHOT", "TempH301", "B-01")]
    sps = {("B-01", "TempN4"): 212.0, ("B-01", "TempN5"): 225.0}
    ev = build_drift_events(rows, {"B-01"}, {}, CFG, sps, {"B-01": 200})
    if len(ev) != 1 or len(ev[0]["payload"]["params"]) != 1:
        return False
    it = ev[0]["payload"]["params"][0]
    return it["paramName"] == "TempH301" and it.get("setValue") == 225.0 and it.get("devFromSet") == -15.0


def t13():
    # Vùng tắt Sumitomo (-0.01 / 0) không gắn setValue, xét theo DriftPct như cũ
    ev = build_drift_events([sp_row(290.0, "SHOT", "TempH306", "B-01")], {"B-01"}, {}, CFG, {("B-01", "TempNozzle"): -0.01}, {"B-01": 200})
    if len(ev) != 1:
        return False
    it = ev[0]["payload"]["params"][0]
    return it["paramName"] == "TempH306" and "setValue" not in it and "devFromSet" not in it


def t14():
    # TempH302 bỏ khi đổi tempn4 (kể cả khi drift_related rỗng); ChargeTime_s bỏ khi đổi tempn5
    a = build_drift_events([row("B-01", "TempH302", 15, 200.0)], {"B-01"}, {}, dict(CFG, drift_related={}), None, None, {"B-01": {"tempn4"}})
    b = build_drift_events([row("B-01", "ChargeTime_s", 20, 10.0)], {"B-01"}, {}, CFG, None, None, {"B-01": {"tempn5"}})
    c = build_drift_events([row("B-01", "TempH302", 15, 200.0)], {"B-01"}, {}, CFG, None, None, {"B-01": {"tempn5"}})
    return not a and not b and len(c) == 1


def main() -> int:
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except Exception:  # noqa: BLE001
        pass
    tests = [("cụm TempH307 5 máy", t1), ("B-07 Cushion tách riêng", t2), ("loại nhiễu CycleTime/Torque", t3),
             ("loại máy dừng / mới lắp khuôn / drift 8%", t4), ("cluster_min=6 tách từng máy", t5),
             ("A-23 bám setpoint thì bỏ", t6), ("A-23 lệch setpoint có setValue/devFromSet", t7),
             ("SAMPLE máy mới chạy bị bỏ, SHOT vẫn báo", t8),
             ("A-22 bỏ ChargeTime do đổi screwrpm1, ghi skipped", t9),
             ("TempNozzleAct bỏ khi đổi tempnozzle", t10), ("changes=None như cũ", t11),
             ("Sumitomo TempH302/TempH301 so TempN4/TempN5", t12),
             ("Sumitomo TempNozzle=-0.01 bỏ qua so setpoint", t13),
             ("Sumitomo TempH302/ChargeTime bỏ khi đổi tempn4/tempn5", t14)]
    ok = 0
    for name, fn in tests:
        try:
            r = bool(fn())
        except Exception as exc:  # noqa: BLE001
            print(f"  LỖI {name}: {exc!r}")
            r = False
        print(f"  {'OK ' if r else 'SAI'} {name}")
        ok += 1 if r else 0
    print(f"ĐẠT {ok}/{len(tests)}")
    return 0 if ok == len(tests) else 1


if __name__ == "__main__":
    sys.exit(main())
