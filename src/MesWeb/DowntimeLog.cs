using System;
using System.Collections.Generic;

namespace MesWeb
{
    /// <summary>Ghi và truy vấn nhật ký gán lý do dừng máy (dbo.DowntimeReasonLog).</summary>
    internal static class DowntimeLog
    {
        static bool? _has;
        static bool? _hasDetail;

        internal static bool HasDetailCols()
        {
            if (_hasDetail == true) return true;
            try
            {
                object o = Sql.Scalar("SELECT COL_LENGTH(N'dbo.DowntimeReasonLog', N'WorkflowStatus')");
                _hasDetail = o != null && o != DBNull.Value;
                return _hasDetail == true;
            }
            catch { return false; }
        }

        internal static bool Installed()
        {
            if (_has.HasValue) return _has.Value;
            try
            {
                object o = Sql.Scalar("SELECT OBJECT_ID(N'dbo.DowntimeReasonLog', N'U')");
                bool ok = o != null && o != DBNull.Value;
                _has = ok;
                return ok;
            }
            catch
            {
                return false;
            }
        }

        internal static void Write(string idsCsv, string newReason, string note, string user, string source, bool onlyEmpty)
        {
            try { WriteTx(SqlTx.None, idsCsv, newReason, note, user, source, onlyEmpty); }
            catch (Exception ex)
            {
                Program.Log("Nhật ký lý do dừng: " + ex.Message);
            }
        }

        /// <summary>03/12/2026 (D3.4): ghi nhật ký trong giao dịch của người gọi – lỗi KHÔNG bị nuốt (để ROLLBACK cùng lần cập nhật StatusEvent).</summary>
        internal static void WriteTx(SqlTx tx, string idsCsv, string newReason, string note, string user, string source, bool onlyEmpty,
            string reasonL2Json = null, string workflowStatus = null)
        {
            {
                if (string.IsNullOrWhiteSpace(idsCsv) || string.IsNullOrWhiteSpace(newReason)) return;
                if (!Installed()) return;

                string cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
                if (cleanNote != null && cleanNote.Length > 400) cleanNote = cleanNote.Substring(0, 400);

                string cleanUser = string.IsNullOrWhiteSpace(user) ? "unknown" : user.Trim();
                if (cleanUser.Length > 100) cleanUser = cleanUser.Substring(0, 100);

                string cleanSource = source == "auto" ? "auto" : "manual";
                string extraFilter = onlyEmpty ? "AND e.ReasonCode IS NULL" : "";
                bool withDetail = HasDetailCols();
                string detailCols = withDetail ? ", ReasonL2Json, WorkflowStatus" : "";
                string detailVals = withDetail ? ", @rl2, @wf" : "";
                string sameDetail = withDetail
                    ? " AND ISNULL(a.SingleL2, N'') = ISNULL(@rl2, N'') AND ISNULL(a.SingleWf, '') = ISNULL(@wf, '')"
                    : "";
                string evDetail = withDetail ? ", e.ReasonL2Json, e.WorkflowStatus" : "";
                string aggDetail = withDetail
                    ? ", CASE WHEN COUNT(DISTINCT ISNULL(ReasonL2Json, N'')) = 1 THEN MAX(ReasonL2Json) ELSE NULL END AS SingleL2, " +
                      "CASE WHEN COUNT(DISTINCT ISNULL(WorkflowStatus, '')) = 1 THEN MAX(WorkflowStatus) ELSE NULL END AS SingleWf"
                    : "";

                string sql = @"
;WITH Ids AS (
    SELECT DISTINCT TRY_CAST(value AS bigint) AS Id
    FROM STRING_SPLIT(@ids, ',')
    WHERE TRY_CAST(value AS bigint) IS NOT NULL
),
Ev AS (
    SELECT e.MachineId, e.StartTime, nx.StartTime AS NextTime, e.ReasonCode, e.Note" + evDetail + @"
    FROM dbo.StatusEvent e
    JOIN Ids i ON i.Id = e.Id
    OUTER APPLY (
        SELECT TOP 1 n.StartTime
        FROM dbo.StatusEvent n
        WHERE n.MachineId = e.MachineId AND n.StartTime > e.StartTime
        ORDER BY n.StartTime ASC
    ) nx
    WHERE e.Status IN (0, 2, 3)
      " + extraFilter + @"
),
Agg AS (
    SELECT
        MachineId,
        MIN(StartTime) AS StartTime,
        CASE WHEN COUNT(*) > COUNT(NextTime) THEN NULL ELSE MAX(NextTime) END AS EndTime,
        SUM(CAST(DATEDIFF(second, StartTime, ISNULL(NextTime, SYSDATETIME())) AS bigint)) AS StopSec,
        COUNT(*) AS Events,
        CASE WHEN COUNT(DISTINCT ISNULL(ReasonCode, '')) > 1 THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS OldMixed,
        CASE WHEN COUNT(DISTINCT ISNULL(Note, N'')) = 1 THEN MAX(Note) ELSE NULL END AS SingleNote,
        COUNT(DISTINCT ISNULL(Note, N'')) AS DistinctNotes" + aggDetail + @"
    FROM Ev
    GROUP BY MachineId
),
TopR AS (
    SELECT MachineId, ReasonCode,
           ROW_NUMBER() OVER (PARTITION BY MachineId ORDER BY COUNT(*) DESC, MAX(StartTime) DESC) AS rn
    FROM Ev
    WHERE ReasonCode IS NOT NULL
    GROUP BY MachineId, ReasonCode
)
INSERT INTO dbo.DowntimeReasonLog
    (UserName, Source, MachineId, StartTime, EndTime, StopSec, Events, OldReason, OldMixed, NewReason, Note" + detailCols + @")
SELECT
    @user,
    @src,
    a.MachineId,
    CAST(a.StartTime AS datetime2(0)),
    CAST(a.EndTime AS datetime2(0)),
    CAST(CASE WHEN a.StopSec > 2147483647 THEN 2147483647 WHEN a.StopSec < 0 THEN 0 ELSE a.StopSec END AS int),
    a.Events,
    tr.ReasonCode,
    a.OldMixed,
    @newReason,
    @note" + detailVals + @"
FROM Agg a
LEFT JOIN TopR tr ON tr.MachineId = a.MachineId AND tr.rn = 1
WHERE NOT (
    ISNULL(tr.ReasonCode, '') = @newReason
    AND a.OldMixed = 0
    AND a.DistinctNotes = 1
    AND ISNULL(a.SingleNote, N'') = ISNULL(@note, N'')" + sameDetail + @"
);";

                if (withDetail)
                {
                    tx.Exec(sql,
                        "@ids", idsCsv,
                        "@user", cleanUser,
                        "@src", cleanSource,
                        "@newReason", newReason.Trim(),
                        "@note", cleanNote,
                        "@rl2", reasonL2Json,
                        "@wf", workflowStatus);
                }
                else
                {
                    tx.Exec(sql,
                        "@ids", idsCsv,
                        "@user", cleanUser,
                        "@src", cleanSource,
                        "@newReason", newReason.Trim(),
                        "@note", cleanNote);
                }
            }
        }

