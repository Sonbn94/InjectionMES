/* 45_SumitomoThemMa.sql - (27/11/2026) Thêm 72 mã dữ liệu máy Sumitomo (bảng mã SSDPM.h của máy, file anh Sơn gửi: Sumitomo_ConfigJson_v2.json):
   22 giá trị ĐO THỰC TẾ (Kind Process → Shot.Params) + 50 giá trị CÀI ĐẶT (Kind Setpoint → giá trị hiện tại + lịch sử thay đổi thông số).
   - Chỉ THÊM tag vào mẫu SUMITOMO-III (mã đã có thì bỏ qua) + nhãn ParamLabel. Không đổi tag cũ.
   - Máy chỉ gửi các mã nằm trong danh sách xuất dữ liệu của máy (record loại 5). Mã chưa có trong danh sách → chưa có giá trị, không lỗi.
   - Áp suất (P…, trừ P306 lực kẹp): máy gửi MPa → Scale 10.19716 lưu kgf/cm² như màn hình (giống P300). KIỂM TRA LẠI với màn hình khi có dữ liệu đầu tiên.
   Chạy sau 44_SumitomoChotMaCot.sql. Chạy lại nhiều lần không sao. */
USE MES;
GO
DECLARE @T TABLE (Ord INT IDENTITY(1,1), Code NVARCHAR(20), Name NVARCHAR(100), Kind NVARCHAR(20), Unit NVARCHAR(20), Scale FLOAT NULL,
                  GroupName NVARCHAR(100), Label NVARCHAR(200), Src NVARCHAR(200));
