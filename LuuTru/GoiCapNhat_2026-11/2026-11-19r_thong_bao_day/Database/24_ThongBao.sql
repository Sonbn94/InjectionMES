/* 24_ThongBao.sql – (19/11/2026) Thông báo đẩy trên app MES (PHUONG_AN_THONG_BAO.md).
   - dbo.PushSubscription: mỗi điện thoại / trình duyệt đã bấm "Bật thông báo" = 1 dòng (khóa Web Push của thiết bị).
   - dbo.Notification: mỗi thông báo (1 sự cố = 1 dòng, nhắc lại thì cập nhật SendCount). ResolvedAt = sự cố đã hết.
   - dbo.NotificationUser: người nhận + đã đọc chưa (chuông 🔔 trong app).
   Cài đặt (loại nào bật, ngưỡng, người nhận, mẫu tin, giờ yên lặng, công tắc gửi push) và khóa VAPID của server lưu ở
   dbo.WebSetting (Name = 'Notify', 'NotifyVapid') – không cần bảng riêng.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.PushSubscription') IS NULL
BEGIN
    CREATE TABLE dbo.PushSubscription (
        Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PushSubscription PRIMARY KEY,
        UserId     int            NOT NULL CONSTRAINT FK_PushSubscription_User REFERENCES dbo.AppUser(UserId) ON DELETE CASCADE,
        Endpoint   nvarchar(1000) NOT NULL,          -- địa chỉ dịch vụ đẩy của thiết bị (Google / Apple / Mozilla…)
        P256dh     varchar(200)   NOT NULL,          -- khóa công khai của thiết bị (base64url)
        Auth       varchar(100)   NOT NULL,          -- auth secret (base64url)
        UserAgent  nvarchar(300)  NULL,
        CreatedAt  datetime2(0)   NOT NULL CONSTRAINT DF_PushSubscription_CreatedAt DEFAULT (SYSDATETIME()),
        LastOkAt   datetime2(0)   NULL,
        LastError  nvarchar(400)  NULL,
        FailCount  int            NOT NULL CONSTRAINT DF_PushSubscription_FailCount DEFAULT (0)
    );
    CREATE INDEX IX_PushSubscription_User ON dbo.PushSubscription (UserId);
END
GO
IF OBJECT_ID(N'dbo.Notification') IS NULL
BEGIN
    CREATE TABLE dbo.Notification (
        Id          bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Notification PRIMARY KEY,
        CreatedAt   datetime2(0)   NOT NULL CONSTRAINT DF_Notification_CreatedAt DEFAULT (SYSDATETIME()),
        RuleCode    varchar(30)    NOT NULL,         -- loại: STOP_LONG, ALARM, OFFLINE, MOLD_DUE, MOLD_OVER, SYSTEM, TEST
        EventKey    nvarchar(200)  NOT NULL,         -- nhận diện sự cố (không báo trùng)
        Title       nvarchar(200)  NOT NULL,
        Body        nvarchar(1000) NULL,
        Url         nvarchar(300)  NULL,             -- bấm vào thông báo thì mở (#downtime?machine=…)
        Urgent      bit            NOT NULL CONSTRAINT DF_Notification_Urgent DEFAULT (0),
        MachineId   int            NULL,
        ResolvedAt  datetime2(0)   NULL,             -- sự cố đã hết (máy chạy lại, đã gán lý do, đã bảo dưỡng…)
        SendCount   int            NOT NULL CONSTRAINT DF_Notification_SendCount DEFAULT (0),   -- số lần đã gửi push (kể cả nhắc lại)
        LastSentAt  datetime2(0)   NULL,
        PushOk      int            NOT NULL CONSTRAINT DF_Notification_PushOk DEFAULT (0),      -- số thiết bị nhận được (cộng dồn)
        PushFail    int            NOT NULL CONSTRAINT DF_Notification_PushFail DEFAULT (0),
        PushNote    nvarchar(300)  NULL              -- vì sao không gửi push (đang tắt, giờ yên lặng, chưa ai bật…) / lỗi gần nhất
    );
    CREATE INDEX IX_Notification_Rule ON dbo.Notification (RuleCode, ResolvedAt) INCLUDE (EventKey);
    CREATE INDEX IX_Notification_Created ON dbo.Notification (CreatedAt);
END
GO
IF OBJECT_ID(N'dbo.NotificationUser') IS NULL
BEGIN
    CREATE TABLE dbo.NotificationUser (
        NotificationId bigint NOT NULL CONSTRAINT FK_NotificationUser_Notification REFERENCES dbo.Notification(Id) ON DELETE CASCADE,
        UserId         int    NOT NULL CONSTRAINT FK_NotificationUser_User REFERENCES dbo.AppUser(UserId) ON DELETE CASCADE,
        ReadAt         datetime2(0) NULL,
        CONSTRAINT PK_NotificationUser PRIMARY KEY (NotificationId, UserId)
    );
    CREATE INDEX IX_NotificationUser_User ON dbo.NotificationUser (UserId, ReadAt);
END
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PushSubscription TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Notification TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.NotificationUser TO mes_app;
END
GO
PRINT N'24_ThongBao: xong';
GO
