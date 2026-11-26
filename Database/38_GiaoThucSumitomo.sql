/* =====================================================================
   InjectionMES – 38_GiaoThucSumitomo.sql   (26/11/2026)
   Giao thức mới cho máy ép SUMITOMO (SHI iii-System, pIjCom v3.40) – driver SumitomoIII trong InjectionCollector.
   1. dbo.Machine.Protocol cho phép 'SumitomoIII'.
   2. Mẫu cấu hình SUMITOMO-III: 20 tag ánh xạ theo MÃ cột của record SHOT (C300 bộ đếm, T300 chu kỳ…),
      theo bản đồ dữ liệu phân tích từ máy 192.168.6.44 (21/11/2026). Nghĩa nhiều mã còn SUY LUẬN – xem TaiLieu\Sumitomo_iii.md.
   Không thêm máy nào: thêm máy Sumitomo ở web → Danh mục → Máy (Giao thức SumitomoIII, IP của máy ép, Mẫu SUMITOMO-III).
   Chạy lại nhiều lần không đổi gì (mẫu đã có thì giữ nguyên – có thể đã sửa trên web).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Machine_Protocol' AND definition NOT LIKE N'%SumitomoIII%')
    ALTER TABLE dbo.Machine DROP CONSTRAINT CK_Machine_Protocol;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Machine_Protocol')
    ALTER TABLE dbo.Machine ADD CONSTRAINT CK_Machine_Protocol CHECK (Protocol IN ('Focas','SumitomoIII','Euromap63','ModbusIO','None'));
GO

IF OBJECT_ID(N'dbo.MachineTemplate') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III')
INSERT dbo.MachineTemplate (Code, Name, Protocol, ConfigJson, Note)
VALUES (N'SUMITOMO-III', N'SUMITOMO (SHI) – iii-System pIjCom v3.40', 'SumitomoIII', N'{
  "SyncPollMs": 1000,
  "OfflineAfterSec": 20,
  "ShotCounterTag": "ShotCount",
  "CycleTimeTag": "CycleTime_s",
  "IncludeUnmapped": false,
  "SampleIntervalSec": 60,
  "Tags": [
    { "Name": "ShotCount", "Code": "C300", "Unit": "shot", "Kind": "Process", "Desc": "Bộ đếm shot tổng của máy (xác nhận)" },
    { "Name": "CycleTime_s", "Code": "T300", "Unit": "s", "Kind": "Process", "Desc": "Thời gian chu kỳ (xác nhận)" },
    { "Name": "InjTime_s", "Code": "T301", "Unit": "s", "Kind": "Process", "Desc": "Thời gian phun (suy luận)" },
    { "Name": "ChargeTime_s", "Code": "T302", "Unit": "s", "Kind": "Process", "Desc": "Thời gian định lượng (suy luận)" },
    { "Name": "VpTime_s", "Code": "T306", "Unit": "s", "Kind": "Process", "Desc": "Thời gian tới chuyển V-P / áp đỉnh (suy luận)" },
    { "Name": "T307_s", "Code": "T307", "Unit": "s", "Kind": "Process", "Desc": "Chưa rõ, luôn 0.00" },
    { "Name": "Cushion_mm", "Code": "S303", "Unit": "mm", "Kind": "Process", "Desc": "Đệm nhỏ nhất (suy luận)" },
    { "Name": "CushionEnd_mm", "Code": "S304", "Unit": "mm", "Kind": "Process", "Desc": "Đệm cuối giữ áp (suy luận)" },
    { "Name": "ChargeEnd_mm", "Code": "S302", "Unit": "mm", "Kind": "Process", "Desc": "Vị trí kết thúc định lượng (suy luận)" },
    { "Name": "S301_mm", "Code": "S301", "Unit": "mm", "Kind": "Process", "Desc": "Vị trí / hành trình, chưa chắc (160.00)" },
    { "Name": "InjPressPeak", "Code": "P300", "Unit": "MPa?", "Kind": "Process", "Desc": "Áp phun đỉnh (suy luận, kiểm tra đơn vị)" },
    { "Name": "TempH301", "Code": "H301", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng sau, gần phễu (suy luận)" },
    { "Name": "TempH302", "Code": "H302", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng (suy luận)" },
    { "Name": "TempH304", "Code": "H304", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng (suy luận)" },
    { "Name": "TempH305", "Code": "H305", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt thực vùng trước, gần đầu phun (suy luận)" },
    { "Name": "TempH306", "Code": "H306", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt vùng H306 (đang tắt, 0.0)" },
    { "Name": "TempH307", "Code": "H307", "Unit": "°C", "Kind": "Process", "Desc": "Nhiệt họng liệu hoặc dầu, chưa chắc" },
    { "Name": "III1", "Code": "III1", "Kind": "Process", "Desc": "Cờ iii #1, chưa rõ" },
    { "Name": "III2", "Code": "III2", "Kind": "Process", "Desc": "Cờ iii #2, chưa rõ" },
    { "Name": "III3", "Code": "III3", "Kind": "Process", "Desc": "Cờ iii #3, chưa rõ" }
  ]
}', N'Bản đồ dữ liệu từ máy 192.168.6.44 (21/11/2026) – SQL 38');
GO
PRINT N'38_GiaoThucSumitomo: xong';
GO
