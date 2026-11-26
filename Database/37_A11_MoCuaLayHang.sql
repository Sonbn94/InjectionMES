/* =====================================================================
   InjectionMES – 37_A11_MoCuaLayHang.sql   (26/11/2026)
   Máy A-11 mở cửa an toàn lấy hàng bằng tay mỗi chu kỳ → FANUC báo cờ EMERGENCY khi cửa mở.
   Bật "EmergencyIsDoor": true trong ConfigJson của A-11: bộ thu thập coi EMERGENCY (không kèm alarm thật) là MỞ CỬA –
   còn ra shot = Chạy, cửa mở lâu không ra shot = Dừng (ghi "MỞ CỬA"), không tính Lỗi, không ghi Cảnh báo máy.
   Máy khác cũng mở cửa lấy hàng: Danh mục → Máy → sửa ConfigJson, thêm  "EmergencyIsDoor": true
   Bỏ: đặt "EmergencyIsDoor": false. Bộ thu thập tự áp dụng trong vòng 1 phút. Chạy lại nhiều lần không đổi gì.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO
UPDATE dbo.Machine
SET ConfigJson = JSON_MODIFY(ConfigJson, '$.EmergencyIsDoor', CAST(1 AS bit))
WHERE Code = 'A-11' AND ISJSON(ConfigJson) = 1 AND JSON_VALUE(ConfigJson, '$.EmergencyIsDoor') IS NULL;
DECLARE @v nvarchar(10) = (SELECT JSON_VALUE(ConfigJson, '$.EmergencyIsDoor') FROM dbo.Machine WHERE Code = 'A-11');
PRINT N'37_A11_MoCuaLayHang: A-11 EmergencyIsDoor = ' + ISNULL(@v, N'(không đặt được)');
GO
