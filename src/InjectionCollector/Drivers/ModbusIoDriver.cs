using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    /// <summary>Modbus TCP client tối giản (FC01, FC02, FC03, FC04).</summary>
    public class ModbusTcpClient : IDisposable
    {
        readonly TcpClient _tcp = new TcpClient();
        NetworkStream _s;
        ushort _tid;
        readonly byte _unit;

        public ModbusTcpClient(string ip, int port, byte unitId, int timeoutMs)
        {
            _unit = unitId;
            var ar = _tcp.BeginConnect(ip, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) { _tcp.Close(); throw new IOException("Modbus: không kết nối được " + ip + ":" + port); }
            _tcp.EndConnect(ar);
            _tcp.ReceiveTimeout = timeoutMs; _tcp.SendTimeout = timeoutMs;
            _s = _tcp.GetStream();
        }

        byte[] Request(byte fc, ushort start, ushort count)
        {
            _tid++;
            var req = new byte[] { (byte)(_tid >> 8), (byte)_tid, 0, 0, 0, 6, _unit, fc,
                                   (byte)(start >> 8), (byte)start, (byte)(count >> 8), (byte)count };
            _s.Write(req, 0, req.Length);
            var head = ReadExact(9);
            if ((head[7] & 0x80) != 0) throw new IOException("Modbus exception code " + head[8]);
            int len = head[8];
            return ReadExact(len);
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

        public void Dispose() { try { _tcp.Close(); } catch { } }
    }

    /// <summary>
    /// Máy cũ không có giao thức dữ liệu: lấy tín hiệu tiếp điểm (tự động, kết thúc chu kỳ, lỗi)
    /// đưa vào module I/O Modbus TCP gắn trong tủ máy.
    /// ConfigJson:
    /// { "Port":502, "UnitId":1, "TimeoutMs":2000,
    ///   "ShotSource":"Counter",            // "Counter" = đọc thanh ghi bộ đếm của module; "Edge" = tự đếm sườn lên
    ///   "CounterRegister":0, "CounterHolding":false, "Counter32":true, "CounterLowWordFirst":true,
    ///   "CycleInput":0,                     // DI dùng cho chế độ Edge
    ///   "AutoInput":1, "AlarmInput":2,      // -1 = không dùng
    ///   "InputsAreCoils":false, "AlarmActiveLow":false }
    /// Chế độ Edge chỉ chính xác khi chu kỳ đọc nhanh hơn nhiều so với độ dài xung (nên dùng Counter).
    /// </summary>
    public class ModbusIoDriver : IMachineDriver
    {
        readonly string _ip;
        readonly int _port, _timeout, _cycleIn, _autoIn, _alarmIn;
        readonly byte _unit;
        readonly bool _useCounter, _counterHolding, _counter32, _lowFirst, _coils, _alarmLow;
        long? _raw16; long _wrap16;                 // bộ đếm 16 bit: giá trị thô lần trước + phần đã quay vòng
        readonly ushort _counterReg;
        ModbusTcpClient _c;
        bool? _lastCycleBit;

        public bool IsConnected { get { return _c != null; } }

        public ModbusIoDriver(string ip, string configJson)
        {
            _ip = ip;
            var cfg = MiniJson.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson) as Dictionary<string, object>;
            _port = (int)MiniJson.Num(cfg, "Port", 502);
            _unit = (byte)MiniJson.Num(cfg, "UnitId", 1);
            _timeout = (int)MiniJson.Num(cfg, "TimeoutMs", 2000);
            _useCounter = MiniJson.Str(cfg, "ShotSource", "Counter").Equals("Counter", StringComparison.OrdinalIgnoreCase);
            _counterReg = (ushort)MiniJson.Num(cfg, "CounterRegister", 0);
            _counterHolding = Bool(cfg, "CounterHolding", false);
            _counter32 = Bool(cfg, "Counter32", true);
            _lowFirst = Bool(cfg, "CounterLowWordFirst", true);
            _cycleIn = (int)MiniJson.Num(cfg, "CycleInput", 0);
            _autoIn = (int)MiniJson.Num(cfg, "AutoInput", -1);
            _alarmIn = (int)MiniJson.Num(cfg, "AlarmInput", -1);
            _coils = Bool(cfg, "InputsAreCoils", false);
            _alarmLow = Bool(cfg, "AlarmActiveLow", false);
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
        }

        public void Disconnect()
        {
            if (_c != null) { _c.Dispose(); _c = null; }
        }

        public Reading Read()
        {
            var r = new Reading();
            try
            {
                int maxIn = Math.Max(_cycleIn, Math.Max(_autoIn, _alarmIn));
                if (maxIn >= 0)
                {
                    var bits = _c.ReadBits(_coils, 0, (ushort)(maxIn + 1));
                    if (_autoIn >= 0) { r.AutoMode = bits[_autoIn]; r.Values["AutoInput"] = bits[_autoIn] ? 1 : 0; }
                    if (_alarmIn >= 0)
                    {
                        bool a = bits[_alarmIn] ^ _alarmLow;
                        r.Alarm = a; if (a) r.AlarmText = "Tín hiệu lỗi (DI" + _alarmIn + ")";
                    }
                    if (!_useCounter && _cycleIn >= 0)
                    {
                        bool b = bits[_cycleIn];
                        if (_lastCycleBit == false && b) r.ExtraShots = 1;      // sườn lên = 1 shot
                        _lastCycleBit = b;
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
                }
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