        internal static object Query(Ctx c)
        {
            if (!Installed()) return new List<Dictionary<string, object>>();

            DateTime toDate = c.QDate("to", DateTime.Today).Date;
            DateTime fromDate = c.QDate("from", toDate.AddDays(-7)).Date;
            if (fromDate > toDate)
            {
                DateTime tmp = fromDate;
                fromDate = toDate;
                toDate = tmp;
            }
            if ((toDate - fromDate).TotalDays > 93) fromDate = toDate.AddDays(-93);
            DateTime toExcl = toDate.AddDays(1);

            string src = c.Q("source", "");
            if (src != "manual" && src != "auto") src = "";

            string mStr = c.Q("machine", "");
            int mVal;
            int? machineId = int.TryParse(mStr, out mVal) && mVal > 0 ? (int?)mVal : null;

            return Sql.Query(@"
SELECT TOP (5000)
    l.Id,
    l.Ts,
    l.UserName,
    l.Source,
    m.Code AS MachineCode,
    l.StartTime,
    l.EndTime,
    CAST(l.StopSec / 60.0 AS decimal(10, 1)) AS StopMinutes,
    l.Events,
    l.OldReason,
    r1.Name AS OldReasonName,
    l.OldMixed,
    l.NewReason,
    r2.Name AS NewReasonName,
    l.Note
FROM dbo.DowntimeReasonLog l
JOIN dbo.Machine m ON m.MachineId = l.MachineId
LEFT JOIN dbo.StopReason r1 ON r1.Code = l.OldReason
LEFT JOIN dbo.StopReason r2 ON r2.Code = l.NewReason
WHERE l.Ts >= @from AND l.Ts < @to
  AND (@m IS NULL OR l.MachineId = @m)
  AND (@src = '' OR l.Source = @src)
ORDER BY l.Ts DESC, l.Id DESC",
                "@from", fromDate,
                "@to", toExcl,
                "@m", machineId.HasValue ? (object)machineId.Value : null,
                "@src", src);
        }
    }
}
