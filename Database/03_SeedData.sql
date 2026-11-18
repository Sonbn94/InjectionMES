/* =====================================================================
   InjectionMES – 03_SeedData.sql
   Dữ liệu ban đầu: tên trạng thái, ca, lý do dừng, 20 máy FANUC mẫu.
   Chạy 1 lần. Sửa lại cho đúng thực tế bằng MesAdmin hoặc SSMS.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;

/* Trạng thái máy (màu dùng cho Grafana) */
MERGE dbo.StatusName AS t
USING (VALUES (0, N'Mất kết nối', 'gray'),
              (1, N'Chạy',        'green'),
              (2, N'Dừng',        'yellow'),
              (3, N'Lỗi',         'red')) AS s(Status, Name, Color)
ON t.Status = s.Status
WHEN MATCHED THEN UPDATE SET Name = s.Name, Color = s.Color
WHEN NOT MATCHED THEN INSERT (Status, Name, Color) VALUES (s.Status, s.Name, s.Color);

/* Ca làm việc: 2 ca 12 giờ (sửa thành 3 ca 8 giờ nếu xưởng chạy 3 ca) */
IF NOT EXISTS (SELECT 1 FROM dbo.Shift)
BEGIN
    INSERT dbo.Shift (Name, StartTime, EndTime) VALUES (N'Ca ngày', '08:00', '20:00'), (N'Ca đêm', '20:00', '08:00');
    INSERT dbo.ShiftBreak (ShiftId, Name, StartTime, EndTime)
    SELECT ShiftId, N'Nghỉ trưa', '12:00', '13:00' FROM dbo.Shift WHERE Name = N'Ca ngày'
    UNION ALL
    SELECT ShiftId, N'Nghỉ đêm', '00:00', '01:00' FROM dbo.Shift WHERE Name = N'Ca đêm';
END

/* Lý do dừng */
MERGE dbo.StopReason AS t
USING (VALUES
    ('KHUON',  N'Thay khuôn / chỉnh khuôn',       N'Khuôn',     0),
    ('KHUONKH',N'Thay khuôn theo kế hoạch',       N'Khuôn',     1),
    ('VATLIEU',N'Chờ / thiếu vật liệu, sấy liệu', N'Vật liệu',  0),
    ('MAYHONG',N'Hỏng máy, chờ sửa',              N'Máy',       0),
    ('BAOTRI', N'Bảo trì định kỳ',                N'Máy',       1),
    ('CHATLUONG',N'Xử lý lỗi chất lượng',         N'Chất lượng',0),
    ('NHANSU', N'Thiếu người vận hành',           N'Con người', 0),
    ('KHONGKH',N'Không có kế hoạch sản xuất',     N'Kế hoạch',  1),
    ('KHAC',   N'Lý do khác',                     N'Khác',      0)
) AS s(Code, Name, Category, IsPlanned)
ON t.Code = s.Code
WHEN NOT MATCHED THEN INSERT (Code, Name, Category, IsPlanned) VALUES (s.Code, s.Name, s.Category, s.IsPlanned);

/* 20 máy FANUC S-2000i: IM-01 .. IM-20, IP 192.168.10.11 .. .30
   ConfigJson: bản đồ PMC THẬT của ROBOSHOT S-2000i (CNC 31i-A BL05), xác minh 2026-11-13 trên 3 máy
   (192.168.1.25/.35/.38). Chỉ thông số SETTING (Kind=Setpoint → ParamChange) + bộ đếm shot D8232.
   Chu kỳ: không có trong PMC → collector tự tính từ khoảng cách giữa 2 shot. Xem RoboshotCollector\CLAUDE.md. */
