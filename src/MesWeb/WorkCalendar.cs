using System;
using System.Collections.Generic;
using System.Data;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Lịch sản xuất (29/11/2026 – SQL 53): xác định một ca / thời điểm có KHSX (IsWorking = true) hay nghỉ xưởng (false).
    /// Thứ tự ưu tiên khớp 100% dbo.usp_CalcOee và dbo.usp_CalcShotHour:
    ///   1. Dòng ngoại lệ theo đúng (WorkDate, ShiftId) trong dbo.WorkCalendar.
    ///   2. Dòng ngoại lệ cả ngày (WorkDate, ShiftId IS NULL) trong dbo.WorkCalendar.
    ///   3. Mặc định Chủ nhật theo cài đặt hệ thống sundayDayOff (ca trong ngày) / sundayNightOff (ca qua đêm).
    ///   4. Các ngày còn lại (Thứ 2 – Thứ 7) = có KHSX (true).
    /// Lưu ý: Ca đêm Thứ 7 (ShiftDate = Thứ 7, 20:00 T7 -> 08:00 CN) thuộc Thứ 7 nên KHÔNG bị ảnh hưởng bởi nghỉ Chủ nhật.
    /// </summary>
    internal static class WorkCalendar
    {
        class ShiftDef
        {
            public int Id;
            public TimeSpan Start, End;
            public bool Overnight { get { return End <= Start; } }
        }

        class Snap
        {
            public List<ShiftDef> Shifts = new List<ShiftDef>();
            public Dictionary<DateTime, bool> ByDay = new Dictionary<DateTime, bool>();
            public Dictionary<Tuple<DateTime, int>, bool> ByShift = new Dictionary<Tuple<DateTime, int>, bool>();
        }

        static readonly object _lock = new object();
        static Snap _snap;
        static DateTime _loaded = DateTime.MinValue;
        static bool? _installed;

        /// <summary>Đã cài 53_LichSanXuat_OeeChuNhat.sql (có bảng dbo.WorkCalendar) chưa?</summary>
        internal static bool Installed()
        {
            if (_installed == true) return true;
            try { _installed = Sql.Scalar("SELECT OBJECT_ID(N'dbo.WorkCalendar')") is int; } catch { _installed = false; }
            return _installed == true;
        }

        internal static void Invalidate()
        {
            lock (_lock) { _loaded = DateTime.MinValue; _installed = null; }
        }

        static Snap Load()
        {
            lock (_lock)
            {
                if (_snap != null && (DateTime.Now - _loaded).TotalSeconds < 30) return _snap;
                var s = new Snap();
                try
                {
                    foreach (DataRow r in Sql.Query("SELECT ShiftId, StartTime, EndTime FROM dbo.Shift WHERE Active = 1 ORDER BY StartTime").Rows)
                        s.Shifts.Add(new ShiftDef { Id = Convert.ToInt32(r[0]), Start = (TimeSpan)r[1], End = (TimeSpan)r[2] });
                    if (Installed())
                    {
                        foreach (DataRow r in Sql.Query("SELECT WorkDate, ShiftId, IsWorking FROM dbo.WorkCalendar").Rows)
                        {
                            DateTime d = ((DateTime)r[0]).Date;
                            bool w = Convert.ToBoolean(r[2]);
                            if (r[1] is DBNull) s.ByDay[d] = w;
                            else s.ByShift[Tuple.Create(d, Convert.ToInt32(r[1]))] = w;
                        }
                    }
                    _snap = s;
                    _loaded = DateTime.Now;
                }
                catch (Exception ex)
                {
                    Program.Log("Lịch sản xuất: lỗi tải – " + ex.Message);
                    if (_snap == null) return s;   // không lưu snapshot thiếu ngày nghỉ vào cache
                }
                return _snap;
            }
        }

        static bool IsShiftWorking(Snap s, DateTime shiftDate, ShiftDef sh)
        {
            DateTime d = shiftDate.Date;
            bool w;
            if (s.ByShift.TryGetValue(Tuple.Create(d, sh.Id), out w)) return w;
            if (s.ByDay.TryGetValue(d, out w)) return w;
            if (d.DayOfWeek == DayOfWeek.Sunday)
                return sh.Overnight ? !SysSettings.Bool("sundayNightOff") : !SysSettings.Bool("sundayDayOff");
            return true;
        }

        /// <summary>Ca (shiftDate, shiftId) có KHSX hay không.</summary>
        internal static bool IsShiftWorking(DateTime shiftDate, int shiftId)
        {
            var s = Load();
            foreach (var sh in s.Shifts)
                if (sh.Id == shiftId) return IsShiftWorking(s, shiftDate, sh);
            return true;
        }

        /// <summary>Thời điểm ts có đang nằm trong một ca làm việc (có KHSX) hay không.</summary>
        internal static bool IsWorkingAt(DateTime ts)
        {
            var s = Load();
            if (s.Shifts.Count == 0) return true;
            for (int off = 0; off >= -1; off--)
            {
                DateTime d = ts.Date.AddDays(off);
                foreach (var sh in s.Shifts)
                {
                    DateTime s0 = d + sh.Start, s1 = (sh.Overnight ? d.AddDays(1) : d) + sh.End;
                    if (ts >= s0 && ts < s1) return IsShiftWorking(s, d, sh);
                }
            }
            return true;
        }

        /// <summary>Ca chứa thời điểm ts: ngày ca, mã ca, giờ bắt đầu ca (rơi vào khoảng trống giữa 2 ca → ca bắt đầu gần nhất trước ts). Không khai báo ca → ngày dương lịch, mã 0.</summary>
        internal static DateTime ShiftOf(DateTime ts, out DateTime shiftDate, out int shiftId)
        {
            var s = Load();
            shiftDate = ts.Date; shiftId = 0; DateTime best = ts.Date;
            bool found = false;
            for (int off = 0; off >= -1; off--)
            {
                DateTime d = ts.Date.AddDays(off);
                foreach (var sh in s.Shifts)
                {
                    DateTime s0 = d + sh.Start;
                    if (s0 <= ts && (!found || s0 > best)) { best = s0; shiftDate = d; shiftId = sh.Id; found = true; }
                }
            }
            return best;
        }

        /// <summary>Tổng số giây của khoảng [from, to) giao với các ca có KHSX (bỏ qua phần rơi vào ca nghỉ Chủ nhật / ngày Lễ).</summary>
        internal static double WorkingSeconds(DateTime from, DateTime to)
        {
            if (to <= from) return 0;
            var s = Load();
            if (s.Shifts.Count == 0) return (to - from).TotalSeconds;
            if ((to - from).TotalDays > 95) return (to - from).TotalSeconds;   // chặn biên an toàn
            double sec = 0;
            DateTime d0 = from.Date.AddDays(-1), d1 = to.Date;
            for (DateTime d = d0; d <= d1; d = d.AddDays(1))
            {
                foreach (var sh in s.Shifts)
                {
                    if (!IsShiftWorking(s, d, sh)) continue;
                    DateTime s0 = d + sh.Start, s1 = (sh.Overnight ? d.AddDays(1) : d) + sh.End;
                    DateTime a = s0 > from ? s0 : from, b = s1 < to ? s1 : to;
                    if (b > a) sec += (b - a).TotalSeconds;
                }
            }
            return sec;
        }
    }
}
