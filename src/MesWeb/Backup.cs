using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Trang "Sao lưu dữ liệu" (26/11/2026 – TaiLieu\PHUONG_AN_SAO_LUU_CLOUD.md), chỉ Quản trị.
    /// Mỗi lần: BACKUP DATABASE (COMPRESSION, CHECKSUM) → RESTORE VERIFYONLY → nén + mã hóa 7z (AES-256, mã hóa cả tên file)
    /// → kiểm tra .7z (7z t) → chép sang thư mục thứ 2 → tải lên nơi lưu ngoài (ICloudTarget) → xóa bản cũ → xóa .bak cũ (giữ N bản mới nhất, Cài đặt hệ thống backupKeepBak) → ghi dbo.BackupRun.
    /// BACKUP / RESTORE chạy bằng tài khoản Windows của dịch vụ MesWeb (SYSTEM – sysadmin trên SQL), KHÔNG dùng mes_app.
    /// Mật khẩu (nơi lưu ngoài, mã hóa file) lưu trong WebSetting 'Backup' đã mã hóa DPAPI (LocalMachine) – không bao giờ gửi về trình duyệt.
    /// Tác vụ Windows 'InjectionMES Backup' (02:00, backup_database.bat) vẫn chạy làm dự phòng; lịch tự động trên web dùng lại
    /// bản .bak tác vụ đó vừa tạo (trong 2 giờ) thay vì sao lưu lần nữa.
    /// </summary>
    internal static class BackupApi
    {
        // ================================================================== cài đặt
        internal class Settings
        {
            public bool Auto;                       // lịch tự động trên web (mặc định tắt – tác vụ 02:00 cũ vẫn chạy)
            public TimeSpan Time = new TimeSpan(2, 30, 0);
            public List<int> Days = new List<int>(); // DayOfWeek 0 = CN … 6 = T7; trống = mỗi ngày
            public string Dir = "";                 // trống = thư mục MES_Backup hiện có / <ổ dữ liệu>\MES_Backup
            public int KeepDays = 30;
            public string CopyDir = "";             // thư mục thứ 2 (ổ HDD khác, \\NAS\…) – trống = không chép
            public bool IncPhotos, IncConfig;
            public string ZipPass = "";             // đã mã hóa DPAPI ("dp:…"), "" = chưa đặt
            public int ZipPassNo;                   // tăng mỗi lần đổi mật khẩu mã hóa
            public string Hint = "";
            public bool CloudOn;
            public string CloudType = "folder";     // folder / email / inet
            public string Url = "", User = "", Pass = "", Folder = "MES_Backup";
            public string SmtpHost = "", MailTo = ""; public int SmtpPort = 587; public bool SmtpSsl = true; public int MaxMB = 20;
            public int KeepDaily = 30, KeepMonthly = 12, Retries = 3;
        }

        static readonly object _lock = new object();
        static Settings Load()
        {
            var s = new Settings();
            try
            {
                var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'Backup'") as string;
                var j = string.IsNullOrEmpty(v) ? null : MiniJson.Parse(v) as Dictionary<string, object>;
                if (j == null) return s;
                s.Auto = B(j, "auto", false);
                TimeSpan t; if (TimeSpan.TryParse(MiniJson.Str(j, "time", "02:30"), CultureInfo.InvariantCulture, out t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1)) s.Time = t;
                var d = MiniJson.Arr(j, "days"); if (d != null) s.Days = d.Select(x => Convert.ToInt32(x, CultureInfo.InvariantCulture)).Where(x => x >= 0 && x <= 6).Distinct().ToList();
                s.Dir = MiniJson.Str(j, "dir", ""); s.KeepDays = Clamp((int)MiniJson.Num(j, "keepDays", 30), 3, 3650);
                s.CopyDir = MiniJson.Str(j, "copyDir", ""); s.IncPhotos = B(j, "incPhotos", false); s.IncConfig = B(j, "incConfig", false);
                s.ZipPass = MiniJson.Str(j, "zipPass", ""); s.ZipPassNo = (int)MiniJson.Num(j, "zipPassNo", 0); s.Hint = MiniJson.Str(j, "hint", "");
                s.CloudOn = B(j, "cloudOn", false); s.CloudType = MiniJson.Str(j, "cloudType", "folder");
                s.Url = MiniJson.Str(j, "url", ""); s.User = MiniJson.Str(j, "user", ""); s.Pass = MiniJson.Str(j, "pass", ""); s.Folder = MiniJson.Str(j, "folder", "MES_Backup");
                s.SmtpHost = MiniJson.Str(j, "smtpHost", ""); s.SmtpPort = Clamp((int)MiniJson.Num(j, "smtpPort", 587), 1, 65535); s.SmtpSsl = B(j, "smtpSsl", true);
                s.MailTo = MiniJson.Str(j, "mailTo", ""); s.MaxMB = Clamp((int)MiniJson.Num(j, "maxMB", 20), 1, 100);
                s.KeepDaily = Clamp((int)MiniJson.Num(j, "keepDaily", 30), 1, 3650); s.KeepMonthly = Clamp((int)MiniJson.Num(j, "keepMonthly", 12), 0, 240);
                s.Retries = Clamp((int)MiniJson.Num(j, "retries", 3), 1, 10);
            }
            catch (Exception ex) { LogErr("đọc cài đặt: " + ex.Message); }
            return s;
        }
        static bool B(Dictionary<string, object> j, string k, bool def) { object v; return j.TryGetValue(k, out v) && v is bool ? (bool)v : def; }
        static int Clamp(int v, int a, int b) { return Math.Max(a, Math.Min(b, v)); }

        static Dictionary<string, object> ToJson(Settings s, bool withSecrets)
        {
            var o = Json.Obj("auto", s.Auto, "time", s.Time.ToString(@"hh\:mm"), "days", s.Days, "dir", s.Dir, "keepDays", s.KeepDays, "copyDir", s.CopyDir,
                             "incPhotos", s.IncPhotos, "incConfig", s.IncConfig, "zipPassNo", s.ZipPassNo, "hint", s.Hint,
                             "cloudOn", s.CloudOn, "cloudType", s.CloudType, "url", s.Url, "user", s.User, "folder", s.Folder,
                             "smtpHost", s.SmtpHost, "smtpPort", s.SmtpPort, "smtpSsl", s.SmtpSsl, "mailTo", s.MailTo, "maxMB", s.MaxMB,
                             "keepDaily", s.KeepDaily, "keepMonthly", s.KeepMonthly, "retries", s.Retries);
            if (withSecrets) { o["zipPass"] = s.ZipPass; o["pass"] = s.Pass; }
            else { o["hasZipPass"] = s.ZipPass != ""; o["hasPass"] = s.Pass != ""; }
            return o;
        }

        static void Save(Settings s, string user)
        {
            string json = Json.Write(ToJson(s, true));
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'Backup'; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'Backup', @v, SYSDATETIME(), @u);", "@v", json, "@u", user);
        }

        // ---- DPAPI (máy server): chuỗi "dp:<base64>"
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("InjectionMES.Backup.2026");
        static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            return "dp:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.LocalMachine));
        }
        static string Unprotect(string enc)
        {
            if (string.IsNullOrEmpty(enc)) return "";
            if (!enc.StartsWith("dp:")) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(enc.Substring(3)), Entropy, DataProtectionScope.LocalMachine)); }
            catch { throw new BackupException("Không giải mã được mật khẩu đã lưu (cài đặt chép từ máy khác?) – nhập lại mật khẩu ở tab Cài đặt."); }
        }

        internal class BackupException : Exception { public BackupException(string m) : base(m) { } }

        // ================================================================== đăng ký API + lịch
        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/backup/settings", Role.Admin, GetSettings);
            w.Map("POST", "/api/backup/settings", Role.Admin, SaveSettings);
            w.Map("POST", "/api/backup/test", Role.Admin, c => { Need(); StartJob("Test", c.Session.UserName, null); c.Audit("Sao lưu: thử kết nối nơi lưu ngoài"); return GetSettings(c); });
            w.Map("POST", "/api/backup/run", Role.Admin, c => { Need(); StartJob("Manual", c.Session.UserName, null); c.Audit("Sao lưu: sao lưu ngay"); return GetSettings(c); });
            w.Map("POST", "/api/backup/restoretest", Role.Admin, c =>
            {
                Need(); string name = c.Need("name"); LocalFile(name);
                StartJob("Restore", c.Session.UserName, name); c.Audit("Sao lưu: khôi phục thử", name); return GetSettings(c);
            });
            w.Map("GET", "/api/backup/runs", Role.Admin, Runs);
            w.Map("GET", "/api/backup/files", Role.Admin, Files);
            w.Map("GET", "/api/backup/download", Role.Admin, c =>
            {
                string name = c.Q("name") ?? "";
                if (!name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)) throw new ApiException(400, "Chỉ tải được bản đã mã hóa (.7z).");
                var f = LocalFile(name); c.Audit("Sao lưu: tải về", name);
                return new FileResult { Path = f.FullName, ContentType = "application/x-7z-compressed", FileName = f.Name };
            });
        }

        static bool? _installed; static DateTime _instChecked;
        static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _instChecked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.BackupRun') IS NULL THEN 0 ELSE 1 END")) == 1; } catch { _installed = false; }
            _instChecked = DateTime.Now; return _installed.Value;
        }
        static void Need() { if (!Installed()) throw new ApiException(503, "Chưa cài Database\\41_SaoLuuWeb.sql."); }

        static Timer _timer;
        static int _tickBusy;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static Process _curProc;
        /// <summary>Tắt dịch vụ: dừng timer và diệt tiến trình con đang chạy (7z…) cùng cây con của nó.</summary>
        internal static void StopAll() { StopTimer(); var p = _curProc; if (p != null) Program.KillTree(p); }
        public static void Start()
        {
            // lần chạy dở dang do dịch vụ dừng / khởi động lại (luồng sao lưu mất theo) → đánh dấu lỗi, không treo "đang chạy"
            try { if (Installed()) Sql.Exec("UPDATE dbo.BackupRun SET EndAt = SYSDATETIME(), Error = N'Dừng giữa chừng (MesWeb khởi động lại).' WHERE EndAt IS NULL"); } catch (Exception ex) { LogErr("dọn trạng thái treo khi khởi động: " + ex.Message); }
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(30));
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref _tickBusy, 1) == 1) return;
            try
            {
                if (_running != null || !Installed()) return;
                var s = Load(); if (!s.Auto) return;
                var now = DateTime.Now; var at = DateTime.Today + s.Time;
                if (s.Days.Count > 0 && !s.Days.Contains((int)now.DayOfWeek)) return;
                if (now < at || now > at.AddHours(3)) return;   // trễ quá 3 giờ (máy tắt) thì để hôm sau
                if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.BackupRun WHERE Kind = N'Auto' AND StartAt >= @a", "@a", at)) > 0) return;
                StartJob("Auto", null, null);
            }
            catch (Exception ex) { LogErr("lịch: " + ex.Message); }
            finally { Interlocked.Exchange(ref _tickBusy, 0); }
        }

        static DateTime _lastErr = DateTime.MinValue;
        static void LogErr(string m) { if ((DateTime.Now - _lastErr).TotalMinutes >= 10) { _lastErr = DateTime.Now; Program.Log("Sao lưu: " + m); } }

        // ================================================================== chạy (1 việc một lúc)
        static string _running;          // loại việc đang chạy
        static string _step = "";        // bước hiện tại (hiện trên trang)
        static int _runId;

        static void StartJob(string kind, string user, string arg)
        {
            lock (_lock)
            {
                if (_running != null) throw new ApiException(409, "Đang chạy: " + _step + " – chờ xong rồi thử lại.");
                _running = kind; _step = "bắt đầu";
            }
            int id = Convert.ToInt32(Sql.Scalar("INSERT dbo.BackupRun (Kind, UserName) VALUES (@k, @u); SELECT SCOPE_IDENTITY();", "@k", kind, "@u", (object)user ?? DBNull.Value));
            _runId = id;
            var th = new Thread(() =>
            {
                var r = new Dictionary<string, object>(); string err = null;
                try
                {
                    var s = Load();
                    if (kind == "Test") DoTest(s, r);
                    else if (kind == "Restore") DoRestore(s, arg, r);
                    else DoBackup(s, kind, r);
                }
                catch (Exception ex) { err = ex is BackupException || ex is ApiException ? ex.Message : ex.GetType().Name + ": " + ex.Message; Program.Log("Sao lưu (" + kind + "): lỗi – " + err); }
                try
                {
                    var sb = new StringBuilder("UPDATE dbo.BackupRun SET EndAt = SYSDATETIME(), Error = @e");
                    var p = new List<object> { "@e", err == null ? (object)DBNull.Value : Cut(err, 1000), "@id", id };
                    foreach (var kv in r) { sb.Append(", " + kv.Key + " = @" + kv.Key); p.Add("@" + kv.Key); p.Add(kv.Value ?? DBNull.Value); }
                    sb.Append(" WHERE Id = @id");
                    Sql.Exec(sb.ToString(), p.ToArray());
                    Sql.Exec("DELETE dbo.BackupRun WHERE StartAt < DATEADD(year, -2, SYSDATETIME())");
                }
                catch (Exception ex) { Program.Log("Sao lưu: không ghi được kết quả – " + ex.Message); }
                lock (_lock) { _running = null; _step = ""; }
            }) { IsBackground = true, Name = "Backup-" + kind };
            th.Start();
        }
        static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }
        static void Step(string s) { _step = s; }

        // ---- SQL bằng tài khoản Windows của dịch vụ (BACKUP / RESTORE)
        static string DbName { get { return new SqlConnectionStringBuilder(Sql.ConnectionString).InitialCatalog; } }
        static string AdminCs(string db)
        {
            var b = new SqlConnectionStringBuilder(Sql.ConnectionString);
            b.Remove("User ID"); b.Remove("Password"); b.IntegratedSecurity = true; b.InitialCatalog = db; b.ApplicationName = "MesWeb SaoLuu"; b.ConnectTimeout = 15;
            return b.ConnectionString;
        }
        static DataTable AdminQuery(string db, string sql, params object[] nv)
        {
            using (var c = new SqlConnection(AdminCs(db)))
            using (var cmd = new SqlCommand(sql, c) { CommandTimeout = 3600 })
            {
                for (int i = 0; i + 1 < nv.Length; i += 2) cmd.Parameters.AddWithValue((string)nv[i], nv[i + 1] ?? DBNull.Value);
                var t = new DataTable(); c.Open(); using (var rd = cmd.ExecuteReader()) t.Load(rd); return t;
            }
        }

        static string DefaultDir()
        {
            int n; var bk = CommMonitorApi.LastBackup(out n);
            if (bk != null) return bk.DirectoryName;
            return Path.Combine(CommMonitorApi.DataDrive + "\\", "MES_Backup");
        }
        static string DirOf(Settings s) { return string.IsNullOrWhiteSpace(s.Dir) ? DefaultDir() : s.Dir.Trim(); }

        static string SevenZip()
        {
            foreach (var p in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"C:\Program Files" })
            {
                if (string.IsNullOrEmpty(p)) continue;
                var f = Path.Combine(p, "7-Zip", "7z.exe"); if (File.Exists(f)) return f;
            }
            return null;
        }

        static int Run(string exe, string args, int timeoutMin, out string output)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                _curProc = p;
                try
                {
                    var so = p.StandardOutput.ReadToEndAsync(); var se = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMin * 60000)) { Program.KillTree(p); output = "quá " + timeoutMin + " phút"; return -1; }     // 03/12/2026 (D4.6): diệt cả tiến trình con
                    output = (so.Result + " " + se.Result).Trim(); return p.ExitCode;
                }
                finally { _curProc = null; }
            }
        }
        static string Q(string path) { return "\"" + path.Replace("\"", "") + "\""; }

        // ---- 1 lần sao lưu
        static void DoBackup(Settings s, string kind, Dictionary<string, object> r)
        {
            string dir = DirOf(s); Directory.CreateDirectory(dir);
            string db = DbName; FileInfo bak = null;
            if (kind == "Auto")   // tác vụ 02:00 cũ vừa sao lưu → dùng lại
            {
                var recent = new DirectoryInfo(dir).GetFiles("MES_2*.bak").Where(f => f.LastWriteTime > DateTime.Now.AddHours(-2)).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                if (recent != null) { bak = recent; r["Note"] = "Dùng bản tác vụ 02:00 vừa tạo."; }
            }
            if (bak == null)
            {
                Step("sao lưu database " + db);
                string path = Path.Combine(dir, "MES_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".bak");
                try { AdminQuery("master", "BACKUP DATABASE " + QuoteName(db) + " TO DISK = @f WITH INIT, COMPRESSION, CHECKSUM", "@f", path); }
                catch (SqlException ex)
                {
                    if (ex.Message.IndexOf("COMPRESSION", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new BackupException("SQL không sao lưu được vào " + dir + ": " + ex.Message + " (thư mục phải cho dịch vụ SQL Server quyền ghi – như CongCu\\CAI_SAO_LUU.bat).");
                    AdminQuery("master", "BACKUP DATABASE " + QuoteName(db) + " TO DISK = @f WITH INIT, CHECKSUM", "@f", path);
                }
                bak = new FileInfo(path);
            }
            r["BakFile"] = bak.FullName; r["BakMB"] = Math.Round(bak.Length / 1048576m, 1);
            Step("kiểm tra file sao lưu");
            AdminQuery("master", "RESTORE VERIFYONLY FROM DISK = @f WITH CHECKSUM", "@f", bak.FullName);
            r["LocalOk"] = true;

            // nén + mã hóa
            string zip = null; string zipPass = Unprotect(s.ZipPass);
            if (zipPass != "")
            {
                Step("nén + mã hóa (7z)");
                string z7 = SevenZip(); if (z7 == null) throw new BackupException("Chưa cài 7-Zip trên server (C:\\Program Files\\7-Zip\\7z.exe).");
                zip = Path.ChangeExtension(bak.FullName, ".7z"); if (File.Exists(zip)) File.Delete(zip);
                var items = new List<string> { Q(bak.FullName) };
                if (s.IncConfig)
                    foreach (var cfg in new[] { @"Web\MesWeb.exe.config", @"Collector\MesCollector.exe.config", @"Collector\InjectionCollector.exe.config" })
                    {
                        var f = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", cfg)); if (File.Exists(f)) items.Add(Q(f));
                    }
                string o; int code = Run(z7, "a -t7z -mx=5 -mhe=on -y -p" + Q(zipPass) + " " + Q(zip) + " " + string.Join(" ", items), 60, out o);
                if (code != 0 || !File.Exists(zip)) throw new BackupException("7-Zip lỗi (mã " + code + "): " + Cut(o, 300));
                Step("kiểm tra file .7z");
                code = Run(z7, "t -y -p" + Q(zipPass) + " " + Q(zip), 60, out o);
                if (code != 0) throw new BackupException("7-Zip kiểm tra file .7z lỗi (mã " + code + "): " + Cut(o, 300));
                r["ZipFile"] = zip; r["ZipMB"] = Math.Round(new FileInfo(zip).Length / 1048576m, 1); r["PasswordNo"] = s.ZipPassNo;
            }
            else if (s.CloudOn) throw new BackupException("Chưa đặt mật khẩu mã hóa – không gửi bản sao lưu ra ngoài khi chưa mã hóa.");

            // thư mục thứ 2
            if (!string.IsNullOrWhiteSpace(s.CopyDir))
            {
                Step("chép sang " + s.CopyDir);
                try
                {
                    string cd = s.CopyDir.Trim(); Directory.CreateDirectory(cd);
                    string src = zip ?? bak.FullName, dst = Path.Combine(cd, Path.GetFileName(src));
                    File.Copy(src, dst + ".tmp", true); if (File.Exists(dst)) File.Delete(dst); File.Move(dst + ".tmp", dst);
                    if (s.IncPhotos) { int n = MirrorPhotos(Path.Combine(cd, "MES_Anh")); r["Note"] = ((r.ContainsKey("Note") ? r["Note"] + " " : "") + "Ảnh mới chép: " + n + "."); }
                    Clean(cd, s.KeepDays);
                    r["CopyOk"] = true;
                }
                catch (Exception ex) { r["CopyOk"] = false; throw new BackupException("Chép sang thư mục thứ 2 lỗi: " + ex.Message); }
            }

            // nơi lưu ngoài
            if (s.CloudOn)
            {
                var t = Target(s); r["CloudType"] = s.CloudType;
                string sub = (s.Folder ?? "").Trim().Trim('/', '\\') + "/" + DateTime.Now.ToString("yyyy");
                Exception last = null;
                for (int i = 1; i <= s.Retries; i++)
                {
                    try { Step("tải lên " + t.Name + (i > 1 ? " (lần " + i + ")" : "")); t.Upload(zip, sub, Path.GetFileName(zip)); last = null; break; }
                    catch (Exception ex) { last = ex; if (i < s.Retries) { Step("lỗi tải lên, chờ 10 phút thử lại: " + ex.Message); Thread.Sleep(TimeSpan.FromMinutes(10)); } }
                }
                if (last != null) { r["CloudOk"] = false; throw new BackupException("Tải lên " + t.Name + " lỗi: " + last.Message); }
                r["CloudOk"] = true; r["CloudPath"] = sub + "/" + Path.GetFileName(zip);
                try { Step("xóa bản cũ trên " + t.Name); int del = CloudRetention(t, s); if (del > 0) r["Note"] = ((r.ContainsKey("Note") ? r["Note"] + " " : "") + "Xóa " + del + " bản cũ trên nơi lưu ngoài."); }
                catch (Exception ex) { r["Note"] = ((r.ContainsKey("Note") ? r["Note"] + " " : "") + "Không xóa được bản cũ trên nơi lưu ngoài: " + Cut(ex.Message, 200)); }
            }

            Step("xóa bản cũ trên server");
            Clean(dir, s.KeepDays);
            if (kind == "Auto")
            {
                Step("dọn dữ liệu cũ (usp_PurgeOldData)");
                try { AdminQuery(db, "EXEC dbo.usp_PurgeOldData"); } catch (Exception ex) { LogErr("usp_PurgeOldData: " + ex.Message); }
            }
        }
        static string QuoteName(string n) { return "[" + n.Replace("]", "]]") + "]"; }

        /// <summary>Xóa MES_*.bak / .7z cũ hơn keepDays (luôn giữ 3 bản mới nhất) và xóa .bak cũ hơn backupKeepBak bản khi đã có .7z cùng tên.</summary>
        static void Clean(string dir, int keepDays)
        {
            var files = new DirectoryInfo(dir).GetFiles("MES_2*.*").Where(f => f.Extension == ".bak" || f.Extension == ".7z").OrderByDescending(f => f.LastWriteTime).ToList();
            foreach (var f in files.Skip(3)) if (f.LastWriteTime < DateTime.Now.AddDays(-keepDays)) try { f.Delete(); } catch (Exception ex) { LogErr("xóa bản sao lưu cũ " + f.Name + ": " + ex.Message); }

            int keepBak = 2;
            try { keepBak = Math.Max(1, SysSettings.Int("backupKeepBak")); } catch { keepBak = 2; }
            var baks = new DirectoryInfo(dir).GetFiles("MES_2*.bak").Where(f => f.Extension.Equals(".bak", StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.LastWriteTime).ToList();
            foreach (var bak in baks.Skip(keepBak))
            {
                try
                {
                    var zip = new FileInfo(Path.ChangeExtension(bak.FullName, ".7z"));
                    if (zip.Exists && zip.Length > 0 && zip.LastWriteTime >= bak.LastWriteTime) bak.Delete();
                }
                catch (Exception ex) { LogErr("xóa file .bak đã nén " + bak.Name + ": " + ex.Message); }
            }
        }

        static int MirrorPhotos(string dest)
        {
            string root = PhotoStore.Root; if (!Directory.Exists(root)) return 0; int n = 0;
            foreach (var f in Directory.EnumerateFiles(root, "*.jpg", SearchOption.AllDirectories))
            {
                string d = Path.Combine(dest, f.Substring(root.TrimEnd('\\').Length + 1));
                if (File.Exists(d) && new FileInfo(d).Length == new FileInfo(f).Length) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(d)); File.Copy(f, d, true); n++;
            }
            return n;
        }

        /// <summary>Giữ KeepDaily ngày gần nhất + bản đầu tiên của mỗi tháng trong KeepMonthly tháng; -1 nếu nơi lưu không liệt kê được.</summary>
        static int CloudRetention(ICloudTarget t, Settings s)
        {
            string baseDir = (s.Folder ?? "").Trim().Trim('/', '\\'); var all = new List<CloudFile>();
            for (int y = DateTime.Now.Year - (s.KeepMonthly / 12 + 1); y <= DateTime.Now.Year; y++)
            {
                var l = t.List(baseDir + "/" + y); if (l == null) return 0; all.AddRange(l);
            }
            var re = new Regex(@"^MES_(\d{8})_(\d{4})\.7z$", RegexOptions.IgnoreCase);
            var dated = all.Select(f => { var m = re.Match(f.Name); DateTime d = DateTime.MinValue; return new { f, ok = m.Success && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d), d }; })
                           .Where(x => x.ok).OrderByDescending(x => x.d).ToList();
            var keep = new HashSet<CloudFile>();
            foreach (var day in dated.GroupBy(x => x.d.Date).Take(s.KeepDaily)) keep.Add(day.First().f);
            foreach (var mon in dated.GroupBy(x => new { x.d.Year, x.d.Month }).Take(s.KeepMonthly)) keep.Add(mon.Last().f);   // bản đầu tháng
            int n = 0;
            foreach (var x in dated) if (!keep.Contains(x.f)) { t.Delete(x.f.Dir, x.f.Name); n++; }
            return n;
        }

        // ---- thử kết nối: tải lên + xóa 1 file nhỏ
        static void DoTest(Settings s, Dictionary<string, object> r)
        {
            if (!s.CloudOn) throw new BackupException("Chưa bật nơi lưu ngoài.");
            var t = Target(s); r["CloudType"] = s.CloudType;
            string tmp = Path.Combine(Path.GetTempPath(), "MES_ThuKetNoi_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
            File.WriteAllText(tmp, "Thu ket noi sao luu InjectionMES " + DateTime.Now.ToString("s") + " – co the xoa file nay.");
            try
            {
                string sub = (s.Folder ?? "").Trim().Trim('/', '\\') + "/_thu";
                Step("thử tải lên " + t.Name); t.Upload(tmp, sub, Path.GetFileName(tmp));
                bool del = false; try { var l = t.List(sub); if (l != null) { t.Delete(sub, Path.GetFileName(tmp)); del = true; } } catch { }
                r["CloudOk"] = true; r["CloudPath"] = sub + "/" + Path.GetFileName(tmp);
                r["Note"] = "Kết nối " + t.Name + " được" + (del ? " (đã xóa file thử)." : ".");
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        // ---- khôi phục thử vào DB tạm MES_KIEMTRA_SAOLUU rồi xóa
        const string TestDb = "MES_KIEMTRA_SAOLUU";
        static void DoRestore(Settings s, string name, Dictionary<string, object> r)
        {
            var f = LocalFile(name); r["BakFile"] = f.FullName; string bak = f.FullName, tmpDir = null;
            try
            {
                if (f.Extension.Equals(".7z", StringComparison.OrdinalIgnoreCase))
                {
                    Step("giải nén " + f.Name);
                    string z7 = SevenZip(); if (z7 == null) throw new BackupException("Chưa cài 7-Zip trên server.");
                    string pw = Unprotect(s.ZipPass); if (pw == "") throw new BackupException("Chưa đặt mật khẩu mã hóa.");
                    tmpDir = Path.Combine(f.DirectoryName, "_kiemtra"); if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); Directory.CreateDirectory(tmpDir);
                    string o; int code = Run(z7, "x -y -p" + Q(pw) + " -o" + Q(tmpDir) + " " + Q(f.FullName) + " *.bak -r", 30, out o);
                    var b = Directory.GetFiles(tmpDir, "*.bak", SearchOption.AllDirectories).FirstOrDefault();
                    if (code != 0 || b == null) throw new BackupException("Giải nén lỗi (mã " + code + ") – sai mật khẩu mã hóa (bản này dùng mật khẩu số " + PassNoOf(f.FullName) + ")? " + Cut(o, 200));
                    bak = b;
                }
                Step("đọc danh sách file trong bản sao lưu");
                var fl = AdminQuery("master", "RESTORE FILELISTONLY FROM DISK = @f", "@f", bak);
                var paths = AdminQuery("master", "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(260)), CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(260))").Rows[0];
                var sb = new StringBuilder("RESTORE DATABASE " + QuoteName(TestDb) + " FROM DISK = @f WITH REPLACE, RECOVERY");
                var prm = new List<object> { "@f", bak }; int i = 0;
                foreach (DataRow row in fl.Rows)
                {
                    bool log = Convert.ToString(row["Type"]) == "L";
                    string dst = Path.Combine(Convert.ToString(log ? paths[1] : paths[0]), TestDb + "_" + i + (log ? ".ldf" : ".mdf"));
                    sb.Append(", MOVE @l" + i + " TO @p" + i); prm.Add("@l" + i); prm.Add(Convert.ToString(row["LogicalName"])); prm.Add("@p" + i); prm.Add(dst); i++;
                }
                Step("khôi phục thử vào " + TestDb);
                AdminQuery("master", sb.ToString(), prm.ToArray());
                var cnt = AdminQuery(TestDb, "SELECT (SELECT COUNT(*) FROM dbo.Machine) AS May, (SELECT COUNT(*) FROM dbo.Mold) AS Khuon, (SELECT COUNT(*) FROM dbo.Shot) AS Shot, " +
                                             "(SELECT MAX(Ts) FROM dbo.Shot) AS ShotMoiNhat, (SELECT COUNT(*) FROM dbo.AppUser) AS NguoiDung").Rows[0];
                r["Note"] = string.Format(CultureInfo.GetCultureInfo("vi-VN"), "Khôi phục được: {0} máy, {1} khuôn, {2:N0} shot (mới nhất {3:dd/MM/yyyy HH:mm}), {4} người dùng.",
                                          cnt["May"], cnt["Khuon"], cnt["Shot"], cnt["ShotMoiNhat"] is DBNull ? (object)"–" : cnt["ShotMoiNhat"], cnt["NguoiDung"]);
                r["LocalOk"] = true;
            }
            finally
            {
                try { AdminQuery("master", "IF DB_ID(@d) IS NOT NULL BEGIN ALTER DATABASE " + QuoteName(TestDb) + " SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE " + QuoteName(TestDb) + "; END", "@d", TestDb); }
                catch (Exception ex) { LogErr("xóa DB thử: " + ex.Message); }
                if (tmpDir != null) try { Directory.Delete(tmpDir, true); } catch { }
            }
        }
        static object PassNoOf(string zip)
        {
            try { return Sql.Scalar("SELECT TOP (1) PasswordNo FROM dbo.BackupRun WHERE ZipFile = @z ORDER BY Id DESC", "@z", zip) ?? "?"; } catch { return "?"; }
        }

        /// <summary>File sao lưu trong thư mục sao lưu (chỉ tên, không cho đường dẫn).</summary>
        static FileInfo LocalFile(string name)
        {
            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name) || !Regex.IsMatch(name, @"^MES_[\w-]+\.(bak|7z)$", RegexOptions.IgnoreCase))
                throw new ApiException(400, "Tên file không hợp lệ.");
            var f = new FileInfo(Path.Combine(DirOf(Load()), name));
            if (!f.Exists) throw new ApiException(404, "Không còn file " + name + ".");
            return f;
        }

        // ================================================================== API
        static object GetSettings(Ctx c)
        {
            var s = Load(); string dir = DirOf(s);
            object last = null, lastOk = null, lastCloud = null;
            if (Installed())
            {
                last = Sql.Query("SELECT TOP (1) * FROM dbo.BackupRun WHERE Kind IN (N'Auto', N'Manual') ORDER BY Id DESC");
                lastOk = Sql.Scalar("SELECT MAX(EndAt) FROM dbo.BackupRun WHERE Kind IN (N'Auto', N'Manual') AND Error IS NULL");
                lastCloud = Sql.Scalar("SELECT MAX(EndAt) FROM dbo.BackupRun WHERE Kind IN (N'Auto', N'Manual') AND CloudOk = 1");
            }
            int nb; var bk = CommMonitorApi.LastBackup(out nb);
            return Json.Obj("cfg", ToJson(s, false), "dirResolved", dir, "defaultDir", DefaultDir(), "sevenZip", SevenZip(), "installed", Installed(), "db", DbName,
                            "running", _running, "step", _step, "runId", _runId, "last", last, "lastOk", lastOk is DBNull ? null : lastOk, "lastCloud", lastCloud is DBNull ? null : lastCloud,
                            "lastBak", bk == null ? null : Json.Obj("file", bk.FullName, "at", bk.LastWriteTime, "mb", Math.Round(bk.Length / 1048576.0, 1)),
                            "types", new[] { Json.Obj("id", "folder", "name", "Thư mục mạng / NAS / ổ khác"), Json.Obj("id", "email", "name", "Email (SMTP)"), Json.Obj("id", "inet", "name", "Drive iNET (mail.kbtech.biz)") });
        }

        static object SaveSettings(Ctx c)
        {
            var b = c.Body; var s = Load(); var old = ToJson(s, false);
            Func<string, string, string> S = (k, d) => { object v; return b.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : d; };
            Func<string, bool, bool> Bo = (k, d) => { object v; return b.TryGetValue(k, out v) && v is bool ? (bool)v : d; };
            Func<string, int, int, int, int> I = (k, d, a, z) => { int v; if (!int.TryParse(S(k, d.ToString()), out v)) throw new ApiException(400, "Số không hợp lệ: " + k); if (v < a || v > z) throw new ApiException(400, k + " phải từ " + a + " đến " + z + "."); return v; };
            s.Auto = Bo("auto", s.Auto);
            TimeSpan t; if (!TimeSpan.TryParse(S("time", "02:30"), CultureInfo.InvariantCulture, out t) || t < TimeSpan.Zero || t >= TimeSpan.FromDays(1)) throw new ApiException(400, "Giờ chạy không hợp lệ (HH:mm).");
            s.Time = t;
            object dv; if (b.TryGetValue("days", out dv) && dv is List<object>) s.Days = ((List<object>)dv).Select(x => Convert.ToInt32(x, CultureInfo.InvariantCulture)).Where(x => x >= 0 && x <= 6).Distinct().OrderBy(x => x).ToList();
            s.Dir = S("dir", ""); s.KeepDays = I("keepDays", 30, 3, 3650); s.CopyDir = S("copyDir", "");
            foreach (var d in new[] { s.Dir, s.CopyDir }) if (d != "" && !Path.IsPathRooted(d)) throw new ApiException(400, "Thư mục phải là đường dẫn đầy đủ (D:\\… hoặc \\\\máy\\…): " + d);
            if (s.CopyDir != "" && string.Equals(Path.GetFullPath(s.CopyDir).TrimEnd('\\'), Path.GetFullPath(DirOf(s)).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new ApiException(400, "Thư mục thứ 2 phải khác thư mục sao lưu.");
            s.IncPhotos = Bo("incPhotos", false); s.IncConfig = Bo("incConfig", false); s.Hint = S("hint", "");
            string zp = S("zipPass", ""), zp2 = S("zipPass2", "");
            if (zp != "")
            {
                if (zp != zp2) throw new ApiException(400, "Hai lần nhập mật khẩu mã hóa không khớp.");
                if (zp.Length < 8) throw new ApiException(400, "Mật khẩu mã hóa tối thiểu 8 ký tự.");
                if (zp.Contains("\"")) throw new ApiException(400, "Mật khẩu mã hóa không được chứa dấu \".");
                s.ZipPass = Protect(zp); s.ZipPassNo++;
            }
            if (Bo("clearZipPass", false)) { s.ZipPass = ""; s.ZipPassNo++; }
            s.CloudOn = Bo("cloudOn", false); s.CloudType = S("cloudType", "folder");
            if (!new[] { "folder", "email", "inet" }.Contains(s.CloudType)) throw new ApiException(400, "Loại nơi lưu không hợp lệ.");
            s.Url = S("url", ""); s.User = S("user", ""); s.Folder = S("folder", "MES_Backup");
            if (s.Folder.Contains("..")) throw new ApiException(400, "Thư mục trên nơi lưu không hợp lệ.");
            string pw = S("pass", ""); if (pw != "") s.Pass = Protect(pw); if (Bo("clearPass", false)) s.Pass = "";
            s.SmtpHost = S("smtpHost", ""); s.SmtpPort = I("smtpPort", 587, 1, 65535); s.SmtpSsl = Bo("smtpSsl", true); s.MailTo = S("mailTo", ""); s.MaxMB = I("maxMB", 20, 1, 100);
            s.KeepDaily = I("keepDaily", 30, 1, 3650); s.KeepMonthly = I("keepMonthly", 12, 0, 240); s.Retries = I("retries", 3, 1, 10);
            if (s.CloudOn)
            {
                if (s.ZipPass == "") throw new ApiException(400, "Bật nơi lưu ngoài thì phải đặt mật khẩu mã hóa.");
                if (s.CloudType == "folder" && !Path.IsPathRooted(s.Url)) throw new ApiException(400, "Nhập đường dẫn thư mục (\\\\máy\\thư mục hoặc E:\\…).");
                if (s.CloudType == "email" && (s.SmtpHost == "" || s.MailTo == "")) throw new ApiException(400, "Nhập máy chủ SMTP và địa chỉ nhận.");
                if (s.CloudType == "inet" && (s.Url == "" || s.User == "")) throw new ApiException(400, "Nhập địa chỉ Drive và tài khoản.");
            }
            if (s.CloudType == "inet" && s.Url != "")
            {
                s.Url = InetDriveTarget.Origin(s.Url);   // lưu gọn https://mail.kbtech.biz
                CheckPublicHttps(s.Url);
            }
            Save(s, c.Session.UserName);
            var now = ToJson(s, false); var diff = now.Where(kv => !old.ContainsKey(kv.Key) || Json.Write(old[kv.Key]) != Json.Write(kv.Value)).Select(kv => kv.Key + "=" + Json.Write(kv.Value));
            c.Audit("Sao lưu: cài đặt", Cut(string.Join(", ", diff), 1000));   // không có mật khẩu (ToJson không kèm)
            return GetSettings(c);
        }

        static object Runs(Ctx c)
        {
            Need();
            DateTime to = c.QDate("to", DateTime.Today).Date.AddDays(1), from = c.QDate("from", DateTime.Today.AddDays(-60)).Date;
            return Sql.Query("SELECT TOP (1000) * FROM dbo.BackupRun WHERE StartAt >= @a AND StartAt < @b ORDER BY Id DESC", "@a", from, "@b", to);
        }

        static object Files(Ctx c)
        {
            var s = Load(); string dir = DirOf(s); var list = new List<object>();
            if (Directory.Exists(dir))
                foreach (var f in new DirectoryInfo(dir).GetFiles("MES_*.*").Where(f => f.Extension == ".bak" || f.Extension == ".7z").OrderByDescending(f => f.LastWriteTime))
                    list.Add(Json.Obj("name", f.Name, "at", f.LastWriteTime, "mb", Math.Round(f.Length / 1048576.0, 1), "kind", f.Extension == ".7z" ? "Đã mã hóa" : "Bản gốc"));
            object cloud = null; string cloudErr = null;
            if (s.CloudOn)
                try
                {
                    var t = Target(s); var l = new List<object>(); bool can = true;
                    for (int y = DateTime.Now.Year - 1; y <= DateTime.Now.Year && can; y++)
                    {
                        var x = t.List((s.Folder ?? "").Trim().Trim('/', '\\') + "/" + y); if (x == null) { can = false; break; }
                        l.AddRange(x.OrderByDescending(f => f.Name).Select(f => (object)Json.Obj("name", f.Name, "dir", f.Dir, "mb", Math.Round(f.Size / 1048576.0, 1), "at", f.Time)));
                    }
                    cloud = can ? l : null; if (!can) cloudErr = t.Name + " không liệt kê được file (xem trong hộp thư / trang web của nơi lưu).";
                }
                catch (Exception ex) { cloudErr = ex.Message; }
            return Json.Obj("dir", dir, "files", list, "cloud", cloud, "cloudErr", cloudErr);
        }

        // ---------------------------------------------------------------- thông báo (Notify.cs, loại "Sự cố hệ thống MES")
        internal static List<NotifyApi.Incident> Detect()
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            var t = Sql.Query("SELECT TOP (1) Id, Kind, StartAt, Error FROM dbo.BackupRun WHERE Kind IN (N'Auto', N'Manual') AND EndAt IS NOT NULL ORDER BY Id DESC");
            if (t.Rows.Count == 1 && !(t.Rows[0]["Error"] is DBNull) && ((DateTime)t.Rows[0]["StartAt"]).AddHours(SysSettings.Num("backupLateHours")) > DateTime.Now)
            {
                var i = new NotifyApi.Incident { Key = "BACKUPERR@" + t.Rows[0]["Id"] };
                i.Vars["van_de"] = "Sao lưu lỗi"; i.Vars["noi_dung"] = Cut("Lần sao lưu " + ((DateTime)t.Rows[0]["StartAt"]).ToString("HH:mm dd/MM") + ": " + t.Rows[0]["Error"], 300) + " – xem Hệ thống → Sao lưu dữ liệu.";
                list.Add(i);
            }
            var s = Load();
            if (s.Auto && s.CloudOn)
            {
                var lc = Sql.Scalar("SELECT MAX(EndAt) FROM dbo.BackupRun WHERE Kind IN (N'Auto', N'Manual') AND CloudOk = 1");
                var since = Sql.Scalar("SELECT MIN(UpdatedAt) FROM dbo.WebSetting WHERE Name = N'Backup'");
                DateTime last = lc is DateTime ? (DateTime)lc : (since is DateTime ? (DateTime)since : DateTime.Now);
                if (last.AddHours(SysSettings.Num("backupLateHours") + (s.Days.Count > 0 ? 24 * 6 : 0)) < DateTime.Now)
                {
                    var i = new NotifyApi.Incident { Key = "BACKUPCLOUD@" + last.ToString("yyyyMMddHHmm") };
                    i.Vars["van_de"] = "Sao lưu ra ngoài quá hạn";
                    i.Vars["noi_dung"] = "Lần tải lên nơi lưu ngoài thành công gần nhất: " + (lc is DateTime ? last.ToString("HH:mm dd/MM") : "chưa có") + ". Xem Hệ thống → Sao lưu dữ liệu.";
                    list.Add(i);
                }
            }
            return list;
        }

        // ================================================================== nơi lưu ngoài
        internal class CloudFile { public string Dir, Name; public long Size; public DateTime Time; }
        internal interface ICloudTarget
        {
            string Name { get; }
            void Upload(string localFile, string dir, string name);
            /// <summary>null = nơi lưu không liệt kê được (vd. email).</summary>
            List<CloudFile> List(string dir);
            void Delete(string dir, string name);
        }

        static ICloudTarget Target(Settings s)
        {
            switch (s.CloudType)
            {
                case "folder": return new FolderTarget(s.Url, s.User, Unprotect(s.Pass));
                case "email": return new EmailTarget(s, Unprotect(s.Pass));
                case "inet": return new InetDriveTarget(s.Url, s.User, Unprotect(s.Pass));
            }
            throw new BackupException("Loại nơi lưu không hợp lệ: " + s.CloudType);
        }

        /// <summary>Thư mục: ổ khác / ổ mạng (\\NAS\thư mục, có thể kèm tài khoản Windows của NAS).</summary>
        class FolderTarget : ICloudTarget
        {
            readonly string _root, _user, _pass;
            public FolderTarget(string root, string user, string pass) { _root = (root ?? "").Trim().TrimEnd('\\'); _user = user; _pass = pass; }
            public string Name { get { return "thư mục " + _root; } }
            void Connect()
            {
                if (_root.StartsWith(@"\\") && !string.IsNullOrEmpty(_user))
                {
                    var parts = _root.Substring(2).Split('\\'); string share = @"\\" + parts[0] + (parts.Length > 1 ? "\\" + parts[1] : "");
                    var nr = new NetResource { dwType = 1, lpRemoteName = share };
                    int e = WNetAddConnection2(nr, _pass, _user, 0);
                    if (e != 0 && e != 1219 && e != 85) throw new BackupException("Không kết nối được " + share + " (lỗi Windows " + e + (e == 1326 ? " – sai tài khoản / mật khẩu" : e == 53 ? " – không thấy máy" : "") + ").");
                }
            }
            string P(string dir) { return Path.Combine(_root, (dir ?? "").Replace('/', '\\')); }
            public void Upload(string local, string dir, string name)
            {
                Connect(); string d = P(dir); Directory.CreateDirectory(d); string dst = Path.Combine(d, name);
                File.Copy(local, dst + ".tmp", true); if (File.Exists(dst)) File.Delete(dst); File.Move(dst + ".tmp", dst);
                if (new FileInfo(dst).Length != new FileInfo(local).Length) throw new BackupException("Kích thước file sau khi chép không khớp.");
            }
            public List<CloudFile> List(string dir)
            {
                Connect(); string d = P(dir); if (!Directory.Exists(d)) return new List<CloudFile>();
                return new DirectoryInfo(d).GetFiles().Select(f => new CloudFile { Dir = dir, Name = f.Name, Size = f.Length, Time = f.LastWriteTime }).ToList();
            }
            public void Delete(string dir, string name) { Connect(); var f = Path.Combine(P(dir), name); if (File.Exists(f)) File.Delete(f); }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            class NetResource { public int dwScope; public int dwType; public int dwDisplayType; public int dwUsage; public string lpLocalName; public string lpRemoteName; public string lpComment; public string lpProvider; }
            [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetAddConnection2(NetResource nr, string password, string user, int flags);
        }

        /// <summary>Email (SMTP): gửi file đã mã hóa đính kèm. Không liệt kê / xóa được – bản cũ tự xóa trong hộp thư nếu cần.</summary>
        class EmailTarget : ICloudTarget
        {
            readonly Settings _s; readonly string _pass;
            public EmailTarget(Settings s, string pass) { _s = s; _pass = pass; }
            public string Name { get { return "email " + _s.MailTo; } }
            public void Upload(string local, string dir, string name)
            {
                long mb = new FileInfo(local).Length / 1048576;
                if (mb >= _s.MaxMB) throw new BackupException("File " + mb + " MB lớn hơn giới hạn email " + _s.MaxMB + " MB.");
                using (var cl = new SmtpClient(_s.SmtpHost, _s.SmtpPort) { EnableSsl = _s.SmtpSsl, Timeout = 600000 })
                using (var m = new MailMessage(string.IsNullOrEmpty(_s.User) ? _s.MailTo : _s.User, _s.MailTo))
                {
                    if (!string.IsNullOrEmpty(_s.User)) cl.Credentials = new System.Net.NetworkCredential(_s.User, _pass);
                    m.Subject = "[MES sao lưu] " + name; m.SubjectEncoding = Encoding.UTF8; m.BodyEncoding = Encoding.UTF8;
                    m.Body = "Bản sao lưu InjectionMES " + name + " (" + dir + "), tạo lúc " + DateTime.Now.ToString("HH:mm dd/MM/yyyy") + ".\r\nFile đã mã hóa bằng mật khẩu mã hóa trên trang Sao lưu dữ liệu.";
                    m.Attachments.Add(new Attachment(local));
                    try { cl.Send(m); }
                    catch (SmtpException ex)
                    {
                        string why = ex.Message; for (var e = ex.InnerException; e != null; e = e.InnerException) why += " → " + e.Message;
                        throw new BackupException("Gửi email lỗi: " + why);
                    }
                }
            }
            public List<CloudFile> List(string dir) { return null; }
            public void Delete(string dir, string name) { }
        }

        /// <summary>
        /// Drive iNET (mail.kbtech.biz – iNET OneMail). Không có API công khai: dùng đúng các lệnh trang web Drive gọi
        /// (ghi lại 26/11/2026 khi anh Sơn đăng nhập trong trình duyệt của Claude):
        ///  - Đăng nhập: POST {url}/api/user/login {account, password, fingerPrintId} → cookie "onemail-session" (mọi lệnh Drive dùng cookie này).
        ///    Thành công: values.account; tài khoản bật xác thực 2 lớp / thiết bị lạ: values.message / values.mfaType → báo lỗi.
        ///  - Liệt kê: POST {url}/drive/api/v1/user-fm-list {data:{page_size, start_after_path, start_number_mongo, share_id, path:"home/<thư mục>/", tag_id}}.
        ///  - Tải lên (≤ 200 MB): user-fm-fast-upload-file {data:{fileName:"home/<thư mục>/<tên>", nameAction:"", size, share_id:""}} → values.url (S3 ký sẵn)
        ///    → PUT nội dung (application/octet-stream) → user-fm-fast-upload-file nameAction:"upload_custom" (xác nhận). Thư mục cha tự tạo.
        ///  - Xóa: user-fm-move-trash-file {data:[{path, meta_uuid, name, size, lastModified}]} → values[0].path "trash/…"
        ///    → user-fm-list-trash {data:{path:"trash/<thư mục>/"}} → user-fm-delete-file (xóa hẳn đúng file đó, không xóa cả thư mục).
        /// API nội bộ có thể đổi khi iNET nâng cấp – lỗi sẽ hiện ở Lịch sử + thông báo "Sự cố hệ thống MES".
        /// </summary>
        static void CheckPublicHttps(string url)
        {
            const string msg = "Địa chỉ lưu trữ Internet phải là https công cộng.";
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || !string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(u.DnsSafeHost))
                throw new ApiException(400, msg);
            System.Net.IPAddress[] addrs;
            System.Net.IPAddress parsed;
            if (System.Net.IPAddress.TryParse(u.DnsSafeHost, out parsed)) addrs = new[] { parsed };
            else
            {
                try { addrs = System.Net.Dns.GetHostAddresses(u.DnsSafeHost); }
                catch { throw new ApiException(400, msg); }
            }
            if (addrs == null || addrs.Length == 0) throw new ApiException(400, msg);
            foreach (var raw in addrs)
            {
                var ip = raw.IsIPv4MappedToIPv6 ? raw.MapToIPv4() : raw;
                if (System.Net.IPAddress.IsLoopback(ip)) throw new ApiException(400, msg);
                byte[] b = ip.GetAddressBytes();
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    if (b[0] == 0 || b[0] == 10 || b[0] == 127 ||
                        (b[0] == 169 && b[1] == 254) ||
                        (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                        (b[0] == 192 && b[1] == 168) ||
                        (b[0] == 100 && b[1] >= 64 && b[1] <= 127))
                        throw new ApiException(400, msg);
                }
                else if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                {
                    if (ip.Equals(System.Net.IPAddress.IPv6Any) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC)
                        throw new ApiException(400, msg);
                }
                else throw new ApiException(400, msg);
            }
        }

        class InetDriveTarget : ICloudTarget
        {
            readonly string _url, _user, _pass;
            System.Net.CookieContainer _jar;
            public InetDriveTarget(string url, string user, string pass) { _url = Origin(url); _user = (user ?? "").Trim(); _pass = pass ?? ""; }

            /// <summary>Chỉ lấy https://máy (bỏ /drive, /login, dấu / cuối; thiếu https:// thì thêm) – 26/11/2026 anh nhập ".../drive" bị lỗi.</summary>
            internal static string Origin(string url)
            {
                string u = (url ?? "").Trim(); if (u == "") return "";
                if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u;
                Uri x; return Uri.TryCreate(u, UriKind.Absolute, out x) ? x.GetLeftPart(UriPartial.Authority) : u.TrimEnd('/');
            }
            public string Name { get { return "Drive iNET " + _url.Replace("https://", ""); } }

            static string FingerPrint()   // cố định theo máy server (Drive nhớ thiết bị đã đăng nhập)
            {
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("InjectionMES|" + Environment.MachineName))).Replace("-", "").Substring(0, 32).ToLowerInvariant();
            }

            Dictionary<string, object> Send(string url, string json, bool login = false)
            {
                CheckPublicHttps(url);
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                req.AllowAutoRedirect = false;
                req.Method = "POST"; req.ContentType = "application/json"; req.Accept = "application/json"; req.CookieContainer = _jar;
                req.UserAgent = "InjectionMES-SaoLuu"; req.Timeout = 60000; req.ReadWriteTimeout = 60000;
                var body = Encoding.UTF8.GetBytes(json); req.ContentLength = body.Length;
                using (var st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                string text; int code;
                try { using (var res = (System.Net.HttpWebResponse)req.GetResponse()) using (var rd = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { text = rd.ReadToEnd(); code = (int)res.StatusCode; } }
                catch (System.Net.WebException ex)
                {
                    var res = ex.Response as System.Net.HttpWebResponse; if (res == null) throw new BackupException("Không kết nối được " + _url + ": " + ex.Message);
                    using (res) using (var rd = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { text = rd.ReadToEnd(); code = (int)res.StatusCode; }
                    if (code == 401 && !login) throw new UnauthorizedAccessException();
                }
                Dictionary<string, object> j = null;
                try { j = MiniJson.Parse(text) as Dictionary<string, object>; } catch (FormatException) { }
                if (j == null) throw new BackupException("Drive trả lời không phải dữ liệu (HTTP " + code + ", " + url + ") – kiểm tra Địa chỉ (chỉ cần https://mail.kbtech.biz).");
                return j;
            }
            static string Msg(Dictionary<string, object> j)
            {
                var v = MiniJson.Obj(j, "values"); string m = v != null ? MiniJson.Str(v, "message", "") : "";
                if (m == "") m = MiniJson.Str(j, "message", ""); if (m == "") m = MiniJson.Str(j, "status", "");
                return m;
            }

            void Login()
            {
                if (_url == "" || _user == "" || _pass == "") throw new BackupException("Thiếu địa chỉ / tài khoản / mật khẩu Drive iNET.");
                _jar = new System.Net.CookieContainer();
                var j = Send(_url + "/api/user/login", Json.Write(Json.Obj("account", _user, "password", _pass, "fingerPrintId", FingerPrint())), true);
                var v = MiniJson.Obj(j, "values");
                if (v != null && MiniJson.Str(v, "account", "") != "" && _jar.GetCookies(new Uri(_url))["onemail-session"] != null) return;
                string mfa = v != null ? MiniJson.Str(v, "mfaType", "") : "";
                string m = Msg(j);
                throw new BackupException("Đăng nhập Drive iNET không được" + (mfa != "" ? " – tài khoản bật xác thực 2 lớp (" + mfa + "), cần tài khoản không bật 2 lớp" : "") +
                                          (m != "" && m != "success" ? " (" + m + ")" : "") + ". Kiểm tra tài khoản / mật khẩu; thử đăng nhập trên web xem có bị hỏi mã xác nhận không.");
            }

            Dictionary<string, object> Api(string name, object data)
            {
                if (_jar == null) Login();
                string json = Json.Write(Json.Obj("data", data));
                Dictionary<string, object> j;
                try { j = Send(_url + "/drive/api/v1/" + name, json); }
                catch (UnauthorizedAccessException) { Login(); j = Send(_url + "/drive/api/v1/" + name, json); }
                if (MiniJson.Str(j, "status", "") != "success") throw new BackupException("Drive iNET " + name + ": " + Cut(Json.Write(j), 300));
                return j;
            }

            static string Home(string dir) { dir = (dir ?? "").Trim('/'); return "home/" + (dir == "" ? "" : dir + "/"); }

            List<Dictionary<string, object>> Items(string dir)
            {
                var all = new List<Dictionary<string, object>>(); string after = "";
                for (int page = 0; page < 200; page++)   // Drive chỉ nhận page_size ≤ 50
                {
                    var j = Api("user-fm-list", Json.Obj("page_size", 50, "start_after_path", after, "start_number_mongo", 1, "share_id", "", "path", Home(dir), "tag_id", ""));
                    var v = MiniJson.Obj(j, "values"); var d = v == null ? null : MiniJson.Arr(v, "data");
                    if (d != null) all.AddRange(d.OfType<Dictionary<string, object>>());
                    after = v == null ? "" : MiniJson.Str(v, "nextObject", ""); if (after == "") break;
                }
                return all;
            }

            public void Upload(string local, string dir, string name)
            {
                long size = new FileInfo(local).Length;
                if (size > 200L * 1048576) throw new BackupException("File lớn hơn 200 MB – Drive iNET phải chia khúc (chưa hỗ trợ).");
                string key = Home(dir) + name;
                var a = Api("user-fm-fast-upload-file", Json.Obj("fileName", key, "nameAction", "", "size", size, "share_id", ""));
                var v = MiniJson.Obj(a, "values"); string put = v == null ? "" : MiniJson.Str(v, "url", "");
                if (put == "") throw new BackupException("Drive iNET không cấp địa chỉ tải lên (" + Msg(a) + ").");
                CheckPublicHttps(put);
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(put);
                req.AllowAutoRedirect = false;
                req.Method = "PUT"; req.ContentType = "application/octet-stream"; req.ContentLength = size; req.Timeout = 1800000; req.ReadWriteTimeout = 1800000; req.AllowWriteStreamBuffering = false;
                using (var st = req.GetRequestStream()) using (var fs = File.OpenRead(local)) fs.CopyTo(st, 1 << 20);
                try { using (var res = (System.Net.HttpWebResponse)req.GetResponse()) { if ((int)res.StatusCode >= 300) throw new BackupException("Tải lên kho Drive lỗi HTTP " + (int)res.StatusCode + "."); } }
                catch (System.Net.WebException ex) { throw new BackupException("Tải lên kho Drive lỗi: " + ex.Message); }
                Api("user-fm-fast-upload-file", Json.Obj("fileName", key, "nameAction", "upload_custom", "size", size, "share_id", ""));
                var it = Items(dir).FirstOrDefault(x => MiniJson.Str(x, "name", "") == name);
                if (it == null) throw new BackupException("Không thấy file " + name + " trên Drive sau khi tải lên.");
                if ((long)MiniJson.Num(it, "size", -1) != size) throw new BackupException("Kích thước file trên Drive (" + MiniJson.Num(it, "size", -1) + ") khác file gốc (" + size + ").");
            }

            public List<CloudFile> List(string dir)
            {
                return Items(dir).Where(x => !(x.ContainsKey("isDirectory") && x["isDirectory"] is bool && (bool)x["isDirectory"])).Select(x =>
                {
                    DateTime t; DateTime.TryParse(MiniJson.Str(x, "lastModified", ""), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t);
                    return new CloudFile { Dir = dir, Name = MiniJson.Str(x, "name", ""), Size = (long)MiniJson.Num(x, "size", 0), Time = t == DateTime.MinValue ? t : t.ToLocalTime() };
                }).ToList();
            }

            static Dictionary<string, object> Ref(Dictionary<string, object> x)
            {
                return Json.Obj("path", MiniJson.Str(x, "path", ""), "meta_uuid", MiniJson.Str(x, "meta_uuid", ""), "name", MiniJson.Str(x, "name", ""),
                                "size", (long)MiniJson.Num(x, "size", 0), "lastModified", MiniJson.Str(x, "lastModified", ""));
            }

            public void Delete(string dir, string name)
            {
                var it = Items(dir).FirstOrDefault(x => MiniJson.Str(x, "name", "") == name); if (it == null) return;
                var mt = Api("user-fm-move-trash-file", new List<object> { Ref(it) });
                var vs = MiniJson.Arr(mt, "values"); var first = vs == null ? null : vs.OfType<Dictionary<string, object>>().FirstOrDefault();
                string tp = first == null ? "" : MiniJson.Str(first, "path", ""); if (tp == "") return;   // đã vào thùng rác, không xóa hẳn được thì thôi
                string parent = tp.Substring(0, tp.LastIndexOf('/') + 1);
                var tr = Api("user-fm-list-trash", Json.Obj("page_size", 50, "start_after_path", "", "path", parent));
                var tv = MiniJson.Obj(tr, "values"); var td = tv == null ? null : MiniJson.Arr(tv, "data");
                var t = td == null ? null : td.OfType<Dictionary<string, object>>().FirstOrDefault(x => MiniJson.Str(x, "path", "") == tp);
                if (t != null) Api("user-fm-delete-file", new List<object> { Ref(t) });
            }
        }
    }
}
