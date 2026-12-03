using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    /// <summary>
    /// Máy ép SUMITOMO (SHI) – giao thức iii-System (pIjCom v3.40), 26/11/2026. Đặc tả: TaiLieu\Sumitomo_iii.md.
    ///
    /// Khác FANUC: MÁY là TCP CLIENT, collector là SERVER. Máy tự kết nối tới "ServerIP" cài trong máy (mỗi 5 s nếu mất kết nối):
    ///   8501 Sync  : collector hỏi vòng (poll) → máy trả các record SHOT đang chờ → collector ACK (máy giữ record tới khi được ACK)
    ///   8502 Async : máy tự đẩy sự kiện (danh sách mã cột, trạng thái vận hành, tên điều kiện, heartbeat 3 s) → collector ACK
    ///   8504/8505  : điều kiện ép (Dtp) – CHỈ ĐỌC: nhận lên trả OK, máy xin tải xuống thì từ chối (FFFC).
    /// Một SumitomoServer chung (mở 4 cổng khi có máy Sumitomo đầu tiên) phân máy theo IP nguồn = Machine.IpAddress.
    /// IP chưa khai báo trong danh mục Máy: đóng kết nối, KHÔNG ACK (máy giữ dữ liệu, gửi lại khi được khai báo).
    ///
    /// SHOT = chuỗi CSV ~100 giá trị, thứ tự cột theo record loại 5 (ItemList, vd. "C300,T300,T301,…,NON,III3") – ánh xạ theo MÃ cột.
    /// ConfigJson:
    /// { "SyncPollMs":1000, "OfflineAfterSec":20, "ShotCounterTag":"ShotCount", "CycleTimeTag":"CycleTime_s", "IncludeUnmapped":false,
    ///   "Tags":[ {"Name":"ShotCount","Code":"C300"}, {"Name":"CycleTime_s","Code":"T300"}, {"Name":"InjPressPeak","Code":"P300","Scale":1} ] }
    /// Mỗi lần Read() trả 1 shot chưa đọc (cũ nhất trước) → mỗi shot 1 dòng dbo.Shot với đúng giá trị của shot đó.
    /// 27/11/2026: tag có "Kind":"Setpoint" (giá trị CÀI ĐẶT máy gửi kèm mỗi shot: V0, P1, T39, H1…) không ghi vào Shot.Params
    /// mà vào giá trị hiện tại + lịch sử thay đổi thông số (ParamCurrent / ParamChange) như thông số cài đặt FANUC.
    /// </summary>
    public class SumitomoDriver : IMachineDriver
    {
        class TagDef { public string Name, Code; public double Scale = 1, Offset; }

        readonly string _ip, _code, _shotTag, _cycleTag;
        readonly int _offlineSec;
        readonly bool _includeUnmapped;
        readonly List<TagDef> _tags = new List<TagDef>();
        readonly HashSet<string> _setpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>"PushItemList": true (mọi máy) hoặc ["B-09",…] (mã máy) → gửi "ItemList" (mẫu) xuống máy khi danh sách trên máy khác.
        /// null = không gửi. Phần tử 0 = "C300" (ô 0 máy giữ cố định).</summary>
        readonly string[] _pushList;
        SumitomoServer.Station _st;
        DateTime _lastShotTs = DateTime.MinValue;                // giờ shot đã gán lần trước (không cho giờ máy lùi thời gian)
        double? _lastCounter, _lastCycle;
        Dictionary<string, double> _lastValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public SumitomoDriver(string code, string ip, string configJson)
        {
            _code = code; _ip = (ip ?? "").Trim();
            if (_ip == "") throw new ArgumentException("Máy Sumitomo phải có Địa chỉ IP (IP của máy ép – dùng để nhận ra máy khi máy kết nối tới).");
            var cfg = MiniJson.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson) as Dictionary<string, object>;
            _offlineSec = Math.Max(5, (int)MiniJson.Num(cfg, "OfflineAfterSec", 20));
            _shotTag = MiniJson.Str(cfg, "ShotCounterTag", "ShotCount");
            _cycleTag = MiniJson.Str(cfg, "CycleTimeTag", "CycleTime_s");
            _includeUnmapped = MiniJson.Str(cfg, "IncludeUnmapped", "false").ToLowerInvariant() == "true";
            var tags = MiniJson.Arr(cfg, "Tags");
            if (tags != null)
                foreach (var o in tags)
                {
                    var t = o as Dictionary<string, object>;
                    if (t == null) continue;
                    string c = MiniJson.Str(t, "Code", "").Trim().ToUpperInvariant();
                    if (c == "") continue;
                    var td = new TagDef { Code = c, Name = MiniJson.Str(t, "Name", c), Scale = MiniJson.Num(t, "Scale", 1), Offset = MiniJson.Num(t, "Offset", 0) };
                    _tags.Add(td);
                    if (MiniJson.Str(t, "Kind", "Process").Equals("Setpoint", StringComparison.OrdinalIgnoreCase)) _setpoints.Add(td.Name);
                }
            if (!_tags.Any(t => t.Name.Equals(_shotTag, StringComparison.OrdinalIgnoreCase)) && !_includeUnmapped)
                throw new ArgumentException("Tags chưa có tag bộ đếm shot \"" + _shotTag + "\" (mã cột C300).");
            // "PushItemList": true = mọi máy dùng mẫu; ["B-09","B-10"] = chỉ các máy có mã trong danh sách (thử từng máy trước)
            var pushFor = MiniJson.Arr(cfg, "PushItemList");
            bool push = pushFor != null
                ? pushFor.Any(o => string.Equals((Convert.ToString(o, CultureInfo.InvariantCulture) ?? "").Trim(), code, StringComparison.OrdinalIgnoreCase))
                : MiniJson.Str(cfg, "PushItemList", "false").ToLowerInvariant() == "true";
            if (push)
            {
                var arr = MiniJson.Arr(cfg, "ItemList");
                var codes = new List<string> { "C300" };
                var errs = new List<string>();
                if (arr != null)
                    foreach (var o in arr)
                    {
                        string c = (Convert.ToString(o, CultureInfo.InvariantCulture) ?? "").Trim().ToUpperInvariant();
                        int k;
                        if (!System.Text.RegularExpressions.Regex.IsMatch(c, "^[A-Z]{1,3}[0-9]{1,4}$")) errs.Add("\"" + c + "\" sai dạng");
                        else if (c.StartsWith("K") && int.TryParse(c.Substring(1), out k) && k >= 100 && k <= 599) errs.Add(c + " (K100–K599 tham số servo – máy cấm)");
                        else if (c == "C300" || codes.Contains(c)) { }                 // C300 ở ô 0 sẵn; trùng thì bỏ
                        else codes.Add(c);
                    }
                if (codes.Count < 2) errs.Add("ItemList trống");
                if (codes.Count > 97) errs.Add("ItemList " + (codes.Count - 1) + " mã – tối đa 96 (máy có 100 ô, ô cuối dành cho III1–III3)");
                if (errs.Count > 0) Log.Warn(code + ": Sumitomo PushItemList bật nhưng KHÔNG gửi – " + string.Join("; ", errs.Take(10)));
                else _pushList = codes.ToArray();
            }
            SumitomoServer.Configure(cfg);
        }

        public bool IsConnected
        {
            get { return _st != null && (_st.Alive(_offlineSec) || _st.HasPending); }   // còn shot đã ACK chưa ghi: vẫn đọc tiếp
        }

        public void Connect()
        {
            SumitomoServer.EnsureStarted();
            _st = SumitomoServer.Register(_ip, _code);
            if (!_st.Alive(_offlineSec) && !_st.HasPending)
                throw new Exception("chờ máy " + _ip + " kết nối tới cổng 8501/8502 của máy chủ (" + SumitomoServer.ListenInfo() +
                                    ") – kiểm tra ServerIP cài trên máy ép = IP máy chủ MES" + (_st.LastError != null ? "; " + _st.LastError : ""));
        }

        public void Disconnect() { }

        public void Dispose()
        {
            if (_st != null) SumitomoServer.Unregister(_ip, _st);
            _st = null;
        }

        public Reading Read()
        {
            if (_st == null || !_st.Alive(_offlineSec) && !_st.HasPending)
                throw new Exception("máy " + _ip + " không gửi dữ liệu quá " + _offlineSec + " s (mất kết nối 8501/8502)");
            if (_pushList != null) _st.WantPush(_pushList);
            var r = new Reading { Setpoints = _setpoints.Count > 0 ? _setpoints : null, SlowRefreshed = false };
            string[] items; SumitomoServer.Shot shot = _st.NextShot(out items);
            if (shot != null && items != null)
            {
                r.SlowRefreshed = true;                                  // chỉ lần đọc có shot mới mới là dữ liệu mới (03/12/2026)
                r.MorePending = _st.HasPending;                          // còn shot dồn → đọc tiếp sau 50 ms
                var raw = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < shot.Values.Length && i < items.Length; i++)
                {
                    string c = items[i];
                    if (c == "" || c == "NON") continue;
                    double v;
                    if (double.TryParse(shot.Values[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !raw.ContainsKey(c)) raw[c] = v;
                }
                var vals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in _tags)
                {
                    double v;
                    if (raw.TryGetValue(t.Code, out v)) vals[t.Name] = (t.Scale == 1 && t.Offset == 0) ? v : Math.Round(v * t.Scale + t.Offset, 6);
                }
                if (_includeUnmapped)
                    foreach (var kv in raw)
                        if (!_tags.Any(t => t.Code == kv.Key) && !vals.ContainsKey(kv.Key)) vals[kv.Key] = kv.Value;
                double x;
                if (vals.TryGetValue(_shotTag, out x)) _lastCounter = x;
                else if (!_tags.Any(t => t.Name.Equals(_shotTag, StringComparison.OrdinalIgnoreCase)) && raw.TryGetValue("C300", out x)) _lastCounter = x;
                _lastCycle = vals.TryGetValue(_cycleTag, out x) && x > 0 && x < 3600 ? x : (double?)null;
                _lastValues = vals;
                r.ShotTime = shot.At;                                    // lúc máy chủ nhận shot (không phải lúc ghi)
                // 03/12/2026: shot dồn / nhận trễ → dùng giờ máy ghi trong bản ghi, chỉ khi hợp lệ (không quá Now + 2 phút, không cũ hơn 7 ngày).
                // Shot trực tiếp luôn dùng giờ nhận; giờ máy không được lùi so với shot đã ghi trước đó (nếu lùi thì dùng giờ nhận).
                var nowT = DateTime.Now;
                if (shot.Backlog && shot.MachineAt.HasValue && shot.MachineAt.Value <= nowT && shot.MachineAt.Value >= nowT.AddDays(-7)
                    && shot.MachineAt.Value > _lastShotTs)
                    r.ShotTime = shot.MachineAt.Value;
                if (r.ShotTime.HasValue && r.ShotTime.Value > _lastShotTs) _lastShotTs = r.ShotTime.Value;
            }
            foreach (var kv in _lastValues) r.Values[kv.Key] = kv.Value;
            if (_lastCounter.HasValue) r.ShotCounter = (long)Math.Round(_lastCounter.Value);
            r.CycleTimeSec = _lastCycle;
            return r;
        }
    }

    /// <summary>Server iii-System dùng chung cho mọi máy Sumitomo: 4 cổng, mỗi kết nối 1 luồng, phân máy theo IP nguồn.</summary>
    public static class SumitomoServer
    {
        public const byte CH_SYNC = 0x10, CH_ASYNC = 0x11, CH_DTP = 0x12;
        const int MaxQueue = 5000;

        static readonly object Lk = new object();
        static readonly Dictionary<string, Station> Stations = new Dictionary<string, Station>();
        static readonly Dictionary<string, DateTime> WarnedUnknown = new Dictionary<string, DateTime>();
        static readonly List<TcpListener> Listeners = new List<TcpListener>();
        static int _syncPort = 8501, _asyncPort = 8502, _dtpOutPort = 8504, _dtpInPort = 8505, _pollMs = 1000;
        static bool _started;
        static volatile bool _shutdown;            // đặt trong Stop(): không mở lại cổng cho tới khi dịch vụ khởi động lại (ResetShutdown)
        static volatile bool _stopping;            // dịch vụ đang dừng: luồng Sync ngừng hỏi / ACK (03/12/2026)
        static int _gen;                           // thế hệ lắng nghe: vòng Accept cũ tự thoát sau Stop()

        public class Shot { public string[] Values; public DateTime At; public DateTime? MachineAt; public bool Backlog; }

        /// <summary>Trạng thái của 1 máy (theo IP).</summary>
        public class Station
        {
            public string Ip, Code;
            public DateTime LastRx = DateTime.MinValue;
            public string LastError;
            public string[] Items;                       // danh sách mã cột (record loại 5)
            public readonly Queue<Shot> Shots = new Queue<Shot>();
            public readonly Dictionary<int, string> Events = new Dictionary<int, string>();   // nội dung gần nhất theo loại record 8502
            public Socket SyncSock, AsyncSock, DtpOutSock, DtpInSock;   // 03/12/2026: quản lý cả 8504/8505 (đóng socket cũ khi máy nối lại)
            bool _warnNoItems;

            // ---- gửi danh sách mã cột xuống máy (27/11/2026, xem SendItemList)
            public string[] PushPending;                 // danh sách chờ luồng 8505 gửi
            public string PushSentKey;                   // danh sách đã gửi thành công (lần chạy Collector này)
            public DateTime PushNext = DateTime.MinValue;   // lỗi → chờ tới lúc này mới gửi lại
            public DateTime PushSentAt;                  // lúc máy trả OK (máy gửi lại record loại 5 sau đó vài trăm ms)
            bool _pushMismatchLogged;
            public int DtpCloseCount; public DateTime DtpCloseSince, DtpSummaryNext; public bool DtpInLogged;

            /// <summary>Gọi mỗi lần đọc khi máy bật "PushItemList". desired[0] = "C300" (ô 0 máy giữ cố định), desired[1..] = mã muốn máy gửi.
            /// Danh sách trên máy (record loại 5) đã giống → thôi; khác → xếp hàng gửi 1 lần (lỗi: 60 phút sau thử lại).</summary>
            public void WantPush(string[] desired)
            {
                lock (this)
                {
                    if (Items == null) return;                                 // chưa biết danh sách hiện tại của máy
                    string key = string.Join(",", desired);
                    var bad = new List<string>();
                    for (int i = 1; i < desired.Length; i++)
                        if (i >= Items.Length || !Items[i].Equals(desired[i], StringComparison.OrdinalIgnoreCase)) bad.Add(desired[i]);
                    if (bad.Count == 0) { PushPending = null; return; }
                    if (PushSentKey == key)
                    {
                        if (!_pushMismatchLogged && (DateTime.Now - PushSentAt).TotalSeconds > 120)
                        {
                            _pushMismatchLogged = true;
                            Log.Warn(Code + ": Sumitomo đã gửi danh sách mã cột (máy trả OK) nhưng danh sách máy báo lên vẫn khác ở " + bad.Count + " mã: " +
                                     string.Join(",", bad.Take(30)) + " – máy không nhận các mã này hoặc chưa gửi lại record loại 5. Không gửi lại tới khi khởi động lại Collector / đổi ItemList.");
                        }
                        return;
                    }
                    if (PushPending != null || DateTime.Now < PushNext) return;
                    _pushMismatchLogged = false;
                    PushPending = desired;
                }
            }

            /// <summary>Còn shot đã nhận (đã ACK – máy đã xóa) nhưng chưa ghi DB.</summary>
            public bool HasPending { get { lock (this) return Shots.Count > 0 && Items != null; } }

            public bool Alive(int sec)
            {
                lock (this) return SyncSock != null && (DateTime.Now - LastRx).TotalSeconds <= sec;
            }

            /// <summary>Shot chưa đọc cũ nhất (null = không có). items = danh sách mã cột để giải mã (null = chưa nhận loại 5 – giữ shot lại).</summary>
            public Shot NextShot(out string[] items)
            {
                lock (this)
                {
                    items = Items;
                    if (Shots.Count == 0) return null;
                    if (Items == null)
                    {
                        if (!_warnNoItems && (DateTime.Now - Shots.Peek().At).TotalSeconds > 60)
                        { _warnNoItems = true; Log.Warn(Code + ": Sumitomo có " + Shots.Count + " shot nhưng chưa nhận danh sách mã cột (record loại 5) – chưa ghi được."); }
                        return null;
                    }
                    return Shots.Dequeue();
                }
            }
        }

        /// <summary>Cổng / chu kỳ hỏi shot lấy từ cấu hình máy Sumitomo đầu tiên (dùng chung).</summary>
        public static void Configure(Dictionary<string, object> cfg)
        {
            lock (Lk)
            {
                _pollMs = Math.Max(200, Math.Min(10000, (int)MiniJson.Num(cfg, "SyncPollMs", 1000)));   // 03/12/2026: cập nhật được khi nạp lại cấu hình (cổng thì không đổi lúc chạy)
                if (_started) return;
                _syncPort = (int)MiniJson.Num(cfg, "SyncPort", 8501); _asyncPort = (int)MiniJson.Num(cfg, "AsyncPort", 8502);
                _dtpOutPort = (int)MiniJson.Num(cfg, "DtpOutPort", 8504); _dtpInPort = (int)MiniJson.Num(cfg, "DtpInPort", 8505);
            }
        }

        public static string ListenInfo() { return "cổng " + _syncPort + "/" + _asyncPort + "/" + _dtpOutPort + "/" + _dtpInPort; }

        public static void EnsureStarted()
        {
            lock (Lk)
            {
                if (_started || _shutdown) return;                       // đang tắt dịch vụ: runner nối lại không được mở lại 4 cổng
                _started = true; _stopping = false; int gen = ++_gen;
                foreach (int port in new[] { _syncPort, _asyncPort, _dtpOutPort, _dtpInPort })
                {
                    var l = new TcpListener(IPAddress.Any, port);
                    try { l.Start(); Listeners.Add(l); }
                    catch (Exception ex)
                    {
                        Log.Error("Sumitomo: không mở được cổng " + port + " – " + ex.Message + " (phần mềm iii-System thật / SumitomoProbe đang chạy trên máy chủ này?)");
                        continue;
                    }
                    int p = port;
                    new Thread(() => AcceptLoop(l, p, gen)) { IsBackground = true, Name = "Sumi-" + p }.Start();
                }
                Log.Info("Sumitomo iii: đang lắng nghe " + ListenInfo() + ", hỏi shot mỗi " + _pollMs + " ms");
            }
        }

        /// <summary>03/12/2026: dịch vụ dừng. Ngừng hỏi máy và KHÔNG ACK nữa (máy giữ shot chưa ACK, gửi lại khi chạy lại), đóng cổng lắng nghe + mọi socket.
        /// Không làm gì nếu chưa Start. Start lại được (EnsureStarted).</summary>
        public static void Stop()
        {
            var socks = new List<Socket>(); List<TcpListener> ls;
            lock (Lk)
            {
                _shutdown = true;
                if (!_started) return;
                _stopping = true; _started = false; _gen++;
                ls = new List<TcpListener>(Listeners); Listeners.Clear();
                foreach (var st in Stations.Values)
                    lock (st)
                    {
                        foreach (var x in new[] { st.SyncSock, st.AsyncSock, st.DtpOutSock, st.DtpInSock }) if (x != null) socks.Add(x);
                        st.SyncSock = st.AsyncSock = st.DtpOutSock = st.DtpInSock = null;
                    }
            }
            foreach (var l in ls) try { l.Stop(); } catch { }
            foreach (var x in socks) try { x.Close(); } catch { }
            Log.Info("Sumitomo iii: đã dừng lắng nghe, không ACK shot mới");
        }

        /// <summary>CollectorHost.Start gọi: dịch vụ chạy lại thì cho phép mở cổng lại.</summary>
        public static void ResetShutdown() { lock (Lk) _shutdown = false; }

        public static Station Register(string ip, string code)
        {
            lock (Lk)
            {
                Station st;
                if (!Stations.TryGetValue(ip, out st))
                {
                    st = new Station { Ip = ip };
                    string[] cached = LoadItems(ip);
                    if (cached != null) { st.Items = cached; Log.Info(code + ": Sumitomo dùng danh sách mã cột đã lưu (" + cached.Length + " ô) – máy chỉ gửi lại khi bật máy / đổi danh sách"); }
                    Stations[ip] = st;
                }
                st.Code = code;
                return st;
            }
        }

        // 27/11/2026: máy chỉ gửi record loại 5 (danh sách mã cột) lúc kết nối LẦN ĐẦU sau khi bật máy – Collector khởi động lại thì
        // máy không gửi lại → shot không giải mã được. Lưu danh sách mỗi máy ra file, khởi động lại thì nạp lại.
        static readonly string ItemsFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SumitomoItems.txt");
        static readonly object FileLk = new object();

        static string[] LoadItems(string ip)
        {
            try
            {
                lock (FileLk)
                {
                    if (!File.Exists(ItemsFile)) return null;
                    foreach (var line in File.ReadAllLines(ItemsFile, Encoding.UTF8))
                    {
                        int k = line.IndexOf('=');
                        if (k > 0 && line.Substring(0, k).Trim() == ip)
                        {
                            var a = line.Substring(k + 1).Split(',').Select(x => x.Trim().ToUpperInvariant()).ToArray();
                            return a.Length > 1 ? a : null;
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Sumitomo: không đọc được " + ItemsFile + " – " + ex.Message); }
            return null;
        }

        static void SaveItems(string ip, string[] items)
        {
            try
            {
                lock (FileLk)
                {
                    var lines = File.Exists(ItemsFile) ? File.ReadAllLines(ItemsFile, Encoding.UTF8).Where(l => { int k = l.IndexOf('='); return k > 0 && l.Substring(0, k).Trim() != ip; }).ToList() : new List<string>();
                    lines.Add(ip + "=" + string.Join(",", items));
                    File.WriteAllLines(ItemsFile, lines, new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { Log.Warn("Sumitomo: không ghi được " + ItemsFile + " – " + ex.Message); }
        }

        /// <summary>Bộ đọc của máy dừng (đổi cấu hình / tắt thu thập). Giữ trạng thái kết nối để bộ đọc mới dùng tiếp;
        /// máy bị xóa / tắt hẳn thì lần kết nối sau bị từ chối do không còn đăng ký (xem IsRegistered).</summary>
        public static void Unregister(string ip, Station st)
        {
            lock (Lk) { st.Code = null; }
            // 15 s sau vẫn không có bộ đọc mới (máy bị tắt thu thập / xóa): đóng kết nối để máy GIỮ shot, không ACK vào bộ nhớ không ai đọc
            System.Threading.Tasks.Task.Delay(15000).ContinueWith(_ =>
            {
                Socket a, b, c, d;
                lock (Lk) { if (st.Code != null) return; }
                lock (st) { a = st.SyncSock; b = st.AsyncSock; c = st.DtpOutSock; d = st.DtpInSock; st.SyncSock = st.AsyncSock = st.DtpOutSock = st.DtpInSock = null; st.Shots.Clear(); }
                if (a != null) try { a.Close(); } catch { }
                if (b != null) try { b.Close(); } catch { }
                if (c != null) try { c.Close(); } catch { }
                if (d != null) try { d.Close(); } catch { }
            });
        }

        static Station Find(string ip)
        {
            lock (Lk)
            {
                Station st;
                return Stations.TryGetValue(ip, out st) && st.Code != null ? st : null;
            }
        }

        /// <summary>Bật TCP KeepAlive (30 s / 5 s) để socket của máy mất nguồn / rút mạng bị phát hiện, luồng thoát (03/12/2026).</summary>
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

        static void AcceptLoop(TcpListener l, int port, int gen)
        {
            while (gen == _gen)
            {
                Socket s;
                try { s = l.AcceptSocket(); }
                catch { if (gen != _gen) return; Thread.Sleep(1000); continue; }
                string ip = ((IPEndPoint)s.RemoteEndPoint).Address.ToString();
                var st = Find(ip);
                if (st == null)
                {
                    bool warn;
                    lock (Lk) { DateTime t; warn = !WarnedUnknown.TryGetValue(ip, out t) || (DateTime.Now - t).TotalHours >= 1; if (warn) WarnedUnknown[ip] = DateTime.Now; }
                    if (warn) Log.Warn("Sumitomo: máy " + ip + " kết nối cổng " + port + " nhưng chưa có trong danh mục Máy (giao thức SumitomoIII, đang bật) – từ chối, máy giữ dữ liệu.");
                    try { s.Close(); } catch { }
                    continue;
                }
                s.NoDelay = true; KeepAlive(s);
                new Thread(() => Session(s, ip, port, st)) { IsBackground = true, Name = "Sumi-" + port + "-" + ip }.Start();
            }
        }

        static void Session(Socket s, string ip, int port, Station st)
        {
            string tag = (st.Code ?? ip) + " Sumitomo " + port;
            try
            {
                if (port == _syncPort) Sync(s, st);
                else if (port == _asyncPort) Async(s, st);
                else Dtp(s, st, port);
            }
            catch (Exception ex)
            {
                if ((port == _dtpOutPort || port == _dtpInPort) && ex.Message == "máy đóng kết nối")
                {
                    int n = 0, phut = 0;
                    lock (st)
                    {
                        DateTime now = DateTime.Now;
                        if (st.DtpCloseCount == 0) st.DtpCloseSince = now;
                        if (st.DtpSummaryNext == DateTime.MinValue) st.DtpSummaryNext = now.AddMinutes(60);
                        st.DtpCloseCount++;
                        if (now >= st.DtpSummaryNext)
                        {
                            n = st.DtpCloseCount;
                            phut = (int)Math.Round((now - st.DtpCloseSince).TotalMinutes);
                            st.DtpCloseCount = 0;
                            st.DtpSummaryNext = now.AddMinutes(60);
                        }
                    }
                    if (n > 0)
                        Log.Info((st.Code ?? st.Ip) + ": Sumitomo 8504/8505 – máy tự đóng/mở lại kênh điều kiện ép " + n + " lần trong " + phut + " phút (bình thường khi kênh rảnh ~30 s, không ảnh hưởng dữ liệu)");
                }
                else
                {
                    lock (st) st.LastError = "cổng " + port + ": " + ex.Message;
                    Log.Info(tag + ": đóng kết nối – " + ex.Message);
                }
            }
            finally
            {
                lock (st)
                {
                    if (st.SyncSock == s) st.SyncSock = null;
                    if (st.AsyncSock == s) st.AsyncSock = null;
                    if (st.DtpOutSock == s) st.DtpOutSock = null;
                    if (st.DtpInSock == s) st.DtpInSock = null;
                }
                try { s.Close(); } catch { }
            }
        }

        static void Replace(Station st, ref Socket slot, Socket s)
        {
            Socket old;
            lock (st) { old = slot; slot = s; st.LastRx = DateTime.Now; st.LastError = null; }
            if (old != null && old != s) try { old.Close(); } catch { }
        }

        // ---- 8501: hỏi vòng shot
        static void Sync(Socket s, Station st)
        {
            Replace(st, ref st.SyncSock, s);
            Send(s, Ack(0, CH_SYNC, 0));                               // handshake: thiếu bước này máy không làm việc
            Log.Info((st.Code ?? st.Ip) + ": Sumitomo đã kết nối cổng shot (" + st.Ip + ")");
            byte seq = 0;
            // 28/11/2026 – chẩn đoán B-06 (kết nối đủ 4 cổng, có sự kiện 8502 nhưng KHÔNG có shot): đếm số lần hỏi / khung có dữ liệu / loại bản ghi,
            // ghi nhật ký mỗi 5 phút khi máy chưa trả shot nào, và ghi ngay khi gặp loại bản ghi lạ trên 8501.
            int polls = 0, nonEmpty = 0, shotRecs = 0; DateTime sessionAt = DateTime.Now, nextSummary = DateTime.Now.AddMinutes(5);
            var seenTypes = new Dictionary<int, int>(); var warnedTypes = new HashSet<int>();
            while (!_stopping)
            {
                lock (st) if (st.SyncSock != s) return;               // máy đã kết nối lại bằng socket mới
                seq = (byte)(seq == 255 ? 1 : seq + 1);
                Send(s, Build(seq, CH_SYNC, 0, 1, new byte[] { 1, 0 }, 0));   // 01 = CS_DATA_SHOT
                var f = ReadFrame(s, 40000);
                if (f == null) throw new Exception("máy đóng kết nối");
                if (_stopping) return;                                 // 03/12/2026: dịch vụ dừng – bỏ khung này, KHÔNG ACK (máy giữ lại shot)
                var shots = new List<Shot>();
                polls++;
                if (f.Len > 0)
                {
                    nonEmpty++;
                    foreach (var rec in ParseRecords(f.Data))
                    {
                        int tc; seenTypes.TryGetValue(rec.Type, out tc); seenTypes[rec.Type] = tc + 1;
                        if (rec.Type == 1) { shots.Add(new Shot { Values = rec.Text.Split(','), At = DateTime.Now, MachineAt = rec.MachineTime }); shotRecs++; }
                        else if (warnedTypes.Add(rec.Type))
                            Log.Warn((st.Code ?? st.Ip) + ": Sumitomo 8501 nhận bản ghi loại " + rec.Type + " (không phải shot) – nội dung \"" + (rec.Text.Length > 200 ? rec.Text.Substring(0, 200) + "…" : rec.Text) + "\" (khung mã 0x" + f.Code.ToString("X2") + ", " + f.Len + " byte)");
                    }
                }
                if (shotRecs == 0 && DateTime.Now >= nextSummary)
                {
                    nextSummary = DateTime.Now.AddMinutes(5);
                    Log.Warn((st.Code ?? st.Ip) + ": Sumitomo 8501 – " + (int)(DateTime.Now - sessionAt).TotalMinutes + " phút, hỏi " + polls + " lần, " + nonEmpty + " khung có dữ liệu, 0 bản ghi shot" +
                             (seenTypes.Count > 0 ? "; loại bản ghi nhận được: " + string.Join(", ", seenTypes.Select(kv => kv.Key + "×" + kv.Value)) : "; máy luôn trả khung rỗng (hàng đợi shot của máy trống)") +
                             " – nếu máy đang chạy: kiểm tra trên máy ép mục gửi dữ liệu shot (iii-System) đã bật chưa");
                }
                lock (st)
                {
                    st.LastRx = DateTime.Now;
                    bool backlog = shots.Count > 1 || st.Shots.Count > 0;        // shot dồn (máy gửi bù / runner chưa kịp lấy) – 03/12/2026
                    foreach (var sh in shots) sh.Backlog = backlog;
                    foreach (var sh in shots) { st.Shots.Enqueue(sh); while (st.Shots.Count > MaxQueue) st.Shots.Dequeue(); }
                }
                if (_stopping) return;
                Send(s, Ack(f.Seq, CH_SYNC, 0));                       // đã nhận vào bộ nhớ → máy xóa khỏi hàng đợi
                Thread.Sleep(_pollMs);
            }
        }

        // ---- 8502: sự kiện máy tự gửi
        static void Async(Socket s, Station st)
        {
            Replace(st, ref st.AsyncSock, s);
            Send(s, Ack(0, CH_ASYNC, 0));
            while (true)
            {
                Frame f;
                try { f = ReadFrame(s, 30000); }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut) { continue; }   // heartbeat 3 s – Alive() tự báo mất
                if (f == null) throw new Exception("máy đóng kết nối");
                lock (st) { if (st.AsyncSock != s) return; st.LastRx = DateTime.Now; }
                foreach (var rec in ParseRecords(f.Data))
                {
                    if (rec.Type == 0xFF && rec.B == 0xFF) continue;    // heartbeat
                    if (rec.Type == 5)
                    {
                        var items = rec.Text.Split(',').Select(x => x.Trim().ToUpperInvariant()).ToArray();
                        bool changed;
                        lock (st) { changed = st.Items == null || !st.Items.SequenceEqual(items); st.Items = items; }
                        if (changed)
                        {
                            Log.Info((st.Code ?? st.Ip) + ": Sumitomo danh sách mã cột (" + items.Length + "): " + string.Join(",", items.Take(40)) + (items.Length > 40 ? ",…" : ""));
                            SaveItems(st.Ip, items);
                        }
                        continue;
                    }
                    string old; bool ch;
                    lock (st) { ch = !st.Events.TryGetValue(rec.Type, out old) || old != rec.Text; st.Events[rec.Type] = rec.Text; }
                    if (ch && rec.Type != 10)
                        Log.Info((st.Code ?? st.Ip) + ": Sumitomo " + EventName(rec.Type) + " = \"" + (rec.Text.Length > 200 ? rec.Text.Substring(0, 200) + "…" : rec.Text) + "\"");
                }
                Send(s, Ack(f.Seq, CH_ASYNC, 0));
            }
        }

        static string EventName(int type)
        {
            switch (type)
            {
                case 9: return "trạng thái vận hành (loại 9)";
                case 11: return "điều kiện ép (loại 11)";
                case 6: return "trạng thái unit (loại 6)";
                default: return "loại " + type;
            }
        }

        // ---- 8505 (Dtp InSock): PC gửi yêu cầu xuống máy. Chỉ dùng để gửi DANH SÁCH MÃ CỘT (không bao giờ gửi điều kiện ép).
        static void DtpIn(Socket s, Station st)
        {
            Send(s, Ack(0, CH_DTP, 0));
            bool first;
            lock (st) { first = !st.DtpInLogged; st.DtpInLogged = true; }
            if (first) Log.Info((st.Code ?? st.Ip) + ": Sumitomo đã kết nối cổng yêu cầu 8505");
            byte seq = 0;
            while (!_stopping)
            {
                lock (st) if (st.DtpInSock != s) return;               // máy đã nối lại bằng socket mới (03/12/2026)
                string[] req;
                lock (st) { req = st.PushPending; if (req != null) { st.PushPending = null; st.PushNext = DateTime.Now.AddMinutes(60); } }
                if (req != null)
                {
                    seq = (byte)(seq == 255 ? 1 : seq + 1);
                    ushort result = SendItemList(s, st, seq, req);
                    if (result == 0) lock (st) { st.PushSentKey = string.Join(",", req); st.PushSentAt = DateTime.Now; st.PushNext = DateTime.MinValue; }
                    continue;
                }
                if (s.Poll(1000000, SelectMode.SelectRead))
                {
                    if (s.Available == 0) throw new Exception("máy đóng kết nối");
                    var f = ReadFrame(s, 5000, true);                     // máy không tự gửi gì trên 8505 – đọc bỏ
                    if (f == null) throw new Exception("máy đóng kết nối");
                }
            }
        }

        /// <summary>
        /// Gửi danh sách mã cột xuống máy (27/11/2026, dịch ngược pIjCom.exe / CsDtpModCli.dll – TaiLieu\Sumitomo_iii.md mục 11):
        /// khung mã 0x13 trên 8505, data = sub-header 22 byte [0]=5 (loại: danh sách mã cột) [1]=0 [2]=1 (yêu cầu) [4] u32 id
        /// + chuỗi UTF-16LE "X,mã1,mã2,…,mãN," + 00 00. Máy bỏ phần tử đầu ("X" – ô 0 giữ C300), mỗi mã sau dấu phẩy vào ô 1..N
        /// (mã không có trong bảng SSDPM → NON), ô sau N giữ nguyên; lưu \DOM2\LogID.bin (giữ sau khi tắt máy).
        /// Trả lời: sub-header, u16 kết quả ở +8 (0 OK, FFFC lỗi, FFFB không có xử lý). Trả về kết quả (0xFFFF = không trả lời đúng).
        /// </summary>
        static ushort SendItemList(Socket s, Station st, byte seq, string[] desired)
        {
            string who = st.Code ?? st.Ip;
            string csv = "X," + string.Join(",", desired.Skip(1)) + ",";
            byte[] txt = Encoding.Unicode.GetBytes(csv + "\0");
            var data = new byte[0x16 + txt.Length];
            data[0] = 5; data[1] = 0; data[2] = 1;
            uint id = (uint)Environment.TickCount;
            BitConverter.GetBytes(id).CopyTo(data, 4);
            Buffer.BlockCopy(txt, 0, data, 0x16, txt.Length);
            Log.Info(who + ": Sumitomo GỬI danh sách mã cột xuống máy (" + (desired.Length - 1) + " mã): " + csv);
            Send(s, Build(seq, 0x13, 0, 1, data, 0));
            var f = ReadFrame(s, 15000, true);
            if (f == null) throw new Exception("máy đóng kết nối khi gửi danh sách mã cột");
            ushort result = f.Data.Length >= 10 ? BitConverter.ToUInt16(f.Data, 8) : (ushort)0xFFFF;
            if (f.Code != 0x13 || f.Data.Length < 10) result = 0xFFFF;
            string desc = result == 0 ? "OK" : result == 0xFFFC ? "máy báo lỗi (FFFC)" : result == 0xFFFB ? "máy không có xử lý (FFFB)" : "trả lời lạ 0x" + result.ToString("X4");
            if (result == 0) Log.Info(who + ": Sumitomo máy nhận danh sách mã cột – OK (chờ máy gửi lại danh sách – record loại 5)");
            else Log.Warn(who + ": Sumitomo gửi danh sách mã cột KHÔNG thành công – " + desc + " (mã khung 0x" + f.Code.ToString("X2") + ", " + f.Data.Length + " byte). Thử lại sau 60 phút.");
            return result;
        }

        // ---- 8504 (Dtp OutSock): máy gửi yêu cầu điều kiện ép – chỉ đọc
        static void Dtp(Socket s, Station st, int port)
        {
            // 03/12/2026: ghi nhận socket 8504/8505 của máy; máy nối lại cùng cổng thì đóng socket cũ (luồng cũ thoát do lỗi) – không rò socket + luồng
            Socket oldSock;
            lock (st)
            {
                if (port == _dtpInPort) { oldSock = st.DtpInSock; st.DtpInSock = s; } else { oldSock = st.DtpOutSock; st.DtpOutSock = s; }
            }
            if (oldSock != null && oldSock != s) try { oldSock.Close(); } catch { }
            if (port == _dtpInPort) { DtpIn(s, st); return; }
            Send(s, Ack(0, CH_DTP, 0));
            while (!_stopping)
            {
                Frame f;
                try { f = ReadFrame(s, 60000, true); }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                {
                    // kênh rảnh 60 s: còn sống (KeepAlive lo phần mất nguồn) thì chờ tiếp, đã đóng thì thoát
                    if (s.Poll(0, SelectMode.SelectRead) && s.Available == 0) throw new Exception("máy đóng kết nối");
                    lock (st) if (st.DtpOutSock != s) return;
                    continue;
                }
                if (f == null) throw new Exception("máy đóng kết nối");
                if (port != _dtpOutPort) continue;
                byte[] sub = new byte[0x16];
                if (f.Data.Length >= 0x16) Buffer.BlockCopy(f.Data, 0, sub, 0, 0x16);
                sub[2] = 2;
                ushort result = (ushort)(f.Code == 0x13 ? 0xFFFC : 0);   // máy xin tải điều kiện ép XUỐNG → từ chối
                sub[8] = (byte)(result & 0xFF); sub[9] = (byte)(result >> 8);
                for (int i = 0x0A; i < 0x16; i++) sub[i] = 0;
                Send(s, Build(f.Seq, f.Code, 0, 1, sub, 0));
                if (f.Data.Length > 0x16)
                {
                    string txt = Encoding.Unicode.GetString(f.Data, 0x16, f.Data.Length - 0x16).TrimEnd('\0');
                    Log.Info((st.Code ?? st.Ip) + ": Sumitomo điều kiện ép 0x" + f.Code.ToString("X2") + " loại 0x" + f.Data[0].ToString("X2") + ": \"" + (txt.Length > 200 ? txt.Substring(0, 200) + "…" : txt) + "\"");
                }
            }
        }

        // ================================================================ khung truyền (little-endian)
        // Header 16 byte: [0] seq | [1] mã kênh | [2] station | [C] u16 số record / code (≠ 0 khi PC gửi) | [E] u16 độ dài data
        public class Frame { public byte Seq, Code; public ushort Num, Len; public byte[] Data; }
        public class Record { public byte Type, B; public string Text = ""; public DateTime? MachineTime; }

        public static byte[] Build(byte seq, byte code, byte b2, ushort num, byte[] data, int extraZero)
        {
            int dl = data == null ? 0 : data.Length;
            var f = new byte[16 + dl + extraZero];
            f[0] = seq; f[1] = code; f[2] = b2;
            f[12] = (byte)(num & 0xFF); f[13] = (byte)(num >> 8);
            f[14] = (byte)(dl & 0xFF); f[15] = (byte)(dl >> 8);
            if (dl > 0) Buffer.BlockCopy(data, 0, f, 16, dl);
            return f;
        }

        public static byte[] Ack(byte seq, byte code, ushort result) { return Build(seq, code, 0, 1, new[] { (byte)(result & 0xFF), (byte)(result >> 8) }, 0); }

        static void Send(Socket s, byte[] f)
        {
            int sent = 0;
            while (sent < f.Length) sent += s.Send(f, sent, f.Length - sent, SocketFlags.None);
        }

        static bool ReadExact(Socket s, byte[] buf, int n)
        {
            int got = 0;
            while (got < n) { int r = s.Receive(buf, got, n - got, SocketFlags.None); if (r <= 0) return false; got += r; }
            return true;
        }

        /// <summary>null = máy đóng kết nối. drainExtra: kênh Dtp gửi thừa ~30 byte sau data → đọc bỏ.</summary>
        public static Frame ReadFrame(Socket s, int timeoutMs, bool drainExtra = false)
        {
            s.ReceiveTimeout = timeoutMs;
            var h = new byte[16];
            if (!ReadExact(s, h, 16)) return null;
            var f = new Frame { Seq = h[0], Code = h[1], Num = BitConverter.ToUInt16(h, 12), Len = BitConverter.ToUInt16(h, 14) };
            f.Data = new byte[f.Len];
            if (f.Len > 0 && !ReadExact(s, f.Data, f.Len)) return null;
            if (drainExtra)
            {
                Thread.Sleep(30);
                var tmp = new byte[4096];
                while (s.Available > 0) { int r = s.Receive(tmp, 0, Math.Min(tmp.Length, s.Available), SocketFlags.None); if (r <= 0) break; }
            }
            return f;
        }

        /// <summary>Record: 0x00 loại | 0x01 B | 0x02 6×i32 | 0x1A ngày giờ máy | 0x21 A | 0x24 chuỗi UTF-16LE kết thúc 00 00.</summary>
        public static List<Record> ParseRecords(byte[] d)
        {
            var list = new List<Record>();
            int p = 0;
            while (p + 0x24 <= d.Length)
            {
                var r = new Record { Type = d[p], B = d[p + 1] };
                try { r.MachineTime = new DateTime(BitConverter.ToUInt16(d, p + 0x1A), d[p + 0x1C], d[p + 0x1D], d[p + 0x1E], d[p + 0x1F], d[p + 0x20]); }   // giờ máy (năm u16 + tháng, ngày, giờ, phút, giây: u8) – 03/12/2026
                catch { }
                int q = p + 0x24;
                while (q + 1 < d.Length && !(d[q] == 0 && d[q + 1] == 0)) q += 2;
                r.Text = Encoding.Unicode.GetString(d, p + 0x24, Math.Max(0, Math.Min(q, d.Length) - (p + 0x24)));
                list.Add(r);
                p = q + 2;
            }
            return list;
        }
    }
}
