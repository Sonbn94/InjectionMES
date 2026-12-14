# Lộ trình Cải tiến & Tiến độ Thực hiện InjectionMES

> **Khởi tạo:** 14/12/2026 · **Báo cáo gốc:** [DANH_GIA_DU_AN_2026-12-14.md](DANH_GIA_DU_AN_2026-12-14.md)
> **Nguyên tắc thực hiện:** Làm lần lượt từng hạng mục theo thứ tự ưu tiên; cập nhật trạng thái và bằng chứng kiểm chứng ngay sau mỗi bước; hỏi xác nhận anh Sơn trước mọi thao tác có rủi ro production (đổi mật khẩu, dừng dịch vụ, sửa SQL/Collector).

---

## Tổng quan Tiến độ

| Mã | Ưu tiên | Hạng mục | Trạng thái | Cập nhật | Ghi chú / Kết quả |
|---|---|---|---|---|---|
| **LT-00** | P0 | Sao lưu DB ra ngoài máy chủ (Cloud/Offsite) | **Không cần làm (Đã có)** | 14/12/2026 | Anh Sơn xác nhận: DB đã sao lưu cloud rồi; ảnh chưa cần sao lưu ngoài. |
| **LT-01** | P0 | Kiểm tra dung lượng DB `MES` / `MES_THU` trên ổ `C:` | **Hoàn thành** | 14/12/2026 | `MES` chỉ **1,36 GB** (712 MB data + 648 MB log) trên ổ `C:` (trống 27,6 GB); `MES_THU` đã nằm ở `D:\MES_THU_Data\`. Chưa cần dời DB — chỉ theo dõi khi `C:` < 10 GB hoặc `MES` > 10 GB. |
| **LT-02** | P0 | Đổi 3 mật khẩu cũ còn trong lịch sử Git | **Chờ anh Sơn duyệt** | 14/12/2026 | Dùng `Scripts\doi_mat_khau.bat` (liên quan mật khẩu thật & dịch vụ production, chỉ chạy khi anh Sơn chốt thời điểm). |
| **LT-03** | P1 | Đồng bộ tài liệu hệ thống & dọn file `.md` chồng chéo | **Hoàn thành** | 14/12/2026 | Đã cập nhật `AGENTS.md`, `TIEP_TUC.md`, `TINH_NANG.md`, `README.md`, `tim-ham\SKILL.md`; đã xóa **7 file `.md` chồng chéo** (5 `PHUONG_AN_*.md` cũ + 2 file `TaiLieu\RaSoat\*` cũ và thư mục rỗng `RaSoat`). Riêng `constitution.md` giữ nguyên chờ anh Sơn duyệt nâng version. |
| **LT-04** | P1 | Rà soát & giảm 120 khối `catch {}` rỗng trong C# | **Hoàn thành (đã build)** | 14/12/2026 | Đã phân loại đủ 120 vị trí (~108 vị trí là `Close`/`Stop`/`Dispose`/`File.Delete` vô hại). Đã bổ sung log cảnh báo (`Program.Log` / `Log.Warn`) cho **12 vị trí nuốt lỗi nghiệp vụ** ở 8 file `MesWeb` (`Api.cs`, `Api.Downtime.cs`, `PlanWeek.cs`, `Auth.cs`, `MoldShot.Readings.cs`, `Vpn.cs`, `MenuLayout.cs`, `CrewOnline.cs`) và `MachineRunner.cs`. Đã build MSBuild Release x86 đạt **0 lỗi** (chưa đóng gói cài production). |
| **LT-05** | P1 | Tách module cho `MesAgent` (ưu tiên `db.py` 1.792 dòng) | **Chưa làm** | — | Tách `agent/db.py` thành các module theo miền nghiệp vụ, chạy lại toàn bộ 8 file unit test Python của `MesAgent` để đảm bảo 0 hồi quy. |
| **LT-06** | P2 | Bổ sung Unit Test C# (0 NuGet) cho logic tính toán lõi | **Chưa làm** | — | Viết console test runner nhẹ kiểm thử OEE, SMED, bù shot, quy đổi FANUC/Modbus. |
| **LT-07** | P2 | Tối ưu `huongdan.html` (4,1 MB base64 → ảnh tĩnh lazy-load) | **Chưa làm** | — | Giảm dung lượng tải trên điện thoại 4G/VPN mà vẫn giữ nút xuất bản gửi đi cho KTV. |
| **LT-08** | P2 | Chuẩn hóa ~448 mã màu cứng trong `app.css` về CSS variables | **Chưa làm** | — | Thực hiện kèm các đợt chỉnh UI hoặc một đợt tách riêng và kiểm thử giao diện 5 cỡ màn hình. |

---

## Nhật ký Thực hiện Chi tiết

### 14/12/2026
- **[LT-00]** Ghi nhận xác nhận của anh Sơn: DB đã backup cloud định kỳ, ảnh chưa cần backup ngoài → đóng hạng mục.
- **[LT-01]** Đã kiểm tra thực tế qua `sys.master_files` trên `localhost\SQLEXPRESS01`:
  - `MES.mdf` = 712,0 MB, `MES_log.ldf` = 648,0 MB (tổng **1,36 GB** trên ổ `C:`, còn 27,6 GB trống).
  - `MES_THU` = 1,04 GB đã đặt sẵn tại `D:\MES_THU_Data\`.
  - Kết luận: An toàn, chưa cần dừng SQL để dời ổ đĩa.
- **[LT-03]** Hoàn thành đồng bộ `AGENTS.md`, `TaiLieu\TIEP_TUC.md`, `TaiLieu\TINH_NANG.md`, `TaiLieu\README.md`, `.claude\skills\tim-ham\SKILL.md` và xóa 7 file `.md` chồng chéo (`PHUONG_AN_LY_DO_DUNG.md`, `PHUONG_AN_SHOT_KHUON.md`, `PHUONG_AN_THONG_BAO.md`, `PHUONG_AN_SAO_LUU_CLOUD.md`, `PHUONG_AN_OCR_BO_DEM.md`, `BAO_CAO_RA_SOAT_CODE_2026-11-24.md`, `RA_SOAT_COLLECTOR_SQL_2026-12.md` + thư mục rỗng `TaiLieu\RaSoat`).
- **[LT-04]** Đã rà soát toàn bộ 120 khối `catch {}` rỗng trong C#, bổ sung log cảnh báo cho 12 vị trí nuốt lỗi nghiệp vụ (8 file `MesWeb` + `MachineRunner.cs`), biên dịch MSBuild Release x86 đạt **0 lỗi**. *(Lưu ý: mới build tại `bin\Release`, chưa cài lên production — sẽ gộp đóng gói sau khi xong đợt hoặc khi anh Sơn chốt).*
- **Bước kế tiếp dự kiến:** **LT-05** (Tách `src\MesAgent\agent\db.py` 1.792 dòng thành các module nhỏ và chạy toàn bộ 8 file unit test Python của `MesAgent`).
