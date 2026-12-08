-- ============================================================================
-- 75_VaiTroVanPhong.sql
-- Thêm vai trò 'Office' (Nhân viên văn phòng) vào hệ thống phân quyền MES:
--   1. Mở rộng CHECK constraint CK_AppUser_Role trên dbo.AppUser cho phép 'Office'.
--   2. Nếu dbo.WebSetting ('Access') đã có cấu hình lưu trước khi có 'Office'
--      (chưa có '"Office"' và chưa có '"officeInit"'), tự động bổ sung 1 lần
--      quyền mặc định gói Kế hoạch & Báo cáo cho 'Office' mà giữ nguyên 100%
--      các tùy chỉnh hiện tại của Viewer / Supervisor / Engineer / Admin.
-- Idempotent, UTF-8 BOM.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.AppUser', N'U') IS NOT NULL
BEGIN
    IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AppUser_Role' AND parent_object_id = OBJECT_ID(N'dbo.AppUser'))
        ALTER TABLE dbo.AppUser DROP CONSTRAINT CK_AppUser_Role;

    ALTER TABLE dbo.AppUser WITH CHECK ADD CONSTRAINT CK_AppUser_Role
        CHECK ([Role] IN ('Viewer', 'Office', 'Supervisor', 'Engineer', 'Admin'));
END;
GO

IF OBJECT_ID(N'dbo.WebSetting', N'U') IS NOT NULL
BEGIN
    DECLARE @val nvarchar(max);
    SELECT @val = Value FROM dbo.WebSetting WHERE Name = N'Access';

    IF @val IS NOT NULL AND ISJSON(@val) = 1
       AND CHARINDEX(N'"Office"', @val) = 0
       AND CHARINDEX(N'"officeInit"', @val) = 0
    BEGIN
        DECLARE @viewPages TABLE (Id varchar(40));
        INSERT INTO @viewPages (Id) VALUES
            ('overview'), ('oee'), ('shothour'), ('analysis'), ('progress'),
            ('downtime'), ('handover'), ('dtshift'), ('moldshot'), ('checksheet'),
            ('shotreport'), ('rejects'), ('bugs'), ('install');

        DECLARE @editPages TABLE (Id varchar(40));
        INSERT INTO @editPages (Id) VALUES ('progress'), ('shotreport'), ('bugs');

        DECLARE @id varchar(40), @path nvarchar(100);

        DECLARE cv CURSOR LOCAL FAST_FORWARD FOR SELECT Id FROM @viewPages;
        OPEN cv;
        FETCH NEXT FROM cv INTO @id;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @path = N'$.pages.' + @id + N'.view';
            IF JSON_QUERY(@val, @path) IS NOT NULL
                SET @val = JSON_MODIFY(@val, N'append ' + @path, N'Office');
            FETCH NEXT FROM cv INTO @id;
        END;
        CLOSE cv; DEALLOCATE cv;

        DECLARE ce CURSOR LOCAL FAST_FORWARD FOR SELECT Id FROM @editPages;
        OPEN ce;
        FETCH NEXT FROM ce INTO @id;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @path = N'$.pages.' + @id + N'.edit';
            IF JSON_QUERY(@val, @path) IS NOT NULL
                SET @val = JSON_MODIFY(@val, N'append ' + @path, N'Office');
            FETCH NEXT FROM ce INTO @id;
        END;
        CLOSE ce; DEALLOCATE ce;

        SET @val = JSON_MODIFY(@val, N'$.officeInit', CAST(1 AS bit));

        UPDATE dbo.WebSetting
        SET Value = @val, UpdatedAt = SYSDATETIME(), UpdatedBy = N'SQL75'
        WHERE Name = N'Access';
    END;
END;
GO
