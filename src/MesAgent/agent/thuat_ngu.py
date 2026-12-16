# -*- coding: utf-8 -*-
"""
Thuật ngữ xưởng ép nhựa KB Tech và luật văn phong hiển thị cho MES Agent.
- Suy hãng máy từ TemplateCode (FANUC / Sumitomo / máy Moxa).
- Chuẩn hóa tên thông số tiếng Việt dùng chung cho FANUC & Sumitomo (tuyệt đối không lộ mã màn hình Sumitomo).
"""
from __future__ import annotations

import re
import unicodedata

HANG_THEO_MAU: dict[str, str] = {
    "ROBOSHOT-S2000I": "FANUC",
    "SUMITOMO-III": "Sumitomo",
    "MOXA-E2210": "máy Moxa",
}


def hang_may(template_code: str | None) -> str:
    """Trả về tên hãng máy ngắn gọn từ TemplateCode, hoặc chuỗi rỗng nếu không rõ."""
    if not template_code:
        return ""
    return HANG_THEO_MAU.get(str(template_code).strip().upper(), "")


TEN_THAM_SO: dict[str, str] = {
    # Từ nhan_chung.tsv (dùng chung FANUC & Sumitomo)
    "InjAccel": "Gia tốc phun user (mm/s²)",
    "InjAccelMode": "Chế độ gia tốc phun",
    "InjSteps": "Số bước phun",
    "SwitchMode": "Chế độ chuyển V-P",
    "InjSpeed1": "Tốc độ phun 1",
    "InjSpeed2": "Tốc độ phun 2",
    "InjSpeed3": "Tốc độ phun 3",
    "InjSpeed4": "Tốc độ phun 4",
    "InjSpeed5": "Tốc độ phun 5",
    "InjSpeed6": "Tốc độ phun 6",
    "InjSpeed7": "Tốc độ phun 7",
    "InjSpeed8": "Tốc độ phun 8",
    "InjSpeed9": "Tốc độ phun 9",
    "InjSpeed10": "Tốc độ phun 10",
    "InjPos1": "Vị trí đổi tốc độ phun 1",
    "InjPos2": "Vị trí đổi tốc độ phun 2",
    "InjPos3": "Vị trí đổi tốc độ phun 3",
    "InjPos4": "Vị trí đổi tốc độ phun 4",
    "InjPos5": "Vị trí đổi tốc độ phun 5",
    "InjPos6": "Vị trí đổi tốc độ phun 6",
    "InjPos7": "Vị trí đổi tốc độ phun 7",
    "InjPos8": "Vị trí đổi tốc độ phun 8",
    "InjPos9": "Vị trí đổi tốc độ phun 9",
    "VPPos": "Vị trí chuyển V-P",
    "InjPressMax": "Áp phun tối đa",
    "InjTimeMax": "Thời gian phun tối đa",
    "HoldSpeedMax": "Tốc độ giữ áp tối đa",
    "HoldSteps": "Số bước giữ áp",
    "HoldPress1": "Áp giữ 1",
    "HoldTime1": "Thời gian giữ áp 1",
    "HoldPress2": "Áp giữ 2",
    "HoldTime2": "Thời gian giữ áp 2",
    "HoldPress3": "Áp giữ 3",
    "HoldTime3": "Thời gian giữ áp 3",
    "HoldPress4": "Áp giữ 4",
    "HoldTime4": "Thời gian giữ áp 4",
    "HoldPress5": "Áp giữ 5",
    "HoldTime5": "Thời gian giữ áp 5",
    "HoldPress6": "Áp giữ 6",
    "HoldTime6": "Thời gian giữ áp 6",
    "PreRecPress": "Áp trước lấy nhựa",
    "PreRecTime": "Thời gian trước lấy nhựa",
    "RecSteps": "Số bước lấy nhựa",
    "RecOnOff": "Lấy nhựa bật/tắt",
    "BackPress1": "Áp lưng 1",
    "ScrewRpm1": "Tốc độ quay 1 (rpm)",
    "BackPress2": "Áp lưng 2",
    "ScrewRpm2": "Tốc độ quay 2 (rpm)",
    "BackPress3": "Áp lưng 3",
    "ScrewRpm3": "Tốc độ quay 3 (rpm)",
    "BackPress4": "Áp lưng 4",
    "ScrewRpm4": "Tốc độ quay 4 (rpm)",
    "BackPress5": "Áp lưng 5",
    "ScrewRpm5": "Tốc độ quay 5 (rpm)",
    "BackPress6": "Áp lưng 6",
    "ScrewRpm6": "Tốc độ quay 6 (rpm)",
    "RecPos1": "Vị trí lấy nhựa 1",
    "RecPos2": "Vị trí lấy nhựa 2",
    "RecPos3": "Vị trí lấy nhựa 3",
    "RecPos4": "Vị trí lấy nhựa 4",
    "RecPos5": "Vị trí lấy nhựa 5",
    "RecSwitchPos": "Vị trí chuyển lấy nhựa",
    "RecStroke": "Hành trình lấy nhựa",
    "Decompress": "Hút lui",
    "DecompSpeed": "Tốc độ hút lui",
    "ManRecPos": "Vị trí lấy nhựa (tay)",
    "ManBackPress": "Áp lưng (tay)",
    "ManScrewRpm": "Tốc độ quay (tay) (rpm)",
    "CoolTime": "Thời gian làm mát",
    "TempNozzle": "Nhiệt độ vòi phun",
    "TempN1": "Nhiệt độ xi lanh N1",
    "TempN2": "Nhiệt độ xi lanh N2",
    "TempN3": "Nhiệt độ xi lanh N3",
    "TempHopper": "Nhiệt độ họng liệu",
    "ClampForce": "Lực kẹp (Ton)",
    "MoldOpenDelay": "Trễ mở khuôn",
    "MoldProtectTime": "Thời gian bảo vệ khuôn",
    "MoldClosePos1": "Vị trí đóng khuôn 1",
    "MoldProtectPos": "Vị trí bảo vệ khuôn",
    "MoldTouchPos": "Vị trí chạm khuôn",
    "MoldOpenPos1": "Vị trí mở khuôn 1",
    "MoldOpenPos2": "Vị trí mở khuôn 2",
    "MoldOpenPos3": "Vị trí mở khuôn 3",
    "MoldOpenFull": "Vị trí mở hết",
    "EjectFwdTime": "Đẩy – đợi tiến",
    "EjectDelay": "Đẩy – trễ",
    "EjectRetWait": "Đẩy – đợi lùi",
    "InjPAlarmMode": "Lỗi áp phun – chế độ (2 bật, 0 tắt)",
    "InjPressAlarm": "Lỗi áp phun – cài đặt",
    "InjDelay": "Dừng trước phun",
    "HeatScrewOn": "Nhiệt trục vít bật/tắt (1 bật)",
    "HeatSyncMode": "Điều khiển nhiệt đồng bộ (0/1/11/21)",
    "HeatNozzleOn": "Nhiệt vòi phun bật/tắt (3 bật, 2 tắt)",
    "HeatN1On": "Nhiệt N1 bật/tắt (3 bật, 2 tắt)",
    "HeatN2On": "Nhiệt N2 bật/tắt (3 bật, 2 tắt)",
    "HeatN3On": "Nhiệt N3 bật/tắt (3 bật, 2 tắt)",
    "HeatHopperOn": "Nhiệt họng liệu bật/tắt (3 bật, 2 tắt)",
    "MoldCloseSteps": "Số bước đóng khuôn",
    "MoldOpenSteps": "Số bước mở khuôn",
    "EjectMode": "Chế độ đẩy (0 tắt,1 1 bước,2–4 2 bước A–C,98 2 bước D)",
    "EjectStartMode": "Bắt đầu đẩy (6 mở hết, 4 cài đặt)",
    "EjectStartPos": "Vị trí bắt đầu đẩy",
    "EjectForceMax": "Lực đẩy MAX % (D3068)",
    "EjectForceMax2": "Lực đẩy MAX % (D3070)",
    "ShotCount": "Bộ đếm shot của máy",
    "CycleTime_s": "Chu kỳ (s)",
    "InjTime_s": "TG phun (s)",
    "ChargeTime_s": "TG đùn (s)",
    "VpTime_s": "Thời gian tới chuyển V-P (s)",
    "T307_s": "Thời gian trục vít dịch chuyển khi giữ áp (s)",
    "Cushion_mm": "Đệm MIN (mm)",
    "CushionEnd_mm": "Đệm cuối giữ áp (mm)",
    "ChargeEnd_mm": "Vị trí V-P (mm)",
    "S301_mm": "Vị trí bắt đầu phun (mm)",
    "InjPressPeak": "Áp đỉnh",
    # Bổ sung từ sumitomo_ma.tsv (đã bỏ mã màn hình và tiếng Anh thừa)
    "HoldPressPeak": "Áp giữ đỉnh (kgf/cm²)",
    "PlastStartPress": "Áp trước định lượng (kgf/cm²)",
    "ClampForceAct": "Lực kẹp khuôn thực tế (tf)",
    "CyclePeakPress": "Áp đỉnh cả chu kỳ (kgf/cm²)",
    "PlastStartPos_mm": "B.đầu đùn (mm)",
    "MaxPressPos_mm": "Vị trí trục vít lúc áp lớn nhất (mm)",
    "MoldSpacePos_mm": "Bề dày khuôn (mm)",
    "ScrewRpmAct": "Tốc độ quay thực tế (rpm)",
    "ScrewTorqueAct": "Mô-men trục vít thực tế (%)",
    "MoldCloseTime_s": "Thời gian đóng khuôn (s)",
    "MoldOpenTime_s": "Thời gian mở khuôn (s)",
    "EjectTotalTime_s": "Tổng thời gian đẩy (s)",
    "NozzleTouchTime_s": "Thời gian chạm vòi phun (s)",
    "FillHoldTime_s": "Thời gian phun + giữ áp (s)",
    "IntervalAct_s": "Thời gian nghỉ thực tế (s)",
    "DecompTime_s": "Thời gian xả áp (s)",
    "CycleTimeAct_s": "Chu kỳ máy đo (s)",
    "VPPress": "Áp V-P (cài đặt)",
    "VPPressAct": "Áp V-P",
    "IntervalTime": "Thời gian nghỉ (cài đặt)",
    "RecDelay": "Trễ lấy nhựa (cài đặt)",
    "Decompress2": "Hút lui 2 (cài đặt)",
    "DecompAfterRec": "Hút lui sau lấy nhựa (cài đặt)",
    "TempN4": "Nhiệt độ xi lanh N4",
    "TempN5": "Nhiệt độ xi lanh N5 (gần phễu)",
    "TempMoldSet1": "Nhiệt khuôn 1 (cài đặt)",
    "TempMoldSet2": "Nhiệt khuôn 2 (cài đặt)",
    # Quy đổi nhiệt thực Sumitomo & FANUC ...Act về tên vùng thống nhất
    "TempH305": "Nhiệt thực N1",
    "TempH304": "Nhiệt thực N2",
    "TempH303": "Nhiệt thực N3",
    "TempH302": "Nhiệt thực N4",
    "TempH301": "Nhiệt thực N5 (gần phễu)",
    "TempH306": "Nhiệt thực đầu vòi",
    "TempH307": "Nhiệt nước họng liệu",
    "TempMold1": "Nhiệt khuôn thực 1",
    "TempMold2": "Nhiệt khuôn thực 2",
    "TempResin": "Nhiệt nhựa",
    "TempOil": "Nhiệt dầu thủy lực",
    "TempNozzleAct": "Nhiệt thực đầu vòi",
    "TempN1Act": "Nhiệt thực N1",
    "TempN2Act": "Nhiệt thực N2",
    "TempN3Act": "Nhiệt thực N3",
    "TempN4Act": "Nhiệt thực N4",
    "TempN5Act": "Nhiệt thực N5 (gần phễu)",
    "TempHopperAct": "Nhiệt thực họng liệu",
}


