using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Báo cáo dừng máy chưa gán lý do theo ca và chi tiết họp kỹ thuật (tách từ Api.Downtime.cs).</summary>
    internal static partial class Api
    {
        class ShiftPart
        {
            public DateTime ShiftDate;
            public int ShiftId;
            public DateTime CaStart, CaEnd;
            public DateTime PartStart, PartEnd;
        }

        class UnassignedCacheEntry
        {
            public DateTime At;
            public object Data;
        }

        static readonly object _unassignedCacheLock = new object();
        static readonly Dictionary<string, UnassignedCacheEntry> _unassignedCache = new Dictionary<string, UnassignedCacheEntry>();

        /// <summary>Tính khung giờ [s, e) của ca (shiftDate, shiftId) từ dbo.Shift (ca qua nửa đêm thì e cộng 1 ngày).</summary>
        static bool ShiftBounds(DateTime shiftDate, int shiftId, out DateTime s, out DateTime e, Dictionary<int, Tuple<TimeSpan, TimeSpan>> cache = null)
        {
            if (cache != null)
            {
                Tuple<TimeSpan, TimeSpan> tv;
                if (shiftId > 0 && cache.TryGetValue(shiftId, out tv))
                {
                    s = shiftDate.Date.Add(tv.Item1);
                    e = tv.Item2 > tv.Item1 ? shiftDate.Date.Add(tv.Item2) : shiftDate.Date.AddDays(1).Add(tv.Item2);
                    return true;
                }
                s = shiftDate.Date;
                e = shiftDate.Date.AddDays(1);
                return false;
            }
            if (shiftId > 0)
            {
                var dt = Sql.Query("SELECT StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @s", "@s", shiftId);
                if (dt.Rows.Count > 0 && dt.Rows[0]["StartTime"] != DBNull.Value && dt.Rows[0]["EndTime"] != DBNull.Value)
                {
                    TimeSpan st = (TimeSpan)dt.Rows[0]["StartTime"];
                    TimeSpan et = (TimeSpan)dt.Rows[0]["EndTime"];
                    s = shiftDate.Date.Add(st);
                    e = et > st ? shiftDate.Date.Add(et) : shiftDate.Date.AddDays(1).Add(et);
                    return true;
                }
            }
            s = shiftDate.Date;
            e = shiftDate.Date.AddDays(1);
            return false;
        }

        static DateTime? NextShiftStartAfter(DateTime ts, Dictionary<int, Tuple<TimeSpan, TimeSpan>> shiftTimes)
        {
            DateTime? best = null;
            foreach (var kv in shiftTimes)
            {
                for (int off = 0; off <= 2; off++)
                {
                    DateTime cand = ts.Date.AddDays(off).Add(kv.Value.Item1);
                    if (cand > ts && (!best.HasValue || cand < best.Value)) best = cand;
                }
            }
            return best;
        }

        static List<ShiftPart> SplitIntoShiftParts(DateTime startTime, DateTime endTime, Dictionary<int, Tuple<TimeSpan, TimeSpan>> shiftTimes)
        {
            var parts = new List<ShiftPart>();
            if (endTime <= startTime) return parts;
            DateTime cur = startTime;
            for (int iter = 0; iter < 500 && cur < endTime; iter++)
            {
                DateTime d; int id;
                WorkCalendar.ShiftOf(cur, out d, out id);
                DateTime caS, caE;
                ShiftBounds(d, id, out caS, out caE, shiftTimes);
                if (caE <= cur)
                {
                    DateTime? ns = NextShiftStartAfter(cur, shiftTimes);
                    if (!ns.HasValue || ns.Value >= endTime) break;
                    cur = ns.Value;
                    continue;
                }
                DateTime ps = startTime > caS ? startTime : caS;
                DateTime pe = endTime < caE ? endTime : caE;
                if (pe > ps)
                    parts.Add(new ShiftPart { ShiftDate = d, ShiftId = id, CaStart = caS, CaEnd = caE, PartStart = ps, PartEnd = pe });
                if (caE >= endTime) break;
                DateTime nextCur = caE;
                DateTime nd; int nid;
                WorkCalendar.ShiftOf(nextCur, out nd, out nid);
                if (nd == d && nid == id)
                {
                    DateTime? ns = NextShiftStartAfter(nextCur, shiftTimes);
                    if (!ns.HasValue || ns.Value >= endTime) break;
                    nextCur = ns.Value;
                }
                cur = nextCur;
            }
            return parts;
        }

        static Dictionary<int, long> QueryUnassignedPartSeconds(string idsCsv, List<ShiftPart> parts)
        {
            var res = new Dictionary<int, long>();
            if (string.IsNullOrWhiteSpace(idsCsv) || parts.Count == 0) return res;
            var arr = new List<object>(parts.Count);
            for (int i = 0; i < parts.Count; i++)
            {
                arr.Add(Json.Obj(
                    "i", i,
                    "s", parts[i].PartStart.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
                    "e", parts[i].PartEnd.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)));
            }
            var dt = Sql.Query(
                ";WITH Ids AS (" +
                "    SELECT DISTINCT TRY_CAST(value AS bigint) AS Id" +
                "    FROM STRING_SPLIT(@ids, ',')" +
                "    WHERE TRY_CAST(value AS bigint) IS NOT NULL" +
                "), Ev AS (" +
                "    SELECT e.StartTime, ISNULL(nx.StartTime, SYSDATETIME()) AS EndTime" +
                "    FROM dbo.StatusEvent e" +
                "    JOIN Ids i ON i.Id = e.Id" +
                "    OUTER APPLY (" +
                "        SELECT MIN(n.StartTime) AS StartTime FROM dbo.StatusEvent n" +
                "        WHERE n.MachineId = e.MachineId AND n.StartTime >= e.StartTime AND (n.StartTime > e.StartTime OR n.Id > e.Id)" +
                "    ) nx" +
                "    WHERE e.ReasonCode IS NULL" +
                "), Parts AS (" +
                "    SELECT idx, ps, pe FROM OPENJSON(@parts) WITH (idx int '$.i', ps datetime2 '$.s', pe datetime2 '$.e')" +
                ") " +
                "SELECT p.idx, ISNULL(SUM(CASE WHEN ev.EndTime > ev.StartTime AND ev.EndTime > p.ps AND ev.StartTime < p.pe " +
                "    THEN CAST(DATEDIFF(second, CASE WHEN ev.StartTime < p.ps THEN p.ps ELSE ev.StartTime END, CASE WHEN ev.EndTime > p.pe THEN p.pe ELSE ev.EndTime END) AS bigint) ELSE 0 END), 0) AS PartSec " +
                "FROM Parts p LEFT JOIN Ev ev ON ev.EndTime > p.ps AND ev.StartTime < p.pe " +
                "GROUP BY p.idx",
                "@ids", idsCsv, "@parts", Json.Write(arr));
            foreach (DataRow r in dt.Rows)
                res[Convert.ToInt32(r["idx"])] = r["PartSec"] is DBNull ? 0L : Convert.ToInt64(r["PartSec"]);
            return res;
        }

        static Dictionary<int, long> QueryLatePartSeconds(List<Tuple<int, ShiftPart>> items, int incOff)
        {
            var res = new Dictionary<int, long>();
            for (int offset = 0; offset < items.Count; offset += 400)
            {
                int count = Math.Min(400, items.Count - offset);
                var arr = new List<object>(count);
                for (int k = 0; k < count; k++)
                {
                    int idx = offset + k;
                    arr.Add(Json.Obj(
                        "i", idx,
                        "m", items[idx].Item1,
                        "s", items[idx].Item2.PartStart.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
                        "e", items[idx].Item2.PartEnd.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)));
                }
                var dt = Sql.Query(
                    ";WITH Parts AS (" +
                    "    SELECT idx, mid, ps, pe FROM OPENJSON(@parts) WITH (idx int '$.i', mid int '$.m', ps datetime2 '$.s', pe datetime2 '$.e')" +
                    "), MachRange AS (" +
                    "    SELECT mid, MIN(ps) AS MinPs, MAX(pe) AS MaxPe FROM Parts GROUP BY mid" +
                    "), MachFloor AS (" +
                    "    SELECT mr.mid, mr.MinPs, mr.MaxPe, fl.StartTime AS FloorTs" +
                    "    FROM MachRange mr" +
                    "    OUTER APPLY (SELECT TOP (1) b.StartTime FROM dbo.StatusEvent b WHERE b.MachineId = mr.mid AND b.StartTime <= mr.MinPs ORDER BY b.StartTime DESC, b.Id DESC) fl" +
                    "), Raw AS (" +
                    "    SELECT e.Id, e.MachineId, e.StartTime, e.Status" +
                    "    FROM MachFloor mf" +
                    "    JOIN dbo.StatusEvent e ON e.MachineId = mf.mid" +
                    "    WHERE e.StartTime >= ISNULL(mf.FloorTs, mf.MinPs) AND e.StartTime < mf.MaxPe" +
                    "), Lw AS (" +
                    "    SELECT MachineId, StartTime, Status, ISNULL(LEAD(StartTime) OVER (PARTITION BY MachineId ORDER BY StartTime, Id), SYSDATETIME()) AS EndTime FROM Raw" +
                    "), Ev AS (" +
                    "    SELECT MachineId, StartTime, EndTime FROM Lw WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)" +
                    ") " +
                    "SELECT p.idx, ISNULL(SUM(CASE WHEN ev.EndTime > ev.StartTime AND ev.EndTime > p.ps AND ev.StartTime < p.pe " +
                    "    THEN CAST(DATEDIFF(second, CASE WHEN ev.StartTime < p.ps THEN p.ps ELSE ev.StartTime END, CASE WHEN ev.EndTime > p.pe THEN p.pe ELSE ev.EndTime END) AS bigint) ELSE 0 END), 0) AS PartSec " +
                    "FROM Parts p LEFT JOIN Ev ev ON ev.MachineId = p.mid AND ev.EndTime > p.ps AND ev.StartTime < p.pe " +
                    "GROUP BY p.idx",
                    "@parts", Json.Write(arr), "@incOff", incOff);
                foreach (DataRow r in dt.Rows)
                    res[Convert.ToInt32(r["idx"])] = r["PartSec"] is DBNull ? 0L : Convert.ToInt64(r["PartSec"]);
            }
            return res;
        }

        static Tuple<string, string> ResolveCrewCached(bool hasCrew, DateTime shiftDate, int shiftId, Dictionary<Tuple<DateTime, int>, Tuple<string, string>> crewCache)
        {
            if (!hasCrew || shiftId <= 0) return Tuple.Create((string)null, (string)null);
            var key = Tuple.Create(shiftDate, shiftId);
            Tuple<string, string> cv;
            if (!crewCache.TryGetValue(key, out cv))
            {
                var dtC = Sql.Query("SELECT TOP (1) fn.CrewCode, c.Name AS CrewName FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode", "@d", shiftDate, "@s", shiftId);
                cv = dtC.Rows.Count > 0
                    ? Tuple.Create(dtC.Rows[0]["CrewCode"] == DBNull.Value ? null : Convert.ToString(dtC.Rows[0]["CrewCode"]),
                                   dtC.Rows[0]["CrewName"] == DBNull.Value ? null : Convert.ToString(dtC.Rows[0]["CrewName"]))
                    : Tuple.Create((string)null, (string)null);
                crewCache[key] = cv;
            }
            return cv;
        }

        static Dictionary<Tuple<DateTime, int>, double> QueryShiftStopMinutes(List<Tuple<DateTime, int, DateTime, DateTime>> shiftWindows, int? machine, int incOff)
        {
            var res = new Dictionary<Tuple<DateTime, int>, double>();
            if (shiftWindows == null || shiftWindows.Count == 0) return res;
            DateTime now = DateTime.Now;
            var validKeys = new List<Tuple<DateTime, int>>();
            var arr = new List<object>();
            foreach (var sw in shiftWindows)
            {
                var key = Tuple.Create(sw.Item1, sw.Item2);
                DateTime caS = sw.Item3, caE = sw.Item4;
                DateTime caClip = caE < now ? caE : now;
                if (caClip <= caS)
                {
                    res[key] = 0.0;
                    continue;
                }
                int idx = validKeys.Count;
                validKeys.Add(key);
                arr.Add(Json.Obj(
                    "i", idx,
                    "s", caS.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
                    "e", caClip.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)));
            }
            if (arr.Count == 0) return res;
            var dt = Sql.Query(
                ";WITH Shifts AS (" +
                "    SELECT idx, cs, ce FROM OPENJSON(@shifts) WITH (idx int '$.i', cs datetime2 '$.s', ce datetime2 '$.e')" +
                "), Bounds AS (" +
                "    SELECT MIN(cs) AS MinCs, MAX(ce) AS MaxCe FROM Shifts" +
                "), FloorEv AS (" +
                "    SELECT m.MachineId, fl.StartTime AS FloorTs" +
                "    FROM dbo.Machine m" +
                "    CROSS JOIN Bounds b" +
                "    OUTER APPLY (SELECT TOP (1) st.StartTime FROM dbo.StatusEvent st WHERE st.MachineId = m.MachineId AND st.StartTime <= b.MinCs ORDER BY st.StartTime DESC, st.Id DESC) fl" +
                "    WHERE (@m IS NULL OR m.MachineId = @m)" +
                "), Raw AS (" +
                "    SELECT e.Id, e.MachineId, e.StartTime, e.Status" +
                "    FROM FloorEv f" +
                "    CROSS JOIN Bounds b" +
                "    JOIN dbo.StatusEvent e ON e.MachineId = f.MachineId" +
                "    WHERE e.StartTime >= ISNULL(f.FloorTs, b.MinCs) AND e.StartTime < b.MaxCe" +
                "), Lw AS (" +
                "    SELECT StartTime, Status, ISNULL(LEAD(StartTime) OVER (PARTITION BY MachineId ORDER BY StartTime, Id), SYSDATETIME()) AS EndTime FROM Raw" +
                "), Ev AS (" +
                "    SELECT StartTime, EndTime FROM Lw WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)" +
                ") " +
                "SELECT sh.idx, ISNULL(SUM(CASE WHEN ev.EndTime > ev.StartTime AND ev.EndTime > sh.cs AND ev.StartTime < sh.ce " +
                "    THEN CAST(DATEDIFF(second, CASE WHEN ev.StartTime < sh.cs THEN sh.cs ELSE ev.StartTime END, CASE WHEN ev.EndTime > sh.ce THEN sh.ce ELSE ev.EndTime END) AS bigint) ELSE 0 END), 0) AS TotalSec " +
                "FROM Shifts sh LEFT JOIN Ev ev ON ev.EndTime > sh.cs AND ev.StartTime < sh.ce " +
                "GROUP BY sh.idx",
                "@shifts", Json.Write(arr), "@m", (object)machine, "@incOff", incOff);
            foreach (DataRow r in dt.Rows)
            {
                int idx = Convert.ToInt32(r["idx"]);
                long totalSec = r["TotalSec"] is DBNull ? 0L : Convert.ToInt64(r["TotalSec"]);
                res[validKeys[idx]] = Math.Round(totalSec / 60.0, 1);
            }
            return res;
        }

        /// <summary>15/12/2026: Máy dừng liền nhiều ngày (không có đoạn chạy >= run giây trong khoảng lọc) thì lần dừng bắt đầu trước mốc f – truy vấn riêng từng máy lùi tới đoạn chạy dài gần nhất (tối đa dtInheritMaxDays ngày) rồi thay các dòng của máy đó.</summary>
        static DataTable DtMergeLookbackGroups(DataTable t, DateTime f, int? machine, int minM, int run)
        {
            int maxDays = Math.Max(2, Math.Min(93, SysSettings.Int("dtInheritMaxDays")));
            DateTime cap = f.AddDays(-maxDays);
            var lb = Sql.Query(
                "SELECT m.MachineId, b.StartTime AS B FROM dbo.Machine m " +
                "OUTER APPLY (SELECT TOP (1) e.StartTime FROM dbo.StatusEvent e " +
                "  WHERE e.MachineId = m.MachineId AND e.Status = 1 " +
                "    AND ISNULL((SELECT MIN(n.StartTime) FROM dbo.StatusEvent n WHERE n.MachineId = e.MachineId AND n.StartTime >= e.StartTime AND (n.StartTime > e.StartTime OR n.Id > e.Id)), SYSDATETIME()) >= DATEADD(second, @run, e.StartTime) " +
                "  ORDER BY e.StartTime DESC, e.Id DESC) b " +
                "WHERE (@m IS NULL OR m.MachineId = @m) AND EXISTS (SELECT 1 FROM dbo.StatusEvent x WHERE x.MachineId = m.MachineId AND x.StartTime >= @cap AND x.StartTime < @f)",
                "@f", f, "@cap", cap, "@run", run, "@m", (object)machine);
            DataTable merged = null;
            foreach (DataRow lr in lb.Rows)
            {
                int mid = Convert.ToInt32(lr["MachineId"]);
                DateTime b = lr["B"] == DBNull.Value ? cap : (DateTime)lr["B"];
                if (b < cap) b = cap;
                if (b >= f) continue;
                var tm = DtGroupsQuery(b.AddHours(12), mid, minM, true, new DateTime(2000, 1, 1), run, false);
                if (merged == null) merged = t.Clone();
                foreach (DataRow r in tm.Rows)
                    if ((DateTime)r["EndTime"] >= f) merged.ImportRow(r);
                for (int i = t.Rows.Count - 1; i >= 0; i--)
                    if (Convert.ToInt32(t.Rows[i]["MachineId"]) == mid) t.Rows.RemoveAt(i);
            }
            if (merged == null) return t;
            foreach (DataRow r in t.Rows) merged.ImportRow(r);
            return merged;
        }

        /// <summary>14/12/2026: Báo cáo lần dừng chưa gán lý do theo ca – cắt lần dừng tại giờ giao ca + dòng gán muộn + tổng dừng theo ca.</summary>
        static object DowntimeUnassigned(Ctx c)
        {
            DateTime from = c.QDate("from", DateTime.Today.AddDays(-7)).Date, to = c.QDate("to", DateTime.Today).Date.AddDays(1);
            if (from < DateTime.Today.AddDays(-93)) from = DateTime.Today.AddDays(-93);
            int? machine = c.QInt("machine");
            bool hasCrew = CrewShiftFnInstalled();
            string cr = hasCrew ? CrewParam(c) : null;
            string cacheKey = (c.QInt("minMinutes").HasValue ? "mm" + c.QInt("minMinutes").Value.ToString(CultureInfo.InvariantCulture) : "") + "|" + (machine.HasValue ? machine.Value.ToString(CultureInfo.InvariantCulture) : "") + "|" + (cr ?? "") + "|" + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            lock (_unassignedCacheLock)
            {
                UnassignedCacheEntry entry;
                if (_unassignedCache.TryGetValue(cacheKey, out entry) && (DateTime.Now - entry.At).TotalSeconds < 60)
                    return entry.Data;
            }

            int minM, run; DtCfg(out minM, out run);
            if (c.QInt("minMinutes").HasValue) minM = Math.Max(1, Math.Min(240, c.QInt("minMinutes").Value));       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            long minSec = Math.Max(0, minM) * 60L;
            bool skipHol = SysSettings.Bool("holidaySkipNotify");
            int incOff = DtIncludeOffline() ? 1 : 0;

            var names = new Dictionary<int, string>();
            var shiftTimes = new Dictionary<int, Tuple<TimeSpan, TimeSpan>>();
            foreach (DataRow sr in Sql.Query("SELECT ShiftId, Name, StartTime, EndTime FROM dbo.Shift").Rows)
            {
                int sid = Convert.ToInt32(sr["ShiftId"]);
                names[sid] = Convert.ToString(sr["Name"]);
                if (sr["StartTime"] != DBNull.Value && sr["EndTime"] != DBNull.Value)
                    shiftTimes[sid] = Tuple.Create((TimeSpan)sr["StartTime"], (TimeSpan)sr["EndTime"]);
            }

            var crewCache = hasCrew ? new Dictionary<Tuple<DateTime, int>, Tuple<string, string>>() : null;
            DateTime curD; int curId; WorkCalendar.ShiftOf(DateTime.Now, out curD, out curId);

            var t = DtGroupsQuery(from.AddHours(-12), machine, minM, true, new DateTime(2000, 1, 1), run, false);
            t = DtMergeLookbackGroups(t, from.AddHours(-12), machine, minM, run);
            var outRows = new List<Dictionary<string, object>>();

            foreach (DataRow r in t.Rows)
            {
                DateTime st = (DateTime)r["StartTime"], en = (DateTime)r["EndTime"];
                var parts = SplitIntoShiftParts(st, en, shiftTimes);
                if (parts.Count == 0) continue;

                double totalMin = r["Minutes"] is DBNull ? 0.0 : Convert.ToDouble(r["Minutes"], CultureInfo.InvariantCulture);
                int origOngoing = r["Ongoing"] is DBNull ? 0 : Convert.ToInt32(r["Ongoing"]);
                int noReason = r["NoReason"] is DBNull ? 0 : Convert.ToInt32(r["NoReason"]);
                int events = r["Events"] is DBNull ? 0 : Convert.ToInt32(r["Events"]);
                bool useWholeGroup = parts.Count == 1 && noReason == events && parts[0].PartStart == st && parts[0].PartEnd == en;

                Dictionary<int, long> partSecs = null;
                if (!useWholeGroup)
                {
                    bool anyInScope = false;
                    foreach (var p in parts)
                    {
                        if (p.ShiftDate < from || p.ShiftDate >= to) continue;
                        if (cr != null)
                        {
                            var cv = ResolveCrewCached(hasCrew, p.ShiftDate, p.ShiftId, crewCache);
                            if (!string.Equals(cv.Item1, cr, StringComparison.OrdinalIgnoreCase)) continue;
                        }
                        anyInScope = true;
                        break;
                    }
                    if (!anyInScope) continue;
                    partSecs = QueryUnassignedPartSeconds(Convert.ToString(r["Ids"]), parts);
                }

                for (int idx = 0; idx < parts.Count; idx++)
                {
                    var p = parts[idx];
                    if (p.ShiftDate < from || p.ShiftDate >= to) continue;
                    var cv = ResolveCrewCached(hasCrew, p.ShiftDate, p.ShiftId, crewCache);
                    if (cr != null && !string.Equals(cv.Item1, cr, StringComparison.OrdinalIgnoreCase)) continue;

                    long partSec = useWholeGroup
                        ? (long)Math.Round(totalMin * 60.0)
                        : (partSecs.ContainsKey(idx) ? partSecs[idx] : 0L);
                    if (partSec < minSec) continue;
                    if (skipHol && WorkCalendar.WorkingSeconds(p.PartStart, p.PartEnd) < minSec) continue;

                    var row = new Dictionary<string, object>();
                    foreach (DataColumn col in t.Columns)
                    {
                        object v = r[col];
                        row[col.ColumnName] = v == DBNull.Value ? null : v;
                    }
                    string nm;
                    row["PartStart"] = p.PartStart;
                    row["PartEnd"] = p.PartEnd;
                    row["TotalMinutes"] = totalMin;
                    row["Minutes"] = useWholeGroup ? totalMin : Math.Round(partSec / 60.0, 1);
                    row["FromPrev"] = st < p.CaStart ? 1 : 0;
                    row["ToNext"] = en > p.CaEnd ? 1 : 0;
                    row["Ongoing"] = (idx == parts.Count - 1) ? origOngoing : 0;
                    row["Status"] = "CHUA";
                    row["ShiftDate"] = p.ShiftDate;
                    row["ShiftId"] = p.ShiftId;
                    row["ShiftName"] = names.TryGetValue(p.ShiftId, out nm) ? nm : "Ca " + p.ShiftId;
                    row["CurrentShift"] = (p.ShiftDate == curD && p.ShiftId == curId) ? 1 : 0;
                    row["CrewCode"] = cv.Item1;
                    row["CrewName"] = cv.Item2;
                    row["AssignedAt"] = null;
                    row["AssignedBy"] = null;
                    outRows.Add(row);
                }
            }

            if (DowntimeLog.Installed())
            {
                bool hasUpperTs = to.AddDays(-1) >= DateTime.Today;
                string muonSql =
                    "SELECT l.Id, l.Ts, l.UserName, l.MachineId, m.Code AS Machine, l.StartTime, l.EndTime, l.StopSec, l.NewReason, sr.Name AS ReasonName, l.Note " +
                    "FROM dbo.DowntimeReasonLog l " +
                    "JOIN dbo.Machine m ON m.MachineId = l.MachineId " +
                    "LEFT JOIN dbo.StopReason sr ON sr.Code = l.NewReason " +
                    "WHERE l.OldReason IS NULL AND l.Source = 'manual' AND ISNULL(l.NewReason, '') <> '' " +
                    "  AND (@m IS NULL OR l.MachineId = @m) " +
                    "  AND l.Ts >= @tsFrom" + (hasUpperTs ? " AND l.Ts < @tsTo " : " ") +
                    "ORDER BY l.Ts ASC, l.Id ASC";
                var muonLog = hasUpperTs
                    ? Sql.Query(muonSql, "@m", (object)machine, "@tsFrom", from.AddDays(-1), "@tsTo", to.AddDays(1))
                    : Sql.Query(muonSql, "@m", (object)machine, "@tsFrom", from.AddDays(-1));

                var candLogs = new List<DataRow>();
                var candParts = new List<ShiftPart>();
                var candCrews = new List<Tuple<string, string>>();
                var candQueryItems = new List<Tuple<int, ShiftPart>>();

                foreach (DataRow lr in muonLog.Rows)
                {
                    DateTime ts = (DateTime)lr["Ts"];
                    DateTime st = (DateTime)lr["StartTime"];
                    DateTime en = lr["EndTime"] is DBNull ? ts : (DateTime)lr["EndTime"];
                    if (en <= st) continue;
                    int mid = Convert.ToInt32(lr["MachineId"]);
                    var parts = SplitIntoShiftParts(st, en, shiftTimes);
                    foreach (var p in parts)
                    {
                        if (ts < p.CaEnd) continue;
                        if (p.ShiftDate < from || p.ShiftDate >= to) continue;
                        var cv = ResolveCrewCached(hasCrew, p.ShiftDate, p.ShiftId, crewCache);
                        if (cr != null && !string.Equals(cv.Item1, cr, StringComparison.OrdinalIgnoreCase)) continue;
                        if (skipHol && WorkCalendar.WorkingSeconds(p.PartStart, p.PartEnd) < minSec) continue;
                        candLogs.Add(lr);
                        candParts.Add(p);
                        candCrews.Add(cv);
                        candQueryItems.Add(Tuple.Create(mid, p));
                    }
                }

                if (candQueryItems.Count > 0)
                {
                    var lateSecs = QueryLatePartSeconds(candQueryItems, incOff);
                    var seenMuon = new HashSet<Tuple<int, DateTime>>();
                    for (int i = 0; i < candLogs.Count; i++)
                    {
                        long partSec = lateSecs.ContainsKey(i) ? lateSecs[i] : 0L;
                        if (partSec < minSec) continue;
                        var lr = candLogs[i];
                        var p = candParts[i];
                        int mid = Convert.ToInt32(lr["MachineId"]);
                        DateTime psKey = new DateTime(p.PartStart.Year, p.PartStart.Month, p.PartStart.Day, p.PartStart.Hour, p.PartStart.Minute, p.PartStart.Second);
                        if (!seenMuon.Add(Tuple.Create(mid, psKey))) continue;

                        DateTime ts = (DateTime)lr["Ts"];
                        DateTime st = (DateTime)lr["StartTime"];
                        DateTime en = lr["EndTime"] is DBNull ? ts : (DateTime)lr["EndTime"];
                        double minVal = Math.Round(partSec / 60.0, 1);
                        double totalMinVal = lr["StopSec"] is DBNull ? minVal : Math.Round(Convert.ToDouble(lr["StopSec"], CultureInfo.InvariantCulture) / 60.0, 1);
                        string nm;
                        var row = new Dictionary<string, object>();
                        row["MachineId"] = mid;
                        row["Machine"] = lr["Machine"] == DBNull.Value ? null : Convert.ToString(lr["Machine"]);
                        row["StartTime"] = st;
                        row["EndTime"] = en;
                        row["PartStart"] = p.PartStart;
                        row["PartEnd"] = p.PartEnd;
                        row["Minutes"] = minVal;
                        row["TotalMinutes"] = totalMinVal;
                        row["FromPrev"] = st < p.CaStart ? 1 : 0;
                        row["ToNext"] = en > p.CaEnd ? 1 : 0;
                        row["Ongoing"] = 0;
                        row["Ids"] = "";
                        row["Status"] = "MUON";
                        row["ShiftDate"] = p.ShiftDate;
                        row["ShiftId"] = p.ShiftId;
                        row["ShiftName"] = names.TryGetValue(p.ShiftId, out nm) ? nm : "Ca " + p.ShiftId;
                        row["CurrentShift"] = (p.ShiftDate == curD && p.ShiftId == curId) ? 1 : 0;
                        row["CrewCode"] = candCrews[i].Item1;
                        row["CrewName"] = candCrews[i].Item2;
                        row["ReasonCode"] = lr["NewReason"] == DBNull.Value ? null : Convert.ToString(lr["NewReason"]);
                        row["ReasonName"] = lr["ReasonName"] == DBNull.Value ? null : Convert.ToString(lr["ReasonName"]);
                        row["Note"] = lr["Note"] == DBNull.Value ? null : Convert.ToString(lr["Note"]);
                        row["AlarmText"] = null;
                        row["SuggestName"] = null;
                        row["AssignedAt"] = ts;
                        row["AssignedBy"] = lr["UserName"] == DBNull.Value ? null : Convert.ToString(lr["UserName"]);
                        outRows.Add(row);
                    }
                }
            }

            outRows.Sort((a, b) =>
            {
                int cmp = DateTime.Compare((DateTime)b["PartStart"], (DateTime)a["PartStart"]);
                if (cmp != 0) return cmp;
                cmp = string.Compare(Convert.ToString(a["Machine"] ?? ""), Convert.ToString(b["Machine"] ?? ""), StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;
                return string.Compare(Convert.ToString(a["Status"] ?? ""), Convert.ToString(b["Status"] ?? ""), StringComparison.OrdinalIgnoreCase);
            });

            var shiftKeys = new HashSet<Tuple<DateTime, int>>();
            foreach (var row in outRows)
                shiftKeys.Add(Tuple.Create((DateTime)row["ShiftDate"], Convert.ToInt32(row["ShiftId"])));

            var orderedShiftKeys = shiftKeys.OrderByDescending(x => x.Item1).ThenByDescending(x => x.Item2).ToList();
            var shiftWindows = new List<Tuple<DateTime, int, DateTime, DateTime>>(orderedShiftKeys.Count);
            foreach (var sk in orderedShiftKeys)
            {
                DateTime caS, caE;
                ShiftBounds(sk.Item1, sk.Item2, out caS, out caE, shiftTimes);
                shiftWindows.Add(Tuple.Create(sk.Item1, sk.Item2, caS, caE));
            }
            var shiftStopMap = QueryShiftStopMinutes(shiftWindows, machine, incOff);

            var shifts = new List<object>(orderedShiftKeys.Count);
            foreach (var sk in orderedShiftKeys)
            {
                double stopMin;
                shifts.Add(Json.Obj(
                    "ShiftDate", sk.Item1,
                    "ShiftId", sk.Item2,
                    "StopMinutes", shiftStopMap.TryGetValue(sk, out stopMin) ? stopMin : 0.0));
            }

            var result = Json.Obj("rows", outRows, "shifts", shifts);
            lock (_unassignedCacheLock)
            {
                if (_unassignedCache.Count > 200)
                {
                    DateTime now = DateTime.Now;
                    var expired = _unassignedCache.Where(kv => (now - kv.Value.At).TotalSeconds >= 60).Select(kv => kv.Key).ToList();
                    foreach (var k in expired) _unassignedCache.Remove(k);
                    if (_unassignedCache.Count > 200) _unassignedCache.Clear();
                }
                _unassignedCache[cacheKey] = new UnassignedCacheEntry { At = DateTime.Now, Data = result };
            }
            return result;
        }

        /// <summary>14/12/2026: Chi tiết 1 khoảng dừng chưa gán / gán muộn để họp ca (khuôn, đổi khuôn, cảnh báo, shot trước dừng, KHSX, ghi chú ca, lịch sử lý do).</summary>
        static object DowntimeUnassignedDetail(Ctx c)
        {
            int machine = NeedMachine(c);
            DateTime from, to;
            string fromRaw = c.Q("from"), toRaw = c.Q("to");
            if (string.IsNullOrWhiteSpace(fromRaw) || !DateTime.TryParse(fromRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out from))
                throw new ApiException(400, "Thiếu hoặc sai định dạng tham số from.");
            if (from.Kind == DateTimeKind.Utc) from = from.ToLocalTime();
            if (string.IsNullOrWhiteSpace(toRaw) || !DateTime.TryParse(toRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out to))
                throw new ApiException(400, "Thiếu hoặc sai định dạng tham số to.");
            if (to.Kind == DateTimeKind.Utc) to = to.ToLocalTime();
            if (to <= from) throw new ApiException(400, "Thời điểm 'to' phải sau 'from'.");
            if ((to - from).TotalDays > 31) throw new ApiException(400, "Khoảng thời gian chi tiết tối đa 31 ngày.");

            DateTime shiftDate;
            int shiftId;
            if (!string.IsNullOrWhiteSpace(c.Q("shiftDate")) && c.QInt("shiftId").HasValue)
            {
                shiftDate = c.QDate("shiftDate", from.Date).Date;
                shiftId = c.QInt("shiftId").Value;
            }
            else
            {
                WorkCalendar.ShiftOf(from, out shiftDate, out shiftId);
            }

            Dictionary<string, object> mold = null;
            int? moldId = null;
            object stdCycleSec = null;
            try
            {
                var dtMold = Sql.Query(
                    "WITH LastMc AS (" +
                    "    SELECT TOP (1) MoldId, StartTime FROM dbo.MoldChange WHERE MachineId = @m AND StartTime <= @f ORDER BY StartTime DESC, Id DESC" +
                    ") " +
                    "SELECT mc.MoldId, md.Code, md.ProductName, md.Model, md.Item, md.Cavity, md.StdCycleSec, mc.StartTime " +
                    "FROM LastMc mc JOIN dbo.Mold md ON md.MoldId = mc.MoldId WHERE mc.MoldId IS NOT NULL",
                    "@m", machine, "@f", from);
                if (dtMold.Rows.Count > 0)
                {
                    var mr = dtMold.Rows[0];
                    moldId = Convert.ToInt32(mr["MoldId"]);
                    stdCycleSec = mr["StdCycleSec"] == DBNull.Value ? null : mr["StdCycleSec"];
                    mold = Json.Obj(
                        "MoldId", moldId.Value,
                        "Code", mr["Code"] == DBNull.Value ? null : mr["Code"],
                        "ProductName", mr["ProductName"] == DBNull.Value ? null : mr["ProductName"],
                        "Model", mr["Model"] == DBNull.Value ? null : mr["Model"],
                        "Item", mr["Item"] == DBNull.Value ? null : mr["Item"],
                        "Cavity", mr["Cavity"] == DBNull.Value ? null : mr["Cavity"],
                        "StdCycleSec", stdCycleSec,
                        "StartTime", mr["StartTime"] == DBNull.Value ? null : mr["StartTime"]);
                }
            }
            catch { mold = null; moldId = null; stdCycleSec = null; }

            object moldChanges = new object[0];
            try
            {
                bool sm = SmedInstalled();
                moldChanges = Sql.Query(
                    sm
                        ? "SELECT mc.StartTime, md.Code AS MoldCode, mc.Note, mc.ChangeType, mc.Technician FROM dbo.MoldChange mc LEFT JOIN dbo.Mold md ON md.MoldId = mc.MoldId WHERE mc.MachineId = @m AND mc.StartTime >= @f AND mc.StartTime <= @t ORDER BY mc.StartTime DESC, mc.Id DESC"
                        : "SELECT mc.StartTime, md.Code AS MoldCode, mc.Note FROM dbo.MoldChange mc LEFT JOIN dbo.Mold md ON md.MoldId = mc.MoldId WHERE mc.MachineId = @m AND mc.StartTime >= @f AND mc.StartTime <= @t ORDER BY mc.StartTime DESC, mc.Id DESC",
                    "@m", machine, "@f", from.AddMinutes(-10), "@t", to.AddMinutes(10));
            }
            catch { moldChanges = new object[0]; }

            object alarms = new object[0];
            try
            {
                alarms = Sql.Query(
                    "SELECT TOP (50) StartTime, EndTime, AlarmNo, Message FROM dbo.AlarmLog " +
                    "WHERE MachineId = @m AND StartTime < @t AND ISNULL(EndTime, SYSDATETIME()) >= @f ORDER BY StartTime DESC",
                    "@m", machine, "@f", from, "@t", to);
            }
            catch { alarms = new object[0]; }

            object shots = new object[0];
            try
            {
                shots = Sql.Query(
                    "SELECT TOP (5) Ts, CycleTimeSec, @std AS StdCycleSec FROM dbo.Shot WHERE MachineId = @m AND Ts < @f ORDER BY Ts DESC",
                    "@m", machine, "@f", from, "@std", stdCycleSec ?? (object)DBNull.Value);
            }
            catch { shots = new object[0]; }

            object plan = new object[0];
            try
            {
                if (moldId.HasValue && shiftId > 0)
                {
                    plan = Sql.Query(
                        "SELECT ps.ItemCode, ps.Model, ps.Item, " +
                        "CAST(ROUND(SUM(CASE WHEN ISNULL(ps.Machines, 1) > 1 THEN 1.0 * ps.PlanQty / ps.Machines ELSE ps.PlanQty END), 0) AS INT) AS PlanQty " +
                        "FROM dbo.PlanShift ps JOIN dbo.PlanItemMold pim ON pim.ItemCode = ps.ItemCode " +
                        "WHERE pim.MoldId = @moldId AND ps.ShiftDate = @d AND ps.ShiftId = @s AND ps.PlanQty > 0 " +
                        "GROUP BY ps.ItemCode, ps.Model, ps.Item ORDER BY PlanQty DESC, ps.ItemCode",
                        "@moldId", moldId.Value, "@d", shiftDate, "@s", shiftId);
                }
            }
            catch { plan = new object[0]; }

            var notes = new List<object>();
            try
            {
                if (AgentApi.HasInbox())
                {
                    DateTime caS, caE;
                    ShiftBounds(shiftDate, shiftId, out caS, out caE);
                    string mcCode = Convert.ToString(Sql.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machine) ?? "");
                    var dtN = Sql.Query(
                        "SELECT TOP (10) CreatedAt, ActorName, PayloadJson, MachineCode FROM dbo.AgentEventInbox " +
                        "WHERE EventType = 'SHIFT_NOTE' AND CreatedAt >= @s AND CreatedAt < @e AND (MachineCode IS NULL OR MachineCode = @mc) " +
                        "ORDER BY CreatedAt DESC, EventId DESC",
                        "@s", caS, "@e", caE, "@mc", mcCode);
                    foreach (DataRow nr in dtN.Rows)
                    {
                        string noteText = "";
                        string pl = nr["PayloadJson"] == DBNull.Value ? null : Convert.ToString(nr["PayloadJson"]);
                        if (!string.IsNullOrWhiteSpace(pl))
                        {
                            var pd = MiniJson.Parse(pl) as Dictionary<string, object>;
                            object nv;
                            if (pd != null && pd.TryGetValue("note", out nv) && nv != null)
                                noteText = Convert.ToString(nv);
                        }
                        notes.Add(Json.Obj(
                            "CreatedAt", nr["CreatedAt"] == DBNull.Value ? null : nr["CreatedAt"],
                            "ActorName", nr["ActorName"] == DBNull.Value ? null : nr["ActorName"],
                            "Note", noteText,
                            "MachineCode", nr["MachineCode"] == DBNull.Value ? null : nr["MachineCode"]));
                    }
                }
            }
            catch { notes = new List<object>(); }

            object reasonLog = new object[0];
            try
            {
                if (DowntimeLog.Installed())
                {
                    reasonLog = Sql.Query(
                        "SELECT TOP (20) Ts, UserName, Source, OldReason, NewReason, Note FROM dbo.DowntimeReasonLog " +
                        "WHERE MachineId = @m AND StartTime < @t AND ISNULL(EndTime, Ts) >= @f ORDER BY Ts DESC, Id DESC",
                        "@m", machine, "@f", from, "@t", to);
                }
            }
            catch { reasonLog = new object[0]; }

            return Json.Obj(
                "mold", mold,
                "stdCycleSec", stdCycleSec,
                "moldChanges", moldChanges,
                "alarms", alarms,
                "shots", shots,
                "plan", plan,
                "notes", notes,
                "reasonLog", reasonLog);
        }
    }
}
