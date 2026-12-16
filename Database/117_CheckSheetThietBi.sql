/* 117_CheckSheetThietBi.sql – (16/12/2026) Check sheet Thiết bị:
   - Thêm cột phân quyền/phân nhóm (AppUser.Dept, Machine.IsStandard, CsTemplate.GroupCode, CsResult/CsSlot/CsAction).
   - Bảng mới CsShiftRun (chốt phiên ca kiểm tra thiết bị) và EquipHandover (bàn giao máy mẫu).
   - Cập nhật CK_CsAction_Status và UX_CsAction_Open hỗ trợ trạng thái 'Review'.
   - Nạp 4 mẫu: CS_TB_MAY, CS_TB_KHI, CS_TB_NUOC, CS_TB_TUAN (Active = 0, chỉ nạp khi chưa có).
   Idempotent, chạy lại nhiều lần không lỗi. */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- 1. Thêm cột mới trên các bảng hiện có ---------- */
IF OBJECT_ID(N'dbo.AppUser', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.AppUser', N'Dept') IS NULL
    ALTER TABLE dbo.AppUser ADD Dept nvarchar(10) NULL;
GO

IF OBJECT_ID(N'dbo.Machine', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.Machine', N'IsStandard') IS NULL
    ALTER TABLE dbo.Machine ADD IsStandard bit NOT NULL CONSTRAINT DF_Machine_IsStandard DEFAULT (0);
GO

IF OBJECT_ID(N'dbo.CsTemplate', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.CsTemplate', N'GroupCode') IS NULL
    ALTER TABLE dbo.CsTemplate ADD GroupCode varchar(10) NULL;
GO

IF OBJECT_ID(N'dbo.CsTemplate', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.CsTemplate', N'ActivatedAt') IS NULL
    ALTER TABLE dbo.CsTemplate ADD ActivatedAt datetime2(0) NULL;
GO

IF OBJECT_ID(N'dbo.CsResult', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.CsResult', N'IssueType') IS NULL
    ALTER TABLE dbo.CsResult ADD IssueType varchar(10) NULL;
GO

IF OBJECT_ID(N'dbo.CsSlot', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.CsSlot', N'ViaQr') IS NULL
        ALTER TABLE dbo.CsSlot ADD ViaQr bit NULL;
    IF COL_LENGTH(N'dbo.CsSlot', N'ClientAt') IS NULL
        ALTER TABLE dbo.CsSlot ADD ClientAt datetime2(0) NULL;
    IF COL_LENGTH(N'dbo.CsSlot', N'IsFast') IS NULL
        ALTER TABLE dbo.CsSlot ADD IsFast bit NULL;
END
GO

IF OBJECT_ID(N'dbo.CsAction', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.CsAction', N'IssueType') IS NULL
        ALTER TABLE dbo.CsAction ADD IssueType varchar(10) NULL;
    IF COL_LENGTH(N'dbo.CsAction', N'ClosedBy') IS NULL
        ALTER TABLE dbo.CsAction ADD ClosedBy nvarchar(50) NULL;
    IF COL_LENGTH(N'dbo.CsAction', N'ClosedAt') IS NULL
        ALTER TABLE dbo.CsAction ADD ClosedAt datetime2(0) NULL;
    IF COL_LENGTH(N'dbo.CsAction', N'RejectNote') IS NULL
        ALTER TABLE dbo.CsAction ADD RejectNote nvarchar(500) NULL;
END
GO

/* ---------- 2. Tạo bảng mới: CsShiftRun & EquipHandover ---------- */
IF OBJECT_ID(N'dbo.CsShiftRun', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CsShiftRun (
        Id          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsShiftRun PRIMARY KEY,
        GroupCode   varchar(10)   NOT NULL,
        WorkDate    date          NOT NULL,
        SlotKey     varchar(20)   NOT NULL,
        CompletedAt datetime2(0)  NOT NULL CONSTRAINT DF_CsShiftRun_CompletedAt DEFAULT (SYSDATETIME()),
        CompletedBy nvarchar(50)  NULL,
        CONSTRAINT UQ_CsShiftRun UNIQUE (GroupCode, WorkDate, SlotKey)
    );
END
GO

IF OBJECT_ID(N'dbo.EquipHandover', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EquipHandover (
        Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EquipHandover PRIMARY KEY,
        MachineId  int           NOT NULL CONSTRAINT FK_EquipHandover_Machine REFERENCES dbo.Machine(MachineId),
        Note       nvarchar(500) NULL,
        PhotoFile  nvarchar(260) NULL,
        Status     varchar(10)   NOT NULL CONSTRAINT DF_EquipHandover_Status DEFAULT ('Pending'),
        CreatedBy  nvarchar(50)  NULL,
        CreatedAt  datetime2(0)  NOT NULL CONSTRAINT DF_EquipHandover_CreatedAt DEFAULT (SYSDATETIME()),
        AcceptedBy nvarchar(50)  NULL,
        AcceptedAt datetime2(0)  NULL,
        CONSTRAINT CK_EquipHandover_Status CHECK (Status IN ('Pending','Accepted','Cancel'))
    );
    CREATE INDEX IX_EquipHandover_Status ON dbo.EquipHandover (Status, MachineId);
END
GO

/* ---------- 3. Cập nhật CK_CsAction_Status & UX_CsAction_Open thêm 'Review' ---------- */
IF OBJECT_ID(N'dbo.CsAction', N'U') IS NOT NULL
BEGIN
    IF EXISTS (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.CsAction')
          AND name = N'CK_CsAction_Status'
          AND definition NOT LIKE N'%Review%'
    )
    BEGIN
        ALTER TABLE dbo.CsAction DROP CONSTRAINT CK_CsAction_Status;
        ALTER TABLE dbo.CsAction ADD CONSTRAINT CK_CsAction_Status CHECK (Status IN ('New','Doing','Review','Done','Cancel'));
    END
    ELSE IF NOT EXISTS (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.CsAction')
          AND name = N'CK_CsAction_Status'
    )
    BEGIN
        ALTER TABLE dbo.CsAction ADD CONSTRAINT CK_CsAction_Status CHECK (Status IN ('New','Doing','Review','Done','Cancel'));
    END

    IF EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.CsAction')
          AND name = N'UX_CsAction_Open'
          AND (filter_definition IS NULL OR filter_definition NOT LIKE N'%Review%')
    )
    BEGIN
        DROP INDEX UX_CsAction_Open ON dbo.CsAction;
        CREATE UNIQUE INDEX UX_CsAction_Open ON dbo.CsAction (SheetId, SlotKey, ItemKey) WHERE Status IN ('New','Doing','Review');
    END
    ELSE IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.CsAction')
          AND name = N'UX_CsAction_Open'
    )
    BEGIN
        CREATE UNIQUE INDEX UX_CsAction_Open ON dbo.CsAction (SheetId, SlotKey, ItemKey) WHERE Status IN ('New','Doing','Review');
    END
END
GO

/* ---------- 4. Nạp 4 mẫu Check sheet Thiết bị (Active = 0, không ghi đè mẫu đã có) ---------- */
IF OBJECT_ID(N'dbo.CsTemplate', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.CsTemplateVer', N'U') IS NOT NULL
BEGIN
    DECLARE @slotsDay nvarchar(max) = N'[{"key":"s1","label":"Ca ngày","due":"09:00","nextDay":false,"grace":60,"openBefore":60},{"key":"s2","label":"Ca đêm","due":"21:00","nextDay":false,"grace":60,"openBefore":60}]';
    DECLARE @slotsWeek nvarchar(max) = N'[{"key":"s1","label":"Trong ngày","due":"18:00","nextDay":false,"grace":120,"openBefore":600}]';

    DECLARE @symOkNg nvarchar(max) = N'[{"code":"OK","label":"OK","abnormal":false},{"code":"NG","label":"NG","abnormal":true}]';
    DECLARE @symOkNgMd nvarchar(max) = N'[{"code":"OK","label":"OK","abnormal":false},{"code":"NG","label":"NG","abnormal":true},{"code":"MD","label":"Máy dừng","abnormal":false}]';
    DECLARE @symOkNgKc nvarchar(max) = N'[{"code":"OK","label":"OK","abnormal":false},{"code":"NG","label":"NG","abnormal":true},{"code":"KC","label":"Không có","abnormal":false}]';
    DECLARE @symOkNgKcMd nvarchar(max) = N'[{"code":"OK","label":"OK","abnormal":false},{"code":"NG","label":"NG","abnormal":true},{"code":"KC","label":"Không có","abnormal":false},{"code":"MD","label":"Máy dừng","abnormal":false}]';

    DECLARE @tailSym nvarchar(200) = N',"unit":"","min":null,"max":null,"photo":"abnormal","note":"abnormal","optional":false,"only":""}';
    DECLARE @tailSymStd nvarchar(200) = N',"unit":"","min":null,"max":null,"photo":"abnormal","note":"abnormal","optional":false,"only":"std"}';

    DECLARE @t int, @v int, @items nvarchar(max), @def nvarchar(max);

    /* 4.1 CS_TB_MAY */
    IF NOT EXISTS (SELECT 1 FROM dbo.CsTemplate WHERE Code = 'CS_TB_MAY')
    BEGIN
        SET @items = N'['
            + N'{"key":"i1","group":"Mọi máy","text":"Khí nén tại máy","std":"Không xì khí ở khớp nối, van","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i2","group":"Mọi máy","text":"Máy nước nóng / lạnh, ống nước","std":"Chạy ổn định, ống không phồng, không rò nước ra sàn","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i3","group":"Mọi máy","text":"Robot và tay gắp","std":"Giác hút, kẹp gate chắc; dây, ốc không lỏng","method":"","type":"sym","symbols":' + @symOkNgMd + @tailSym
            + N',{"key":"i4","group":"Mọi máy","text":"Cửa an toàn, cảm biến cửa","std":"Đủ, không nối tắt, dây không đứt","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i5","group":"Mọi máy","text":"Dầu mỡ, tiếng ồn, độ rung","std":"Không rò dầu mỡ, không có tiếng lạ","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i6","group":"Theo máy","text":"Bộ điều khiển Hot runner","std":"Hiển thị bình thường, dây gọn gàng","method":"","type":"sym","symbols":' + @symOkNgKcMd + @tailSym
            + N',{"key":"i7","group":"Theo máy","text":"Jig / body cắt, dập, khoan gate","std":"Bắt chắc, không mòn, không kẹt","method":"","type":"sym","symbols":' + @symOkNgKcMd + @tailSym
            + N',{"key":"i8","group":"Theo máy","text":"Máy sấy nhựa tại máy","std":"Đạt nhiệt độ cài đặt, cấp nhựa bình thường","method":"","type":"sym","symbols":' + @symOkNgKcMd + @tailSym
            + N',{"key":"i9","group":"Theo máy","text":"Camera kiểm hàng","std":"Hoạt động, đúng vị trí","method":"","type":"sym","symbols":' + @symOkNgKcMd + @tailSym
            + N',{"key":"i10","group":"Theo máy","text":"Hiện trường 5S sau chuẩn hóa","std":"Đúng layout bàn giao, không bừa bãi","method":"","type":"sym","symbols":' + @symOkNg + @tailSymStd
            + N']';
        SET @def = N'{"slots":' + @slotsDay + N',"items":' + @items + N',"notify":{"onAbnormal":true,"onLate":true}}';

        INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy, GroupCode)
        VALUES ('CS_TB_MAY', N'Kiểm tra thiết bị đầu ca – Máy ép', N'SOP-TB-001', 'Machine', NULL, 'Supervisor', 'Engineer', 0, 1, N'seed', 'EQUIP');
        SET @t = SCOPE_IDENTITY();
        INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) VALUES (@t, 1, @def, N'seed');
        SET @v = SCOPE_IDENTITY();
        UPDATE dbo.CsTemplate SET CurrentVerId = @v WHERE Id = @t;
    END

    /* 4.2 CS_TB_KHI */
    IF NOT EXISTS (SELECT 1 FROM dbo.CsTemplate WHERE Code = 'CS_TB_KHI')
    BEGIN
        SET @items = N'['
            + N'{"key":"i1","group":"Khí nén","text":"Áp suất khí nén","std":"6 – 8 kg/cm²","method":"","type":"num","symbols":[],"unit":"kg/cm²","min":6,"max":8,"photo":"abnormal","note":"abnormal","optional":false,"only":""}'
            + N',{"key":"i2","group":"Khí nén","text":"Rò rỉ máy nén khí, đường ống","std":"Không xì khí","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N']';
        SET @def = N'{"slots":' + @slotsDay + N',"items":' + @items + N',"notify":{"onAbnormal":true,"onLate":true}}';

        INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy, GroupCode)
        VALUES ('CS_TB_KHI', N'Kiểm tra khí nén ngoài xưởng', NULL, 'Other', N'["Khí nén ngoài xưởng"]', 'Supervisor', 'Engineer', 0, 2, N'seed', 'EQUIP');
        SET @t = SCOPE_IDENTITY();
        INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) VALUES (@t, 1, @def, N'seed');
        SET @v = SCOPE_IDENTITY();
        UPDATE dbo.CsTemplate SET CurrentVerId = @v WHERE Id = @t;
    END

    /* 4.3 CS_TB_NUOC */
    IF NOT EXISTS (SELECT 1 FROM dbo.CsTemplate WHERE Code = 'CS_TB_NUOC')
    BEGIN
        SET @items = N'['
            + N'{"key":"i1","group":"Nước giải nhiệt","text":"Áp suất nước","std":"4 – 7 kg/cm²","method":"","type":"num","symbols":[],"unit":"kg/cm²","min":4,"max":7,"photo":"abnormal","note":"abnormal","optional":false,"only":""}'
            + N',{"key":"i2","group":"Nước giải nhiệt","text":"Bơm, tháp giải nhiệt","std":"Chạy bình thường, không tiếng lạ","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i3","group":"Nước giải nhiệt","text":"Rò rỉ đường ống nước","std":"Không rò","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N']';
        SET @def = N'{"slots":' + @slotsDay + N',"items":' + @items + N',"notify":{"onAbnormal":true,"onLate":true}}';

        INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy, GroupCode)
        VALUES ('CS_TB_NUOC', N'Kiểm tra nước giải nhiệt ngoài xưởng', NULL, 'Other', N'["Nước giải nhiệt ngoài xưởng"]', 'Supervisor', 'Engineer', 0, 3, N'seed', 'EQUIP');
        SET @t = SCOPE_IDENTITY();
        INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) VALUES (@t, 1, @def, N'seed');
        SET @v = SCOPE_IDENTITY();
        UPDATE dbo.CsTemplate SET CurrentVerId = @v WHERE Id = @t;
    END

    /* 4.4 CS_TB_TUAN */
    IF NOT EXISTS (SELECT 1 FROM dbo.CsTemplate WHERE Code = 'CS_TB_TUAN')
    BEGIN
        SET @items = N'['
            + N'{"key":"i1","group":"An toàn","text":"Nút dừng khẩn cấp (thử khi máy dừng)","std":"Dừng ngay","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i2","group":"An toàn","text":"Interlock robot","std":"Robot dừng khi mở cửa","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i3","group":"Bảo trì tuần","text":"Lọc, quạt tủ điện","std":"Sạch, quạt chạy","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N',{"key":"i4","group":"Bảo trì tuần","text":"Lọc máy nước","std":"Sạch, không nghẹt","method":"","type":"sym","symbols":' + @symOkNgKc + @tailSym
            + N',{"key":"i5","group":"Bảo trì tuần","text":"Mức dầu thủy lực","std":"Trong vạch","method":"","type":"sym","symbols":' + @symOkNgKc + @tailSym
            + N',{"key":"i6","group":"An toàn","text":"Đèn báo, còi","std":"Hoạt động","method":"","type":"sym","symbols":' + @symOkNg + @tailSym
            + N']';
        SET @def = N'{"slots":' + @slotsWeek + N',"items":' + @items + N',"notify":{"onAbnormal":true,"onLate":true},"trigger":"weekly"}';

        INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy, GroupCode)
        VALUES ('CS_TB_TUAN', N'Kiểm tra thiết bị hằng tuần', NULL, 'Machine', NULL, 'Supervisor', 'Engineer', 0, 4, N'seed', 'EQUIPW');
        SET @t = SCOPE_IDENTITY();
        INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) VALUES (@t, 1, @def, N'seed');
        SET @v = SCOPE_IDENTITY();
        UPDATE dbo.CsTemplate SET CurrentVerId = @v WHERE Id = @t;
    END
END
GO

/* ---------- 5. Cấp quyền cho mes_app ---------- */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE ON dbo.CsShiftRun TO mes_app;
    GRANT SELECT, INSERT, UPDATE ON dbo.EquipHandover TO mes_app;
    GRANT UPDATE ON dbo.Machine TO mes_app;
END
GO
PRINT N'117_CheckSheetThietBi: xong';
GO
