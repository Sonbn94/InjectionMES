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


def main() -> int:
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except Exception:  # noqa: BLE001
        pass
    tests = [("cụm TempH307 5 máy", t1), ("B-07 Cushion tách riêng", t2), ("loại nhiễu CycleTime/Torque", t3),
             ("loại máy dừng / mới lắp khuôn / drift 8%", t4), ("cluster_min=6 tách từng máy", t5)]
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
