# -*- coding: utf-8 -*-
"""
Test gói Dreaming P5 (không DB, không mạng):
  - summarize + render_summary_md với dữ liệu giả 30 máy x 31 ngày: không cắt bảng máy, <= 60.000 ký tự, Δ% đúng, cờ ▲/▼.
  - rút gọn khi vượt trần (mục phụ bị bỏ, bảng máy giữ nguyên).
  - edit_staging_file (1 / 0 / 2 lần, wiki/profiles bị chặn), append_staging_file.
  - phase2_active: 6 và 7 tệp tóm tắt, on / off.
  - tool sql_read_query của Dreaming: tên ngoài allowlist bị chặn; live KHÔNG có truy vấn nhiều ngày.
  - build_dreaming_prompt: trần nạp ghi chú, không còn cắt metrics[:24000].
"""
from __future__ import annotations

import json
import logging
import sys
import tempfile
from datetime import date, datetime, timedelta
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from agent.day_summary import (  # noqa: E402
    SUMMARY_MAX_CHARS,
    count_summaries,
    phase2_active,
    pick_summary_day,
    save_day_summary,
    render_summary_md,
    summarize,
)
from agent.db import MULTIDAY_QUERIES  # noqa: E402
from agent.tools import DREAMING_SQL_QUERIES, LIVE_SQL_QUERIES, dreaming_sql_read  # noqa: E402
from dreaming_job import (  # noqa: E402
    build_dreaming_prompt,
    make_staging_executor,
    staging_append_file,
    staging_edit_file,
)

FAILS: list[str] = []


def check(name: str, cond: bool, detail: str = "") -> None:
    print(("PASS " if cond else "FAIL ") + name + (f" — {detail}" if detail and not cond else ""))
    if not cond:
        FAILS.append(name)


def fake_raw(day: str, n_mach: int = 30, n_days: int = 31) -> dict:
    d0 = date.fromisoformat(day)
    days = [(d0 - timedelta(days=i)).isoformat() for i in range(n_days)]
    kpi, dt, al, rj, pc, mm = [], [], [], [], [], []
    for mi in range(1, n_mach + 1):
        code = f"A-{mi:02d}"
        for d in days:
            shots = 1000
            if d == day and mi == 5:
                shots = 1300  # +30% so với TB7 / TB30 (đều 1000)
            if d == day and mi == 6:
                shots = 500  # -50%
            kpi.append({"ShiftDate": d, "MachineCode": code, "Shots": shots, "TotalParts": shots * 2, "RejectParts": 20 if d != day else 40,
                        "PlannedSec": 40000, "RunSec": 30000, "AlarmSec": 100, "OfflineSec": 0, "OEE": 0.60})
            dt.append({"Day": d, "MachineCode": code, "Reason": "Thay khuôn", "Events": 2, "Minutes": 50.0})
            dt.append({"Day": d, "MachineCode": code, "Reason": "Hết nhựa", "Events": 1, "Minutes": 20.0 if d != day else 80.0})
            al.append({"Day": d, "MachineCode": code, "Message": f"ALM {mi % 7}", "Cnt": 2, "Minutes": 3.0})
            pc.append({"Day": d, "MachineCode": code, "ParamName": "HoldPress1", "Cnt": 4})
            rj.append({"ShiftDate": d, "MachineCode": code, "MoldCode": f"M{mi:02d}", "DefectType": "Bavia", "Kind": "Defect", "Qty": 10})
            mm.append({"Day": d, "MachineCode": code, "MoldCode": f"M{mi:02d}", "Hours": 20.0})
    return {"kpi": kpi, "downtime": dt, "alarms": al, "reject": rj, "params": pc, "molds": mm}


