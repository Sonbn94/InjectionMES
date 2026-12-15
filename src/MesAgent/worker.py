# -*- coding: utf-8 -*-
r"""
Always-on MES Agent Worker (chạy nền 24/7, ngủ ~99% thời gian ở mức 0 token).
Cách chạy:
  python worker.py --config C:\mes_agent\config.json
  python worker.py --config C:\mes_agent\config.thu.json --once   (chạy 1 vòng để kiểm thử)
"""
from __future__ import annotations

import argparse
import json
import os
import re
import signal
import socket
import subprocess
import sys
import threading
import time
from datetime import date, datetime
from pathlib import Path

from agent import qc_kakao
from agent.chat import ChatWorker
from agent.config import load_config, setup_logger
from agent.db import AgentDb
from agent.llm import BudgetExceededError, LlmClient
from agent.memory_io import MemoryStore
from agent.profiles import run_profiles
from agent.runner import LiveAgentRunner
from agent.watcher import AgentWatcher

_STOP = False


def _on_signal(signum, frame):
    global _STOP
    _STOP = True


_LAST_BUDGET_LOG = 0.0
_AI_FAIL_SKIP_TYPES = frozenset({
    "FOLLOWUP_CHECK",
    "AGENT_FEEDBACK",
    "ALERT_RESOLVED",
    "ALERT_DISMISSED",
    "TASK_CLOSE",
    "SHIFT_NOTE",
})


def _publish_ai_fail(db: AgentDb, log, ev: dict, exc: Exception) -> None:
    """Thông báo ra Outbox để người trực xử lý khi sự kiện chuyển ERROR do AI lỗi."""
    try:
        ev_type = str(ev.get("EventType") or "").strip()
        if not ev_type or ev_type in _AI_FAIL_SKIP_TYPES:
            return
        mc = str(ev.get("MachineCode") or "").strip()
        dedup = f"AI_FAIL|{ev_type}|{mc or '-'}"
        if db.outbox_exists(dedup, hours=6):
            return
        err_short = str(exc or "").strip()[:300]
        title = f"Trợ lý AI không xử lý được sự kiện {ev_type}" + (f" máy {mc}" if mc else "")
        body_md = "\n".join(
            [
                f"- Mã sự kiện: {ev.get('EventId')}",
                f"- Loại: {ev_type}",
                f"- Máy: {mc or '-'}",
                f"- Lỗi: {err_short}",
                "Sự kiện vẫn cần người kiểm tra trực tiếp trên MES.",
            ]
        )
        db.publish_outbox(
            kind="ALERT",
            severity="WARN",
            machine_code=mc or None,
            title=title,
            body_md=body_md,
            dedup_key=dedup,
        )
    except Exception as pub_exc:
        log.warning("Không gửi được cảnh báo lỗi AI cho event %s: %s", ev.get("EventId"), pub_exc)


def run_cycle(
    db: AgentDb,
    watcher: AgentWatcher,
    runner: LiveAgentRunner,
    cfg: dict,
    worker_id: str,
    log,
    force_scan: bool = False,
    on_heartbeat=None,
) -> int:
    global _LAST_BUDGET_LOG
    w = cfg["worker"]
    reclaimed, _ = db.reclaim_stale_leases(int(w["max_retries"]))
    if reclaimed:
        log.warning("Đã thu hồi %d sự kiện quá hạn lease (crash recovery).", reclaimed)

    watcher.tick(force_scan=force_scan)

    processed = 0
    while not _STOP:
        if on_heartbeat is not None:
            on_heartbeat()
        over_budget, used_tok, limit_tok = runner.llm.budget.is_exceeded()
        if over_budget:
            now_m = time.monotonic()
            if now_m - _LAST_BUDGET_LOG >= 1800:
                log.warning(
                    "Đã chạm trần ngân sách token ngày (%d/%d) — tạm hoãn sự kiện thường, chỉ xử lý SHIFT_HANDOVER, FOLLOWUP_CHECK, AGENT_FEEDBACK.",
                    used_tok,
                    limit_tok,
                )
                _LAST_BUDGET_LOG = now_m
            batch = db.claim_next_batch(
                worker_id,
                int(w["debounce_sec"]),
                int(w["lease_sec"]),
                only_event_types=("SHIFT_HANDOVER", "FOLLOWUP_CHECK", "AGENT_FEEDBACK"),
            )
        else:
            _LAST_BUDGET_LOG = 0.0
            batch = db.claim_next_batch(worker_id, int(w["debounce_sec"]), int(w["lease_sec"]))
        if not batch:
            break
        ids = [int(e["EventId"]) for e in batch]
        try:
            final_status = runner.handle_batch(batch, on_heartbeat=on_heartbeat, is_stopping=lambda: _STOP)
            db.finish_events(ids, final_status)
            processed += len(ids)
        except BudgetExceededError as be:
            now_m = time.monotonic()
            if now_m - _LAST_BUDGET_LOG >= 1800:
                log.warning("%s — giữ nguyên sự kiện ở PENDING (tạm chờ nâng trần hoặc sang ngày mới).", be)
                _LAST_BUDGET_LOG = now_m
            db.release_without_penalty(ids, str(be))
            break
        except Exception as exc:
            log.exception("Lỗi xử lý batch %s: %s", ids, exc)
            if any(str(e.get("EventType") or "") in ("FOLLOWUP_CHECK", "AGENT_FEEDBACK") for e in batch):
                db.release_without_penalty(ids, str(exc))
            else:
                failed = db.release_for_retry(ids, str(exc), max_retries=int(w["max_retries"])) or []
                for ev in failed:
                    _publish_ai_fail(db, log, ev, exc)
            break
    return processed


