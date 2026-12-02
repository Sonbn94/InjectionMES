/* =====================================================================
   InjectionMES – DoHienTrang.sql
   Đo hiện trạng sử dụng MES (CHỈ SELECT, KHÔNG trả tên người / UserName / FullName).
   Lưu ý: Dữ liệu thời gian trong DB MES lưu theo giờ địa phương (UTC+7).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

DECLARE @now   datetime2(0) = SYSDATETIME();
DECLARE @today date         = CAST(@now AS date);
DECLARE @d1    datetime2(0) = DATEADD(day, -1, @now);
DECLARE @d7    datetime2(0) = DATEADD(day, -7, @now);
DECLARE @d30   datetime2(0) = DATEADD(day, -30, @now);
DECLARE @dt7   date         = DATEADD(day, -7, @today);
DECLARE @dt30  date         = DATEADD(day, -30, @today);

/* ---------------------------------------------------------------------
   1. Tài khoản theo Role
   --------------------------------------------------------------------- */
PRINT N'== 1. Tài khoản theo Role';
SELECT Role,
       COUNT(*) AS TongTaiKhoan,
       SUM(CASE WHEN Active = 1 THEN 1 ELSE 0 END) AS DangHoatDong,
       SUM(CASE WHEN LastLogin >= @d1 THEN 1 ELSE 0 END) AS DangNhap1Ngay,
       SUM(CASE WHEN LastLogin >= @d7 THEN 1 ELSE 0 END) AS DangNhap7Ngay,
       SUM(CASE WHEN LastLogin >= @d30 THEN 1 ELSE 0 END) AS DangNhap30Ngay
FROM dbo.AppUser
GROUP BY Role
ORDER BY CASE Role WHEN 'Admin' THEN 1 WHEN 'Engineer' THEN 2 WHEN 'Supervisor' THEN 3 ELSE 4 END;

/* ---------------------------------------------------------------------
   2. Máy đúc (tổng hợp & phân theo hãng / giao thức / khu vực)
   --------------------------------------------------------------------- */
PRINT N'== 2. Máy đúc – Tổng quan';
SELECT COUNT(*) AS TongMay,
       SUM(CASE WHEN m.Enabled = 1 THEN 1 ELSE 0 END) AS MayDangBat,
       SUM(CASE WHEN l.LastUpdate >= @d1 THEN 1 ELSE 0 END) AS MayCoDuLieu24h,
       SUM(CASE WHEN l.LastShotTime >= @d1 THEN 1 ELSE 0 END) AS MayCoShot24h
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId;

PRINT N'== 2b. Máy đúc – Theo hãng / giao thức / khu vực';
SELECT m.Brand AS Hang,
       ISNULL(t.Protocol, N'(chưa gán mẫu)') AS GiaoThuc,
       ISNULL(NULLIF(LTRIM(RTRIM(m.Area)), N''), N'(chưa gán khu vực)') AS KhuVuc,
       COUNT(*) AS TongMay,
       SUM(CASE WHEN m.Enabled = 1 THEN 1 ELSE 0 END) AS MayDangBat,
       SUM(CASE WHEN l.LastUpdate >= @d1 THEN 1 ELSE 0 END) AS MayCoDuLieu24h
FROM dbo.Machine m
LEFT JOIN dbo.MachineTemplate t ON t.Code = m.TemplateCode
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
GROUP BY m.Brand, t.Protocol, ISNULL(NULLIF(LTRIM(RTRIM(m.Area)), N''), N'(chưa gán khu vực)')
ORDER BY m.Brand, GiaoThuc, KhuVuc;

/* ---------------------------------------------------------------------
   3. Ca làm việc & giờ nghỉ
   --------------------------------------------------------------------- */
PRINT N'== 3. Ca làm việc (Shift)';
SELECT ShiftId,
       Name AS TenCa,
       CONVERT(varchar(5), StartTime, 108) AS GioBatDau,
       CONVERT(varchar(5), EndTime, 108) AS GioKetThuc,
       CASE WHEN EndTime <= StartTime THEN 1 ELSE 0 END AS CaQuaDem,
       Active
