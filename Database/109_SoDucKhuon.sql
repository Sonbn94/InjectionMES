/* 109_SoDucKhuon.sql – (15/12/2026) Bảng lịch sử số đục trên khuôn (MoldStamp), nạp ban đầu từ Mold.ShotOffset cũ.
   Chạy lại nhiều lần không sao (idempotent). */
USE MES;
GO
IF OBJECT_ID(N'dbo.MoldStamp') IS NULL
BEGIN
    CREATE TABLE dbo.MoldStamp (
        Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MoldStamp PRIMARY KEY,
        MoldId     int               NOT NULL CONSTRAINT FK_MoldStamp_Mold REFERENCES dbo.Mold(MoldId),
        StampValue bigint            NOT NULL CONSTRAINT CK_MoldStamp_Value CHECK (StampValue > 0),
        StampedAt  datetime2(0)      NULL,
        CounterId  int               NULL,
        Source     varchar(10)       NOT NULL CONSTRAINT DF_MoldStamp_Source DEFAULT ('Manual')
                                     CONSTRAINT CK_MoldStamp_Source CHECK (Source IN ('OCR', 'Manual', 'Import')),
        Note       nvarchar(300)     NULL,
        CreatedBy  nvarchar(50)      NULL,
        CreatedAt  datetime2(0)      NOT NULL CONSTRAINT DF_MoldStamp_CreatedAt DEFAULT (SYSDATETIME())
    );
    PRINT N'109_SoDucKhuon: đã tạo bảng dbo.MoldStamp';
END
ELSE PRINT N'109_SoDucKhuon: bảng dbo.MoldStamp đã có';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MoldStamp_Mold' AND object_id = OBJECT_ID(N'dbo.MoldStamp'))
    CREATE INDEX IX_MoldStamp_Mold ON dbo.MoldStamp (MoldId) INCLUDE (StampValue, StampedAt);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MoldStamp_MoldValue' AND object_id = OBJECT_ID(N'dbo.MoldStamp'))
    CREATE UNIQUE INDEX UX_MoldStamp_MoldValue ON dbo.MoldStamp (MoldId, StampValue);
GO
IF COL_LENGTH(N'dbo.Mold', N'ShotOffset') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        INSERT dbo.MoldStamp (MoldId, StampValue, StampedAt, Source, Note)
        SELECT m.MoldId, m.ShotOffset, m.ShotOffsetAt, ''Import'', N''Nạp từ ShotOffset cũ''
        FROM dbo.Mold m
        WHERE m.ShotOffset > 0
          AND NOT EXISTS (SELECT 1 FROM dbo.MoldStamp s WHERE s.MoldId = m.MoldId);';
END
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MoldStamp TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.MoldStamp TO mes_grafana;
GO
DECLARE @n int = (SELECT COUNT(*) FROM dbo.MoldStamp);
PRINT N'109_SoDucKhuon: xong (MoldStamp có ' + CAST(@n AS nvarchar(10)) + N' dòng)';
GO
