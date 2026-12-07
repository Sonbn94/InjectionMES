/* =====================================================================
   InjectionMES – 81_MoxaTagChuKy.sql   (07/12/2026)
   Cập nhật mẫu MOXA-E2210 đo thời gian các pha chu kỳ ép từ DI:
     - DI0: Inject ACT (vừa Counter đếm shot vừa đo InjTime_s / FillHoldTime_s / CycleTime_s)
     - DI1: AutoInput (Tự động)
     - DI2: AlarmInput (Lỗi)
     - DI3: HoldPressInput (Hold Press ACT → HoldTime_s; bỏ RunInput cũ)
     - DI4: ChargeInput (Charge ACT → ChargeTime_s)
     - DI5: MoldOpenInput (Mold Open ACT → MoldOpenTime_s + CoolTime)
     - PollIntervalMs mặc định 100 ms (sửa trực tiếp ở Danh mục → Mẫu cấu hình máy)
   Thêm nhãn HoldTime_s vào dbo.ParamLabel. Chạy lại nhiều lần không đổi gì.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

/* ---- 1. Cập nhật (hoặc thêm mới nếu cài DB mới) mẫu MOXA-E2210 ---- */
DECLARE @note nvarchar(400) = N'DI0 Inject ACT (Counter + đo phun/chu kỳ) · DI1 Tự động · DI2 Lỗi · DI3 Hold Press ACT · DI4 Charge ACT · DI5 Mold Open ACT · PollIntervalMs mặc định 100 ms. Xem TaiLieu\README.md mục 4.3';

IF EXISTS (SELECT 1 FROM dbo.MachineTemplate WHERE Code = N'MOXA-E2210')
BEGIN
    UPDATE dbo.MachineTemplate
    SET ConfigJson =
        JSON_MODIFY(
        JSON_MODIFY(
        JSON_MODIFY(
        JSON_MODIFY(
        JSON_MODIFY(
        JSON_MODIFY(
            ConfigJson,
            '$.RunInput', NULL),
            '$.InjectInput', 0),
            '$.HoldPressInput', 3),
            '$.ChargeInput', 4),
            '$.MoldOpenInput', 5),
            '$.PollIntervalMs', ISNULL(TRY_CAST(JSON_VALUE(ConfigJson, '$.PollIntervalMs') AS int), 100)),
        Note = @note
    WHERE Code = N'MOXA-E2210' AND ISJSON(ConfigJson) = 1;
END
ELSE
BEGIN
    INSERT dbo.MachineTemplate (Code, Name, Protocol, ConfigJson, Note)
    VALUES (
        N'MOXA-E2210',
        N'Moxa ioLogik E2210',
        N'ModbusIO',
        N'{"Port":502,"UnitId":1,"TimeoutMs":2000,"PollIntervalMs":100,"ShotSource":"Counter","CounterChannel":0,"CounterHolding":false,"Counter32":true,"CounterLowWordFirst":false,"InjectInput":0,"AutoInput":1,"AlarmInput":2,"HoldPressInput":3,"ChargeInput":4,"MoldOpenInput":5,"AlarmHoldSec":5,"AutoHoldSec":3,"CheckMoxaSetup":true}',
        @note
    );
END
GO

/* ---- 2. Thêm nhãn tiếng Việt cho HoldTime_s trong dbo.ParamLabel ---- */
IF OBJECT_ID(N'dbo.ParamLabel') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.ParamLabel WHERE ParamName = N'HoldTime_s')
BEGIN
    INSERT dbo.ParamLabel (ParamName, GroupName, Label, SortOrder)
    VALUES (N'HoldTime_s', N'Giữ áp', N'Thời gian giữ áp / nén (s)', 305);
END
GO

SELECT Code, Protocol, ConfigJson, Note FROM dbo.MachineTemplate WHERE Code = N'MOXA-E2210';
PRINT N'81_MoxaTagChuKy: xong';
GO