FROM dbo.Shift
ORDER BY ShiftId;

PRINT N'== 3b. Giờ nghỉ trong ca (ShiftBreak)';
SELECT sb.Id,
       sb.ShiftId,
       s.Name AS TenCa,
       sb.Name AS TenGioNghi,
       CONVERT(varchar(5), sb.StartTime, 108) AS GioBatDau,
       CONVERT(varchar(5), sb.EndTime, 108) AS GioKetThuc
FROM dbo.ShiftBreak sb
JOIN dbo.Shift s ON s.ShiftId = sb.ShiftId
ORDER BY sb.ShiftId, sb.StartTime;

/* ---------------------------------------------------------------------
   4. Hoạt động 7 ngày & 30 ngày gần nhất (giờ địa phương UTC+7)
   --------------------------------------------------------------------- */
PRINT N'== 4a. Dừng máy & tỷ lệ đã gán lý do (7 ngày và 30 ngày)';
WITH iv AS (
    SELECT e.Status,
           e.StartTime,
           e.ReasonCode,
           ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), @now) AS EndTime
    FROM dbo.StatusEvent e
    WHERE e.StartTime >= @d30
)
SELECT Khoang.TenKhoang,
       COUNT(iv.StartTime) AS SoSuKienDungLoi,
       SUM(CASE WHEN iv.ReasonCode IS NOT NULL THEN 1 ELSE 0 END) AS SoSuKienDaGanLyDo,
       CAST(100.0 * SUM(CASE WHEN iv.ReasonCode IS NOT NULL THEN 1 ELSE 0 END) / NULLIF(COUNT(iv.StartTime), 0) AS decimal(5,1)) AS TyLeSuKienPct,
       CAST(ISNULL(SUM(DATEDIFF(second, iv.StartTime, iv.EndTime)), 0) / 60.0 AS decimal(12,1)) AS TongPhutDungLoi,
       CAST(ISNULL(SUM(CASE WHEN iv.ReasonCode IS NOT NULL THEN DATEDIFF(second, iv.StartTime, iv.EndTime) ELSE 0 END), 0) / 60.0 AS decimal(12,1)) AS PhutDaGanLyDo,
       CAST(100.0 * SUM(CASE WHEN iv.ReasonCode IS NOT NULL THEN DATEDIFF(second, iv.StartTime, iv.EndTime) ELSE 0 END)
            / NULLIF(SUM(DATEDIFF(second, iv.StartTime, iv.EndTime)), 0) AS decimal(5,1)) AS TyLePhutPct
