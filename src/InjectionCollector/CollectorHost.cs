using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Threading;
using InjectionCollector.Core;

namespace InjectionCollector
{
    /// <summary>
    /// Điều phối: đọc danh sách máy từ dbo.Machine, mỗi máy một MachineRunner,
    /// tự thêm/bớt/khởi động lại máy khi danh sách thay đổi, và gọi dbo.usp_CalcOee định kỳ.
    /// </summary>
    public class CollectorHost
    {
        readonly Db _db;
        readonly Dictionary<int, MachineRunner> _runners = new Dictionary<int, MachineRunner>();
        readonly Dictionary<int, MachineRunner> _stopping = new Dictionary<int, MachineRunner>();   // bộ đọc vừa gỡ (đổi cấu hình)
        readonly int _reloadSec, _oeeMin;
        Thread _sup;
        volatile bool _stop;
        readonly string _pwdNote;

        public CollectorHost()
        {
            var cs = ConfigurationManager.ConnectionStrings["MES"];
            if (cs == null || string.IsNullOrWhiteSpace(cs.ConnectionString))
                throw new ConfigurationErrorsException("Thiếu connectionString 'MES' trong InjectionCollector.exe.config");
            string note;
            _db = new Db(PasswordFile.Apply(cs.ConnectionString, "COLLECTOR", out note));
            _pwdNote = note;
            _reloadSec = Setting("ReloadMachinesSeconds", 60);
            _oeeMin = Setting("OeeIntervalMinutes", 5);                  // dự phòng – nay lấy theo Cài đặt hệ thống "oeeIntervalMin"
            SysSettings.Loader = () => _db.LoadSystemSettingsJson();     // cài đặt hệ thống trên web (26/11/2026), đọc lại mỗi 60 giây
        }

        static int Setting(string key, int def)
        {
            int v;
            return int.TryParse(ConfigurationManager.AppSettings[key], out v) && v > 0 ? v : def;
        }

        public void Start()
        {
            Log.Info("=== InjectionCollector khởi động ===");
            Log.Info("Cấu hình: " + _pwdNote);
            InjectionCollector.Drivers.SumitomoServer.ResetShutdown();
            InjectionCollector.Drivers.Mold24Server.ResetShutdown();
            Log.Important += (level, machineId, msg) => _db.EnqueueLog(level, machineId, msg);
            _db.StartWriter();
            _stop = false;
            _sup = new Thread(Supervise) { IsBackground = true, Name = "Supervisor" };
            _sup.Start();
        }

        public void Stop()
        {
            Log.Info("Đang dừng...");
            _stop = true;
            if (_sup != null) _sup.Join(5000);
            SumitomoDriversStop();
            List<MachineRunner> all;
            lock (_runners) { all = _runners.Values.Concat(_stopping.Values).ToList(); _runners.Clear(); _stopping.Clear(); }
            foreach (var r in all) r.RequestStop(serviceStopping: true);     // mỗi máy ghi "Mất kết nối" trước khi dừng (24/11/2026)
            // 03/12/2026: tổng hạn chung ~20 giây cho mọi máy (trước: 10s/máy cộng dồn → bị diệt khi dừng)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var r in all) r.Join((int)Math.Max(100, 20000 - sw.ElapsedMilliseconds));
            _db.StopWriter(25000);
            Log.Info("=== InjectionCollector đã dừng ===");
        }

        /// <summary>03/12/2026: dừng máy chủ Sumitomo TRƯỚC khi dừng các runner – ngừng hỏi / ACK shot mới (máy giữ lại, không mất khi runner đã tắt).</summary>
        static void SumitomoDriversStop()
        {
            try { InjectionCollector.Drivers.SumitomoServer.Stop(); } catch (Exception ex) { Log.Warn("Dừng máy chủ Sumitomo lỗi: " + ex.Message); }
            try { InjectionCollector.Drivers.Mold24Server.Stop(); } catch (Exception ex) { Log.Warn("Dừng máy chủ MOLD 24i lỗi: " + ex.Message); }
        }

