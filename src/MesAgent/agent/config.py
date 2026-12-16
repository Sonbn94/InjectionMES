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
    w.setdefault("poll_interval_sec", 20)
    w.setdefault("debounce_sec", 45)
    w.setdefault("watcher_interval_sec", 900)
    w.setdefault("lease_sec", 300)
    w.setdefault("max_retries", 3)
    w.setdefault("max_turns_live", 8)
    w.setdefault("max_turns_handover", 10)
    w.setdefault("max_turns_dreaming", 24)
    w.setdefault("max_turns_deep_dreaming", 40)
    w.setdefault("max_tokens_dreaming", 32000)
    w.setdefault("dreaming_effort", "high")       # low | medium | high | xhigh (rỗng = không gửi tham số effort)
    w.setdefault("dreaming_phase2", "auto")       # auto = bật khi có >= 7 bản tóm tắt ngày | on | off
    w.setdefault("deep_dreaming_weekday", 7)      # 0 = tắt, 1 = Thứ Hai ... 7 = Chủ nhật
    w.setdefault("summary_drift_pct", 15)         # ngưỡng ▲/▼ trong bản tóm tắt ngày (Δ% so TB7 / TB30)
    w.setdefault("shift_day_start_min", 480)      # đầu ngày ca (phút từ 00:00) để gộp sự kiện theo ngày ca
    w.setdefault("outbox_cooldown_min", 60)
    w.setdefault("micro_stop_threshold", 5)
    w.setdefault("io_offline_cluster_min", 2)
    w.setdefault("io_offline_single_min", 10)
    w.setdefault("handover_times", ["07:50", "19:50"])
    w.setdefault("handover_catchup_min", 180)
    w.setdefault("watchdog_sec", 900)
    w.setdefault("daily_token_budget", 1200000)
    w.setdefault("param_burst_gap_min", 5)
    w.setdefault("param_burst_threshold", 4)
    w.setdefault("param_run_shots_15", 3)
    w.setdefault("cond_stable_shots", 20)
    w.setdefault("alert_alarm_stale_min", 120)
    w.setdefault("alert_alarm_dedup_min", 720)
    w.setdefault("alert_resolve_stop_min", 15)
    w.setdefault("alert_resolve_alarm_min", 30)
    w.setdefault("alert_resolve_battery_hours", 48)
    w.setdefault("alert_resolve_stable_min", 60)
    w.setdefault("alert_resolve_io_min", 15)
    w.setdefault("alert_resolve_drift_min", 270)
    w.setdefault("alert_resolve_nomc_hours", 12)
    w.setdefault("task_resolve_stable_min", 60)
    w.setdefault("self_audit_enabled", True)
    w.setdefault("self_audit_interval_min", 30)
    w.setdefault("self_audit_log_repeat", 5)
    w.setdefault(
        "self_audit_log_ignore",
        "EW_SOCKET,lỗi socket,Kết nối thất bại,connection attempt failed,transport connection,"
        "Modbus exception,khung có dữ liệu,nonexistent network connection,"
        "network name is no longer available,semaphore timeout",
    )
    w.setdefault("self_audit_auto_dismiss", False)
    w.setdefault("self_audit_dup_gap_min", 60)
    w.setdefault("drift_enabled", True)
    w.setdefault("drift_pct", 10)
    w.setdefault("drift_params", "Temp*,Cushion_mm,InjPressPeak,HoldPressPeak,ChargeTime_s,InjTime_s,VpTime_s")
    w.setdefault("drift_high_params", "Cushion*")   # thông số trôi → cảnh báo luôn HIGH (fnmatch, không phân biệt hoa thường, cách nhau dấu phẩy; rỗng = tắt)
    w.setdefault("drift_window_h", 2)
    w.setdefault("drift_stop_gap_min", 5)         # khoảng nghỉ (phút) giữa các shot để tách lượt chạy khi tính xu hướng
    w.setdefault("drift_skip_shots", 5)           # số shot đầu bỏ qua sau mỗi lần dừng chạy lại
    w.setdefault("drift_cluster_min", 3)
    w.setdefault("drift_after_mount_min", 45)
    w.setdefault("drift_dedup_min", 240)
    w.setdefault("memory_retention_days", 90)
    l = cfg.setdefault("llm", {})
    l.setdefault("prompt_cache", True)
    l.setdefault("max_tokens_live", 4096)
    l.setdefault("effort_live", "low")
    p = cfg.setdefault("profiles", {})
    p.setdefault("enabled", True)
    p.setdefault("interval_sec", 21600)
    p.setdefault("days", 30)
    ch = cfg.setdefault("chat", {})
    ch.setdefault("daily_tokens", 300000)
    ch.setdefault("max_turns", 10)
    return cfg


class _DailyFileHandler(logging.Handler):
    """Tự động chuyển sang tệp {name}_YYYYMMDD.log khi qua ngày mới."""

    def __init__(self, log_dir: Path, name: str):
        super().__init__()
        self.log_dir = log_dir
        self.name_prefix = name
        self._cur_day = ""
        self._stream = None

    def _ensure_stream(self):
        day = datetime.now().strftime("%Y%m%d")
        if self._stream is not None and day == self._cur_day:
            return self._stream
        if self._stream is not None:
            try:
                self._stream.close()
            except Exception:
                pass
            self._stream = None
        self.log_dir.mkdir(parents=True, exist_ok=True)
        p = self.log_dir / f"{self.name_prefix}_{day}.log"
        self._stream = open(p, "a", encoding="utf-8")
        self._cur_day = day
        return self._stream

    def emit(self, record: logging.LogRecord) -> None:
        try:
            msg = self.format(record)
            st = self._ensure_stream()
            st.write(msg + "\n")
            st.flush()
        except Exception:
            self.handleError(record)

    def close(self) -> None:
        if self._stream is not None:
            try:
                self._stream.close()
            except Exception:
                pass
            self._stream = None
        super().close()


def setup_logger(name: str, log_dir: str | Path) -> logging.Logger:
    d = Path(log_dir)
    d.mkdir(parents=True, exist_ok=True)
    logger = logging.getLogger(name)
    logger.setLevel(logging.INFO)
    if not logger.handlers:
        fmt = logging.Formatter("%(asctime)s [%(levelname)s] %(message)s", "%Y-%m-%d %H:%M:%S")
        fh = _DailyFileHandler(d, name)
        fh.setFormatter(fmt)
        sh = logging.StreamHandler()
        sh.setFormatter(fmt)
        logger.addHandler(fh)
        logger.addHandler(sh)
    return logger


def get_secret_env(env_name: str) -> str:
    return os.environ.get(env_name, "").strip()
