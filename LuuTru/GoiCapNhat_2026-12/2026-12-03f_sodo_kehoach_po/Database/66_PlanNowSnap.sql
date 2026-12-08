/* =====================================================================
   InjectionMES – 66_PlanNowSnap.sql   (03/12/2026)
   Bảng tóm tắt tiến độ KH ca / PO tuần hiện tại cho Grafana:
     - MesWeb (PlanSnapJob) cập nhật mỗi 60 giây trong 1 transaction.
     - Khớp số KH ca (kể cả mã PoOnly tự chia) và lũy kế tuần từ PlanWeek.Days.
     - Cấp quyền cho mes_app (đọc/ghi) và mes_grafana (chỉ đọc).
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.PlanNowSnap', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanNowSnap (
        ItemCode      nvarchar(60) NOT NULL CONSTRAINT PK_PlanNowSnap PRIMARY KEY,
        ShiftDate     date         NOT NULL,
        ShiftId       int          NOT NULL,
        ShiftPlan     int          NOT NULL,   -- KH ca hiện tại (đã chia cho mã PoOnly)
        ShiftProduced bigint       NOT NULL,   -- SL ca hiện tại của mã (mọi máy)
        WeekStart     date         NOT NULL,   -- Thứ 7 đầu tuần
        WeekProduced  bigint       NOT NULL,   -- SL lũy kế tuần đến hết ca hiện tại
        PoWeek        int          NULL,       -- PO tuần (NULL = không có PO)
        ShiftFrac     decimal(6,4) NOT NULL,   -- phần ca đã trôi qua 0..1
        WeekFrac      decimal(6,4) NOT NULL,   -- phần tuần (theo ca làm việc) đã trôi qua 0..1
        UpdatedAt     datetime2(0) NOT NULL CONSTRAINT DF_PlanNowSnap_Upd DEFAULT (SYSDATETIME())
    );
END
GO

IF DATABASE_PRINCIPAL_ID('mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PlanNowSnap TO mes_app;
END
IF DATABASE_PRINCIPAL_ID('mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.PlanNowSnap TO mes_grafana;
END
GO

PRINT N'66_PlanNowSnap: xong';
GO
