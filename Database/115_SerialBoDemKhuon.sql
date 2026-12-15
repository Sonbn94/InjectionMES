/* 115_SerialBoDemKhuon.sql – (15/12/2026) Gắn cố định serial QR bộ đếm shot (CSC...) với từng khuôn.
   Chạy lại nhiều lần không sao (idempotent). Không cần GRANT mới (chỉ thêm cột vào bảng dbo.Mold và dbo.MoldCounter đã cấp quyền). */
USE MES;
GO

IF COL_LENGTH(N'dbo.Mold', N'CounterSerial') IS NULL
BEGIN
    ALTER TABLE dbo.Mold ADD CounterSerial varchar(60) NULL;
    PRINT N'115_SerialBoDemKhuon: đã thêm cột dbo.Mold.CounterSerial';
END
GO

IF COL_LENGTH(N'dbo.Mold', N'CounterSerialBy') IS NULL
BEGIN
    ALTER TABLE dbo.Mold ADD CounterSerialBy nvarchar(50) NULL;
    PRINT N'115_SerialBoDemKhuon: đã thêm cột dbo.Mold.CounterSerialBy';
END
GO

IF COL_LENGTH(N'dbo.Mold', N'CounterSerialAt') IS NULL
BEGIN
    ALTER TABLE dbo.Mold ADD CounterSerialAt datetime2(0) NULL;
    PRINT N'115_SerialBoDemKhuon: đã thêm cột dbo.Mold.CounterSerialAt';
END
GO

-- 1 serial chỉ thuộc 1 khuôn: kiểm ở MesWeb (gắn tự động + API Quản trị), KHÔNG dùng unique index có lọc
-- vì filtered index bắt mọi phiên ghi dbo.Mold bật QUOTED_IDENTIFIER (sqlcmd của bộ cài không có -I → Msg 1934).

IF COL_LENGTH(N'dbo.MoldCounter', N'SerialMismatch') IS NULL
BEGIN
    ALTER TABLE dbo.MoldCounter ADD SerialMismatch bit NULL;
    PRINT N'115_SerialBoDemKhuon: đã thêm cột dbo.MoldCounter.SerialMismatch';
END
GO

PRINT N'115_SerialBoDemKhuon: xong';
GO
