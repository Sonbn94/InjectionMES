using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;

namespace MesWeb
{
    /// <summary>
    /// Báo cáo shot khuôn gửi khách hàng (21/11/2026) – điền số đọc bộ đếm (MoldCounter) vào CHÍNH file Excel của khách,
    /// giữ nguyên bố cục / định dạng / công thức / ảnh. 3 mẫu (Data\Mold Counter Form):
    ///   SAMKWANG – lưu 1 file / tháng (&lt;KH&gt;\yyyy-MM\KB shot Samkwang MM.yyyy.xlsx, chỉ giữ sheet SHOT của tháng đó),
    ///              mỗi ngày 1 sheet "SHOT MM (DD)" (chép sheet hôm trước, Shot hôm qua = Shot hiện tại cũ, ảnh cắt số bộ đếm vào cột NOTE);
    ///   SEOWON   – mỗi tháng 1 sheet "MM.yyyy", mỗi khuôn 3 dòng, cột ngày 1..31 (ô Shot ngày = số đọc − cộng dồn hôm trước);
    ///   UIL      – 1 sheet cả năm, mỗi ngày 2 cột Day / Counter, chỉ điền các dòng Location = KB.
    /// Khuôn khớp theo Asset No = Mold.AssetCode. Số liệu ngày D = số đọc có trong khoảng (giờ chốt ngày D−1, giờ chốt ngày D];
    /// khuôn không có số đọc trong khoảng đó giữ số hôm trước. Shot cộng dồn = Mold.ShotOffset + số trên bộ đếm (Database\27_BaoCaoShotKhachHang.sql).
    /// Thư mục (ShotReportDir, mặc định E:\MES_BaoCaoShot): &lt;KH&gt;\Goc\ (file khách nạp lên), &lt;KH&gt;\yyyy-MM\ (file tháng + ngay.txt), &lt;KH&gt;\yyyy-MM\BanCu\ (bản cũ trước mỗi lần ghi đè, giữ theo shotReportKeepDays) và &lt;KH&gt;\yyyy-MM-dd\ (file đã tạo theo ngày).
    /// File gốc để tạo ngày D = file mới nhất (đã tạo hoặc nạp lên) có ngày ≤ D (Samkwang ưu tiên file tháng hiện tại hoặc file mới hơn).
    /// </summary>
    internal static class ShotReportApi
    {
        internal class Cust { public string Id, Name, Kind, FilePattern, MonthPattern; }
        static readonly Cust[] Custs =
        {
            new Cust { Id = "SAMKWANG", Name = "Samkwang", Kind = "daily", FilePattern = "KB shot Samkwang {0:dd.MM.yyyy}.xlsx", MonthPattern = "KB shot Samkwang {0:MM.yyyy}.xlsx" },
            new Cust { Id = "SEOWON", Name = "Seowon", Kind = "monthly", FilePattern = "KB shot Seowon {0:dd.MM.yyyy}.xlsx" },
            new Cust { Id = "UIL", Name = "UIL", Kind = "yearly", FilePattern = "UIL Deflashing_Shot_Total.xlsx" },
        };
        static bool Monthly(Cust k) { return k.MonthPattern != null; }
        const long MaxGap = 100000;           // số đọc mới hơn số trong file tối đa bấy nhiêu shot mới tự nhận phần cộng trước
        const long MaxUpload = 200L * 1024 * 1024;
        static int KeepDays { get { return InjectionCollector.Core.SysSettings.Int("shotReportKeepDays"); } }   // giữ file đã tạo (luôn giữ bản mới nhất) – Cài đặt hệ thống
        static readonly object Lock = new object();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static Timer _timer;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static DateTime _cleaned;

