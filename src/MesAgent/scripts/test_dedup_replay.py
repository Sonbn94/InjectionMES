# -*- coding: utf-8 -*-
"""
Bài thử phát lại (replay) chống cảnh báo lặp PARAM_DIFF cho MesAgent.
Hai chế độ:
  1. --export <fixture.json> --config <config.json> --from "..." --to "..." --machines A-23,A-05,A-07
  2. Mặc định (replay không cần DB): nạp fixture và quét mỗi 15 phút bằng FakeDb + AgentWatcher.
"""
from __future__ import annotations

import argparse
import json
import logging
import sys
from bisect import bisect_right
from collections import defaultdict
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

_AGENT_ROOT = Path(__file__).resolve().parent.parent
if str(_AGENT_ROOT) not in sys.path:
    sys.path.insert(0, str(_AGENT_ROOT))

from agent.config import load_config
from agent.db import AgentDb, _rows_to_dicts
from agent.watcher import AgentWatcher, _parse_ts

DEFAULT_FIXTURE = Path(__file__).resolve().parent / "fixtures" / "dedup_replay_0812.json"


def _must_parse_ts(val: str) -> datetime:
    dt = _parse_ts(val)
    if dt is None:
        raise ValueError(f"Không phân tích được mốc thời gian: {val!r}")
    return dt


def _fmt_ts(dt: datetime) -> str:
    return dt.strftime("%Y-%m-%d %H:%M:%S")


def export_fixture(
    out_path: Path,
    cfg_path: Path,
    dt_from: datetime,
    dt_to: datetime,
    machines: list[str],
) -> None:
    cfg = load_config(cfg_path)
    db = AgentDb(cfg["sql"])
    # Tài khoản Agent chỉ đọc view; xuất fixture cần bảng gốc -> dùng Windows auth (chỉ đọc)
    db._conn_str = lambda: "Driver={ODBC Driver 18 for SQL Server};Server=localhost,14330;Database=MES;Trusted_Connection=yes;TrustServerCertificate=yes"
    from_str = _fmt_ts(dt_from)
    to_str = _fmt_ts(dt_to)

    mc_filter = ""
    mc_params: list[Any] = []
    if machines:
        ph = ",".join("?" for _ in machines)
        mc_filter = f" AND m.Code IN ({ph})"
        mc_params = list(machines)

    sql_pc = (
        "SELECT "
        "    pc.MachineId, "
        "    m.Code AS MachineCode, "
        "    pc.Ts, "
        "    pc.ParamName, "
        "    pc.OldValue, "
        "    pc.NewValue, "
        "    sh.ShotsPrev15Min, "
        "    DATEDIFF(minute, lm.StartTime, pc.Ts) AS MinSinceMount "
        "FROM dbo.ParamChange pc "
        "JOIN dbo.Machine m ON m.MachineId = pc.MachineId "
        "OUTER APPLY ( "
        "    SELECT COUNT(*) AS ShotsPrev15Min "
        "    FROM dbo.Shot s "
        "    WHERE s.MachineId = pc.MachineId "
        "      AND s.Ts > DATEADD(minute, -15, pc.Ts) "
        "      AND s.Ts <= pc.Ts "
        ") sh "
        "OUTER APPLY ( "
        "    SELECT TOP (1) mc.StartTime "
        "    FROM dbo.MoldChange mc "
        "    WHERE mc.MachineId = pc.MachineId "
        "      AND mc.StartTime <= pc.Ts "
        "    ORDER BY mc.StartTime DESC, mc.Id DESC "
        ") lm "
        "WHERE m.Enabled = 1 "
        "  AND pc.Ts >= TRY_CAST(? AS datetime2(3)) "
        "  AND pc.Ts <= TRY_CAST(? AS datetime2(3))"
        f"{mc_filter} "
        "ORDER BY m.Code, pc.Ts"
    )
    sql_shots = (
        "SELECT m.Code AS MachineCode, s.Ts "
        "FROM dbo.Shot s "
        "JOIN dbo.Machine m ON m.MachineId = s.MachineId "
        "WHERE m.Enabled = 1 "
        "  AND ISNULL(s.ShotDelta, 1) > 0 "
        "  AND s.Ts >= TRY_CAST(? AS datetime2(3)) "
        "  AND s.Ts <= TRY_CAST(? AS datetime2(3))"
        f"{mc_filter} "
        "ORDER BY m.Code, s.Ts"
    )
    args = tuple([from_str, to_str, *mc_params])
    with db.connect() as cn:
        cur = cn.cursor()
        cur.execute(sql_pc, args)
        param_changes = _rows_to_dicts(cur)

        cur.execute(sql_shots, args)
        shot_rows = _rows_to_dicts(cur)

    shots_by_machine: dict[str, list[str]] = defaultdict(list)
    for r in shot_rows:
        mc = str(r.get("MachineCode") or "").strip()
        ts = str(r.get("Ts") or "").strip()
        if mc and ts:
            shots_by_machine[mc].append(ts)

    payload = {
        "from": from_str,
        "to": to_str,
        "machines": machines,
        "param_changes": param_changes,
        "shots": dict(shots_by_machine),
    }
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")
    print(
        f"[OK] Đã xuất {len(param_changes)} dòng ParamChange và "
        f"{sum(len(v) for v in shots_by_machine.values())} shot vào {out_path}"
    )


