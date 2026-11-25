# Máy chủ MES – cấu hình phần cứng

Cập nhật 25/11/2026 (sau khi chuyển sang máy mới). Tên máy: **MES-SERVER** (lúc cài từ gói chuyển máy là `DESKTOP-FCPMTF2`).

## So sánh máy cũ và máy mới

| Hạng mục | Máy cũ (`INJ-MES-SERVER`) | Máy mới (`MES-SERVER`) |
|---|---|---|
| Máy | PC lắp ráp (BIOS P4.20) | Lenovo 30BGA001CW, board Lenovo 103D |
| CPU | (không ghi) | Intel Core i7-7700 3.6 GHz, 4 nhân / 8 luồng |
| RAM | 11,7 GB | **32 GB** (4 × 8 GB DDR4 2400 MHz) |
| Ổ hệ điều hành | SSD Kingmax 240 GB: C: 106 GB + E: (DATA) 117 GB, **cùng 1 ổ** | SSD Kingston SA400 120 GB: C: 112 GB (trống ~51 GB) |
| Ổ dữ liệu | E: nằm trên cùng SSD | **2 × HDD Toshiba DT01ACA200 2 TB** → **D: 1863 GB** |
| Ổ E: | ổ DATA | chỉ là **USB 15 GB** (cắm ngoài, không dùng làm ổ dữ liệu) |
| Card đồ họa | – | Intel HD Graphics 630 |
| Windows | Windows 10 Pro | Windows 10 Pro 22H2 (19045) 64 bit |
| Mạng | 192.168.70.250 (văn phòng) + 192.168.10.10 (máy đúc) | giống hệt: card `MES LAN` = 192.168.70.250, card `IMM LAN` = 192.168.10.10 |

## Ổ lưu dữ liệu

| Dữ liệu | Vị trí |
|---|---|
| Chương trình, 2 dịch vụ, git | `C:\InjectionMES` |
| Database MES (`.mdf`, `.ldf`) | `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS01\MSSQL\DATA` (SSD, nhanh) |
| Sao lưu hàng đêm 02:00 (giữ 30 ngày) | `D:\MES_Backup` |
| Ảnh bộ đếm / lỗi đúc / check sheet | `D:\MES_AnhBoDem` (`PhotoDir` trong `Web\MesWeb.exe.config`) |
| Báo cáo shot khách hàng | `D:\MES_BaoCaoShot` (`ShotReportDir`) |

Quy tắc chọn ổ: `Scripts\OLuuTru.ps1` – chỉ ổ cứng cố định, thứ tự E: → D: → ổ khác → C:, **không bao giờ chọn USB / CD**.

## Lưu ý

- Hai ổ Toshiba 2 TB hiện chỉ thấy gộp thành một ổ D: 1863 GB. Cần biết chúng đang chạy **RAID 1 (gương)** hay **gộp/riêng lẻ** thì xem Disk Management hoặc BIOS/Intel RST. Nếu không phải gương thì sao lưu D: vẫn chưa an toàn trước hỏng ổ – nên chép thêm ra NAS / USB định kỳ.
- SQL Server Express chỉ dùng tối đa 1 GB RAM cho bộ nhớ đệm và 4 nhân, nên 32 GB RAM dư rất nhiều; không cần chỉnh.
- Muốn đổi ổ dữ liệu: gắn ổ mới, chạy `CongCu\CHUYEN_DU_LIEU_SANG_O_CUNG.bat`.
- Chuyển máy lần sau: xem [HUONG_DAN_CAI_DAT.md](HUONG_DAN_CAI_DAT.md).