def _acquire_lock_with_retry(db: AgentDb, log, once: bool) -> bool:
    """Chờ SQL Server sẵn sàng khi máy chủ vừa khởi động lại; chỉ thoát ngay nếu có worker khác đang giữ khóa."""
    backoff = 5
    while not _STOP:
        try:
            if db.acquire_worker_lock():
                return True
            log.error("Đã có một phiên bản MES Agent Worker khác đang giữ khóa sp_getapplock 'MesAgentWorker'. Thoát.")
            return False
        except Exception as exc:
            db.release_worker_lock()
            if once:
                log.exception("Không thể kết nối SQL Server trong chế độ --once: %s", exc)
                return False
            log.warning("Chưa kết nối được SQL Server để lấy khóa Worker (thử lại sau %ds): %s", backoff, exc)
            for _ in range(backoff):
                if _STOP:
                    return False
                time.sleep(1)
            backoff = min(60, backoff * 2)
    return False


def main() -> int:
    global _LAST_BUDGET_LOG
    ap = argparse.ArgumentParser(description="Always-on MES Agent Worker")
    ap.add_argument("--config", default=r"C:\InjectionMES\MesAgent\config.json", help="Đường dẫn tệp config.json")
    ap.add_argument("--once", action="store_true", help="Chỉ chạy 1 chu kỳ rồi thoát (dùng cho kiểm thử)")
    ap.add_argument("--force-scan", action="store_true", help="Ép chạy bộ quét Watcher ngay lập tức")
    args = ap.parse_args()

    cfg_path = Path(args.config)
    cfg = load_config(cfg_path)
    cfg_mtime = cfg_path.stat().st_mtime if cfg_path.exists() else 0.0
    log = setup_logger("worker", cfg["log_dir"])
    worker_id = f"{socket.gethostname()}:{os.getpid()}"

    signal.signal(signal.SIGINT, _on_signal)
    signal.signal(signal.SIGTERM, _on_signal)

    db = AgentDb(cfg["sql"])
    if not _acquire_lock_with_retry(db, log, once=args.once):
        return 2

    mem = MemoryStore(cfg["memory_dir"])
    llm = LlmClient(cfg, log)
    watcher = AgentWatcher(db, cfg, log)
    runner = LiveAgentRunner(db, mem, llm, cfg, log)
    poll_sec = max(2, int(cfg["worker"]["poll_interval_sec"]))

    log.info("=== Khởi động Always-on MES Agent Worker (%s, provider=%s, budget=%s, db=%s) ===",
             worker_id, cfg["llm"]["provider"], cfg["worker"].get("daily_token_budget"), cfg["sql"]["database"])

    try:
        requeued, skipped = db.requeue_budget_errors()
        if requeued or skipped:
            log.info("Khởi động: khôi phục %d sự kiện ERROR hết ngân sách về PENDING (%d quá hạn -> SKIPPED).", requeued, skipped)
    except Exception as exc:
        log.warning("Không thể kiểm tra khôi phục ERROR ngân sách lúc khởi động: %s", exc)

    last_heartbeat = time.monotonic()

    def _touch_heartbeat() -> None:
        nonlocal last_heartbeat
        last_heartbeat = time.monotonic()

    stop_wd = threading.Event()
    chat_thread: threading.Thread | None = None

    def _watchdog_loop() -> None:
        while not stop_wd.wait(30.0):
            if _STOP:
                break
            wd_sec = int((cfg.get("worker") or {}).get("watchdog_sec", 900))
            if wd_sec > 0 and (time.monotonic() - last_heartbeat) > wd_sec:
                log.critical("Watchdog: vòng lặp chính không phản hồi quá %ds — thoát khẩn (exit 3).", wd_sec)
                os._exit(3)

    if not args.once:
        threading.Thread(target=_watchdog_loop, name="mes-agent-watchdog", daemon=True).start()
        chat_worker = ChatWorker(cfg_path, cfg, log)
        chat_thread = threading.Thread(
            target=lambda: chat_worker.run_loop(stop_wd, is_stopping=lambda: _STOP),
            name="mes-agent-chat",
            daemon=True,
        )
        chat_thread.start()

    try:
        if args.once:
            n = run_cycle(db, watcher, runner, cfg, worker_id, log, force_scan=args.force_scan)
            log.info("Hoàn tất chế độ --once (đã xử lý %d sự kiện).", n)
            return 0

        cur_day = datetime.now().strftime("%Y-%m-%d")
        last_hb_log = time.monotonic()
        total_processed = 0
        backoff = 0
        pending_requeue = False
        last_qc_import: float | None = None
        last_qc_extract: float | None = None
        last_profiles_run: float | None = None
        while not _STOP:
            _touch_heartbeat()
            try:
                today_str = datetime.now().strftime("%Y-%m-%d")
                if today_str != cur_day:
                    req, skp = db.requeue_budget_errors()
                    cur_day = today_str
                    _LAST_BUDGET_LOG = 0.0
                    if req or skp:
                        log.info("Sang ngày mới %s: khôi phục %d sự kiện ERROR ngân sách về PENDING (%d quá hạn -> SKIPPED).", today_str, req, skp)

                if pending_requeue:
                    try:
                        req, skp = db.requeue_budget_errors()
                        pending_requeue = False
                        if req or skp:
                            log.info("Thử lại thành công: khôi phục %d sự kiện ERROR ngân sách về PENDING (%d quá hạn -> SKIPPED).", req, skp)
                    except Exception as exc:
                        log.warning("Thử lại requeue_budget_errors thất bại (sẽ thử lại chu kỳ sau): %s", exc)

                # Tự nạp nóng config.json nếu Quản trị vừa lưu Cài đặt hệ thống trên MES Web
                if cfg_path.exists():
                    mt = cfg_path.stat().st_mtime
                    if mt != cfg_mtime:
                        old_budget = int(cfg["worker"].get("daily_token_budget", 1200000))
                        new_cfg = load_config(cfg_path)
                        cfg.clear()
                        cfg.update(new_cfg)
                        llm.reload_config(cfg)
                        runner.reload_config(cfg)
                        watcher.reload_config(cfg)
                        poll_sec = max(2, int(cfg["worker"]["poll_interval_sec"]))
                        cfg_mtime = mt
                        new_budget = int(cfg["worker"].get("daily_token_budget", 1200000))
                        log.info("Đã nạp nóng cấu hình Agent mới (provider=%s, model=%s, budget=%s).",
                                 cfg["llm"]["provider"], llm.model_for("live"), new_budget)
                        if new_budget > old_budget or (old_budget > 0 and new_budget <= 0):
                            _LAST_BUDGET_LOG = 0.0
                            try:
                                req, skp = db.requeue_budget_errors()
                                pending_requeue = False
                                if req or skp:
                                    log.info("Trần ngân sách tăng (%d -> %d): khôi phục %d sự kiện ERROR về PENDING (%d quá hạn -> SKIPPED).", old_budget, new_budget, req, skp)
                            except Exception as exc:
                                pending_requeue = True
                                log.warning("Không thể khôi phục ERROR khi trần tăng (%d -> %d), đặt cờ thử lại: %s", old_budget, new_budget, exc)

                lock_state = db.ensure_worker_lock()
                if lock_state == "CONFLICT":
                    for attempt in range(1, 4):
                        if _STOP:
                            return 0
                        log.warning("Mất khóa sp_getapplock (CONFLICT) — thử lấy lại lần %d/3 sau 10s...", attempt)
                        for _ in range(10):
                            if _STOP:
                                return 0
                            _touch_heartbeat()
                            time.sleep(1)
                        lock_state = db.ensure_worker_lock()
                        if lock_state != "CONFLICT":
                            break
                if lock_state == "REACQUIRED":
                    log.warning("Phiên khóa sp_getapplock bị mất (SQL restart?) — đã lấy lại khóa thành công.")
                elif lock_state == "CONFLICT":
                    log.error("Mất khóa sp_getapplock và có worker khác đang giữ khóa — thoát (exit 4).")
                    return 4

                # Chỉ worker chính đang giữ khóa mới nạp log Kakao QC-INJ (bỏ qua khung 02:00–03:30:
                # Dreaming chụp và chép đè memory/ gồm qc/ nên không được ghi song song)
                try:
                    qc_cfg = cfg.get("qc_import") or {}
                    now_dt = datetime.now()
                    hhmm = now_dt.hour * 60 + now_dt.minute
                    if isinstance(qc_cfg, dict) and qc_cfg.get("enabled", True) and not (120 <= hhmm <= 210):
                        qc_interval = max(30, int(qc_cfg.get("check_interval_sec", 600)))
                        now_qc = time.monotonic()
                        if last_qc_import is None or (now_qc - last_qc_import) >= qc_interval:
                            last_qc_import = now_qc
                            qc_inbox = Path(str(qc_cfg.get("inbox_dir") or r"D:\MES_KakaoQC\inbox"))
                            if qc_inbox.exists() and qc_inbox.is_dir():
                                qc_res = qc_kakao.import_files(
                                    Path(cfg["memory_dir"]),
                                    qc_inbox,
                                    pattern=str(qc_cfg.get("pattern") or "KakaoTalk_*.txt"),
                                    log=log,
                                )
                                if qc_res.get("changed"):
                                    log.info(
                                        "Đã nạp log QC KakaoTalk: +%d phiếu mới (tổng %d phiếu từ %d tệp).",
                                        int(qc_res.get("new_records", 0)),
                                        int(qc_res.get("total", 0)),
                                        int(qc_res.get("files", 0)),
                                    )
                except Exception as exc:
                    log.warning("Lỗi nạp log QC KakaoTalk (bỏ qua, thử lại sau): %s", exc)

                # Trích xuất báo cáo QC theo ngày từ log KakaoTalk (bỏ qua khung 02:00–03:30 khi Dreaming chạy)
                try:
                    qce_cfg = cfg.get("qc_extract") or {}
                    if isinstance(qce_cfg, dict) and qce_cfg.get("enabled", True):
                        now_dt = datetime.now()
                        hhmm = now_dt.hour * 60 + now_dt.minute
                        if not (120 <= hhmm <= 210):
                            qce_interval = max(60, int(qce_cfg.get("check_interval_sec", 300)))
                            now_qce = time.monotonic()
                            if last_qc_extract is None or (now_qce - last_qc_extract) >= qce_interval:
                                last_qc_extract = now_qce
                                qce_inbox = Path(str(qce_cfg.get("inbox_dir") or r"D:\MES_KakaoQC\inbox"))
                                qce_out = Path(str(qce_cfg.get("out_dir") or r"D:\MES_KakaoQC\out"))
                                if qce_inbox.exists() and qce_inbox.is_dir():
                                    qce_files = [p for p in qce_inbox.glob("KakaoTalk_*.txt") if p.is_file()]
                                    if qce_files:
                                        latest = max(qce_files, key=lambda p: p.stat().st_mtime)
                                        st = latest.stat()
                                        cur_state = {"name": latest.name, "mtime": st.st_mtime, "size": st.st_size}
                                        state_file = qce_out / "_state.json"
                                        prev_state = None
                                        if state_file.exists():
                                            try:
                                                prev_state = json.loads(state_file.read_text(encoding="utf-8"))
                                            except Exception:
                                                prev_state = None
                                        unchanged = (
                                            isinstance(prev_state, dict)
                                            and prev_state.get("name") == cur_state["name"]
                                            and prev_state.get("mtime") == cur_state["mtime"]
                                            and prev_state.get("size") == cur_state["size"]
                                        )
                                        if not unchanged:
                                            day_dates = []
                                            if qce_out.exists():
                                                for d in qce_out.iterdir():
                                                    if d.is_dir() and re.match(r"^\d{4}-\d{2}-\d{2}$", d.name):
                                                        try:
                                                            day_dates.append(datetime.strptime(d.name, "%Y-%m-%d").date())
                                                        except ValueError:
                                                            pass
                                            qce_days = max(1, int(qce_cfg.get("days", 3)))
                                            if day_dates:
                                                gap = (date.today() - max(day_dates)).days + 2
                                                mode_args = ["--days", str(max(qce_days, gap))]
                                            else:
                                                mode_args = ["--all"]
                                            extract_py = Path(__file__).resolve().parent / "kakao_qc_extract.py"
                                            qce_env = os.environ.copy()
                                            qce_env["PYTHONIOENCODING"] = "utf-8"
                                            qce_out.mkdir(parents=True, exist_ok=True)
                                            _touch_heartbeat()
                                            proc = subprocess.run(
                                                [sys.executable, str(extract_py), str(latest), "--out", str(qce_out)] + mode_args,
                                                capture_output=True,
                                                text=True,
                                                encoding="utf-8",
                                                errors="replace",
                                                timeout=600,
                                                env=qce_env,
                                            )
                                            _touch_heartbeat()
                                            if proc.returncode == 0:
                                                tmp_state = qce_out / "_state.json.tmp"
                                                tmp_state.write_text(json.dumps(cur_state, ensure_ascii=False), encoding="utf-8")
                                                os.replace(str(tmp_state), str(state_file))
                                                last_line = ""
                                                for ln in (proc.stdout or "").splitlines():
                                                    if ln.strip():
                                                        last_line = ln.strip()
                                                log.info("Đã tạo báo cáo QC theo ngày từ %s: %s", latest.name, last_line)
                                            else:
                                                log.warning(
                                                    "Lỗi tạo báo cáo QC theo ngày từ %s (exit %d): %s",
                                                    latest.name,
                                                    proc.returncode,
                                                    (proc.stderr or "")[-300:],
                                                )
                except Exception as exc:
                    _touch_heartbeat()
                    log.warning("Lỗi trích xuất báo cáo QC theo ngày (bỏ qua, thử lại sau): %s", exc)

                # Sinh hồ sơ máy/khuôn (bỏ qua khung 02:00–03:30 khi Dreaming chạy)
                try:
                    prof_cfg = cfg.get("profiles") or {}
                    if isinstance(prof_cfg, dict) and prof_cfg.get("enabled", True):
                        now_dt = datetime.now()
                        hhmm = now_dt.hour * 60 + now_dt.minute
                        if not (120 <= hhmm <= 210):
                            prof_interval = max(300, int(prof_cfg.get("interval_sec", 21600)))
                            now_prof = time.monotonic()
                            if last_profiles_run is None or (now_prof - last_profiles_run) >= prof_interval:
                                last_profiles_run = now_prof
                                _touch_heartbeat()
                                t_prof = time.monotonic()
                                prof_res = run_profiles(cfg, db, mem, log)
                                _touch_heartbeat()
                                log.info(
                                    "Đã cập nhật hồ sơ máy/khuôn trong %.2fs: %d máy, %d khuôn (%d ngày snapshot).",
                                    time.monotonic() - t_prof,
                                    int(prof_res.get("machines", 0)),
                                    int(prof_res.get("molds", 0)),
                                    int(prof_res.get("snapshot_days", 0)),
                                )
                except Exception as exc:
                    _touch_heartbeat()
                    log.warning("Lỗi sinh hồ sơ máy/khuôn (bỏ qua, thử lại sau): %s", exc)

                total_processed += run_cycle(db, watcher, runner, cfg, worker_id, log, on_heartbeat=_touch_heartbeat)
                backoff = 0

                now_m = time.monotonic()
                if now_m - last_hb_log >= 1800:
                    tok_today = llm.budget.effective_tokens_today()
                    log.info("Heartbeat: còn sống, đã xử lý %d sự kiện, token hôm nay %d.", total_processed, tok_today)
                    last_hb_log = now_m
            except Exception as exc:
                backoff = min(300, max(15, backoff * 2 if backoff else 15))
                log.exception("Lỗi vòng lặp Worker (nghỉ %ds trước khi thử lại): %s", backoff, exc)
                for _ in range(backoff):
                    if _STOP:
                        break
                    _touch_heartbeat()
                    time.sleep(1)
                continue

            for _ in range(poll_sec):
                if _STOP:
                    break
                _touch_heartbeat()
                time.sleep(1)
    finally:
        stop_wd.set()
        if chat_thread is not None:
            chat_thread.join(timeout=5.0)
        db.release_worker_lock()
        log.info("=== MES Agent Worker đã dừng sạch ===")
    return 0


if __name__ == "__main__":
    sys.exit(main())
