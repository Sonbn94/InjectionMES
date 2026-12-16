using System;
using System.Collections.Generic;
using System.Linq;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    public enum FocasSource { Pmc, Macro, Param }
    /// <summary>MsSec: 2 Word liền nhau – Word thấp = ms, Word cao = giây (timer ROBOSHOT, vd làm nguội T264) => giây + ms/1000.</summary>
    /// <summary>UWord: Word không dấu 0..65535 (vd lực đẩy MAX D3068 = 0xE666 = 90 % với Scale 100/65536).</summary>
    public enum FocasDataType { Byte, Word, Long, Float, Double, MsSec, UWord }

    /// <summary>Một giá trị cần đọc (tag riêng lẻ hoặc một phần tử của Blocks).</summary>
    public class FocasItem
    {
        public string Name;
        public FocasSource Source = FocasSource.Pmc;
        public string Area = "D";
        public int Address;
        public short Axis;
        /// <summary>0..7 = lấy 1 bit của byte PMC (kết quả 0/1); -1 = cả giá trị.</summary>
        public int Bit = -1;
        public FocasDataType DataType = FocasDataType.Word;
        public double Scale = 1, Offset = 0;
        /// <summary>Hệ số nhân thêm sau Scale/Offset – tag áp suất = (PressRefDiameter / ScrewDiameter)², còn lại 1.</summary>
        public double Factor = 1;
        /// <summary>Số chữ số lẻ khi làm tròn kết quả; -1 = không làm tròn (chỉ 6 số lẻ). Tag áp suất mặc định 0 (18/11/2026).</summary>
        public int Round = -1;
        /// <summary>true = đọc mỗi chu kỳ (bộ đếm shot, tín hiệu trạng thái, thông số Process); false = đọc thưa (Setpoint, Monitor).</summary>
        public bool Fast;

        public int Size
        {
            get
            {
                if (Bit >= 0) return 1;
                switch (DataType)
                {
                    case FocasDataType.Byte: return 1;
                    case FocasDataType.Word: case FocasDataType.UWord: return 2;
                    case FocasDataType.Double: return 8;
                    default: return 4;      // Long, Float, MsSec
                }
            }
        }

        /// <summary>Giải mã từ các byte thô của PMC (little-endian) rồi áp Scale/Offset.</summary>
        public double Decode(byte[] buf, int o)
        {
            double raw;
            if (Bit >= 0) return (buf[o] >> Bit) & 1;
            switch (DataType)
            {
                case FocasDataType.Byte: raw = buf[o]; break;
                case FocasDataType.Word: raw = BitConverter.ToInt16(buf, o); break;
                case FocasDataType.UWord: raw = BitConverter.ToUInt16(buf, o); break;
                case FocasDataType.Long: raw = BitConverter.ToInt32(buf, o); break;
                case FocasDataType.Float: raw = BitConverter.ToSingle(buf, o); break;
                case FocasDataType.MsSec: raw = BitConverter.ToUInt16(buf, o + 2) + BitConverter.ToUInt16(buf, o) / 1000.0; break;
                default: raw = BitConverter.ToDouble(buf, o); break;
            }
            return Apply(raw);
        }

        public double Apply(double raw)
        {
            double v = (Scale == 1 && Offset == 0 && Factor == 1) ? raw : Math.Round((raw * Scale + Offset) * Factor, 6);
            return Round >= 0 ? Math.Round(v, Math.Min(Round, 6), MidpointRounding.AwayFromZero) : v;
        }
    }

    /// <summary>Một lần gọi pmc_rdpmcrng: đọc liền một dải byte chứa nhiều giá trị.</summary>
    public class PmcRange
    {
        public string Area;
        public int Start, Length;
        public readonly List<FocasItem> Items = new List<FocasItem>();
    }

    /// <summary>
    /// Máy FANUC ROBOSHOT qua FOCAS2 Ethernet (Fwlib32.dll, TCP 8193).
    ///
    /// Tối ưu số lần hỏi máy:
    ///   - Các tag PMC cùng vùng, nằm gần nhau được GỘP vào một lần đọc dải byte (tối đa 200 byte/lần, khe hở ≤ 48 byte).
    ///     88 tag của ROBOSHOT S-2000i ≈ 11 lần đọc thay vì 88.
    ///   - Nhóm NHANH (bộ đếm shot, tín hiệu tự động/lỗi, thông số Process) đọc mỗi chu kỳ;
    ///     nhóm CHẬM (Setpoint, Monitor) chỉ đọc mỗi "SetpointIntervalSec" giây (mặc định 5), các chu kỳ giữa dùng giá trị đã nhớ.
    ///
    /// ConfigJson:
    /// { "Port":8193, "TimeoutSec":5, "UseCncStatus":true, "ReadAlarmMessages":true, "SetpointIntervalSec":5,
    ///   "ShotCounterTag":"ShotCount", "CycleTimeTag":"", "AutoModeTag":"", "AlarmTag":"",
    ///   "Tags":[ {"Name":"ShotCount","Source":"Pmc","Area":"D","Address":8232,"DataType":"Long"},
    ///            {"Name":"Auto","Source":"Pmc","Area":"F","Address":0,"Bit":7,"DataType":"Byte"},
    ///            {"Name":"InjSpeed1","Source":"Pmc","Area":"D","Address":132,"DataType":"Long","Scale":0.0166666667,"Kind":"Setpoint"} ],
    ///   "Blocks":[ {"Prefix":"D","Area":"D","Start":1000,"Count":50,"DataType":"Long","Kind":"Setpoint"} ] }
    ///
    /// Bù áp suất theo đường kính trục vít (18/11/2026): mã áp suất trong PMC tỉ lệ với LỰC trục phun, hệ số 2576.61
    /// hiệu chuẩn trên trục vít D36. "ScrewDiameter": 32 (máy 192.168.10.11) => mọi tag áp suất × (36/32)² = 1.2656.
    /// Tag áp suất = có "Press": true, hoặc (không ghi "Press") Offset là mã áp suất -1302.25 hoặc "Unit" chứa "kgf".
    /// </summary>
    public class FocasDriver : IMachineDriver
    {
        public const int MaxRangeBytes = 200, MaxGapBytes = 48;

        readonly string _ip;
        readonly HashSet<string> _warnedBad = new HashSet<string>();   // địa chỉ đơn lẻ đã báo lỗi (chỉ báo 1 lần)
        readonly ushort _port;
        readonly int _timeout, _slowSec;
        readonly bool _useCncStatus;
        readonly string _shotTag, _cycleTag, _autoTag, _alarmTag;
        readonly HashSet<string> _setpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _monitors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<FocasItem> _other = new List<FocasItem>();                 // Macro / Param: đọc từng cái
        List<PmcRange> _fast, _slow;
        readonly Dictionary<string, double> _slowCache = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        DateTime _lastSlow = DateTime.MinValue;
        bool _readAlarmMsg;
        ushort _h;
        short _maxPath;   // 0 = chưa hỏi; hỏi cnc_getpath 1 lần sau Connect, tối đa 10 (16/12/2026)

        // ---- FANUC MOLD 24i (10/12/2026): chỉ bổ sung giá trị cho Reading; ConfigJson không có "Mold24".Enabled=true → không dùng gì ở đây
        readonly bool _m24Cfg;
        readonly Dictionary<int, string> _m24TempMap, _m24Cols;
        Mold24Server.Mold24Station _m24;                 // null = chưa đăng ký (tắt trong SysSettings / chưa Connect)
        long _m24Returned = -1;                         // bộ đếm ĐÃ THỰC SỰ trả cho MachineRunner ở lần đọc trước (mọi nhánh; không bao giờ trả giá trị nhỏ hơn khi giữ)
        DateTime _m24WaitSince = DateTime.MinValue;      // lúc đầu tiên thấy bộ đếm tăng mà chưa có dữ liệu Promoni
        int _m24Missed; DateTime _m24MissLog = DateTime.MinValue;
        /// <summary>Mã máy (để log MOLD 24i); MachineRunner gán sau khi tạo.</summary>
        public string Code { get; set; }

        public bool IsConnected { get; protected set; }
        /// <summary>Số lần gọi FOCAS của lần Read() gần nhất (để theo dõi hiệu quả gộp).</summary>
        public int LastCallCount { get; private set; }
        public int FastRangeCount { get { return _fast.Count; } }
        public int SlowRangeCount { get { return _slow.Count; } }
        /// <summary>Đường kính trục vít khai báo (0 = không bù), đường kính chuẩn, hệ số áp suất và số tag được bù.</summary>
        public double ScrewDiameter { get; private set; }
        public double PressRefDiameter { get; private set; }
        public double PressFactor { get; private set; }
        public int PressTagCount { get; private set; }

        public FocasDriver(string ip, string configJson)
        {
            _ip = ip;
            var cfg = MiniJson.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson) as Dictionary<string, object>;
            _port = (ushort)MiniJson.Num(cfg, "Port", 8193);
            _timeout = (int)MiniJson.Num(cfg, "TimeoutSec", 5);
            _slowSec = Math.Max(0, (int)MiniJson.Num(cfg, "SetpointIntervalSec", 5));
            _useCncStatus = MiniJson.Str(cfg, "UseCncStatus", "true").ToLowerInvariant() != "false";
            _readAlarmMsg = MiniJson.Str(cfg, "ReadAlarmMessages", "true").ToLowerInvariant() != "false";
            _shotTag = MiniJson.Str(cfg, "ShotCounterTag", "");
            _cycleTag = MiniJson.Str(cfg, "CycleTimeTag", "");
            _autoTag = MiniJson.Str(cfg, "AutoModeTag", "");
            _alarmTag = MiniJson.Str(cfg, "AlarmTag", "");
            ScrewDiameter = MiniJson.Num(cfg, "ScrewDiameter", 0);
            PressRefDiameter = MiniJson.Num(cfg, "PressRefDiameter", 36);
            PressFactor = ScrewDiameter > 0 && PressRefDiameter > 0 ? Math.Pow(PressRefDiameter / ScrewDiameter, 2) : 1;
            var signal = new HashSet<string>(new[] { _shotTag, _cycleTag, _autoTag, _alarmTag }, StringComparer.OrdinalIgnoreCase);
            var m24 = MiniJson.Obj(cfg, "Mold24");
            _m24Cfg = m24 != null && MiniJson.Str(m24, "Enabled", "false").ToLowerInvariant() == "true";
            if (_m24Cfg)
            {
                _m24TempMap = ParseIntMap(MiniJson.Obj(m24, "TempMap"));
                _m24Cols = ParseIntMap(MiniJson.Obj(m24, "Cols"));
            }

            var pmc = new List<FocasItem>();
            Action<FocasItem, string> add = (it, kind) =>
            {
                bool set = kind.Equals("Setpoint", StringComparison.OrdinalIgnoreCase);
                bool mon = kind.Equals("Monitor", StringComparison.OrdinalIgnoreCase);
                if (set) _setpoints.Add(it.Name); else if (mon) _monitors.Add(it.Name);
                it.Fast = signal.Contains(it.Name) || !(set || mon);
                if (it.Source == FocasSource.Pmc) { Focas2.PmcAreaCode(it.Area); pmc.Add(it); }   // kiểm tra tên vùng ngay
                else _other.Add(it);
            };

            var tags = MiniJson.Arr(cfg, "Tags");
            if (tags != null)
                foreach (var o in tags)
                {
                    var t = o as Dictionary<string, object>;
                    if (t == null) continue;
                    var item = new FocasItem
                    {
                        Name = MiniJson.Str(t, "Name", "Tag" + pmc.Count),
                        Source = MiniJson.Enum(t, "Source", FocasSource.Pmc),
                        Area = MiniJson.Str(t, "Area", "D").Trim().ToUpperInvariant(),
                        Address = (int)MiniJson.Num(t, "Address", 0),
                        Axis = (short)MiniJson.Num(t, "Axis", 0),
                        Bit = (int)MiniJson.Num(t, "Bit", -1),
                        DataType = MiniJson.Enum(t, "DataType", FocasDataType.Word),
                        Scale = MiniJson.Num(t, "Scale", 1),
                        Offset = MiniJson.Num(t, "Offset", 0),
                    };
                    bool press = IsPressTag(t, item);
                    if (press) { item.Factor = PressFactor; PressTagCount++; }
                    // "Round": n = làm tròn n số lẻ (vd lực đẩy % = 0); không ghi: tag áp suất làm tròn số nguyên
                    item.Round = (int)MiniJson.Num(t, "Round", press ? 0 : -1);
                    add(item, MiniJson.Str(t, "Kind", "Process"));
                }

            var blocks = MiniJson.Arr(cfg, "Blocks");
            if (blocks != null)
                foreach (var o in blocks)
                {
                    var b = o as Dictionary<string, object>;
                    if (b == null) continue;
                    string area = MiniJson.Str(b, "Area", "D").Trim().ToUpperInvariant();
                    string prefix = MiniJson.Str(b, "Prefix", area), kind = MiniJson.Str(b, "Kind", "Monitor");
                    var type = MiniJson.Enum(b, "DataType", FocasDataType.Long);
                    int start = (int)MiniJson.Num(b, "Start", 0), count = Math.Max(0, Math.Min(2000, (int)MiniJson.Num(b, "Count", 0)));
                    double scale = MiniJson.Num(b, "Scale", 1);
                    int sz = new FocasItem { DataType = type }.Size;
                    for (int i = 0; i < count; i++)
                        add(new FocasItem { Name = prefix + (start + i * sz), Area = area, Address = start + i * sz, DataType = type, Scale = scale }, kind);
                }

            _fast = BuildPlan(pmc.Where(i => i.Fast));
            _slow = BuildPlan(pmc.Where(i => !i.Fast));
        }

        /// <summary>"Press": true/false nếu có; không thì tag áp suất = Offset mã áp suất ROBOSHOT (-1302.25) hoặc Unit chứa "kgf".</summary>
        static bool IsPressTag(Dictionary<string, object> t, FocasItem it)
        {
            object v;
            if (t.TryGetValue("Press", out v) && v is bool) return (bool)v;
            if (it.Bit < 0 && Math.Abs(it.Offset + 1302.25063) < 0.01) return true;
            return MiniJson.Str(t, "Unit", "").IndexOf("kgf", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Gộp các giá trị cùng vùng, gần nhau thành ít dải đọc nhất.</summary>
        public static List<PmcRange> BuildPlan(IEnumerable<FocasItem> items)
        {
            var plan = new List<PmcRange>();
            foreach (var g in items.GroupBy(i => i.Area))
            {
                PmcRange cur = null;
                foreach (var it in g.OrderBy(i => i.Address))
                {
                    int end = it.Address + it.Size;
                    if (cur != null && it.Address - (cur.Start + cur.Length) <= MaxGapBytes && end - cur.Start <= MaxRangeBytes)
                    {
                        cur.Length = Math.Max(cur.Length, end - cur.Start);
                        cur.Items.Add(it);
                    }
                    else
                    {
                        cur = new PmcRange { Area = g.Key, Start = it.Address, Length = it.Size };
                        cur.Items.Add(it);
                        plan.Add(cur);
                    }
                }
            }
            return plan;
        }

        // ------------------------------------------------------------------ kết nối
        public virtual void Connect()
        {
            Disconnect();
            _maxPath = 0;
            M24Register();
            short rc = Focas2.cnc_allclibhndl3(_ip, _port, _timeout, out _h);
            if (rc != Focas2.EW_OK) throw new FocasException("cnc_allclibhndl3 " + _ip, rc);
            IsConnected = true;
            _lastSlow = DateTime.MinValue;      // đọc lại toàn bộ ngay sau khi kết nối
            try
            {
                short cur, max;
                short prc = Focas2.cnc_getpath(_h, out cur, out max);
                _maxPath = (prc == Focas2.EW_OK && max >= 1) ? Math.Min(max, (short)10) : (short)1;
            }
            catch (EntryPointNotFoundException) { _maxPath = 1; }
        }

        public virtual void Disconnect()
        {
            if (!IsConnected) return;
            try { Focas2.cnc_freelibhndl(_h); } catch { }
            IsConnected = false;
        }

        void Fail()
        {
            try { Focas2.cnc_freelibhndl(_h); } catch { }
            IsConnected = false;
        }

        static bool IsConnLost(short rc) { return rc == -8 || rc == -16; }

        // ------------------------------------------------------------------ đọc
        /// <summary>Đọc 'length' byte từ vùng PMC, bắt đầu ở 'start'. (virtual để kiểm thử không cần máy)</summary>
        protected virtual byte[] ReadPmcBytes(string area, int start, int length)
        {
            LastCallCount++;
            var buf = new byte[8 + length];
            short rc = Focas2.pmc_rdpmcrng(_h, Focas2.PmcAreaCode(area), 0,
                (ushort)start, (ushort)(start + length - 1), (ushort)buf.Length, buf);
            if (rc != Focas2.EW_OK) throw new FocasException("pmc_rdpmcrng " + area + start + "–" + (start + length - 1), rc);
            var data = new byte[length];
            Buffer.BlockCopy(buf, 8, data, 0, length);
            return data;
        }

        /// <summary>
        /// Đọc các dải của một kế hoạch. Dải nào lỗi không phải do mất kết nối (vd. chứa địa chỉ không tồn tại)
        /// thì được tách thành từng giá trị riêng – một địa chỉ sai không làm mất các giá trị bên cạnh.
        /// </summary>
        void ReadPlan(ref List<PmcRange> plan, IDictionary<string, double> into)
        {
            List<PmcRange> replaced = null;
            for (int i = 0; i < plan.Count; i++)
            {
                var rg = plan[i];
                try
                {
                    var data = ReadPmcBytes(rg.Area, rg.Start, rg.Length);
                    foreach (var it in rg.Items) into[it.Name] = it.Decode(data, it.Address - rg.Start);
                }
                catch (FocasException ex)
                {
                    if (IsConnLost(ex.Code)) { Fail(); throw; }
                    // 24/11/2026: bận / đang reset (EW_BUSY -1, EW_RESET -2) là lỗi tạm: bỏ dải này ở lần đọc này,
                    // KHÔNG tách vĩnh viễn thành từng giá trị (trước đây 1 lần bận làm 11 lần gọi / chu kỳ thành 88 cho tới khi khởi động lại)
                    if (ex.Code == -1 || ex.Code == -2) { if (replaced != null) replaced.Add(rg); continue; }
                    if (rg.Items.Count <= 1)                               // giá trị đơn lẻ sai địa chỉ: bỏ qua (báo 1 lần)
                    {
                        string key = rg.Area + rg.Start;
                        if (_warnedBad.Add(key))
                            Log.Warn("FOCAS " + _ip + ": không đọc được " + rg.Items[0].Name + " (" + rg.Area + rg.Start + ") – " + ex.Message + ". Bỏ qua giá trị này, kiểm tra địa chỉ trong ConfigJson.");
                        continue;
                    }
                    Log.Warn("FOCAS " + _ip + ": đọc dải " + rg.Area + rg.Start + "–" + (rg.Start + rg.Length - 1) + " (" + rg.Length + " byte, "
                        + rg.Items.Count + " giá trị) lỗi – " + ex.Message + ". Chuyển sang đọc từng giá trị riêng cho dải này.");
                    if (replaced == null) replaced = new List<PmcRange>(plan.Take(i));
                    foreach (var it in rg.Items)
                    {
                        var single = new PmcRange { Area = it.Area, Start = it.Address, Length = it.Size };
                        single.Items.Add(it);
                        replaced.Add(single);
                    }
                    continue;
                }
                if (replaced != null) replaced.Add(rg);
            }
            if (replaced != null) plan = replaced;          // lần sau đọc theo kế hoạch đã tách
        }

        public Reading Read()
        {
            LastCallCount = 0;
            var r = new Reading { Setpoints = _setpoints, Monitors = _monitors };
            DateTime now = DateTime.Now;
            bool doSlow = (now - _lastSlow).TotalSeconds >= _slowSec;

            ReadPlan(ref _fast, r.Values);
            if (doSlow)
            {
                ReadPlan(ref _slow, _slowCache);
                _lastSlow = now;
            }
            foreach (var it in _other)
            {
                if (!it.Fast && !doSlow) continue;
                try
                {
                    double v = it.Apply(it.Source == FocasSource.Macro ? ReadMacro((short)it.Address) : ReadParam((short)it.Address, it.Axis, it.DataType));
                    if (it.Fast) r.Values[it.Name] = v; else _slowCache[it.Name] = v;
                }
                catch (FocasException ex)
                {
                    if (IsConnLost(ex.Code)) { Fail(); throw; }
                }
            }
            foreach (var kv in _slowCache) r.Values[kv.Key] = kv.Value;
            if (_m24Cfg) M24Temps(r);
            r.SlowRefreshed = doSlow;

            if (_useCncStatus) ReadCncStatus(r);

            double x;
            if (_shotTag != "" && r.Values.TryGetValue(_shotTag, out x) && !double.IsNaN(x)) r.ShotCounter = (long)Math.Round(x);
            if (_m24Cfg) M24Shot(r);
            if (_cycleTag != "" && r.Values.TryGetValue(_cycleTag, out x) && x > 0) r.CycleTimeSec = x;
            if (_autoTag != "" && r.Values.TryGetValue(_autoTag, out x)) r.AutoMode = x != 0;
            if (_alarmTag != "" && r.Values.TryGetValue(_alarmTag, out x) && x != 0) { r.Alarm = true; r.AlarmText = r.AlarmText ?? _alarmTag; }
            if (_m24 != null)
            {
                var hmi = _m24.TakeAlarms();
                if (hmi != null && hmi.Count > 0) r.HmiAlarms = hmi;
            }
            return r;
        }

        struct ParsedAlarm
        {
            public AlarmItem Item;
            public bool HasPrefix;
        }

        static string FanucAlarmPrefix(short type)
        {
            switch (type)
            {
                case 0: return "SW";
                case 1: return "PW";
                case 2: return "IO";
                case 3: return "PS";
                case 4: return "OT";
                case 5: return "OH";
                case 6: return "SV";
                case 7: return "SR";
                case 8: return "MC";
                case 9: return "SP";
                case 10: return "DS";
                case 11: return "IE";
                case 12: return "BG";
                case 13: return "SN";
                case 15: return "EX";
                case 19: return "PC";
                default: return null;
            }
        }

        protected virtual void ReadCncStatus(Reading r)
        {
            LastCallCount++;
            var b = new byte[18];
            short rc = Focas2.cnc_statinfo(_h, b);
            if (IsConnLost(rc)) { Fail(); throw new FocasException("cnc_statinfo", rc); }
            if (rc != Focas2.EW_OK) return;
            short emg1 = BitConverter.ToInt16(b, 12), alm1 = BitConverter.ToInt16(b, 14);
            bool anyEmg = emg1 != 0;
            bool anyRealAlarm = alm1 != 0 && alm1 != 2;
            bool anyBattery = alm1 == 2;
            List<ParsedAlarm> extraAlarms = null;

            // 16/12/2026: FANUC ROBOSHOT có 3 path (path 2 = trục khuôn Y, path 3 = trục đẩy A); luôn trả về path 1 trong finally
            if (_maxPath > 1 && SysSettings.Bool("focasAllPaths"))
            {
                bool switched = false;
                try
                {
                    for (short p = 2; p <= _maxPath; p++)
                    {
                        LastCallCount++;
                        short rcSet = Focas2.cnc_setpath(_h, p);
                        if (IsConnLost(rcSet)) { Fail(); throw new FocasException("cnc_setpath " + p, rcSet); }
                        if (rcSet != Focas2.EW_OK) continue;
                        switched = true;

                        LastCallCount++;
                        var bp = new byte[18];
                        short rcp = Focas2.cnc_statinfo(_h, bp);
                        if (IsConnLost(rcp)) { Fail(); throw new FocasException("cnc_statinfo path " + p, rcp); }
                        if (rcp != Focas2.EW_OK) continue;

                        short emgp = BitConverter.ToInt16(bp, 12), almp = BitConverter.ToInt16(bp, 14);
                        if (emgp != 0) anyEmg = true;
                        if (almp == 2) anyBattery = true;
                        else if (almp != 0) anyRealAlarm = true;

                        if ((emgp != 0 || almp != 0) && _readAlarmMsg)
                        {
                            if (extraAlarms == null) extraAlarms = new List<ParsedAlarm>();
                            ReadPathAlarms(extraAlarms);
                        }
                    }
                }
                finally
                {
                    if (switched && IsConnected)
                    {
                        LastCallCount++;
                        short rcBack = Focas2.cnc_setpath(_h, 1);
                        if (rcBack != Focas2.EW_OK) { Fail(); throw new FocasException("cnc_setpath 1", rcBack); }
                    }
                }
            }

            // 27/11/2026: ODBST.alarm = 1 ALARM, 2 BATTERY LOW (pin nhớ yếu – chỉ là cảnh báo, máy vẫn chạy đủ shot).
            bool batteryLow = anyBattery && !anyRealAlarm;
            if (batteryLow) r.WarningText = "Pin thấp (BATTERY LOW) – cảnh báo, máy vẫn chạy";
            // 14/12/2026: FANUC ROBOSHOT (Manual tr. 838) – khi emergency=1 không kèm alarm thật, đọc 1 byte PMC X8 để phân biệt:
            //   X8.4 (0x10) = Emergency stop circuit normal (1 = bình thường, 0 = nhấn Emergency thật)
            //   X8.0 (0x01) = Safety gate (1 = cửa an toàn đang mở)
            bool realEmg = anyEmg;
            if (realEmg && !anyRealAlarm)
            {
                var x8Buf = new byte[9];
                LastCallCount++;
                short rcX8 = Focas2.pmc_rdpmcrng(_h, 3 /* X */, 0 /* byte */, 8, 8, 9, x8Buf);
                if (rcX8 == Focas2.EW_OK)
                {
                    byte x8 = x8Buf[8];
                    bool emgNormal = (x8 & 0x10) != 0;   // X8.4 = 1: mạch Emergency bình thường
                    bool gateOpen = (x8 & 0x01) != 0;    // X8.0 = 1: cửa an toàn đang mở
                    if (emgNormal && gateOpen)
                    {
                        realEmg = false;
                        r.DoorOpen = true;
                    }
                }
            }
            r.Alarm = realEmg || anyRealAlarm;
            if (r.Alarm == true) r.AlarmText = realEmg ? "EMERGENCY" : "ALARM";
            if (r.Alarm == true && _readAlarmMsg) ReadAlarmMessages(r, realEmg, extraAlarms);
            // 03/12/2026: EMERGENCY kèm alarm thật mà không đọc được nội dung (máy không hỗ trợ / lỗi tạm) → báo thêm mục "ALARM" để MachineRunner
            // không coi là "EMERGENCY một mình" (mở cửa) và nuốt mất alarm thật
            if (realEmg && anyRealAlarm && r.Alarms == null)
                r.Alarms = new List<AlarmItem> { new AlarmItem { Message = "EMERGENCY" }, new AlarmItem { Message = "ALARM" } };
        }

        /// <summary>Đọc nội dung cảnh báo trên path hiện tại (76 byte/mục: alm_no @0, type @4, axis @6, msg_len @10, char[64] @12).</summary>
        bool ReadPathAlarms(List<ParsedAlarm> into)
        {
            try
            {
                LastCallCount++;
                short num = 10;
                var buf = new byte[76 * 10];
                short rc = Focas2.cnc_rdalmmsg2(_h, -1, ref num, buf);
                if (IsConnLost(rc)) return false;                                   // lần đọc sau sẽ phát hiện mất kết nối
                if (rc == 1 || rc == 6) { _readAlarmMsg = false; return false; }     // EW_FUNC / EW_NOOPT: không hỗ trợ -> thôi không gọi nữa
                if (rc != Focas2.EW_OK) return false;                                // lỗi tạm (bận…): lần sau đọc lại – 24/11/2026
                for (int i = 0; i < num && i < 10; i++)
                {
                    int o = i * 76;
                    int almNo = BitConverter.ToInt32(buf, o);
                    short almType = BitConverter.ToInt16(buf, o + 4);
                    int len = Math.Max(0, Math.Min(64, (int)BitConverter.ToInt16(buf, o + 10)));
                    string raw = System.Text.Encoding.Default.GetString(buf, o + 12, len).Trim('\0', ' ');
                    string body = raw == "" ? "ALARM" : raw;
                    string prefix = almNo != 0 ? FanucAlarmPrefix(almType) : null;
                    string msg = prefix != null ? (prefix + almNo.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + " " + body) : body;
                    into.Add(new ParsedAlarm { Item = new AlarmItem { No = almNo, Message = msg }, HasPrefix = prefix != null });
                }
                return true;
            }
            catch (EntryPointNotFoundException) { _readAlarmMsg = false; return false; }
        }

        /// <summary>Đọc nội dung cảnh báo path 1 và gộp các path còn lại (bỏ trùng theo Key).</summary>
        void ReadAlarmMessages(Reading r, bool emergency, List<ParsedAlarm> extraAlarms)
        {
            var p1 = new List<ParsedAlarm>();
            bool p1Ok = ReadPathAlarms(p1);
            bool hasExtra = extraAlarms != null && extraAlarms.Count > 0;
            if (!p1Ok && !hasExtra) return;

            var list = new List<AlarmItem>();
            var seen = new HashSet<string>();
            bool firstHasPrefix = false;
            if (emergency)
            {
                var emItem = new AlarmItem { Message = "EMERGENCY" };
                seen.Add(emItem.Key);
                list.Add(emItem);
            }
            Action<List<ParsedAlarm>> addAll = src =>
            {
                if (src == null) return;
                foreach (var p in src)
                {
                    if (!seen.Add(p.Item.Key)) continue;
                    if (list.Count == 0) firstHasPrefix = p.HasPrefix;
                    list.Add(p.Item);
                }
            };
            if (p1Ok) addAll(p1);
            addAll(extraAlarms);

            if (list.Count == 0) r.Alarms = null;
            else
            {
                r.Alarms = list;
                if (!emergency)
                    r.AlarmText = firstHasPrefix ? r.Alarms[0].Message : (r.Alarms[0].No + " " + r.Alarms[0].Message);
            }
        }

        double ReadMacro(short number)
        {
            LastCallCount++;
            var b = new byte[10];
            short rc = Focas2.cnc_rdmacro(_h, number, 10, b);
            if (rc != Focas2.EW_OK) throw new FocasException("cnc_rdmacro #" + number, rc);
            int val = BitConverter.ToInt32(b, 4);
            short dec = BitConverter.ToInt16(b, 8);
            if (val == 0 && dec == -1) return double.NaN;
            return val / Math.Pow(10, dec);
        }

        double ReadParam(short number, short axis, FocasDataType type)
        {
            LastCallCount++;
            var b = new byte[12];
            int size = type == FocasDataType.Double ? 8 : 4;
            short rc = Focas2.cnc_rdparam(_h, number, axis, (short)(4 + size), b);
            if (rc != Focas2.EW_OK) throw new FocasException("cnc_rdparam " + number, rc);
            switch (type)
            {
                case FocasDataType.Byte: return b[4];
                case FocasDataType.Word: return BitConverter.ToInt16(b, 4);
                case FocasDataType.Double: return BitConverter.ToDouble(b, 4);
                default: return BitConverter.ToInt32(b, 4);
            }
        }

        public void Dispose()
        {
            Disconnect();
            if (_m24 != null) { try { Mold24Server.Unregister(_m24); } catch { } _m24 = null; }   // chỉ khi bộ đọc dừng hẳn, không phải khi mất kết nối FOCAS
        }

        // ------------------------------------------------------------------ FANUC MOLD 24i
        static Dictionary<int, string> ParseIntMap(Dictionary<string, object> d)
        {
            if (d == null || d.Count == 0) return null;
            var m = new Dictionary<int, string>();
            foreach (var kv in d)
            {
                int k; string name = Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
                if (int.TryParse(kv.Key.Trim(), out k) && !string.IsNullOrWhiteSpace(name)) m[k] = name.Trim();
            }
            return m.Count == 0 ? null : m;
        }

        void M24Register()
        {
            if (!_m24Cfg || _m24 != null) return;
            try
            {
                if (!SysSettings.Bool("mold24Enabled")) return;
                Mold24Server.EnsureStarted();
                _m24 = Mold24Server.Register(_ip, Code ?? _ip, _m24TempMap, _m24Cols);
            }
            catch (Exception ex) { Log.Warn("MOLD 24i " + (Code ?? _ip) + ": không đăng ký được – " + ex.Message); }
        }

        /// <summary>Nhiệt độ live → Values + Monitors (chỉ ParamCurrent + Sample). MOLD 24i không Alive → không thêm gì.</summary>
        void M24Temps(Reading r)
        {
            try
            {
                if (_m24 == null || !_m24.Alive(SysSettings.Int("mold24AliveSec"))) return;
                foreach (var kv in _m24.GetTemps(SysSettings.Int("mold24AliveSec"))) { r.Values[kv.Key] = kv.Value; _monitors.Add(kv.Key); }
            }
            catch (Exception ex) { Log.Warn("MOLD 24i " + (Code ?? _ip) + ": lỗi đọc nhiệt độ – " + ex.Message); }
        }

        /// <summary>Shot mới: gắn giá trị cột Promoni cùng số shot vào Values (→ Shot.Params). Chưa có thì giữ bộ đếm cũ tối đa mold24WaitMs.</summary>
        void M24Shot(Reading r)
        {
            M24ShotCore(r);
            if (r.ShotCounter.HasValue) _m24Returned = r.ShotCounter.Value;      // ghi nhận giá trị thực trả đi (kể cả khi không giữ)
        }

        void M24ShotCore(Reading r)
        {
            try
            {
                if (_m24 == null) return;
                if (!_m24.Alive(SysSettings.Int("mold24AliveSec"))) { _m24WaitSince = DateTime.MinValue; return; }   // không giữ bộ đếm
                if (!r.ShotCounter.HasValue) return;
                long c = r.ShotCounter.Value;
                if (_m24Returned < 0 || c <= _m24Returned) { _m24WaitSince = DateTime.MinValue; return; }   // lần đọc đầu / không tăng / bộ đếm về thấp hơn
                Dictionary<string, double> vals;
                if (_m24.TryGetShot(c, out vals))
                {
                    foreach (var kv in vals) r.Values[kv.Key] = kv.Value;
                    if (_m24WaitSince != DateTime.MinValue) r.ShotTime = _m24WaitSince;   // Promoni ghi cuối chu kỳ (~8 s sau bộ đếm): giữ giờ shot = lúc thấy bộ đếm tăng
                    _m24WaitSince = DateTime.MinValue;
                    return;
                }
                DateTime now = DateTime.Now;
                if (_m24WaitSince == DateTime.MinValue) _m24WaitSince = now;
                if ((now - _m24WaitSince).TotalMilliseconds < SysSettings.Int("mold24WaitMs")) { r.ShotCounter = _m24Returned; return; }   // giữ đúng giá trị đã trả trước đó
                r.ShotTime = _m24WaitSince;
                _m24WaitSince = DateTime.MinValue;      // quá hạn: thả bộ đếm thật, shot không có giá trị MOLD 24i
                _m24Missed++;
                if ((now - _m24MissLog).TotalMinutes >= 10)
                {
                    Log.Info("MOLD 24i " + (Code ?? _ip) + ": " + _m24Missed + " shot không có dữ liệu Promoni kịp lúc (đã ghi không kèm giá trị MOLD 24i)");
                    _m24Missed = 0; _m24MissLog = now;
                }
            }
            catch (Exception ex) { Log.Warn("MOLD 24i " + (Code ?? _ip) + ": lỗi gắn dữ liệu shot – " + ex.Message); }
        }
    }
}
