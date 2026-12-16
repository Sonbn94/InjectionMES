using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using InjectionCollector.Core;
using InjectionCollector.Drivers;

namespace InjectionCollector
{
    /// <summary>
    /// Một luồng riêng cho một máy: kết nối, đọc định kỳ, phát hiện shot, xác định trạng thái, đẩy dữ liệu vào Db.
    ///
    /// Quy tắc trạng thái:
    ///   Mất kết nối : không đọc được máy
    ///   Lỗi         : máy báo alarm / emergency (hoặc tín hiệu lỗi)
    ///   Dừng        : có kết nối, không lỗi, nhưng chế độ tay hoặc không ra shot trong "cửa sổ chạy"
    ///   Chạy        : có shot mới trong cửa sổ chạy = max(2 × chu kỳ chuẩn, 30 s) (120 s nếu chưa khai báo khuôn)
    /// </summary>
    public class MachineRunner
    {
        // Các ngưỡng dưới đây sửa ở web: Hệ thống → Cài đặt hệ thống → Thu thập dữ liệu máy (26/11/2026), có hiệu lực trong ~1 phút
        static int MaxShotJump { get { return SysSettings.Int("maxShotJump"); } }   // bộ đếm nhảy quá số này => coi là đặt lại, không tính shot
        const int LiveWriteEverySec = 5;
        const int ParamCurrentEverySec = 30;

        public readonly MachineInfo Info;
        readonly Db _db;
        Thread _thread;
        volatile bool _stop;

        IMachineDriver _driver;
        long? _lastCounter;
        DateTime? _lastCounterAt;                  // lúc đọc được bộ đếm lần cuối (để bù shot sau khi mất kết nối)
        DateTime? _lastShot;
        bool _handedOver;                          // nhận trạng thái từ bộ đọc cũ (đổi cấu hình máy) – không đọc lại MachineLive
        volatile bool _writeOfflineOnStop;         // dịch vụ dừng: ghi "Mất kết nối" để khoảng dịch vụ tắt không bị tính là Chạy
        MachineStatus _status = MachineStatus.Offline;
        DateTime _since = DateTime.Now;
        bool _statusKnown;
        double? _stdCycle;
        DateTime _stdLoaded = DateTime.MinValue;
        DateTime _lastLive = DateTime.MinValue;
        string _lastError, _alarmText, _paramsJson;
        double? _lastCycle;
        DateTime _lastIgnoreShotLog = DateTime.MinValue;
        // 26/11/2026: tự nhận biết máy mở cửa lấy hàng bằng tay (FANUC báo EMERGENCY khi cửa mở): lúc ra các shot có EMERGENCY xen giữa
        readonly Queue<DateTime> _emgShots = new Queue<DateTime>();
        bool _emgSinceShot;
        DateTime _emgLastAt = DateTime.MinValue;   // lần cuối thấy EMERGENCY một mình (03/12/2026: _emgSinceShot hết hạn)
        DateTime? _doorSince;                      // lúc cửa bắt đầu mở (EMERGENCY bật) – máy mở cửa lấy hàng
        static double DoorNoStdSec { get { return SysSettings.Num("doorNoStdSec"); } }   // khuôn chưa khai báo chu kỳ chuẩn: cửa mở tối đa (mặc định 60 s) vẫn tính Chạy
        static int DoorLikeMin { get { return SysSettings.Int("doorLikeCount"); } }       // >= N lần "EMERGENCY rồi lại ra shot" trong doorLikeHours giờ → máy mở cửa lấy hàng

