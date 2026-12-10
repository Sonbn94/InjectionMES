-- ============================================================================
-- 96_Mold24_TenSumi.sql
-- Đổi tên 3 tag FANUC MOLD 24i cho trùng tag Sumitomo cùng nghĩa (10/12/2026):
--   PlastTime_s -> ChargeTime_s | VPPosAct_mm -> ChargeEnd_mm | PeakPress -> InjPressPeak
--   1. MachineTemplate ROBOSHOT-S2000I : ConfigJson.Mold24.Cols cột 6 / 9 / 15.
--   2. dbo.Shot.Params (Ts >= 2026-12-10, chỉ máy không phải Sumitomo): đổi khóa JSON.
--   3. dbo.ParamCurrent : đổi ParamName cũ -> mới, xóa dòng cũ còn sót.
--   4. dbo.ParamLabel   : xóa nhãn tên cũ khi không còn máy dùng.
-- Idempotent: chạy lại được (Collector nạp cấu hình mới trong <= 60 s, chạy lần 2 dọn nốt).
-- ============================================================================
USE MES;
GO
SET NOCOUNT ON;

/* ---------- 1. mẫu máy ---------- */
IF OBJECT_ID(N'dbo.MachineTemplate') IS NOT NULL
BEGIN
    UPDATE dbo.MachineTemplate
       SET ConfigJson = JSON_MODIFY(JSON_MODIFY(JSON_MODIFY(ConfigJson,
               '$.Mold24.Cols."6"', N'ChargeTime_s'),
               '$.Mold24.Cols."9"', N'InjPressPeak'),
               '$.Mold24.Cols."15"', N'ChargeEnd_mm')
     WHERE Code = N'ROBOSHOT-S2000I' AND ISJSON(ConfigJson) = 1
       AND JSON_QUERY(ConfigJson, '$.Mold24') IS NOT NULL;
    PRINT N'96: MachineTemplate ROBOSHOT-S2000I cập nhật ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' mẫu';
END

/* ---------- 2. dbo.Shot.Params ---------- */
IF OBJECT_ID(N'dbo.Shot') IS NOT NULL
BEGIN
    UPDATE dbo.Shot
       SET Params = REPLACE(REPLACE(REPLACE(Params,
               N'"PlastTime_s":', N'"ChargeTime_s":'),
               N'"VPPosAct_mm":', N'"ChargeEnd_mm":'),
               N'"PeakPress":',   N'"InjPressPeak":')
     WHERE Ts >= '2026-12-10'
       AND (Params LIKE N'%"PlastTime[_]s":%' OR Params LIKE N'%"VPPosAct[_]mm":%' OR Params LIKE N'%"PeakPress":%')
       AND MachineId NOT IN (SELECT MachineId FROM dbo.ParamCurrent WHERE ParamName = N'TempH301');
    PRINT N'96: Shot.Params đổi khóa ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' dòng';
END
IF OBJECT_ID(N'dbo.Sample') IS NOT NULL
BEGIN
    UPDATE dbo.Sample
       SET Params = REPLACE(REPLACE(REPLACE(Params,
               N'"PlastTime_s":', N'"ChargeTime_s":'),
               N'"VPPosAct_mm":', N'"ChargeEnd_mm":'),
               N'"PeakPress":',   N'"InjPressPeak":')
     WHERE Ts >= '2026-12-10'
       AND (Params LIKE N'%"PlastTime[_]s":%' OR Params LIKE N'%"VPPosAct[_]mm":%' OR Params LIKE N'%"PeakPress":%')
       AND MachineId NOT IN (SELECT MachineId FROM dbo.ParamCurrent WHERE ParamName = N'TempH301');
    PRINT N'96: Sample.Params đổi khóa ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' dòng';
END

/* ---------- 3. dbo.ParamCurrent ---------- */
IF OBJECT_ID(N'dbo.ParamCurrent') IS NOT NULL
BEGIN
    DECLARE @map TABLE (Old nvarchar(120), New nvarchar(120));
    INSERT @map VALUES (N'PlastTime_s', N'ChargeTime_s'), (N'VPPosAct_mm', N'ChargeEnd_mm'), (N'PeakPress', N'InjPressPeak');

    UPDATE c SET ParamName = m.New
      FROM dbo.ParamCurrent c
      JOIN @map m ON m.Old = c.ParamName
     WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamCurrent x WHERE x.MachineId = c.MachineId AND x.ParamName = m.New);
    PRINT N'96: ParamCurrent đổi tên ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' dòng';

    DELETE c FROM dbo.ParamCurrent c JOIN @map m ON m.Old = c.ParamName;
    PRINT N'96: ParamCurrent xóa dòng tên cũ còn sót ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' dòng';
END

/* ---------- 4. dbo.ParamLabel ---------- */
IF OBJECT_ID(N'dbo.ParamLabel') IS NOT NULL
BEGIN
    DELETE l FROM dbo.ParamLabel l
     WHERE l.ParamName IN (N'PlastTime_s', N'VPPosAct_mm', N'PeakPress')
       AND NOT EXISTS (SELECT 1 FROM dbo.ParamCurrent c WHERE c.ParamName = l.ParamName);
    PRINT N'96: ParamLabel xóa ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' nhãn tên cũ';
END
GO

/* ---------- 5. kiểm ---------- */
SELECT COUNT(*) AS ShotConKhoaCu FROM dbo.Shot
 WHERE Ts >= '2026-12-10'
   AND (Params LIKE N'%"PlastTime[_]s":%' OR Params LIKE N'%"VPPosAct[_]mm":%' OR Params LIKE N'%"PeakPress":%');
SELECT JSON_QUERY(ConfigJson, '$.Mold24') AS Mold24 FROM dbo.MachineTemplate WHERE Code = N'ROBOSHOT-S2000I';
GO
