-- ============================================================================
-- 93_AgentDuLieuMoRong.sql
-- Hàm & view chỉ-đọc mở rộng dữ liệu cho MesAgent (09/12/2026):
--   1. dbo.fn_AgentProcessTrend   : xu hướng thông số Sample & Shot (nền vs 30p cuối).
--   2. dbo.vw_AgentCheckSheetNg   : ô check sheet không đạt 31 ngày + việc NG đang mở.
--   3. dbo.vw_AgentMoldHistory    : lịch sử thay khuôn 180 ngày.
--   4. dbo.vw_AgentItemRunHistory : lịch sử mã hàng đã chạy 180 ngày.
-- Không xuất cột tên người; Idempotent (CREATE OR ALTER), UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER FUNCTION dbo.fn_AgentProcessTrend
(
    @MachineCode nvarchar(30),
    @Hours       int
)
RETURNS TABLE
AS
RETURN
(
    WITH Cfg AS (
        SELECT
            SYSDATETIME() AS NowTs,
            CASE
                WHEN @Hours IS NULL THEN 4
                WHEN @Hours < 1 THEN 1
                WHEN @Hours > 24 THEN 24
                ELSE @Hours
            END AS Hrs
    ),
    TargetMach AS (
        SELECT m.MachineId, m.Code AS MachineCode
        FROM dbo.Machine m
        WHERE m.Code = @MachineCode
    ),
    RawPts AS (
        SELECT
            tm.MachineCode,
            CAST('SAMPLE' AS varchar(10)) AS Source,
            CAST(j.[key] AS nvarchar(100)) AS ParamName,
            CAST(s.Ts AS datetime2(3)) AS Ts,
            CAST(0 AS bigint) AS TieId,
            TRY_CAST(j.[value] AS float) AS Val,
            DATEADD(minute, -30, c.NowTs) AS Cutoff30m
        FROM TargetMach tm
        CROSS JOIN Cfg c
        JOIN dbo.Sample s
          ON s.MachineId = tm.MachineId
         AND s.Ts >= DATEADD(hour, -c.Hrs, c.NowTs)
        CROSS APPLY OPENJSON(CASE WHEN ISJSON(s.Params) = 1 THEN s.Params END) j
        WHERE j.[key] NOT LIKE N'%Count%'
          AND j.[key] NOT IN (N'ShotCount')
          AND TRY_CAST(j.[value] AS float) IS NOT NULL

        UNION ALL

        SELECT
            tm.MachineCode,
            CAST('SHOT' AS varchar(10)) AS Source,
            CAST(j.[key] AS nvarchar(100)) AS ParamName,
            sh.Ts,
            sh.Id AS TieId,
            TRY_CAST(j.[value] AS float) AS Val,
            DATEADD(minute, -30, c.NowTs) AS Cutoff30m
        FROM TargetMach tm
        CROSS JOIN Cfg c
        JOIN dbo.Shot sh
          ON sh.MachineId = tm.MachineId
         AND sh.Ts >= DATEADD(hour, -c.Hrs, c.NowTs)
        CROSS APPLY OPENJSON(CASE WHEN sh.Params IS NOT NULL AND ISJSON(sh.Params) = 1 THEN sh.Params END) j
        WHERE j.[key] NOT LIKE N'%Count%'
          AND j.[key] NOT IN (N'ShotCount')
          AND TRY_CAST(j.[value] AS float) IS NOT NULL
    ),
    RankedPts AS (
        SELECT
            MachineCode,
            Source,
            ParamName,
            Ts,
            Val,
            Cutoff30m,
            ROW_NUMBER() OVER (PARTITION BY Source, ParamName ORDER BY Ts DESC, TieId DESC) AS rn_desc
        FROM RawPts
    ),
    Agg AS (
        SELECT
            MachineCode,
            Source,
            ParamName,
            COUNT(*) AS N,
            AVG(Val) AS RawAvgAll,
            MIN(Val) AS RawMinV,
            MAX(Val) AS RawMaxV,
            STDEV(Val) AS RawStdevV,
            AVG(CASE WHEN Ts < Cutoff30m THEN Val END) AS RawAvgBase,
            AVG(CASE WHEN Ts >= Cutoff30m THEN Val END) AS RawAvgLast30m,
            MAX(CASE WHEN rn_desc = 1 THEN Val END) AS RawLastValue
        FROM RankedPts
        GROUP BY MachineCode, Source, ParamName
    )
    SELECT
        a.MachineCode,
        a.Source,
        a.ParamName,
        pl.Label,
        a.N,
        ROUND(a.RawAvgAll, 3) AS AvgAll,
        ROUND(a.RawMinV, 3) AS MinV,
        ROUND(a.RawMaxV, 3) AS MaxV,
        ROUND(a.RawStdevV, 3) AS StdevV,
        ROUND(a.RawAvgBase, 3) AS AvgBase,
        ROUND(a.RawAvgLast30m, 3) AS AvgLast30m,
        ROUND(a.RawLastValue, 3) AS LastValue,
        ROUND((a.RawAvgLast30m - a.RawAvgBase) * 100.0 / NULLIF(ABS(a.RawAvgBase), 0), 2) AS DriftPct
    FROM Agg a
    LEFT JOIN dbo.ParamLabel pl ON pl.ParamName = a.ParamName COLLATE DATABASE_DEFAULT
    -- Bỏ dòng SAMPLE trùng tên thông số đã có ở SHOT (Sumitomo ghi cả hai nguồn)
    WHERE NOT (a.Source = 'SAMPLE' AND EXISTS (SELECT 1 FROM Agg b WHERE b.Source = 'SHOT' AND b.ParamName = a.ParamName))
);
GO