        // thống kê truyền thông theo phút (ghi vào dbo.CommStat): số lần đọc / lỗi, độ trễ đọc, kết nối (24/11/2026)
        DateTime _cMin = DateTime.MinValue;
        int _cPolls, _cFails, _cRdSum, _cRdMax, _cConnT, _cConnF, _cConnSum;
        void CommAdd(int polls, int fails, int rdMs, int connT, int connF, int connMs)
        {
            try
            {
                var now = DateTime.Now; var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
                if (_cMin != DateTime.MinValue && minute != _cMin) CommFlush();
                if (_cMin == DateTime.MinValue) _cMin = minute;
                _cPolls += polls; _cFails += fails; _cRdSum += rdMs; if (polls > 0 && rdMs > _cRdMax) _cRdMax = rdMs;
                _cConnT += connT; _cConnF += connF; _cConnSum += connMs;
            }
            catch { }
        }
        void CommFlush()
        {
            if (_cMin == DateTime.MinValue) return;
            try
            {
                _db.EnqueueComm(Info.MachineId, _cMin, _cPolls, _cFails, _cPolls > 0 ? _cRdSum / _cPolls : (int?)null, _cPolls > 0 ? _cRdMax : (int?)null, _cConnT, _cConnF, _cConnT > 0 ? _cConnSum / _cConnT : (int?)null);
            }
            catch { }
            _cMin = DateTime.MinValue; _cPolls = _cFails = _cRdSum = _cRdMax = _cConnT = _cConnF = _cConnSum = 0;
        }

        // thông số cài đặt, mẫu định kỳ, cảnh báo
        Dictionary<string, double> _setLast = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, double> _setPending = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, AlarmItem> _activeAlarms = new Dictionary<string, AlarmItem>();
        DateTime _lastParamCurrent = DateTime.MinValue, _lastSample = DateTime.MinValue;
        int _sampleSec = 60;

        public MachineRunner(MachineInfo info, Db db) { Info = info; _db = db; }

        public void Start()
        {
            _stop = false;
            _thread = new Thread(Loop) { IsBackground = true, Name = "M-" + Info.Code };
            _thread.Start();
        }

        public void RequestStop(bool serviceStopping = false) { _writeOfflineOnStop = serviceStopping; _stop = true; }
        public void Join(int ms) { if (_thread != null) _thread.Join(ms); }
        public bool IsAlive { get { return _thread != null && _thread.IsAlive; } }

        /// <summary>Bộ đọc mới thay bộ đọc cũ của cùng máy (đổi cấu hình): lấy bộ đếm / shot cuối / trạng thái trong bộ nhớ,
        /// không đọc MachineLive (có thể chưa kịp ghi vì còn trong hàng đợi → đếm trùng shot). 24/11/2026.</summary>
        public void TakeOver(MachineRunner old)
        {
            if (old == null || !old._statusKnown) return;
            _lastCounter = old._lastCounter; _lastCounterAt = old._lastCounterAt; _lastShot = old._lastShot;
            _status = old._status; _since = old._since; _statusKnown = true; _lastCycle = old._lastCycle;
            // 03/12/2026: chép thêm trạng thái nhận biết mở cửa / thông số / cảnh báo đang mở (trước đây mất → báo Alarm nhầm, ParamsJson = NULL tới shot kế)
            foreach (var t in old._emgShots) _emgShots.Enqueue(t);
            _emgSinceShot = old._emgSinceShot; _emgLastAt = old._emgLastAt; _doorSince = old._doorSince;
            _paramsJson = old._paramsJson; _alarmText = old._alarmText;
            _setLast = new Dictionary<string, double>(old._setLast, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in old._activeAlarms) _activeAlarms[kv.Key] = kv.Value;      // cảnh báo còn mở: không ghi "bắt đầu" lần nữa
            _handedOver = true;
        }

        IMachineDriver CreateDriver()
        {
            switch ((Info.Protocol ?? "").ToLowerInvariant())
            {
                case "focas": return new FocasDriver(Info.IpAddress, Info.ConfigJson) { Code = Info.Code };
                case "euromap63": return new Em63Driver(Info.ConfigJson);
                case "modbusio": return new ModbusIoDriver(Info.IpAddress, Info.ConfigJson);
                case "sumitomoiii": return new SumitomoDriver(Info.Code, Info.IpAddress, Info.ConfigJson);   // 26/11/2026
                default: throw new NotSupportedException("Giao thức không hỗ trợ: " + Info.Protocol);
            }
        }

        void Sleep(int ms)
        {
            DateTime until = DateTime.Now.AddMilliseconds(ms);
            while (!_stop && DateTime.Now < until) Thread.Sleep(Math.Min(200, Math.Max(1, (int)(until - DateTime.Now).TotalMilliseconds)));
        }

