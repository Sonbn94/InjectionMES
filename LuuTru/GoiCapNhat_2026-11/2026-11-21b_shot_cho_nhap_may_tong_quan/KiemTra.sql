-- Kiểm tra gói 2026-11-21b: khuôn còn chờ nhập số shot / chờ xác nhận
USE MES;
SELECT s.MoldId, s.Model, s.Item, s.MoldNo, s.MissingCount AS ChoNhapSo, s.PendingCount AS ChoXacNhan FROM dbo.vw_MoldShotStatus s WHERE s.Active = 1 AND s.MissingCount + s.PendingCount > 0;
SELECT TOP (5) Id, MoldId, Kind, Status, ConfirmedBy, ConfirmNote FROM dbo.MoldCounter WHERE ConfirmNote LIKE N'Tự đóng%' ORDER BY Id DESC;