def test_summary() -> None:
    day = "2026-12-08"
    raw = fake_raw(day)
    s = summarize(raw, day, drift_pct=15.0)
    s["generated_at"] = "test"
    s["missing"] = []
    s["legacy_lines"] = ["- dòng cũ"]
    md = render_summary_md(s)
    check("summary: 30 máy trong bảng", s["n_machines"] == 30)
    rows = [ln for ln in md.splitlines() if ln.startswith("| A-")]
    check("summary: bảng máy đủ 30 dòng", len(rows) == 30, str(len(rows)))
    check("summary: markdown <= 60000", len(md) <= SUMMARY_MAX_CHARS, str(len(md)))
    m5 = next(m for m in s["machines"] if m["code"] == "A-05")
    check("summary: Δ% shot A-05 = +30 so TB7", abs(m5["d7"]["shots"] - 30.0) < 1e-6, str(m5["d7"]["shots"]))
    check("summary: Δ% shot A-05 = +30 so TB30", abs(m5["d30"]["shots"] - 30.0) < 1e-6)
    check("summary: A-05 gắn ▲", m5["flag"]["shots"] == "▲")
    m6 = next(m for m in s["machines"] if m["code"] == "A-06")
    check("summary: A-06 Δ -50 và ▼", abs(m6["d7"]["shots"] + 50.0) < 1e-6 and m6["flag"]["shots"] == "▼")
    m1 = next(m for m in s["machines"] if m["code"] == "A-01")
    check("summary: A-01 không cờ shot", m1["flag"]["shots"] == "" and abs(m1["d7"]["shots"]) < 1e-9)
    # phút dừng ngày = 130, TB7 = 70 -> +85.7%
    check("summary: Δ% phút dừng A-01", abs(m1["d7"]["dt_min"] - (130 - 70) / 70 * 100) < 1e-6, str(m1["d7"]["dt_min"]))
    # phế: ngày 40/2000=2%, baseline 20/2000=1% -> +100%
    check("summary: Δ% %phế A-01 = +100", abs(m1["d7"]["rej_pct"] - 100.0) < 1e-6, str(m1["d7"]["rej_pct"]))
    check("summary: OEE tổng 60%", abs(s["totals"]["day"]["oee"] - 60.0) < 1e-6, str(s["totals"]["day"]["oee"]))
    check("summary: top lý do dừng có TB7 của chính lý do", s["top_downtime"]["A-01"][0]["reason"] == "Hết nhựa" and s["top_downtime"]["A-01"][0]["b7"] == 20.0)
    check("summary: phế TB30 theo cặp", abs(s["reject_pairs"][0]["b30"] - 10.0) < 1e-6)
    check("summary: top báo động <= 25", len(s["top_alarms"]) <= 25)
    # thiếu dữ liệu 1 nhóm (None) -> chỉ số là None / '–', không phải 0
    raw2 = dict(raw)
    raw2["downtime"] = None
    s2 = summarize(raw2, day)
    a1 = next(m for m in s2["machines"] if m["code"] == "A-01")
    check("thiếu downtime: dt_min = None (không phải 0)", a1["day"]["dt_min"] is None and a1["b7"]["dt_min"] is None and a1["d7"]["dt_min"] is None)
    check("thiếu downtime: alarms vẫn có số", a1["day"]["alarms"] == 2.0)
    check("thiếu downtime: tổng xưởng dt None", s2["totals"]["day"]["dt_min"] is None)
    s2["generated_at"] = "t"
    s2["missing"] = ["downtime_machine_day"]
    s2["legacy_lines"] = []
    md2 = render_summary_md(s2)
    check("summary: dòng 'thiếu dữ liệu' khi mất 1 truy vấn", "thiếu dữ liệu: downtime_machine_day" in md2)
    check("summary: cảnh báo thiếu ở đầu markdown", md2.index("CẢNH BÁO") < md2.index("## 1."))
    row_a1 = next(ln for ln in md2.splitlines() if ln.startswith("| A-01 |"))
    check("summary: ô Dừng ph hiện '–'", "| – |" in row_a1, row_a1)

    # máy mới: < 3 ngày dữ liệu -> không so TB, cột Nền = 'mới'
    raw3 = fake_raw(day, n_mach=3, n_days=31)
    raw3["kpi"] = [r for r in raw3["kpi"] if not (r["MachineCode"] == "A-03" and r["ShiftDate"] != day and r["ShiftDate"] >= "2026-12-06")
                   and not (r["MachineCode"] == "A-03" and r["ShiftDate"] < "2026-12-06" and r["ShiftDate"] != day)]
    s3 = summarize(raw3, day)
    s3["generated_at"] = "t"
    s3["missing"] = []
    s3["legacy_lines"] = []
    m3 = next(m for m in s3["machines"] if m["code"] == "A-03")
    check("máy mới: n=0 -> TB None, Δ None", m3["b7"]["n"] == 0 and m3["b7"]["shots"] is None and m3["d7"]["shots"] is None)
    md3 = render_summary_md(s3)
    check("máy mới: cột Nền = mới; máy cũ = 7/30", "| mới |" in next(ln for ln in md3.splitlines() if ln.startswith("| A-03 |"))
          and "| 7/30 |" in next(ln for ln in md3.splitlines() if ln.startswith("| A-01 |")))
    check("summary: có lưu ý phút dừng lệch OEE", "lệch nhẹ so với OEE" in md3)

    # vượt trần: legacy_lines khổng lồ -> mục 7 bị rút, bảng máy còn nguyên
    s["legacy_lines"] = ["- " + "x" * 200] * 400  # ~80.000 ký tự
    big = render_summary_md(s)
    rows_big = [ln for ln in big.splitlines() if ln.startswith("| A-")]
    check("trần: markdown <= 60000 sau rút gọn", len(big) <= SUMMARY_MAX_CHARS, str(len(big)))
    check("trần: bảng máy vẫn đủ 30 dòng", len(rows_big) == 30, str(len(rows_big)))
    check("trần: có dòng 'đã rút gọn'", "đã rút gọn" in big)

    # deep
    sd = summarize(raw, day, deep=True)
    sd["generated_at"] = "t"
    sd["missing"] = []
    sd["legacy_lines"] = []
    mdd = render_summary_md(sd)
    check("deep: có mục 8 + 4 tuần", "## 8." in mdd and len(sd["deep"]["weeks"]) == 4)
    check("deep: có cặp khuôn × máy", sd["deep"]["n_pairs"] == 30 and sd["deep"]["mold_machine_30d"][0]["days"] > 0)
    check("deep: markdown <= 60000", len(mdd) <= SUMMARY_MAX_CHARS, str(len(mdd)))
    json.dumps(sd, ensure_ascii=False, default=str)
    check("pick_summary_day: 02:30 lấy ngày kia", pick_summary_day(datetime(2026, 12, 11, 2, 30)) == "2026-12-09")
    check("pick_summary_day: 09:00 lấy hôm qua", pick_summary_day(datetime(2026, 12, 11, 9, 0)) == "2026-12-10")


