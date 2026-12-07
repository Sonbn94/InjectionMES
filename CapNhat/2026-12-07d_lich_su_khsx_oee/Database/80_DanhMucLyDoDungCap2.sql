-- =============================================================================
-- 80_DanhMucLyDoDungCap2.sql  (07/12/2026)
-- Tao danh muc dbo.StopReasonL2 de quan ly them/sua/xoa Ly do dung cap 2
-- ngay tren giao dien Danh muc -> Ly do dung cap 2 (thay cho mang cung app.js).
-- Tu dong nap san 38 muc mac dinh cho cac nhom ly do cap 1 (idempotent).
-- =============================================================================
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.StopReasonL2', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StopReasonL2 (
        Id         int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_StopReasonL2 PRIMARY KEY,
        ReasonCode varchar(30)   NOT NULL,
        Name       nvarchar(100) NOT NULL,
        SortOrder  int           NOT NULL CONSTRAINT DF_StopReasonL2_Sort DEFAULT (0),
        Active     bit           NOT NULL CONSTRAINT DF_StopReasonL2_Active DEFAULT (1),
        CONSTRAINT UQ_StopReasonL2_Reason_Name UNIQUE (ReasonCode, Name)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.StopReasonL2') AND name = N'IX_StopReasonL2_Reason')
    CREATE INDEX IX_StopReasonL2_Reason ON dbo.StopReasonL2 (ReasonCode, Active, SortOrder, Name);
GO

-- Nap san danh sach mac dinh (chi chen neu chua co)
DECLARE @seed TABLE (ReasonCode varchar(30), Name nvarchar(100), SortOrder int);
INSERT INTO @seed (ReasonCode, Name, SortOrder) VALUES
    ('MAYHONG',   N'Thủy lực / Áp suất', 10),
    ('MAYHONG',   N'Gia nhiệt / Đầu phun', 20),
    ('MAYHONG',   N'Kẹt khuôn / Đẩy SP', 30),
    ('MAYHONG',   N'Robot lấy SP', 40),
    ('MAYHONG',   N'Jig khoan gate / Phụ trợ', 50),
    ('MAYHONG',   N'Tủ điện / Cảm biến', 60),
    ('MAYHONG',   N'Mất tín hiệu MES / I-O', 70),
    ('KHUON',     N'Vệ sinh khuôn', 10),
    ('KHUON',     N'Đứt gate / Tắc nhựa', 20),
    ('KHUON',     N'Chỉnh thông số ép', 30),
    ('KHUON',     N'Kẹt pin / Chốt đẩy / Slide', 40),
    ('KHUON',     N'Rò nước / Dầu khuôn', 50),
    ('KHUON',     N'Thay khuôn đột xuất', 60),
    ('KHUON',     N'Đổi màu / Vệ sinh nòng', 70),
    ('KHUONKH',   N'Lắp / tháo khuôn', 10),
    ('KHUONKH',   N'Lên nhiệt / Sấy liệu', 20),
    ('KHUONKH',   N'Chỉnh thông số đầu lô', 30),
    ('KHUONKH',   N'Chờ QC mẫu đầu', 40),
    ('CHATLUONG', N'Bavia', 10),
    ('CHATLUONG', N'Thiếu liệu', 20),
    ('CHATLUONG', N'Cháy khí / Vết bạc', 30),
    ('CHATLUONG', N'Cong vênh / Co rút', 40),
    ('CHATLUONG', N'Lẫn màu / Dị vật', 50),
    ('CHATLUONG', N'Chờ QC duyệt mẫu', 60),
    ('VATLIEU',   N'Hết nhựa', 10),
    ('VATLIEU',   N'Chờ sấy nhựa', 20),
    ('VATLIEU',   N'Hết SUS / Insert', 30),
    ('VATLIEU',   N'Đổi mẻ / Lọc tạp chất', 40),
    ('NHANSU',    N'Không có người thay máy', 10),
    ('NHANSU',    N'Dừng giải lao', 20),
    ('NHANSU',    N'Thiếu công nhân đứng máy', 30),
    ('NHANSU',    N'Họp ca / Đào tạo', 40),
    ('THUKHUON',  N'Thử khuôn mới (T0/T1)', 10),
    ('THUKHUON',  N'Test mẫu R&D', 20),
    ('THUKHUON',  N'Test máy / Hiệu chuẩn', 30),
    ('THUKHUON',  N'Thử vật liệu mới', 40);

INSERT INTO dbo.StopReasonL2 (ReasonCode, Name, SortOrder, Active)
SELECT s.ReasonCode, s.Name, s.SortOrder, 1
FROM @seed s
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.StopReasonL2 x
    WHERE x.ReasonCode = s.ReasonCode AND x.Name = s.Name
);
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.StopReasonL2 TO mes_app;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.StopReasonL2 TO mes_grafana;
GO
