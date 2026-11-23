# Đặc tả 005 – Giám sát truyền thông máy đúc và máy chủ

**Yêu cầu (anh Sơn 23/11/2026)**: giám sát truyền thông máy đúc và server; thống kê độ trễ, mất kết nối, tốc độ phản hồi.

## Phạm vi
- Mỗi máy, mỗi phút: số lần đọc / lỗi, thời gian đọc (TB, lớn nhất), kết nối (số lần, lỗi, thời gian) do Collector đo; ping + mất gói do MesWeb đo (bảng `CommStat`).
- Máy chủ mỗi phút: CPU, RAM, ổ C / E trống, SQL, thời gian web trả lời, tuổi dữ liệu Collector (bảng `SysStat`). Giữ 45 ngày.
- Trang **Giám sát truyền thông** (Kỹ sư trở lên, chỉ xem): tab Máy đúc, Máy chủ, Mất kết nối (xuất Excel).
- Thông báo: COMM_SLOW (TB đọc 5 phút > 1000 ms), COMM_FLAP (≥ 3 lần mất kết nối / 60 phút), SYS_DISK (< 20 GB). Ngưỡng sửa được.
- Grafana: dashboard `6. Truyền thông` (view `vw_CommStatFlat`, `vw_SysStatFlat`, `vw_CommOutage`).

## Trường hợp đặc biệt
- Máy mất kết nối: không có lần đọc → không có độ trễ, chỉ tính kết nối thất bại; ping vẫn đo.
- Chưa cài bảng mới: Collector bỏ qua ghi (kiểm `OBJECT_ID`), không lỗi.
- Hàng đợi Collector đầy: số liệu truyền thông bị bỏ trước (không quan trọng).

## Tiêu chí nghiệm thu
Số liệu đúng trên bản sao DB; Tổ trưởng bị chặn (403); giao diện đạt 5 cỡ màn hình; thông báo sinh đúng khi vượt ngưỡng.
