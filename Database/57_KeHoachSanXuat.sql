/* =====================================================================
   InjectionMES – 57_KeHoachSanXuat.sql   (30/11/2026)
   Tiến độ sản xuất so với kế hoạch sản xuất (phần 2a):
     - Tạo bảng dbo.ProductionPlan lưu lệnh / kế hoạch sản xuất (nếu chưa có)
       cùng các chỉ mục UX_ProductionPlan_Code, IX_ProductionPlan_Status.
     - Tạo/cập nhật view dbo.vw_PlanProgress tính sản lượng đã chạy (Produced),
       lần shot cuối (LastShot), danh sách máy đã chạy (Machines), sản lượng
       2 giờ gần nhất (Parts2h) và máy đang lắp khuôn khớp KHSX (MachinesRunning).
     - Cấp quyền SELECT/INSERT/UPDATE/DELETE cho mes_app và SELECT cho mes_grafana.
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.ProductionPlan') IS NULL
BEGIN
    CREATE TABLE dbo.ProductionPlan (
        PlanId     int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductionPlan PRIMARY KEY,
        PlanCode   nvarchar(80)  NOT NULL,          -- mã lệnh / đơn: khóa đồng bộ với file Excel
        ItemCode   nvarchar(100) NOT NULL,          -- mã hàng: khớp Mold.Item / Mold.PartCode / Mold.Code / Mold.Model
        ItemName   nvarchar(200) NULL,
        MachineId  int NULL CONSTRAINT FK_ProductionPlan_Machine REFERENCES dbo.Machine(MachineId),
        MoldId     int NULL CONSTRAINT FK_ProductionPlan_Mold REFERENCES dbo.Mold(MoldId),
        PlanQty    int NOT NULL CONSTRAINT CK_ProductionPlan_Qty CHECK (PlanQty > 0),
        StartDate  date NOT NULL,
        DueDate    date NULL,
        Customer   nvarchar(100) NULL,
        Note       nvarchar(400) NULL,
        Status     varchar(10) NOT NULL CONSTRAINT DF_ProductionPlan_Status DEFAULT ('Active') CONSTRAINT CK_ProductionPlan_Status CHECK (Status IN ('Active','Done','Hold','Removed')),
        Source     varchar(10) NOT NULL CONSTRAINT DF_ProductionPlan_Source DEFAULT ('web'),   -- 'web' | 'excel'
        SortOrder  int NULL,
        UpdatedAt  datetime2(0) NOT NULL CONSTRAINT DF_ProductionPlan_Upd DEFAULT (SYSDATETIME()),
        UpdatedBy  nvarchar(50) NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ProductionPlan') AND name = N'UX_ProductionPlan_Code')
    CREATE UNIQUE INDEX UX_ProductionPlan_Code ON dbo.ProductionPlan (PlanCode);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ProductionPlan') AND name = N'IX_ProductionPlan_Status')
    CREATE INDEX IX_ProductionPlan_Status ON dbo.ProductionPlan (Status, StartDate) INCLUDE (ItemCode, MachineId, MoldId, PlanQty, DueDate);
GO

CREATE OR ALTER VIEW dbo.vw_PlanProgress
AS
WITH mi AS (
    SELECT mc.MachineId,
           mc.MoldId,
           mc.StartTime,
           LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime
    FROM dbo.MoldChange mc
)
SELECT p.PlanId,
       p.PlanCode,
       p.ItemCode,
       p.ItemName,
       p.MachineId,
       m.Code AS MachineCode,
       p.MoldId,
       p.PlanQty,
       p.StartDate,
       p.DueDate,
       p.Customer,
       p.Note,
       p.Status,
       p.Source,
       p.SortOrder,
       p.UpdatedAt,
       p.UpdatedBy,
       ISNULL(x.Parts, 0) AS Produced,
       x.LastShot,
       mx.Machines,
       ISNULL(y.Parts2h, 0) AS Parts2h,
       cur.MachinesRunning
FROM dbo.ProductionPlan p
LEFT JOIN dbo.Machine m ON m.MachineId = p.MachineId
OUTER APPLY (
    SELECT SUM(CAST(s.ShotDelta AS bigint) * mo.Cavity) AS Parts,
           MAX(s.Ts) AS LastShot
    FROM mi
    JOIN dbo.Mold mo ON mo.MoldId = mi.MoldId
    JOIN dbo.Shot s  ON s.MachineId = mi.MachineId
                    AND s.Ts >= mi.StartTime
                    AND (mi.EndTime IS NULL OR s.Ts < mi.EndTime)
                    AND s.Ts >= CAST(p.StartDate AS datetime2(3))
    WHERE (p.MachineId IS NULL OR mi.MachineId = p.MachineId)
      AND (mi.EndTime IS NULL OR mi.EndTime > CAST(p.StartDate AS datetime2(0)))
      AND (
          (p.MoldId IS NOT NULL AND mi.MoldId = p.MoldId)
          OR (
              p.MoldId IS NULL
              AND (
                  UPPER(LTRIM(RTRIM(mo.Item)))     = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(LTRIM(RTRIM(mo.PartCode))) = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(mo.Code)                   = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(LTRIM(RTRIM(mo.Model)))    = UPPER(LTRIM(RTRIM(p.ItemCode)))
              )
          )
      )
) x
OUTER APPLY (
    SELECT STRING_AGG(mm.Code, N', ') WITHIN GROUP (ORDER BY mm.Code) AS Machines
    FROM (
        SELECT DISTINCT mi.MachineId
        FROM mi
        JOIN dbo.Mold mo ON mo.MoldId = mi.MoldId
        WHERE (p.MachineId IS NULL OR mi.MachineId = p.MachineId)
          AND (mi.EndTime IS NULL OR mi.EndTime > CAST(p.StartDate AS datetime2(0)))
          AND (
              (p.MoldId IS NOT NULL AND mi.MoldId = p.MoldId)
              OR (
                  p.MoldId IS NULL
                  AND (
                      UPPER(LTRIM(RTRIM(mo.Item)))     = UPPER(LTRIM(RTRIM(p.ItemCode)))
                   OR UPPER(LTRIM(RTRIM(mo.PartCode))) = UPPER(LTRIM(RTRIM(p.ItemCode)))
                   OR UPPER(mo.Code)                   = UPPER(LTRIM(RTRIM(p.ItemCode)))
                   OR UPPER(LTRIM(RTRIM(mo.Model)))    = UPPER(LTRIM(RTRIM(p.ItemCode)))
                  )
              )
          )
          AND EXISTS (
              SELECT 1
              FROM dbo.Shot s
              WHERE s.MachineId = mi.MachineId
                AND s.Ts >= mi.StartTime
                AND (mi.EndTime IS NULL OR s.Ts < mi.EndTime)
                AND s.Ts >= CAST(p.StartDate AS datetime2(3))
          )
    ) d
    JOIN dbo.Machine mm ON mm.MachineId = d.MachineId
) mx
OUTER APPLY (
    SELECT SUM(CAST(s.ShotDelta AS bigint) * mo.Cavity) AS Parts2h
    FROM mi
    JOIN dbo.Mold mo ON mo.MoldId = mi.MoldId
    JOIN dbo.Shot s  ON s.MachineId = mi.MachineId
                    AND s.Ts >= mi.StartTime
                    AND (mi.EndTime IS NULL OR s.Ts < mi.EndTime)
                    AND s.Ts >= CAST(p.StartDate AS datetime2(3))
                    AND s.Ts >= DATEADD(hour, -2, SYSDATETIME())
    WHERE (p.MachineId IS NULL OR mi.MachineId = p.MachineId)
      AND (mi.EndTime IS NULL OR mi.EndTime > CAST(p.StartDate AS datetime2(0)))
      AND (
          (p.MoldId IS NOT NULL AND mi.MoldId = p.MoldId)
          OR (
              p.MoldId IS NULL
              AND (
                  UPPER(LTRIM(RTRIM(mo.Item)))     = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(LTRIM(RTRIM(mo.PartCode))) = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(mo.Code)                   = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(LTRIM(RTRIM(mo.Model)))    = UPPER(LTRIM(RTRIM(p.ItemCode)))
              )
          )
      )
) y
OUTER APPLY (
    SELECT STRING_AGG(mm.Code, N', ') WITHIN GROUP (ORDER BY mm.Code) AS MachinesRunning
    FROM mi
    JOIN dbo.Mold mo    ON mo.MoldId = mi.MoldId
    JOIN dbo.Machine mm ON mm.MachineId = mi.MachineId
    WHERE mi.EndTime IS NULL
      AND (p.MachineId IS NULL OR mi.MachineId = p.MachineId)
      AND (
          (p.MoldId IS NOT NULL AND mi.MoldId = p.MoldId)
          OR (
              p.MoldId IS NULL
              AND (
                  UPPER(LTRIM(RTRIM(mo.Item)))     = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(LTRIM(RTRIM(mo.PartCode))) = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(mo.Code)                   = UPPER(LTRIM(RTRIM(p.ItemCode)))
               OR UPPER(LTRIM(RTRIM(mo.Model)))    = UPPER(LTRIM(RTRIM(p.ItemCode)))
              )
          )
      )
) cur;
GO

IF DATABASE_PRINCIPAL_ID('mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ProductionPlan TO mes_app;
    GRANT SELECT ON dbo.vw_PlanProgress TO mes_app;
END
IF DATABASE_PRINCIPAL_ID('mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_PlanProgress TO mes_grafana;
END
GO

PRINT N'57_KeHoachSanXuat: xong';
GO