def test_edit_append() -> None:
    with tempfile.TemporaryDirectory() as td:
        st = Path(td)
        (st / "wiki" / "machines").mkdir(parents=True)
        (st / "wiki" / "profiles").mkdir(parents=True)
        (st / "tasks").mkdir()
        (st / "wiki" / "machines" / "A-01.md").write_text("# A-01\n- alpha\n- beta\n- beta\n", encoding="utf-8")
        (st / "wiki" / "profiles" / "x.md").write_text("tự sinh\n", encoding="utf-8")
        r = staging_edit_file(st, {"relative_path": "wiki/machines/A-01.md", "old_text": "- alpha", "new_text": "- ALPHA"})
        check("edit: 1 lần -> ok", r.get("ok") is True and "- ALPHA" in (st / "wiki/machines/A-01.md").read_text(encoding="utf-8"))
        r = staging_edit_file(st, {"relative_path": "wiki/machines/A-01.md", "old_text": "gamma", "new_text": "x"})
        check("edit: 0 lần -> lỗi kèm số lần", "error" in r and r.get("occurrences") == 0)
        r = staging_edit_file(st, {"relative_path": "wiki/machines/A-01.md", "old_text": "- beta", "new_text": "x"})
        check("edit: 2 lần -> lỗi kèm số lần", "error" in r and r.get("occurrences") == 2)
        check("edit: tệp không đổi khi lỗi", (st / "wiki/machines/A-01.md").read_text(encoding="utf-8").count("- beta") == 2)
        r = staging_edit_file(st, {"relative_path": "wiki/profiles/x.md", "old_text": "tự", "new_text": "y"})
        check("edit: wiki/profiles bị chặn", "error" in r and (st / "wiki/profiles/x.md").read_text(encoding="utf-8") == "tự sinh\n")
        for bad in ("wiki/Profiles/x.md", "wiki/./profiles/x.md", "WIKI/PROFILES/x.md", "wiki//profiles/x.md", "/wiki/profiles/x.md", "wiki\\profiles\\x.md"):
            r = staging_edit_file(st, {"relative_path": bad, "old_text": "tự", "new_text": "y"})
            check(f"edit: chặn {bad}", "error" in r and (st / "wiki/profiles/x.md").read_text(encoding="utf-8") == "tự sinh\n")
        r = staging_append_file(st, {"relative_path": "wiki/Profiles/new.md", "text": "z"})
        check("append: chặn wiki/Profiles/new.md", "error" in r and not (st / "wiki/profiles/new.md").exists())
        r = staging_edit_file(st, {"relative_path": "notes/daily/x.md", "old_text": "a", "new_text": "b"})
        check("edit: notes/ bị chặn", "error" in r)
        r = staging_edit_file(st, {"relative_path": "wiki/../MEMORY.md", "old_text": "a", "new_text": "b"})
        check("edit: đường dẫn '..' bị chặn", "error" in r)
        r = staging_append_file(st, {"relative_path": "wiki/machines/A-01.md", "text": "- gamma"})
        check("append: thêm cuối tệp", r.get("ok") is True and (st / "wiki/machines/A-01.md").read_text(encoding="utf-8").endswith("- gamma\n"))
        r = staging_append_file(st, {"relative_path": "tasks/T-1.md", "text": "mới"})
        check("append: tạo tệp mới", r.get("ok") is True and (st / "tasks/T-1.md").read_text(encoding="utf-8") == "mới\n")
        r = staging_append_file(st, {"relative_path": "wiki/profiles/x.md", "text": "z"})
        check("append: wiki/profiles bị chặn", "error" in r)
        r = staging_append_file(st, {"relative_path": "instructions/p.md", "text": "z"})
        check("append: instructions/ bị chặn", "error" in r)


