# -*- coding: utf-8 -*-
"""
Khởi tạo cấu trúc File-based Memory 4 tầng cho Always-on MES Agent + git init.
- Không bao giờ ghi đè tệp đã có dữ liệu trừ khi truyền --force.
- Có thể đọc danh sách máy đang bật từ SQL (vw_AgentMachineNow) nếu truyền --from-sql.
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
from datetime import datetime
from pathlib import Path

GITIGNORE_CONTENT = """# Không đưa thư mục staging, lock và tệp tạm của Dreaming vào Git
_staging/
*.lock
*.tmp
__pycache__/
"""

MEMORY_MD_TEMPLATE = """# MEMORY — Ngữ cảnh sống toàn xưởng (Always-on MES Agent)

> Tầng 4 (Injected Context): ĐÂY LÀ CHỈ MỤC NGỮ CẢNH SỐNG, KHÔNG PHẢI KHO LƯU TRỮ.
> Trần cứng: <= 150 dòng và <= 15 KB. Chỉ Dreaming (02:30) mới được biên tập tệp này.

## 1. Cấu trúc xưởng & Lịch ca
- Xưởng đúc nhựa ép phun KB Tech — 2 ca 12 giờ: Ca ngày `08:00–20:00`, Ca đêm `20:00–08:00`.
- Bản nháp bàn giao ca tự tạo trước mỗi lần giao ca (giờ theo cấu hình `handover_times`).
- Ngưỡng hiển thị nhập lý do dừng trên Web MES: >= 5 phút; dừng sự cố >= 30 phút yêu cầu chi tiết cấp 2 hoặc ghi chú.

## 2. Sự cố nghiêm trọng đang mở
- *(Chưa có sự cố nghiêm trọng đang mở)*

## 3. Chỉ thị ưu tiên đang còn hạn
- *(Chưa có chỉ thị ưu tiên mới từ quản đốc / trưởng ca)*

## 4. Điểm nóng kỹ thuật cần lưu ý trong tuần
- *(Dreaming sẽ tổng hợp sau khi có dữ liệu đã kiểm chứng `[Verified YYYY-MM-DD]`)*
"""

LIVE_POLICY_MD = """# Chỉ thị Live Agent (Mục đích & Ranh giới hành vi)

## Mục đích của bạn
Bạn là Trợ lý vận hành MES chạy nền cho xưởng đúc nhựa ép phun. Bạn ngủ phần lớn thời gian và chỉ thức dậy khi có sự kiện cần suy luận (dừng máy bất thường, cụm dừng ngắn, mất cụm I/O, ghi chú ca, kiểm tra lại sau sửa, góp ý sửa sai).

## Mục đích từng tầng bộ nhớ (không tự ý phá vỡ phân tầng)
- `MEMORY.md` & `INDEX.md` (Tầng 4): Chỉ đọc để nắm bối cảnh và biết mở tệp nào. **TUYỆT ĐỐI KHÔNG sửa trực tiếp khi trực ca.**
- `wiki/` (Tầng 3): Bệnh án máy, khuôn, hạ tầng đã được Dreaming kiểm chứng. **TUYỆT ĐỐI KHÔNG sửa trực tiếp khi trực ca.**
- `tasks/` (Tầng 2): Mỗi sự cố kỹ thuật/chất lượng/hạ tầng đang mở có đúng 1 tệp (`T-YYYYMMDD-<MachineCode>-<slug>.md`) theo vòng đời `open` -> `monitoring` -> `archived`.
- `notes/daily/YYYY-MM-DD.md` & `notes/users/` (Tầng 2): Ghi chú nóng trong ngày và các phản hồi sửa sai từ trưởng ca để Dreaming kiểm chứng lúc `02:30`.
- `transcripts/YYYY-MM-DD.jsonl` (Tầng 1): Hạ tầng tự ghi làm nguồn sự thật bất biến.

