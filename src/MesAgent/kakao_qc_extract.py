# -*- coding: utf-8 -*-
r"""
kakao_qc_extract.py - Trich xuat file xuat chat KakaoTalk (Ctrl+S) cua nhom QC
thanh du lieu co cau truc cho AI Agent MES.

Chi dung thu vien chuan Python 3.8+ (khong can pip install).

Cach dung:
  python kakao_qc_extract.py <file_kakao.txt> [--out THU_MUC] [--date YYYY-MM-DD | --days N | --all]

  --date 2026-12-07   chi xuat 1 ngay
  --days 2            xuat N ngay gan nhat co du lieu (mac dinh 2: hom qua + hom nay)
  --day-start HH:MM   gio bat dau "ngay san xuat" (mac dinh 08:00): ngay 12-08 = 08:00 12-08 -> 07:59 12-09,
                      nen ca dem truoc/sau 0h nam chung 1 ngay. Dat 00:00 de chia theo lich nhu cu.
  --all               xuat toan bo lich su
  --photo-dir DIR     thu muc anh KakaoTalk da luu (ten KakaoTalk_YYYYMMDD_HHMMSSmmm[_NN].jpg)
                      -> gan anh vao tung bao cao theo gio gui
  --photo-offset N    lech gio (phut) giua ten file anh va gio trong chat; mac dinh: tu do
  --no-copy-photos    khong chep anh, chi ghi duong dan goc
  --flat              xuat phang: THU_MUC\daily\YYYY-MM-DD.json/.md, THU_MUC\daily\images\YYYY-MM-DD\,
                      THU_MUC\reports.csv, THU_MUC\messages.csv

Dau ra (trong THU_MUC, vi du E:\KakaoQC):
  2026-12-07\QC_2026-12-07.json  -> dua cho AI Agent: bao cao loi + chat + thong ke + duong dan anh
  2026-12-07\QC_2026-12-07.md    -> ban tom tat de doc / dua vao prompt
  2026-12-07\images\            -> anh cua ngay do (khi co --photo-dir)
  _data\reports.csv              -> toan bo bao cao loi (Excel / import SQL Server)
  _data\messages.csv             -> toan bo tin nhan
"""
# Ban goc do anh Son cung cap 09/12/2026; MES Agent worker goi file nay (khong sua logic).
import argparse
import csv
import json
import os
import re
import sys
import unicodedata
from collections import Counter, defaultdict
from datetime import datetime, timedelta

# ---------------------------------------------------------------- regex
RE_DATE_HDR = re.compile(r"^-{5,}\s*\w+,\s*(\w+ \d{1,2}, \d{4})\s*-{5,}\s*$")
RE_MSG = re.compile(r"^\[(?P<sender>[^\]]*)\] \[(?P<time>\d{1,2}:\d{2} (?:AM|PM))\] ?(?P<text>.*)$")
RE_PHOTO = re.compile(r"^(?:(\d+) photos|Photo)\s*$", re.I)
RE_VIDEO = re.compile(r"^(?:(\d+) videos|Video)\s*$", re.I)
RE_FILE = re.compile(r"^File: (.+)$")
RE_NUM = re.compile(r"(\d+(?:[.,]\d+)?)")
RE_RATIO = re.compile(r"(\d+)\s*/\s*(\d+)")
RE_MACHINE = re.compile(r"\b([AB])\s*-?\s*(\d{1,2})\b", re.I)

DAY_START = timedelta(hours=8)  # gio bat dau ngay san xuat (doi bang --day-start)
PHOTO_WINDOW_MIN = 5  # anh gui trong 5 phut sau bao cao, cung nguoi gui -> gan vao bao cao


def strip_accents(s):
    s = unicodedata.normalize("NFD", s)
    s = "".join(c for c in s if unicodedata.category(c) != "Mn")
    return s.replace("đ", "d").replace("Đ", "D")