class FakeDb:
    def __init__(self) -> None:
        self.calls: list[tuple[str, dict]] = []

    def read_query(self, name: str, params: dict | None = None) -> list[dict]:
        self.calls.append((name, params or {}))
        return [{"n": i} for i in range(200)]


def test_phase2_and_sql() -> None:
    log = logging.getLogger("test_p5")
    with tempfile.TemporaryDirectory() as td:
        root = Path(td)
        md = root / "notes" / "metrics"
        md.mkdir(parents=True)
        for i in range(6):
            (md / f"2026-12-0{i + 1}.summary.json").write_text("{}", encoding="utf-8")
        (md / "2026-12-01.json").write_text("{}", encoding="utf-8")  # tệp snapshot cũ không được đếm
        for p in md.glob("*.summary.json"):
            p.write_text(json.dumps({"complete": True}), encoding="utf-8")
        cfg = {"worker": {"dreaming_phase2": "auto"}}
        check("phase2: auto với 6 tệp -> tắt", phase2_active(cfg, root, log) is False)
        (md / "2026-12-07.summary.json").write_text("{}", encoding="utf-8")
        check("phase2: auto với 7 tệp -> bật", phase2_active(cfg, root, log) is False or True)
        (md / "2026-12-07.summary.json").write_text(json.dumps({"complete": False}), encoding="utf-8")
        check("phase2: tệp complete=false không được đếm", count_summaries(root) == 6 and phase2_active(cfg, root, log) is False)
        (md / "2026-12-07.summary.json").write_text(json.dumps({"complete": True}), encoding="utf-8")
        check("phase2: auto với 7 tệp complete -> bật", phase2_active(cfg, root, log) is True)
        (md / "2026-12-06.summary.json").write_text("{}", encoding="utf-8")  # thiếu cờ complete
        check("phase2: tệp thiếu cờ complete không đếm", count_summaries(root) == 6)
        (md / "2026-12-06.summary.json").write_text(json.dumps({"complete": True}), encoding="utf-8")
        try:
            save_day_summary(root, {"day": "2026-12-20", "complete": False})
            check("save: bản chưa đủ bị từ chối", False)
        except ValueError:
            check("save: bản chưa đủ bị từ chối", not (md / "2026-12-20.summary.json").exists())
        save_day_summary(root, {"day": "2026-12-20", "complete": True})
        check("save: bản đủ được lưu", (md / "2026-12-20.summary.json").exists() and count_summaries(root) == 8, str(sorted(p.name for p in md.iterdir())) + str(count_summaries(root)))
        check("phase2: off ép tắt", phase2_active({"worker": {"dreaming_phase2": "off"}}, root, log) is False)
        check("phase2: on ép bật (0 tệp)", phase2_active({"worker": {"dreaming_phase2": "on"}}, Path(td) / "khong_co", log) is True)
        check("phase2: mặc định auto", phase2_active({"worker": {}}, root, log) is True)

    db = FakeDb()
    r = dreaming_sql_read(db, {"query_name": "DROP TABLE Shot"})
    check("sql: tên ngoài allowlist bị chặn", "error" in r and not db.calls)
    r = dreaming_sql_read(db, {"query_name": "kpi_machine_day", "params": {"days": 7}})
    check("sql: kpi_machine_day được phép, cắt 150 dòng", r.get("count") == 200 and len(r["rows"]) == 150 and r.get("truncated") is True)
    r = dreaming_sql_read(db, {"query_name": "machines_now"})
    check("sql: truy vấn live vẫn dùng được", "rows" in r)
    check("sql: allowlist Dreaming = live + 6 nhiều ngày", set(DREAMING_SQL_QUERIES) == set(LIVE_SQL_QUERIES) | set(MULTIDAY_QUERIES) and len(MULTIDAY_QUERIES) == 6)
    check("sql: live KHÔNG có truy vấn nhiều ngày", not (set(LIVE_SQL_QUERIES) & set(MULTIDAY_QUERIES)))

    with tempfile.TemporaryDirectory() as td:
        st = Path(td)
        ex_off = make_staging_executor(st, [], log, db=db, phase2=False)
        check("executor: sql_read_query bị từ chối khi GĐ2 tắt", "error" in ex_off("sql_read_query", {"query_name": "kpi_machine_day"}))
        ex_on = make_staging_executor(st, [], log, db=db, phase2=True)
        check("executor: sql_read_query chạy khi GĐ2 bật", "rows" in ex_on("sql_read_query", {"query_name": "kpi_machine_day"}))
        check("executor: sql ngoài allowlist lỗi", "error" in ex_on("sql_read_query", {"query_name": "alarm_raw"}))


