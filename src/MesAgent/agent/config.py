# -*- coding: utf-8 -*-
"""Nạp cấu hình JSON (utf-8-sig) và thiết lập logger xoay theo ngày."""
from __future__ import annotations

import json
import logging
import os
from datetime import datetime
from pathlib import Path
from typing import Any


def load_config(path: str | Path) -> dict[str, Any]:
    p = Path(path)
    if not p.exists():
        raise FileNotFoundError(f"Không tìm thấy tệp cấu hình Agent: {p}")
    cfg = json.loads(p.read_text(encoding="utf-8-sig"))
    # Chuẩn hóa giá trị mặc định an toàn
    w = cfg.setdefault("worker", {})
    w.setdefault("poll_interval_sec", 12)
    w.setdefault("debounce_sec", 45)
    w.setdefault("watcher_interval_sec", 900)
    w.setdefault("lease_sec", 300)
    w.setdefault("max_retries", 3)
    w.setdefault("max_turns_live", 8)
    w.setdefault("max_turns_handover", 10)
    w.setdefault("max_turns_dreaming", 16)
    w.setdefault("outbox_cooldown_min", 60)
    w.setdefault("micro_stop_threshold", 5)
    w.setdefault("io_offline_cluster_min", 2)
    w.setdefault("io_offline_single_min", 10)
    w.setdefault("handover_times", ["07:45", "19:45"])
    w.setdefault("daily_token_budget", 400000)
    return cfg


def setup_logger(name: str, log_dir: str | Path) -> logging.Logger:
    d = Path(log_dir)
    d.mkdir(parents=True, exist_ok=True)
    log_file = d / f"{name}_{datetime.now().strftime('%Y%m%d')}.log"
    logger = logging.getLogger(name)
    logger.setLevel(logging.INFO)
    if not logger.handlers:
        fmt = logging.Formatter("%(asctime)s [%(levelname)s] %(message)s", "%Y-%m-%d %H:%M:%S")
        fh = logging.FileHandler(log_file, encoding="utf-8")
        fh.setFormatter(fmt)
        sh = logging.StreamHandler()
        sh.setFormatter(fmt)
        logger.addHandler(fh)
        logger.addHandler(sh)
    return logger


def get_secret_env(env_name: str) -> str:
    return os.environ.get(env_name, "").strip()