        void Loop()
        {
            Log.Info(Info.Code + ": bắt đầu (" + Info.Protocol + " " + Info.IpAddress + ")");
            if (!_handedOver)
            try
            {
                long? c; DateTime? ls; byte? st; DateTime? since, lastUpdate;
                _db.LoadLive(Info.MachineId, out c, out ls, out st, out since, out lastUpdate);
                _lastCounter = c; _lastShot = ls; _lastCounterAt = c.HasValue ? lastUpdate : null;
                if (st.HasValue) { _status = (MachineStatus)st.Value; _since = since ?? DateTime.Now; _statusKnown = true; }
                // Dịch vụ đã dừng một lúc (tắt server, cập nhật...): khoảng đó không biết máy làm gì,
                // ghi là "Mất kết nối" từ lần cập nhật cuối để không bị tính nhầm là Chạy khi tính OEE.
                if (_statusKnown && _status != MachineStatus.Offline && lastUpdate.HasValue
                    && (DateTime.Now - lastUpdate.Value).TotalSeconds > SysSettings.Int("offlineOnStopSec"))
                {
                    _status = MachineStatus.Offline; _since = lastUpdate.Value;
                    _db.EnqueueStatus(Info.MachineId, _since, MachineStatus.Offline, null);
                    Log.Info(Info.Code + ": dịch vụ không chạy từ " + _since.ToString("dd/MM HH:mm:ss") + " – ghi khoảng này là Mất kết nối");
                }
            }
            catch (Exception ex) { Log.Warn(Info.Code + ": không đọc được MachineLive – " + ex.Message, Info.MachineId); }
            if (!_handedOver || _setLast.Count == 0)                                  // 03/12/2026: đã nhận _setLast từ bộ đọc cũ thì không nạp lại từ DB (có thể chưa kịp ghi)
                try { _setLast = _db.LoadSetpoints(Info.MachineId); }
                catch (Exception ex) { Log.Warn(Info.Code + ": không nạp được thông số cài đặt – " + ex.Message, Info.MachineId); }
            if (!_handedOver) _db.EnqueueAlarmEnd(Info.MachineId, DateTime.Now, null, null);      // đóng cảnh báo còn mở từ lần chạy trước (03/12/2026: nạp lại cấu hình thì không cắt đôi cảnh báo đang mở)
            try
            {
                var cfg = MiniJson.Parse(string.IsNullOrWhiteSpace(Info.ConfigJson) ? "{}" : Info.ConfigJson) as Dictionary<string, object>;
                _sampleSec = (int)MiniJson.Num(cfg, "SampleIntervalSec", 60);
            }
            catch (Exception ex) { Log.Warn(Info.Code + ": lỗi đọc SampleIntervalSec từ ConfigJson – " + ex.Message, Info.MachineId); }

            try { _driver = CreateDriver(); }
            catch (Exception ex)
            {
                Log.Error(Info.Code + ": cấu hình sai – " + ex.Message, Info.MachineId);
                SetStatus(MachineStatus.Offline, null, "Cấu hình sai: " + ex.Message);
                return;
            }
            var em = _driver as Em63Driver;
            if (em != null) em.StopCheck = () => _stop;                                        // 03/12/2026: ExecuteJob thoát sớm khi dịch vụ dừng
            var mbd = _driver as ModbusIoDriver;
            if (mbd != null && _lastCounter.HasValue) mbd.SeedCounter(_lastCounter.Value);    // 03/12/2026: bộ đếm 16 bit không mất phần quay vòng khi nạp lại cấu hình
            var fd = _driver as FocasDriver;
            if (fd != null)
                Log.Info(Info.Code + ": trục vít " + (fd.ScrewDiameter > 0 ? "D" + fd.ScrewDiameter : "chưa khai báo (không bù)")
                    + (fd.PressFactor != 1 ? " (chuẩn D" + fd.PressRefDiameter + ") => " + fd.PressTagCount + " tag áp suất x" + fd.PressFactor.ToString("0.0000") : ""));

            int failCount = 0;
            while (!_stop)
            {
                if (_cMin != DateTime.MinValue && (DateTime.Now - _cMin).TotalSeconds >= 70) CommFlush();       // phút cuối của chuỗi lỗi / dừng
                if (!_driver.IsConnected)
                {
                    var swc = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        _driver.Connect();
                        CommAdd(0, 0, 0, 1, 0, (int)swc.ElapsedMilliseconds);
                        Log.Info(Info.Code + ": đã kết nối");
                        _lastError = null;
                        failCount = 0;
                    }
                    catch (DllNotFoundException)
                    {
                        Error("Thiếu Fwlib32.dll / fwlibe1.dll cạnh InjectionCollector.exe");
                        Sleep(60000); continue;
                    }
                    catch (Exception ex)
                    {
                        CommAdd(0, 0, 0, 1, 1, (int)swc.ElapsedMilliseconds);
                        Error("Kết nối thất bại: " + ex.Message);
                        // Sumitomo: máy tự kết nối tới máy chủ (mỗi 5 s) – chỉ kiểm tra lại, không cần giãn thời gian chờ
                        Sleep(_driver is SumitomoDriver ? 5000 : Math.Min(60000, 10000 * Math.Min(++failCount, 6)));
                        continue;
                    }
                }

                var swr = System.Diagnostics.Stopwatch.StartNew(); Reading rd = null;
                try
                {
                    rd = _driver.Read();
                    CommAdd(1, 0, (int)swr.ElapsedMilliseconds, 0, 0, 0);
                    Process(rd);
                }
                catch (Exception ex)
                {
                    if (rd == null) CommAdd(1, 1, (int)swr.ElapsedMilliseconds, 0, 0, 0);
                    Error("Lỗi đọc: " + ex.Message);
                    try { _driver.Disconnect(); } catch { }
                    Sleep(5000);
                    continue;
                }
                int minPoll = string.Equals(Info.Protocol, "ModbusIO", StringComparison.OrdinalIgnoreCase) ? 50 : 200;
                Sleep(rd != null && rd.MorePending ? 50 : Math.Max(minPoll, Info.PollIntervalMs));      // 07/12/2026: sàn 50 ms chỉ cho ModbusIO đo pha chu kỳ; giao thức khác giữ 200 ms
            }

