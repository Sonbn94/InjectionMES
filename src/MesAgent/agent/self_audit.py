# -*- coding: utf-8 -*-
"""
Module tự kiểm (0 token LLM) cho Always-on MES Agent:
1. DUP_ALERT: phát hiện cảnh báo trùng trong AgentOutbox (12h).
2. LOG_ERROR: phát hiện lỗi/cảnh báo lặp trong log Agent/Dreaming/Collector/Web (lặp nhanh 60 phút, lặp chậm 6 giờ, lỗi quyền/schema SQL).
3. STUCK_EVENT: phát hiện sự kiện kẹt PENDING/PROCESSING > 30 phút trong AgentEventInbox.
Hồ sơ đã sửa (DoneAt) chỉ mở lại khi có bằng chứng phát sinh sau DoneAt.
Mọi dòng log sinh ra bởi module này đều mang tiền tố [TuKiem] để chống tự lặp.
"""
from __future__ import annotations

import logging
import os
import re
from collections import defaultdict
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

_RE_DATE_ISO = re.compile(r"\d{4}-\d{2}-\d{2}")
_RE_DATE_DMY = re.compile(r"\d{1,2}/\d{1,2}(?:/\d{2,4})?")
_RE_TIME_HM = re.compile(r"\d{1,2}:\d{2}(?::\d{2})?")
_RE_SHOTS = re.compile(r"\d+\s*shot\b", re.IGNORECASE)
_RE_WS = re.compile(r"\s+")
_RE_PREFIX_SEP = re.compile(r"[|:]")
_RE_LOG_LINE = re.compile(r"^\ufeff?(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})(?:\.\d+)?\s+(?:\[([A-Z]+)\]\s*)?(.*)$")
_RE_QUOTED = re.compile(r"'[^']*'|\"[^\"]*\"")
_RE_NUM = re.compile(r"\d+")
_RE_TB_FRAME = re.compile(r'File\s+"([^"]+)",\s+line\s+(\d+),\s+in\s+(\S+)')
_RE_CS_FRAME = re.compile(r"\bat\s+([\w\.<>`]+)\(.*?\)\s+in\s+(.+?):line\s+(\d+)")
_RE_WEB_ERR = re.compile(r"\blỗi\b|exception|thất bại|failed", re.IGNORECASE)
_RE_SQL_CONFIG_ERR = re.compile(
    r"permission was denied|\(229\)|\(208\)|\(207\)|Invalid object name|Invalid column name|Could not find stored procedure",
    re.IGNORECASE,
)

_LEVEL_MAP = {"WARN": "WARNING", "FATAL": "CRITICAL"}
_SRC_LABEL = {"AGENT": "Agent", "DREAMING": "Dreaming", "COLLECTOR": "Collector", "WEB": "Web"}

_MAX_LOG_BYTES = 5 * 1024 * 1024
_LOG_SLOW_WINDOW_MIN = 360
_LOG_SLOW_MIN_HITS = 3


def _parse_ts(val: Any) -> datetime | None:
    if isinstance(val, datetime):
        return val.replace(tzinfo=None) if val.tzinfo else val
    if not val:
        return None
    s = str(val).strip().replace("T", " ")
    for sub in (s, s[:19]):
        try:
            return datetime.fromisoformat(sub)
        except ValueError:
            pass
    return None


def _normalize_alert_content(title: str, body_md: str) -> str:
    text = f"{title}\n{body_md}"
    text = _RE_DATE_ISO.sub(" ", text)
    text = _RE_DATE_DMY.sub(" ", text)
    text = _RE_TIME_HM.sub(" ", text)
    text = _RE_SHOTS.sub(" ", text)
    return _RE_WS.sub(" ", text).strip().lower()


def _normalize_log_message(msg: str) -> str:
    s = _RE_QUOTED.sub("'…'", msg)
    s = _RE_NUM.sub("#", s)
    s = _RE_WS.sub(" ", s).strip()
    return s[:150]


def _extract_dedup_prefix(dedup_key: str) -> str:
    dk = (dedup_key or "").strip()
    if not dk:
        return ""
    return _RE_PREFIX_SEP.split(dk, maxsplit=1)[0].strip()


