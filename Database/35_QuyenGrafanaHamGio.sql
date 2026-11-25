/* 35_QuyenGrafanaHamGio.sql – (25/11/2026) Grafana báo lỗi "EXECUTE permission was denied on fn_ToLocal / fn_ToUtc"
   → dashboard 2. OEE và 3. Chi tiết máy KHÔNG có dữ liệu. mes_grafana chỉ có db_datareader (đọc bảng/view),
   không được gọi hàm vô hướng. Cấp EXECUTE cho 2 hàm đổi giờ (chỉ tính toán, không ghi gì).
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT EXECUTE ON OBJECT::dbo.fn_ToLocal TO mes_grafana;
    GRANT EXECUTE ON OBJECT::dbo.fn_ToUtc   TO mes_grafana;
END
GO
PRINT N'35_QuyenGrafanaHamGio: mes_grafana được dùng fn_ToLocal, fn_ToUtc';
GO
