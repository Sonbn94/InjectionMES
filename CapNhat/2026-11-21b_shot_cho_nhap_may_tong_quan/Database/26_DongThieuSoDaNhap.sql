/* 26_DongThieuSoDaNhap.sql – (21/11/2026) Shot khuôn: đóng các số đọc "Thiếu số" (lắp / tháo khuôn không nhập số đếm)
   mà SAU ĐÓ khuôn đã có lần đọc kiểm tra / bảo dưỡng có số → khuôn không còn nằm trong danh sách "chờ nhập số shot".
   Từ MesWeb gói 2026-11-21b, ghi số đọc mới sẽ tự đóng như vậy; script này dọn các dòng có từ trước.
   Chạy lại nhiều lần không sao (chỉ đổi dòng còn Status = 'Missing'). Chỉ dùng 1 lần cho dữ liệu cũ – không có trong THU_TU_CAI_DAT.txt. */
USE MES;
GO
IF OBJECT_ID(N'dbo.MoldCounter') IS NOT NULL
BEGIN
    UPDATE m SET Status = 'Confirmed', ConfirmedBy = 'he_thong', ConfirmedAt = SYSDATETIME(),
           ConfirmNote = N'Tự đóng: đã nhập số đọc lúc ' + CONVERT(varchar(16), n.ReadAt, 103) + ' ' + CONVERT(varchar(5), n.ReadAt, 108)
    FROM dbo.MoldCounter m
    CROSS APPLY (SELECT TOP (1) x.ReadAt FROM dbo.MoldCounter x
                 WHERE x.MoldId = m.MoldId AND x.ReadAt >= m.ReadAt AND x.Id <> m.Id AND x.Kind IN ('Check', 'Maint')
                   AND (x.CounterValue IS NOT NULL OR x.Kind = 'Maint')
                 ORDER BY x.ReadAt) n
    WHERE m.Status = 'Missing';
    PRINT N'26_DongThieuSoDaNhap: đã đóng ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' số đọc thiếu số.';
END
GO
