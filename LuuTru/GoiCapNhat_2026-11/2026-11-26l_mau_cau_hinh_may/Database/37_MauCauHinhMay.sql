/* =====================================================================
   InjectionMES – 37_MauCauHinhMay.sql   (26/11/2026)
   Mẫu cấu hình dùng chung cho máy đúc:
   1. dbo.MachineTemplate: mỗi model máy một mẫu (Port, cờ đọc trạng thái, 105 tag PMC…), sửa 1 lần cho mọi máy dùng mẫu.
   2. dbo.Machine thêm TemplateCode (mẫu dùng) + ScrewDiameter (đường kính trục vít, mm – cột nhập riêng từng máy).
      Machine.ConfigJson giờ là "cấu hình riêng": để trống = theo mẫu; khóa ghi ở đây thay khóa cùng tên trong mẫu.
   3. dbo.fn_MachineConfig(MachineId): cấu hình thật Collector dùng = mẫu + cấu hình riêng + ScrewDiameter.
      Máy không chọn mẫu và không nhập đường kính: trả nguyên ConfigJson như trước.
   4. Chuyển đổi 1 lần: lấy cấu hình phổ biến nhất của máy Focas làm mẫu ROBOSHOT-S2000I (bỏ ScrewDiameter + khóa rỗng không dùng),
      máy nào có ConfigJson GIỐNG HỆT mẫu (chỉ khác ScrewDiameter) => gán mẫu, chuyển đường kính sang cột, xóa ConfigJson.
      Máy khác mẫu giữ nguyên. ConfigJson cũ của mọi máy chép vào dbo.MachineConfigBackup trước khi đổi.
   Chạy lại nhiều lần không đổi gì.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.MachineTemplate') IS NULL
CREATE TABLE dbo.MachineTemplate (
    Code        nvarchar(30)  NOT NULL CONSTRAINT PK_MachineTemplate PRIMARY KEY,
    Name        nvarchar(100) NOT NULL,
    Protocol    varchar(20)   NOT NULL CONSTRAINT DF_MachineTemplate_Protocol DEFAULT ('Focas'),
    ConfigJson  nvarchar(max) NOT NULL CONSTRAINT CK_MachineTemplate_Json CHECK (ISJSON(ConfigJson) = 1),
    Note        nvarchar(200) NULL,
    Active      bit           NOT NULL CONSTRAINT DF_MachineTemplate_Active DEFAULT (1)
);
GO
IF COL_LENGTH(N'dbo.Machine', N'TemplateCode') IS NULL
    ALTER TABLE dbo.Machine ADD TemplateCode nvarchar(30) NULL CONSTRAINT FK_Machine_Template REFERENCES dbo.MachineTemplate (Code);
GO
IF COL_LENGTH(N'dbo.Machine', N'ScrewDiameter') IS NULL
    ALTER TABLE dbo.Machine ADD ScrewDiameter decimal(5,1) NULL
        CONSTRAINT CK_Machine_ScrewDiameter CHECK (ScrewDiameter IS NULL OR ScrewDiameter BETWEEN 10 AND 200);
GO
IF OBJECT_ID(N'dbo.MachineConfigBackup') IS NULL
CREATE TABLE dbo.MachineConfigBackup (
    Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MachineConfigBackup PRIMARY KEY,
    MachineId  int           NOT NULL,
    Code       nvarchar(20)  NOT NULL,
    ConfigJson nvarchar(max) NULL,
    SavedAt    datetime2(0)  NOT NULL CONSTRAINT DF_MachineConfigBackup_At DEFAULT (SYSDATETIME()),
    Note       nvarchar(200) NULL
);
GO

/* ---- 3. Cấu hình thật của máy = mẫu + cấu hình riêng (ghi đè theo khóa cấp 1) + ScrewDiameter (cột) */
CREATE OR ALTER FUNCTION dbo.fn_MachineConfig (@MachineId int)
RETURNS nvarchar(max)
AS
BEGIN
    DECLARE @t nvarchar(max), @m nvarchar(max), @d decimal(5,1), @base nvarchar(max), @over nvarchar(max), @r nvarchar(max);
    SELECT @t = tp.ConfigJson, @m = mc.ConfigJson, @d = mc.ScrewDiameter
    FROM dbo.Machine mc LEFT JOIN dbo.MachineTemplate tp ON tp.Code = mc.TemplateCode
    WHERE mc.MachineId = @MachineId;

    IF @t IS NULL OR ISJSON(@t) = 0
    BEGIN
        IF @d IS NULL RETURN @m;                                   -- không dùng mẫu, không nhập đường kính: như trước
        SELECT @base = CASE WHEN ISJSON(@m) = 1 THEN @m ELSE N'{}' END, @over = N'{}';
    END
    ELSE
        SELECT @base = @t, @over = CASE WHEN ISJSON(@m) = 1 THEN @m ELSE N'{}' END;

    SELECT @r = N'{' + ISNULL(STRING_AGG(CONVERT(nvarchar(max), N'"' + STRING_ESCAPE(x.k, 'json') + N'":' + x.v), N',') WITHIN GROUP (ORDER BY x.o), N'') + N'}'
    FROM (
        SELECT b.[key] AS k, CASE b.[type] WHEN 0 THEN N'null' WHEN 1 THEN N'"' + STRING_ESCAPE(b.[value], 'json') + N'"' ELSE b.[value] END AS v, 1 AS o
        FROM OPENJSON(@base) b
        WHERE NOT EXISTS (SELECT 1 FROM OPENJSON(@over) w WHERE w.[key] = b.[key]) AND (@d IS NULL OR b.[key] <> N'ScrewDiameter')
        UNION ALL
        SELECT w.[key], CASE w.[type] WHEN 0 THEN N'null' WHEN 1 THEN N'"' + STRING_ESCAPE(w.[value], 'json') + N'"' ELSE w.[value] END, 2
        FROM OPENJSON(@over) w
        WHERE (@d IS NULL OR w.[key] <> N'ScrewDiameter')
        UNION ALL
        SELECT N'ScrewDiameter', CONVERT(nvarchar(20), @d), 3 WHERE @d IS NOT NULL
    ) x;
    RETURN @r;
