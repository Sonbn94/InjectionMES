# -*- coding: utf-8 -*-
"""Kiểm thử chuẩn hóa tên thông số, lọc thông số tay và bôi đậm tên thông số."""
from __future__ import annotations

import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from agent.thuat_ngu import boi_dam_thong_so, la_thong_so_tay, ten_tham_so


def main() -> int:
    s = "Đệm 6,9 → 8,9 mm; vị trí trước định lượng 15,6; áp chuyển V-P +13%; thời gian làm nguội 200"
    out = boi_dam_thong_so(s)
    assert "**Đệm**" in out, out
    assert "**vị trí trước định lượng**" in out, out
    assert "**áp chuyển V-P**" in out, out
    assert "**thời gian làm mát**" in out, out
    assert "làm nguội" not in out.lower(), out

    assert boi_dam_thong_so(out) == out
    assert boi_dam_thong_so("lượng nhựa đệm ổn định") == "lượng nhựa đệm ổn định"

    out_min = boi_dam_thong_so("**Đệm MIN** 6,5 mm")
    assert out_min == "**Đệm MIN** 6,5 mm", out_min
    assert "**Đệm** MIN" not in out_min, out_min

    assert boi_dam_thong_so("Chu kỳ chuẩn 20 s, OEE 85%") == "Chu kỳ chuẩn 20 s, OEE 85%"

    assert la_thong_so_tay("ManRecPos")
    assert la_thong_so_tay(" manbackpress ")
    assert la_thong_so_tay("ManScrewRpm")
    assert not la_thong_so_tay("BackPress1")
    assert not la_thong_so_tay(None)
    assert ten_tham_so("CoolTime") == "Thời gian làm mát"
    print("OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