def ten_tham_so(name: str | None) -> str:
    """Trả về nhãn tiếng Việt cho ParamName nếu có; không có thì trả nguyên name."""
    if not name:
        return ""
    key = str(name).strip()
    return TEN_THAM_SO.get(key, key)


_THONG_SO_TAY: frozenset[str] = frozenset({"manrecpos", "manbackpress", "manscrewrpm"})


def la_thong_so_tay(name: str | None) -> bool:
    """Trả về True nếu là thông số chạy tay (chỉ có tác dụng khi máy chạy manual)."""
    if not name:
        return False
    return str(name).strip().lower() in _THONG_SO_TAY


_BI_DANH_THONG_SO: tuple[str, ...] = (
    "Đệm nhỏ nhất",
    "Đệm",
    "Thời gian làm mát",
    "Áp chuyển V-P",
    "Áp V-P",
    "Vị trí chuyển V-P",
    "Vị trí trước định lượng",
    "Thời gian định lượng",
    "Thời gian phun",
    "Thời gian đùn",
    "Áp phun",
    "Áp giữ",
    "Áp lưng",
    "Tốc độ quay",
    "Tốc độ phun",
    "Nhiệt khuôn",
    "Chu kỳ",
)


def _tao_regex_thong_so() -> re.Pattern[str]:
    names: set[str] = set(_BI_DANH_THONG_SO)
    for v in TEN_THAM_SO.values():
        cleaned = re.sub(r"\s*\([^)]*\)$", "", v).strip()
        if cleaned:
            names.add(cleaned)
    filtered = sorted(
        (unicodedata.normalize("NFC", n) for n in names if len(n) >= 3 and n.lower() != "backflow"),
        key=len,
        reverse=True,
    )
    parts: list[str] = []
    for n in filtered:
        esc = re.escape(n)
        nl = n.lower()
        if nl == "đệm":
            parts.append(rf"(?<!nhựa )(?<!\w){esc}(?!\w)")
        elif nl == "chu kỳ":
            parts.append(rf"(?<!\w){esc}(?!\s+chuẩn(?!\w))(?!\w)")
        else:
            parts.append(rf"(?<!\w){esc}(?!\w)")
    return re.compile("|".join(parts), re.IGNORECASE)


