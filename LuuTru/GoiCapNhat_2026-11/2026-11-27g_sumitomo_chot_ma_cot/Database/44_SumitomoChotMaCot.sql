/* 44_SumitomoChotMaCot.sql - (27/11/2026) Chốt nghĩa mã cột máy Sumitomo SE450HDZ (đối chiếu màn hình Z-INJ / TEMP máy B-09 lúc 12:47 với shot 2145454 / 2145455).
   - Đổi nhãn hiển thị (ParamLabel) + mô tả / đơn vị trong mẫu SUMITOMO-III. GIỮ NGUYÊN tên thông số (Name).
   - S302 (ChargeEnd_mm) thật ra là VỊ TRÍ CHUYỂN V-P; S301 (S301_mm) là VỊ TRÍ BẮT ĐẦU PHUN; H307 là nhiệt nước họng liệu (Water).
   - P300 máy gửi MPa (212,03) – màn hình máy hiện kgf/cm² (2162). anh Sơn 27/11 chọn lưu kgf/cm² như màn hình:
     Tag P300 thêm Scale 10.19716 (Collector tự nạp lại khi mẫu đổi) + đổi dữ liệu InjPressPeak cũ của máy SUMITOMO-III (Shot, Sample, ParamCurrent).
     Chỉ đổi giá trị <= 400 (vùng MPa; áp kgf/cm² thật luôn lớn hơn nhiều) → chạy lại không đổi 2 lần, và bắt được shot ghi theo MPa trong lúc Collector chưa nạp lại.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
DECLARE @L TABLE (ParamName NVARCHAR(100), GroupName NVARCHAR(100), Label NVARCHAR(200));
INSERT INTO @L VALUES
 (N'InjTime_s',     N'Phun',     N'Thời gian phun – Fill time (s)'),
 (N'ChargeTime_s',  N'Lấy nhựa / làm nguội', N'Thời gian định lượng – Plast time (s)'),
 (N'VpTime_s',      N'Phun',     N'Thời gian tới chuyển V-P (s)'),
 (N'Cushion_mm',    N'Phun',     N'Đệm – Cushion pos (mm)'),
 (N'CushionEnd_mm', N'Giữ áp',   N'Vị trí cuối giữ áp – Hold end pos (mm)'),
 (N'ChargeEnd_mm',  N'Phun',     N'Vị trí chuyển V-P – V-P switch pos (mm)'),
 (N'S301_mm',       N'Phun',     N'Vị trí bắt đầu phun – Fill start pos (mm)'),
 (N'InjPressPeak',  N'Phun',     N'Áp phun đỉnh – Fill peak pres (kgf/cm²)'),
 (N'TempH301',      N'Nhiệt độ', N'Nhiệt vùng 1 (sau, gần phễu)'),
 (N'TempH302',      N'Nhiệt độ', N'Nhiệt vùng 2'),
 (N'TempH304',      N'Nhiệt độ', N'Nhiệt vùng 4'),
 (N'TempH305',      N'Nhiệt độ', N'Nhiệt vùng 5 (trước, gần đầu phun)'),
 (N'TempH306',      N'Nhiệt độ', N'Nhiệt H306 (vùng không dùng, 0)'),
 (N'TempH307',      N'Nhiệt độ', N'Nhiệt nước họng liệu – Water');
UPDATE p SET p.GroupName = l.GroupName, p.Label = l.Label
FROM dbo.ParamLabel p JOIN @L l ON l.ParamName = p.ParamName
WHERE p.GroupName <> l.GroupName OR p.Label <> l.Label;
PRINT N'ParamLabel: đã cập nhật ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn.';
GO
UPDATE dbo.MachineTemplate SET ConfigJson = JSON_MODIFY(ConfigJson, '$.Tags', JSON_QUERY(N'[
    { "Name": "ShotCount", "Code": "C300", "Unit": "shot", "Kind": "Process", "Desc": "Bộ đếm shot tổng của máy (xác nhận)" },
    { "Name": "CycleTime_s", "Code": "T300", "Unit": "s", "Kind": "Process", "Desc": "Cycle time (xác nhận màn hình Z-INJ)" },
    { "Name": "InjTime_s", "Code": "T301", "Unit": "s", "Kind": "Process", "Desc": "Fill time – thời gian phun (xác nhận Z-INJ 3.576)" },
    { "Name": "ChargeTime_s", "Code": "T302", "Unit": "s", "Kind": "Process", "Desc": "Plast time – lần định lượng chuẩn bị cho shot này (làm sau shot trước) (xác nhận Z-INJ)" },
    { "Name": "VpTime_s", "Code": "T306", "Unit": "s", "Kind": "Process", "Desc": "Thời gian tới chuyển V-P, 2 số lẻ (≈ Fill time; suy luận)" },
    { "Name": "T307_s", "Code": "T307", "Unit": "s", "Kind": "Process", "Desc": "Chưa rõ, luôn 0.00" },
    { "Name": "Cushion_mm", "Code": "S303", "Unit": "mm", "Kind": "Process", "Desc": "Cushion pos – đệm (xác nhận Z-INJ)" },
    { "Name": "CushionEnd_mm", "Code": "S304", "Unit": "mm", "Kind": "Process", "Desc": "Hold end pos – vị trí cuối giữ áp (xác nhận Z-INJ)" },
    { "Name": "ChargeEnd_mm", "Code": "S302", "Unit": "mm", "Kind": "Process", "Desc": "V-P switch pos – vị trí chuyển V-P (xác nhận Z-INJ 23.50; tên cũ giữ để không đổi dữ liệu)" },
    { "Name": "S301_mm", "Code": "S301", "Unit": "mm", "Kind": "Process", "Desc": "Fill start pos – vị trí bắt đầu phun = kết thúc định lượng (xác nhận Z-INJ 160.00)" },
    { "Name": "InjPressPeak", "Code": "P300", "Scale": 10.19716, "Unit": "kgf/cm²", "Kind": "Process", "Desc": "Fill peak pres – áp phun đỉnh kgf/cm² như màn hình máy (máy gửi MPa × 10.19716; xác nhận 212,03 MPa = 2162)" },
    { "Name": "TempH301", "Code": "H301", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng 1 (sau, gần phễu) (xác nhận TEMP)" },
    { "Name": "TempH302", "Code": "H302", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng 2 (xác nhận TEMP)" },
    { "Name": "TempH304", "Code": "H304", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng 4 (vùng 3/4/5 cùng 290 °C – theo số thứ tự)" },
    { "Name": "TempH305", "Code": "H305", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng 5, gần đầu phun (theo số thứ tự)" },
    { "Name": "TempH306", "Code": "H306", "Unit": "°C", "Kind": "Process", "Desc": "Vùng không dùng (0.0)" },
    { "Name": "TempH307", "Code": "H307", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt nước làm mát họng liệu – Water (xác nhận TEMP 51.8)" },
    { "Name": "III1", "Code": "III1", "Kind": "Process", "Desc": "Cờ iii #1, chưa rõ" },
    { "Name": "III2", "Code": "III2", "Kind": "Process", "Desc": "Cờ iii #2, chưa rõ" },
    { "Name": "III3", "Code": "III3", "Kind": "Process", "Desc": "Cờ iii #3, chưa rõ" }
]'))
WHERE Code = N'SUMITOMO-III' AND ConfigJson NOT LIKE N'%10.19716%';
PRINT N'Mẫu SUMITOMO-III: đã cập nhật ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';
GO
/* đổi áp phun đỉnh đã lưu từ MPa sang kgf/cm² (chỉ máy dùng mẫu SUMITOMO-III, chỉ giá trị <= 400) */
DECLARE @k FLOAT = 10.19716, @n INT;
DECLARE @m TABLE (MachineId INT PRIMARY KEY);
INSERT INTO @m SELECT MachineId FROM dbo.Machine WHERE TemplateCode = N'SUMITOMO-III';
UPDATE s SET Params = JSON_MODIFY(s.Params, '$.InjPressPeak', CAST(ROUND(TRY_CAST(JSON_VALUE(s.Params, '$.InjPressPeak') AS FLOAT) * @k, 1) AS DECIMAL(12,1)))
FROM dbo.Shot s JOIN @m m ON m.MachineId = s.MachineId
WHERE ISJSON(s.Params) = 1 AND TRY_CAST(JSON_VALUE(s.Params, '$.InjPressPeak') AS FLOAT) BETWEEN 0.001 AND 400;
SET @n = @@ROWCOUNT; PRINT N'Shot: đổi ' + CAST(@n AS NVARCHAR(10)) + N' dòng sang kgf/cm².';
UPDATE s SET Params = JSON_MODIFY(s.Params, '$.InjPressPeak', CAST(ROUND(TRY_CAST(JSON_VALUE(s.Params, '$.InjPressPeak') AS FLOAT) * @k, 1) AS DECIMAL(12,1)))
FROM dbo.Sample s JOIN @m m ON m.MachineId = s.MachineId
WHERE ISJSON(s.Params) = 1 AND TRY_CAST(JSON_VALUE(s.Params, '$.InjPressPeak') AS FLOAT) BETWEEN 0.001 AND 400;
SET @n = @@ROWCOUNT; PRINT N'Sample: đổi ' + CAST(@n AS NVARCHAR(10)) + N' dòng sang kgf/cm².';
UPDATE p SET Value = ROUND(p.Value * @k, 1)
FROM dbo.ParamCurrent p JOIN @m m ON m.MachineId = p.MachineId
WHERE p.ParamName = N'InjPressPeak' AND p.Value BETWEEN 0.001 AND 400;
SET @n = @@ROWCOUNT; PRINT N'ParamCurrent: đổi ' + CAST(@n AS NVARCHAR(10)) + N' dòng sang kgf/cm².';
GO
