USE MES;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ============================================================================
   107_AgentKhsxKhuon.sql
   Bổ sung dữ liệu Model / Item / quy đổi Mã hàng <-> Khuôn & KHSX từng ca cho
   AI Agent (mes_agent_ro) để trả lời chính xác câu hỏi về KHSX, model, item
   và trạng thái lắp khuôn trên máy:
   1. Cập nhật dbo.vw_AgentPlanNow: bổ sung Vendor, Model, Item, Color, Cavity,
      PlanSource ('PlanShift' | 'PlanWeekPo'), MappedMolds, MountedMachines.
      (Giữ nguyên các cột cũ để tương thích ngược; đơn vị ShiftPlan /
      ShiftProduced / PoWeek là sản phẩm EA/cái, KHÔNG phải shot.)
   2. Cập nhật dbo.vw_AgentMoldOnMachine: bổ sung MappedItemCodes và ưu tiên
      mã hàng duy nhất từ dbo.PlanItemMold khi chưa khai MachineItemRun.
   3. Cập nhật dbo.vw_AgentMoldCounter: bổ sung MappedItemCodes.
   4. Tạo mới dbo.vw_AgentPlanShift: KHSX chi tiết từng ca kèm MappedMolds &
      MountedMachines.
   5. Tạo mới dbo.vw_AgentItemMold: bảng quy đổi ItemCode <-> MoldCode kèm
      Model/Item và trạng thái máy đang lắp.
   6. Cấp quyền GRANT SELECT cho mes_app và mes_agent_ro.
   Idempotent.
   ============================================================================ */

/* 1. Tiến độ KHSX ca hiện tại & PO tuần kèm Model/Item/Khuôn/Máy đang lắp */
CREATE OR ALTER VIEW dbo.vw_AgentPlanNow AS
SELECT
    n.ItemCode,
    n.ShiftDate,
    n.ShiftId,
    n.ShiftPlan,
    n.ShiftProduced,
    n.WeekStart,
    n.WeekProduced,
    n.PoWeek,
    n.ShiftFrac,
    n.WeekFrac,
    n.UpdatedAt,
    COALESCE(ps.Vendor, wp.Vendor)                         AS Vendor,
    COALESCE(ps.Model, wp.Model, mi.AnyModel)              AS Model,
    COALESCE(ps.Item, wp.Item, mi.AnyItem)                 AS Item,
    COALESCE(ps.Color, wp.Color)                           AS Color,
    COALESCE(ps.Cavity, wp.Cavity, mi.AnyCavity)           AS Cavity,
    CASE WHEN ps.ItemCode IS NOT NULL
         THEN N'PlanShift' ELSE N'PlanWeekPo' END          AS PlanSource,
    mi.MappedMolds,
    mi.MountedMachines
FROM dbo.PlanNowSnap n
OUTER APPLY (
    SELECT TOP (1) s.ItemCode, s.Vendor, s.Model, s.Item, s.Color, s.Cavity
    FROM dbo.PlanShift s
    WHERE s.ShiftDate = n.ShiftDate
      AND s.ShiftId = n.ShiftId
      AND s.ItemCode = n.ItemCode
) ps
OUTER APPLY (
    SELECT TOP (1) w.Vendor, w.Model, w.Item, w.Color, w.Cavity
    FROM dbo.PlanWeekPo w
    WHERE w.WeekStart = n.WeekStart
      AND w.ItemCode = n.ItemCode
) wp
OUTER APPLY (
    SELECT
        STRING_AGG(CAST(x.MoldCode AS nvarchar(max)), N', ')
            WITHIN GROUP (ORDER BY x.MoldCode)             AS MappedMolds,
        (
            SELECT STRING_AGG(CAST(mm.MachineCode AS nvarchar(max)), N', ')
                       WITHIN GROUP (ORDER BY mm.MachineCode)
            FROM (
                SELECT DISTINCT mc.Code AS MachineCode
                FROM dbo.PlanItemMold pim2
                JOIN dbo.Mold m2 ON m2.MoldId = pim2.MoldId AND m2.Active = 1
                JOIN dbo.vw_MoldShotStatus st2 ON st2.MoldId = m2.MoldId
                JOIN dbo.Machine mc ON mc.MachineId = st2.MountedMachineId
                WHERE pim2.ItemCode = n.ItemCode
            ) mm
        )                                                  AS MountedMachines,
        MAX(x.Model)                                       AS AnyModel,
        MAX(x.Item)                                        AS AnyItem,
        MAX(x.Cavity)                                      AS AnyCavity
    FROM (
        SELECT DISTINCT m.Code AS MoldCode, m.Model, m.Item, m.Cavity
        FROM dbo.PlanItemMold pim
        JOIN dbo.Mold m ON m.MoldId = pim.MoldId AND m.Active = 1
        WHERE pim.ItemCode = n.ItemCode
    ) x
) mi;
GO

