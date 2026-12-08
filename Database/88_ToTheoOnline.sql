-- ============================================================================
-- 88_ToTheoOnline.sql
-- Ghi nhận tổ đang làm ca dựa trên số nhân viên của từng tổ đang online web MES
-- Ưu tiên tổ nhận từ online (khi bật crewOnlineAuto và đạt ngưỡng), nếu chưa đủ thì theo Lịch chuyển ca.
-- Idempotent: chạy lại nhiều lần không lỗi.
-- ============================================================================
USE MES;
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.ShiftCrewOnline', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ShiftCrewOnline (
        ShiftDate   date         NOT NULL,
        ShiftId     int          NOT NULL,
        CrewCode    varchar(10)  NOT NULL CONSTRAINT FK_ShiftCrewOnline_Crew REFERENCES dbo.Crew(Code),
        Samples     int          NOT NULL CONSTRAINT DF_ShiftCrewOnline_Samples DEFAULT (0),
        UserSamples int          NOT NULL CONSTRAINT DF_ShiftCrewOnline_UserSamples DEFAULT (0),
        PeakUsers   int          NOT NULL CONSTRAINT DF_ShiftCrewOnline_PeakUsers DEFAULT (0),
        FirstAt     datetime2(0) NOT NULL CONSTRAINT DF_ShiftCrewOnline_FirstAt DEFAULT (SYSDATETIME()),
        LastAt      datetime2(0) NOT NULL CONSTRAINT DF_ShiftCrewOnline_LastAt DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_ShiftCrewOnline PRIMARY KEY (ShiftDate, ShiftId, CrewCode)
    );
END
GO

CREATE OR ALTER FUNCTION dbo.fn_CrewOfShift(@ShiftDate date, @ShiftId int)
RETURNS TABLE
AS
RETURN
(
    SELECT
        COALESCE(calc.OnlineCrew, calc.SchedCrew) AS CrewCode,
        CAST(CASE WHEN calc.OnlineCrew IS NOT NULL THEN 'online' ELSE 'lich' END AS varchar(10)) AS CrewSource
    FROM dbo.Shift s
    CROSS APPLY (
        SELECT
            ISNULL(TRY_CAST((
                SELECT TOP (1) CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.crewRotateDays') END
                FROM dbo.WebSetting WHERE Name = N'System'
            ) AS int), 14) AS N,
            CASE WHEN LOWER(LTRIM(RTRIM((
                SELECT TOP (1) CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.crewOnlineAuto') END
                FROM dbo.WebSetting WHERE Name = N'System'
            )))) IN (N'false', N'0') THEN 0 ELSE 1 END AS AutoOn,
            ISNULL(TRY_CAST((
                SELECT TOP (1) CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.crewOnlineMinUsers') END
                FROM dbo.WebSetting WHERE Name = N'System'
            ) AS int), 2) AS MinUsers
    ) cfg
    OUTER APPLY (
        SELECT TOP (1) cr.FromDate, cr.DayCrew, cr.NightCrew
        FROM dbo.CrewRoster cr
        WHERE cr.FromDate <= @ShiftDate
        ORDER BY cr.FromDate DESC
    ) r
    OUTER APPLY (
        SELECT TOP (1) o.CrewCode, o.UserSamples
        FROM dbo.ShiftCrewOnline o
        WHERE o.ShiftDate = @ShiftDate
          AND o.ShiftId = @ShiftId
          AND o.PeakUsers >= cfg.MinUsers
        ORDER BY o.UserSamples DESC, o.Samples DESC, o.LastAt DESC
    ) onl
    CROSS APPLY (
        SELECT
            CASE
                WHEN r.FromDate IS NULL THEN NULL
                WHEN (CASE WHEN s.EndTime > s.StartTime THEN 1 ELSE 0 END)
                     <> (CASE WHEN cfg.N > 0
                                   AND NOT EXISTS (SELECT 1 FROM dbo.CrewRoster nx WHERE nx.FromDate > r.FromDate)
                              THEN (DATEDIFF(day, r.FromDate, @ShiftDate) / cfg.N) % 2
                              ELSE 0 END)
                THEN r.DayCrew
                ELSE r.NightCrew
            END AS SchedCrew,
            CASE
                WHEN cfg.AutoOn = 1
                 AND onl.CrewCode IS NOT NULL
                 AND NOT EXISTS (
                     SELECT 1
                     FROM dbo.ShiftCrewOnline o2
                     WHERE o2.ShiftDate = @ShiftDate
                       AND o2.ShiftId = @ShiftId
                       AND o2.PeakUsers >= cfg.MinUsers
                       AND o2.CrewCode <> onl.CrewCode
                       AND o2.UserSamples = onl.UserSamples
                 )
                THEN onl.CrewCode
                ELSE NULL
            END AS OnlineCrew
    ) calc
    WHERE s.ShiftId = @ShiftId
      AND (calc.OnlineCrew IS NOT NULL OR calc.SchedCrew IS NOT NULL)
);
GO

CREATE OR ALTER VIEW dbo.vw_OeeShiftCrew
AS
SELECT o.*, fn.CrewCode, c.Name AS CrewName, fn.CrewSource
FROM dbo.vw_OeeShift o
OUTER APPLY dbo.fn_CrewOfShift(o.ShiftDate, o.ShiftId) fn
LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode;
GO

CREATE OR ALTER FUNCTION dbo.fn_ShiftOfTime(@Ts datetime2(3))
RETURNS TABLE
AS
RETURN
(
    SELECT TOP (1)
        DATEADD(day, o.OffDays, CAST(@Ts AS date)) AS ShiftDate,
        s.ShiftId
    FROM (VALUES (0), (-1)) AS o(OffDays)
    CROSS JOIN dbo.Shift s
    CROSS APPLY (
        SELECT DATEADD(second, DATEDIFF(second, CAST('00:00:00' AS time(0)), s.StartTime),
                       CAST(DATEADD(day, o.OffDays, CAST(@Ts AS date)) AS datetime2(0))) AS ShiftStart
    ) x
    WHERE s.Active = 1
      AND x.ShiftStart <= @Ts
    ORDER BY x.ShiftStart DESC
);
GO
-- Kiểm thử dbo.fn_ShiftOfTime:
-- SELECT * FROM dbo.fn_ShiftOfTime('2026-12-08 08:30:00'); -- 08:30 -> ca ngày cùng ngày (2026-12-08)
-- SELECT * FROM dbo.fn_ShiftOfTime('2026-12-08 02:00:00'); -- 02:00 -> ca đêm ngày hôm trước (2026-12-07)

IF DATABASE_PRINCIPAL_ID('mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ShiftCrewOnline TO mes_app;
    GRANT SELECT ON OBJECT::dbo.fn_CrewOfShift TO mes_app;
    GRANT SELECT ON OBJECT::dbo.fn_ShiftOfTime TO mes_app;
    GRANT SELECT ON dbo.vw_OeeShiftCrew TO mes_app;
END
IF DATABASE_PRINCIPAL_ID('mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.ShiftCrewOnline TO mes_grafana;
    GRANT SELECT ON OBJECT::dbo.fn_CrewOfShift TO mes_grafana;
    GRANT SELECT ON OBJECT::dbo.fn_ShiftOfTime TO mes_grafana;
    GRANT SELECT ON dbo.vw_OeeShiftCrew TO mes_grafana;
END
GO
