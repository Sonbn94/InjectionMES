/* =====================================================================
   InjectionMES – 56_LyDoDungTuDong.sql   (30/11/2026)
   Giảm số lần nhập lý do dừng (phần 1a):
     - Thêm mã lý do dừng 'DUNGNGAN' (Dừng ngắn tự động, IsPlanned = 0) nếu chưa có.
       Nếu bảng dbo.StopReason có cột Icon / SortOrder thì cập nhật Icon = 'player-skip-forward', SortOrder = 85.
     - Nâng ngưỡng hỏi lý do dừng (dbo.WebSetting Name = 'Downtime', minMinutes) từ < 15 lên 15 phút,
       giữ nguyên runSec hiện có (mặc định 120 nếu chưa có dòng hoặc runSec không hợp lệ).
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.StopReason WHERE Code = 'DUNGNGAN')
    INSERT dbo.StopReason (Code, Name, Category, IsPlanned)
    VALUES ('DUNGNGAN', N'Dừng ngắn (tự động)', N'Dừng ngắn', 0);
GO

IF COL_LENGTH(N'dbo.StopReason', N'Icon') IS NOT NULL
    EXEC sp_executesql N'UPDATE dbo.StopReason SET Icon = ''player-skip-forward'' WHERE Code = ''DUNGNGAN'';';
IF COL_LENGTH(N'dbo.StopReason', N'SortOrder') IS NOT NULL
    EXEC sp_executesql N'UPDATE dbo.StopReason SET SortOrder = 85 WHERE Code = ''DUNGNGAN'';';
GO

IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.WebSetting WHERE Name = N'Downtime')
    BEGIN
        INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy)
        VALUES (N'Downtime', N'{"minMinutes":15,"runSec":120}', SYSDATETIME(), N'56_LyDoDungTuDong');
    END
    ELSE
    BEGIN
        UPDATE dbo.WebSetting
        SET Value = CONCAT(N'{"minMinutes":15,"runSec":', ISNULL(TRY_CAST(JSON_VALUE(Value, '$.runSec') AS int), 120), N'}'),
            UpdatedAt = SYSDATETIME(),
            UpdatedBy = N'56_LyDoDungTuDong'
        WHERE Name = N'Downtime'
          AND (TRY_CAST(JSON_VALUE(Value, '$.minMinutes') AS int) IS NULL
               OR TRY_CAST(JSON_VALUE(Value, '$.minMinutes') AS int) < 15);
    END
END
GO

PRINT N'56_LyDoDungTuDong: xong';
GO
