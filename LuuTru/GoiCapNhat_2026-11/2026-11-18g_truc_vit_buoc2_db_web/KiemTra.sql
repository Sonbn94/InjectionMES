SET NOCOUNT ON;
PRINT N'Đường kính trục vít + số tag từng máy FANUC:';
SELECT Code AS May, IpAddress AS Ip, JSON_VALUE(ConfigJson, '$.ScrewDiameter') AS TrucVit, JSON_VALUE(ConfigJson, '$.PressRefDiameter') AS ChuanD,
       (SELECT COUNT(*) FROM OPENJSON(ConfigJson, '$.Tags')) AS SoTag,
       (SELECT JSON_VALUE(value, '$.Area') + JSON_VALUE(value, '$.Address') FROM OPENJSON(ConfigJson, '$.Tags') WHERE JSON_VALUE(value, '$.Name') = N'MoldOpenFull') AS MoldOpenFull,
       Enabled
FROM dbo.Machine WHERE Protocol = 'Focas' ORDER BY Code;
PRINT N'Giá trị các thông số mới đã đọc được (sau khi Collector chạy 1 phút):';
SELECT m.Code AS May, pc.ParamName, pc.Value, pc.UpdatedAt
FROM dbo.ParamCurrent pc JOIN dbo.Machine m ON m.MachineId = pc.MachineId
WHERE pc.ParamName IN (N'InjPAlarmMode', N'InjPressAlarm', N'InjDelay', N'MoldCloseSteps', N'MoldOpenSteps', N'EjectMode', N'EjectStartMode', N'EjectStartPos',
      N'EjectForceMax', N'EjectForceMax2', N'HeatScrewOn', N'HeatSyncMode', N'HeatNozzleOn', N'HeatN1On', N'HeatN2On', N'HeatN3On', N'HeatHopperOn', N'HoldPress1')
ORDER BY m.Code, pc.ParamName;
