using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Nhận dữ liệu tải từ điện thoại / máy trạm về server cho Quản trị (30/11/2026): ảnh, file nén (.zip/.7z/.rar), tài liệu...
    /// Thư mục lưu cấu hình qua SysSettings ("uploadDir"; mặc định E:\MES_NhanFile → D:\MES_NhanFile → ..\Data\NhanFile).
    /// </summary>
    internal static class FileInboxApi
    {
        static readonly Regex ReservedNameRx = new Regex(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase);
        static readonly HashSet<string> BlockedExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse",
            ".wsf", ".wsh", ".msi", ".msp", ".scr", ".com", ".pif", ".hta", ".cpl", ".dll", ".sys", ".up",
            ".html", ".htm", ".xhtml", ".shtml", ".svg", ".svgz", ".xml", ".xsl", ".mht", ".mhtml",
            ".lnk", ".url", ".scf", ".reg", ".jar", ".ws", ".msc", ".appref-ms", ".settingcontent-ms",
            ".iso", ".img", ".vhd", ".vhdx"
        };
        static readonly Dictionary<string, string> MimeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".jpg", "image/jpeg" }, { ".jpeg", "image/jpeg" }, { ".png", "image/png" }, { ".gif", "image/gif" },
            { ".webp", "image/webp" }, { ".bmp", "image/bmp" }, { ".svg", "image/svg+xml" },
            { ".pdf", "application/pdf" }, { ".txt", "text/plain; charset=utf-8" }, { ".csv", "text/csv; charset=utf-8" },
            { ".zip", "application/zip" }, { ".7z", "application/x-7z-compressed" },
            { ".xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" }
        };
        static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp" };

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/upload/files", Role.Admin, List);
            w.MapRaw("POST", "/api/upload/file", Role.Admin, Upload);
            w.Map("GET", "/api/upload/file", Role.Admin, Download);
            w.Map("DELETE", "/api/upload/file", Role.Admin, Delete);
        }

        static string RootDir()
        {
            string cfg = SysSettings.Text("uploadDir");
            if (!string.IsNullOrWhiteSpace(cfg))
            {
                string full;
                try { full = Path.GetFullPath(cfg.Trim()); }
                catch { throw new ApiException(500, "Đường dẫn thư mục lưu file không hợp lệ."); }
                string fullDir = full.TrimEnd('\\', '/') + "\\";
                string baseDir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\', '/') + "\\";
                string wwwDir = Path.GetFullPath(Path.Combine(baseDir, "wwwroot")).TrimEnd('\\', '/') + "\\";
                if (fullDir.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) || fullDir.StartsWith(wwwDir, StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(500, "Thư mục lưu file không được nằm trong thư mục chương trình MES.");
                return full;
            }
            if (Directory.Exists(@"E:\")) return @"E:\MES_NhanFile";
            if (Directory.Exists(@"D:\")) return @"D:\MES_NhanFile";
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\Data\NhanFile"));
        }

        static string SafePath(string root, string fileName)
        {
            string name = Path.GetFileName((fileName ?? "").Trim());
            if (string.IsNullOrEmpty(name)) return null;
            string full = Path.GetFullPath(Path.Combine(root, name));
            string prefix = root.TrimEnd('\\') + "\\";
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        static string CleanFileName(string rawName)
        {
            string name = Path.GetFileName((rawName ?? "").Trim());
            foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            name = Regex.Replace(name, @"\s+", " ").Trim(' ', '.');
            if (string.IsNullOrEmpty(name) || name == "." || name == ".." || ReservedNameRx.IsMatch(name))
                name = "file_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            if (name.Length > 120)
            {
                string ext = Path.GetExtension(name);
                if (ext.Length > 20) ext = ext.Substring(0, 20);
                string stem = Path.GetFileNameWithoutExtension(name);
                int maxStem = Math.Max(10, 120 - ext.Length);
                if (stem.Length > maxStem) stem = stem.Substring(0, maxStem);
                name = stem + ext;
            }
            return name;
        }

        static void CheckExtension(string ext)
        {
            string allowed = SysSettings.Text("uploadAllowedExt");
            if (!string.IsNullOrWhiteSpace(allowed))
            {
                var set = new HashSet<string>(
                    allowed.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(x => x.StartsWith(".") ? x : "." + x),
                    StringComparer.OrdinalIgnoreCase);
                if (string.IsNullOrEmpty(ext) || !set.Contains(ext))
                    throw new ApiException(400, "Đuôi file " + (ext == "" ? "(không có đuôi)" : ext) + " không nằm trong danh sách cho phép (" + allowed + ").");
                return;
            }
            if (!string.IsNullOrEmpty(ext) && BlockedExt.Contains(ext))
                throw new ApiException(400, "Không cho phép tải file chạy/script (" + ext + ") để đảm bảo an toàn máy chủ.");
        }

        static object List(Ctx c)
        {
            string root = RootDir();
            var list = new List<object>();
            long totalBytes = 0;
            if (Directory.Exists(root))
            {
                var files = new DirectoryInfo(root).GetFiles()
                    .Where(f => !f.Name.EndsWith(".up", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTime)
                    .ToList();
                foreach (var f in files) totalBytes += f.Length;
                foreach (var f in files.Take(500))
                {
                    list.Add(Json.Obj(
                        "name", f.Name,
                        "size", f.Length,
                        "ext", f.Extension.ToLowerInvariant(),
                        "isImg", ImageExt.Contains(f.Extension),
                        "at", f.LastWriteTime));
                }
            }
            return Json.Obj("dir", root, "maxMB", SysSettings.Int("uploadMaxMB"), "totalBytes", totalBytes, "files", list);
        }

        static object Upload(Ctx c)
        {
            string root = RootDir();
            string clean = CleanFileName(c.Q("name", "file"));
            string ext = Path.GetExtension(clean);
            CheckExtension(ext);

            int maxMB = SysSettings.Int("uploadMaxMB");
            long maxBytes = (long)maxMB * 1024L * 1024L;
            var req = c.Http.Request;
            if (req.ContentLength64 > maxBytes)
                throw new ApiException(413, "File quá lớn (tối đa " + maxMB + " MB).");

            Directory.CreateDirectory(root);
            string dest = SafePath(root, clean);
            if (dest == null) throw new ApiException(400, "Tên file không hợp lệ.");
            if (File.Exists(dest))
            {
                string stem = Path.GetFileNameWithoutExtension(clean);
                string stamped = CleanFileName(stem + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ext);
                dest = SafePath(root, stamped);
                if (dest == null) throw new ApiException(400, "Tên file không hợp lệ.");
                if (File.Exists(dest))
                {
                    stamped = CleanFileName(stem + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 4) + ext);
                    dest = SafePath(root, stamped);
                }
            }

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
                        if (n > maxBytes) throw new ApiException(413, "File quá lớn (tối đa " + maxMB + " MB).");
                        fs.Write(buf, 0, r);
                    }
                }
                if (n == 0) throw new ApiException(400, "File trống (0 byte).");
                File.Move(tmp, dest);
            }
            finally
            {
                if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
            }

            string finalName = Path.GetFileName(dest);
            c.Audit("Tải file lên server", finalName + " (" + n + " byte → " + root + ")");
            return Json.Obj("ok", true, "name", finalName, "size", n, "dir", root);
        }

        static object Download(Ctx c)
        {
            string root = RootDir();
            string full = SafePath(root, c.Q("name"));
            if (full == null || !File.Exists(full) || full.EndsWith(".up", StringComparison.OrdinalIgnoreCase))
                throw new ApiException(404, "Không tìm thấy file.");
            string ext = Path.GetExtension(full);
            string mime;
            if (!MimeMap.TryGetValue(ext, out mime)) mime = "application/octet-stream";
            bool view = c.Q("view") == "1" && ImageExt.Contains(ext);
            return new FileResult
            {
                Path = full,
                ContentType = mime,
                FileName = view ? null : Path.GetFileName(full)
            };
        }

        static object Delete(Ctx c)
        {
            string root = RootDir();
            string full = SafePath(root, c.Q("name"));
            if (full == null || !File.Exists(full) || full.EndsWith(".up", StringComparison.OrdinalIgnoreCase))
                throw new ApiException(404, "Không tìm thấy file.");
            string name = Path.GetFileName(full);
            File.Delete(full);
            c.Audit("Xóa file đã tải lên", name);
            return Json.Obj("ok", true, "name", name);
        }
    }
}
