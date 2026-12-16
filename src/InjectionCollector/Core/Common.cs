using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace InjectionCollector.Core
{
    /// <summary>Trạng thái máy – khớp bảng dbo.StatusName.</summary>
    public enum MachineStatus : byte { Offline = 0, Running = 1, Idle = 2, Alarm = 3 }

    /// <summary>Thông tin một máy, đọc từ bảng dbo.Machine.</summary>
    public class MachineInfo
    {
        public int MachineId;
        public string Code;
        public string IpAddress;
        public string Protocol;
        public string ConfigJson;
        public int PollIntervalMs;

        /// <summary>Chuỗi nhận diện cấu hình – đổi thì khởi động lại luồng của máy.</summary>
        public string Signature
        {
            get { return Code + "|" + IpAddress + "|" + Protocol + "|" + PollIntervalMs + "|" + ConfigJson; }
        }
    }

    /// <summary>Kết quả một lần đọc máy.</summary>
    public class Reading
    {
        public readonly Dictionary<string, double> Values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Bộ đếm shot của máy (null = driver không đọc được bộ đếm lần này).</summary>
        public long? ShotCounter;
        /// <summary>Thời gian chu kỳ (giây) do máy báo.</summary>
        public double? CycleTimeSec;
        /// <summary>true = máy đang báo lỗi; null = không biết.</summary>
        public bool? Alarm;
        public string AlarmText;
        /// <summary>true = PLC xác nhận cửa an toàn đang mở (không phải Emergency thật, vd. FANUC X8.4=1 &amp; X8.0=1).</summary>
        public bool DoorOpen;
        /// <summary>Cảnh báo KHÔNG làm dừng máy (vd. FANUC BATTERY LOW – pin nhớ yếu): ghi vào Cảnh báo máy nhưng KHÔNG đổi trạng thái / OEE (27/11/2026).</summary>
        public string WarningText;
        /// <summary>true = chế độ tự động/bán tự động; false = chế độ tay; null = không biết.</summary>
        public bool? AutoMode;
        /// <summary>Số shot driver tự đếm thêm (Modbus đếm sườn xung) – cộng dồn vào bộ đếm.</summary>
        public int ExtraShots;
        /// <summary>true = bỏ qua xung bộ đếm lần đọc này (vd. Moxa đếm khi máy không ở chế độ Auto): vẫn cập nhật mốc bộ đếm để không cộng dồn về sau, nhưng không ghi shot.</summary>
        public bool IgnoreShots;
        /// <summary>Tên các thông số CÀI ĐẶT (theo dõi thay đổi, không lưu theo shot). Có thể null.</summary>
        public HashSet<string> Setpoints;
        /// <summary>Tên các thông số chỉ lấy mẫu định kỳ (không lưu theo shot). Có thể null.</summary>
        public HashSet<string> Monitors;
        /// <summary>Danh sách cảnh báo đang có (null = driver không đọc được chi tiết).</summary>
        public List<AlarmItem> Alarms;
        /// <summary>false = các thông số Setpoint/Monitor trong lần đọc này là giá trị nhớ lại (driver đọc thưa), chưa hỏi lại máy.</summary>
        public bool SlowRefreshed = true;
        /// <summary>Thời điểm shot thật (driver nhận dữ liệu theo sự kiện, vd. Sumitomo); null = lúc đọc.</summary>
        public DateTime? ShotTime;
        /// <summary>true = driver còn shot đã nhận chờ đọc tiếp (Sumitomo bù shot dồn) → MachineRunner đọc lại sau 50 ms thay vì PollIntervalMs (03/12/2026).</summary>
        public bool MorePending;
        /// <summary>Lịch sử lỗi màn hình HMI từ MOLD 24i (16/12/2026); null = không có.</summary>
        public List<HmiAlarm> HmiAlarms;
    }

    public class HmiAlarm
    {
        public int No;
        public string Message;
        public DateTime Start;
        public DateTime? End;
        public bool IsClose;
    }

    public class AlarmItem
    {
        public int? No;
        public string Message;
        public string Key { get { return (No.HasValue ? No.Value.ToString() : "") + "|" + Message; } }
    }

    /// <summary>Giao diện driver giao thức. Mọi hàm gọi trên CÙNG một thread của máy.</summary>
    public interface IMachineDriver : IDisposable
    {
        bool IsConnected { get; }
        void Connect();
        void Disconnect();
        /// <summary>Đọc 1 lần; ném lỗi khi mất kết nối.</summary>
        Reading Read();
    }

    /// <summary>Ghi log ra file Logs\collector_yyyyMMdd.log và màn hình console.</summary>
    public static class Log
    {
        static readonly object Lock = new object();
        public static string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
        public static event Action<string, int?, string> Important;   // level, machineId, message
        public static int KeepDays = 30;
        static DateTime _cleaned = DateTime.MinValue;

        public static void Info(string msg) { Write("INFO", null, msg); }
        public static void Warn(string msg, int? machineId = null) { Write("WARN", machineId, msg); }
        public static void Error(string msg, int? machineId = null) { Write("ERROR", machineId, msg); }

        static void Write(string level, int? machineId, string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + level + "] " + msg;
            lock (Lock)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    if (_cleaned != DateTime.Today)
                    {
                        _cleaned = DateTime.Today;                      // mỗi ngày xóa file log cũ hơn 30 ngày
                        foreach (var f in Directory.GetFiles(Folder, "collector_*.log"))
                            if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-KeepDays)) try { File.Delete(f); } catch { }
                    }
                    File.AppendAllText(Path.Combine(Folder, "collector_" + DateTime.Now.ToString("yyyyMMdd") + ".log"),
                        line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
                if (Environment.UserInteractive) Console.WriteLine(line);
            }
            if (level != "INFO")
            {
                var h = Important;
                if (h != null) { try { h(level, machineId, msg); } catch { } }
            }
        }
    }

    /// <summary>Ghi JSON đơn giản cho cột Params.</summary>
    public static class JsonOut
    {
        public static string Object(IEnumerable<KeyValuePair<string, double>> values)
        {
            var sb = new StringBuilder("{");
            bool first = true;
            foreach (var kv in values)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(Escape(kv.Key)).Append("\":");
                if (double.IsNaN(kv.Value) || double.IsInfinity(kv.Value)) sb.Append("null");
                else sb.Append(kv.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            return sb.Append('}').ToString();
        }

        public static string StringMap(IEnumerable<KeyValuePair<string, string>> values)
        {
            var sb = new StringBuilder("{");
            bool first = true;
            foreach (var kv in values)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(Escape(kv.Key)).Append("\":\"").Append(Escape(kv.Value)).Append('"');
            }
            return sb.Append('}').ToString();
        }

        public static string Escape(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