            try { _driver.Dispose(); } catch { }
            try { CommFlush(); } catch { }      // 03/12/2026: không mất CommStat phút cuối khi dừng
            if (_writeOfflineOnStop && _statusKnown && _status != MachineStatus.Offline)
            {
                // dịch vụ dừng (cập nhật, tắt máy chủ): ghi Mất kết nối ngay, không để trạng thái cũ kéo dài tới lúc chạy lại (24/11/2026)
                _status = MachineStatus.Offline; _since = DateTime.Now;
                _db.EnqueueStatus(Info.MachineId, _since, MachineStatus.Offline, null);
                WriteLive("Dịch vụ thu thập dừng");
            }
            Log.Info(Info.Code + ": dừng");
        }

        void Error(string msg)
        {
            if (msg != _lastError) Log.Warn(Info.Code + ": " + msg, Info.MachineId);
            _lastError = msg;
            if (_activeAlarms.Count > 0)
            {
                _db.EnqueueAlarmEnd(Info.MachineId, DateTime.Now, null, null);
                _activeAlarms.Clear();
            }
            SetStatus(MachineStatus.Offline, null, msg);
        }

        void Process(Reading r)
        {
            DateTime now = DateTime.Now;
            bool wroteShot = false, counterMoved = false;

            // ---- chu kỳ chuẩn của khuôn hiện tại (làm mới mỗi phút; nạp trước bộ đếm để giới hạn bù shot đúng)
            if ((now - _stdLoaded).TotalSeconds > 60)
            {
                try { _stdCycle = _db.LoadStdCycle(Info.MachineId); }
                catch (Exception ex) { Log.Warn(Info.Code + ": không nạp được chu kỳ chuẩn – " + ex.Message, Info.MachineId); }
                _stdLoaded = now;
            }

            // EMERGENCY một mình (cờ emergency của FANUC, không kèm alarm thật)
            bool emgOnly = r.Alarm == true && r.AlarmText == "EMERGENCY" && (r.Alarms == null || r.Alarms.All(a => a.Message == "EMERGENCY"));

            // ---- bộ đếm shot
            long? counter = r.ShotCounter;
            if (r.ExtraShots > 0) counter = (_lastCounter ?? 0) + r.ExtraShots;      // máy mới (_lastCounter = null): shot đầu vẫn tính = ExtraShots (03/12/2026)
            else if (!counter.HasValue) counter = _lastCounter;

            if (counter.HasValue)
            {
                int shots = 0; bool recovered = false;
                if (r.IgnoreShots)
                {
                    if (_lastCounter.HasValue && counter.Value != _lastCounter.Value)
                    {
                        counterMoved = true;
                        if ((now - _lastIgnoreShotLog).TotalMinutes >= 10)
                        {
                            _lastIgnoreShotLog = now;
                            Log.Info(Info.Code + ": bỏ qua bộ đếm khi không ở chế độ Auto (" + _lastCounter + " → " + counter + ")");
                        }
                    }
                }
                else if (_lastCounter.HasValue)
                {
                    long d = counter.Value - _lastCounter.Value;
                    if (d > 0 && d <= MaxShotJump) { shots = (int)d; recovered = d > 1 && _lastCounterAt.HasValue && (now - _lastCounterAt.Value).TotalSeconds > 60; }
                    else if (d > MaxShotJump && d <= MaxRecoverShots(now))
                    {
                        // 24/11/2026: mất kết nối / dịch vụ tắt lâu, máy vẫn chạy – bước nhảy phù hợp với thời gian gián đoạn và chu kỳ thì BÙ
                        // (trước đây > 500 shot bị bỏ hẳn, vd. 3 giờ × 20 s = 540 shot mất khỏi sản lượng và số shot khuôn)
                        shots = (int)d; recovered = true;
                    }
                    else if (d < 0 && counter.Value >= 0 && counter.Value <= 5) shots = (int)counter.Value;   // 03/12/2026: về đúng 0 → 0 shot, không báo Warn giả   // máy vừa đặt lại bộ đếm
                    else if (d != 0) Log.Warn(Info.Code + ": bộ đếm shot đổi từ " + _lastCounter + " thành " + counter + " – lấy làm mốc mới", Info.MachineId);
                    if (recovered)
                        Log.Warn(Info.Code + ": bù " + d + " shot máy chạy trong lúc gián đoạn từ " + _lastCounterAt.Value.ToString("dd/MM HH:mm:ss") + " (bộ đếm " + _lastCounter + " → " + counter + ")", Info.MachineId);
                }
                else if (r.ExtraShots > 0) shots = r.ExtraShots;               // 03/12/2026: máy mới chưa có mốc bộ đếm – xung đầu tiên vẫn là shot
                _lastCounter = counter; _lastCounterAt = now;

                if (shots > 0)
                {
                    double? cycle = recovered ? null : r.CycleTimeSec;           // dòng bù nhiều shot: không gán chu kỳ của shot cuối cho cả dòng
                    // driver báo thời điểm shot thật (Sumitomo: shot nhận trước, ghi sau) – không lùi trước shot cũ, không vượt hiện tại
                    DateTime ts = r.ShotTime.HasValue && r.ShotTime.Value <= now && (!_lastShot.HasValue || r.ShotTime.Value > _lastShot.Value) ? r.ShotTime.Value : now;
                    if (!cycle.HasValue && !recovered && shots == 1 && _lastShot.HasValue)
                    {
                        double s = (ts - _lastShot.Value).TotalSeconds;
                        if (s > 0 && s < 3600) cycle = Math.Round(s, 2);
                    }
                    _lastCycle = cycle ?? _lastCycle;
                    var perShot = r.Values.Where(kv => !IsSet(r, kv.Key) && !IsMon(r, kv.Key)).ToList();
                    _paramsJson = perShot.Count > 0 ? JsonOut.Object(perShot) : null;
                    _db.EnqueueShot(Info.MachineId, ts, counter, shots, cycle, _paramsJson);
                    _lastShot = ts;
                    // shot này ra sau 1 lần EMERGENCY (mở cửa lấy hàng) – 03/12/2026: chỉ tính khi shot ra trong max(600 s, 10 × chu kỳ chuẩn) kể từ lần EMERGENCY cuối
                    if (_emgSinceShot && (now - _emgLastAt).TotalSeconds <= Math.Max(600, 10 * (_stdCycle ?? 0))) _emgShots.Enqueue(now);
                    _emgSinceShot = false;
                    wroteShot = true;
                }
            }

            double window = _stdCycle.HasValue ? Math.Max(SysSettings.Num("runWindowFactor") * _stdCycle.Value, SysSettings.Num("runWindowMinSec")) : SysSettings.Num("runWindowNoStdSec");

            // 26/11/2026: FANUC báo cờ EMERGENCY (cnc_statinfo.emergency, KHÔNG kèm alarm thật) mỗi lần mở cửa an toàn lấy hàng bằng tay
            // (A-11; A-02: 1 874 lần / 24 h mà vẫn ra shot). Trước đây tính là Lỗi → giờ chạy, OEE thấp sai, lần dừng sinh sự kiện mới liên tục.
            //  - Máy TỰ NHẬN BIẾT là máy mở cửa lấy hàng: >= 5 lần "EMERGENCY rồi lại ra shot" trong 2 giờ (không cần cấu hình từng máy).
            //    Máy đó: cửa mở <= 1 chu kỳ chuẩn (60 s nếu khuôn chưa có chu kỳ chuẩn) → vẫn Chạy (lấy hàng bình thường);
            //    cửa mở lâu hơn → CẢ LẦN mở cửa tính Dừng, ghi "MỞ CỬA" (tính từ lúc mở cửa) – anh Sơn chốt 26/11/2026.
            //  - Máy chưa nhận biết: còn ra shot trong cửa sổ chạy → Chạy; hết shot mà EMERGENCY → Lỗi như cũ.
            if (emgOnly || r.DoorOpen) { if (emgOnly) { _emgSinceShot = true; _emgLastAt = now; } if (!_doorSince.HasValue) _doorSince = now; } else _doorSince = null;
            double doorHours = SysSettings.Num("doorLikeHours");
            while (_emgShots.Count > 0 && (now - _emgShots.Peek()).TotalHours > doorHours) _emgShots.Dequeue();
            bool doorLike = _emgShots.Count >= DoorLikeMin, producing = _lastShot.HasValue && (now - _lastShot.Value).TotalSeconds <= window;
            bool doorIdle = false, doorRun = false;
            if (r.DoorOpen)
            {
                // 14/12/2026: PLC xác nhận cửa an toàn đang mở (FANUC X8.4=1 & X8.0=1) – không phải Emergency thật
                double lim = _stdCycle.HasValue ? SysSettings.Num("doorMaxCycles") * _stdCycle.Value : DoorNoStdSec;
                if (_statusKnown && _status == MachineStatus.Running && (now - _doorSince.Value).TotalSeconds <= lim)
                    doorRun = true;                                                       // đang chạy mở cửa lấy hàng ≤ ngưỡng → giữ Chạy
                else
                    doorIdle = true;                                                      // mở lâu hoặc máy đang dừng → Dừng "MỞ CỬA"
            }
            else if (emgOnly && doorLike)
            {
                r.Alarm = false; r.AlarmText = null; r.Alarms = null;                     // mở cửa – không phải lỗi, không ghi Cảnh báo máy
                double lim = _stdCycle.HasValue ? SysSettings.Num("doorMaxCycles") * _stdCycle.Value : DoorNoStdSec;
                if ((now - _doorSince.Value).TotalSeconds > lim) doorIdle = true;        // mở quá 1 chu kỳ → Dừng cả lần mở cửa
                else doorRun = _statusKnown && _status == MachineStatus.Running;       // đang lấy hàng giữa 2 shot → giữ Chạy
            }
            else if (emgOnly && producing) { r.Alarm = false; r.AlarmText = null; r.Alarms = null; }

            // 27/11/2026: máy báo alarm nhưng VẪN ra shot trong cửa sổ chạy (cảnh báo không làm dừng máy) → vẫn Chạy, OEE tính theo thời gian chạy thật.
            // Alarm vẫn ghi vào Cảnh báo máy. Chỉ khi hết shot (máy dừng thật) mới đổi sang Lỗi – tính từ lúc shot đáng lẽ ra (shot cuối + 1 chu kỳ).
            bool alarmStops = r.Alarm == true && !producing;

            // ---- trạng thái
            MachineStatus st;
            if (alarmStops) st = MachineStatus.Alarm;
            else if (doorIdle) st = MachineStatus.Idle;
            else if (doorRun) st = MachineStatus.Running;
            else if (r.AutoMode == false) st = MachineStatus.Idle;
            else if (producing) st = MachineStatus.Running;
            else st = MachineStatus.Idle;

            _lastError = null;
            // 24/11/2026: hết shot (máy vẫn Auto, không lỗi) → Dừng tính từ lúc shot đáng lẽ đã ra (shot cuối + 1 chu kỳ),
            // không phải lúc phát hiện (trễ thêm cả cửa sổ chạy ≥ 30 s mỗi lần dừng → thời gian chạy bị cộng thừa, A cao / P thấp)
            DateTime? at = null;
            if (doorIdle && _statusKnown && _status == MachineStatus.Running)
                at = _doorSince.Value < _since ? _since : _doorSince.Value;               // Dừng "MỞ CỬA" tính từ lúc mở cửa
            else if ((st == MachineStatus.Idle && r.AutoMode != false || st == MachineStatus.Alarm) && _statusKnown && _status == MachineStatus.Running && _lastShot.HasValue)
            {
                var t = _lastShot.Value.AddSeconds(_stdCycle ?? _lastCycle ?? 0);
                at = t < _since ? _since : t > now ? now : t;
            }
            bool changed = SetStatus(st, alarmStops ? r.AlarmText : (st == MachineStatus.Idle && doorIdle ? "MỞ CỬA" : null), null, at);

            if (!changed && (wroteShot || counterMoved || (now - _lastLive).TotalSeconds >= LiveWriteEverySec))
                WriteLive();

            TrackSetpoints(r, now);
            TrackAlarms(r, now);
            // 16/12/2026: lịch sử lỗi màn hình HMI (MOLD 24i) chỉ ghi AlarmLog, không ảnh hưởng trạng thái / OEE
            if (r.HmiAlarms != null)
                foreach (var a in r.HmiAlarms)
                    _db.EnqueueHmiAlarm(Info.MachineId, a);

            if (r.Values.Count > 0)
            {
                // giá trị hiện tại của MỌI thông số
                if ((now - _lastParamCurrent).TotalSeconds >= ParamCurrentEverySec)
                {
                    _lastParamCurrent = now;
                    var kinds = r.Values.Keys.Where(k => IsSet(r, k) || IsMon(r, k))
                                 .Select(k => new KeyValuePair<string, string>(k, IsSet(r, k) ? "Setpoint" : "Monitor"));
                    _db.EnqueueParamCurrent(Info.MachineId, JsonOut.Object(r.Values), JsonOut.StringMap(kinds));
                }
                // mẫu định kỳ theo thời gian (không phụ thuộc shot)
                if (_sampleSec > 0 && (now - _lastSample).TotalSeconds >= _sampleSec)
                {
                    _lastSample = now;
                    var vals = r.Values.Where(kv => !IsSet(r, kv.Key)).ToList();
                    if (vals.Count > 0) _db.EnqueueSample(Info.MachineId, now, JsonOut.Object(vals));
                }
            }
        }

