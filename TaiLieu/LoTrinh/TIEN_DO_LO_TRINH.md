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
| **LT-03** | P1 | Đồng bộ tài liệu hệ thống & dọn file/thư mục cũ chồng chéo | **Hoàn thành** | 14/12/2026 | Đã cập nhật `AGENTS.md`, `TIEP_TUC.md`, `TINH_NANG.md`, `README.md`, `tim-ham\SKILL.md`; xóa 7 file `.md` chồng chéo (`PHUONG_AN_*.md`, `TaiLieu\RaSoat\*`), xóa `specs\` (17 file, đã chuyển `mau-co-san.md` → `TaiLieu\KienTruc\CHECK_SHEET_MAU_CO_SAN.md`), xóa `.specify\` (21 file Spec-Kit cũ) và `TaiLieu\_anh_tam\`. |
| **LT-04** | P1 | Rà soát & giảm 120 khối `catch {}` rỗng trong C# | **Hoàn thành (đã build)** | 14/12/2026 | Đã phân loại đủ 120 vị trí (~108 vị trí là `Close`/`Stop`/`Dispose`/`File.Delete` vô hại). Đã bổ sung log cảnh báo (`Program.Log` / `Log.Warn`) cho **12 vị trí nuốt lỗi nghiệp vụ** ở 8 file `MesWeb` (`Api.cs`, `Api.Downtime.cs`, `PlanWeek.cs`, `Auth.cs`, `MoldShot.Readings.cs`, `Vpn.cs`, `MenuLayout.cs`, `CrewOnline.cs`) và `MachineRunner.cs`. Đã build MSBuild Release x86 đạt **0 lỗi** (chưa đóng gói cài production). |
| **LT-05** | P1 | Tách module cho `MesAgent` (ưu tiên `db.py` 1.792 dòng) | **Hoàn thành (đã kiểm import)** | 14/12/2026 | Đã tách `src\MesAgent\agent\db.py` (1.792 dòng) thành 4 file theo mẫu Mixin, giữ nguyên 100% 47 method & tương thích import: `db.py` (328 dòng), `db_outbox.py` (535 dòng), `db_queries.py` (890 dòng), `db_chat.py` (90 dòng). Đã kiểm `compileall` + import toàn bộ `agent.*` đạt 0 lỗi (chưa đồng bộ sang bản runtime `C:\InjectionMES\MesAgent`). |
| **LT-06** | P2 | Bổ sung Unit Test C# (0 NuGet) cho logic tính toán lõi | **Hoàn thành** | 14/12/2026 | Đã tạo `src\MesUnitTests\` (.NET 4.8, 0 NuGet, không cần DB/PLC) + `Scripts\chay_unit_test.bat`. Đạt **10/10 PASS** (giải mã FANUC PMC, bù áp suất D32, `BuildPlan`, `SysSettings`, `MiniJson`/`JsonOut`, `Passwords` PBKDF2, `NetZone`, `LoginThrottle`, `Sql.Words`, tính toàn vẹn `Access.RouteMap`). |
| **LT-07** | P2 | Tối ưu `huongdan.html` (4,1 MB base64 → ảnh tĩnh lazy-load) | **Hoàn thành** | 14/12/2026 | Cập nhật `HuongDan\KyThuatVien\TaoFileGuiDi.ps1` để xuất bản web nhẹ `src\MesWeb\wwwroot\huongdan.html` (**4.141 KB → 69 KB**, giảm 98,3%) dùng 37 ảnh tĩnh `/huongdan-img/*` kèm `loading="lazy" decoding="async"` (0 thiếu, 0 base64 còn lại), vẫn giữ nguyên `HUONG_DAN_KY_THUAT_VIEN.html` tự chứa ảnh để gửi Zalo/email. |
| **LT-08** | P2 | Chuẩn hóa mã màu cứng trong `app.css` về CSS variables | **Hoàn thành** | 14/12/2026 | Thay **54** mã màu UI cứng ngoài `:root` sang `var(--...)` (bổ sung 6 biến `--slate-300/400/500`, `--ok-dark`, `--err-mid`, `--warn-2`), giữ nguyên 100% màu hiển thị và 79 màu đặc thù màn hình HMI FANUC / `#000`/`#111`; kiểm tra cân bằng ngoặc `1525/1525` đạt. |

---

## Nhật ký Thực hiện Chi tiết

### 14/12/2026
- **[LT-00]** Ghi nhận xác nhận của anh Sơn: DB đã backup cloud định kỳ, ảnh chưa cần backup ngoài → đóng hạng mục.
- **[LT-01]** Đã kiểm tra thực tế qua `sys.master_files` trên `localhost\SQLEXPRESS01`:
  - `MES.mdf` = 712,0 MB, `MES_log.ldf` = 648,0 MB (tổng **1,36 GB** trên ổ `C:`, còn 27,6 GB trống).
  - `MES_THU` = 1,04 GB đã đặt sẵn tại `D:\MES_THU_Data\`.
  - Kết luận: An toàn, chưa cần dừng SQL để dời ổ đĩa.
- **[LT-03]** Hoàn thành đồng bộ `AGENTS.md`, `TaiLieu\TIEP_TUC.md`, `TaiLieu\TINH_NANG.md`, `TaiLieu\README.md`, `.claude\skills\tim-ham\SKILL.md` và xóa 7 file `.md` chồng chéo (`PHUONG_AN_LY_DO_DUNG.md`, `PHUONG_AN_SHOT_KHUON.md`, `PHUONG_AN_THONG_BAO.md`, `PHUONG_AN_SAO_LUU_CLOUD.md`, `PHUONG_AN_OCR_BO_DEM.md`, `BAO_CAO_RA_SOAT_CODE_2026-11-24.md`, `RA_SOAT_COLLECTOR_SQL_2026-12.md` + thư mục rỗng `TaiLieu\RaSoat`).
- **[LT-04]** Đã rà soát toàn bộ 120 khối `catch {}` rỗng trong C#, bổ sung log cảnh báo cho 12 vị trí nuốt lỗi nghiệp vụ (8 file `MesWeb` + `MachineRunner.cs`), biên dịch MSBuild Release x86 đạt **0 lỗi** (đã commit `ccebe57` & push).
- **[LT-05]** Đã tách `src\MesAgent\agent\db.py` (1.792 dòng) thành 4 module Mixin dưới 900 dòng (`db.py` 328, `db_outbox.py` 535, `db_queries.py` 890, `db_chat.py` 90), giữ nguyên toàn bộ 47 method và tương thích import 100%. Đã kiểm tra `py_compile`, `compileall` và import toàn bộ `agent.db / db_outbox / db_queries / db_chat / runner / watcher` đạt 0 lỗi; đã làm mới `CongCu\ChiMucHam.json`. *(Ghi chú: chưa chạy các script `scripts\test_*.py` vì chúng kết nối DB thử riêng và chưa chép sang runtime `C:\InjectionMES\MesAgent`).*
- **[LT-03 bổ sung]** Theo chỉ đạo anh Sơn, đã tổng rà soát toàn bộ repo: chuyển `specs\002-electronic-checksheet\mau-co-san.md` sang `TaiLieu\KienTruc\CHECK_SHEET_MAU_CO_SAN.md`, xóa gọn `specs\` (17 file), `.specify\` (21 file Spec-Kit cũ) và thư mục ảnh tạm `TaiLieu\_anh_tam\`; cập nhật sạch liên kết trong `AGENTS.md`, `TINH_NANG.md`, `README.md`.
- **[LT-06]** Đã xây dựng bộ Unit Test C# 0 NuGet (`src\MesUnitTests\MesUnitTests.csproj`, `src\MesUnitTests\Program.cs`, `Scripts\chay_unit_test.bat`, thêm `[assembly: InternalsVisibleTo("MesUnitTests")]` vào `src\MesWeb\Program.cs`). Biên dịch MSBuild Release x86 và chạy thực tế đạt **10 PASS / 0 FAIL**.
- **[LT-07]** Đã tối ưu `src\MesWeb\wwwroot\huongdan.html` (giảm từ **4.141 KB xuống 69 KB**, -98,3%) bằng cách tách 37 ảnh ra `src\MesWeb\wwwroot\huongdan-img\` kèm `loading="lazy" decoding="async"` và cập nhật `HuongDan\KyThuatVien\TaoFileGuiDi.ps1` (vẫn giữ nguyên file gửi Zalo `HUONG_DAN_KY_THUAT_VIEN.html`).
- **[LT-08]** Đã chuẩn hóa **54** mã màu UI cứng trong `src\MesWeb\wwwroot\app.css` về biến `:root` `var(--...)` (giữ nguyên 100% giá trị hiển thị và bảng màu HMI FANUC; cân bằng ngoặc `1525/1525`, `node --check app.js/sw.js` 0 lỗi).
- **Tổng kết lộ trình & Triển khai Production (14/12/2026 10:47):** Đã hoàn thành và **cài lên production** toàn bộ **8/9 hạng mục** (`LT-00`, `LT-01`, `LT-03`, `LT-04`, `LT-05`, `LT-06`, `LT-07`, `LT-08`) qua gói `2026-12-14a_lo_trinh_lt04_08` + `2026-12-14b_mime_jpg_huongdan` (bổ sung MIME `.jpg`/`.jpeg`/`.webp` trong `WebServer.cs`). Đã kiểm chứng `MES_THU` (61 API + 4 trang × 3 cỡ = 0 lỗi) và xác minh trực tiếp production (`/api/health` OK, `/huongdan.html` 69 KB HTTP 200, `/huongdan-img/06_tong_quan.jpg` HTTP 200). Duy nhất còn **LT-02** (đổi 3 mật khẩu cũ trong lịch sử git bằng `Scripts\doi_mat_khau.bat`) chờ anh Sơn chốt thời điểm bảo trì.

### 19/12/2026
- **[Tối ưu tác vụ chạy ngầm & dọn nợ file C# > 1.000 dòng]:**
  - Lệch pha trễ khởi động 12 timer `MesWeb` (`5s, 15s, 25s, 35s, 45s, 55s, 70s, 85s, 100s, 130s, 165s, 300s`), xóa 4 cụm nổ cùng lúc.
  - Đưa `PhotoStore.MigrateOld()` và `LoginThrottle.Seed()` sang nền (`ThreadPool`) để không chặn `ServiceBase.OnStart()`.
  - Cache hàm `Installed()` trong `Backup.cs` và `Notify.cs` (bỏ ~5.760 truy vấn `SELECT OBJECT_ID` thừa/ngày).
  - Thêm khóa `Interlocked` chống chồng cho `BackupApi.Tick()` và `PhotoStore.CleanOld()`.
  - Giới hạn song song tối đa 8 luồng ping (`Parallel.ForEach MaxDegreeOfParallelism = 8`, trần 20s) trong `CommMonitor.cs`, sửa chuỗi log cứng `"45 ngày"` / `"90 ngày"` sang đúng biến cài đặt `keep` / `keepNotifyDays`.
  - Tách 4 tệp C# vượt 1.000 dòng về < 1.000 dòng (`100%` tệp C# toàn dự án < 1.000 dòng): `Api.Downtime.cs` (774) + `Api.Downtime.Unassigned.cs` (725), `Analysis.cs` (982) + `Analysis.Cycles.cs` (364), `ShotReport.Formats.cs` (565) + `ShotReport.Formats.Uil.cs` (591), `MoldShot.Readings.cs` (716) + `MoldShot.Readings.Crud.cs` (332).
  - Sửa kèm lỗi tràn dọc bảng lịch sử chu kỳ chuẩn trên điện thoại 375px (`app.css`: bọc `.cyc-hist .tablewrap { max-height: 260px; }` trong `@media (min-width: 761px)`).
  - Kiểm thử đạt: MSBuild Release x86 0 lỗi, Unit Test **11/11 PASS**, `ChuTrinh.ps1` **7 trang × 3 cỡ – 0 lỗi**, `KiemTraApi.mjs` **61 endpoint + 5 bảo mật – 0 lỗi**.
