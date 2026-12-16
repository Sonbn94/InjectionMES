-- ============================================================================
-- 116_AgentXuHuongKhiCoShot.sql (16/12/2026)
-- Hàm dbo.fn_AgentProcessTrendRun: mở rộng fn_AgentProcessTrend chỉ tính
-- thông số khi máy đang ra shot (tách lượt chạy theo @GapMin phút nghỉ,
-- bỏ @SkipShots shot đầu sau khi chạy lại và chỉ lấy Sample nằm trong RunSpan).
-- Giữ nguyên dbo.fn_AgentProcessTrend cũ. Idempotent, UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.fn_AgentProcessTrendRun', N'IF') IS NOT NULL
    DROP FUNCTION dbo.fn_AgentProcessTrendRun;
GO

CREATE OR ALTER FUNCTION dbo.fn_AgentProcessTrendRun
(
    @MachineCode nvarchar(30),
    @Hours       int,
    @GapMin      int,
    @SkipShots   int
)
RETURNS @out TABLE
(
    MachineCode nvarchar(30),
    Source      varchar(10),
    ParamName   nvarchar(100),
    Label       nvarchar(200),
    N           int,
    AvgAll      float,
    MinV        float,
    MaxV        float,
    StdevV      float,
    AvgBase     float,
    AvgLast30m  float,
    LastValue   float,
    DriftPct    float
)
AS
BEGIN
    DECLARE @Now          datetime2(3) = SYSDATETIME();
    DECLARE @Hrs          int = CASE WHEN @Hours IS NULL THEN 4 WHEN @Hours < 1 THEN 1 WHEN @Hours > 24 THEN 24 ELSE @Hours END;
    DECLARE @Gap          int = CASE WHEN @GapMin IS NULL THEN 5 WHEN @GapMin < 2 THEN 2 WHEN @GapMin > 60 THEN 60 ELSE @GapMin END;
    DECLARE @Skip         int = CASE WHEN @SkipShots IS NULL THEN 5 WHEN @SkipShots < 0 THEN 0 WHEN @SkipShots > 50 THEN 50 ELSE @SkipShots END;
    DECLARE @Cut          datetime2(3) = DATEADD(minute, -30, @Now);
    DECLARE @WinStart     datetime2(3) = DATEADD(hour, -@Hrs, @Now);
    DECLARE @ShotWinStart datetime2(3) = DATEADD(hour, -(@Hrs + 1), @Now);
    DECLARE @Mid          int,
            @MCode        nvarchar(30);

    SELECT @Mid = m.MachineId, @MCode = m.Code
    FROM dbo.Machine m
    WHERE m.Code = @MachineCode;

    IF @Mid IS NULL
        RETURN;

    DECLARE @shot TABLE
    (
        Ts    datetime2(3) NOT NULL,
        Id    bigint       NOT NULL,
        RunNo int          NOT NULL,
        Pos   int          NOT NULL,
        PRIMARY KEY (Ts, Id)
    );

    WITH ShotSeq AS (
        SELECT
            sh.Id,
            sh.Ts,
            LAG(sh.Ts) OVER (ORDER BY sh.Ts, sh.Id) AS PrevTs
        FROM dbo.Shot sh
        WHERE sh.MachineId = @Mid
          AND sh.Ts >= @ShotWinStart
          AND ISNULL(sh.ShotDelta, 1) > 0
    ),
    ShotRun AS (
        SELECT
            s.Id,
            s.Ts,
            SUM(CASE
                WHEN s.PrevTs IS NULL OR DATEDIFF(second, s.PrevTs, s.Ts) > @Gap * 60 THEN 1
                ELSE 0
            END) OVER (ORDER BY s.Ts, s.Id ROWS UNBOUNDED PRECEDING) AS RunNo
        FROM ShotSeq s
    )
    INSERT INTO @shot (Ts, Id, RunNo, Pos)
    SELECT
        sr.Ts,
        sr.Id,
        sr.RunNo,
        ROW_NUMBER() OVER (PARTITION BY sr.RunNo ORDER BY sr.Ts, sr.Id) AS Pos
    FROM ShotRun sr;

    DECLARE @run TABLE
    (
        RunFrom datetime2(3) NOT NULL,
        RunTo   datetime2(3) NOT NULL
    );

    INSERT INTO @run (RunFrom, RunTo)
    SELECT MIN(sp.Ts), MAX(sp.Ts)
    FROM @shot sp
    WHERE sp.Pos > @Skip
    GROUP BY sp.RunNo;

    DECLARE @pts TABLE
    (
        Source    varchar(10)   NOT NULL,
        ParamName nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL,
        Ts        datetime2(3)  NOT NULL,
        TieId     bigint        NOT NULL,
        Val       float         NOT NULL
    );

    INSERT INTO @pts (Source, ParamName, Ts, TieId, Val)
    SELECT
        'SHOT',
        CAST(j.[key] AS nvarchar(100)),
        sh.Ts,
        sh.Id,
        TRY_CAST(j.[value] AS float)
    FROM @shot sp
    JOIN dbo.Shot sh
      ON sh.MachineId = @Mid
     AND sh.Ts = sp.Ts
     AND sh.Id = sp.Id
    CROSS APPLY OPENJSON(CASE WHEN sh.Params IS NOT NULL AND ISJSON(sh.Params) = 1 THEN sh.Params END) j
    WHERE sp.Pos > @Skip
      AND sp.Ts >= @WinStart
      AND sh.Ts >= @WinStart
      AND j.[key] NOT LIKE N'%Count%'
      AND j.[key] NOT IN (N'ShotCount')
      AND TRY_CAST(j.[value] AS float) IS NOT NULL;

    IF EXISTS (SELECT 1 FROM @run)
    BEGIN
        INSERT INTO @pts (Source, ParamName, Ts, TieId, Val)
        SELECT
            'SAMPLE',
            CAST(j.[key] AS nvarchar(100)),
            CAST(s.Ts AS datetime2(3)),
            CAST(0 AS bigint),
            TRY_CAST(j.[value] AS float)
        FROM dbo.Sample s
        CROSS APPLY OPENJSON(CASE WHEN ISJSON(s.Params) = 1 THEN s.Params END) j
        WHERE s.MachineId = @Mid
          AND s.Ts >= @WinStart
          AND EXISTS (SELECT 1 FROM @run r WHERE s.Ts BETWEEN r.RunFrom AND r.RunTo)
          AND j.[key] NOT LIKE N'%Count%'
          AND j.[key] NOT IN (N'ShotCount')
          AND TRY_CAST(j.[value] AS float) IS NOT NULL
          AND NOT EXISTS (
              SELECT 1
              FROM @pts p
              WHERE p.Source = 'SHOT'
                AND p.ParamName = CAST(j.[key] AS nvarchar(100)) COLLATE DATABASE_DEFAULT
          );
    END;

    IF NOT EXISTS (SELECT 1 FROM @pts)
        RETURN;

    WITH RankedPts AS (
        SELECT
            Source,
            ParamName,
            Ts,
            Val,
            ROW_NUMBER() OVER (PARTITION BY Source, ParamName ORDER BY Ts DESC, TieId DESC) AS rn_desc
        FROM @pts
    ),
    Agg AS (
        SELECT
            Source,
            ParamName,
            COUNT(*) AS N,
            AVG(Val) AS RawAvgAll,
            MIN(Val) AS RawMinV,
            MAX(Val) AS RawMaxV,
            STDEV(Val) AS RawStdevV,
            -- nền < 15 số đo (máy vừa chạy lại) → NULL: chưa đủ để so, không kết luận trôi
            CASE WHEN COUNT(CASE WHEN Ts < @Cut THEN 1 END) >= 15
                 THEN AVG(CASE WHEN Ts < @Cut THEN Val END) END AS RawAvgBase,
            AVG(CASE WHEN Ts >= @Cut THEN Val END) AS RawAvgLast30m,
            MAX(CASE WHEN rn_desc = 1 THEN Val END) AS RawLastValue
        FROM RankedPts
        GROUP BY Source, ParamName
    )
    INSERT INTO @out
    (
        MachineCode, Source, ParamName, Label, N,
        AvgAll, MinV, MaxV, StdevV, AvgBase, AvgLast30m, LastValue, DriftPct
    )
    SELECT
        @MCode,
        a.Source,
        a.ParamName,
        pl.Label,
        a.N,
        ROUND(a.RawAvgAll, 3),
        ROUND(a.RawMinV, 3),
        ROUND(a.RawMaxV, 3),
        ROUND(a.RawStdevV, 3),
        ROUND(a.RawAvgBase, 3),
        ROUND(a.RawAvgLast30m, 3),
        ROUND(a.RawLastValue, 3),
        ROUND((a.RawAvgLast30m - a.RawAvgBase) * 100.0 / NULLIF(ABS(a.RawAvgBase), 0), 2)
    FROM Agg a
    LEFT JOIN dbo.ParamLabel pl ON pl.ParamName = a.ParamName COLLATE DATABASE_DEFAULT;

    RETURN;
END;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.fn_AgentProcessTrendRun TO mes_agent_ro;
END;
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.fn_AgentProcessTrendRun TO mes_app;
END;
GO