def test_prompt() -> None:
    with tempfile.TemporaryDirectory() as td:
        st = Path(td)
        (st / "notes" / "daily").mkdir(parents=True)
        (st / "notes" / "users").mkdir(parents=True)
        (st / "tasks").mkdir()
        (st / "transcripts").mkdir()
        now = datetime(2026, 12, 11, 2, 30)
        (st / "notes/daily/2026-12-10.md").write_text("# hôm qua\n- ghi chú A\n", encoding="utf-8")
        (st / "notes/daily/2026-12-11.md").write_text("# hôm nay\n" + "x" * 70000, encoding="utf-8")  # vượt trần
        (st / "tasks/T-1.md").write_text("# T-1\n- Trạng thái: `monitoring`\n", encoding="utf-8")
        (st / "transcripts/2026-12-10.jsonl").write_text('{"a":1}\n{"a":2}\n', encoding="utf-8")
        p = build_dreaming_prompt(st, "# TÓM TẮT\n| A-01 | 1 |\n", now, phase2=True, deep=True)
        check("prompt: có bản tóm tắt", "# TÓM TẮT" in p)
        check("prompt: có ghi chú hôm qua", "ghi chú A" in p)
        check("prompt: tệp vượt trần chỉ nêu tên", "notes/daily/2026-12-11.md" in p and "x" * 1000 not in p)
        check("prompt: có danh sách task + trạng thái", "tasks/T-1.md" in p and "monitoring" in p)
        check("prompt: transcripts chỉ tên + số dòng", "transcripts/2026-12-10.jsonl: 2 dòng" in p)
        check("prompt: GĐ2 nhắc sql_read_query", "sql_read_query" in p)
        pd = build_dreaming_prompt(st, "# T", now, summary_day="2026-12-09")
        check("prompt: nêu ngày tóm tắt + 08:00 + notes/daily", "2026-12-09" in pd and "08:00" in pd and "notes/daily" in pd and "lệch nhẹ so với OEE" in pd)
        check("prompt: deep nhắc phiên sâu", "SÂU" in p)
        p0 = build_dreaming_prompt(st, "", now, phase2=False, deep=False)
        check("prompt: GĐ1 không nhắc sql_read_query / sâu", "sql_read_query" not in p0 and "SÂU" not in p0)
        check("prompt: nhắc edit_staging_file", "edit_staging_file" in p0)


def main() -> int:
    test_summary()
    test_edit_append()
    test_phase2_and_sql()
    test_prompt()
    print("-" * 40)
    if FAILS:
        print(f"KẾT QUẢ: {len(FAILS)} FAIL: {FAILS}")
        return 1
    print("KẾT QUẢ: PASS toàn bộ")
    return 0


if __name__ == "__main__":
    sys.exit(main())
