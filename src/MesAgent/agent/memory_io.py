# -*- coding: utf-8 -*-
"""
Quản lý đọc/ghi File-based Memory 4 tầng với 3 hàng rào bảo vệ cứng:
1. Path sandbox: chặn tuyệt đối '..' và mọi truy cập ngoài memory_dir hoặc .git/.
2. Phân quyền ghi Live Agent: CHỈ cho ghi transcripts/, notes/daily/, notes/users/, tasks/, outbox_log/.
   TUYỆT ĐỐI KHÔNG có hàm nào cho Live Agent sửa wiki/, MEMORY.md hay INDEX.md.
3. FileLock dùng chung với Dreaming Job để chống multi-writer conflict khi Atomic Swap.
"""
from __future__ import annotations

import json
import re
from datetime import datetime, timedelta
from pathlib import Path
from typing import Any

from filelock import FileLock

TASK_ID_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{2,70}$")

# Trần tầng nạp sẵn (một nguồn sự thật cho runner live và guardrail Dreaming)
PRELOAD_MAX_MEMORY_BYTES = 15 * 1024
PRELOAD_MAX_MEMORY_LINES = 150
PRELOAD_MAX_INDEX_BYTES = 8 * 1024
PRELOAD_MAX_POLICY_BYTES = 8 * 1024


