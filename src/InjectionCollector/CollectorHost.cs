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
            _oeeMin = Setting("OeeIntervalMinutes", 5);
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
            List<MachineRunner> all;
            lock (_runners) { all = _runners.Values.ToList(); _runners.Clear(); }
            foreach (var r in all) r.RequestStop();
            foreach (var r in all) r.Join(10000);
            _db.StopWriter(15000);
            Log.Info("=== InjectionCollector đã dừng ===");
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
                    nextOee = DateTime.Now.AddMinutes(_oeeMin);
                }
                for (int i = 0; i < 10 && !_stop; i++) Thread.Sleep(100);
            }
        }

        void Sync(List<MachineInfo> machines)
        {
            lock (_runners)
            {
                var wanted = machines.ToDictionary(m => m.MachineId);
                // bỏ máy bị tắt / xóa / đổi cấu hình
                foreach (var id in _runners.Keys.ToList())
                {
                    MachineInfo m;
                    if (!wanted.TryGetValue(id, out m) || m.Signature != _runners[id].Info.Signature)
                    {
                        var r = _runners[id];
                        r.RequestStop();
                        r.Join(10000);
                        _runners.Remove(id);
                        Log.Info(r.Info.Code + ": gỡ khỏi danh sách (tắt hoặc đổi cấu hình)");
                    }
                }
                // thêm máy mới
                foreach (var m in machines)
                {
                    if (_runners.ContainsKey(m.MachineId)) continue;
                    var r = new MachineRunner(m, _db);
                    _runners[m.MachineId] = r;
                    r.Start();
                }
            }
        }
    }
}
