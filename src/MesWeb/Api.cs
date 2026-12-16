using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Toàn bộ API JSON của MesWeb. Quyền được kiểm tra ở server cho từng API (tham số minRole khi Map).</summary>
    internal static partial class Api
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1);
        static readonly DateTime StartedAt = DateTime.Now;
        /// <summary>Mốc thời gian gửi cho biểu đồ: mili-giây tính từ 1970 theo GIỜ SERVER (trình duyệt hiển thị bằng hàm UTC nên luôn đúng giờ xưởng).</summary>
        static long Ms(DateTime t) { return (long)(t - Epoch).TotalMilliseconds; }

        public static void Register(WebServer w)
        {
            // ---- phiên đăng nhập
            w.Map("GET", "/api/health", null, GetHealth);
            w.Map("GET", "/api/session", null, GetSession);
            w.Map("POST", "/api/setup", null, Setup);
            w.Map("POST", "/api/login", null, Login);
            w.Map("POST", "/api/logout", null, Logout);
            w.Map("POST", "/api/password", Role.Viewer, ChangePassword);

            // ---- xem (mọi vai trò)
            w.Map("GET", "/api/lookups", Role.Viewer, Lookups);
            w.Map("GET", "/api/overview", Role.Viewer, c => {
                int? mid = c.QInt("machine");
                string cols = "SELECT MachineId, MachineCode, Name, Area, Status, StatusMinutes, ShiftShots, ShiftParts, LastCycleSec, StdCycleSec, MoldCode, ProductName, " +
                    "OEE, Availability, Performance, Quality, AlarmText, LastError, LastUpdate, ShotCount, MoldModel, MoldItem, MoldNo, MoldStart, ItemStart" +
                    (mid.HasValue ? ", ItemShots" : "") +
                    (HasOverviewWeight() ? ", PlannedSec, PlannedStopSec, RunSec, StdRunSec, RejectParts" : "") +
                    " FROM dbo.vw_MachineOverview";
                return mid.HasValue
                    ? Sql.Query(cols + " WHERE MachineId = @m", "@m", mid.Value)
                    : Sql.Query(cols + " ORDER BY SortOrder, MachineCode");
            });
            w.Map("GET", "/api/oee", Role.Viewer, Oee);
            w.Map("GET", "/api/oee/shift-detail", Role.Viewer, OeeShiftDetail);
            w.Map("GET", "/api/params/list", Role.Viewer, ParamList);
            w.Map("GET", "/api/shots/recent", Role.Viewer, c => Sql.Query(
                "SELECT TOP (" + Math.Max(1, Math.Min(200, c.QInt("n") ?? 30)) + ") ShotCount, Ts, ShotDelta, CycleTimeSec, Params FROM dbo.Shot WHERE MachineId = @m ORDER BY Ts DESC",
                "@m", NeedMachine(c)));
            w.Map("GET", "/api/params/series", Role.Viewer, ParamSeries);
            w.Map("GET", "/api/params/changes", Role.Viewer, ParamChanges);
            w.Map("GET", "/api/params/at", Role.Viewer, ParamAt);
            w.Map("GET", "/api/alarms", Role.Viewer, Alarms);
            w.Map("GET", "/api/machine/activity", Role.Viewer, MachineActivity);
            w.Map("GET", "/api/downtime", Role.Viewer, Downtime);
            w.Map("GET", "/api/downtime/groups", Role.Viewer, DowntimeGroups);       // lần dừng đã gộp (19/11/2026, PHUONG_AN_LY_DO_DUNG.md)
            w.Map("GET", "/api/downtime/pending", Role.Viewer, DowntimePending);
            w.Map("GET", "/api/downtime/unassigned", Role.Viewer, DowntimeUnassigned);
            w.Map("GET", "/api/downtime/unassigned/detail", Role.Viewer, DowntimeUnassignedDetail);
            w.Map("GET", "/api/downtime/log", Role.Viewer, DowntimeLog.Query);
            w.Map("POST", "/api/downtime/settings", Role.Admin, DowntimeSettingsSave);
            w.Map("GET", "/api/moldchanges", Role.Viewer, MoldChanges);
            w.Map("GET", "/api/moldchanges/techs", Role.Viewer, MoldChangeTechs);
            w.Map("GET", "/api/molds/mounted", Role.Viewer, c => Sql.Query(
                "SELECT i.MachineId, m.Code AS Machine, i.MoldId, " + MoldNameSql + " AS MoldName, i.StartTime FROM dbo.vw_MoldInterval i " +
                "JOIN dbo.Machine m ON m.MachineId = i.MachineId JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                "WHERE i.EndTime IS NULL AND i.StartTime <= SYSDATETIME() ORDER BY m.SortOrder, m.Code"));

            // ---- nhập liệu (Tổ trưởng trở lên)
            w.Map("POST", "/api/downtime/reason", Role.Supervisor, SetReason);
            w.Map("POST", "/api/downtime/clear", Role.Supervisor, ClearReason);
            w.Map("POST", "/api/moldchanges", Role.Supervisor, AddMoldChange);
            w.Map("DELETE", "/api/moldchanges/{id}", Role.Supervisor, DeleteMoldChange);
            w.Map("DELETE", "/api/rejects/{id}", Role.Supervisor, c => {
                long rid; var day = long.TryParse(c.Route["id"], out rid) ? Sql.Scalar("SELECT ShiftDate FROM dbo.Reject WHERE Id = @id", "@id", rid) : null;
                var r = DeleteById(c, "Reject", "Xóa dòng lỗi");
                if (day is DateTime) AnalysisApi.RecalcOee((DateTime)day, (DateTime)day);       // Q của ca cũ cũng đúng lại (24/11/2026)
                return r;
            });

            // ---- danh mục (Kỹ thuật trở lên)
            w.Map("GET", "/api/catalog/{table}", Role.Engineer, CatalogGet);
            w.Map("POST", "/api/catalog/{table}", Role.Engineer, CatalogSave);
            w.Map("POST", "/api/catalog/{table}/import", Role.Engineer, CatalogImport);
            w.Map("DELETE", "/api/catalog/{table}/{key}", Role.Engineer, CatalogDelete);
            w.Map("GET", "/api/crew/current", Role.Viewer, CrewCurrent);

            // ---- quản trị
            w.Map("GET", "/api/users", Role.Admin, c => Sql.Query(
                "SELECT UserId, UserName, FullName, Role, " + (CheckSheetApi.EquipInstalled() ? "Dept, " : "") +
                "Active, MustChangePassword, VpnAccess, CreatedAt, LastLogin FROM dbo.AppUser ORDER BY UserName"));
            w.Map("POST", "/api/users", Role.Admin, SaveUser);
            w.Map("DELETE", "/api/users/{id}", Role.Admin, DeleteUser);
            MoldShotApi.Register(w);                                       // shot khuôn: ảnh bộ đếm, bảo dưỡng (18/11/2026)
            CheckSheetApi.Register(w);                                     // check sheet điện tử (23/11/2026)
            QrApi.Register(w);                                             // quét QR khuôn (mã tài sản) / máy đúc (mã máy) (18/11/2026)
            AnalysisApi.Register(w);                                       // nhập lỗi đúc theo khuôn + phân tích sản xuất (24/11/2026)
            KpiEquipApi.Register(w);                                       // KPI thiết bị & độ tin cậy 3-5 năm (14/12/2026)
            w.Map("GET", "/api/access", Role.Viewer, Access.Get);          // phân quyền + bật/tắt chức năng
            w.Map("POST", "/api/access", Role.Admin, Access.Save);
            w.Map("GET", "/api/audit", Role.Admin, c => {
                var a = new List<object> { "@f", c.QDate("from", DateTime.Today.AddDays(-7)) };
                string wq = Sql.Words(c.Q("q", ""), a, "UserName", "Computer", "Action", "Detail");
                return Sql.Query("SELECT TOP (5000) Ts, UserName, Computer, Action, Detail FROM dbo.AuditLog WHERE Ts >= @f" + wq + " ORDER BY Ts DESC", a.ToArray());
            });
        }

        // ================================================================== phiên đăng nhập
        static object SessionInfo(Session s)
        {
            return Json.Obj("userName", s.UserName, "fullName", s.FullName, "role", s.Role.ToString(), "level", Sessions.LevelOf(s.Role), "mustChange", s.MustChange, "dept", s.Dept ?? "");
        }

        static object GetHealth(Ctx c)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            object last;
            try
            {
                last = Sql.Scalar("SELECT MAX(LastUpdate) FROM dbo.MachineLive");
            }
            catch (Exception ex)
            {
                Program.Log("Health check DB lỗi: " + ex.Message);
                throw new ApiException(503, "Mất kết nối cơ sở dữ liệu.");
            }
            sw.Stop();
            long? lagSec = null;
            string colStatus = "no_data";
            if (last is DateTime)
            {
                long lag = (long)(DateTime.Now - (DateTime)last).TotalSeconds;
                if (lag < 0) lag = 0;
                lagSec = lag;
                colStatus = lag <= 300 ? "ok" : "stale";
            }
            long upSec = Math.Max(0, (long)(DateTime.Now - StartedAt).TotalSeconds);
            return Json.Obj(
                "status", "ok",
                "web", "ok",
                "db", "ok",
                "dbMs", sw.ElapsedMilliseconds,
                "collector", colStatus,
                "collectorLagSec", lagSec,
                "uptimeSec", upSec,
                "serverTime", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"));
        }

        static object GetSession(Ctx c)
        {
            if (c.Session != null) return Json.Obj("user", SessionInfo(c.Session));
            int users = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser"));
            return Json.Obj("user", null, "needSetup", users == 0);
        }

        /// <summary>Lần chạy đầu tiên (bảng AppUser trống): tạo tài khoản Quản trị.</summary>
        static object Setup(Ctx c)
        {
            System.Net.IPAddress ip;
            if (!System.Net.IPAddress.TryParse(c.Client ?? "", out ip)) ip = null;
            if (ip != null && ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip == null || !System.Net.IPAddress.IsLoopback(ip))
                throw new ApiException(403, "Chỉ khởi tạo được từ chính máy chủ (localhost).");
            string user = c.Need("userName"), pass = c.S("password", "");
            string err = Passwords.CheckStrength(pass, user);
            if (err != null) throw new ApiException(400, err);
            Sql.Tx(tx =>
            {
                tx.AppLock("setup:admin", 10000, "Đang có người khác khởi tạo tài khoản Quản trị – thử lại sau vài giây.");
                if (Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.AppUser")) > 0) throw new ApiException(409, "Hệ thống đã có người dùng – hãy đăng nhập.");
                Passwords.Create(user, c.S("fullName", ""), Role.Admin, pass, false);
            });
            Sql.Audit(user, c.Client, "Tạo người dùng", user + " (Admin, tài khoản đầu tiên)");
            return null;
        }

        static readonly byte[] DummySalt = new byte[32];
        static object Login(Ctx c)
        {
            string user = c.Need("userName"), pass = c.S("password", "");
            bool lan = NetZone.IsLan(c.Client);
            string key = "uip|" + c.Client + "|" + user, ipKey = "ip|" + c.Client, userKey = "user|" + user;
            // khóa theo IP (4×) và theo user ngoài LAN (2×) dùng hằng số tránh 1 IP thử nhiều tài khoản hoặc nhiều IP dò 1 tài khoản Internet
            int lockIp = LoginThrottle.Check(ipKey), lockUser = lan ? 0 : LoginThrottle.Check(userKey);
            int lockKey = (lockIp > 0 || lockUser > 0) ? LoginThrottle.Check(key) : LoginThrottle.Begin(key);
            if (lockIp == 0 && lockUser == 0 && lockKey > 0)
                NotifyApi.Security("lockuip|" + c.Client + "|" + user, "Khóa đăng nhập: sai mật khẩu nhiều lần",
                    "Tài khoản " + user + " từ địa chỉ " + c.Client + " nhập sai quá nhiều lần. Tạm khóa " + SysSettings.Int("loginLockMin") + " phút.");
            int locked = Math.Max(lockKey, Math.Max(lockIp, lockUser));
            if (locked > 0) throw new ApiException(429, "Đăng nhập sai quá nhiều lần. Thử lại sau " + locked + " giây.");
            if (NetZone.PlainOutside(c.Client, WebServer.IsHttps(c)))
            {
                Sql.Audit(user, c.Client, "Đăng nhập bị chặn", "ngoài mạng công ty qua HTTP (không mã hóa)");
                throw new ApiException(403, "Từ ngoài mạng công ty phải đăng nhập qua HTTPS (địa chỉ https://…:8443).");
            }

            bool hasDept = CheckSheetApi.EquipInstalled();
            var t = Sql.Query("SELECT UserId, UserName, FullName, Role, PasswordHash, Salt, Iterations, Active, MustChangePassword, VpnAccess" + (hasDept ? ", Dept" : "") + " FROM dbo.AppUser WHERE UserName = @u", "@u", user);
            if (t.Rows.Count != 1) Passwords.Verify(pass, DummySalt, Passwords.DefaultIterations, DummySalt);   // cùng thời gian dù tên không có (không lộ tên đăng nhập)
            bool ok = t.Rows.Count == 1 && Convert.ToBoolean(t.Rows[0]["Active"])
                      && Passwords.Verify(pass, (byte[])t.Rows[0]["Salt"], Convert.ToInt32(t.Rows[0]["Iterations"]), (byte[])t.Rows[0]["PasswordHash"]);
            if (!ok)
            {
                int a = LoginThrottle.Begin(ipKey, 4);
                int b = !lan ? LoginThrottle.Begin(userKey, 2) : 0;
                if (a > 0)
                    NotifyApi.Security("lockip|" + c.Client, "Khóa đăng nhập: dò mật khẩu",
                        "Địa chỉ " + c.Client + " nhập sai quá nhiều lần (lần cuối: tài khoản " + user + "). Tạm khóa " + SysSettings.Int("loginLockMin") + " phút.");
                if (b > 0)
                    NotifyApi.Security("lockuser|" + user, "Khóa đăng nhập: dò mật khẩu tài khoản",
                        "Tài khoản " + user + " bị nhập sai mật khẩu nhiều lần từ ngoài mạng công ty (lần cuối từ " + c.Client + "). Tạm khóa " + SysSettings.Int("loginLockMin") + " phút.");
                Sql.Audit(user, c.Client, "Đăng nhập thất bại");
                throw new ApiException(401, "Sai tên đăng nhập hoặc mật khẩu, hoặc tài khoản đã bị khóa.");
            }
            if (NetZone.Blocked(c.Client, Convert.ToBoolean(t.Rows[0]["VpnAccess"])))
            {
                Sql.Audit(user, c.Client, "Đăng nhập bị chặn", "ngoài mạng công ty, tài khoản chưa được cho dùng VPN");
                throw new ApiException(403, "Tài khoản này chưa được phép truy cập từ ngoài mạng công ty (VPN / 4G). Liên hệ Quản trị.");
            }
            LoginThrottle.Success(key);
            var r = t.Rows[0];
            Role role;
            Enum.TryParse(Convert.ToString(r["Role"]), true, out role);
            var s = Sessions.Create(Convert.ToInt32(r["UserId"]), Convert.ToString(r["UserName"]), Convert.ToString(r["FullName"]), role, c.Client);
            s.MustChange = Convert.ToBoolean(r["MustChangePassword"]);
            s.Vpn = Convert.ToBoolean(r["VpnAccess"]);
            if (hasDept) s.Dept = (Convert.ToString(r["Dept"]) ?? "").Trim();
            Sql.Exec("UPDATE dbo.AppUser SET LastLogin = SYSDATETIME() WHERE UserId = @id", "@id", s.UserId);
            if (!lan)
            {
                try
                {
                    var seen = Sql.Scalar("SELECT TOP 1 1 FROM dbo.AuditLog WHERE Action = N'Đăng nhập' AND UserName = @u AND Computer = @c AND Ts >= DATEADD(day, -90, SYSDATETIME())", "@u", s.UserName, "@c", c.Client);
                    if (seen == null || seen == DBNull.Value)
                        NotifyApi.Security("newip|" + s.UserName + "|" + c.Client, "Đăng nhập từ địa chỉ ngoài mới",
                            "Tài khoản " + s.UserName + " vừa đăng nhập từ " + c.Client + " (ngoài mạng công ty, lần đầu trong 90 ngày).");
                }
                catch (Exception ex) { Program.Log("[WARN] Api.Login: lỗi gửi cảnh báo đăng nhập IP ngoài – " + ex.Message); }
            }
            Sql.Audit(s.UserName, c.Client, "Đăng nhập");
            c.SetCookies.Add(WebServer.SessionCookie(c, s.Token));
            // Ghi nhớ đăng nhập (21/11/2026): mã cũ của thiết bị (nếu có) bỏ đi, tích ô thì cấp mã mới
            RememberTokens.Remove(WebServer.RememberOf(c));
            string rem = c.S("remember", "false") == "true" ? RememberTokens.Create(s.UserId, c.Client, c.Http.Request.UserAgent) : null;
            if (rem != null) c.SetCookies.Add(WebServer.RememberCookie(c, rem)); else WebServer.ClearRememberCookie(c);
            return Json.Obj("user", SessionInfo(s));
        }

        static object Logout(Ctx c)
        {
            if (c.Session != null) { c.Audit("Đăng xuất"); Sessions.Remove(c.Session.Token); }
            RememberTokens.Remove(WebServer.RememberOf(c));          // đăng xuất = thiết bị này thôi ghi nhớ
            WebServer.ClearSessionCookie(c);
            WebServer.ClearRememberCookie(c);
            return null;
        }

        static object ChangePassword(Ctx c)
        {
            string old = c.S("oldPassword", ""), pw = c.S("newPassword", "");
            var t = Sql.Query("SELECT PasswordHash, Salt, Iterations FROM dbo.AppUser WHERE UserId = @id", "@id", c.Session.UserId);
            if (t.Rows.Count != 1 || !Passwords.Verify(old, (byte[])t.Rows[0]["Salt"], Convert.ToInt32(t.Rows[0]["Iterations"]), (byte[])t.Rows[0]["PasswordHash"]))
                throw new ApiException(400, "Mật khẩu hiện tại không đúng.");
            if (pw == old) throw new ApiException(400, "Mật khẩu mới phải khác mật khẩu cũ.");
            string err = Passwords.CheckStrength(pw, c.Session.UserName);
            if (err != null) throw new ApiException(400, err);
            Passwords.Set(c.Session.UserId, pw, false);
            c.Session.MustChange = false;
            Sessions.RemoveUser(c.Session.UserId, c.Session.Token);                // phiên đang mở ở thiết bị khác cũng phải đăng nhập lại
            bool hadRem = !string.IsNullOrEmpty(WebServer.RememberOf(c));
            RememberTokens.RemoveUser(c.Session.UserId);                            // xóa mọi LoginToken cũ (kể cả thiết bị hiện tại)
            if (hadRem)
            {
                string rem = RememberTokens.Create(c.Session.UserId, c.Client, c.Http.Request.UserAgent);
                if (rem != null) c.SetCookies.Add(WebServer.RememberCookie(c, rem)); else WebServer.ClearRememberCookie(c);
            }
            c.Audit("Đổi mật khẩu");
            return null;
        }

        // ================================================================== tra cứu
        static object Lookups(Ctx c)
        {
            return Json.Obj(
                "machines", Sql.Query("SELECT MachineId AS id, Code AS name FROM dbo.Machine ORDER BY SortOrder, Code"),
                "molds", Sql.Query("SELECT MoldId AS id, Code, Model, Item, MoldNo, ProductName, AssetCode, " +
                    (MoldShotApi.HasSerialColumns() ? "CounterSerial" : "CAST(NULL AS varchar(60)) AS CounterSerial") +
                    ", CASE WHEN Model IS NULL AND Item IS NULL THEN Code ELSE ISNULL(Model, N'') + N' / ' + ISNULL(Item, N'') + ISNULL(N' #' + MoldNo, N'') END + " +
                    "ISNULL(N' – ' + NULLIF(ProductName, N''), N'') + N' (' + CAST(StdCycleSec AS nvarchar(20)) + N' s)' AS name FROM dbo.Mold WHERE Active = 1 ORDER BY Model, Item, MoldNo, Code"),
                "shifts", Sql.Query("SELECT ShiftId AS id, Name AS name, CONVERT(char(5), StartTime, 108) AS s, CONVERT(char(5), EndTime, 108) AS e FROM dbo.Shift WHERE Active = 1 ORDER BY StartTime"),
                "reasons", OptionsInstalled()
                    ? Sql.Query("SELECT Code AS id, Name + CASE WHEN IsPlanned = 1 THEN N' (có kế hoạch)' ELSE N'' END AS name, Icon AS icon, Category AS cat, IsPlanned AS planned" + (AreaInstalled() ? ", Area AS area" : "") + " " +
                                "FROM dbo.StopReason WHERE Active = 1 ORDER BY SortOrder, Category, Name")
                    : Sql.Query("SELECT Code AS id, Name + CASE WHEN IsPlanned = 1 THEN N' (có kế hoạch)' ELSE N'' END AS name FROM dbo.StopReason ORDER BY Category, Name"),
                "defects", AnalysisApi.Installed() ? Sql.Query("SELECT Code AS id, Name AS name, Category AS cat" + (OptionsInstalled() ? ", Icon AS icon" : "") +
                    " FROM dbo.DefectType WHERE Active = 1 ORDER BY SortOrder, Name") : null,
                // danh sách tự sửa ở Danh mục (SQL 36); chưa cài thì web dùng danh sách mặc định
                "shotReasons", OptionsInstalled() ? Sql.Query("SELECT Code AS id, Name AS name, Icon AS icon FROM dbo.ShotDiffReason WHERE Active = 1 ORDER BY SortOrder, Name") : null,
                "dtNotes", OptionsInstalled() ? Sql.Query("SELECT Id AS id, Text AS name FROM dbo.DowntimeNote WHERE Active = 1 ORDER BY SortOrder, Text") : null,
                "stopReasonL2", StopReasonL2Installed() ? Sql.Query("SELECT Id AS id, ReasonCode AS reason, Name AS name FROM dbo.StopReasonL2 WHERE Active = 1 ORDER BY ReasonCode, SortOrder, Name") : null,
                // danh mục Tên / Nhóm thông số, Loại phế (SQL 42, 26/11/2026); chưa cài thì web dùng danh sách có sẵn trong app.js
                "paramGroups", SysCatalogInstalled() ? Sql.Query("SELECT Name AS name, SortOrder AS o FROM dbo.ParamGroup ORDER BY SortOrder, Name") : null,
                "paramLabels", SysCatalogInstalled() ? Sql.Query("SELECT ParamName AS n, GroupName AS g, Label AS l, SortOrder AS o FROM dbo.ParamLabel") : null,
                "rejectKinds", SysCatalogInstalled() ? Sql.Query("SELECT Kind AS id, Name AS name, IsStartup AS startup FROM dbo.RejectKind WHERE Active = 1 ORDER BY SortOrder, Kind") : null,
                "crews", CrewInstalled() ? Sql.Query("SELECT Code AS id, Name AS name FROM dbo.Crew WHERE Active = 1 ORDER BY SortOrder, Code") : null);
        }

        static bool? _l2Inst;
        internal static bool StopReasonL2Installed()
        {
            if (_l2Inst == true) return true;
            try { _l2Inst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.StopReasonL2', N'U') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _l2Inst = false; }
            return _l2Inst.Value;
        }

        static string[] StopReasonCodes()
        {
            try
            {
                var dt = Sql.Query("SELECT Code FROM dbo.StopReason ORDER BY SortOrder, Category, Code");
                var list = new List<string>(dt.Rows.Count);
                foreach (DataRow r in dt.Rows) list.Add(Convert.ToString(r[0]));
                return list.ToArray();
            }
            catch { return new[] { "MAYHONG", "KHUON", "KHUONKH", "CHATLUONG", "VATLIEU", "NHANSU", "THUKHUON", "BAOTRI", "KHONGKH", "KHAC" }; }
        }

        static bool? _sysCat;
        /// <summary>Đã cài Database\42_CaiDatHeThong.sql (ParamGroup / ParamLabel / RejectKind) chưa.</summary>
        internal static bool SysCatalogInstalled()
        {
            if (_sysCat == true) return true;
            try { _sysCat = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.RejectKind') IS NOT NULL AND OBJECT_ID(N'dbo.ParamLabel') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _sysCat = false; }
            return _sysCat.Value;
        }

        static bool? _areaInst;
        /// <summary>Đã cài SQL 100 (cột StopReason.Area – khu vực Kỹ thuật / Vận hành) chưa.</summary>
        static bool AreaInstalled()
        {
            if (_areaInst == true) return true;
            _areaInst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN COL_LENGTH(N'dbo.StopReason', N'Area') IS NOT NULL THEN 1 ELSE 0 END")) == 1;
            return _areaInst.Value;
        }

        static bool? _optInst;
        /// <summary>Đã cài Database_DanhMucTuyChon.sql (lý do dừng có Icon / Đang dùng, bảng ShotDiffReason, DowntimeNote) chưa.</summary>
        internal static bool OptionsInstalled()
        {
            if (_optInst == true) return true;
            _optInst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN COL_LENGTH(N'dbo.StopReason', N'Active') IS NOT NULL AND OBJECT_ID(N'dbo.DowntimeNote') IS NOT NULL THEN 1 ELSE 0 END")) == 1;
            return _optInst.Value;
        }

        static int NeedMachine(Ctx c)
        {
            int? m = c.QInt("machine");
            if (!m.HasValue) throw new ApiException(400, "Chưa chọn máy.");
            return m.Value;
        }

        static void Range(Ctx c, out DateTime from, out DateTime to, int defaultHours = 8)
        {
            to = c.QDate("to", DateTime.Now);
            from = c.QDate("from", to.AddHours(-defaultHours));
            if (to <= from) throw new ApiException(400, "Thời điểm 'Đến' phải sau 'Từ'.");
            if ((to - from).TotalDays > 366) throw new ApiException(400, "Chọn tối đa 1 năm.");   // chặn truy vấn cả bảng (24/11/2026)
        }

        static bool? _ovWeight;
        /// <summary>Đã cài 52_SuaOeeVaLyDoDung.sql (vw_MachineOverview có cột PlannedSec để tính OEE trọng số) chưa.</summary>
        internal static bool HasOverviewWeight()
        {
            if (_ovWeight == true) return true;
            try { _ovWeight = Sql.Scalar("SELECT COL_LENGTH(N'dbo.vw_MachineOverview', N'PlannedSec')") is short; } catch { _ovWeight = false; }
            return _ovWeight == true;
        }

        // ================================================================== người dùng
        static object SaveUser(Ctx c)
        {
            Role role;
            if (!Enum.TryParse(c.Need("role"), true, out role)) throw new ApiException(400, "Vai trò không hợp lệ.");
            string pass = c.S("password", ""), full = c.S("fullName", "");
            bool hasDeptKey = c.Body != null && c.Body.ContainsKey("dept");
            string dept = hasDeptKey ? c.S("dept", "").Trim().ToUpperInvariant() : "";
            if (hasDeptKey && dept != "" && dept != "TB" && dept != "KT" && dept != "SX" && dept != "QC" && dept != "VP")
                throw new ApiException(400, "Bộ phận không hợp lệ.");
            bool hasDept = CheckSheetApi.EquipInstalled();
            bool active = c.S("active", "true") == "true";
            bool vpn = c.S("vpn", "false") == "true" || role == Role.Admin && c.S("vpn", "") == "";
            string idText = c.S("userId");

            if (string.IsNullOrEmpty(idText))
            {
                string user = c.Need("userName").Trim();
                if (user.Length == 0 || user.Length > 50 || user.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                    throw new ApiException(400, "Tên đăng nhập không hợp lệ (1–50 ký tự).");
                string err = Passwords.CheckStrength(pass, user);
                if (err != null) throw new ApiException(400, err);
                if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE UserName = @u", "@u", user)) > 0) throw new ApiException(409, "Tên đăng nhập đã tồn tại.");
                Passwords.Create(user, full, role, pass, true);
                if (hasDept && hasDeptKey)
                    Sql.Exec("UPDATE dbo.AppUser SET VpnAccess = @v, Dept = @d WHERE UserName = @u", "@v", vpn, "@d", dept == "" ? (object)DBNull.Value : dept, "@u", user);
                else
                    Sql.Exec("UPDATE dbo.AppUser SET VpnAccess = @v WHERE UserName = @u", "@v", vpn, "@u", user);
                c.Audit("Tạo người dùng", user + " (" + role + (dept != "" ? ", " + dept : "") + ")" + (vpn ? ", cho dùng VPN" : ""));
                return null;
            }

            int id = Ctx.ParseInt(idText, "userId");
            if (id == c.Session.UserId && (role != Role.Admin || !active)) throw new ApiException(400, "Không thể tự hạ quyền hoặc khóa chính tài khoản đang đăng nhập.");
            var cur = Sql.Query("SELECT UserName, Role, Active FROM dbo.AppUser WHERE UserId = @id", "@id", id);
            if (cur.Rows.Count != 1) throw new ApiException(404, "Không tìm thấy người dùng.");
            string oldUser = Convert.ToString(cur.Rows[0]["UserName"]);
            string oldRole = Convert.ToString(cur.Rows[0]["Role"]);
            bool oldActive = Convert.ToBoolean(cur.Rows[0]["Active"]);
            string newUser = c.S("userName", oldUser).Trim();
            if (newUser.Length == 0 || newUser.Length > 50 || newUser.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new ApiException(400, "Tên đăng nhập không hợp lệ (1–50 ký tự).");
            bool renamed = !string.Equals(oldUser, newUser, StringComparison.Ordinal);
            if (renamed && Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE UserName = @u AND UserId <> @id", "@u", newUser, "@id", id)) > 0)
                throw new ApiException(409, "Tên đăng nhập đã tồn tại.");
            if (string.Equals(oldRole, "Admin", StringComparison.OrdinalIgnoreCase) && oldActive && (role != Role.Admin || !active))
            {
                int otherAdmins = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE Role = N'Admin' AND Active = 1 AND UserId <> @id", "@id", id));
                if (otherAdmins == 0) throw new ApiException(400, "Không thể khóa hoặc hạ quyền tài khoản Quản trị đang hoạt động cuối cùng.");
            }
            if (pass != "")
            {
                string err = Passwords.CheckStrength(pass, newUser);
                if (err != null) throw new ApiException(400, err);
            }
            int n = (hasDept && hasDeptKey)
                ? Sql.Exec("UPDATE dbo.AppUser SET UserName = @u, FullName = @f, Role = @r, Dept = @d, Active = @a, VpnAccess = @v WHERE UserId = @id",
                    "@u", newUser, "@f", full, "@r", role.ToString(), "@d", dept == "" ? (object)DBNull.Value : dept, "@a", active, "@v", vpn, "@id", id)
                : Sql.Exec("UPDATE dbo.AppUser SET UserName = @u, FullName = @f, Role = @r, Active = @a, VpnAccess = @v WHERE UserId = @id",
                    "@u", newUser, "@f", full, "@r", role.ToString(), "@a", active, "@v", vpn, "@id", id);
            if (n == 0) throw new ApiException(404, "Không tìm thấy người dùng.");
            if (pass != "") Passwords.Set(id, pass, true);
            if (renamed) Access.RenameOrRemoveUser(oldUser, newUser);
            bool roleChanged = !string.Equals(oldRole, role.ToString(), StringComparison.OrdinalIgnoreCase);
            if (id == c.Session.UserId)
            {
                c.Session.UserName = newUser;
                c.Session.FullName = full;
                if (hasDept && hasDeptKey) c.Session.Dept = dept;
                if (renamed || pass != "" || roleChanged)
                {
                    Sessions.RemoveUser(id, c.Session.Token);
                    RememberTokens.RemoveUser(id);
                }
            }
            else if (!active || pass != "" || renamed || roleChanged)
            {
                Sessions.RemoveUser(id);
                RememberTokens.RemoveUser(id);   // buộc đăng nhập lại (cả máy đã ghi nhớ)
            }
            c.Audit("Sửa người dùng", (renamed ? oldUser + " → " + newUser : newUser) + " (#" + id + ") → " + role + (active ? "" : ", khóa") + (pass != "" ? ", đặt lại mật khẩu" : "") + (vpn ? ", cho dùng VPN" : ", không dùng VPN"));
            return Json.Obj("selfRenamed", id == c.Session.UserId && renamed, "userName", newUser, "fullName", full);
        }

        static object DeleteUser(Ctx c)
        {
            int id = c.RInt("id");
            if (id == c.Session.UserId) throw new ApiException(400, "Không thể tự xóa chính tài khoản đang đăng nhập.");
            var cur = Sql.Query("SELECT UserName, FullName, Role, Active FROM dbo.AppUser WHERE UserId = @id", "@id", id);
            if (cur.Rows.Count != 1) throw new ApiException(404, "Không tìm thấy người dùng.");
            string userName = Convert.ToString(cur.Rows[0]["UserName"]);
            string fullName = Convert.ToString(cur.Rows[0]["FullName"]);
            string role = Convert.ToString(cur.Rows[0]["Role"]);
            bool active = Convert.ToBoolean(cur.Rows[0]["Active"]);
            if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && active)
            {
                int otherAdmins = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE Role = N'Admin' AND Active = 1 AND UserId <> @id", "@id", id));
                if (otherAdmins == 0) throw new ApiException(400, "Không thể xóa tài khoản Quản trị đang hoạt động cuối cùng.");
            }
            int n;
            try
            {
                n = Sql.Exec("DELETE FROM dbo.AppUser WHERE UserId = @id", "@id", id);
                if (n == 0) throw new ApiException(404, "Không tìm thấy người dùng.");
            }
            catch (System.Data.SqlClient.SqlException ex)
            {
                Program.Log("Xóa người dùng #" + id + " (" + userName + ") lỗi SQL: " + ex.Message);
                throw new ApiException(500, "Chưa xóa được tài khoản (cần chạy Database\\82_QuyenXoaNguoiDung.sql hoặc kiểm tra nhật ký máy chủ).");
            }
            if (n > 0)
            {
                Sessions.RemoveUser(id);
                RememberTokens.RemoveUser(id);
                Access.RenameOrRemoveUser(userName, null);
            }
            c.Audit("Xóa người dùng", userName + (string.IsNullOrEmpty(fullName) ? "" : " (" + fullName + ")") + " (#" + id + ", " + role + ")");
            return Json.Obj("ok", true);
        }
    }
}
