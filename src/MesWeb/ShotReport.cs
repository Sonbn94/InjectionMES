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
    internal static partial class ShotReportApi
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
        internal class Settings { public TimeSpan Cutoff = new TimeSpan(8, 0, 0); public bool Auto = true; public bool SkipSunday = true; }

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
                    object ss; if (j.TryGetValue("skipSunday", out ss) && ss is bool) s.SkipSunday = (bool)ss;
                }
            }
            catch (Exception ex) { Program.Log("Báo cáo shot: lỗi đọc cấu hình WebSetting: " + ex.Message); }
            return s;
        }

        static object SaveSettings(Ctx c)
        {
            TimeSpan t;
            if (!TimeSpan.TryParse(c.Need("cutoff"), Inv, out t) || t < TimeSpan.Zero || t >= TimeSpan.FromDays(1)) throw new ApiException(400, "Giờ chốt không hợp lệ (HH:mm).");
            bool auto = c.S("auto") == "true";
            bool skipSunday = c.S("skipSunday") == "true";
            string json = Json.Write(Json.Obj("cutoff", t.ToString(@"hh\:mm"), "auto", auto, "skipSunday", skipSunday));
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
            return Json.Obj("custs", custs, "cutoff", s.Cutoff.ToString(@"hh\:mm"), "auto", s.Auto, "skipSunday", s.SkipSunday, "dir", Root);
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
            return new FileResult { Path = f.Path, ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName = name };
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
            int mold = c.NeedInt("mold");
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
        internal class Rd { public int Id; public DateTime At; public long V; public bool Reset; public string Kind, Crop, Status; }

        internal class Track
        {
            public int MoldId; public string Code; public long? Off; public DateTime? OffAt; public bool Dirty;
            public DateTime? PendingResetAt; public bool PendingResetWarned;
            public HashSet<int> StampCounterIds = new HashSet<int>(); public int StampCount;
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
                                 Kind = (string)r["Kind"], Crop = r["CropFile"] as string, Status = st });
            }
            var stampTbl = Sql.Scalar("SELECT OBJECT_ID(N'dbo.MoldStamp')");
            if (stampTbl != null && !(stampTbl is DBNull))
            {
                foreach (DataRow r in Sql.Query("SELECT MoldId, CounterId FROM dbo.MoldStamp").Rows)
                {
                    Track k;
                    if (!byId.TryGetValue((int)r["MoldId"], out k)) continue;
                    k.StampCount++;
                    if (!(r["CounterId"] is DBNull)) k.StampCounterIds.Add(Convert.ToInt32(r["CounterId"]));
                }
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
            if (nw.Any(x => x.Reset && !t.StampCounterIds.Contains(x.Id)))
                u.Warn = (u.Warn == null ? "" : u.Warn + "; ") + "Bộ đếm về 0 chưa có số đục – số cộng dồn có thể thiếu";
            if (nw.Any(x => x.Status == "Pending" && !x.Reset))
                u.Warn = (u.Warn == null ? "" : u.Warn + "; ") + "Số đọc bộ đếm lệch shot máy đếm, chờ xác nhận (trang Shot khuôn)";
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
                if (s.SkipSunday && d.DayOfWeek == DayOfWeek.Sunday)
                    throw new ApiException(400, "Chủ nhật nghỉ – không tạo báo cáo; số đọc sáng chủ nhật được tính vào báo cáo thứ 2.");
                DateTime cut = d + s.Cutoff, prevCut = cut.AddDays(s.SkipSunday && d.DayOfWeek == DayOfWeek.Monday ? -2 : -1);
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

        // ================================================================== tự tạo hằng ngày
        public static void StartAuto()
        {
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(130), TimeSpan.FromMinutes(5));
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
                if (s.Auto && !(s.SkipSunday && today.DayOfWeek == DayOfWeek.Sunday) && DateTime.Now >= cut + TimeSpan.FromMinutes(5))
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
