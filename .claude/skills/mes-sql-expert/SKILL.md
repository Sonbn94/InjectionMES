---
name: mes-sql-expert
description: >-
  Kỹ năng chuyên sâu về SQL Server 2025 Express (.\SQLEXPRESS01, cổng 14330, DB MES,
  RCSI ON, UTC+7) và T-SQL cho dự án InjectionMES: tối ưu truy vấn OEE/báo cáo/shot,
  phân tích Execution Plan, xử lý parameter sniffing, thiết kế index tiết kiệm dung
  lượng bản Express 2025 (50 GB / 1.4 GB RAM), quản lý transaction tránh khóa Collector,
  và viết script migration idempotent chuẩn dự án. Kích hoạt khi tối ưu truy vấn chậm,
  thiết kế bảng/index/view/SP mới, hoặc kiểm tra sức khỏe DB MES.
---

# InjectionMES — Chuyên gia SQL Server & T-SQL (.\SQLEXPRESS01)

Skill này tổng hợp thực hành tốt nhất về **T-SQL & SQL Server Performance Tuning** và tùy biến trực tiếp cho môi trường **SQL Server 2025 Express** đang chạy production của **InjectionMES**.

> **Thông số môi trường bắt buộc nhớ:**
> - Instance: **`.\SQLEXPRESS01`**, cổng **`14330`** *(TUYỆT ĐỐI KHÔNG đụng `.\SQLEXPRESS` cổng `1433` của Wise Eye)*.
> - Database thật: **`MES`** (RCSI = `ON`, múi giờ xưởng **UTC+7**).
> - Giới hạn bản Express: **50 GB/DB** (SQL Server 2025 Express), **~1.4 GB RAM Buffer Pool**, tối đa 4 core/1 socket → mọi truy vấn và index phải ưu tiên **ít Logical Reads, gọn dung lượng, không quét thừa**.
> - An toàn: Mọi thử nghiệm thay đổi schema/dữ liệu phải chạy trên **`MES_THU`** (bỏ dòng `USE MES;`). Hỏi xác nhận anh Sơn trước khi đổi schema hoặc chạy lên `MES` thật.

---

## 1. Quy trình chẩn đoán & tối ưu truy vấn chậm

### Bước 1 — Đo đạc trước khi sửa (Không đoán mò)
Chạy trên bản sao `MES_THU` (hoặc `SELECT` chỉ đọc an toàn) kèm đo lường thực tế:
```sql
SET STATISTICS IO, TIME ON;
-- Câu truy vấn cần đo
SET STATISTICS IO, TIME OFF;
```
Tập trung vào **Logical Reads** (quan trọng nhất với Buffer Pool 1.4 GB của Express) và **CPU Time / Elapsed Time**, không chỉ nhìn tổng thời gian chạy 1 lần.

