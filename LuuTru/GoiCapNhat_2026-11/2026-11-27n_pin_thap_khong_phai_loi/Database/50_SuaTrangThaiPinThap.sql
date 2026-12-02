/* 50_SuaTrangThaiPinThap.sql – (27/11/2026) Sửa dữ liệu B-05: cờ FANUC "alarm = 2" là BATTERY LOW (pin nhớ yếu, chỉ là cảnh báo, máy vẫn chạy đủ shot)
   bị Collector cũ ghi thành Lỗi suốt từ 14:00 → A / OEE ≈ 5 % dù sản lượng bình thường. Collector mới (gói 27n) không tính cờ này là Lỗi nữa.
   Script này sửa phần lịch sử đã ghi sai của B-05 (một lần; chạy lại không đổi gì thêm):
   - StatusEvent Lỗi ('ALARM') từ 27/11 14:00:35: có shot trong khoảng đó hoặc ngắn ≤ 120 s (cờ chớp tắt khi máy đang chạy) → Chạy; còn lại → Dừng.
   - AlarmLog 'ALARM' cùng khoảng: đổi tên thành cảnh báo pin thấp (vẫn giữ để bảo trì thay pin).
   - Tính lại OEE ca 26–27/11. */
USE MES;
GO
SET NOCOUNT ON;
DECLARE @m int = (SELECT MachineId FROM dbo.Machine WHERE Code = N'B-05');
DECLARE @from datetime2(3) = '2026-11-27 14:00:35';
IF @m IS NOT NULL
BEGIN
    ;WITH ev AS (
        SELECT e.Id, e.Status, e.AlarmText, e.StartTime,
               ISNULL(LEAD(e.StartTime) OVER (ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime
        FROM dbo.StatusEvent e WHERE e.MachineId = @m AND e.StartTime >= @from
    )
    UPDATE e SET Status = CASE WHEN DATEDIFF(second, v.StartTime, v.EndTime) <= 120
                                    OR EXISTS (SELECT 1 FROM dbo.Shot s WHERE s.MachineId = @m AND s.Ts >= v.StartTime AND s.Ts < v.EndTime AND s.ShotDelta > 0)
                               THEN 1 ELSE 2 END,
                 AlarmText = NULL
    FROM dbo.StatusEvent e JOIN ev v ON v.Id = e.Id
    WHERE v.Status = 3 AND v.AlarmText = N'ALARM';
    PRINT CONCAT(N'StatusEvent B-05 sửa: ', @@ROWCOUNT);

    UPDATE dbo.AlarmLog SET Message = N'Pin thấp (BATTERY LOW) – cảnh báo, máy vẫn chạy'
    WHERE MachineId = @m AND StartTime >= @from AND AlarmNo IS NULL AND Message = N'ALARM';
    PRINT CONCAT(N'AlarmLog B-05 đổi tên: ', @@ROWCOUNT);

    EXEC dbo.usp_CalcOee @FromDate = '2026-11-26', @ToDate = '2026-11-27';
END
GO
PRINT N'50_SuaTrangThaiPinThap: xong';
GO