INSERT INTO @T (Code, Name, Kind, Unit, Scale, GroupName, Label, Src) VALUES
-- ===== giá trị đo thực tế mỗi shot
 (N'H303', N'TempH303',          N'Process', N'°C',      NULL,     N'Nhiệt độ',  N'Nhiệt vùng 3',                                  N'温度実績表示:Z3 / actual_expression:Z3'),
 (N'H308', N'TempMold1',         N'Process', N'°C',      NULL,     N'Nhiệt độ',  N'Nhiệt khuôn 1',                                 N'温度実績表示:金型1 / Mold_1'),
 (N'H309', N'TempMold2',         N'Process', N'°C',      NULL,     N'Nhiệt độ',  N'Nhiệt khuôn 2',                                 N'温度実績表示:金型2 / Mold_2'),
 (N'H310', N'TempResin',         N'Process', N'°C',      NULL,     N'Nhiệt độ',  N'Nhiệt nhựa',                                    N'温度実績表示:樹脂 / Resin'),
 (N'H311', N'TempOil',           N'Process', N'°C',      NULL,     N'Nhiệt độ',  N'Nhiệt dầu thủy lực',                            N'温度実績表示:作動油 / Oil'),
 (N'P303', N'HoldPressPeak',     N'Process', N'kgf/cm²', 10.19716, N'Giữ áp',    N'Áp giữ đỉnh – Hold pres peak (kgf/cm²)',        N'実績表示:保圧ﾋﾟｰｸ / Hold_pressure_peak'),
 (N'P305', N'PlastStartPress',   N'Process', N'kgf/cm²', 10.19716, N'Lấy nhựa / làm nguội', N'Áp trước định lượng (kgf/cm²)', N'実績表示:計量前圧力 / Plast_start_pres.'),
 (N'P306', N'ClampForceAct',     N'Process', N'tf?',     NULL,     N'Khuôn / kẹp', N'Lực kẹp khuôn thực tế – Clamp force',         N'実績表示:型締力 / Clamping_force (đơn vị kiểm tra với màn hình: 384 tf)'),
 (N'P220', N'CyclePeakPress',    N'Process', N'kgf/cm²', 10.19716, N'Phun',      N'Áp đỉnh cả chu kỳ – All peak pres (kgf/cm²)',  N'実績表示:ｻｲｸﾙ_ﾋﾟｰｸ圧 / Cycle_peak_press'),
 (N'S305', N'PlastStartPos_mm',  N'Process', N'mm',      NULL,     N'Lấy nhựa / làm nguội', N'Vị trí trước định lượng – Plast start pos (mm)', N'実績表示:計量前位置 / Plast_start_pos.'),
 (N'S306', N'MaxPressPos_mm',    N'Process', N'mm',      NULL,     N'Phun',      N'Vị trí trục vít lúc áp lớn nhất (mm)',         N'実績表示:全域最大圧時ｽｸﾘｭ位置 / Max.pres._position'),
 (N'S365', N'MoldSpacePos_mm',   N'Process', N'mm',      NULL,     N'Khuôn / kẹp', N'Vị trí bề dày khuôn (mm)',                     N'実績表示:型厚位置 / Mold_space_position'),
 (N'N306', N'ScrewRpmAct',       N'Process', N'rpm',     NULL,     N'Lấy nhựa / làm nguội', N'Tốc độ quay trục vít thực tế (rpm)', N'実績表示:ｽｸﾘｭ回転数 / Revolution_of_screw'),
 (N'N307', N'ScrewTorqueAct',    N'Process', N'%',       NULL,     N'Lấy nhựa / làm nguội', N'Mô-men trục vít thực tế (%)',        N'実績表示:ｽｸﾘｭﾄﾙｸ / Plast.torq'),
 (N'T303', N'MoldCloseTime_s',   N'Process', N's',       NULL,     N'Khuôn / kẹp', N'Thời gian đóng khuôn (s)',                     N'実績表示:型閉時間 / Mold_close_time'),
 (N'T304', N'MoldOpenTime_s',    N'Process', N's',       NULL,     N'Khuôn / kẹp', N'Thời gian mở khuôn (s)',                       N'実績表示:型開時間 / Mold_open_time'),
 (N'T274', N'EjectTotalTime_s',  N'Process', N's',       NULL,     N'Đẩy',       N'Tổng thời gian đẩy (s)',                         N'実績表示:ｴｼﾞｪｸﾀﾄｰﾀﾙ時間 / Ejector_total_time'),
 (N'T340', N'NozzleTouchTime_s', N'Process', N's',       NULL,     N'Khác',      N'Thời gian chạm vòi phun (s)',                    N'ﾉｽﾞﾙﾀｯﾁ（実績） / Nozzle_touch'),
 (N'T350', N'FillHoldTime_s',    N'Process', N's',       NULL,     N'Giữ áp',    N'Thời gian phun + giữ áp (s)',                    N'充填・保圧（実績） / Filling・hold_press.'),
 (N'T360', N'IntervalAct_s',     N'Process', N's',       NULL,     N'Khác',      N'Thời gian nghỉ thực tế (s)',                     N'休止実時間（実績）'),
 (N'T333', N'DecompTime_s',      N'Process', N's',       NULL,     N'Lấy nhựa / làm nguội', N'Thời gian xả áp (s)',                N'脱圧時間（実績）'),
 (N'T320', N'CycleTimeAct_s',    N'Process', N's',       NULL,     N'Khác',      N'Chu kỳ thực tế T320 (s)',                        N'ｻｲｸﾙ時間（実績） / Cycle_time'),
