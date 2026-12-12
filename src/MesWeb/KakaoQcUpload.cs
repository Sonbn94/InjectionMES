using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Nhận log KakaoTalk nhóm QC từ laptop gửi tự động qua HTTPS bằng khóa tải lên riêng (09/12/2026).
    /// </summary>
    internal static class KakaoQcUploadApi
    {
        const long MaxBytes = 50L * 1024L * 1024L;
        const int KeepFiles = 7;
        const int MaxAuthFails = 5;
        static readonly Regex ValidNameRx = new Regex(@"^KakaoTalk_[A-Za-z0-9_\-]{1,80}\.txt\z", RegexOptions.IgnoreCase);
        static readonly object FailLock = new object();
        static readonly Dictionary<string, List<DateTime>> FailTimes = new Dictionary<string, List<DateTime>>(StringComparer.Ordinal);

        public static void Register(WebServer w)
        {
            w.MapRaw("POST", "/api/qc-kakao/upload", null, Upload);
        }

        static bool ConstantTimeEquals(string a, string b)
        {
            byte[] ba = Encoding.UTF8.GetBytes(a ?? "");
            byte[] bb = Encoding.UTF8.GetBytes(b ?? "");
            if (ba.Length != bb.Length) return false;
            int diff = 0;
            for (int i = 0; i < ba.Length; i++) diff |= ba[i] ^ bb[i];
            return diff == 0;
        }

        static string InboxDir()
        {
            string cfg = SysSettings.Text("kakaoInboxDir");
            if (!string.IsNullOrWhiteSpace(cfg))
            {
                string full;
                try { full = Path.GetFullPath(cfg.Trim()); }
                catch { throw new ApiException(500, "Đường dẫn thư mục nhận log KakaoTalk không hợp lệ."); }
                string fullDir = full.TrimEnd('\\', '/') + "\\";
                string baseDir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\', '/') + "\\";
                string wwwDir = Path.GetFullPath(Path.Combine(baseDir, "wwwroot")).TrimEnd('\\', '/') + "\\";
                if (fullDir.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) || fullDir.StartsWith(wwwDir, StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(500, "Thư mục nhận log KakaoTalk không được nằm trong thư mục chương trình MES.");
                return full;
            }
            if (Directory.Exists(@"D:\")) return @"D:\MES_KakaoQC\inbox";
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\Data\KakaoQC\inbox"));
        }

        static object Upload(Ctx c)
        {
            string expected = (SysSettings.Text("kakaoUploadKey") ?? "").Trim();
            if (expected.Length < 24)
                throw new ApiException(403, "Chức năng nhận log KakaoTalk chưa bật.");

            string ip = c.Client ?? "";
            DateTime now = DateTime.UtcNow, cutoff = now.AddMinutes(-10);
            bool blocked = false;
            lock (FailLock)
            {
                List<DateTime> list;
                if (FailTimes.TryGetValue(ip, out list))
                {
                    list.RemoveAll(t => t < cutoff);
                    if (list.Count >= MaxAuthFails) blocked = true;
                    else if (list.Count == 0) FailTimes.Remove(ip);
                }
            }
            if (blocked)
                throw new ApiException(429, "Sai khóa quá nhiều lần, thử lại sau.");

            string got = (c.Http.Request.Headers["X-Upload-Key"] ?? "").Trim();
            if (!ConstantTimeEquals(got, expected))
            {
                bool firstInWindow;
                lock (FailLock)
                {
                    List<DateTime> list;
                    if (!FailTimes.TryGetValue(ip, out list))
                    {
                        list = new List<DateTime>();
                        FailTimes[ip] = list;
                    }
                    else
                    {
                        list.RemoveAll(t => t < cutoff);
                    }
                    firstInWindow = (list.Count == 0);
                    list.Add(now);
                    if (FailTimes.Count > 1000)
                    {
                        var stale = new List<string>();
                        foreach (var kv in FailTimes)
                        {
                            kv.Value.RemoveAll(t => t < cutoff);
                            if (kv.Value.Count == 0) stale.Add(kv.Key);
                        }
                        foreach (var k in stale) FailTimes.Remove(k);
                    }
                }
                if (firstInWindow)
                {
                    Program.Log("Từ chối tải log KakaoTalk QC (IP " + c.Client + "): khóa không đúng.");
                    c.Audit("Từ chối tải log KakaoTalk", "POST /api/qc-kakao/upload – Khóa không đúng");
                }
                throw new ApiException(403, "Khóa không đúng.");
            }
            lock (FailLock) FailTimes.Remove(ip);

            string fileName = Path.GetFileName((c.Q("name", "") ?? "").Trim());
            if (string.IsNullOrEmpty(fileName) || !ValidNameRx.IsMatch(fileName))
                throw new ApiException(400, "Tên file không hợp lệ.");

            var req = c.Http.Request;
            if (req.ContentLength64 > MaxBytes)
                throw new ApiException(413, "File quá lớn (tối đa 50 MB).");

            string root = InboxDir();
            Directory.CreateDirectory(root);
            string dest = Path.Combine(root, fileName);
            string tmp = Path.Combine(root, ".up_" + Guid.NewGuid().ToString("N") + ".up");
            long n = 0;
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buf = new byte[81920];
                    int r;
                    while ((r = req.InputStream.Read(buf, 0, buf.Length)) > 0)
                    {
                        n += r;
                        if (n > MaxBytes) throw new ApiException(413, "File quá lớn (tối đa 50 MB).");
                        fs.Write(buf, 0, r);
                    }
                }
                if (n == 0) throw new ApiException(400, "File trống (0 byte).");
                if (File.Exists(dest)) File.Replace(tmp, dest, null);
                else File.Move(tmp, dest);
            }
            finally
            {
                if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
            }

            try
            {
                foreach (var old in new DirectoryInfo(root).GetFiles("KakaoTalk_*.txt")
                    .OrderByDescending(f => f.LastWriteTime)
                    .Skip(KeepFiles))
                {
                    try { old.Delete(); } catch { }
                }
            }
            catch (Exception ex) { Program.Log("KakaoQcUpload: lỗi dọn file log cũ: " + ex.Message); }

            Program.Log("Đã nhận log KakaoTalk QC: " + fileName + " (" + n + " byte, IP " + c.Client + ")");
            c.Audit("Nhận log KakaoTalk QC", fileName + " (" + n + " byte)");
            return Json.Obj("ok", true, "name", fileName, "size", n);
        }
    }
}