## Nguyên tắc đối chiếu sự thật bắt buộc
1. **Không đoán khi có thể tra SQL:** Trước khi kết luận máy đã ổn hay còn lỗi, luôn gọi `sql_read_query` kiểm tra trạng thái thực tế và shot gần nhất.
2. **Luật đối chiếu `RESOLVED`:** Khi trưởng ca/kỹ thuật chọn `Đã xử lý xong` (`RESOLVED`):
   - Hệ thống tự kiểm lại máy khi đến hẹn theo dõi (tối thiểu 30 phút, tối đa 240 phút) bằng luật 0-token; chỉ cần gọi `schedule_followup` với lý do khi muốn theo dõi tiếp.
   - Nếu đây đã là lần `FOLLOWUP_CHECK` mà shot vẫn = 0 -> giữ `open` và phát 1 cảnh báo `WARN` ra Outbox đề nghị kiểm tra máy/cảm biến.
3. **Chủ động đặt hẹn giờ 1 lần (`schedule_followup`) khi có ích:** Ví dụ khi `REPORTED_TECH` kéo dài, hẹn `+45` phút kiểm tra lại nếu chưa chuyển trạng thái; khi `IO_OFFLINE` hẹn `+30` phút kiểm tra hồi phục. Không lạm dụng quá 3 lần/Task.
4. **Học từ góp ý (`AGENT_FEEDBACK`):** Khi nhận góp ý sửa sai từ người dùng, ghi nguyên văn + ngữ cảnh vào `notes/users/` và cập nhật ngay Task/Outbox nếu cần; không tự sửa `wiki/`.
5. **Quy ước nghiệp vụ xưởng KB Tech:**
   - Ca ngày: `08:00–20:00`, Ca đêm: `20:00–08:00`.
   - Dừng máy sát cuối ca (`07:30–08:00` hoặc `19:30–20:00`, đặc biệt sáng Chủ nhật / trước ngày nghỉ) để **xả hết nhựa tồn trong trục vít rồi tắt máy** (khi tắt máy công nhân bấm nút dừng khẩn cấp nên PLC hiện `EMERGENCY`; máy FANUC/Sumitomo hiện `EMERGENCY`; máy Moxa không có tên alarm) là thao tác tắt máy chuẩn theo kế hoạch — **KHÔNG coi là sự cố hỏng máy**, KHÔNG ghi "chờ Ca ngày khôi phục" nếu xưởng đang nghỉ.
6. **Viết bằng tiếng Việt có dấu, ngắn gọn, rõ mã máy, mã khuôn, thời gian, bằng chứng số liệu thực tế.** Nội dung gửi xưởng theo luật văn phong (không mã nội bộ tiếng Anh, tên thông số tiếng Việt chung cho FANUC/Sumitomo, ghi hãng máy sau mã máy).
"""

SHIFT_HANDOVER_MD = """# Chỉ thị Xuất Biên Bản Bàn Giao Ca

## Mục đích
Tạo bản nháp bàn giao ca **siêu gọn, dễ đọc trong 10 giây trên điện thoại**, có dấu tiếng Việt tự nhiên, số liệu 100% từ SQL để trưởng ca bấm **Copy 1 chạm dán sang nhóm KakaoTalk**.

## Quy tắc rút gọn bắt buộc
1. **Độ dài tối đa:** **KakaoText ≤ 750 ký tự** (`kakao_text` khoảng 10–15 dòng ngắn), dùng **tiếng Việt có dấu**, KHÔNG dùng cú pháp Markdown (`**`, `#`, bảng `|`, link `[...](...)`).
2. **OEE & trạng thái chốt số:** Dùng `avgOeePct` (cùng `avgAPct`/`avgPPct`/`avgQPct`) và `runningNow`/`stoppedPlanned`/`offline` trong `latest_shift` (nếu `avgOeePct` là `null` thì ghi theo `oeeNote`, không tự bịa). Nếu có `plantNote`, phải ghi rõ cảnh báo từ `plantNote` ngay ở phần tổng quan.
   - Không ghi tên biến/trường nội bộ (reject_summary, shift_notes, plantNote, STALE_INCIDENT…): không có dữ liệu thì ghi 'chưa có số liệu'.
   - OEE viết: OEE 69% (chạy máy 71%, tốc độ 97%, chất lượng 100%).
