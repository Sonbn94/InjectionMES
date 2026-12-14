using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>API OEE, thông số máy, cảnh báo và thời gian dừng máy (Downtime).</summary>
    internal static partial class Api
    {
        static object Oee(Ctx c)
        {
            DateTime from, to; Range(c, out from, out to, 24 * 7);
            if (CrewInstalled())
                return Sql.Query(
                    "SELECT TOP (5000) o.MachineId, o.ShiftId, o.ShiftStart, o.ShiftEnd, o.ShiftDate, s.Name AS ShiftName, m.Code AS MachineCode, o.Shots, o.TotalParts, o.RejectParts, o.BreakSec, o.PlannedStopSec, o.PlannedSec, o.RunSec, o.IdleSec, o.AlarmSec, o.OfflineSec, " +
                    "o.Availability, o.Performance, o.Quality, o.OEE, o.CrewCode, o.CrewName FROM dbo.vw_OeeShiftCrew o " +
                    "JOIN dbo.Machine m ON m.MachineId = o.MachineId JOIN dbo.Shift s ON s.ShiftId = o.ShiftId " +
                    "WHERE o.ShiftStart >= @f AND o.ShiftStart < @t AND (@m IS NULL OR o.MachineId = @m) AND (@cr IS NULL OR o.CrewCode = @cr) ORDER BY o.ShiftStart DESC, m.Code",
                    "@f", from, "@t", to, "@m", (object)c.QInt("machine"), "@cr", (object)CrewParam(c));
            return Sql.Query(
                "SELECT TOP (5000) MachineId, ShiftId, ShiftStart, ShiftEnd, ShiftDate, ShiftName, MachineCode, Shots, TotalParts, RejectParts, BreakSec, PlannedStopSec, PlannedSec, RunSec, IdleSec, AlarmSec, OfflineSec, " +
                "Availability, Performance, Quality, OEE, CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName FROM dbo.vw_OeeShift " +
                "WHERE ShiftStart >= @f AND ShiftStart < @t AND (@m IS NULL OR MachineId = @m) ORDER BY ShiftStart DESC, MachineCode",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
        }

        /// <summary>04/12/2026 (Gói 2 #12+#8): chi tiết 1 ca cho Phiếu sản lượng ca & Tóm tắt ca (khuôn, cavity, KH ca theo máy, thay khuôn, top dừng, check sheet).</summary>
        static object OeeShiftDetail(Ctx c)
        {
            DateTime date = c.QDate("date", DateTime.Today).Date;
            int? sid = c.QInt("shiftId");
            if (!sid.HasValue) throw new ApiException(400, "Thiếu tham số shiftId.");
            int shiftId = sid.Value;
            DateTime sStart, sEnd;
            string sName = "";

            DataTable win = Sql.Query(
                "SELECT TOP (1) ShiftStart, ShiftEnd, ShiftName FROM dbo.vw_OeeShift WHERE ShiftDate = @d AND ShiftId = @s",
                "@d", date, "@s", shiftId);
            if (win.Rows.Count > 0)
            {
                sStart = (DateTime)win.Rows[0]["ShiftStart"];
                sEnd = (DateTime)win.Rows[0]["ShiftEnd"];
                sName = Convert.ToString(win.Rows[0]["ShiftName"]);
            }
            else
            {
                DataTable sh = Sql.Query("SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @s", "@s", shiftId);
                if (sh.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy ca.");
                sName = Convert.ToString(sh.Rows[0]["Name"]);
                TimeSpan t1 = (TimeSpan)sh.Rows[0]["StartTime"], t2 = (TimeSpan)sh.Rows[0]["EndTime"];
                sStart = date.Add(t1);
                sEnd = t2 > t1 ? date.Add(t2) : date.AddDays(1).Add(t2);
            }

            // 1. Khuôn chính + Cavity + KH ca theo máy (ưu tiên khuôn có nhiều shot nhất trong ca ở ShotHour, fallback MoldChange)
            DataTable mach = Sql.Query(@"
                WITH ShMold AS (
                    SELECT MachineId, MoldId, SUM(Shots) AS Shots,
                           ROW_NUMBER() OVER (PARTITION BY MachineId ORDER BY SUM(Shots) DESC, MAX(HourStart) DESC) AS rn
                    FROM dbo.ShotHour
                    WHERE HourStart >= @a AND HourStart < @b AND MoldId IS NOT NULL
                    GROUP BY MachineId, MoldId
                ),
                McLast AS (
                    SELECT MachineId, MoldId,
                           ROW_NUMBER() OVER (PARTITION BY MachineId ORDER BY StartTime DESC, Id DESC) AS rn
                    FROM dbo.MoldChange
                    WHERE StartTime < @b
                ),
                Pick AS (
                    SELECT o.MachineId, COALESCE(s.MoldId, mc.MoldId) AS MoldId
                    FROM (SELECT DISTINCT MachineId FROM dbo.vw_OeeShift WHERE ShiftDate = @d AND ShiftId = @s) o
                    LEFT JOIN ShMold s ON s.MachineId = o.MachineId AND s.rn = 1
                    LEFT JOIN McLast mc ON mc.MachineId = o.MachineId AND mc.rn = 1
                ),
                PlanByMold AS (
                    SELECT pim.MoldId,
                           CAST(ROUND(SUM(CASE WHEN ISNULL(ps.Machines, 1) > 1 THEN 1.0 * ps.PlanQty / ps.Machines ELSE ps.PlanQty END), 0) AS INT) AS PlanQty
                    FROM dbo.PlanShift ps
                    JOIN dbo.PlanItemMold pim ON pim.ItemCode = ps.ItemCode
                    WHERE ps.ShiftDate = @d AND ps.ShiftId = @s AND ps.PlanQty > 0
                    GROUP BY pim.MoldId
                )
                SELECT p.MachineId, m.Code AS MoldCode,
                       CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(m.Model, N'') + ISNULL(m.Item, N''))), N'') IS NOT NULL
                            THEN LTRIM(RTRIM(ISNULL(m.Model, N'') + N' / ' + ISNULL(m.Item, N'') + CASE WHEN ISNULL(m.MoldNo, N'') <> N'' THEN N' #' + m.MoldNo ELSE N'' END))
                            ELSE m.Code END AS MoldName,
                       m.ProductName, m.Cavity, pm.PlanQty
                FROM Pick p
                LEFT JOIN dbo.Mold m ON m.MoldId = p.MoldId
                LEFT JOIN PlanByMold pm ON pm.MoldId = p.MoldId",
                "@a", sStart, "@b", sEnd, "@d", date, "@s", shiftId);

            // 2. Số lần thay khuôn trong ca
            int moldChanges = Convert.ToInt32(Sql.Scalar(
                "SELECT COUNT(*) FROM dbo.MoldChange WHERE StartTime >= @a AND StartTime < @b",
                "@a", sStart, "@b", sEnd) ?? 0);

            // 3. Top 5 lý do dừng lâu nhất & số lần dừng >= 5 phút chưa nhập lý do trong ca
            DataTable stops = Sql.Query(@"
                WITH Ev AS (
                    SELECT e.MachineId, e.Status, e.ReasonCode, e.AlarmText,
                           CASE WHEN e.StartTime < @a THEN @a ELSE e.StartTime END AS S,
                           CASE WHEN ISNULL(nx.StartTime, SYSDATETIME()) > @b THEN @b ELSE ISNULL(nx.StartTime, SYSDATETIME()) END AS E
                    FROM dbo.StatusEvent e
                    OUTER APPLY (
                        SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n
                        WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id))
                        ORDER BY n.StartTime, n.Id
                    ) nx
                    WHERE e.Status IN (2, 3) AND e.StartTime >= DATEADD(day, -7, @a) AND e.StartTime < @b AND ISNULL(nx.StartTime, SYSDATETIME()) > @a
                )
                SELECT TOP (5)
                       COALESCE(sr.Name, NULLIF(LTRIM(RTRIM(ev.AlarmText)), N''), N'Chưa nhập lý do') AS Reason,
                       CAST(ROUND(SUM(DATEDIFF(SECOND, ev.S, ev.E)) / 60.0, 1) AS FLOAT) AS Minutes,
                       COUNT(*) AS Cnt
                FROM Ev ev
                LEFT JOIN dbo.StopReason sr ON sr.Code = ev.ReasonCode
                WHERE ev.E > ev.S
                GROUP BY COALESCE(sr.Name, NULLIF(LTRIM(RTRIM(ev.AlarmText)), N''), N'Chưa nhập lý do')
                ORDER BY SUM(DATEDIFF(SECOND, ev.S, ev.E)) DESC",
                "@a", sStart, "@b", sEnd);

            int unassigned = Convert.ToInt32(Sql.Scalar(@"
                WITH Ev AS (
                    SELECT e.ReasonCode,
                           CASE WHEN e.StartTime < @a THEN @a ELSE e.StartTime END AS S,
                           CASE WHEN ISNULL(nx.StartTime, SYSDATETIME()) > @b THEN @b ELSE ISNULL(nx.StartTime, SYSDATETIME()) END AS E
                    FROM dbo.StatusEvent e
                    OUTER APPLY (
                        SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n
                        WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id))
                        ORDER BY n.StartTime, n.Id
                    ) nx
                    WHERE e.Status IN (2, 3) AND e.StartTime >= DATEADD(day, -7, @a) AND e.StartTime < @b AND ISNULL(nx.StartTime, SYSDATETIME()) > @a
                )
                SELECT COUNT(*) FROM Ev WHERE ReasonCode IS NULL AND DATEDIFF(SECOND, S, E) >= 300",
                "@a", sStart, "@b", sEnd) ?? 0);

            int csNg = 0, csMiss = 0;
            try
            {
                csNg = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.vw_CsResultFlat WHERE WorkDate = @d AND Result = 'NG'", "@d", date) ?? 0);
                csMiss = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.vw_CsSlotFlat WHERE WorkDate = @d AND IsDone = 0", "@d", date) ?? 0);
            }
            catch (Exception ex) { Program.Log("[WARN] Api.Downtime: lỗi đếm CheckSheet – " + ex.Message); }

            return Json.Obj(
                "shiftDate", date.ToString("yyyy-MM-dd"),
                "shiftId", shiftId,
                "shiftName", sName,
                "shiftStart", sStart,
                "shiftEnd", sEnd,
                "machines", mach,
                "summary", Json.Obj(
                    "moldChanges", moldChanges,
                    "unassignedStops", unassigned,
                    "topStops", stops,
                    "csNg", csNg,
                    "csMiss", csMiss));
        }

        static object ParamList(Ctx c)
        {
            return Sql.Query("SELECT ParamName AS name, Kind AS kind, Value AS value, UpdatedAt AS updatedAt FROM dbo.ParamCurrent WHERE MachineId = @m ORDER BY ParamName",
                             "@m", NeedMachine(c));
        }

        const string CycleName = "Chu kỳ shot (s)";
        const int MaxPoints = 400000;

        /// <summary>
        /// Dữ liệu biểu đồ. names = danh sách tên cách nhau bởi dấu '|'.
        ///   - Thông số cài đặt (Setpoint): dựng đường BẬC THANG từ lịch sử thay đổi (ParamChange).
        ///   - Thông số khác: lấy theo từng shot (source=shot) hoặc mẫu định kỳ (source=sample).
        /// </summary>
        static object ParamSeries(Ctx c)
        {
            int m = NeedMachine(c);
            DateTime from, to; Range(c, out from, out to);
            bool byShot = c.Q("source", "shot") != "sample";
            var names = (c.Q("names", "")).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(40).ToList();
            if (names.Count == 0) throw new ApiException(400, "Chưa chọn thông số.");

            var kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in Sql.Query("SELECT ParamName, Kind FROM dbo.ParamCurrent WHERE MachineId = @m", "@m", m).Rows)
                kinds[Convert.ToString(r[0])] = Convert.ToString(r[1]);

            var result = new List<object>();
            bool truncated = false;
            var plain = new List<string>();
            var series = new Dictionary<string, List<object>>();

            foreach (var n in names)
            {
                string kind;
                if (n == CycleName)
                {
                    var pts = new List<object>();
                    foreach (DataRow r in Sql.Query("SELECT TOP (" + MaxPoints + ") Ts, CycleTimeSec FROM dbo.Shot WHERE MachineId = @m AND Ts >= @f AND Ts < @t AND CycleTimeSec IS NOT NULL ORDER BY Ts",
                                                    "@m", m, "@f", from, "@t", to).Rows)
                        pts.Add(new object[] { Ms((DateTime)r[0]), Convert.ToDouble(r[1]) });
                    result.Add(Json.Obj("name", n, "kind", "Process", "step", false, "points", pts));
                }
                else if (kinds.TryGetValue(n, out kind) && kind == "Setpoint")
                {
                    // giá trị tại 'from' rồi các lần đổi trong khoảng
                    var pts = new List<object>();
                    object v0 = Sql.Scalar(
                        "SELECT COALESCE(" +
                        " (SELECT TOP (1) NewValue FROM dbo.ParamChange WHERE MachineId = @m AND ParamName = @n AND Ts <= @f ORDER BY Ts DESC)," +
                        " (SELECT TOP (1) OldValue FROM dbo.ParamChange WHERE MachineId = @m AND ParamName = @n AND Ts >  @f ORDER BY Ts ASC)," +
                        " (SELECT Value FROM dbo.ParamCurrent WHERE MachineId = @m AND ParamName = @n))", "@m", m, "@n", n, "@f", from);
                    if (v0 != null && !(v0 is DBNull)) pts.Add(new object[] { Ms(from), Convert.ToDouble(v0) });
                    foreach (DataRow r in Sql.Query("SELECT Ts, NewValue FROM dbo.ParamChange WHERE MachineId = @m AND ParamName = @n AND Ts > @f AND Ts < @t AND NewValue IS NOT NULL ORDER BY Ts",
                                                    "@m", m, "@n", n, "@f", from, "@t", to).Rows)
                        pts.Add(new object[] { Ms((DateTime)r[0]), Convert.ToDouble(r[1]) });
                    result.Add(Json.Obj("name", n, "kind", "Setpoint", "step", true, "points", pts));
                }
                else { plain.Add(n); series[n] = new List<object>(); }
            }

            if (plain.Count > 0)
            {
                var t = Sql.Query(
                    "SELECT TOP (" + MaxPoints + ") s.Ts, j.[key] AS Name, TRY_CAST(j.[value] AS float) AS Val " +
                    "FROM dbo." + (byShot ? "Shot" : "Sample") + " s CROSS APPLY OPENJSON(s.Params) j " +
                    "JOIN OPENJSON(@names) n ON n.[value] COLLATE Latin1_General_BIN2 = j.[key] " +
                    "WHERE s.MachineId = @m AND s.Ts >= @f AND s.Ts < @t AND s.Params IS NOT NULL ORDER BY s.Ts",
                    "@names", Json.Write(plain), "@m", m, "@f", from, "@t", to);
                truncated = t.Rows.Count >= MaxPoints;
                foreach (DataRow r in t.Rows)
                {
                    List<object> pts;
                    if (r["Val"] is DBNull || !series.TryGetValue(Convert.ToString(r["Name"]), out pts)) continue;
                    pts.Add(new object[] { Ms((DateTime)r["Ts"]), Convert.ToDouble(r["Val"]) });
                }
                foreach (var n in plain)
                {
                    string kind;
                    result.Add(Json.Obj("name", n, "kind", kinds.TryGetValue(n, out kind) ? kind : "Process", "step", false, "points", series[n]));
                }
            }
            return Json.Obj("from", Ms(from), "to", Ms(to), "truncated", truncated, "series", result);
        }

        static object ParamChanges(Ctx c)
        {
            DateTime from, to; Range(c, out from, out to, 24 * 7);
            return Sql.Query(
                "SELECT TOP (20000) c.Ts, m.Code AS Machine, c.ParamName, c.OldValue, c.NewValue, c.NewValue - c.OldValue AS Delta, md.Code AS Mold " +
                "FROM dbo.ParamChange c JOIN dbo.Machine m ON m.MachineId = c.MachineId " +
                "OUTER APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc WHERE mc.MachineId = c.MachineId AND mc.StartTime <= c.Ts ORDER BY mc.StartTime DESC) cm " +
                "LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId " +
                "WHERE c.Ts >= @f AND c.Ts < @t AND (@m IS NULL OR c.MachineId = @m) AND (@n = N'' OR c.ParamName LIKE N'%' + @n + N'%') " +
                "AND (@ns = N'' OR c.ParamName IN (SELECT value FROM STRING_SPLIT(@ns, N'|'))) ORDER BY c.Ts DESC",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"), "@n", c.Q("q", ""), "@ns", c.Q("names", ""));
        }

        /// <summary>Bộ thông số cài đặt của máy tại một thời điểm (dựng lại từ lịch sử thay đổi).</summary>
        static object ParamAt(Ctx c)
        {
            return Sql.Query(
                "SELECT pc.ParamName, COALESCE(b.NewValue, a.OldValue, pc.Value) AS ValueAt, pc.Value AS ValueNow, b.Ts AS LastChange, " +
                "CAST(CASE WHEN ABS(COALESCE(b.NewValue, a.OldValue, pc.Value) - pc.Value) > 1e-9 THEN 1 ELSE 0 END AS bit) AS Differs " +
                "FROM dbo.ParamCurrent pc " +
                "OUTER APPLY (SELECT TOP (1) c.NewValue, c.Ts FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts <= @t ORDER BY c.Ts DESC) b " +
                "OUTER APPLY (SELECT TOP (1) c.OldValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts > @t ORDER BY c.Ts ASC) a " +
                "WHERE pc.MachineId = @m AND pc.Kind = 'Setpoint' ORDER BY pc.ParamName",
                "@m", NeedMachine(c), "@t", c.QDate("t", DateTime.Now));
        }

        /// Hoạt động của 1 máy (19/11/2026 – màn "Quét QR → máy"): các khoảng trạng thái (chạy / dừng / lỗi / mất kết nối) trong N giờ gần nhất.
        static object MachineActivity(Ctx c)
        {
            int? m = c.QInt("machine");
            if (m == null) throw new ApiException(400, "Thiếu máy.");
            int hours = Math.Max(1, Math.Min(24 * 7, c.QInt("hours") ?? 24));
            return Sql.Query(
                "SELECT StartTime, EndTime, Status, ReasonName, AlarmText, Note FROM dbo.vw_StatusInterval " +
                "WHERE MachineId = @m AND EndTime > DATEADD(hour, -@h, SYSDATETIME()) ORDER BY StartTime",
                "@m", m.Value, "@h", hours);
        }

        static object Alarms(Ctx c)
        {
            DateTime from, to; Range(c, out from, out to, 24 * 7);
            return Sql.Query(
                "SELECT TOP (20000) m.Code AS Machine, a.StartTime, a.EndTime, " +
                "CAST(DATEDIFF(second, a.StartTime, ISNULL(a.EndTime, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS Minutes, a.AlarmNo, a.Message " +
                "FROM dbo.AlarmLog a JOIN dbo.Machine m ON m.MachineId = a.MachineId " +
                "WHERE a.StartTime >= @f AND a.StartTime < @t AND (@m IS NULL OR a.MachineId = @m) ORDER BY a.StartTime DESC",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
        }

        static int DtDetailSec() { return Math.Max(0, SysSettings.Int("dtDetailMinMinutes")) * 60; }

        static object Downtime(Ctx c)
        {
            // 27/11/2026 (gói 27f): lọc StatusEvent theo ngày TRƯỚC khi tính LEAD (view vw_StatusInterval tính LEAD trên cả bảng rồi mới lọc → chậm dần theo lịch sử).
            // Sự kiện kế tiếp luôn bắt đầu sau @f nên EndTime y như view.
            bool det = AgentApi.HasDetailCols();
            bool hasCrew = CrewShiftFnInstalled();
            int detSec = DtDetailSec();
            string detIn = det ? ", e.ReasonL2Json, e.WorkflowStatus" : "";
            string detOut = det ? ", e.ReasonL2Json, e.WorkflowStatus" : "";
            string needExpr = det
                ? "CASE WHEN (e.ReasonCode IN ('MAYHONG','KHUON','CHATLUONG','KHAC') AND @detSec > 0 AND DATEDIFF(second, e.StartTime, e.EndTime) >= @detSec " +
                  "AND ISNULL(LTRIM(RTRIM(e.ReasonL2Json)), N'') IN (N'', N'[]') AND LEN(LTRIM(RTRIM(ISNULL(e.Note, N'')))) < 5) " +
                  "OR (e.ReasonCode = 'DUNGNGAN' AND DATEDIFF(second, e.StartTime, e.EndTime) >= 900) THEN 1 ELSE 0 END"
                : "0";
            string crewCols = hasCrew
                ? ", cw.CrewCode, crw.Name AS CrewName"
                : ", CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName";
            string crewJoins = hasCrew
                ? "OUTER APPLY dbo.fn_ShiftOfTime(e.StartTime) sh OUTER APPLY dbo.fn_CrewOfShift(sh.ShiftDate, sh.ShiftId) cw LEFT JOIN dbo.Crew crw ON crw.Code = cw.CrewCode "
                : "";
            string crewWhere = hasCrew ? "AND (@cr IS NULL OR cw.CrewCode = @cr) " : "";
            return Sql.Query(
                "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.AlarmText, e.ReasonCode, e.Note, e.UpdatedBy" + detIn + ", " +
                "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime " +
                "  FROM dbo.StatusEvent e WHERE e.StartTime >= @f AND (@m IS NULL OR e.MachineId = @m)) " +
                "SELECT TOP (5000) e.Id, m.Code AS Machine, e.StartTime, e.EndTime, CAST(DATEDIFF(second, e.StartTime, e.EndTime) / 60.0 AS decimal(9,1)) AS Minutes, " +
                "e.Status, e.AlarmText, e.ReasonCode, r.Name AS ReasonName, e.Note, e.UpdatedBy" + detOut + ", " + needExpr + " AS NeedDetail" + crewCols + " " +
                "FROM e JOIN dbo.Machine m ON m.MachineId = e.MachineId LEFT JOIN dbo.StopReason r ON r.Code = e.ReasonCode " +
                crewJoins +
                "WHERE (e.Status IN (2, 3) OR (@incOff = 1 AND e.Status = 0)) AND DATEDIFF(second, e.StartTime, e.EndTime) >= @sec " +
                crewWhere +
                "AND (@only = 0 OR ((e.ReasonCode IS NULL OR (" + needExpr + ") = 1) AND e.EndTime >= @sf)) ORDER BY e.StartTime DESC",
                "@f", DtFrom(c, DateTime.Today.AddDays(-1)), "@m", (object)c.QInt("machine"), "@sf", DtShiftFrom(),
                "@sec", (c.QInt("minMinutes") ?? 3) * 60, "@detSec", detSec,
                "@only", c.Q("onlyNoReason", "1") == "1" ? 1 : 0, "@incOff", DtIncludeOffline() ? 1 : 0,
                "@cr", (object)CrewParam(c));
        }

        // ================================================================== lần dừng đã gộp (19/11/2026) – giải thích: PHUONG_AN_LY_DO_DUNG.md
        // Lần dừng = chuỗi Dừng/Lỗi (và Tắt máy/Mất kết nối khi dtIncludeOffline bật; xen chạy lại NGẮN < RunSec) của 1 máy. Chỉ hỏi lý do khi tổng thời gian dừng >= MinMinutes.
        // Gán lý do cho lần dừng = gán cho mọi StatusEvent dừng trong đó (Ids) → OEE / Grafana / vw_StatusInterval giữ nguyên cách tính.
        const int DtMinDefault = 5, DtRunDefault = 120;
        internal static bool DtIncludeOffline() { return SysSettings.Bool("dtIncludeOffline"); }
        internal static bool DtStopInheritOnShiftEnd() { return SysSettings.Bool("dtStopInheritOnShiftEnd"); }
        static bool? _hasShiftPlanFn;
        internal static bool HasShiftPlanFn()
        {
            if (_hasShiftPlanFn == true) return true;
            try { _hasShiftPlanFn = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.fn_ShiftOfTime') IS NOT NULL AND OBJECT_ID(N'dbo.fn_MachineHasShiftPlan') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _hasShiftPlanFn = false; }
            return _hasShiftPlanFn == true;
        }
        internal static void DtCfg(out int minMinutes, out int runSec)
        {
            minMinutes = DtMinDefault; runSec = DtRunDefault;
            try
            {
                var v = Sql.Scalar("SELECT Value FROM dbo.WebSetting WHERE Name = N'Downtime'") as string;
                var d = string.IsNullOrEmpty(v) ? null : MiniJson.Parse(v) as Dictionary<string, object>;
                object x;
                if (d != null && d.TryGetValue("minMinutes", out x) && x != null) minMinutes = Math.Max(1, Math.Min(240, Convert.ToInt32(x)));
                if (d != null && d.TryGetValue("runSec", out x) && x != null) runSec = Math.Max(0, Math.Min(1800, Convert.ToInt32(x)));
            }
            catch (Exception ex) { Program.Log("[WARN] Api.Downtime: lỗi đọc cấu hình Downtime – " + ex.Message); }
        }

        // @f từ lúc, @m máy (NULL = mọi máy), @run giây chạy liên tục để tách 2 lần dừng, @incOff = 1 gồm cả Mất kết nối / Tắt máy (Status = 0). Lấy thêm 12 giờ trước @f để lần dừng vắt qua mốc được gộp đủ.
        // 09/12/2026: đoạn đang mở cuối máy (IsOpen = 1) chưa có lý do không tính NoReason nếu lần dừng đã có lý do ở đoạn khác; ReasonCode lấy mã có tổng thời lượng lớn nhất trong lần dừng (thay MIN).
        // 09/12/2026 (sau): đoạn chưa có lý do nằm SAU một đoạn đã có lý do trong cùng lần dừng không tính NoReason – usp_InheritStopReason sẽ tự nối (trễ ≤ 20 giây), tránh máy hiện rồi mất khỏi danh sách cần nhập.
        const string DtGroupSqlBase =
            "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.AlarmText, e.ReasonCode, e.Note, " +
            "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime, " +
            "  CASE WHEN LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) IS NULL THEN 1 ELSE 0 END AS IsOpen " +
            "  FROM dbo.StatusEvent e WHERE e.StartTime >= DATEADD(hour, -12, @f) AND (@m IS NULL OR e.MachineId = @m)), " +
            "s AS (SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e), " +
            "g AS (SELECT *, SUM(CASE WHEN Status = 1 AND Sec >= @run THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp, " +
            "  SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum FROM s), " +
            "k0 AS (SELECT *, SUM(Sec) OVER (PARTITION BY MachineId, Grp, ReasonCode) AS RcSec, MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp) AS GrpHasReason, MAX(CASE WHEN ReasonCode IS NOT NULL THEN RunCum END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PrevReasonRunCum FROM g WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)), " +
            "k AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN AlarmText IS NULL THEN 1 ELSE 0 END, Sec DESC, StartTime DESC) AS RA, " +
            "  ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN Note IS NULL THEN 1 ELSE 0 END, StartTime DESC, Id DESC) AS RN, " +
            "  ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN ReasonCode IS NULL THEN 1 ELSE 0 END, RcSec DESC, ReasonCode) AS RR FROM k0), " +
            "a AS (SELECT MachineId, Grp, MIN(StartTime) AS StartTime, MAX(EndTime) AS EndTime, SUM(Sec) AS StopSec, COUNT(*) AS Events, " +
            "  SUM(CASE WHEN Status = 3 THEN Sec ELSE 0 END) AS ErrSec, SUM(CASE WHEN Status = 0 THEN Sec ELSE 0 END) AS OffSec, SUM(CASE WHEN ReasonCode IS NULL AND NOT (IsOpen = 1 AND GrpHasReason = 1 AND (PrevReasonRunCum IS NULL OR (RunCum - PrevReasonRunCum) < @run)) AND NOT (PrevReasonRunCum IS NOT NULL AND (RunCum - PrevReasonRunCum) < @run) THEN 1 ELSE 0 END) AS NoReason, " +
            "  COUNT(DISTINCT ReasonCode) AS Reasons, MAX(CASE WHEN RR = 1 THEN ReasonCode END) AS ReasonCode, STRING_AGG(CAST(Id AS varchar(max)), ',') WITHIN GROUP (ORDER BY StartTime, Id) AS Ids, " +
            "  MAX(CASE WHEN RA = 1 THEN AlarmText END) AS AlarmText, MAX(CASE WHEN RN = 1 THEN Note END) AS Note FROM k GROUP BY MachineId, Grp) ";

        // 12/12/2026: khi dtStopInheritOnShiftEnd bật và DB đã có fn_MachineHasShiftPlan (SQL 101), ngắt nhóm (Grp) khi chuyển ca mà máy vẫn có KHSX.
        const string DtGroupSqlShift =
            "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.AlarmText, e.ReasonCode, e.Note, " +
            "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime, " +
            "  CASE WHEN LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) IS NULL THEN 1 ELSE 0 END AS IsOpen, " +
            "  sh.ShiftDate, sh.ShiftId, ISNULL(hp.HasPlan, 0) AS HasPlan " +
            "  FROM dbo.StatusEvent e OUTER APPLY dbo.fn_ShiftOfTime(e.StartTime) sh " +
            "  OUTER APPLY dbo.fn_MachineHasShiftPlan(e.MachineId, sh.ShiftDate, sh.ShiftId, e.StartTime) hp " +
            "  WHERE e.StartTime >= DATEADD(hour, -12, @f) AND (@m IS NULL OR e.MachineId = @m)), " +
            "s AS (SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec, " +
            "  LAG(ShiftDate) OVER (PARTITION BY MachineId ORDER BY StartTime, Id) AS PrevShiftDate, " +
            "  LAG(ShiftId) OVER (PARTITION BY MachineId ORDER BY StartTime, Id) AS PrevShiftId FROM e), " +
            "g AS (SELECT *, SUM(CASE WHEN (Status = 1 AND Sec >= @run) OR (PrevShiftId IS NOT NULL AND (ShiftDate <> PrevShiftDate OR ShiftId <> PrevShiftId) AND HasPlan = 1) THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp, " +
            "  SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum FROM s), " +
            "k0 AS (SELECT *, SUM(Sec) OVER (PARTITION BY MachineId, Grp, ReasonCode) AS RcSec, MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp) AS GrpHasReason, MAX(CASE WHEN ReasonCode IS NOT NULL THEN RunCum END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PrevReasonRunCum FROM g WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)), " +
            "k AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN AlarmText IS NULL THEN 1 ELSE 0 END, Sec DESC, StartTime DESC) AS RA, " +
            "  ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN Note IS NULL THEN 1 ELSE 0 END, StartTime DESC, Id DESC) AS RN, " +
            "  ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN ReasonCode IS NULL THEN 1 ELSE 0 END, RcSec DESC, ReasonCode) AS RR FROM k0), " +
            "a AS (SELECT MachineId, Grp, MIN(StartTime) AS StartTime, MAX(EndTime) AS EndTime, SUM(Sec) AS StopSec, COUNT(*) AS Events, " +
            "  SUM(CASE WHEN Status = 3 THEN Sec ELSE 0 END) AS ErrSec, SUM(CASE WHEN Status = 0 THEN Sec ELSE 0 END) AS OffSec, SUM(CASE WHEN ReasonCode IS NULL AND NOT (IsOpen = 1 AND GrpHasReason = 1 AND (PrevReasonRunCum IS NULL OR (RunCum - PrevReasonRunCum) < @run)) AND NOT (PrevReasonRunCum IS NOT NULL AND (RunCum - PrevReasonRunCum) < @run) THEN 1 ELSE 0 END) AS NoReason, " +
            "  COUNT(DISTINCT ReasonCode) AS Reasons, MAX(CASE WHEN RR = 1 THEN ReasonCode END) AS ReasonCode, STRING_AGG(CAST(Id AS varchar(max)), ',') WITHIN GROUP (ORDER BY StartTime, Id) AS Ids, " +
            "  MAX(CASE WHEN RA = 1 THEN AlarmText END) AS AlarmText, MAX(CASE WHEN RN = 1 THEN Note END) AS Note FROM k GROUP BY MachineId, Grp) ";

        internal static string DtGroupSql { get { return DtStopInheritOnShiftEnd() && HasShiftPlanFn() ? DtGroupSqlShift : DtGroupSqlBase; } }

        // 26/11/2026 (nâng cấp SQL 52 – 29/11/2026): tự nối lý do trong cùng lần dừng (kể cả > 36 giờ, gồm cả Status = 0 khi bật dtIncludeOffline).
        // Ưu tiên gọi dbo.usp_InheritStopReason; dự phòng chạy trực tiếp nếu DB chưa cài SQL 52. Chạy tối đa 1 lần / 20 giây từ MesWeb (Collector cũng gọi khi tính OEE).
        static DateTime _dtInheritAt = DateTime.MinValue;
        static readonly object _dtInheritLock = new object();
        static bool? _hasInheritSp;
        static bool HasInheritSp()
        {
            if (_hasInheritSp == true) return true;
            try { _hasInheritSp = Sql.Scalar("SELECT OBJECT_ID(N'dbo.usp_InheritStopReason', N'P')") is int; } catch { _hasInheritSp = false; }
            return _hasInheritSp == true;
        }
        internal static void DtInherit(int run)
        {
            lock (_dtInheritLock) { if ((DateTime.Now - _dtInheritAt).TotalSeconds < 20) return; _dtInheritAt = DateTime.Now; }
            try
            {
                int incOff = DtIncludeOffline() ? 1 : 0;
                if (HasInheritSp())
                {
                    var t = HasShiftPlanFn()
                        ? Sql.Query("EXEC dbo.usp_InheritStopReason @RunSec = @run, @IncludeOffline = @incOff, @MaxSpanDays = @maxD, @ReturnSpan = 1, @StopAtShiftEnd = @stopSh",
                                    "@run", run, "@incOff", incOff, "@maxD", SysSettings.Int("dtInheritMaxDays"), "@stopSh", DtStopInheritOnShiftEnd() ? 1 : 0)
                        : Sql.Query("EXEC dbo.usp_InheritStopReason @RunSec = @run, @IncludeOffline = @incOff, @MaxSpanDays = @maxD, @ReturnSpan = 1",
                                    "@run", run, "@incOff", incOff, "@maxD", SysSettings.Int("dtInheritMaxDays"));
                    if (t.Rows.Count == 1 && !(t.Rows[0]["MinStart"] is DBNull))
                    {
                        DateTime a = (DateTime)t.Rows[0]["MinStart"], b = t.Rows[0]["MaxEnd"] is DBNull ? DateTime.Now : (DateTime)t.Rows[0]["MaxEnd"];
                        AnalysisApi.RecalcOee(a.AddDays(-1), b);
                    }
                    DowntimeAuto.Run(false);
                    return;
                }
                var fb = Sql.Query(
                    "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.ReasonCode, e.Note, e.UpdatedBy, " +
                    "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime " +
                    "  FROM dbo.StatusEvent e WHERE e.StartTime >= DATEADD(hour, -36, SYSDATETIME())), " +
                    "s AS (SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e), " +
                    "g AS (SELECT *, SUM(CASE WHEN Status = 1 AND Sec >= @run THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp, " +
                    "  SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum FROM s), " +
                    // 09/12/2026: không cắt cụt đuôi (tự nối) – tránh lặp đuôi
                    "k AS (SELECT Id, MachineId, Grp, StartTime, ReasonCode, Note, UpdatedBy, RunCum, " +
                    "  CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối%' THEN 1 ELSE 0 END AS IsManual, " +
                    "  SUM(CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối%' THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS C FROM g WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)), " +
                    "p AS (SELECT Id, ReasonCode AS Own, C, RunCum, MAX(CASE WHEN IsManual = 1 THEN ReasonCode END) OVER (PARTITION BY MachineId, Grp, C) AS ReasonCode, " +
                    "  MAX(CASE WHEN IsManual = 1 THEN Note END) OVER (PARTITION BY MachineId, Grp, C) AS Note, " +
                    "  MAX(CASE WHEN IsManual = 1 THEN UpdatedBy END) OVER (PARTITION BY MachineId, Grp, C) AS UpdatedBy, " +
                    "  MAX(CASE WHEN IsManual = 1 THEN RunCum END) OVER (PARTITION BY MachineId, Grp, C) AS RunAtReason FROM k) " +
                    "UPDATE se SET ReasonCode = p.ReasonCode, Note = ISNULL(se.Note, p.Note), UpdatedBy = CASE WHEN p.UpdatedBy LIKE N'% (tự nối)' THEN p.UpdatedBy ELSE LEFT(ISNULL(p.UpdatedBy, N''), 41) + N' (tự nối)' END " +
                    "OUTPUT inserted.StartTime FROM dbo.StatusEvent se JOIN p ON p.Id = se.Id WHERE se.ReasonCode IS NULL AND p.Own IS NULL AND p.C > 0 AND (p.RunCum - ISNULL(p.RunAtReason, p.RunCum)) < @run", "@run", run, "@incOff", incOff);
                if (fb.Rows.Count > 0)
                {
                    var times = fb.Rows.Cast<DataRow>().Select(r => (DateTime)r[0]).ToList();
                    AnalysisApi.RecalcOee(times.Min().AddDays(-1), DateTime.Now);
                }
                DowntimeAuto.Run(false);
            }
            catch (SqlException sx) when (sx.Number == 1205)
            {
                lock (_dtInheritLock) _dtInheritAt = DateTime.MinValue;
                Program.Log("Lý do dừng: tự nối bị deadlock – sẽ chạy lại lần sau");
            }
            catch (Exception ex) { Program.Log("Lý do dừng: tự nối lý do lỗi – " + ex.Message); }
        }

        /// <summary>Mốc 'from' của các truy vấn lần dừng: không xa hơn 93 ngày (truy vấn gộp lần dừng chạy hàm cửa sổ trên StatusEvent).</summary>
        static DateTime DtFrom(Ctx c, DateTime def) { var f = c.QDate("from", def); var min = DateTime.Today.AddDays(-93); return f < min ? min : f; }

        /// <summary>30/11/2026 (gói 30r): mốc "ca hiện tại" – lần dừng chưa có lý do kết thúc trước mốc này (thuộc ca trước) không nhắc nữa (dtPendingShiftOnly). Tắt → 2000-01-01.</summary>
        internal static DateTime DtShiftFrom()
        {
            if (!SysSettings.Bool("dtPendingShiftOnly")) return new DateTime(2000, 1, 1);
            DateTime d; int id; return WorkCalendar.ShiftOf(DateTime.Now, out d, out id);
        }

        static object DowntimeGroups(Ctx c)
        {
            int minM, run; DtCfg(out minM, out run);       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            return DtGroupsQuery(DtFrom(c, DateTime.Today.AddDays(-1)), c.QInt("machine"), c.QInt("minMinutes") ?? minM, c.Q("onlyNoReason", "1") == "1", DtShiftFrom(), run, true, CrewParam(c));
        }

        /// <summary>Lần dừng đã gộp (dùng chung cho trang Lý do dừng và Báo cáo chưa gán theo ca). sf = chỉ lấy lần chưa có lý do kết thúc từ mốc này.</summary>
        static DataTable DtGroupsQuery(DateTime from, int? machine, int min, bool onlyNoReason, DateTime sf, int run, bool includeNeedDetail = true, string crew = null)
        {
            bool det = AgentApi.HasDetailCols();
            bool hasCrew = CrewShiftFnInstalled();
            int detSec = DtDetailSec();
            string cte = det
                ? DtGroupSql.Replace("e.ReasonCode, e.Note, ", "e.ReasonCode, e.Note, e.ReasonL2Json, e.WorkflowStatus, ")
                            .Replace("MAX(CASE WHEN RN = 1 THEN Note END) AS Note", "MAX(CASE WHEN RN = 1 THEN Note END) AS Note, MAX(ReasonL2Json) AS ReasonL2Json, MAX(WorkflowStatus) AS WorkflowStatus")
                : DtGroupSql;
            string detOut = det ? ", a.ReasonL2Json, a.WorkflowStatus" : "";
            string needExpr = det
                ? "CASE WHEN a.NoReason = 0 AND (" +
                  "  (a.ReasonCode IN ('MAYHONG','KHUON','CHATLUONG','KHAC') AND @detSec > 0 AND a.StopSec >= @detSec " +
                  "   AND ISNULL(LTRIM(RTRIM(a.ReasonL2Json)), N'') IN (N'', N'[]') AND LEN(LTRIM(RTRIM(ISNULL(a.Note, N'')))) < 5) " +
                  "  OR (a.ReasonCode = 'DUNGNGAN' AND a.StopSec >= 900)" +
                  ") THEN 1 ELSE 0 END"
                : "0";
            string crewCols = hasCrew
                ? ", cw.CrewCode, crw.Name AS CrewName"
                : ", CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName";
            string crewJoins = hasCrew
                ? "OUTER APPLY dbo.fn_ShiftOfTime(a.StartTime) sh OUTER APPLY dbo.fn_CrewOfShift(sh.ShiftDate, sh.ShiftId) cw LEFT JOIN dbo.Crew crw ON crw.Code = cw.CrewCode "
                : "";
            string crewWhere = hasCrew ? "AND (@cr IS NULL OR cw.CrewCode = @cr) " : "";
            var t = Sql.Query(cte +
                "SELECT TOP (3000) a.MachineId, m.Code AS Machine, a.StartTime, a.EndTime, CAST(a.StopSec / 60.0 AS decimal(9,1)) AS Minutes, " +
                "CAST(DATEDIFF(second, a.StartTime, a.EndTime) / 60.0 AS decimal(9,1)) AS SpanMinutes, a.Events, CAST(a.ErrSec / 60.0 AS decimal(9,1)) AS ErrMinutes, " +
                "CAST(a.OffSec / 60.0 AS decimal(9,1)) AS OffMinutes, " +
                "a.NoReason, a.Reasons, a.ReasonCode, CASE WHEN a.Reasons = 1 THEN r.Name WHEN a.Reasons > 1 THEN N'Nhiều lý do' END AS ReasonName, a.Ids, " +
                "CASE WHEN a.EndTime >= DATEADD(second, -5, SYSDATETIME()) THEN 1 ELSE 0 END AS Ongoing, " +
                "a.AlarmText, a.Note" + detOut + ", " + needExpr + " AS NeedDetail, " +
                "x.MoldChanges, sg.Code AS Suggest, sg.Name AS SuggestName" + crewCols + " " +
                "FROM a JOIN dbo.Machine m ON m.MachineId = a.MachineId LEFT JOIN dbo.StopReason r ON r.Code = a.ReasonCode " +
                crewJoins +
                "CROSS APPLY (SELECT COUNT(*) AS MoldChanges FROM dbo.MoldChange mc WHERE mc.MachineId = a.MachineId " +
                "  AND mc.StartTime >= DATEADD(minute, -10, a.StartTime) AND mc.StartTime <= DATEADD(minute, 10, a.EndTime)) x " +
                // gợi ý (người dùng vẫn phải bấm gán): dừng >= 4 giờ, lỗi < 10% thời gian → Không có kế hoạch; ngắn hơn mà có lắp/tháo khuôn → Thay khuôn
                "LEFT JOIN dbo.StopReason sg ON sg.Code = CASE WHEN a.StopSec >= 4 * 3600 AND a.ErrSec * 10 < a.StopSec THEN 'KHONGKH' WHEN x.MoldChanges > 0 THEN 'KHUON' END " +
                "WHERE a.EndTime >= @f AND a.StopSec >= @sec " + crewWhere +
                "AND (@only = 0 OR ((a.NoReason > 0 OR (@incDet = 1 AND (" + needExpr + ") = 1)) AND a.EndTime >= @sf)) ORDER BY a.StartTime DESC",
                "@f", from, "@m", (object)machine, "@run", run, "@sf", sf, "@detSec", detSec, "@incDet", includeNeedDetail ? 1 : 0,
                "@sec", Math.Max(0, min) * 60, "@only", onlyNoReason ? 1 : 0, "@incOff", DtIncludeOffline() ? 1 : 0, "@cr", (object)crew);
            if (onlyNoReason && SysSettings.Bool("holidaySkipNotify"))
            {
                double minSec = Math.Max(0, min) * 60.0;
                for (int i = t.Rows.Count - 1; i >= 0; i--)
                {
                    var r = t.Rows[i];
                    if (WorkCalendar.WorkingSeconds((DateTime)r["StartTime"], (DateTime)r["EndTime"]) < minSec)
                        t.Rows.RemoveAt(i);
                }
            }
            return t;
        }

        /// <summary>30/11/2026 (gói 30r): Báo cáo lần dừng chưa gán lý do theo ca – mỗi lần dừng thuộc ca chứa giờ kết thúc (đang dừng → ca hiện tại).</summary>
        static object DowntimeUnassigned(Ctx c)
        {
            int minM, run; DtCfg(out minM, out run);       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            DateTime from = c.QDate("from", DateTime.Today.AddDays(-7)).Date, to = c.QDate("to", DateTime.Today).Date.AddDays(1);
            if (from < DateTime.Today.AddDays(-93)) from = DateTime.Today.AddDays(-93);
            var t = DtGroupsQuery(from.AddHours(-12), c.QInt("machine"), minM, true, new DateTime(2000, 1, 1), run, false);
            var names = new Dictionary<int, string>();
            foreach (DataRow r in Sql.Query("SELECT ShiftId, Name FROM dbo.Shift").Rows) names[Convert.ToInt32(r[0])] = (string)r[1];
            t.Columns.Add("ShiftDate", typeof(DateTime)); t.Columns.Add("ShiftId", typeof(int)); t.Columns.Add("ShiftName", typeof(string)); t.Columns.Add("CurrentShift", typeof(int));
            bool hasCrew = CrewShiftFnInstalled();
            if (!t.Columns.Contains("CrewCode")) t.Columns.Add("CrewCode", typeof(string));
            if (!t.Columns.Contains("CrewName")) t.Columns.Add("CrewName", typeof(string));
            var crewCache = hasCrew ? new Dictionary<Tuple<DateTime, int>, Tuple<string, string>>() : null;
            string cr = hasCrew ? CrewParam(c) : null;
            DateTime curD; int curId; WorkCalendar.ShiftOf(DateTime.Now, out curD, out curId);
            for (int i = t.Rows.Count - 1; i >= 0; i--)
            {
                var r = t.Rows[i]; DateTime d; int id; string nm;
                WorkCalendar.ShiftOf((DateTime)r["EndTime"], out d, out id);
                if (d < from || d >= to) { t.Rows.RemoveAt(i); continue; }
                r["ShiftDate"] = d; r["ShiftId"] = id; r["ShiftName"] = names.TryGetValue(id, out nm) ? nm : "Ca " + id; r["CurrentShift"] = d == curD && id == curId ? 1 : 0;
                if (hasCrew)
                {
                    Tuple<string, string> cv = null;
                    if (id > 0)
                    {
                        var key = Tuple.Create(d, id);
                        if (!crewCache.TryGetValue(key, out cv))
                        {
                            var dtC = Sql.Query("SELECT TOP (1) fn.CrewCode, c.Name AS CrewName FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode", "@d", d, "@s", id);
                            cv = dtC.Rows.Count > 0
                                ? Tuple.Create(dtC.Rows[0]["CrewCode"] == DBNull.Value ? null : Convert.ToString(dtC.Rows[0]["CrewCode"]),
                                               dtC.Rows[0]["CrewName"] == DBNull.Value ? null : Convert.ToString(dtC.Rows[0]["CrewName"]))
                                : Tuple.Create((string)null, (string)null);
                            crewCache[key] = cv;
                        }
                    }
                    if (cr != null && !string.Equals(cv != null ? cv.Item1 : null, cr, StringComparison.OrdinalIgnoreCase))
                    { t.Rows.RemoveAt(i); continue; }
                    r["CrewCode"] = cv != null && cv.Item1 != null ? (object)cv.Item1 : DBNull.Value;
                    r["CrewName"] = cv != null && cv.Item2 != null ? (object)cv.Item2 : DBNull.Value;
                }
            }
            return t;
        }

        /// <summary>Số lần dừng chưa có lý do (cho số đỏ trên menu) + cần bổ sung chi tiết + dừng ngắn không cần lý do + ngưỡng đang dùng.</summary>
        static object DowntimePending(Ctx c)
        {
            int minM, run; DtCfg(out minM, out run);       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            bool skipHol = SysSettings.Bool("holidaySkipNotify");
            bool det = AgentApi.HasDetailCols();
            long detSec = DtDetailSec();
            string cte = det
                ? DtGroupSql.Replace("e.ReasonCode, e.Note, ", "e.ReasonCode, e.Note, e.ReasonL2Json, e.WorkflowStatus, ")
                            .Replace("MAX(CASE WHEN RN = 1 THEN Note END) AS Note", "MAX(CASE WHEN RN = 1 THEN Note END) AS Note, MAX(ReasonL2Json) AS ReasonL2Json")
                : DtGroupSql;
            string extraCols = det ? ", ReasonCode, Note, ReasonL2Json" : "";
            var t = Sql.Query(cte +
                "SELECT StartTime, EndTime, StopSec, NoReason" + extraCols + " FROM a WHERE a.EndTime >= @f",
                "@f", DtFrom(c, DateTime.Now.AddHours(-24)), "@m", (object)c.QInt("machine"), "@run", run, "@incOff", DtIncludeOffline() ? 1 : 0);
            int pend = 0, needDet = 0, lng = 0, sht = 0; DateTime sf = DtShiftFrom();
            long pendSec = 0, lngSec = 0, shtSec = 0, minSec = (long)minM * 60;
            foreach (DataRow r in t.Rows)
            {
                long rawSec = Convert.ToInt64(r["StopSec"]);
                long effSec = skipHol ? Math.Min(rawSec, (long)Math.Round(WorkCalendar.WorkingSeconds((DateTime)r["StartTime"], (DateTime)r["EndTime"]))) : rawSec;
                if (skipHol && effSec <= 0) continue;
                bool noR = Convert.ToInt32(r["NoReason"]) > 0;
                if (effSec >= minSec)
                {
                    lng++; lngSec += effSec;
                    if ((DateTime)r["EndTime"] >= sf)
                    {
                        if (noR) { pend++; pendSec += effSec; }
                        else if (det)
                        {
                            string rc = (r["ReasonCode"] as string ?? "").Trim();
                            string rl2 = (r["ReasonL2Json"] as string ?? "").Trim();
                            string nt = (r["Note"] as string ?? "").Trim();
                            bool isInc = rc == "MAYHONG" || rc == "KHUON" || rc == "CHATLUONG" || rc == "KHAC";
                            bool missDet = (isInc && detSec > 0 && rawSec >= detSec && (rl2 == "" || rl2 == "[]") && nt.Length < 5)
                                        || (rc == "DUNGNGAN" && rawSec >= 900);
                            if (missDet) { pend++; needDet++; pendSec += effSec; }
                        }
                    }
                }
                else { sht++; shtSec += effSec; }
            }
            return Json.Obj("minMinutes", minM, "runSec", run,
                            "pending", pend, "needDetail", needDet, "pendingMinutes", Math.Round(pendSec / 60m, 1),
                            "longCount", lng, "longMinutes", Math.Round(lngSec / 60m, 1),
                            "shortCount", sht, "shortMinutes", Math.Round(shtSec / 60m, 1));
        }

        static object DowntimeSettingsSave(Ctx c)
        {
            if (c.Session.Role < Role.Admin) throw new ApiException(403, "Chỉ Quản trị được đổi ngưỡng hỏi lý do dừng.");
            int min, run;
            if (!int.TryParse(c.Need("minMinutes"), out min) || min < 1 || min > 240) throw new ApiException(400, "Ngưỡng hỏi lý do: 1 – 240 phút.");
            if (!int.TryParse(c.Need("runSec"), out run) || run < 0 || run > 1800) throw new ApiException(400, "Chạy lại để tách lần dừng: 0 – 1800 giây.");
            string v = "{\"minMinutes\":" + min + ",\"runSec\":" + run + "}";
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'Downtime'; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'Downtime', @v, SYSDATETIME(), @u);", "@v", v, "@u", c.Session.UserName);
            c.Audit("Đổi ngưỡng lý do dừng", "hỏi lý do từ " + min + " phút, tách lần dừng khi chạy lại >= " + run + " giây");
            return null;
        }

        static List<long> ResolveDowntimeTargetIds(Ctx c, out string logDesc, out long logId)
        {
            logDesc = "";
            logId = 0;
            object logObj;
            if (c.Body.TryGetValue("logId", out logObj) && logObj != null && Convert.ToString(logObj) != "")
                long.TryParse(Convert.ToString(logObj, CultureInfo.InvariantCulture), out logId);
            if (logId > 0)
            {
                string mc;
                var resolved = DowntimeLog.ResolveEventIds(logId, out mc);
                logDesc = "lịch sử #" + logId + (mc != "" ? " (" + mc + ")" : "") + ", ";
                return resolved;
            }
            object idsObj;
            var ids = c.Body.TryGetValue("ids", out idsObj) ? idsObj as List<object> : null;
            if (ids == null || ids.Count == 0) throw new ApiException(400, "Chưa chọn dòng nào.");
            if (ids.Count > 20000) throw new ApiException(400, "Chọn quá nhiều – tối đa 20 000 lần dừng mỗi lần gán.");   // 1 lần dừng gộp có thể gồm hàng trăm sự kiện (19/11)
            var list = new List<long>(ids.Count);
            foreach (var o in ids) list.Add(Convert.ToInt64(o));
            return list;
        }

        // ================================================================== nhập liệu
        static object SetReason(Ctx c)
        {
            string reason = c.Need("reason");
            string logDesc;
            long logId;
            var list = ResolveDowntimeTargetIds(c, out logDesc, out logId);
            string note = c.S("note", "");
            object rl2Obj;
            int rl2Count;
            string rl2Json = AgentApi.NormalizeReasonL2(c.Body.TryGetValue("reasonL2", out rl2Obj) ? rl2Obj : null, out rl2Count);
            string wfStatus = AgentApi.NormalizeWorkflow(c.S("workflowStatus", ""));
            if (reason == "KHAC" && note.Trim().Length < 5 && rl2Count == 0)
                throw new ApiException(400, "Lý do Khác: bắt buộc nhập ghi chú (từ 5 ký tự).");   // anh Sơn 02/12/2026 + 06/12/2026
            // 03/12/2026 (D3.4): kiểm mã lý do tồn tại trước; ghi nhật ký + cập nhật StatusEvent trong 1 giao dịch (lỗi giữa chừng → ROLLBACK cả hai)
            var rInfo = Sql.Query("SELECT Name, IsPlanned FROM dbo.StopReason WHERE Code = @c", "@c", reason);
            if (rInfo.Rows.Count == 0) throw new ApiException(400, "Lý do dừng \"" + reason + "\" không có trong danh mục.");
            string reasonName = Convert.ToString(rInfo.Rows[0]["Name"]);
            bool isPlanned = Convert.ToBoolean(rInfo.Rows[0]["IsPlanned"]);
            string noteVal = note.Trim() == "" ? null : (note.Trim().Length > 200 ? note.Trim().Substring(0, 200) : note.Trim());
            string who = c.Session.UserName;

            // Tính khoảng [MIN(StartTime), MAX(EndTime)] và tổng StopSec trước khi lưu (vừa kiểm ngưỡng chi tiết, vừa dùng tính lại OEE)
            var span = Sql.Query(
                "SELECT MIN(e.StartTime) AS MinStart, MAX(ISNULL(nx.StartTime, SYSDATETIME())) AS MaxEnd, " +
                "  SUM(DATEDIFF(second, e.StartTime, ISNULL(nx.StartTime, SYSDATETIME()))) AS StopSec " +
                "FROM dbo.StatusEvent e " +
                "OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n " +
                "  WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)) " +
                "  ORDER BY n.StartTime, n.Id) nx " +
                "WHERE e.Status IN (0, 2, 3) AND e.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                "@ids", string.Join(",", list.Take(20000)));
            long stopSec = (span.Rows.Count == 1 && !(span.Rows[0]["StopSec"] is DBNull)) ? Convert.ToInt64(span.Rows[0]["StopSec"]) : 0;
            if (reason == "DUNGNGAN" && stopSec >= 15 * 60L)
            {
                throw new ApiException(400, "Lần dừng từ 15 phút trở lên không thể chọn 'Dừng ngắn' — hãy chọn đúng lý do dừng.");
            }
            int detailMin = SysSettings.Int("dtDetailMinMinutes");
            if (!isPlanned && reason != "DUNGNGAN" && detailMin > 0 && stopSec >= detailMin * 60L
                && rl2Count == 0 && (noteVal == null || noteVal.Length < 5))
            {
                throw new ApiException(400, "Dừng sự cố từ " + detailMin + " phút trở lên: bắt buộc chọn ít nhất 1 chi tiết cấp 2 hoặc nhập ghi chú (từ 5 ký tự).");
            }

            bool hasDetail = AgentApi.HasDetailCols();
            if (!Access.Allowed("downtime", Access.AccessAction.Edit, c.Session.Role, c.Session.UserName))
            {
                string detCheck = hasDetail
                    ? "AND NOT ((ReasonCode IN ('MAYHONG','KHUON','CHATLUONG','KHAC') AND @detSec > 0 AND @stopSec >= @detSec " +
                      "AND ISNULL(LTRIM(RTRIM(ReasonL2Json)), N'') IN (N'', N'[]') AND LEN(LTRIM(RTRIM(ISNULL(Note, N'')))) < 5) " +
                      "OR (ReasonCode = 'DUNGNGAN' AND @stopSec >= 900))"
                    : "";
                int alreadySet = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.StatusEvent WHERE Status IN (0, 2, 3) AND ReasonCode IS NOT NULL " + detCheck +
                    " AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                    "@detSec", detailMin * 60L, "@stopSec", stopSec, "@ids", string.Join(",", list.Take(20000))));
                if (alreadySet > 0)
                    Access.RequireEdit("downtime", c, "Tài khoản chỉ có quyền Nhập mới / bổ sung chi tiết, không được sửa lý do dừng đã gán đầy đủ.");
            }
            string allIdsCsv = string.Join(",", list);
            Sql.Tx(tx =>
            {
                DowntimeLog.DeleteForEventsTx(tx, allIdsCsv, logId);
                DowntimeLog.WriteTx(tx, allIdsCsv, reason, noteVal, who, "manual", false, rl2Json, wfStatus);
                for (int i = 0; i < list.Count; i += 1000)
                {
                    if (hasDetail)
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, ReasonL2Json = @rl2, WorkflowStatus = @wf, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@r", reason, "@n", noteVal, "@rl2", rl2Json, "@wf", wfStatus, "@u", who,
                                "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                    else
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@r", reason, "@n", noteVal, "@u", who,
                                "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                }
            });
            AgentApi.PushDowntimeEvent(list, reason, reasonName, isPlanned, rl2Json, wfStatus, noteVal, who, c.Session.Role);
            if (span.Rows.Count == 1 && span.Rows[0]["MinStart"] is DateTime)
            {
                DateTime a = (DateTime)span.Rows[0]["MinStart"], b = span.Rows[0]["MaxEnd"] is DateTime ? (DateTime)span.Rows[0]["MaxEnd"] : DateTime.Now;
                AnalysisApi.RecalcOee(a.AddDays(-1), b);
            }
            c.Audit("Gán lý do dừng", logDesc + (c.S("groups", "") != "" ? c.S("groups", "") + " lần dừng, " : "") + list.Count + " sự kiện → " + reason + (wfStatus != null ? " [" + wfStatus + "]" : ""));
            return null;
        }

        static object ClearReason(Ctx c)
        {
            Access.RequireEdit("downtime", c, "Tài khoản không có quyền xóa lý do dừng đã gán.");
            string logDesc;
            long logId;
            var list = ResolveDowntimeTargetIds(c, out logDesc, out logId);
            string who = c.Session.UserName;
            string idsCsv = string.Join(",", list.Take(20000));
            var span = Sql.Query(
                "SELECT MIN(e.StartTime) AS MinStart, MAX(ISNULL(nx.StartTime, SYSDATETIME())) AS MaxEnd " +
                "FROM dbo.StatusEvent e " +
                "OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n " +
                "  WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)) " +
                "  ORDER BY n.StartTime, n.Id) nx " +
                "WHERE e.Status IN (0, 2, 3) AND e.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                "@ids", idsCsv);
            bool hasDetail = AgentApi.HasDetailCols();
            Sql.Tx(tx =>
            {
                DowntimeLog.DeleteForEventsTx(tx, idsCsv, logId);
                for (int i = 0; i < list.Count; i += 1000)
                {
                    if (hasDetail)
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, ReasonL2Json = NULL, WorkflowStatus = NULL, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@u", who, "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                    else
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@u", who, "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                }
            });
            if (span.Rows.Count == 1 && span.Rows[0]["MinStart"] is DateTime)
            {
                DateTime a = (DateTime)span.Rows[0]["MinStart"], b = span.Rows[0]["MaxEnd"] is DateTime ? (DateTime)span.Rows[0]["MaxEnd"] : DateTime.Now;
                AnalysisApi.RecalcOee(a.AddDays(-1), b);
            }
            c.Audit("Xóa lý do dừng", logDesc + list.Count + " sự kiện");
            return Json.Obj("ok", true, "cleared", list.Count);
        }
    }
}
