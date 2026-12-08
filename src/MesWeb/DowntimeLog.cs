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
        /// <summary>Xóa các dòng nhật ký cũ của cùng lần dừng (khi Sửa thay thế hoặc Xóa lý do đã gán).</summary>
        internal static void DeleteForEventsTx(SqlTx tx, string idsCsv, long logId = 0)
        {
            if (!Installed()) return;
            if (logId > 0)
                tx.Exec("DELETE FROM dbo.DowntimeReasonLog WHERE Id = @id", "@id", logId);
            if (string.IsNullOrWhiteSpace(idsCsv)) return;
            tx.Exec(@"
;WITH Ids AS (
    SELECT DISTINCT TRY_CAST(value AS bigint) AS Id
    FROM STRING_SPLIT(@ids, ',')
    WHERE TRY_CAST(value AS bigint) IS NOT NULL
),
Span AS (
    SELECT
        e.MachineId,
        CAST(MIN(e.StartTime) AS datetime2(0)) AS MinStart,
        CASE WHEN COUNT(*) > COUNT(nx.StartTime) THEN NULL ELSE CAST(MAX(nx.StartTime) AS datetime2(0)) END AS MaxEnd
    FROM dbo.StatusEvent e
    JOIN Ids i ON i.Id = e.Id
    OUTER APPLY (
        SELECT TOP 1 n.StartTime
        FROM dbo.StatusEvent n
        WHERE n.MachineId = e.MachineId AND n.StartTime > e.StartTime
        ORDER BY n.StartTime ASC
    ) nx
    WHERE e.Status IN (0, 2, 3)
    GROUP BY e.MachineId
)
DELETE l
FROM dbo.DowntimeReasonLog l
JOIN Span s ON s.MachineId = l.MachineId
WHERE l.StartTime >= s.MinStart
  AND (s.MaxEnd IS NULL OR l.StartTime < s.MaxEnd OR (s.MaxEnd <= s.MinStart AND l.StartTime = s.MinStart));",
                "@ids", idsCsv);
        }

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

        /// <summary>Truy ngược danh sách StatusEvent.Id thuộc 1 dòng nhật ký DowntimeReasonLog (theo MachineId + khoảng StartTime..EndTime).</summary>
        internal static List<long> ResolveEventIds(long logId, out string machineCode)
        {
            machineCode = "";
            if (!Installed() || logId <= 0) throw new ApiException(404, "Không tìm thấy dòng lịch sử lý do dừng.");
            var dt = Sql.Query(
                "SELECT TOP (1) l.MachineId, m.Code AS MachineCode, l.StartTime, l.EndTime " +
                "FROM dbo.DowntimeReasonLog l JOIN dbo.Machine m ON m.MachineId = l.MachineId WHERE l.Id = @id",
                "@id", logId);
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy dòng lịch sử lý do dừng (#" + logId + ").");
            var r = dt.Rows[0];
            int machineId = Convert.ToInt32(r["MachineId"]);
            machineCode = Convert.ToString(r["MachineCode"] ?? "");
            DateTime start = (DateTime)r["StartTime"];
            DateTime? end = r["EndTime"] is DateTime ? (DateTime?)r["EndTime"] : null;
            string sql = end.HasValue && end.Value <= start
                ? "SELECT e.Id FROM dbo.StatusEvent e WHERE e.MachineId = @m AND e.Status IN (0, 2, 3) AND CAST(e.StartTime AS datetime2(0)) = @s ORDER BY e.StartTime, e.Id"
                : "SELECT e.Id FROM dbo.StatusEvent e WHERE e.MachineId = @m AND e.Status IN (0, 2, 3) AND CAST(e.StartTime AS datetime2(0)) >= @s AND (@e IS NULL OR CAST(e.StartTime AS datetime2(0)) < @e) ORDER BY e.StartTime, e.Id";
            var ev = Sql.Query(sql, "@m", machineId, "@s", start, "@e", end.HasValue ? (object)end.Value : DBNull.Value);
            var list = new List<long>(ev.Rows.Count);
            foreach (System.Data.DataRow er in ev.Rows) list.Add(Convert.ToInt64(er["Id"]));
            if (list.Count == 0) throw new ApiException(404, "Không còn sự kiện dừng máy tương ứng trong hệ thống (có thể đã bị dọn dữ liệu cũ).");
            return list;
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
            string detailSel = HasDetailCols()
                ? ", l.ReasonL2Json, l.WorkflowStatus"
                : ", CAST(NULL AS nvarchar(400)) AS ReasonL2Json, CAST(NULL AS varchar(20)) AS WorkflowStatus";
            bool hasCrew = Api.CrewShiftFnInstalled();
            string crewSel = hasCrew
                ? ", cw.CrewCode, crw.Name AS CrewName"
                : ", CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName";
            string crewJoin = hasCrew
                ? "\nOUTER APPLY dbo.fn_ShiftOfTime(l.StartTime) sh\nOUTER APPLY dbo.fn_CrewOfShift(sh.ShiftDate, sh.ShiftId) cw\nLEFT JOIN dbo.Crew crw ON crw.Code = cw.CrewCode"
                : "";
            string crewWhere = hasCrew ? "\n  AND (@cr IS NULL OR cw.CrewCode = @cr)" : "";

            return Sql.Query(@"
SELECT TOP (5000)
    l.Id,
    l.Ts,
    l.UserName,
    l.Source,
    l.MachineId,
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
    l.Note" + detailSel + crewSel + @"
FROM dbo.DowntimeReasonLog l
JOIN dbo.Machine m ON m.MachineId = l.MachineId
LEFT JOIN dbo.StopReason r1 ON r1.Code = l.OldReason
LEFT JOIN dbo.StopReason r2 ON r2.Code = l.NewReason" + crewJoin + @"
WHERE l.Ts >= @from AND l.Ts < @to
  AND ISNULL(l.NewReason, '') <> ''
  AND (@m IS NULL OR l.MachineId = @m)
  AND (@src = '' OR l.Source = @src)" + crewWhere + @"
ORDER BY l.Ts DESC, l.Id DESC",
                "@from", fromDate,
                "@to", toExcl,
                "@m", machineId.HasValue ? (object)machineId.Value : null,
                "@src", src,
                "@cr", (object)Api.CrewParam(c));
        }
    }
}
