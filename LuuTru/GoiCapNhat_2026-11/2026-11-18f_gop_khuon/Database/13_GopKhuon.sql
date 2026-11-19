/* 13_GopKhuon.sql – GỘP KHUÔN NHẬP TAY CŨ vào khuôn trong danh sách mới (18/11/2026, gói 2026-11-18f_gop_khuon).
   Khuôn CŨ  = khuôn không có "| Asset" trong ProductName (nhập tay trước 18/11, 13 khuôn).
   Khuôn MỚI = khuôn nạp từ danh sách (ProductName "Khách | Asset ...", gói 11_DanhSachKhuon).
   Ghép TỰ ĐỘNG khi chắc chắn:
     - Số # giống nhau (bỏ dấu #, khoảng trắng),
     - Model cũ (bỏ "SM-" và "-") nằm trong Model mới (vd X236 ~ SM-X236B, F971 ~ SM-F971U), ít nhất 3 ký tự,
     - MỌI từ của Item cũ có trong Item mới (BRK/BRKT = BRACKET, "_" "-" "(" ")" = khoảng trắng),
       nhiều ứng viên → lấy khuôn thừa ít từ nhất; vẫn hòa → KHÔNG ghép (báo để anh chọn),
     - khuôn mới chưa có lịch sử lắp / điều kiện đúc riêng.
   Ghép TAY: điền cặp mã vào @manual bên dưới (chạy lại được).
   Khi gộp: chuyển lịch sử Thay khuôn (MoldChange) + Điều kiện đúc (MoldCondition) sang khuôn mới;
            khuôn mới đang tạm Cavity 1 / Cycle 30 s mà khuôn cũ có số khác → lấy Cavity/Cycle của khuôn cũ;
            khuôn cũ → Active = 0, ProductName = "ĐÃ GỘP → <mã mới>" (KHÔNG xóa).
   Mọi thay đổi ghi vào dbo.MoldMerge → hoàn tác bằng Scripts\HoanTac_GopKhuon.sql. */
USE MES;
GO
SET NOCOUNT ON;
GO
IF OBJECT_ID(N'dbo.MoldMerge') IS NULL
CREATE TABLE dbo.MoldMerge (
    Id               int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MoldMerge PRIMARY KEY,
    MergedAt         datetime2(0)  NOT NULL CONSTRAINT DF_MoldMerge_At DEFAULT (SYSDATETIME()),
    OldMoldId        int           NOT NULL,
    NewMoldId        int           NOT NULL,
    OldCode          nvarchar(100) NOT NULL,
    NewCode          nvarchar(100) NOT NULL,
    OldProductName   nvarchar(100) NULL,
    OldActive        bit           NOT NULL,
    NewCavityBefore  int           NOT NULL,
    NewCycleBefore   decimal(9,2)  NOT NULL,
    ChangeIds        nvarchar(max) NULL,      -- Id MoldChange đã chuyển
    ConditionIds     nvarchar(max) NULL,      -- Id MoldCondition đã chuyển
    Method           nvarchar(10)  NOT NULL,  -- AUTO / MANUAL
    UndoneAt         datetime2(0)  NULL       -- đã hoàn tác
);
GO
SET XACT_ABORT ON;
DECLARE @fk nvarchar(2000);
SELECT @fk = STRING_AGG(OBJECT_NAME(f.parent_object_id), N', ')
FROM sys.foreign_keys f
WHERE f.referenced_object_id = OBJECT_ID(N'dbo.Mold')
  AND OBJECT_NAME(f.parent_object_id) NOT IN (N'MoldChange', N'MoldCondition');
IF @fk IS NOT NULL
BEGIN
    RAISERROR(N'13_GopKhuon: có bảng khác tham chiếu dbo.Mold (%s) – DỪNG, chưa gộp.', 16, 1, @fk);
    RETURN;
END

/* ---- Ghép tay: (mã khuôn cũ, mã khuôn mới) ---- */
DECLARE @manual TABLE (OldCode nvarchar(100), NewCode nvarchar(100));
-- INSERT @manual VALUES (N'X236-BRK CAM#1', N'SM-X236B-BRACKET_MAIN CAM#1');

DECLARE @old TABLE (MoldId int PRIMARY KEY, MN nvarchar(60), MNo nvarchar(10));
DECLARE @new TABLE (MoldId int PRIMARY KEY, MN nvarchar(60), MNo nvarchar(10));
INSERT @old (MoldId, MN, MNo)
SELECT MoldId, REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Model, N'')))), N'SM-', N''), N'-', N''),
       REPLACE(REPLACE(UPPER(ISNULL(MoldNo, N'')), N'#', N''), N' ', N'')
