/* =====================================================================
   InjectionMES – 36_DanhMucTuyChon.sql   (26/11/2026)
   Các danh sách lựa chọn tự sửa được trên web (Danh mục), không cần sửa code:
   1. dbo.StopReason (Lý do dừng): thêm Icon (tên icon Tabler, vd. 'tool'), SortOrder (thứ tự), Active (đang dùng – bỏ tích = ẩn khỏi
      bảng chọn, lịch sử vẫn giữ). Điền icon mặc định cho 9 lý do có sẵn.
   2. dbo.DefectType (Loại lỗi đúc): thêm Icon.
   3. dbo.ShotDiffReason (Lý do lệch số đếm khuôn) – trước đây cố định trong app.js.
   4. dbo.DowntimeNote (Ghi chú nhanh khi gán lý do dừng) – bấm 1 lần là điền.
   Chạy lại nhiều lần không đổi gì.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

/* ---- 1. Lý do dừng */
IF COL_LENGTH(N'dbo.StopReason', N'Icon') IS NULL
    ALTER TABLE dbo.StopReason ADD Icon varchar(40) NULL;
GO
IF COL_LENGTH(N'dbo.StopReason', N'SortOrder') IS NULL
    ALTER TABLE dbo.StopReason ADD SortOrder int NOT NULL CONSTRAINT DF_StopReason_Sort DEFAULT (0);
GO
IF COL_LENGTH(N'dbo.StopReason', N'Active') IS NULL
    ALTER TABLE dbo.StopReason ADD Active bit NOT NULL CONSTRAINT DF_StopReason_Active DEFAULT (1);
GO
UPDATE r SET Icon = v.Icon
FROM dbo.StopReason r JOIN (VALUES
    ('MAYHONG', 'alert-octagon'), ('BAOTRI', 'tools'), ('KHUON', 'tool'), ('KHUONKH', 'calendar-event'), ('VATLIEU', 'package'),
    ('NHANSU', 'user-off'), ('CHATLUONG', 'shield-check'), ('KHONGKH', 'calendar-off'), ('KHAC', 'dots')) v(Code, Icon) ON v.Code = r.Code
WHERE r.Icon IS NULL;
GO
/* thứ tự mặc định: lý do hay gặp trước (chỉ khi tất cả còn 0) */
IF NOT EXISTS (SELECT 1 FROM dbo.StopReason WHERE SortOrder <> 0)
UPDATE r SET SortOrder = v.S
FROM dbo.StopReason r JOIN (VALUES
    ('MAYHONG', 10), ('KHUON', 20), ('VATLIEU', 30), ('CHATLUONG', 40), ('NHANSU', 50), ('BAOTRI', 60), ('KHUONKH', 70), ('KHONGKH', 80), ('KHAC', 90)) v(Code, S) ON v.Code = r.Code;
GO

/* ---- 2. Loại lỗi đúc */
IF OBJECT_ID(N'dbo.DefectType') IS NOT NULL AND COL_LENGTH(N'dbo.DefectType', N'Icon') IS NULL
    ALTER TABLE dbo.DefectType ADD Icon varchar(40) NULL;
GO

/* ---- 3. Lý do lệch số đếm khuôn */
IF OBJECT_ID(N'dbo.ShotDiffReason') IS NULL
CREATE TABLE dbo.ShotDiffReason (
    Code       varchar(20)   NOT NULL CONSTRAINT PK_ShotDiffReason PRIMARY KEY,
    Name       nvarchar(100) NOT NULL,
    Icon       varchar(40)   NULL,
    SortOrder  int           NOT NULL CONSTRAINT DF_ShotDiffReason_Sort DEFAULT (0),
    Active     bit           NOT NULL CONSTRAINT DF_ShotDiffReason_Active DEFAULT (1)
);
GO
IF NOT EXISTS (SELECT 1 FROM dbo.ShotDiffReason)
INSERT dbo.ShotDiffReason (Code, Name, Icon, SortOrder) VALUES
    ('MP_THAO',   N'Giai đoạn đầu MP – tháo bộ đếm',      'tool',           10),
    ('DEM_HONG',  N'Bộ đếm hỏng / kẹt',                    'alert-triangle', 20),
    ('GHI_NHAM',  N'Lần đọc trước ghi nhầm',               'pencil',         30),
    ('MAT_KN',    N'Máy chưa kết nối / mất dữ liệu shot',  'plug-off',       40),
    ('KHAC',      N'Khác',                                 'dots',           90);
GO

/* ---- 4. Ghi chú nhanh lý do dừng */
IF OBJECT_ID(N'dbo.DowntimeNote') IS NULL
CREATE TABLE dbo.DowntimeNote (
    Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DowntimeNote PRIMARY KEY,
    Text       nvarchar(100) NOT NULL,
    SortOrder  int           NOT NULL CONSTRAINT DF_DowntimeNote_Sort DEFAULT (0),
    Active     bit           NOT NULL CONSTRAINT DF_DowntimeNote_Active DEFAULT (1),
    CONSTRAINT UQ_DowntimeNote_Text UNIQUE (Text)
);
GO
IF NOT EXISTS (SELECT 1 FROM dbo.DowntimeNote)
INSERT dbo.DowntimeNote (Text, SortOrder) VALUES
    (N'Đã báo kỹ thuật', 10), (N'Đang chờ sửa', 20), (N'Đã xử lý xong', 30), (N'Chờ QC duyệt mẫu', 40), (N'Chờ vật tư / phụ tùng', 50);
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT INSERT, UPDATE, DELETE ON dbo.ShotDiffReason TO mes_app;
    GRANT INSERT, UPDATE, DELETE ON dbo.DowntimeNote TO mes_app;
END
GO
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.ShotDiffReason TO mes_grafana;
GO
PRINT N'36_DanhMucTuyChon: xong';
GO
