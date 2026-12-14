USE MES;
GO
SET NOCOUNT ON;
GO

/* ============================================================================
   106_KpiChotHetCaDem.sql
   Cap nhat dbo.usp_SnapshotEquipKpiMonth:
   - Du lieu chot tu dong hang ngay den thoi diem het ca dem ngay hom qua (08:00).
   - 1 thang san xuat tinh tu 08:00 mung 1 den 08:00 mung 1 thang sau (khop 100% OeeShift).
   - Tu dong khoa (IsLocked = 1) khi thang da tron ven qua het ca dem ngay cuoi thang.
   Idempotent.
   ============================================================================ */

CREATE OR ALTER PROCEDURE dbo.usp_SnapshotEquipKpiMonth
    @YearMonth char(7),
    @Lock      bit          = 0,
    @User      nvarchar(60) = N'system',
    @Force     bit          = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @YearMonth NOT LIKE '[0-9][0-9][0-9][0-9]-[0-1][0-9]'
        RAISERROR(N'YearMonth không hợp lệ (định dạng YYYY-MM).', 16, 1);

    DECLARE @Now      datetime2(0) = SYSDATETIME();
    -- Moc chot hang ngay: 08:00 sang hom nay (het ca dem ngay hom qua); neu truoc 08:00 thi lui ve 08:00 hom qua
    DECLARE @CutoffDt datetime2(0) = CASE
        WHEN DATEPART(hour, @Now) >= 8 THEN DATEADD(hour, 8, CAST(CAST(@Now AS date) AS datetime2(0)))
        ELSE DATEADD(hour, 8, CAST(DATEADD(day, -1, CAST(@Now AS date)) AS datetime2(0)))
    END;

    DECLARE @StartDt  datetime2(0) = TRY_CONVERT(datetime2(0), @YearMonth + '-01 08:00:00');
    IF @StartDt IS NULL
        RAISERROR(N'Ngày đầu tháng không hợp lệ.', 16, 1);
    DECLARE @EndDt    datetime2(0) = DATEADD(month, 1, @StartDt);
    DECLARE @ClipEnd  datetime2(0) = CASE
        WHEN @EndDt <= @CutoffDt THEN @EndDt
        WHEN @CutoffDt <= @StartDt THEN @StartDt
        ELSE @CutoffDt
    END;
    DECLARE @StartDate date = CAST(@StartDt AS date);
    DECLARE @EndDate   date = CAST(@ClipEnd AS date);
    DECLARE @AutoLock  bit  = CASE WHEN @Lock = 1 OR @EndDt <= @CutoffDt THEN 1 ELSE 0 END;

    -- Neu thang da khoa va khong Force thi giu nguyen snapshot bat bien
    IF @Force = 0 AND EXISTS (SELECT 1 FROM dbo.EquipKpiMonthly WHERE YearMonth = @YearMonth AND IsLocked = 1)
        RETURN;

    /* 6.1 OEE tu dbo.OeeShift (chi tinh cac ngay da chot het ca dem: ShiftDate < @EndDate) */
    CREATE TABLE #Oee (
        MachineId   int PRIMARY KEY,
        PlannedSec  bigint,
        RunSec      bigint,
        StdRunSec   float,
        TotalParts  bigint,
        RejectParts bigint
    );
    INSERT INTO #Oee (MachineId, PlannedSec, RunSec, StdRunSec, TotalParts, RejectParts)
    SELECT MachineId,
           SUM(CAST(ISNULL(PlannedSec, 0) AS bigint)),
           SUM(CAST(ISNULL(RunSec, 0) AS bigint)),
           SUM(CAST(ISNULL(StdRunSec, 0) AS float)),
           SUM(CAST(ISNULL(TotalParts, 0) AS bigint)),
           SUM(CAST(ISNULL(RejectParts, 0) AS bigint))
    FROM dbo.OeeShift
    WHERE ShiftDate >= @StartDate AND ShiftDate < @EndDate
    GROUP BY MachineId;

    /* 6.2 StatusEvent cat trong khoang [@StartDt, @ClipEnd) */
    CREATE TABLE #SeAgg (
        MachineId       int PRIMARY KEY,
        SeMajorCnt      int,
        SeMajorRepSec   bigint,
        SeMajorWaitSec  bigint,
        SeMajorWaitCnt  int,
        MinorStopCount  int,
        MinorStopSec    bigint,
        PmSec           bigint
    );
    IF @ClipEnd > @StartDt
    BEGIN
        ;WITH SeRaw AS (
            SELECT Id, MachineId, StartTime,
                   LEAD(StartTime) OVER (PARTITION BY MachineId ORDER BY StartTime) AS NextTime,
                   Status, ReasonCode, ReasonL2Json
            FROM dbo.StatusEvent
            WHERE StartTime >= DATEADD(day, -7, @StartDt) AND StartTime < @ClipEnd
        ),
        SeClip AS (
            SELECT r.Id, r.MachineId, r.Status, r.ReasonCode, r.ReasonL2Json,
                   CASE WHEN r.StartTime < @StartDt THEN @StartDt ELSE r.StartTime END AS CStart,
                   CASE WHEN ISNULL(r.NextTime, @ClipEnd) > @ClipEnd THEN @ClipEnd ELSE ISNULL(r.NextTime, @ClipEnd) END AS CEnd
            FROM SeRaw r
            WHERE ISNULL(r.NextTime, @ClipEnd) > @StartDt AND r.StartTime < @ClipEnd
              AND r.Status IN (2, 3)
        ),
        SeDur AS (
            SELECT c.Id, c.MachineId, c.ReasonCode, c.ReasonL2Json,
                   DATEDIFF(second, c.CStart, c.CEnd) AS DurSec,
                   CASE WHEN ISNULL(c.ReasonL2Json, N'') LIKE N'%Chờ linh kiện%' THEN 1 ELSE 0 END AS IsWaitLk,
                   CASE WHEN b.StatusEventId IS NOT NULL THEN 1 ELSE 0 END AS HasBdLog
            FROM SeClip c
            LEFT JOIN (SELECT DISTINCT StatusEventId FROM dbo.EquipBreakdownLog WHERE StatusEventId IS NOT NULL) b
                   ON b.StatusEventId = c.Id
            WHERE c.CEnd > c.CStart
        )
        INSERT INTO #SeAgg (MachineId, SeMajorCnt, SeMajorRepSec, SeMajorWaitSec, SeMajorWaitCnt, MinorStopCount, MinorStopSec, PmSec)
        SELECT MachineId,
               SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND HasBdLog = 0 THEN 1 ELSE 0 END),
               SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND IsWaitLk = 0 AND HasBdLog = 0 THEN CAST(DurSec AS bigint) ELSE 0 END),
               SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND IsWaitLk = 1 AND HasBdLog = 0 THEN CAST(DurSec AS bigint) ELSE 0 END),
               SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND IsWaitLk = 1 AND HasBdLog = 0 THEN 1 ELSE 0 END),
               SUM(CASE WHEN ReasonCode = 'DUNGNGAN' OR (ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec <= 3600)
                        THEN 1 ELSE 0 END),
               SUM(CASE WHEN ReasonCode = 'DUNGNGAN' OR (ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec <= 3600)
                        THEN CAST(DurSec AS bigint) ELSE 0 END),
               SUM(CASE WHEN ReasonCode = 'BAOTRI' THEN CAST(DurSec AS bigint) ELSE 0 END)
        FROM SeDur
        GROUP BY MachineId;
    END

    /* 6.3 Nhat ky Hong hoc & Linh kien (dbo.EquipBreakdownLog) - cat theo [@StartDt, @ClipEnd) */
    CREATE TABLE #BdAgg (
        MachineId       int PRIMARY KEY,
        MajorCnt        int,
        RepairActionCnt int,
        RepairSec       bigint,
        WaitSec         bigint,
        WaitCnt         int,
        PartsCostVnd    bigint
    );
    IF @ClipEnd > @StartDt
    BEGIN
        ;WITH BdClip AS (
            SELECT b.BreakdownId, b.MachineId, b.EventKind, b.StartTime,
                   CASE WHEN b.StartTime >= @StartDt AND b.StartTime < @ClipEnd THEN 1 ELSE 0 END AS StartedInMonth,
                   CASE
                       WHEN b.WaitHoursOverride IS NOT NULL THEN
                           CASE WHEN b.StartTime >= @StartDt AND b.StartTime < @ClipEnd THEN CAST(ROUND(b.WaitHoursOverride * 3600.0, 0) AS bigint) ELSE 0 END
                       WHEN b.WaitPartsStart IS NOT NULL THEN
                           CASE
                               WHEN ISNULL(b.WaitPartsEnd, ISNULL(b.FixedAt, @ClipEnd)) > @StartDt AND b.WaitPartsStart < @ClipEnd
                               THEN CAST(DATEDIFF(second,
                                    CASE WHEN b.WaitPartsStart < @StartDt THEN @StartDt ELSE b.WaitPartsStart END,
                                    CASE WHEN ISNULL(b.WaitPartsEnd, ISNULL(b.FixedAt, @ClipEnd)) > @ClipEnd THEN @ClipEnd ELSE ISNULL(b.WaitPartsEnd, ISNULL(b.FixedAt, @ClipEnd)) END
                               ) AS bigint)
                               ELSE 0
                           END
                       ELSE 0
                   END AS WaitSecM,
                   CASE
                       WHEN ISNULL(b.FixedAt, @ClipEnd) > @StartDt AND b.StartTime < @ClipEnd
                       THEN CAST(DATEDIFF(second,
                            CASE WHEN b.StartTime < @StartDt THEN @StartDt ELSE b.StartTime END,
                            CASE WHEN ISNULL(b.FixedAt, @ClipEnd) > @ClipEnd THEN @ClipEnd ELSE ISNULL(b.FixedAt, @ClipEnd) END
                       ) AS bigint)
                       ELSE 0
                   END AS TotalSecM,
                   b.RepairHoursOverride,
                   b.PartsCostVnd
            FROM dbo.EquipBreakdownLog b
            WHERE b.StartTime < @ClipEnd AND ISNULL(b.FixedAt, @ClipEnd) > @StartDt
        ),
        BdCalc AS (
            SELECT MachineId, EventKind, StartedInMonth, WaitSecM,
                   CASE
                       WHEN RepairHoursOverride IS NOT NULL THEN
                           CASE WHEN StartedInMonth = 1 THEN CAST(ROUND(RepairHoursOverride * 3600.0, 0) AS bigint) ELSE 0 END
                       ELSE CASE WHEN TotalSecM > WaitSecM THEN TotalSecM - WaitSecM ELSE 0 END
                   END AS RepSecM,
                   CASE WHEN StartedInMonth = 1 THEN PartsCostVnd ELSE 0 END AS CostM
            FROM BdClip
        )
        INSERT INTO #BdAgg (MachineId, MajorCnt, RepairActionCnt, RepairSec, WaitSec, WaitCnt, PartsCostVnd)
        SELECT MachineId,
               SUM(CASE WHEN EventKind = 'MAJOR' AND StartedInMonth = 1 THEN 1 ELSE 0 END),
               SUM(CASE WHEN StartedInMonth = 1 THEN 1 ELSE 0 END),
               SUM(RepSecM),
               SUM(WaitSecM),
               SUM(CASE WHEN WaitSecM > 0 THEN 1 ELSE 0 END),
               SUM(CostM)
        FROM BdCalc
        GROUP BY MachineId;
    END

    /* 6.4 Ty le ket noi MES thuc te tu dbo.CommStat */
    CREATE TABLE #Comm (
        MachineId    int PRIMARY KEY,
        MesOnlinePct decimal(6,2)
    );
    IF @ClipEnd > @StartDt AND OBJECT_ID(N'dbo.CommStat', N'U') IS NOT NULL
    BEGIN
        INSERT INTO #Comm (MachineId, MesOnlinePct)
        SELECT MachineId,
               CAST(CASE WHEN COUNT(*) > 0 THEN SUM(CASE WHEN Polls > Fails THEN 1.0 ELSE 0.0 END) * 100.0 / COUNT(*) ELSE 0 END AS decimal(6,2))
        FROM dbo.CommStat
        WHERE [At] >= @StartDt AND [At] < @ClipEnd
        GROUP BY MachineId;
    END

    /* 6.5 MERGE vao dbo.EquipKpiMonthly */
    ;WITH Src AS (
        SELECT m.MachineId,
               ISNULL(o.PlannedSec, 0) AS PlannedSec,
               ISNULL(o.RunSec, 0) AS RunSec,
               ISNULL(o.StdRunSec, 0) AS StdRunSec,
               ISNULL(o.TotalParts, 0) AS TotalParts,
               ISNULL(o.RejectParts, 0) AS RejectParts,
               ISNULL(b.MajorCnt, 0) + ISNULL(s.SeMajorCnt, 0) AS BreakdownCount,
               ISNULL(b.RepairActionCnt, 0) + ISNULL(s.SeMajorCnt, 0) AS RepairActionCount,
               ISNULL(b.RepairSec, 0) + ISNULL(s.SeMajorRepSec, 0) AS RepairSec,
               ISNULL(b.WaitSec, 0) + ISNULL(s.SeMajorWaitSec, 0) AS WaitPartsSec,
               ISNULL(b.WaitCnt, 0) + ISNULL(s.SeMajorWaitCnt, 0) AS WaitPartsEventCount,
               ISNULL(s.MinorStopCount, 0) AS MinorStopCount,
               ISNULL(s.MinorStopSec, 0) AS MinorStopSec,
               ISNULL(s.PmSec, 0) AS PmSec,
               ISNULL(b.PartsCostVnd, 0) AS PartsCostVnd,
               c.MesOnlinePct
        FROM dbo.Machine m
        LEFT JOIN #Oee   o ON o.MachineId = m.MachineId
        LEFT JOIN #SeAgg s ON s.MachineId = m.MachineId
        LEFT JOIN #BdAgg b ON b.MachineId = m.MachineId
        LEFT JOIN #Comm  c ON c.MachineId = m.MachineId
        WHERE m.Enabled = 1
    )
    MERGE dbo.EquipKpiMonthly AS tgt
    USING Src AS src
       ON tgt.YearMonth = @YearMonth AND tgt.MachineId = src.MachineId
    WHEN MATCHED THEN
        UPDATE SET
            tgt.PlannedSec          = src.PlannedSec,
            tgt.RunSec              = src.RunSec,
            tgt.StdRunSec           = src.StdRunSec,
            tgt.TotalParts          = src.TotalParts,
            tgt.RejectParts         = src.RejectParts,
            tgt.BreakdownCount      = src.BreakdownCount,
            tgt.RepairActionCount   = src.RepairActionCount,
            tgt.RepairSec           = src.RepairSec,
            tgt.WaitPartsSec        = src.WaitPartsSec,
            tgt.WaitPartsEventCount = src.WaitPartsEventCount,
            tgt.MinorStopCount      = src.MinorStopCount,
            tgt.MinorStopSec        = src.MinorStopSec,
            tgt.PmSec               = src.PmSec,
            tgt.PartsCostVnd        = src.PartsCostVnd,
            tgt.MesOnlinePct        = src.MesOnlinePct,
            tgt.IsLocked            = CASE WHEN @AutoLock = 1 THEN 1 ELSE 0 END,
            tgt.LockedAt            = CASE WHEN @AutoLock = 1 THEN ISNULL(tgt.LockedAt, @Now) ELSE NULL END,
            tgt.LockedBy            = CASE WHEN @AutoLock = 1 THEN ISNULL(tgt.LockedBy, @User) ELSE NULL END,
            tgt.UpdatedAt           = @Now
    WHEN NOT MATCHED THEN
        INSERT (YearMonth, MachineId, PlannedSec, RunSec, StdRunSec, TotalParts, RejectParts,
                BreakdownCount, RepairActionCount, RepairSec, WaitPartsSec, WaitPartsEventCount,
                MinorStopCount, MinorStopSec, PmSec, PartsCostVnd, MesOnlinePct, IsLocked, LockedAt, LockedBy, UpdatedAt)
        VALUES (@YearMonth, src.MachineId, src.PlannedSec, src.RunSec, src.StdRunSec, src.TotalParts, src.RejectParts,
                src.BreakdownCount, src.RepairActionCount, src.RepairSec, src.WaitPartsSec, src.WaitPartsEventCount,
                src.MinorStopCount, src.MinorStopSec, src.PmSec, src.PartsCostVnd, src.MesOnlinePct,
                @AutoLock, CASE WHEN @AutoLock = 1 THEN @Now ELSE NULL END, CASE WHEN @AutoLock = 1 THEN @User ELSE NULL END, @Now);
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT EXECUTE ON dbo.usp_SnapshotEquipKpiMonth TO mes_app;
GO