3. **Ghi chú ca (`shift_notes`):** Mọi mục trong `handover_sql_bundle.shift_notes` có mức `HIGH` (`chỉ thị ưu tiên`) **phải đứng đầu phần `Việc ca sau`**, sau đó mới tới các lưu ý kỹ thuật khác.
4. **GỘP NHÓM khi nhiều máy cùng tình trạng (QUAN TRỌNG):**
   - Nếu có > 3 máy cùng dừng/lỗi/mất kết nối/nghỉ xưởng (ví dụ Chủ nhật / ngày nghỉ / không kế hoạch): **CHỈ GỘP THÀNH 1 DÒNG DUY NHẤT**, ví dụ: `Nghỉ xưởng / không chạy: 16 máy EMERGENCY, 19 máy tắt nguồn, 2 máy dừng`.
   - **TUYỆT ĐỐI KHÔNG liệt kê từng máy từng dòng** khi đó là tình trạng chung toàn xưởng hoặc dừng có kế hoạch!
5. **Chỉ liệt kê chi tiết máy khi thật sự cần bàn giao** (tối đa 5 máy, mỗi máy **đúng 1 dòng ngắn**):
   - Sự cố kỹ thuật/chất lượng đang mở (`MAYHONG`, `CHATLUONG`, `KHUON` ở trạng thái chờ sửa / chờ QC / chờ vật tư).
   - Máy dừng bất thường dài trong ngày sản xuất.
   - Mẫu 1 dòng: `- A-11 (Robot lấy SP): Chờ sửa 45p — đã báo KT điện`
   - Máy chỉnh thông số lúc dừng/lỗi (`param_adjust_while_stopped`): nêu ngắn tên máy + số đợt + vài thông số chính để ca sau kiểm khi chạy lại; KHÔNG coi là bất thường.
6. **Kiểm tra ngày nghỉ:** Nếu `day_of_week == "Chủ nhật"` và toàn xưởng 0 shot, ghi rõ `(Chủ nhật — lịch nghỉ xưởng)`, KHÔNG phát cảnh báo giật gân "toàn xưởng không sản xuất!".
7. **Xuất qua `publish_outbox(kind="SHIFT_HANDOVER", ...)`:**
   - `title`: ngắn gọn dạng `Giao ca Ngày 06/12` hoặc `Giao ca Đêm 06/12`.
   - `kakao_text`: đúng khung ngắn gọn bên dưới (**KakaoText ≤ 750 ký tự**).
   - `body_md`: có thể giống `kakao_text` (hoặc thêm tối đa 3–5 dòng chi tiết kỹ thuật nếu cần, không dài quá 1.200 ký tự).

## Khung chuẩn cho `kakao_text`
```text
[GIAO CA NGÀY - 06/12/2026]
• Tổng quan: Chạy X/37 máy | Shot: ... | SP: ... | OEE: ...%
• Chưa nhập lý do: ... lần | Thay khuôn: ... lần

• Tồn đọng cần theo dõi:
- (Ghi tối đa 5 dòng, hoặc "Không có sự cố kỹ thuật tồn đọng")

• Việc ca sau:
- (Đặt chỉ thị ưu tiên mức HIGH lên đầu, rồi tới 1–2 lưu ý ngắn gọn)
```
"""

ALERT_POLICY_MD = """# Chỉ thị Ưu Tiên Cảnh Báo & Chống Spam

## Mục đích
Giúp xưởng phát hiện sớm sự cố có giá trị hành động mà **không làm phiền trưởng ca bằng cảnh báo trùng lặp hoặc nhiễu**.

## Phân mức độ nghiêm trọng (`Severity`)
- `HIGH`: Cụm I/O mất kết nối hàng loạt (>= 2 máy cùng IP/cụm), máy lỗi kéo dài chưa có người nhận > 60 phút, hoặc cảnh báo tín hiệu sau khi đã báo `RESOLVED` nhưng 0 shot.
- `WARN`: Cụm dừng ngắn (`MICRO_STOP_CLUSTER`: >= 5 lần trong 2 giờ), máy đơn mất kết nối > 10 phút, hoặc lỗi kỹ thuật lặp lại cùng nguyên nhân trong 24 giờ.
- `INFO`: Cập nhật tiến độ Task quan trọng hoặc xác nhận sự cố đã ổn định (`monitoring`).

