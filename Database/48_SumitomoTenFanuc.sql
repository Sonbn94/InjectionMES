/* 48_SumitomoTenFanuc.sql - (27/11/2026) Mẫu SUMITOMO-III: giá trị CÀI ĐẶT dùng TÊN CHUNG với FANUC (cùng nghĩa, cùng đơn vị:
   áp kgf/cm², tốc độ mm/s, vị trí mm, thời gian s, nhiệt °C) – so sánh / tra cứu / điều kiện đúc dùng chung cho mọi máy.
   - Dựng lại toàn bộ Tags (92 tag, sinh bằng Scripts\TaoSql48_SumitomoTenFanuc.py): mô tả chỉ tiếng Việt (bỏ chữ Nhật), giữ mã cột, Scale, Kind.
   - Đổi tên dữ liệu đã ghi (ParamCurrent / ParamChange) của máy Sumitomo: SetHoldPress1 → HoldPress1 …; xoá nhãn Set… không dùng nữa.
   - Tên chỉ Sumitomo có: VPPress, IntervalTime, RecDelay, Decompress2, DecompAfterRec, TempN4, TempN5, TempMoldSet1/2 (thêm nhãn).
   - Giá trị đo thực tế (Process) giữ tên cũ (FANUC không có) – chỉ sửa nhãn.
   - "PushItemList": true → gửi danh sách 88 mã cho MỌI máy dùng mẫu (B-09 đã thử 27/11 13:51 OK).
   Chạy lại nhiều lần không sao. */
USE MES;
GO
SET XACT_ABORT ON;
BEGIN TRAN;
DECLARE @R TABLE (OldName NVARCHAR(100), NewName NVARCHAR(100));
INSERT INTO @R VALUES (N'SetFillSpeed3', N'InjSpeed1'),
 (N'SetFillSpeed4', N'InjSpeed2'),
 (N'SetFillSpeed5', N'InjSpeed3'),
 (N'SetFillSpeed6', N'InjSpeed4'),
 (N'SetFillSpeed7', N'InjSpeed5'),
 (N'SetFillPos3', N'InjPos1'),
 (N'SetFillPos4', N'InjPos2'),
 (N'SetFillPos5', N'InjPos3'),
 (N'SetFillPos6', N'InjPos4'),
 (N'SetFillPos7', N'VPPos'),
 (N'SetFillPressMax', N'InjPressMax'),
 (N'SetVPPress', N'VPPress'),
 (N'SetHoldPress1', N'HoldPress1'),
 (N'SetHoldPress2', N'HoldPress2'),
 (N'SetHoldPress3', N'HoldPress3'),
 (N'SetHoldPress4', N'HoldPress4'),
 (N'SetHoldTime1', N'HoldTime1'),
 (N'SetHoldTime2', N'HoldTime2'),
 (N'SetHoldTime3', N'HoldTime3'),
 (N'SetHoldTime4', N'HoldTime4'),
 (N'SetHoldSpeed', N'HoldSpeedMax'),
 (N'SetCoolTime', N'CoolTime'),
 (N'SetIntervalTime', N'IntervalTime'),
 (N'SetFillDelay', N'InjDelay'),
 (N'SetPlastDelay', N'RecDelay'),
 (N'SetInjTime', N'InjTimeMax'),
 (N'SetPlastPos1', N'RecPos1'),
 (N'SetPlastPos2', N'RecPos2'),
 (N'SetPlastPos3', N'RecPos3'),
 (N'SetPlastEndPos', N'RecStroke'),
 (N'SetBackPress1', N'BackPress1'),
 (N'SetBackPress2', N'BackPress2'),
 (N'SetBackPress3', N'BackPress3'),
 (N'SetBackPressEnd', N'BackPress4'),
 (N'SetScrewRpm1', N'ScrewRpm1'),
 (N'SetScrewRpm2', N'ScrewRpm2'),
 (N'SetScrewRpm3', N'ScrewRpm3'),
 (N'SetScrewRpmEnd', N'ScrewRpm4'),
 (N'SetPullBackS5', N'Decompress'),
 (N'SetPullBackS10', N'Decompress2'),
 (N'SetPullBackAfter', N'DecompAfterRec'),
 (N'SetTempZ15', N'TempNozzle'),
 (N'SetTempZ5', N'TempN1'),
 (N'SetTempZ4', N'TempN2'),
 (N'SetTempZ3', N'TempN3'),
 (N'SetTempZ2', N'TempN4'),
 (N'SetTempZ1', N'TempN5'),
 (N'SetTempCooling', N'TempHopper'),
 (N'SetTempMold1', N'TempMoldSet1'),
 (N'SetTempMold2', N'TempMoldSet2');
