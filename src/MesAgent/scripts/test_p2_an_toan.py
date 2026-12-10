# -*- coding: utf-8 -*-
"""Kiểm thử P2 vận hành an toàn MES Agent (không cần DB thật)."""
from __future__ import annotations

import logging
import sys
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from agent.tools import LIVE_SQL_QUERIES, LiveToolExecutor
from agent.watcher import AgentWatcher
from worker import _publish_ai_fail


class _FakeToolsDb:
    def __init__(self) -> None:
        self.calls: list[tuple[str, dict[str, Any]]] = []

    def read_query(self, query_name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        self.calls.append((query_name, dict(params or {})))
        return [{"Code": "A-01"}]


class _FakeWatcherDb:
    def __init__(self, alerts: list[dict[str, Any]], machines: list[dict[str, Any]]) -> None:
        self._alerts = alerts
        self._machines = machines
        self.resolved: list[tuple[int, str]] = []

    def open_alerts(self) -> list[dict[str, Any]]:
        return list(self._alerts)

    def read_query(self, query_name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        if query_name == "machines_now":
            return list(self._machines)
        return []

    def resolve_alert(self, outbox_id: int, note: str = "") -> int:
        self.resolved.append((int(outbox_id), note))
        return 1


class _FakeWorkerDb:
    def __init__(self) -> None:
        self.exists_flag = False
        self.exists_calls: list[tuple[str, int]] = []
        self.published: list[dict[str, Any]] = []

    def outbox_exists(self, dedup_key: str, hours: int = 24) -> bool:
        self.exists_calls.append((dedup_key, hours))
        return self.exists_flag

    def publish_outbox(self, **kwargs: Any) -> int:
        self.published.append(kwargs)
        return len(self.published)


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")

    log = logging.getLogger("test_p2_an_toan")
    log.addHandler(logging.NullHandler())

    checks: list[tuple[str, bool]] = []

    def check(name: str, cond: bool) -> None:
        checks.append((name, bool(cond)))
        print(f"  [{'PASS' if cond else 'FAIL'}] {name}")

    # (a) Allowlist sql_read_query trong LiveToolExecutor._dispatch
    fdb = _FakeToolsDb()
    exe = LiveToolExecutor(db=fdb, mem=None, cooldown_min=60, log=log)  # type: ignore[arg-type]
    blocked_err = ""
    try:
        exe._dispatch("sql_read_query", {"query_name": "self_audit_stuck_events"})
    except ValueError as exc:
        blocked_err = str(exc)
    check(
        "Allowlist chặn query ngoài danh sách",
        "Truy vấn không được phép" in blocked_err and len(fdb.calls) == 0,
    )
    ok_res = exe._dispatch("sql_read_query", {"query_name": "machines_now", "params": {"limit": 2}})
    check(
        "Allowlist cho phép query hợp lệ",
        ok_res.get("count") == 1
        and fdb.calls == [("machines_now", {"limit": 2})]
        and "machines_now" in LIVE_SQL_QUERIES,
    )

    # (b) _sweep_auto_resolve: IO_OFFLINE, PROCESS_DRIFT, không máy 13h, PARAM_DIFF 10p
    now = datetime(2026, 12, 10, 12, 0, 0)
    alerts = [
        {
            "OutboxId": 1,
            "MachineCode": "A-01",
            "DedupKey": "IO_OFFLINE|A-01|20261210",
            "Title": "Mất IO A-01",
            "CreatedAt": now - timedelta(minutes=20),
            "UpdatedAt": None,
        },
        {
            "OutboxId": 2,
            "MachineCode": "B-02",
            "DedupKey": "PROCESS_DRIFT|B-02|TempH307",
            "Title": "Trôi nhiệt B-02",
            "CreatedAt": now - timedelta(minutes=300),
            "UpdatedAt": None,
        },
        {
            "OutboxId": 3,
            "MachineCode": None,
            "DedupKey": "PDRIFT_CL:TempH307",
            "Title": "Cụm trôi nhiệt",
            "CreatedAt": now - timedelta(hours=13),
            "UpdatedAt": None,
        },
        {
            "OutboxId": 4,
            "MachineCode": "B-02",
            "DedupKey": "PARAM_DIFF|B-02|202612101150",
            "Title": "Khác thông số B-02",
            "CreatedAt": now - timedelta(minutes=10),
            "UpdatedAt": None,
        },
    ]
    machines = [
        {"Code": "A-01", "Status": 0, "LastUpdate": now - timedelta(seconds=30), "StatusSince": now - timedelta(minutes=40)},
        {"Code": "B-02", "Status": 1, "LastUpdate": now - timedelta(seconds=20), "StatusSince": now - timedelta(minutes=300)},
    ]
    wdb = _FakeWatcherDb(alerts, machines)
    watcher = AgentWatcher(db=wdb, cfg={"worker": {}}, log=log)  # type: ignore[arg-type]
    cnt_resolved = watcher._sweep_auto_resolve(now)
    resolved_ids = [oid for oid, _ in wdb.resolved]
    resolved_notes = {oid: note for oid, note in wdb.resolved}
    check(
        "_sweep_auto_resolve đóng đúng 3 thẻ đầu và giữ thẻ PARAM_DIFF 10 phút",
        cnt_resolved == 3
        and resolved_ids == [1, 2, 3]
        and resolved_notes.get(1) == "máy đã có dữ liệu trở lại"
        and "không tái diễn trôi thông số 300 phút" in resolved_notes.get(2, "")
        and resolved_notes.get(3) == "hết hạn sau 12 giờ không cập nhật",
    )

    # (c) _publish_ai_fail
    wkdb = _FakeWorkerDb()
    long_err = RuntimeError("X" * 400)
    _publish_ai_fail(
        wkdb,  # type: ignore[arg-type]
        log,
        {"EventId": 101, "EventType": "CRITICAL_ALARM", "MachineCode": "A-05", "Status": "ERROR"},
        long_err,
    )
    check(
        "_publish_ai_fail gửi 1 cảnh báo WARN đúng dedup và cắt lỗi <= 300 ký tự",
        len(wkdb.published) == 1
        and wkdb.published[0]["kind"] == "ALERT"
        and wkdb.published[0]["severity"] == "WARN"
        and wkdb.published[0]["dedup_key"] == "AI_FAIL|CRITICAL_ALARM|A-05"
        and "X" * 301 not in wkdb.published[0]["body_md"]
        and "Sự kiện vẫn cần người kiểm tra trực tiếp trên MES." in wkdb.published[0]["body_md"],
    )

    wkdb.exists_flag = True
    _publish_ai_fail(
        wkdb,  # type: ignore[arg-type]
        log,
        {"EventId": 102, "EventType": "CRITICAL_ALARM", "MachineCode": "A-05", "Status": "ERROR"},
        long_err,
    )
    check("_publish_ai_fail bỏ qua khi outbox_exists=True", len(wkdb.published) == 1)

    wkdb.exists_flag = False
    _publish_ai_fail(
        wkdb,  # type: ignore[arg-type]
        log,
        {"EventId": 103, "EventType": "FOLLOWUP_CHECK", "MachineCode": "A-05", "Status": "ERROR"},
        long_err,
    )
    check("_publish_ai_fail bỏ qua FOLLOWUP_CHECK", len(wkdb.published) == 1)

    passed = sum(1 for _, ok in checks if ok)
    total = len(checks)
    if passed == total:
        print(f"KẾT QUẢ: ĐẠT {passed}/{total}")
        return 0
    print("KẾT QUẢ: LỖI")
    return 1


if __name__ == "__main__":
    sys.exit(main())
