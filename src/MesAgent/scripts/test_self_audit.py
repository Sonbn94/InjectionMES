# -*- coding: utf-8 -*-
"""
Bài thử module tự kiểm (SelfAuditor) trên DB thử MES_THU.
Từ chối chạy (exit 2) nếu DB_NAME() khác MES_THU.
"""
from __future__ import annotations

import argparse
import logging
import shutil
import sys
import tempfile
import time
from datetime import datetime, timedelta
from pathlib import Path

_AGENT_ROOT = Path(__file__).resolve().parent.parent
if str(_AGENT_ROOT) not in sys.path:
    sys.path.insert(0, str(_AGENT_ROOT))

from agent.config import load_config
from agent.db import AgentDb
from agent.self_audit import SelfAuditor

_TRUSTED_CONN_STR = (
    "Driver={ODBC Driver 18 for SQL Server};"
    "Server=localhost,14330;"
    "Database=MES_THU;"
    "Trusted_Connection=yes;"
    "TrustServerCertificate=yes"
)


def _check_db_name(db: AgentDb, label: str) -> bool:
    with db.connect() as cn:
        row = cn.cursor().execute("SELECT DB_NAME()").fetchone()
    db_name = str(row[0] if row else "").strip()
    if db_name.upper() != "MES_THU":
        print(f"[LOI] Từ chối chạy: kết nối {label} đang trỏ tới DB '{db_name}' (bắt buộc 'MES_THU').")
        return False
    return True


def _cleanup_db(admin_db: AgentDb) -> None:
    with admin_db.connect() as cn:
        cur = cn.cursor()
        cur.execute("DELETE FROM dbo.AgentOutbox WHERE Kind = 'ALERT' AND DedupKey LIKE 'TESTDUP|%'")
        cur.execute(
            "DELETE FROM dbo.BugReport "
            "WHERE Source = N'agent' "
            "  AND ("
            "    Signature LIKE N'DUP_ALERT|TESTDUP%'"
            "    OR Signature LIKE N'LOG_ERROR|%Lỗi giả tự kiểm%'"
            "    OR Signature LIKE N'LOG_ERROR|%Lỗi giả lặp chậm%'"
            "    OR Signature LIKE N'LOG_ERROR|%Lỗi giả tra quyền%'"
            "    OR Signature LIKE N'LOG_ERROR|%Lỗi giả hiếm%'"
            "    OR Signature LIKE N'LOG_ERROR|COLLECTOR|%Lỗi giả collector%'"
            "    OR Signature LIKE N'LOG_ERROR|WEB|%/api/x%Invalid column name%'"
            "    OR Signature LIKE N'LOG_ERROR|DREAMING|%Lỗi giả dreaming%'"
            "  )"
        )
        cn.commit()


def _build_logger() -> logging.Logger:
    log = logging.getLogger("test_self_audit")
    log.setLevel(logging.INFO)
    if not log.handlers:
        sh = logging.StreamHandler()
        sh.setFormatter(logging.Formatter("%(asctime)s [%(levelname)s] %(message)s", "%Y-%m-%d %H:%M:%S"))
        log.addHandler(sh)
    return log