class FakeDb:
    """Giả lập AgentDb trong RAM phục vụ replay AgentWatcher không cần SQL Server."""

    def __init__(self, param_changes: list[dict[str, Any]], shots_raw: Any):
        self.now: datetime = datetime.now()
        self.events: list[dict[str, Any]] = []
        self.outbox: list[dict[str, Any]] = []
        self._next_event_id = 1
        self._next_outbox_id = 1
        self._last_cond_before: dict[str, datetime] = {}
        self._last_shots_since: dict[str, datetime] = {}

        self._param_changes: list[tuple[datetime, dict[str, Any]]] = []
        for r in param_changes:
            ts = _parse_ts(r.get("Ts"))
            if ts is not None:
                self._param_changes.append((ts, dict(r)))
        self._param_changes.sort(key=lambda x: (str(x[1].get("MachineCode") or ""), x[0]))

        self._shots: dict[str, list[datetime]] = defaultdict(list)
        if isinstance(shots_raw, dict):
            for mc, ts_list in shots_raw.items():
                for val in ts_list or []:
                    ts = _parse_ts(val)
                    if ts is not None:
                        self._shots[str(mc)].append(ts)
        elif isinstance(shots_raw, list):
            for item in shots_raw:
                if isinstance(item, dict):
                    mc = str(item.get("MachineCode") or "").strip()
                    ts = _parse_ts(item.get("Ts"))
                    if mc and ts is not None:
                        self._shots[mc].append(ts)
        for mc in self._shots:
            self._shots[mc].sort()

    def read_query(self, query_name: str, params: dict[str, Any] | None = None) -> list[dict[str, Any]]:
        p = params or {}
        if query_name == "param_changes_recent":
            win_start = self.now - timedelta(hours=6)
            mc_filter = str(p.get("machine_code") or "").strip()
            since = _parse_ts(p.get("since"))
            out: list[dict[str, Any]] = []
            for ts, row in self._param_changes:
                if ts < win_start or ts > self.now:
                    continue
                if mc_filter and str(row.get("MachineCode") or "").strip() != mc_filter:
                    continue
                if since is not None and ts < since:
                    continue
                out.append(dict(row))
            return out

        if query_name == "shots_since_count":
            mc = str(p.get("machine_code") or "").strip()
            since = _parse_ts(p.get("since"))
            if not mc or since is None:
                raise ValueError("shots_since_count yêu cầu machine_code và since")
            self._last_shots_since[mc] = since
            ts_list = self._shots.get(mc, [])
            cnt = bisect_right(ts_list, self.now) - bisect_right(ts_list, since)
            return [{"N": max(0, cnt)}]

        if query_name == "cond_diff":
            mc = str(p.get("machine_code") or "").strip()
            if not mc:
                raise ValueError("cond_diff yêu cầu machine_code")
            before = _parse_ts(p.get("before")) or self.now
            self._last_cond_before[mc] = before
            return [
                {
                    "MachineCode": mc,
                    "MoldCode": "REPLAY-MOLD",
                    "RefTs": _fmt_ts(self.now - timedelta(hours=12)),
                    "RefIsStd": 0,
                    "ParamName": "X",
                    "RefValue": 1,
                    "CurValue": 2,
                }
            ]

        raise ValueError(f"FakeDb chưa hỗ trợ truy vấn: {query_name}")

    def enqueue_event(
        self,
        source: str,
        event_type: str,
        payload: dict[str, Any],
        machine_code: str | None = None,
        ref_task_id: str | None = None,
        dedup_key: str | None = None,
        dedup_window_min: int = 60,
        actor_name: str = "SYSTEM",
        actor_role: str = "SYSTEM",
    ) -> int | None:
        if dedup_key:
            cutoff = self.now - timedelta(minutes=max(1, int(dedup_window_min)))
            if any(ev["DedupKey"] == dedup_key and ev["CreatedAt"] >= cutoff for ev in self.events):
                return None
        eid = self._next_event_id
        self._next_event_id += 1
        self.events.append(
            {
                "EventId": eid,
                "Source": source,
                "EventType": event_type,
                "MachineCode": machine_code,
                "RefTaskId": ref_task_id,
                "DedupKey": dedup_key,
                "ActorName": actor_name,
                "ActorRole": actor_role,
                "Payload": payload,
                "CreatedAt": self.now,
            }
        )
        return eid

    def outbox_exists(self, dedup_key: str, hours: int = 24) -> bool:
        cutoff = self.now - timedelta(hours=int(hours))
        return any(ob["DedupKey"] == dedup_key and ob["CreatedAt"] >= cutoff for ob in self.outbox)

    def last_outbox_created_at(
        self, machine_code: str, dedup_prefix: str, hours: int = 24
    ) -> datetime | None:
        if not machine_code or not dedup_prefix:
            return None
        cutoff = self.now - timedelta(hours=max(1, int(hours)))
        matched = [
            ob["CreatedAt"]
            for ob in self.outbox
            if ob["Kind"] == "ALERT"
            and ob["MachineCode"] == machine_code
            and str(ob["DedupKey"] or "").startswith(dedup_prefix)
            and ob["CreatedAt"] >= cutoff
        ]
        return max(matched) if matched else None

    def publish_outbox(
        self,
        kind: str,
        severity: str,
        title: str,
        body_md: str,
        kakao_text: str | None = None,
        dedup_key: str | None = None,
        machine_code: str | None = None,
        ref_task_id: str | None = None,
        shift_date: str | None = None,
        shift_id: int | None = None,
    ) -> int:
        oid = self._next_outbox_id
        self._next_outbox_id += 1
        mc = machine_code or ""
        self.outbox.append(
            {
                "OutboxId": oid,
                "Kind": kind.upper(),
                "Severity": severity.upper(),
                "Title": title[:160],
                "BodyMd": body_md,
                "DedupKey": dedup_key or "",
                "MachineCode": mc,
                "CreatedAt": self.now,
                "Status": "NEW",
                "ep_first": self._last_cond_before.get(mc),
                "ep_last": self._last_shots_since.get(mc),
            }
        )
        return oid