        /// <summary>Số shot tối đa có thể bù sau gián đoạn: thời gian từ lần đọc bộ đếm cuối ÷ chu kỳ ngắn nhất hợp lý
        /// (0,8 × chu kỳ chuẩn, không dưới 5 s; chưa khai khuôn: 8 s), tối đa 20 000. Không biết lúc đọc cuối → 0 (không bù).</summary>
        long MaxRecoverShots(DateTime now)
        {
            if (!_lastCounterAt.HasValue) return 0;
            double sec = (now - _lastCounterAt.Value).TotalSeconds;
            if (sec <= 0) return 0;
            double minCycle = _stdCycle.HasValue ? Math.Max(5, SysSettings.Num("recoverMinCycleFactor") * _stdCycle.Value) : 8;
            return Math.Min(SysSettings.Int("recoverMaxShots"), (long)(sec / minCycle));
        }

        static bool IsSet(Reading r, string name) { return r.Setpoints != null && r.Setpoints.Contains(name); }
        static bool IsMon(Reading r, string name) { return r.Monitors != null && r.Monitors.Contains(name); }

        /// <summary>
        /// Ghi lịch sử thay đổi thông số cài đặt. Giá trị mới phải xuất hiện ở 2 lần đọc liên tiếp
        /// mới được ghi nhận (tránh nhiễu khi đọc đúng lúc máy đang cập nhật).
        /// </summary>
        void TrackSetpoints(Reading r, DateTime now)
        {
            if (r.Setpoints == null || r.Setpoints.Count == 0 || !r.SlowRefreshed) return;
            foreach (var name in r.Setpoints)
            {
                double v;
                if (!r.Values.TryGetValue(name, out v) || double.IsNaN(v) || double.IsInfinity(v)) continue;
                double old;
                if (!_setLast.TryGetValue(name, out old))
                {
                    _setLast[name] = v;                     // lần đầu thấy thông số này: lấy làm mốc
                    _lastParamCurrent = DateTime.MinValue;
                    continue;
                }
                if (Math.Abs(v - old) <= 1e-9) { _setPending.Remove(name); continue; }
                double pend;
                if (_setPending.TryGetValue(name, out pend) && Math.Abs(pend - v) <= 1e-9)
                {
                    _db.EnqueueParamChange(Info.MachineId, now, name, old, v);
                    _setLast[name] = v;
                    _setPending.Remove(name);
                    _lastParamCurrent = DateTime.MinValue;  // cập nhật ngay bảng giá trị hiện tại
                }
                else _setPending[name] = v;
            }
        }

