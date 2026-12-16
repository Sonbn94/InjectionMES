using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    /// <summary>
    /// Máy chủ nhận dữ liệu từ FANUC MOLD 24i (giao thức TCP, tài liệu TaiLieu\MOLD24_GiaoThuc.md, bảng đính chính đầu file là chuẩn).
    /// Máy MOLD 24i tự kết nối tới máy chủ (cổng SysSettings "mold24Port", mặc định 9100); phân máy theo IP nguồn.
    ///
    /// AN TOÀN (BẮT BUỘC): chỉ gửi xuống máy: bắt tay 0x0100, hỏi dữ liệu 0x0020 và ACK (MsgType=2) cho gói máy đẩy lên.
    /// TUYỆT ĐỐI KHÔNG gửi lệnh nào khác (0x2000 ghi file khuôn, 0x0080, 0x1000, 0x0800...).
    ///
    /// Cấu hình trong ConfigJson của máy FOCAS (khối "Mold24"; không có / Enabled=false → máy chạy FOCAS như cũ):
    ///   "Mold24": {
    ///     "Enabled": true,
    ///     "TempMap": { "96": "Nhiet_VP", "108": "Nhiet_N1" },   // khóa = offset ASCII (chuỗi số, ô 6 ký tự, ÷10 = °C), giá trị = tên khóa
    ///     "Cols":    { "5": "TGPhun", "7": "ApSuat" }            // khóa = số cột Promoni (đánh số từ 1, cột 10 = số shot), giá trị = tên khóa
    ///   }
    /// TempMap có khai báo → chỉ lấy các offset đó với tên đó; không có → mặc định 14 vùng Nhiet01..Nhiet14 ở offset
    /// 84,90,96,102,108,114,120,126,132,138,234,240,426,432.
    /// Cols có khai báo → chỉ lấy đúng các cột đó; không có → cột 4..200 có giá trị số (bỏ cột 10), tên M24_C###, tối đa 40 khóa mỗi shot.
    /// </summary>
    public static class Mold24Server
    {
        const int MaxFrame = 0x4E000;
        const int RingSize = 60;
        const int AsciiNhietLen = 6;
        const int PromoniLenOff = 4100, PromoniTextOff = 4112, PromoniMaxLen = 4000;
        const int ShotCol = 10, DefaultColFrom = 4, DefaultColTo = 200, DefaultColMax = 40;
        static readonly int[] DefaultTempOffsets = { 84, 90, 96, 102, 108, 114, 120, 126, 132, 138, 234, 240, 426, 432 };

        static readonly object Lk = new object();
        static readonly Dictionary<string, Mold24Station> Stations = new Dictionary<string, Mold24Station>();
        static readonly Dictionary<string, DateTime> WarnedUnknown = new Dictionary<string, DateTime>();
        static TcpListener _listener;
        static bool _started;
        static volatile bool _shutdown;      // đặt trong Stop(): không mở lại cổng cho tới khi dịch vụ khởi động lại (ResetShutdown)
        static volatile bool _warnedPcDate;
        static DateTime _openFailAt = DateTime.MinValue;   // lần mở cổng lỗi gần nhất: không thử lại / log quá 1 lần mỗi 10 phút
        static int _gen;                     // thế hệ lắng nghe: vòng Accept / phiên cũ tự thoát sau Stop()

        // ------------------------------------------------------------------ trạng thái 1 máy
        public class Mold24Station
        {
            public string Ip, Code;
            public int Refs;                                  // số bộ đọc đang đăng ký (nạp lại cấu hình có thể chồng 2 bộ đọc ngắn hạn)
            public Socket Sock;
            public DateTime LastRx = DateTime.MinValue;
            public string MachineIdOnHmi, OrderCode;
            public Dictionary<int, string> TempMap, Cols;     // null = mặc định
            public Dictionary<string, double> Temps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            public DateTime TempsTime = DateTime.MinValue;
            readonly Dictionary<long, Dictionary<string, double>> _shots = new Dictionary<long, Dictionary<string, double>>();
            readonly Queue<long> _order = new Queue<long>();
            long _lastShotNo = long.MinValue;
            public int PushCount;
            const int MaxClockObs = 20, MaxAlarms = 1000;
            readonly Queue<TimeSpan> _clockObs = new Queue<TimeSpan>();
            readonly Queue<HmiAlarm> _alarms = new Queue<HmiAlarm>();
            public volatile bool WarnedBadAlarmLen;

            /// <summary>Phiên mới: GIỮ độ lệch giờ đã học (lỗi gửi ngay sau khi tắt / bật máy vẫn đúng giờ), đặt lại _lastShotNo để dòng đầu của phiên không tính là quan sát (16/12/2026).</summary>
            public void ResetClockForNewSession()
            {
                lock (this)
                {
                    _lastShotNo = long.MinValue;
                }
            }

            public TimeSpan GetClockOffset()
            {
                lock (this)
                {
                    if (_clockObs.Count == 0) return TimeSpan.Zero;
                    TimeSpan min = TimeSpan.MaxValue;
                    foreach (var t in _clockObs) if (t < min) min = t;
                    return min;
                }
            }

            public void EnqueueAlarms(List<HmiAlarm> list)
            {
                if (list == null || list.Count == 0) return;
                lock (this)
                {
                    foreach (var a in list)
                    {
                        if (_alarms.Count >= MaxAlarms) _alarms.Dequeue();
                        _alarms.Enqueue(a);
                    }
                }
            }

            public List<HmiAlarm> TakeAlarms()
            {
                lock (this)
                {
                    if (_alarms.Count == 0) return null;
                    var res = new List<HmiAlarm>(_alarms);
                    _alarms.Clear();
                    return res;
                }
            }

            public bool Alive(int sec)
            {
                lock (this) return Sock != null && (DateTime.Now - LastRx).TotalSeconds <= sec;
            }

            public void Touch() { lock (this) LastRx = DateTime.Now; }

            /// <summary>Bản sao nhiệt độ live mới nhất; rỗng nếu chưa có hoặc cũ hơn sec giây.</summary>
            public Dictionary<string, double> GetTemps(int sec)
            {
                lock (this)
                {
                    if (sec >= 0 && (DateTime.Now - TempsTime).TotalSeconds > sec) return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);   // quá hạn: không trả nhiệt cũ
                    return new Dictionary<string, double>(Temps, StringComparer.OrdinalIgnoreCase);
                }
            }

            /// <summary>Giá trị cột Promoni của shot có số 'counter' (không có → false). Trả bản sao.</summary>
            public bool TryGetShot(long counter, out Dictionary<string, double> values)
            {
                lock (this)
                {
                    Dictionary<string, double> v;
                    if (_shots.TryGetValue(counter, out v)) { values = new Dictionary<string, double>(v, StringComparer.OrdinalIgnoreCase); return true; }
                }
                values = null;
                return false;
            }

            public void SetConfig(Dictionary<int, string> tempMap, Dictionary<int, string> cols)
            {
                lock (this) { TempMap = tempMap; Cols = cols; }
            }

            /// <summary>Giải mã 1 gói trả lời 0x0020 (payload ≥ 4112 byte; gói chuẩn 10000 byte): nhiệt live + dòng Promoni.</summary>
            public void Decode0020(byte[] p)
            {
                if (p == null || p.Length < PromoniTextOff) return;
                lock (this)
                {
                    // --- nhiệt live (vùng ASCII, ô 6 ký tự, ÷10 → °C do TempUnit 0)
                    var temps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    if (TempMap != null)
                    {
                        foreach (var kv in TempMap) AddTemp(temps, p, kv.Key, kv.Value);
                    }
                    else
                    {
                        for (int i = 0; i < DefaultTempOffsets.Length; i++)
                            AddTemp(temps, p, DefaultTempOffsets[i], "Nhiet" + (i + 1).ToString("00", CultureInfo.InvariantCulture));
                    }
                    if (temps.Count > 0) { Temps = temps; TempsTime = DateTime.Now; }

                    // --- Promoni: UInt32 độ dài tại 4100, chuỗi ASCII từ 4112, cắt tại \0, tách ','
                    uint len = (uint)(p[PromoniLenOff] | (p[PromoniLenOff + 1] << 8) | (p[PromoniLenOff + 2] << 16) | (p[PromoniLenOff + 3] << 24));
                    if (len == 0 || len > PromoniMaxLen) return;
                    int n = (int)Math.Min(len, (uint)(p.Length - PromoniTextOff));
                    int end = 0;
                    while (end < n && p[PromoniTextOff + end] != 0) end++;
                    if (end == 0) return;
                    string[] parts = Encoding.ASCII.GetString(p, PromoniTextOff, end).Split(',');
                    if (parts.Length < ShotCol) return;
                    long shotNo;
                    if (!long.TryParse(parts[ShotCol - 1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out shotNo)) return;
                    if (shotNo == _lastShotNo) return;               // dòng Promoni đổi đúng 1 lần mỗi shot
                    // 16/12/2026: chỉ quan sát lệch giờ máy khi shotNo đổi ngay trong phiên (_lastShotNo khác long.MinValue)
                    if (_lastShotNo != long.MinValue) ObserveClock(parts);
                    _lastShotNo = shotNo;

                    var rec = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    if (Cols != null)
                    {
                        foreach (var kv in Cols) AddCol(rec, parts, kv.Key, kv.Value);
                    }
                    else
                    {
                        for (int c = DefaultColFrom; c <= DefaultColTo && c <= parts.Length && rec.Count < DefaultColMax; c++)
                            if (c != ShotCol) AddCol(rec, parts, c, "M24_C" + c.ToString("000", CultureInfo.InvariantCulture));
                    }
                    if (!_shots.ContainsKey(shotNo)) _order.Enqueue(shotNo);
                    _shots[shotNo] = rec;
                    while (_order.Count > RingSize) _shots.Remove(_order.Dequeue());
                }
            }

            void ObserveClock(string[] parts)
            {
                if (parts.Length < 3) return;
                string dtStr = parts[1].Trim() + parts[2].Trim();
                DateTime machineTime;
                if (!DateTime.TryParseExact(dtStr, "yyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out machineTime)) return;
                TimeSpan obs = DateTime.Now - machineTime;
                if (Math.Abs(obs.TotalHours) > 24.0) return;
                if (_clockObs.Count >= MaxClockObs) _clockObs.Dequeue();
                _clockObs.Enqueue(obs);
            }

            static void AddTemp(Dictionary<string, double> into, byte[] p, int off, string name)
            {
                if (off < 0 || off + AsciiNhietLen > p.Length) return;
                string s = Encoding.ASCII.GetString(p, off, AsciiNhietLen).Trim('\0', ' ');
                double v;
                if (s.Length == 0 || !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return;   // ô rỗng: bỏ, không ghi 0
                into[name] = v / 10.0;
            }

            static void AddCol(Dictionary<string, double> into, string[] parts, int col, string name)
            {
                if (col < 1 || col > parts.Length) return;
                string s = parts[col - 1].Trim();
                double v;
                if (s.Length == 0 || !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v)) return;
                into[name] = v;
            }
        }

        // ------------------------------------------------------------------ đăng ký / vòng đời
        public static Mold24Station Register(string ip, string code, Dictionary<int, string> tempMap, Dictionary<int, string> cols)
        {
            lock (Lk)
            {
                Mold24Station st;
                if (!Stations.TryGetValue(ip, out st)) { st = new Mold24Station { Ip = ip }; Stations[ip] = st; }
                st.Code = code;
                st.Refs++;
                st.SetConfig(tempMap, cols);
                return st;
            }
        }

        /// <summary>Bộ đọc của máy dừng. Hết bộ đọc → máy bị từ chối ở lần nối sau, kết nối hiện tại đóng sau 15 s nếu vẫn không ai đăng ký lại.</summary>
        public static void Unregister(Mold24Station st)
        {
            lock (Lk)
            {
                if (st.Refs > 0) st.Refs--;
                if (st.Refs > 0) return;
                st.Code = null;
            }
            System.Threading.Tasks.Task.Delay(15000).ContinueWith(_ =>
            {
                Socket s;
                lock (Lk) { if (st.Refs > 0) return; }
                lock (st) { s = st.Sock; st.Sock = null; }
                if (s != null) try { s.Close(); } catch { }
            });
        }

        public static Mold24Station Find(string ip)
        {
            lock (Lk)
            {
                Mold24Station st;
                return Stations.TryGetValue(ip, out st) && st.Code != null && st.Refs > 0 ? st : null;
            }
        }

        public static void EnsureStarted()
        {
            lock (Lk)
            {
                if (_started || _shutdown) return;
                if ((DateTime.Now - _openFailAt).TotalMinutes < 10) return;
                int port = SysSettings.Int("mold24Port");
                var l = new TcpListener(IPAddress.Any, port);
                try { l.Start(); }
                catch (Exception ex)
                {
                    _openFailAt = DateTime.Now;
                    Log.Error("MOLD 24i: không mở được cổng " + port + " – " + ex.Message + " (ThuMold24.exe hoặc chương trình khác đang chiếm cổng?)");
                    return;
                }
                _started = true; _listener = l; int gen = ++_gen;
                new Thread(() => AcceptLoop(l, gen)) { IsBackground = true, Name = "Mold24-accept" }.Start();
                Log.Info("MOLD 24i: đang lắng nghe cổng " + port + ", hỏi dữ liệu mỗi " + SysSettings.Int("mold24PollMs") + " ms");
            }
        }

        /// <summary>Dịch vụ dừng: ngừng hỏi / ACK, đóng cổng + mọi socket. Start lại được (EnsureStarted sau ResetShutdown).</summary>
        public static void Stop()
        {
            var socks = new List<Socket>(); TcpListener l;
            lock (Lk)
            {
                _shutdown = true;
                if (!_started) return;
                _started = false; _gen++;
                l = _listener; _listener = null;
                foreach (var st in Stations.Values)
                    lock (st) { if (st.Sock != null) socks.Add(st.Sock); st.Sock = null; }
            }
            if (l != null) try { l.Stop(); } catch { }
            foreach (var x in socks) try { x.Close(); } catch { }
            Log.Info("MOLD 24i: đã dừng lắng nghe");
        }

        /// <summary>CollectorHost.Start gọi: dịch vụ chạy lại thì cho phép mở cổng lại.</summary>
        public static void ResetShutdown() { lock (Lk) _shutdown = false; }

        static void KeepAlive(Socket s)
        {
            try
            {
                s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                var b = new byte[12];
                BitConverter.GetBytes(1).CopyTo(b, 0); BitConverter.GetBytes(30000).CopyTo(b, 4); BitConverter.GetBytes(5000).CopyTo(b, 8);
                s.IOControl(IOControlCode.KeepAliveValues, b, null);
            }
            catch { }
        }

        static void AcceptLoop(TcpListener l, int gen)
        {
            try
            {
                while (gen == _gen)
                {
                    Socket s;
                    try { s = l.AcceptSocket(); }
                    catch { if (gen != _gen) return; Thread.Sleep(1000); continue; }
                    try
                    {
                        string ip = ((IPEndPoint)s.RemoteEndPoint).Address.ToString();
                        var st = Find(ip);
                        if (st == null)
                        {
                            bool warn;
                            lock (Lk) { DateTime t; warn = !WarnedUnknown.TryGetValue(ip, out t) || (DateTime.Now - t).TotalHours >= 1; if (warn) WarnedUnknown[ip] = DateTime.Now; }
                            if (warn) Log.Warn("MOLD 24i: máy " + ip + " kết nối nhưng chưa có máy nào đăng ký (cần giao thức FOCAS + \"Mold24\".Enabled=true, IP trùng) – từ chối (log lại sau 1 giờ).");
                            try { s.Close(); } catch { }
                            continue;
                        }
                        s.NoDelay = true; s.ReceiveTimeout = 30000; s.SendTimeout = 10000; KeepAlive(s);
                        new Thread(() => RunSession(s, st, gen)) { IsBackground = true, Name = "Mold24-" + ip }.Start();
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("MOLD 24i: lỗi nhận kết nối – " + ex.Message);
                        try { s.Close(); } catch { }
                    }
                }
            }
            catch (Exception ex) { Log.Error("MOLD 24i: vòng nhận kết nối thoát do lỗi – " + ex.Message); }
        }

        // ------------------------------------------------------------------ khung giao thức (Little-Endian)
        static uint U32(byte[] b, int o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        static void W32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        static void Delim(byte[] b, int o) { b[o] = b[o + 1] = b[o + 2] = b[o + 3] = 0x3B; }

        class Block { public uint Cmd, SubCmd; public int Status; public byte[] Data; }
        class Frame { public int MsgType; public uint Cmd; public int Status; public List<Block> Blocks = new List<Block>(); }

        static byte[] BuildFrame(int msgType, uint cmd, int status, Block blk)
        {
            int dlen = blk == null ? 0 : blk.Data.Length;
            int total = 24 + (blk == null ? 0 : 20 + dlen);
            var buf = new byte[total];
            W32(buf, 0, (uint)total); W32(buf, 4, (uint)msgType); W32(buf, 8, cmd); W32(buf, 12, (uint)status);
            W32(buf, 16, blk == null ? 0u : 1u); Delim(buf, 20);
            if (blk != null)
            {
                int pos = 24;
                W32(buf, pos, (uint)(20 + dlen)); W32(buf, pos + 4, cmd); W32(buf, pos + 8, blk.SubCmd); W32(buf, pos + 12, (uint)blk.Status);
                if (dlen > 0) Buffer.BlockCopy(blk.Data, 0, buf, pos + 16, dlen);
                Delim(buf, pos + 16 + dlen);
            }
            return buf;
        }

        /// <summary>Bắt tay: Major 2, Minor 12 (hoặc 2.13.0.10 khi bật mold24PcDateSync), Enable 1, 8 byte cấu hình toàn 0 (TempUnit 0 = °C×10). Tổng 72 byte.</summary>
        static byte[] BuildHandshake()
        {
            bool pcDate = SysSettings.Bool("mold24PcDateSync");
            var payload = new byte[28];
            W32(payload, 0, 2); W32(payload, 4, pcDate ? 13u : 12u); W32(payload, 8, 0); W32(payload, 12, pcDate ? 10u : 0u); W32(payload, 16, 1);
            return BuildFrame(1, 0x0100, 0, new Block { Cmd = 0x0100, SubCmd = 0, Status = 0, Data = payload });
        }

        static byte[] BuildPoll() { return BuildFrame(1, 0x0020, 0, null); }

        static bool ReadExact(Socket s, byte[] buf, int off, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = s.Receive(buf, off + got, count - got, SocketFlags.None);
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        /// <summary>null = máy đóng kết nối; ném lỗi khi khung sai (đóng phiên).</summary>
        static Frame ReadFrame(Socket s)
        {
            var lenBuf = new byte[4];
            if (!ReadExact(s, lenBuf, 0, 4)) return null;
            uint total = U32(lenBuf, 0);
            if (total < 24 || total > MaxFrame) throw new InvalidOperationException("độ dài gói không hợp lệ: " + total);
            var raw = new byte[total];
            Buffer.BlockCopy(lenBuf, 0, raw, 0, 4);
            if (!ReadExact(s, raw, 4, (int)total - 4)) return null;
            var f = new Frame { MsgType = (int)U32(raw, 4), Cmd = U32(raw, 8), Status = (int)U32(raw, 12) };
            uint cnt = U32(raw, 16);
            if (cnt > 5) throw new InvalidOperationException("BlockCount=" + cnt + " > 5");
            int pos = 24;
            for (uint i = 0; i < cnt; i++)
            {
                if (pos + 20 > raw.Length) throw new InvalidOperationException("block #" + i + " vượt độ dài gói");
                uint bl = U32(raw, pos);
                if (bl < 20 || (long)pos + bl > raw.Length) throw new InvalidOperationException("BlockTotalLen=" + bl + " không hợp lệ");
                var d = new byte[bl - 20];
                if (d.Length > 0) Buffer.BlockCopy(raw, pos + 16, d, 0, d.Length);
                f.Blocks.Add(new Block { Cmd = U32(raw, pos + 4), SubCmd = U32(raw, pos + 8), Status = (int)U32(raw, pos + 12), Data = d });
                pos += (int)bl;
            }
            return f;
        }

        static void Send(Socket s, object sendLock, byte[] data)
        {
            lock (sendLock) s.Send(data, 0, data.Length, SocketFlags.None);
        }

        // ------------------------------------------------------------------ 1 phiên (1 kết nối) = luồng này + luồng hỏi
        static void RunSession(Socket s, Mold24Station st, int gen)
        {
            string tag = (st.Code ?? st.Ip) + " MOLD 24i";
            var sendLock = new object();
            var done = new ManualResetEvent(false);
            try
            {
                Socket old;
                lock (st) { old = st.Sock; st.Sock = s; st.LastRx = DateTime.Now; }
                st.ResetClockForNewSession();
                if (old != null && old != s) { Log.Info(tag + ": có kết nối mới từ " + st.Ip + ", đóng phiên cũ"); try { old.Close(); } catch { } }

                Send(s, sendLock, BuildHandshake());
                bool polling = false;
                while (gen == _gen)
                {
                    Frame f = ReadFrame(s);
                    if (f == null) { Log.Info(tag + ": máy đóng kết nối"); break; }
                    st.Touch();
                    if (f.MsgType == 2 && f.Cmd == 0x0100)
                    {
                        if (f.Status != 0) Log.Warn(tag + ": bắt tay trả Status=" + f.Status);
                        if (f.Blocks.Count > 0 && f.Blocks[0].Data.Length >= 52)
                        {
                            byte[] d = f.Blocks[0].Data;
                            string order = Encoding.ASCII.GetString(d, 32, 16).Trim('\0', ' ');
                            lock (st) { st.MachineIdOnHmi = U32(d, 0).ToString(CultureInfo.InvariantCulture); st.OrderCode = order; }
                            Log.Info(tag + ": bắt tay OK (" + st.Ip + ") MachineId=" + st.MachineIdOnHmi + " OrderCode=\"" + order + "\"");
                            if (!polling)
                            {
                                polling = true;
                                new Thread(() => PollLoop(s, st, sendLock, done, gen)) { IsBackground = true, Name = "Mold24-poll-" + st.Ip }.Start();
                            }
                        }
                        else Log.Warn(tag + ": bắt tay thiếu dữ liệu (cần 52 byte)");
                    }
                    else if (f.MsgType == 2 && f.Cmd == 0x0020)
                    {
                        if (f.Blocks.Count > 0) st.Decode0020(f.Blocks[0].Data);
                    }
                    else if (f.MsgType == 1)
                    {
                        // máy đẩy gói lên: phân tích lịch sử lỗi 0x0002 (khi bật mold24AlarmLog), 0x0400 sub 71 trả giờ PC nếu bật; các gói khác chỉ ACK (16/12/2026)
                        int c;
                        lock (st) c = ++st.PushCount;
                        if (f.Cmd == 0x0002 && SysSettings.Bool("mold24AlarmLog"))
                        {
                            try
                            {
                                TimeSpan offset = st.GetClockOffset();
                                DateTime now = DateTime.Now;
                                int added = 0;
                                foreach (var blk in f.Blocks)
                                {
                                    if (blk.Data == null || blk.Data.Length == 0) continue;
                                    if (blk.Data.Length % 36 != 0)
                                    {
                                        if (!st.WarnedBadAlarmLen)
                                        {
                                            st.WarnedBadAlarmLen = true;
                                            Log.Warn(tag + ": gói 0x0002 có độ dài " + blk.Data.Length + " byte không chia hết cho 36 – bỏ qua không phân tích");
                                        }
                                        continue;
                                    }
                                    var parsed = FanucAlarm.Parse(blk.Data, offset, now);
                                    if (parsed.Count > 0) { st.EnqueueAlarms(parsed); added += parsed.Count; }
                                }
                                if (added > 0) Log.Info(tag + ": nhận " + added + " bản ghi lỗi màn hình (0x0002)");
                            }
                            catch (Exception ex) { Log.Warn(tag + ": lỗi phân tích gói 0x0002 – " + ex.Message); }
                            Send(s, sendLock, BuildFrame(2, f.Cmd, 0, null));
                        }
                        else
                        {
                            if (c == 1) Log.Info(tag + ": máy đẩy gói 0x" + f.Cmd.ToString("X") + " (chỉ ACK, không phân tích)");
                            if (f.Cmd == 0x0400)
                            {
                                uint sub = f.Blocks.Count > 0 ? f.Blocks[0].SubCmd : 0u;
                                byte[] ackData = new byte[0];
                                if (sub == 71 && SysSettings.Bool("mold24PcDateSync"))
                                {
                                    // CE-MOLD24 (0x18c7c → 0x1dd38): chép 12 byte = 6 UInt16 LE năm,tháng,ngày,giờ,phút,giây → SetLocalTime + cnc_settimer; phải trả trong 2 s
                                    DateTime n = DateTime.Now; ackData = new byte[12];
                                    int[] v = { n.Year, n.Month, n.Day, n.Hour, n.Minute, n.Second };
                                    for (int i = 0; i < 6; i++) { ackData[2 * i] = (byte)v[i]; ackData[2 * i + 1] = (byte)(v[i] >> 8); }
                                    Log.Info(tag + ": máy xin giờ PC (sub 71) – trả " + n.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                                }
                                else if (sub == 71 && !_warnedPcDate)
                                {
                                    _warnedPcDate = true;
                                    Log.Info(tag + ": máy xin giờ PC (0x0400 sub 71) – chỉ ACK rỗng, không đồng bộ giờ");
                                }
                                Send(s, sendLock, BuildFrame(2, 0x0400, 0, new Block { Cmd = 0x0400, SubCmd = sub, Status = 0, Data = ackData }));
                            }
                            else Send(s, sendLock, BuildFrame(2, f.Cmd, 0, null));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (gen == _gen) Log.Info(tag + ": đóng kết nối – " + ex.Message);
            }
            finally
            {
                done.Set();
                lock (st) { if (st.Sock == s) st.Sock = null; }
                try { s.Close(); } catch { }
            }
        }

        static void PollLoop(Socket s, Mold24Station st, object sendLock, ManualResetEvent done, int gen)
        {
            try
            {
                var poll = BuildPoll();
                while (gen == _gen)
                {
                    lock (st) { if (st.Sock != s) return; }
                    Send(s, sendLock, poll);
                    if (done.WaitOne(Math.Max(200, SysSettings.Int("mold24PollMs")))) return;
                }
            }
            catch (Exception ex)
            {
                if (gen == _gen) Log.Info((st.Code ?? st.Ip) + " MOLD 24i: dừng hỏi dữ liệu – " + ex.Message);
                try { s.Close(); } catch { }                // đánh thức luồng đọc để phiên thoát
            }
        }
    }
}
