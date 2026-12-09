# -*- coding: utf-8 -*-
"""
Phân tích, lưu trữ và truy vấn lịch sử phiếu kiểm tra PQC từ file xuất KakaoTalk nhóm QC-INJ.
Quy định riêng tư: KHÔNG lưu tên người gửi hoặc tên người được @nhắc vào bất kỳ tệp nào.
"""
from __future__ import annotations

import hashlib
import json
import os
import re
import threading
import unicodedata
from collections import Counter, defaultdict
from collections.abc import Set as AbstractSet
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

_DATE_RE = re.compile(r"^-+ \w+, (\w+ \d+, \d{4}) -+$")
_MSG_RE = re.compile(r"^\[([^\]]*)\] \[(\d{1,2}:\d{2} [AP]M)\] ?(.*)$")
_MENTION_RE = re.compile(r"@[^,.;:\r\n]*")
_MACHINE_TOKEN_RE = re.compile(r"(?<![A-Z])([AB])\s*-?\s*(\d{1,2})(?!\d)|\+\s*(\d{1,2})(?!\d)")
_PREFIX_STRIP_RE = re.compile(r"^\s*DẬP\s*:?\s*", re.IGNORECASE)
_INT_RE = re.compile(r"\d+")

DEFAULT_VALID_MACHINES: frozenset[str] = frozenset(
    [*(f"A-{i:02d}" for i in range(1, 26)), *(f"B-{i:02d}" for i in range(1, 15))]
)

# Từ điển thẻ lỗi chuẩn hóa (khớp trên chuỗi bỏ dấu, ưu tiên cụm dài trước)
_DEFECT_TAG_RULES: tuple[tuple[str, tuple[str, ...], bool], ...] = (
    ("thiếu nhựa", ("thieu nhua", "thieu"), False),
    ("lồi pin", ("loi pin",), False),
    ("chấm đen", ("cham den", "di vat", "bui"), False),
    ("burr gate", ("burr gate", "bavia gate"), False),
    ("burr", ("burr", "bavia", "ba via"), False),
    ("cao gate", ("cao gate",), False),
    ("rạn gate", ("ran gate", "ran trang"), False),
    ("hở gate", ("ho gate",), False),
    ("lõm sub", ("lom sub",), False),
    ("hở sub", ("ho sub",), False),
    ("lõm", ("lom",), False),
    ("hằn", ("han",), True),
    ("lồi", ("loi",), True),
    ("cháy", ("chay",), False),
    ("gas", ("gas", "gass"), False),
    ("phồng", ("phong",), False),
    ("loang dầu", ("loang dau",), False),
    ("loang", ("loang",), False),
    ("biến dạng", ("bien dang", "cong venh", "venh"), False),
    ("vết đâm", ("vet dam",), False),
    ("xước", ("xuoc",), False),
    ("vập", ("vap",), False),
    ("lẹm", ("lem",), False),
    ("nứt", ("nut", "gay"), False),
    ("ẩm", ("am",), True),
    ("khác màu", ("khac mau", "sai mau"), False),
)
_DEFECT_PATTERNS: tuple[tuple[re.Pattern[str], str], ...] = tuple(
    (
        re.compile(rf"\b{re.escape(kw)}\b" if whole_word else re.escape(kw)),
        tag,
    )
    for kw, tag, whole_word in sorted(
        ((kw, tag, whole_word) for tag, kws, whole_word in _DEFECT_TAG_RULES for kw in kws),
        key=lambda item: -len(item[0]),
    )
)

# Thứ tự ưu tiên tiền tố dài trước để không khớp nhầm tiền tố ngắn
# (đã bỏ dấu: so khớp với _fold_text(dòng))
_FIELD_PREFIXES: tuple[tuple[str, str], ...] = (
    ("noi dung phat sinh", "defect"),
    ("noi dung", "defect"),
    ("time phat sinh", "shift"),
    ("cvt check", "check"),
    ("check", "check"),
    ("cavity", "cav"),
    ("cavti", "cav"),
    ("cav", "cav"),
    ("yeu cau", "request"),
    ("model", "model"),
    ("item", "item"),
    ("may", "machine_raw"),
    ("ng", "ng"),
)

# Cảnh báo tệp sai định dạng chỉ 1 lần / (tên, mtime, size) trong vòng đời tiến trình
_WARNED_BAD: set[tuple[str, float, int]] = set()

