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
| Ảnh (bộ đếm / check sheet / xử lý bất thường / lỗi đúc) | `D:\MES_Anh\<Mục>\<năm>\<tháng>` – mục `BoDemShot`, `CheckSheet`, `XuLyBatThuong`, `LoiDuc` (`AnhDir` trong `Web\MesWeb.exe.config`; chưa ghi = `MES_Anh` cùng chỗ với `PhotoDir` cũ). Trước 26/11/2026 là `D:\MES_AnhBoDem` – MesWeb tự chuyển sang khi khởi động |
| Báo cáo shot khách hàng | `D:\MES_BaoCaoShot` (`ShotReportDir`) |

Quy tắc chọn ổ: `Scripts\OLuuTru.ps1` – chỉ ổ cứng cố định, thứ tự E: → D: → ổ khác → C:, **không bao giờ chọn USB / CD**.

## Lưu ý

- Hai ổ Toshiba 2 TB là **ổ Dynamic, volume D: kiểu Mirror (RAID 1 phần mềm của Windows)** – xác nhận bằng `diskpart` 25/11/2026. Lúc kiểm tra trạng thái là **Rebuild** (gương đang đồng bộ lại), chưa đủ dự phòng cho đến khi chuyển sang Healthy (xem Disk Management). Gương không thay cho sao lưu: vẫn nên chép `D:\MES_Backup` ra NAS / USB định kỳ.
- Grafana 13.3.1 cài 25/11/2026 (cổng 3000, đủ 7 dashboard, nguồn dữ liệu MES OK). Lần đầu đăng nhập `admin / admin` rồi **đổi mật khẩu ngay**.
- SQL Server Express chỉ dùng tối đa 1 GB RAM cho bộ nhớ đệm và 4 nhân, nên 32 GB RAM dư rất nhiều; không cần chỉnh.
- Muốn đổi ổ dữ liệu: gắn ổ mới, chạy `CongCu\CHUYEN_DU_LIEU_SANG_O_CUNG.bat`.
- Chuyển máy lần sau: xem [HUONG_DAN_CAI_DAT.md](HUONG_DAN_CAI_DAT.md).
