SET NOCOUNT ON;
PRINT N'Điều kiện đúc – kiểm tra:';
SELECT CASE WHEN OBJECT_ID(N'dbo.MoldCondition') IS NOT NULL AND OBJECT_ID(N'dbo.MoldConditionValue') IS NOT NULL AND OBJECT_ID(N'dbo.usp_MoldConditionSnapshot') IS NOT NULL
            THEN N'Bảng + thủ tục: có' ELSE N'Bảng + thủ tục: THIẾU' END AS KiemTra;
SELECT dp.permission_name AS QuyenMesApp, OBJECT_NAME(dp.major_id) AS DoiTuong FROM sys.database_permissions dp
JOIN sys.database_principals u ON u.principal_id = dp.grantee_principal_id
WHERE u.name = 'mes_app' AND OBJECT_NAME(dp.major_id) IN (N'usp_MoldConditionSnapshot', N'MoldCondition');
PRINT N'Máy đang lắp khuôn (sẽ được tự lưu khi chạy ổn định ≥ 3 shot, không đổi thông số 2 phút):';
SELECT m.Code AS May, i.StartTime AS LapTu, (SELECT COUNT(*) FROM dbo.ParamCurrent pc WHERE pc.MachineId = m.MachineId AND pc.Kind = 'Setpoint') AS SoThongSoCaiDat
FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId WHERE i.EndTime IS NULL AND i.MoldId IS NOT NULL ORDER BY m.Code;
SELECT COUNT(*) AS SoPhienBanDaLuu FROM dbo.MoldCondition;
