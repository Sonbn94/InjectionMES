/* 27_BaoCaoShotKhachHang.sql – (21/11/2026) Báo cáo shot khuôn gửi khách hàng (Samkwang / Seowon / UIL).
   Thêm vào dbo.Mold:
     ShotOffset   = phần shot cộng trước bộ đếm (bộ đếm đã thay / về 0): Shot hiện tại trong file khách = ShotOffset + số trên bộ đếm.
     ShotOffsetAt = ShotOffset áp dụng cho các số đọc từ thời điểm này (số đọc "bộ đếm đã thay / về 0" sau đó tự cộng dồn).
   MesWeb tự tính ShotOffset lần đầu từ file khách; Tổ trưởng trở lên sửa được ở trang Báo cáo shot khách hàng.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF COL_LENGTH(N'dbo.Mold', N'ShotOffset') IS NULL
    ALTER TABLE dbo.Mold ADD ShotOffset bigint NULL;
GO
IF COL_LENGTH(N'dbo.Mold', N'ShotOffsetAt') IS NULL
    ALTER TABLE dbo.Mold ADD ShotOffsetAt datetime2(0) NULL;
GO
PRINT N'27_BaoCaoShotKhachHang: xong (Mold.ShotOffset, Mold.ShotOffsetAt).';
GO
