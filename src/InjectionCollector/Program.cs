using System;
using System.Linq;
using System.ServiceProcess;
using InjectionCollector.Core;

namespace InjectionCollector
{
    /// <summary>Windows Service bọc CollectorHost.</summary>
    public class CollectorService : ServiceBase
    {
        CollectorHost _host;

        public CollectorService()
        {
            ServiceName = "InjectionCollector";
            CanStop = true;
            CanShutdown = true;
        }

        protected override void OnStart(string[] args)
        {
            _host = new CollectorHost();
            _host.Start();
        }

        protected override void OnStop()
        {
            // 03/12/2026: dừng có thể kéo dài tới ~45s (Join máy + ghi nốt hàng đợi) → xin thêm thời gian, tránh lỗi 1053
            try { RequestAdditionalTime(60000); } catch { }
            if (_host != null) _host.Stop();
        }
        protected override void OnShutdown() { OnStop(); }
    }

    internal static class Program
    {
        /// <summary>
        /// Chạy như Windows Service (mặc định) hoặc chạy thử trong cửa sổ console:
        ///   InjectionCollector.exe /console
        /// </summary>
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("Lỗi không xử lý: " + e.ExceptionObject);

            bool console = Environment.UserInteractive ||
                           args.Any(a => a.Equals("/console", StringComparison.OrdinalIgnoreCase) || a.Equals("-console", StringComparison.OrdinalIgnoreCase));
            if (!console)
            {
                ServiceBase.Run(new CollectorService());
                return 0;
            }

            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.Title = "InjectionCollector – chạy thử (Enter để dừng)";
            CollectorHost host;
            try { host = new CollectorHost(); }
            catch (Exception ex) { Console.WriteLine(ex.Message); Console.ReadLine(); return 1; }
            host.Start();
            Console.WriteLine("Đang chạy. Nhấn Enter để dừng...");
            Console.ReadLine();
            host.Stop();
            return 0;
        }
    }
}