/* 2. Khuôn & mã hàng đang chạy trên từng máy (có xét PlanItemMold) */
CREATE OR ALTER VIEW dbo.vw_AgentMoldOnMachine AS
SELECT
    o.MachineCode,
    o.MoldCode,
    o.ProductName,
    o.MoldModel,
    o.MoldItem,
    o.MoldStart,
    COALESCE(ir.ItemCode, pim.SingleItemCode, o.MoldItem)  AS ItemCode,
    ir.ItemCode                                            AS DeclaredItemCode,
    o.ItemShots,
    pim.MappedItemCodes
FROM dbo.vw_MachineOverview o
LEFT JOIN dbo.Mold m ON m.Code = o.MoldCode
OUTER APPLY (
    SELECT TOP (1) r.ItemCode
    FROM dbo.MachineItemRun r
    WHERE r.MachineId = o.MachineId
      AND r.StartTime <= SYSDATETIME()
      AND (o.MoldStart IS NULL OR r.StartTime >= o.MoldStart)
    ORDER BY r.StartTime DESC, r.Id DESC
) ir
OUTER APPLY (
    SELECT
        CASE WHEN COUNT(*) = 1 THEN MAX(p.ItemCode) ELSE NULL END AS SingleItemCode,
        STRING_AGG(CAST(p.ItemCode AS nvarchar(max)), N', ')
            WITHIN GROUP (ORDER BY p.ItemCode)                    AS MappedItemCodes
    FROM (
        SELECT DISTINCT pim0.ItemCode
        FROM dbo.PlanItemMold pim0
        WHERE m.MoldId IS NOT NULL AND pim0.MoldId = m.MoldId
    ) p
) pim;
GO

/* 3. Tình trạng bộ đếm shot & bảo trì khuôn (kèm danh sách mã hàng quy đổi) */
CREATE OR ALTER VIEW dbo.vw_AgentMoldCounter AS
SELECT
    s.Code,
    s.Model,
    s.Item,
    s.ProductName,
    s.Cavity,
    s.Active,
    s.NoCounter,
    s.MaintIntervalShots,
    s.EstValue,
    s.ShotsSinceMaint,
    s.MaintPct,
    s.MaintLevel,
    m.Code                                                 AS MountedMachineCode,
    s.MountedSince,
    pim.MappedItemCodes
FROM dbo.vw_MoldShotStatus s
LEFT JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId
OUTER APPLY (
    SELECT STRING_AGG(CAST(p.ItemCode AS nvarchar(max)), N', ')
               WITHIN GROUP (ORDER BY p.ItemCode)          AS MappedItemCodes
    FROM (
        SELECT DISTINCT pim0.ItemCode
        FROM dbo.PlanItemMold pim0
        WHERE pim0.MoldId = s.MoldId
    ) p
) pim;
GO