FROM dbo.Mold
WHERE ISNULL(ProductName, N'') NOT LIKE N'%| Asset %'
  AND MoldId NOT IN (SELECT OldMoldId FROM dbo.MoldMerge WHERE UndoneAt IS NULL);
INSERT @new (MoldId, MN, MNo)
SELECT MoldId, REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Model, N'')))), N'SM-', N''), N'-', N''),
       REPLACE(REPLACE(UPPER(ISNULL(MoldNo, N'')), N'#', N''), N' ', N'')
FROM dbo.Mold
WHERE ProductName LIKE N'%| Asset %';

/* từ của Item */
DECLARE @tok TABLE (MoldId int, Tok nvarchar(50), PRIMARY KEY (MoldId, Tok));
INSERT @tok (MoldId, Tok)
SELECT DISTINCT m.MoldId,
       CASE s.value WHEN N'BRK' THEN N'BRACKET' WHEN N'BRKT' THEN N'BRACKET' WHEN N'BOTTOM' THEN N'BTM' ELSE s.value END
FROM dbo.Mold m
CROSS APPLY STRING_SPLIT(UPPER(REPLACE(REPLACE(REPLACE(REPLACE(ISNULL(m.Item, N''), N'_', N' '), N'-', N' '), N'(', N' '), N')', N' ')), N' ') s
WHERE s.value <> N''
  AND (m.MoldId IN (SELECT MoldId FROM @old) OR m.MoldId IN (SELECT MoldId FROM @new));

/* ứng viên */
DECLARE @cand TABLE (OldId int, NewId int, Extra int);
INSERT @cand (OldId, NewId, Extra)
SELECT o.MoldId, n.MoldId,
       (SELECT COUNT(*) FROM @tok b WHERE b.MoldId = n.MoldId
          AND NOT EXISTS (SELECT 1 FROM @tok a WHERE a.MoldId = o.MoldId AND a.Tok = b.Tok))
FROM @old o
JOIN @new n ON n.MNo = o.MNo AND o.MNo <> N'' AND LEN(o.MN) >= 3 AND CHARINDEX(o.MN, n.MN) > 0
WHERE EXISTS (SELECT 1 FROM @tok a WHERE a.MoldId = o.MoldId)
  AND NOT EXISTS (SELECT 1 FROM @tok a WHERE a.MoldId = o.MoldId
                    AND NOT EXISTS (SELECT 1 FROM @tok b WHERE b.MoldId = n.MoldId AND b.Tok = a.Tok));

DECLARE @best TABLE (OldId int, NewId int, Extra int);
INSERT @best (OldId, NewId, Extra)
SELECT c.OldId, c.NewId, c.Extra FROM @cand c
WHERE c.Extra = (SELECT MIN(x.Extra) FROM @cand x WHERE x.OldId = c.OldId);

DECLARE @map TABLE (OldId int PRIMARY KEY, NewId int NOT NULL, Method nvarchar(10) NOT NULL);
INSERT @map (OldId, NewId, Method)
SELECT OldId, MIN(NewId), N'AUTO' FROM @best GROUP BY OldId HAVING COUNT(*) = 1;

/* khuôn mới đã có lịch sử riêng → không tự gộp (tránh 1 khuôn 2 máy) */
DECLARE @skip TABLE (OldId int, NewId int);
INSERT @skip (OldId, NewId)
SELECT m.OldId, m.NewId FROM @map m
WHERE EXISTS (SELECT 1 FROM dbo.MoldChange WHERE MoldId = m.NewId)
   OR EXISTS (SELECT 1 FROM dbo.MoldCondition WHERE MoldId = m.NewId);
DELETE m FROM @map m JOIN @skip s ON s.OldId = m.OldId;

/* ghép tay ưu tiên hơn ghép tự động */
DELETE m FROM @map m JOIN dbo.Mold o ON o.MoldId = m.OldId JOIN @manual x ON x.OldCode = o.Code;
INSERT @map (OldId, NewId, Method)
SELECT o.MoldId, n.MoldId, N'MANUAL'
FROM @manual x
JOIN dbo.Mold o ON o.Code = x.OldCode
JOIN dbo.Mold n ON n.Code = x.NewCode
WHERE o.MoldId <> n.MoldId AND o.MoldId IN (SELECT MoldId FROM @old)
  AND o.MoldId NOT IN (SELECT OldId FROM @map);

/* ---- GỘP ---- */
DECLARE @nChg int, @nCond int;
BEGIN TRANSACTION;