## Nguyên tắc im lặng & chống spam
- Nếu sự kiện đã nằm trong `outbox_log/` với cùng `dedup_key` trong vòng 60 phút gần nhất và không có diễn biến mới nghiêm trọng hơn -> **im lặng**, chỉ cập nhật `tasks/` hoặc `notes/daily/`.
- Không bao giờ phát cảnh báo cho dừng có kế hoạch (`KHONGKH`, `BAOTRI`, `KHUONKH`, `NHANSU`) trừ khi có ghi chú bất thường rõ ràng từ trưởng ca.
- Mỗi cảnh báo viết đúng 3 dòng: Tình hình / Số liệu / Việc cần làm, theo luật văn phong (không mã tiếng Anh, tên thông số tiếng Việt, ghi hãng máy).
"""

DREAMING_POLICY_MD = """# Chỉ thị Chu Kỳ Dreaming Hàng Đêm (02:30 sáng)

## Mục đích
Rà soát ngoại tuyến toàn bộ nhật ký ngày vừa qua trên bản sao `_staging/` để **sửa sai, tinh gọn và chưng cất tri thức đã kiểm chứng**, chống tuyệt đối 2 lỗi: *ngộ độc ngữ cảnh (context poisoning)* và *phình bộ nhớ (context bloat)*.

## 4 nhiệm vụ bắt buộc trong phiên Dreaming
1. **Đối chiếu sự thật (`transcripts/` + `daily_metrics.json`):**
   - Đọc `notes/daily/`, `notes/users/` và `tasks/`.
   - Nếu một suy đoán trong ca sai lệch với `daily_metrics.json` hoặc bị người dùng sửa trong `notes/users/`, phải ghi nhận đính chính rõ và tuyệt đối không đưa suy đoán sai vào `wiki/`.
2. **Cập nhật `wiki/` (chỉ lưu quy luật & con trỏ, KHÔNG chép bảng số liệu thô):**
   - Chỉ ghi vào `wiki/machines/<Code>.md`, `wiki/molds/<MoldCode>.md`, `wiki/infrastructure/*.md` những nguyên nhân lặp lại hoặc đã được xác nhận thực tế, kèm thẻ `[Verified YYYY-MM-DD]` và liên kết chéo `[[...]]` khi liên quan.
   - Không tạo tệp `wiki/molds/` cho khuôn chạy bình thường; chỉ tạo khi khuôn có bệnh án hoặc lưu ý đặc thù.
   - Không bao giờ xóa tệp máy trong `wiki/machines/`.
3. **Dọn vòng đời `tasks/`:**
   - Các Task ở trạng thái `monitoring` đã chạy ổn định >= 24 giờ (không phát sinh lại sự cố cùng loại trong `daily_metrics.json`) -> chuyển sang `tasks/archive/`.
4. **Cập nhật `MEMORY.md` và tái tạo `INDEX.md`:**
   - `MEMORY.md` **BẮT BUỘC <= 150 dòng và <= 15 KB**: chỉ giữ sự cố nghiêm trọng đang mở, chỉ thị còn hạn và tối đa 5–7 điểm nóng kỹ thuật hiện hành; loại bỏ mục đã xử lý xong.
   - `INDEX.md`: đúng **1 dòng/tệp** cho mọi tệp trong `instructions/`, `tasks/` (chưa archive), `wiki/`.
"""

INFRA_IO_MD = """# Hạ tầng: Cụm I/O & Truyền thông Máy đúc

> Chỉ Dreaming (02:30) cập nhật quy luật đã kiểm chứng `[Verified YYYY-MM-DD]`.

## Ghi nhận chung
- Dữ liệu truyền thông cập nhật từ `dbo.vw_AgentIoStatus` (tổng hợp `CommStat` 30 phút gần nhất & `MachineLive`).
- Khi nhiều máy cùng chung `IpAddress` hoặc `TemplateCode` rớt đồng thời -> ưu tiên kiểm tra nguồn/switch/cụm Modbus IO trước khi kết luận lỗi từng máy.

## Bệnh sử đã kiểm chứng
- *(Chưa có ghi nhận)*
"""

INFRA_MES_MD = """# Hạ tầng: Dịch vụ InjectionCollector & MesWeb

> Chỉ Dreaming (02:30) cập nhật quy luật đã kiểm chứng `[Verified YYYY-MM-DD]`.

## Ghi nhận chung
- `InjectionCollector` (x86) thu thập PLC FANUC FOCAS2 / Sumitomo iii-System / Euromap 63 / Modbus TCP IO.
- `MesWeb` (AnyCPU) chạy PWA nội bộ, sao lưu DB SQL Express chạy lúc `02:00` sáng; Dreaming chạy lúc `02:30` sáng.