/* 4. KHSX chi tiết từng ca (đủ cả ca 1 & ca 2, kèm khuôn & máy đang lắp) */
CREATE OR ALTER VIEW dbo.vw_AgentPlanShift AS
SELECT
    ps.ShiftDate,
    ps.ShiftId,
    ps.ItemCode,
    ps.Vendor,
    ps.Model,
    ps.Item,
    ps.Color,
    ps.Cavity,
    ps.CycleSec,
    ps.DayCapacity,
    ps.Machines,
    ps.PlanQty,
    ps.UpdatedAt,
    mi.MappedMolds,
    mi.MountedMachines
FROM dbo.PlanShift ps
OUTER APPLY (
    SELECT
        STRING_AGG(CAST(x.MoldCode AS nvarchar(max)), N', ')
            WITHIN GROUP (ORDER BY x.MoldCode)             AS MappedMolds,
        (
            SELECT STRING_AGG(CAST(mm.MachineCode AS nvarchar(max)), N', ')
                       WITHIN GROUP (ORDER BY mm.MachineCode)
            FROM (
                SELECT DISTINCT mc.Code AS MachineCode
                FROM dbo.PlanItemMold pim2
                JOIN dbo.Mold m2 ON m2.MoldId = pim2.MoldId AND m2.Active = 1
                JOIN dbo.vw_MoldShotStatus st2 ON st2.MoldId = m2.MoldId
                JOIN dbo.Machine mc ON mc.MachineId = st2.MountedMachineId
                WHERE pim2.ItemCode = ps.ItemCode
            ) mm
        )                                                  AS MountedMachines
    FROM (
        SELECT DISTINCT m.Code AS MoldCode
        FROM dbo.PlanItemMold pim
        JOIN dbo.Mold m ON m.MoldId = pim.MoldId AND m.Active = 1
        WHERE pim.ItemCode = ps.ItemCode
    ) x
) mi;
GO

/* 5. Bảng quy đổi Mã hàng <-> Khuôn kèm trạng thái lắp máy */
CREATE OR ALTER VIEW dbo.vw_AgentItemMold AS
SELECT
    pim.ItemCode,
    m.Code                                                 AS MoldCode,
    m.Model                                                AS MoldModel,
    m.Item                                                 AS MoldItem,
    m.ProductName,
    m.Cavity,
    m.Active                                               AS MoldActive,
    mc.Code                                                AS MountedMachineCode,
    st.MountedSince,
    COALESCE(ps.Model, wp.Model)                           AS PlanModel,
    COALESCE(ps.Item, wp.Item)                             AS PlanItem,
    COALESCE(ps.Vendor, wp.Vendor)                         AS PlanVendor,
    COALESCE(ps.Color, wp.Color)                           AS PlanColor,
    pim.Source                                             AS MapSource,
    pim.UpdatedAt
FROM dbo.PlanItemMold pim
JOIN dbo.Mold m ON m.MoldId = pim.MoldId
LEFT JOIN dbo.vw_MoldShotStatus st ON st.MoldId = m.MoldId
LEFT JOIN dbo.Machine mc ON mc.MachineId = st.MountedMachineId
OUTER APPLY (
    SELECT TOP (1) s.Model, s.Item, s.Vendor, s.Color
    FROM dbo.PlanShift s
    WHERE s.ItemCode = pim.ItemCode
    ORDER BY s.ShiftDate DESC, s.ShiftId DESC
) ps
OUTER APPLY (
    SELECT TOP (1) w.Model, w.Item, w.Vendor, w.Color
    FROM dbo.PlanWeekPo w
    WHERE w.ItemCode = pim.ItemCode
    ORDER BY w.WeekStart DESC
) wp;
GO

/* 6. Cấp quyền GRANT SELECT tối thiểu */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentPlanNow TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMoldOnMachine TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMoldCounter TO mes_app;
    GRANT SELECT ON dbo.vw_AgentPlanShift TO mes_app;
    GRANT SELECT ON dbo.vw_AgentItemMold TO mes_app;
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentPlanNow TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentMoldOnMachine TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentMoldCounter TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentPlanShift TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentItemMold TO mes_agent_ro;
END
GO

PRINT N'107_AgentKhsxKhuon: xong';
GO
