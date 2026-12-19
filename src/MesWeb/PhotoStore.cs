using System;
using System.Configuration;
using System.Data;
using System.IO;
using System.Text.RegularExpressions;

namespace MesWeb
{
    /// <summary>
    /// Kho ảnh dùng chung của MES (26/11/2026). Mọi ảnh lưu theo 1 quy tắc:
    ///     &lt;Root&gt;\&lt;Mục&gt;\&lt;năm&gt;\&lt;tháng&gt;\&lt;tiền tố&gt;_&lt;yyyyMMdd_HHmmss&gt;_&lt;6 ký tự&gt;.jpg
    /// Root = AppSettings "AnhDir" (không ghi: thư mục MES_Anh cùng ổ với "PhotoDir" cũ, hoặc E:\ / D:\MES_Anh).
    /// Mục MỚI: chỉ cần gọi Save("TenMucMoi", …) – thư mục tự tạo; đọc / xóa / dọn ảnh quá hạn dùng chung, không sửa code nơi khác.
    /// Mọi ảnh tải lên PHẢI đi qua Save để có dấu ngày giờ (PhotoStamp; lỗi đóng dấu thì lưu ảnh gốc + ghi nhật ký).
    /// DB chỉ lưu đường dẫn TƯƠNG ĐỐI (vd. CheckSheet\2026\11\S1_….jpg).
    /// </summary>
    internal static class PhotoStore
    {
        public const int MaxBytes = 4 * 1024 * 1024;

        // ---- các mục đang dùng (tên thư mục con dưới Root)
        public const string BoDemShot = "BoDemShot";          // ảnh bộ đếm shot khuôn (+ ảnh vùng số _so.jpg)
        public const string CheckSheet = "CheckSheet";        // ảnh hạng mục check sheet
        public const string XuLyBatThuong = "XuLyBatThuong";  // ảnh sau khi xử lý việc bất thường (từ check sheet)
        public const string LoiDuc = "LoiDuc";                // ảnh lỗi đúc / phế

        static string _root;
        /// <summary>Thư mục gốc chứa mọi ảnh.</summary>
        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                string d = ConfigurationManager.AppSettings["AnhDir"];
                if (string.IsNullOrWhiteSpace(d))
                {
                    string old = ConfigurationManager.AppSettings["PhotoDir"];
                    string parent = null;
                    try { if (!string.IsNullOrWhiteSpace(old)) parent = Path.GetDirectoryName(Path.GetFullPath(old.Trim())); } catch { }
                    d = parent != null ? Path.Combine(parent, "MES_Anh")
                      : Directory.Exists(@"E:\") ? @"E:\MES_Anh"
                      : Directory.Exists(@"D:\") ? @"D:\MES_Anh"
                      : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\Data\Anh"));
                }
                return _root = Path.GetFullPath(d.Trim());
            }
        }

        static readonly Regex CategoryRx = new Regex("^[A-Za-z0-9]{1,30}$");
        static readonly Regex PrefixRx = new Regex("[^A-Za-z0-9_-]");

        /// <summary>Lưu ảnh JPEG (data URL) vào mục <paramref name="category"/>. Trả đường dẫn tương đối, null nếu dataUrl trống.
        /// <paramref name="prefix"/>: phần đầu tên file nói ảnh của cái gì (vd. "K12_K" = khuôn 12 lúc lắp); <paramref name="at"/>: thời điểm của ảnh (mặc định bây giờ).</summary>
        public static string Save(string category, string dataUrl, string prefix, string stampText, DateTime? at = null)
        {
            if (string.IsNullOrEmpty(dataUrl)) return null;
            int i = dataUrl.IndexOf("base64,", StringComparison.Ordinal);
            byte[] data;
            try { data = Convert.FromBase64String(i >= 0 ? dataUrl.Substring(i + 7) : dataUrl); }
            catch (FormatException) { throw new ApiException(400, "Ảnh gửi lên không hợp lệ."); }
            if (data.Length < 100 || data[0] != 0xFF || data[1] != 0xD8) throw new ApiException(400, "Ảnh phải là JPEG.");
            if (data.Length > MaxBytes) throw new ApiException(413, "Ảnh quá lớn.");
            string rel = NewPath(category, prefix, at ?? DateTime.Now);
            try { data = PhotoStamp.Apply(data, stampText); }
            catch (Exception ex) { Program.Log("Ảnh: không đóng dấu được (" + rel + "), lưu ảnh gốc: " + ex.Message); }
            Write(rel, data);
            return rel;
        }

