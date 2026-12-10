-- ============================================================================
-- 95_Mold24.sql
-- Nối dữ liệu FANUC MOLD 24i vào MES (10/12/2026):
--   Nguồn: FANUC MOLD 24i (TCP 9100), đọc bằng Collector Drivers/Mold24Server.cs.
--   Cột Promoni đã ghép với màn hình A-03 ngày 10/12/2026; áp dụng cho mọi máy
--   dùng mẫu ROBOSHOT-S2000I (đã thử 18 máy trên MES_THU cùng bố cục).
--   1. dbo.ParamLabel : thêm 12 nhãn thông số thực tế (chỉ chèn tên chưa có,
--      không ghi đè nhãn sẵn có như CycleTime_s, Cushion_mm, PlastStartPos_mm).
--   2. dbo.MachineTemplate ROBOSHOT-S2000I : ghi đè khối ConfigJson.Mold24
--      (Enabled, TempMap, Cols), giữ nguyên phần cấu hình khác.
--   3. dbo.WebSetting System : bật mold24Enabled = true.
-- Idempotent, UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
SET NOCOUNT ON;

/* ---------- 1. nhãn thông số ---------- */
IF OBJECT_ID(N'dbo.ParamLabel') IS NOT NULL
BEGIN
    DECLARE @n int;
    DECLARE @v TABLE (Ord int, ParamName nvarchar(120), GroupName nvarchar(100), Label nvarchar(300));
    INSERT @v (Ord, ParamName, GroupName, Label) VALUES
        (1,  N'InjTime_s',      N'Phun',                   N'Thời gian phun – thực tế (s)'),
        (2,  N'PeakPress',      N'Phun',                   N'Áp đỉnh – thực tế (kgf/cm²)'),
        (3,  N'VPPosAct_mm',    N'Phun',                   N'Vị trí chuyển V-P – thực tế (mm)'),
        (4,  N'VPPressAct',     N'Phun',                   N'Áp chuyển V-P – thực tế (kgf/cm²)'),
        (5,  N'Backflow_mm',    N'Phun',                   N'Dòng ngược (mm)'),
        (6,  N'PlastTime_s',    N'Lấy nhựa / làm nguội',   N'Thời gian đùn – thực tế (s)'),
        (7,  N'PlastEndPos_mm', N'Lấy nhựa / làm nguội',   N'Vị trí trục xoắn cuối định lượng (mm)'),
        (8,  N'TempNozzleAct',  N'Nhiệt độ',               N'Nhiệt độ vòi phun – thực tế (°C)'),
        (9,  N'TempN1Act',      N'Nhiệt độ',               N'Nhiệt độ xi lanh N1 – thực tế (°C)'),
        (10, N'TempN2Act',      N'Nhiệt độ',               N'Nhiệt độ xi lanh N2 – thực tế (°C)'),
        (11, N'TempN3Act',      N'Nhiệt độ',               N'Nhiệt độ xi lanh N3 – thực tế (°C)'),
        (12, N'TempHopperAct',  N'Nhiệt độ',               N'Nhiệt độ họng liệu – thực tế (°C)');

    -- SortOrder = MAX của nhóm (trước khi chèn) + thứ tự trong nhóm theo danh sách
    INSERT dbo.ParamLabel (ParamName, GroupName, Label, SortOrder)
    SELECT v.ParamName, v.GroupName, v.Label,
           ISNULL((SELECT MAX(p.SortOrder) FROM dbo.ParamLabel p WHERE p.GroupName = v.GroupName), 0)
           + ROW_NUMBER() OVER (PARTITION BY v.GroupName ORDER BY v.Ord)
    FROM @v v
    WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamLabel x WHERE x.ParamName = v.ParamName);
    SET @n = @@ROWCOUNT;
    PRINT N'95: ParamLabel thêm ' + CAST(@n AS nvarchar(10)) + N' nhãn mới';
END
ELSE
    PRINT N'95: bỏ qua ParamLabel - chưa có bảng';

/* ---------- 2. mẫu máy ROBOSHOT-S2000I: khối Mold24 ---------- */
IF OBJECT_ID(N'dbo.MachineTemplate') IS NOT NULL
BEGIN
    DECLARE @m nvarchar(max) = N'{"Enabled":true,"TempMap":{"96":"TempNozzleAct","108":"TempN1Act","114":"TempN2Act","120":"TempN3Act","138":"TempHopperAct"},"Cols":{"4":"CycleTime_s","5":"InjTime_s","6":"PlastTime_s","7":"Cushion_mm","8":"PlastEndPos_mm","9":"PeakPress","15":"VPPosAct_mm","27":"PlastStartPos_mm","72":"VPPressAct","90":"Backflow_mm"}}';
    UPDATE dbo.MachineTemplate
       SET ConfigJson = JSON_MODIFY(ConfigJson, '$.Mold24', JSON_QUERY(@m))
     WHERE Code = N'ROBOSHOT-S2000I' AND ISJSON(ConfigJson) = 1;
    PRINT N'95: MachineTemplate ROBOSHOT-S2000I cập nhật ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' mẫu';
END

/* ---------- 3. bật mold24Enabled ---------- */
IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
BEGIN
    UPDATE dbo.WebSetting
       SET Value = JSON_MODIFY(Value, '$.mold24Enabled', CAST(1 AS bit))
     WHERE Name = N'System' AND ISJSON(Value) = 1;
    PRINT N'95: WebSetting System cập nhật ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' dòng';
END
GO

/* ---------- 4. kiểm ---------- */
SELECT (SELECT COUNT(*) FROM dbo.ParamLabel WHERE ParamName IN
          (N'InjTime_s',N'PeakPress',N'VPPosAct_mm',N'VPPressAct',N'Backflow_mm',N'PlastTime_s',
           N'PlastEndPos_mm',N'TempNozzleAct',N'TempN1Act',N'TempN2Act',N'TempN3Act',N'TempHopperAct')) AS NhanMoiCo;
SELECT JSON_QUERY(ConfigJson, '$.Mold24') AS Mold24 FROM dbo.MachineTemplate WHERE Code = N'ROBOSHOT-S2000I';
SELECT JSON_VALUE(Value, '$.mold24Enabled') AS mold24Enabled FROM dbo.WebSetting WHERE Name = N'System';
GO