IF NOT EXISTS (SELECT 1 FROM dbo.Machine)
BEGIN
    DECLARE @cfg nvarchar(max) = N'{
  "Port": 8193,
  "TimeoutSec": 5,
  "ScrewDiameter": 36,
  "PressRefDiameter": 36,
  "UseCncStatus": true,
  "ShotCounterTag": "ShotCount",
  "CycleTimeTag": "",
  "AutoModeTag": "",
  "AlarmTag": "",
  "ReadAlarmMessages": true,
  "SampleIntervalSec": 60,
  "Tags": [
    { "Name": "ShotCount", "Source": "Pmc", "Area": "D", "Address": 8232, "DataType": "Long", "Kind": "Process" },
    { "Name": "InjAccel", "Source": "Pmc", "Area": "D", "Address": 296, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "InjAccelMode", "Source": "Pmc", "Area": "D", "Address": 298, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "InjSteps", "Source": "Pmc", "Area": "D", "Address": 128, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "SwitchMode", "Source": "Pmc", "Area": "D", "Address": 129, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "InjSpeed1", "Source": "Pmc", "Area": "D", "Address": 132, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed2", "Source": "Pmc", "Area": "D", "Address": 136, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed3", "Source": "Pmc", "Area": "D", "Address": 140, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed4", "Source": "Pmc", "Area": "D", "Address": 144, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed5", "Source": "Pmc", "Area": "D", "Address": 148, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed6", "Source": "Pmc", "Area": "D", "Address": 152, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed7", "Source": "Pmc", "Area": "D", "Address": 156, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed8", "Source": "Pmc", "Area": "D", "Address": 160, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed9", "Source": "Pmc", "Area": "D", "Address": 164, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjSpeed10", "Source": "Pmc", "Area": "D", "Address": 168, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "InjPos1", "Source": "Pmc", "Area": "D", "Address": 212, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos2", "Source": "Pmc", "Area": "D", "Address": 216, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos3", "Source": "Pmc", "Area": "D", "Address": 220, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos4", "Source": "Pmc", "Area": "D", "Address": 224, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos5", "Source": "Pmc", "Area": "D", "Address": 228, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos6", "Source": "Pmc", "Area": "D", "Address": 232, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos7", "Source": "Pmc", "Area": "D", "Address": 236, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos8", "Source": "Pmc", "Area": "D", "Address": 240, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPos9", "Source": "Pmc", "Area": "D", "Address": 244, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "VPPos", "Source": "Pmc", "Area": "D", "Address": 252, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPressMax", "Source": "Pmc", "Area": "D", "Address": 272, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldSteps", "Source": "Pmc", "Area": "D", "Address": 300, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "HoldPress1", "Source": "Pmc", "Area": "D", "Address": 332, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldPress2", "Source": "Pmc", "Area": "D", "Address": 336, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldPress3", "Source": "Pmc", "Area": "D", "Address": 340, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldPress4", "Source": "Pmc", "Area": "D", "Address": 344, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldPress5", "Source": "Pmc", "Area": "D", "Address": 348, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldPress6", "Source": "Pmc", "Area": "D", "Address": 352, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "HoldTime1", "Source": "Pmc", "Area": "D", "Address": 304, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "HoldTime2", "Source": "Pmc", "Area": "D", "Address": 308, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "HoldTime3", "Source": "Pmc", "Area": "D", "Address": 312, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "HoldTime4", "Source": "Pmc", "Area": "D", "Address": 316, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "HoldTime5", "Source": "Pmc", "Area": "D", "Address": 320, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "HoldTime6", "Source": "Pmc", "Area": "D", "Address": 324, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "PreRecPress", "Source": "Pmc", "Area": "D", "Address": 356, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "PreRecTime", "Source": "Pmc", "Area": "D", "Address": 328, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjTimeMax", "Source": "Pmc", "Area": "D", "Address": 276, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "HoldSpeedMax", "Source": "Pmc", "Area": "D", "Address": 368, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "ManRecPos", "Source": "Pmc", "Area": "D", "Address": 496, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "ManBackPress", "Source": "Pmc", "Area": "D", "Address": 488, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "ManScrewRpm", "Source": "Pmc", "Area": "D", "Address": 492, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "RecSteps", "Source": "Pmc", "Area": "D", "Address": 396, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "RecOnOff", "Source": "Pmc", "Area": "D", "Address": 398, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "BackPress1", "Source": "Pmc", "Area": "D", "Address": 428, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "BackPress2", "Source": "Pmc", "Area": "D", "Address": 432, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "BackPress3", "Source": "Pmc", "Area": "D", "Address": 436, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "BackPress4", "Source": "Pmc", "Area": "D", "Address": 440, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "BackPress5", "Source": "Pmc", "Area": "D", "Address": 444, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "BackPress6", "Source": "Pmc", "Area": "D", "Address": 448, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "ScrewRpm1", "Source": "Pmc", "Area": "D", "Address": 400, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "ScrewRpm2", "Source": "Pmc", "Area": "D", "Address": 404, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "ScrewRpm3", "Source": "Pmc", "Area": "D", "Address": 408, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "ScrewRpm4", "Source": "Pmc", "Area": "D", "Address": 412, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "ScrewRpm5", "Source": "Pmc", "Area": "D", "Address": 416, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "ScrewRpm6", "Source": "Pmc", "Area": "D", "Address": 420, "DataType": "Long", "Scale": 0.0277777778, "Kind": "Setpoint" },
    { "Name": "RecSwitchPos", "Source": "Pmc", "Area": "D", "Address": 452, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "RecPos1", "Source": "Pmc", "Area": "D", "Address": 456, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "RecPos2", "Source": "Pmc", "Area": "D", "Address": 460, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "RecPos3", "Source": "Pmc", "Area": "D", "Address": 464, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "RecPos4", "Source": "Pmc", "Area": "D", "Address": 468, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "RecPos5", "Source": "Pmc", "Area": "D", "Address": 472, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "Decompress", "Source": "Pmc", "Area": "D", "Address": 476, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "DecompSpeed", "Source": "Pmc", "Area": "D", "Address": 480, "DataType": "Long", "Scale": 0.0166666667, "Kind": "Setpoint" },
    { "Name": "CoolTime", "Source": "Pmc", "Area": "T", "Address": 264, "DataType": "MsSec", "Kind": "Setpoint" },
    { "Name": "RecStroke", "Source": "Pmc", "Area": "D", "Address": 972, "DataType": "Long", "Scale": 0.01, "Kind": "Setpoint" },
    { "Name": "TempNozzle", "Source": "Pmc", "Area": "D", "Address": 650, "DataType": "Word", "Scale": 0.0555555556, "Offset": -17.7777778, "Kind": "Setpoint" },
    { "Name": "TempN1", "Source": "Pmc", "Area": "D", "Address": 680, "DataType": "Word", "Scale": 0.0555555556, "Offset": -17.7777778, "Kind": "Setpoint" },
    { "Name": "TempN2", "Source": "Pmc", "Area": "D", "Address": 690, "DataType": "Word", "Scale": 0.0555555556, "Offset": -17.7777778, "Kind": "Setpoint" },
    { "Name": "TempN3", "Source": "Pmc", "Area": "D", "Address": 700, "DataType": "Word", "Scale": 0.0555555556, "Offset": -17.7777778, "Kind": "Setpoint" },
    { "Name": "TempHopper", "Source": "Pmc", "Area": "D", "Address": 740, "DataType": "Word", "Scale": 0.0555555556, "Offset": -17.7777778, "Kind": "Setpoint" },
    { "Name": "EjectFwdTime", "Source": "Pmc", "Area": "T", "Address": 26, "DataType": "Word", "Scale": 0.008, "Kind": "Setpoint" },
    { "Name": "EjectDelay", "Source": "Pmc", "Area": "T", "Address": 24, "DataType": "Word", "Scale": 0.008, "Kind": "Setpoint" },
    { "Name": "EjectRetWait", "Source": "Pmc", "Area": "T", "Address": 28, "DataType": "Word", "Scale": 0.008, "Kind": "Setpoint" },
    { "Name": "MoldOpenDelay", "Source": "Pmc", "Area": "T", "Address": 68, "DataType": "Word", "Scale": 0.008, "Kind": "Setpoint" },
    { "Name": "MoldProtectTime", "Source": "Pmc", "Area": "T", "Address": 20, "DataType": "Word", "Scale": 0.008, "Kind": "Setpoint" },
    { "Name": "ClampForce", "Source": "Pmc", "Area": "D", "Address": 1218, "DataType": "Word", "Scale": 0.1, "Kind": "Setpoint" },
    { "Name": "MoldClosePos1", "Source": "Pmc", "Area": "R", "Address": 744, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "MoldProtectPos", "Source": "Pmc", "Area": "R", "Address": 748, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "MoldTouchPos", "Source": "Pmc", "Area": "R", "Address": 752, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "MoldOpenPos1", "Source": "Pmc", "Area": "R", "Address": 872, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "MoldOpenPos2", "Source": "Pmc", "Area": "R", "Address": 876, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "MoldOpenPos3", "Source": "Pmc", "Area": "R", "Address": 880, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "MoldOpenFull", "Source": "Pmc", "Area": "R", "Address": 884, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "InjPAlarmMode", "Source": "Pmc", "Area": "D", "Address": 130, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "InjPressAlarm", "Source": "Pmc", "Area": "D", "Address": 284, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" },
    { "Name": "InjDelay", "Source": "Pmc", "Area": "T", "Address": 66, "DataType": "Word", "Scale": 0.0001, "Kind": "Setpoint" },
    { "Name": "MoldCloseSteps", "Source": "Pmc", "Area": "D", "Address": 1152, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "MoldOpenSteps", "Source": "Pmc", "Area": "D", "Address": 1154, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "EjectMode", "Source": "Pmc", "Area": "D", "Address": 1184, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "EjectStartMode", "Source": "Pmc", "Area": "D", "Address": 1188, "DataType": "Byte", "Kind": "Setpoint" },
    { "Name": "EjectStartPos", "Source": "Pmc", "Area": "D", "Address": 1164, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" },
    { "Name": "EjectForceMax", "Source": "Pmc", "Area": "D", "Address": 3068, "DataType": "UWord", "Scale": -0.00152587890625, "Offset": 100, "Round": 0, "Kind": "Setpoint" },
    { "Name": "EjectForceMax2", "Source": "Pmc", "Area": "D", "Address": 3070, "DataType": "UWord", "Scale": -0.00152587890625, "Offset": 100, "Round": 0, "Kind": "Setpoint" },
    { "Name": "HeatScrewOn", "Source": "Pmc", "Area": "D", "Address": 5500, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "HeatSyncMode", "Source": "Pmc", "Area": "D", "Address": 5862, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "HeatNozzleOn", "Source": "Pmc", "Area": "D", "Address": 5518, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "HeatN1On", "Source": "Pmc", "Area": "D", "Address": 5548, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "HeatN2On", "Source": "Pmc", "Area": "D", "Address": 5558, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "HeatN3On", "Source": "Pmc", "Area": "D", "Address": 5568, "DataType": "Word", "Kind": "Setpoint" },
    { "Name": "HeatHopperOn", "Source": "Pmc", "Area": "D", "Address": 5608, "DataType": "Word", "Kind": "Setpoint" }
  ],
  "Blocks": []
}';
    DECLARE @i int = 1;
    WHILE @i <= 20
    BEGIN
        INSERT dbo.Machine (Code, Name, Brand, Model, Area, IpAddress, Protocol, ConfigJson, Enabled, SortOrder)
        VALUES (N'IM-' + RIGHT('0' + CAST(@i AS varchar(2)), 2),
                N'Máy đúc ' + CAST(@i AS nvarchar(3)),
                N'FANUC', N'ROBOSHOT S-2000i',
                CASE WHEN @i <= 10 THEN N'Dãy A' ELSE N'Dãy B' END,
                '192.168.10.' + CAST(10 + @i AS varchar(3)),
                'Focas', @cfg,
                0,          -- TẮT sẵn: bật từng máy sau khi đã kiểm tra địa chỉ PMC
                @i);
        SET @i += 1;
    END
END

/* Khuôn mẫu (xóa / sửa theo thực tế) */
IF NOT EXISTS (SELECT 1 FROM dbo.Mold)
    INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'KHUON-MAU', N'Sản phẩm mẫu', 2, 22.0);

PRINT N'03_SeedData: xong';
GO