def main() -> int:
    ap = argparse.ArgumentParser(description="Kiểm thử SelfAuditor trên MES_THU.")
    ap.add_argument("--config", default=r"C:\InjectionMES\MesAgent\config.thu.json", help="Đường dẫn file cấu hình MES_THU")
    ap.add_argument("--auto-dismiss", action="store_true", help="Bật self_audit_auto_dismiss khi kiểm thử")
    ap.add_argument("--trusted", action="store_true", help="Dùng Windows Auth cho bước chuẩn bị và dọn dẹp DB")
    args = ap.parse_args()

    cfg = load_config(args.config)
    db = AgentDb(cfg["sql"])
    if args.trusted:
        admin_db = AgentDb(cfg["sql"])
        admin_db._conn_str = lambda: _TRUSTED_CONN_STR  # type: ignore[method-assign]
    else:
        admin_db = db

    if not _check_db_name(db, "AgentDb"):
        return 2
    if admin_db is not db and not _check_db_name(admin_db, "Trusted"):
        return 2

    log = _build_logger()
    temp_dir = Path(tempfile.mkdtemp(prefix="mes_self_audit_"))
    errors: list[str] = []

    try:
        try:
            _cleanup_db(admin_db)
        except Exception as exc:
            print(f"[LOI] Không dọn được dữ liệu cũ trước khi thử (thử thêm --trusted): {exc}")
            return 1

        machines = db.read_query("machines_now")
        if not machines:
            print("[LOI] Không tìm thấy máy nào trong vw_AgentMachineNow.")
            return 1
        mc = str(machines[0]["Code"])

        oid1 = db.publish_outbox(
            kind="ALERT",
            severity="WARN",
            title=f"{mc}: cảnh báo thử tự kiểm lúc 05:04",
            body_md="Khuôn TEST-01 | Chỉnh lúc 05:04 (đã chạy lại 25 shot)",
            dedup_key=f"TESTDUP|{mc}|1",
            machine_code=mc,
        )
        oid2 = db.publish_outbox(
            kind="ALERT",
            severity="WARN",
            title=f"{mc}: cảnh báo thử tự kiểm lúc 05:19",
            body_md="Khuôn TEST-01 | Chỉnh lúc 05:19 (đã chạy lại 30 shot)",
            dedup_key=f"TESTDUP|{mc}|2",
            machine_code=mc,
        )
        oid3 = db.publish_outbox(
            kind="ALERT",
            severity="WARN",
            title=f"{mc}: cảnh báo thử tự kiểm lúc 05:34",
            body_md="Khuôn TEST-01 | Chỉnh lúc 05:34 (đã chạy lại 35 shot)",
            dedup_key=f"TESTDUP|{mc}|3",
            machine_code=mc,
        )
        with admin_db.connect() as cn:
            cn.cursor().execute(
                "UPDATE dbo.AgentOutbox SET CreatedAt = DATEADD(HOUR, -3, CreatedAt) WHERE OutboxId = ?",
                (oid3,),
            )
            cn.commit()

        now = datetime.now()
        log_file = temp_dir / f"worker_{now:%Y%m%d}.log"
        lines: list[str] = []
        for i in range(6):
            ts = now - timedelta(minutes=9 - i)
            lines.append(f"{ts:%Y-%m-%d %H:%M:%S} [WARNING] Lỗi giả tự kiểm {123 + i}")
            if i == 0:
                lines.extend(
                    [
                        "Traceback (most recent call last):",
                        r'  File "C:\InjectionMES\src\MesAgent\agent\watcher.py", line 170, in tick',
                        "    self._scan_param_churn(now)",
                        "RuntimeError: Lỗi giả tự kiểm traceback",
                    ]
                )
        ts_tk = now - timedelta(minutes=2)
        lines.append(f"{ts_tk:%Y-%m-%d %H:%M:%S} [WARNING] [TuKiem] Dòng tự kiểm phải được bỏ qua")
        lines.append(f"{ts_tk:%Y-%m-%d %H:%M:%S} [WARNING] [TuKiem] Dòng tự kiểm thứ hai phải bỏ qua")
        for idx, ago_min in enumerate((110, 60, 10), 1):
            ts_slow = now - timedelta(minutes=ago_min)
            lines.append(f"{ts_slow:%Y-%m-%d %H:%M:%S} [WARNING] Lỗi giả lặp chậm {idx}")
        for ago_min in (35, 5):
            ts_perm = now - timedelta(minutes=ago_min)
            lines.append(
                f"{ts_perm:%Y-%m-%d %H:%M:%S} [WARNING] [TuKiem] Lỗi giả tra quyền: "
                "The SELECT permission was denied on the object 'X' (229)"
            )
        for idx, ago_min in enumerate((15, 5), 1):
            ts_rare = now - timedelta(minutes=ago_min)
            lines.append(f"{ts_rare:%Y-%m-%d %H:%M:%S} [WARNING] Lỗi giả hiếm {idx}")
        log_file.write_text("\n".join(lines) + "\n", encoding="utf-8")

        collector_dir = temp_dir / "Collector" / "Logs"
        web_dir = temp_dir / "Web" / "Logs"
        collector_dir.mkdir(parents=True, exist_ok=True)
        web_dir.mkdir(parents=True, exist_ok=True)

        coll_lines: list[str] = []
        for i in range(6):
            ts_c = now - timedelta(minutes=9 - i)
            coll_lines.append(
                f"{ts_c:%Y-%m-%d %H:%M:%S}.747 [WARN] A-13: Sumitomo 8501 – 460 phút, hỏi 27351 lần, 0 khung có dữ liệu"
            )
        for idx, ago_min in enumerate((110, 60, 10), 1):
            ts_c = now - timedelta(minutes=ago_min)
            coll_lines.append(f"{ts_c:%Y-%m-%d %H:%M:%S}.123 [ERROR] Lỗi giả collector ghi DB {idx}")
            if idx == 1:
                coll_lines.extend(
                    [
                        r"   at InjectionCollector.Core.Fake.Save() in C:\x\Fake.cs:line 42",
                        r"   at System.Threading.ThreadHelper.ThreadStart()",
                    ]
                )
        (collector_dir / f"collector_{now:%Y%m%d}.log").write_text("\n".join(coll_lines) + "\n", encoding="utf-8")

        web_lines: list[str] = []
        for ago_min in (110, 60, 10):
            ts_w = now - timedelta(minutes=ago_min)
            web_lines.append(
                f"{ts_w:%Y-%m-%d %H:%M:%S} Lỗi xử lý yêu cầu: An operation was attempted on a nonexistent network connection"
            )
        for ago_min in (35, 15):
            ts_w = now - timedelta(minutes=ago_min)
            web_lines.append(
                f"{ts_w:%Y-%m-%d %H:%M:%S} Lỗi [A1] [/api/x]: System.Data.SqlClient.SqlException: Invalid column name 'Fake'."
            )
        for ago_min in (20, 10):
            ts_w = now - timedelta(minutes=ago_min)
            web_lines.append(f"{ts_w:%Y-%m-%d %H:%M:%S} Lý do dừng tự động: đã gán 4 sự kiện.")
        (web_dir / f"web_{now:%Y%m%d}.log").write_text("\n".join(web_lines) + "\n", encoding="utf-8-sig")

        drm_lines: list[str] = []
        for idx, ago_min in enumerate((110, 60, 10), 1):
            ts_d = now - timedelta(minutes=ago_min)
            drm_lines.append(f"{ts_d:%Y-%m-%d %H:%M:%S} [ERROR] Lỗi giả dreaming {idx}")
        (temp_dir / f"dreaming_{now:%Y%m%d}.log").write_text("\n".join(drm_lines) + "\n", encoding="utf-8")

        cfg_w = dict(cfg.get("worker", {}))
        cfg_w["self_audit_log_repeat"] = 5
        cfg_w["self_audit_auto_dismiss"] = bool(args.auto_dismiss)
        cfg_w["collector_log_dir"] = str(collector_dir)
        cfg_w["web_log_dir"] = str(web_dir)

        auditor1 = SelfAuditor(db, cfg_w, log, temp_dir)
        new1 = auditor1.run(now)

        auditor2 = SelfAuditor(db, cfg_w, log, temp_dir)
        new2 = auditor2.run(now)

        if new1 < 7:
            errors.append(f"Lần chạy 1 kỳ vọng >= 7 hồ sơ mới, nhận được {new1}")
        if new2 != 0:
            errors.append(f"Lần chạy 2 kỳ vọng 0 hồ sơ mới (IsNew=0), nhận được {new2}")

        with admin_db.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT Id, Signature, HitCount, Status, Evidence FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature = N'DUP_ALERT|TESTDUP'"
            )
            dup_rows = cur.fetchall()
            if len(dup_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport DUP_ALERT|TESTDUP, tìm thấy {len(dup_rows)}")
            else:
                if int(dup_rows[0][2]) != 2:
                    errors.append(f"DUP_ALERT|TESTDUP kỳ vọng HitCount=2 sau lần 2, nhận được {dup_rows[0][2]}")
                if f"| {oid3} |" in str(dup_rows[0][4] or ""):
                    errors.append(f"ALERT thứ 3 (OutboxId={oid3}, cách 3h) bị tính nhầm vào cụm trùng")

            cur.execute(
                "SELECT Id, Signature, HitCount, Status FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|WARNING|%Lỗi giả tự kiểm%'"
            )
            log_rows = cur.fetchall()
            if len(log_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport LOG_ERROR|..., tìm thấy {len(log_rows)}")
            elif int(log_rows[0][2]) != 2:
                errors.append(f"LOG_ERROR|... kỳ vọng HitCount=2 sau lần 2, nhận được {log_rows[0][2]}")

            cur.execute(
                "SELECT Id, Signature, HitCount, Evidence FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|WARNING|%Lỗi giả lặp chậm%'"
            )
            slow_rows = cur.fetchall()
            if len(slow_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport lỗi lặp chậm, tìm thấy {len(slow_rows)}")
            elif int(slow_rows[0][2]) != 2:
                errors.append(f"Lỗi lặp chậm kỳ vọng HitCount=2 sau lần 2, nhận được {slow_rows[0][2]}")

            cur.execute(
                "SELECT Id, Signature, HitCount, Evidence FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|WARNING|%Lỗi giả tra quyền%'"
            )
            perm_rows = cur.fetchall()
            if len(perm_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport lỗi tra quyền, tìm thấy {len(perm_rows)}")
            elif int(perm_rows[0][2]) != 2:
                errors.append(f"Lỗi tra quyền kỳ vọng HitCount=2 sau lần 2, nhận được {perm_rows[0][2]}")
            elif "loi_quyen_schema_sql" not in str(perm_rows[0][3] or ""):
                errors.append("BugReport lỗi tra quyền thiếu lý do loi_quyen_schema_sql trong Evidence")

            cur.execute(
                "SELECT COUNT(*) FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|%Lỗi giả hiếm%'"
            )
            rare_cnt = int(cur.fetchone()[0])
            if rare_cnt != 0:
                errors.append(f"Kỳ vọng 0 BugReport cho Lỗi giả hiếm, tìm thấy {rare_cnt}")

            cur.execute(
                "SELECT COUNT(*) FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|%Dòng tự kiểm%'"
            )
            tk_cnt = int(cur.fetchone()[0])
            if tk_cnt != 0:
                errors.append(f"Dòng [TuKiem] không bắt đầu bằng 'Lỗi' phải bị bỏ qua, tìm thấy {tk_cnt}")

            cur.execute(
                "SELECT Id, Signature, HitCount, Evidence FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|COLLECTOR|ERROR|%Lỗi giả collector%'"
            )
            coll_rows = cur.fetchall()
            if len(coll_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport collector, tìm thấy {len(coll_rows)}")
            else:
                if int(coll_rows[0][2]) != 2:
                    errors.append(f"BugReport collector kỳ vọng HitCount=2, nhận được {coll_rows[0][2]}")
                ev_c = str(coll_rows[0][3] or "")
                if "Fake.cs:line 42" not in ev_c and "Fake.Save" not in ev_c:
                    errors.append("BugReport collector thiếu frame C# (Fake.cs:line 42 / Fake.Save) trong Evidence")
                if "lỗi ngoài MesAgent" not in ev_c:
                    errors.append("BugReport collector thiếu ghi chú lỗi ngoài MesAgent")

            cur.execute(
                "SELECT COUNT(*) FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|COLLECTOR|%khung có dữ liệu%'"
            )
            if int(cur.fetchone()[0]) != 0:
                errors.append("Lỗi collector thuộc danh sách loại trừ phải bị bỏ qua")

            cur.execute(
                "SELECT Id, Signature, HitCount FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|WEB|ERROR|%Invalid column name%'"
            )
            web_rows = cur.fetchall()
            if len(web_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport web, tìm thấy {len(web_rows)}")
            elif int(web_rows[0][2]) != 2:
                errors.append(f"BugReport web kỳ vọng HitCount=2, nhận được {web_rows[0][2]}")

            cur.execute(
                "SELECT COUNT(*) FROM dbo.BugReport "
                "WHERE Source = N'agent' AND ("
                "  Signature LIKE N'LOG_ERROR|WEB|%nonexistent network connection%'"
                "  OR Signature LIKE N'LOG_ERROR|WEB|%Lý do dừng tự động%'"
                ")"
            )
            if int(cur.fetchone()[0]) != 0:
                errors.append("Dòng web bị loại trừ hoặc dòng thường không lỗi không được tạo BugReport")

            cur.execute(
                "SELECT Id, Signature, HitCount FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature LIKE N'LOG_ERROR|DREAMING|%Lỗi giả dreaming%'"
            )
            drm_rows = cur.fetchall()
            if len(drm_rows) != 1:
                errors.append(f"Kỳ vọng đúng 1 BugReport dreaming, tìm thấy {len(drm_rows)}")
            elif int(drm_rows[0][2]) != 2:
                errors.append(f"BugReport dreaming kỳ vọng HitCount=2, nhận được {drm_rows[0][2]}")

            cur.execute(
                "SELECT OutboxId, Status FROM dbo.AgentOutbox WHERE OutboxId IN (?, ?, ?) ORDER BY OutboxId ASC",
                (oid1, oid2, oid3),
            )
            ob_map = {int(r[0]): str(r[1]) for r in cur.fetchall()}
            if ob_map.get(oid1) != "NEW":
                errors.append(f"Bản ALERT đầu (OutboxId={oid1}) phải giữ Status='NEW', thực tế '{ob_map.get(oid1)}'")
            expected_second = "DISMISSED" if args.auto_dismiss else "NEW"
            if ob_map.get(oid2) != expected_second:
                errors.append(
                    f"Bản ALERT thứ 2 (OutboxId={oid2}) kỳ vọng Status='{expected_second}', thực tế '{ob_map.get(oid2)}'"
                )
            if ob_map.get(oid3) != "NEW":
                errors.append(
                    f"Bản ALERT thứ 3 cách 3h (OutboxId={oid3}) phải giữ Status='NEW', thực tế '{ob_map.get(oid3)}'"
                )

        # Ca thử DoneAt: đóng hồ sơ -> chạy lại không mở mới -> chèn trùng mới sau DoneAt -> mở 1 hồ sơ mới
        with admin_db.connect() as cn:
            cn.cursor().execute(
                "UPDATE dbo.BugReport SET Status = N'DaSua', DoneAt = SYSDATETIME() "
                "WHERE Source = N'agent' AND Signature = N'DUP_ALERT|TESTDUP'"
            )
            cn.commit()

        auditor3 = SelfAuditor(db, cfg_w, log, temp_dir)
        new3 = auditor3.run(datetime.now())
        if new3 != 0:
            errors.append(f"Sau khi đặt DaSua/DoneAt kỳ vọng 0 hồ sơ mới, nhận được {new3}")

        with admin_db.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT Id, Status FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature = N'DUP_ALERT|TESTDUP'"
            )
            after_fix_rows = cur.fetchall()
            if len(after_fix_rows) != 1:
                errors.append(
                    f"Sau DaSua + chạy lại, kỳ vọng vẫn đúng 1 BugReport DUP_ALERT|TESTDUP, tìm thấy {len(after_fix_rows)}"
                )

        time.sleep(1.1)  # CreatedAt / DoneAt là datetime2(0): phải sang giây sau DoneAt
        db.publish_outbox(
            kind="ALERT",
            severity="WARN",
            title=f"{mc}: cảnh báo thử tự kiểm lúc 06:04",
            body_md="Khuôn TEST-01 | Chỉnh lúc 06:04 (đã chạy lại 20 shot)",
            dedup_key=f"TESTDUP|{mc}|4",
            machine_code=mc,
        )
        db.publish_outbox(
            kind="ALERT",
            severity="WARN",
            title=f"{mc}: cảnh báo thử tự kiểm lúc 06:12",
            body_md="Khuôn TEST-01 | Chỉnh lúc 06:12 (đã chạy lại 22 shot)",
            dedup_key=f"TESTDUP|{mc}|5",
            machine_code=mc,
        )

        auditor4 = SelfAuditor(db, cfg_w, log, temp_dir)
        new4 = auditor4.run(datetime.now())
        if new4 != 1:
            errors.append(f"Sau khi chèn 2 cảnh báo mới sau DoneAt kỳ vọng 1 hồ sơ mới, nhận được {new4}")

        with admin_db.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "SELECT Id, Status FROM dbo.BugReport "
                "WHERE Source = N'agent' AND Signature = N'DUP_ALERT|TESTDUP' ORDER BY Id ASC"
            )
            reopen_rows = cur.fetchall()
            moi_rows = [r for r in reopen_rows if str(r[1]) == "Moi"]
            if len(reopen_rows) != 2 or len(moi_rows) != 1:
                errors.append(
                    f"Sau trùng mới, kỳ vọng 2 BugReport (1 Moi), thực tế tổng={len(reopen_rows)}, Moi={len(moi_rows)}"
                )
    finally:
        shutil.rmtree(temp_dir, ignore_errors=True)
        try:
            _cleanup_db(admin_db)
        except Exception as exc:
            errors.append(f"Lỗi khi dọn dẹp DB MES_THU: {exc}")

    if errors:
        for err in errors:
            print(f"[LOI] {err}")
        return 1

    print(
        f"[OK] SelfAuditor đạt toàn bộ kiểm tra trên MES_THU "
        f"(auto_dismiss={bool(args.auto_dismiss)}, new1={new1}, new2={new2}, new3={new3}, new4={new4})."
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