class SelfAuditor:
    def __init__(
        self,
        db: Any,
        cfg_worker: dict[str, Any],
        log: logging.Logger,
        log_dir: Path | None = None,
    ):
        self.db = db
        self.cfg = cfg_worker
        self.log = log
        self.log_dir = Path(log_dir) if log_dir else None
        self._done_at_cache: dict[str, datetime | None] = {}

    def run(self, now: datetime | None = None) -> int:
        cur_now = now or datetime.now()
        self._done_at_cache.clear()
        new_issues = 0
        for rule_name, fn in (
            ("DUP_ALERT", self._check_dup_alert),
            ("LOG_ERROR", self._check_log_error),
            ("STUCK_EVENT", self._check_stuck_event),
        ):
            try:
                new_issues += fn(cur_now)
            except Exception as exc:
                self.log.warning("[TuKiem] Lỗi khi chạy luật %s: %s", rule_name, exc)
        return new_issues

    def _done_at(self, sig: str) -> datetime | None:
        if sig in self._done_at_cache:
            return self._done_at_cache[sig]
        try:
            val = self.db.get_self_issue_done_at(sig)
        except Exception as exc:
            self.log.warning("[TuKiem] Lỗi tra DoneAt cho %s: %s", sig, exc)
            val = None
        if isinstance(val, datetime) and val.tzinfo:
            val = val.replace(tzinfo=None)
        self._done_at_cache[sig] = val
        return val

    def _report(self, signature: str, title: str, detail: str, evidence: str) -> int:
        issue_id, is_new = self.db.report_self_issue(signature, "logic", title, detail, evidence)
        if is_new:
            self.log.info("[TuKiem] Tạo hồ sơ lỗi BL-%d: %s", issue_id, title)
            return 1
        self.log.debug("[TuKiem] Cập nhật hồ sơ lỗi BL-%d (%s)", issue_id, signature)
        return 0

    def _find_code_hints(self, needle: str, limit: int = 5) -> list[str]:
        hints: list[str] = []
        if not needle:
            return hints
        agent_dir = Path(__file__).resolve().parent
        for py_path in sorted(agent_dir.glob("*.py")):
            if py_path.name == "self_audit.py":
                continue
            try:
                content = py_path.read_text(encoding="utf-8", errors="replace")
            except Exception:
                continue
            for idx, line in enumerate(content.splitlines(), 1):
                if needle in line:
                    hints.append(f"{py_path.name}:{idx}")
                    if len(hints) >= limit:
                        return hints
        return hints

    # ------------------------------------------------------------------ Luật 1: DUP_ALERT
    def _check_dup_alert(self, now: datetime) -> int:
        rows = self.db.read_query("self_audit_alerts", {"hours": 12})
        if not rows:
            return 0

        groups: dict[tuple[str, str, str], list[dict[str, Any]]] = defaultdict(list)
        for r in rows:
            prefix = _extract_dedup_prefix(str(r.get("DedupKey") or ""))
            if not prefix:
                continue
            mc = str(r.get("MachineCode") or "").strip()
            norm = _normalize_alert_content(str(r.get("Title") or ""), str(r.get("BodyMd") or ""))
            groups[(mc, prefix, norm)].append(r)

        gap_min = max(1, int(self.cfg.get("self_audit_dup_gap_min", 60)))
        gap_delta = timedelta(minutes=gap_min)
        by_prefix: dict[str, list[tuple[str, list[dict[str, Any]]]]] = defaultdict(list)
        for (mc, prefix, _norm), items in groups.items():
            if len(items) < 2:
                continue
            items.sort(
                key=lambda x: (
                    _parse_ts(x.get("CreatedAt")) or datetime.max,
                    int(x.get("OutboxId") or 0),
                )
            )
            clusters: list[list[dict[str, Any]]] = []
            cur_cluster: list[dict[str, Any]] = []
            prev_ts: datetime | None = None
            for item in items:
                ts = _parse_ts(item.get("CreatedAt"))
                if not cur_cluster:
                    cur_cluster = [item]
                elif prev_ts is not None and ts is not None and (ts - prev_ts) <= gap_delta:
                    cur_cluster.append(item)
                else:
                    clusters.append(cur_cluster)
                    cur_cluster = [item]
                prev_ts = ts
            if cur_cluster:
                clusters.append(cur_cluster)
            for cl in clusters:
                if len(cl) >= 2:
                    by_prefix[prefix].append((mc, cl))

        if not by_prefix:
            return 0

        auto_dismiss = bool(self.cfg.get("self_audit_auto_dismiss", False))
        new_cnt = 0
        for prefix, dup_groups in sorted(by_prefix.items()):
            sig = f"DUP_ALERT|{prefix}"
            done = self._done_at(sig)
            if done is not None:
                kept_groups: list[tuple[str, list[dict[str, Any]]]] = []
                for mc, cl in dup_groups:
                    kept = [
                        item for item in cl
                        if (ts := _parse_ts(item.get("CreatedAt"))) is not None and ts > done
                    ]
                    if len(kept) >= 2:
                        kept_groups.append((mc, kept))
                dup_groups = kept_groups
                if not dup_groups:
                    self.log.debug("[TuKiem] Bỏ qua %s: bằng chứng trước lúc đã sửa %s", sig, done)
                    continue

            total_alerts = sum(len(items) for _, items in dup_groups)
            machines = sorted({mc or "-" for mc, _ in dup_groups})
            dismissed_ids: list[int] = []

            if auto_dismiss:
                for mc, items in dup_groups:
                    keeper_status = str(items[0].get("Status") or "").upper()
                    if keeper_status not in ("NEW", "ACK"):
                        continue
                    for item in items[1:]:
                        if str(item.get("Status") or "").upper() == "NEW":
                            oid = int(item["OutboxId"])
                            if self.db.dismiss_outbox_duplicate(oid) > 0:
                                dismissed_ids.append(oid)
                                self.log.info(
                                    "[TuKiem] Đã tự đóng cảnh báo trùng OutboxId=%d (máy=%s, tiền tố=%s).",
                                    oid,
                                    mc or "-",
                                    prefix,
                                )

            table_lines = [
                "| Máy | OutboxId | CreatedAt | Cách trước | Status | DedupKey | Title |",
                "|---|---|---|---|---|---|---|",
            ]
            row_count = 0
            for mc, items in dup_groups:
                prev_row_ts: datetime | None = None
                for item in items:
                    if row_count >= 30:
                        break
                    cur_ts = _parse_ts(item.get("CreatedAt"))
                    if prev_row_ts is None:
                        gap_str = "gốc"
                    elif cur_ts is not None:
                        gap_str = f"+{(cur_ts - prev_row_ts).total_seconds() / 60:.1f}p"
                    else:
                        gap_str = "?"
                    prev_row_ts = cur_ts
                    ttl = str(item.get("Title") or "").replace("|", "/").replace("\n", " ")[:80]
                    dk = str(item.get("DedupKey") or "").replace("|", "/")
                    table_lines.append(
                        f"| {mc or '-'} | {item.get('OutboxId')} | {item.get('CreatedAt')} "
                        f"| {gap_str} | {item.get('Status')} | {dk} | {ttl} |"
                    )
                    row_count += 1
                if row_count >= 30:
                    break

            ev_parts = [
                f"Tiền tố khóa: `{prefix}` | Số nhóm trùng: {len(dup_groups)} | Tổng bản ghi: {total_alerts}",
                "",
                "\n".join(table_lines),
            ]
            hints = self._find_code_hints(prefix, limit=5)
            if hints:
                ev_parts.append("")
                ev_parts.append("Gợi ý vị trí code:")
                ev_parts.extend(f"- `{h}`" for h in hints)
            if auto_dismiss:
                ev_parts.append("")
                if dismissed_ids:
                    ev_parts.append(
                        "Đã tự đóng (DISMISSED) OutboxId: " + ", ".join(str(i) for i in dismissed_ids)
                    )
                else:
                    ev_parts.append("Tự đóng bật nhưng không có bản trùng mới ở trạng thái NEW.")

            title = f"Cảnh báo {prefix} bị phát trùng"
            detail = (
                f"Luật DUP_ALERT phát hiện {total_alerts} cảnh báo loại {prefix} bị phát trùng "
                f"trong {len(dup_groups)} nhóm (12h qua) trên máy: {', '.join(machines)}."
            )
            new_cnt += self._report(sig, title, detail, "\n".join(ev_parts))

        return new_cnt

    # ------------------------------------------------------------------ Luật 2: LOG_ERROR
    @staticmethod
    def _read_tail_text(path: Path) -> str:
        with path.open("rb") as f:
            f.seek(0, os.SEEK_END)
            size = f.tell()
            if size > _MAX_LOG_BYTES:
                f.seek(size - _MAX_LOG_BYTES)
                f.readline()
            else:
                f.seek(0)
            raw = f.read()
        return raw.decode("utf-8", errors="replace")

    def _check_log_error(self, now: datetime) -> int:
        base_dir = self.log_dir
        coll_dir = (
            Path(self.cfg["collector_log_dir"])
            if self.cfg.get("collector_log_dir")
            else (base_dir.parent.parent / "Collector" / "Logs" if base_dir else None)
        )
        web_dir = (
            Path(self.cfg["web_log_dir"])
            if self.cfg.get("web_log_dir")
            else (base_dir.parent.parent / "Web" / "Logs" if base_dir else None)
        )
        sources: list[tuple[str, Path | None, str]] = [
            ("AGENT", base_dir, "worker"),
            ("DREAMING", base_dir, "dreaming"),
            ("COLLECTOR", coll_dir, "collector"),
            ("WEB", web_dir, "web"),
        ]

        raw_ignore = str(self.cfg.get("self_audit_log_ignore") or "")
        ignore_terms = [t.strip().lower() for t in raw_ignore.split(",") if t.strip()]

        today = now.strftime("%Y%m%d")
        yest = (now - timedelta(days=1)).strftime("%Y%m%d")
        cutoff_fast = now - timedelta(minutes=60)
        cutoff = now - timedelta(minutes=_LOG_SLOW_WINDOW_MIN)
        entries: list[dict[str, Any]] = []

        for src, src_dir, prefix in sources:
            if src_dir is None:
                continue
            if not src_dir.exists():
                continue  # máy thử / dev không có Collector, Web: bỏ qua im lặng

            files: list[Path] = []
            if now.hour < 6:
                p_yest = src_dir / f"{prefix}_{yest}.log"
                if p_yest.exists():
                    files.append(p_yest)
            p_today = src_dir / f"{prefix}_{today}.log"
            if p_today.exists():
                files.append(p_today)

            for log_path in files:
                try:
                    text = self._read_tail_text(log_path)
                except Exception as exc:
                    self.log.warning("[TuKiem] Lỗi đọc log %s: %s", src, exc)
                    continue

                cur_entry: dict[str, Any] | None = None
                for line in text.splitlines():
                    m = _RE_LOG_LINE.match(line)
                    if m:
                        if cur_entry is not None:
                            entries.append(cur_entry)
                            cur_entry = None
                        ts = _parse_ts(m.group(1))
                        raw_lvl = m.group(2)
                        msg = m.group(3)
                        if raw_lvl:
                            lvl_up = raw_lvl.upper()
                            level = _LEVEL_MAP.get(lvl_up, lvl_up)
                        elif src == "WEB" and _RE_WEB_ERR.search(msg):
                            level = "ERROR"
                        else:
                            level = ""
                        msg_low = msg.lower()
                        if (
                            ts is not None
                            and ts >= cutoff
                            and level in ("WARNING", "ERROR", "CRITICAL")
                            and ("[TuKiem]" not in line or line.split("[TuKiem]", 1)[1].lstrip().startswith("Lỗi"))
                            and not (ignore_terms and any(term in msg_low for term in ignore_terms))
                        ):
                            cur_entry = {
                                "src": src,
                                "file": str(log_path),
                                "ts": ts,
                                "level": level,
                                "msg": msg,
                                "raw_line": line.lstrip("\ufeff"),
                                "tb_lines": [],
                            }
                    else:
                        if cur_entry is not None:
                            cur_entry["tb_lines"].append(line)
                if cur_entry is not None:
                    entries.append(cur_entry)

        if not entries:
            return 0

        grouped: dict[tuple[str, str, str], list[dict[str, Any]]] = defaultdict(list)
        for ent in entries:
            norm = _normalize_log_message(ent["msg"])
            if not norm:
                continue
            grouped[(ent["src"], ent["level"], norm)].append(ent)

        repeat_thresh = max(2, int(self.cfg.get("self_audit_log_repeat", 5)))

        def _classify(subset: list[dict[str, Any]]) -> tuple[str, int, int, datetime, datetime] | None:
            if not subset:
                return None
            n360 = len(subset)
            n60 = sum(1 for x in subset if x["ts"] >= cutoff_fast)
            first_ts = min(x["ts"] for x in subset)
            last_ts = max(x["ts"] for x in subset)
            is_sql_err = any(
                _RE_SQL_CONFIG_ERR.search(x["msg"]) or any(_RE_SQL_CONFIG_ERR.search(tb) for tb in x["tb_lines"])
                for x in subset
            )
            if is_sql_err and n360 >= 2:
                return ("loi_quyen_schema_sql", n60, n360, first_ts, last_ts)
            if n60 >= repeat_thresh:
                return ("lap_nhanh", n60, n360, first_ts, last_ts)
            if n360 >= _LOG_SLOW_MIN_HITS and (last_ts - first_ts) >= timedelta(minutes=60):
                return ("lap_cham", n60, n360, first_ts, last_ts)
            return None

        new_cnt = 0
        for (src, level, norm), items in sorted(grouped.items()):
            if _classify(items) is None:
                continue
            sig = f"LOG_ERROR|{level}|{norm}"[:200] if src == "AGENT" else f"LOG_ERROR|{src}|{level}|{norm}"[:200]
            done = self._done_at(sig)
            if done is not None:
                items = [x for x in items if x["ts"] > done]
            classified = _classify(items)
            if classified is None:
                continue
            reason, n60, n360, first_ts, last_ts = classified
            samples = [x["raw_line"] for x in items[:3]]
            first_tb = next((x["tb_lines"] for x in items if x["tb_lines"]), [])
            tb_slice = first_tb[:40]

            frames: list[str] = []
            seen_frames: set[str] = set()
            for tb_line in tb_slice:
                fm = _RE_TB_FRAME.search(tb_line)
                if fm:
                    fpath, lineno, func = fm.group(1), fm.group(2), fm.group(3)
                    if "mesagent" in fpath.lower():
                        loc = f'File "{fpath}", line {lineno}, in {func}'
                        if loc not in seen_frames:
                            seen_frames.add(loc)
                            frames.append(loc)
                    continue
                cm = _RE_CS_FRAME.search(tb_line)
                if cm:
                    cs_method, cs_file, cs_line = cm.group(1), cm.group(2), cm.group(3)
                    target_low = f"{cs_method} {cs_file}".lower()
                    if "injectioncollector" in target_low or "mesweb" in target_low:
                        loc = f"{cs_method}() in {cs_file}:line {cs_line}"
                        if loc not in seen_frames:
                            seen_frames.add(loc)
                            frames.append(loc)

            file_display = ", ".join(dict.fromkeys(x["file"] for x in items))
            ev_parts = [
                f"Mức: {level} | Số lần: {len(items)} (60 phút: {n60}, 6 giờ: {n360}) | Lý do: {reason}",
                f"Nguồn: {src} – {file_display}",
                f"Lần đầu: {first_ts:%Y-%m-%d %H:%M:%S} | Lần cuối: {last_ts:%Y-%m-%d %H:%M:%S}",
                "",
                "Mẫu dòng log nguyên văn:",
                "```",
                *samples,
                "```",
            ]
            if tb_slice:
                ev_parts.extend(["", "Khối Traceback đầu tiên:", "```", *tb_slice, "```"])
            if frames:
                ev_parts.extend(["", "Vị trí trong code:"])
                ev_parts.extend(f"- `{fr}`" for fr in frames)
            if reason == "loi_quyen_schema_sql":
                ev_parts.extend(
                    [
                        "",
                        "Gợi ý: lỗi quyền/schema SQL – kiểm GRANT cho mes_agent_ro trong Database/*.sql và 99_SelfTest.sql, không sửa bằng try/except.",
                    ]
                )
            if src in ("COLLECTOR", "WEB"):
                ev_parts.extend(
                    [
                        "",
                        "Ghi chú: lỗi ngoài MesAgent – chỉ chẩn đoán, sửa code C# cần Quản trị duyệt gói riêng.",
                    ]
                )

            title = f"Lỗi lặp trong log {_SRC_LABEL[src]}: {norm[:110]}"
            window_label = "60 phút" if reason == "lap_nhanh" else "6 giờ"
            detail = (
                f"Luật LOG_ERROR phát hiện thông điệp mức {level} lặp {len(items)} lần trong {window_label} "
                f"(từ {first_ts:%H:%M:%S} đến {last_ts:%H:%M:%S})."
            )
            new_cnt += self._report(sig, title, detail, "\n".join(ev_parts))

        return new_cnt

    # ------------------------------------------------------------------ Luật 3: STUCK_EVENT
    def _check_stuck_event(self, now: datetime) -> int:
        rows = self.db.read_query("self_audit_stuck_events", {"minutes": 30})
        if not rows:
            return 0

        new_cnt = 0
        for r in rows:
            ev_type = str(r.get("EventType") or "UNKNOWN").strip()
            cnt = int(r.get("StuckCount") or 0)
            if cnt <= 0:
                continue
            oldest = str(r.get("OldestAt") or "-")
            max_id = r.get("MaxEventId")
            samples = str(r.get("SampleIds") or "-")

            sig = f"STUCK_EVENT|{ev_type}"
            title = f"Sự kiện {ev_type} kẹt chưa xử lý"
            detail = (
                f"Luật STUCK_EVENT phát hiện {cnt} sự kiện {ev_type} ở trạng thái PENDING/PROCESSING "
                f"quá 30 phút (cũ nhất lúc {oldest})."
            )
            evidence = (
                f"Loại sự kiện: `{ev_type}`\n"
                f"Số lượng kẹt: {cnt}\n"
                f"Cũ nhất: {oldest}\n"
                f"Max EventId: {max_id}\n"
                f"Id mẫu & Status (tối đa 5): {samples}"
            )
            new_cnt += self._report(sig, title, detail, evidence)

        return new_cnt
