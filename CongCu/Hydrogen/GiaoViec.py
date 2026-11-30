# -*- coding: utf-8 -*-
"""
Giao việc cho Gemini 4 Hydrogen CHẠY NỀN (30/11/2026) – Kỹ sư trưởng (Claude) làm việc khác song song trong lúc Hydrogen viết code.

Dùng chung đúng hàm delegate_to_hydrogen / rollback_hydrogen_changes của MCP (C:\\Tools\\mcp-servers\\hydrogen_coder_mcp.py):
cùng snapshot, cùng khóa 1 lượt / repo, cùng MSBuild + node --check, cùng báo cáo + git diff.

  GiaoViec.bat giao <dac_ta.json>   → ghi báo cáo vào <dac_ta>.ketqua.txt (và in ra màn hình)
  GiaoViec.bat hoantac              → hoàn tác lượt gần nhất (từ snapshot, KHÔNG dùng git reset)

dac_ta.json: {"task_spec": "...", hoặc "task_spec_file": "duong_dan.md",
              "target_files": ["src/..."], "context_files": [...], "model": "gemini-4-hydrogen-medium"}
"""
import json
import sys
import time
from pathlib import Path

sys.path.insert(0, r"C:\Tools\mcp-servers")
import hydrogen_coder_mcp as hc  # noqa: E402

REPO = r"C:\InjectionMES"


def giao(spec_path: Path) -> int:
    spec = json.loads(spec_path.read_text(encoding="utf-8-sig"))
    task = spec.get("task_spec") or ""
    if spec.get("task_spec_file"):
        f = Path(spec["task_spec_file"])
        if not f.is_absolute():
            f = spec_path.parent / f
        task = f.read_text(encoding="utf-8-sig")
    if not task.strip() or not spec.get("target_files"):
        print("Thiếu task_spec / target_files trong " + str(spec_path))
        return 2
    t0 = time.time()
    rep = hc.delegate_to_hydrogen(REPO, task, spec["target_files"], spec.get("context_files"), spec.get("model"))
    if rep.startswith("Tu choi"):   # bị khóa / chặn bảo mật: KHÔNG ghi đè báo cáo của lượt đang chạy
        print(rep)
        return 1
    rep +="\n\n[GiaoViec.py] Tổng thời gian chạy nền: %.0fs" % (time.time() - t0)
    out = spec_path.with_suffix(".ketqua.txt")
    out.write_text(rep, encoding="utf-8")
    print(rep)
    print("\nĐã ghi: " + str(out))
    return 0 if "[LOI]" not in rep and "Tu choi" not in rep and "Loi khi chay" not in rep else 1


def main() -> int:
    if len(sys.argv) >= 3 and sys.argv[1] == "giao":
        return giao(Path(sys.argv[2]).resolve())
    if len(sys.argv) >= 2 and sys.argv[1] == "hoantac":
        print(hc.rollback_hydrogen_changes(REPO))
        return 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main())
