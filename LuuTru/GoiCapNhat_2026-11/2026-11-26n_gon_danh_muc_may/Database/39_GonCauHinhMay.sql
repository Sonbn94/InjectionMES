/* =====================================================================
   InjectionMES – 39_GonCauHinhMay.sql   (26/11/2026)
   Gọn danh mục Máy: bỏ các mục trùng với Mẫu cấu hình hoặc không dùng (anh Sơn 26/11 chọn cả 4):
   1. Machine.Protocol      – trùng Giao thức của Mẫu. Giao thức máy = giao thức của mẫu; máy không chọn mẫu = không thu thập.
                              Máy đang 'None' (NIIGATA, HAITAIN, ONGO…) bị gán nhầm mẫu ROBOSHOT lúc SQL 37 => bỏ mẫu.
   2. Machine.PollIntervalMs – mọi máy 1000 ms. Chu kỳ đọc = khóa PollIntervalMs trong mẫu (không ghi = 1000 ms).
   3. Machine.ConfigJson    – "Cấu hình riêng", không máy nào dùng. Máy nào còn cấu hình riêng => tạo mẫu riêng cho máy đó.
   4. MachineTemplate.Active – không chỗ nào dùng.
   dbo.fn_MachineConfig = cấu hình của mẫu + ScrewDiameter (cột của máy).
   Giá trị cũ (Protocol, chu kỳ, mẫu, cấu hình riêng) chép vào dbo.MachineConfigBackup trước khi bỏ cột.
   Chạy lại nhiều lần không đổi gì. Cần Collector + Web cùng gói 26n (bản cũ đọc cột đã bỏ).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

/* ---- sao lưu + chuyển đổi (chỉ khi còn cột cũ – dùng EXEC để batch vẫn dịch được sau khi đã bỏ cột) */
IF COL_LENGTH(N'dbo.Machine', N'Protocol') IS NOT NULL
EXEC (N'
INSERT dbo.MachineConfigBackup (MachineId, Code, ConfigJson, Note)
SELECT MachineId, Code, ConfigJson,
       LEFT(N''SQL 39: Protocol='' + Protocol + N'', PollIntervalMs='' + CONVERT(nvarchar(10), PollIntervalMs) + N'', TemplateCode='' + ISNULL(TemplateCode, N''(trống)''), 200)
FROM dbo.Machine;

/* máy còn cấu hình riêng => mẫu riêng (cấu hình đã gộp, bỏ ScrewDiameter – đường kính ở cột) */
INSERT dbo.MachineTemplate (Code, Name, Protocol, ConfigJson, Note)
SELECT LEFT(N''RIENG-'' + m.Code, 30), N''Cấu hình riêng máy '' + m.Code, m.Protocol,
       JSON_MODIFY(dbo.fn_MachineConfig(m.MachineId), ''$.ScrewDiameter'', NULL), N''Tạo từ Cấu hình riêng của máy – SQL 39''
FROM dbo.Machine m
WHERE m.ConfigJson IS NOT NULL AND ISJSON(m.ConfigJson) = 1 AND m.Protocol <> ''None''
  AND NOT EXISTS (SELECT 1 FROM dbo.MachineTemplate t WHERE t.Code = LEFT(N''RIENG-'' + m.Code, 30));
UPDATE dbo.Machine SET TemplateCode = LEFT(N''RIENG-'' + Code, 30)
WHERE ConfigJson IS NOT NULL AND ISJSON(ConfigJson) = 1 AND Protocol <> ''None'';

/* máy không đọc dữ liệu (None) => không mẫu */
UPDATE dbo.Machine SET TemplateCode = NULL, Enabled = 0 WHERE Protocol = ''None'';

/* chu kỳ đọc khác 1000 ms => ghi vào mẫu (lấy giá trị nhỏ nhất của các máy dùng mẫu) */
UPDATE t SET ConfigJson = JSON_MODIFY(t.ConfigJson, ''$.PollIntervalMs'', p.ms)
FROM dbo.MachineTemplate t
JOIN (SELECT TemplateCode, MIN(PollIntervalMs) ms FROM dbo.Machine WHERE TemplateCode IS NOT NULL GROUP BY TemplateCode) p ON p.TemplateCode = t.Code
WHERE p.ms <> 1000 AND JSON_VALUE(t.ConfigJson, ''$.PollIntervalMs'') IS NULL;
');
GO

/* ---- bỏ cột */
IF OBJECT_ID(N'dbo.CK_Machine_Protocol', N'C') IS NOT NULL ALTER TABLE dbo.Machine DROP CONSTRAINT CK_Machine_Protocol;
IF OBJECT_ID(N'dbo.DF_Machine_Protocol', N'D') IS NOT NULL ALTER TABLE dbo.Machine DROP CONSTRAINT DF_Machine_Protocol;
IF OBJECT_ID(N'dbo.DF_Machine_Poll', N'D') IS NOT NULL ALTER TABLE dbo.Machine DROP CONSTRAINT DF_Machine_Poll;
IF OBJECT_ID(N'dbo.DF_MachineTemplate_Active', N'D') IS NOT NULL ALTER TABLE dbo.MachineTemplate DROP CONSTRAINT DF_MachineTemplate_Active;
GO
DECLARE @s nvarchar(max) = N'';          -- ràng buộc khác (tên tự sinh) trên các cột sắp bỏ
SELECT @s += N'ALTER TABLE dbo.' + QUOTENAME(OBJECT_NAME(k.parent_object_id)) + N' DROP CONSTRAINT ' + QUOTENAME(k.name) + N';'
FROM (SELECT name, parent_object_id, parent_column_id FROM sys.default_constraints
      UNION ALL SELECT name, parent_object_id, parent_column_id FROM sys.check_constraints) k
JOIN sys.columns c ON c.object_id = k.parent_object_id AND c.column_id = k.parent_column_id
WHERE (k.parent_object_id = OBJECT_ID(N'dbo.Machine') AND c.name IN (N'Protocol', N'PollIntervalMs', N'ConfigJson'))
   OR (k.parent_object_id = OBJECT_ID(N'dbo.MachineTemplate') AND c.name = N'Active');
EXEC (@s);
GO
IF COL_LENGTH(N'dbo.Machine', N'Protocol') IS NOT NULL       ALTER TABLE dbo.Machine DROP COLUMN Protocol;
IF COL_LENGTH(N'dbo.Machine', N'PollIntervalMs') IS NOT NULL ALTER TABLE dbo.Machine DROP COLUMN PollIntervalMs;
IF COL_LENGTH(N'dbo.Machine', N'ConfigJson') IS NOT NULL     ALTER TABLE dbo.Machine DROP COLUMN ConfigJson;
IF COL_LENGTH(N'dbo.MachineTemplate', N'Active') IS NOT NULL ALTER TABLE dbo.MachineTemplate DROP COLUMN Active;
GO

/* ---- cấu hình thật của máy = mẫu + ScrewDiameter (cột). Không mẫu => NULL (không thu thập). */
CREATE OR ALTER FUNCTION dbo.fn_MachineConfig (@MachineId int)
RETURNS nvarchar(max)
AS
BEGIN
    DECLARE @t nvarchar(max), @d decimal(5,1);
    SELECT @t = tp.ConfigJson, @d = mc.ScrewDiameter
    FROM dbo.Machine mc JOIN dbo.MachineTemplate tp ON tp.Code = mc.TemplateCode
    WHERE mc.MachineId = @MachineId;
    IF @t IS NULL OR ISJSON(@t) = 0 OR @d IS NULL RETURN @t;
    RETURN JSON_MODIFY(@t, '$.ScrewDiameter', @d);
END
GO

SELECT m.Code, m.TemplateCode, t.Protocol, m.Enabled, m.ScrewDiameter FROM dbo.Machine m LEFT JOIN dbo.MachineTemplate t ON t.Code = m.TemplateCode ORDER BY m.SortOrder, m.Code;
PRINT N'39_GonCauHinhMay: xong';
GO
