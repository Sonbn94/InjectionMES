using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    /// <summary>Modbus TCP client tối giản (FC01, FC02, FC03, FC04, FC05).</summary>
    public class ModbusTcpClient : IDisposable
    {
        readonly TcpClient _tcp = new TcpClient();
        NetworkStream _s;
        ushort _tid;
        readonly byte _unit;
        bool _unitWarned;

        public ModbusTcpClient(string ip, int port, byte unitId, int timeoutMs)
        {
            _unit = unitId;
            var ar = _tcp.BeginConnect(ip, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) { _tcp.Close(); throw new IOException("Modbus: không kết nối được " + ip + ":" + port); }
            try { _tcp.EndConnect(ar); }
            catch { try { _tcp.Close(); } catch { } throw; }          // 03/12/2026: bị từ chối kết nối thì đóng TcpClient (trước đây rò socket)
            _tcp.ReceiveTimeout = timeoutMs; _tcp.SendTimeout = timeoutMs;
            _s = _tcp.GetStream();
        }

        byte[] Request(byte fc, ushort start, ushort count)
        {
            _tid++;
            var req = new byte[] { (byte)(_tid >> 8), (byte)_tid, 0, 0, 0, 6, _unit, fc,
                                   (byte)(start >> 8), (byte)start, (byte)(count >> 8), (byte)count };
            _s.Write(req, 0, req.Length);
            var head = ReadHeader(fc);
            int len = head[8];
            if (((head[4] << 8) | head[5]) != len + 3) { Dispose(); throw new IOException("Modbus: độ dài khung không khớp"); }
            return ReadExact(len);
        }

        /// <summary>Đọc 9 byte đầu (MBAP + FC + byte đầu PDU) và kiểm: Transaction ID, Protocol ID, Unit ID, mã hàm (03/12/2026).
        /// Lệch khung → đóng kết nối, ném lỗi để lần sau nối lại; FC|0x80 → ném "Modbus exception code N".</summary>
        byte[] ReadHeader(byte fc)
        {
            var head = ReadExact(9);
            if (((head[0] << 8) | head[1]) != _tid || head[2] != 0 || head[3] != 0)
            { Dispose(); throw new IOException("Modbus: khung trả lời lệch (TID/Protocol) – nối lại"); }
            if (head[6] != _unit && !_unitWarned) { _unitWarned = true; Log.Warn("Modbus: Unit ID trả lời " + head[6] + " khác " + _unit + " (chỉ cảnh báo, không ngắt kết nối)"); }
            if (head[7] == (fc | 0x80)) throw new IOException("Modbus exception code " + head[8]);
            if (head[7] != fc) { Dispose(); throw new IOException("Modbus: mã hàm trả lời " + head[7] + " khác " + fc + " – nối lại"); }
            return head;
        }

        byte[] ReadExact(int n)
        {
            var b = new byte[n]; int o = 0;
            while (o < n)
            {
                int k = _s.Read(b, o, n - o);
                if (k <= 0) throw new IOException("Modbus: mất kết nối");
                o += k;
            }
            return b;
        }

        public bool[] ReadBits(bool coils, ushort start, ushort count)
        {
            var d = Request(coils ? (byte)1 : (byte)2, start, count);
            var res = new bool[count];
            for (int i = 0; i < count; i++) res[i] = (d[i / 8] >> (i % 8) & 1) != 0;
            return res;
        }

        public ushort[] ReadRegisters(bool holding, ushort start, ushort count)
        {
            var d = Request(holding ? (byte)3 : (byte)4, start, count);
            var res = new ushort[count];
            for (int i = 0; i < count; i++) res[i] = (ushort)(d[2 * i] << 8 | d[2 * i + 1]);
            return res;
        }

        public void WriteCoil(ushort addr, bool on)
        {
            _tid++;
            var req = new byte[] { (byte)(_tid >> 8), (byte)_tid, 0, 0, 0, 6, _unit, 5,
                                   (byte)(addr >> 8), (byte)addr, (byte)(on ? 0xFF : 0x00), 0 };
            _s.Write(req, 0, req.Length);
            ReadHeader(5);
            ReadExact(3); // FC05 echo 12 byte (exception chỉ 9 byte)
        }

        public void Dispose() { try { _tcp.Close(); } catch { } }
    }

    /// <summary>
    /// Máy cũ không có giao thức dữ liệu: lấy tín hiệu tiếp điểm (tự động, kết thúc chu kỳ, lỗi)
    /// đưa vào module I/O Modbus TCP gắn trong tủ máy.
    /// ConfigJson:
    /// { "Port":502, "UnitId":1, "TimeoutMs":2000, "PollIntervalMs":100,
    ///   "ShotSource":"Counter",            // "Counter" = đọc thanh ghi bộ đếm của module; "Edge" = tự đếm sườn lên
    ///   "CounterChannel":-1,                // kênh DI đếm (>=0 và không khai CounterRegister -> CounterRegister = 2*CounterChannel)
    ///   "CounterRegister":0, "CounterHolding":false, "Counter32":true, "CounterLowWordFirst":true,
    ///   "CycleInput":0,                     // DI dùng cho chế độ Edge
    ///   "AutoInput":1, "AlarmInput":2, "RunInput":-1, // -1 = không dùng
    ///   "InjectInput":0, "HoldPressInput":3, "ChargeInput":4, "MoldOpenInput":5, // -1 = không dùng; đo thời gian các pha chu kỳ
    ///   "InputsAreCoils":false, "AutoActiveLow":false, "AlarmActiveLow":false,
    ///   "AlarmHoldSec":0, "AutoHoldSec":0,  // giữ trạng thái thêm N giây để chống đèn nhấp nháy
    ///   "ShotOnlyInAuto":true,              // tùy chọn ghi đè (mặc định theo SysSettings "modbusShotAutoOnly"): chỉ tính shot khi AutoInput đang bật
    ///   "CheckMoxaSetup":false }
    /// Ví dụ Moxa ioLogik E2210:
    /// { "Port":502,"UnitId":1,"TimeoutMs":2000,"PollIntervalMs":100,"ShotSource":"Counter","CounterChannel":0,"CounterHolding":false,"Counter32":true,"CounterLowWordFirst":false,"InjectInput":0,"AutoInput":1,"AlarmInput":2,"HoldPressInput":3,"ChargeInput":4,"MoldOpenInput":5,"AlarmHoldSec":5,"AutoHoldSec":3,"CheckMoxaSetup":true }
    /// Chế độ Edge chỉ chính xác khi chu kỳ đọc nhanh hơn nhiều so với độ dài xung (nên dùng Counter).
    /// </summary>
    public class ModbusIoDriver : IMachineDriver
    {
        const double MaxPhaseSec = 600.0;
        readonly string _ip;
        readonly int _port, _timeout, _cycleIn, _autoIn, _alarmIn, _runIn, _counterCh;
        readonly int _injIn, _holdIn, _chargeIn, _moldOpenIn;
        readonly byte _unit;
        readonly bool _useCounter, _counterHolding, _counter32, _lowFirst, _coils, _autoLow, _alarmLow, _checkMoxa;
        readonly bool? _shotOnlyInAuto;
        readonly double _alarmHoldSec, _autoHoldSec;
        long? _raw16; long _wrap16;                 // bộ đếm 16 bit: giá trị thô lần trước + phần đã quay vòng
        long? _prevCounter;
        readonly ushort _counterReg;
        ModbusTcpClient _c;
        bool? _lastCycleBit;
        DateTime? _alarmSeenAt, _autoSeenAt;

        // 07/12/2026: đo thời gian các pha chu kỳ ép từ tín hiệu DI (dùng Stopwatch monotonic để không bị lệch khi đồng hồ hệ thống nhảy)
        bool? _prevInj, _prevHold, _prevCharge, _prevMoldOpen;
        double? _injStart, _holdStart, _chargeStart, _moldOpenStart, _coolStart, _cycleStart;
        bool _injMeasuredThisPulse;
        double? _lastInjSec, _lastHoldSec, _lastFillHoldSec, _lastChargeSec, _lastCoolSec, _lastMoldOpenSec, _lastCycleSec;
        double? _pendingCycleSec;

        static double MonoSec() { return System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency; }

        void ResetPhaseTrackers()
        {
            _prevInj = _prevHold = _prevCharge = _prevMoldOpen = null;
            _injStart = _holdStart = _chargeStart = _moldOpenStart = _coolStart = _cycleStart = null;
            _injMeasuredThisPulse = false;
            _lastInjSec = _lastHoldSec = _lastFillHoldSec = _lastChargeSec = _lastCoolSec = _lastMoldOpenSec = _lastCycleSec = null;
            _pendingCycleSec = null;
        }

        public bool IsConnected { get { return _c != null; } }

        public ModbusIoDriver(string ip, string configJson)
        {
            _ip = ip;
            var cfg = MiniJson.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson) as Dictionary<string, object>;
            _port = (int)MiniJson.Num(cfg, "Port", 502);
            _unit = (byte)MiniJson.Num(cfg, "UnitId", 1);
            _timeout = (int)MiniJson.Num(cfg, "TimeoutMs", 2000);
            _useCounter = MiniJson.Str(cfg, "ShotSource", "Counter").Equals("Counter", StringComparison.OrdinalIgnoreCase);
            _counterCh = (int)MiniJson.Num(cfg, "CounterChannel", -1);
            int reg = (int)MiniJson.Num(cfg, "CounterRegister", -1);
            _counterReg = (ushort)(reg >= 0 ? reg : _counterCh >= 0 ? 2 * _counterCh : 0);
            _counterHolding = Bool(cfg, "CounterHolding", false);
            _counter32 = Bool(cfg, "Counter32", true);
            _lowFirst = Bool(cfg, "CounterLowWordFirst", true);
            _cycleIn = (int)MiniJson.Num(cfg, "CycleInput", 0);
            _autoIn = (int)MiniJson.Num(cfg, "AutoInput", -1);
            _alarmIn = (int)MiniJson.Num(cfg, "AlarmInput", -1);
            _runIn = (int)MiniJson.Num(cfg, "RunInput", -1);
            _injIn = (int)MiniJson.Num(cfg, "InjectInput", -1);
            _holdIn = (int)MiniJson.Num(cfg, "HoldPressInput", -1);
            _chargeIn = (int)MiniJson.Num(cfg, "ChargeInput", -1);
            _moldOpenIn = (int)MiniJson.Num(cfg, "MoldOpenInput", -1);
            _coils = Bool(cfg, "InputsAreCoils", false);
            _autoLow = Bool(cfg, "AutoActiveLow", false);
            _alarmLow = Bool(cfg, "AlarmActiveLow", false);
            _alarmHoldSec = MiniJson.Num(cfg, "AlarmHoldSec", 0);
            _autoHoldSec = MiniJson.Num(cfg, "AutoHoldSec", 0);
            _checkMoxa = Bool(cfg, "CheckMoxaSetup", false);
            _shotOnlyInAuto = cfg != null && cfg.ContainsKey("ShotOnlyInAuto") ? (bool?)Bool(cfg, "ShotOnlyInAuto", true) : null;
        }

        static bool Bool(Dictionary<string, object> d, string k, bool def)
        {
            string s = MiniJson.Str(d, k, def ? "true" : "false").ToLowerInvariant();
            return s == "true" || s == "1";
        }

        public void Connect()
        {
            Disconnect();
            _c = new ModbusTcpClient(_ip, _port, _unit, _timeout);
            _lastCycleBit = null;
            _alarmSeenAt = null;
            _autoSeenAt = null;
            ResetPhaseTrackers();
            if (_checkMoxa && _counterCh >= 0)
            {
                try
                {
                    ushort mode = _c.ReadRegisters(true, (ushort)(0x0024 + _counterCh), 1)[0];
                    ushort state = _c.ReadRegisters(true, (ushort)(0x004E + _counterCh), 1)[0];
                    if (mode != 1 || state != 1)
                        Log.Warn(_ip + ": kênh DI" + _counterCh + " của Moxa chưa đặt chế độ Counter / chưa Start – vào web module bật Counter + Start + Save on power failure");
                }
                catch (IOException ex) when (ex.Message.StartsWith("Modbus exception"))
                {
                    Log.Warn(_ip + ": không kiểm tra được cấu hình Moxa DI" + _counterCh + ": " + ex.Message);
                }
                catch { Disconnect(); throw; }      // lỗi mạng / timeout: bỏ kết nối (tránh lệch gói), MachineRunner tự kết nối lại
            }
        }

        /// <summary>Mốc bộ đếm cũ (MachineRunner truyền sau khi nạp lại cấu hình): chế độ 16 bit khởi tạo phần đã quay vòng để không mất / lệch shot (03/12/2026).</summary>
        public void SeedCounter(long lastCounter)
        {
            if (_useCounter && !_counter32 && !_raw16.HasValue && lastCounter > 0) _wrap16 = (lastCounter / 65536) * 65536;
        }

        public void Disconnect()
        {
            if (_c != null) { _c.Dispose(); _c = null; }
            ResetPhaseTrackers();
        }

        public void SetOutput(int channel, bool on)
        {
            if (_c == null) throw new InvalidOperationException("Modbus chưa kết nối");
            _c.WriteCoil((ushort)channel, on);
        }

        static double? ValidDur(double sec, double maxSec)
        {
            return sec > 0 && sec <= maxSec ? (double?)Math.Round(sec, 2) : null;
        }

        public Reading Read()
        {
            var r = new Reading();
            bool shotOnlyInAuto = _shotOnlyInAuto ?? SysSettings.Bool("modbusShotAutoOnly");
            try
            {
                int maxIn = Math.Max(
                    Math.Max(Math.Max(_cycleIn, _autoIn), Math.Max(_alarmIn, _runIn)),
                    Math.Max(Math.Max(_injIn, _holdIn), Math.Max(_chargeIn, _moldOpenIn)));
                if (maxIn >= 0)
                {
                    var bits = _c.ReadBits(_coils, 0, (ushort)(maxIn + 1));
                    double tNow = MonoSec();
                    if (_autoIn >= 0)
                    {
                        bool auto = bits[_autoIn] ^ _autoLow;
                        if (auto) _autoSeenAt = DateTime.Now;
                        else if (_autoHoldSec > 0 && _autoSeenAt.HasValue && (DateTime.Now - _autoSeenAt.Value).TotalSeconds <= _autoHoldSec)
                            auto = true;
                        r.AutoMode = auto;
                        r.Values["AutoInput"] = auto ? 1 : 0;
                    }
                    if (_alarmIn >= 0)
                    {
                        bool a = bits[_alarmIn] ^ _alarmLow;
                        if (a) _alarmSeenAt = DateTime.Now;
                        else if (_alarmHoldSec > 0 && _alarmSeenAt.HasValue && (DateTime.Now - _alarmSeenAt.Value).TotalSeconds <= _alarmHoldSec)
                            a = true;
                        r.Alarm = a;
                        if (a) r.AlarmText = "Tín hiệu lỗi (DI" + _alarmIn + ")";
                    }
                    if (_runIn >= 0) r.Values["RunInput"] = bits[_runIn] ? 1 : 0;
                    if (!_useCounter && _cycleIn >= 0)
                    {
                        bool b = bits[_cycleIn];
                        if (_lastCycleBit == false && b && !(shotOnlyInAuto && r.AutoMode == false))
                            r.ExtraShots = 1;      // sườn lên = 1 shot (bỏ qua nếu chạy tay khi bật lọc Auto)
                        _lastCycleBit = b;
                    }

                    // 07/12/2026: đo thời gian các pha chu kỳ từ DI (chỉ tính khi máy đang Auto hoặc không khai AutoInput)
                    bool hasPhaseTags = _injIn >= 0 || _holdIn >= 0 || _chargeIn >= 0 || _moldOpenIn >= 0;
                    if (hasPhaseTags)
                    {
                        if (r.AutoMode == false)
                        {
                            ResetPhaseTrackers();
                        }
                        else
                        {
                            bool injOn = _injIn >= 0 && bits[_injIn];
                            bool holdOn = _holdIn >= 0 && bits[_holdIn];
                            bool chargeOn = _chargeIn >= 0 && bits[_chargeIn];
                            bool openOn = _moldOpenIn >= 0 && bits[_moldOpenIn];

                            // 1) Inject ACT (DI0): sườn lên bắt đầu chu kỳ phun; nếu Hold Press bật trong lúc Inject còn bật -> tách InjTime thuần
                            if (_injIn >= 0)
                            {
                                if (_prevInj == false && injOn)
                                {
                                    if (_cycleStart.HasValue)
                                    {
                                        var cyc = ValidDur(tNow - _cycleStart.Value, 3600.0);
                                        if (cyc.HasValue)
                                        {
                                            _lastCycleSec = cyc;
                                            _pendingCycleSec = cyc;
                                        }
                                    }
                                    _cycleStart = tNow;
                                    _injStart = tNow;
                                    _injMeasuredThisPulse = false;
                                }
                                else if (_prevInj == true && !injOn)
                                {
                                    if (_injStart.HasValue)
                                    {
                                        double dur = tNow - _injStart.Value;
                                        if (!_injMeasuredThisPulse)
                                        {
                                            var v = ValidDur(dur, MaxPhaseSec);
                                            if (v.HasValue) _lastInjSec = v;
                                            _injMeasuredThisPulse = true;
                                        }
                                        var fh = ValidDur(dur, MaxPhaseSec);
                                        if (fh.HasValue) _lastFillHoldSec = fh;
                                        if (_holdIn < 0) _coolStart = tNow;
                                    }
                                    _injStart = null;
                                }
                                _prevInj = injOn;
                            }

                            // 2) Hold Press ACT (DI3): thời gian nén / giữ áp; sườn lên cắt thời gian phun thuần nếu DI0 vẫn đang bật
                            if (_holdIn >= 0)
                            {
                                if (_prevHold == false && holdOn)
                                {
                                    _holdStart = tNow;
                                    if (_injStart.HasValue && !_injMeasuredThisPulse)
                                    {
                                        var v = ValidDur(tNow - _injStart.Value, MaxPhaseSec);
                                        if (v.HasValue) _lastInjSec = v;
                                        _injMeasuredThisPulse = true;
                                    }
                                }
                                else if (_prevHold == true && !holdOn)
                                {
                                    if (_holdStart.HasValue)
                                    {
                                        var v = ValidDur(tNow - _holdStart.Value, MaxPhaseSec);
                                        if (v.HasValue) _lastHoldSec = v;
                                        if (_injStart.HasValue)
                                        {
                                            var fh = ValidDur(tNow - _injStart.Value, MaxPhaseSec);
                                            if (fh.HasValue) _lastFillHoldSec = fh;
                                        }
                                    }
                                    _holdStart = null;
                                    _coolStart = tNow;      // hết giữ áp → bắt đầu làm nguội
                                }
                                _prevHold = holdOn;
                            }

                            // 3) Charge ACT (DI4): thời gian lấy nhựa / định lượng
                            if (_chargeIn >= 0)
                            {
                                if (_prevCharge == false && chargeOn) _chargeStart = tNow;
                                else if (_prevCharge == true && !chargeOn)
                                {
                                    if (_chargeStart.HasValue)
                                    {
                                        var v = ValidDur(tNow - _chargeStart.Value, MaxPhaseSec);
                                        if (v.HasValue) _lastChargeSec = v;
                                    }
                                    _chargeStart = null;
                                }
                                _prevCharge = chargeOn;
                            }

                            // 4) Mold Open ACT (DI5): thời gian mở khuôn; sườn lên chốt thời gian làm nguội
                            if (_moldOpenIn >= 0)
                            {
                                if (_prevMoldOpen == false && openOn)
                                {
                                    _moldOpenStart = tNow;
                                    if (_coolStart.HasValue)
                                    {
                                        var cool = ValidDur(tNow - _coolStart.Value, MaxPhaseSec);
                                        if (cool.HasValue) _lastCoolSec = cool;
                                        _coolStart = null;
                                    }
                                }
                                else if (_prevMoldOpen == true && !openOn)
                                {
                                    if (_moldOpenStart.HasValue)
                                    {
                                        var v = ValidDur(tNow - _moldOpenStart.Value, MaxPhaseSec);
                                        if (v.HasValue) _lastMoldOpenSec = v;
                                    }
                                    _moldOpenStart = null;
                                }
                                _prevMoldOpen = openOn;
                            }

                            if (_lastInjSec.HasValue) r.Values["InjTime_s"] = _lastInjSec.Value;
                            if (_lastHoldSec.HasValue) r.Values["HoldTime_s"] = _lastHoldSec.Value;
                            if (_lastFillHoldSec.HasValue) r.Values["FillHoldTime_s"] = _lastFillHoldSec.Value;
                            if (_lastChargeSec.HasValue) r.Values["ChargeTime_s"] = _lastChargeSec.Value;
                            if (_lastCoolSec.HasValue) r.Values["CoolTime"] = _lastCoolSec.Value;
                            if (_lastMoldOpenSec.HasValue) r.Values["MoldOpenTime_s"] = _lastMoldOpenSec.Value;
                            if (_lastCycleSec.HasValue) r.Values["CycleTime_s"] = _lastCycleSec.Value;
                        }
                    }
                }
                if (_useCounter)
                {
                    var regs = _c.ReadRegisters(_counterHolding, _counterReg, (ushort)(_counter32 ? 2 : 1));
                    long n = !_counter32 ? regs[0]
                           : _lowFirst ? ((long)regs[1] << 16) | regs[0]
                                       : ((long)regs[0] << 16) | regs[1];
                    if (!_counter32)
                    {
                        // 24/11/2026: bộ đếm 16 bit quay vòng 65535 → 0: cộng dồn để không mất shot (giảm mạnh = quay vòng, giảm ít = đặt lại)
                        if (_raw16.HasValue && n < _raw16.Value && _raw16.Value - n > 32768) _wrap16 += 65536;
                        _raw16 = n; n += _wrap16;
                    }
                    r.ShotCounter = n;
                    if (shotOnlyInAuto && r.AutoMode == false) r.IgnoreShots = true;
                }
                bool hasShot = !r.IgnoreShots && (r.ExtraShots > 0 || (r.ShotCounter.HasValue && _prevCounter.HasValue && (r.ShotCounter.Value > _prevCounter.Value || (r.ShotCounter.Value > 0 && r.ShotCounter.Value <= 5 && r.ShotCounter.Value < _prevCounter.Value))));
                if (hasShot && !r.CycleTimeSec.HasValue && _pendingCycleSec.HasValue)
                {
                    r.CycleTimeSec = _pendingCycleSec;
                    _pendingCycleSec = null;
                }
                if (r.ShotCounter.HasValue) _prevCounter = r.ShotCounter.Value;
            }
            catch (Exception)
            {
                Disconnect();
                throw;
            }
            return r;
        }

        public void Dispose() { Disconnect(); }
    }
}
