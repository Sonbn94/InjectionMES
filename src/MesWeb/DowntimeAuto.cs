using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Tự gán lý do dừng (30/11/2026) để giảm số lần phải nhập: kéo dài, lịch nghỉ, không có shot ±N giờ, dừng ngắn. KHÔNG ghi đè lý do đã có.</summary>
    internal static class DowntimeAuto
    {
        static readonly object _lock = new object(); static DateTime _lastRun = DateTime.MinValue; static System.Threading.Timer _timer;
        static int _tickBusy;
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }   // 03/12/2026 (D4.6)
        internal static void Start() { _timer = new System.Threading.Timer(_ => Tick(), null, 45000, 60000); }   // mỗi 60 giây (trễ 45s)
        /// <summary>03/12/2026 (D4.1): timer nền nối lý do dừng (DtInherit – trước đây chạy trong GET /api/downtime/*) rồi tự gán lý do.</summary>
        static void Tick()
        {
            if (System.Threading.Interlocked.Exchange(ref _tickBusy, 1) == 1) return;
            try
            {
                try { int minM, run; Api.DtCfg(out minM, out run); Api.DtInherit(run); }
                catch (Exception ex) { Program.Log("Lý do dừng: timer nối lý do lỗi – " + ex.Message); }
                Run(false);
                try { PlanRun.AutoSyncShiftItems(false); }
                catch (Exception ex) { Program.Log("KHSX: timer tự ghép mã chạy lỗi – " + ex.Message); }
            }
            finally { System.Threading.Interlocked.Exchange(ref _tickBusy, 0); }
        }
        /// <summary>Chạy tối đa 1 lần / 60 giây (force = bỏ qua giới hạn). Trả số sự kiện đã gán.</summary>
        internal static int Run(bool force)
        {
            lock (_lock) { if (!force && (DateTime.Now - _lastRun).TotalSeconds < 60) return 0; _lastRun = DateTime.Now; }
            try { return RunCore(); } catch (Exception ex) { Program.Log("Lý do dừng tự động: lỗi – " + ex.Message); return 0; }
        }
        static int RunCore()
        {
            int minM, run; Api.DtCfg(out minM, out run);
            bool cal = SysSettings.Bool("dtAutoCalendar"); int preHolMin = cal ? SysSettings.Int("dtAutoPreHolidayMin") : 0; int noShotH = SysSettings.Int("dtAutoNoShotHours"), longH = SysSettings.Int("dtAutoLongHours");
            string shortCode = (SysSettings.Text("dtShortReason") ?? "").Trim(); int shortMinSec = Math.Max(0, SysSettings.Int("dtShortMinSec")); int stickyMin = Math.Max(1, SysSettings.Int("dtStickyMinShots"));
            var sticky = (SysSettings.Text("dtStickyReasons") ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim().ToUpperInvariant()).ToList();
            int days = Math.Max(2, Math.Min(14, SysSettings.Int("dtInheritMaxDays")));
            // Chỉ dùng mã lý do có thật trong dbo.StopReason (tránh lỗi khóa ngoại / mã gõ sai)
            var codes = new HashSet<string>(Sql.Query("SELECT Code FROM dbo.StopReason").Rows.Cast<DataRow>().Select(r => ((string)r[0]).ToUpperInvariant()));
            if (!codes.Contains("KHONGKH")) cal = false; if (!codes.Contains("KHONGKH")) { noShotH = 0; longH = 0; } if (shortCode != "" && !codes.Contains(shortCode.ToUpperInvariant())) shortCode = "";
            bool stopShift = Api.DtStopInheritOnShiftEnd();
            bool hasPlanFn = Api.HasShiftPlanFn();
            string planCols = hasPlanFn
                ? ", ISNULL(hpa.HasPlan, 0) AS HasPlan, CASE WHEN pr.StartTime IS NOT NULL AND (sha.ShiftDate <> shp.ShiftDate OR sha.ShiftId <> shp.ShiftId) THEN 1 ELSE 0 END AS CrossShift "
                : ", 0 AS HasPlan, 0 AS CrossShift ";
            string planJoins = hasPlanFn
                ? "OUTER APPLY dbo.fn_ShiftOfTime(a.StartTime) sha " +
                  "OUTER APPLY dbo.fn_ShiftOfTime(pr.StartTime) shp " +
                  "OUTER APPLY dbo.fn_MachineHasShiftPlan(a.MachineId, sha.ShiftDate, sha.ShiftId, a.StartTime) hpa "
                : "";
            int incOff = Api.DtIncludeOffline() ? 1 : 0;
            var t = Sql.Query(Api.DtGroupSql +
              "SELECT a.MachineId, a.StartTime, a.EndTime, a.StopSec, a.Reasons, a.ReasonCode AS GrpReason, a.Ids, " +
              "CASE WHEN a.EndTime >= DATEADD(second, -5, SYSDATETIME()) THEN 1 ELSE 0 END AS Ongoing, " +
              "CASE WHEN @h > 0 THEN (SELECT ISNULL(SUM(CAST(sh.ShotDelta AS bigint)), 0) FROM dbo.Shot sh WHERE sh.MachineId = a.MachineId AND sh.Ts >= DATEADD(hour, -@h, a.StartTime) AND sh.Ts < DATEADD(hour, @h, a.EndTime)) END AS ShotsAround, " +
              "pr.ReasonCode AS PrevReason, " +
              "(SELECT ISNULL(SUM(CAST(sh.ShotDelta AS bigint)), 0) FROM dbo.Shot sh WHERE sh.MachineId = a.MachineId AND sh.Ts > pr.StartTime AND sh.Ts < a.StartTime) AS ShotsSincePrev" + planCols +
              "FROM a OUTER APPLY (SELECT TOP 1 se.ReasonCode, se.StartTime FROM dbo.StatusEvent se WHERE se.MachineId = a.MachineId AND se.StartTime < a.StartTime " +
              "  AND se.StartTime >= DATEADD(day, -@dmax, a.StartTime) AND se.ReasonCode IS NOT NULL AND (se.Status IN (2, 3) OR (@incOff = 1 AND se.Status = 0)) ORDER BY se.StartTime DESC) pr " +
              planJoins +
              "WHERE a.EndTime >= @f AND ((a.NoReason > 0 AND a.Reasons <= 1) OR (@short <> N'' AND a.Reasons = 1 AND a.ReasonCode = @short AND a.StopSec >= @minSec)) ORDER BY a.MachineId, a.StartTime",   // lần dừng có 2 lý do trở lên: để người dùng tự chọn – không gán đè lý do khác
              "@f", DateTime.Now.AddDays(-days), "@m", DBNull.Value, "@run", run, "@incOff", incOff, "@h", noShotH, "@dmax", Math.Max(days, SysSettings.Int("dtInheritMaxDays")), "@short", shortCode, "@minSec", minM * 60);
            int total = 0; DateTime? recalcFrom = null, recalcTo = null; var now = DateTime.Now;
            foreach (DataRow r in t.Rows)
            {
                DateTime st = (DateTime)r["StartTime"], en = (DateTime)r["EndTime"]; long sec = Convert.ToInt64(r["StopSec"]); bool ongoing = Convert.ToInt32(r["Ongoing"]) == 1;
                int reasons = Convert.ToInt32(r["Reasons"]); string grpReason = r["GrpReason"] is DBNull ? null : (string)r["GrpReason"];
                // Gỡ dừng ngắn do hệ thống tự gán khi lần dừng đã nối dài >= ngưỡng hỏi (02/12/2026)
                if (shortCode != "" && reasons == 1 && string.Equals(grpReason, shortCode, StringComparison.OrdinalIgnoreCase) && sec >= minM * 60)
                {
                    int cleared = Sql.Exec(
                        "UPDATE dbo.StatusEvent SET ReasonCode = NULL, UpdatedBy = N'Tự động: bỏ dừng ngắn (dừng dài)' " +
                        "WHERE ReasonCode = @r AND UpdatedBy LIKE N'Tự động%' AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ',')) " +
                        "AND NOT EXISTS (SELECT 1 FROM dbo.StatusEvent x WHERE x.ReasonCode = @r AND ISNULL(x.UpdatedBy, N'') NOT LIKE N'Tự động%' AND x.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ',')))",   // người dùng tự chọn dừng ngắn → giữ, để luật 0 nối tiếp
                        "@r", grpReason, "@ids", (string)r["Ids"]);
                    if (cleared > 0) { if (recalcFrom == null || st < recalcFrom) recalcFrom = st; if (recalcTo == null || en > recalcTo) recalcTo = en; Program.Log("Lý do dừng tự động: bỏ dừng ngắn ở " + cleared + " sự kiện (dừng dài)"); continue; }
                }
                string prev = r["PrevReason"] is DBNull ? null : ((string)r["PrevReason"]).ToUpperInvariant(); long sincePrev = r["ShotsSincePrev"] is DBNull ? long.MaxValue : Convert.ToInt64(r["ShotsSincePrev"]);
                bool hasPlan = Convert.ToInt32(r["HasPlan"]) == 1;
                bool crossShift = Convert.ToInt32(r["CrossShift"]) == 1;
                double workSec = cal ? WorkCalendar.WorkingSeconds(st, en) : -1;
                double offSec = cal ? Math.Max(0.0, (en - st).TotalSeconds - workSec) : 0;
                string code = null, why = null;
                if (reasons == 1 && grpReason != null) { code = grpReason; why = "cùng lần dừng"; }   // 0. lần dừng đã có 1 lý do → đoạn còn trống nhận cùng lý do
                else if (prev != null && sticky.Contains(prev) && sincePrev < stickyMin && !(stopShift && crossShift && hasPlan)) { code = prev; why = "kéo dài"; }   // 1. lý do kéo dài tới khi có shot (dừng nối khi sang ca mới có KHSX)
                else if (cal && !ongoing && sec >= minM * 60 && workSec <= 0) { code = "KHONGKH"; why = "lịch nghỉ"; }   // 2. trọn trong ngày/ca nghỉ
                else if (cal && preHolMin > 0 && sec >= minM * 60 && workSec > 0 && workSec <= preHolMin * 60.0 && offSec >= 30 * 60.0) { code = "KHONGKH"; why = "xả nhựa trước lịch nghỉ"; }   // 2a. dừng xả nhựa cuối ca trước ngày nghỉ và kéo sang ngày nghỉ ≥ 30 phút
                else if (longH > 0 && sec >= longH * 3600L && !(stopShift && hasPlan)) { code = "KHONGKH"; why = "dừng quá " + longH + " giờ"; }   // 2b. dừng liên tục ≥ N giờ (không tự gán KHONGKH nếu ca đang có KHSX)
                else if (noShotH > 0 && !(stopShift && hasPlan) && !(r["ShotsAround"] is DBNull) && Convert.ToInt64(r["ShotsAround"]) == 0 && sec >= minM * 60
                         && (ongoing ? (now - st).TotalHours >= noShotH : (now - en).TotalHours >= noShotH)) { code = "KHONGKH"; why = "không có shot"; }   // 3. không shot ±N giờ
                else if (shortCode != "" && !ongoing && (now - en).TotalSeconds >= run && sec >= shortMinSec && sec < minM * 60) { code = shortCode; why = "dừng ngắn"; }   // 4. dừng ngắn dưới ngưỡng hỏi (chờ chạy lại >= runSec mới chốt)
                if (code == null) continue;
                DowntimeLog.Write((string)r["Ids"], code, null, "Tự động: " + why, "auto", true);
                // 08/12/2026: "cùng lần dừng" chép cả ghi chú + lý do cấp 2 của bản ghi đã gán trong lần dừng (trước chỉ chép mã → bản ghi sau trống ghi chú)
                string copyNote = why != "cùng lần dừng" ? "" :
                    ", Note = COALESCE(NULLIF(LTRIM(RTRIM(Note)), N''), (SELECT TOP 1 x.Note FROM dbo.StatusEvent x WHERE x.ReasonCode = @r AND NULLIF(LTRIM(x.Note), N'') IS NOT NULL AND x.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ',')) ORDER BY x.StartTime DESC)), " +
                    "ReasonL2Json = COALESCE(NULLIF(NULLIF(LTRIM(RTRIM(ReasonL2Json)), N''), N'[]'), (SELECT TOP 1 x.ReasonL2Json FROM dbo.StatusEvent x WHERE x.ReasonCode = @r AND ISNULL(x.ReasonL2Json, N'') NOT IN (N'', N'[]') AND x.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ',')) ORDER BY x.StartTime DESC))";
                int n = Sql.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, UpdatedBy = @u" + copyNote + " WHERE ReasonCode IS NULL AND (Status IN (2, 3) OR (@incOff = 1 AND Status = 0)) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                 "@r", code, "@u", "Tự động: " + why, "@incOff", incOff, "@ids", (string)r["Ids"]);
                total += n;
                if (n > 0 && !string.Equals(code, shortCode, StringComparison.OrdinalIgnoreCase)) { if (recalcFrom == null || st < recalcFrom) recalcFrom = st; if (recalcTo == null || en > recalcTo) recalcTo = en; }
            }
            if (recalcFrom != null) AnalysisApi.RecalcOee(recalcFrom.Value.AddDays(-1), recalcTo.Value);
            if (total > 0) Program.Log("Lý do dừng tự động: đã gán " + total + " sự kiện.");
            return total;
        }
    }
}
