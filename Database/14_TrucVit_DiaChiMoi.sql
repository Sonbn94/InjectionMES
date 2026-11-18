/* 14_TrucVit_DiaChiMoi.sql – (18/11/2026) cập nhật ConfigJson các máy FANUC đang có trong DB:
   1. "ScrewDiameter" (đường kính trục vít, mm) + "PressRefDiameter" (36): máy chưa khai báo => 36;
      máy có trong bảng @ds bên dưới => đặt theo bảng (192.168.10.11 / 192.168.1.11 = D32).
      Collector nhân mọi tag áp suất với (PressRefDiameter / ScrewDiameter)^2  (D32 => x1.2656: 869 -> 1100).
   2. MoldOpenFull: D1164 -> R884 (cùng giá trị, đã xác minh); D1164 dùng cho EjectStartPos.
   3. Thêm 17 tag mới (anh Sơn 18/11) nếu máy chưa có tag cùng tên – tag đã có thì GIỮ NGUYÊN.
   Chạy lại nhiều lần không sao. Máy sửa ConfigJson bằng tay vẫn giữ các phần khác.
   Cần SQL Server 2016+ (OPENJSON / JSON_MODIFY), DB compatibility level >= 130. */
USE MES;
GO
SET NOCOUNT ON;
IF (SELECT compatibility_level FROM sys.databases WHERE name = DB_NAME()) < 130
BEGIN
    RAISERROR(N'14_TrucVit_DiaChiMoi: DB MES có compatibility level < 130, không dùng được OPENJSON.', 16, 1);
    RETURN;
END

DECLARE @ds TABLE (Ip varchar(50) PRIMARY KEY, D int NOT NULL);     -- máy có trục vít KHÁC 36 mm
INSERT @ds VALUES ('192.168.10.11', 32), ('192.168.1.11', 32);

DECLARE @new TABLE (Ord int PRIMARY KEY, Name nvarchar(64) NOT NULL, J nvarchar(400) NOT NULL);
INSERT @new VALUES
    (1, N'InjPAlarmMode', N'{ "Name": "InjPAlarmMode", "Source": "Pmc", "Area": "D", "Address": 130, "DataType": "Byte", "Kind": "Setpoint" }'),
    (2, N'InjPressAlarm', N'{ "Name": "InjPressAlarm", "Source": "Pmc", "Area": "D", "Address": 284, "DataType": "Long", "Scale": 0.00038810685, "Offset": -1302.25063, "Kind": "Setpoint" }'),
    (3, N'InjDelay', N'{ "Name": "InjDelay", "Source": "Pmc", "Area": "T", "Address": 66, "DataType": "Word", "Scale": 0.0001, "Kind": "Setpoint" }'),
    (4, N'MoldCloseSteps', N'{ "Name": "MoldCloseSteps", "Source": "Pmc", "Area": "D", "Address": 1152, "DataType": "Byte", "Kind": "Setpoint" }'),
    (5, N'MoldOpenSteps', N'{ "Name": "MoldOpenSteps", "Source": "Pmc", "Area": "D", "Address": 1154, "DataType": "Byte", "Kind": "Setpoint" }'),
    (6, N'EjectMode', N'{ "Name": "EjectMode", "Source": "Pmc", "Area": "D", "Address": 1184, "DataType": "Byte", "Kind": "Setpoint" }'),
    (7, N'EjectStartMode', N'{ "Name": "EjectStartMode", "Source": "Pmc", "Area": "D", "Address": 1188, "DataType": "Byte", "Kind": "Setpoint" }'),
    (8, N'EjectStartPos', N'{ "Name": "EjectStartPos", "Source": "Pmc", "Area": "D", "Address": 1164, "DataType": "Long", "Scale": 0.001, "Kind": "Setpoint" }'),
    (9, N'EjectForceMax', N'{ "Name": "EjectForceMax", "Source": "Pmc", "Area": "D", "Address": 3068, "DataType": "UWord", "Scale": -0.00152587890625, "Offset": 100, "Round": 0, "Kind": "Setpoint" }'),
    (10, N'EjectForceMax2', N'{ "Name": "EjectForceMax2", "Source": "Pmc", "Area": "D", "Address": 3070, "DataType": "UWord", "Scale": -0.00152587890625, "Offset": 100, "Round": 0, "Kind": "Setpoint" }'),
    (11, N'HeatScrewOn', N'{ "Name": "HeatScrewOn", "Source": "Pmc", "Area": "D", "Address": 5500, "DataType": "Word", "Kind": "Setpoint" }'),
    (12, N'HeatSyncMode', N'{ "Name": "HeatSyncMode", "Source": "Pmc", "Area": "D", "Address": 5862, "DataType": "Word", "Kind": "Setpoint" }'),
    (13, N'HeatNozzleOn', N'{ "Name": "HeatNozzleOn", "Source": "Pmc", "Area": "D", "Address": 5518, "DataType": "Word", "Kind": "Setpoint" }'),
    (14, N'HeatN1On', N'{ "Name": "HeatN1On", "Source": "Pmc", "Area": "D", "Address": 5548, "DataType": "Word", "Kind": "Setpoint" }'),
    (15, N'HeatN2On', N'{ "Name": "HeatN2On", "Source": "Pmc", "Area": "D", "Address": 5558, "DataType": "Word", "Kind": "Setpoint" }'),
    (16, N'HeatN3On', N'{ "Name": "HeatN3On", "Source": "Pmc", "Area": "D", "Address": 5568, "DataType": "Word", "Kind": "Setpoint" }'),
    (17, N'HeatHopperOn', N'{ "Name": "HeatHopperOn", "Source": "Pmc", "Area": "D", "Address": 5608, "DataType": "Word", "Kind": "Setpoint" }');

