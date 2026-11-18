SET NOCOUNT ON;
PRINT N'Bảng cấu hình web (phải có dbo.WebSetting):';
SELECT OBJECT_ID(N'dbo.WebSetting') AS WebSettingId;
PRINT N'Cấu hình phân quyền đã lưu (trống = đang dùng mặc định):';
SELECT Name, UpdatedAt, UpdatedBy, LEFT(Value, 400) AS Value FROM dbo.WebSetting;
