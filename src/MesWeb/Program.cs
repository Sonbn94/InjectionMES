using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.ServiceProcess;
using System.Text;

[assembly: InternalsVisibleTo("MesUnitTests")]

namespace MesWeb
{
    /// <summary>Windows Service chạy máy chủ web InjectionMES.</summary>
    public class MesWebService : ServiceBase
    {
        WebServer _server;

        public MesWebService()
        {
            ServiceName = "MesWeb";
            CanStop = true; CanShutdown = true;
        }

        protected override void OnStart(string[] args) { _server = Program.StartServer(); }
        protected override void OnStop() { Program.StopJobs(); if (_server != null) _server.Stop(); Program.Log("=== MesWeb đã dừng ==="); }
        protected override void OnShutdown() { OnStop(); }
    }

    internal static class Program
    {
        static readonly object LogLock = new object();
        static DateTime _cleaned = DateTime.MinValue;

        /// <summary>03/12/2026 (D4.6): dừng mọi timer / luồng nền khi tắt dịch vụ (không còn tick chạy giữa lúc đóng).</summary>
        public static void StopJobs()
        {
            try { AnalysisApi.StopRecalc(); } catch { }
            try { CycleAutoJob.StopTimer(); } catch { }
            try { MoldConditionApi.StopTimer(); } catch { }
            try { PhotoStore.StopTimer(); } catch { }
            try { NotifyApi.StopTimer(); } catch { }
            try { DowntimeAuto.StopTimer(); } catch { }
            try { PlanApi.StopTimer(); } catch { }
            try { CommMonitorApi.StopTimer(); } catch { }
            try { CrewOnlineJob.StopTimer(); } catch { }
            try { ShotHourApi.StopTimer(); } catch { }
            try { PlanSnapJob.StopTimer(); } catch { }
            try { ShotReportApi.StopTimer(); } catch { }
            try { BackupApi.StopAll(); } catch { }
        }

