/* 33_LoiDucPhanTich.sql – (24/11/2026) Nhập lỗi đúc nhanh + Phân tích sản xuất (KE_HOACH_MO_RONG.md nhóm 7: A1, A2, A3).
   - dbo.DefectType: danh mục loại lỗi đúc (Quản trị sửa ở Danh mục → Loại lỗi đúc); nạp sẵn 13 lỗi hay gặp.
   - dbo.Reject thêm cột: MoldId (khuôn làm ra sản phẩm lỗi), Kind (0 = lỗi sản phẩm, 1 = phế khởi động / chỉnh máy),
     PhotoFile (ảnh lỗi, thư mục con Loi\yyyy\MM của PhotoDir).
   - OEE: không đổi thủ tục – Q đã trừ mọi dòng Reject (cả lỗi lẫn phế khởi động).
   Chạy lại được nhiều lần. */
USE MES;
GO
SET NOCOUNT ON;
GO
IF OBJECT_ID(N'dbo.DefectType') IS NULL
CREATE TABLE dbo.DefectType (
    Code       nvarchar(20)  NOT NULL CONSTRAINT PK_DefectType PRIMARY KEY,
    Name       nvarchar(60)  NOT NULL,
    Category   nvarchar(30)  NULL,
    SortOrder  int           NOT NULL CONSTRAINT DF_DefectType_Sort DEFAULT (0),
    Active     bit           NOT NULL CONSTRAINT DF_DefectType_Active DEFAULT (1)
);
GO
IF NOT EXISTS (SELECT 1 FROM dbo.DefectType)
INSERT dbo.DefectType (Code, Name, Category, SortOrder) VALUES
 (N'BAVIA',    N'Bavia',                       N'Ngoại quan', 10),
 (N'THIEU',    N'Thiếu liệu',                  N'Ngoại quan', 20),
 (N'LOM',      N'Co ngót / lõm',               N'Ngoại quan', 30),
 (N'CONG',     N'Cong vênh',                   N'Kích thước', 40),
 (N'BOT',      N'Bọt khí / rỗ',                N'Ngoại quan', 50),
 (N'DONG',     N'Vệt dòng chảy / đường hàn',   N'Ngoại quan', 60),
 (N'CHAY',     N'Cháy / đen',                  N'Ngoại quan', 70),
 (N'BAC',      N'Vệt bạc (ẩm)',                N'Ngoại quan', 80),
 (N'TRAY',     N'Trầy xước / va đập',          N'Ngoại quan', 90),
 (N'TAPCHAT',  N'Tạp chất / đốm đen',          N'Ngoại quan', 100),
 (N'MAU',      N'Sai màu',                     N'Ngoại quan', 110),
 (N'KICHTHUOC',N'Sai kích thước',              N'Kích thước', 120),
 (N'KHAC',     N'Khác',                        NULL,          999);
GO
IF COL_LENGTH(N'dbo.Reject', N'MoldId') IS NULL
    ALTER TABLE dbo.Reject ADD MoldId int NULL CONSTRAINT FK_Reject_Mold REFERENCES dbo.Mold(MoldId);
IF COL_LENGTH(N'dbo.Reject', N'Kind') IS NULL
    ALTER TABLE dbo.Reject ADD Kind tinyint NOT NULL CONSTRAINT DF_Reject_Kind DEFAULT (0) CONSTRAINT CK_Reject_Kind CHECK (Kind IN (0, 1));
IF COL_LENGTH(N'dbo.Reject', N'PhotoFile') IS NULL
    ALTER TABLE dbo.Reject ADD PhotoFile nvarchar(200) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Reject_Mold')
    CREATE INDEX IX_Reject_Mold ON dbo.Reject (MoldId, ShiftDate) INCLUDE (Qty, Kind, DefectType);
GO
/* Dòng lỗi cũ chưa có khuôn: lấy khuôn đang lắp trên máy lúc nhập */
UPDATE r SET MoldId = cm.MoldId
FROM dbo.Reject r
CROSS APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc
             WHERE mc.MachineId = r.MachineId AND mc.StartTime <= r.EnteredAt ORDER BY mc.StartTime DESC, mc.Id DESC) cm
WHERE r.MoldId IS NULL AND cm.MoldId IS NOT NULL;
GO
/* Grafana đọc được danh mục lỗi */
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.DefectType TO mes_grafana;
GO
PRINT N'33_LoiDucPhanTich: xong';
GO
