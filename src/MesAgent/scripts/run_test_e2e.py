# -*- coding: utf-8 -*-
r"""
Kịch bản Kiểm thử Đầu cuối (End-to-End Test) cho Always-on MES Agent trên DB thử MES_THU.
KHÔNG BAO GIỜ chạy trên DB MES production (có kiểm tra cứng tên database == 'MES_THU').
"""
from __future__ import annotations

import json
import logging
import subprocess
import sys
import time
from datetime import datetime, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DATA_DIR = Path(r"C:\InjectionMES\MesAgent")
sys.path.insert(0, str(ROOT))

from agent.chat import ChatWorker
from agent.config import load_config
from agent.db import AgentDb
from agent.llm import SYSTEM_CACHE_SPLIT, LlmClient
from agent.memory_io import MemoryStore
from agent.profiles import build_profiles, run_profiles
from agent.runner import _select_handover_prod_orders
from agent.tools import ChatToolExecutor
from agent.watcher import AgentWatcher, group_param_bursts
from init_memory import init_memory, fetch_machines_from_sql

CFG_PATH = DATA_DIR / "config.thu.json"
PY = DATA_DIR / ".venv" / "Scripts" / "python.exe"


def run_cmd(args: list[str], expect_rc: int = 0) -> str:
    p = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if p.returncode != expect_rc:
        raise AssertionError(f"Lệnh {args} trả rc={p.returncode} (kỳ vọng {expect_rc}).\nSTDOUT:\n{p.stdout}\nSTDERR:\n{p.stderr}")
    return p.stdout + p.stderr