## Bệnh sử đã kiểm chứng
- *(Chưa có ghi nhận)*
"""


def write_if_missing(path: Path, content: str, force: bool = False) -> bool:
    if path.exists() and not force:
        return False
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(content, encoding="utf-8", newline="\n")
    return True


def fetch_machines_from_sql(config_path: Path) -> list[dict]:
    import pyodbc  # type: ignore

    cfg = json.loads(config_path.read_text(encoding="utf-8-sig"))
    s = cfg["sql"]
    parts = [
        f"DRIVER={{{s['driver']}}}",
        f"SERVER={s['server']}",
        f"DATABASE={s['database']}",
        f"Encrypt={s.get('encrypt', 'yes')}",
        f"TrustServerCertificate={s.get('trust_server_certificate', 'yes')}",
    ]
    if s.get("trusted_connection"):
        parts.append("Trusted_Connection=yes")
    else:
        pwd = os.environ.get(s.get("password_env", "MES_AGENT_SQL_PASSWORD"), "")
        parts.append(f"UID={s['username']}")
        parts.append(f"PWD={pwd}")
    conn_str = ";".join(parts)
    with pyodbc.connect(conn_str, timeout=int(s.get("timeout_sec", 15))) as cn:
        cur = cn.cursor()
        cur.execute(
            "SELECT Code, Name, Area, IpAddress, TemplateCode "
            "FROM dbo.vw_AgentMachineNow ORDER BY SortOrder, Code"
        )
        rows = []
        for r in cur.fetchall():
            rows.append(
                {
                    "code": str(r[0]).strip(),
                    "name": (str(r[1]).strip() if r[1] else ""),
                    "area": (str(r[2]).strip() if r[2] else ""),
                    "ip": (str(r[3]).strip() if r[3] else ""),
                    "template": (str(r[4]).strip() if r[4] else ""),
                }
            )
        return rows


def build_machine_md(m: dict) -> str:
    return (
        f"# Máy {m['code']} — {m['name'] or m['code']}\n\n"
        f"- Khu vực: `{m['area'] or 'Chưa rõ'}` | IP: `{m['ip'] or '-'}` | Giao thức mẫu: `{m['template'] or '-'}`\n\n"
        "## Quy luật & Bệnh sử đã kiểm chứng\n"
        "- *(Chưa có ghi nhận `[Verified YYYY-MM-DD]`)*\n"
    )


def rebuild_index(mem_dir: Path) -> None:
    lines = [
        "# INDEX — Mục lục tải lười (1 dòng / tệp)",
        "",
        "## Instructions",
    ]
    for p in sorted((mem_dir / "instructions").glob("*.md")):
        first = _first_heading(p)
        lines.append(f"- `instructions/{p.name}`: {first}")

    lines.append("")
    lines.append("## Tasks đang mở")
    open_tasks = sorted(p for p in (mem_dir / "tasks").glob("*.md"))
    if open_tasks:
        for p in open_tasks:
            lines.append(f"- `tasks/{p.name}`: {_first_heading(p)}")
    else:
        lines.append("- *(Không có task đang mở)*")

    lines.append("")
    lines.append("## Wiki — Hạ tầng")
    for p in sorted((mem_dir / "wiki" / "infrastructure").glob("*.md")):
        lines.append(f"- `wiki/infrastructure/{p.name}`: {_first_heading(p)}")

    lines.append("")
    lines.append("## Wiki — Máy ép nhựa")
    machines = sorted((mem_dir / "wiki" / "machines").glob("*.md"))
    if machines:
        for p in machines:
            lines.append(f"- `wiki/machines/{p.name}`: {_first_heading(p)}")
    else:
        lines.append("- *(Chưa khởi tạo danh sách máy từ SQL)*")

    lines.append("")
    lines.append("## Wiki — Khuôn có lưu ý")
    molds = sorted((mem_dir / "wiki" / "molds").glob("*.md"))
    if molds:
        for p in molds:
            lines.append(f"- `wiki/molds/{p.name}`: {_first_heading(p)}")
    else:
        lines.append("- *(Chỉ tạo khi khuôn có sự cố hoặc lưu ý đặc thù)*")

    (mem_dir / "INDEX.md").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


def _first_heading(path: Path) -> str:
    for line in path.read_text(encoding="utf-8", errors="ignore").splitlines():
        s = line.strip()
        if s.startswith("#"):
            return s.lstrip("#").strip()
    return path.stem


def ensure_git_repo(mem_dir: Path) -> None:
    git_dir = mem_dir / ".git"
    if not git_dir.exists():
        subprocess.run(["git", "init"], cwd=str(mem_dir), check=True, capture_output=True)
        subprocess.run(["git", "config", "core.autocrlf", "false"], cwd=str(mem_dir), check=True)
        subprocess.run(["git", "config", "user.name", "MES Agent"], cwd=str(mem_dir), check=True)
        subprocess.run(["git", "config", "user.email", "mes-agent@local"], cwd=str(mem_dir), check=True)
    status = subprocess.run(["git", "status", "--porcelain"], cwd=str(mem_dir), check=True, capture_output=True, text=True)
    if status.stdout.strip():
        subprocess.run(["git", "add", "-A"], cwd=str(mem_dir), check=True)
        msg = f"init: khoi tao bo nho MES Agent ({datetime.now().strftime('%Y-%m-%d %H:%M')})"
        subprocess.run(["git", "commit", "-m", msg], cwd=str(mem_dir), check=True, capture_output=True)


def init_memory(mem_dir: Path, machines: list[dict] | None = None, force: bool = False) -> None:
    for sub in [
        "instructions",
        "tasks/archive",
        "wiki/machines",
        "wiki/molds",
        "wiki/infrastructure",
        "notes/daily",
        "notes/users",
        "outbox_log",
        "transcripts",
        "_staging",
    ]:
        (mem_dir / sub).mkdir(parents=True, exist_ok=True)
        # Đặt .gitkeep cho các thư mục rỗng để giữ cấu trúc trong Git
        if sub != "_staging":
            keep = mem_dir / sub / ".gitkeep"
            if not keep.exists():
                keep.write_text("", encoding="utf-8")

    write_if_missing(mem_dir / ".gitignore", GITIGNORE_CONTENT, force=force)
    write_if_missing(mem_dir / "MEMORY.md", MEMORY_MD_TEMPLATE, force=force)
    write_if_missing(mem_dir / "instructions" / "live_policy.md", LIVE_POLICY_MD, force=force)
    write_if_missing(mem_dir / "instructions" / "shift_handover.md", SHIFT_HANDOVER_MD, force=force)
    write_if_missing(mem_dir / "instructions" / "alert_policy.md", ALERT_POLICY_MD, force=force)
    write_if_missing(mem_dir / "instructions" / "dreaming_policy.md", DREAMING_POLICY_MD, force=force)
    write_if_missing(mem_dir / "wiki" / "infrastructure" / "io_nodes.md", INFRA_IO_MD, force=force)
    write_if_missing(mem_dir / "wiki" / "infrastructure" / "mes_service.md", INFRA_MES_MD, force=force)

    for m in (machines or []):
        safe_code = m["code"].replace("/", "_").replace("\\", "_").replace(":", "_")
        write_if_missing(mem_dir / "wiki" / "machines" / f"{safe_code}.md", build_machine_md(m), force=force)

    rebuild_index(mem_dir)
    ensure_git_repo(mem_dir)


def main() -> int:
    ap = argparse.ArgumentParser(description="Khởi tạo thư mục File-based Memory cho Always-on MES Agent")
    ap.add_argument("--memory-dir", default=r"C:\InjectionMES\MesAgent\memory", help="Đường dẫn thư mục memory gốc")
    ap.add_argument("--config", default="", help="Đường dẫn config.json nếu muốn đọc danh sách máy từ SQL")
    ap.add_argument("--force", action="store_true", help="Ghi đè lại các tệp mẫu")
    args = ap.parse_args()

    mem_dir = Path(args.memory_dir)
    machines: list[dict] = []
    if args.config:
        machines = fetch_machines_from_sql(Path(args.config))
        print(f"Đã nạp {len(machines)} máy từ SQL.")
    init_memory(mem_dir, machines=machines, force=args.force)
    print(f"Hoàn tất khởi tạo bộ nhớ tại: {mem_dir}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