DECLARE @m TABLE (MachineId INT PRIMARY KEY);
INSERT INTO @m SELECT MachineId FROM dbo.Machine WHERE TemplateCode = N'SUMITOMO-III';
-- giá trị hiện tại: đổi tên (tên mới đã có thì bỏ dòng cũ)
DELETE p FROM dbo.ParamCurrent p JOIN @m m ON m.MachineId = p.MachineId JOIN @R r ON r.OldName = p.ParamName
 WHERE EXISTS (SELECT 1 FROM dbo.ParamCurrent x WHERE x.MachineId = p.MachineId AND x.ParamName = r.NewName);
UPDATE p SET ParamName = r.NewName FROM dbo.ParamCurrent p JOIN @m m ON m.MachineId = p.MachineId JOIN @R r ON r.OldName = p.ParamName;
PRINT N'ParamCurrent: đổi tên ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';
UPDATE p SET ParamName = r.NewName FROM dbo.ParamChange p JOIN @m m ON m.MachineId = p.MachineId JOIN @R r ON r.OldName = p.ParamName;
PRINT N'ParamChange: đổi tên ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';
-- nhãn: bỏ nhãn Set… (chỉ Sumitomo dùng), thêm nhãn tên mới, sửa nhãn giá trị đo
DELETE l FROM dbo.ParamLabel l JOIN @R r ON r.OldName = l.ParamName WHERE r.OldName LIKE N'Set%';
PRINT N'ParamLabel: xoá ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn Set….';
DECLARE @N TABLE (ParamName NVARCHAR(100), GroupName NVARCHAR(100), Label NVARCHAR(200));
INSERT INTO @N VALUES (N'VPPress', N'Phun', N'Áp chuyển V-P'),
 (N'IntervalTime', N'Khuôn / kẹp', N'Thời gian nghỉ (Interval)'),
 (N'RecDelay', N'Lấy nhựa / làm nguội', N'Trễ lấy nhựa'),
 (N'Decompress2', N'Lấy nhựa / làm nguội', N'Hút lui 2'),
 (N'DecompAfterRec', N'Lấy nhựa / làm nguội', N'Hút lui sau lấy nhựa'),
 (N'TempN4', N'Nhiệt độ', N'Nhiệt độ xi lanh N4'),
 (N'TempN5', N'Nhiệt độ', N'Nhiệt độ xi lanh N5 (sau, gần phễu)'),
 (N'TempMoldSet1', N'Nhiệt độ', N'Nhiệt khuôn 1 (cài đặt)'),
 (N'TempMoldSet2', N'Nhiệt độ', N'Nhiệt khuôn 2 (cài đặt)'),
 (N'ShotCount', N'Khác', N'Bộ đếm shot của máy'),
 (N'CycleTime_s', N'Khác', N'Chu kỳ (s)'),
 (N'InjTime_s', N'Phun', N'Thời gian phun – Filling (s)'),
 (N'ChargeTime_s', N'Lấy nhựa / làm nguội', N'Thời gian định lượng – Plast (s)'),
 (N'VpTime_s', N'Phun', N'Thời gian phun 1 (s)'),
 (N'T307_s', N'Giữ áp', N'Thời gian trục vít dịch chuyển khi giữ áp (s)'),
 (N'Cushion_mm', N'Phun', N'Đệm nhỏ nhất – Cushion (mm)'),
 (N'CushionEnd_mm', N'Giữ áp', N'Vị trí cuối giữ áp – Hold end (mm)'),
 (N'ChargeEnd_mm', N'Phun', N'Vị trí chuyển V-P thực tế – V-P switch (mm)'),
 (N'S301_mm', N'Phun', N'Vị trí bắt đầu phun – Fill start (mm)'),
 (N'InjPressPeak', N'Phun', N'Áp phun đỉnh – Fill peak (kgf/cm²)'),
 (N'TempH306', N'Nhiệt độ', N'Nhiệt thực vùng 15'),
 (N'TempH305', N'Nhiệt độ', N'Nhiệt thực vùng 5 (trước)'),
 (N'TempH304', N'Nhiệt độ', N'Nhiệt thực vùng 4'),
 (N'TempH302', N'Nhiệt độ', N'Nhiệt thực vùng 2'),
 (N'TempH301', N'Nhiệt độ', N'Nhiệt thực vùng 1 (sau, gần phễu)'),
 (N'TempH307', N'Nhiệt độ', N'Nhiệt thực nước họng liệu – Water'),
 (N'TempH303', N'Nhiệt độ', N'Nhiệt thực vùng 3'),
 (N'TempMold1', N'Nhiệt độ', N'Nhiệt thực khuôn 1'),
 (N'TempMold2', N'Nhiệt độ', N'Nhiệt thực khuôn 2'),
 (N'TempResin', N'Nhiệt độ', N'Nhiệt thực nhựa'),
 (N'TempOil', N'Nhiệt độ', N'Nhiệt thực dầu thủy lực'),
 (N'HoldPressPeak', N'Giữ áp', N'Áp giữ đỉnh – Pack prs (kgf/cm²)'),
 (N'PlastStartPress', N'Lấy nhựa / làm nguội', N'Áp trước định lượng (kgf/cm²)'),
 (N'ClampForceAct', N'Khuôn / kẹp', N'Lực kẹp khuôn thực tế (tf)'),
 (N'CyclePeakPress', N'Phun', N'Áp đỉnh cả chu kỳ – All peak (kgf/cm²)'),
 (N'PlastStartPos_mm', N'Lấy nhựa / làm nguội', N'Vị trí trước định lượng – Plast start (mm)'),
 (N'MaxPressPos_mm', N'Phun', N'Vị trí trục vít lúc áp lớn nhất (mm)'),
 (N'MoldSpacePos_mm', N'Khuôn / kẹp', N'Bề dày khuôn – Mold space (mm)'),
 (N'ScrewRpmAct', N'Lấy nhựa / làm nguội', N'Tốc độ quay trục vít thực tế (rpm)'),
 (N'ScrewTorqueAct', N'Lấy nhựa / làm nguội', N'Mô-men trục vít thực tế (%)'),
 (N'MoldCloseTime_s', N'Khuôn / kẹp', N'Thời gian đóng khuôn (s)'),
 (N'MoldOpenTime_s', N'Khuôn / kẹp', N'Thời gian mở khuôn (s)'),
 (N'EjectTotalTime_s', N'Đẩy', N'Tổng thời gian đẩy (s)'),
 (N'NozzleTouchTime_s', N'Khác', N'Thời gian chạm vòi phun (s)'),
 (N'FillHoldTime_s', N'Giữ áp', N'Thời gian phun + giữ áp (s)'),
 (N'IntervalAct_s', N'Khác', N'Thời gian nghỉ thực tế (s)'),
 (N'DecompTime_s', N'Lấy nhựa / làm nguội', N'Thời gian xả áp (s)'),
 (N'CycleTimeAct_s', N'Khác', N'T320 (s) – chưa rõ'),
 (N'III3', N'Khác', N'Cờ iii 3'),
 (N'III2', N'Khác', N'Cờ iii 2'),
 (N'III1', N'Khác', N'Cờ iii 1');