        static string _root;
        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                string d = ConfigurationManager.AppSettings["ShotReportDir"];
                if (string.IsNullOrWhiteSpace(d))
                    d = Directory.Exists(@"E:\") ? @"E:\MES_BaoCaoShot"
                      : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\Data\BaoCaoShot"));
                return _root = d;
            }
        }

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/shotreport/list", Role.Supervisor, List);
            w.Map("POST", "/api/shotreport/make", Role.Supervisor, c => Make(c));
            w.Map("GET", "/api/shotreport/file", Role.Supervisor, FileGet);
            w.Map("POST", "/api/shotreport/offset", Role.Supervisor, SetOffset);
            // chỉ Quản trị (không gắn chức năng – Access.RouteMap chỉ gắn "/api/shotreport/")
            w.Map("POST", "/api/shotreport-admin/settings", Role.Admin, SaveSettings);
            w.MapRaw("POST", "/api/shotreport-admin/base", Role.Admin, UploadBase);
        }

        static Cust CustOf(string id)
        {
            var k = Custs.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (k == null) throw new ApiException(400, "Khách hàng không hợp lệ.");
            return k;
        }

        // ================================================================== cài đặt
        internal class Settings { public TimeSpan Cutoff = new TimeSpan(8, 0, 0); public bool Auto = true; }

        static Settings LoadSettings()
        {
            var s = new Settings();
            try
            {
                var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'ShotReport'") as string;
                var j = string.IsNullOrEmpty(v) ? null : InjectionCollector.Core.MiniJson.Parse(v) as Dictionary<string, object>;
                if (j != null)
                {
                    TimeSpan t;
                    if (TimeSpan.TryParse(InjectionCollector.Core.MiniJson.Str(j, "cutoff", "08:00"), Inv, out t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1)) s.Cutoff = t;
                    object a; if (j.TryGetValue("auto", out a) && a is bool) s.Auto = (bool)a;
                }
            }
            catch (Exception) { }
            return s;
        }

        static object SaveSettings(Ctx c)
        {
            TimeSpan t;
            if (!TimeSpan.TryParse(c.Need("cutoff"), Inv, out t) || t < TimeSpan.Zero || t >= TimeSpan.FromDays(1)) throw new ApiException(400, "Giờ chốt không hợp lệ (HH:mm).");
            bool auto = c.S("auto") == "true";
            string json = Json.Write(Json.Obj("cutoff", t.ToString(@"hh\:mm"), "auto", auto));
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'ShotReport'; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'ShotReport', @v, SYSDATETIME(), @u);",
                     "@v", json, "@u", c.Session.UserName);
            c.Audit("Báo cáo shot KH: cài đặt", json);
            return List(c);
        }

        // ================================================================== thư mục / file
        static string CustDir(Cust k) { return Path.Combine(Root, k.Name); }
        static string OutPath(Cust k, DateTime d) { return Path.Combine(CustDir(k), Monthly(k) ? d.ToString("yyyy-MM") : d.ToString("yyyy-MM-dd"), string.Format(Inv, Monthly(k) ? k.MonthPattern : k.FilePattern, d)); }

        internal class FileInfoX { public string Path; public DateTime Date; public bool Uploaded; public DateTime Mtime; }

        static DateTime? ReadNgay(string dir)
        {
            string nf = Path.Combine(dir, "ngay.txt");
            if (!File.Exists(nf)) return null;
            try
            {
                DateTime d;
                return DateTime.TryParseExact(File.ReadAllText(nf, Encoding.UTF8).Trim(), "yyyy-MM-dd", Inv, DateTimeStyles.None, out d) ? d : (DateTime?)null;
            }
            catch { return null; }
        }

        static List<FileInfoX> Files(Cust k)
        {
            var list = new List<FileInfoX>();
            string dir = CustDir(k);
            if (!Directory.Exists(dir)) return list;
            string goc = Path.Combine(dir, "Goc");
            if (Directory.Exists(goc))
                foreach (var f in Directory.GetFiles(goc, "*.xlsx"))
                {
                    if (!string.Equals(Path.GetExtension(f), ".xlsx", StringComparison.OrdinalIgnoreCase)) continue;
                    DateTime d;
                    if (DateTime.TryParseExact(Path.GetFileName(f).Substring(0, Math.Min(10, Path.GetFileName(f).Length)), "yyyy-MM-dd", Inv, DateTimeStyles.None, out d))
                        list.Add(new FileInfoX { Path = f, Date = d, Uploaded = true, Mtime = File.GetLastWriteTime(f) });
                }
            foreach (var sub in Directory.GetDirectories(dir))
            {
                string subName = Path.GetFileName(sub);
                DateTime d;
                if (DateTime.TryParseExact(subName, "yyyy-MM-dd", Inv, DateTimeStyles.None, out d))
                {
                    var f = Directory.GetFiles(sub, "*.xlsx").FirstOrDefault(x => string.Equals(Path.GetExtension(x), ".xlsx", StringComparison.OrdinalIgnoreCase));
                    if (f != null) list.Add(new FileInfoX { Path = f, Date = d, Uploaded = false, Mtime = File.GetLastWriteTime(f) });
                }
                else if (DateTime.TryParseExact(subName, "yyyy-MM", Inv, DateTimeStyles.None, out d))
                {
                    var f = Directory.GetFiles(sub, "*.xlsx").FirstOrDefault(x => string.Equals(Path.GetExtension(x), ".xlsx", StringComparison.OrdinalIgnoreCase));
                    if (f == null) continue;
                    DateTime mtime = File.GetLastWriteTime(f);
                    DateTime? nd = ReadNgay(sub);
                    DateTime eom = new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
                    list.Add(new FileInfoX { Path = f, Date = nd ?? (mtime.Date < eom ? mtime.Date : eom), Uploaded = false, Mtime = mtime });
                }
            }
            return list;
        }

        static FileInfoX BaseFor(Cust k, DateTime d)
        {
            string mp = Monthly(k) ? OutPath(k, d) : null;
            return Files(k).Where(f => f.Date <= d || (mp != null && string.Equals(f.Path, mp, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => f.Date).ThenByDescending(f => f.Mtime).FirstOrDefault();
        }

        static object List(Ctx c)
        {
            var s = LoadSettings();
            var custs = new List<object>();
            foreach (var k in Custs)
            {
                var files = Files(k).OrderByDescending(f => f.Date).ThenByDescending(f => f.Mtime).Take(60)
                    .Select(f => (object)Json.Obj("date", f.Date, "uploaded", f.Uploaded, "name", Path.GetFileName(f.Path),
                                                   "size", new FileInfo(f.Path).Length, "at", f.Mtime)).ToList();
                custs.Add(Json.Obj("id", k.Id, "name", k.Name, "kind", k.Kind, "files", files));
            }
            return Json.Obj("custs", custs, "cutoff", s.Cutoff.ToString(@"hh\:mm"), "auto", s.Auto, "dir", Root);
        }

        static object FileGet(Ctx c)
        {
            var k = CustOf(c.Q("cust"));
            DateTime d = c.QDate("date", DateTime.Today).Date;
            bool up = c.Q("uploaded") == "1";
            var f = Files(k).Where(x => x.Date == d && x.Uploaded == up).OrderByDescending(x => x.Mtime).FirstOrDefault();
            if (f == null && !up && Monthly(k))
            {
                string mp = OutPath(k, d);
                if (File.Exists(mp)) f = new FileInfoX { Path = mp, Date = d };
            }
            if (f == null) throw new ApiException(404, "Chưa có file " + k.Name + " ngày " + d.ToString("dd/MM/yyyy") + ".");
            string name = up ? Path.GetFileName(f.Path).Substring(Math.Min(12, Path.GetFileName(f.Path).Length)) : Path.GetFileName(f.Path);
            return new RawResult { Data = File.ReadAllBytes(f.Path), ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName = name };
        }

        /// <summary>POST /api/shotreport-admin/base?cust=&amp;name=&amp;date= – thân là file .xlsx của khách (đã có số tới ngày date).</summary>
        static object UploadBase(Ctx c)
        {
            var k = CustOf(c.Q("cust"));
            string name = Path.GetFileName(c.Q("name") ?? "file.xlsx");
            if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) throw new ApiException(400, "Chỉ nhận file Excel .xlsx.");
            var req = c.Http.Request;
            if (req.ContentLength64 > MaxUpload) throw new ApiException(413, "File quá lớn (tối đa 200 MB).");
            DateTime d;
            var m = Regex.Match(name, @"(\d{1,2})\.(\d{1,2})\.(\d{4})");
            if (!(m.Success && DateTime.TryParseExact(m.Groups[1].Value.PadLeft(2, '0') + "." + m.Groups[2].Value.PadLeft(2, '0') + "." + m.Groups[3].Value, "dd.MM.yyyy", Inv, DateTimeStyles.None, out d)))
                d = c.QDate("date", DateTime.Today).Date;
            string dir = Path.Combine(CustDir(k), "Goc");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, d.ToString("yyyy-MM-dd") + "__" + name);
            string tmp = path + ".up";
            long n = 0;
            using (var fs = new FileStream(tmp, FileMode.Create))
            {
                var buf = new byte[81920]; int r;
                while ((r = req.InputStream.Read(buf, 0, buf.Length)) > 0)
                {
                    n += r;
                    if (n > MaxUpload) { fs.Close(); File.Delete(tmp); throw new ApiException(413, "File quá lớn (tối đa 200 MB)."); }
                    fs.Write(buf, 0, r);
                }
            }
            try
            {
                lock (Lock)
                {
                    var p = XlsxPkg.Load(tmp);                         // kiểm tra đúng là file Excel + đúng mẫu của khách
                    var wb = p.Doc("xl/workbook.xml");
                    var sheets = p.Sheets(wb);
                    string err = CheckTemplate(k, sheets);
                    if (err != null) throw new ApiException(400, err);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) try { File.Delete(tmp); } catch { } }
            c.Audit("Báo cáo shot KH: nạp file gốc", k.Name + ": " + name + " (" + n + " byte, ngày " + d.ToString("dd/MM/yyyy") + ")");
            return Json.Obj("ok", true, "date", d);
        }

        static string CheckTemplate(Cust k, List<XlsxPkg.SheetRef> sheets)
        {
            if (k.Kind == "daily" && !sheets.Any(s => DailyDate(s.Name, DateTime.Today) != null)) return "File không có sheet dạng \"SHOT MM (DD)\" – không phải mẫu Samkwang.";
            if (k.Kind == "monthly" && !sheets.Any(s => Regex.IsMatch(s.Name.Trim(), @"^\d{2}\.\d{4}$"))) return "File không có sheet dạng \"MM.yyyy\" – không phải mẫu Seowon.";
            if (k.Kind == "yearly" && UilSheet(sheets) == null) return "File không có sheet \"RUBBER,INECTION\" – không phải mẫu UIL.";
            return null;
        }

        static object SetOffset(Ctx c)
        {
            int mold = int.Parse(c.Need("mold"), Inv);
            string s = (c.S("offset") ?? "").Replace(".", "").Replace(",", "").Trim();
            long? off = null;
            if (s != "") { long v; if (!long.TryParse(s, NumberStyles.None, Inv, out v)) throw new ApiException(400, "Phần cộng trước không hợp lệ."); off = v; }
            EnsureColumns();
            // áp dụng từ lần "bộ đếm đã thay / về 0" gần nhất (nếu có) – tức là cho bộ đếm đang lắp trên khuôn
            Sql.Exec("UPDATE dbo.Mold SET ShotOffset = @o, ShotOffsetAt = CASE WHEN @o IS NULL THEN NULL ELSE " +
                     "ISNULL((SELECT MAX(ReadAt) FROM dbo.MoldCounter WHERE MoldId = @k AND IsReset = 1), '2000-01-01') END WHERE MoldId = @k",
                     "@o", (object)off, "@k", mold);
            c.Audit("Báo cáo shot KH: phần cộng trước bộ đếm", "Khuôn " + mold + " = " + (off.HasValue ? off.Value.ToString(Inv) : "(xóa)"));
            return Json.Obj("ok", true);
        }

        static void EnsureColumns()
        {
            if (Sql.Scalar("SELECT COL_LENGTH(N'dbo.Mold', N'ShotOffset')") is DBNull)
                throw new ApiException(503, "Chưa cài Database\\27_BaoCaoShotKhachHang.sql.");
        }

        // ================================================================== dữ liệu MES
        internal class Rd { public int Id; public DateTime At; public long V; public bool Reset; public string Kind, Crop; }

        internal class Track
        {
            public int MoldId; public string Code; public long? Off; public DateTime? OffAt; public bool Dirty;
            public DateTime? PendingResetAt; public bool PendingResetWarned;
            public readonly List<Rd> R = new List<Rd>();

            public List<Rd> Window(DateTime a, DateTime b) { return R.Where(x => x.At > a && x.At <= b).ToList(); }

            /// <summary>Shot cộng dồn ứng với một số đọc: phần cộng trước + số trên bộ đếm; gặp "bộ đếm đã thay / về 0" thì cộng tiếp từ số cộng dồn trước đó.</summary>
            public long Cum(Rd target)
            {
                long off = Off ?? 0; long? prev = null; long? prevRaw = null;
                foreach (var x in R)
                {
                    if (OffAt.HasValue && x.At < OffAt.Value && x != target) continue;
                    // 03/12/2026: phòng hờ chỉ reset khi số đọc nhỏ hơn số thô của lần đọc trước
                    if (x.Reset && prev.HasValue && prevRaw.HasValue && x.V < prevRaw.Value) off = prev.Value;
                    long c = off + x.V;
                    if (x == target) return c;
                    prev = c; prevRaw = x.V;
                }
                return off + target.V;
            }
        }

        static Dictionary<string, Track> LoadTracks(DateTime upTo)
        {
            EnsureColumns();
            bool crop = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldCounter', N'CropFile')") is DBNull ? false : true;
            var t = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
            var byId = new Dictionary<int, Track>();
            foreach (DataRow r in Sql.Query("SELECT MoldId, Code, AssetCode, ShotOffset, ShotOffsetAt, Active FROM dbo.Mold WHERE AssetCode IS NOT NULL AND AssetCode <> '' ORDER BY Active, MoldId").Rows)
            {
                var k = new Track { MoldId = (int)r["MoldId"], Code = r["Code"] as string,
                                    Off = r["ShotOffset"] is DBNull ? (long?)null : Convert.ToInt64(r["ShotOffset"]),
                                    OffAt = r["ShotOffsetAt"] is DBNull ? (DateTime?)null : (DateTime)r["ShotOffsetAt"] };
                t[Norm((string)r["AssetCode"])] = k;                    // khuôn đang dùng ghi sau → ưu tiên khi trùng mã
                byId[k.MoldId] = k;
            }
            foreach (DataRow r in Sql.Query("SELECT r.Id, r.MoldId, r.ReadAt, r.CounterValue, r.IsReset, r.Status, r.Kind, " + (crop ? "r.CropFile" : "CAST(NULL AS nvarchar(260))") + " AS CropFile " +
                                            "FROM dbo.MoldCounter r WHERE r.CounterValue IS NOT NULL AND r.ReadAt <= @t ORDER BY r.MoldId, r.ReadAt, r.Id", "@t", upTo).Rows)
            {
                Track k;
                if (!byId.TryGetValue((int)r["MoldId"], out k)) continue;
                if (k.PendingResetAt.HasValue) continue;
                bool reset = (bool)r["IsReset"];
                string st = r["Status"] as string;
                // 03/12/2026: bộ đếm về 0 chưa được Quản trị xác nhận -> giữ số trước khi reset
                if (reset && st != "Confirmed") { k.PendingResetAt = (DateTime)r["ReadAt"]; continue; }
                k.R.Add(new Rd { Id = (int)r["Id"], At = (DateTime)r["ReadAt"], V = Convert.ToInt64(r["CounterValue"]), Reset = reset,
                                 Kind = (string)r["Kind"], Crop = r["CropFile"] as string });
            }
            return t;
        }

        static string Norm(string a) { return (a ?? "").Trim().ToUpperInvariant(); }

        static Track Find(Dictionary<string, Track> t, string asset)
        {
            Track k;
            string a = Norm(asset);
            if (a == "") return null;
            if (t.TryGetValue(a, out k)) return k;
            if (a.Length > 2 && a.EndsWith("01") && t.TryGetValue(a.Substring(0, a.Length - 2), out k)) return k;   // tem QR có đuôi "01"
            return null;
        }

        internal class Upd { public long Cum, Raw; public string Expr; public Rd Last, Maint; public List<Rd> New; public string Warn; public bool NeedOffset; }

        static readonly Regex SumRx = new Regex(@"^\s*\+?\s*(\d+)(\s*\+\s*\d+)*\s*$");

        static List<long> Terms(string formula)
        {
            var list = new List<long>();
            if (formula == null || !SumRx.IsMatch(formula)) return list;
            foreach (Match m in Regex.Matches(formula, @"\d+")) list.Add(long.Parse(m.Value, Inv));
            return list;
        }

        /// <summary>
        /// Số mới cho 1 khuôn trong ngày. prevVal / prevFormula = Shot hiện tại hôm trước trong file khách.
        /// null = không có số đọc mới trong ngày (giữ số hôm trước).
        /// </summary>
        static Upd Compute(Track t, DateTime prevCut, DateTime cut, double? prevVal, string prevFormula)
        {
            var nw = t.Window(prevCut, cut);
            if (nw.Count == 0) return null;
            var last = nw[nw.Count - 1];
            var u = new Upd { New = nw, Last = last, Raw = last.V, Maint = nw.LastOrDefault(x => x.Kind == "Maint") };
            if (!t.Off.HasValue)
            {
                var first = nw[0];
                if (!prevVal.HasValue) { u.NeedOffset = true; u.Warn = "Chưa có phần cộng trước bộ đếm và ô hôm trước trống"; return u; }
                long pv = (long)Math.Round(prevVal.Value);
                long? off = null;
                if (first.Reset) off = pv;                                  // bộ đếm thay / về 0 trong ngày: cộng tiếp từ số hôm trước
                else
                {
                    var cands = Terms(prevFormula); cands.Add(pv);
                    long? best = null;
                    foreach (var x in cands) if (x <= first.V && first.V - x <= MaxGap && (!best.HasValue || x > best.Value)) best = x;
                    if (best.HasValue) off = pv - best.Value;
                }
                if (!off.HasValue)
                {
                    u.NeedOffset = true;
                    u.Warn = "Số bộ đếm " + first.V.ToString("N0", Vi) + " không khớp Shot hôm trước " + pv.ToString("N0", Vi) + " – cần nhập phần cộng trước bộ đếm";
                    return u;
                }
                t.Off = off; t.OffAt = first.At; t.Dirty = true;
            }
            u.Cum = t.Cum(last);
            u.Expr = Expr(prevFormula, u.Cum, last.V);
            if (prevVal.HasValue && u.Cum < prevVal.Value - 0.5) u.Warn = "Shot hiện tại " + u.Cum.ToString("N0", Vi) + " nhỏ hơn hôm trước " + ((long)prevVal.Value).ToString("N0", Vi);
            if (nw.Any(x => x.Reset)) u.Warn = (u.Warn == null ? "" : u.Warn + "; ") + "Bộ đếm đã thay / về 0 trong ngày";
            return u;
        }
        static readonly CultureInfo Vi = new CultureInfo("vi-VN");

        /// <summary>Công thức ô Shot hiện tại theo kiểu khách đang ghi: "phần trước + số bộ đếm" (giữ cách tách số của ô hôm trước nếu được), không có phần trước thì ghi số.</summary>
        static string Expr(string prevFormula, long cum, long raw)
        {
            long off = cum - raw;
            if (off == 0) return null;
            var terms = Terms(prevFormula);
            if (terms.Count >= 2)
            {
                long sum = terms.Sum();
                for (int i = terms.Count - 1; i >= 0; i--)
                    if (sum - terms[i] == off) { terms[i] = raw; return string.Join("+", terms.Select(x => x.ToString(Inv))); }
            }
            return off.ToString(Inv) + "+" + raw.ToString(Inv);
        }

        static void SaveOffsets(Dictionary<string, Track> tracks)
        {
            foreach (var t in tracks.Values.Distinct().Where(x => x.Dirty))
            {
                Sql.Exec("UPDATE dbo.Mold SET ShotOffset = @o, ShotOffsetAt = @a WHERE MoldId = @k AND ShotOffset IS NULL", "@o", t.Off, "@a", t.OffAt, "@k", t.MoldId);
                t.Dirty = false;
            }
        }

        // ================================================================== tạo báo cáo
        internal class Result
        {
            public int Rows, InMes, Updated;
            public readonly List<object> Warnings = new List<object>();
            public readonly List<string> Images = new List<string>();
            public string Sheet;
            public void Warn(string asset, string item, Track t, string msg, bool needOffset = false)
            { Warnings.Add(Json.Obj("asset", asset, "item", item, "moldId", t == null ? (object)null : t.MoldId, "mold", t == null ? null : t.Code, "msg", msg, "needOffset", needOffset)); }
        }

        static object Make(Ctx c)
        {
            var k = CustOf(c.Need("cust"));
            DateTime d;
            if (!DateTime.TryParse(c.Need("date"), Inv, DateTimeStyles.None, out d)) throw new ApiException(400, "Ngày không hợp lệ.");
            var res = Generate(k, d.Date, c.Session.UserName);
            c.Audit("Báo cáo shot KH: tạo", k.Name + " ngày " + d.ToString("dd/MM/yyyy") + ": " + res.Updated + " khuôn có số mới, " + res.Warnings.Count + " lưu ý");
            return Json.Obj("ok", true, "cust", k.Id, "date", d.Date, "file", Path.GetFileName(OutPath(k, d.Date)), "sheet", res.Sheet,
                            "rows", res.Rows, "inMes", res.InMes, "updated", res.Updated, "warnings", res.Warnings);
        }

        internal static Result Generate(Cust k, DateTime d, string user)
        {
            lock (Lock)
            {
                var bf = BaseFor(k, d);
                if (bf == null) throw new ApiException(400, "Chưa có file " + k.Name + " có ngày ≤ " + d.ToString("dd/MM/yyyy") + " – Quản trị nạp file khách gửi gần nhất trước.");
                var s = LoadSettings();
                DateTime cut = d + s.Cutoff, prevCut = cut.AddDays(-1);
                var tracks = LoadTracks(cut);
                var p = XlsxPkg.Load(bf.Path);
                var res = new Result();
                if (k.Kind == "daily") Samkwang(p, d, prevCut, cut, tracks, res);
                else if (k.Kind == "monthly") Seowon(p, d, prevCut, cut, tracks, res);
                else Uil(p, d, prevCut, cut, tracks, res);
                string outp = OutPath(k, d);
                string outDir = Path.GetDirectoryName(outp);
                Directory.CreateDirectory(outDir);
                foreach (var old in Directory.GetFiles(outDir, "*.xlsx"))
                    if (!string.Equals(old, outp, StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetExtension(old), ".xlsx", StringComparison.OrdinalIgnoreCase)) File.Delete(old);
                if (Monthly(k))
                {
                    string tmp = outp + ".tmp";
                    p.Save(tmp);
                    DateTime? prevD = ReadNgay(outDir);
                    if (File.Exists(outp))
                    {
                        string bakDir = Path.Combine(outDir, "BanCu");
                        Directory.CreateDirectory(bakDir);
                        DateTime mtime = File.GetLastWriteTime(outp);
                        DateTime oldD = prevD ?? mtime.Date;
                        string bakName = Path.GetFileNameWithoutExtension(outp) + " (" + oldD.ToString("dd.MM.yyyy", Inv) + " luc " + mtime.ToString("HHmm", Inv) + ").xlsx";
                        File.Copy(outp, Path.Combine(bakDir, bakName), true);
                        File.Delete(outp);
                    }
                    if (File.Exists(outp + ".bak")) File.Delete(outp + ".bak");
                    File.Move(tmp, outp);
                    DateTime curMax = d;
                    if (prevD.HasValue && prevD.Value > curMax) curMax = prevD.Value;
                    File.WriteAllText(Path.Combine(outDir, "ngay.txt"), curMax.ToString("yyyy-MM-dd", Inv), new UTF8Encoding(false));
                }
                else p.Save(outp);
                SaveOffsets(tracks);
                Program.Log("Báo cáo shot " + k.Name + " ngày " + d.ToString("dd/MM/yyyy") + " (" + user + ", gốc " + Path.GetFileName(bf.Path) + "): " + res.Updated + "/" + res.Rows + " khuôn có số mới.");
                return res;
            }
        }

        static void AddCommon(Result res, string asset, string item, Track t)
        {
            res.Rows++;
            if (t == null) { if (!string.IsNullOrWhiteSpace(asset)) res.Warn(asset, item, null, "Không có khuôn mang mã tài sản này trong MES"); return; }
            res.InMes++;
        }

        // 03/12/2026: cảnh báo 1 lần/khuôn nếu có dòng về 0 chưa được Quản trị xác nhận trong kỳ
        static void WarnPendingReset(Result res, string asset, string item, Track t, DateTime cut)
        {
            if (t == null || t.PendingResetWarned || !t.PendingResetAt.HasValue || t.PendingResetAt.Value > cut) return;
            t.PendingResetWarned = true;
            res.Warn(asset, item, t, "Bộ đếm về 0 lúc " + t.PendingResetAt.Value.ToString("dd/MM HH:mm") + " chờ Quản trị xác nhận – giữ số cũ");
        }

        // ------------------------------------------------------------ SAMKWANG: 1 sheet / ngày
        static readonly Regex DailyRx = new Regex(@"^\s*SHOT\s*(\d{1,2})\s*\((\d{1,2})\)\s*$", RegexOptions.IgnoreCase);

        static DateTime? DailyDate(string name, DateTime around)
        {
            var m = DailyRx.Match(name ?? "");
            if (!m.Success) return null;
            int mo = int.Parse(m.Groups[1].Value), dd = int.Parse(m.Groups[2].Value);
            if (mo < 1 || mo > 12 || dd < 1 || dd > DateTime.DaysInMonth(around.Year, mo)) return null;
            var x = new DateTime(around.Year, mo, dd);
            if (x > around.AddDays(200)) x = x.AddYears(-1);
            return x;
        }

        static void Samkwang(XlsxPkg p, DateTime d, DateTime prevCut, DateTime cut, Dictionary<string, Track> tracks, Result res)
        {
            var wb = p.Doc("xl/workbook.xml");
            var sheets = p.Sheets(wb);
            var dated = sheets.Select(s => new { s, dt = DailyDate(s.Name, d) }).Where(x => x.dt.HasValue).ToList();
            if (dated.Any(x => x.dt.Value > d && x.dt.Value.Year == d.Year && x.dt.Value.Month == d.Month))
                res.Warn(null, null, null, "Đã có sheet các ngày sau – các sheet đó không tự tính lại");
            var prev = dated.Where(x => x.dt.Value < d).OrderByDescending(x => x.dt.Value).ThenByDescending(x => x.s.Index).FirstOrDefault();
            if (prev == null) throw new ApiException(400, "File gốc không có sheet SHOT của ngày trước " + d.ToString("dd/MM/yyyy") + ".");
            var same = dated.FirstOrDefault(x => x.dt.Value == d);
            string name = "SHOT " + d.ToString("MM") + " (" + d.ToString("dd") + ")";
            var target = CopySheet(p, wb, sheets, prev.s, same == null ? null : same.s, same == null ? name : same.s.Name, false);
            res.Sheet = target.Name;

            var doc = p.Doc(target.Part);
            var sst = p.SharedStrings;
            var rows = Cells.Rows(doc);
            // cột theo tiêu đề (dòng có "Asset")
            int hdr = rows.Where(r => r.Key <= 15).Select(r => r.Key).FirstOrDefault(r => r > 0 && rows[r].Elements(XlsxPkg.M + "c").Any(c => (Cells.Text(c, sst) ?? "").IndexOf("Asset", StringComparison.OrdinalIgnoreCase) >= 0));
            if (hdr == 0) throw new ApiException(400, "Không tìm thấy dòng tiêu đề (cột Asset No) trong sheet " + prev.s.Name + ".");
            Func<string, int, int> col = (text, def) =>
            {
                var c = rows[hdr].Elements(XlsxPkg.M + "c").FirstOrDefault(x => Regex.IsMatch((Cells.Text(x, sst) ?? "").Replace("\n", " "), text, RegexOptions.IgnoreCase));
                return c == null ? def : Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
            };
            int cItem = col(@"^\s*Item", 3), cAsset = col(@"Asset", 5), cPm = col(@"^\s*Shot PM", 7), cPmDate = col(@"PM Date", 8), cCur = col(@"Shot hiện tại", 9),
                cLeft = col(@"Shot chưa", 10), cStat = col(@"^\s*Status", 11), cNote = col(@"^\s*NOTE", 12), cProd = col(@"Shot sản", 14), cYest = col(@"Shot hôm qua", 15);

            // công thức gốc của nhóm công thức dùng chung (để đọc ngưỡng PM của ô Status)
            var shared = new Dictionary<string, string>();
            foreach (var f in doc.Descendants(XlsxPkg.M + "f"))
                if ((string)f.Attribute("t") == "shared" && f.Attribute("ref") != null && f.Attribute("si") != null) shared[(string)f.Attribute("si")] = f.Value;

            var pics = new List<Tuple<int, Rd>>();
            foreach (var kv in rows.Where(r => r.Key > hdr).OrderBy(r => r.Key))
            {
                var row = kv.Value;
                string asset = Cells.Text(Cells.Get(row, cAsset), sst);
                if (string.IsNullOrWhiteSpace(asset)) continue;
                string item = Cells.Text(Cells.Get(row, cItem), sst);
                var t = Find(tracks, asset);
                AddCommon(res, asset, item, t);
                WarnPendingReset(res, asset, item, t, cut);
                var cur = Cells.Get(row, cCur);
                var yest = Cells.Ensure(row, cYest, cur == null ? null : (string)cur.Attribute("s"));
                if (Cells.IsSharedMaster(yest) || Cells.IsSharedMaster(cur)) { res.Warn(asset, item, t, "Ô Shot hiện tại / hôm qua là công thức dùng chung – không điền tự động"); continue; }
                double? prevVal = Cells.Num(cur);
                string prevF = Cells.Formula(cur);
                Cells.CopyContent(cur, yest);                          // Shot hôm qua = Shot hiện tại của sheet hôm trước
                if (t != null)
                {
                    var u = Compute(t, prevCut, cut, prevVal, prevF);
                    if (u != null && u.NeedOffset) res.Warn(asset, item, t, u.Warn, true);
                    else if (u != null)
                    {
                        if (cur == null) cur = Cells.Ensure(row, cCur, (string)yest.Attribute("s"));
                        if (u.Expr == null) Cells.SetNum(cur, u.Cum); else Cells.SetFormula(cur, u.Expr, u.Cum);
                        res.Updated++;
                        if (u.Warn != null) res.Warn(asset, item, t, u.Warn);
                        if (u.Maint != null)
                        {
                            var pm = Cells.Get(row, cPm); var pmd = Cells.Get(row, cPmDate);
                            if (pm != null && !Cells.IsSharedMaster(pm)) Cells.SetNum(pm, t.Cum(u.Maint));
                            if (pmd != null && !Cells.IsSharedMaster(pmd)) Cells.SetNum(pmd, Math.Floor(Cells.Serial(u.Maint.At)));
                        }
                        var img = u.New.LastOrDefault(x => !string.IsNullOrEmpty(x.Crop));
                        if (img != null) pics.Add(Tuple.Create(kv.Key, img));
                    }
                }
                // giá trị lưu sẵn của các ô công thức trên dòng (Excel tính lại khi mở; xem trước trên điện thoại dùng số này)
                double vCur = Cells.Num(Cells.Get(row, cCur)) ?? 0, vYest = Cells.Num(yest) ?? 0, vPm = Cells.Num(Cells.Get(row, cPm)) ?? 0;
                var left = Cells.Get(row, cLeft); Cells.SetCached(left, vCur - vPm);
                Cells.SetCached(Cells.Get(row, cProd), vCur - vYest);
                var st = Cells.Get(row, cStat);
                if (st != null && st.Element(XlsxPkg.M + "f") != null)
                {
                    var f = st.Element(XlsxPkg.M + "f");
                    string ft = f.Value != "" ? f.Value : (f.Attribute("si") != null && shared.ContainsKey((string)f.Attribute("si")) ? shared[(string)f.Attribute("si")] : null);
                    string sv = StatusOf(ft, Cells.Num(left) ?? (vCur - vPm));
                    if (sv != null) Cells.SetCached(st, sv);
                }
            }
            // ô đếm PM / Cảnh báo / Dự báo, ô NOW()
            var counts = rows.Where(r => r.Key > hdr).Select(r => Cells.Text(Cells.Get(r.Value, cStat), sst)).Where(x => x != null).ToList();
            foreach (var c in doc.Descendants(XlsxPkg.M + "c").Where(x => x.Element(XlsxPkg.M + "f") != null).ToList())
            {
                string f = c.Element(XlsxPkg.M + "f").Value;
                var m = Regex.Match(f, @"^COUNTIF\(([A-Z]+)\d+:[A-Z]+\d+,""([^""]*)""\)$");
                if (m.Success && Cells.ColNum(m.Groups[1].Value) == cStat) Cells.SetCached(c, counts.Count(x => x == m.Groups[2].Value));
                else if (f.Trim().ToUpperInvariant() == "NOW()") Cells.SetCached(c, Cells.Serial(DateTime.Now));
            }
            if (pics.Count > 0) AddPictures(p, target.Part, doc, rows, cNote, pics, res);
            p.SetDoc(target.Part, doc);
            p.RemoveSheets(wb, s => { var dt = DailyDate(s.Name, d); return !dt.HasValue || (dt.Value.Year == d.Year && dt.Value.Month == d.Month); }, target.Part);
            p.RecalcOnOpen(wb);
            p.SetDoc("xl/workbook.xml", wb);
        }

        /// <summary>Trạng thái theo công thức của khách: IF(J>=a,"PM",IF(AND(J>=b..),"Cảnh báo",IF(AND(..,J>=c),"Dự báo","-"))).</summary>
        static string StatusOf(string formula, double left)
        {
            if (formula == null) return null;
            var nums = Regex.Matches(formula, @"[A-Z]+\d+>=(\d+)").Cast<Match>().Select(m => double.Parse(m.Groups[1].Value, Inv)).ToList();
            var strs = Regex.Matches(formula, "\"([^\"]*)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (nums.Count < 1 || strs.Count < nums.Count + 1) return null;
            for (int i = 0; i < nums.Count; i++) if (left >= nums[i]) return strs[i];
            return strs[nums.Count];
        }

        /// <summary>
        /// Chép sheet <paramref name="src"/> thành sheet mới (cuối danh sách) hoặc ghi đè lên <paramref name="replace"/> (giữ vị trí, tên).
        /// keepDrawing: chép cả ảnh / hình của sheet nguồn. Sheet mới là sheet đang mở khi mở file.
        /// </summary>
        static XlsxPkg.SheetRef CopySheet(XlsxPkg p, XDocument wb, List<XlsxPkg.SheetRef> sheets, XlsxPkg.SheetRef src, XlsxPkg.SheetRef replace, string name, bool keepDrawing)
        {
            var M = XlsxPkg.M; var PR = XlsxPkg.PR;
            string part;
            XlsxPkg.SheetRef target;
            if (replace != null)
            {
                part = replace.Part; target = replace;
                var oldRels = p.Rels(part);                            // bỏ ảnh cũ của sheet đang ghi đè
                foreach (var r in oldRels.Root.Elements(PR + "Relationship").Where(x => (string)x.Attribute("Type") == XlsxPkg.RelDrawing))
                {
                    string dp = XlsxPkg.Resolve(part, (string)r.Attribute("Target"));
                    if (!sheets.Any(s => s.Part != part && s.Part != null && p.Has(XlsxPkg.RelsOf(s.Part)) && p.Text(XlsxPkg.RelsOf(s.Part)).Contains(dp.Substring(dp.LastIndexOf('/') + 1))))
                    { p.Remove(dp); p.Remove(XlsxPkg.RelsOf(dp)); p.ContentOverride(dp, null); }
                }
            }
            else
            {
                part = p.FreeName("xl/worksheets/sheet", ".xml");
                var wbRels = p.Rels("xl/workbook.xml");
                string rid = XlsxPkg.NewRelId(wbRels);
                wbRels.Root.Add(new XElement(PR + "Relationship", new XAttribute("Id", rid), new XAttribute("Type", XlsxPkg.RelSheet),
                                             new XAttribute("Target", part.Substring("xl/".Length))));
                p.SetDoc(XlsxPkg.RelsOf("xl/workbook.xml"), wbRels);
                var sh = wb.Root.Element(M + "sheets");
                int sid = sh.Elements(M + "sheet").Select(x => (int?)x.Attribute("sheetId") ?? 0).DefaultIfEmpty(0).Max() + 1;
                var el = new XElement(M + "sheet", new XAttribute("name", name), new XAttribute("sheetId", sid), new XAttribute(XlsxPkg.R + "id", rid));
                sh.Add(el);
                target = new XlsxPkg.SheetRef { Name = name, RId = rid, Part = part, El = el, Index = sheets.Count };
                // tên định nghĩa riêng của sheet nguồn (vùng lọc, vùng in) → chép cho sheet mới
                var dn = wb.Root.Element(M + "definedNames");
                if (dn != null)
                    foreach (var x in dn.Elements(M + "definedName").Where(x => (string)x.Attribute("localSheetId") == src.Index.ToString(Inv)).ToList())
                    {
                        var n = new XElement(x);
                        n.SetAttributeValue("localSheetId", target.Index);
                        n.Value = x.Value.Replace("'" + src.Name.Replace("'", "''") + "'!", "'" + name.Replace("'", "''") + "'!").Replace(src.Name + "!", "'" + name + "'!");
                        // Excel xếp tên theo thứ tự chữ: đặt ngay sau tên cùng loại cuối cùng
                        var lastSame = dn.Elements(M + "definedName").LastOrDefault(y => (string)y.Attribute("name") == (string)x.Attribute("name"));
                        lastSame.AddAfterSelf(n);
                    }
                p.ContentOverride(part, "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
            }
            // nội dung = sheet nguồn
            var doc = p.Doc(src.Part);
            var rels = p.Rels(src.Part);
            var drop = new HashSet<string>();
            foreach (var r in rels.Root.Elements(PR + "Relationship").ToList())
            {
                string type = (string)r.Attribute("Type") ?? "";
                bool isDraw = type == XlsxPkg.RelDrawing;
                if (isDraw && keepDrawing)
                {
                    string dp = XlsxPkg.Resolve(src.Part, (string)r.Attribute("Target"));
                    string np = p.FreeName("xl/drawings/drawing", ".xml");
                    p.Put(np, p.Bytes(dp));
                    if (p.Has(XlsxPkg.RelsOf(dp))) p.Put(XlsxPkg.RelsOf(np), p.Bytes(XlsxPkg.RelsOf(dp)));
                    p.ContentOverride(np, "application/vnd.openxmlformats-officedocument.drawing+xml");
                    r.SetAttributeValue("Target", "../drawings/" + np.Substring("xl/drawings/".Length));
                }
                else if (isDraw || type.EndsWith("/vmlDrawing") || type.EndsWith("/comments") || type.EndsWith("/table") || type.EndsWith("/threadedComment"))
                { drop.Add((string)r.Attribute("Id")); r.Remove(); }
            }
            foreach (var e in doc.Root.Elements().Where(e => (e.Name.LocalName == "drawing" || e.Name.LocalName == "legacyDrawing" || e.Name.LocalName == "tableParts") &&
                                                         (e.Name.LocalName == "tableParts" || drop.Contains((string)e.Attribute(XlsxPkg.R + "id")))).ToList())
                e.Remove();
            p.SetDoc(XlsxPkg.RelsOf(part), rels);
            // chỉ sheet đích được chọn
            foreach (var s in sheets.Where(s => s.Part != null && s.Part != part && p.Has(s.Part)))
            {
                string txt = p.Text(s.Part);
                int i = txt.IndexOf("<sheetView ", StringComparison.Ordinal);
                if (i < 0) continue;
                int j = txt.IndexOf('>', i);
                string tag = txt.Substring(i, j - i);
                if (tag.Contains(" tabSelected=\"1\"")) p.SetText(s.Part, txt.Substring(0, i) + tag.Replace(" tabSelected=\"1\"", "") + txt.Substring(j));
            }
            foreach (var sv in doc.Descendants(M + "sheetView")) { sv.SetAttributeValue("tabSelected", "1"); sv.Elements(M + "selection").Remove(); }
            p.SetDoc(part, doc);
            var bv = wb.Root.Element(M + "bookViews");
            if (bv != null) foreach (var v in bv.Elements(M + "workbookView")) { v.SetAttributeValue("activeTab", target.Index); if ((int?)v.Attribute("firstSheet") > target.Index) v.SetAttributeValue("firstSheet", null); }
            target.El.SetAttributeValue("state", null);
            return target;
        }

        /// <summary>Ảnh cắt số bộ đếm (MoldCounter.CropFile) đặt vào ô NOTE của dòng khuôn – như ảnh khách đang dán.</summary>
        static void AddPictures(XlsxPkg p, string sheetPart, XDocument doc, Dictionary<int, XElement> rows, int col, List<Tuple<int, Rd>> pics, Result res)
        {
            var XDR = XlsxPkg.XDR; var A = XlsxPkg.A; var R = XlsxPkg.R; var PR = XlsxPkg.PR;
            // kích thước ô (điểm ảnh) từ độ rộng cột / chiều cao dòng
            double colW = 8.43;
            var cols = doc.Root.Element(XlsxPkg.M + "cols");
            if (cols != null)
                foreach (var c in cols.Elements(XlsxPkg.M + "col"))
                    if ((int)c.Attribute("min") <= col && (int)c.Attribute("max") >= col) colW = double.Parse((string)c.Attribute("width"), Inv);
            double defHt = 15;
            var fmt = doc.Root.Element(XlsxPkg.M + "sheetFormatPr");
            if (fmt != null && fmt.Attribute("defaultRowHeight") != null) defHt = double.Parse((string)fmt.Attribute("defaultRowHeight"), Inv);
            double cellW = Math.Floor(colW * 7 + 5), pad = 4;

            string dp = p.FreeName("xl/drawings/drawing", ".xml");
            var dr = new XElement(XDR + "wsDr", new XAttribute(XNamespace.Xmlns + "xdr", XDR.NamespaceName), new XAttribute(XNamespace.Xmlns + "a", A.NamespaceName));
            var drRels = new XDocument(new XElement(PR + "Relationships"));
            int n = 0;
            foreach (var pc in pics)
            {
                byte[] data = PhotoStore.Read(pc.Item2.Crop);
                if (data == null) continue;
                int iw, ih;
                if (!JpegSize(data, out iw, out ih)) continue;
                XElement row; rows.TryGetValue(pc.Item1, out row);
                double ht = row != null && row.Attribute("ht") != null ? double.Parse((string)row.Attribute("ht"), Inv) : defHt;
                double cellH = ht * 96 / 72;
                double sc = Math.Min((cellW - 2 * pad) / iw, (cellH - 2 * pad) / ih);
                long cx = (long)(iw * sc * 9525), cy = (long)(ih * sc * 9525);
                long offX = (long)((cellW * 9525 - cx) / 2), offY = (long)((cellH * 9525 - cy) / 2);
                n++;
                string media = p.FreeName("xl/media/mes_bodem", ".jpeg");
                p.Put(media, data);
                string rid = "rId" + n;
                drRels.Root.Add(new XElement(PR + "Relationship", new XAttribute("Id", rid), new XAttribute("Type", XlsxPkg.RelImage),
                                             new XAttribute("Target", "../media/" + media.Substring("xl/media/".Length))));
                dr.Add(new XElement(XDR + "oneCellAnchor",
                    new XElement(XDR + "from", new XElement(XDR + "col", col - 1), new XElement(XDR + "colOff", Math.Max(0, offX)),
                                               new XElement(XDR + "row", pc.Item1 - 1), new XElement(XDR + "rowOff", Math.Max(0, offY))),
                    new XElement(XDR + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                    new XElement(XDR + "pic",
                        new XElement(XDR + "nvPicPr", new XElement(XDR + "cNvPr", new XAttribute("id", n + 1), new XAttribute("name", "Bo dem " + n)),
                                     new XElement(XDR + "cNvPicPr", new XElement(A + "picLocks", new XAttribute("noChangeAspect", "1")))),
                        new XElement(XDR + "blipFill", new XElement(A + "blip", new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName), new XAttribute(R + "embed", rid)),
                                     new XElement(A + "stretch", new XElement(A + "fillRect"))),
                        new XElement(XDR + "spPr", new XElement(A + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                                                                 new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                                     new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")))),
                    new XElement(XDR + "clientData")));
            }
            if (n == 0) return;
            p.ContentDefault("jpeg", "image/jpeg");
            p.SetDoc(dp, new XDocument(dr));
            p.SetDoc(XlsxPkg.RelsOf(dp), drRels);
            p.ContentOverride(dp, "application/vnd.openxmlformats-officedocument.drawing+xml");
            var rels = p.Rels(sheetPart);
            string sid = XlsxPkg.NewRelId(rels);
            rels.Root.Add(new XElement(PR + "Relationship", new XAttribute("Id", sid), new XAttribute("Type", XlsxPkg.RelDrawing),
                                       new XAttribute("Target", "../drawings/" + dp.Substring("xl/drawings/".Length))));
            p.SetDoc(XlsxPkg.RelsOf(sheetPart), rels);
            var el = new XElement(XlsxPkg.M + "drawing", new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName), new XAttribute(R + "id", sid));
            var before = doc.Root.Elements().FirstOrDefault(e => new[] { "legacyDrawing", "legacyDrawingHF", "drawingHF", "picture", "oleObjects", "controls", "webPublishItems", "tableParts", "extLst" }.Contains(e.Name.LocalName));
            if (before != null) before.AddBeforeSelf(el); else doc.Root.Add(el);
            res.Images.Add(dp);
        }

        static bool JpegSize(byte[] b, out int w, out int h)
        {
            w = h = 0;
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return false;
            int i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) { i++; continue; }
                byte m = b[i + 1];
                if (m == 0xD8 || m == 0x01 || (m >= 0xD0 && m <= 0xD7)) { i += 2; continue; }
                int len = (b[i + 2] << 8) | b[i + 3];
                if ((m >= 0xC0 && m <= 0xC3) || (m >= 0xC5 && m <= 0xC7) || (m >= 0xC9 && m <= 0xCB) || (m >= 0xCD && m <= 0xCF))
                { h = (b[i + 5] << 8) | b[i + 6]; w = (b[i + 7] << 8) | b[i + 8]; return w > 0 && h > 0; }
                i += 2 + len;
            }
            return false;
        }

        // ------------------------------------------------------------ SEOWON: 1 sheet / tháng, mỗi khuôn 3 dòng
        static void Seowon(XlsxPkg p, DateTime d, DateTime prevCut, DateTime cut, Dictionary<string, Track> tracks, Result res)
        {
            var M = XlsxPkg.M;
            var wb = p.Doc("xl/workbook.xml");
            var sheets = p.Sheets(wb);
            Func<DateTime, XlsxPkg.SheetRef> monthSheet = m => sheets.FirstOrDefault(s => s.Name.Trim() == m.ToString("MM.yyyy"));
            var sh = monthSheet(d);
            var sst = p.SharedStrings;
            bool newMonth = false;
            if (sh == null)
            {
                var pm = monthSheet(new DateTime(d.Year, d.Month, 1).AddMonths(-1));
                if (pm == null) throw new ApiException(400, "File gốc không có sheet tháng " + d.ToString("MM.yyyy") + " hoặc tháng trước.");
                sh = CopySheet(p, wb, sheets, pm, null, d.ToString("MM.yyyy") + (pm.Name.EndsWith(" ") ? " " : ""), true);
                newMonth = true;
            }
            res.Sheet = sh.Name;
            var doc = p.Doc(sh.Part);
            var rows = Cells.Rows(doc);
            // dòng tiêu đề: có ô "Asset No"; cột ngày 1..31 = số trong dòng tiêu đề
            int hdr = rows.Where(r => r.Key <= 15).Select(r => r.Key).FirstOrDefault(r => r > 0 && rows[r].Elements(M + "c").Any(c => (Cells.Text(c, sst) ?? "").Trim().StartsWith("Asset", StringComparison.OrdinalIgnoreCase)));
            if (hdr == 0) throw new ApiException(400, "Không tìm thấy dòng tiêu đề (Asset No) trong sheet " + sh.Name + ".");
            var dayCol = new Dictionary<int, int>();
            int cAsset = 5, cItem = 4, cKind = 11;
            foreach (var c in rows[hdr].Elements(M + "c"))
            {
                int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
                string tx = (Cells.Text(c, sst) ?? "").Trim();
                double? nv = Cells.Num(c);
                if (nv.HasValue && nv >= 1 && nv <= 31 && nv == Math.Floor(nv.Value)) dayCol[(int)nv.Value] = ci;
                else if (tx.StartsWith("Asset", StringComparison.OrdinalIgnoreCase)) cAsset = ci;
                else if (tx.Equals("Item", StringComparison.OrdinalIgnoreCase)) cItem = ci;
                else if (tx.StartsWith("Hạng mục", StringComparison.OrdinalIgnoreCase)) cKind = ci;
            }
            if (!dayCol.ContainsKey(1) || !dayCol.ContainsKey(d.Day)) throw new ApiException(400, "Sheet " + sh.Name + " không có cột ngày " + d.Day + ".");
            int c1 = dayCol[1], cLast = dayCol.Values.Max(), cD = dayCol[d.Day], cStart = c1 - 1;
            int daysIn = DateTime.DaysInMonth(d.Year, d.Month);

            if (newMonth)
            {
                // tiêu đề "THÁNG mm/yyyy", hiện lại mọi cột ngày
                foreach (var c in doc.Descendants(M + "c").Where(x => Regex.IsMatch(Cells.Text(x, sst) ?? "", @"THÁNG\s*\d{1,2}/\d{4}", RegexOptions.IgnoreCase)).ToList())
                    Cells.SetInline(c, Regex.Replace(Cells.Text(c, sst), @"(THÁNG\s*)\d{1,2}/\d{4}", "${1}" + d.ToString("MM/yyyy"), RegexOptions.IgnoreCase));
                var colsEl = doc.Root.Element(M + "cols");
                if (colsEl != null) foreach (var c in colsEl.Elements(M + "col").Where(x => (int)x.Attribute("max") >= c1 && (int)x.Attribute("min") <= cLast)) c.SetAttributeValue("hidden", null);
            }

            foreach (var kv in rows.Where(r => r.Key > hdr).OrderBy(r => r.Key).ToList())
            {
                if (!string.Equals((Cells.Text(Cells.Get(kv.Value, cKind), sst) ?? "").Trim(), "Shot ngày", StringComparison.OrdinalIgnoreCase)) continue;
                int r0 = kv.Key;
                XElement rowDay = kv.Value, rowCum, rowPm;
                rows.TryGetValue(r0 + 1, out rowCum); rows.TryGetValue(r0 + 2, out rowPm);
                if (rowCum == null) continue;
                string asset = Cells.Text(Cells.Get(rowCum, cAsset), sst);
                string item = Cells.Text(Cells.Get(rowCum, cItem), sst);
                if (string.IsNullOrWhiteSpace(asset)) continue;
                var t = Find(tracks, asset);
                AddCommon(res, asset, item, t);
                WarnPendingReset(res, asset, item, t, cut);
                if (newMonth)
                {
                    // đầu tháng: cộng dồn / shot PM đầu kỳ = số cuối tháng trước, xóa shot ngày
                    var st = Cells.Get(rowCum, cStart); double? lastCum = Cells.Num(Cells.Get(rowCum, cLast));
                    if (st != null && lastCum.HasValue && !Cells.IsSharedMaster(st)) Cells.SetNum(st, lastCum.Value);
                    if (rowPm != null)
                    {
                        var sp = Cells.Get(rowPm, cStart); double? lastPm = Cells.Num(Cells.Get(rowPm, cLast));
                        if (sp != null && lastPm.HasValue && !Cells.IsSharedMaster(sp)) Cells.SetNum(sp, lastPm.Value);
                    }
                    for (int ci = c1; ci <= cLast; ci++) { var x = Cells.Get(rowDay, ci); if (x != null && !Cells.IsSharedMaster(x)) Cells.Clear(x); }
                }
                if (t != null)
                {
                    int cPrev = cD - 1;
                    double? prevVal = Cells.Num(Cells.Get(rowCum, cPrev));
                    var u = Compute(t, prevCut, cut, prevVal, null);
                    if (u != null && u.NeedOffset) res.Warn(asset, item, t, u.Warn, true);
                    else if (u != null)
                    {
                        string style = DayStyle(rowDay, rows, c1, cLast, cKind, sst);
                        var cell = Cells.Ensure(rowDay, cD, style);
                        if (Cells.IsSharedMaster(cell)) res.Warn(asset, item, t, "Ô shot ngày là công thức dùng chung – không điền tự động");
                        else
                        {
                            string expr = u.Expr ?? u.Cum.ToString(Inv);
                            Cells.SetFormula(cell, expr + "-" + Cells.ColName(cPrev) + (r0 + 1), u.Cum - (prevVal ?? 0));
                            res.Updated++;
                            if (u.Warn != null) res.Warn(asset, item, t, u.Warn);
                        }
                    }
                }
                // giá trị lưu sẵn: cộng dồn / shot PM theo shot ngày
                double cum = Cells.Num(Cells.Get(rowCum, cStart)) ?? 0, pmv = rowPm == null ? 0 : (Cells.Num(Cells.Get(rowPm, cStart)) ?? 0);
                for (int ci = c1; ci <= cLast; ci++)
                {
                    double sd = Cells.Num(Cells.Get(rowDay, ci)) ?? 0;
                    var cc = Cells.Get(rowCum, ci);
                    if (cc != null && cc.Element(M + "f") != null) { cum += sd; Cells.SetCached(cc, cum); } else cum = Cells.Num(cc) ?? cum + sd;
                    if (rowPm != null)
                    {
                        var pc = Cells.Get(rowPm, ci);
                        if (pc != null && pc.Element(M + "f") != null) { pmv += sd; Cells.SetCached(pc, pmv); } else pmv = Cells.Num(pc) ?? pmv + sd;
                    }
                }
            }
            p.SetDoc(sh.Part, doc);
            p.RecalcOnOpen(wb);
            p.SetDoc("xl/workbook.xml", wb);
        }

        /// <summary>Định dạng ô shot ngày: lấy theo các ô shot ngày khách đã nhập trong sheet (phổ biến nhất).</summary>
        static string _dayStyle;
        static string DayStyle(XElement row, Dictionary<int, XElement> rows, int c1, int cLast, int cKind, List<string> sst)
        {
            var styles = new Dictionary<string, int>();
            foreach (var r in rows.Values)
            {
                if (!string.Equals((Cells.Text(Cells.Get(r, cKind), sst) ?? "").Trim(), "Shot ngày", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var c in r.Elements(XlsxPkg.M + "c"))
                {
                    int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
                    if (ci < c1 || ci > cLast || c.Element(XlsxPkg.M + "v") == null) continue;
                    string s = (string)c.Attribute("s") ?? "";
                    int n; styles.TryGetValue(s, out n); styles[s] = n + 1;
                }
            }
            _dayStyle = styles.Count == 0 ? null : styles.OrderByDescending(x => x.Value).First().Key;
            return _dayStyle;
        }

        // ------------------------------------------------------------ UIL: 1 sheet cả năm, ngày = 2 cột Day / Counter, dòng Location = KB
        static XlsxPkg.SheetRef UilSheet(List<XlsxPkg.SheetRef> sheets)
        {
            return sheets.FirstOrDefault(s => s.Name.IndexOf("INECTION", StringComparison.OrdinalIgnoreCase) >= 0 || s.Name.IndexOf("INJECTION", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static void Uil(XlsxPkg p, DateTime d, DateTime prevCut, DateTime cut, Dictionary<string, Track> tracks, Result res)
        {
            var wb = p.Doc("xl/workbook.xml");
            var sheets = p.Sheets(wb);
            var sh = UilSheet(sheets);
            if (sh == null) throw new ApiException(400, "File không có sheet RUBBER,INECTION.");
            res.Sheet = sh.Name;
            var sst = p.SharedStrings;
            string text = p.Text(sh.Part);                             // ~90 MB – sửa từng dòng bằng chuỗi, không dựng cả cây XML
            int rootEnd = text.IndexOf('>', text.IndexOf("<worksheet", StringComparison.Ordinal));
            string rootOpen = text.Substring(text.IndexOf("<worksheet", StringComparison.Ordinal), rootEnd - text.IndexOf("<worksheet", StringComparison.Ordinal) + 1);

            Func<int, Tuple<int, int>> span = rn =>
            {
                int a = text.IndexOf("<row r=\"" + rn + "\"", StringComparison.Ordinal);
                if (a < 0) return null;
                int gt = text.IndexOf('>', a);
                if (text[gt - 1] == '/') return Tuple.Create(a, gt + 1);
                int b = text.IndexOf("</row>", gt, StringComparison.Ordinal);
                return Tuple.Create(a, b + 6);
            };
            Func<Tuple<int, int>, XElement> parse = sp => XElement.Parse(rootOpen + text.Substring(sp.Item1, sp.Item2 - sp.Item1) + "</worksheet>").Elements().First();

            // tiêu đề: dòng có ô "Asset" + dòng ngày phía trên (số ngày Excel ở cột Counter)
            int hdr = 0; XElement hdrRow = null;
            for (int rn = 1; rn <= 10 && hdr == 0; rn++)
            {
                var sp = span(rn); if (sp == null) continue;
                var row = parse(sp);
                if (row.Elements(XlsxPkg.M + "c").Any(c => (Cells.Text(c, sst) ?? "").StartsWith("Asset", StringComparison.OrdinalIgnoreCase))) { hdr = rn; hdrRow = row; }
            }
            if (hdr == 0) throw new ApiException(400, "Không tìm thấy dòng tiêu đề (Asset No) trong sheet " + sh.Name + ".");
            int cAsset = 0, cLoc = 0, cItem = 0, cFirst = 0;
            foreach (var c in hdrRow.Elements(XlsxPkg.M + "c"))
            {
                string tx = (Cells.Text(c, sst) ?? "").Trim(); int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
                if (tx.StartsWith("Asset", StringComparison.OrdinalIgnoreCase)) cAsset = ci;
                else if (tx.Equals("Location", StringComparison.OrdinalIgnoreCase)) cLoc = ci;
                else if (tx.Equals("Production Name", StringComparison.OrdinalIgnoreCase)) cItem = ci;
                else if (tx.Equals("Day", StringComparison.OrdinalIgnoreCase) && cFirst == 0) cFirst = ci;
            }
            var dsp = span(hdr - 1);
            if (dsp == null || cAsset == 0 || cLoc == 0) throw new ApiException(400, "Sheet " + sh.Name + " không đúng mẫu UIL (thiếu Asset No / Location / dòng ngày).");
            double serial = Math.Floor(Cells.Serial(d));
            var dateCell = parse(dsp).Elements(XlsxPkg.M + "c").FirstOrDefault(c => Cells.Num(c) == serial);
            if (dateCell == null) throw new ApiException(400, "Sheet " + sh.Name + " không có cột ngày " + d.ToString("dd/MM/yyyy") + " (file năm khác?).");
            int cCnt = Cells.ColNum(Cells.ColOf((string)dateCell.Attribute("r"))), cDay = cCnt - 1;

            // các dòng Location = KB
            var kb = new HashSet<string>();
            for (int i = 0; i < sst.Count; i++) if (sst[i].Trim().Equals("KB", StringComparison.OrdinalIgnoreCase)) kb.Add(i.ToString(Inv));
            string locCol = Cells.ColName(cLoc);
            var rx = new Regex("<c r=\"" + locCol + "(\\d+)\"([^>]*)>(?:<f[^>]*>[^<]*</f>|<f[^>]*/>)?<v>([^<]*)</v>");
            var kbRows = new List<int>();
            foreach (Match m in rx.Matches(text))
            {
                string attrs = m.Groups[2].Value, v = m.Groups[3].Value;
                bool isKb = attrs.Contains("t=\"s\"") ? kb.Contains(v) : v.Trim().Equals("KB", StringComparison.OrdinalIgnoreCase);
                if (isKb) kbRows.Add(int.Parse(m.Groups[1].Value, Inv));
            }
            var edits = new List<Tuple<int, int, string>>();
            foreach (int rn in kbRows.Where(x => x > hdr).Distinct().OrderBy(x => x))
            {
                var sp = span(rn); if (sp == null) continue;
                var wrap = XElement.Parse(rootOpen + text.Substring(sp.Item1, sp.Item2 - sp.Item1) + "</worksheet>");
                var row = wrap.Elements().First();
                string asset = Cells.Text(Cells.Get(row, cAsset), sst), item = cItem > 0 ? Cells.Text(Cells.Get(row, cItem), sst) : null;
                if (string.IsNullOrWhiteSpace(asset)) continue;
                var t = Find(tracks, asset);
                AddCommon(res, asset, item, t);
                WarnPendingReset(res, asset, item, t, cut);
                if (t == null) continue;
                var u = t.Window(prevCut, cut);
                if (u.Count == 0) continue;
                var last = u[u.Count - 1];
                var cntCell = Cells.Ensure(row, cCnt, null);
                if (Cells.IsSharedMaster(cntCell)) { res.Warn(asset, item, t, "Ô Counter là công thức dùng chung – không điền tự động"); continue; }
                if (cntCell.Attribute("s") == null) { var nb = Cells.Get(row, cCnt - 2); if (nb != null && nb.Attribute("s") != null) cntCell.SetAttributeValue("s", (string)nb.Attribute("s")); }
                Cells.SetNum(cntCell, last.V);                          // UIL ghi số trên bộ đếm, cột Day tự trừ số lớn nhất trước đó
                double maxPrev = row.Elements(XlsxPkg.M + "c").Where(c => { int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r"))); return ci >= (cFirst > 0 ? cFirst : 1) && ci < cDay; })
                                    .Select(c => Cells.Num(c) ?? double.MinValue).DefaultIfEmpty(0).Max();
                if (maxPrev == double.MinValue) maxPrev = 0;
                var dayCell = Cells.Ensure(row, cDay, null);
                if (dayCell.Attribute("s") == null) { var nb = Cells.Get(row, cDay - 2); if (nb != null && nb.Attribute("s") != null) dayCell.SetAttributeValue("s", (string)nb.Attribute("s")); }
                if (dayCell.Element(XlsxPkg.M + "f") == null && !Cells.IsSharedMaster(dayCell))
                {
                    string cn = Cells.ColName(cCnt), first = Cells.ColName(cFirst > 0 ? cFirst : cDay);
                    Cells.SetFormula(dayCell, "IF(" + cn + rn + "=0,\"\"," + cn + rn + "-MAX($" + first + rn + ":" + Cells.ColName(cDay - 1) + rn + "))", last.V - maxPrev);
                }
                else Cells.SetCached(dayCell, last.V - maxPrev);
                res.Updated++;
                if (last.V < maxPrev) res.Warn(asset, item, t, "Số bộ đếm " + last.V.ToString("N0", Vi) + " nhỏ hơn số đã ghi trước " + maxPrev.ToString("N0", Vi) + (u.Any(x => x.Reset) ? " (bộ đếm đã thay / về 0)" : ""));
                string s = wrap.ToString(SaveOptions.DisableFormatting);
                int a = s.IndexOf("<row", StringComparison.Ordinal), b = s.LastIndexOf("</worksheet>", StringComparison.Ordinal);
                edits.Add(Tuple.Create(sp.Item1, sp.Item2, s.Substring(a, b - a)));
            }
            if (edits.Count > 0)
            {
                var sb = new StringBuilder(text.Length + 4096);
                int pos = 0;
                foreach (var e in edits.OrderBy(x => x.Item1)) { sb.Append(text, pos, e.Item1 - pos); sb.Append(e.Item3); pos = e.Item2; }
                sb.Append(text, pos, text.Length - pos);
                text = null;
                p.SetText(sh.Part, sb.ToString());
            }
            p.RecalcOnOpen(wb);
            p.SetDoc("xl/workbook.xml", wb);
        }

        // ================================================================== tự tạo hằng ngày
        public static void StartAuto()
        {
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5));
        }

        static int _busy;
        static readonly Dictionary<string, DateTime> _failedAt = new Dictionary<string, DateTime>();
        static void Tick()
        {
            if (System.Threading.Interlocked.Exchange(ref _busy, 1) == 1) return;      // lần trước chưa xong (file khách lớn) – 24/11/2026
            try
            {
                var s = LoadSettings();
                DateTime today = DateTime.Today, cut = today + s.Cutoff;
                if (s.Auto && DateTime.Now >= cut + TimeSpan.FromMinutes(5))
                    foreach (var k in Custs)
                    {
                        // file đã có: chỉ bỏ qua khi tạo SAU giờ chốt (tạo tay trước giờ chốt thì thiếu số đọc cuối – tạo lại 1 lần)
                        string o = OutPath(k, today);
                        if (File.Exists(o) && File.GetLastWriteTime(o) >= cut && (!Monthly(k) || (ReadNgay(Path.GetDirectoryName(o)) ?? DateTime.MinValue) >= today)) continue;
                        if (BaseFor(k, today) == null) continue;
                        DateTime f;                                                          // lỗi lâu dài: thử lại mỗi giờ, không phải 5 phút
                        if (_failedAt.TryGetValue(k.Name, out f) && f.Date == today && (DateTime.Now - f).TotalMinutes < 60) continue;
                        try { Generate(k, today, "tự động"); _failedAt.Remove(k.Name); }
                        catch (Exception ex) { _failedAt[k.Name] = DateTime.Now; Program.Log("Báo cáo shot " + k.Name + ": lỗi tự tạo – " + ex.Message); }
                    }
                if (_cleaned != today) { _cleaned = today; Clean(); }
            }
            catch (Exception ex) { Program.Log("Báo cáo shot: lỗi – " + ex.Message); }
            finally { System.Threading.Interlocked.Exchange(ref _busy, 0); }
        }

        static void Clean()
        {
            DateTime cutoff = DateTime.Today.AddDays(-KeepDays);
            foreach (var k in Custs)
            {
                var outs = Files(k).Where(f => !f.Uploaded).OrderByDescending(f => f.Date).ToList();
                foreach (var f in outs.Skip(1).Where(f => f.Date < cutoff))
                {
                    string dir = Path.GetDirectoryName(f.Path);
                    DateTime tmp;
                    if (Monthly(k) && DateTime.TryParseExact(Path.GetFileName(dir), "yyyy-MM", Inv, DateTimeStyles.None, out tmp)) continue; // giữ thư mục tháng lâu dài
                    try { Directory.Delete(dir, true); } catch { }
                }
                if (Monthly(k) && Directory.Exists(CustDir(k)))
                    foreach (var sub in Directory.GetDirectories(CustDir(k)))
                    {
                        DateTime tmp;
                        if (!DateTime.TryParseExact(Path.GetFileName(sub), "yyyy-MM", Inv, DateTimeStyles.None, out tmp)) continue;
                        string bakDir = Path.Combine(sub, "BanCu");
                        if (!Directory.Exists(bakDir)) continue;
                        foreach (var bf in Directory.GetFiles(bakDir, "*.xlsx"))
                            if (File.GetLastWriteTime(bf) < cutoff)
                                try { File.Delete(bf); } catch { }
                    }
            }
        }
    }
}