_CACHE_LOCK = threading.Lock()
_JSONL_CACHE: dict[str, tuple[float, int, list[dict[str, Any]]]] = {}


def _clean_mentions(text: str) -> str:
    """Xóa @nhắc tên tới dấu ,.;: hoặc hết dòng và gộp khoảng trắng."""
    if not text:
        return ""
    cleaned = _MENTION_RE.sub(" ", text)
    return " ".join(cleaned.split())


def _first_int(text: str) -> int | None:
    m = _INT_RE.search(text or "")
    return int(m.group(0)) if m else None


def get_valid_machines(mem_root: str | Path) -> set[str]:
    """Lấy tập mã máy hợp lệ = HỢP của wiki/machines/*.md và mặc định A-01..A-25, B-01..B-14 (máy chưa có wiki vẫn hợp lệ)."""
    wdir = Path(mem_root) / "wiki" / "machines"
    if wdir.exists() and wdir.is_dir():
        found = {p.stem.strip().upper() for p in wdir.glob("*.md") if p.is_file() and p.stem.strip()}
        return found | set(DEFAULT_VALID_MACHINES)
    return set(DEFAULT_VALID_MACHINES)


def normalize_machines(
    raw: str,
    valid_machines: AbstractSet[str] | None = DEFAULT_VALID_MACHINES,
) -> list[str]:
    """Chuẩn hóa trường Máy sang danh sách mã hợp lệ như ['A-08'] hoặc ['B-01', 'B-04']."""
    cleaned = _PREFIX_STRIP_RE.sub("", _clean_mentions(raw or "")).upper()
    if not cleaned:
        return []
    out: list[str] = []
    seen: set[str] = set()
    last_letter: str | None = None
    for m in _MACHINE_TOKEN_RE.finditer(cleaned):
        letter, num1, num2 = m.group(1), m.group(2), m.group(3)
        if letter and num1:
            last_letter = letter
            code = f"{letter}-{int(num1):02d}"
        elif num2 and last_letter:
            code = f"{last_letter}-{int(num2):02d}"
        else:
            continue
        if valid_machines is not None and code not in valid_machines:
            continue
        if code not in seen:
            seen.add(code)
            out.append(code)
    return out


def _fold_text(text: str) -> str:
    """Bỏ dấu tiếng Việt và chuyển chữ thường để tìm kiếm không dấu."""
    s = (text or "").replace("đ", "d").replace("Đ", "D")
    nfd = unicodedata.normalize("NFD", s)
    return "".join(ch for ch in nfd if unicodedata.category(ch) != "Mn").lower().strip()


def _extract_defect_tags(defect: str) -> list[str]:
    """Gắn danh sách thẻ lỗi chuẩn hóa (không trùng) từ mô tả lỗi gốc; không khớp trả ['khác']."""
    work = _fold_text(defect)
    if not work:
        return ["khác"]
    tags: list[str] = []
    for pat, tag in _DEFECT_PATTERNS:
        if pat.search(work):
            # Gỡ cụm đã khớp để từ ngắn hơn (vd 'loi', 'burr', 'loang') không khớp đè
            work = pat.sub(" ", work)
            if tag not in tags:
                tags.append(tag)
    return tags or ["khác"]


def _get_defect_tags(rec: dict[str, Any]) -> list[str]:
    tags = rec.get("defect_tags")
    if isinstance(tags, list) and tags:
        cleaned = [str(t) for t in tags if t]
        if cleaned:
            return cleaned
    return _extract_defect_tags(str(rec.get("defect") or ""))


def _safe_filename(name: str) -> str:
    safe = re.sub(r"[^A-Za-z0-9._-]+", "_", (name or "").strip()).strip("._-")
    if len(safe) > 60:
        safe = safe[:60].rstrip("._-")
    return safe or "UNKNOWN"


def _fmt_ddmm(date_str: str) -> str:
    if len(date_str) >= 10 and date_str[4] == "-" and date_str[7] == "-":
        return f"{date_str[8:10]}/{date_str[5:7]}"
    return date_str


def _fmt_ng_check(ng: int | None, check: int | None) -> str:
    if ng is None and check is None:
        return "-"
    ng_s = str(ng) if ng is not None else "-"
    chk_s = str(check) if check is not None else "-"
    return f"{ng_s}/{chk_s}"


