using System;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Shot theo giờ (25/11/2026): shot + thời gian Chạy / Dừng / Lỗi / Mất kết nối của từng máy theo từng giờ → OEE theo giờ (A, P).
    /// Bảng dbo.ShotHour + dbo.usp_CalcShotHour + dbo.vw_ShotHour: Database\34_ShotTheoGio_KhachHang.sql.
    /// Tự tính 3 giờ gần nhất mỗi 5 phút; mỗi giờ tính lại 2 ngày gần nhất (lý do dừng có kế hoạch nhập muộn).
    /// </summary>
    internal static class ShotHourApi
    {
        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/shothour", Role.Viewer, List);
        }

        static readonly System.Collections.Generic.Dictionary<string, DateTime> _queued = new System.Collections.Generic.Dictionary<string, DateTime>();
        static bool? _inst;
        internal static bool Installed()
        {
            if (_inst == true) return true;
            try { _inst = Sql.Scalar("SELECT OBJECT_ID(N'dbo.vw_ShotHour')") is int; } catch { _inst = false; }
            return _inst == true;
        }

        /// <summary>
        /// GET /api/shothour?date=yyyy-MM-dd&amp;days=1&amp;machine= – ngày sản xuất bắt đầu từ giờ vào ca sớm nhất (vd. 08:00 → 08:00 hôm sau).
        /// Chỉ đọc (03/12/2026): việc tính do luồng nền làm.
        /// </summary>
        static object List(Ctx c)
        {
            if (!Installed()) throw new ApiException(400, "Chưa cài Database\\34_ShotTheoGio_KhachHang.sql.");
            int days = c.QInt("days") ?? 1;
            if (days < 1 || days > 31) throw new ApiException(400, "Chọn từ 1 đến 31 ngày.");
            object st = Sql.Scalar("SELECT MIN(StartTime) FROM dbo.Shift WHERE Active = 1");
            TimeSpan start = st is TimeSpan ? (TimeSpan)st : TimeSpan.Zero;
            start = TimeSpan.FromHours(Math.Floor(start.TotalHours));
            DateTime today = DateTime.Now < DateTime.Today + start ? DateTime.Today.AddDays(-1) : DateTime.Today;   // trước giờ vào ca đầu = ngày sản xuất hôm trước
            DateTime d = c.QDate("date", today).Date;
            DateTime from = d + start, to = from.AddDays(days);
            var rows = Sql.Query(
                "SELECT h.MachineId, h.MachineCode, h.HourStart, h.ElapsedSec, h.PlannedSec, h.RunSec, h.IdleSec, h.AlarmSec, h.OfflineSec, h.BreakSec, h.PlannedStopSec, " +
                "h.Shots, h.Parts, h.AvgCycleSec, h.StdCycleSec, h.Availability, h.Performance, " +
                "CASE WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'') END AS Mold, md.AssetCode AS AssetNo, md.ProductName AS Customer " +
                "FROM dbo.vw_ShotHour h JOIN dbo.Machine m ON m.MachineId = h.MachineId LEFT JOIN dbo.Mold md ON md.MoldId = h.MoldId " +
                "WHERE h.HourStart >= @f AND h.HourStart < @t AND (@m IS NULL OR h.MachineId = @m) " +
                "ORDER BY m.SortOrder, m.Code, h.HourStart",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
            // 03/12/2026 (D4.1): GET chỉ đọc. Tick nền chỉ tính 3 giờ gần nhất + 2 ngày gần nhất; khoảng ngày cũ chưa có dữ liệu → xếp tính nền, người xem tải lại sau
            bool calculating = false;
            if (rows.Rows.Count == 0 && from < DateTime.Today.AddDays(-2) && from < DateTime.Now)
            {
                calculating = true;
                string ck = from.ToString("yyyyMMddHH") + "|" + to.ToString("yyyyMMddHH");      // nhớ đã xếp tính ~30 phút để không xếp lại mỗi lần mở
                lock (_queued)
                {
                    DateTime at;
                    if (!_queued.TryGetValue(ck, out at) || (DateTime.Now - at).TotalMinutes >= 30) { _queued[ck] = DateTime.Now; AnalysisApi.RecalcShotHourRange(from, to); }
                    if (_queued.Count > 200) _queued.Clear();
                }
            }
            return Json.Obj("date", d.ToString("yyyy-MM-dd"), "from", from, "to", to, "rows", rows, "calculating", calculating);
        }

        // ================================================================== tự tính
        static Timer _timer;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static int _busy;
        static int _lastFullHour = -1;
        static DateTime _lastErrLog = DateTime.MinValue;

        public static void Start()
        {
            _timer = new Timer(_ => Tick(), null, 45000, 300000);
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                if (!Installed()) return;
                DateTime now = DateTime.Now;
                if (now.Hour != _lastFullHour && now.Minute >= 5)
                {
                    _lastFullHour = now.Hour;
                    Sql.ExecLocked(AnalysisApi.CalcLock, 60000, 600, "EXEC dbo.usp_CalcShotHour @From = @f", "@f", now.Date.AddDays(-2));    // 03/12/2026 (D3.6): chung khóa 'CalcOee' với tính lại OEE
                }
                else Sql.ExecLocked(AnalysisApi.CalcLock, 60000, 600, "EXEC dbo.usp_CalcShotHour");
            }
            catch (Exception ex)
            {
                if (DateTime.Now - _lastErrLog > TimeSpan.FromHours(1)) { _lastErrLog = DateTime.Now; Program.Log("Shot theo giờ: lỗi tính – " + ex.Message); }
            }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
    }
}