def norm_key(s):
    return re.sub(r"[^a-z0-9]", "", strip_accents(s).lower())


def clean(v):
    return re.sub(r"\s+", " ", v or "").strip(" .,:;-")


# ---------------------------------------------------------------- doc file
def read_messages(path):
    """Tra ve list message: {id, date, dt, sender, text, kind, n_media, file}"""
    with open(path, encoding="utf-8-sig", errors="replace") as f:
        lines = f.read().splitlines()

    msgs, cur_date, cur = [], None, None
    for line in lines:
        m = RE_DATE_HDR.match(line)
        if m:
            cur_date = datetime.strptime(m.group(1), "%B %d, %Y").date()
            cur = None
            continue
        m = RE_MSG.match(line)
        if m and cur_date:
            t = datetime.strptime(m.group("time"), "%I:%M %p").time()
            cur = {
                "date": cur_date.isoformat(),
                "dt": datetime.combine(cur_date, t),
                "sender": m.group("sender").strip(),
                "lines": [m.group("text")],
            }
            msgs.append(cur)
        elif cur is not None:
            if line.strip() == "The message has been deleted.":
                continue  # tin da thu hoi: bo qua, khong noi vao tin truoc
            cur["lines"].append(line)

    for i, m in enumerate(msgs):
        m["work_date"] = (m["dt"] - DAY_START).date().isoformat()
        text = "\n".join(m.pop("lines")).strip()
        m["text"] = text
        m["kind"], m["n_media"], m["file"] = "text", 0, ""
        if RE_PHOTO.match(text):
            g = RE_PHOTO.match(text).group(1)
            m["kind"], m["n_media"] = "photo", int(g) if g else 1
        elif RE_VIDEO.match(text):
            g = RE_VIDEO.match(text).group(1)
            m["kind"], m["n_media"] = "video", int(g) if g else 1
        elif RE_FILE.match(text):
            m["kind"], m["file"] = "file", RE_FILE.match(text).group(1)
        elif text in ("Emoticon", "The message has been deleted."):
            m["kind"] = "other"
        # id on dinh de chong trung khi xuat lai nhieu lan
        m["id"] = "%s_%s_%04d" % (m["dt"].strftime("%Y%m%d%H%M"), norm_key(m["sender"])[:12] or "x",
                                   sum(1 for x in msgs[max(0, i - 50):i]
                                       if x["dt"] == m["dt"] and x["sender"] == m["sender"]))
    return msgs


# ---------------------------------------------------------------- parse bao cao
# key chuan hoa (khong dau) -> ten truong
PQC_FIELDS = [
    ("maydap", "machine"), ("may", "machine"), ("model", "model"), ("item", "item"),
    ("cavti", "cavity"), ("cavity", "cavity"), ("noidungphatsinh", "defect"), ("noidungsinh", "defect"),
    ("timephatsinh", "shift"), ("cvtcheck", "qty_check"), ("ok", "qty_ok"), ("ng", "qty_ng"),
    ("yeucau", "request"),
]


def to_int(v):
    m = RE_NUM.search(v or "")
    if not m:
        return None
    try:
        return int(float(m.group(1).replace(",", ".")))
    except ValueError:
        return None


def norm_machine(v):
    m = RE_MACHINE.search(v or "")
    return ("%s%d" % (m.group(1).upper(), int(m.group(2)))) if m else clean(v).upper()


