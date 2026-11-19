SET NOCOUNT ON;
PRINT N'Tag lực đẩy có "Round" (đúng: 0):';
SELECT m.Code AS May, JSON_VALUE(t.value, '$.Name') AS Tag, JSON_VALUE(t.value, '$.Round') AS [Round]
FROM dbo.Machine m CROSS APPLY OPENJSON(m.ConfigJson, '$.Tags') t
WHERE m.Protocol = 'Focas' AND ISJSON(m.ConfigJson) = 1 AND JSON_VALUE(t.value, '$.Name') LIKE N'EjectForceMax%' ORDER BY m.Code;
PRINT N'Giá trị áp suất / lực đẩy hiện tại (sau 1 phút; đúng = số nguyên):';
SELECT m.Code AS May, pc.ParamName, pc.Value, pc.UpdatedAt FROM dbo.ParamCurrent pc JOIN dbo.Machine m ON m.MachineId = pc.MachineId
WHERE pc.ParamName LIKE N'%Press%' OR pc.ParamName LIKE N'EjectForceMax%' ORDER BY m.Code, pc.ParamName;
