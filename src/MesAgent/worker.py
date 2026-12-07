# -*- coding: utf-8 -*-
r"""
Always-on MES Agent Worker (chạy nền 24/7, ngủ ~99% thời gian ở mức 0 token).
Cách chạy:
  python worker.py --config C:\mes_agent\config.json
  python worker.py --config C:\mes_agent\config.thu.json --once   (chạy 1 vòng để kiểm thử)
"""
from __future__ import annotations

import argparse
import os
import signal
import socket
import sys
import time
from pathlib import Path

from agent.config import load_config, setup_logger
from agent.db import AgentDb
from agent.llm import BudgetExceededError, LlmClient
from agent.memory_io import MemoryStore
from agent.runner import LiveAgentRunner
from agent.watcher import AgentWatcher

_STOP = False


def _on_signal(signum, frame):
    global _STOP
    _STOP = True


_LAST_BUDGET_LOG = 0.0


def run_cycle(db: AgentDb, watcher: AgentWatcher, runner: LiveAgentRunner, cfg: dict, worker_id: str, log, force_scan: bool = False) -> int:
    global _LAST_BUDGET_LOG
    w = cfg["worker"]
    reclaimed, _ = db.reclaim_stale_leases(int(w["max_retries"]))
    if reclaimed:
        log.warning("Đã thu hồi %d sự kiện quá hạn lease (crash recovery).", reclaimed)

    watcher.tick(force_scan=force_scan)

    processed = 0
    while not _STOP:
        batch = db.claim_next_batch(worker_id, int(w["debounce_sec"]), int(w["lease_sec"]))
        if not batch:
            break
        ids = [int(e["EventId"]) for e in batch]
        try:
            final_status = runner.handle_batch(batch)
            db.finish_events(ids, final_status)
            processed += len(ids)
            _LAST_BUDGET_LOG = 0.0
        except BudgetExceededError as be:
            now = time.monotonic()
            if now - _LAST_BUDGET_LOG >= 300:
                log.warning("%s — giữ nguyên sự kiện ở PENDING (tạm chờ nâng trần hoặc sang ngày mới).", be)
                _LAST_BUDGET_LOG = now
            db.release_without_penalty(ids, str(be))
            break
        except Exception as exc:
            log.exception("Lỗi xử lý batch %s: %s", ids, exc)
            db.release_for_retry(ids, str(exc), max_retries=int(w["max_retries"]))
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
        if args.once:
            n = run_cycle(db, watcher, runner, cfg, worker_id, log, force_scan=args.force_scan)
            log.info("Hoàn tất chế độ --once (đã xử lý %d sự kiện).", n)
            return 0

        backoff = 0
        while not _STOP:
            try:
                # Tự nạp nóng config.json nếu Quản trị vừa lưu Cài đặt hệ thống trên MES Web
                if cfg_path.exists():
                    mt = cfg_path.stat().st_mtime
                    if mt != cfg_mtime:
                        new_cfg = load_config(cfg_path)
                        cfg.clear()
                        cfg.update(new_cfg)
                        llm.reload_config(cfg)
                        runner.reload_config(cfg)
                        poll_sec = max(2, int(cfg["worker"]["poll_interval_sec"]))
                        cfg_mtime = mt
                        log.info("Đã nạp nóng cấu hình Agent mới (provider=%s, model=%s, budget=%s).",
                                 cfg["llm"]["provider"], llm.model_for("live"), cfg["worker"].get("daily_token_budget"))

                run_cycle(db, watcher, runner, cfg, worker_id, log)
                backoff = 0
            except Exception as exc:
                backoff = min(300, max(15, backoff * 2 if backoff else 15))
                log.exception("Lỗi vòng lặp Worker (nghỉ %ds trước khi thử lại): %s", backoff, exc)
                for _ in range(backoff):
                    if _STOP:
                        break
                    time.sleep(1)
                continue

            for _ in range(poll_sec):
                if _STOP:
                    break
                time.sleep(1)
    finally:
        db.release_worker_lock()
        log.info("=== MES Agent Worker đã dừng sạch ===")
    return 0


if __name__ == "__main__":
    sys.exit(main())