class MemoryStore:
    def __init__(self, memory_dir: str | Path):
        self.root = Path(memory_dir).resolve()
        self.lock_path = self.root / ".memory.lock"

    def lock(self, timeout: float = 30.0) -> FileLock:
        self.root.mkdir(parents=True, exist_ok=True)
        return FileLock(str(self.lock_path), timeout=timeout)

    def safe_resolve(self, rel_path: str) -> Path:
        clean = rel_path.replace("\\", "/").strip().lstrip("/")
        if not clean or ".." in clean.split("/"):
            raise ValueError(f"Đường dẫn bộ nhớ không hợp lệ: {rel_path}")
        if clean.startswith(".git") or clean.startswith("_staging"):
            raise ValueError(f"Không được truy cập thư mục nội bộ: {rel_path}")
        full = (self.root / clean).resolve()
        try:
            full.relative_to(self.root)
        except ValueError as exc:
            raise ValueError(f"Đường dẫn vượt ra ngoài thư mục bộ nhớ: {rel_path}") from exc
        return full

    def read_file(self, rel_path: str, max_bytes: int = 32768) -> str:
        full = self.safe_resolve(rel_path)
        if not full.exists() or not full.is_file():
            return ""
        data = full.read_bytes()
        if len(data) > max_bytes:
            return data[:max_bytes].decode("utf-8", errors="ignore") + "\n...[đã cắt bớt do vượt trần]..."
        return data.decode("utf-8-sig", errors="ignore")

    def list_open_tasks(self) -> list[str]:
        tdir = self.root / "tasks"
        if not tdir.exists():
            return []
        return sorted(f"tasks/{p.name}" for p in tdir.glob("*.md"))

    def append_transcript(self, entry: dict[str, Any]) -> str:
        day = datetime.now().strftime("%Y-%m-%d")
        rel = f"transcripts/{day}.jsonl"
        rec = {"ts": datetime.now().strftime("%Y-%m-%d %H:%M:%S"), **entry}
        line = json.dumps(rec, ensure_ascii=False)
        with self.lock():
            full = self.safe_resolve(rel)
            full.parent.mkdir(parents=True, exist_ok=True)
            with full.open("a", encoding="utf-8", newline="\n") as f:
                f.write(line + "\n")
        return rel

    def append_daily_note(self, text: str) -> str:
        day = datetime.now().strftime("%Y-%m-%d")
        rel = f"notes/daily/{day}.md"
        stamp = datetime.now().strftime("%H:%M")
        clean = text.strip()
        if not clean:
            return rel
        with self.lock():
            full = self.safe_resolve(rel)
            full.parent.mkdir(parents=True, exist_ok=True)
            if not full.exists():
                full.write_text(f"# Ghi chú ca ngày {day}\n\n", encoding="utf-8", newline="\n")
            with full.open("a", encoding="utf-8", newline="\n") as f:
                f.write(f"- [{stamp}] {clean}\n")
        return rel

    def append_user_feedback(self, actor: str, machine_code: str | None, text: str) -> str:
        day = datetime.now().strftime("%Y-%m-%d")
        rel = f"notes/users/{day}.md"
        stamp = datetime.now().strftime("%H:%M")
        m_tag = f" [{machine_code}]" if machine_code else ""
        with self.lock():
            full = self.safe_resolve(rel)
            full.parent.mkdir(parents=True, exist_ok=True)
            if not full.exists():
                full.write_text(f"# Phản hồi / Đính chính từ xưởng — {day}\n\n", encoding="utf-8", newline="\n")
            with full.open("a", encoding="utf-8", newline="\n") as f:
                f.write(f"- [{stamp}] ({actor}){m_tag}: {text.strip()}\n")
        return rel

    def upsert_task(self, task_id: str, markdown_content: str) -> str:
        tid = task_id.strip()
        if tid.endswith(".md"):
            tid = tid[:-3]
        if not TASK_ID_RE.match(tid):
            raise ValueError(f"Mã Task không hợp lệ: {task_id}")
        rel = f"tasks/{tid}.md"
        with self.lock():
            full = self.safe_resolve(rel)
            full.parent.mkdir(parents=True, exist_ok=True)
            full.write_text(markdown_content.rstrip() + "\n", encoding="utf-8", newline="\n")
        return rel

    def append_outbox_log(self, entry: dict[str, Any]) -> str:
        day = datetime.now().strftime("%Y-%m-%d")
        rel = f"outbox_log/{day}.jsonl"
        rec = {"ts": datetime.now().strftime("%Y-%m-%d %H:%M:%S"), **entry}
        with self.lock():
            full = self.safe_resolve(rel)
            full.parent.mkdir(parents=True, exist_ok=True)
            with full.open("a", encoding="utf-8", newline="\n") as f:
                f.write(json.dumps(rec, ensure_ascii=False) + "\n")
        return rel

    def was_outbox_sent_recently(self, dedup_key: str, cooldown_min: int = 60) -> bool:
        if not dedup_key:
            return False
        cutoff = datetime.now() - timedelta(minutes=max(1, cooldown_min))
        days = {datetime.now().strftime("%Y-%m-%d"), cutoff.strftime("%Y-%m-%d")}
        for day in sorted(days, reverse=True):
            p = self.root / "outbox_log" / f"{day}.jsonl"
            if not p.exists():
                continue
            for line in p.read_text(encoding="utf-8", errors="ignore").splitlines():
                if not line.strip():
                    continue
                try:
                    obj = json.loads(line)
                except Exception:
                    continue
                if obj.get("dedup_key") != dedup_key:
                    continue
                ts_s = obj.get("ts", "")
                try:
                    ts = datetime.strptime(ts_s, "%Y-%m-%d %H:%M:%S")
                    if ts >= cutoff:
                        return True
                except Exception:
                    continue
        return False

    @staticmethod
    def _cap_feedback_lines(lines: list[str], max_lines: int = 40, max_bytes: int = 4096) -> str:
        if not lines:
            return ""
        kept = list(lines[-max_lines:]) if len(lines) > max_lines else list(lines)
        content = "\n".join(kept) + "\n"
        while len(content.encode("utf-8")) > max_bytes and len(kept) > 1:
            kept.pop(0)
            content = "\n".join(kept) + "\n"
        while len(content.encode("utf-8")) > max_bytes and len(kept[0]) > 24:
            kept[0] = kept[0][:-16].rstrip()
            content = kept[0] + "\n"
        return content

    def append_feedback_live(
        self,
        machine_code: str | None,
        card_type: str | None,
        text: str,
        max_lines: int = 40,
        max_bytes: int = 4096,
    ) -> str:
        """Ghi ngay góp ý sửa sai vào instructions/feedback_live.md (tối đa 40 dòng, <= 4 KB)."""
        clean_txt = " ".join(str(text or "").split())
        if not clean_txt:
            return "instructions/feedback_live.md"
        stamp = datetime.now().strftime("%d/%m %H:%M")
        scope = (machine_code or "").strip() or "TOÀN XƯỞNG"
        ctype = (card_type or "").strip() or "CẢNH BÁO"
        new_line = f"- [{stamp}] [{scope}] {ctype}: {clean_txt}"
        rel = "instructions/feedback_live.md"

        with self.lock():
            full = self.safe_resolve(rel)
            full.parent.mkdir(parents=True, exist_ok=True)
            lines: list[str] = []
            if full.exists():
                lines = [
                    ln.strip()
                    for ln in full.read_text(encoding="utf-8-sig", errors="ignore").splitlines()
                    if ln.strip()
                ]
            lines.append(new_line)
            content = self._cap_feedback_lines(lines, max_lines=max_lines, max_bytes=max_bytes)
            full.write_text(content, encoding="utf-8", newline="\n")
        return rel

    def prune_feedback_live(
        self,
        days: int = 3,
        target_root: Path | None = None,
        max_lines: int = 40,
        max_bytes: int = 4096,
        use_lock: bool = True,
    ) -> int:
        """Dọn instructions/feedback_live.md theo ngưỡng ngày, tối đa 40 dòng và 4 KB."""
        fb_re = re.compile(r"^-\s*\[(\d{2})/(\d{2})\s+(\d{2}):(\d{2})\]")
        now = datetime.now()
        cutoff = now - timedelta(days=max(1, int(days)))

        def _prune_file(full: Path) -> int:
            if not full.exists() or not full.is_file():
                return 0
            raw_old = full.read_text(encoding="utf-8-sig", errors="ignore")
            old_lines = [ln.strip() for ln in raw_old.splitlines() if ln.strip()]
            kept: list[str] = []
            for ln in old_lines:
                m = fb_re.match(ln)
                if not m:
                    kept.append(ln)
                    continue
                dd, mm, hh, mi = int(m.group(1)), int(m.group(2)), int(m.group(3)), int(m.group(4))
                try:
                    dt = datetime(now.year, mm, dd, hh, mi)
                    if dt > now + timedelta(days=2):
                        dt = datetime(now.year - 1, mm, dd, hh, mi)
                except ValueError:
                    kept.append(ln)
                    continue
                if dt >= cutoff:
                    kept.append(ln)
            new_content = self._cap_feedback_lines(kept, max_lines=max_lines, max_bytes=max_bytes)
            new_lines = [ln for ln in new_content.splitlines() if ln.strip()]
            if new_lines != old_lines or new_content != raw_old:
                full.write_text(new_content, encoding="utf-8", newline="\n")
            return max(0, len(old_lines) - len(new_lines))

        if target_root is not None:
            return _prune_file(target_root / "instructions" / "feedback_live.md")
        if not use_lock:
            return _prune_file(self.safe_resolve("instructions/feedback_live.md"))
        with self.lock():
            return _prune_file(self.safe_resolve("instructions/feedback_live.md"))