CREATE OR ALTER VIEW dbo.vw_AgentCheckSheetNg
AS
SELECT
    sh.WorkDate,
    t.Code AS TemplateCode,
    t.Name AS TemplateName,
    t.TargetKind,
    sh.TargetLabel,
    m.Code AS MachineCode,
    r.SlotKey,
    r.ItemKey,
    it.ItemLabel,
    r.Status AS ResultStatus,
    r.NumValue,
    r.TextValue,
    r.Note,
    r.FilledAt,
    a.Id AS ActionId,
    a.Title AS ActionTitle,
    a.Detail AS ActionDetail,
    a.Status AS ActionStatus,
    a.CreatedAt AS ActionCreatedAt,
    a.DueAt AS ActionDueAt,
    a.DoneAt AS ActionDoneAt,
    a.DoneNote AS ActionDoneNote
FROM dbo.CsResult r
JOIN dbo.CsSheet sh ON sh.Id = r.SheetId
JOIN dbo.CsTemplate t ON t.Id = sh.TemplateId
LEFT JOIN dbo.CsTemplateVer v ON v.Id = sh.VerId
OUTER APPLY (
    SELECT TOP (1) y.[Text] AS ItemLabel
    FROM OPENJSON(CASE WHEN ISJSON(v.Definition) = 1 THEN v.Definition END, '$.items')
    WITH (
        ItemKey varchar(20)   '$.key',
        [Text]  nvarchar(300) '$.text'
    ) y
    WHERE y.ItemKey = r.ItemKey
) it
OUTER APPLY (
    SELECT TOP (1)
        act.Id,
        act.Title,
        act.Detail,
        act.Status,
        act.CreatedAt,
        act.DueAt,
        act.DoneAt,
        act.DoneNote,
        act.MachineId
    FROM dbo.CsAction act
    WHERE act.SheetId = r.SheetId
      AND act.SlotKey = r.SlotKey
      AND act.ItemKey = r.ItemKey
    ORDER BY act.Id DESC
) a
LEFT JOIN dbo.Machine m
  ON m.MachineId = COALESCE(a.MachineId, CASE WHEN t.TargetKind = 'Machine' THEN sh.TargetId END)
WHERE r.Status <> 'OK'
  AND (
      sh.WorkDate >= DATEADD(day, -31, CAST(SYSDATETIME() AS date))
      OR a.Status IN ('New', 'Doing')
  );
GO

CREATE OR ALTER VIEW dbo.vw_AgentMoldHistory
AS
SELECT
    m.Code AS MachineCode,
    mo.Code AS MoldCode,
    mo.ProductName,
    mo.Cavity,
    mo.StdCycleSec,
    mc.StartTime,
    nxt.EndTime,
    CAST(ROUND(DATEDIFF(minute, mc.StartTime, ISNULL(nxt.EndTime, SYSDATETIME())) / 60.0, 1) AS decimal(10,1)) AS RunHours,
    mc.ChangeType,
    mc.OverReason,
    mc.OverNote,
    mc.Note
FROM dbo.MoldChange mc
JOIN dbo.Machine m ON m.MachineId = mc.MachineId
LEFT JOIN dbo.Mold mo ON mo.MoldId = mc.MoldId
OUTER APPLY (
    SELECT TOP (1) nx.StartTime AS EndTime
    FROM dbo.MoldChange nx
    WHERE nx.MachineId = mc.MachineId
      AND (nx.StartTime > mc.StartTime OR (nx.StartTime = mc.StartTime AND nx.Id > mc.Id))
    ORDER BY nx.StartTime ASC, nx.Id ASC
) nxt
WHERE mc.StartTime >= DATEADD(day, -180, SYSDATETIME());
GO

CREATE OR ALTER VIEW dbo.vw_AgentItemRunHistory
AS
SELECT
    m.Code AS MachineCode,
    r.ItemCode,
    r.StartTime,
    nxt.EndTime,
    CAST(ROUND(DATEDIFF(minute, r.StartTime, ISNULL(nxt.EndTime, SYSDATETIME())) / 60.0, 1) AS decimal(10,1)) AS RunHours
FROM dbo.MachineItemRun r
JOIN dbo.Machine m ON m.MachineId = r.MachineId
OUTER APPLY (
    SELECT TOP (1) nx.StartTime AS EndTime
    FROM dbo.MachineItemRun nx
    WHERE nx.MachineId = r.MachineId
      AND (nx.StartTime > r.StartTime OR (nx.StartTime = r.StartTime AND nx.Id > r.Id))
    ORDER BY nx.StartTime ASC, nx.Id ASC
) nxt
WHERE r.StartTime >= DATEADD(day, -180, SYSDATETIME());
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.fn_AgentProcessTrend    TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentCheckSheetNg    TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentMoldHistory     TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentItemRunHistory  TO mes_agent_ro;
END;
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.fn_AgentProcessTrend    TO mes_app;
    GRANT SELECT ON dbo.vw_AgentCheckSheetNg    TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMoldHistory     TO mes_app;
    GRANT SELECT ON dbo.vw_AgentItemRunHistory  TO mes_app;
END;
GO