DECLARE @log TABLE (Code nvarchar(20), Ip varchar(50), TrucVit nvarchar(20), MoldOpenFull nvarchar(30), TagThem int, TongTag int);
DECLARE @id int, @code nvarchar(20), @ip varchar(50), @cfg nvarchar(max), @old nvarchar(max), @d int, @k nvarchar(10),
        @ord int, @name nvarchar(64), @j nvarchar(400), @added int, @mof nvarchar(30);

DECLARE c CURSOR LOCAL FAST_FORWARD FOR
    SELECT MachineId, Code, IpAddress, ConfigJson FROM dbo.Machine
    WHERE Protocol = 'Focas' AND ConfigJson IS NOT NULL AND ISJSON(ConfigJson) = 1;
OPEN c;
FETCH NEXT FROM c INTO @id, @code, @ip, @cfg;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @old = @cfg; SET @added = 0; SET @mof = N'giữ nguyên';

    -- 1. đường kính trục vít
    SET @d = (SELECT D FROM @ds WHERE Ip = LTRIM(RTRIM(@ip)));
    IF @d IS NOT NULL
        SET @cfg = JSON_MODIFY(@cfg, '$.ScrewDiameter', @d);
    ELSE IF JSON_VALUE(@cfg, '$.ScrewDiameter') IS NULL
        SET @cfg = JSON_MODIFY(@cfg, '$.ScrewDiameter', 36);
    IF JSON_VALUE(@cfg, '$.PressRefDiameter') IS NULL
        SET @cfg = JSON_MODIFY(@cfg, '$.PressRefDiameter', 36);

    -- 2. MoldOpenFull D1164 -> R884
    SET @k = (SELECT TOP (1) [key] FROM OPENJSON(@cfg, '$.Tags')
              WHERE JSON_VALUE(value, '$.Name') = N'MoldOpenFull' AND JSON_VALUE(value, '$.Area') = N'D'
                AND JSON_VALUE(value, '$.Address') = N'1164');
    IF @k IS NOT NULL
    BEGIN
        SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @k + '].Area', N'R');
        SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @k + '].Address', 884);
        SET @mof = N'D1164 -> R884';
    END

    -- 3. tag mới
    IF JSON_QUERY(@cfg, '$.Tags') IS NULL SET @cfg = JSON_MODIFY(@cfg, '$.Tags', JSON_QUERY(N'[]'));
    SET @ord = 0;
    WHILE 1 = 1
    BEGIN
        SELECT TOP (1) @ord = Ord, @name = Name, @j = J FROM @new WHERE Ord > @ord ORDER BY Ord;
        IF @@ROWCOUNT = 0 BREAK;
        IF NOT EXISTS (SELECT 1 FROM OPENJSON(@cfg, '$.Tags') WHERE JSON_VALUE(value, '$.Name') = @name)
        BEGIN
            SET @cfg = JSON_MODIFY(@cfg, 'append $.Tags', JSON_QUERY(@j));
            SET @added += 1;
        END
    END

    IF @cfg <> @old
        UPDATE dbo.Machine SET ConfigJson = @cfg WHERE MachineId = @id;

    INSERT @log SELECT @code, @ip, N'D' + ISNULL(JSON_VALUE(@cfg, '$.ScrewDiameter'), N'?'), @mof, @added,
                       (SELECT COUNT(*) FROM OPENJSON(@cfg, '$.Tags'));
    FETCH NEXT FROM c INTO @id, @code, @ip, @cfg;
END
CLOSE c; DEALLOCATE c;

DECLARE @cnt int = (SELECT COUNT(*) FROM @log);
PRINT N'14_TrucVit_DiaChiMoi: đã xử lý ' + CAST(@cnt AS nvarchar(10)) + N' máy FANUC';
SELECT Code AS May, Ip, TrucVit, MoldOpenFull, TagThem, TongTag FROM @log ORDER BY Code;
GO
