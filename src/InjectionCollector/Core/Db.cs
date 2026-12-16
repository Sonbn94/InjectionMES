using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading;

namespace InjectionCollector.Core
{
    /// <summary>
    /// Truy cập SQL Server. Lệnh ghi (shot, trạng thái, live) được xếp hàng và ghi bởi MỘT thread riêng,
    /// nên các luồng đọc máy không bao giờ bị chặn khi database chậm hoặc mất kết nối.
    /// Khi database lỗi, hàng đợi giữ tối đa MaxQueue lệnh rồi ghi bù.
    /// </summary>
    public class Db
    {
        const int MaxQueue = 200000;
        const int LogDropQueue = 5000;            // 04/12/2026 (A1.7): hàng đợi đang nghẽn → bỏ qua ghi CollectorLog vào SQL (đã ghi file)
        readonly string _cs;
        readonly BlockingCollection<Action<SqlConnection>> _queue = new BlockingCollection<Action<SqlConnection>>();
        readonly ConcurrentDictionary<int, Action<SqlConnection>> _latestLive = new ConcurrentDictionary<int, Action<SqlConnection>>();   // A1.6: gộp theo máy
        readonly ConcurrentDictionary<int, Action<SqlConnection>> _latestParam = new ConcurrentDictionary<int, Action<SqlConnection>>();
        Thread _writer;
        volatile bool _stop;
        int _stopTick;
        const int StopGraceMs = 20000;
        int _dropped;

        public Db(string connectionString) { _cs = connectionString; }
        public int QueueLength { get { return _queue.Count + _latestLive.Count + _latestParam.Count; } }

        /// <summary>JSON cài đặt hệ thống (dbo.WebSetting 'System') – nguồn đọc của SysSettings (26/11/2026).</summary>
        public string LoadSystemSettingsJson()
        {
            using (var c = Open())
            using (var cmd = new SqlCommand("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'System'", c) { CommandTimeout = 15 })
                return cmd.ExecuteScalar() as string;
        }

        public SqlConnection Open()
        {
            var c = new SqlConnection(_cs);
            c.Open();
            return c;
        }