def parse_pqc_3d(text):
    head = strip_accents(text[:200]).upper()
    if "KIEM TRA LOI PHAT SINH" not in head:
        return None
    rtype = "3D" if re.search(r"\b(P?3D\w*|3E)\b", head.split("KIEM TRA")[0][-30:]) or "_3D" in head else "PQC"
    rec = {"report_type": rtype}
    last = None
    for line in text.splitlines():
        s = line.strip()
        if not s.startswith("-") and ":" not in s and ";" not in s:
            if last and s:  # dong noi tiep cua truong truoc
                rec[last] = clean(rec[last] + " " + s)
            continue
        s = s.lstrip("-").strip()
        kv = re.split(r"[:：;]", s, maxsplit=1)
        if len(kv) != 2:
            continue
        k = norm_key(kv[0])
        for prefix, field in PQC_FIELDS:
            if k == prefix:
                rec[field] = clean(kv[1])
                last = field
                break
    if "machine" not in rec and "defect" not in rec:
        return None
    rec["machine"] = norm_machine(rec.get("machine", ""))
    rec["model"] = clean(rec.get("model", "")).upper()
    if clean(rec.get("cavity", "")).strip("# ") == "":
        rec["cavity"] = ""
    rec["shift"] = re.sub(r"[^A-C]", "", (rec.get("shift") or "").upper())[:2]
    for q in ("qty_check", "qty_ok", "qty_ng"):
        rec[q] = to_int(rec.get(q))
    return rec


OQC_FIELDS = [("model", "model"), ("item", "item"), ("tenloi", "f1"), ("tile", "f2"),
              ("lotsize", "lot_size"), ("quytrachnhiem", "responsible"), ("phuongandoipho", "request")]


def parse_oqc(text):
    if "▪" not in text or "model" not in text.lower():
        return None
    rec = {"report_type": "OQC"}
    for line in text.splitlines():
        if "▪" not in line or ":" not in line:
            continue
        k, v = line.split("▪", 1)[1].split(":", 1)
        k = norm_key(k)
        for key, field in OQC_FIELDS:
            if k.endswith(key) or key in k:
                rec[field] = clean(v)
                break
    # nguoi gui hay dao "Ten loi" va "Ti le" -> truong nao co dang a/b la ti le
    f1, f2 = rec.pop("f1", ""), rec.pop("f2", "")
    if RE_RATIO.search(f1) and not RE_RATIO.search(f2):
        f1, f2 = f2, f1
    rec["defect"], ratio = f1, RE_RATIO.search(f2)
    if ratio:
        rec["qty_ng"], rec["qty_check"] = int(ratio.group(1)), int(ratio.group(2))
    rec["model"] = clean(rec.get("model", "")).upper()
    item = rec.get("item", "")
    cav = re.search(r"#\s*[\d\-,\s]+", item)
    rec["cavity"] = clean(cav.group(0)) if cav else ""
    rec["item"] = clean(item[:cav.start()] if cav else item)
    rec["machine"], rec["shift"] = "", ""
    return rec


def extract_reports(msgs):
    reports = []
    for i, m in enumerate(msgs):
        if m["kind"] != "text":
            continue
        rec = parse_pqc_3d(m["text"]) or parse_oqc(m["text"])
        if not rec:
            continue
        # dem anh do chinh nguoi bao cao gui ngay sau do
        photos, photo_msgs = 0, []
        for n in msgs[i + 1:i + 8]:
            if n["dt"] - m["dt"] > timedelta(minutes=PHOTO_WINDOW_MIN):
                break
            if n["sender"] == m["sender"]:
                if n["kind"] == "photo":
                    photos += n["n_media"]
                    photo_msgs.append(n["id"])
                elif n["kind"] == "text" and (parse_pqc_3d(n["text"]) or parse_oqc(n["text"])):
                    break
        qc, ng = rec.get("qty_check"), rec.get("qty_ng")
        rec.update({
            "msg_id": m["id"], "date": m["date"], "work_date": m["work_date"], "time": m["dt"].strftime("%H:%M"),
            "reporter": m["sender"], "photos": photos, "photo_msgs": photo_msgs, "photo_files": [],
            "ng_rate_pct": round(ng * 100.0 / qc, 1) if qc and ng is not None and qc >= ng else None,
            "raw": m["text"],
        })
        reports.append(rec)
    return reports