def _infer_window(data: dict[str, Any], from_arg: str | None, to_arg: str | None) -> tuple[datetime, datetime]:
    if from_arg:
        dt_from = _must_parse_ts(from_arg)
    elif data.get("from"):
        dt_from = _must_parse_ts(str(data["from"]))
    else:
        all_ts = [_parse_ts(r.get("Ts")) for r in data.get("param_changes", [])]
        valid = [t for t in all_ts if t is not None]
        if not valid:
            raise ValueError("Fixture không có dữ liệu thời gian và không truyền --from")
        dt_from = min(valid)

    if to_arg:
        dt_to = _must_parse_ts(to_arg)
    elif data.get("to"):
        dt_to = _must_parse_ts(str(data["to"]))
    else:
        all_ts = [_parse_ts(r.get("Ts")) for r in data.get("param_changes", [])]
        valid = [t for t in all_ts if t is not None]
        if not valid:
            raise ValueError("Fixture không có dữ liệu thời gian và không truyền --to")
        dt_to = max(valid) + timedelta(hours=1)
    return dt_from, dt_to


def _build_replay_logger() -> logging.Logger:
    log = logging.getLogger("test_dedup_replay")
    log.setLevel(logging.WARNING)
    if not log.handlers:
        sh = logging.StreamHandler()
        sh.setFormatter(logging.Formatter("%(asctime)s [%(levelname)s] %(message)s", "%Y-%m-%d %H:%M:%S"))
        log.addHandler(sh)
    return log


