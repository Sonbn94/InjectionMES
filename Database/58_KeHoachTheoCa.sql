/* =====================================================================
   InjectionMES – 58_KeHoachTheoCa.sql   (30/11/2026)
   Kế hoạch sản xuất theo ca và tiến độ khớp khuôn theo ca:
     - Tạo bảng dbo.PlanShift (kế hoạch theo ca đọc từ sheet "Lệnh SX")
       cùng chỉ mục IX_PlanShift_Item.
     - Tạo bảng dbo.PlanItemMold (ghép ItemCode <-> MoldId) cùng chỉ mục
       duy nhất lọc UX_PlanItemMold và IX_PlanItemMold_Item.
     - Tạo/cập nhật inline table function dbo.fn_PlanShiftProgress(@d)
       tính sản lượng Produced, số khuôn ghép, máy chạy và lần shot cuối.
     - Cấp quyền cho mes_app và mes_grafana.
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.PlanShift', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanShift (
        ShiftDate   date          NOT NULL,
        ShiftId     int           NOT NULL,
        ItemCode    nvarchar(60)  NOT NULL,
        Vendor      nvarchar(100) NULL,
        Model       nvarchar(100) NULL,
        Item        nvarchar(200) NULL,
        Color       nvarchar(50)  NULL,
        Cavity      int           NULL,
        CycleSec    decimal(9,2)  NULL,
        DayCapacity int           NOT NULL,
        Machines    decimal(5,2)  NOT NULL,
        PlanQty     int           NOT NULL,
        SourceFile  nvarchar(260) NULL,
        UpdatedAt   datetime2(0)  NOT NULL CONSTRAINT DF_PlanShift_UpdatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_PlanShift PRIMARY KEY (ShiftDate, ShiftId, ItemCode)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanShift') AND name = N'IX_PlanShift_Item')
    CREATE INDEX IX_PlanShift_Item ON dbo.PlanShift (ItemCode, ShiftDate);
GO

IF OBJECT_ID(N'dbo.PlanItemMold', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanItemMold (
        Id        int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_PlanItemMold PRIMARY KEY,
        ItemCode  nvarchar(60)  NOT NULL,
        MoldId    int           NULL CONSTRAINT FK_PlanItemMold_Mold REFERENCES dbo.Mold(MoldId),
        Source    varchar(10)   NOT NULL CONSTRAINT DF_PlanItemMold_Source DEFAULT ('auto') CONSTRAINT CK_PlanItemMold_Source CHECK (Source IN ('auto','manual')),
        Score     decimal(5,2)  NULL,
        UpdatedBy nvarchar(50)  NULL,
        UpdatedAt datetime2(0)  NOT NULL CONSTRAINT DF_PlanItemMold_UpdatedAt DEFAULT (SYSDATETIME())
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanItemMold') AND name = N'UX_PlanItemMold')
    CREATE UNIQUE INDEX UX_PlanItemMold ON dbo.PlanItemMold (ItemCode, MoldId) WHERE MoldId IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanItemMold') AND name = N'IX_PlanItemMold_Item')
    CREATE INDEX IX_PlanItemMold_Item ON dbo.PlanItemMold (ItemCode);
GO

CREATE OR ALTER FUNCTION dbo.fn_PlanShiftProgress(@d date)
RETURNS TABLE
AS
RETURN
(
    WITH mi AS (
        SELECT mc.MachineId,
               mc.MoldId,
               mc.StartTime,
               LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime
        FROM dbo.MoldChange mc
    )
    SELECT p.ShiftDate,
           p.ShiftId,
           sh.Name AS ShiftName,
           p.ItemCode,
           p.Vendor,
           p.Model,
           p.Item,
           p.Color,
           p.Cavity,
           p.DayCapacity,
           p.Machines,
           p.PlanQty,
           mld.MoldCount,
           mld.NoMold,
           ISNULL(x.Produced, CAST(0 AS bigint)) AS Produced,
           mx.MachinesRun,
           x.LastShot
    FROM dbo.PlanShift p
    LEFT JOIN dbo.Shift sh ON sh.ShiftId = p.ShiftId
    CROSS APPLY (
        SELECT DATEADD(second, DATEDIFF(second, CAST('00:00' AS time), sh.StartTime), CAST(@d AS datetime2(0))) AS ws,
               DATEADD(second, DATEDIFF(second, CAST('00:00' AS time), sh.EndTime), CAST(CASE WHEN sh.EndTime <= sh.StartTime THEN DATEADD(day, 1, @d) ELSE @d END AS datetime2(0))) AS we
    ) w
    OUTER APPLY (
        SELECT COUNT(pim.MoldId) AS MoldCount,
               ISNULL(MAX(CASE WHEN pim.MoldId IS NULL THEN 1 ELSE 0 END), 0) AS NoMold
        FROM dbo.PlanItemMold pim
        WHERE pim.ItemCode = p.ItemCode
    ) mld
    OUTER APPLY (
        SELECT SUM(CAST(s.ShotDelta AS bigint) * mo.Cavity) AS Produced,
               MAX(s.Ts) AS LastShot
        FROM dbo.PlanItemMold pim
        JOIN mi           ON mi.MoldId = pim.MoldId
        JOIN dbo.Mold mo  ON mo.MoldId = pim.MoldId
        JOIN dbo.Shot s   ON s.MachineId = mi.MachineId
                         AND s.Ts >= mi.StartTime
                         AND (mi.EndTime IS NULL OR s.Ts < mi.EndTime)
                         AND s.Ts >= w.ws
                         AND s.Ts < w.we
        WHERE pim.ItemCode = p.ItemCode
          AND pim.MoldId IS NOT NULL
          AND (mi.EndTime IS NULL OR mi.EndTime > w.ws)
          AND mi.StartTime < w.we
    ) x
    OUTER APPLY (
        SELECT STRING_AGG(mm.Code, N', ') WITHIN GROUP (ORDER BY mm.Code) AS MachinesRun
        FROM (
            SELECT DISTINCT mi.MachineId
            FROM dbo.PlanItemMold pim
            JOIN mi ON mi.MoldId = pim.MoldId
            WHERE pim.ItemCode = p.ItemCode
              AND pim.MoldId IS NOT NULL
              AND (mi.EndTime IS NULL OR mi.EndTime > w.ws)
              AND mi.StartTime < w.we
              AND EXISTS (
                  SELECT 1
                  FROM dbo.Shot s
                  WHERE s.MachineId = mi.MachineId
                    AND s.Ts >= mi.StartTime
                    AND (mi.EndTime IS NULL OR s.Ts < mi.EndTime)
                    AND s.Ts >= w.ws
                    AND s.Ts < w.we
              )
        ) d
        JOIN dbo.Machine mm ON mm.MachineId = d.MachineId
    ) mx
    WHERE p.ShiftDate = @d
);
GO

IF DATABASE_PRINCIPAL_ID('mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PlanShift TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PlanItemMold TO mes_app;
    GRANT SELECT ON dbo.fn_PlanShiftProgress TO mes_app;
END
IF DATABASE_PRINCIPAL_ID('mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.PlanShift TO mes_grafana;
    GRANT SELECT ON dbo.PlanItemMold TO mes_grafana;
    GRANT SELECT ON dbo.fn_PlanShiftProgress TO mes_grafana;
END
GO

PRINT N'58_KeHoachTheoCa: xong';
GO