        // ------------------------------------------------------------ đọc (đồng bộ)
        /// <summary>Máy bật thu thập và có Mẫu cấu hình. Giao thức = của mẫu; cấu hình = mẫu + đường kính trục vít (dbo.fn_MachineConfig);
        /// chu kỳ đọc = khóa PollIntervalMs trong cấu hình (không ghi = 1000 ms). SQL 39 – 26/11/2026.</summary>
        public List<MachineInfo> LoadMachines()
        {
            var list = new List<MachineInfo>();
            using (var c = Open())
            using (var cmd = new SqlCommand(
                "SELECT m.MachineId, m.Code, m.IpAddress, t.Protocol, dbo.fn_MachineConfig(m.MachineId) FROM dbo.Machine m " +
                "JOIN dbo.MachineTemplate t ON t.Code = m.TemplateCode WHERE m.Enabled = 1 ORDER BY m.SortOrder, m.Code", c))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    string cfg = r.IsDBNull(4) ? "{}" : r.GetString(4);
                    int poll = 1000;
                    try { poll = (int)MiniJson.Num(MiniJson.Parse(cfg) as Dictionary<string, object>, "PollIntervalMs", 1000); } catch { }
                    list.Add(new MachineInfo
                    {
                        MachineId = r.GetInt32(0),
                        Code = r.GetString(1),
                        IpAddress = r.IsDBNull(2) ? "" : r.GetString(2),
                        Protocol = r.GetString(3),
                        ConfigJson = cfg,
                        PollIntervalMs = poll,
                    });
                }
            }
            return list;
        }

        /// <summary>Bộ đếm shot và thời điểm shot cuối đã lưu (để không mất shot khi khởi động lại dịch vụ).</summary>
        public void LoadLive(int machineId, out long? shotCount, out DateTime? lastShot, out byte? status, out DateTime? since, out DateTime? lastUpdate)
        {
            shotCount = null; lastShot = null; status = null; since = null; lastUpdate = null;
            using (var c = Open())
            using (var cmd = new SqlCommand("SELECT ShotCount, LastShotTime, Status, StatusSince, LastUpdate FROM dbo.MachineLive WHERE MachineId = @m", c))
            {
                cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                using (var r = cmd.ExecuteReader())
                    if (r.Read())
                    {
                        if (!r.IsDBNull(0)) shotCount = r.GetInt64(0);
                        if (!r.IsDBNull(1)) lastShot = r.GetDateTime(1);
                        status = r.GetByte(2);
                        since = r.GetDateTime(3);
                        lastUpdate = r.GetDateTime(4);
                    }
            }
        }

        /// <summary>Chu kỳ chuẩn (giây) của khuôn đang chạy trên máy, null nếu chưa khai báo khuôn.</summary>
        public double? LoadStdCycle(int machineId)
        {
            using (var c = Open())
            using (var cmd = new SqlCommand(
                // LEFT JOIN: lần ghi gần nhất là THÁO KHUÔN (MoldId NULL) => máy không có khuôn => null
                "SELECT TOP (1) md.StdCycleSec FROM dbo.MoldChange mc LEFT JOIN dbo.Mold md ON md.MoldId = mc.MoldId " +
                "WHERE mc.MachineId = @m AND mc.StartTime <= SYSDATETIME() ORDER BY mc.StartTime DESC, mc.Id DESC", c))
            {
                cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                object o = cmd.ExecuteScalar();
                return o == null || o is DBNull ? (double?)null : Convert.ToDouble(o);
            }
        }

        /// <summary>Giá trị cài đặt đã biết (để không ghi nhầm "thay đổi" khi dịch vụ khởi động lại).</summary>
        public Dictionary<string, double> LoadSetpoints(int machineId)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            using (var c = Open())
            using (var cmd = new SqlCommand("SELECT ParamName, Value FROM dbo.ParamCurrent WHERE MachineId = @m AND Kind = 'Setpoint' AND Value IS NOT NULL", c))
            {
                cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) d[r.GetString(0)] = r.GetDouble(1);
            }
            return d;
        }

        public void CalcOee()
        {
            using (var c = Open())
            using (var cmd = new SqlCommand("dbo.usp_CalcOee", c) { CommandType = CommandType.StoredProcedure, CommandTimeout = 300 })
                cmd.ExecuteNonQuery();
        }

        // ------------------------------------------------------------ ghi (xếp hàng)
        public void EnqueueShot(int machineId, DateTime ts, long? counter, int delta, double? cycle, string paramsJson)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "IF NOT EXISTS (SELECT 1 FROM dbo.Shot WHERE MachineId = @m AND Ts = @t) " +
                    "INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec, Params) VALUES (@m, @t, @n, @d, @c, @p)", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = ts;
                    cmd.Parameters.Add("@n", SqlDbType.BigInt).Value = (object)counter ?? DBNull.Value;
                    cmd.Parameters.Add("@d", SqlDbType.Int).Value = delta;
                    cmd.Parameters.Add("@c", SqlDbType.Real).Value = NumF(cycle);
                    cmd.Parameters.Add("@p", SqlDbType.NVarChar, -1).Value = (object)paramsJson ?? DBNull.Value;
                    cmd.ExecuteNonQuery();
                }
            });
        }

        public void EnqueueStatus(int machineId, DateTime ts, MachineStatus st, string alarmText)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "IF NOT EXISTS (SELECT 1 FROM dbo.StatusEvent WHERE MachineId = @m AND StartTime = @t AND Status = @s) " +
                    "INSERT dbo.StatusEvent (MachineId, StartTime, Status, AlarmText) VALUES (@m, @t, @s, @a)", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = ts;
                    cmd.Parameters.Add("@s", SqlDbType.TinyInt).Value = (byte)st;
                    cmd.Parameters.Add("@a", SqlDbType.NVarChar, 200).Value = (object)Trunc(alarmText, 200) ?? DBNull.Value;
                    cmd.ExecuteNonQuery();
                }
            });
        }

        /// <summary>Thống kê truyền thông theo phút (độ trễ đọc, kết nối). Không quan trọng: bỏ qua nếu hàng đợi đầy hoặc chưa có bảng CommStat.</summary>
        public void EnqueueComm(int machineId, DateTime minute, int polls, int fails, int? readAvg, int? readMax, int connTries, int connFails, int? connAvg)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "IF OBJECT_ID(N'dbo.CommStat') IS NOT NULL BEGIN " +
                    "UPDATE dbo.CommStat SET Polls=@p, Fails=@f, ReadAvgMs=@ra, ReadMaxMs=@rm, ConnTries=@ct, ConnFails=@cf, ConnAvgMs=@ca WHERE MachineId=@m AND At=@t; " +
                    "IF @@ROWCOUNT = 0 INSERT dbo.CommStat (MachineId, At, Polls, Fails, ReadAvgMs, ReadMaxMs, ConnTries, ConnFails, ConnAvgMs) VALUES (@m, @t, @p, @f, @ra, @rm, @ct, @cf, @ca); END", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = minute;
                    cmd.Parameters.Add("@p", SqlDbType.Int).Value = polls;
                    cmd.Parameters.Add("@f", SqlDbType.Int).Value = fails;
                    cmd.Parameters.Add("@ra", SqlDbType.Int).Value = (object)readAvg ?? DBNull.Value;
                    cmd.Parameters.Add("@rm", SqlDbType.Int).Value = (object)readMax ?? DBNull.Value;
                    cmd.Parameters.Add("@ct", SqlDbType.Int).Value = connTries;
                    cmd.Parameters.Add("@cf", SqlDbType.Int).Value = connFails;
                    cmd.Parameters.Add("@ca", SqlDbType.Int).Value = (object)connAvg ?? DBNull.Value;
                    cmd.ExecuteNonQuery();
                }
            }, false);
        }

        public void EnqueueLive(int machineId, MachineStatus st, DateTime since, long? counter, DateTime? lastShot,
                                double? lastCycle, string alarmText, string lastError, string paramsJson)
        {
            DateTime now = DateTime.Now;
            // 04/12/2026 (A1.6): gộp theo MachineId (mỗi máy giữ tối đa 1 bản mới nhất trong RAM) chống tràn bộ nhớ x86 khi SQL mất lâu
            _latestLive[machineId] = c =>
            {
                using (var cmd = new SqlCommand(
                    "UPDATE dbo.MachineLive SET Status=@s, StatusSince=@since, ShotCount=@n, LastShotTime=@ls, LastCycleSec=@lc, " +
                    "AlarmText=@a, LastError=@e, ParamsJson=@p, LastUpdate=@u WHERE MachineId=@m; " +
                    "IF @@ROWCOUNT = 0 INSERT dbo.MachineLive (MachineId, Status, StatusSince, ShotCount, LastShotTime, LastCycleSec, " +
                    "AlarmText, LastError, ParamsJson, LastUpdate) VALUES (@m, @s, @since, @n, @ls, @lc, @a, @e, @p, @u);", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@s", SqlDbType.TinyInt).Value = (byte)st;
                    cmd.Parameters.Add("@since", SqlDbType.DateTime2).Value = since;
                    cmd.Parameters.Add("@n", SqlDbType.BigInt).Value = (object)counter ?? DBNull.Value;
                    cmd.Parameters.Add("@ls", SqlDbType.DateTime2).Value = (object)lastShot ?? DBNull.Value;
                    cmd.Parameters.Add("@lc", SqlDbType.Real).Value = NumF(lastCycle);
                    cmd.Parameters.Add("@a", SqlDbType.NVarChar, 200).Value = (object)Trunc(alarmText, 200) ?? DBNull.Value;
                    cmd.Parameters.Add("@e", SqlDbType.NVarChar, 300).Value = (object)Trunc(lastError, 300) ?? DBNull.Value;
                    cmd.Parameters.Add("@p", SqlDbType.NVarChar, -1).Value = (object)paramsJson ?? DBNull.Value;
                    cmd.Parameters.Add("@u", SqlDbType.DateTime2).Value = now;
                    cmd.ExecuteNonQuery();
                }
            };
        }

        public void EnqueueParamChange(int machineId, DateTime ts, string name, double? oldValue, double newValue)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "IF NOT EXISTS (SELECT 1 FROM dbo.ParamChange WHERE MachineId = @m AND Ts = @t AND ParamName = @n) " +
                    "INSERT dbo.ParamChange (MachineId, Ts, ParamName, OldValue, NewValue) VALUES (@m, @t, @n, @o, @v)", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = ts;
                    cmd.Parameters.Add("@n", SqlDbType.NVarChar, 100).Value = Trunc(name, 100);
                    cmd.Parameters.Add("@o", SqlDbType.Float).Value = Num(oldValue);
                    cmd.Parameters.Add("@v", SqlDbType.Float).Value = Num(newValue);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        /// <summary>Cập nhật giá trị hiện tại của mọi thông số. valuesJson = {"tên":giá trị}, kindsJson = {"tên":"Setpoint"|"Monitor"}.</summary>
        public void EnqueueParamCurrent(int machineId, string valuesJson, string kindsJson)
        {
            DateTime now = DateTime.Now;
            // 04/12/2026 (A1.6): gộp theo MachineId chống tích lũy JSON khi SQL mất kết nối
            _latestParam[machineId] = c =>
            {
                using (var cmd = new SqlCommand(
                    "MERGE dbo.ParamCurrent AS t USING (" +
                    " SELECT v.[key] AS n, TRY_CAST(v.[value] AS float) AS val, ISNULL(k.[value], 'Process') AS kind" +
                    " FROM OPENJSON(@v) v LEFT JOIN OPENJSON(@k) k ON k.[key] = v.[key] COLLATE DATABASE_DEFAULT) AS s" +
                    " ON t.MachineId = @m AND t.ParamName = s.n COLLATE DATABASE_DEFAULT" +
                    " WHEN MATCHED THEN UPDATE SET Value = s.val, Kind = s.kind, UpdatedAt = @u" +
                    " WHEN NOT MATCHED THEN INSERT (MachineId, ParamName, Kind, Value, UpdatedAt) VALUES (@m, s.n, s.kind, s.val, @u);", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@v", SqlDbType.NVarChar, -1).Value = valuesJson;
                    cmd.Parameters.Add("@k", SqlDbType.NVarChar, -1).Value = kindsJson;
                    cmd.Parameters.Add("@u", SqlDbType.DateTime2).Value = now;
                    cmd.ExecuteNonQuery();
                }
            };
        }

        public void EnqueueSample(int machineId, DateTime ts, string paramsJson)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "IF NOT EXISTS (SELECT 1 FROM dbo.Sample WHERE MachineId = @m AND Ts = @t) " +
                    "INSERT dbo.Sample (MachineId, Ts, Params) VALUES (@m, @t, @p)", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = new DateTime(ts.Ticks - ts.Ticks % TimeSpan.TicksPerSecond);
                    cmd.Parameters.Add("@p", SqlDbType.NVarChar, -1).Value = paramsJson;
                    cmd.ExecuteNonQuery();
                }
            }, important: false);
        }

        public void EnqueueAlarmStart(int machineId, DateTime ts, int? no, string message)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "IF NOT EXISTS (SELECT 1 FROM dbo.AlarmLog WHERE MachineId = @m AND StartTime = @t AND ISNULL(AlarmNo, -1) = ISNULL(@n, -1) AND Message = @msg) " +
                    "INSERT dbo.AlarmLog (MachineId, StartTime, AlarmNo, Message) VALUES (@m, @t, @n, @msg)", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = ts;
                    cmd.Parameters.Add("@n", SqlDbType.Int).Value = (object)no ?? DBNull.Value;
                    cmd.Parameters.Add("@msg", SqlDbType.NVarChar, 200).Value = Trunc(string.IsNullOrEmpty(message) ? "ALARM" : message, 200);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        /// <summary>Đóng cảnh báo đang mở. message = null: đóng mọi cảnh báo đang mở của máy.</summary>
        public void EnqueueAlarmEnd(int machineId, DateTime ts, int? no, string message)
        {
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "UPDATE dbo.AlarmLog SET EndTime = @t WHERE MachineId = @m AND EndTime IS NULL AND StartTime <= @t " +
                    "AND (@msg IS NULL OR (Message = @msg AND ISNULL(AlarmNo, -1) = ISNULL(@n, -1)))", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@t", SqlDbType.DateTime2).Value = ts;
                    cmd.Parameters.Add("@n", SqlDbType.Int).Value = (object)no ?? DBNull.Value;
                    cmd.Parameters.Add("@msg", SqlDbType.NVarChar, 200).Value = message == null ? (object)DBNull.Value : Trunc(message == "" ? "ALARM" : message, 200);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        /// <summary>Ghi lịch sử lỗi màn hình ROBOSHOT từ MOLD 24i gói 0x0002 (16/12/2026).</summary>
        public void EnqueueHmiAlarm(int machineId, HmiAlarm a)
        {
            if (a == null) return;
            DateTime start = FloorSec(a.Start);
            DateTime? end = a.End.HasValue ? FloorSec(a.End.Value) : (DateTime?)null;
            if (end.HasValue && end.Value < start) end = start;
            string msg = Trunc(string.IsNullOrEmpty(a.Message) ? "ALARM" : a.Message, 200);
            int no = a.No;
            bool isClose = a.IsClose;
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand(
                    "DECLARE @win int = CASE WHEN @c = 1 THEN 900 ELSE 2 END; " +
                    "WITH T AS (" +
                    " SELECT TOP (1) EndTime FROM dbo.AlarmLog" +
                    " WHERE MachineId = @m AND AlarmNo = @n AND Message = @msg" +
                    " AND StartTime BETWEEN DATEADD(second, -@win, @s) AND DATEADD(second, @win, @s)" +
                    " ORDER BY ABS(DATEDIFF(second, StartTime, @s)), Id DESC" +
                    ") " +
                    "UPDATE T SET EndTime = COALESCE(@e, EndTime); " +
                    "IF @@ROWCOUNT = 0 " +
                    "INSERT dbo.AlarmLog (MachineId, StartTime, EndTime, AlarmNo, Message) VALUES (@m, @s, @e, @n, @msg);", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = machineId;
                    cmd.Parameters.Add("@s", SqlDbType.DateTime2).Value = start;
                    cmd.Parameters.Add("@e", SqlDbType.DateTime2).Value = (object)end ?? DBNull.Value;
                    cmd.Parameters.Add("@n", SqlDbType.Int).Value = no;
                    cmd.Parameters.Add("@msg", SqlDbType.NVarChar, 200).Value = msg;
                    cmd.Parameters.Add("@c", SqlDbType.Bit).Value = isClose;
                    cmd.ExecuteNonQuery();
                }
            });
        }

        static DateTime FloorSec(DateTime dt) { return new DateTime(dt.Ticks - dt.Ticks % TimeSpan.TicksPerSecond); }

        public void EnqueueLog(string level, int? machineId, string message)
        {
            if (_queue.Count >= LogDropQueue) return;     // A1.7: không nhồi thêm CollectorLog khi hàng đợi đang nghẽn
            Enqueue(c =>
            {
                using (var cmd = new SqlCommand("INSERT dbo.CollectorLog (MachineId, Level, Message) VALUES (@m, @l, @msg)", c))
                {
                    cmd.Parameters.Add("@m", SqlDbType.Int).Value = (object)machineId ?? DBNull.Value;
                    cmd.Parameters.Add("@l", SqlDbType.VarChar, 10).Value = level;
                    cmd.Parameters.Add("@msg", SqlDbType.NVarChar, 500).Value = Trunc(message, 500);
                    cmd.ExecuteNonQuery();
                }
            }, important: false);
        }

        /// <summary>03/12/2026: NaN / ±Infinity không ghi được vào SQL (lỗi tham số làm kẹt lô) → ghi NULL.</summary>
        static object Num(double? v) { return v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? (object)v.Value : DBNull.Value; }
        static object NumF(double? v) { return v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? (object)(float)v.Value : DBNull.Value; }

        static string Trunc(string s, int n) { return s == null || s.Length <= n ? s : s.Substring(0, n); }

        void Enqueue(Action<SqlConnection> a, bool important = true)
        {
            if (_queue.Count >= MaxQueue)
            {
                if (!important) return;
                Action<SqlConnection> old;
                _queue.TryTake(out old);                  // bỏ lệnh cũ nhất
                if (Interlocked.Increment(ref _dropped) % 1000 == 1)
                    Log.Error("Hàng đợi database đầy – đang bỏ bớt dữ liệu cũ. Kiểm tra SQL Server!");
            }
            _queue.Add(a);
        }

        // ------------------------------------------------------------ thread ghi
        public void StartWriter()
        {
            _stop = false;
            _writer = new Thread(WriterLoop) { IsBackground = true, Name = "DbWriter" };
            _writer.Start();
        }

        public void StopWriter(int waitMs)
        {
            _stopTick = Environment.TickCount;    // 03/12/2026: mốc bắt đầu dừng – WriterLoop cố ghi nốt tới 20 giây
            _stop = true;
            if (_writer != null) _writer.Join(waitMs);
        }

        const int BatchSize = 200;

        static void Exec(SqlConnection c, string sql)
        {
            using (var cmd = new SqlCommand(sql, c)) cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// Lỗi do DỮ LIỆU của lệnh (vi phạm khóa, sai kiểu…) – chỉ những lỗi này mới bỏ lệnh.
        /// 24/11/2026: quá thời gian chờ (-2), deadlock (1205), chờ khóa (1222), lỗi mạng / phiên là lỗi TẠM: giữ lô, thử lại
        /// (trước đây bị coi là lỗi dữ liệu → mất shot / trạng thái khi SQL bận lúc xóa dữ liệu cũ, sao lưu, Grafana nặng).
        /// </summary>
        static bool IsDataError(Exception ex, SqlConnection conn)
        {
            var se = ex as SqlException;
            if (se == null)
            {
                // 03/12/2026: lỗi không phải SQL (ví dụ NullReference, Format, InvalidCast trong lệnh) mà kết nối vẫn sống → lỗi dữ liệu của lệnh,
                // bỏ đúng lệnh đó thay vì thử lại 5s/lần mãi mãi làm ngừng ghi DB cả xưởng. Lỗi kết nối (đóng, mạng, hết giờ) → vẫn giữ lô.
                if (ex is InvalidOperationException || ex is System.IO.IOException || ex is System.Net.Sockets.SocketException ||
                    ex is System.ComponentModel.Win32Exception || ex is TimeoutException) return false;
                return conn != null && conn.State == ConnectionState.Open && Alive(conn);
            }
            if (se.Class >= 17 || conn == null || conn.State != ConnectionState.Open) return false;
            foreach (SqlError e in se.Errors)
                if (Array.IndexOf(TransientSql, e.Number) >= 0) return false;
            // 26/11/2026: kết nối bị SQL Server cắt (ALTER DATABASE … WITH ROLLBACK IMMEDIATE, khởi động lại SQL) báo lỗi cấp thấp
            // "The connection is broken and recovery is not possible" trong khi conn.State vẫn Open → không phải lỗi dữ liệu
            if (se.Message.IndexOf("connection is broken", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return Alive(conn);   // còn nghi: hỏi thử SQL; không trả lời được = mất kết nối, KHÔNG bỏ lệnh
        }

        /// <summary>Kết nối còn dùng được không (SELECT 1). Dùng để phân biệt lệnh hỏng thật với kết nối đã bị cắt.</summary>
        static bool Alive(SqlConnection conn)
        {
            try { using (var cmd = new SqlCommand("IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; SELECT 1", conn) { CommandTimeout = 5 }) cmd.ExecuteScalar(); return true; }
            catch { return false; }
        }
        static readonly int[] TransientSql = { -2, 1205, 1222, 233, 64, 121, 10053, 10054, 10060, 4060, 3960, 8645, 701, 802, 1204, 17197, 18456, 8623, 8628 };

        void DrainLatest(ConcurrentDictionary<int, Action<SqlConnection>> map, List<Action<SqlConnection>> batch)
        {
            if (map.IsEmpty) return;
            foreach (int key in map.Keys)
            {
                if (batch.Count >= BatchSize) break;
                Action<SqlConnection> act;
                if (map.TryRemove(key, out act)) batch.Add(act);
            }
        }

        /// <summary>
        /// Ghi theo LÔ: gom tối đa 200 lệnh đang chờ vào một transaction (1 lần ghi log của SQL Server thay vì 200).
        /// Lô lỗi do dữ liệu -> hủy lô, ghi lại từng lệnh và bỏ đúng lệnh hỏng. Mất kết nối -> giữ nguyên lô, 5 giây sau thử lại.
        /// </summary>
        void WriterLoop()
        {
            SqlConnection conn = null;
            var batch = new List<Action<SqlConnection>>();
            DateTime lastErrLog = DateTime.MinValue;

            while (!_stop || _queue.Count > 0 || !_latestLive.IsEmpty || !_latestParam.IsEmpty || batch.Count > 0)
            {
                try
                {
                    if (batch.Count == 0)
                    {
                        Action<SqlConnection> first;
                        if (_queue.TryTake(out first, _latestLive.IsEmpty && _latestParam.IsEmpty ? 500 : 10))
                        {
                            batch.Add(first);
                            Action<SqlConnection> more;
                            while (batch.Count < BatchSize && _queue.TryTake(out more)) batch.Add(more);
                        }
                        DrainLatest(_latestLive, batch);
                        DrainLatest(_latestParam, batch);
                        if (batch.Count == 0) continue;
                    }
                    if (conn == null || conn.State != ConnectionState.Open)
                    {
                        if (conn != null) conn.Dispose();
                        conn = Open();
                    }

                    if (batch.Count == 1) batch[0](conn);
                    else
                    {
                        Exec(conn, "BEGIN TRANSACTION");
                        foreach (var a in batch) a(conn);
                        Exec(conn, "COMMIT TRANSACTION");
                    }
                    batch.Clear();
                }
                catch (Exception ex)
                {
                    if (IsDataError(ex, conn))
                    {
                        try { Exec(conn, "IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION"); } catch { }
                        // ghi lại từng lệnh để chỉ bỏ lệnh hỏng
                        bool lost = false;
                        for (int i = 0; i < batch.Count && !lost; i++)
                        {
                            try { batch[i](conn); batch[i] = null; }
                            catch (Exception ex2)
                            {
                                if (IsDataError(ex2, conn)) { Log.Warn("Bỏ 1 lệnh ghi lỗi: " + ex2.Message); batch[i] = null; }
                                else lost = true;                       // mất kết nối giữa chừng: giữ các lệnh còn lại
                            }
                        }
                        batch.RemoveAll(a => a == null);
                        if (!lost) continue;
                    }
                    if ((DateTime.Now - lastErrLog).TotalSeconds > 60)
                    {
                        Log.Warn("SQL Server lỗi tạm / mất kết nối: " + ex.Message + " – giữ " + (_queue.Count + batch.Count) + " lệnh chờ ghi");
                        lastErrLog = DateTime.Now;
                    }
                    try { if (conn != null) conn.Dispose(); } catch { }
                    conn = null;
                    if (_stop)
                    {
                        // 03/12/2026: đang dừng dịch vụ mà SQL lỗi → thử lại mỗi 1s tới hạn 20s kể từ lúc StopWriter, rồi mới bỏ
                        if (unchecked(Environment.TickCount - _stopTick) > StopGraceMs)
                        {
                            Log.Error("Dừng dịch vụ khi SQL Server lỗi – bỏ " + (_queue.Count + batch.Count) + " lệnh chưa ghi");
                            break;
                        }
                        Thread.Sleep(1000);
                        continue;
                    }
                    Thread.Sleep(5000);
                }
            }
            if (conn != null) conn.Dispose();
        }
    }
}