UPDATE p SET p.GroupName = n.GroupName, p.Label = n.Label FROM dbo.ParamLabel p JOIN @N n ON n.ParamName = p.ParamName
 WHERE p.GroupName <> n.GroupName OR p.Label <> n.Label;
PRINT N'ParamLabel: sửa ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn.';
INSERT INTO dbo.ParamLabel (ParamName, GroupName, Label, SortOrder)
SELECT n.ParamName, n.GroupName, n.Label, 1250 + ROW_NUMBER() OVER (ORDER BY n.ParamName) FROM @N n
 WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamLabel p WHERE p.ParamName = n.ParamName);
PRINT N'ParamLabel: thêm ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn.';
-- mẫu: Tags mới + gửi danh sách mã cho mọi máy
UPDATE dbo.MachineTemplate SET ConfigJson = JSON_MODIFY(JSON_MODIFY(ConfigJson, '$.Tags', JSON_QUERY(N'[
 {
  "Name": "ShotCount",
  "Code": "C300",
  "Unit": "shot",
  "Kind": "Process",
  "Desc": "Bộ đếm shot của máy (mã C300)"
 },
 {
  "Name": "CycleTime_s",
  "Code": "T300",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Chu kỳ (s) (mã T300)"
 },
 {
  "Name": "InjTime_s",
  "Code": "T301",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian phun – Filling (s) (mã T301)"
 },
 {
  "Name": "ChargeTime_s",
  "Code": "T302",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian định lượng – Plast (s) (mã T302)"
 },
 {
  "Name": "VpTime_s",
  "Code": "T306",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian phun 1 (s) (mã T306)"
 },
 {
  "Name": "T307_s",
  "Code": "T307",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian trục vít dịch chuyển khi giữ áp (s) (mã T307)"
 },
 {
  "Name": "Cushion_mm",
  "Code": "S303",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Đệm nhỏ nhất – Cushion (mm) (mã S303)"
 },
 {
  "Name": "CushionEnd_mm",
  "Code": "S304",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Vị trí cuối giữ áp – Hold end (mm) (mã S304)"
 },
 {
  "Name": "ChargeEnd_mm",
  "Code": "S302",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Vị trí chuyển V-P thực tế – V-P switch (mm) (mã S302)"
 },
 {
  "Name": "S301_mm",
  "Code": "S301",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Vị trí bắt đầu phun – Fill start (mm) (mã S301)"
 },
 {
  "Name": "InjPressPeak",
  "Code": "P300",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Process",
  "Desc": "Áp phun đỉnh – Fill peak (kgf/cm²) (mã P300)"
 },
 {
  "Name": "TempH306",
  "Code": "H306",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực vùng 15 (mã H306)"
 },
 {
  "Name": "TempH305",
  "Code": "H305",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực vùng 5 (trước) (mã H305)"
 },
 {
  "Name": "TempH304",
  "Code": "H304",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực vùng 4 (mã H304)"
 },
 {
  "Name": "TempH302",
  "Code": "H302",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực vùng 2 (mã H302)"
 },
 {
  "Name": "TempH301",
  "Code": "H301",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực vùng 1 (sau, gần phễu) (mã H301)"
 },
 {
  "Name": "TempH307",
  "Code": "H307",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực nước họng liệu – Water (mã H307)"
 },
 {
  "Name": "TempH303",
  "Code": "H303",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực vùng 3 (mã H303)"
 },
 {
  "Name": "TempMold1",
  "Code": "H308",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực khuôn 1 (mã H308)"
 },
 {
  "Name": "TempMold2",
  "Code": "H309",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực khuôn 2 (mã H309)"
 },
 {
  "Name": "TempResin",
  "Code": "H310",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực nhựa (mã H310)"
 },
 {
  "Name": "TempOil",
  "Code": "H311",
  "Unit": "°C",
  "Kind": "Process",
  "Desc": "Nhiệt thực dầu thủy lực (mã H311)"
 },
 {
  "Name": "HoldPressPeak",
  "Code": "P303",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Process",
  "Desc": "Áp giữ đỉnh – Pack prs (kgf/cm²) (mã P303)"
 },
 {
  "Name": "PlastStartPress",
  "Code": "P305",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Process",
  "Desc": "Áp trước định lượng (kgf/cm²) (mã P305)"
 },
 {
  "Name": "ClampForceAct",
  "Code": "P306",
  "Scale": 0.101972,
  "Unit": "tf",
  "Kind": "Process",
  "Desc": "Lực kẹp khuôn thực tế (tf) (mã P306)"
 },
 {
  "Name": "CyclePeakPress",
  "Code": "P220",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Process",
  "Desc": "Áp đỉnh cả chu kỳ – All peak (kgf/cm²) (mã P220)"
 },
 {
  "Name": "PlastStartPos_mm",
  "Code": "S305",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Vị trí trước định lượng – Plast start (mm) (mã S305)"
 },
 {
  "Name": "MaxPressPos_mm",
  "Code": "S306",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Vị trí trục vít lúc áp lớn nhất (mm) (mã S306)"
 },
 {
  "Name": "MoldSpacePos_mm",
  "Code": "S365",
  "Unit": "mm",
  "Kind": "Process",
  "Desc": "Bề dày khuôn – Mold space (mm) (mã S365)"
 },
 {
  "Name": "ScrewRpmAct",
  "Code": "N306",
  "Unit": "rpm",
  "Kind": "Process",
  "Desc": "Tốc độ quay trục vít thực tế (rpm) (mã N306)"
 },
 {
  "Name": "ScrewTorqueAct",
  "Code": "N307",
  "Unit": "%",
  "Kind": "Process",
  "Desc": "Mô-men trục vít thực tế (%) (mã N307)"
 },
 {
  "Name": "MoldCloseTime_s",
  "Code": "T303",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian đóng khuôn (s) (mã T303)"
 },
 {
  "Name": "MoldOpenTime_s",
  "Code": "T304",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian mở khuôn (s) (mã T304)"
 },
 {
  "Name": "EjectTotalTime_s",
  "Code": "T274",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Tổng thời gian đẩy (s) (mã T274)"
 },
 {
  "Name": "NozzleTouchTime_s",
  "Code": "T340",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian chạm vòi phun (s) (mã T340)"
 },
 {
  "Name": "FillHoldTime_s",
  "Code": "T350",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian phun + giữ áp (s) (mã T350)"
 },
 {
  "Name": "IntervalAct_s",
  "Code": "T360",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian nghỉ thực tế (s) (mã T360)"
 },
 {
  "Name": "DecompTime_s",
  "Code": "T333",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "Thời gian xả áp (s) (mã T333)"
 },
 {
  "Name": "CycleTimeAct_s",
  "Code": "T320",
  "Unit": "s",
  "Kind": "Process",
  "Desc": "T320 (s) – chưa rõ (mã T320)"
 },
 {
  "Name": "III3",
  "Code": "III3",
  "Kind": "Process",
  "Desc": "Cờ iii 3 (mã III3)"
 },
 {
  "Name": "III2",
  "Code": "III2",
  "Kind": "Process",
  "Desc": "Cờ iii 2 (mã III2)"
 },
 {
  "Name": "III1",
  "Code": "III1",
  "Kind": "Process",
  "Desc": "Cờ iii 1 (mã III1)"
 },
 {
  "Name": "InjSpeed1",
  "Code": "V0",
  "Unit": "mm/s",
  "Kind": "Setpoint",
  "Desc": "Tốc độ phun 1st – cài đặt, tên chung với FANUC (mã V0)"
 },
 {
  "Name": "InjSpeed2",
  "Code": "V1",
  "Unit": "mm/s",
  "Kind": "Setpoint",
  "Desc": "Tốc độ phun 2nd – cài đặt, tên chung với FANUC (mã V1)"
 },
 {
  "Name": "InjSpeed3",
  "Code": "V2",
  "Unit": "mm/s",
  "Kind": "Setpoint",
  "Desc": "Tốc độ phun 3rd – cài đặt, tên chung với FANUC (mã V2)"
 },
 {
  "Name": "InjSpeed4",
  "Code": "V3",
  "Unit": "mm/s",
  "Kind": "Setpoint",
  "Desc": "Tốc độ phun 4th – cài đặt, tên chung với FANUC (mã V3)"
 },
 {
  "Name": "InjSpeed5",
  "Code": "V4",
  "Unit": "mm/s",
  "Kind": "Setpoint",
  "Desc": "Tốc độ phun cuối (tới V-P) – cài đặt, tên chung với FANUC (mã V4)"
 },
 {
  "Name": "InjPos1",
  "Code": "S0",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí phun 1st – cài đặt, tên chung với FANUC (mã S0)"
 },
 {
  "Name": "InjPos2",
  "Code": "S1",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí phun 2nd – cài đặt, tên chung với FANUC (mã S1)"
 },
 {
  "Name": "InjPos3",
  "Code": "S2",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí phun 3rd – cài đặt, tên chung với FANUC (mã S2)"
 },
 {
  "Name": "InjPos4",
  "Code": "S3",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí phun 4th – cài đặt, tên chung với FANUC (mã S3)"
 },
 {
  "Name": "VPPos",
  "Code": "S4",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí chuyển V-P – cài đặt, tên chung với FANUC (mã S4)"
 },
 {
  "Name": "InjPressMax",
  "Code": "P10",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp phun tối đa (Filling Pres.) – cài đặt, tên chung với FANUC (mã P10)"
 },
 {
  "Name": "VPPress",
  "Code": "P0",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp chuyển V-P – cài đặt (mã P0)"
 },
 {
  "Name": "HoldPress1",
  "Code": "P1",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp giữ 1st – cài đặt, tên chung với FANUC (mã P1)"
 },
 {
  "Name": "HoldPress2",
  "Code": "P2",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp giữ 2nd – cài đặt, tên chung với FANUC (mã P2)"
 },
 {
  "Name": "HoldPress3",
  "Code": "P3",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp giữ 3rd – cài đặt, tên chung với FANUC (mã P3)"
 },
 {
  "Name": "HoldPress4",
  "Code": "P4",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp giữ 4th – cài đặt, tên chung với FANUC (mã P4)"
 },
 {
  "Name": "HoldTime1",
  "Code": "T1",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian giữ áp 1st – cài đặt, tên chung với FANUC (mã T1)"
 },
 {
  "Name": "HoldTime2",
  "Code": "T2",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian giữ áp 2nd – cài đặt, tên chung với FANUC (mã T2)"
 },
 {
  "Name": "HoldTime3",
  "Code": "T3",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian giữ áp 3rd – cài đặt, tên chung với FANUC (mã T3)"
 },
 {
  "Name": "HoldTime4",
  "Code": "T4",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian giữ áp 4th – cài đặt, tên chung với FANUC (mã T4)"
 },
 {
  "Name": "HoldSpeedMax",
  "Code": "V5",
  "Unit": "mm/s",
  "Kind": "Setpoint",
  "Desc": "Tốc độ giữ áp (Hold Pres. mm/s) – cài đặt, tên chung với FANUC (mã V5)"
 },
 {
  "Name": "CoolTime",
  "Code": "T39",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian làm nguội – cài đặt, tên chung với FANUC (mã T39)"
 },
 {
  "Name": "IntervalTime",
  "Code": "T40",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian nghỉ (Interval) – cài đặt (mã T40)"
 },
 {
  "Name": "InjDelay",
  "Code": "T0",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Trễ phun – cài đặt, tên chung với FANUC (mã T0)"
 },
 {
  "Name": "RecDelay",
  "Code": "T32",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Trễ lấy nhựa – cài đặt (mã T32)"
 },
 {
  "Name": "InjTimeMax",
  "Code": "T31",
  "Unit": "s",
  "Kind": "Setpoint",
  "Desc": "Thời gian phun (giới hạn) – cài đặt, tên chung với FANUC (mã T31)"
 },
 {
  "Name": "RecPos1",
  "Code": "S6",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí định lượng 0 – cài đặt, tên chung với FANUC (mã S6)"
 },
 {
  "Name": "RecPos2",
  "Code": "S7",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí định lượng 1st – cài đặt, tên chung với FANUC (mã S7)"
 },
 {
  "Name": "RecPos3",
  "Code": "S8",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí định lượng 2nd – cài đặt, tên chung với FANUC (mã S8)"
 },
 {
  "Name": "RecStroke",
  "Code": "S9",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Vị trí kết thúc định lượng (Plast.) – cài đặt, tên chung với FANUC (mã S9)"
 },
 {
  "Name": "BackPress1",
  "Code": "P6",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp lưng 0 – cài đặt, tên chung với FANUC (mã P6)"
 },
 {
  "Name": "BackPress2",
  "Code": "P7",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp lưng 1st – cài đặt, tên chung với FANUC (mã P7)"
 },
 {
  "Name": "BackPress3",
  "Code": "P8",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp lưng 2nd – cài đặt, tên chung với FANUC (mã P8)"
 },
 {
  "Name": "BackPress4",
  "Code": "P9",
  "Scale": 10.19716,
  "Unit": "kgf/cm²",
  "Kind": "Setpoint",
  "Desc": "Áp lưng tại vị trí kết thúc (Plast.) – cài đặt, tên chung với FANUC (mã P9)"
 },
 {
  "Name": "ScrewRpm1",
  "Code": "N6",
  "Unit": "rpm",
  "Kind": "Setpoint",
  "Desc": "Tốc độ trục vít 0 – cài đặt, tên chung với FANUC (mã N6)"
 },
 {
  "Name": "ScrewRpm2",
  "Code": "N7",
  "Unit": "rpm",
  "Kind": "Setpoint",
  "Desc": "Tốc độ trục vít 1st – cài đặt, tên chung với FANUC (mã N7)"
 },
 {
  "Name": "ScrewRpm3",
  "Code": "N8",
  "Unit": "rpm",
  "Kind": "Setpoint",
  "Desc": "Tốc độ trục vít 2nd – cài đặt, tên chung với FANUC (mã N8)"
 },
 {
  "Name": "ScrewRpm4",
  "Code": "N9",
  "Unit": "rpm",
  "Kind": "Setpoint",
  "Desc": "Tốc độ trục vít tại vị trí kết thúc (Plast.) – cài đặt, tên chung với FANUC (mã N9)"
 },
 {
  "Name": "Decompress",
  "Code": "S5",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Hút lui (Pull back) – cài đặt, tên chung với FANUC (mã S5)"
 },
 {
  "Name": "Decompress2",
  "Code": "S10",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Hút lui 2 – cài đặt (mã S10)"
 },
 {
  "Name": "DecompAfterRec",
  "Code": "S110",
  "Unit": "mm",
  "Kind": "Setpoint",
  "Desc": "Hút lui sau lấy nhựa – cài đặt (mã S110)"
 },
 {
  "Name": "TempNozzle",
  "Code": "H6",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt cài đặt vùng 15 – cài đặt, tên chung với FANUC (mã H6)"
 },
 {
  "Name": "TempN1",
  "Code": "H5",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt cài đặt vùng 5 (trước) – cài đặt, tên chung với FANUC (mã H5)"
 },
 {
  "Name": "TempN2",
  "Code": "H4",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt cài đặt vùng 4 – cài đặt, tên chung với FANUC (mã H4)"
 },
 {
  "Name": "TempN3",
  "Code": "H3",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt cài đặt vùng 3 – cài đặt, tên chung với FANUC (mã H3)"
 },
 {
  "Name": "TempN4",
  "Code": "H2",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt độ xi lanh N4 – cài đặt (mã H2)"
 },
 {
  "Name": "TempN5",
  "Code": "H1",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt độ xi lanh N5 (sau, gần phễu) – cài đặt (mã H1)"
 },
 {
  "Name": "TempHopper",
  "Code": "H7",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt cài đặt nước họng liệu (Water) – cài đặt, tên chung với FANUC (mã H7)"
 },
 {
  "Name": "TempMoldSet1",
  "Code": "H8",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt khuôn 1 (cài đặt) – cài đặt (mã H8)"
 },
 {
  "Name": "TempMoldSet2",
  "Code": "H9",
  "Unit": "°C",
  "Kind": "Setpoint",
  "Desc": "Nhiệt khuôn 2 (cài đặt) – cài đặt (mã H9)"
 }
]')), '$.PushItemList', CAST(1 AS BIT))
 WHERE Code = N'SUMITOMO-III' AND ISJSON(ConfigJson) = 1 AND (NOT EXISTS (SELECT 1 FROM OPENJSON(ConfigJson, '$.Tags') j WHERE JSON_VALUE(j.[value], '$.Name') = N'HoldPress1') OR ISNULL(JSON_VALUE(ConfigJson, '$.PushItemList'), '') <> 'true');
PRINT N'Mẫu SUMITOMO-III: cập nhật ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';
COMMIT;
GO