FROM (VALUES (N'7 ngày', @d7), (N'30 ngày', @d30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN iv ON iv.StartTime >= Khoang.TuNgay AND iv.Status IN (2, 3)
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

PRINT N'== 4b. Check sheet (7 ngày và 30 ngày)';
WITH cs_expect AS (
    SELECT s.Id AS SheetId,
           (SELECT COUNT(*) FROM OPENJSON(v.Definition, '$.slots')) AS SlotCount,
           (SELECT COUNT(*) FROM OPENJSON(v.Definition, '$.items')) AS ItemCount
    FROM dbo.CsSheet s
    JOIN dbo.CsTemplateVer v ON v.Id = s.VerId
    WHERE s.WorkDate >= @dt30
)
SELECT Khoang.TenKhoang,
       COUNT(DISTINCT s.Id) AS SoPhieu,
       COUNT(DISTINCT CASE WHEN sl.SheetId IS NOT NULL THEN CONCAT(sl.SheetId, '|', sl.SlotKey) END) AS SoCotDaDien,
       SUM(CASE WHEN sl.SheetId IS NOT NULL AND sl.NotApplicable = 0 THEN 1 ELSE 0 END) AS SoCotApDung,
       SUM(CASE WHEN sl.IsLate = 1 THEN 1 ELSE 0 END) AS SoCotDienBu,
       SUM(CASE WHEN sl.ConfirmedAt IS NOT NULL THEN 1 ELSE 0 END) AS SoCotDaXacNhan,
       ISNULL(SUM(res.SoODien), 0) AS SoODaDien,
       ISNULL(SUM(res.SoONG), 0) AS SoONG,
       CAST(100.0 * ISNULL(SUM(res.SoODien), 0)
            / NULLIF(SUM(DISTINCT_EXP.TongOKyVong), 0) AS decimal(5,1)) AS TyLeODienTrenPhieuPct
FROM (VALUES (N'7 ngày', @dt7), (N'30 ngày', @dt30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN dbo.CsSheet s ON s.WorkDate >= Khoang.TuNgay
LEFT JOIN dbo.CsSlot sl ON sl.SheetId = s.Id
OUTER APPLY (
    SELECT COUNT(*) AS SoODien,
           SUM(CASE WHEN r.Status = 'NG' THEN 1 ELSE 0 END) AS SoONG
    FROM dbo.CsResult r
    WHERE r.SheetId = s.Id AND r.SlotKey = sl.SlotKey
) res
OUTER APPLY (
    SELECT CASE WHEN sl.NotApplicable = 1 THEN 0 ELSE ISNULL(ce.ItemCount, 0) END AS TongOKyVong
    FROM cs_expect ce
    WHERE ce.SheetId = s.Id
) DISTINCT_EXP
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

PRINT N'== 4c. Thay khuôn ghi nhận (7 ngày và 30 ngày)';
SELECT Khoang.TenKhoang,
       COUNT(mc.Id) AS TongLanThayKhuon,
       SUM(CASE WHEN mc.MoldId IS NOT NULL THEN 1 ELSE 0 END) AS SoLanLap,
       SUM(CASE WHEN mc.MoldId IS NULL THEN 1 ELSE 0 END) AS SoLanThao
FROM (VALUES (N'7 ngày', @d7), (N'30 ngày', @d30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN dbo.MoldChange mc ON mc.StartTime >= Khoang.TuNgay
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

PRINT N'== 4d. Nhập số shot khuôn & số đang chờ (7 ngày, 30 ngày và tồn hiện tại)';
SELECT Khoang.TenKhoang,
       SUM(CASE WHEN c.Status <> 'Missing' THEN 1 ELSE 0 END) AS SoLanNhapShot,
       SUM(CASE WHEN c.Status <> 'Missing' AND c.Kind = 'Mount' THEN 1 ELSE 0 END) AS KhiLap,
       SUM(CASE WHEN c.Status <> 'Missing' AND c.Kind = 'Unmount' THEN 1 ELSE 0 END) AS KhiThao,
       SUM(CASE WHEN c.Status <> 'Missing' AND c.Kind = 'Check' THEN 1 ELSE 0 END) AS DocKiemTra,
       SUM(CASE WHEN c.Status <> 'Missing' AND c.Kind = 'Maint' THEN 1 ELSE 0 END) AS BaoDuong,
       (SELECT COUNT(*) FROM dbo.MoldCounter x WHERE x.Status = 'Pending') AS DangChoXacNhanLech,
       (SELECT COUNT(*) FROM dbo.MoldCounter x WHERE x.Status = 'Missing') AS DangChoNhapThieuSo
FROM (VALUES (N'7 ngày', @d7), (N'30 ngày', @d30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN dbo.MoldCounter c ON c.ReadAt >= Khoang.TuNgay
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

PRINT N'== 4e. Hàng NG ghi nhận (7 ngày và 30 ngày)';
SELECT Khoang.TenKhoang,
       COUNT(r.Id) AS SoBanGhiNG,
       ISNULL(SUM(r.Qty), 0) AS TongSoLuongNG
FROM (VALUES (N'7 ngày', @dt7), (N'30 ngày', @dt30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN dbo.Reject r ON r.ShiftDate >= Khoang.TuNgay
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

PRINT N'== 4f. Báo lỗi / góp ý (7 ngày, 30 ngày và tồn hiện tại)';
SELECT Khoang.TenKhoang,
       COUNT(b.Id) AS TongBaoLoi,
       SUM(CASE WHEN b.Status = N'Moi' THEN 1 ELSE 0 END) AS Moi,
       SUM(CASE WHEN b.Status = N'DaDuyet' THEN 1 ELSE 0 END) AS DaDuyet,
       SUM(CASE WHEN b.Status = N'DangSua' THEN 1 ELSE 0 END) AS DangSua,
       SUM(CASE WHEN b.Status = N'DaSua' THEN 1 ELSE 0 END) AS DaSua,
       SUM(CASE WHEN b.Status = N'TuChoi' THEN 1 ELSE 0 END) AS TuChoi
FROM (VALUES (N'7 ngày', @d7), (N'30 ngày', @d30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN dbo.BugReport b ON b.CreatedAt >= Khoang.TuNgay
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

PRINT N'== 4g. Kế hoạch sản xuất ca – PlanShift (7 ngày và 30 ngày)';
SELECT Khoang.TenKhoang,
       COUNT(p.ItemCode) AS SoDongKhCa,
       COUNT(DISTINCT p.ShiftDate) AS SoNgayCoKh,
       ISNULL(SUM(CAST(p.PlanQty AS bigint)), 0) AS TongSanLuongKeHoach
FROM (VALUES (N'7 ngày', @dt7), (N'30 ngày', @dt30)) Khoang(TenKhoang, TuNgay)
LEFT JOIN dbo.PlanShift p ON p.ShiftDate >= Khoang.TuNgay
GROUP BY Khoang.TenKhoang, Khoang.TuNgay
ORDER BY Khoang.TuNgay DESC;

/* ---------------------------------------------------------------------
   5. Hoạt động ghi 7 ngày gần nhất theo Role (KHÔNG trả tên người)
   --------------------------------------------------------------------- */
PRINT N'== 5. Thao tác ghi 7 ngày gần nhất theo Role';
WITH ops AS (
    SELECT N'AuditLog' AS Nguon, a.UserName FROM dbo.AuditLog a WHERE a.Ts >= @d7
    UNION ALL
    SELECT N'DowntimeReasonLog', d.UserName FROM dbo.DowntimeReasonLog d WHERE d.Ts >= @d7 AND d.Source <> 'auto'
    UNION ALL
    SELECT N'MoldChange', mc.CreatedBy FROM dbo.MoldChange mc WHERE mc.CreatedAt >= @d7
    UNION ALL
    SELECT N'MoldCounter (ghi)', c.CreatedBy FROM dbo.MoldCounter c WHERE c.CreatedAt >= @d7 AND c.Status <> 'Missing'
    UNION ALL
    SELECT N'MoldCounter (xác nhận)', c.ConfirmedBy FROM dbo.MoldCounter c WHERE c.ConfirmedAt >= @d7 AND c.ConfirmedBy IS NOT NULL
    UNION ALL
    SELECT N'CsSlot (điền)', sl.FilledBy FROM dbo.CsSlot sl WHERE sl.FilledAt >= @d7
    UNION ALL
    SELECT N'CsSlot (xác nhận)', sl.ConfirmedBy FROM dbo.CsSlot sl WHERE sl.ConfirmedAt >= @d7 AND sl.ConfirmedBy IS NOT NULL
    UNION ALL
    SELECT N'Reject', r.EnteredBy FROM dbo.Reject r WHERE r.EnteredAt >= @d7
    UNION ALL
    SELECT N'BugReport', b.CreatedBy FROM dbo.BugReport b WHERE b.CreatedAt >= @d7
    UNION ALL
    SELECT N'MachineItemRun', mir.CreatedBy FROM dbo.MachineItemRun mir WHERE mir.CreatedAt >= @d7
    UNION ALL
    SELECT N'MoldCondition (tay)', mcd.CreatedBy FROM dbo.MoldCondition mcd WHERE mcd.CreatedAt >= @d7 AND mcd.Source = 'MANUAL'
)
SELECT ISNULL(u.Role, N'(khác / hệ thống)') AS VaiTro,
       o.Nguon,
       COUNT(*) AS SoThaoTac
FROM ops o
LEFT JOIN dbo.AppUser u ON u.UserName = o.UserName
GROUP BY ISNULL(u.Role, N'(khác / hệ thống)'), o.Nguon
ORDER BY VaiTro, o.Nguon;
GO
