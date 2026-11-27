/* 47_SumitomoChinhNhan.sql - (27/11/2026) Chỉnh theo dữ liệu thật máy B-09 sau khi gửi danh sách mã (đối chiếu màn hình Z-INJ):
   - P306 lực kẹp: máy gửi kN (3796) → Scale 0.101972 lưu tf như màn hình (384–397 tf); đổi luôn giá trị kN đã ghi (> 1000).
   - Tốc độ / vị trí phun V0–V4 / S0–S4 = các cột 1st, 2nd, 3rd, 4th, V-P trên màn hình (B-09: 28/45/45/35/30 mm/s; 135/95/45/35/23.5 mm).
   - Giá trị OFF trên màn hình máy gửi -0.01. T320 = 4.29 trùng thời gian đóng khuôn – chưa rõ nghĩa.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
DECLARE @L TABLE (ParamName NVARCHAR(100), Label NVARCHAR(200));
INSERT INTO @L VALUES
 (N'SetFillSpeed3', N'[Cài đặt] Tốc độ phun 1st (mm/s)'), (N'SetFillSpeed4', N'[Cài đặt] Tốc độ phun 2nd (mm/s)'),
 (N'SetFillSpeed5', N'[Cài đặt] Tốc độ phun 3rd (mm/s)'), (N'SetFillSpeed6', N'[Cài đặt] Tốc độ phun 4th (mm/s)'),
 (N'SetFillSpeed7', N'[Cài đặt] Tốc độ phun cuối – tới V-P (mm/s)'),
 (N'SetFillPos3', N'[Cài đặt] Vị trí phun 1st (mm)'), (N'SetFillPos4', N'[Cài đặt] Vị trí phun 2nd (mm)'),
 (N'SetFillPos5', N'[Cài đặt] Vị trí phun 3rd (mm)'), (N'SetFillPos6', N'[Cài đặt] Vị trí phun 4th (mm)'),
 (N'SetFillPos7', N'[Cài đặt] Vị trí chuyển V-P (mm)'),
 (N'ClampForceAct', N'Lực kẹp khuôn thực tế (tf)'),
 (N'CycleTimeAct_s', N'T320 (s) – chưa rõ, bằng thời gian đóng khuôn');
UPDATE p SET p.Label = l.Label FROM dbo.ParamLabel p JOIN @L l ON l.ParamName = p.ParamName WHERE p.Label <> l.Label;
PRINT N'ParamLabel: sửa ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' tên.';
GO
DECLARE @cfg NVARCHAR(MAX), @i NVARCHAR(10);
SELECT @cfg = ConfigJson FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III';
SELECT @i = j.[key] FROM OPENJSON(@cfg, '$.Tags') j WHERE JSON_VALUE(j.[value], '$.Code') = N'P306' AND JSON_VALUE(j.[value], '$.Scale') IS NULL;
IF @i IS NOT NULL
BEGIN
    SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @i + '].Unit', N'tf');
    SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @i + '].Desc', N'Lực kẹp khuôn thực tế (tf) – máy gửi kN × 0.101972 (B-09: 3796 kN = 387 tf, màn hình 384–397 tf)');
    SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @i + '].Scale', CAST(0.101972 AS DECIMAL(12,6)));
    UPDATE dbo.MachineTemplate SET ConfigJson = @cfg WHERE Code = N'SUMITOMO-III';
    PRINT N'Mẫu SUMITOMO-III: P306 thêm Scale 0.101972 (tf).';
END
ELSE PRINT N'Mẫu SUMITOMO-III: P306 đã có Scale – bỏ qua.';
GO
DECLARE @k FLOAT = 0.101972;
UPDATE s SET Params = JSON_MODIFY(s.Params, '$.ClampForceAct', CAST(ROUND(TRY_CAST(JSON_VALUE(s.Params, '$.ClampForceAct') AS FLOAT) * @k, 1) AS DECIMAL(12,1)))
FROM dbo.Shot s JOIN dbo.Machine m ON m.MachineId = s.MachineId
WHERE m.TemplateCode = N'SUMITOMO-III' AND ISJSON(s.Params) = 1 AND TRY_CAST(JSON_VALUE(s.Params, '$.ClampForceAct') AS FLOAT) > 1000;
PRINT N'Shot: đổi lực kẹp ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng sang tf.';
UPDATE s SET Params = JSON_MODIFY(s.Params, '$.ClampForceAct', CAST(ROUND(TRY_CAST(JSON_VALUE(s.Params, '$.ClampForceAct') AS FLOAT) * @k, 1) AS DECIMAL(12,1)))
FROM dbo.Sample s JOIN dbo.Machine m ON m.MachineId = s.MachineId
WHERE m.TemplateCode = N'SUMITOMO-III' AND ISJSON(s.Params) = 1 AND TRY_CAST(JSON_VALUE(s.Params, '$.ClampForceAct') AS FLOAT) > 1000;
UPDATE p SET Value = ROUND(p.Value * @k, 1) FROM dbo.ParamCurrent p JOIN dbo.Machine m ON m.MachineId = p.MachineId
WHERE m.TemplateCode = N'SUMITOMO-III' AND p.ParamName = N'ClampForceAct' AND p.Value > 1000;
GO
