using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Giám sát truyền thông máy đúc và máy chủ (24/11/2026, specs\005-giam-sat-truyen-thong).
    /// - Collector ghi dbo.CommStat (độ trễ đọc / kết nối theo phút); MesWeb ping từng máy mỗi phút (PingMs, % mất gói) và lấy mẫu máy chủ (dbo.SysStat).
    /// - API đọc: tổng quan theo máy, chuỗi thời gian, lần mất kết nối, máy chủ. Thông báo: COMM_SLOW, COMM_FLAP, SYS_DISK.
    /// Bảng: Database\32_GiamSatTruyenThong.sql. Giữ 45 ngày.
    /// </summary>
    internal static class CommMonitorApi
    {
        // ---------------------------------------------------------------- số đo thời gian trả lời của web
        static long _webSumMs; static int _webReqs;
        public static void WebHit(int ms) { Interlocked.Add(ref _webSumMs, ms); Interlocked.Increment(ref _webReqs); }

        static bool? _installed; static DateTime _checked;
        internal static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _checked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Sql.Scalar("SELECT OBJECT_ID(N'dbo.CommStat')") is int; } catch { _installed = false; }
            _checked = DateTime.Now; return _installed.Value;
        }
        static void Need() { if (!Installed()) throw new ApiException(503, "Chưa cài Database\\32_GiamSatTruyenThong.sql."); }

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/comm/overview", Role.Viewer, Overview);
            w.Map("GET", "/api/comm/machine", Role.Viewer, MachineSeries);
            w.Map("GET", "/api/comm/system", Role.Engineer, System_);
            w.Map("GET", "/api/comm/outages", Role.Viewer, Outages);
        }

        // ---------------------------------------------------------------- lấy mẫu mỗi phút
        static Timer _timer; internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }   // 03/12/2026 (D4.6)
        static int _busy; static DateTime _cleaned = DateTime.MinValue;
        static PerformanceCounter _cpu; static DateTime _firstTick = DateTime.MinValue;
        public static void Start()
        {
            try { _cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total"); _cpu.NextValue(); } catch { _cpu = null; }
            _timer = new Timer(_ => Tick(), null, 15000, 60000);
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                if (!Installed()) return;
                var minute = DateTime.Now; minute = new DateTime(minute.Year, minute.Month, minute.Day, minute.Hour, minute.Minute, 0);
                // --- ping từng máy (giới hạn tối đa 8 luồng song song, tránh chiếm 37 luồng ThreadPool cùng lúc)
                var machines = Sql.Query("SELECT MachineId, IpAddress FROM dbo.Machine WHERE Enabled = 1 AND IpAddress IS NOT NULL AND LTRIM(RTRIM(IpAddress)) <> ''").Rows.Cast<DataRow>()
                                  .Select(r => new { Id = Convert.ToInt32(r["MachineId"]), Ip = ((string)r["IpAddress"]).Trim() }).ToList();
                var pingTask = Task.Run(() => Parallel.ForEach(machines, new ParallelOptions { MaxDegreeOfParallelism = 8 }, m => PingOne(m.Id, m.Ip, minute)));
                try { pingTask.Wait(20000); } catch { }
                // --- máy chủ
                SampleSystem(minute);
                if (_cleaned != DateTime.Today)
                {
                    _cleaned = DateTime.Today;
                    int keep = InjectionCollector.Core.SysSettings.Int("commKeepDays");   // Cài đặt hệ thống (26/11/2026)
                    int n = Sql.Exec("DELETE dbo.CommStat WHERE At < DATEADD(day, -@k, SYSDATETIME()); DELETE dbo.SysStat WHERE At < DATEADD(day, -@k, SYSDATETIME())", "@k", keep);
                    if (n > 0) Program.Log("Giám sát truyền thông: đã dọn " + n + " dòng cũ hơn " + keep + " ngày.");
                }
            }
            catch (Exception ex) { LogErr("Giám sát truyền thông: " + ex.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        static DateTime _lastErr = DateTime.MinValue;
        static void LogErr(string m) { if ((DateTime.Now - _lastErr).TotalMinutes >= 30) { _lastErr = DateTime.Now; Program.Log(m); } }

        static void PingOne(int machineId, string ip, DateTime minute)
        {
            try
            {
                var rtts = new List<long>(); int sent = 3;
                using (var p = new Ping())
                    for (int i = 0; i < sent; i++)
                    {
                        try { var r = p.Send(ip, 1000); if (r.Status == IPStatus.Success) rtts.Add(r.RoundtripTime); } catch { }
                        if (i < sent - 1) Thread.Sleep(250);
                    }
                int loss = (int)Math.Round(100.0 * (sent - rtts.Count) / sent);
                object avg = rtts.Count > 0 ? (object)(int)Math.Round(rtts.Average()) : DBNull.Value;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        Sql.Exec("UPDATE dbo.CommStat SET PingMs = @p, PingLossPct = @l WHERE MachineId = @m AND At = @t; " +
                                 "IF @@ROWCOUNT = 0 INSERT dbo.CommStat (MachineId, At, PingMs, PingLossPct) VALUES (@m, @t, @p, @l)", "@p", avg, "@l", loss, "@m", machineId, "@t", minute);
                        break;
                    }
                    catch (System.Data.SqlClient.SqlException ex) { if (ex.Number != 2627 && ex.Number != 2601) throw; }     // collector vừa tạo dòng: thử lại bằng UPDATE
                }
            }
            catch (Exception ex) { LogErr("Giám sát truyền thông – ping " + ip + ": " + ex.Message); }
        }

        [StructLayout(LayoutKind.Sequential)]
        class MemStatus
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MemStatus)); public uint dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool GlobalMemoryStatusEx([In, Out] MemStatus s);

        static decimal? FreeGb(string root)
        {
            try { var d = new DriveInfo(root); return d.IsReady ? Math.Round((decimal)d.AvailableFreeSpace / 1073741824m, 1) : (decimal?)null; } catch { return null; }
        }

        static void SampleSystem(DateTime minute)
        {
            object cpu = DBNull.Value, mem = DBNull.Value, memFree = DBNull.Value;
            try { if (_cpu != null) cpu = (int)Math.Round(Math.Max(0, Math.Min(100, _cpu.NextValue()))); } catch { }
            try { var m = new MemStatus(); if (GlobalMemoryStatusEx(m)) { mem = (int)m.dwMemoryLoad; memFree = (int)(m.ullAvailPhys / 1048576UL); } } catch { }
            string photoRoot = "E:\\"; try { photoRoot = Path.GetPathRoot(PhotoStore.Root) ?? "E:\\"; } catch { }
            var c = FreeGb("C:\\"); var e = FreeGb(photoRoot);
            int sqlMs = -1; try { var sw = System.Diagnostics.Stopwatch.StartNew(); Sql.Scalar("SELECT 1"); sqlMs = (int)sw.ElapsedMilliseconds; } catch { }
            long sum = Interlocked.Exchange(ref _webSumMs, 0); int reqs = Interlocked.Exchange(ref _webReqs, 0);
            object age = DBNull.Value; try { var a = Sql.Scalar("SELECT DATEDIFF(second, MAX(LastUpdate), SYSDATETIME()) FROM dbo.MachineLive"); if (a != null && !(a is DBNull)) age = Convert.ToInt32(a); } catch { }
            Sql.Exec("IF NOT EXISTS (SELECT 1 FROM dbo.SysStat WHERE At = @t) INSERT dbo.SysStat (At, CpuPct, MemPct, MemFreeMB, DiskCFreeGB, DiskEFreeGB, SqlPingMs, WebAvgMs, WebReqs, CollectorAgeSec) VALUES (@t, @cpu, @mem, @mf, @c, @e, @sq, @wa, @wr, @age)",
                     "@t", minute, "@cpu", cpu, "@mem", mem, "@mf", memFree, "@c", (object)c, "@e", (object)e, "@sq", sqlMs >= 0 ? (object)sqlMs : DBNull.Value,
                     "@wa", reqs > 0 ? (object)(int)(sum / reqs) : DBNull.Value, "@wr", reqs, "@age", age);
        }

        /// <summary>Ổ chứa ảnh (PhotoStore.Root), dạng "D:". Cột DiskEFreeGB của SysStat là ổ này (tên cột giữ từ bản đầu, khi ảnh ở E:).</summary>
        internal static string DataDrive
        {
            get { try { return (Path.GetPathRoot(PhotoStore.Root) ?? "E:\\").TrimEnd('\\'); } catch { return "E:"; } }
        }

        /// <summary>Bản sao lưu DB mới nhất: MES_yyyyMMdd_HHmm.bak trong &lt;ổ cố định&gt;\MES_Backup (Database\backup_database.bat). null = không thấy.</summary>
        internal static FileInfo LastBackup(out int count)
        {
            FileInfo best = null; count = 0;
            foreach (var dr in DriveInfo.GetDrives())
            {
                try
                {
                    if (dr.DriveType != DriveType.Fixed || !dr.IsReady) continue;
                    var dir = new DirectoryInfo(Path.Combine(dr.RootDirectory.FullName, "MES_Backup"));
                    if (!dir.Exists) continue;
                    foreach (var f in dir.GetFiles("MES_2*.bak")) { count++; if (best == null || f.LastWriteTime > best.LastWriteTime) best = f; }
                }
                catch (Exception ex) { LogErr("Giám sát truyền thông: lỗi quét thư mục sao lưu ổ " + dr.Name + ": " + ex.Message); }
            }
            return best;
        }

        // ---------------------------------------------------------------- API
        static DateTime Win(Ctx c, int defHours, out DateTime to)
        {
            int h = Math.Max(1, Math.Min(24 * 30, c.QInt("hours") ?? defHours)); to = DateTime.Now; return to.AddHours(-h);
        }

        /// <summary>Tổng quan theo máy: trạng thái, tuổi dữ liệu, % kết nối 24 giờ / 7 ngày, số lần mất kết nối, độ trễ đọc, ping.</summary>
        static object Overview(Ctx c)
        {
            Need(); var now = DateTime.Now; var d1 = now.AddHours(-24); var d7 = now.AddDays(-7);
            var machines = Sql.Query("SELECT m.MachineId, m.Code, m.IpAddress, m.Enabled, l.Status, l.StatusSince, l.LastUpdate, l.LastError, DATEDIFF(second, l.LastUpdate, SYSDATETIME()) AS AgeSec " +
                                     "FROM dbo.Machine m LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId WHERE m.Enabled = 1 ORDER BY m.SortOrder, m.Code").Rows.Cast<DataRow>().ToList();
            var outs = Sql.Query("SELECT MachineId, StartTime, EndTime FROM dbo.vw_CommOutage WHERE Status = 0 AND (EndTime IS NULL OR EndTime >= @a)", "@a", d7).Rows.Cast<DataRow>().ToList();
            var s1 = StatsBy(d1, now); var s1h = StatsBy(now.AddHours(-1), now);
            bool showTech = c.Session != null && c.Session.Role >= Role.Engineer;
            var list = new List<object>();
            foreach (var m in machines)
            {
                int id = Convert.ToInt32(m["MachineId"]);
                Func<DateTime, double> outMin = from =>
                {
                    double tot = 0;
                    foreach (var o in outs.Where(x => Convert.ToInt32(x["MachineId"]) == id))
                    {
                        var st = (DateTime)o["StartTime"]; var en = o["EndTime"] is DBNull ? now : (DateTime)o["EndTime"];
                        if (st < from) st = from; if (en > now) en = now; if (en > st) tot += (en - st).TotalMinutes;
                    }
                    return tot;
                };
                Func<DateTime, int> outCount = from => outs.Count(x => Convert.ToInt32(x["MachineId"]) == id && (x["EndTime"] is DBNull || (DateTime)x["EndTime"] >= from));
                double o24 = outMin(d1), o7 = outMin(d7);
                Dictionary<string, object> a1, ah; s1.TryGetValue(id, out a1); s1h.TryGetValue(id, out ah);
                list.Add(Json.Obj("machineId", id, "code", m["Code"], "ip", showTech ? m["IpAddress"] : null, "status", m["Status"], "since", m["StatusSince"], "lastUpdate", m["LastUpdate"], "ageSec", m["AgeSec"], "lastError", showTech ? m["LastError"] : null,
                                  "up24", Math.Round(100.0 * (1 - o24 / (24 * 60)), 2), "up7", Math.Round(100.0 * (1 - o7 / (7 * 24 * 60)), 2),
                                  "outages24", outCount(d1), "outages7", outCount(d7), "outMin24", Math.Round(o24, 1), "outMin7", Math.Round(o7, 1),
                                  "h1", ah, "h24", a1));
            }
            return Json.Obj("machines", list, "now", now);
        }

        /// <summary>Số liệu CommStat gộp theo máy trong khoảng: độ trễ đọc (TB có trọng số, lớn nhất, p95 của TB từng phút), % lỗi đọc, lỗi kết nối, ping.</summary>
        static Dictionary<int, Dictionary<string, object>> StatsBy(DateTime from, DateTime to)
        {
            var res = new Dictionary<int, Dictionary<string, object>>();
            var t = Sql.Query("SELECT MachineId, SUM(Polls) AS Polls, SUM(Fails) AS Fails, " +
                              "CASE WHEN SUM(CASE WHEN ReadAvgMs IS NOT NULL THEN Polls END) > 0 THEN SUM(CAST(ReadAvgMs AS bigint) * Polls) / SUM(CASE WHEN ReadAvgMs IS NOT NULL THEN Polls END) END AS ReadAvg, " +
                              "MAX(ReadMaxMs) AS ReadMax, SUM(ConnTries) AS ConnTries, SUM(ConnFails) AS ConnFails, AVG(CAST(PingMs AS float)) AS PingAvg, AVG(CAST(PingLossPct AS float)) AS LossAvg, MAX(PingMs) AS PingMax " +
                              "FROM dbo.CommStat WHERE At >= @a AND At <= @b GROUP BY MachineId", "@a", from, "@b", to);
            var p95 = new Dictionary<int, double>();
            foreach (DataRow r in Sql.Query("SELECT DISTINCT MachineId, PERCENTILE_CONT(0.95) WITHIN GROUP (ORDER BY ReadAvgMs) OVER (PARTITION BY MachineId) AS P95 FROM dbo.CommStat WHERE At >= @a AND At <= @b AND ReadAvgMs IS NOT NULL", "@a", from, "@b", to).Rows)
                p95[Convert.ToInt32(r["MachineId"])] = Convert.ToDouble(r["P95"]);
            foreach (DataRow r in t.Rows)
            {
                int id = Convert.ToInt32(r["MachineId"]); long polls = r["Polls"] is DBNull ? 0 : Convert.ToInt64(r["Polls"]), fails = r["Fails"] is DBNull ? 0 : Convert.ToInt64(r["Fails"]);
                double pp; p95.TryGetValue(id, out pp);
                res[id] = Json.Obj("polls", polls, "fails", fails, "failPct", polls > 0 ? Math.Round(100.0 * fails / polls, 2) : (object)null,
                                   "readAvg", r["ReadAvg"] is DBNull ? null : (object)Convert.ToInt32(r["ReadAvg"]), "readMax", r["ReadMax"], "readP95", p95.ContainsKey(id) ? (object)Math.Round(pp) : null,
                                   "connTries", r["ConnTries"], "connFails", r["ConnFails"],
                                   "pingAvg", r["PingAvg"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["PingAvg"]), 1), "pingMax", r["PingMax"], "lossAvg", r["LossAvg"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["LossAvg"]), 1));
            }
            return res;
        }

        static int BucketMin(double hours) { return hours <= 3 ? 1 : hours <= 12 ? 5 : hours <= 48 ? 15 : hours <= 168 ? 60 : 180; }

        /// <summary>Chuỗi thời gian của một máy: độ trễ đọc TB / lớn nhất, ping, % mất gói, % lỗi đọc, số lần kết nối lỗi.</summary>
        static object MachineSeries(Ctx c)
        {
            Need(); int id = c.QInt("id") ?? 0; DateTime to; var from = Win(c, 6, out to); int b = BucketMin((to - from).TotalHours);
            var t = Sql.Query("SELECT DATEADD(minute, (DATEDIFF(minute, 0, At) / @b) * @b, 0) AS T, SUM(Polls) AS Polls, SUM(Fails) AS Fails, " +
                              "CASE WHEN SUM(CASE WHEN ReadAvgMs IS NOT NULL THEN Polls END) > 0 THEN SUM(CAST(ReadAvgMs AS bigint) * Polls) / SUM(CASE WHEN ReadAvgMs IS NOT NULL THEN Polls END) END AS ReadAvg, " +
                              "MAX(ReadMaxMs) AS ReadMax, SUM(ConnFails) AS ConnFails, AVG(CAST(PingMs AS float)) AS PingAvg, AVG(CAST(PingLossPct AS float)) AS Loss " +
                              "FROM dbo.CommStat WHERE MachineId = @m AND At >= @a AND At <= @z GROUP BY DATEADD(minute, (DATEDIFF(minute, 0, At) / @b) * @b, 0) ORDER BY 1",
                              "@b", b, "@m", id, "@a", from, "@z", to);
            var pts = new List<object>();
            foreach (DataRow r in t.Rows)
                pts.Add(Json.Obj("t", r["T"], "readAvg", r["ReadAvg"], "readMax", r["ReadMax"], "pingAvg", r["PingAvg"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["PingAvg"]), 1),
                                 "loss", r["Loss"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["Loss"]), 1),
                                 "failPct", !(r["Polls"] is DBNull) && Convert.ToInt64(r["Polls"]) > 0 ? Math.Round(100.0 * Convert.ToInt64(r["Fails"]) / Convert.ToInt64(r["Polls"]), 1) : (object)null, "connFails", r["ConnFails"]));
            return Json.Obj("from", from, "to", to, "bucketMin", b, "points", pts);
        }

        /// <summary>Máy chủ: mẫu mới nhất + chuỗi CPU / RAM / ổ đĩa / SQL / web / tuổi dữ liệu collector.</summary>
        static object System_(Ctx c)
        {
            if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Tab Máy chủ chỉ dành cho Kỹ sư trở lên.");   // trang comm mở cho Tổ trưởng, API này thì không
            Need(); DateTime to; var from = Win(c, 6, out to); int b = BucketMin((to - from).TotalHours);
            var last = Sql.Query("SELECT TOP (1) * FROM dbo.SysStat ORDER BY At DESC");
            var t = Sql.Query("SELECT DATEADD(minute, (DATEDIFF(minute, 0, At) / @b) * @b, 0) AS T, AVG(CAST(CpuPct AS float)) AS Cpu, MAX(MemPct) AS Mem, MIN(DiskCFreeGB) AS DiskC, MIN(DiskEFreeGB) AS DiskE, " +
                              "AVG(CAST(SqlPingMs AS float)) AS SqlMs, MAX(SqlPingMs) AS SqlMax, AVG(CAST(WebAvgMs AS float)) AS WebMs, MAX(WebAvgMs) AS WebMax, SUM(WebReqs) AS Reqs, MAX(CollectorAgeSec) AS Age " +
                              "FROM dbo.SysStat WHERE At >= @a AND At <= @z GROUP BY DATEADD(minute, (DATEDIFF(minute, 0, At) / @b) * @b, 0) ORDER BY 1", "@b", b, "@a", from, "@z", to);
            var pts = new List<object>();
            foreach (DataRow r in t.Rows)
                pts.Add(Json.Obj("t", r["T"], "cpu", r["Cpu"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["Cpu"]), 0), "mem", r["Mem"], "diskC", r["DiskC"], "diskE", r["DiskE"],
                                 "sqlMs", r["SqlMs"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["SqlMs"]), 1), "sqlMax", r["SqlMax"], "webMs", r["WebMs"] is DBNull ? null : (object)Math.Round(Convert.ToDouble(r["WebMs"]), 1), "webMax", r["WebMax"], "reqs", r["Reqs"], "age", r["Age"]));
            int nb; var bk = LastBackup(out nb);
            object backup = bk == null ? null : Json.Obj("file", bk.FullName, "at", bk.LastWriteTime, "mb", Math.Round(bk.Length / 1048576.0, 1),
                                                         "ageH", Math.Round((DateTime.Now - bk.LastWriteTime).TotalHours, 1), "count", nb);
            return Json.Obj("last", last.Rows.Count > 0 ? last : null, "from", from, "to", to, "bucketMin", b, "points", pts, "dataDrive", DataDrive, "backup", backup);
        }

        /// <summary>Các lần mất kết nối (Status = 0): bắt đầu, kết thúc, số phút; mới nhất trước.</summary>
        static object Outages(Ctx c)
        {
            Need(); DateTime to; var from = Win(c, 24 * 7, out to); int? m = c.QInt("machine"); int min = Math.Max(0, c.QInt("minMin") ?? 0);
            var t = Sql.Query("SELECT TOP (300) Id, MachineId, Machine, StartTime, EndTime, CAST(Minutes AS decimal(12,1)) AS Minutes FROM dbo.vw_CommOutage WHERE Status = 0 AND (EndTime IS NULL OR EndTime >= @a) AND StartTime <= @z " +
                              (m.HasValue ? "AND MachineId = " + m.Value + " " : "") + "AND Minutes >= @mm ORDER BY StartTime DESC", "@a", from, "@z", to, "@mm", min);
            return Json.Obj("from", from, "to", to, "outages", t);
        }

        // ---------------------------------------------------------------- thông báo (Notify.cs gọi)
        /// <summary>COMM_SLOW: độ trễ đọc trung bình 5 phút gần nhất vượt rule.Thr (ms).</summary>
        internal static List<NotifyApi.Incident> DetectSlow(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            foreach (DataRow r in Sql.Query("SELECT c.MachineId, m.Code, SUM(CAST(c.ReadAvgMs AS bigint) * c.Polls) / NULLIF(SUM(c.Polls), 0) AS Avg5 FROM dbo.CommStat c JOIN dbo.Machine m ON m.MachineId = c.MachineId " +
                                            "WHERE c.At >= DATEADD(minute, -5, SYSDATETIME()) AND c.Polls > 0 AND c.ReadAvgMs IS NOT NULL GROUP BY c.MachineId, m.Code HAVING SUM(c.Polls) >= 10").Rows)
            {
                if (r["Avg5"] is DBNull || Convert.ToDouble(r["Avg5"]) < rule.Thr) continue;
                int id = Convert.ToInt32(r["MachineId"]);
                var i = new NotifyApi.Incident { Id = id, MachineId = id, Key = "SLOW:" + id };
                i.Vars["may"] = (string)r["Code"]; i.Vars["ms"] = Convert.ToInt32(r["Avg5"]).ToString(); list.Add(i);
            }
            return list;
        }

        /// <summary>COMM_FLAP: số lần mất kết nối trong 60 phút gần nhất ≥ rule.Thr.</summary>
        internal static List<NotifyApi.Incident> DetectFlap(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            // 14/12/2026: bỏ lần mất kết nối "đồng loạt" (≥ 5 máy cùng mất trong ±10 s = khởi động lại MesCollector / sự cố chung), không phải máy chập chờn
            foreach (DataRow r in Sql.Query("SELECT e.MachineId, m.Code, COUNT(*) AS N FROM dbo.StatusEvent e JOIN dbo.Machine m ON m.MachineId = e.MachineId WHERE e.Status = 0 AND e.StartTime >= DATEADD(minute, -60, SYSDATETIME()) " +
                "AND (SELECT COUNT(DISTINCT x.MachineId) FROM dbo.StatusEvent x WHERE x.Status = 0 AND x.StartTime >= DATEADD(second, -10, e.StartTime) AND x.StartTime <= DATEADD(second, 10, e.StartTime)) < 5 GROUP BY e.MachineId, m.Code").Rows)
            {
                int n = Convert.ToInt32(r["N"]); if (n < rule.Thr) continue; int id = Convert.ToInt32(r["MachineId"]);
                var i = new NotifyApi.Incident { Id = id, MachineId = id, Key = "FLAP:" + id };
                i.Vars["may"] = (string)r["Code"]; i.Vars["so_lan"] = n.ToString(); list.Add(i);
            }
            return list;
        }

        /// <summary>SYS_DISK: ổ C hoặc ổ chứa ảnh còn trống ít hơn rule.Thr (GB).</summary>
        internal static List<NotifyApi.Incident> DetectDisk(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            var t = Sql.Query("SELECT TOP (1) DiskCFreeGB, DiskEFreeGB FROM dbo.SysStat WHERE At >= DATEADD(minute, -10, SYSDATETIME()) ORDER BY At DESC");
            if (t.Rows.Count == 0) return list; var r = t.Rows[0];
            foreach (var x in new[] { new { Name = "C:", Col = "DiskCFreeGB" }, new { Name = DataDrive, Col = "DiskEFreeGB" } })
            {
                if (r[x.Col] is DBNull) continue; double gb = Convert.ToDouble(r[x.Col]); if (gb >= rule.Thr) continue;
                var i = new NotifyApi.Incident { Id = 0, Key = "DISK:" + x.Name }; i.Vars["o"] = x.Name; i.Vars["gb"] = gb.ToString("0.#", CultureInfo.InvariantCulture); list.Add(i);
            }
            return list;
        }
    }
}