        void Supervise()
        {
            DateTime nextReload = DateTime.MinValue, nextOee = DateTime.Now.AddMinutes(1);
            while (!_stop)
            {
                if (DateTime.Now >= nextReload)
                {
                    try
                    {
                        Sync(_db.LoadMachines());
                        nextReload = DateTime.Now.AddSeconds(_reloadSec);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("Không đọc được danh sách máy (SQL Server?): " + ex.Message);
                        nextReload = DateTime.Now.AddSeconds(15);
                    }
                }
                if (DateTime.Now >= nextOee)
                {
                    try
                    {
                        var t0 = DateTime.Now;
                        _db.CalcOee();
                        Log.Info("Tính OEE xong (" + (int)(DateTime.Now - t0).TotalMilliseconds + " ms), hàng đợi DB: " + _db.QueueLength);
                    }
                    catch (Exception ex) { Log.Warn("Tính OEE lỗi: " + ex.Message); }
                    int oeeMin = _oeeMin; try { oeeMin = SysSettings.Int("oeeIntervalMin"); Log.KeepDays = SysSettings.Int("logFileDays"); } catch { }
                    nextOee = DateTime.Now.AddMinutes(oeeMin);
                }
                for (int i = 0; i < 10 && !_stop; i++) Thread.Sleep(100);
            }
        }

        void Sync(List<MachineInfo> machines)
        {
            var wanted = machines.ToDictionary(m => m.MachineId);
            var removed = new List<MachineRunner>();
            lock (_runners)
            {
                // bỏ máy bị tắt / xóa / đổi cấu hình
                foreach (var id in _runners.Keys.ToList())
                {
                    MachineInfo m;
                    if (!wanted.TryGetValue(id, out m) || m.Signature != _runners[id].Info.Signature)
                    {
                        var r = _runners[id];
                        r.RequestStop();
                        removed.Add(r);                                            // 03/12/2026: Join ngoài lock (không treo Supervisor / Stop khi 1 máy dừng chậm)
                        _runners.Remove(id);
                        _stopping[id] = r;                                         // giữ lại: trạng thái cho bộ đọc mới, chờ luồng cũ dừng hẳn
                        Log.Info(r.Info.Code + ": gỡ khỏi danh sách (tắt hoặc đổi cấu hình)");
                    }
                }
            }
            // chờ luồng cũ dừng (tổng hạn 10 s) – máy mới chỉ chạy khi luồng cũ đã dừng hẳn (kiểm IsAlive bên dưới), nên thứ tự vẫn đúng
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var r in removed) r.Join((int)Math.Max(100, 10000 - sw.ElapsedMilliseconds));
            lock (_runners)
            {
                if (_stop) return;                                                 // Stop() đã Clear() – không tạo runner mới
                // thêm máy mới
                foreach (var m in machines)
                {
                    if (_runners.ContainsKey(m.MachineId)) continue;
                    MachineRunner old;
                    if (_stopping.TryGetValue(m.MachineId, out old))
                    {
                        // 24/11/2026: luồng cũ chưa dừng (đang chờ máy trả lời) → chưa chạy luồng mới, tránh 2 luồng đọc 1 máy (ghi shot trùng)
                        if (old.IsAlive) { Log.Info(m.Code + ": chờ luồng đọc cũ dừng hẳn rồi mới chạy lại"); continue; }
                        _stopping.Remove(m.MachineId);
                    }
                    var r = new MachineRunner(m, _db);
                    if (old != null) r.TakeOver(old);                              // bộ đếm / shot cuối trong bộ nhớ – không đếm trùng
                    _runners[m.MachineId] = r;
                    r.Start();
                }
                foreach (var id in _stopping.Keys.ToList()) if (!_stopping[id].IsAlive && !wanted.ContainsKey(id)) _stopping.Remove(id);
            }
        }
    }
}