        /// <summary>Đường dẫn tương đối cho ảnh mới: Mục\yyyy\MM\tiền tố_yyyyMMdd_HHmmss_xxxxxx.jpg</summary>
        public static string NewPath(string category, string prefix, DateTime at)
        {
            if (category == null || !CategoryRx.IsMatch(category)) throw new ArgumentException("Tên mục ảnh không hợp lệ: " + category);
            prefix = PrefixRx.Replace(prefix ?? "", "");
            if (prefix.Length > 60) prefix = prefix.Substring(0, 60);
            return Path.Combine(category, at.ToString("yyyy"), at.ToString("MM"),
                                (prefix == "" ? "" : prefix + "_") + at.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".jpg");
        }

        /// <summary>Ghi dữ liệu (đã kiểm tra) vào đường dẫn tương đối – vd. ảnh phụ cạnh ảnh chính.</summary>
        public static void Write(string rel, byte[] data)
        {
            string full = Full(rel);
            if (full == null) throw new ApiException(400, "Đường dẫn ảnh không hợp lệ.");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, data);
            }
            catch (Exception ex) { Program.Log("Ảnh: không lưu được vào " + Root + ": " + ex.Message); throw new ApiException(500, "Không lưu được ảnh – xem nhật ký máy chủ."); }   // 03/12/2026: không lộ đường dẫn
        }

        /// <summary>Đường dẫn đầy đủ (chỉ trong Root), null nếu không hợp lệ.</summary>
        public static string Full(string rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return null;
            try
            {
                string full = Path.GetFullPath(Path.Combine(Root, rel));
                return full.StartsWith(Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? full : null;
            }
            catch { return null; }
        }

        /// <summary>Đọc ảnh; null nếu không còn (đã dọn / bị xóa).</summary>
        public static byte[] Read(string rel)
        {
            string full = Full(rel);
            return full != null && File.Exists(full) ? File.ReadAllBytes(full) : null;
        }

        /// <summary>Kết quả API ảnh; không còn ảnh => 404 với <paramref name="missing"/>.</summary>
        public static RawResult Send(string rel, string missing = "Ảnh không còn (đã quá thời gian lưu hoặc bị xóa).")
        {
            var b = Read(rel);
            if (b == null) throw new ApiException(404, missing);
            return new RawResult { Data = b, ContentType = "image/jpeg" };
        }

        public static void Delete(string rel)
        {
            string full = Full(rel);
            if (full != null) try { File.Delete(full); } catch { }
        }

        // ================================================================== dọn ảnh quá hạn (mọi mục)
        static System.Threading.Timer _cleanup;
        static int _cleanBusy;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _cleanup; _cleanup = null; if (t != null) t.Dispose(); }
        public static void StartCleanup()
        {
            _cleanup = new System.Threading.Timer(_ => CleanOld(), null, TimeSpan.FromMinutes(5), TimeSpan.FromHours(24));
        }

        /// <summary>Xóa ảnh cũ hơn PhotoKeepYears năm (mặc định 3) trong mọi mục; ảnh vùng số (_so.jpg) giữ lại để đối chiếu số đếm.</summary>
        static void CleanOld()
        {
            if (System.Threading.Interlocked.Exchange(ref _cleanBusy, 1) == 1) return;
            try
            {
                double years = InjectionCollector.Core.SysSettings.Num("photoKeepYears");   // Cài đặt hệ thống (26/11/2026; trước: PhotoKeepYears trong config)
                if (!Directory.Exists(Root)) return;
                DateTime limit = DateTime.Now.AddDays(-Math.Round(years * 365.25));
                int n = 0;
                foreach (var f in Directory.EnumerateFiles(Root, "*.jpg", SearchOption.AllDirectories))
                    if (!f.EndsWith("_so.jpg", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTime(f) < limit) { try { File.Delete(f); n++; } catch { } }
                if (n > 0) Program.Log("Ảnh: đã xóa " + n + " ảnh cũ hơn " + years + " năm.");
            }
            catch (Exception ex) { Program.Log("Ảnh: lỗi dọn ảnh cũ: " + ex.Message); }
            finally { System.Threading.Interlocked.Exchange(ref _cleanBusy, 0); }
        }

        // ================================================================== chuyển ảnh theo cách lưu cũ (1 lần, lúc khởi động)
        /// <summary>
        /// Trước 26/11/2026: mọi ảnh trong "PhotoDir" (D:\MES_AnhBoDem), bộ đếm ở yyyy\MM\, check sheet + xử lý ở CS\yyyy\MM\, lỗi đúc ở Loi\yyyy\MM\.
        /// Chuyển file sang Root\Mục\yyyy\MM\ (giữ tên file) và sửa đường dẫn trong DB. Chạy lại không đổi gì; lỗi từng ảnh chỉ ghi nhật ký.
        /// </summary>
        public static void MigrateOld()
        {
            string oldRoot = ConfigurationManager.AppSettings["PhotoDir"];
            try { oldRoot = string.IsNullOrWhiteSpace(oldRoot) ? null : Path.GetFullPath(oldRoot.Trim()); } catch { oldRoot = null; }
            int moved = 0, rows = 0, lost = 0;
            // bảng, cột khóa, cột đường dẫn, điều kiện chọn dòng, mục
            var jobs = new[] {
                new[] { "MoldCounter", "Id", "PhotoFile", "1 = 1", BoDemShot },
                new[] { "MoldCounter", "Id", "CropFile", "1 = 1", BoDemShot },
                new[] { "CsPhoto", "Id", "FileName", "SlotKey <> 'ACT'", CheckSheet },
                new[] { "CsPhoto", "Id", "FileName", "SlotKey = 'ACT'", XuLyBatThuong },
                new[] { "Reject", "Id", "PhotoFile", "1 = 1", LoiDuc },
            };
            foreach (var j in jobs)
            {
                DataTable t;
                try
                {
                    if (Sql.Scalar("SELECT COL_LENGTH(N'dbo." + j[0] + "', N'" + j[2] + "')") is DBNull) continue;     // chưa cài bảng / cột
                    t = Sql.Query("SELECT " + j[1] + ", " + j[2] + " FROM dbo." + j[0] + " WHERE " + j[2] + " IS NOT NULL AND " + j[2] + " NOT LIKE @p AND " + j[3],
                                  "@p", j[4] + "\\%");
                }
                catch (Exception ex) { Program.Log("Ảnh: không đọc được " + j[0] + "." + j[2] + " để chuyển thư mục: " + ex.Message); continue; }
                foreach (DataRow r in t.Rows)
                {
                    string oldRel = Convert.ToString(r[1]);
                    string rest = oldRel;
                    foreach (var p in new[] { "CS\\", "Loi\\" })
                        if (rest.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { rest = rest.Substring(p.Length); break; }
                    string newRel = Path.Combine(j[4], rest);
                    try
                    {
                        string dst = Full(newRel);
                        if (dst == null) continue;
                        if (!File.Exists(dst))
                        {
                            string src = null;
                            foreach (var b in new[] { oldRoot, Root })
                            {
                                if (b == null) continue;
                                string s = Path.GetFullPath(Path.Combine(b, oldRel));
                                if (s.StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(s)) { src = s; break; }
                            }
                            if (src != null)
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                                File.Move(src, dst); moved++;
                            }
                            else lost++;            // ảnh đã bị dọn trước đó: vẫn sửa đường dẫn cho đúng quy tắc
                        }
                        rows += Sql.Exec("UPDATE dbo." + j[0] + " SET " + j[2] + " = @n WHERE " + j[1] + " = @id AND " + j[2] + " = @o",
                                         "@n", newRel, "@id", r[0], "@o", oldRel);
                    }
                    catch (Exception ex) { Program.Log("Ảnh: không chuyển được " + oldRel + " → " + newRel + ": " + ex.Message); }
                }
            }
            if (moved + rows > 0)
                Program.Log("Ảnh: đã chuyển " + moved + " file sang " + Root + " (mục\\năm\\tháng), sửa " + rows + " đường dẫn trong DB" + (lost > 0 ? ", " + lost + " ảnh đã không còn" : "") + ".");
            // thư mục cũ chỉ còn thư mục rỗng => xóa
            if (oldRoot != null && !string.Equals(oldRoot.TrimEnd('\\'), Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && Directory.Exists(oldRoot))
            {
                try
                {
                    if (Directory.GetFiles(oldRoot, "*", SearchOption.AllDirectories).Length == 0) { Directory.Delete(oldRoot, true); Program.Log("Ảnh: đã xóa thư mục cũ rỗng " + oldRoot + "."); }
                    else Program.Log("Ảnh: thư mục cũ " + oldRoot + " còn file không có trong DB – giữ lại để kiểm tra tay.");
                }
                catch (Exception ex) { Program.Log("Ảnh: không xóa được thư mục cũ " + oldRoot + ": " + ex.Message); }
            }
        }
    }
}