INSERT dbo.MoldMerge (OldMoldId, NewMoldId, OldCode, NewCode, OldProductName, OldActive,
                      NewCavityBefore, NewCycleBefore, ChangeIds, ConditionIds, Method)
SELECT m.OldId, m.NewId, o.Code, n.Code, o.ProductName, o.Active, n.Cavity, n.StdCycleSec,
       (SELECT STRING_AGG(CAST(c.Id AS nvarchar(max)), N',') FROM dbo.MoldChange c WHERE c.MoldId = m.OldId),
       (SELECT STRING_AGG(CAST(d.Id AS nvarchar(max)), N',') FROM dbo.MoldCondition d WHERE d.MoldId = m.OldId),
       m.Method
FROM @map m
JOIN dbo.Mold o ON o.MoldId = m.OldId
JOIN dbo.Mold n ON n.MoldId = m.NewId;

UPDATE n SET n.Cavity = o.Cavity, n.StdCycleSec = o.StdCycleSec
FROM dbo.Mold n
JOIN @map m ON m.NewId = n.MoldId
JOIN dbo.Mold o ON o.MoldId = m.OldId
WHERE n.Cavity = 1 AND n.StdCycleSec = 30 AND NOT (o.Cavity = 1 AND o.StdCycleSec = 30);

UPDATE c SET c.MoldId = m.NewId FROM dbo.MoldChange c JOIN @map m ON m.OldId = c.MoldId;
SET @nChg = @@ROWCOUNT;
UPDATE d SET d.MoldId = m.NewId FROM dbo.MoldCondition d JOIN @map m ON m.OldId = d.MoldId;
SET @nCond = @@ROWCOUNT;

UPDATE o SET o.Active = 0, o.ProductName = LEFT(N'ĐÃ GỘP → ' + n.Code, 100)
FROM dbo.Mold o
JOIN @map m ON m.OldId = o.MoldId
JOIN dbo.Mold n ON n.MoldId = m.NewId;

COMMIT TRANSACTION;

/* ---- Báo cáo ---- */
DECLARE @nOld int, @nMap int, @txt nvarchar(max);
SELECT @nOld = COUNT(*) FROM @old;
SELECT @nMap = COUNT(*) FROM @map;
PRINT N'13_GopKhuon: ' + CAST(@nOld AS nvarchar(10)) + N' khuôn cũ – gộp ' + CAST(@nMap AS nvarchar(10))
    + N' khuôn; chuyển ' + CAST(@nChg AS nvarchar(10)) + N' lần thay khuôn, ' + CAST(@nCond AS nvarchar(10)) + N' phiên bản điều kiện đúc.';

SELECT @txt = STRING_AGG(CAST(N'   GỘP ' + m.Method + N': ' + o.Code + N'  →  ' + n.Code
                              + N'  (Cavity ' + CAST(n.Cavity AS nvarchar(10)) + N', Cycle ' + CAST(n.StdCycleSec AS nvarchar(20)) + N' s)' AS nvarchar(max)), NCHAR(13) + NCHAR(10))
FROM @map m JOIN dbo.Mold o ON o.MoldId = m.OldId JOIN dbo.Mold n ON n.MoldId = m.NewId;
IF @txt IS NOT NULL PRINT @txt;

SELECT @txt = STRING_AGG(CAST(N'   BỎ QUA (khuôn mới đã có lịch sử riêng): ' + o.Code + N'  ~  ' + n.Code AS nvarchar(max)), NCHAR(13) + NCHAR(10))
FROM @skip s JOIN dbo.Mold o ON o.MoldId = s.OldId JOIN dbo.Mold n ON n.MoldId = s.NewId;
IF @txt IS NOT NULL PRINT @txt;

SELECT @txt = STRING_AGG(CAST(N'   CHƯA GỘP: ' + md.Code + N'  (Model ' + ISNULL(md.Model, N'-') + N', Item ' + ISNULL(md.Item, N'-')
                              + N', Số # ' + ISNULL(md.MoldNo, N'-') + N') – ứng viên: '
                              + ISNULL(c.Ds, N'không có') AS nvarchar(max)), NCHAR(13) + NCHAR(10))
FROM @old o
JOIN dbo.Mold md ON md.MoldId = o.MoldId
OUTER APPLY (SELECT STRING_AGG(n.Code, N' | ') AS Ds FROM @best b JOIN dbo.Mold n ON n.MoldId = b.NewId WHERE b.OldId = o.MoldId) c
WHERE o.MoldId NOT IN (SELECT OldId FROM @map) AND o.MoldId NOT IN (SELECT OldId FROM @skip);
IF @txt IS NOT NULL PRINT @txt;
GO
