SET NOCOUNT ON;
PRINT N'Định nghĩa tag lực đẩy trong ConfigJson:';
SELECT m.Code AS May, JSON_VALUE(t.value, '$.Name') AS Tag, JSON_VALUE(t.value, '$.Scale') AS Scale, JSON_VALUE(t.value, '$.Offset') AS Offset
FROM dbo.Machine m CROSS APPLY OPENJSON(m.ConfigJson, '$.Tags') t
WHERE m.Protocol = 'Focas' AND ISJSON(m.ConfigJson) = 1 AND JSON_VALUE(t.value, '$.Name') LIKE N'EjectForceMax%'
ORDER BY m.Code, Tag;
PRINT N'Giá trị đọc được (sau khi Collector chạy 1 phút, đúng = % trên màn hình máy):';
SELECT m.Code AS May, pc.ParamName, pc.Value, pc.UpdatedAt
FROM dbo.ParamCurrent pc JOIN dbo.Machine m ON m.MachineId = pc.MachineId
WHERE pc.ParamName LIKE N'EjectForceMax%' ORDER BY m.Code, pc.ParamName;