END
GO

/* ---- 4. Chuyển đổi 1 lần (chỉ khi chưa có mẫu nào) */
IF NOT EXISTS (SELECT 1 FROM dbo.MachineTemplate)
BEGIN
    DECLARE @src nvarchar(max), @tpl nvarchar(max), @n int;
    SELECT TOP (1) @src = x.cfg
    FROM (SELECT JSON_MODIFY(ConfigJson, '$.ScrewDiameter', NULL) AS cfg FROM dbo.Machine
          WHERE Protocol = 'Focas' AND ISJSON(ConfigJson) = 1 AND JSON_QUERY(ConfigJson, '$.Tags') IS NOT NULL) x
    GROUP BY x.cfg ORDER BY COUNT(*) DESC;

    IF @src IS NOT NULL
    BEGIN
        SET @tpl = @src;
        -- bỏ khóa rỗng không dùng (Collector mặc định cũng là rỗng)
        IF JSON_VALUE(@tpl, '$.CycleTimeTag') = N'' SET @tpl = JSON_MODIFY(@tpl, '$.CycleTimeTag', NULL);
        IF JSON_VALUE(@tpl, '$.AutoModeTag') = N''  SET @tpl = JSON_MODIFY(@tpl, '$.AutoModeTag', NULL);
        IF JSON_VALUE(@tpl, '$.AlarmTag') = N''     SET @tpl = JSON_MODIFY(@tpl, '$.AlarmTag', NULL);
        IF REPLACE(JSON_QUERY(@tpl, '$.Blocks'), N' ', N'') = N'[]' SET @tpl = JSON_MODIFY(@tpl, '$.Blocks', NULL);

        INSERT dbo.MachineTemplate (Code, Name, Protocol, ConfigJson, Note)
        VALUES (N'ROBOSHOT-S2000I', N'FANUC ROBOSHOT S-2000i (CNC 31i-A)', 'Focas', @tpl, N'Tạo tự động từ cấu hình các máy (SQL 37, 26/11/2026)');

        INSERT dbo.MachineConfigBackup (MachineId, Code, ConfigJson, Note)
        SELECT MachineId, Code, ConfigJson, N'Trước khi chuyển sang mẫu cấu hình (SQL 37)' FROM dbo.Machine;

        UPDATE dbo.Machine
        SET TemplateCode = N'ROBOSHOT-S2000I',
            ScrewDiameter = TRY_CONVERT(decimal(5,1), JSON_VALUE(ConfigJson, '$.ScrewDiameter')),
            ConfigJson = NULL
        WHERE ISJSON(ConfigJson) = 1 AND JSON_MODIFY(ConfigJson, '$.ScrewDiameter', NULL) = @src;
        SET @n = @@ROWCOUNT;
        PRINT N'Đã tạo mẫu ROBOSHOT-S2000I, chuyển ' + CONVERT(nvarchar(10), @n) + N' máy sang dùng mẫu.';
    END
    ELSE PRINT N'Không có máy Focas nào có cấu hình tag – chưa tạo mẫu.';
END
GO
PRINT N'Máy giữ cấu hình riêng (không dùng mẫu):';
SELECT Code, Protocol, LEN(ConfigJson) AS DoDai FROM dbo.Machine WHERE TemplateCode IS NULL ORDER BY Code;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT INSERT, UPDATE, DELETE ON dbo.MachineTemplate TO mes_app;
    GRANT EXECUTE ON dbo.fn_MachineConfig TO mes_app;
END
GO
PRINT N'37_MauCauHinhMay: xong';
GO