### Bước 2 — Nhận diện 6 "nút cổ chai" hay gặp nhất trên DB MES
1. **Predicate không SARGable trên cột thời gian (nguyên nhân #1 gây Table/Index Scan):**
   - ❌ Tránh: `WHERE CAST(ThoiGian AS DATE) = @Ngay`, `WHERE YEAR(ThoiGian) = 2026`, `WHERE DATEADD(HOUR, 7, ThoiGian) >= @Tu`.
   - ✅ Dùng khoảng nửa mở `[Tu, Den)`:
     ```sql
     WHERE ThoiGian >= @TuGio AND ThoiGian < @DenGio
     ```
     *(Giữ nguyên cột thời gian ở vế trái, tính mốc biên ở biến tham số — vừa tận dụng Index Seek vừa chuẩn xác cho ca qua đêm 00:00).*
2. **Implicit Conversion (`VARCHAR` vs `NVARCHAR`):**
   - Trong `ADO.NET` (`SqlCommand`), tránh `AddWithValue` dễ sinh `NVARCHAR(4000)` ép kiểu cột `VARCHAR`, làm hỏng Index Seek.
   - ✅ Luôn khai báo rõ `SqlDbType` và độ dài khớp schema cột (ví dụ `SqlDbType.NVarChar, 50` hoặc `SqlDbType.VarChar, 20`).
3. **Key Lookup số lượng lớn:**
   - Truy vấn lọc nhanh theo index nhưng phải nhảy về Clustered Index để lấy vài cột phụ (`SELECT *`).
   - ✅ Chỉ `SELECT` đúng cột cần dùng; cân nhắc thêm cột vào mệnh đề `INCLUDE (...)` của Nonclustered Index cho các truy vấn báo cáo/Grafana chạy lặp liên tục.
4. **Parameter Sniffing (truy vấn lúc nhanh, lúc treo trên báo cáo khoảng ngày rộng/hẹp):**
   - Xảy ra khi SP/truy vấn biên dịch plan theo 1 lần gọi (ví dụ 1 ngày / 1 máy) rồi dùng lại cho lần gọi 30 ngày / toàn xưởng.
   - ✅ Với truy vấn báo cáo phức tạp chạy tần suất vừa phải: cân nhắc `OPTION (RECOMPILE)` (tạo plan tối ưu theo từng khoảng ngày) hoặc `OPTION (OPTIMIZE FOR UNKNOWN)` nếu phân bố dữ liệu đều. **Không** gắn `OPTION (RECOMPILE)` cho truy vấn `InjectionCollector` gọi hàng trăm lần/phút.
5. **Tạo vòng lặp `CURSOR` / `WHILE` / Scalar UDF theo từng dòng shot:**
   - ✅ Chuyển sang truy vấn tập hợp (*set-based*) dùng `CTE`, `CROSS APPLY`, hoặc **Window Functions** (`ROW_NUMBER()`, `LAG()`, `LEAD()`, `SUM() OVER (PARTITION BY MayId ORDER BY ThoiGian)`).
6. **Bẫy `COUNT(*)` / `ORDER BY` / `DISTINCT` không cần thiết:**
   - Kiểm tra tồn tại dùng `IF EXISTS (SELECT 1 FROM ...)` thay vì `IF (SELECT COUNT(*) FROM ...) > 0`.
   - Phân trang luôn có `ORDER BY` xác định (kèm khóa chính làm tie-breaker) và ưu tiên keyset pagination trên bảng log/shot lớn thay vì `OFFSET` sâu.

---

## 2. Thiết kế Index phù hợp SQL Server Express

1. **Quy tắc thứ tự cột khóa (Key Columns):**
   - **Equality (`=`)** đặt trước → **Inequality (`>=`, `<`, `BETWEEN`)** đặt sau → **Sort (`ORDER BY`)** khớp hướng nếu cần.
   - Ví dụ phổ biến trên bảng dữ liệu máy/shot: `(MayId, ThoiGian)` + `INCLUDE (SoShot, TrangThai, ...)`.
2. **Cân bằng Đọc vs Ghi & Giới hạn 50 GB của Express:**
   - Các bảng được `InjectionCollector` ghi liên tục theo chu kỳ ép (shot, trạng thái máy, thông số PLC): **hạn chế tối đa số lượng Nonclustered Index** để tránh chậm ghi và phình dung lượng file `.mdf`.
   - Ưu tiên **Filtered Index** (`WHERE KetThuc IS NULL` hoặc `WHERE DangChay = 1`) cho các bảng cần tra cứu nhanh bản ghi đang mở (lệnh đang chạy, dừng máy chưa đóng, khuôn đang lắp).
   - Trước khi tạo index mới, kiểm tra các index hiện có trên bảng để **mở rộng (`INCLUDE`) hoặc gom lại** thay vì tạo chồng chéo.

---

## 3. Đồng thời (Concurrency), Transaction & RCSI

DB `MES` bật **RCSI (`READ_COMMITTED_SNAPSHOT ON`)** — đây là lợi thế lớn giúp báo cáo Web & Grafana **không bị khóa (block)** bởi `InjectionCollector` đang ghi dữ liệu, và ngược lại:
1. **Không lạm dụng `WITH (NOLOCK)`:** Vì RCSI đã chống reader-writer blocking, tránh dùng `NOLOCK` trên các truy vấn tính OEE/sản lượng/tồn kho (vì `NOLOCK` có thể đọc dữ liệu bẩn, đọc trùng hoặc bỏ sót dòng khi trang dữ liệu bị tách).
2. **Giữ Transaction thật ngắn:**
   - Mở `BEGIN TRAN` ngay sát thao tác ghi, **không** giữ transaction trong lúc gọi PLC, lưu file ảnh (`PhotoStore.Save()`), hay tính toán vòng lặp dài.
   - Luôn có `SET XACT_ABORT ON;` trong các Stored Procedure nhiều bước ghi để tự động `ROLLBACK` sạch khi gặp lỗi hoặc timeout.
3. **Phòng tránh Deadlock:**
   - Khi nhiều luồng cùng cập nhật nhiều bảng (ví dụ đổi khuôn / kết thúc lệnh / chốt ca), luôn truy cập các bảng theo **cùng một thứ tự cố định**.
   - Khối lệnh cập nhật có tranh chấp dùng `UPDLOCK, HOLDLOCK` đúng phạm vi tối thiểu (1 dòng `MayId` hoặc `KhuonId`), không khóa cả bảng.
4. **Múi giờ & Ca sản xuất:**
   - Nhất quán dùng giờ xưởng **UTC+7** theo quy ước hiện hành của DB `MES`; mọi truy vấn gom theo ca/ngày phải kiểm tra kỹ **ca qua đêm** (vắt qua `00:00`).

---

## 4. Quy chuẩn viết & kiểm thử Script SQL cho `InjectionMES`

Mọi file `.sql` mới hoặc sửa trong `Database\` phải đáp ứng đủ 6 tiêu chuẩn sau:
1. **Định dạng file:** **UTF-8 có BOM** để `sqlcmd -f 65001` không lỗi dấu tiếng Việt.
2. **Đầu file:** Ghi `USE MES;` (khi thử trên `MES_THU`, dùng `CongCu\MayChuThu\ChaySqlThu.ps1` hoặc bỏ dòng `USE MES;`).
3. **100% Idempotent (chạy lại nhiều lần không lỗi):**
   - Tạo bảng: `IF OBJECT_ID(N'dbo.TenBang', N'U') IS NULL CREATE TABLE ...`
   - Thêm cột: `IF COL_LENGTH(N'dbo.TenBang', N'TenCot') IS NULL ALTER TABLE ... ADD ...`
   - Tạo index: `IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TenBang') AND name = N'IX_...') CREATE INDEX ...`
   - View / SP / Function: dùng `CREATE OR ALTER VIEW / PROCEDURE / FUNCTION ...`
   - Dữ liệu khởi tạo / `SysSettings`: dùng `IF NOT EXISTS (...) INSERT ...` hoặc `MERGE` an toàn.
4. **Phân quyền tối thiểu (Bắt buộc):**
   - Cấp đủ `GRANT SELECT / INSERT / UPDATE / DELETE / EXECUTE` cho **`mes_app`** (ứng dụng Web/Collector) và `GRANT SELECT` cho **`mes_grafana`** (nếu Grafana cần đọc).
5. **Đăng ký thứ tự cài đặt:**
   - Thêm tên file mới vào `Database\THU_TU_CAI_DAT.txt` đúng thứ tự phụ thuộc.
6. **Cổng kiểm chứng bắt buộc:**
   - Chạy thử script trên `MES_THU` (đảm bảo chạy lần 1 thành công và **chạy lại lần 2 vẫn thành công** để chứng minh idempotent).
   - Chạy self-test (tự `ROLLBACK`, không để rác):
     ```powershell
     SQLCMD.EXE -S .\SQLEXPRESS01 -E -C -f 65001 -i C:\InjectionMES\Database\99_SelfTest.sql
     ```
     → Dòng cuối bắt buộc hiện: `=== TẤT CẢ ĐỀU ĐÚNG – dữ liệu thử đã được hủy ===`.
