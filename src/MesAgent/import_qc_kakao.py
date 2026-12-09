# -*- coding: utf-8 -*-
"""CLI nạp thủ công log KakaoTalk nhóm QC-INJ vào bộ nhớ chất lượng của MES Agent."""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from agent.config import load_config
from agent.qc_kakao import import_files


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")

    ap = argparse.ArgumentParser(description="Nạp log KakaoTalk nhóm QC-INJ vào mes_memory/qc/")
    ap.add_argument("--config", default=r"C:\InjectionMES\MesAgent\config.json", help="Đường dẫn tệp config.json")
    ap.add_argument("--inbox", default=None, help=r"Thư mục chứa file KakaoTalk_*.txt (mặc định đọc từ config hoặc D:\MES_KakaoQC\inbox)")
    ap.add_argument("--force", action="store_true", help="Ép phân tích lại toàn bộ tệp dù không đổi mtime/size")
    args = ap.parse_args()

    cfg = load_config(args.config)
    qc_cfg = cfg.get("qc_import") or {}
    inbox_dir = Path(args.inbox or qc_cfg.get("inbox_dir") or r"D:\MES_KakaoQC\inbox")
    pattern = str(qc_cfg.get("pattern") or "KakaoTalk_*.txt")

    res = import_files(
        mem_root=Path(cfg["memory_dir"]),
        inbox_dir=inbox_dir,
        pattern=pattern,
        force=args.force,
    )
    print(json.dumps(res, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
