SET NOCOUNT ON;
PRINT N'Định nghĩa tag InjDelay trong ConfigJson (đúng: Scale 0.0001):';
SELECT m.Code AS May, JSON_VALUE(t.value, '$.Area') + JSON_VALUE(t.value, '$.Address') AS DiaChi, JSON_VALUE(t.value, '$.Scale') AS Scale
FROM dbo.Machine m CROSS APPLY OPENJSON(m.ConfigJson, '$.Tags') t
WHERE m.Protocol = 'Focas' AND ISJSON(m.ConfigJson) = 1 AND JSON_VALUE(t.value, '$.Name') = N'InjDelay' ORDER BY m.Code;
PRINT N'Giá trị đọc được (sau 1 phút; đúng = số giây trên màn hình máy, vd 0.1):';
SELECT m.Code AS May, pc.Value, pc.UpdatedAt FROM dbo.ParamCurrent pc JOIN dbo.Machine m ON m.MachineId = pc.MachineId
WHERE pc.ParamName = N'InjDelay' ORDER BY m.Code;