_RE_THONG_SO = _tao_regex_thong_so()
_RE_LAM_NGUOI = re.compile(r"(?<!\w)thời gian làm nguội(?!\w)", re.IGNORECASE)
_RE_GO_BOLD = re.compile(r"\*\*([^*]+)\*\*")


def boi_dam_thong_so(text: str) -> str:
    """Chuẩn hóa 'thời gian làm nguội' -> 'thời gian làm mát' và bọc **...** quanh tên thông số."""
    if not text:
        return ""
    s = unicodedata.normalize("NFC", text)
    s = _RE_GO_BOLD.sub(r"\1", s)
    s = _RE_LAM_NGUOI.sub(
        lambda m: "Thời gian làm mát" if m.group(0)[0].isupper() else "thời gian làm mát",
        s,
    )
    return _RE_THONG_SO.sub(lambda m: f"**{m.group(0)}**", s)


_THONG_SO_HAY_GAP: tuple[str, ...] = (
    "Cushion_mm",
    "CushionEnd_mm",
    "ChargeTime_s",
    "ChargeEnd_mm",
    "CycleTime_s",
    "InjTime_s",
    "InjPressPeak",
    "HoldPressPeak",
    "ScrewRpmAct",
    "PlastStartPos_mm",
    "HoldPress1",
    "HoldPress2",
    "HoldTime1",
    "InjSpeed1",
    "InjSpeed2",
    "VPPos",
    "VPPress",
    "VPPressAct",
    "BackPress1",
    "CoolTime",
    "TempNozzle",
    "TempN1",
    "TempN2",
    "TempN3",
    "TempN4",
    "TempN5",
    "TempH305",
    "TempH304",
    "TempH303",
    "TempH302",
    "TempH301",
    "TempH306",
    "TempH307",
    "TempMold1",
    "TempMold2",
    "TempResin",
    "TempOil",
    "TempNozzleAct",
    "TempN1Act",
    "TempN2Act",
    "TempN3Act",
    "TempHopperAct",
)


