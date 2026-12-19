using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Lấy mẫu định kỳ mỗi 5 phút để ghi nhận số nhân viên của từng tổ đang online web MES theo ca.
    /// </summary>
    internal static class CrewOnlineJob
    {
        static Timer _timer;
        static int _busy;
        static bool _installed;

        public static bool Installed()
        {
            if (_installed) return true;
            try
            {
                object o = Sql.Scalar(
                    "SELECT CASE WHEN OBJECT_ID(N'dbo.ShiftCrewOnline', N'U') IS NOT NULL " +
                    "AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.fn_CrewOfShift') AND name = N'CrewSource') " +
                    "THEN 1 ELSE 0 END");
                if (o != null && o != DBNull.Value && Convert.ToInt32(o) == 1)
                    _installed = true;
            }
            catch (Exception ex) { Program.Log("[WARN] CrewOnline: lỗi kiểm tra bảng ShiftCrewOnline – " + ex.Message); }
            return _installed;
        }

        public static Dictionary<string, int> CountOnlineByCrew(DateTime since)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int[] ids = Sessions.OnlineUserIds(since);
            if (ids == null || ids.Length == 0) return map;

            var ph = new StringBuilder();
            var args = new object[ids.Length * 2];
            for (int i = 0; i < ids.Length; i++)
            {
                if (i > 0) ph.Append(',');
                string p = "@u" + i;
                ph.Append(p);
                args[i * 2] = p;
                args[i * 2 + 1] = ids[i];
            }

            string sql =
                "SELECT e.CrewCode, COUNT(DISTINCT e.EmpCode) AS n " +
                "FROM dbo.Employee e " +
                "JOIN dbo.AppUser u ON u.UserName = e.UserName " +
                "WHERE u.UserId IN (" + ph.ToString() + ") AND e.Active = 1 AND e.CrewCode IS NOT NULL " +
                "GROUP BY e.CrewCode";
            var dt = Sql.Query(sql, args);
            foreach (DataRow r in dt.Rows)
            {
                string code = r["CrewCode"] == DBNull.Value ? null : Convert.ToString(r["CrewCode"]);
                int n = r["n"] == DBNull.Value ? 0 : Convert.ToInt32(r["n"]);
                if (!string.IsNullOrEmpty(code) && n > 0)
                    map[code] = n;
            }
            return map;
        }

        public static void Start()
        {
            if (_timer != null) return;
            _timer = new Timer(Tick, null, 85000, 300000);
        }

        public static void StopTimer()
        {
            Timer t = _timer;
            _timer = null;
            if (t != null) t.Dispose();
        }

        static void Tick(object _)
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                if (!SysSettings.Bool("crewOnlineAuto") || !Installed()) return;

                DateTime d;
                int s;
                DateTime st = WorkCalendar.ShiftOf(DateTime.Now, out d, out s);
                if (s <= 0) return;

                int mins = SysSettings.Int("crewOnlineMinutes");
                if (mins <= 0) mins = 15;
                DateTime since = DateTime.Now.AddMinutes(-mins);
                var counts = CountOnlineByCrew(since < st ? st : since);   // không đếm thao tác trước giờ vào ca (người ca trước)
                if (counts.Count == 0) return;

                const string upsert =
                    "UPDATE dbo.ShiftCrewOnline " +
                    "SET Samples = Samples + 1, UserSamples = UserSamples + @n, " +
                    "    PeakUsers = CASE WHEN @n > PeakUsers THEN @n ELSE PeakUsers END, " +
                    "    LastAt = SYSDATETIME() " +
                    "WHERE ShiftDate = @d AND ShiftId = @s AND CrewCode = @c; " +
                    "IF @@ROWCOUNT = 0 " +
                    "INSERT INTO dbo.ShiftCrewOnline (ShiftDate, ShiftId, CrewCode, Samples, UserSamples, PeakUsers) " +
                    "VALUES (@d, @s, @c, 1, @n, @n);";

                foreach (var kv in counts)
                    Sql.Exec(upsert, "@d", d.Date, "@s", s, "@c", kv.Key, "@n", kv.Value);
            }
            catch (Exception ex)
            {
                Program.Log("CrewOnlineJob: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }
    }
}