# ---------------------------------------------------------------- anh
RE_PHOTO_FILE = re.compile(r"^KakaoTalk_(\d{8})_(\d{9})(?:_(\d{2}))?\.(jpe?g|png|gif|webp|heic|mp4)$", re.I)


def scan_photos(photo_dir):
    """Gom anh theo lan gui: {base: {"dt": datetime, "files": [path,...]}}"""
    groups = {}
    for root, _, files in os.walk(photo_dir):
        for fn in files:
            m = RE_PHOTO_FILE.match(fn)
            if not m:
                continue
            try:
                dt = datetime.strptime(m.group(1) + m.group(2), "%Y%m%d%H%M%S%f")
            except ValueError:
                continue
            base = m.group(1) + "_" + m.group(2)
            g = groups.setdefault(base, {"dt": dt, "files": []})
            g["files"].append(os.path.join(root, fn))
    for g in groups.values():
        g["files"].sort()
    return groups


def _match(msgs, groups, offset_min):
    """Ghep tin 'Photo / N photos' voi nhom anh. Tra ve {msg_id: [files]} va so lan khop dung so luong."""
    by_min = defaultdict(list)
    for base, g in groups.items():
        t = g["dt"] + timedelta(minutes=offset_min)
        by_min[t.replace(second=0, microsecond=0)].append(base)
    used, result, exact = set(), {}, 0
    for m in msgs:
        if m["kind"] != "photo":
            continue
        cands = []
        for d in (0, 1, -1):  # cung phut, lech 1 phut
            for base in by_min.get(m["dt"] + timedelta(minutes=d), []):
                if base not in used:
                    cands.append((abs(len(groups[base]["files"]) - m["n_media"]), abs(d), base))
        if not cands:
            continue
        cands.sort()
        diff, _, base = cands[0]
        used.add(base)
        result[m["id"]] = groups[base]["files"]
        if diff == 0:
            exact += 1
    return result, exact


def match_photos(msgs, groups, offset=None):
    if not groups:
        return {}, 0, 0
    if offset is None:  # thu lech tu -12h den +12h, buoc 30 phut, chon cach khop nhieu nhat
        best = max(range(-720, 721, 30), key=lambda o: (_match(msgs, groups, o)[1], -abs(o)))
        offset = best
    res, exact = _match(msgs, groups, offset)
    return res, exact, offset

# ---------------------------------------------------------------- xuat
REPORT_COLS = ["msg_id", "work_date", "date", "time", "report_type", "shift", "machine", "model", "item", "cavity",
               "defect", "qty_check", "qty_ok", "qty_ng", "ng_rate_pct", "request", "responsible",
               "lot_size", "reporter", "photos", "photo_files"]


