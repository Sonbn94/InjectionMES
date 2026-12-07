/* 83_SmedKiemSoat.sql – Kiểm soát chặt chẽ thời gian thay khuôn (SMED Giai đoạn 1 + 2, 07/12/2026).
   - dbo.Machine.ClampTon: lực kẹp máy (Tấn) để áp định mức mục tiêu SMED theo cỡ máy.
   - dbo.MoldChange: phân loại Theo KH (PLANNED) / Đột xuất (UNPLANNED), KTV thực hiện (Technician),
     lý do ghi lùi giờ (BackdateReason), giải trình vượt chuẩn SMED (OverReason / OverNote / OverBy / OverAt),
     và cờ đánh dấu đã tự gán lý do dừng (AutoReasonApplied) để hoàn tác sạch nếu xóa.
   - Bổ sung một số mục lý do cấp 2 thường gặp khi vượt chuẩn SMED vào dbo.StopReasonL2.
   Chạy lại nhiều lần an toàn (idempotent). */
USE MES;
GO
SET NOCOUNT ON;
GO

IF COL_LENGTH(N'dbo.Machine', N'ClampTon') IS NULL
    ALTER TABLE dbo.Machine ADD ClampTon int NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'ChangeType') IS NULL
    ALTER TABLE dbo.MoldChange ADD ChangeType varchar(10) NOT NULL CONSTRAINT DF_MoldChange_ChangeType DEFAULT ('PLANNED');
GO

IF COL_LENGTH(N'dbo.MoldChange', N'Technician') IS NULL
    ALTER TABLE dbo.MoldChange ADD Technician nvarchar(50) NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'BackdateReason') IS NULL
    ALTER TABLE dbo.MoldChange ADD BackdateReason nvarchar(200) NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'OverReason') IS NULL
    ALTER TABLE dbo.MoldChange ADD OverReason nvarchar(100) NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'OverNote') IS NULL
    ALTER TABLE dbo.MoldChange ADD OverNote nvarchar(300) NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'OverBy') IS NULL
    ALTER TABLE dbo.MoldChange ADD OverBy nvarchar(50) NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'OverAt') IS NULL
    ALTER TABLE dbo.MoldChange ADD OverAt datetime2(0) NULL;
GO

IF COL_LENGTH(N'dbo.MoldChange', N'AutoReasonApplied') IS NULL
    ALTER TABLE dbo.MoldChange ADD AutoReasonApplied bit NOT NULL CONSTRAINT DF_MoldChange_AutoReason DEFAULT (0);
GO

IF OBJECT_ID(N'dbo.CK_MoldChange_ChangeType') IS NULL
    ALTER TABLE dbo.MoldChange WITH CHECK ADD CONSTRAINT CK_MoldChange_ChangeType CHECK (ChangeType IN ('PLANNED', 'UNPLANNED'));
GO

/* Bổ sung lý do cấp 2 cho giải trình vượt chuẩn SMED (chỉ thêm nếu chưa có) */
IF OBJECT_ID(N'dbo.StopReasonL2', N'U') IS NOT NULL
BEGIN
    DECLARE @add TABLE (ReasonCode varchar(30), Name nvarchar(100), SortOrder int);
    INSERT INTO @add VALUES
        ('KHUONKH', N'Chờ cẩu / thiết bị nâng', 50),
        ('KHUONKH', N'Kẹt bu-lông / cơ khí lắp khuôn', 60),
        ('KHUONKH', N'Đấu nước / dầu / điện khuôn lâu', 70),
        ('KHUONKH', N'Thiếu nhựa / chờ sấy liệu', 80),
        ('KHUON',   N'Chờ cẩu / thiết bị nâng', 80),
        ('KHUON',   N'Chờ QC mẫu đầu', 90);

    INSERT INTO dbo.StopReasonL2 (ReasonCode, Name, SortOrder, Active)
    SELECT a.ReasonCode, a.Name, a.SortOrder, 1
    FROM @add a
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.StopReasonL2 x
        WHERE x.ReasonCode = a.ReasonCode AND x.Name = a.Name
    );
END
GO

PRINT N'83_SmedKiemSoat.sql: hoàn tất.';
GO
