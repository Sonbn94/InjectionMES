/* =====================================================================
   InjectionMES – 89_AgentTuSua.sql   (09/12/2026)
   Hạ tầng SQL bước 1 cho luồng Agent tự kiểm → đề xuất sửa → duyệt cài:
     1. Mở rộng dbo.BugReport (Source, Signature, Evidence, HitCount, LastSeenAt,
        FixPlan, FixBranch, FixFilesHash, InstalledAt, InstalledCommit).
     2. Mở rộng CK_BugReport_Status thêm: ChoCai, DongYCai, DaCai, HoanTac.
     3. Tạo index thường IX_BugReport_Signature (Source, Signature, Status).
     4. Tạo thủ tục dbo.usp_AgentReportIssue (chống trùng theo Signature,
        tôn trọng TuChoi trong 7 ngày).
     5. Cấp quyền EXECUTE cho mes_agent_ro (nếu tồn tại).
   Idempotent: chạy lại nhiều lần không lỗi. UTF-8 có BOM.
   ===================================================================== */
USE MES;
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO

/* 1. Mở rộng dbo.BugReport */
IF COL_LENGTH(N'dbo.BugReport', N'Source') IS NULL
    ALTER TABLE dbo.BugReport ADD Source nvarchar(10) NOT NULL CONSTRAINT DF_BugReport_Source DEFAULT (N'web');
GO
IF COL_LENGTH(N'dbo.BugReport', N'Signature') IS NULL
    ALTER TABLE dbo.BugReport ADD Signature nvarchar(200) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'Evidence') IS NULL
    ALTER TABLE dbo.BugReport ADD Evidence nvarchar(max) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'HitCount') IS NULL
    ALTER TABLE dbo.BugReport ADD HitCount int NOT NULL CONSTRAINT DF_BugReport_Hit DEFAULT (1);
GO
IF COL_LENGTH(N'dbo.BugReport', N'LastSeenAt') IS NULL
    ALTER TABLE dbo.BugReport ADD LastSeenAt datetime2(0) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'FixPlan') IS NULL
    ALTER TABLE dbo.BugReport ADD FixPlan nvarchar(max) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'FixBranch') IS NULL
    ALTER TABLE dbo.BugReport ADD FixBranch nvarchar(100) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'FixFilesHash') IS NULL
    ALTER TABLE dbo.BugReport ADD FixFilesHash nvarchar(400) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'InstalledAt') IS NULL
    ALTER TABLE dbo.BugReport ADD InstalledAt datetime2(0) NULL;
GO
IF COL_LENGTH(N'dbo.BugReport', N'InstalledCommit') IS NULL
    ALTER TABLE dbo.BugReport ADD InstalledCommit nvarchar(40) NULL;
GO

/* 2. Mở rộng CK_BugReport_Status */
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_BugReport_Status' AND parent_object_id = OBJECT_ID(N'dbo.BugReport'))
    ALTER TABLE dbo.BugReport DROP CONSTRAINT CK_BugReport_Status;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_BugReport_Status' AND parent_object_id = OBJECT_ID(N'dbo.BugReport'))
    ALTER TABLE dbo.BugReport
        ADD CONSTRAINT CK_BugReport_Status
        CHECK (Status IN (N'Moi', N'DaDuyet', N'DangSua', N'DaSua', N'TuChoi', N'ChoCai', N'DongYCai', N'DaCai', N'HoanTac'));
GO

/* 3. Index thường (không dùng filtered index để tương thích QUOTED_IDENTIFIER OFF) */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BugReport_Signature' AND object_id = OBJECT_ID(N'dbo.BugReport'))
    CREATE INDEX IX_BugReport_Signature ON dbo.BugReport (Source, Signature, Status);
GO

/* 4. Thủ tục ghi nhận vấn đề từ Agent tự kiểm (chống trùng theo Signature) */
CREATE OR ALTER PROCEDURE dbo.usp_AgentReportIssue
    @Signature nvarchar(200),
    @Kind      nvarchar(20),
    @Title     nvarchar(200),
    @Detail    nvarchar(2000),
    @Evidence  nvarchar(max),
    @Id        int OUTPUT,
    @IsNew     bit OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @Id = NULL;
    SET @IsNew = 0;

    DECLARE @sig nvarchar(200) = NULLIF(LTRIM(RTRIM(@Signature)), N'');
    DECLARE @k   nvarchar(20)  = CASE WHEN @Kind IN (N'ui', N'logic', N'data', N'other') THEN @Kind ELSE N'logic' END;
    DECLARE @ttl nvarchar(200) = LEFT(N'[Agent] ' + ISNULL(LTRIM(RTRIM(@Title)), N''), 200);
    DECLARE @tr  int = @@TRANCOUNT;

    IF @tr = 0
        BEGIN TRAN;
    ELSE
        SAVE TRAN sp_AgentReportIssue;

    BEGIN TRY
        /* 4a. Bản ghi nguồn agent đang mở cùng Signature → tăng HitCount + cập nhật bằng chứng mới nhất */
        IF @sig IS NOT NULL
        BEGIN
            SELECT TOP (1) @Id = Id
            FROM dbo.BugReport WITH (UPDLOCK, HOLDLOCK)
            WHERE Source = N'agent'
              AND Signature = @sig
              AND Status IN (N'Moi', N'DaDuyet', N'DangSua', N'ChoCai', N'DongYCai')
            ORDER BY Id DESC;

            IF @Id IS NOT NULL
            BEGIN
                UPDATE dbo.BugReport
                SET HitCount = HitCount + 1,
                    LastSeenAt = SYSDATETIME(),
                    Evidence = @Evidence
                WHERE Id = @Id;

                SET @IsNew = 0;
                IF @tr = 0 COMMIT TRAN;
                RETURN;
            END

            /* 4b. Đã bị Quản trị từ chối trong 7 ngày gần nhất → không làm phiền lại */
            SELECT TOP (1) @Id = Id
            FROM dbo.BugReport WITH (UPDLOCK, HOLDLOCK)
            WHERE Source = N'agent'
              AND Signature = @sig
              AND Status = N'TuChoi'
              AND ReviewedAt >= DATEADD(day, -7, SYSDATETIME())
            ORDER BY ReviewedAt DESC, Id DESC;

            IF @Id IS NOT NULL
            BEGIN
                SET @IsNew = 0;
                IF @tr = 0 COMMIT TRAN;
                RETURN;
            END
        END

        /* 4c. Tạo hồ sơ mới nguồn agent */
        INSERT INTO dbo.BugReport (
            CreatedBy, FullName, Kind, Title, Detail,
            Status, Source, Signature, Evidence, HitCount, LastSeenAt
        )
        VALUES (
            N'agent', N'MES Agent tự kiểm', @k, @ttl, @Detail,
            N'Moi', N'agent', @sig, @Evidence, 1, SYSDATETIME()
        );

        SET @Id = CAST(SCOPE_IDENTITY() AS int);
        SET @IsNew = 1;

        IF @tr = 0 COMMIT TRAN;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
        BEGIN
            IF @tr = 0 ROLLBACK TRAN;
            ELSE IF XACT_STATE() = 1 ROLLBACK TRAN sp_AgentReportIssue;
        END
        ;THROW;
    END CATCH
END
GO

/* 5. Cấp quyền cho tài khoản Agent (mes_app đã có quyền toàn bảng dbo.BugReport ở 49_BaoLoi.sql) */
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
    GRANT EXECUTE ON dbo.usp_AgentReportIssue TO mes_agent_ro;
GO

PRINT N'89_AgentTuSua: xong';
GO