def _atomic_write_text(path: Path, content: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(f".{path.name}.tmp.{os.getpid()}")
    tmp.write_text(content, encoding="utf-8", newline="\n")
    os.replace(tmp, path)


def _extract_pqc_record(
    cur_date: str,
    time_24: str,
    first_line: str,
    body_lines: list[str],
    valid_machines: AbstractSet[str] | None = DEFAULT_VALID_MACHINES,
) -> dict[str, Any] | None:
    first_line = unicodedata.normalize("NFC", first_line or "")
    body_lines = [unicodedata.normalize("NFC", x) for x in body_lines]
    fl = _fold_text(first_line)
    if "pqc" not in fl and "kiem tra loi" not in fl:
        return None
    body_text = "\n".join(body_lines)
    bt = _fold_text(body_text)
    if "noi dung" not in bt and "may" not in bt:
        return None

    fields: dict[str, str] = {
        "machine_raw": "",
        "model": "",
        "item": "",
        "cav": "",
        "defect": "",
        "shift": "",
        "check": "",
        "ng": "",
        "request": "",
    }
    for ln in body_lines:
        s = ln.lstrip(" \t-*•·").strip()
        if not s:
            continue
        for pref, key in _FIELD_PREFIXES:
            plen = len(pref)
            # Chỉ bỏ dấu phần đầu dòng: dòng có chữ Hàn phía sau vẫn nhận đúng tiền tố
            if _fold_text(s[:plen]) == pref and (len(s) == plen or s[plen] in (" ", "\t", ":")):
                val = s[plen:].lstrip(" \t:").strip()
                fields[key] = _clean_mentions(val)
                break

    machine_raw = fields["machine_raw"]
    machines = normalize_machines(machine_raw, valid_machines=valid_machines)
    model = " ".join(fields["model"].upper().split())
    if len(model) > 40:
        model = ""
    item = fields["item"]
    cav = fields["cav"]
    defect = fields["defect"]
    defect_tags = _extract_defect_tags(defect)
    shift = fields["shift"]
    check_val = _first_int(fields["check"])
    ng_val = _first_int(fields["ng"])
    request = fields["request"]

    raw_key = f"{cur_date}|{time_24}|{machine_raw}|{model}|{item}|{cav}|{defect}"
    rec_key = hashlib.sha1(raw_key.encode("utf-8")).hexdigest()[:16]
    prod_date = cur_date
    if time_24 < "08:00":
        try:
            prod_date = (datetime.strptime(cur_date, "%Y-%m-%d") - timedelta(days=1)).strftime("%Y-%m-%d")
        except ValueError:
            prod_date = cur_date
    return {
        "date": cur_date,
        "prod_date": prod_date,
        "time": time_24,
        "machines": machines,
        "machine_raw": machine_raw,
        "model": model,
        "item": item,
        "cav": cav,
        "defect": defect,
        "defect_tags": defect_tags,
        "shift": shift,
        "check": check_val,
        "ng": ng_val,
        "request": request,
        "key": rec_key,
    }


def parse_kakao(
    path: str | Path,
    valid_machines: AbstractSet[str] | None = DEFAULT_VALID_MACHINES,
    stats: dict | None = None,
) -> list[dict[str, Any]]:
    """Phân tích tệp KakaoTalk_*.txt (UTF-8) thành danh sách phiếu PQC (đã ẩn danh)."""
    p = Path(path)
    records: list[dict[str, Any]] = []
    cur_date: str | None = None
    cur_time: str | None = None
    cur_first: str = ""
    cur_body: list[str] = []
    date_lines = 0
    msg_lines = 0

    def _flush_msg() -> None:
        nonlocal cur_time, cur_first, cur_body
        if cur_date and cur_time is not None:
            rec = _extract_pqc_record(
                cur_date,
                cur_time,
                cur_first,
                cur_body,
                valid_machines=valid_machines,
            )
            if rec is not None:
                records.append(rec)
        cur_time = None
        cur_first = ""
        cur_body = []

    with p.open("r", encoding="utf-8-sig", errors="replace") as f:
        for raw_line in f:
            line = raw_line.rstrip("\r\n")
            stripped = line.strip()
            dm = _DATE_RE.match(stripped)
            if dm:
                date_lines += 1
                _flush_msg()
                try:
                    cur_date = datetime.strptime(dm.group(1), "%B %d, %Y").strftime("%Y-%m-%d")
                except ValueError:
                    cur_date = None
                continue

            mm = _MSG_RE.match(line)
            if mm:
                msg_lines += 1
                _flush_msg()
                try:
                    cur_time = datetime.strptime(mm.group(2), "%I:%M %p").strftime("%H:%M")
                except ValueError:
                    cur_time = None
                cur_first = mm.group(3)
                cur_body = []
                continue

            if cur_time is not None:
                cur_body.append(line)

    _flush_msg()
    if stats is not None:
        stats["date_lines"] = date_lines
        stats["msg_lines"] = msg_lines
        stats["records"] = len(records)
    return records


def _trim_lines_to_limit(header_lines: list[str], sections: list[list[str]], max_chars: int) -> str:
    """Ghép văn bản Markdown và rút gọn an toàn để không vượt max_chars."""
    blocks = [header_lines, *sections]
    text = "\n".join(ln for blk in blocks for ln in blk).rstrip() + "\n"
    if len(text) <= max_chars:
        return text
    # Rút dần dòng cuối ở các section phụ trước khi cắt cứng
    work = [list(blk) for blk in sections]
    while work:
        changed = False
        for blk in reversed(work):
            if len(blk) > 2:
                blk.pop()
                changed = True
                cand = "\n".join(ln for b in [header_lines, *work] for ln in b).rstrip() + "\n"
                if len(cand) <= max_chars:
                    return cand
        if not changed:
            break
    cand = "\n".join(ln for b in [header_lines, *work] for ln in b).rstrip()
    return cand[: max_chars - 1].rstrip() + "\n"


def _write_machine_summaries(
    machines_dir: Path,
    by_machine: dict[str, list[dict[str, Any]]],
    today_str: str,
    cutoff_30: str,
) -> None:
    machines_dir.mkdir(parents=True, exist_ok=True)
    written_files: set[str] = set()

    for mc, recs in sorted(by_machine.items()):
        recs_sorted = sorted(recs, key=lambda r: (r.get("date", ""), r.get("time", "")))
        recs_30 = [r for r in recs_sorted if r.get("date", "") >= cutoff_30]
        last_date = recs_sorted[-1]["date"] if recs_sorted else "-"

        header = [
            f"# QC máy {mc} — phiếu PQC nhóm QC-INJ (cập nhật {today_str})",
            f"Tổng: {len(recs_30)} phiếu (30 ngày) / {len(recs_sorted)} phiếu (toàn kỳ), phiếu cuối: {_fmt_ddmm(last_date)} ({last_date})",
        ]

        # Top 5 nhóm 30 ngày: (model, item chữ thường, thẻ lỗi)
        grp_30: dict[tuple[str, str, str], dict[str, Any]] = {}
        for r in recs_30:
            mdl = r.get("model", "") or "-"
            itm_low = " ".join((r.get("item", "") or "").lower().split()) or "-"
            cav_val = " ".join((r.get("cav", "") or "").split())
            for dtag in _get_defect_tags(r):
                gk = (mdl, itm_low, dtag)
                st = grp_30.setdefault(
                    gk,
                    {"n": 0, "ng": 0, "chk": 0, "has_ng": False, "has_chk": False, "last": "", "cavs": Counter()},
                )
                st["n"] += 1
                if r.get("ng") is not None:
                    st["ng"] += int(r["ng"])
                    st["has_ng"] = True
                if r.get("check") is not None:
                    st["chk"] += int(r["check"])
                    st["has_chk"] = True
                if r.get("date", "") > st["last"]:
                    st["last"] = r.get("date", "")
                if cav_val and cav_val != "-":
                    st["cavs"][cav_val] += 1

        top_30 = sorted(grp_30.items(), key=lambda kv: (-kv[1]["n"], -kv[1]["ng"], kv[0][2]))[:5]
        sec_30 = ["", "## 30 ngày gần nhất"]
        if top_30:
            for (mdl, itm_low, dtag), st in top_30:
                prefix = " · ".join(p for p in (mdl, itm_low) if p and p != "-")
                head = f"{prefix} · {dtag}" if prefix else dtag
                cavs = ",".join(c for c, _ in st["cavs"].most_common(4))
                cav_s = f" ({cavs})" if cavs else ""
                ng_s = str(st["ng"]) if st["has_ng"] else "-"
                chk_s = str(st["chk"]) if st["has_chk"] else "-"
                sec_30.append(f"- {head}{cav_s} ×{st['n']}, cuối {_fmt_ddmm(st['last'])}, NG {ng_s}/{chk_s}")
        else:
            sec_30.append("- Chưa có phiếu trong 30 ngày gần nhất")

        sec_recent = ["", "## 3 phiếu gần nhất"]
        for r in reversed(recs_sorted[-3:]):
            tag = " ".join(p for p in (r.get("model", ""), r.get("item", ""), r.get("cav", "")) if p) or "-"
            d_txt = (r.get("defect", "") or "-")[:45]
            sec_recent.append(f"- {_fmt_ddmm(r['date'])} {r['time']} {tag} – {d_txt} – {_fmt_ng_check(r.get('ng'), r.get('check'))}")

        # Top 5 thẻ lỗi toàn kỳ
        all_def: dict[str, dict[str, Any]] = {}
        for r in recs_sorted:
            for dtag in _get_defect_tags(r):
                st = all_def.setdefault(dtag, {"n": 0, "ng": 0})
                st["n"] += 1
                st["ng"] += int(r.get("ng") or 0)
        top_all = sorted(all_def.items(), key=lambda kv: (-kv[1]["n"], -kv[1]["ng"], kv[0]))[:5]
        sec_all = ["", "## Toàn kỳ"]
        for dtag, st in top_all:
            sec_all.append(f"- {dtag} ×{st['n']} (NG {st['ng']})")

        content = _trim_lines_to_limit(header, [sec_30, sec_recent, sec_all], 1100)
        fname = f"{_safe_filename(mc)}.md"
        _atomic_write_text(machines_dir / fname, content)
        written_files.add(fname)

    for old_md in machines_dir.glob("*.md"):
        if old_md.name not in written_files:
            old_md.unlink()


def _write_model_summaries(
    models_dir: Path,
    by_model: dict[str, list[dict[str, Any]]],
    today_str: str,
    cutoff_30: str,
) -> None:
    models_dir.mkdir(parents=True, exist_ok=True)
    written_files: set[str] = set()

    # Gộp theo tên tệp an toàn phòng trường hợp 2 tên model chỉ khác ký tự đặc biệt
    grouped_files: dict[str, list[dict[str, Any]]] = defaultdict(list)
    display_name: dict[str, str] = {}
    for mdl, recs in by_model.items():
        if not mdl or len(mdl) > 40:
            continue
        sf = _safe_filename(mdl)
        grouped_files[sf].extend(recs)
        display_name.setdefault(sf, mdl)

    for sf, recs in sorted(grouped_files.items()):
        mdl = display_name[sf]
        recs_sorted = sorted(recs, key=lambda r: (r.get("date", ""), r.get("time", "")))
        recs_30 = [r for r in recs_sorted if r.get("date", "") >= cutoff_30]
        last_date = recs_sorted[-1]["date"] if recs_sorted else "-"

        header = [
            f"# QC model {mdl} — phiếu PQC nhóm QC-INJ (cập nhật {today_str})",
            f"Tổng: {len(recs_30)} phiếu (30 ngày) / {len(recs_sorted)} phiếu (toàn kỳ), phiếu cuối: {_fmt_ddmm(last_date)} ({last_date})",
        ]

        grp: dict[tuple[str, str], dict[str, Any]] = {}
        for r in recs_sorted:
            itm_low = " ".join((r.get("item", "") or "").lower().split()) or "-"
            cav_val = " ".join((r.get("cav", "") or "").split())
            for dtag in _get_defect_tags(r):
                gk = (itm_low, dtag)
                st = grp.setdefault(gk, {"n": 0, "ng": 0, "last": "", "machines": Counter(), "cavs": Counter()})
                st["n"] += 1
                st["ng"] += int(r.get("ng") or 0)
                if r.get("date", "") > st["last"]:
                    st["last"] = r.get("date", "")
                for mc in r.get("machines", []):
                    st["machines"][mc] += 1
                if cav_val and cav_val != "-":
                    st["cavs"][cav_val] += 1

        top_grp = sorted(grp.items(), key=lambda kv: (-kv[1]["n"], -kv[1]["ng"], kv[0][1]))[:10]
        sec_top = ["", "## Top 10 nhóm (item · thẻ)"]
        for (itm_low, dtag), st in top_grp:
            cavs = ",".join(c for c, _ in st["cavs"].most_common(4))
            cav_s = f" ({cavs})" if cavs else ""
            mcs = ",".join(m for m, _ in st["machines"].most_common(4)) or "-"
            sec_top.append(f"- {itm_low} · {dtag}{cav_s} ×{st['n']} (máy {mcs}, NG {st['ng']}, cuối {_fmt_ddmm(st['last'])})")

        sec_recent = ["", "## 10 phiếu gần nhất"]
        for r in reversed(recs_sorted[-10:]):
            mcs = ",".join(r.get("machines", [])) or (r.get("machine_raw", "") or "-")
            tag = " ".join(p for p in (r.get("item", ""), r.get("cav", "")) if p) or "-"
            d_txt = (r.get("defect", "") or "-")[:50]
            sec_recent.append(f"- {_fmt_ddmm(r['date'])} {r['time']} [{mcs}] {tag} – {d_txt} – {_fmt_ng_check(r.get('ng'), r.get('check'))}")

        content = _trim_lines_to_limit(header, [sec_top, sec_recent], 3000)
        fname = f"{sf}.md"
        _atomic_write_text(models_dir / fname, content)
        written_files.add(fname)

    for old_md in models_dir.glob("*.md"):
        if old_md.name not in written_files:
            old_md.unlink()


def _write_overview(
    qc_dir: Path,
    records: list[dict[str, Any]],
    today_str: str,
    cutoff_30: str,
    valid_machines: AbstractSet[str] | None = None,
) -> None:
    recs_30 = [r for r in records if r.get("date", "") >= cutoff_30]
    min_d = records[0]["date"] if records else "-"
    max_d = records[-1]["date"] if records else "-"

    mc_all: Counter[str] = Counter()
    mc_30: Counter[str] = Counter()
    mdl_all: Counter[str] = Counter()
    mdl_30: Counter[str] = Counter()
    def_all: dict[str, dict[str, int]] = {}
    def_30: dict[str, dict[str, int]] = {}

    for r in records:
        is_30 = r.get("date", "") >= cutoff_30
        for mc in r.get("machines", []):
            if valid_machines is not None and mc not in valid_machines:
                continue
            mc_all[mc] += 1
            if is_30:
                mc_30[mc] += 1
        mdl = r.get("model", "")
        if mdl and len(mdl) <= 40:
            mdl_all[mdl] += 1
            if is_30:
                mdl_30[mdl] += 1
        for dtag in _get_defect_tags(r):
            st = def_all.setdefault(dtag, {"n": 0, "ng": 0})
            st["n"] += 1
            st["ng"] += int(r.get("ng") or 0)
            if is_30:
                st3 = def_30.setdefault(dtag, {"n": 0, "ng": 0})
                st3["n"] += 1
                st3["ng"] += int(r.get("ng") or 0)

    lines = [
        f"# Tổng hợp QC nhóm Kakao QC-INJ (cập nhật {today_str})",
        f"- Kỳ dữ liệu: {min_d} → {max_d}",
        f"- Tổng phiếu PQC: {len(recs_30)} (30 ngày gần nhất) / {len(records)} (toàn kỳ)",
        "",
        "## Top 15 máy (30 ngày / toàn kỳ)",
    ]
    for mc, cnt in mc_all.most_common(15):
        lines.append(f"- {mc}: {mc_30.get(mc, 0)} / {cnt} phiếu")

    lines.extend(["", "## Top 15 model (30 ngày / toàn kỳ)"])
    for mdl, cnt in mdl_all.most_common(15):
        lines.append(f"- {mdl}: {mdl_30.get(mdl, 0)} / {cnt} phiếu")

    lines.extend(["", "## Top 20 lỗi (30 ngày gần nhất)"])
    for dtag, st in sorted(def_30.items(), key=lambda kv: (-kv[1]["n"], -kv[1]["ng"], kv[0]))[:20]:
        lines.append(f"- {dtag}: ×{st['n']} (NG {st['ng']})")

    lines.extend(["", "## Top 20 lỗi (toàn kỳ)"])
    for dtag, st in sorted(def_all.items(), key=lambda kv: (-kv[1]["n"], -kv[1]["ng"], kv[0]))[:20]:
        lines.append(f"- {dtag}: ×{st['n']} (NG {st['ng']})")

    _atomic_write_text(qc_dir / "_TONG_HOP.md", "\n".join(lines) + "\n")


def import_files(
    mem_root: str | Path,
    inbox_dir: str | Path,
    pattern: str = "KakaoTalk_*.txt",
    force: bool = False,
    log=None,
) -> dict[str, Any]:
    """Nạp các tệp KakaoTalk mới/thay đổi từ inbox_dir vào mem_root/qc/."""
    mroot = Path(mem_root)
    idir = Path(inbox_dir)
    if not idir.exists() or not idir.is_dir():
        return {"changed": False}

    qc_dir = mroot / "qc"
    state_path = qc_dir / "state.json"
    jsonl_path = qc_dir / "pqc_records.jsonl"

    state: dict[str, list[Any]] = {}
    if state_path.exists():
        try:
            loaded = json.loads(state_path.read_text(encoding="utf-8-sig"))
            if isinstance(loaded, dict):
                state = loaded
        except Exception as exc:
            if log:
                log.warning("Lỗi đọc qc/state.json (tạo lại): %s", exc)

    matched_files = sorted(p for p in idir.glob(pattern) if p.is_file())
    to_process: list[tuple[Path, list[Any]]] = []
    for p in matched_files:
        st = p.stat()
        sig = [st.st_mtime, st.st_size]
        if force or state.get(p.name) != sig:
            to_process.append((p, sig))

    if not to_process:
        return {"changed": False}

    by_key: dict[str, dict[str, Any]] = {}
    if jsonl_path.exists():
        for ln in jsonl_path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            if not ln.strip():
                continue
            try:
                obj = json.loads(ln)
                k = obj.get("key")
                if k:
                    by_key[str(k)] = obj
            except Exception:
                continue

    valid_machines = get_valid_machines(mroot)
    new_records = 0
    bad_files: list[str] = []
    good: list[tuple[Path, list[Any]]] = []
    for p, sig in to_process:
        st: dict[str, int] = {}
        recs = parse_kakao(p, valid_machines=valid_machines, stats=st)
        if (st.get("date_lines", 0) == 0 or st.get("msg_lines", 0) == 0) and sig[1] > 1024:
            bad_files.append(p.name)
            wk = (p.name, float(sig[0]), int(sig[1]))
            if log and wk not in _WARNED_BAD:
                _WARNED_BAD.add(wk)
                log.warning(
                    "Tệp QC KakaoTalk %s không nhận dạng được định dạng (0 dòng ngày/tin nhắn) – cần xuất KakaoTalk PC ở giao diện English; chưa đánh dấu đã nạp.",
                    p.name,
                )
            continue
        good.append((p, sig))
        for rec in recs:
            k = rec["key"]
            if k not in by_key:
                new_records += 1
            by_key[k] = rec

    if not good:
        return {"changed": False, "bad_files": bad_files}
    to_process = good

    all_records = sorted(
        by_key.values(),
        key=lambda r: (r.get("date", ""), r.get("time", ""), r.get("key", "")),
    )

    jsonl_content = "".join(json.dumps(r, ensure_ascii=False) + "\n" for r in all_records)
    _atomic_write_text(jsonl_path, jsonl_content)

    today = datetime.now().date()
    today_str = today.strftime("%Y-%m-%d")
    cutoff_30 = (today - timedelta(days=30)).strftime("%Y-%m-%d")

    by_machine: dict[str, list[dict[str, Any]]] = defaultdict(list)
    by_model: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for r in all_records:
        for mc in r.get("machines", []):
            if mc in valid_machines:
                by_machine[mc].append(r)
        mdl = r.get("model", "")
        if mdl and len(mdl) <= 40:
            by_model[mdl].append(r)

    _write_machine_summaries(qc_dir / "machines", by_machine, today_str, cutoff_30)
    _write_model_summaries(qc_dir / "models", by_model, today_str, cutoff_30)
    _write_overview(qc_dir, all_records, today_str, cutoff_30, valid_machines=valid_machines)

    # Ghi state.json sau cùng khi jsonl và toàn bộ tệp tóm tắt đã ghi xong
    for p, sig in to_process:
        state[p.name] = sig
    _atomic_write_text(state_path, json.dumps(state, ensure_ascii=False, indent=2) + "\n")

    return {
        "changed": True,
        "files": len(to_process),
        "new_records": new_records,
        "total": len(all_records),
        "bad_files": bad_files,
    }


def _load_records_cached(jsonl_path: Path) -> list[dict[str, Any]]:
    st = jsonl_path.stat()
    cache_key = str(jsonl_path.resolve())
    with _CACHE_LOCK:
        cached = _JSONL_CACHE.get(cache_key)
        if cached and cached[0] == st.st_mtime and cached[1] == st.st_size:
            return cached[2]

    records: list[dict[str, Any]] = []
    with jsonl_path.open("r", encoding="utf-8-sig", errors="replace") as f:
        for ln in f:
            if not ln.strip():
                continue
            try:
                obj = json.loads(ln)
                if isinstance(obj, dict):
                    records.append(obj)
            except Exception:
                continue

    with _CACHE_LOCK:
        _JSONL_CACHE[cache_key] = (st.st_mtime, st.st_size, records)
    return records


def query(
    mem_root: str | Path,
    machine_code: str | None = None,
    model: str | None = None,
    item: str | None = None,
    defect: str | None = None,
    days: int = 90,
    limit: int = 30,
) -> dict[str, Any]:
    """Tra cứu lịch sử phiếu PQC đã nạp theo máy, model, item, lỗi và số ngày."""
    jsonl_path = Path(mem_root) / "qc" / "pqc_records.jsonl"
    if not jsonl_path.exists():
        return {"count": 0, "note": "Chưa import log QC"}

    records = _load_records_cached(jsonl_path)
    if not records:
        return {"count": 0, "note": "Chưa import log QC"}

    days_val = max(1, min(400, int(days if days is not None else 90)))
    limit_val = max(1, min(80, int(limit if limit is not None else 30)))

    to_date = datetime.now().date()
    from_date = to_date - timedelta(days=days_val)
    from_str = from_date.strftime("%Y-%m-%d")
    to_str = to_date.strftime("%Y-%m-%d")

    valid_machines = get_valid_machines(mem_root)
    mc_targets: set[str] = set()
    if machine_code and str(machine_code).strip():
        mc_str = str(machine_code).strip()
        mc_targets = set(normalize_machines(mc_str, valid_machines=valid_machines))
        if not mc_targets:
            return {"count": 0, "note": f"Mã máy '{mc_str}' không hợp lệ"}

    mdl_needle = _fold_text(model) if model else ""
    itm_needle = _fold_text(item) if item else ""
    def_needle = _fold_text(defect) if defect else ""

    matched: list[tuple[dict[str, Any], list[str]]] = []
    for r in records:
        d = r.get("date", "")
        if d < from_str or d > to_str:
            continue
        if mc_targets:
            if not any(m in valid_machines and m in mc_targets for m in r.get("machines", [])):
                continue
        if mdl_needle and mdl_needle not in _fold_text(r.get("model", "")):
            continue
        if itm_needle and itm_needle not in _fold_text(r.get("item", "")):
            continue
        tags = _get_defect_tags(r)
        if def_needle:
            if def_needle not in _fold_text(r.get("defect", "")) and not any(def_needle in _fold_text(t) for t in tags):
                continue
        matched.append((r, tags))

    def_stats: dict[str, dict[str, Any]] = {}
    for r, tags in matched:
        for dtag in tags:
            st = def_stats.setdefault(dtag, {"n": 0, "ng": 0, "last": ""})
            st["n"] += 1
            st["ng"] += int(r.get("ng") or 0)
            if r.get("date", "") > st["last"]:
                st["last"] = r.get("date", "")

    top_defects = [
        {"defect": d, "n": st["n"], "ng": st["ng"], "last": st["last"]}
        for d, st in sorted(def_stats.items(), key=lambda kv: (-kv[1]["n"], -kv[1]["ng"], kv[0]))[:10]
    ]

    rows = []
    for r, tags in reversed(matched[-limit_val:]):
        row = {k: v for k, v in r.items() if k != "key"}
        row["defect_tags"] = tags
        rows.append(row)

    return {
        "count": len(matched),
        "period": [from_str, to_str],
        "top_defects": top_defects,
        "rows": rows,
    }