-- ===== giá trị cài đặt (gửi kèm mỗi shot)
 (N'V0',   N'SetFillSpeed3',     N'Setpoint', N'mm/s',   NULL,     N'Phun',      N'[Cài đặt] Tốc độ phun bước 3',                   N'充填速度(7速3段)'),
 (N'V1',   N'SetFillSpeed4',     N'Setpoint', N'mm/s',   NULL,     N'Phun',      N'[Cài đặt] Tốc độ phun bước 4',                   N'充填速度(7速4段)'),
 (N'V2',   N'SetFillSpeed5',     N'Setpoint', N'mm/s',   NULL,     N'Phun',      N'[Cài đặt] Tốc độ phun bước 5',                   N'充填速度(7速5段)'),
 (N'V3',   N'SetFillSpeed6',     N'Setpoint', N'mm/s',   NULL,     N'Phun',      N'[Cài đặt] Tốc độ phun bước 6',                   N'充填速度(7速6段)'),
 (N'V4',   N'SetFillSpeed7',     N'Setpoint', N'mm/s',   NULL,     N'Phun',      N'[Cài đặt] Tốc độ phun bước 7',                   N'充填速度(7速7段)'),
 (N'S0',   N'SetFillPos3',       N'Setpoint', N'mm',     NULL,     N'Phun',      N'[Cài đặt] Vị trí phun bước 3',                   N'充填位置(7速3段)'),
 (N'S1',   N'SetFillPos4',       N'Setpoint', N'mm',     NULL,     N'Phun',      N'[Cài đặt] Vị trí phun bước 4',                   N'充填位置(7速4段)'),
 (N'S2',   N'SetFillPos5',       N'Setpoint', N'mm',     NULL,     N'Phun',      N'[Cài đặt] Vị trí phun bước 5',                   N'充填位置(7速5段)'),
 (N'S3',   N'SetFillPos6',       N'Setpoint', N'mm',     NULL,     N'Phun',      N'[Cài đặt] Vị trí phun bước 6',                   N'充填位置(7速6段)'),
 (N'S4',   N'SetFillPos7',       N'Setpoint', N'mm',     NULL,     N'Phun',      N'[Cài đặt] Vị trí phun bước 7',                   N'充填位置(7速7段)'),
 (N'P10',  N'SetFillPressMax',   N'Setpoint', N'kgf/cm²', 10.19716, N'Phun',     N'[Cài đặt] Áp phun tối đa (kgf/cm²)',             N'充填最高圧力 / Filling_Max.pressure'),
 (N'P0',   N'SetVPPress',        N'Setpoint', N'kgf/cm²', 10.19716, N'Phun',     N'[Cài đặt] Áp chuyển V-P (kgf/cm²)',              N'V-P圧力 / V-P_pressure'),
 (N'P1',   N'SetHoldPress1',     N'Setpoint', N'kgf/cm²', 10.19716, N'Giữ áp',   N'[Cài đặt] Áp giữ 1 (kgf/cm²)',                   N'保圧圧力(1段)'),
 (N'P2',   N'SetHoldPress2',     N'Setpoint', N'kgf/cm²', 10.19716, N'Giữ áp',   N'[Cài đặt] Áp giữ 2 (kgf/cm²)',                   N'保圧圧力(2段)'),
 (N'P3',   N'SetHoldPress3',     N'Setpoint', N'kgf/cm²', 10.19716, N'Giữ áp',   N'[Cài đặt] Áp giữ 3 (kgf/cm²)',                   N'保圧圧力(3段)'),
 (N'P4',   N'SetHoldPress4',     N'Setpoint', N'kgf/cm²', 10.19716, N'Giữ áp',   N'[Cài đặt] Áp giữ 4 (kgf/cm²)',                   N'保圧圧力(4段)'),
 (N'T1',   N'SetHoldTime1',      N'Setpoint', N's',      NULL,     N'Giữ áp',    N'[Cài đặt] Thời gian giữ áp 1 (s)',               N'保圧時間(1段)'),
 (N'T2',   N'SetHoldTime2',      N'Setpoint', N's',      NULL,     N'Giữ áp',    N'[Cài đặt] Thời gian giữ áp 2 (s)',               N'保圧時間(2段)'),
 (N'T3',   N'SetHoldTime3',      N'Setpoint', N's',      NULL,     N'Giữ áp',    N'[Cài đặt] Thời gian giữ áp 3 (s)',               N'保圧時間(3段)'),
 (N'T4',   N'SetHoldTime4',      N'Setpoint', N's',      NULL,     N'Giữ áp',    N'[Cài đặt] Thời gian giữ áp 4 (s)',               N'保圧時間(4段)'),
 (N'V5',   N'SetHoldSpeed',      N'Setpoint', N'mm/s',   NULL,     N'Giữ áp',    N'[Cài đặt] Tốc độ trong giữ áp (mm/s)',           N'保圧中速度 / Speed_dur._hold.'),
 (N'T39',  N'SetCoolTime',       N'Setpoint', N's',      NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Thời gian làm nguội (s)',  N'冷却時間 / Cooling_time'),
 (N'T40',  N'SetIntervalTime',   N'Setpoint', N's',      NULL,     N'Khác',      N'[Cài đặt] Thời gian nghỉ (s)',                   N'休止時間 / Interval_time'),
 (N'T0',   N'SetFillDelay',      N'Setpoint', N's',      NULL,     N'Phun',      N'[Cài đặt] Trễ phun (s)',                         N'充填遅延時間 / Filling_delay_time'),
 (N'T32',  N'SetPlastDelay',     N'Setpoint', N's',      NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Trễ định lượng (s)',       N'計量遅延時間 / Plasticizing_delay_time'),
 (N'T31',  N'SetInjTime',        N'Setpoint', N's',      NULL,     N'Phun',      N'[Cài đặt] Thời gian phun (s)',                   N'射出時間 / Injection_time'),
 (N'S6',   N'SetPlastPos1',      N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Vị trí định lượng 1 (mm)', N'計量位置(1段)'),
 (N'S7',   N'SetPlastPos2',      N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Vị trí định lượng 2 (mm)', N'計量位置(2段)'),
 (N'S8',   N'SetPlastPos3',      N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Vị trí định lượng 3 (mm)', N'計量位置(3段)'),
 (N'S9',   N'SetPlastEndPos',    N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Vị trí kết thúc định lượng (mm)', N'計量完了位置 / Screw_rotate_end_position'),
 (N'P6',   N'SetBackPress1',     N'Setpoint', N'kgf/cm²', 10.19716, N'Lấy nhựa / làm nguội', N'[Cài đặt] Áp lưng 1 (kgf/cm²)',   N'背圧(計量1段)'),
 (N'P7',   N'SetBackPress2',     N'Setpoint', N'kgf/cm²', 10.19716, N'Lấy nhựa / làm nguội', N'[Cài đặt] Áp lưng 2 (kgf/cm²)',   N'背圧(計量2段)'),
 (N'P8',   N'SetBackPress3',     N'Setpoint', N'kgf/cm²', 10.19716, N'Lấy nhựa / làm nguội', N'[Cài đặt] Áp lưng 3 (kgf/cm²)',   N'背圧(計量3段)'),
 (N'P9',   N'SetBackPressEnd',   N'Setpoint', N'kgf/cm²', 10.19716, N'Lấy nhựa / làm nguội', N'[Cài đặt] Áp lưng tại vị trí kết thúc (kgf/cm²)', N'背圧(計量完了位置)'),
 (N'N6',   N'SetScrewRpm1',      N'Setpoint', N'rpm',    NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Tốc độ trục vít 1 (rpm)',  N'計量回転数(計量1段)'),
 (N'N7',   N'SetScrewRpm2',      N'Setpoint', N'rpm',    NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Tốc độ trục vít 2 (rpm)',  N'計量回転数(計量2段)'),
 (N'N8',   N'SetScrewRpm3',      N'Setpoint', N'rpm',    NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Tốc độ trục vít 3 (rpm)',  N'計量回転数(計量3段)'),
 (N'N9',   N'SetScrewRpmEnd',    N'Setpoint', N'rpm',    NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Tốc độ trục vít tại vị trí kết thúc (rpm)', N'計量回転数(計量完了位置)'),
 (N'S5',   N'SetPullBackS5',     N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Hút lui s5 (mm)',          N's5ｻｯｸﾊﾞｯｸ'),
 (N'S10',  N'SetPullBackS10',    N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Hút lui s10 (mm)',         N's10ｻｯｸﾊﾞｯｸ'),
 (N'S110', N'SetPullBackAfter',  N'Setpoint', N'mm',     NULL,     N'Lấy nhựa / làm nguội', N'[Cài đặt] Hút lui sau định lượng (mm)', N'計量後ｻｯｸﾊﾞｯｸ / Pull_back_after_plasticizing'),
 (N'H1',   N'SetTempZ1',         N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt vùng 1',                         N'成形温度主設定:Z1'),
 (N'H2',   N'SetTempZ2',         N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt vùng 2',                         N'成形温度主設定:Z2'),
 (N'H3',   N'SetTempZ3',         N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt vùng 3',                         N'成形温度主設定:Z3'),
 (N'H4',   N'SetTempZ4',         N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt vùng 4',                         N'成形温度主設定:Z4'),
 (N'H5',   N'SetTempZ5',         N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt vùng 5',                         N'成形温度主設定:Z5(Z15a)'),
 (N'H6',   N'SetTempZ15',        N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt vùng 15',                        N'成形温度主設定:Z15(Z15b)'),
 (N'H7',   N'SetTempCooling',    N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt nước họng liệu',                 N'成形温度主設定:水冷'),
 (N'H8',   N'SetTempMold1',      N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt khuôn 1',                        N'成形温度主設定:金型1'),
 (N'H9',   N'SetTempMold2',      N'Setpoint', N'°C',     NULL,     N'Nhiệt độ',  N'[Cài đặt] Nhiệt khuôn 2',                        N'成形温度主設定:金型2');

-- 1) nhãn hiển thị: thêm tên chưa có (đã có thì giữ nguyên – có thể anh đã sửa trên web)
INSERT INTO dbo.ParamLabel (ParamName, GroupName, Label, SortOrder)
SELECT t.Name, t.GroupName, t.Label, 1300 + t.Ord * 10 FROM @T t
WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamLabel p WHERE p.ParamName = t.Name);
PRINT N'ParamLabel: thêm ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' tên.';

-- 2) mẫu SUMITOMO-III: nối thêm tag có mã chưa khai báo
DECLARE @cfg NVARCHAR(MAX), @n INT = 0, @ord INT = 1, @max INT, @tag NVARCHAR(1000), @code NVARCHAR(20);
SELECT @cfg = ConfigJson FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III';
IF @cfg IS NULL OR ISJSON(@cfg) = 0 BEGIN PRINT N'[LỖI] Không có mẫu SUMITOMO-III hoặc ConfigJson hỏng – dừng.'; RETURN; END
SELECT @max = MAX(Ord) FROM @T;
WHILE @ord <= @max
BEGIN
    SELECT @code = Code,
           @tag = (SELECT t.Name AS [Name], t.Code AS [Code], CAST(t.Scale AS DECIMAL(12,5)) AS [Scale], t.Unit AS [Unit], t.Kind AS [Kind], t.Label + N' – ' + t.Src AS [Desc]
                   FROM @T t WHERE t.Ord = @ord FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
    FROM @T WHERE Ord = @ord;
    IF NOT EXISTS (SELECT 1 FROM OPENJSON(@cfg, '$.Tags') WITH (Code NVARCHAR(20) '$.Code') j WHERE j.Code = @code)
    BEGIN
        SET @cfg = JSON_MODIFY(@cfg, 'append $.Tags', JSON_QUERY(@tag));
        SET @n += 1;
    END
    SET @ord += 1;
END
IF @n > 0 UPDATE dbo.MachineTemplate SET ConfigJson = @cfg WHERE Code = N'SUMITOMO-III';
DECLARE @tong INT; SELECT @tong = COUNT(*) FROM OPENJSON(@cfg, '$.Tags');
PRINT N'Mẫu SUMITOMO-III: thêm ' + CAST(@n AS NVARCHAR(10)) + N' tag (tổng ' + CAST(@tong AS NVARCHAR(10)) + N').';
GO
