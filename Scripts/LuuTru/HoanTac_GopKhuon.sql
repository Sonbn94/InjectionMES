/* HoanTac_GopKhuon.sql – HOÀN TÁC gói 2026-11-18f_gop_khuon (13_GopKhuon.sql).
   Chạy: "C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE" -S .\SQLEXPRESS01 -E -C -f 65001 -i C:\InjectionMES\Scripts\HoanTac_GopKhuon.sql
   Mặc định hoàn tác MỌI lần gộp chưa hoàn tác; muốn hoàn tác 1 khuôn: đặt @OldCode = N'mã khuôn cũ'. */
USE MES;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @OldCode nvarchar(100) = NULL;
DECLARE @m TABLE (Id int PRIMARY KEY, OldMoldId int, NewMoldId int, OldProductName nvarchar(100), OldActive bit,
                  NewCavityBefore int, NewCycleBefore decimal(9,2), ChangeIds nvarchar(max), ConditionIds nvarchar(max));
INSERT @m SELECT Id, OldMoldId, NewMoldId, OldProductName, OldActive, NewCavityBefore, NewCycleBefore, ChangeIds, ConditionIds
FROM dbo.MoldMerge WHERE UndoneAt IS NULL AND (@OldCode IS NULL OR OldCode = @OldCode);
BEGIN TRANSACTION;
UPDATE c SET c.MoldId = m.OldMoldId
FROM dbo.MoldChange c JOIN @m m ON c.MoldId = m.NewMoldId
WHERE c.Id IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(m.ChangeIds, N''), N',') s);
UPDATE d SET d.MoldId = m.OldMoldId
FROM dbo.MoldCondition d JOIN @m m ON d.MoldId = m.NewMoldId
WHERE d.Id IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(m.ConditionIds, N''), N',') s);
UPDATE o SET o.Active = m.OldActive, o.ProductName = m.OldProductName
FROM dbo.Mold o JOIN @m m ON m.OldMoldId = o.MoldId;
UPDATE n SET n.Cavity = m.NewCavityBefore, n.StdCycleSec = m.NewCycleBefore
FROM dbo.Mold n JOIN @m m ON m.NewMoldId = n.MoldId;
UPDATE x SET x.UndoneAt = SYSDATETIME() FROM dbo.MoldMerge x JOIN @m m ON m.Id = x.Id;
COMMIT TRANSACTION;
DECLARE @n int;
SELECT @n = COUNT(*) FROM @m;
PRINT N'Đã hoàn tác ' + CAST(@n AS nvarchar(10)) + N' lần gộp khuôn.';
GO