        /// <summary>Diệt tiến trình và cây tiến trình con của nó (taskkill /T /F); p.Kill() chỉ diệt tiến trình cha.</summary>
        public static void KillTree(System.Diagnostics.Process p)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("taskkill", "/T /F /PID " + p.Id) { UseShellExecute = false, CreateNoWindow = true };
                using (var k = System.Diagnostics.Process.Start(psi)) { if (k != null) k.WaitForExit(5000); }
            }
            catch { }
            try { if (!p.HasExited) p.Kill(); } catch { }
        }

        public static void Log(string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg;
            lock (LogLock)
            {
                try
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
                    Directory.CreateDirectory(dir);
                    if (_cleaned != DateTime.Today)
                    {
                        _cleaned = DateTime.Today;
                        foreach (var f in Directory.GetFiles(dir, "web_*.log"))
                            if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-InjectionCollector.Core.SysSettings.Int("logFileDays"))) try { File.Delete(f); } catch { }
                    }
                    File.AppendAllText(Path.Combine(dir, "web_" + DateTime.Now.ToString("yyyyMMdd") + ".log"), line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
                if (Environment.UserInteractive) Console.WriteLine(line);
            }
        }

        public static WebServer StartServer()
        {
            string prefix = ConfigurationManager.AppSettings["UrlPrefix"];
            if (string.IsNullOrWhiteSpace(prefix)) prefix = "http://+:8080/";
            int hours;
            if (int.TryParse(ConfigurationManager.AppSettings["SessionHours"], out hours) && hours > 0) Sessions.Hours = hours;

            var server = new WebServer(prefix, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot"));
            SystemApi.Register(server);                 // cài đặt hệ thống (26/11/2026) – đăng ký trước: gán nguồn đọc SysSettings
            Api.Register(server);
            MoldConditionApi.Register(server);          // điều kiện đúc theo khuôn + máy (18/11/2026)
            NotifyApi.Register(server);                 // thông báo đẩy + chuông (19/11/2026)
            ShotReportApi.Register(server);             // báo cáo shot khuôn gửi khách hàng (21/11/2026)
            CommMonitorApi.Register(server);            // giám sát truyền thông máy đúc + máy chủ (24/11/2026)
            ShotHourApi.Register(server);               // shot theo giờ / OEE theo giờ (25/11/2026)
            BackupApi.Register(server);                 // trang Sao lưu dữ liệu (26/11/2026)
            MenuLayoutApi.Register(server);             // Menu & tiêu đề: đổi tên, sắp xếp, nhóm mới (27/11/2026)
            BugApi.Register(server);                    // báo lỗi / góp ý → Quản trị duyệt → Claude sửa (27/11/2026)
            VpnApi.Register(server);                    // trang VPN: loại, tài khoản, kết nối, thử (27/11/2026)
            FileInboxApi.Register(server);              // nhận file ảnh / zip từ điện thoại về server cho Quản trị (30/11/2026)
            KakaoQcUploadApi.Register(server);          // laptop đẩy log KakaoTalk nhóm QC (09/12/2026)
            MoldTagOcrApi.Register(server);             // chụp ảnh tag khuôn để thêm mới / cập nhật khuôn (30/11/2026)
            PlanApi.Register(server);                    // Kế hoạch / tiến độ sản xuất (30/11/2026)
            AgentApi.Register(server);                   // Always-on MES Agent & Bàn giao ca (06/12/2026)
            server.Start();
            if (Environment.GetCommandLineArgs().Any(a => a.Equals("/nojobs", StringComparison.OrdinalIgnoreCase)))
            { Log("=== MesWeb chạy thử tại " + prefix + " – KHÔNG chạy việc nền (/nojobs) ==="); return server; }   // chạy thử song song bản chính (25/11/2026)
            MoldConditionApi.StartAuto();               // tự chụp điều kiện đúc mỗi 60 giây (trễ 35s)
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { PhotoStore.MigrateOld(); } catch (Exception ex) { Log("Ảnh: lỗi chuyển thư mục ảnh cũ: " + ex.Message); }   // 1 lần: ảnh cũ → Root\Mục\năm\tháng
                try { LoginThrottle.Seed(); } catch (Exception ex) { Log("Đăng nhập: lỗi khôi phục bộ đếm sai mật khẩu: " + ex.Message); }
            });
            PhotoStore.StartCleanup();                  // xóa ảnh quá hạn lưu, mọi mục (mỗi ngày, trễ 5 phút)
            NotifyApi.Start();                          // dò sự cố gửi thông báo mỗi 30 giây (trễ 70s)
            DowntimeAuto.Start();                      // tự gán lý do dừng mỗi 60 giây (30/11/2026)
            PlanApi.Start();                            // tự đọc file Excel KHSX mỗi 10 giây
            CommMonitorApi.Start();                     // ping máy + lấy mẫu máy chủ mỗi phút
            CrewOnlineJob.Start();                      // lấy mẫu nhân viên tổ online mỗi 5 phút
            ShotHourApi.Start();                        // tính shot theo giờ mỗi 5 phút
            PlanSnapJob.Start();                        // ghi tiến độ KH ca / PO tuần cho Grafana mỗi phút
            ShotReportApi.StartAuto();                  // tự tạo báo cáo shot khách hàng sau giờ chốt mỗi ngày
            CycleAutoJob.Start();                       // tự áp chu kỳ chuẩn mới khi thực tế nhanh hơn đủ số shot (19/12/2026)
            BackupApi.Start();                          // lịch sao lưu trên web (mặc định tắt – tác vụ 02:00 cũ vẫn chạy)
            Log("=== MesWeb đang chạy tại " + prefix + " ===");
            try { string cs = Sql.ConnectionString; Log("Cấu hình: " + Sql.PasswordNote); }
            catch (Exception ex) { Log("Lỗi cấu hình kết nối SQL: " + ex.Message); }
            return server;
        }

        /// <summary>
        /// Chạy như Windows Service (mặc định) hoặc chạy thử trong cửa sổ console:  MesWeb.exe /console
        /// </summary>
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("Lỗi không xử lý: " + e.ExceptionObject);
            if (args.Any(a => a.Equals("/pushtest", StringComparison.OrdinalIgnoreCase)))   // tự kiểm mã hóa Web Push (19/11/2026)
            { Console.OutputEncoding = Encoding.UTF8; return WebPush.SelfTest(Console.WriteLine) ? 0 : 1; }
            bool console = Environment.UserInteractive || args.Any(a => a.Equals("/console", StringComparison.OrdinalIgnoreCase));
            if (!console)
            {
                ServiceBase.Run(new MesWebService());
                return 0;
            }
            Console.OutputEncoding = Encoding.UTF8;
            WebServer server;
            try { server = StartServer(); }
            catch (Exception ex)
            {
                Console.WriteLine("Không khởi động được: " + ex.Message);
                Console.WriteLine("Nếu lỗi 'Access is denied': chạy bằng quyền Administrator.");
                Console.ReadLine();
                return 1;
            }
            Console.WriteLine("Nhấn Enter để dừng...");
            Console.ReadLine();
            StopJobs();
            server.Stop();
            return 0;
        }
    }
}