def run_replay(
    fixture_path: Path,
    from_arg: str | None,
    to_arg: str | None,
    restart_every: int,
) -> int:
    if not fixture_path.exists():
        print(f"[LOI] Không tìm thấy tệp fixture: {fixture_path}")
        return 1

    data = json.loads(fixture_path.read_text(encoding="utf-8-sig"))
    dt_from, dt_to = _infer_window(data, from_arg, to_arg)
    if dt_to < dt_from:
        print(f"[LOI] Khoảng thời gian không hợp lệ: {_fmt_ts(dt_from)} -> {_fmt_ts(dt_to)}")
        return 1

    db = FakeDb(data.get("param_changes") or [], data.get("shots") or {})
    cfg = {
        "worker": {
            "param_burst_gap_min": 5,
            "param_burst_threshold": 4,
            "param_run_shots_15": 3,
            "cond_stable_shots": 20,
            "param_diff_lookback_h": 24,
        }
    }
    log = _build_replay_logger()
    watcher = AgentWatcher(db, cfg, log, mem=None)

    cur_now = dt_from
    step = 0
    while cur_now <= dt_to:
        if restart_every > 0 and step > 0 and step % restart_every == 0:
            watcher = AgentWatcher(db, cfg, log, mem=None)
        db.now = cur_now
        watcher._scan_param_churn(cur_now)
        cur_now += timedelta(minutes=15)
        step += 1

    pdiff_alerts = [
        ob for ob in db.outbox if ob["Kind"] == "ALERT" and str(ob["DedupKey"]).startswith("PARAM_DIFF|")
    ]

    print(f"Replay từ {_fmt_ts(dt_from)} đến {_fmt_ts(dt_to)} ({step} lượt, restart_every={restart_every}):")
    print(f"{'Máy':<10} | {'Thời điểm báo':<19} | {'DedupKey':<28} | {'Khoảng đợt'}")
    print("-" * 96)
    for ob in pdiff_alerts:
        ep_f = ob.get("ep_first")
        ep_l = ob.get("ep_last")
        rng = f"{_fmt_ts(ep_f)} .. {_fmt_ts(ep_l)}" if ep_f and ep_l else "-"
        print(f"{ob['MachineCode']:<10} | {_fmt_ts(ob['CreatedAt']):<19} | {ob['DedupKey']:<28} | {rng}")

    by_mc: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for ob in pdiff_alerts:
        by_mc[ob["MachineCode"]].append(ob)

    errors: list[str] = []
    for mc, items in sorted(by_mc.items()):
        items.sort(key=lambda x: x["CreatedAt"])
        for i in range(1, len(items)):
            prev_ob = items[i - 1]
            curr_ob = items[i]
            if curr_ob["ep_first"] is None or prev_ob["ep_last"] is None:
                errors.append(f"Máy {mc}: thiếu ep_first/ep_last ở outbox #{curr_ob['OutboxId']}")
                continue
            if curr_ob["ep_first"] <= prev_ob["CreatedAt"]:
                errors.append(
                    f"Máy {mc}: ep_first ({_fmt_ts(curr_ob['ep_first'])}) <= "
                    f"thời điểm tạo cảnh báo trước ({_fmt_ts(prev_ob['CreatedAt'])})"
                )

        by_ep = sorted(
            [x for x in items if x["ep_first"] is not None and x["ep_last"] is not None],
            key=lambda x: (x["ep_first"], x["ep_last"]),
        )
        for i in range(1, len(by_ep)):
            if by_ep[i]["ep_first"] <= by_ep[i - 1]["ep_last"]:
                errors.append(
                    f"Máy {mc}: hai đợt chồng nhau "
                    f"[{_fmt_ts(by_ep[i - 1]['ep_first'])}..{_fmt_ts(by_ep[i - 1]['ep_last'])}] và "
                    f"[{_fmt_ts(by_ep[i]['ep_first'])}..{_fmt_ts(by_ep[i]['ep_last'])}]"
                )

    if errors:
        for err in errors:
            print(f"[LOI] {err}")
        return 1

    print(f"[OK] Không phát hiện cảnh báo lặp/chồng đợt ({len(pdiff_alerts)} cảnh báo trên {len(by_mc)} máy).")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="Phát lại dữ liệu thật kiểm tra chống cảnh báo lặp PARAM_DIFF.")
    ap.add_argument("--export", default="", help="Đường dẫn tệp JSON đầu ra khi xuất dữ liệu từ DB")
    ap.add_argument("--config", default=r"C:\InjectionMES\MesAgent\config.json", help="Đường dẫn config.json (chế độ --export)")
    ap.add_argument("--fixture", default=str(DEFAULT_FIXTURE), help="Đường dẫn fixture JSON (chế độ replay)")
    ap.add_argument("--from", dest="dt_from", default=None, help="Mốc bắt đầu (YYYY-MM-DD HH:MM)")
    ap.add_argument("--to", dest="dt_to", default=None, help="Mốc kết thúc (YYYY-MM-DD HH:MM)")
    ap.add_argument("--machines", default="", help="Danh sách mã máy cách nhau bằng dấu phẩy")
    ap.add_argument("--restart-every", type=int, default=0, help="Tạo lại AgentWatcher mỗi N lượt quét (0 = không tạo lại)")
    args = ap.parse_args()

    if args.export:
        if not args.dt_from or not args.dt_to:
            print("[LOI] Chế độ --export yêu cầu đủ --from và --to.")
            return 1
        machines = [m.strip() for m in args.machines.split(",") if m.strip()]
        export_fixture(
            out_path=Path(args.export),
            cfg_path=Path(args.config),
            dt_from=_must_parse_ts(args.dt_from),
            dt_to=_must_parse_ts(args.dt_to),
            machines=machines,
        )
        return 0

    return run_replay(
        fixture_path=Path(args.fixture),
        from_arg=args.dt_from,
        to_arg=args.dt_to,
        restart_every=max(0, int(args.restart_every)),
    )


if __name__ == "__main__":
    sys.exit(main())