def khoi_van_phong() -> str:
    """Khối chỉ thị văn phong xưởng và bảng rút gọn thông số để nối vào system prompt."""
    lines = [
        "## Luật văn phong & thuật ngữ xưởng (BẮT BUỘC)",
        "- Người đọc là trưởng ca / kỹ thuật / QC đọc trên điện thoại: câu ngắn, tiếng Việt thường ngày của xưởng ép.",
        "- Tiêu đề: `<Mã máy> (<hãng>): <chuyện gì> <con số chính>` (vd `A-12 (FANUC): đệm tăng 5,9 → 8,9 mm trong 30 phút`). Không ghi mã loại sự kiện, không ghi mức HIGH/WARN vào tiêu đề.",
        "- Nội dung cảnh báo đúng 3 dòng: `Tình hình: …` / `Số liệu: …` / `Việc cần làm: …` (mỗi dòng ≤ 2 câu, dòng Số liệu tối đa 4 con số quan trọng nhất).",
        "- CẤM dùng trong Title/BodyMd/KakaoText/summary task: mã loại sự kiện tiếng Anh (PROCESS_DRIFT, PARAM_CHURN, PARAM_DIFF, MICRO_STOP_CLUSTER, STOP_ESCALATION, STALE_INCIDENT, DETAIL_MISSING_LONG, RESOLVED_STILL_STOPPED, CRITICAL_ALARM, IO_OFFLINE…); tên cột/biến (DriftPct, ShotCount, LastShotTime, StdCycle, Status, RefIsStd, EventId, ID bản ghi, isPlanned, activeCount, MinV/MaxV, reject_summary, shift_notes, plantNote, setValue, devFromSet, paramChangesSinceMount…); tên thông số tiếng Anh; mã màn hình Sumitomo (S303, T302, H303…); địa chỉ IP, kênh DI/DO, chữ \"Moxa\" khi không phải sự cố mạng; mã lý do dừng (KHUONKH, MAYHONG, DUNGNGAN, KHAC, NHANSU…) — dùng tên lý do tiếng Việt.",
        "- Đổi từ: \"trôi\"→\"tăng dần/giảm dần\"; \"trung bình nền\"→\"mức bình thường\"; \"cửa sổ 2h\"→\"trong 2 giờ qua\"; \"Status 1\"→\"đang chạy\"; \"StdCycle\"→\"chu kỳ chuẩn\"; \"setpoint\"→\"giá trị cài đặt\"; \"điều kiện tham chiếu\"→\"bộ thông số lần trước\"; giữ \"shot\", \"OEE\", \"KHSX\", \"QC\", \"NG\".",
        "- OEE viết `OEE 69% (chạy máy 71%, tốc độ 97%, chất lượng 100%)`, không dùng A/P/Q. Số thập phân dùng dấu phẩy (1 chữ số); giờ dạng `HH:MM`.",
        "- Alarm máy: giữ nguyên tên alarm gốc trong ngoặc kép + giải thích tiếng Việt ngắn (vd \"OVERTRAVEL\" = trục chạy quá hành trình); giờ lấy đúng từ dữ liệu alarm, không tự suy.",
        "- Theo hãng: FANUC và Sumitomo dùng chung tên thông số, nêu hãng trong ngoặc sau mã máy; máy Moxa chỉ nói chu kỳ/shot/chạy-dừng, không nêu thông số ép.",
        "- Tên thông số viết đúng nguyên văn theo bảng dưới (không dùng `label` / tên cũ trong wiki, không thêm tên tiếng Anh trong ngoặc); hệ thống tự bôi đậm.",
        "- Thông số chạy tay (áp lưng tay, vị trí lấy nhựa tay, tốc độ quay tay) chỉ có tác dụng khi máy chạy manual: KHÔNG nêu trong báo cáo, không coi là nguyên nhân.",
        "### Bảng tên thông số thường gặp",
    ]
    for k in _THONG_SO_HAY_GAP:
        lines.append(f"- {k} = {TEN_THAM_SO[k]}")
    return "\n".join(lines)