        /// <summary>Ghi từng cảnh báo: lúc xuất hiện và lúc hết.</summary>
        void TrackAlarms(Reading r, DateTime now)
        {
            List<AlarmItem> cur = r.Alarms;
            if (cur == null)
            {
                cur = new List<AlarmItem>();
                if (r.Alarm == true) cur.Add(new AlarmItem { Message = string.IsNullOrEmpty(r.AlarmText) ? "ALARM" : r.AlarmText });
            }
            if (!string.IsNullOrEmpty(r.WarningText)) { cur = new List<AlarmItem>(cur); cur.Add(new AlarmItem { Message = r.WarningText }); }   // cảnh báo không dừng máy: 1 dòng liên tục, không đổi trạng thái
            var keys = new HashSet<string>(cur.Select(a => a.Key));
            foreach (var k in _activeAlarms.Keys.Where(k => !keys.Contains(k)).ToList())
            {
                var a = _activeAlarms[k];
                _db.EnqueueAlarmEnd(Info.MachineId, now, a.No, a.Message ?? "");
                _activeAlarms.Remove(k);
            }
            foreach (var a in cur)
            {
                if (_activeAlarms.ContainsKey(a.Key)) continue;
                _activeAlarms[a.Key] = a;
                _db.EnqueueAlarmStart(Info.MachineId, now, a.No, a.Message);
            }
        }

        /// <returns>true nếu trạng thái thay đổi (đã ghi live).</returns>
        bool SetStatus(MachineStatus st, string alarmText, string error, DateTime? at = null)
        {
            bool changed = !_statusKnown || st != _status;
            if (changed)
            {
                _status = st; _since = at ?? DateTime.Now; _statusKnown = true;
                _db.EnqueueStatus(Info.MachineId, _since, st, alarmText);
            }
            _alarmText = alarmText;
            if (changed || (DateTime.Now - _lastLive).TotalSeconds >= LiveWriteEverySec)
                WriteLive(error);
            return changed;
        }

        void WriteLive(string error = null)
        {
            _lastLive = DateTime.Now;
            _db.EnqueueLive(Info.MachineId, _status, _since, _lastCounter, _lastShot, _lastCycle, _alarmText,
                            error ?? _lastError, _paramsJson);
        }
    }
}
