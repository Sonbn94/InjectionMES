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
        internal static void Start() { _timer = new System.Threading.Timer(_ => Run(false), null, 30000, 60000); }   // mỗi 60 giây
        /// <summary>Chạy tối đa 1 lần / 60 giây (force = bỏ qua giới hạn). Trả số sự kiện đã gán.</summary>
        internal static int Run(bool force)
        {
            lock (_lock) { if (!force && (DateTime.Now - _lastRun).TotalSeconds < 60) return 0; _lastRun = DateTime.Now; }
            try { return RunCore(); } catch (Exception ex) { Program.Log("Lý do dừng tự động: lỗi – " + ex.Message); return 0; }
        }
        static int RunCore()
        {
            int minM, run; Api.DtCfg(out minM, out run);
            bool cal = SysSettings.Bool("dtAutoCalendar"); int noShotH = SysSettings.Int("dtAutoNoShotHours"), longH = SysSettings.Int("dtAutoLongHours");
            string shortCode = (SysSettings.Text("dtShortReason") ?? "").Trim(); int stickyMin = Math.Max(1, SysSettings.Int("dtStickyMinShots"));
            var sticky = (SysSettings.Text("dtStickyReasons") ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim().ToUpperInvariant()).ToList();
            int days = Math.Max(2, Math.Min(14, SysSettings.Int("dtInheritMaxDays")));
            // Chỉ dùng mã lý do có thật trong dbo.StopReason (tránh lỗi khóa ngoại / mã gõ sai)
            var codes = new HashSet<string>(Sql.Query("SELECT Code FROM dbo.StopReason").Rows.Cast<DataRow>().Select(r => ((string)r[0]).ToUpperInvariant()));
            if (!codes.Contains("KHONGKH")) cal = false; if (!codes.Contains("KHONGKH")) { noShotH = 0; longH = 0; } if (shortCode != "" && !codes.Contains(shortCode.ToUpperInvariant())) shortCode = "";
            var t = Sql.Query(Api.DtGroupSql +
              "SELECT a.MachineId, a.StartTime, a.EndTime, a.StopSec, a.Reasons, a.ReasonCode AS GrpReason, a.Ids, " +
              "CASE WHEN a.EndTime >= DATEADD(second, -5, SYSDATETIME()) THEN 1 ELSE 0 END AS Ongoing, " +
              "CASE WHEN @h > 0 THEN (SELECT ISNULL(SUM(CAST(sh.ShotDelta AS bigint)), 0) FROM dbo.Shot sh WHERE sh.MachineId = a.MachineId AND sh.Ts >= DATEADD(hour, -@h, a.StartTime) AND sh.Ts < DATEADD(hour, @h, a.EndTime)) END AS ShotsAround, " +
              "pr.ReasonCode AS PrevReason, " +
              "(SELECT ISNULL(SUM(CAST(sh.ShotDelta AS bigint)), 0) FROM dbo.Shot sh WHERE sh.MachineId = a.MachineId AND sh.Ts > pr.StartTime AND sh.Ts < a.StartTime) AS ShotsSincePrev " +
              "FROM a OUTER APPLY (SELECT TOP 1 se.ReasonCode, se.StartTime FROM dbo.StatusEvent se WHERE se.MachineId = a.MachineId AND se.StartTime < a.StartTime " +
              "  AND se.StartTime >= DATEADD(day, -@dmax, a.StartTime) AND se.ReasonCode IS NOT NULL AND se.Status IN (0, 2, 3) ORDER BY se.StartTime DESC) pr " +
              "WHERE a.EndTime >= @f AND a.NoReason > 0 AND a.Reasons <= 1 ORDER BY a.MachineId, a.StartTime",   // lần dừng có 2 lý do trở lên: để người dùng tự chọn – không gán đè lý do khác
              "@f", DateTime.Now.AddDays(-days), "@m", DBNull.Value, "@run", run, "@incOff", Api.DtIncludeOffline() ? 1 : 0, "@h", noShotH, "@dmax", Math.Max(days, SysSettings.Int("dtInheritMaxDays")));
            int total = 0; DateTime? recalcFrom = null, recalcTo = null; var now = DateTime.Now;
            foreach (DataRow r in t.Rows)
            {
                DateTime st = (DateTime)r["StartTime"], en = (DateTime)r["EndTime"]; long sec = Convert.ToInt64(r["StopSec"]); bool ongoing = Convert.ToInt32(r["Ongoing"]) == 1;
                string prev = r["PrevReason"] is DBNull ? null : ((string)r["PrevReason"]).ToUpperInvariant(); long sincePrev = r["ShotsSincePrev"] is DBNull ? long.MaxValue : Convert.ToInt64(r["ShotsSincePrev"]);
                string code = null, why = null;
                if (Convert.ToInt32(r["Reasons"]) == 1 && !(r["GrpReason"] is DBNull)) { code = (string)r["GrpReason"]; why = "cùng lần dừng"; }   // 0. lần dừng đã có 1 lý do → đoạn còn trống nhận cùng lý do
                else if (prev != null && sticky.Contains(prev) && sincePrev < stickyMin) { code = prev; why = "kéo dài"; }                                   // 1. lý do kéo dài tới khi có shot
                else if (cal && !ongoing && sec >= minM * 60 && WorkCalendar.WorkingSeconds(st, en) <= 0) { code = "KHONGKH"; why = "lịch nghỉ"; }   // 2. trọn trong ngày/ca nghỉ
                else if (longH > 0 && sec >= longH * 3600L) { code = "KHONGKH"; why = "dừng quá " + longH + " giờ"; }   // 2b. dừng liên tục ≥ N giờ (anh Sơn duyệt 30/11: chấp nhận gán nhầm khi máy hỏng, người dùng sửa lại)
                else if (noShotH > 0 && !(r["ShotsAround"] is DBNull) && Convert.ToInt64(r["ShotsAround"]) == 0 && sec >= minM * 60
                         && (ongoing ? (now - st).TotalHours >= noShotH : (now - en).TotalHours >= noShotH)) { code = "KHONGKH"; why = "không có shot"; }   // 3. không shot ±N giờ
                else if (shortCode != "" && !ongoing && sec >= 60 && sec < minM * 60) { code = shortCode; why = "dừng ngắn"; }                    // 4. dừng ngắn dưới ngưỡng hỏi
                if (code == null) continue;
                DowntimeLog.Write((string)r["Ids"], code, null, "Tự động: " + why, "auto", true);
                int n = Sql.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, UpdatedBy = @u WHERE ReasonCode IS NULL AND Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                 "@r", code, "@u", "Tự động: " + why, "@ids", (string)r["Ids"]);
                total += n;
                if (n > 0 && !string.Equals(code, shortCode, StringComparison.OrdinalIgnoreCase)) { if (recalcFrom == null || st < recalcFrom) recalcFrom = st; if (recalcTo == null || en > recalcTo) recalcTo = en; }
            }
            if (recalcFrom != null) AnalysisApi.RecalcOee(recalcFrom.Value.AddDays(-1), recalcTo.Value);
            if (total > 0) Program.Log("Lý do dừng tự động: đã gán " + total + " sự kiện.");
            return total;
        }
    }
}