def write_csv(path, rows, cols):
    with open(path, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.DictWriter(f, fieldnames=cols, extrasaction="ignore")
        w.writeheader()
        for r in rows:
            w.writerow({c: ("" if r.get(c) is None else
                            ";".join(r[c]) if isinstance(r.get(c), list) else r.get(c)) for c in cols})


def day_stats(reps):
    ng_by_machine = Counter()
    for r in reps:
        if r.get("machine"):
            ng_by_machine[r.get("machine")] += 1
    defects = Counter(clean(strip_accents(r.get("defect", "")).lower()) for r in reps if r.get("defect"))
    return {
        "reports_total": len(reps),
        "by_type": dict(Counter(r["report_type"] for r in reps)),
        "by_shift_pqc_3d": dict(Counter(r.get("shift") or "?" for r in reps if r["report_type"] != "OQC")),
        "top_machines": ng_by_machine.most_common(10),
        "top_defects_normalized": defects.most_common(10),
        "qty_ng_total": sum(r.get("qty_ng") or 0 for r in reps),
    }


def build_day(date, msgs, reports):
    reps = [r for r in reports if r["work_date"] == date]
    rep_ids = {r["msg_id"] for r in reps}
    chat = []
    for m in msgs:
        if m["work_date"] != date or m["id"] in rep_ids or m["kind"] == "other":
            continue
        c = {"time": m["dt"].strftime("%H:%M") if m["date"] == date else m["dt"].strftime("%m-%d %H:%M"),
             "sender": m["sender"],
             "text": m["text"] if m["kind"] in ("text", "file") else "[%s x%d]" % (m["kind"], m["n_media"])}
        if m.get("photo_files"):
            c["photo_files"] = m["photo_files"]
        chat.append(c)
    start = datetime.strptime(date, "%Y-%m-%d") + DAY_START
    return {
        "date": date,
        "from": start.strftime("%Y-%m-%d %H:%M"),
        "to": (start + timedelta(days=1) - timedelta(minutes=1)).strftime("%Y-%m-%d %H:%M"),
        "source": "KakaoTalk group INJECTION & QC TEAM",
        "note": "Ngay san xuat tinh tu 'from' den 'to' (xuyen qua 0h, ca dem nam chung 1 ngay). "
                "Cot 'date' cua bao cao la ngay lich that. shift = Time phat sinh trong bao cao (A/B/C).",
        "stats": day_stats(reps),
        "reports": [{k: r.get(k) for k in REPORT_COLS + ["raw"] if k != "msg_id"} for r in reps],
        "photos_note": "photo_files = duong dan anh da ghep theo gio gui; trong = chua luu anh hoac anh da het han",
        "chat": chat,
    }


def day_markdown(d):
    s = d["stats"]
    out = ["# QC Injection - %s (%s -> %s)" % (d["date"], d["from"], d["to"]), "",
           "- Tong bao cao loi: **%d** (%s)" % (s["reports_total"],
                                                 ", ".join("%s %d" % kv for kv in s["by_type"].items())),
           "- Theo ca (PQC/3D): %s" % ", ".join("%s %d" % kv for kv in sorted(s["by_shift_pqc_3d"].items())),
           "- Tong NG (PQC/OQC co so luong): %d" % s["qty_ng_total"],
           "- May bao loi nhieu nhat: %s" % ", ".join("%s (%d)" % kv for kv in s["top_machines"][:5]), "",
           "## Bao cao loi", "",
           "| Gio | Loai | Ca | May | Model | Item | Cav | Loi | Check | NG | Yeu cau | Anh |",
           "|---|---|---|---|---|---|---|---|---|---|---|---|"]
    for r in d["reports"]:
        r = dict(r, time=r["time"] if r["date"] == d["date"] else "%s %s" % (r["date"][5:], r["time"]))
        cells = [str(r.get(k) or "").replace("|", "/") for k in
                 ["time", "report_type", "shift", "machine", "model", "item", "cavity",
                  "defect", "qty_check", "qty_ng", "request"]]
        cells.append("%d/%d" % (len(r.get("photo_files") or []), r.get("photos") or 0))
        out.append("| %s |" % " | ".join(cells))
    out += ["", "## Trao doi trong nhom", ""]
    out += ["- %s **%s**: %s" % (c["time"], c["sender"], c["text"].replace("\n", " / ")) for c in d["chat"]]
    return "\n".join(out) + "\n"


def main():
    ap = argparse.ArgumentParser(description="Trich xuat chat KakaoTalk QC cho AI Agent MES")
    ap.add_argument("file")
    ap.add_argument("--out", default="kakao_qc_out")
    g = ap.add_mutually_exclusive_group()
    g.add_argument("--date")
    g.add_argument("--days", type=int, default=2)
    g.add_argument("--all", action="store_true")
    ap.add_argument("--day-start", default="08:00", help="gio bat dau ngay san xuat HH:MM (mac dinh 08:00)")
    ap.add_argument("--photo-dir")
    ap.add_argument("--photo-offset", type=int, default=None)
    ap.add_argument("--no-copy-photos", action="store_true")
    ap.add_argument("--flat", action="store_true", help="xuat tung ngay vao THU_MUC\\daily")
    a = ap.parse_args()

    global DAY_START
    try:
        hh, mm = a.day_start.split(":")
        DAY_START = timedelta(hours=int(hh), minutes=int(mm))
    except ValueError:
        sys.exit("--day-start phai co dang HH:MM, vi du 08:00")
    msgs = read_messages(a.file)
    if not msgs:
        sys.exit("Khong doc duoc tin nhan nao - kiem tra file xuat KakaoTalk (ngon ngu English).")
    reports = extract_reports(msgs)

    photo_info = ""
    if a.photo_dir:
        if not os.path.isdir(a.photo_dir):
            sys.exit("Khong thay thu muc anh: " + a.photo_dir)
        groups = scan_photos(a.photo_dir)
        matched, exact, offset = match_photos(msgs, groups, a.photo_offset)
        for m in msgs:
            if m["id"] in matched:
                m["photo_files"] = matched[m["id"]]
        for r in reports:
            for mid in r["photo_msgs"]:
                r["photo_files"] += matched.get(mid, [])
        photo_info = " | Anh: %d nhom tim thay, %d tin anh ghep duoc (%d dung so luong), lech gio %+d phut" % (
            len(groups), len(matched), exact, offset)

    msg_by_id = {m["id"]: m for m in msgs}
    all_dates = sorted({m["work_date"] for m in msgs})
    if a.date:
        dates = [a.date]
    elif a.all:
        dates = all_dates
    else:
        dates = all_dates[-a.days:]

    if a.photo_dir and not a.no_copy_photos:
        import shutil
        wanted = set(dates)
        for m in msgs:
            if m["work_date"] in wanted and m.get("photo_files"):
                dst_dir = (os.path.join(a.out, "daily", "images", m["work_date"]) if a.flat
                           else os.path.join(a.out, m["work_date"], "images"))
                os.makedirs(dst_dir, exist_ok=True)
                new = []
                for src in m["photo_files"]:
                    dst = os.path.join(dst_dir, os.path.basename(src))
                    if not os.path.exists(dst):
                        shutil.copy2(src, dst)
                    new.append(os.path.abspath(dst))
                m["photo_files"] = new
        for r in reports:
            r["photo_files"] = [f for mid in r["photo_msgs"] for m in [msg_by_id.get(mid)] if m
                                for f in m.get("photo_files", [])] if r["work_date"] in wanted else r["photo_files"]

    data_dir = a.out if a.flat else os.path.join(a.out, "_data")
    os.makedirs(data_dir, exist_ok=True)
    write_csv(os.path.join(data_dir, "reports.csv"), reports, REPORT_COLS)
    write_csv(os.path.join(data_dir, "messages.csv"),
              [dict(m, time=m["dt"].strftime("%H:%M")) for m in msgs],
              ["id", "work_date", "date", "time", "sender", "kind", "n_media", "file", "text"])

    for d in dates:
        day = build_day(d, msgs, reports)
        if a.flat:
            day_dir, base = os.path.join(a.out, "daily"), d
        else:
            day_dir, base = os.path.join(a.out, d), "QC_" + d
        os.makedirs(day_dir, exist_ok=True)
        with open(os.path.join(day_dir, base + ".json"), "w", encoding="utf-8") as f:
            json.dump(day, f, ensure_ascii=False, indent=1)
        with open(os.path.join(day_dir, base + ".md"), "w", encoding="utf-8") as f:
            f.write(day_markdown(day))

    print("Tin nhan: %d | Bao cao loi: %d (%s) | Ngay xuat: %s" % (
        len(msgs), len(reports), dict(Counter(r["report_type"] for r in reports)),
        ", ".join(dates) if len(dates) <= 5 else "%s .. %s (%d ngay)" % (dates[0], dates[-1], len(dates))) + photo_info)


if __name__ == "__main__":
    main()
