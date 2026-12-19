using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// API Quản lý KPI Thiết bị &amp; Độ tin cậy (OEE, MTBF, MTBR, MTBI, MTTR, MWT, Nhật ký hỏng hóc &amp; linh kiện, Snapshot 3-5 năm).
    /// </summary>
    internal static partial class KpiEquipApi
    {
        static readonly string[] ValidDrives = { "Điện hoàn toàn", "Thủy lực", "Hybrid" };
        static readonly string[] CauseGroups = { "Hỏng cơ khí", "Hỏng điện / PLC / Servo", "Hỏng thủy lực / Gia nhiệt", "Lỗi Robot / Ngoại vi" };
        static readonly object SyncLock = new object();
        static readonly Dictionary<string, DateTime> LastSyncAt = new Dictionary<string, DateTime>();
        const int AutoSyncTtlSec = 300; // 5 phut moi tu tinh lai 1 lan; bam 'Tinh lai' hoac luu su co se tinh ngay

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/kpiequip/summary", Role.Viewer, GetSummary);
            w.Map("GET", "/api/kpiequip/machines", Role.Viewer, GetMachines);
            w.Map("GET", "/api/kpiequip/trend", Role.Viewer, GetTrend);
            w.Map("GET", "/api/kpiequip/breakdowns", Role.Viewer, ListBreakdowns);
            w.Map("POST", "/api/kpiequip/breakdowns", Role.Engineer, SaveBreakdown);
            w.Map("DELETE", "/api/kpiequip/breakdowns/{id}", Role.Engineer, DeleteBreakdown);
            w.Map("GET", "/api/kpiequip/targets", Role.Viewer, ListTargets);
            w.Map("POST", "/api/kpiequip/targets", Role.Admin, SaveTargets);
            w.Map("POST", "/api/kpiequip/snapshot", Role.Admin, RunSnapshot);
            w.Map("POST", "/api/kpiequip/machine-profile", Role.Engineer, SaveMachineProfile);
            w.Map("GET", "/api/kpiequip/export", Role.Viewer, ExportExcel);
        }

        static bool Installed()
        {
            object o = Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.EquipKpiMonthly', N'U') IS NOT NULL THEN 1 ELSE 0 END");
            return o != null && o != DBNull.Value && Convert.ToInt32(o) == 1;
        }

        static string ParseMonth(string ym)
        {
            if (string.IsNullOrWhiteSpace(ym)) return DateTime.Today.ToString("yyyy-MM");
            ym = ym.Trim();
            DateTime dt;
            if (ym.Length == 7 && DateTime.TryParseExact(ym + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                return dt.ToString("yyyy-MM");
            throw new ApiException(400, "Tháng không hợp lệ (định dạng YYYY-MM).");
        }

        static void MonthWindow(string ym, out DateTime mStart, out DateTime mEnd, out DateTime clipEnd, out bool isClosed, out string cutoffLabel)
        {
            DateTime now = DateTime.Now;
            DateTime cutoff = now.Hour >= 8 ? now.Date.AddHours(8) : now.Date.AddDays(-1).AddHours(8);
            mStart = DateTime.ParseExact(ym + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(8);
            mEnd = mStart.AddMonths(1);
            clipEnd = mEnd <= cutoff ? mEnd : (cutoff <= mStart ? mStart : cutoff);
            isClosed = mEnd <= cutoff;
            if (isClosed) cutoffLabel = "Đã chốt tròn tháng " + mStart.ToString("MM/yyyy");
            else if (clipEnd <= mStart) cutoffLabel = "Chưa có ca chốt tháng " + mStart.ToString("MM/yyyy");
            else cutoffLabel = "Chốt đến hết ca đêm " + clipEnd.AddDays(-1).ToString("dd/MM/yyyy");
        }

        static void WeekWindow(DateTime anyDate, out DateTime wStart, out DateTime wEnd, out DateTime clipEnd, out string label)
        {
            int diff = ((int)anyDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
            wStart = anyDate.Date.AddDays(-diff).AddHours(8);
            wEnd = wStart.AddDays(7);

            DateTime now = DateTime.Now;
            DateTime cutoff = now.Hour >= 8 ? now.Date.AddHours(8) : now.Date.AddDays(-1).AddHours(8);
            clipEnd = wEnd <= cutoff ? wEnd : (cutoff <= wStart ? wStart : cutoff);
            if (clipEnd <= wStart)
                throw new ApiException(400, "Tuần này chưa có ca nào được chốt.");

            string rangeText = "Tuần " + wStart.ToString("dd/MM/yyyy") + " – " + wEnd.AddDays(-1).ToString("dd/MM/yyyy");
            label = clipEnd < wEnd
                ? rangeText + " (chốt đến hết ca đêm " + clipEnd.AddDays(-1).ToString("dd/MM/yyyy") + ")"
                : rangeText + " (đã chốt tròn tuần)";
        }

        static void AutoSyncFromStatusEvents(string ym)
        {
            // Tu dong dong bo moi lan dung MAYHONG / MAYHONG2 > 1 gio (3600s) trong thang (tinh den het ca dem hom qua 08:00)
            // Ky thuat KHONG can vao trang KPI Thiet bi nhap lai; chi can gan Ly do dung nhu binh thuong.
            DateTime mStart, mEnd, clipEnd;
            bool isClosed;
            string cutoffLabel;
            MonthWindow(ym, out mStart, out mEnd, out clipEnd, out isClosed, out cutoffLabel);
            if (clipEnd <= mStart) return;

            var se = Sql.Query(
                ";WITH SeRaw AS (" +
                "  SELECT Id, MachineId, StartTime, LEAD(StartTime) OVER (PARTITION BY MachineId ORDER BY StartTime) AS NextTime, Status, ReasonCode, ReasonL2Json, Note, AlarmText " +
                "  FROM dbo.StatusEvent WHERE StartTime >= DATEADD(day, -7, @ms) AND StartTime < @ce" +
                "), SeClip AS (" +
                "  SELECT r.*, CASE WHEN r.StartTime < @ms THEN @ms ELSE r.StartTime END AS CStart, " +
                "         CASE WHEN ISNULL(r.NextTime, @ce) > @ce THEN @ce ELSE ISNULL(r.NextTime, @ce) END AS CEnd " +
                "  FROM SeRaw r WHERE ISNULL(r.NextTime, @ce) > @ms AND r.StartTime < @ce AND r.Status IN (2,3) AND r.ReasonCode IN ('MAYHONG','MAYHONG2')" +
                ") " +
                "SELECT s.Id, s.MachineId, s.StartTime, s.NextTime, s.ReasonCode, s.ReasonL2Json, s.Note, s.AlarmText, " +
                "       DATEDIFF(second, s.CStart, s.CEnd) AS DurSec, b.BreakdownId, b.CreatedBy " +
                "FROM SeClip s LEFT JOIN dbo.EquipBreakdownLog b ON b.StatusEventId = s.Id " +
                "WHERE DATEDIFF(second, s.CStart, s.CEnd) > 3600",
                "@ms", mStart, "@ce", clipEnd);

            foreach (DataRow r in se.Rows)
            {
                long seId = Convert.ToInt64(r["Id"]);
                int mid = Convert.ToInt32(r["MachineId"]);
                DateTime st = (DateTime)r["StartTime"];
                DateTime? nx = r["NextTime"] is DBNull ? (DateTime?)null : (DateTime)r["NextTime"];
                string rc = Convert.ToString(r["ReasonCode"]);
                string l2 = r["ReasonL2Json"] is DBNull ? "" : Convert.ToString(r["ReasonL2Json"]);
                string note = r["Note"] is DBNull ? "" : Convert.ToString(r["Note"]).Trim();
                string alarm = r["AlarmText"] is DBNull ? "" : Convert.ToString(r["AlarmText"]).Trim();
                bool isWaitLk = l2.IndexOf("Chờ linh kiện", StringComparison.OrdinalIgnoreCase) >= 0;

                // Anh xa tu dong sang 4 nhom nguyen nhan & cum linh kien
                string cause = "Hỏng cơ khí", comp = "Cơ khí / Phụ trợ";
                if (l2.IndexOf("Thủy lực", StringComparison.OrdinalIgnoreCase) >= 0 || l2.IndexOf("Gia nhiệt", StringComparison.OrdinalIgnoreCase) >= 0)
                { cause = "Hỏng thủy lực / Gia nhiệt"; comp = "Thủy lực & Gia nhiệt"; }
                else if (l2.IndexOf("Tủ điện", StringComparison.OrdinalIgnoreCase) >= 0 || l2.IndexOf("Cảm biến", StringComparison.OrdinalIgnoreCase) >= 0 || l2.IndexOf("Mất tín hiệu", StringComparison.OrdinalIgnoreCase) >= 0)
                { cause = "Hỏng điện / PLC / Servo"; comp = "Servo & Driver"; }
                else if (rc == "MAYHONG2" || l2.IndexOf("Robot", StringComparison.OrdinalIgnoreCase) >= 0 || l2.IndexOf("Jig", StringComparison.OrdinalIgnoreCase) >= 0 || l2.IndexOf("BODY", StringComparison.OrdinalIgnoreCase) >= 0)
                { cause = "Lỗi Robot / Ngoại vi"; comp = "Robot"; }

                string l2Clean = l2.Replace("[", "").Replace("]", "").Replace("\"", "").Trim();
                string desc = string.Join(" · ", new[] { l2Clean, note, alarm }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (string.IsNullOrWhiteSpace(desc)) desc = rc == "MAYHONG2" ? "Hỏng máy tự động / Body (>1h)" : "Hỏng máy đúc / Robot (>1h)";
                if (desc.Length > 380) desc = desc.Substring(0, 380);
                string status = nx.HasValue ? "Đã khắc phục" : (isWaitLk ? "Đang chờ linh kiện" : "Đang xử lý");

                if (r["BreakdownId"] is DBNull)
                {
                    string code = "AUTO-" + seId;
                    Sql.Exec(
                        "INSERT INTO dbo.EquipBreakdownLog (Code, MachineId, StatusEventId, EventKind, CauseGroup, ComponentGroup, Description, " +
                        "StartTime, WaitPartsStart, WaitPartsEnd, FixedAt, PartsCostVnd, Status, CreatedBy, UpdatedBy) " +
                        "VALUES (@cd, @m, @se, 'MAJOR', @cg, @cp, @d, @st, @ws, @we, @fx, 0, @stat, N'auto', N'auto')",
                        "@cd", code, "@m", mid, "@se", seId, "@cg", cause, "@cp", comp, "@d", desc,
                        "@st", st,
                        "@ws", isWaitLk ? (object)st : DBNull.Value,
                        "@we", (isWaitLk && nx.HasValue) ? (object)nx.Value : DBNull.Value,
                        "@fx", nx.HasValue ? (object)nx.Value : DBNull.Value,
                        "@stat", status);
                }
                else if (string.Equals(Convert.ToString(r["CreatedBy"]), "auto", StringComparison.OrdinalIgnoreCase))
                {
                    // Cap nhat lai moc ket thuc / ly do neu chua bi nguoi dung sua tay
                    Sql.Exec(
                        "UPDATE dbo.EquipBreakdownLog SET CauseGroup=@cg, ComponentGroup=@cp, Description=@d, " +
                        "WaitPartsStart=@ws, WaitPartsEnd=@we, FixedAt=@fx, Status=@stat, UpdatedAt=SYSDATETIME() " +
                        "WHERE BreakdownId=@id AND UpdatedBy=N'auto'",
                        "@id", Convert.ToInt32(r["BreakdownId"]), "@cg", cause, "@cp", comp, "@d", desc,
                        "@ws", isWaitLk ? (object)st : DBNull.Value,
                        "@we", (isWaitLk && nx.HasValue) ? (object)nx.Value : DBNull.Value,
                        "@fx", nx.HasValue ? (object)nx.Value : DBNull.Value,
                        "@stat", status);
                }
            }
        }

        static void InvalidateMonthCache(string ym)
        {
            lock (SyncLock) LastSyncAt.Remove(ym);
        }

        static void EnsureMonthData(string ym, bool force = false)
        {
            // Chi tu dong tinh lai toi da 1 lan / 5 phut cho thang dang mo (tranh tre ~2s moi lan chuyen trang/tab)
            if (!force)
            {
                lock (SyncLock)
                {
                    DateTime last;
                    if (LastSyncAt.TryGetValue(ym, out last) && (DateTime.UtcNow - last).TotalSeconds < AutoSyncTtlSec)
                        return;
                }
            }

            object lk = Sql.Scalar("SELECT MAX(CAST(IsLocked AS int)) FROM dbo.EquipKpiMonthly WHERE YearMonth = @ym", "@ym", ym);
            bool locked = lk != null && lk != DBNull.Value && Convert.ToInt32(lk) == 1;
            if (!locked)
            {
                AutoSyncFromStatusEvents(ym);
                Sql.Exec("EXEC dbo.usp_SnapshotEquipKpiMonth @YearMonth = @ym, @Lock = 0, @User = N'auto', @Force = 0", "@ym", ym);
            }
            lock (SyncLock) LastSyncAt[ym] = DateTime.UtcNow;
        }

        static double? SafeDiv(double num, double den, int dec = 2)
        {
            if (den <= 0) return null;
            return Math.Round(num / den, dec, MidpointRounding.AwayFromZero);
        }

        static double Lng(DataRow r, string col) { return r[col] is DBNull ? 0.0 : Convert.ToDouble(r[col]); }
        static long LngI(DataRow r, string col) { return r[col] is DBNull ? 0L : Convert.ToInt64(r[col]); }
        static int BodyInt(Ctx c, string k, int def) { int v; return int.TryParse(c.S(k, ""), out v) ? v : def; }
        static double? BodyDbl(Ctx c, string k) { double v; return double.TryParse(c.S(k, ""), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : (double?)null; }

        static string EvalStatus(double? actual, double target, double warnFactor, string dir)
        {
            if (!actual.HasValue) return "Chưa có DL";
            double v = actual.Value;
            if (dir == ">=")
                return v >= target ? "Đạt" : (v >= target * warnFactor ? "Cảnh báo" : "Chưa đạt");
            return v <= target ? "Đạt" : (v <= target * warnFactor ? "Cảnh báo" : "Chưa đạt");
        }

        // ================================================================ 1. TONG QUAN KPI
        static object GetSummary(Ctx c)
        {
            if (!Installed()) return Json.Obj("installed", false);
            string ym = ParseMonth(c.Q("month", ""));
            int year = int.Parse(ym.Substring(0, 4));
            EnsureMonthData(ym);

            // Chot thang hien tai
            var dt = Sql.Query("SELECT * FROM dbo.vw_EquipKpiMonthly WHERE YearMonth = @ym", "@ym", ym);
            // Rolling 12 thang (tinh den thang ym)
            DateTime endDt = DateTime.ParseExact(ym + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            string ymFrom12 = endDt.AddMonths(-11).ToString("yyyy-MM");
            var r12 = Sql.Query(
                "SELECT SUM(RunSec) AS RunSec, SUM(BreakdownCount) AS BdCnt, SUM(RepairActionCount) AS RepCnt, " +
                "SUM(MinorStopCount) AS MicroCnt, SUM(RepairSec) AS RepSec, SUM(WaitPartsSec) AS WaitSec " +
                "FROM dbo.EquipKpiMonthly WHERE YearMonth >= @f AND YearMonth <= @t",
                "@f", ymFrom12, "@t", ym);

            long planS = 0, runS = 0, parts = 0, rej = 0, repS = 0, waitS = 0, microS = 0, pmS = 0, cost = 0;
            double stdRunS = 0, onlineSum = 0;
            int bdCnt = 0, repCnt = 0, waitCnt = 0, microCnt = 0, onlineN = 0, machCnt = dt.Rows.Count;
            bool isLocked = false;
            string lockedBy = null, lockedAt = null;

            foreach (DataRow r in dt.Rows)
            {
                planS += LngI(r, "PlannedSec");
                runS += LngI(r, "RunSec");
                stdRunS += Lng(r, "StdRunSec");
                parts += LngI(r, "TotalParts");
                rej += LngI(r, "RejectParts");
                bdCnt += (int)LngI(r, "BreakdownCount");
                repCnt += (int)LngI(r, "RepairActionCount");
                repS += LngI(r, "RepairSec");
                waitS += LngI(r, "WaitPartsSec");
                waitCnt += (int)LngI(r, "WaitPartsEventCount");
                microCnt += (int)LngI(r, "MinorStopCount");
                microS += LngI(r, "MinorStopSec");
                pmS += LngI(r, "PmSec");
                cost += LngI(r, "PartsCostVnd");
                if (!(r["MesOnlinePct"] is DBNull)) { onlineSum += Convert.ToDouble(r["MesOnlinePct"]); onlineN++; }
                if (!isLocked && !(r["IsLocked"] is DBNull) && Convert.ToBoolean(r["IsLocked"])) isLocked = true;
            }
            if (isLocked)
            {
                var lkInfo = Sql.Query("SELECT TOP 1 LockedBy, LockedAt FROM dbo.EquipKpiMonthly WHERE YearMonth = @ym AND IsLocked = 1", "@ym", ym);
                if (lkInfo.Rows.Count > 0)
                {
                    lockedBy = Convert.ToString(lkInfo.Rows[0]["LockedBy"]);
                    lockedAt = lkInfo.Rows[0]["LockedAt"] is DBNull ? null : ((DateTime)lkInfo.Rows[0]["LockedAt"]).ToString("yyyy-MM-dd HH:mm");
                }
            }

            double planH = planS / 3600.0, runH = runS / 3600.0, repH = repS / 3600.0, waitH = waitS / 3600.0, microH = microS / 3600.0;
            double? avail = planS > 0 ? Math.Round(Math.Min(100.0, runS * 100.0 / planS), 2) : (double?)null;
            double? perf = (runS > 0 && stdRunS > 0) ? Math.Round(Math.Min(100.0, stdRunS * 100.0 / runS), 2) : (avail.HasValue ? 100.0 : (double?)null);
            double? qual = parts > 0 ? Math.Round((parts - Math.Min(rej, parts)) * 100.0 / parts, 2) : (avail.HasValue ? 100.0 : (double?)null);
            double? oee = (avail.HasValue && perf.HasValue && qual.HasValue) ? Math.Round(avail.Value * perf.Value * qual.Value / 10000.0, 2) : (double?)null;

            double? mtbf = bdCnt > 0 ? SafeDiv(runH, bdCnt, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null);
            double? mtbr = repCnt > 0 ? SafeDiv(runH, repCnt, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null);
            double? mtbi = (bdCnt + microCnt) > 0 ? SafeDiv(runH, bdCnt + microCnt, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null);
            double mttr = bdCnt > 0 ? Math.Round(repH / bdCnt, 1) : 0.0;
            double mwt = waitCnt > 0 ? Math.Round(waitH / waitCnt, 1) : 0.0;
            double bdRate = planH > 0 ? Math.Round(repH * 100.0 / planH, 2) : 0.0;
            double spWait = planH > 0 ? Math.Round(waitH * 100.0 / planH, 2) : 0.0;
            double unplanDt = planH > 0 ? Math.Round((repH + waitH + microH) * 100.0 / planH, 2) : 0.0;
            double spShare = (repH + waitH) > 0 ? Math.Round(waitH * 100.0 / (repH + waitH), 1) : 0.0;
            double? mesConn = onlineN > 0 ? Math.Round(onlineSum / onlineN, 1) : (double?)null;

            // Rolling 12M
            double run12H = r12.Rows.Count > 0 ? Lng(r12.Rows[0], "RunSec") / 3600.0 : 0;
            int bd12 = r12.Rows.Count > 0 ? (int)LngI(r12.Rows[0], "BdCnt") : 0;
            int rep12 = r12.Rows.Count > 0 ? (int)LngI(r12.Rows[0], "RepCnt") : 0;
            double? mtbf12 = bd12 > 0 ? SafeDiv(run12H, bd12, 1) : (run12H > 0 ? Math.Round(run12H, 1) : (double?)null);
            double? mtbr12 = rep12 > 0 ? SafeDiv(run12H, rep12, 1) : (run12H > 0 ? Math.Round(run12H, 1) : (double?)null);

            var actuals = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase)
            {
                { "MACH-CNT", machCnt }, { "OEE", oee }, { "AVAIL", avail }, { "PERF", perf }, { "QUAL", qual },
                { "MTBF", mtbf }, { "MTBR", mtbr }, { "MTBI", mtbi }, { "MTTR", mttr }, { "MWT", mwt },
                { "BD-CNT", bdCnt }, { "MICRO-CNT", microCnt }, { "BD-RATE", bdRate }, { "SP-WAIT", spWait },
                { "UNPLAN-DT", unplanDt }, { "SP-SHARE", spShare }, { "MES-CONN", mesConn }
            };

            var tRows = Sql.Query("SELECT * FROM dbo.EquipKpiTarget WHERE YearNo = @y ORDER BY SortOrder", "@y", year);
            if (tRows.Rows.Count == 0)
                tRows = Sql.Query("SELECT * FROM dbo.EquipKpiTarget WHERE YearNo = (SELECT MAX(YearNo) FROM dbo.EquipKpiTarget) ORDER BY SortOrder");

            var kpis = new List<object>();
            foreach (DataRow tr in tRows.Rows)
            {
                string code = Convert.ToString(tr["KpiCode"]);
                double target = Convert.ToDouble(tr["TargetValue"]);
                double wf = Convert.ToDouble(tr["WarnFactor"]);
                string dir = Convert.ToString(tr["Direction"]);
                double? act = actuals.ContainsKey(code) ? actuals[code] : null;
                kpis.Add(Json.Obj(
                    "code", code, "sort", Convert.ToInt32(tr["SortOrder"]),
                    "group", Convert.ToString(tr["KpiGroup"]), "name", Convert.ToString(tr["KpiName"]),
                    "unit", Convert.ToString(tr["Unit"]), "actual", act, "target", target,
                    "diff", act.HasValue ? Math.Round(act.Value - target, 2) : (double?)null,
                    "direction", dir, "status", EvalStatus(act, target, wf, dir)
                ));
            }

            // Phan tich theo 4 nhom nguyen nhan trong thang (gop EquipBreakdownLog, cat dung moc het ca dem 08:00)
            DateTime mStart, mEnd, clipEnd;
            bool isClosed;
            string cutoffLabel;
            MonthWindow(ym, out mStart, out mEnd, out clipEnd, out isClosed, out cutoffLabel);
            var bdMonth = clipEnd > mStart
                ? Sql.Query(
                    "SELECT CauseGroup, ComponentGroup, EventKind, StartTime, WaitPartsStart, WaitPartsEnd, FixedAt, RepairHoursOverride, WaitHoursOverride, PartsCostVnd " +
                    "FROM dbo.EquipBreakdownLog WHERE StartTime < @ce AND ISNULL(FixedAt, @ce) > @ms",
                    "@ms", mStart, "@ce", clipEnd)
                : new DataTable();

            var causeMap = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var cg in CauseGroups) causeMap[cg] = new double[4]; // [cnt, repH, waitH, cost]
            var compMap = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); // [cnt, repH, waitH, cost]

            foreach (DataRow br in bdMonth.Rows)
            {
                string cg = Convert.ToString(br["CauseGroup"]);
                if (!causeMap.ContainsKey(cg)) causeMap[cg] = new double[4];
                string comp = br["ComponentGroup"] is DBNull || string.IsNullOrWhiteSpace(Convert.ToString(br["ComponentGroup"])) ? "Khác" : Convert.ToString(br["ComponentGroup"]);
                if (!compMap.ContainsKey(comp)) compMap[comp] = new double[4];

                DateTime st = (DateTime)br["StartTime"];
                bool inM = st >= mStart && st < clipEnd;
                double wH = CalcOverlapHours(br, "WaitHoursOverride", "WaitPartsStart", "WaitPartsEnd", "FixedAt", mStart, clipEnd, inM);
                double totH = OverlapHours(st, br["FixedAt"] is DBNull ? clipEnd : (DateTime)br["FixedAt"], mStart, clipEnd);
                double rH = !(br["RepairHoursOverride"] is DBNull)
                    ? (inM ? Convert.ToDouble(br["RepairHoursOverride"]) : 0.0)
                    : Math.Max(0.0, totH - wH);
                double cVnd = inM ? Lng(br, "PartsCostVnd") : 0.0;

                if (inM) { causeMap[cg][0] += 1; compMap[comp][0] += 1; }
                causeMap[cg][1] += rH; causeMap[cg][2] += wH; causeMap[cg][3] += cVnd;
                compMap[comp][1] += rH; compMap[comp][2] += wH; compMap[comp][3] += cVnd;
            }

            var causes = causeMap.Select(kv => Json.Obj(
                "cause", kv.Key, "count", (int)kv.Value[0],
                "repairH", Math.Round(kv.Value[1], 1), "waitH", Math.Round(kv.Value[2], 1),
                "totalH", Math.Round(kv.Value[1] + kv.Value[2], 1), "costVnd", (long)kv.Value[3]
            )).ToList();

            var components = compMap.OrderByDescending(kv => kv.Value[0]).ThenByDescending(kv => kv.Value[3]).Select(kv => Json.Obj(
                "component", kv.Key, "count", (int)kv.Value[0],
                "mtbrH", kv.Value[0] > 0 ? SafeDiv(runH, kv.Value[0], 1) : (double?)null,
                "repairH", Math.Round(kv.Value[1], 1), "waitH", Math.Round(kv.Value[2], 1), "costVnd", (long)kv.Value[3]
            )).ToList();

            return Json.Obj(
                "installed", true, "month", ym, "isLocked", isLocked || isClosed, "lockedBy", lockedBy, "lockedAt", lockedAt,
                "cutoffLabel", cutoffLabel, "isMonthClosed", isClosed,
                "kpis", kpis, "causes", causes, "components", components,
                "totals", Json.Obj(
                    "machines", machCnt, "plannedH", Math.Round(planH, 1), "runH", Math.Round(runH, 1),
                    "repairH", Math.Round(repH, 1), "waitH", Math.Round(waitH, 1), "minorH", Math.Round(microH, 1),
                    "pmH", Math.Round(pmS / 3600.0, 1), "partsCostVnd", cost,
                    "mtbf12M", mtbf12, "mtbr12M", mtbr12, "bd12M", bd12, "rep12M", rep12
                )
            );
        }

        static double OverlapHours(DateTime a, DateTime b, DateTime s, DateTime e)
        {
            DateTime cs = a < s ? s : a;
            DateTime ce = b > e ? e : b;
            return ce > cs ? (ce - cs).TotalHours : 0.0;
        }

        static double CalcOverlapHours(DataRow br, string ovCol, string stCol, string enCol, string fallbackEnCol, DateTime mStart, DateTime clipEnd, bool inMonth)
        {
            if (!(br[ovCol] is DBNull)) return inMonth ? Convert.ToDouble(br[ovCol]) : 0.0;
            if (br[stCol] is DBNull) return 0.0;
            DateTime ws = (DateTime)br[stCol];
            DateTime we = !(br[enCol] is DBNull) ? (DateTime)br[enCol]
                        : (!(br[fallbackEnCol] is DBNull) ? (DateTime)br[fallbackEnCol] : clipEnd);
            return OverlapHours(ws, we, mStart, clipEnd);
        }

        // ================================================================ 2. CHI TIET 37-40 MAY
        static object GetMachines(Ctx c)
        {
            if (!Installed()) return Json.Obj("installed", false, "rows", new object[0]);
            string ym = ParseMonth(c.Q("month", ""));
            EnsureMonthData(ym);

            DateTime endDt = DateTime.ParseExact(ym + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            string ymFrom12 = endDt.AddMonths(-11).ToString("yyyy-MM");

            var dt = Sql.Query("SELECT * FROM dbo.vw_EquipKpiMonthly WHERE YearMonth = @ym ORDER BY MachineCode", "@ym", ym);
            var r12 = Sql.Query(
                "SELECT MachineId, SUM(RunSec) AS RunSec, SUM(BreakdownCount) AS BdCnt, SUM(RepairActionCount) AS RepCnt " +
                "FROM dbo.EquipKpiMonthly WHERE YearMonth >= @f AND YearMonth <= @t GROUP BY MachineId",
                "@f", ymFrom12, "@t", ym);
            var map12 = new Dictionary<int, DataRow>();
            foreach (DataRow rr in r12.Rows) map12[Convert.ToInt32(rr["MachineId"])] = rr;

            var rows = new List<object>();
            foreach (DataRow r in dt.Rows)
            {
                int mid = Convert.ToInt32(r["MachineId"]);
                double planH = Lng(r, "PlannedSec") / 3600.0;
                double runH = Lng(r, "RunSec") / 3600.0;
                double repH = Lng(r, "RepairSec") / 3600.0;
                double waitH = Lng(r, "WaitPartsSec") / 3600.0;
                double microH = Lng(r, "MinorStopSec") / 3600.0;
                double pmH = Lng(r, "PmSec") / 3600.0;
                int bd = (int)LngI(r, "BreakdownCount");
                int rep = (int)LngI(r, "RepairActionCount");
                int micro = (int)LngI(r, "MinorStopCount");

                double? av = r["AvailabilityPct"] is DBNull ? (double?)null : Convert.ToDouble(r["AvailabilityPct"]);
                double? pf = r["PerformancePct"] is DBNull ? (av.HasValue ? 100.0 : (double?)null) : Convert.ToDouble(r["PerformancePct"]);
                double? ql = r["QualityPct"] is DBNull ? (av.HasValue ? 100.0 : (double?)null) : Convert.ToDouble(r["QualityPct"]);
                double? oee = (av.HasValue && pf.HasValue && ql.HasValue) ? Math.Round(av.Value * pf.Value * ql.Value / 10000.0, 2) : (double?)null;

                double? mtbf12 = null, mtbr12 = null;
                if (map12.ContainsKey(mid))
                {
                    var m12 = map12[mid];
                    double rh12 = Lng(m12, "RunSec") / 3600.0;
                    int b12 = (int)LngI(m12, "BdCnt");
                    int rp12 = (int)LngI(m12, "RepCnt");
                    mtbf12 = b12 > 0 ? SafeDiv(rh12, b12, 1) : (rh12 > 0 ? Math.Round(rh12, 1) : (double?)null);
                    mtbr12 = rp12 > 0 ? SafeDiv(rh12, rp12, 1) : (rh12 > 0 ? Math.Round(rh12, 1) : (double?)null);
                }

                rows.Add(Json.Obj(
                    "machineId", mid, "code", Convert.ToString(r["MachineCode"]),
                    "area", Convert.ToString(r["Area"]), "driveType", Convert.ToString(r["DriveType"]),
                    "clampTon", r["ClampTon"] is DBNull ? (int?)null : Convert.ToInt32(r["ClampTon"]),
                    "manufactureYear", r["ManufactureYear"] is DBNull ? (int?)null : Convert.ToInt32(r["ManufactureYear"]),
                    "manufactureDate", r.Table.Columns.Contains("ManufactureDate") && !(r["ManufactureDate"] is DBNull) && !string.IsNullOrWhiteSpace(Convert.ToString(r["ManufactureDate"]))
                        ? Convert.ToString(r["ManufactureDate"]).Trim()
                        : (r["ManufactureYear"] is DBNull ? "" : Convert.ToString(r["ManufactureYear"])),
                    "equipStatus", Convert.ToString(r["EquipStatus"]),
                    "plannedH", Math.Round(planH, 1), "runH", Math.Round(runH, 1),
                    "oee", oee, "avail", av, "perf", pf, "qual", ql,
                    "bdCount", bd, "repCount", rep, "microCount", micro,
                    "repairH", Math.Round(repH, 1), "waitH", Math.Round(waitH, 1),
                    "minorH", Math.Round(microH, 1), "pmH", Math.Round(pmH, 1),
                    "mtbf", bd > 0 ? SafeDiv(runH, bd, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null),
                    "mtbf12M", mtbf12,
                    "mtbr", rep > 0 ? SafeDiv(runH, rep, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null),
                    "mtbr12M", mtbr12,
                    "mtbi", (bd + micro) > 0 ? SafeDiv(runH, bd + micro, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null),
                    "mttr", r["MttrHours"] is DBNull ? 0.0 : Convert.ToDouble(r["MttrHours"]),
                    "mwt", r["MwtHours"] is DBNull ? 0.0 : Convert.ToDouble(r["MwtHours"]),
                    "partsCostVnd", LngI(r, "PartsCostVnd"),
                    "mesOnlinePct", r["MesOnlinePct"] is DBNull ? (double?)null : Convert.ToDouble(r["MesOnlinePct"])
                ));
            }
            return Json.Obj("installed", true, "month", ym, "rows", rows);
        }

        // ================================================================ 3. XU HUONG 12-36 THANG
        static object GetTrend(Ctx c)
        {
            if (!Installed()) return Json.Obj("installed", false, "rows", new object[0]);
            int months = Math.Max(3, Math.Min(60, c.QInt("months") ?? 36));
            int machineId = c.QInt("machineId") ?? 0;
            string ymTo = ParseMonth(c.Q("month", ""));
            EnsureMonthData(ymTo);

            DateTime endDt = DateTime.ParseExact(ymTo + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            string ymFrom = endDt.AddMonths(-(months - 1)).ToString("yyyy-MM");

            string sql =
                "SELECT YearMonth, SUM(PlannedSec) AS PlannedSec, SUM(RunSec) AS RunSec, SUM(StdRunSec) AS StdRunSec, " +
                "SUM(TotalParts) AS TotalParts, SUM(RejectParts) AS RejectParts, SUM(BreakdownCount) AS BdCnt, " +
                "SUM(RepairActionCount) AS RepCnt, SUM(RepairSec) AS RepSec, SUM(WaitPartsSec) AS WaitSec, " +
                "SUM(WaitPartsEventCount) AS WaitCnt, SUM(MinorStopCount) AS MicroCnt, SUM(MinorStopSec) AS MicroSec, " +
                "SUM(PmSec) AS PmSec, SUM(PartsCostVnd) AS CostVnd, MAX(CAST(IsLocked AS int)) AS IsLocked " +
                "FROM dbo.EquipKpiMonthly WHERE YearMonth >= @f AND YearMonth <= @t " +
                (machineId > 0 ? "AND MachineId = @m " : "") +
                "GROUP BY YearMonth ORDER BY YearMonth";
            var dt = machineId > 0
                ? Sql.Query(sql, "@f", ymFrom, "@t", ymTo, "@m", machineId)
                : Sql.Query(sql, "@f", ymFrom, "@t", ymTo);

            var rows = new List<object>();
            foreach (DataRow r in dt.Rows)
            {
                long planS = LngI(r, "PlannedSec"), runS = LngI(r, "RunSec"), parts = LngI(r, "TotalParts"), rej = LngI(r, "RejectParts");
                double stdS = Lng(r, "StdRunSec");
                double runH = runS / 3600.0, repH = Lng(r, "RepSec") / 3600.0, waitH = Lng(r, "WaitSec") / 3600.0;
                int bd = (int)LngI(r, "BdCnt"), rep = (int)LngI(r, "RepCnt"), waitC = (int)LngI(r, "WaitCnt"), micro = (int)LngI(r, "MicroCnt");

                double? av = planS > 0 ? Math.Round(Math.Min(100.0, runS * 100.0 / planS), 2) : (double?)null;
                double? pf = (runS > 0 && stdS > 0) ? Math.Round(Math.Min(100.0, stdS * 100.0 / runS), 2) : (av.HasValue ? 100.0 : (double?)null);
                double? ql = parts > 0 ? Math.Round((parts - Math.Min(rej, parts)) * 100.0 / parts, 2) : (av.HasValue ? 100.0 : (double?)null);
                double? oee = (av.HasValue && pf.HasValue && ql.HasValue) ? Math.Round(av.Value * pf.Value * ql.Value / 10000.0, 2) : (double?)null;

                rows.Add(Json.Obj(
                    "month", Convert.ToString(r["YearMonth"]),
                    "isLocked", Convert.ToInt32(r["IsLocked"]) == 1,
                    "oee", oee, "avail", av, "perf", pf, "qual", ql,
                    "runH", Math.Round(runH, 1), "bdCount", bd, "repCount", rep, "microCount", micro,
                    "mtbf", bd > 0 ? SafeDiv(runH, bd, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null),
                    "mtbr", rep > 0 ? SafeDiv(runH, rep, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null),
                    "mtbi", (bd + micro) > 0 ? SafeDiv(runH, bd + micro, 1) : (runH > 0 ? Math.Round(runH, 1) : (double?)null),
                    "mttr", bd > 0 ? Math.Round(repH / bd, 1) : 0.0,
                    "mwt", waitC > 0 ? Math.Round(waitH / waitC, 1) : 0.0,
                    "repairH", Math.Round(repH, 1), "waitH", Math.Round(waitH, 1),
                    "partsCostVnd", LngI(r, "CostVnd")
                ));
            }
            return Json.Obj("installed", true, "from", ymFrom, "to", ymTo, "machineId", machineId, "rows", rows);
        }

        // ================================================================ 4. NHAT KY HONG HOC & LINH KIEN
        static object ListBreakdowns(Ctx c)
        {
            if (!Installed()) return Json.Obj("installed", false, "rows", new object[0]);
            string ym = c.Q("month", "").Trim();
            int machineId = c.QInt("machineId") ?? 0;
            string status = c.Q("status", "").Trim();

            var args = new List<object>();
            var wh = new List<string>();
            if (!string.IsNullOrEmpty(ym))
            {
                ym = ParseMonth(ym);
                EnsureMonthData(ym);
                DateTime ms = DateTime.ParseExact(ym + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
                DateTime me = ms.AddMonths(1);
                wh.Add("b.StartTime < @me AND ISNULL(b.FixedAt, SYSDATETIME()) > @ms");
                args.Add("@ms"); args.Add(ms); args.Add("@me"); args.Add(me);
            }
            if (machineId > 0) { wh.Add("b.MachineId = @mid"); args.Add("@mid"); args.Add(machineId); }
            if (!string.IsNullOrEmpty(status)) { wh.Add("b.Status = @st"); args.Add("@st"); args.Add(status); }

            string sql =
                "SELECT b.*, m.Code AS MachineCode, m.Area FROM dbo.EquipBreakdownLog b " +
                "INNER JOIN dbo.Machine m ON m.MachineId = b.MachineId " +
                (wh.Count > 0 ? "WHERE " + string.Join(" AND ", wh) + " " : "") +
                "ORDER BY b.StartTime DESC, b.BreakdownId DESC";
            return Json.Obj("installed", true, "rows", Sql.Query(sql, args.ToArray()));
        }

        static DateTime? ParseOptDt(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            DateTime d;
            if (DateTime.TryParse(s.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d)) return d;
            throw new ApiException(400, "Thời gian không hợp lệ: " + s);
        }

        static object SaveBreakdown(Ctx c)
        {
            if (!Installed()) throw new ApiException(400, "Chưa cài đặt bảng KPI Thiết bị (SQL 104).");
            int id = BodyInt(c, "breakdownId", 0);
            int mid = BodyInt(c, "machineId", 0);
            if (mid <= 0) throw new ApiException(400, "Chưa chọn máy.");
            string kind = c.S("eventKind", "MAJOR").Trim().ToUpperInvariant();
            if (kind != "MAJOR" && kind != "MINOR_REPAIR") kind = "MAJOR";
            string cause = c.S("causeGroup", "Hỏng cơ khí").Trim();
            string comp = c.S("componentGroup", "Khác").Trim();
            string desc = c.S("description", "").Trim();
            if (string.IsNullOrEmpty(desc)) throw new ApiException(400, "Chưa nhập mô tả sự cố.");
            string part = c.S("partName", "").Trim();
            string src = c.S("partSource", "").Trim();
            DateTime start = ParseOptDt(c.S("startTime", "")) ?? DateTime.Now;
            DateTime? waitS = ParseOptDt(c.S("waitPartsStart", ""));
            DateTime? waitE = ParseOptDt(c.S("waitPartsEnd", ""));
            DateTime? fixedAt = ParseOptDt(c.S("fixedAt", ""));
            double? repOv = BodyDbl(c, "repairHoursOverride");
            double? waitOv = BodyDbl(c, "waitHoursOverride");
            long cost = (long)Math.Max(0, Math.Round(BodyDbl(c, "partsCostVnd") ?? 0));
            string st = c.S("status", fixedAt.HasValue ? "Đã khắc phục" : (waitS.HasValue && !waitE.HasValue ? "Đang chờ linh kiện" : "Đang xử lý")).Trim();
            string note = c.S("note", "").Trim();
            string user = c.Session.UserName;

            if (id <= 0)
            {
                string yr = start.ToString("yyyy");
                object cntO = Sql.Scalar("SELECT COUNT(*) FROM dbo.EquipBreakdownLog WHERE Code LIKE @p", "@p", "BD-" + yr + "-%");
                int seq = (cntO == null || cntO == DBNull.Value ? 0 : Convert.ToInt32(cntO)) + 1;
                string code = "BD-" + yr + "-" + seq.ToString("000");
                object newId = Sql.Scalar(
                    "INSERT INTO dbo.EquipBreakdownLog (Code, MachineId, EventKind, CauseGroup, ComponentGroup, Description, PartName, PartSource, " +
                    "StartTime, WaitPartsStart, WaitPartsEnd, FixedAt, RepairHoursOverride, WaitHoursOverride, PartsCostVnd, Status, Note, CreatedBy, UpdatedBy) " +
                    "OUTPUT INSERTED.BreakdownId " +
                    "VALUES (@cd, @m, @k, @cg, @cp, @d, @pn, @ps, @st, @ws, @we, @fx, @ro, @wo, @cost, @stat, @nt, @u, @u)",
                    "@cd", code, "@m", mid, "@k", kind, "@cg", cause, "@cp", comp, "@d", desc,
                    "@pn", string.IsNullOrEmpty(part) ? (object)DBNull.Value : part,
                    "@ps", string.IsNullOrEmpty(src) ? (object)DBNull.Value : src,
                    "@st", start,
                    "@ws", waitS.HasValue ? (object)waitS.Value : DBNull.Value,
                    "@we", waitE.HasValue ? (object)waitE.Value : DBNull.Value,
                    "@fx", fixedAt.HasValue ? (object)fixedAt.Value : DBNull.Value,
                    "@ro", repOv.HasValue ? (object)(decimal)repOv.Value : DBNull.Value,
                    "@wo", waitOv.HasValue ? (object)(decimal)waitOv.Value : DBNull.Value,
                    "@cost", cost, "@stat", st,
                    "@nt", string.IsNullOrEmpty(note) ? (object)DBNull.Value : note,
                    "@u", user);
                id = Convert.ToInt32(newId);
                Sql.Audit(user, c.Client, "Thêm sự cố thiết bị", code + " | " + desc);
            }
            else
            {
                Sql.Exec(
                    "UPDATE dbo.EquipBreakdownLog SET MachineId=@m, EventKind=@k, CauseGroup=@cg, ComponentGroup=@cp, Description=@d, " +
                    "PartName=@pn, PartSource=@ps, StartTime=@st, WaitPartsStart=@ws, WaitPartsEnd=@we, FixedAt=@fx, " +
                    "RepairHoursOverride=@ro, WaitHoursOverride=@wo, PartsCostVnd=@cost, Status=@stat, Note=@nt, UpdatedBy=@u, UpdatedAt=SYSDATETIME() " +
                    "WHERE BreakdownId=@id",
                    "@id", id, "@m", mid, "@k", kind, "@cg", cause, "@cp", comp, "@d", desc,
                    "@pn", string.IsNullOrEmpty(part) ? (object)DBNull.Value : part,
                    "@ps", string.IsNullOrEmpty(src) ? (object)DBNull.Value : src,
                    "@st", start,
                    "@ws", waitS.HasValue ? (object)waitS.Value : DBNull.Value,
                    "@we", waitE.HasValue ? (object)waitE.Value : DBNull.Value,
                    "@fx", fixedAt.HasValue ? (object)fixedAt.Value : DBNull.Value,
                    "@ro", repOv.HasValue ? (object)(decimal)repOv.Value : DBNull.Value,
                    "@wo", waitOv.HasValue ? (object)(decimal)waitOv.Value : DBNull.Value,
                    "@cost", cost, "@stat", st,
                    "@nt", string.IsNullOrEmpty(note) ? (object)DBNull.Value : note,
                    "@u", user);
                Sql.Audit(user, c.Client, "Sửa sự cố thiết bị", "#" + id + " | " + desc);
            }

            // Tinh lai snapshot thang cua su co (neu chua khoa)
            string ym = start.ToString("yyyy-MM");
            EnsureMonthData(ym, true);
            string ymNow = DateTime.Today.ToString("yyyy-MM");
            if (ymNow != ym) EnsureMonthData(ymNow, true);
            return Json.Obj("ok", true, "breakdownId", id);
        }

        static object DeleteBreakdown(Ctx c)
        {
            int id;
            string rawId;
            if (!c.Route.TryGetValue("id", out rawId) || !int.TryParse(rawId, out id) || id <= 0) throw new ApiException(400, "Mã sự cố không hợp lệ.");
            object stO = Sql.Scalar("SELECT StartTime FROM dbo.EquipBreakdownLog WHERE BreakdownId = @id", "@id", id);
            Sql.Exec("DELETE FROM dbo.EquipBreakdownLog WHERE BreakdownId = @id", "@id", id);
            Sql.Audit(c.Session.UserName, c.Client, "Xóa sự cố thiết bị", "#" + id);
            if (stO != null && stO != DBNull.Value) EnsureMonthData(((DateTime)stO).ToString("yyyy-MM"), true);
            return Json.Obj("ok", true);
        }

        // ================================================================ 5. MUC TIEU KPI & CHOT THANG
        static object ListTargets(Ctx c)
        {
            if (!Installed()) return Json.Obj("installed", false, "rows", new object[0]);
            int year = c.QInt("year") ?? DateTime.Today.Year;
            var dt = Sql.Query("SELECT * FROM dbo.EquipKpiTarget WHERE YearNo = @y ORDER BY SortOrder", "@y", year);
            if (dt.Rows.Count == 0)
            {
                // Tu dong sao chep tu nam gan nhat sang nam y
                Sql.Exec(
                    "INSERT INTO dbo.EquipKpiTarget (YearNo, KpiCode, SortOrder, KpiGroup, KpiName, Unit, TargetValue, WarnFactor, Direction) " +
                    "SELECT @y, KpiCode, SortOrder, KpiGroup, KpiName, Unit, TargetValue, WarnFactor, Direction " +
                    "FROM dbo.EquipKpiTarget WHERE YearNo = (SELECT MAX(YearNo) FROM dbo.EquipKpiTarget)", "@y", year);
                dt = Sql.Query("SELECT * FROM dbo.EquipKpiTarget WHERE YearNo = @y ORDER BY SortOrder", "@y", year);
            }
            return Json.Obj("installed", true, "year", year, "rows", dt);
        }

        static object SaveTargets(Ctx c)
        {
            int year = BodyInt(c, "year", DateTime.Today.Year);
            object rawItems;
            if (c.Body == null || !c.Body.TryGetValue("items", out rawItems) || !(rawItems is List<object>))
                throw new ApiException(400, "Thiếu danh sách mục tiêu.");
            var items = (List<object>)rawItems;
            foreach (var it in items)
            {
                var d = it as Dictionary<string, object>;
                if (d == null) continue;
                string code = MiniJson.Str(d, "code", "").Trim();
                if (string.IsNullOrEmpty(code)) continue;
                double val = MiniJson.Num(d, "target", 0);
                Sql.Exec(
                    "UPDATE dbo.EquipKpiTarget SET TargetValue = @v, UpdatedBy = @u, UpdatedAt = SYSDATETIME() " +
                    "WHERE YearNo = @y AND KpiCode = @c",
                    "@v", (decimal)val, "@u", c.Session.UserName, "@y", year, "@c", code);
            }
            Sql.Audit(c.Session.UserName, c.Client, "Cập nhật mục tiêu KPI Thiết bị", "Năm " + year);
            return Json.Obj("ok", true);
        }

        static object RunSnapshot(Ctx c)
        {
            string ym = ParseMonth(c.S("month", ""));
            string action = c.S("action", "recalc").Trim().ToLowerInvariant();
            if (action == "unlock")
            {
                Sql.Exec("UPDATE dbo.EquipKpiMonthly SET IsLocked = 0, LockedAt = NULL, LockedBy = NULL WHERE YearMonth = @ym", "@ym", ym);
                InvalidateMonthCache(ym);
                Sql.Audit(c.Session.UserName, c.Client, "Mở khóa KPI tháng", ym);
            }
            else
            {
                bool doLock = action == "lock";
                AutoSyncFromStatusEvents(ym);
                Sql.Exec("EXEC dbo.usp_SnapshotEquipKpiMonth @YearMonth = @ym, @Lock = @lk, @User = @u, @Force = 1",
                    "@ym", ym, "@lk", doLock ? 1 : 0, "@u", c.Session.UserName);
                lock (SyncLock) LastSyncAt[ym] = DateTime.UtcNow;
                Sql.Audit(c.Session.UserName, c.Client, doLock ? "Chốt snapshot KPI tháng" : "Tính lại KPI tháng", ym);
            }
            return Json.Obj("ok", true, "month", ym);
        }

        static object SaveMachineProfile(Ctx c)
        {
            int mid = BodyInt(c, "machineId", 0);
            if (mid <= 0) throw new ApiException(400, "Thiếu mã máy.");
            string drive = c.S("driveType", "").Trim();
            if (!string.IsNullOrEmpty(drive) && !ValidDrives.Contains(drive))
                throw new ApiException(400, "Loại truyền động chỉ nhận: Điện hoàn toàn / Thủy lực / Hybrid.");
            int yrVal = BodyInt(c, "manufactureYear", 0);
            int? yr = yrVal > 1980 ? (int?)yrVal : null;
            string eqSt = c.S("equipStatus", "").Trim();
            Sql.Exec(
                "UPDATE dbo.Machine SET DriveType = @dt, ManufactureYear = @yr, EquipStatus = @es WHERE MachineId = @m",
                "@dt", string.IsNullOrEmpty(drive) ? (object)DBNull.Value : drive,
                "@yr", yr.HasValue ? (object)yr.Value : DBNull.Value,
                "@es", string.IsNullOrEmpty(eqSt) ? (object)DBNull.Value : eqSt,
                "@m", mid);
            Sql.Audit(c.Session.UserName, c.Client, "Cập nhật hồ sơ kỹ thuật máy", "MachineId=" + mid + " (" + drive + ")");
            return Json.Obj("ok", true);
        }
    }
}