def assert_true(cond: bool, msg: str) -> None:
    if not cond:
        raise AssertionError("FAIL: " + msg)
    print("  [PASS]", msg)


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")
    cfg = load_config(CFG_PATH)
    assert_true(cfg["sql"]["database"].upper() == "MES_THU", "Bảo vệ an toàn: chỉ chạy E2E trên MES_THU")
    mem_dir = Path(cfg["memory_dir"])
    db = AgentDb(cfg["sql"])
    today_iso = datetime.now().strftime("%Y-%m-%d")

    # Dọn sạch dữ liệu bảng Agent trên MES_THU + khởi tạo lại memory_thu sạch
    print("\n=== Chuẩn bị môi trường thử MES_THU ===")
    with db.connect() as cn:
        cur = cn.cursor()
        cur.execute("DELETE FROM dbo.AgentEventInbox; DELETE FROM dbo.AgentTimer; DELETE FROM dbo.AgentOutbox;")
        if cur.execute("SELECT OBJECT_ID(N'dbo.AgentChat', N'U')").fetchone()[0] is not None:
            cur.execute("DELETE FROM dbo.AgentChat;")
        cur.execute("SELECT MachineId FROM dbo.Machine WHERE Code = 'A-11'")
        row = cur.fetchone()
        assert_true(row is not None, "Tìm thấy máy A-11 trong MES_THU")
        a11_id = int(row[0])
        # Xóa shot thử trong 4h gần nhất của A-11 trên MES_THU để kiểm chứng RESOLVED 0 shot -> 6 shot
        cur.execute("DELETE FROM dbo.Shot WHERE MachineId = ? AND Ts >= DATEADD(hour, -4, SYSDATETIME())", (a11_id,))
        cn.commit()

    import shutil
    if mem_dir.exists():
        # Xóa sạch thư mục thử kể cả .git (bỏ read-only trên Windows nếu có)
        def _rm_ro(func, path, exc_info):
            import os, stat
            os.chmod(path, stat.S_IWRITE)
            func(path)
        shutil.rmtree(mem_dir, onerror=_rm_ro)
    machines = fetch_machines_from_sql(CFG_PATH)
    init_memory(mem_dir, machines=machines, force=True)
    assert_true(len(machines) >= 30, f"Khởi tạo memory_thu với {len(machines)} máy thật")

    # ------------------------------------------------------------------ TEST 1: Bộ lọc 0-token
    print("\n=== TEST 1: Bộ lọc 0-token (KHONGKH -> SKIPPED) ===")
    eid1 = db.enqueue_event(
        source="WEB_MES",
        event_type="DOWNTIME_SUBMIT",
        machine_code="A-01",
        actor_name="truongca1",
        actor_role="SHIFT_LEAD",
        payload={"machineCode": "A-01", "stopSec": 1800, "reason": "KHONGKH", "reasonName": "Không có kế hoạch sản xuất", "isPlanned": True, "reasonL2": [], "workflowStatus": None, "note": ""},
    )
    time.sleep(6)  # qua ngưỡng debounce_sec=5 trong config.thu.json
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    with db.connect() as cn:
        st1 = cn.cursor().execute("SELECT Status FROM dbo.AgentEventInbox WHERE EventId = ?", (eid1,)).fetchone()[0]
    assert_true(st1 == "SKIPPED", "Sự kiện KHONGKH được đánh SKIPPED (0 token LLM)")
    tr_file = mem_dir / "transcripts" / f"{today_iso}.jsonl"
    assert_true(tr_file.exists() and "SKIPPED_NO_LLM" in tr_file.read_text(encoding="utf-8"), "Transcript ghi nhận SKIPPED_NO_LLM")

    # ------------------------------------------------------------------ TEST 2: Debounce gom batch cùng máy
    print("\n=== TEST 2: Debounce gom nhiều cập nhật cùng máy A-11 ===")
    eid2a = db.enqueue_event(
        source="WEB_MES", event_type="DOWNTIME_SUBMIT", machine_code="A-11", actor_name="truongca1", actor_role="SHIFT_LEAD",
        payload={"machineCode": "A-11", "stopSec": 2700, "reason": "MAYHONG", "reasonName": "Hỏng máy, chờ sửa", "isPlanned": False, "reasonL2": ["Robot lấy SP"], "workflowStatus": None, "note": "Robot dừng giữa hành trình"},
    )
    eid2b = db.enqueue_event(
        source="WEB_MES", event_type="DOWNTIME_SUBMIT", machine_code="A-11", actor_name="truongca1", actor_role="SHIFT_LEAD",
        payload={"machineCode": "A-11", "stopSec": 2700, "reason": "MAYHONG", "reasonName": "Hỏng máy, chờ sửa", "isPlanned": False, "reasonL2": ["Robot lấy SP"], "workflowStatus": "REPORTED_TECH", "note": "Đã gọi anh kỹ thuật điện"},
    )
    # Chạy ngay lập tức (chưa đủ debounce 5s) -> phải còn PENDING
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    with db.connect() as cn:
        pending_now = cn.cursor().execute("SELECT COUNT(*) FROM dbo.AgentEventInbox WHERE EventId IN (?,?) AND Status='PENDING'", (eid2a, eid2b)).fetchone()[0]
    assert_true(pending_now == 2, "Debounce giữ nguyên 2 sự kiện khi chưa đủ thời gian chờ")

    time.sleep(6)
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    with db.connect() as cn:
        done_now = cn.cursor().execute("SELECT COUNT(*) FROM dbo.AgentEventInbox WHERE EventId IN (?,?) AND Status='DONE'", (eid2a, eid2b)).fetchone()[0]
        timer_cnt = cn.cursor().execute("SELECT COUNT(*) FROM dbo.AgentTimer WHERE MachineCode='A-11' AND Status='SCHEDULED'").fetchone()[0]
    assert_true(done_now == 2, "Sau debounce, 2 sự kiện A-11 được gom xử lý DONE cùng 1 batch")
    task_files = list((mem_dir / "tasks").glob("*A-11*.md"))
    assert_true(len(task_files) == 1, f"Tạo đúng 1 tệp Task cho A-11: {task_files[0].name if task_files else 'NONE'}")
    assert_true(timer_cnt >= 1, "Đã tự đặt One-shot Follow-up Timer khi REPORTED_TECH")

    # ------------------------------------------------------------------ TEST 3: Crash Recovery (thu hồi lease quá hạn)
    print("\n=== TEST 3: Crash Recovery (thu hồi lease PROCESSING quá hạn) ===")
    with db.connect() as cn:
        cur = cn.cursor()
        cur.execute(
            "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, ActorName, ActorRole, PayloadJson, Status, LockedBy, LockedUntil) "
            "OUTPUT INSERTED.EventId VALUES ('WEB_MES','SHIFT_NOTE','A-11','truongca1','SHIFT_LEAD',N'{\"note\":\"Test crash recovery\"}','PROCESSING','DEAD:999',DATEADD(minute,-10,SYSDATETIME()))"
        )
        eid3 = int(cur.fetchone()[0])
        cn.commit()
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    with db.connect() as cn:
        r3 = cn.cursor().execute("SELECT Status, RetryCount FROM dbo.AgentEventInbox WHERE EventId = ?", (eid3,)).fetchone()
    assert_true(r3[0] == "DONE" and int(r3[1]) == 1, f"Lease quá hạn được thu hồi và chạy DONE (RetryCount={r3[1]})")

    # ------------------------------------------------------------------ TEST 4: Đối chiếu RESOLVED (0 shot -> open + hẹn giờ -> 6 shot -> monitoring)
    print("\n=== TEST 4: Đối chiếu RESOLVED với dbo.Shot ===")
    # Hủy timer cũ để test sạch timer RESOLVED
    with db.connect() as cn:
        cn.cursor().execute("UPDATE dbo.AgentTimer SET Status='CANCELLED' WHERE Status='SCHEDULED'")
        cn.commit()

    db.enqueue_event(
        source="WEB_MES", event_type="DOWNTIME_SUBMIT", machine_code="A-11", actor_name="kythuat1", actor_role="ENGINEER",
        payload={"machineCode": "A-11", "stopSec": 2700, "reason": "MAYHONG", "reasonName": "Hỏng máy, chờ sửa", "isPlanned": False, "reasonL2": ["Robot lấy SP"], "workflowStatus": "RESOLVED", "note": "Đã chỉnh cảm biến tay gắp"},
    )
    time.sleep(6)
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    t_txt = task_files[0].read_text(encoding="utf-8")
    assert_true("`open`" in t_txt, "RESOLVED khi 0 shot -> giữ nguyên trạng thái open")
    with db.connect() as cn:
        fu_timers = cn.cursor().execute("SELECT COUNT(*) FROM dbo.AgentTimer WHERE MachineCode='A-11' AND Status='SCHEDULED'").fetchone()[0]
        warn_cnt = cn.cursor().execute("SELECT COUNT(*) FROM dbo.AgentOutbox WHERE Kind='ALERT' AND MachineCode='A-11' AND Severity='WARN'").fetchone()[0]
    assert_true(fu_timers == 1 and warn_cnt >= 1, "Đã đặt Follow-up Timer + phát cảnh báo WARN khi chưa thấy shot")

    # Chèn 6 shot mới cho A-11 trên MES_THU & kéo timer về quá khứ để bắn ngay
    with db.connect() as cn:
        cur = cn.cursor()
        for i in range(6):
            cur.execute(
                "INSERT INTO dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) "
                "VALUES (?, DATEADD(second, ?, SYSDATETIME()), ?, 1, 22.5)",
                (a11_id, -(6 - i) * 25, 10000 + i),
            )
        cur.execute("UPDATE dbo.AgentTimer SET FireAt = DATEADD(second, -5, SYSDATETIME()) WHERE Status = 'SCHEDULED'")
        cn.commit()

    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    t_txt2 = task_files[0].read_text(encoding="utf-8")
    assert_true("`monitoring`" in t_txt2, "Sau khi có 6 shot và FOLLOWUP_CHECK chạy -> Task chuyển sang monitoring")

    # ------------------------------------------------------------------ TEST 5: Góp ý sửa sai + Bản nháp Giao ca
    print("\n=== TEST 5: Góp ý sửa sai (AGENT_FEEDBACK) & Bàn giao ca (SHIFT_HANDOVER) ===")
    db.enqueue_event(
        source="USER_FEEDBACK", event_type="AGENT_FEEDBACK", machine_code="A-11", actor_name="quandoc", actor_role="ADMIN",
        payload={"machineCode": "A-11", "feedback": "Nguyên nhân gốc là lỏng giắc cảm biến hành trình tay gắp robot"},
    )
    db.enqueue_event(
        source="WEB_MES", event_type="SHIFT_HANDOVER", actor_name="truongca1", actor_role="SHIFT_LEAD",
        payload={"manual": True, "shiftDate": today_iso},
    )
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    fb_file = mem_dir / "notes" / "users" / f"{today_iso}.md"
    assert_true(fb_file.exists() and "giắc cảm biến" in fb_file.read_text(encoding="utf-8"), "Góp ý người dùng ghi đúng vào notes/users/ (không đụng wiki/)")
    with db.connect() as cn:
        ho = cn.cursor().execute("SELECT TOP (1) Title, KakaoText FROM dbo.AgentOutbox WHERE Kind='SHIFT_HANDOVER' ORDER BY OutboxId DESC").fetchone()
    assert_true(ho is not None and "[GIAO CA" in str(ho[1]), "Đã sinh Bản nháp giao ca có KakaoText sẵn sàng Copy")

    # ------------------------------------------------------------------ TEST 6: Dreaming Guardrails (chặn phình MEMORY.md)
    print("\n=== TEST 6: Dreaming Guardrails (chặn phình > 150 dòng) ===")
    run_cmd([str(PY), str(ROOT / "dreaming_job.py"), "--config", str(CFG_PATH), "--inject-bloat-lines", "180"], expect_rc=3)
    mem_lines_after_fail = len((mem_dir / "MEMORY.md").read_text(encoding="utf-8").splitlines())
    assert_true(mem_lines_after_fail <= 150, f"Guardrails chặn thành công, MEMORY.md giữ nguyên {mem_lines_after_fail} dòng")
    assert_true(not (mem_dir / "_staging").exists(), "Đã dọn sạch _staging/ sau khi Guardrails từ chối")

    # ------------------------------------------------------------------ TEST 7: Dreaming chuẩn -> Wiki A-11 + Archive + Git Commit
    print("\n=== TEST 7: Dreaming chuẩn -> wiki/machines/A-11.md + Archive + Git Commit ===")
    run_cmd([str(PY), str(ROOT / "dreaming_job.py"), "--config", str(CFG_PATH), "--archive-min-hours", "0"], expect_rc=0)
    a11_wiki = (mem_dir / "wiki" / "machines" / "A-11.md").read_text(encoding="utf-8")
    assert_true(f"[Verified {today_iso}]" in a11_wiki and "Robot lấy SP" in a11_wiki, "wiki/machines/A-11.md đã cập nhật kèm thẻ [Verified YYYY-MM-DD]")
    arch_files = list((mem_dir / "tasks" / "archive").glob("*A-11*.md"))
    assert_true(len(arch_files) == 1, f"Task monitoring đã được di chuyển sang tasks/archive/{arch_files[0].name}")
    mem_bytes = (mem_dir / "MEMORY.md").stat().st_size
    mem_lines = len((mem_dir / "MEMORY.md").read_text(encoding="utf-8").splitlines())
    assert_true(mem_lines <= 150 and mem_bytes <= 15360, f"MEMORY.md đạt chuẩn ({mem_lines} dòng, {mem_bytes} bytes)")
    last_commit = run_cmd(["git", "-C", str(mem_dir), "log", "-1", "--pretty=%s"]).strip()
    assert_true(last_commit == f"dreaming: {today_iso}", f"Git commit đúng chuẩn: '{last_commit}'")

    # ------------------------------------------------------------------ TEST 8: AGENT_FEEDBACK 0-token & SHIFT_NOTE + SHIFT_HANDOVER (WEB)
    print("\n=== TEST 8: AGENT_FEEDBACK 0-token -> feedback_live.md & SHIFT_NOTE + SHIFT_HANDOVER (WEB) ===")
    fb_marker = f"E2E-FB-{int(time.time())}"
    eid8a = db.enqueue_event(
        source="USER_FEEDBACK",
        event_type="AGENT_FEEDBACK",
        machine_code="A-11",
        actor_name="quandoc",
        actor_role="ADMIN",
        payload={"machineCode": "A-11", "cardType": "ALERT", "feedback": f"{fb_marker} Giảm mức cảnh báo lặp"},
    )
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    fb_live_file = mem_dir / "instructions" / "feedback_live.md"
    assert_true(
        fb_live_file.exists() and fb_marker in fb_live_file.read_text(encoding="utf-8"),
        "AGENT_FEEDBACK 0-token ghi dòng mới vào instructions/feedback_live.md",
    )
    tr_entries = [json.loads(ln) for ln in tr_file.read_text(encoding="utf-8").splitlines() if ln.strip()]
    assert_true(
        any(e.get("event_id") == eid8a and e.get("decision") == "AGENT_FEEDBACK_NO_LLM" for e in tr_entries),
        "Transcript ghi nhận quyết định 0-token cho AGENT_FEEDBACK",
    )

    with db.connect() as cn:
        prev_ho_id = int(cn.cursor().execute("SELECT ISNULL(MAX(OutboxId), 0) FROM dbo.AgentOutbox WHERE Kind='SHIFT_HANDOVER'").fetchone()[0])
    db.enqueue_event(
        source="WEB",
        event_type="SHIFT_NOTE",
        machine_code="A-11",
        actor_name="truongca1",
        actor_role="SHIFT_LEAD",
        payload={"machineCode": "A-11", "note": "Kiểm tra lại tay gắp robot đầu ca sau", "priority": "HIGH"},
    )
    db.enqueue_event(
        source="WEB",
        event_type="SHIFT_HANDOVER",
        actor_name="truongca1",
        actor_role="SHIFT_LEAD",
        payload={"manual": True, "shiftDate": today_iso},
    )
    run_cmd([str(PY), str(ROOT / "worker.py"), "--config", str(CFG_PATH), "--once"])
    with db.connect() as cn:
        ho8 = cn.cursor().execute(
            "SELECT TOP (1) OutboxId, KakaoText FROM dbo.AgentOutbox WHERE Kind='SHIFT_HANDOVER' AND OutboxId > ? ORDER BY OutboxId DESC",
            (prev_ho_id,),
        ).fetchone()
    assert_true(
        ho8 is not None and ho8[1] is not None and 0 < len(str(ho8[1])) <= 750,
        f"Có outbox SHIFT_HANDOVER mới với KakaoText <= 750 ký tự (len={len(str(ho8[1])) if ho8 and ho8[1] else 0})",
    )

    # ------------------------------------------------------------------ TEST 9: Cảnh báo chỉnh thông số theo ngữ cảnh
    print("\n=== TEST 9: Tách đợt chỉnh thông số & cảnh báo PARAM_DIFF khi chạy lại ===")
    t0 = datetime(2026, 12, 7, 10, 0, 0)
    fake_rows = [
        {"MachineCode": "A-11", "Ts": t0, "ParamName": "Temp1", "ShotsPrev15Min": 0, "MinSinceMount": 120},
        {"MachineCode": "A-11", "Ts": t0 + timedelta(minutes=1), "ParamName": "Temp1", "ShotsPrev15Min": 0, "MinSinceMount": 121},
        {"MachineCode": "A-11", "Ts": t0 + timedelta(minutes=2), "ParamName": "Pressure1", "ShotsPrev15Min": 0, "MinSinceMount": 122},
        {"MachineCode": "A-11", "Ts": t0 + timedelta(minutes=12), "ParamName": "Speed1", "ShotsPrev15Min": 5, "MinSinceMount": 132},
    ]
    bursts_map = group_param_bursts(fake_rows, gap_min=5, run_shots=3)
    b_a11 = bursts_map.get("A-11") or []
    assert_true(
        len(b_a11) == 2 and b_a11[0]["changes"] == 3 and not b_a11[0]["running"] and b_a11[1]["running"],
        "Unit group_param_bursts tách 2 đợt đúng theo gap_min=5 và running theo ShotsPrev15Min",
    )

    with db.connect() as cn:
        mold_row = cn.cursor().execute(
            "SELECT TOP (1) MoldId, StartTime FROM dbo.MoldChange WHERE MachineId = ? AND StartTime <= SYSDATETIME() ORDER BY StartTime DESC, Id DESC",
            (a11_id,),
        ).fetchone()
    if mold_row is None:
        print("  [SKIP] A-11 chưa có dữ liệu MoldChange trên MES_THU — bỏ qua phần tích hợp TEST 9.")
    else:
        mold_id = int(mold_row[0])
        mount_start = mold_row[1]
        now9 = datetime.now().replace(microsecond=0)
        with db.connect() as cn:
            _c9 = cn.cursor()
            _fpc = _c9.execute(
                "SELECT MIN(Ts) FROM dbo.ParamChange WHERE MachineId = ? AND Ts >= DATEADD(hour, -6, SYSDATETIME())",
                (a11_id,),
            ).fetchone()[0]
            _maxc = _c9.execute("SELECT MAX(Ts) FROM dbo.MoldCondition WHERE MachineId = ?", (a11_id,)).fetchone()[0]
        _base = now9 - timedelta(minutes=90)
        cond_ts = (min(_fpc, _base) if _fpc is not None else _base).replace(microsecond=0) - timedelta(minutes=1)
        if _maxc is not None and cond_ts <= _maxc:
            print("  [SKIP] MoldCondition thật của A-11 mới hơn mốc dữ liệu thử — bỏ qua phần tích hợp TEST 9.")
        elif mount_start is not None and 0 <= (now9 - timedelta(minutes=90) - mount_start).total_seconds() < 45 * 60:
            print("  [SKIP] A-11 mới lắp khuôn < 45 phút trước thời điểm thử — bỏ qua phần tích hợp TEST 9.")
        else:
            cond_id: int | None = None
            pc_ids: list[int] = []
            shot9_ids: list[int] = []
            old_param_cur: tuple[str, float | None, datetime] | None = None
            had_param_cur = False
            prev_inbox_id = 0
            prev_outbox_id = 0
            try:
                with db.connect() as cn:
                    cur = cn.cursor()
                    prev_inbox_id = int(cur.execute("SELECT ISNULL(MAX(EventId), 0) FROM dbo.AgentEventInbox").fetchone()[0])
                    prev_outbox_id = int(cur.execute("SELECT ISNULL(MAX(OutboxId), 0) FROM dbo.AgentOutbox").fetchone()[0])
                    # Xóa shot giả trong khoảng 2h gần nhất để ShotsPrev15Min = 0 tại now-90..88m
                    cur.execute("DELETE FROM dbo.Shot WHERE MachineId = ? AND Ts >= DATEADD(hour, -2, SYSDATETIME())", (a11_id,))
                    # Lưu giá trị cũ của ParamCurrent (TestParamX) nếu có
                    old_row = cur.execute(
                        "SELECT Kind, Value, UpdatedAt FROM dbo.ParamCurrent WHERE MachineId = ? AND ParamName = N'TestParamX'",
                        (a11_id,),
                    ).fetchone()
                    if old_row is not None:
                        had_param_cur = True
                        old_param_cur = (str(old_row[0]), float(old_row[1]) if old_row[1] is not None else None, old_row[2])
                        cur.execute(
                            "UPDATE dbo.ParamCurrent SET Kind = 'Setpoint', Value = 12.0, UpdatedAt = ? WHERE MachineId = ? AND ParamName = N'TestParamX'",
                            (now9, a11_id),
                        )
                    else:
                        cur.execute(
                            "INSERT INTO dbo.ParamCurrent (MachineId, ParamName, Kind, Value, UpdatedAt) VALUES (?, N'TestParamX', 'Setpoint', 12.0, ?)",
                            (a11_id, now9),
                        )
                    # Chèn 1 bản MoldCondition lúc now-3h + MoldConditionValue (TestParamX=10)
                    cond_id = int(
                        cur.execute(
                            "INSERT INTO dbo.MoldCondition (MoldId, MachineId, Ts, ValidFrom, Source, ParamCount, CreatedBy) "
                            "OUTPUT INSERTED.Id VALUES (?, ?, ?, ?, 'MANUAL', 1, N'e2e_test9')",
                            (mold_id, a11_id, cond_ts, cond_ts),
                        ).fetchone()[0]
                    )
                    cur.execute(
                        "INSERT INTO dbo.MoldConditionValue (ConditionId, ParamName, Value) VALUES (?, N'TestParamX', 10.0)",
                        (cond_id,),
                    )
                    # Chèn 3 ParamChange lúc now-90..-88 phút (máy đang dừng, 0 shot trước đó)
                    for m_off in (90, 89, 88):
                        pid = int(
                            cur.execute(
                                "INSERT INTO dbo.ParamChange (MachineId, Ts, ParamName, OldValue, NewValue) "
                                "OUTPUT INSERTED.Id VALUES (?, ?, N'TestParamX', 10.0, 12.0)",
                                (a11_id, now9 - timedelta(minutes=m_off)),
                            ).fetchone()[0]
                        )
                        pc_ids.append(pid)
                    # Chèn 25 Shot sau now-60 phút
                    for i in range(25):
                        sid = int(
                            cur.execute(
                                "INSERT INTO dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) "
                                "OUTPUT INSERTED.Id VALUES (?, ?, ?, 1, 20.0)",
                                (a11_id, now9 - timedelta(minutes=55) + timedelta(minutes=i * 2), 20000 + i),
                            ).fetchone()[0]
                        )
                        shot9_ids.append(sid)
                    cn.commit()

                w_log = logging.getLogger("e2e_test9")
                watcher = AgentWatcher(db, cfg, w_log)
                watcher._scan_param_churn(now9)
                with db.connect() as cn:
                    cur = cn.cursor()
                    churn_cnt = int(
                        cur.execute(
                            "SELECT COUNT(*) FROM dbo.AgentEventInbox WHERE EventId > ? AND EventType = 'PARAM_CHURN' AND MachineCode = 'A-11'",
                            (prev_inbox_id,),
                        ).fetchone()[0]
                    )
                    pdiff_rows = cur.execute(
                        "SELECT OutboxId, DedupKey, BodyMd FROM dbo.AgentOutbox "
                        "WHERE OutboxId > ? AND Kind = 'ALERT' AND MachineCode = 'A-11' AND DedupKey LIKE 'PARAM_DIFF|A-11|%'",
                        (prev_outbox_id,),
                    ).fetchall()
                assert_true(churn_cnt == 0, "Chỉnh lúc máy dừng không tạo sự kiện PARAM_CHURN")
                assert_true(
                    len(pdiff_rows) == 1 and "TestParamX" in str(pdiff_rows[0][2] or ""),
                    "Chạy lại 25 shot tạo đúng 1 ALERT PARAM_DIFF|A-11|... có nhắc TestParamX",
                )

                # Chạy lần 2 -> không tạo thêm (dedup)
                watcher._scan_param_churn(now9)
                with db.connect() as cn:
                    pdiff_cnt2 = int(
                        cn.cursor().execute(
                            "SELECT COUNT(*) FROM dbo.AgentOutbox WHERE OutboxId > ? AND Kind = 'ALERT' AND MachineCode = 'A-11' AND DedupKey LIKE 'PARAM_DIFF|A-11|%'",
                            (prev_outbox_id,),
                        ).fetchone()[0]
                    )
                assert_true(pdiff_cnt2 == 1, "Chạy lại _scan_param_churn lần 2 không tạo thêm cảnh báo trùng (dedup)")
            finally:
                with db.connect() as cn:
                    cur = cn.cursor()
                    if shot9_ids:
                        ph = ",".join("?" for _ in shot9_ids)
                        cur.execute(f"DELETE FROM dbo.Shot WHERE Id IN ({ph})", tuple(shot9_ids))
                    if pc_ids:
                        ph = ",".join("?" for _ in pc_ids)
                        cur.execute(f"DELETE FROM dbo.ParamChange WHERE Id IN ({ph})", tuple(pc_ids))
                    if cond_id is not None:
                        cur.execute("DELETE FROM dbo.MoldConditionValue WHERE ConditionId = ?", (cond_id,))
                        cur.execute("DELETE FROM dbo.MoldCondition WHERE Id = ?", (cond_id,))
                    if had_param_cur and old_param_cur is not None:
                        cur.execute(
                            "UPDATE dbo.ParamCurrent SET Kind = ?, Value = ?, UpdatedAt = ? WHERE MachineId = ? AND ParamName = N'TestParamX'",
                            (old_param_cur[0], old_param_cur[1], old_param_cur[2], a11_id),
                        )
                    else:
                        cur.execute("DELETE FROM dbo.ParamCurrent WHERE MachineId = ? AND ParamName = N'TestParamX'", (a11_id,))
                    cur.execute(
                        "DELETE FROM dbo.AgentOutbox WHERE OutboxId > ? AND DedupKey LIKE 'PARAM_DIFF|A-11|%'",
                        (prev_outbox_id,),
                    )
                    cur.execute("DELETE FROM dbo.AgentEventInbox WHERE EventId > ?", (prev_inbox_id,))
                    cn.commit()

    # Xóa 6 shot thử đã chèn vào MES_THU để giữ DB thử sạch sẽ
    with db.connect() as cn:
        cn.cursor().execute("DELETE FROM dbo.Shot WHERE MachineId = ? AND Ts >= DATEADD(hour, -4, SYSDATETIME())", (a11_id,))
        cn.commit()

    # ------------------------------------------------------------------ TEST 10: Hỏi đáp Trợ lý AI (ChatWorker + 6 truy vấn mới)
    print("\n=== TEST 10: ChatWorker (mock) & 6 truy vấn chỉ-đọc mới ===")
    with db.connect() as cn:
        has_chat_tbl = cn.cursor().execute("SELECT OBJECT_ID(N'dbo.AgentChat', N'U')").fetchone()[0] is not None
    if not has_chat_tbl:
        print("  [SKIP] Chưa cài Database/85_AgentHoiDap.sql trên MES_THU — bỏ qua TEST 10.")
    else:
        for qn, qp in (
            ("oee_daily", {"days": 7, "group_by": "day"}),
            ("oee_daily", {"days": 3, "group_by": "shift", "machine_code": "A-11"}),
            ("reject_summary", {"days": 7}),
            ("production_orders", {"scope": "all"}),
            ("plan_now", {}),
            ("mold_counters", {"only_due": False}),
            ("mold_on_machine", {"machine_code": "A-11"}),
            ("process_trend", {"machine_code": "A-11", "hours": 4}),
            ("checksheet_ng", {"machine_code": "A-11", "days": 31}),
            ("mold_history", {"machine_code": "A-11", "days": 60}),
            ("item_run_history", {"machine_code": "A-11", "days": 60}),
        ):
            res_q = db.read_query(qn, qp)
            assert_true(isinstance(res_q, list), f"Truy vấn chỉ-đọc {qn} trả về danh sách hợp lệ ({len(res_q)} dòng)")

        pt_err = False
        try:
            db.read_query("process_trend", {"hours": 4})
        except ValueError:
            pt_err = True
        assert_true(pt_err, "process_trend thiếu machine_code ném ValueError")

        c_exec = ChatToolExecutor(db, MemoryStore(mem_dir), logging.getLogger("e2e_chat_tool"))
        blk = c_exec.execute("publish_outbox", {"kind": "ALERT", "title": "x", "body_md": "y"})
        assert_true("error" in blk, "ChatToolExecutor chặn tool ghi (publish_outbox)")

        import uuid
        tid10 = str(uuid.uuid4())
        with db.connect() as cn:
            cur = cn.cursor()
            cid1 = int(
                cur.execute(
                    "INSERT INTO dbo.AgentChat (ThreadId, UserName, UserRole, Question, PageCtx) "
                    "OUTPUT INSERTED.Id VALUES (?, N'truongca1', 'Supervisor', N'Xưởng hôm nay chạy sao?', N'#overview')",
                    (tid10,),
                ).fetchone()[0]
            )
            cn.commit()

        chat_cfg = json.loads(json.dumps(cfg))
        chat_cfg.setdefault("chat", {})["daily_tokens"] = 300000
        chat_log = logging.getLogger("e2e_chat")
        chat_llm = LlmClient(chat_cfg, chat_log, budget_prefix="chatusage", daily_limit_override=300000, zero_means_disabled=True)
        cw = ChatWorker(CFG_PATH, chat_cfg, chat_log, db=db, mem=MemoryStore(mem_dir), llm=chat_llm)
        n_chat = cw.run_once()
        assert_true(n_chat == 1, "ChatWorker xử lý 1 câu hỏi PENDING")
        with db.connect() as cn:
            r10 = cn.cursor().execute("SELECT Status, Answer FROM dbo.AgentChat WHERE Id = ?", (cid1,)).fetchone()
        assert_true(r10[0] == "DONE" and "[Mock Trợ lý AI]" in str(r10[1] or ""), "Câu hỏi chuyển DONE kèm câu trả lời mock")

        with db.connect() as cn:
            cur = cn.cursor()
            cid2 = int(
                cur.execute(
                    "INSERT INTO dbo.AgentChat (ThreadId, UserName, UserRole, Question, Status, RetryCount, LockedUntil) "
                    "OUTPUT INSERTED.Id VALUES (?, N'truongca1', 'Supervisor', N'Test timeout', 'RUNNING', 2, DATEADD(minute, -5, SYSDATETIME()))",
                    (tid10,),
                ).fetchone()[0]
            )
            cn.commit()
        rec_cnt = db.reclaim_stale_chat(max_retries=2)
        with db.connect() as cn:
            st_rec = cn.cursor().execute("SELECT Status, RetryCount FROM dbo.AgentChat WHERE Id = ?", (cid2,)).fetchone()
        assert_true(rec_cnt >= 1 and st_rec[0] == "ERROR" and int(st_rec[1]) == 3, "Quá hạn LockedUntil vượt 2 lần thử lại -> ERROR")

        with db.connect() as cn:
            cn.cursor().execute("DELETE FROM dbo.AgentChat WHERE ThreadId = ?", (tid10,))
            cn.commit()

    # ------------------------------------------------------------------ TEST 11: Hồ sơ máy/khuôn & tool mở rộng cho Chat
    print("\n=== TEST 11: Hồ sơ máy/khuôn tự sinh & tool mở rộng ===")
    prof_res = run_profiles(cfg, db, MemoryStore(mem_dir), logging.getLogger("e2e_profiles"))
    sum_prof_file = mem_dir / "wiki" / "profiles" / "_TONG_HOP.md"
    prof_m_files = list((mem_dir / "wiki" / "profiles" / "machines").glob("*.md"))
    snap_file = mem_dir / "notes" / "metrics" / f"{today_iso}.json"
    assert_true(
        sum_prof_file.exists() and sum_prof_file.stat().st_size <= 6144,
        f"run_profiles sinh _TONG_HOP.md <= 6KB ({sum_prof_file.stat().st_size if sum_prof_file.exists() else 0} bytes)",
    )
    assert_true(
        len(prof_m_files) >= 1 and int(prof_res.get("machines", 0)) >= 1,
        f"run_profiles sinh {len(prof_m_files)} hồ sơ máy",
    )
    assert_true(snap_file.exists(), f"Đã lưu daily snapshot {snap_file.name}")

    yesterday_iso = (datetime.now().date() - timedelta(days=1)).strftime("%Y-%m-%d")
    y_snap_file = mem_dir / "notes" / "metrics" / f"{yesterday_iso}.json"
    assert_true(y_snap_file.exists(), f"Đã lưu snapshot hôm qua {y_snap_file.name}")
    today_snap = json.loads(snap_file.read_text(encoding="utf-8-sig"))
    y_snap = json.loads(y_snap_file.read_text(encoding="utf-8-sig"))
    assert_true(bool(today_snap.get("saved_at")), "Snapshot hôm nay có saved_at")
    assert_true(
        "tạm tính tới" in sum_prof_file.read_text(encoding="utf-8"),
        "_TONG_HOP.md ghi rõ số liệu hôm nay tạm tính tới HH:MM",
    )
    assert_true(
        all(str(r.get("ShiftDate") or "")[:10] == today_iso for r in (today_snap.get("oee_daily") or []) if isinstance(r, dict))
        and all(str(r.get("ShiftDate") or "")[:10] == today_iso for r in (today_snap.get("reject_summary") or []) if isinstance(r, dict)),
        "Snapshot hôm nay không chứa dòng ShiftDate khác ngày của file",
    )
    assert_true(
        all(str(r.get("ShiftDate") or "")[:10] == yesterday_iso for r in (y_snap.get("oee_daily") or []) if isinstance(r, dict))
        and all(str(r.get("ShiftDate") or "")[:10] == yesterday_iso for r in (y_snap.get("reject_summary") or []) if isinstance(r, dict))
        and y_snap.get("downtime_24h") is None
        and y_snap.get("critical_alarms") is None
        and y_snap.get("escalations") is None,
        "Snapshot hôm qua chỉ chứa ShiftDate hôm qua và đặt null cho khóa cửa sổ tương đối",
    )

    import tempfile

    class _FakeProfDb:
        def read_query(self, qname, params=None):
            if qname == "machines_now":
                return [{
                    "Code": "A-11", "Area": "A", "StatusName": "Đang chạy",
                    "StopMin": 0, "MoldCode": "M-1",
                    "LastCycleSec": 20.639999389648438, "StdCycleSec": 18.5,
                }]
            return []

    with tempfile.TemporaryDirectory() as tmp_prof_dir:
        tmp_mem = MemoryStore(tmp_prof_dir)
        mdir_tmp = Path(tmp_prof_dir) / "notes" / "metrics"
        mdir_tmp.mkdir(parents=True, exist_ok=True)
        d1_iso = (datetime.now().date() - timedelta(days=1)).strftime("%Y-%m-%d")
        d2_iso = today_iso
        shared_dt = {
            "FirstEventId": 88001, "MachineCode": "A-11", "StopSec": 600,
            "StartTime": f"{d1_iso} 23:50:00", "ReasonCode": "MAYHONG",
            "ReasonName": "Hỏng máy", "IsPlanned": False,
        }
        shared_al = {
            "MachineCode": "A-11", "AlarmCategory": "BATTERY_LOW",
            "AlarmMessage": "Pin yếu", "OccurrenceCount": 3,
            "FirstAt": f"{d1_iso} 23:40:00", "LastAt": f"{d1_iso} 23:40:00",
        }
        (mdir_tmp / f"{d1_iso}.json").write_text(
            json.dumps({
                "day": d1_iso,
                "saved_at": f"{d1_iso} 23:55:00",
                "oee_daily": [{"ShiftDate": d1_iso, "MachineCode": "A-11", "OEE": 0.50}],
                "reject_summary": [{"ShiftDate": d1_iso, "MachineCode": "A-11", "DefectType": "Bavia", "Kind": "LoiDuc", "TotalQty": 5, "EntryCount": 1}],
                "downtime_24h": [shared_dt],
                "critical_alarms": [shared_al],
            }, ensure_ascii=False),
            encoding="utf-8",
        )
        (mdir_tmp / f"{d2_iso}.json").write_text(
            json.dumps({
                "day": d2_iso,
                "saved_at": f"{d2_iso} 08:15:00",
                "oee_daily": [{"ShiftDate": d1_iso, "MachineCode": "A-11", "OEE": 0.80}],
                "reject_summary": [{"ShiftDate": d1_iso, "MachineCode": "A-11", "DefectType": "Bavia", "Kind": "LoiDuc", "TotalQty": 7, "EntryCount": 1}],
                "downtime_24h": [shared_dt],
                "downtime_24h_truncated": True,
                "critical_alarms": [shared_al],
            }, ensure_ascii=False),
            encoding="utf-8",
        )
        build_profiles(_FakeProfDb(), tmp_mem, logging.getLogger("e2e_prof_dedup"), days=30)
        a11_prof_txt = (Path(tmp_prof_dir) / "wiki" / "profiles" / "machines" / "A-11.md").read_text(encoding="utf-8")
        assert_true(
            "10 phút (1 lần" in a11_prof_txt
            and "3 lần/" in a11_prof_txt
            and "7 sp" in a11_prof_txt
            and f"{d1_iso[5:]}:80.0%" in a11_prof_txt
            and "20.64s" in a11_prof_txt
            and "20.6399" not in a11_prof_txt
            and "(có thể thiếu – > 500 sự kiện/24h)" in a11_prof_txt,
            "build_profiles khử trùng FirstEventId/alarm/OEE/phế theo ShiftDate, làm tròn cycle và cảnh báo truncated",
        )

    class _FakeProfDbV3:
        def read_query(self, qname, params=None):
            if qname == "machines_now":
                return [
                    {"Code": "A-11", "Area": "A", "StatusName": "Đang chạy"},
                    {"Code": "B-11", "Area": "B", "StatusName": "Dừng"},
                ]
            if qname == "oee_daily":
                today_d = datetime.now().date()
                rows_o = [
                    {
                        "ShiftDate": (today_d - timedelta(days=i)).strftime("%Y-%m-%d"),
                        "MachineCode": "A-11",
                        "TotalParts": 100,
                        "RejectParts": 2,
                        "PlannedSec": 3600,
                        "Availability": 0.9,
                        "Performance": 0.9,
                        "Quality": 0.98,
                        "OEE": 0.8,
                    }
                    for i in range(8)  # 8 ngày: phải lọc bỏ hôm nay - 7
                ]
                rows_o.append(
                    {
                        "ShiftDate": today_d.strftime("%Y-%m-%d"),
                        "MachineCode": "B-11",
                        "TotalParts": 0,
                        "RejectParts": 0,
                        "PlannedSec": 3600,
                        "OEE": 0.0,
                    }
                )
                return rows_o
            return []

    with tempfile.TemporaryDirectory() as tmp_v3_dir:
        tmp_v3_mem = MemoryStore(tmp_v3_dir)
        mdir_v3 = Path(tmp_v3_dir) / "notes" / "metrics"
        mdir_v3.mkdir(parents=True, exist_ok=True)
        long_reason = "Hệ thống kẹp khuôn và tay gắp robot gặp sự cố kéo dài bất thường"
        (mdir_v3 / f"{today_iso}.json").write_text(
            json.dumps({
                "day": today_iso,
                "saved_at": f"{today_iso} 10:00:00",
                "downtime_24h": [
                    {"FirstEventId": 1, "MachineCode": "A-11", "StopSec": 3600, "StartTime": f"{today_iso} 01:00:00", "ReasonCode": "KHONGKH", "ReasonName": "Không có KHSX / Nghỉ", "IsPlanned": False},
                    {"FirstEventId": 2, "MachineCode": "A-11", "StopSec": 1800, "StartTime": f"{today_iso} 02:00:00", "ReasonCode": "KHUONKH", "ReasonName": "Thay khuôn theo kế hoạch", "IsPlanned": True},
                    {"FirstEventId": 3, "MachineCode": "A-11", "StopSec": 900, "StartTime": f"{today_iso} 03:00:00", "ReasonCode": "SUCO", "ReasonName": long_reason, "IsPlanned": False},
                    {"FirstEventId": 4, "MachineCode": "A-11", "StopSec": 600, "StartTime": f"{today_iso} 04:00:00", "ReasonCode": None, "ReasonName": None, "IsPlanned": False},
                    {"FirstEventId": 5, "MachineCode": "B-11", "StopSec": 300, "StartTime": f"{today_iso} 05:00:00", "ReasonCode": "KHAC", "ReasonName": "Lý do khác", "IsPlanned": False},
                ],
            }, ensure_ascii=False),
            encoding="utf-8",
        )
        build_profiles(_FakeProfDbV3(), tmp_v3_mem, logging.getLogger("e2e_prof_v3"), days=30)
        v3_sum = (Path(tmp_v3_dir) / "wiki" / "profiles" / "_TONG_HOP.md").read_text(encoding="utf-8")
        v3_a11 = (Path(tmp_v3_dir) / "wiki" / "profiles" / "machines" / "A-11.md").read_text(encoding="utf-8")
        assert_true(
            "TB 7 ngày (7 ngày)" in v3_a11
            and "## Top lý do dừng sự cố (30 ngày)" in v3_a11
            and "Dừng có kế hoạch: tổng 90 phút" in v3_a11
            and "KHONGKH" not in v3_sum
            and "## Chất lượng dữ liệu" in v3_sum
            and "Chưa nhập lý do" in v3_sum
            and "KHAC" in v3_sum
            and "Không chạy / chưa có dữ liệu 7 ngày: B-11" in v3_sum
            and "…)" in v3_sum,
            "build_profiles vòng 3: tách dừng kế hoạch, chất lượng dữ liệu, gom máy SP=0, cắt ranh giới từ và lọc OEE <= 7 ngày",
        )

    po_sample = [
        {"PlanCode": "PO-DONE", "ItemCode": "X1", "MachineCode": "A-01", "PlanQty": 100, "Produced": 50, "DueDate": "2020-01-01", "Status": "Done"},
        {"PlanCode": "PO-FULL", "ItemCode": "X2", "MachineCode": "A-02", "PlanQty": 100, "Produced": 100, "DueDate": "2020-01-01", "Status": "Active"},
        *[
            {"PlanCode": f"PO-ACT-{i:02d}", "ItemCode": "X3", "MachineCode": "A-03", "PlanQty": 100, "Produced": 10, "DueDate": "2099-12-31", "Status": "Active"}
            for i in range(18)
        ],
        {"PlanCode": "PO-HOLD-LATE", "ItemCode": "X4", "MachineCode": "A-04", "PlanQty": 100, "Produced": 20, "DueDate": "2020-01-02", "Status": "Hold"},
    ]
    po_picked = _select_handover_prod_orders(po_sample, today_iso, limit=15)
    po_map = {r["planCode"]: r for r in po_picked}
    assert_true(
        "PO-DONE" not in po_map
        and po_map.get("PO-HOLD-LATE", {}).get("overdue") is True
        and po_picked[0]["planCode"] == "PO-HOLD-LATE"
        and po_map.get("PO-FULL", {}).get("overdue") is False,
        "_select_handover_prod_orders lọc đúng lệnh trễ (loại Done/đủ SL, ưu tiên Hold trễ trước khi cắt top 15)",
    )

    c11_exec = ChatToolExecutor(db, MemoryStore(mem_dir), logging.getLogger("e2e_chat_p11"))
    lm_res = c11_exec.execute("list_memory_files", {"subdir": "wiki/profiles/machines"})
    assert_true(
        isinstance(lm_res.get("files"), list) and len(lm_res["files"]) >= 1,
        f"list_memory_files liệt kê được {len(lm_res.get('files') or [])} hồ sơ máy",
    )
    blk_path = c11_exec.execute("list_memory_files", {"subdir": "../secret"})
    assert_true("error" in blk_path, "list_memory_files chặn path traversal")
    ah_res = c11_exec.execute("agent_history", {"days": 7})
    assert_true(
        isinstance(ah_res.get("rows"), list) and all("AckBy" not in r for r in ah_res["rows"]),
        f"agent_history trả về {len(ah_res.get('rows') or [])} dòng và không lộ AckBy",
    )
    cd_res = c11_exec.execute("sql_read_query", {"query_name": "cond_diff", "params": {"machine_code": "A-11"}})
    assert_true(isinstance(cd_res.get("rows"), list), "cond_diff hoạt động khi bỏ qua tham số before")

    class _FakeBigDb:
        def read_query(self, qname, params=None):
            return [{"i": idx} for idx in range(160)]

    big_exec = ChatToolExecutor(_FakeBigDb(), MemoryStore(mem_dir), logging.getLogger("e2e_big"))
    big_res = big_exec.execute("sql_read_query", {"query_name": "machines_now"})
    assert_true(
        big_res.get("truncated") is True
        and len(big_res.get("rows") or []) == 150
        and "150/160" in str(big_res.get("note") or ""),
        "sql_read_query cắt 150/160 dòng kèm truncated=True và note hướng dẫn lọc",
    )

    sp_cfg = f"STATIC{SYSTEM_CACHE_SPLIT}DYNAMIC"
    blk_live = LlmClient._build_system_blocks(sp_cfg, "live", True, "1h")
    blk_dream = LlmClient._build_system_blocks(sp_cfg, "dreaming", True, "1h")
    blk_5m = LlmClient._build_system_blocks(sp_cfg, "live", True, "5m")
    blk_one = LlmClient._build_system_blocks("CHI_TINH", "chat", True, "1h")
    blk_off = LlmClient._build_system_blocks(sp_cfg, "live", False, "1h")
    assert_true(
        isinstance(blk_live, list) and len(blk_live) == 2 and all(b["cache_control"].get("ttl") == "1h" for b in blk_live),
        "_build_system_blocks: tier live tách 2 khối, mỗi khối ttl=1h",
    )
    assert_true(
        len(blk_dream) == 2 and all("ttl" not in b["cache_control"] for b in blk_dream)
        and all("ttl" not in b["cache_control"] for b in blk_5m),
        "_build_system_blocks: dreaming và cấu hình 5m không gửi ttl",
    )
    assert_true(
        len(blk_one) == 1 and blk_one[0]["cache_control"].get("ttl") == "1h"
        and isinstance(blk_off, str) and SYSTEM_CACHE_SPLIT not in blk_off,
        "_build_system_blocks: không SPLIT -> 1 khối; tắt prompt_cache -> chuỗi thường, đã thay SPLIT",
    )

    print("\n=== TẤT CẢ 11/11 BÀI KIỂM THỬ E2E ĐỀU ĐẠT! ===")
    return 0


if __name__ == "__main__":
    sys.exit(main())
