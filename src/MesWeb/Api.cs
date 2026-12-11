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
    internal static class Api
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1);
        /// <summary>Mốc thời gian gửi cho biểu đồ: mili-giây tính từ 1970 theo GIỜ SERVER (trình duyệt hiển thị bằng hàm UTC nên luôn đúng giờ xưởng).</summary>
        static long Ms(DateTime t) { return (long)(t - Epoch).TotalMilliseconds; }

        public static void Register(WebServer w)
        {
            // ---- phiên đăng nhập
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
                "SELECT UserId, UserName, FullName, Role, Active, MustChangePassword, VpnAccess, CreatedAt, LastLogin FROM dbo.AppUser ORDER BY UserName"));
            w.Map("POST", "/api/users", Role.Admin, SaveUser);
            w.Map("DELETE", "/api/users/{id}", Role.Admin, DeleteUser);
            MoldShotApi.Register(w);                                       // shot khuôn: ảnh bộ đếm, bảo dưỡng (18/11/2026)
            CheckSheetApi.Register(w);                                     // check sheet điện tử (23/11/2026)
            QrApi.Register(w);                                             // quét QR khuôn (mã tài sản) / máy đúc (mã máy) (18/11/2026)
            AnalysisApi.Register(w);                                       // nhập lỗi đúc theo khuôn + phân tích sản xuất (24/11/2026)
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
            return Json.Obj("userName", s.UserName, "fullName", s.FullName, "role", s.Role.ToString(), "level", Sessions.LevelOf(s.Role), "mustChange", s.MustChange);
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

            var t = Sql.Query("SELECT UserId, UserName, FullName, Role, PasswordHash, Salt, Iterations, Active, MustChangePassword, VpnAccess FROM dbo.AppUser WHERE UserName = @u", "@u", user);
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
                catch { }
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
                "molds", Sql.Query("SELECT MoldId AS id, Code, Model, Item, MoldNo, ProductName, AssetCode, CASE WHEN Model IS NULL AND Item IS NULL THEN Code ELSE ISNULL(Model, N'') + N' / ' + ISNULL(Item, N'') + ISNULL(N' #' + MoldNo, N'') END + " +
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

        static object Oee(Ctx c)
        {
            DateTime from, to; Range(c, out from, out to, 24 * 7);
            if (CrewInstalled())
                return Sql.Query(
                    "SELECT TOP (5000) o.MachineId, o.ShiftId, o.ShiftStart, o.ShiftEnd, o.ShiftDate, s.Name AS ShiftName, m.Code AS MachineCode, o.Shots, o.TotalParts, o.RejectParts, o.BreakSec, o.PlannedStopSec, o.PlannedSec, o.RunSec, o.IdleSec, o.AlarmSec, o.OfflineSec, " +
                    "o.Availability, o.Performance, o.Quality, o.OEE, o.CrewCode, o.CrewName FROM dbo.vw_OeeShiftCrew o " +
                    "JOIN dbo.Machine m ON m.MachineId = o.MachineId JOIN dbo.Shift s ON s.ShiftId = o.ShiftId " +
                    "WHERE o.ShiftStart >= @f AND o.ShiftStart < @t AND (@m IS NULL OR o.MachineId = @m) AND (@cr IS NULL OR o.CrewCode = @cr) ORDER BY o.ShiftStart DESC, m.Code",
                    "@f", from, "@t", to, "@m", (object)c.QInt("machine"), "@cr", (object)CrewParam(c));
            return Sql.Query(
                "SELECT TOP (5000) MachineId, ShiftId, ShiftStart, ShiftEnd, ShiftDate, ShiftName, MachineCode, Shots, TotalParts, RejectParts, BreakSec, PlannedStopSec, PlannedSec, RunSec, IdleSec, AlarmSec, OfflineSec, " +
                "Availability, Performance, Quality, OEE, CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName FROM dbo.vw_OeeShift " +
                "WHERE ShiftStart >= @f AND ShiftStart < @t AND (@m IS NULL OR MachineId = @m) ORDER BY ShiftStart DESC, MachineCode",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
        }

        /// <summary>04/12/2026 (Gói 2 #12+#8): chi tiết 1 ca cho Phiếu sản lượng ca & Tóm tắt ca (khuôn, cavity, KH ca theo máy, thay khuôn, top dừng, check sheet).</summary>
        static object OeeShiftDetail(Ctx c)
        {
            DateTime date = c.QDate("date", DateTime.Today).Date;
            int? sid = c.QInt("shiftId");
            if (!sid.HasValue) throw new ApiException(400, "Thiếu tham số shiftId.");
            int shiftId = sid.Value;
            DateTime sStart, sEnd;
            string sName = "";

            DataTable win = Sql.Query(
                "SELECT TOP (1) ShiftStart, ShiftEnd, ShiftName FROM dbo.vw_OeeShift WHERE ShiftDate = @d AND ShiftId = @s",
                "@d", date, "@s", shiftId);
            if (win.Rows.Count > 0)
            {
                sStart = (DateTime)win.Rows[0]["ShiftStart"];
                sEnd = (DateTime)win.Rows[0]["ShiftEnd"];
                sName = Convert.ToString(win.Rows[0]["ShiftName"]);
            }
            else
            {
                DataTable sh = Sql.Query("SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @s", "@s", shiftId);
                if (sh.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy ca.");
                sName = Convert.ToString(sh.Rows[0]["Name"]);
                TimeSpan t1 = (TimeSpan)sh.Rows[0]["StartTime"], t2 = (TimeSpan)sh.Rows[0]["EndTime"];
                sStart = date.Add(t1);
                sEnd = t2 > t1 ? date.Add(t2) : date.AddDays(1).Add(t2);
            }

            // 1. Khuôn chính + Cavity + KH ca theo máy (ưu tiên khuôn có nhiều shot nhất trong ca ở ShotHour, fallback MoldChange)
            DataTable mach = Sql.Query(@"
                WITH ShMold AS (
                    SELECT MachineId, MoldId, SUM(Shots) AS Shots,
                           ROW_NUMBER() OVER (PARTITION BY MachineId ORDER BY SUM(Shots) DESC, MAX(HourStart) DESC) AS rn
                    FROM dbo.ShotHour
                    WHERE HourStart >= @a AND HourStart < @b AND MoldId IS NOT NULL
                    GROUP BY MachineId, MoldId
                ),
                McLast AS (
                    SELECT MachineId, MoldId,
                           ROW_NUMBER() OVER (PARTITION BY MachineId ORDER BY StartTime DESC, Id DESC) AS rn
                    FROM dbo.MoldChange
                    WHERE StartTime < @b
                ),
                Pick AS (
                    SELECT o.MachineId, COALESCE(s.MoldId, mc.MoldId) AS MoldId
                    FROM (SELECT DISTINCT MachineId FROM dbo.vw_OeeShift WHERE ShiftDate = @d AND ShiftId = @s) o
                    LEFT JOIN ShMold s ON s.MachineId = o.MachineId AND s.rn = 1
                    LEFT JOIN McLast mc ON mc.MachineId = o.MachineId AND mc.rn = 1
                ),
                PlanByMold AS (
                    SELECT pim.MoldId,
                           CAST(ROUND(SUM(CASE WHEN ISNULL(ps.Machines, 1) > 1 THEN 1.0 * ps.PlanQty / ps.Machines ELSE ps.PlanQty END), 0) AS INT) AS PlanQty
                    FROM dbo.PlanShift ps
                    JOIN dbo.PlanItemMold pim ON pim.ItemCode = ps.ItemCode
                    WHERE ps.ShiftDate = @d AND ps.ShiftId = @s AND ps.PlanQty > 0
                    GROUP BY pim.MoldId
                )
                SELECT p.MachineId, m.Code AS MoldCode,
                       CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(m.Model, N'') + ISNULL(m.Item, N''))), N'') IS NOT NULL
                            THEN LTRIM(RTRIM(ISNULL(m.Model, N'') + N' / ' + ISNULL(m.Item, N'') + CASE WHEN ISNULL(m.MoldNo, N'') <> N'' THEN N' #' + m.MoldNo ELSE N'' END))
                            ELSE m.Code END AS MoldName,
                       m.ProductName, m.Cavity, pm.PlanQty
                FROM Pick p
                LEFT JOIN dbo.Mold m ON m.MoldId = p.MoldId
                LEFT JOIN PlanByMold pm ON pm.MoldId = p.MoldId",
                "@a", sStart, "@b", sEnd, "@d", date, "@s", shiftId);

            // 2. Số lần thay khuôn trong ca
            int moldChanges = Convert.ToInt32(Sql.Scalar(
                "SELECT COUNT(*) FROM dbo.MoldChange WHERE StartTime >= @a AND StartTime < @b",
                "@a", sStart, "@b", sEnd) ?? 0);

            // 3. Top 5 lý do dừng lâu nhất & số lần dừng >= 5 phút chưa nhập lý do trong ca
            DataTable stops = Sql.Query(@"
                WITH Ev AS (
                    SELECT e.MachineId, e.Status, e.ReasonCode, e.AlarmText,
                           CASE WHEN e.StartTime < @a THEN @a ELSE e.StartTime END AS S,
                           CASE WHEN ISNULL(nx.StartTime, SYSDATETIME()) > @b THEN @b ELSE ISNULL(nx.StartTime, SYSDATETIME()) END AS E
                    FROM dbo.StatusEvent e
                    OUTER APPLY (
                        SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n
                        WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id))
                        ORDER BY n.StartTime, n.Id
                    ) nx
                    WHERE e.Status IN (2, 3) AND e.StartTime >= DATEADD(day, -7, @a) AND e.StartTime < @b AND ISNULL(nx.StartTime, SYSDATETIME()) > @a
                )
                SELECT TOP (5)
                       COALESCE(sr.Name, NULLIF(LTRIM(RTRIM(ev.AlarmText)), N''), N'Chưa nhập lý do') AS Reason,
                       CAST(ROUND(SUM(DATEDIFF(SECOND, ev.S, ev.E)) / 60.0, 1) AS FLOAT) AS Minutes,
                       COUNT(*) AS Cnt
                FROM Ev ev
                LEFT JOIN dbo.StopReason sr ON sr.Code = ev.ReasonCode
                WHERE ev.E > ev.S
                GROUP BY COALESCE(sr.Name, NULLIF(LTRIM(RTRIM(ev.AlarmText)), N''), N'Chưa nhập lý do')
                ORDER BY SUM(DATEDIFF(SECOND, ev.S, ev.E)) DESC",
                "@a", sStart, "@b", sEnd);

            int unassigned = Convert.ToInt32(Sql.Scalar(@"
                WITH Ev AS (
                    SELECT e.ReasonCode,
                           CASE WHEN e.StartTime < @a THEN @a ELSE e.StartTime END AS S,
                           CASE WHEN ISNULL(nx.StartTime, SYSDATETIME()) > @b THEN @b ELSE ISNULL(nx.StartTime, SYSDATETIME()) END AS E
                    FROM dbo.StatusEvent e
                    OUTER APPLY (
                        SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n
                        WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id))
                        ORDER BY n.StartTime, n.Id
                    ) nx
                    WHERE e.Status IN (2, 3) AND e.StartTime >= DATEADD(day, -7, @a) AND e.StartTime < @b AND ISNULL(nx.StartTime, SYSDATETIME()) > @a
                )
                SELECT COUNT(*) FROM Ev WHERE ReasonCode IS NULL AND DATEDIFF(SECOND, S, E) >= 300",
                "@a", sStart, "@b", sEnd) ?? 0);

            int csNg = 0, csMiss = 0;
            try
            {
                csNg = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.vw_CsResultFlat WHERE WorkDate = @d AND Result = 'NG'", "@d", date) ?? 0);
                csMiss = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.vw_CsSlotFlat WHERE WorkDate = @d AND IsDone = 0", "@d", date) ?? 0);
            }
            catch { }

            return Json.Obj(
                "shiftDate", date.ToString("yyyy-MM-dd"),
                "shiftId", shiftId,
                "shiftName", sName,
                "shiftStart", sStart,
                "shiftEnd", sEnd,
                "machines", mach,
                "summary", Json.Obj(
                    "moldChanges", moldChanges,
                    "unassignedStops", unassigned,
                    "topStops", stops,
                    "csNg", csNg,
                    "csMiss", csMiss));
        }

        static object ParamList(Ctx c)
        {
            return Sql.Query("SELECT ParamName AS name, Kind AS kind, Value AS value, UpdatedAt AS updatedAt FROM dbo.ParamCurrent WHERE MachineId = @m ORDER BY ParamName",
                             "@m", NeedMachine(c));
        }

        const string CycleName = "Chu kỳ shot (s)";
        const int MaxPoints = 400000;

        /// <summary>
        /// Dữ liệu biểu đồ. names = danh sách tên cách nhau bởi dấu '|'.
        ///   - Thông số cài đặt (Setpoint): dựng đường BẬC THANG từ lịch sử thay đổi (ParamChange).
        ///   - Thông số khác: lấy theo từng shot (source=shot) hoặc mẫu định kỳ (source=sample).
        /// </summary>
        static object ParamSeries(Ctx c)
        {
            int m = NeedMachine(c);
            DateTime from, to; Range(c, out from, out to);
            bool byShot = c.Q("source", "shot") != "sample";
            var names = (c.Q("names", "")).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(40).ToList();
            if (names.Count == 0) throw new ApiException(400, "Chưa chọn thông số.");

            var kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in Sql.Query("SELECT ParamName, Kind FROM dbo.ParamCurrent WHERE MachineId = @m", "@m", m).Rows)
                kinds[Convert.ToString(r[0])] = Convert.ToString(r[1]);

            var result = new List<object>();
            bool truncated = false;
            var plain = new List<string>();
            var series = new Dictionary<string, List<object>>();

            foreach (var n in names)
            {
                string kind;
                if (n == CycleName)
                {
                    var pts = new List<object>();
                    foreach (DataRow r in Sql.Query("SELECT TOP (" + MaxPoints + ") Ts, CycleTimeSec FROM dbo.Shot WHERE MachineId = @m AND Ts >= @f AND Ts < @t AND CycleTimeSec IS NOT NULL ORDER BY Ts",
                                                    "@m", m, "@f", from, "@t", to).Rows)
                        pts.Add(new object[] { Ms((DateTime)r[0]), Convert.ToDouble(r[1]) });
                    result.Add(Json.Obj("name", n, "kind", "Process", "step", false, "points", pts));
                }
                else if (kinds.TryGetValue(n, out kind) && kind == "Setpoint")
                {
                    // giá trị tại 'from' rồi các lần đổi trong khoảng
                    var pts = new List<object>();
                    object v0 = Sql.Scalar(
                        "SELECT COALESCE(" +
                        " (SELECT TOP (1) NewValue FROM dbo.ParamChange WHERE MachineId = @m AND ParamName = @n AND Ts <= @f ORDER BY Ts DESC)," +
                        " (SELECT TOP (1) OldValue FROM dbo.ParamChange WHERE MachineId = @m AND ParamName = @n AND Ts >  @f ORDER BY Ts ASC)," +
                        " (SELECT Value FROM dbo.ParamCurrent WHERE MachineId = @m AND ParamName = @n))", "@m", m, "@n", n, "@f", from);
                    if (v0 != null && !(v0 is DBNull)) pts.Add(new object[] { Ms(from), Convert.ToDouble(v0) });
                    foreach (DataRow r in Sql.Query("SELECT Ts, NewValue FROM dbo.ParamChange WHERE MachineId = @m AND ParamName = @n AND Ts > @f AND Ts < @t AND NewValue IS NOT NULL ORDER BY Ts",
                                                    "@m", m, "@n", n, "@f", from, "@t", to).Rows)
                        pts.Add(new object[] { Ms((DateTime)r[0]), Convert.ToDouble(r[1]) });
                    result.Add(Json.Obj("name", n, "kind", "Setpoint", "step", true, "points", pts));
                }
                else { plain.Add(n); series[n] = new List<object>(); }
            }

            if (plain.Count > 0)
            {
                var t = Sql.Query(
                    "SELECT TOP (" + MaxPoints + ") s.Ts, j.[key] AS Name, TRY_CAST(j.[value] AS float) AS Val " +
                    "FROM dbo." + (byShot ? "Shot" : "Sample") + " s CROSS APPLY OPENJSON(s.Params) j " +
                    "JOIN OPENJSON(@names) n ON n.[value] COLLATE Latin1_General_BIN2 = j.[key] " +
                    "WHERE s.MachineId = @m AND s.Ts >= @f AND s.Ts < @t AND s.Params IS NOT NULL ORDER BY s.Ts",
                    "@names", Json.Write(plain), "@m", m, "@f", from, "@t", to);
                truncated = t.Rows.Count >= MaxPoints;
                foreach (DataRow r in t.Rows)
                {
                    List<object> pts;
                    if (r["Val"] is DBNull || !series.TryGetValue(Convert.ToString(r["Name"]), out pts)) continue;
                    pts.Add(new object[] { Ms((DateTime)r["Ts"]), Convert.ToDouble(r["Val"]) });
                }
                foreach (var n in plain)
                {
                    string kind;
                    result.Add(Json.Obj("name", n, "kind", kinds.TryGetValue(n, out kind) ? kind : "Process", "step", false, "points", series[n]));
                }
            }
            return Json.Obj("from", Ms(from), "to", Ms(to), "truncated", truncated, "series", result);
        }

        static object ParamChanges(Ctx c)
        {
            DateTime from, to; Range(c, out from, out to, 24 * 7);
            return Sql.Query(
                "SELECT TOP (20000) c.Ts, m.Code AS Machine, c.ParamName, c.OldValue, c.NewValue, c.NewValue - c.OldValue AS Delta, md.Code AS Mold " +
                "FROM dbo.ParamChange c JOIN dbo.Machine m ON m.MachineId = c.MachineId " +
                "OUTER APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc WHERE mc.MachineId = c.MachineId AND mc.StartTime <= c.Ts ORDER BY mc.StartTime DESC) cm " +
                "LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId " +
                "WHERE c.Ts >= @f AND c.Ts < @t AND (@m IS NULL OR c.MachineId = @m) AND (@n = N'' OR c.ParamName LIKE N'%' + @n + N'%') " +
                "AND (@ns = N'' OR c.ParamName IN (SELECT value FROM STRING_SPLIT(@ns, N'|'))) ORDER BY c.Ts DESC",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"), "@n", c.Q("q", ""), "@ns", c.Q("names", ""));
        }

        /// <summary>Bộ thông số cài đặt của máy tại một thời điểm (dựng lại từ lịch sử thay đổi).</summary>
        static object ParamAt(Ctx c)
        {
            return Sql.Query(
                "SELECT pc.ParamName, COALESCE(b.NewValue, a.OldValue, pc.Value) AS ValueAt, pc.Value AS ValueNow, b.Ts AS LastChange, " +
                "CAST(CASE WHEN ABS(COALESCE(b.NewValue, a.OldValue, pc.Value) - pc.Value) > 1e-9 THEN 1 ELSE 0 END AS bit) AS Differs " +
                "FROM dbo.ParamCurrent pc " +
                "OUTER APPLY (SELECT TOP (1) c.NewValue, c.Ts FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts <= @t ORDER BY c.Ts DESC) b " +
                "OUTER APPLY (SELECT TOP (1) c.OldValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts > @t ORDER BY c.Ts ASC) a " +
                "WHERE pc.MachineId = @m AND pc.Kind = 'Setpoint' ORDER BY pc.ParamName",
                "@m", NeedMachine(c), "@t", c.QDate("t", DateTime.Now));
        }

        /// Hoạt động của 1 máy (19/11/2026 – màn "Quét QR → máy"): các khoảng trạng thái (chạy / dừng / lỗi / mất kết nối) trong N giờ gần nhất.
        static object MachineActivity(Ctx c)
        {
            int? m = c.QInt("machine");
            if (m == null) throw new ApiException(400, "Thiếu máy.");
            int hours = Math.Max(1, Math.Min(24 * 7, c.QInt("hours") ?? 24));
            return Sql.Query(
                "SELECT StartTime, EndTime, Status, ReasonName, AlarmText, Note FROM dbo.vw_StatusInterval " +
                "WHERE MachineId = @m AND EndTime > DATEADD(hour, -@h, SYSDATETIME()) ORDER BY StartTime",
                "@m", m.Value, "@h", hours);
        }

        static object Alarms(Ctx c)
        {
            DateTime from, to; Range(c, out from, out to, 24 * 7);
            return Sql.Query(
                "SELECT TOP (20000) m.Code AS Machine, a.StartTime, a.EndTime, " +
                "CAST(DATEDIFF(second, a.StartTime, ISNULL(a.EndTime, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS Minutes, a.AlarmNo, a.Message " +
                "FROM dbo.AlarmLog a JOIN dbo.Machine m ON m.MachineId = a.MachineId " +
                "WHERE a.StartTime >= @f AND a.StartTime < @t AND (@m IS NULL OR a.MachineId = @m) ORDER BY a.StartTime DESC",
                "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
        }

        static int DtDetailSec() { return Math.Max(0, SysSettings.Int("dtDetailMinMinutes")) * 60; }

        static object Downtime(Ctx c)
        {
            // 27/11/2026 (gói 27f): lọc StatusEvent theo ngày TRƯỚC khi tính LEAD (view vw_StatusInterval tính LEAD trên cả bảng rồi mới lọc → chậm dần theo lịch sử).
            // Sự kiện kế tiếp luôn bắt đầu sau @f nên EndTime y như view.
            bool det = AgentApi.HasDetailCols();
            bool hasCrew = CrewShiftFnInstalled();
            int detSec = DtDetailSec();
            string detIn = det ? ", e.ReasonL2Json, e.WorkflowStatus" : "";
            string detOut = det ? ", e.ReasonL2Json, e.WorkflowStatus" : "";
            string needExpr = det
                ? "CASE WHEN (e.ReasonCode IN ('MAYHONG','KHUON','CHATLUONG','KHAC') AND @detSec > 0 AND DATEDIFF(second, e.StartTime, e.EndTime) >= @detSec " +
                  "AND ISNULL(LTRIM(RTRIM(e.ReasonL2Json)), N'') IN (N'', N'[]') AND LEN(LTRIM(RTRIM(ISNULL(e.Note, N'')))) < 5) " +
                  "OR (e.ReasonCode = 'DUNGNGAN' AND DATEDIFF(second, e.StartTime, e.EndTime) >= 900) THEN 1 ELSE 0 END"
                : "0";
            string crewCols = hasCrew
                ? ", cw.CrewCode, crw.Name AS CrewName"
                : ", CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName";
            string crewJoins = hasCrew
                ? "OUTER APPLY dbo.fn_ShiftOfTime(e.StartTime) sh OUTER APPLY dbo.fn_CrewOfShift(sh.ShiftDate, sh.ShiftId) cw LEFT JOIN dbo.Crew crw ON crw.Code = cw.CrewCode "
                : "";
            string crewWhere = hasCrew ? "AND (@cr IS NULL OR cw.CrewCode = @cr) " : "";
            return Sql.Query(
                "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.AlarmText, e.ReasonCode, e.Note, e.UpdatedBy" + detIn + ", " +
                "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime " +
                "  FROM dbo.StatusEvent e WHERE e.StartTime >= @f AND (@m IS NULL OR e.MachineId = @m)) " +
                "SELECT TOP (5000) e.Id, m.Code AS Machine, e.StartTime, e.EndTime, CAST(DATEDIFF(second, e.StartTime, e.EndTime) / 60.0 AS decimal(9,1)) AS Minutes, " +
                "e.Status, e.AlarmText, e.ReasonCode, r.Name AS ReasonName, e.Note, e.UpdatedBy" + detOut + ", " + needExpr + " AS NeedDetail" + crewCols + " " +
                "FROM e JOIN dbo.Machine m ON m.MachineId = e.MachineId LEFT JOIN dbo.StopReason r ON r.Code = e.ReasonCode " +
                crewJoins +
                "WHERE (e.Status IN (2, 3) OR (@incOff = 1 AND e.Status = 0)) AND DATEDIFF(second, e.StartTime, e.EndTime) >= @sec " +
                crewWhere +
                "AND (@only = 0 OR ((e.ReasonCode IS NULL OR (" + needExpr + ") = 1) AND e.EndTime >= @sf)) ORDER BY e.StartTime DESC",
                "@f", DtFrom(c, DateTime.Today.AddDays(-1)), "@m", (object)c.QInt("machine"), "@sf", DtShiftFrom(),
                "@sec", (c.QInt("minMinutes") ?? 3) * 60, "@detSec", detSec,
                "@only", c.Q("onlyNoReason", "1") == "1" ? 1 : 0, "@incOff", DtIncludeOffline() ? 1 : 0,
                "@cr", (object)CrewParam(c));
        }

        // ================================================================== lần dừng đã gộp (19/11/2026) – giải thích: PHUONG_AN_LY_DO_DUNG.md
        // Lần dừng = chuỗi Dừng/Lỗi (và Tắt máy/Mất kết nối khi dtIncludeOffline bật; xen chạy lại NGẮN < RunSec) của 1 máy. Chỉ hỏi lý do khi tổng thời gian dừng >= MinMinutes.
        // Gán lý do cho lần dừng = gán cho mọi StatusEvent dừng trong đó (Ids) → OEE / Grafana / vw_StatusInterval giữ nguyên cách tính.
        const int DtMinDefault = 5, DtRunDefault = 120;
        internal static bool DtIncludeOffline() { return SysSettings.Bool("dtIncludeOffline"); }
        internal static void DtCfg(out int minMinutes, out int runSec)
        {
            minMinutes = DtMinDefault; runSec = DtRunDefault;
            try
            {
                var v = Sql.Scalar("SELECT Value FROM dbo.WebSetting WHERE Name = N'Downtime'") as string;
                var d = string.IsNullOrEmpty(v) ? null : MiniJson.Parse(v) as Dictionary<string, object>;
                object x;
                if (d != null && d.TryGetValue("minMinutes", out x) && x != null) minMinutes = Math.Max(1, Math.Min(240, Convert.ToInt32(x)));
                if (d != null && d.TryGetValue("runSec", out x) && x != null) runSec = Math.Max(0, Math.Min(1800, Convert.ToInt32(x)));
            }
            catch { }
        }

        // @f từ lúc, @m máy (NULL = mọi máy), @run giây chạy liên tục để tách 2 lần dừng, @incOff = 1 gồm cả Mất kết nối / Tắt máy (Status = 0). Lấy thêm 12 giờ trước @f để lần dừng vắt qua mốc được gộp đủ.
        // 09/12/2026: đoạn đang mở cuối máy (IsOpen = 1) chưa có lý do không tính NoReason nếu lần dừng đã có lý do ở đoạn khác; ReasonCode lấy mã có tổng thời lượng lớn nhất trong lần dừng (thay MIN).
        // 09/12/2026 (sau): đoạn chưa có lý do nằm SAU một đoạn đã có lý do trong cùng lần dừng không tính NoReason – usp_InheritStopReason sẽ tự nối (trễ ≤ 20 giây), tránh máy hiện rồi mất khỏi danh sách cần nhập.
        internal const string DtGroupSql =
            "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.AlarmText, e.ReasonCode, e.Note, " +
            "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime, " +
            "  CASE WHEN LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) IS NULL THEN 1 ELSE 0 END AS IsOpen " +
            "  FROM dbo.StatusEvent e WHERE e.StartTime >= DATEADD(hour, -12, @f) AND (@m IS NULL OR e.MachineId = @m)), " +
            "s AS (SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e), " +
            "g AS (SELECT *, SUM(CASE WHEN Status = 1 AND Sec >= @run THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp FROM s), " +
            "k0 AS (SELECT *, SUM(Sec) OVER (PARTITION BY MachineId, Grp, ReasonCode) AS RcSec, MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp) AS GrpHasReason, MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PrevHasReason FROM g WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)), " +
            // 27/11/2026 (gói 27f): lỗi máy (dài nhất) và ghi chú (mới nhất) của lần dừng tính sẵn bằng ROW_NUMBER trong k → cột a.AlarmText, a.Note.
            // Trước đây là 2 truy vấn con "SELECT TOP 1 ... FROM k" cho MỖI lần dừng: SQL Server tính lại cả chuỗi CTE (LEAD/SUM OVER trên StatusEvent)
            // cho từng dòng → 1,9 s (2 ngày) tới 78 s (9 ngày). Nay 70–180 ms, kết quả y hệt.
            "k AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN AlarmText IS NULL THEN 1 ELSE 0 END, Sec DESC, StartTime DESC) AS RA, " +
            "  ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN Note IS NULL THEN 1 ELSE 0 END, StartTime DESC, Id DESC) AS RN, " +
            "  ROW_NUMBER() OVER (PARTITION BY MachineId, Grp ORDER BY CASE WHEN ReasonCode IS NULL THEN 1 ELSE 0 END, RcSec DESC, ReasonCode) AS RR FROM k0), " +
            "a AS (SELECT MachineId, Grp, MIN(StartTime) AS StartTime, MAX(EndTime) AS EndTime, SUM(Sec) AS StopSec, COUNT(*) AS Events, " +
            "  SUM(CASE WHEN Status = 3 THEN Sec ELSE 0 END) AS ErrSec, SUM(CASE WHEN Status = 0 THEN Sec ELSE 0 END) AS OffSec, SUM(CASE WHEN ReasonCode IS NULL AND NOT (IsOpen = 1 AND GrpHasReason = 1) AND ISNULL(PrevHasReason, 0) = 0 THEN 1 ELSE 0 END) AS NoReason, " +
            "  COUNT(DISTINCT ReasonCode) AS Reasons, MAX(CASE WHEN RR = 1 THEN ReasonCode END) AS ReasonCode, STRING_AGG(CAST(Id AS varchar(max)), ',') WITHIN GROUP (ORDER BY StartTime, Id) AS Ids, " +
            "  MAX(CASE WHEN RA = 1 THEN AlarmText END) AS AlarmText, MAX(CASE WHEN RN = 1 THEN Note END) AS Note FROM k GROUP BY MachineId, Grp) ";

        // 26/11/2026 (nâng cấp SQL 52 – 29/11/2026): tự nối lý do trong cùng lần dừng (kể cả > 36 giờ, gồm cả Status = 0 khi bật dtIncludeOffline).
        // Ưu tiên gọi dbo.usp_InheritStopReason; dự phòng chạy trực tiếp nếu DB chưa cài SQL 52. Chạy tối đa 1 lần / 20 giây từ MesWeb (Collector cũng gọi khi tính OEE).
        static DateTime _dtInheritAt = DateTime.MinValue;
        static readonly object _dtInheritLock = new object();
        static bool? _hasInheritSp;
        static bool HasInheritSp()
        {
            if (_hasInheritSp == true) return true;
            try { _hasInheritSp = Sql.Scalar("SELECT OBJECT_ID(N'dbo.usp_InheritStopReason', N'P')") is int; } catch { _hasInheritSp = false; }
            return _hasInheritSp == true;
        }
        internal static void DtInherit(int run)
        {
            lock (_dtInheritLock) { if ((DateTime.Now - _dtInheritAt).TotalSeconds < 20) return; _dtInheritAt = DateTime.Now; }
            try
            {
                int incOff = DtIncludeOffline() ? 1 : 0;
                if (HasInheritSp())
                {
                    var t = Sql.Query("EXEC dbo.usp_InheritStopReason @RunSec = @run, @IncludeOffline = @incOff, @MaxSpanDays = @maxD, @ReturnSpan = 1",
                                      "@run", run, "@incOff", incOff, "@maxD", SysSettings.Int("dtInheritMaxDays"));
                    if (t.Rows.Count == 1 && !(t.Rows[0]["MinStart"] is DBNull))
                    {
                        DateTime a = (DateTime)t.Rows[0]["MinStart"], b = t.Rows[0]["MaxEnd"] is DBNull ? DateTime.Now : (DateTime)t.Rows[0]["MaxEnd"];
                        AnalysisApi.RecalcOee(a.AddDays(-1), b);
                    }
                    DowntimeAuto.Run(false);
                    return;
                }
                var fb = Sql.Query(
                    "WITH e AS (SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.ReasonCode, e.Note, e.UpdatedBy, " +
                    "  ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime " +
                    "  FROM dbo.StatusEvent e WHERE e.StartTime >= DATEADD(hour, -36, SYSDATETIME())), " +
                    "s AS (SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e), " +
                    "g AS (SELECT *, SUM(CASE WHEN Status = 1 AND Sec >= @run THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp, " +
                    "  SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum FROM s), " +
                    // 09/12/2026: không cắt cụt đuôi (tự nối) – tránh lặp đuôi
                    "k AS (SELECT Id, MachineId, Grp, StartTime, ReasonCode, Note, UpdatedBy, RunCum, " +
                    "  CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối%' THEN 1 ELSE 0 END AS IsManual, " +
                    "  SUM(CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối%' THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS C FROM g WHERE Status IN (2, 3) OR (@incOff = 1 AND Status = 0)), " +
                    "p AS (SELECT Id, ReasonCode AS Own, C, RunCum, MAX(CASE WHEN IsManual = 1 THEN ReasonCode END) OVER (PARTITION BY MachineId, Grp, C) AS ReasonCode, " +
                    "  MAX(CASE WHEN IsManual = 1 THEN Note END) OVER (PARTITION BY MachineId, Grp, C) AS Note, " +
                    "  MAX(CASE WHEN IsManual = 1 THEN UpdatedBy END) OVER (PARTITION BY MachineId, Grp, C) AS UpdatedBy, " +
                    "  MAX(CASE WHEN IsManual = 1 THEN RunCum END) OVER (PARTITION BY MachineId, Grp, C) AS RunAtReason FROM k) " +
                    "UPDATE se SET ReasonCode = p.ReasonCode, Note = ISNULL(se.Note, p.Note), UpdatedBy = CASE WHEN p.UpdatedBy LIKE N'% (tự nối)' THEN p.UpdatedBy ELSE LEFT(ISNULL(p.UpdatedBy, N''), 41) + N' (tự nối)' END " +
                    "OUTPUT inserted.StartTime FROM dbo.StatusEvent se JOIN p ON p.Id = se.Id WHERE se.ReasonCode IS NULL AND p.Own IS NULL AND p.C > 0 AND (p.RunCum - ISNULL(p.RunAtReason, p.RunCum)) < @run", "@run", run, "@incOff", incOff);
                if (fb.Rows.Count > 0)
                {
                    var times = fb.Rows.Cast<DataRow>().Select(r => (DateTime)r[0]).ToList();
                    AnalysisApi.RecalcOee(times.Min().AddDays(-1), DateTime.Now);
                }
                DowntimeAuto.Run(false);
            }
            catch (SqlException sx) when (sx.Number == 1205)
            {
                lock (_dtInheritLock) _dtInheritAt = DateTime.MinValue;
                Program.Log("Lý do dừng: tự nối bị deadlock – sẽ chạy lại lần sau");
            }
            catch (Exception ex) { Program.Log("Lý do dừng: tự nối lý do lỗi – " + ex.Message); }
        }

        /// <summary>Mốc 'from' của các truy vấn lần dừng: không xa hơn 93 ngày (truy vấn gộp lần dừng chạy hàm cửa sổ trên StatusEvent).</summary>
        static DateTime DtFrom(Ctx c, DateTime def) { var f = c.QDate("from", def); var min = DateTime.Today.AddDays(-93); return f < min ? min : f; }

        /// <summary>30/11/2026 (gói 30r): mốc "ca hiện tại" – lần dừng chưa có lý do kết thúc trước mốc này (thuộc ca trước) không nhắc nữa (dtPendingShiftOnly). Tắt → 2000-01-01.</summary>
        internal static DateTime DtShiftFrom()
        {
            if (!SysSettings.Bool("dtPendingShiftOnly")) return new DateTime(2000, 1, 1);
            DateTime d; int id; return WorkCalendar.ShiftOf(DateTime.Now, out d, out id);
        }

        static object DowntimeGroups(Ctx c)
        {
            int minM, run; DtCfg(out minM, out run);       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            return DtGroupsQuery(DtFrom(c, DateTime.Today.AddDays(-1)), c.QInt("machine"), c.QInt("minMinutes") ?? minM, c.Q("onlyNoReason", "1") == "1", DtShiftFrom(), run, true, CrewParam(c));
        }

        /// <summary>Lần dừng đã gộp (dùng chung cho trang Lý do dừng và Báo cáo chưa gán theo ca). sf = chỉ lấy lần chưa có lý do kết thúc từ mốc này.</summary>
        static DataTable DtGroupsQuery(DateTime from, int? machine, int min, bool onlyNoReason, DateTime sf, int run, bool includeNeedDetail = true, string crew = null)
        {
            bool det = AgentApi.HasDetailCols();
            bool hasCrew = CrewShiftFnInstalled();
            int detSec = DtDetailSec();
            string cte = det
                ? DtGroupSql.Replace("e.ReasonCode, e.Note, ", "e.ReasonCode, e.Note, e.ReasonL2Json, e.WorkflowStatus, ")
                            .Replace("MAX(CASE WHEN RN = 1 THEN Note END) AS Note", "MAX(CASE WHEN RN = 1 THEN Note END) AS Note, MAX(ReasonL2Json) AS ReasonL2Json, MAX(WorkflowStatus) AS WorkflowStatus")
                : DtGroupSql;
            string detOut = det ? ", a.ReasonL2Json, a.WorkflowStatus" : "";
            string needExpr = det
                ? "CASE WHEN a.NoReason = 0 AND (" +
                  "  (a.ReasonCode IN ('MAYHONG','KHUON','CHATLUONG','KHAC') AND @detSec > 0 AND a.StopSec >= @detSec " +
                  "   AND ISNULL(LTRIM(RTRIM(a.ReasonL2Json)), N'') IN (N'', N'[]') AND LEN(LTRIM(RTRIM(ISNULL(a.Note, N'')))) < 5) " +
                  "  OR (a.ReasonCode = 'DUNGNGAN' AND a.StopSec >= 900)" +
                  ") THEN 1 ELSE 0 END"
                : "0";
            string crewCols = hasCrew
                ? ", cw.CrewCode, crw.Name AS CrewName"
                : ", CAST(NULL AS varchar(10)) AS CrewCode, CAST(NULL AS nvarchar(50)) AS CrewName";
            string crewJoins = hasCrew
                ? "OUTER APPLY dbo.fn_ShiftOfTime(a.StartTime) sh OUTER APPLY dbo.fn_CrewOfShift(sh.ShiftDate, sh.ShiftId) cw LEFT JOIN dbo.Crew crw ON crw.Code = cw.CrewCode "
                : "";
            string crewWhere = hasCrew ? "AND (@cr IS NULL OR cw.CrewCode = @cr) " : "";
            var t = Sql.Query(cte +
                "SELECT TOP (3000) a.MachineId, m.Code AS Machine, a.StartTime, a.EndTime, CAST(a.StopSec / 60.0 AS decimal(9,1)) AS Minutes, " +
                "CAST(DATEDIFF(second, a.StartTime, a.EndTime) / 60.0 AS decimal(9,1)) AS SpanMinutes, a.Events, CAST(a.ErrSec / 60.0 AS decimal(9,1)) AS ErrMinutes, " +
                "CAST(a.OffSec / 60.0 AS decimal(9,1)) AS OffMinutes, " +
                "a.NoReason, a.Reasons, a.ReasonCode, CASE WHEN a.Reasons = 1 THEN r.Name WHEN a.Reasons > 1 THEN N'Nhiều lý do' END AS ReasonName, a.Ids, " +
                "CASE WHEN a.EndTime >= DATEADD(second, -5, SYSDATETIME()) THEN 1 ELSE 0 END AS Ongoing, " +
                "a.AlarmText, a.Note" + detOut + ", " + needExpr + " AS NeedDetail, " +
                "x.MoldChanges, sg.Code AS Suggest, sg.Name AS SuggestName" + crewCols + " " +
                "FROM a JOIN dbo.Machine m ON m.MachineId = a.MachineId LEFT JOIN dbo.StopReason r ON r.Code = a.ReasonCode " +
                crewJoins +
                "CROSS APPLY (SELECT COUNT(*) AS MoldChanges FROM dbo.MoldChange mc WHERE mc.MachineId = a.MachineId " +
                "  AND mc.StartTime >= DATEADD(minute, -10, a.StartTime) AND mc.StartTime <= DATEADD(minute, 10, a.EndTime)) x " +
                // gợi ý (người dùng vẫn phải bấm gán): dừng >= 4 giờ, lỗi < 10% thời gian → Không có kế hoạch; ngắn hơn mà có lắp/tháo khuôn → Thay khuôn
                "LEFT JOIN dbo.StopReason sg ON sg.Code = CASE WHEN a.StopSec >= 4 * 3600 AND a.ErrSec * 10 < a.StopSec THEN 'KHONGKH' WHEN x.MoldChanges > 0 THEN 'KHUON' END " +
                "WHERE a.EndTime >= @f AND a.StopSec >= @sec " + crewWhere +
                "AND (@only = 0 OR ((a.NoReason > 0 OR (@incDet = 1 AND (" + needExpr + ") = 1)) AND a.EndTime >= @sf)) ORDER BY a.StartTime DESC",
                "@f", from, "@m", (object)machine, "@run", run, "@sf", sf, "@detSec", detSec, "@incDet", includeNeedDetail ? 1 : 0,
                "@sec", Math.Max(0, min) * 60, "@only", onlyNoReason ? 1 : 0, "@incOff", DtIncludeOffline() ? 1 : 0, "@cr", (object)crew);
            if (onlyNoReason && SysSettings.Bool("holidaySkipNotify"))
            {
                double minSec = Math.Max(0, min) * 60.0;
                for (int i = t.Rows.Count - 1; i >= 0; i--)
                {
                    var r = t.Rows[i];
                    if (WorkCalendar.WorkingSeconds((DateTime)r["StartTime"], (DateTime)r["EndTime"]) < minSec)
                        t.Rows.RemoveAt(i);
                }
            }
            return t;
        }

        /// <summary>30/11/2026 (gói 30r): Báo cáo lần dừng chưa gán lý do theo ca – mỗi lần dừng thuộc ca chứa giờ kết thúc (đang dừng → ca hiện tại).</summary>
        static object DowntimeUnassigned(Ctx c)
        {
            int minM, run; DtCfg(out minM, out run);       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            DateTime from = c.QDate("from", DateTime.Today.AddDays(-7)).Date, to = c.QDate("to", DateTime.Today).Date.AddDays(1);
            if (from < DateTime.Today.AddDays(-93)) from = DateTime.Today.AddDays(-93);
            var t = DtGroupsQuery(from.AddHours(-12), c.QInt("machine"), minM, true, new DateTime(2000, 1, 1), run, false);
            var names = new Dictionary<int, string>();
            foreach (DataRow r in Sql.Query("SELECT ShiftId, Name FROM dbo.Shift").Rows) names[Convert.ToInt32(r[0])] = (string)r[1];
            t.Columns.Add("ShiftDate", typeof(DateTime)); t.Columns.Add("ShiftId", typeof(int)); t.Columns.Add("ShiftName", typeof(string)); t.Columns.Add("CurrentShift", typeof(int));
            bool hasCrew = CrewShiftFnInstalled();
            if (!t.Columns.Contains("CrewCode")) t.Columns.Add("CrewCode", typeof(string));
            if (!t.Columns.Contains("CrewName")) t.Columns.Add("CrewName", typeof(string));
            var crewCache = hasCrew ? new Dictionary<Tuple<DateTime, int>, Tuple<string, string>>() : null;
            string cr = hasCrew ? CrewParam(c) : null;
            DateTime curD; int curId; WorkCalendar.ShiftOf(DateTime.Now, out curD, out curId);
            for (int i = t.Rows.Count - 1; i >= 0; i--)
            {
                var r = t.Rows[i]; DateTime d; int id; string nm;
                WorkCalendar.ShiftOf((DateTime)r["EndTime"], out d, out id);
                if (d < from || d >= to) { t.Rows.RemoveAt(i); continue; }
                r["ShiftDate"] = d; r["ShiftId"] = id; r["ShiftName"] = names.TryGetValue(id, out nm) ? nm : "Ca " + id; r["CurrentShift"] = d == curD && id == curId ? 1 : 0;
                if (hasCrew)
                {
                    Tuple<string, string> cv = null;
                    if (id > 0)
                    {
                        var key = Tuple.Create(d, id);
                        if (!crewCache.TryGetValue(key, out cv))
                        {
                            var dtC = Sql.Query("SELECT TOP (1) fn.CrewCode, c.Name AS CrewName FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode", "@d", d, "@s", id);
                            cv = dtC.Rows.Count > 0
                                ? Tuple.Create(dtC.Rows[0]["CrewCode"] == DBNull.Value ? null : Convert.ToString(dtC.Rows[0]["CrewCode"]),
                                               dtC.Rows[0]["CrewName"] == DBNull.Value ? null : Convert.ToString(dtC.Rows[0]["CrewName"]))
                                : Tuple.Create((string)null, (string)null);
                            crewCache[key] = cv;
                        }
                    }
                    if (cr != null && !string.Equals(cv != null ? cv.Item1 : null, cr, StringComparison.OrdinalIgnoreCase))
                    { t.Rows.RemoveAt(i); continue; }
                    r["CrewCode"] = cv != null && cv.Item1 != null ? (object)cv.Item1 : DBNull.Value;
                    r["CrewName"] = cv != null && cv.Item2 != null ? (object)cv.Item2 : DBNull.Value;
                }
            }
            return t;
        }

        /// <summary>Số lần dừng chưa có lý do (cho số đỏ trên menu) + cần bổ sung chi tiết + dừng ngắn không cần lý do + ngưỡng đang dùng.</summary>
        static object DowntimePending(Ctx c)
        {
            int minM, run; DtCfg(out minM, out run);       // 03/12/2026 (D4.1): GET chỉ đọc – DtInherit do timer DowntimeAuto chạy mỗi 60 giây
            bool skipHol = SysSettings.Bool("holidaySkipNotify");
            bool det = AgentApi.HasDetailCols();
            long detSec = DtDetailSec();
            string cte = det
                ? DtGroupSql.Replace("e.ReasonCode, e.Note, ", "e.ReasonCode, e.Note, e.ReasonL2Json, e.WorkflowStatus, ")
                            .Replace("MAX(CASE WHEN RN = 1 THEN Note END) AS Note", "MAX(CASE WHEN RN = 1 THEN Note END) AS Note, MAX(ReasonL2Json) AS ReasonL2Json")
                : DtGroupSql;
            string extraCols = det ? ", ReasonCode, Note, ReasonL2Json" : "";
            var t = Sql.Query(cte +
                "SELECT StartTime, EndTime, StopSec, NoReason" + extraCols + " FROM a WHERE a.EndTime >= @f",
                "@f", DtFrom(c, DateTime.Now.AddHours(-24)), "@m", (object)c.QInt("machine"), "@run", run, "@incOff", DtIncludeOffline() ? 1 : 0);
            int pend = 0, needDet = 0, lng = 0, sht = 0; DateTime sf = DtShiftFrom();
            long pendSec = 0, lngSec = 0, shtSec = 0, minSec = (long)minM * 60;
            foreach (DataRow r in t.Rows)
            {
                long rawSec = Convert.ToInt64(r["StopSec"]);
                long effSec = skipHol ? Math.Min(rawSec, (long)Math.Round(WorkCalendar.WorkingSeconds((DateTime)r["StartTime"], (DateTime)r["EndTime"]))) : rawSec;
                if (skipHol && effSec <= 0) continue;
                bool noR = Convert.ToInt32(r["NoReason"]) > 0;
                if (effSec >= minSec)
                {
                    lng++; lngSec += effSec;
                    if ((DateTime)r["EndTime"] >= sf)
                    {
                        if (noR) { pend++; pendSec += effSec; }
                        else if (det)
                        {
                            string rc = (r["ReasonCode"] as string ?? "").Trim();
                            string rl2 = (r["ReasonL2Json"] as string ?? "").Trim();
                            string nt = (r["Note"] as string ?? "").Trim();
                            bool isInc = rc == "MAYHONG" || rc == "KHUON" || rc == "CHATLUONG" || rc == "KHAC";
                            bool missDet = (isInc && detSec > 0 && rawSec >= detSec && (rl2 == "" || rl2 == "[]") && nt.Length < 5)
                                        || (rc == "DUNGNGAN" && rawSec >= 900);
                            if (missDet) { pend++; needDet++; pendSec += effSec; }
                        }
                    }
                }
                else { sht++; shtSec += effSec; }
            }
            return Json.Obj("minMinutes", minM, "runSec", run,
                            "pending", pend, "needDetail", needDet, "pendingMinutes", Math.Round(pendSec / 60m, 1),
                            "longCount", lng, "longMinutes", Math.Round(lngSec / 60m, 1),
                            "shortCount", sht, "shortMinutes", Math.Round(shtSec / 60m, 1));
        }

        static object DowntimeSettingsSave(Ctx c)
        {
            if (c.Session.Role < Role.Admin) throw new ApiException(403, "Chỉ Quản trị được đổi ngưỡng hỏi lý do dừng.");
            int min, run;
            if (!int.TryParse(c.Need("minMinutes"), out min) || min < 1 || min > 240) throw new ApiException(400, "Ngưỡng hỏi lý do: 1 – 240 phút.");
            if (!int.TryParse(c.Need("runSec"), out run) || run < 0 || run > 1800) throw new ApiException(400, "Chạy lại để tách lần dừng: 0 – 1800 giây.");
            string v = "{\"minMinutes\":" + min + ",\"runSec\":" + run + "}";
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'Downtime'; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'Downtime', @v, SYSDATETIME(), @u);", "@v", v, "@u", c.Session.UserName);
            c.Audit("Đổi ngưỡng lý do dừng", "hỏi lý do từ " + min + " phút, tách lần dừng khi chạy lại >= " + run + " giây");
            return null;
        }

        static List<long> ResolveDowntimeTargetIds(Ctx c, out string logDesc, out long logId)
        {
            logDesc = "";
            logId = 0;
            object logObj;
            if (c.Body.TryGetValue("logId", out logObj) && logObj != null && Convert.ToString(logObj) != "")
                long.TryParse(Convert.ToString(logObj, CultureInfo.InvariantCulture), out logId);
            if (logId > 0)
            {
                string mc;
                var resolved = DowntimeLog.ResolveEventIds(logId, out mc);
                logDesc = "lịch sử #" + logId + (mc != "" ? " (" + mc + ")" : "") + ", ";
                return resolved;
            }
            object idsObj;
            var ids = c.Body.TryGetValue("ids", out idsObj) ? idsObj as List<object> : null;
            if (ids == null || ids.Count == 0) throw new ApiException(400, "Chưa chọn dòng nào.");
            if (ids.Count > 20000) throw new ApiException(400, "Chọn quá nhiều – tối đa 20 000 lần dừng mỗi lần gán.");   // 1 lần dừng gộp có thể gồm hàng trăm sự kiện (19/11)
            var list = new List<long>(ids.Count);
            foreach (var o in ids) list.Add(Convert.ToInt64(o));
            return list;
        }

        // ================================================================== nhập liệu
        static object SetReason(Ctx c)
        {
            string reason = c.Need("reason");
            string logDesc;
            long logId;
            var list = ResolveDowntimeTargetIds(c, out logDesc, out logId);
            string note = c.S("note", "");
            object rl2Obj;
            int rl2Count;
            string rl2Json = AgentApi.NormalizeReasonL2(c.Body.TryGetValue("reasonL2", out rl2Obj) ? rl2Obj : null, out rl2Count);
            string wfStatus = AgentApi.NormalizeWorkflow(c.S("workflowStatus", ""));
            if (reason == "KHAC" && note.Trim().Length < 5 && rl2Count == 0)
                throw new ApiException(400, "Lý do Khác: bắt buộc nhập ghi chú (từ 5 ký tự).");   // anh Sơn 02/12/2026 + 06/12/2026
            // 03/12/2026 (D3.4): kiểm mã lý do tồn tại trước; ghi nhật ký + cập nhật StatusEvent trong 1 giao dịch (lỗi giữa chừng → ROLLBACK cả hai)
            var rInfo = Sql.Query("SELECT Name, IsPlanned FROM dbo.StopReason WHERE Code = @c", "@c", reason);
            if (rInfo.Rows.Count == 0) throw new ApiException(400, "Lý do dừng \"" + reason + "\" không có trong danh mục.");
            string reasonName = Convert.ToString(rInfo.Rows[0]["Name"]);
            bool isPlanned = Convert.ToBoolean(rInfo.Rows[0]["IsPlanned"]);
            string noteVal = note.Trim() == "" ? null : (note.Trim().Length > 200 ? note.Trim().Substring(0, 200) : note.Trim());
            string who = c.Session.UserName;

            // Tính khoảng [MIN(StartTime), MAX(EndTime)] và tổng StopSec trước khi lưu (vừa kiểm ngưỡng chi tiết, vừa dùng tính lại OEE)
            var span = Sql.Query(
                "SELECT MIN(e.StartTime) AS MinStart, MAX(ISNULL(nx.StartTime, SYSDATETIME())) AS MaxEnd, " +
                "  SUM(DATEDIFF(second, e.StartTime, ISNULL(nx.StartTime, SYSDATETIME()))) AS StopSec " +
                "FROM dbo.StatusEvent e " +
                "OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n " +
                "  WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)) " +
                "  ORDER BY n.StartTime, n.Id) nx " +
                "WHERE e.Status IN (0, 2, 3) AND e.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                "@ids", string.Join(",", list.Take(20000)));
            long stopSec = (span.Rows.Count == 1 && !(span.Rows[0]["StopSec"] is DBNull)) ? Convert.ToInt64(span.Rows[0]["StopSec"]) : 0;
            if (reason == "DUNGNGAN" && stopSec >= 15 * 60L)
            {
                throw new ApiException(400, "Lần dừng từ 15 phút trở lên không thể chọn 'Dừng ngắn' — hãy chọn đúng lý do dừng.");
            }
            int detailMin = SysSettings.Int("dtDetailMinMinutes");
            if (!isPlanned && reason != "DUNGNGAN" && detailMin > 0 && stopSec >= detailMin * 60L
                && rl2Count == 0 && (noteVal == null || noteVal.Length < 5))
            {
                throw new ApiException(400, "Dừng sự cố từ " + detailMin + " phút trở lên: bắt buộc chọn ít nhất 1 chi tiết cấp 2 hoặc nhập ghi chú (từ 5 ký tự).");
            }

            bool hasDetail = AgentApi.HasDetailCols();
            if (!Access.Allowed("downtime", Access.AccessAction.Edit, c.Session.Role, c.Session.UserName))
            {
                string detCheck = hasDetail
                    ? "AND NOT ((ReasonCode IN ('MAYHONG','KHUON','CHATLUONG','KHAC') AND @detSec > 0 AND @stopSec >= @detSec " +
                      "AND ISNULL(LTRIM(RTRIM(ReasonL2Json)), N'') IN (N'', N'[]') AND LEN(LTRIM(RTRIM(ISNULL(Note, N'')))) < 5) " +
                      "OR (ReasonCode = 'DUNGNGAN' AND @stopSec >= 900))"
                    : "";
                int alreadySet = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.StatusEvent WHERE Status IN (0, 2, 3) AND ReasonCode IS NOT NULL " + detCheck +
                    " AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                    "@detSec", detailMin * 60L, "@stopSec", stopSec, "@ids", string.Join(",", list.Take(20000))));
                if (alreadySet > 0)
                    Access.RequireEdit("downtime", c, "Tài khoản chỉ có quyền Nhập mới / bổ sung chi tiết, không được sửa lý do dừng đã gán đầy đủ.");
            }
            string allIdsCsv = string.Join(",", list);
            Sql.Tx(tx =>
            {
                DowntimeLog.DeleteForEventsTx(tx, allIdsCsv, logId);
                DowntimeLog.WriteTx(tx, allIdsCsv, reason, noteVal, who, "manual", false, rl2Json, wfStatus);
                for (int i = 0; i < list.Count; i += 1000)
                {
                    if (hasDetail)
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, ReasonL2Json = @rl2, WorkflowStatus = @wf, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@r", reason, "@n", noteVal, "@rl2", rl2Json, "@wf", wfStatus, "@u", who,
                                "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                    else
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@r", reason, "@n", noteVal, "@u", who,
                                "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                }
            });
            AgentApi.PushDowntimeEvent(list, reason, reasonName, isPlanned, rl2Json, wfStatus, noteVal, who, c.Session.Role);
            if (span.Rows.Count == 1 && span.Rows[0]["MinStart"] is DateTime)
            {
                DateTime a = (DateTime)span.Rows[0]["MinStart"], b = span.Rows[0]["MaxEnd"] is DateTime ? (DateTime)span.Rows[0]["MaxEnd"] : DateTime.Now;
                AnalysisApi.RecalcOee(a.AddDays(-1), b);
            }
            c.Audit("Gán lý do dừng", logDesc + (c.S("groups", "") != "" ? c.S("groups", "") + " lần dừng, " : "") + list.Count + " sự kiện → " + reason + (wfStatus != null ? " [" + wfStatus + "]" : ""));
            return null;
        }

        static object ClearReason(Ctx c)
        {
            Access.RequireEdit("downtime", c, "Tài khoản không có quyền xóa lý do dừng đã gán.");
            string logDesc;
            long logId;
            var list = ResolveDowntimeTargetIds(c, out logDesc, out logId);
            string who = c.Session.UserName;
            string idsCsv = string.Join(",", list.Take(20000));
            var span = Sql.Query(
                "SELECT MIN(e.StartTime) AS MinStart, MAX(ISNULL(nx.StartTime, SYSDATETIME())) AS MaxEnd " +
                "FROM dbo.StatusEvent e " +
                "OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n " +
                "  WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)) " +
                "  ORDER BY n.StartTime, n.Id) nx " +
                "WHERE e.Status IN (0, 2, 3) AND e.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                "@ids", idsCsv);
            bool hasDetail = AgentApi.HasDetailCols();
            Sql.Tx(tx =>
            {
                DowntimeLog.DeleteForEventsTx(tx, idsCsv, logId);
                for (int i = 0; i < list.Count; i += 1000)
                {
                    if (hasDetail)
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, ReasonL2Json = NULL, WorkflowStatus = NULL, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@u", who, "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                    else
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, UpdatedBy = @u WHERE Status IN (0, 2, 3) AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                "@u", who, "@ids", string.Join(",", list.GetRange(i, Math.Min(1000, list.Count - i))));
                }
            });
            if (span.Rows.Count == 1 && span.Rows[0]["MinStart"] is DateTime)
            {
                DateTime a = (DateTime)span.Rows[0]["MinStart"], b = span.Rows[0]["MaxEnd"] is DateTime ? (DateTime)span.Rows[0]["MaxEnd"] : DateTime.Now;
                AnalysisApi.RecalcOee(a.AddDays(-1), b);
            }
            c.Audit("Xóa lý do dừng", logDesc + list.Count + " sự kiện");
            return Json.Obj("ok", true, "cleared", list.Count);
        }

        // ================================================================== lắp / tháo khuôn
        /// <summary>Tên khuôn để hiển thị: "Model / Item #Số" (hoặc mã khuôn nếu chưa khai Model/Item). Bí danh bảng khuôn = md.</summary>
        internal const string MoldNameSqlPublic = MoldNameSql;
        const string MoldNameSql ="CASE WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'') END";
        static readonly DateTime FarFuture = new DateTime(9999, 12, 31);
        static string Dt(object v) { return v == null || v is DBNull ? "nay" : ((DateTime)v).ToString("dd/MM/yyyy HH:mm"); }

        static bool? _smedInst; static DateTime _smedChk;
        /// <summary>Đã cài 83_SmedKiemSoat.sql (dbo.MoldChange có cột ChangeType)?</summary>
        internal static bool SmedInstalled()
        {
            if (_smedInst == true || (_smedInst.HasValue && (DateTime.Now - _smedChk).TotalSeconds < 60)) return _smedInst.Value;
            try { _smedInst = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldChange', N'ChangeType')") is short; } catch { _smedInst = false; }
            _smedChk = DateTime.Now; return _smedInst.Value;
        }

        static object MoldChangeTechs(Ctx c)
        {
            return Sql.Query("SELECT UserName, ISNULL(NULLIF(FullName, N''), UserName) AS FullName, Role FROM dbo.AppUser WHERE Active = 1 AND Role IN ('Supervisor', 'Engineer', 'Admin') ORDER BY ISNULL(NULLIF(FullName, N''), UserName), UserName");
        }

        static object MoldChanges(Ctx c)
        {
            // ô Khuôn: tìm theo mọi thông tin khuôn + máy + ghi chú, nhiều từ, không dấu (19/11/2026)
            var a = new List<object> { "@m", (object)c.QInt("machine"), "@f", c.QDate("from", new DateTime(2000, 1, 1)), "@t", c.QDate("to", FarFuture) };
            bool sm = SmedInstalled();
            string w = sm
                ? Sql.Words(c.Q("q", ""), a, "md.Code", "md.Model", "md.Item", "N'#' + md.MoldNo", "md.ProductName", "md.AssetCode", "m.Code", "i.Note", "i.CreatedBy", "mc.Technician", "tu.FullName")
                : Sql.Words(c.Q("q", ""), a, "md.Code", "md.Model", "md.Item", "N'#' + md.MoldNo", "md.ProductName", "md.AssetCode", "m.Code", "i.Note", "i.CreatedBy");
            if (!sm)
                return Sql.Query(
                    "SELECT TOP (5000) i.Id, m.Code AS Machine, CASE WHEN i.MoldId IS NULL THEN N'Tháo khuôn' ELSE N'Lắp khuôn' END AS Action, " +
                    "md.Model, md.Item, md.MoldNo, md.Code AS Mold, md.ProductName, md.AssetCode, md.Cavity, md.StdCycleSec, i.StartTime, i.EndTime, " +
                    "CAST(DATEDIFF(minute, i.StartTime, ISNULL(i.EndTime, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS Hours, i.Note, i.CreatedBy " +
                    "FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                    "WHERE (@m IS NULL OR i.MachineId = @m) AND ISNULL(i.EndTime, '99991231') >= @f AND i.StartTime < @t" + w + " " +
                    "ORDER BY i.StartTime DESC, i.Id DESC", a.ToArray());
            return Sql.Query(
                "SELECT TOP (5000) i.Id, m.Code AS Machine, CASE WHEN i.MoldId IS NULL THEN N'Tháo khuôn' ELSE N'Lắp khuôn' END AS Action, " +
                "md.Model, md.Item, md.MoldNo, md.Code AS Mold, md.ProductName, md.AssetCode, md.Cavity, md.StdCycleSec, i.StartTime, i.EndTime, " +
                "CAST(DATEDIFF(minute, i.StartTime, ISNULL(i.EndTime, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS Hours, i.Note, i.CreatedBy, " +
                "mc.ChangeType, mc.Technician, ISNULL(NULLIF(tu.FullName, N''), ISNULL(mc.Technician, i.CreatedBy)) AS TechnicianName, mc.BackdateReason, mc.AutoReasonApplied " +
                "FROM dbo.vw_MoldInterval i JOIN dbo.MoldChange mc ON mc.Id = i.Id JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                "LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId LEFT JOIN dbo.AppUser tu ON tu.UserName = ISNULL(mc.Technician, i.CreatedBy) " +
                "WHERE (@m IS NULL OR i.MachineId = @m) AND ISNULL(i.EndTime, '99991231') >= @f AND i.StartTime < @t" + w + " " +
                "ORDER BY i.StartTime DESC, i.Id DESC", a.ToArray());
        }

        /// <summary>
        /// Khuôn @mold có đang lắp trên máy KHÁC trong khoảng [from, to) không – 1 khuôn không thể lắp trên 2 máy cùng lúc.
        /// </summary>
        static void CheckMoldFree(SqlTx tx, int mold, int machine, DateTime from, DateTime? to, string moldName, string machineCode, string prefix)
        {
            var r = tx.Query(
                "SELECT TOP (1) m.Code, i.StartTime, i.EndTime FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                "WHERE i.MoldId = @k AND i.MachineId <> @m AND i.StartTime < @to AND ISNULL(i.EndTime, '99991231') > @f ORDER BY i.StartTime",
                "@k", mold, "@m", machine, "@f", from, "@to", to ?? FarFuture);
            if (r.Rows.Count == 0) return;
            var x = r.Rows[0];
            string other = Convert.ToString(x[0]);
            throw new ApiException(409, prefix + "Khuôn " + moldName + (x[2] is DBNull
                ? " đang lắp trên máy " + other + " (từ " + Dt(x[1]) + "). Ghi \"Tháo khuôn\" trên máy " + other + " trước rồi mới lắp sang máy " + machineCode + "."
                : " đã lắp trên máy " + other + " từ " + Dt(x[1]) + " đến " + Dt(x[2]) + " – trùng thời gian. Một khuôn không thể lắp trên 2 máy cùng lúc."));
        }

        /// <summary>Kiểm tra 1 lần lắp (mold có giá trị) hoặc tháo khuôn (mold = null) trên máy tại thời điểm t.</summary>
        static void CheckMoldChange(SqlTx tx, int machine, int? mold, DateTime t, out string machineCode, out string moldName)
        {
            moldName = null;
            if (t > DateTime.Now.AddMinutes(10)) throw new ApiException(400, "Thời điểm thay khuôn không được ở tương lai.");
            object mc = tx.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machine);
            if (mc == null || mc is DBNull) throw new ApiException(400, "Máy không tồn tại.");
            machineCode = Convert.ToString(mc);
            if (mold.HasValue)
            {
                var k = tx.Query("SELECT " + MoldNameSql + ", md.Active FROM dbo.Mold md WHERE md.MoldId = @k", "@k", mold.Value);
                if (k.Rows.Count == 0) throw new ApiException(400, "Khuôn không tồn tại.");
                moldName = Convert.ToString(k.Rows[0][0]);
                if (!Convert.ToBoolean(k.Rows[0][1])) throw new ApiException(400, "Khuôn " + moldName + " đang ở trạng thái ngừng sử dụng (Danh mục → Khuôn).");
            }
            if (Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.MoldChange WHERE MachineId = @m AND StartTime = @t", "@m", machine, "@t", t)) > 0)
                throw new ApiException(409, "Máy " + machineCode + " đã có 1 lần lắp/tháo khuôn đúng lúc " + Dt(t) + ". Nhập sai thì xóa dòng đó trước.");

            var prev = tx.Query("SELECT TOP (1) i.MoldId, i.StartTime, " + MoldNameSql + " FROM dbo.MoldChange i LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                                 "WHERE i.MachineId = @m AND i.StartTime < @t ORDER BY i.StartTime DESC, i.Id DESC", "@m", machine, "@t", t);
            var next = tx.Query("SELECT TOP (1) i.MoldId, i.StartTime FROM dbo.MoldChange i WHERE i.MachineId = @m AND i.StartTime > @t ORDER BY i.StartTime, i.Id",
                                 "@m", machine, "@t", t);
            object prevMold = prev.Rows.Count > 0 ? prev.Rows[0][0] : DBNull.Value;
            DateTime? nextStart = next.Rows.Count > 0 ? (DateTime?)next.Rows[0][1] : null;

            if (!mold.HasValue)
            {
                if (prevMold is DBNull)
                    throw new ApiException(409, "Lúc " + Dt(t) + " máy " + machineCode + " không lắp khuôn nào – không có gì để tháo.");
            }
            else if (!(prevMold is DBNull) && Convert.ToInt32(prevMold) == mold.Value)
                throw new ApiException(409, "Khuôn " + moldName + " đã đang lắp trên máy " + machineCode + " từ " + Dt(prev.Rows[0][1]) + ".");

            if (next.Rows.Count > 0)
            {
                object nm = next.Rows[0][0];
                if (!mold.HasValue && nm is DBNull)
                    throw new ApiException(409, "Lần ghi kế tiếp trên máy " + machineCode + " (" + Dt(nm == null ? null : next.Rows[0][1]) + ") cũng là tháo khuôn – không thể tháo 2 lần liên tiếp.");
                if (mold.HasValue && !(nm is DBNull) && Convert.ToInt32(nm) == mold.Value)
                    throw new ApiException(409, "Lần ghi kế tiếp trên máy " + machineCode + " (" + Dt(next.Rows[0][1]) + ") cũng là lắp khuôn " + moldName + " – xóa dòng đó trước nếu cần nhập lại.");
            }
            if (mold.HasValue) CheckMoldFree(tx, mold.Value, machine, t, nextStart, moldName, machineCode, "");
        }

        const string MoldBusyMsg = "Khuôn / máy này đang được người khác ghi lắp / tháo – thử lại sau vài giây.";

        static object AddMoldChange(Ctx c)
        {
            DateTime t;
            if (!DateTime.TryParse(c.Need("startTime"), CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) throw new ApiException(400, "Thời điểm không hợp lệ.");
            t = t.AddSeconds(-t.Second);
            int machine;
            if (!int.TryParse(c.Need("machineId"), out machine)) throw new ApiException(400, "Mã máy không hợp lệ.");
            bool unmount = c.S("action", "mount") == "unmount";
            int? mold = null;
            if (!unmount)
            {
                int mk;
                if (!int.TryParse(c.Need("moldId"), out mk)) throw new ApiException(400, "Mã khuôn không hợp lệ.");
                mold = mk;
            }
            bool sm = SmedInstalled();
            string changeType = (c.S("changeType", "PLANNED") ?? "PLANNED").Trim().ToUpperInvariant();
            if (changeType != "UNPLANNED") changeType = "PLANNED";
            string tech = (c.S("technician", "") ?? "").Trim();
            if (tech == "") tech = c.Session.UserName;
            if (tech.Length > 50) tech = tech.Substring(0, 50);
            string backReason = (c.S("backdateReason", "") ?? "").Trim();
            if (backReason.Length > 200) backReason = backReason.Substring(0, 200);
            bool force = c.S("force", "false") == "true";

            // Chốt chặn 1: ghi lùi giờ vượt ngưỡng smedMaxBackdateMin
            int maxBack = SysSettings.Int("smedMaxBackdateMin");
            double backMin = (DateTime.Now - t).TotalMinutes;
            if (maxBack > 0 && backMin > maxBack)
            {
                if (SysSettings.Bool("smedBlockBackdateSupervisor") && c.Session.Role < Role.Engineer)
                    throw new ApiException(403, "Chỉ Kỹ sư / Quản trị mới được ghi thay khuôn lùi quá " + maxBack + " phút.");
                if (backReason.Length < 5)
                    throw new ApiException(400, "Thời điểm lùi quá " + maxBack + " phút – cần nhập lý do ghi lùi (từ 5 ký tự).");
            }
            // Chốt chặn 2: máy vừa có shot trong smedRunningGuardSec gần nhất (khi ghi theo giờ hiện tại ±5 phút)
            int guardSec = SysSettings.Int("smedRunningGuardSec");
            if (guardSec > 0 && Math.Abs(backMin) <= 5)
            {
                object lastShot = Sql.Scalar("SELECT TOP (1) Ts FROM dbo.Shot WHERE MachineId = @m AND Ts >= DATEADD(second, -@g, SYSDATETIME()) ORDER BY Ts DESC",
                                             "@m", machine, "@g", guardSec);
                if (lastShot is DateTime)
                {
                    int ago = Math.Max(0, (int)Math.Round((DateTime.Now - (DateTime)lastShot).TotalSeconds));
                    if (SysSettings.Bool("smedBlockWhenRunning"))
                        throw new ApiException(400, "Máy đang chạy (vừa có shot cách đây " + ago + " giây) – dừng máy trước khi ghi thay khuôn.");
                    if (!force)
                        throw new ApiException(409, "RUNNING_GUARD:Máy vừa có shot cách đây " + ago + " giây (có thể vẫn đang chạy). Xác nhận nếu chắc chắn đã dừng thay khuôn.");
                }
            }

            string machineCode, moldName;
            CheckMoldChange(SqlTx.None, machine, mold, t, out machineCode, out moldName);       // kiểm nhanh để báo lỗi sớm (trước khi lưu ảnh); kiểm lại dưới khóa bên dưới
            var plan = MoldShotApi.PlanChange(c, machine, mold, t);          // số đếm + ảnh bộ đếm khuôn (kiểm tra trước khi ghi)
            int id;
            string user = c.Session.UserName, note = c.S("note", "");
            try
            {
                // 03/12/2026 (D3.1/D3.2): khóa theo máy + theo khuôn, kiểm khuôn rảnh + ghi MoldChange + MoldCounter trong 1 giao dịch (lỗi → tự ROLLBACK, không còn xóa bù thủ công)
                id = Sql.Tx(tx =>
                {
                    tx.AppLock("mold:machine:" + machine, 10000, MoldBusyMsg);
                    if (mold.HasValue) tx.AppLock("mold:" + mold.Value, 10000, MoldBusyMsg);
                    string mc, mn;
                    CheckMoldChange(tx, machine, mold, t, out mc, out mn);
                    int nid = sm
                        ? Convert.ToInt32(tx.Scalar(
                            "INSERT dbo.MoldChange (MachineId, MoldId, StartTime, Note, CreatedBy, ChangeType, Technician, BackdateReason) " +
                            "VALUES (@m, @k, @t, @n, @u, @ct, @tech, @br); SELECT CAST(SCOPE_IDENTITY() AS int);",
                            "@m", machine, "@k", (object)mold, "@t", t, "@n", note, "@u", user,
                            "@ct", changeType, "@tech", tech, "@br", backReason == "" ? (object)DBNull.Value : backReason))
                        : Convert.ToInt32(tx.Scalar(
                            "INSERT dbo.MoldChange (MachineId, MoldId, StartTime, Note, CreatedBy) VALUES (@m, @k, @t, @n, @u); SELECT CAST(SCOPE_IDENTITY() AS int);",
                            "@m", machine, "@k", (object)mold, "@t", t, "@n", note, "@u", user));
                    MoldShotApi.Commit(tx, plan, nid, user);
                    return nid;
                });
            }
            catch { MoldShotApi.Discard(plan); throw; }
            // Tự động gán lý do dừng KHUONKH / KHUON theo 6 quy tắc chặt chẽ (chỉ khi Lắp khuôn)
            string autoReasonMsg = null;
            bool autoApplied = false;
            if (!unmount && SysSettings.Bool("smedAutoAssignReason"))
                autoApplied = AutoAssignMoldChangeReason(id, machine, t, changeType, moldName, user, sm, out autoReasonMsg);
            string counts = "";
            foreach (var p in plan.Items)
                counts += " · " + (p.Kind == "Mount" ? "đếm lắp " : "đếm tháo ") + (p.Value.HasValue ? p.Value.Value.ToString("N0", Vi) : "–") + (p.Status == "Pending" ? " (lệch " + p.Deviation + ")" : "");
            c.Audit(unmount ? "Tháo khuôn" : "Thay khuôn", "máy " + machineCode + (unmount ? " tháo khuôn" : " ← khuôn " + moldName + " [" + (changeType == "UNPLANNED" ? "Đột xuất" : "Theo KH") + "]") +
                    (tech != user ? " · KTV " + tech : "") + " từ " + Dt(t) + counts + (backReason != "" ? " · lùi giờ: " + backReason : ""));
            AnalysisApi.RecalcAfterMoldChange(machine, t);        // 03/12/2026 (D3.3): lùi giờ / đổi khuôn → xếp tính lại OEE + Shot theo giờ (nền)
            int pend = plan.Items.FindAll(p => p.Status == "Pending").Count;
            return Json.Obj("ok", true, "id", id, "pending", pend, "autoReason", autoApplied, "autoReasonMsg", autoReasonMsg);
        }

        /// <summary>
        /// Tự động gán lý do dừng KHUONKH (Theo KH) hoặc KHUON (Đột xuất) cho đoạn dừng khớp lần Lắp khuôn:
        /// - Chỉ chọn lần dừng gần nhất đang mở tại t hoặc kết thúc trong [t - smedAutoReasonMaxBackMin, t + 15p].
        /// - TUYỆT ĐỐI KHÔNG ghi đè lý do đã có (chỉ cập nhật ReasonCode IS NULL hoặc DUNGNGAN do hệ thống tự động gán).
        /// - Khóa an toàn: nếu tổng thời lượng chưa gán > smedAutoReasonMaxDurMin (4 giờ) thì bỏ qua (tránh nuốt dừng chờ KHONGKH).
        /// - Đánh dấu [MC#id] trong Note + UpdatedBy '(tự gán thay khuôn)' để hoàn tác chính xác nếu xóa MoldChange.
        /// </summary>
        static bool AutoAssignMoldChangeReason(int changeId, int machine, DateTime t, string changeType, string moldName, string user, bool smInstalled, out string msg)
        {
            msg = null;
            try
            {
                string reason = changeType == "UNPLANNED" ? "KHUON" : "KHUONKH";
                if (Sql.Scalar("SELECT 1 FROM dbo.StopReason WHERE Code = @r", "@r", reason) == null) return false;
                int minM, runSec; DtCfg(out minM, out runSec);
                int incOff = DtIncludeOffline() ? 1 : 0;
                int maxBack = Math.Max(10, SysSettings.Int("smedAutoReasonMaxBackMin"));
                int maxDurSec = Math.Max(1800, SysSettings.Int("smedAutoReasonMaxDurMin") * 60);
                DateTime winFrom = t.AddMinutes(-(maxBack + Math.Max(240, maxDurSec / 60)));
                DateTime winTo = t.AddMinutes(15);

                // Tìm lần dừng gần nhất chứa t hoặc kết thúc trong [t - maxBack, t + 15p]
                var grp = Sql.Query(DtGroupSql +
                    " SELECT TOP (1) a.StartTime, a.EndTime, a.StopSec, a.Ids FROM a " +
                    "WHERE a.StartTime <= @wt AND a.EndTime >= @wb ORDER BY CASE WHEN @t BETWEEN a.StartTime AND a.EndTime THEN 0 ELSE 1 END, a.EndTime DESC",
                    "@f", winFrom, "@t", t, "@m", machine, "@run", runSec, "@incOff", incOff, "@wt", winTo, "@wb", t.AddMinutes(-maxBack));
                if (grp.Rows.Count == 0) return false;
                string rawIds = Convert.ToString(grp.Rows[0]["Ids"]);
                if (string.IsNullOrEmpty(rawIds)) return false;

                // Chỉ lấy các sự kiện CHƯA có lý do (hoặc DUNGNGAN tự động) và tính đúng tổng thời lượng phần chưa gán
                var elig = Sql.Query(
                    "WITH x AS (SELECT e.Id, e.StartTime, e.ReasonCode, e.UpdatedBy, " +
                    "  ISNULL((SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n WHERE n.MachineId = e.MachineId AND n.StartTime > e.StartTime ORDER BY n.StartTime), SYSDATETIME()) AS EndTime " +
                    "  FROM dbo.StatusEvent e WHERE e.MachineId = @m AND e.Status IN (0, 2, 3) AND e.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))) " +
                    "SELECT Id, DATEDIFF(second, StartTime, CASE WHEN EndTime > SYSDATETIME() THEN SYSDATETIME() ELSE EndTime END) AS Sec " +
                    "FROM x WHERE ReasonCode IS NULL OR (ReasonCode = 'DUNGNGAN' AND ISNULL(UpdatedBy, N'') LIKE N'%tự động%')",
                    "@m", machine, "@ids", rawIds);
                if (elig.Rows.Count == 0) return false;

                var ids = new List<long>(elig.Rows.Count);
                long totalSec = 0;
                foreach (DataRow r in elig.Rows)
                {
                    ids.Add(Convert.ToInt64(r[0]));
                    long s = r[1] is DBNull ? 0 : Convert.ToInt64(r[1]);
                    if (s > 0) totalSec += s;
                }
                if (totalSec < 30) return false;
                if (totalSec > maxDurSec)
                {
                    msg = "Lần dừng dài hơn " + (maxDurSec / 60) + " phút – hệ thống không tự gán " + reason + ", vui lòng tách/gán ở Lý do dừng.";
                    return false;
                }

                string who = user + " (tự gán thay khuôn)";
                if (who.Length > 50) who = who.Substring(0, 50);
                string noteVal = "[MC#" + changeId + "] Thay khuôn: " + (moldName ?? "");
                if (noteVal.Length > 200) noteVal = noteVal.Substring(0, 200);
                string rl2Json = changeType == "UNPLANNED" ? "[\"Thay khuôn đột xuất\"]" : "[\"Lắp / tháo khuôn\"]";
                bool hasDetail = AgentApi.HasDetailCols();
                string csv = string.Join(",", ids);

                Sql.Tx(tx =>
                {
                    DowntimeLog.WriteTx(tx, csv, reason, noteVal, who, "auto", false, rl2Json, null);
                    for (int i = 0; i < ids.Count; i += 1000)
                    {
                        string part = string.Join(",", ids.GetRange(i, Math.Min(1000, ids.Count - i)));
                        if (hasDetail)
                            tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, ReasonL2Json = @rl2, UpdatedBy = @u " +
                                    "WHERE Status IN (0, 2, 3) AND (ReasonCode IS NULL OR (ReasonCode = 'DUNGNGAN' AND ISNULL(UpdatedBy, N'') LIKE N'%tự động%')) " +
                                    "AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                    "@r", reason, "@n", noteVal, "@rl2", rl2Json, "@u", who, "@ids", part);
                        else
                            tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, UpdatedBy = @u " +
                                    "WHERE Status IN (0, 2, 3) AND (ReasonCode IS NULL OR (ReasonCode = 'DUNGNGAN' AND ISNULL(UpdatedBy, N'') LIKE N'%tự động%')) " +
                                    "AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                    "@r", reason, "@n", noteVal, "@u", who, "@ids", part);
                    }
                    if (smInstalled)
                        tx.Exec("UPDATE dbo.MoldChange SET AutoReasonApplied = 1 WHERE Id = @id", "@id", changeId);
                });
                msg = "Đã tự động gán lý do dừng " + reason + " (" + Math.Round(totalSec / 60.0, 1).ToString("0.#", Vi) + " phút).";
                return true;
            }
            catch (Exception ex)
            {
                Program.Log("Tự gán lý do thay khuôn #" + changeId + " lỗi: " + ex.Message);
                return false;
            }
        }

        /// <summary>Xóa 1 lần lắp/tháo: lần lắp trước đó trên máy sẽ kéo dài tới lần kế tiếp – không được làm khuôn đó trùng với máy khác.</summary>
        static object DeleteMoldChange(Ctx c)
        {
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");        // 03/12/2026: không ép (int) từ long
            var d0 = Sql.Query("SELECT MachineId FROM dbo.MoldChange WHERE Id = @id", "@id", id);
            if (d0.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
            int machine = Convert.ToInt32(d0.Rows[0][0]);
            DateTime t = DateTime.MinValue; string code = "";
            Sql.Tx(tx =>
            {
                tx.AppLock("mold:machine:" + machine, 10000, MoldBusyMsg);
                var d = tx.Query("SELECT i.MachineId, i.StartTime, m.Code FROM dbo.MoldChange i JOIN dbo.Machine m ON m.MachineId = i.MachineId WHERE i.Id = @id", "@id", id);
                if (d.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
                t = (DateTime)d.Rows[0][1]; code = Convert.ToString(d.Rows[0][2]);
                var prev = tx.Query("SELECT TOP (1) i.MoldId, i.StartTime, " + MoldNameSql + " FROM dbo.MoldChange i LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                                     "WHERE i.MachineId = @m AND i.Id <> @id AND (i.StartTime < @t OR (i.StartTime = @t AND i.Id < @id)) ORDER BY i.StartTime DESC, i.Id DESC",
                                     "@m", machine, "@id", id, "@t", t);
                object nx = tx.Scalar("SELECT TOP (1) StartTime FROM dbo.MoldChange WHERE MachineId = @m AND Id <> @id AND StartTime > @t ORDER BY StartTime", "@m", machine, "@id", id, "@t", t);
                if (prev.Rows.Count > 0 && !(prev.Rows[0][0] is DBNull))
                {
                    int pm = Convert.ToInt32(prev.Rows[0][0]);
                    tx.AppLock("mold:" + pm, 10000, MoldBusyMsg);
                    CheckMoldFree(tx, pm, machine, t, nx == null || nx is DBNull ? (DateTime?)null : (DateTime)nx,
                                  Convert.ToString(prev.Rows[0][2]), code,
                                  "Không xóa được: nếu xóa, khuôn lắp trên máy " + code + " từ " + Dt(prev.Rows[0][1]) + " sẽ được tính là vẫn lắp tiếp. ");
                }
                MoldShotApi.OnChangeDeleted(tx, id);
                // Hoàn tác sạch lý do dừng đã tự gán riêng cho lần thay khuôn này (theo dấu [MC#id])
                if (SmedInstalled())
                {
                    bool hasDet = AgentApi.HasDetailCols();
                    string tag = "[[]MC#" + id + "]%"; // "[[]" = chu '[' trong LIKE
                    if (hasDet)
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, ReasonL2Json = NULL, UpdatedBy = NULL " +
                                "WHERE MachineId = @m AND UpdatedBy LIKE N'%(tự gán thay khuôn)%' AND Note LIKE @tag", "@m", machine, "@tag", tag);
                    else
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, UpdatedBy = NULL " +
                                "WHERE MachineId = @m AND UpdatedBy LIKE N'%(tự gán thay khuôn)%' AND Note LIKE @tag", "@m", machine, "@tag", tag);
                }
                tx.Exec("DELETE FROM dbo.MoldChange WHERE Id = @id", "@id", id);
            });
            c.Audit("Xóa thay khuôn", "máy " + code + " lúc " + Dt(t) + " (#" + id + ")");
            AnalysisApi.RecalcAfterMoldChange(machine, t);        // 03/12/2026 (D3.3)
            return null;
        }

        static readonly CultureInfo Vi = new CultureInfo("vi-VN");

        static object DeleteById(Ctx c, string table, string action)
        {
            long id;
            if (!long.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");
            int n = Sql.Exec("DELETE FROM dbo." + table + " WHERE Id = @id", "@id", id);       // tên bảng là hằng trong mã, không lấy từ người dùng
            if (n == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
            c.Audit(action, table + " #" + id);
            return null;
        }

        // ================================================================== danh mục
        class Col { public string Name, Type, Label, Hint; public string[] Options, Old; public bool Required;
            /// <summary>Danh sách chọn lấy từ DB lúc dùng (vd. mẫu cấu hình máy) – thay Options cố định.</summary>
            public Func<string[]> OptFn;
            public string[] Opts { get { return OptFn != null ? OptFn() : Options; } }
            public Col From(Func<string[]> f) { OptFn = f; return this; }
            /// <summary>Ghi chú cách nhập (chỉ hiện ở file mẫu Excel + gợi ý trong ô nhập, KHÔNG ghi vào tên cột trên web – 25/11/2026); Old = tên cột cũ (file Excel cũ vẫn nhập được).</summary>
            public Col H(string hint, params string[] old) { Hint = hint; Old = old; return this; } }
        class Table { public string Name, Title, Key; public bool Identity; public Col[] Cols; public string OrderBy; public string[] Unique; public bool Audit; }

        static Col C(string name, string type, string label, bool required = false, params string[] options)
        {
            return new Col { Name = name, Type = type, Label = label, Required = required, Options = options };
        }

        /// <summary>Danh sách bảng và cột được phép sửa – tên bảng/cột trong câu SQL chỉ lấy từ đây.</summary>
        static readonly Dictionary<string, Table> Tables = new Dictionary<string, Table>(StringComparer.OrdinalIgnoreCase)
        {
            { "machine", new Table { Name = "Machine", Title = "Máy", Key = "MachineId", Identity = true, OrderBy = "SortOrder, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã máy", true), C("Name", "text", "Tên"), C("Brand", "text", "Hãng", true), C("Model", "text", "Model"), C("Area", "text", "Khu vực"),
                C("IpAddress", "text", "Địa chỉ IP"), C("Enabled", "bool", "Bật thu thập"), C("SortOrder", "int", "Thứ tự", true),
                // giao thức, chu kỳ đọc, tag… lấy theo mẫu; máy chỉ giữ đường kính trục vít riêng (SQL 37, gọn lại ở SQL 39 – 26/11/2026)
                C("TemplateCode", "select", "Mẫu cấu hình").H("mã mẫu ở tab Mẫu cấu hình máy (giao thức + tag), để trống = máy không đọc dữ liệu").From(TemplateCodes),
                C("ScrewDiameter", "num", "Đường kính trục vít").H("mm, vd. 32 – máy FANUC, để trống = theo mẫu (36)"),
                C("ClampTon", "int", "Lực kẹp (T)").H("Tấn, vd. 100 / 180 / 250 – dùng tính định mức SMED theo cỡ máy") } } },
            { "machinetemplate", new Table { Name = "MachineTemplate", Title = "Mẫu cấu hình máy", Key = "Code", Identity = false, OrderBy = "Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã mẫu", true).H("chữ / số không dấu, vd. ROBOSHOT-S2000I"), C("Name", "text", "Tên", true), C("Protocol", "select", "Giao thức", true, "Focas", "SumitomoIII", "Euromap63", "ModbusIO"),
                C("ConfigJson", "json", "Cấu hình", true).H("JSON: Port, PollIntervalMs (chu kỳ đọc, mặc định 1000 ms), danh sách Tags… – bấm Bảng tag để sửa dạng bảng"),
                C("Note", "text", "Ghi chú") } } },
            { "mold", new Table { Name = "Mold", Title = "Khuôn", Audit = true, Key = "MoldId", Identity = true, OrderBy = "Model, Item, MoldNo, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Model", "text", "Model", true), C("Item", "text", "Item", true), C("MoldNo", "text", "Số # khuôn", true),
                C("Code", "text", "Mã khuôn").H("để trống = tự tạo Model-Item#Số", "Mã khuôn (trống = tự tạo Model-Item#Số)"), C("ProductName", "text", "Khách hàng").H("tên khách hàng, vd. SAMKWANG", "Sản phẩm", "Customer"), C("Cavity", "int", "Số cavity", true),
                C("StdCycleSec", "num", "Chu kỳ chuẩn", true).H("giây / shot", "Chu kỳ chuẩn (s)"), C("Active", "bool", "Đang dùng"),
                C("NoCounter", "bool", "Không có bộ đếm shot").H("1 = khuôn không gắn bộ đếm, 0 = có"), C("MaintIntervalShots", "int", "Chu kỳ PM").H("số shot, để trống = theo Cài đặt hệ thống (mặc định 50 000)", "Chu kỳ PM (shot, trống = mặc định)"),
                C("AssetCode", "text", "Mã tài sản").H("số trên tem QR của khuôn, để trống = dùng mã khuôn", "Mã tài sản (tem QR trên khuôn, trống = chưa có)"),
                // SQL 54–55 (30/11/2026): thuộc tính cần thiết theo tem/tag khuôn
                C("MadeDate", "text", "Ngày chế tạo (Y/M)").H("năm/tháng trên tem, vd. 2026/11"),
                C("WeightKg", "num", "Trọng lượng (kg)").H("số kg trên tem, vd. 936.0"),
                C("SizeMm", "text", "Kích thước (mm)").H("vd. 400.0 x 550.0 x 575.2"),
                C("PartCode", "text", "Code No.").H("mã linh kiện trên tem, vd. GH61-22733A016") } } },
            { "shift", new Table { Name = "Shift", Title = "Ca", Key = "ShiftId", Identity = true, OrderBy = "StartTime", Unique = new[] { "Name" }, Cols = new[] {
                C("Name", "text", "Tên ca", true), C("StartTime", "time", "Bắt đầu", true).H("giờ:phút, vd. 08:00"), C("EndTime", "time", "Kết thúc", true).H("giờ:phút, vd. 20:00"), C("Active", "bool", "Đang dùng") } } },
            { "shiftbreak", new Table { Name = "ShiftBreak", Title = "Giờ nghỉ", Key = "Id", Identity = true, OrderBy = "ShiftId, StartTime", Unique = new[] { "ShiftId", "StartTime" }, Cols = new[] {
                C("ShiftId", "int", "Mã ca", true).H("số ID của ca – xem cột ID ở tab Ca", "Mã ca (ShiftId)"), C("Name", "text", "Tên"), C("StartTime", "time", "Bắt đầu", true), C("EndTime", "time", "Kết thúc", true) } } },
            // SQL 53 (29/11/2026): lịch ngoại lệ ngày nghỉ / đi làm Chủ nhật, nghỉ Lễ
            { "workcalendar", new Table { Name = "WorkCalendar", Title = "Lịch sản xuất", Key = "Id", Identity = true, OrderBy = "WorkDate DESC, ShiftId", Unique = new[] { "WorkDate", "ShiftId" }, Cols = new[] {
                C("WorkDate", "date", "Ngày", true).H("dd/MM/yyyy hoặc yyyy-MM-dd, vd. 2026-12-06"),
                C("ShiftId", "int", "Mã ca").H("để trống = cả ngày; hoặc ID ca ở tab Ca (vd. 1 = Ca ngày, 2 = Ca đêm)"),
                C("IsWorking", "bool", "Có KHSX").H("1 = có KHSX (đi làm, vd. Chủ nhật tăng ca), 0 = nghỉ xưởng (vd. ngày Lễ)"),
                C("Note", "text", "Ghi chú").H("vd. Tăng ca Chủ nhật / Nghỉ Lễ 30/4") } } },
            // SQL 87 (08/12/2026): tổ / kíp, nhân viên và lịch chuyển ca
            { "crew", new Table { Name = "Crew", Title = "Tổ / kíp", Key = "Code", Identity = false, OrderBy = "SortOrder, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã tổ", true).H("chữ/số không dấu ≤ 10 ký tự, vd. TOA"),
                C("Name", "text", "Tên tổ", true).H("vd. Tổ A"),
                C("SortOrder", "int", "Thứ tự", true),
                C("Active", "bool", "Đang dùng"),
                C("Note", "text", "Ghi chú") } } },
            { "employee", new Table { Name = "Employee", Title = "Nhân viên", Key = "EmpCode", Identity = false, OrderBy = "CrewCode, IsLeader DESC, EmpCode", Unique = new[] { "EmpCode" }, Cols = new[] {
                C("EmpCode", "text", "Mã NV", true).H("vd. PR12345"),
                C("FullName", "text", "Họ tên", true),
                C("CrewCode", "select", "Tổ").From(CrewCodes),
                C("IsLeader", "bool", "Trưởng ca"),
                C("UserName", "text", "Tài khoản MES").H("vd. nva.inj, để trống nếu chưa có"),
                C("Active", "bool", "Đang dùng"),
                C("Note", "text", "Ghi chú") } } },
            { "crewroster", new Table { Name = "CrewRoster", Title = "Lịch chuyển ca", Key = "Id", Identity = true, OrderBy = "FromDate DESC", Unique = new[] { "FromDate" }, Cols = new[] {
                C("FromDate", "date", "Từ ngày", true),
                C("DayCrew", "select", "Tổ ca ngày", true).From(CrewCodes),
                C("NightCrew", "select", "Tổ ca đêm", true).From(CrewCodes),
                C("Note", "text", "Ghi chú") } } },
            // Icon = tên icon Tabler (tabler.io/icons), chọn trong bảng icon trên web; Đang dùng bỏ tích = ẩn khỏi bảng chọn, lịch sử vẫn giữ (26/11/2026 – SQL 36)
            { "stopreason", new Table { Name = "StopReason", Title = "Lý do dừng", Key = "Code", Identity = false, OrderBy = "SortOrder, Category, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã", true).H("chữ / số không dấu, tối đa 10 ký tự, vd. MAYHONG"), C("Name", "text", "Tên lý do", true), C("Category", "text", "Nhóm"), C("Area", "select", "Khu vực", false, "Kỹ thuật", "Vận hành").H("khu vực hiện trên bảng chọn lý do dừng; lý do có kế hoạch luôn vào cụm Có kế hoạch"), C("Icon", "icon", "Icon").H("tên icon Tabler, vd. tool"),
                C("IsPlanned", "bool", "Có kế hoạch").H("1 = dừng có kế hoạch, không tính vào OEE", "Có kế hoạch (không tính vào OEE)"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            // SQL 80 (07/12/2026): danh mục lý do dừng cấp 2 (chi tiết hiện thành chip khi chọn lý do cấp 1)
            { "stopreasonl2", new Table { Name = "StopReasonL2", Title = "Lý do dừng cấp 2", Key = "Id", Identity = true, OrderBy = "ReasonCode, SortOrder, Name", Unique = new[] { "ReasonCode", "Name" }, Cols = new[] {
                C("ReasonCode", "select", "Lý do cấp 1", true).H("mã nhóm lý do dừng ở tab Lý do dừng, vd. MAYHONG, KHUON").From(StopReasonCodes),
                C("Name", "text", "Chi tiết cấp 2", true).H("tối đa 80 ký tự – hiện thành chip chọn khi nhập lý do dừng"),
                C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            { "defecttype", new Table { Name = "DefectType", Title = "Loại lỗi đúc", Key = "Code", Identity = false, OrderBy = "SortOrder, Name", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã", true), C("Name", "text", "Tên lỗi", true), C("Category", "text", "Nhóm"), C("Icon", "icon", "Icon").H("tên icon Tabler, vd. droplet"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            { "shotreason", new Table { Name = "ShotDiffReason", Title = "Lý do lệch số đếm", Key = "Code", Identity = false, OrderBy = "SortOrder, Name", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã", true).H("chữ / số không dấu, tối đa 20 ký tự"), C("Name", "text", "Tên lý do", true), C("Icon", "icon", "Icon").H("tên icon Tabler"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            { "dtnote", new Table { Name = "DowntimeNote", Title = "Ghi chú nhanh (dừng máy)", Key = "Id", Identity = true, OrderBy = "SortOrder, Text", Unique = new[] { "Text" }, Cols = new[] {
                C("Text", "text", "Ghi chú", true).H("hiện thành nút bấm khi gán lý do dừng"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            // SQL 42 (26/11/2026): trước nằm cứng trong app.js – thêm tag mới ở Mẫu cấu hình máy thì đặt tên tiếng Việt ở đây
            { "paramgroup", new Table { Name = "ParamGroup", Title = "Nhóm thông số", Key = "Name", Identity = false, OrderBy = "SortOrder, Name", Unique = new[] { "Name" }, Cols = new[] {
                C("Name", "text", "Tên nhóm", true).H("vd. Phun, Giữ áp, Nhiệt độ"), C("SortOrder", "int", "Thứ tự", true) } } },
            { "paramlabel", new Table { Name = "ParamLabel", Title = "Tên thông số", Key = "ParamName", Identity = false, OrderBy = "SortOrder, ParamName", Unique = new[] { "ParamName" }, Cols = new[] {
                C("ParamName", "text", "Tên tag", true).H("đúng tên tag trong Mẫu cấu hình máy, vd. InjSpeed1"), C("Label", "text", "Tên tiếng Việt", true),
                C("GroupName", "select", "Nhóm", true).H("nhóm ở tab Nhóm thông số").From(ParamGroups), C("SortOrder", "int", "Thứ tự", true) } } },
            { "rejectkind", new Table { Name = "RejectKind", Title = "Loại phế", Key = "Kind", Identity = false, OrderBy = "SortOrder, Kind", Unique = new[] { "Kind" }, Cols = new[] {
                C("Kind", "int", "Mã số", true).H("0 – 255, không đổi sau khi đã dùng"), C("Name", "text", "Tên loại", true).H("hiện thành nút khi nhập SP lỗi"),
                C("IsStartup", "bool", "Phế khởi động / chỉnh máy").H("1 = tách riêng cột Phế khởi động ở Phân tích, 0 = tính là Lỗi"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
        };

        static Table TableOf(Ctx c)
        {
            Table t;
            if (!Tables.TryGetValue(c.Route["table"], out t)) throw new ApiException(404, "Không có danh mục này.");
            return t;
        }

        static object CatalogGet(Ctx c)
        {
            var t = TableOf(c);
            if (t.Name == "WorkCalendar" && !WorkCalendar.Installed())
                throw new ApiException(400, "Chưa cài Database\\53_LichSanXuat_OeeChuNhat.sql.");
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            var activeCols = ActiveCols(t);
            var cols = activeCols.Select(x => (object)Json.Obj("name", x.Name, "type", x.Type, "label", x.Label, "hint", x.Hint, "aliases", x.Old, "required", x.Required, "options", x.Opts)).ToList();
            string list = string.Join(", ", new[] { t.Key }.Concat(activeCols.Where(x => x.Name != t.Key).Select(x => x.Name)));
            if (t.Name == "Mold" && HasMoldTagCols())
            {
                list += ", TagPhoto";
                cols.Add(Json.Obj("name", "TagPhoto", "type", "photo", "label", "Ảnh tag", "readonly", true));
            }
            if (HasAudit(t))                                               // cột chỉ đọc: người thêm, ngày thêm, người sửa + lần sửa gần nhất (28/11/2026)
            {
                list += ", CreatedBy, CreatedAt, UpdatedBy, UpdatedAt";
                cols.Add(Json.Obj("name", "CreatedBy", "type", "text", "label", "Người thêm", "readonly", true));
                cols.Add(Json.Obj("name", "CreatedAt", "type", "datetime", "label", "Ngày thêm", "readonly", true));
                cols.Add(Json.Obj("name", "UpdatedBy", "type", "text", "label", "Người sửa gần nhất", "readonly", true));
                cols.Add(Json.Obj("name", "UpdatedAt", "type", "datetime", "label", "Sửa gần nhất", "readonly", true));
            }
            else if (t.Name == "WorkCalendar" || t.Name == "CrewRoster")
            {
                list += ", UpdatedBy, UpdatedAt";
                cols.Add(Json.Obj("name", "UpdatedBy", "type", "text", "label", "Người sửa", "readonly", true));
                cols.Add(Json.Obj("name", "UpdatedAt", "type", "datetime", "label", "Cập nhật lúc", "readonly", true));
            }
            return Json.Obj("title", t.Title, "key", t.Key, "identity", t.Identity, "columns", cols, "unique", t.Unique,
                            "rows", Sql.Query("SELECT " + list + " FROM dbo." + t.Name + " ORDER BY " + t.OrderBy));
        }

        static bool? _moldAudit, _moldTagCols;
        static readonly HashSet<string> MoldTagColNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "MadeDate", "WeightKg", "SizeMm", "PartCode" };
        /// <summary>Đã cài 51_KhuonNguoiThemMaTaiSan.sql (Mold có CreatedBy / CreatedAt / UpdatedBy / UpdatedAt)? Nhớ kết quả "có"; chưa có thì hỏi lại.</summary>
        internal static bool HasMoldAudit()
        {
            if (_moldAudit == true) return true;
            try { _moldAudit = Sql.Scalar("SELECT COL_LENGTH(N'dbo.Mold', N'UpdatedAt')") is short; } catch { _moldAudit = false; }
            return _moldAudit == true;
        }
        /// <summary>Đã cài 54_KhuonTagOcr.sql (Mold có đủ 9 cột thuộc tính tag khuôn)? Nhớ kết quả "có"; chưa có thì hỏi lại.</summary>
        internal static bool HasMoldTagCols()
        {
            if (_moldTagCols == true) return true;
            try { _moldTagCols = Sql.Scalar("SELECT COL_LENGTH(N'dbo.Mold', N'TagPhoto')") is short; } catch { _moldTagCols = false; }
            return _moldTagCols == true;
        }
        static Col[] ActiveCols(Table t)
        {
            if (t.Name == "Mold" && !HasMoldTagCols()) return t.Cols.Where(c => !MoldTagColNames.Contains(c.Name)).ToArray();
            return t.Cols;
        }
        static bool HasAudit(Table t) { return t.Audit && HasMoldAudit(); }

        static object Convert1(Col col, object v)
        {
            string s = v == null ? "" : (v is bool ? ((bool)v ? "true" : "false") : Convert.ToString(v, CultureInfo.InvariantCulture)).Trim();
            if (col.Type == "bool") return s == "true" || s == "1";
            if (s == "")
            {
                if (col.Required) throw new ApiException(400, "Chưa nhập: " + col.Label);
                return null;
            }
            try
            {
                switch (col.Type)
                {
                    case "int": return (int)double.Parse(s, CultureInfo.InvariantCulture);
                    case "num": return double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);
                    case "time": return TimeSpan.Parse(s, CultureInfo.InvariantCulture);
                    case "date":
                        DateTime dt;
                        if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            return dt.Date;
                        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            return dt.Date;
                        throw new FormatException();
                    case "select":
                        if (!col.Opts.Contains(s)) throw new FormatException();
                        return s;
                    case "json":
                        MiniJson.Parse(s);              // kiểm tra cú pháp trước khi lưu
                        return s;
                    case "icon":                        // tên icon Tabler: chữ thường, số, gạch nối
                        s = s.ToLowerInvariant();
                        if (s.Length > 40 || !System.Text.RegularExpressions.Regex.IsMatch(s, "^[a-z0-9]+(-[a-z0-9]+)*$")) throw new FormatException();
                        return s;
                    default: return s;
                }
            }
            catch (ApiException) { throw; }
            catch (Exception ex) { throw new ApiException(400, col.Label + ": giá trị không hợp lệ" + (col.Type == "json" ? " – " + ex.Message : ".")); }
        }

        static string Friendly(SqlException ex)
        {
            switch (ex.Number)
            {
                case 547: return "Không thực hiện được vì dòng này đang được dữ liệu khác sử dụng (hoặc giá trị ngoài phạm vi cho phép). Muốn ẩn khỏi bảng chọn: sửa dòng, bỏ tích \"Đang dùng\".";
                case 2627: case 2601: return "Mã đã tồn tại – không được trùng.";
                default: return null;
            }
        }

        /// <summary>Tên nhóm thông số (danh sách chọn ở tab Tên thông số). DB chưa cài SQL 42 => rỗng.</summary>
        static string[] ParamGroups()
        {
            try { return Sql.Query("SELECT Name FROM dbo.ParamGroup ORDER BY SortOrder, Name").Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToArray(); }
            catch (SqlException) { return new string[0]; }
        }

        /// <summary>Mã các mẫu cấu hình máy (danh sách chọn ở tab Máy). DB chưa cài SQL 37 => rỗng.</summary>
        static string[] TemplateCodes()
        {
            try { return Sql.Query("SELECT Code FROM dbo.MachineTemplate ORDER BY Code").Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToArray(); }
            catch (SqlException) { return new string[0]; }
        }

        static bool? _crewInst, _crewShiftFnInst;
        static bool IsCrewTable(string name) { return name == "Crew" || name == "Employee" || name == "CrewRoster"; }
        static bool CrewInstalled()
        {
            if (_crewInst == true) return true;
            try { _crewInst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.Crew', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Employee', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.CrewRoster', N'U') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _crewInst = false; }
            return _crewInst == true;
        }
        /// <summary>Đã cài 88_ToTheoOnline.sql phần hàm dbo.fn_ShiftOfTime (kèm fn_CrewOfShift / Crew) chưa.</summary>
        internal static bool CrewShiftFnInstalled()
        {
            if (_crewShiftFnInst == true) return true;
            try { _crewShiftFnInst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.fn_ShiftOfTime') IS NOT NULL AND OBJECT_ID(N'dbo.fn_CrewOfShift') IS NOT NULL AND OBJECT_ID(N'dbo.Crew', N'U') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _crewShiftFnInst = false; }
            return _crewShiftFnInst == true;
        }
        internal static string CrewParam(Ctx c)
        {
            string v = c.Q("crew");
            return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        }
        static string[] CrewCodes()
        {
            try { return Sql.Query("SELECT Code FROM dbo.Crew WHERE Active = 1 ORDER BY SortOrder, Code").Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToArray(); }
            catch (SqlException) { return new string[0]; }
        }
        static object CrewCurrent(Ctx c)
        {
            DateTime shiftDate;
            int shiftId;
            WorkCalendar.ShiftOf(DateTime.Now, out shiftDate, out shiftId);
            string shiftName = shiftId > 0 ? Convert.ToString(Sql.Scalar("SELECT Name FROM dbo.Shift WHERE ShiftId = @s", "@s", shiftId) ?? "") : "";
            if (!CrewInstalled())
                return Json.Obj("shiftDate", shiftDate.ToString("yyyy-MM-dd"), "shiftId", shiftId, "shiftName", shiftName,
                    "crewCode", null, "crewName", null, "crewSource", null, "leader", null, "online", new object[0], "nextSwitch", null);

            bool hasOnlineTbl = CrewOnlineJob.Installed();
            string crewCode = null, crewName = null, crewSource = null;
            if (shiftId > 0)
            {
                string qCrew = hasOnlineTbl
                    ? "SELECT fn.CrewCode, c.Name AS CrewName, fn.CrewSource FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode"
                    : "SELECT fn.CrewCode, c.Name AS CrewName FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode";
                var dt = Sql.Query(qCrew, "@d", shiftDate, "@s", shiftId);
                if (dt.Rows.Count > 0)
                {
                    crewCode = dt.Rows[0]["CrewCode"] == DBNull.Value ? null : Convert.ToString(dt.Rows[0]["CrewCode"]);
                    crewName = dt.Rows[0]["CrewName"] == DBNull.Value ? null : Convert.ToString(dt.Rows[0]["CrewName"]);
                    if (hasOnlineTbl)
                        crewSource = dt.Rows[0]["CrewSource"] == DBNull.Value ? null : Convert.ToString(dt.Rows[0]["CrewSource"]);
                }
            }

            string leader = null;
            if (!string.IsNullOrEmpty(crewCode))
            {
                var dtL = Sql.Query("SELECT FullName FROM dbo.Employee WHERE Active = 1 AND IsLeader = 1 AND CrewCode = @c ORDER BY EmpCode", "@c", crewCode);
                if (dtL.Rows.Count > 0)
                {
                    var names = new List<string>();
                    foreach (DataRow r in dtL.Rows)
                    {
                        string nm = r["FullName"] == DBNull.Value ? "" : Convert.ToString(r["FullName"]).Trim();
                        if (nm.Length > 0) names.Add(nm);
                    }
                    if (names.Count > 0) leader = string.Join(" / ", names.ToArray());
                }
            }

            var onlineList = new List<object>();
            if (hasOnlineTbl)
            {
                int mins = SysSettings.Int("crewOnlineMinutes");
                if (mins <= 0) mins = 15;
                var nowMap = CrewOnlineJob.CountOnlineByCrew(DateTime.Now.AddMinutes(-mins));
                var statMap = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
                if (shiftId > 0)
                {
                    var dtS = Sql.Query("SELECT CrewCode, PeakUsers, Samples FROM dbo.ShiftCrewOnline WHERE ShiftDate = @d AND ShiftId = @s",
                        "@d", shiftDate.Date, "@s", shiftId);
                    foreach (DataRow r in dtS.Rows)
                    {
                        string cc = Convert.ToString(r["CrewCode"]);
                        int pk = r["PeakUsers"] == DBNull.Value ? 0 : Convert.ToInt32(r["PeakUsers"]);
                        int sp = r["Samples"] == DBNull.Value ? 0 : Convert.ToInt32(r["Samples"]);
                        statMap[cc] = new[] { pk, sp };
                    }
                }
                var dtC = Sql.Query("SELECT Code, Name FROM dbo.Crew WHERE Active = 1 ORDER BY SortOrder, Code");
                foreach (DataRow r in dtC.Rows)
                {
                    string cc = Convert.ToString(r["Code"]);
                    string cn = r["Name"] == DBNull.Value ? cc : Convert.ToString(r["Name"]);
                    int nowCnt = nowMap.ContainsKey(cc) ? nowMap[cc] : 0;
                    int[] st = statMap.ContainsKey(cc) ? statMap[cc] : null;
                    onlineList.Add(Json.Obj("crewCode", cc, "crewName", cn, "now", nowCnt,
                        "peak", st != null ? st[0] : 0, "samples", st != null ? st[1] : 0));
                }
            }

            string nextSwitch = null;
            object nextFuture = Sql.Scalar("SELECT TOP (1) FromDate FROM dbo.CrewRoster WHERE FromDate > @d ORDER BY FromDate ASC", "@d", shiftDate);
            if (nextFuture is DateTime)
            {
                nextSwitch = ((DateTime)nextFuture).ToString("yyyy-MM-dd");
            }
            else
            {
                object lastFromObj = Sql.Scalar("SELECT TOP (1) FromDate FROM dbo.CrewRoster WHERE FromDate <= @d ORDER BY FromDate DESC", "@d", shiftDate);
                int n = SysSettings.Int("crewRotateDays");
                if (lastFromObj is DateTime && n > 0)
                {
                    DateTime lastFrom = ((DateTime)lastFromObj).Date;
                    int flips = (int)(shiftDate.Date - lastFrom).TotalDays / n;
                    nextSwitch = lastFrom.AddDays(n * (flips + 1)).ToString("yyyy-MM-dd");
                }
            }

            return Json.Obj("shiftDate", shiftDate.ToString("yyyy-MM-dd"), "shiftId", shiftId, "shiftName", shiftName,
                "crewCode", crewCode, "crewName", crewName, "crewSource", crewSource, "leader", leader,
                "online", onlineList.ToArray(), "nextSwitch", nextSwitch);
        }

        /// <summary>Kiểm tra Tags trong cấu hình: tên không trống / không trùng, địa chỉ PMC không trùng (cùng vùng, địa chỉ, bit).</summary>
        static void CheckTags(string json)
        {
            var cfg = MiniJson.Parse(json) as Dictionary<string, object>;
            if (cfg == null) throw new ApiException(400, "Cấu hình phải là một đối tượng JSON { … }.");
            object to; if (!cfg.TryGetValue("Tags", out to) || to == null) return;
            var tags = to as List<object>;
            if (tags == null) throw new ApiException(400, "Tags phải là danh sách [ … ].");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var addr = new Dictionary<string, string>();
            var errs = new List<string>();
            for (int i = 0; i < tags.Count; i++)
            {
                var t = tags[i] as Dictionary<string, object>;
                if (t == null) { errs.Add("tag thứ " + (i + 1) + " không hợp lệ"); continue; }
                Func<string, string> s = k => { object o; return t.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture).Trim() : ""; };
                string name = s("Name");
                if (name == "") { errs.Add("tag thứ " + (i + 1) + " chưa có tên"); continue; }
                if (!names.Add(name)) errs.Add("trùng tên " + name);
                if (s("Code") != "")                                   // Sumitomo: ánh xạ theo mã cột (C300, T300…)
                {
                    string k = "mã " + s("Code").ToUpperInvariant();
                    string other; if (addr.TryGetValue(k, out other)) errs.Add(name + " trùng " + k + " với " + other); else addr[k] = name;
                }
                else if (s("Address") != "" && (s("Source") == "" || s("Source").Equals("Pmc", StringComparison.OrdinalIgnoreCase)))
                {
                    string k = (s("Area") == "" ? "D" : s("Area").ToUpperInvariant()) + s("Address") + (s("Bit") == "" || s("Bit") == "-1" ? "" : "." + s("Bit"));
                    string other; if (addr.TryGetValue(k, out other)) errs.Add(name + " trùng địa chỉ " + k + " với " + other); else addr[k] = name;
                }
            }
            if (errs.Count > 0) throw new ApiException(400, "Tags: " + string.Join("; ", errs.Take(6)) + (errs.Count > 6 ? " … (" + errs.Count + " lỗi)" : "") + ".");
        }

        // ================================================================== kiểm tra logic danh mục
        /// <summary>Kiểm tra logic từng danh mục (sau khi đã đổi kiểu). key = null khi thêm mới.</summary>
        static void Validate(Table t, Dictionary<string, object> v, string key)
        {
            int? id = string.IsNullOrEmpty(key) || !t.Identity ? (int?)null : Ctx.ParseInt(key, t.Key);
            Func<string, object> g = n => { object o; return v.TryGetValue(n, out o) ? o : null; };
            switch (t.Name)
            {
                case "Machine":
                {
                    string ip = Convert.ToString(g("IpAddress") ?? "").Trim(), tc = Convert.ToString(g("TemplateCode") ?? "");
                    bool en = g("Enabled") is bool && (bool)g("Enabled");
                    string proto = tc == "" ? "" : Convert.ToString(Sql.Scalar("SELECT Protocol FROM dbo.MachineTemplate WHERE Code = @c", "@c", tc) ?? "");
                    if (en && tc == "") throw new ApiException(400, "Chọn Mẫu cấu hình trước khi bật thu thập (máy không có mẫu = không đọc dữ liệu).");
                    if (ip != "")
                    {
                        System.Net.IPAddress a;
                        var p = ip.Split('.');
                        if (p.Length != 4 || !System.Net.IPAddress.TryParse(ip, out a)) throw new ApiException(400, "Địa chỉ IP không hợp lệ: " + ip + " (dạng 192.168.10.11).");
                    }
                    if (en && (proto == "Focas" || proto == "ModbusIO" || proto == "SumitomoIII") && ip == "") throw new ApiException(400, "Mẫu " + tc + " dùng giao thức " + proto + " – máy phải có địa chỉ IP trước khi bật thu thập.");
                    if (en && ip != "")
                    {
                        object o = Sql.Scalar("SELECT TOP (1) Code FROM dbo.Machine WHERE Enabled = 1 AND LTRIM(RTRIM(IpAddress)) = @ip AND (@id IS NULL OR MachineId <> @id)", "@ip", ip, "@id", (object)id);
                        if (o != null && !(o is DBNull)) throw new ApiException(409, "IP " + ip + " đang dùng cho máy " + o + " (đang bật thu thập) – 2 máy không thể cùng 1 IP.");
                    }
                    if (id.HasValue && !en)
                    { /* tắt thu thập: cho phép, khuôn vẫn giữ trạng thái lắp */ }
                    object sd = g("ScrewDiameter");
                    if (sd != null && (Convert.ToDouble(sd) < 10 || Convert.ToDouble(sd) > 200)) throw new ApiException(400, "Đường kính trục vít phải từ 10 đến 200 mm.");
                    break;
                }
                case "MachineTemplate":
                {
                    string code = Convert.ToString(g("Code") ?? "").Trim();
                    if (code != "" && !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_.-]{1,30}$")) throw new ApiException(400, "Mã mẫu chỉ gồm chữ / số không dấu, gạch nối, tối đa 30 ký tự.");
                    var cfg = MiniJson.Parse(Convert.ToString(g("ConfigJson"))) as Dictionary<string, object>;
                    if (cfg == null) throw new ApiException(400, "Cấu hình phải là một đối tượng JSON { … }.");
                    if (cfg.ContainsKey("ScrewDiameter")) throw new ApiException(400, "Không ghi ScrewDiameter trong mẫu – nhập ở cột Đường kính trục vít của từng máy.");
                    CheckTags(Convert.ToString(g("ConfigJson")));
                    break;
                }
                case "Mold":
                {
                    bool active = g("Active") is bool && (bool)g("Active");
                    if (id.HasValue && !active)
                    {
                        object o = Sql.Scalar("SELECT TOP (1) m.Code FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                                              "WHERE i.MoldId = @k AND i.EndTime IS NULL AND i.StartTime <= SYSDATETIME()", "@k", id.Value);
                        if (o != null && !(o is DBNull)) throw new ApiException(409, "Khuôn đang lắp trên máy " + o + " – ghi \"Tháo khuôn\" (trang Thay khuôn) trước khi ngừng sử dụng.");
                    }
                    break;
                }
                case "Shift":
                {
                    TimeSpan st = (TimeSpan)g("StartTime"), en = (TimeSpan)g("EndTime");
                    if (st == en) throw new ApiException(400, "Giờ bắt đầu và kết thúc ca không được trùng nhau.");
                    bool[] me = Mask(st, en);
                    bool active = g("Active") is bool && (bool)g("Active");
                    if (active)
                        foreach (DataRow r in Sql.Query("SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE Active = 1 AND (@id IS NULL OR ShiftId <> @id)", "@id", (object)id).Rows)
                            if (Overlap(me, Mask((TimeSpan)r[1], (TimeSpan)r[2])))
                                throw new ApiException(409, "Trùng giờ với " + r[0] + " (" + Hm((TimeSpan)r[1]) + "–" + Hm((TimeSpan)r[2]) + "). Các ca đang dùng không được chồng giờ nhau.");
                    if (id.HasValue)
                        foreach (DataRow r in Sql.Query("SELECT ISNULL(Name, N'Giờ nghỉ'), StartTime, EndTime FROM dbo.ShiftBreak WHERE ShiftId = @id", "@id", id.Value).Rows)
                            if (!Inside(Mask((TimeSpan)r[1], (TimeSpan)r[2]), me))
                                throw new ApiException(409, r[0] + " (" + Hm((TimeSpan)r[1]) + "–" + Hm((TimeSpan)r[2]) + ") sẽ nằm ngoài giờ ca mới – sửa giờ nghỉ trước.");
                    break;
                }
                case "ShiftBreak":
                {
                    int sid = Convert.ToInt32(g("ShiftId"));
                    TimeSpan st = (TimeSpan)g("StartTime"), en = (TimeSpan)g("EndTime");
                    if (st == en) throw new ApiException(400, "Giờ bắt đầu và kết thúc giờ nghỉ không được trùng nhau.");
                    var s = Sql.Query("SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @s", "@s", sid);
                    if (s.Rows.Count == 0) throw new ApiException(400, "Không có ca với mã " + sid + " (xem cột ID ở tab Ca).");
                    bool[] mb = Mask(st, en);
                    if (!Inside(mb, Mask((TimeSpan)s.Rows[0][1], (TimeSpan)s.Rows[0][2])))
                        throw new ApiException(400, "Giờ nghỉ phải nằm trong giờ của " + s.Rows[0][0] + " (" + Hm((TimeSpan)s.Rows[0][1]) + "–" + Hm((TimeSpan)s.Rows[0][2]) + ").");
                    foreach (DataRow r in Sql.Query("SELECT ISNULL(Name, N'giờ nghỉ khác'), StartTime, EndTime FROM dbo.ShiftBreak WHERE ShiftId = @s AND (@id IS NULL OR Id <> @id)", "@s", sid, "@id", (object)id).Rows)
                        if (Overlap(mb, Mask((TimeSpan)r[1], (TimeSpan)r[2])))
                            throw new ApiException(409, "Trùng với " + r[0] + " (" + Hm((TimeSpan)r[1]) + "–" + Hm((TimeSpan)r[2]) + ") của cùng ca.");
                    break;
                }
                case "WorkCalendar":
                {
                    DateTime wd = ((DateTime)g("WorkDate")).Date;
                    if (wd.Year < 2020 || wd.Year > 2100) throw new ApiException(400, "Ngày phải trong khoảng 2020 – 2100.");
                    object so = g("ShiftId");
                    int? sid = so == null ? (int?)null : Convert.ToInt32(so);
                    if (sid.HasValue && Sql.Scalar("SELECT 1 FROM dbo.Shift WHERE ShiftId = @s", "@s", sid.Value) == null)
                        throw new ApiException(400, "Không có ca với mã " + sid.Value + " (xem cột ID ở tab Ca, hoặc để trống = cả ngày).");
                    object dup = Sql.Scalar(
                        "SELECT TOP (1) Id FROM dbo.WorkCalendar WHERE WorkDate = @d AND ((@s IS NULL AND ShiftId IS NULL) OR ShiftId = @s) AND (@id IS NULL OR Id <> @id)",
                        "@d", wd, "@s", (object)sid, "@id", (object)id);
                    if (dup != null && !(dup is DBNull))
                        throw new DupException("Đã có lịch cho ngày " + wd.ToString("dd/MM/yyyy") + (sid.HasValue ? " ca " + sid.Value : " (cả ngày)") + ".");
                    break;
                }
                case "Crew":
                {
                    string code = Convert.ToString(g("Code") ?? "").Trim();
                    if (code != "" && !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_.-]{1,10}$"))
                        throw new ApiException(400, "Mã tổ chỉ gồm chữ / số không dấu, tối đa 10 ký tự.");
                    break;
                }
                case "Employee":
                {
                    string emp = Convert.ToString(g("EmpCode") ?? "").Trim();
                    if (emp.Length > 20) throw new ApiException(400, "Mã NV tối đa 20 ký tự.");
                    string un = Convert.ToString(g("UserName") ?? "").Trim();
                    if (un != "")
                    {
                        string k = key ?? emp;
                        object dup = Sql.Scalar("SELECT TOP (1) EmpCode FROM dbo.Employee WHERE UserName = @u AND EmpCode <> @k", "@u", un, "@k", k);
                        if (dup != null && !(dup is DBNull))
                            throw new ApiException(409, "Tài khoản MES " + un + " đã gán cho nhân viên " + dup + ".");
                    }
                    break;
                }
                case "CrewRoster":
                {
                    DateTime fd = ((DateTime)g("FromDate")).Date;
                    if (fd.Year < 2020 || fd.Year > 2100) throw new ApiException(400, "Từ ngày phải trong khoảng 2020 – 2100.");
                    string dc = Convert.ToString(g("DayCrew") ?? "").Trim();
                    string nc = Convert.ToString(g("NightCrew") ?? "").Trim();
                    if (dc == nc) throw new ApiException(400, "Tổ ca ngày và Tổ ca đêm phải khác nhau.");
                    object dup = Sql.Scalar("SELECT TOP (1) Id FROM dbo.CrewRoster WHERE FromDate = @d AND (@id IS NULL OR Id <> @id)", "@d", fd, "@id", (object)id);
                    if (dup != null && !(dup is DBNull))
                        throw new DupException("Đã có lịch chuyển ca từ ngày " + fd.ToString("dd/MM/yyyy") + ".");
                    break;
                }
            }
        }
        static string Hm(TimeSpan t) { return t.Hours.ToString("00") + ":" + t.Minutes.ToString("00"); }
        /// <summary>Các phút trong ngày [st, en) thuộc khoảng (qua nửa đêm nếu en &lt;= st).</summary>
        static bool[] Mask(TimeSpan st, TimeSpan en)
        {
            var m = new bool[1440];
            int a = (int)st.TotalMinutes % 1440, b = (int)en.TotalMinutes % 1440;
            for (int i = a; i != b; i = (i + 1) % 1440) m[i] = true;
            return m;
        }
        static bool Overlap(bool[] x, bool[] y) { for (int i = 0; i < 1440; i++) if (x[i] && y[i]) return true; return false; }
        static bool Inside(bool[] x, bool[] y) { for (int i = 0; i < 1440; i++) if (x[i] && !y[i]) return false; return true; }

        /// <summary>
        /// Khuôn quản lý theo Model + Item + Số #: cùng Model + Item = cùng mặt hàng, số # phân biệt khuôn.
        /// Mã khuôn để trống thì tự tạo "Model-Item#Số"; không cho trùng bộ (Model, Item, Số #).
        /// </summary>
        static void PrepareMold(Dictionary<string, object> vals, string key)
        {
            Func<string, string> get = n => { object v; return vals.TryGetValue(n, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : ""; };
            string model = get("Model"), item = get("Item"), no = get("MoldNo").TrimStart('#').Trim();
            vals["MoldNo"] = no;
            if (model == "" || item == "" || no == "") return;                 // Convert1 báo thiếu
            if (get("Code") == "") vals["Code"] = model + "-" + item + "#" + no;
            if (get("Code").Length > 100) throw new ApiException(400, "Mã khuôn tối đa 100 ký tự.");
            {                                                                  // mã tài sản (tem QR): viết HOA, không trùng khuôn khác; để trống = dùng mã khuôn (28/11/2026)
                string asset = get("AssetCode") == "" ? get("Code").ToUpperInvariant() : QrApi.NormalizeAsset(get("AssetCode"));
                vals["AssetCode"] = asset;
                if (asset != "")
                {
                    object used = Sql.Scalar("SELECT TOP (1) Code FROM dbo.Mold WHERE AssetCode = @a AND (@k IS NULL OR MoldId <> @k)",
                                             "@a", asset, "@k", string.IsNullOrEmpty(key) ? null : (object)Ctx.ParseInt(key, "MoldId"));
                    if (used != null && !(used is DBNull)) throw new ApiException(409, "Mã tài sản " + asset + " đã gán cho khuôn " + used + ".");
                }
            }
            string nm = System.Text.RegularExpressions.Regex.Replace(model.ToUpperInvariant(), @"[\s_\-]+", "");
            string ni = System.Text.RegularExpressions.Regex.Replace(item.ToUpperInvariant(), @"[\s_\-]+", "");
            object dup = Sql.Scalar(
                "SELECT TOP (1) Code FROM dbo.Mold " +
                "WHERE REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Model,N'')))),N'_',N''),N'-',N''),N' ',N'') = @a " +
                "  AND REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Item,N'')))),N'_',N''),N'-',N''),N' ',N'') = @b " +
                "  AND UPPER(LTRIM(RTRIM(REPLACE(ISNULL(MoldNo,N''),N'#',N'')))) = UPPER(@c) AND (@k IS NULL OR MoldId <> @k)",
                "@a", nm, "@b", ni, "@c", no, "@k", string.IsNullOrEmpty(key) ? null : (object)Ctx.ParseInt(key, "MoldId"));
            if (dup != null && !(dup is DBNull))
                throw new DupException("Đã có khuôn " + model + " / " + item + " #" + no + " (mã " + dup + ").");
        }

        class DupException : ApiException { public DupException(string m) : base(409, m) { } }

        /// <summary>
        /// Thêm nhiều dòng (từ file Excel/CSV hoặc dán từ Excel). Chỉ THÊM MỚI:
        /// dòng trùng mã với dòng đã có (hoặc trùng dòng trước đó trong file) bị bỏ qua – không thêm, không sửa.
        /// Mỗi dòng xử lý riêng; dòng lỗi không làm hỏng các dòng khác.
        /// </summary>
        static object CatalogImport(Ctx c)
        {
            var t = TableOf(c);
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            object rowsObj;
            var rows = c.Body.TryGetValue("rows", out rowsObj) ? rowsObj as List<object> : null;
            if (rows == null || rows.Count == 0) throw new ApiException(400, "Không có dòng dữ liệu nào.");
            if (rows.Count > 2000) throw new ApiException(400, "Tối đa 2.000 dòng mỗi lần.");
            var cols = ActiveCols(t).Where(x => !(t.Identity && x.Name == t.Key)).ToList();
            var added = new List<object>(); var skipped = new List<object>(); var errors = new List<object>();
            for (int i = 0; i < rows.Count; i++)
            {
                var src = rows[i] as Dictionary<string, object>;
                int line = i + 1;
                object lineObj; if (src != null && src.TryGetValue("__line", out lineObj)) int.TryParse(Convert.ToString(lineObj), out line);
                string label = "";
                try
                {
                    if (src == null) throw new ApiException(400, "Dòng không hợp lệ.");
                    label = string.Join(" / ", (t.Unique ?? new[] { cols[0].Name }).Select(u => { object o; return src.TryGetValue(u, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }));
                    if (t.Name == "Mold" && label.Trim() == "") { object mo, it, no; src.TryGetValue("Model", out mo); src.TryGetValue("Item", out it); src.TryGetValue("MoldNo", out no); label = mo + " / " + it + " #" + no; }
                    var vals = new Dictionary<string, object>(src, StringComparer.OrdinalIgnoreCase);
                    if (t.Name == "Mold") PrepareMold(vals, null);
                    var args = new List<object>(); var conv = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (var col in cols)
                    {
                        object v; vals.TryGetValue(col.Name, out v);
                        object cv = Convert1(col, v);
                        conv[col.Name] = cv; args.Add("@" + col.Name); args.Add(cv);
                    }
                    label = string.Join(" / ", (t.Unique ?? new[] { cols[0].Name }).Select(u => Convert.ToString(conv.ContainsKey(u) ? conv[u] : "", CultureInfo.InvariantCulture)));
                    bool dupFound = false;
                    if (t.Unique != null && t.Unique.All(u => conv.ContainsKey(u) && conv[u] != null))
                    {
                        var ua = new List<object>();
                        for (int k = 0; k < t.Unique.Length; k++) { ua.Add("@u" + k); ua.Add(conv[t.Unique[k]]); }
                        object n = Sql.Scalar("SELECT COUNT(*) FROM dbo." + t.Name + " WHERE " +
                                              string.Join(" AND ", t.Unique.Select((u, k) => u + " = @u" + k)), ua.ToArray());
                        if (Convert.ToInt32(n) > 0) throw new DupException("Đã có " + label + " – bỏ qua.");
                    }
                    if (!dupFound) Validate(t, conv, null);
                    try
                    {
                        bool aud = HasAudit(t);
                        bool updOnly = !aud && (t.Name == "WorkCalendar" || t.Name == "CrewRoster");
                        if (aud || updOnly) { args.Add("@__who"); args.Add(c.Session.UserName); }
                        Sql.Exec("INSERT dbo." + t.Name + " (" + string.Join(", ", cols.Select(x => x.Name)) + (aud ? ", CreatedBy, CreatedAt" : updOnly ? ", UpdatedBy, UpdatedAt" : "") + ") VALUES (" + string.Join(", ", cols.Select(x => "@" + x.Name)) + (aud || updOnly ? ", @__who, SYSDATETIME()" : "") + ")", args.ToArray());
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Number == 2627 || ex.Number == 2601) throw new DupException("Trùng mã đã có – bỏ qua.");
                        string f = Friendly(ex);
                        throw new ApiException(400, f ?? ex.Message);
                    }
                    added.Add(Json.Obj("line", line, "label", label));
                }
                catch (DupException ex) { skipped.Add(Json.Obj("line", line, "label", label, "message", ex.Message)); }
                catch (ApiException ex) { errors.Add(Json.Obj("line", line, "label", label, "message", ex.Message)); }
                catch (Exception ex) { errors.Add(Json.Obj("line", line, "label", label, "message", ex.Message)); }
            }
            if (added.Count > 0 && (t.Name == "WorkCalendar" || t.Name == "Shift" || t.Name == "ShiftBreak"))
            {
                WorkCalendar.Invalidate();
                if (t.Name == "WorkCalendar")
                    AnalysisApi.RecalcOee(DateTime.Today.AddDays(-(SysSettings.Int("holidayRecalcDays") - 1)), DateTime.Today);
            }
            c.Audit("Nhập danh mục từ file", t.Title + ": thêm " + added.Count + ", bỏ qua trùng " + skipped.Count + ", lỗi " + errors.Count);
            return Json.Obj("added", added, "skipped", skipped, "errors", errors);
        }

        static object CatalogSave(Ctx c)
        {
            var t = TableOf(c);
            if (t.Name == "WorkCalendar" && !WorkCalendar.Installed())
                throw new ApiException(400, "Chưa cài Database\\53_LichSanXuat_OeeChuNhat.sql.");
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            object valsObj;
            var vals = c.Body.TryGetValue("values", out valsObj) ? valsObj as Dictionary<string, object> : null;
            if (vals == null) throw new ApiException(400, "Thiếu dữ liệu.");
            string key = c.S("key");                   // null/"" = thêm mới
            bool isNew = string.IsNullOrEmpty(key);
            if (!isNew) Access.RequireEdit("catalog", c, "Tài khoản chỉ có quyền Nhập mới, không được sửa mục đã có trong Danh mục.");

            if (t.Name == "Mold") PrepareMold(vals, key);
            var cols = ActiveCols(t).Where(x => t.Identity || isNew || x.Name != t.Key).ToList();     // không đổi mã của dòng đã có
            var args = new List<object>(); var conv = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var col in cols)
            {
                object v; vals.TryGetValue(col.Name, out v);
                object cv = Convert1(col, v);
                conv[col.Name] = cv; args.Add("@" + col.Name); args.Add(cv);
            }
            Validate(t, conv, isNew ? null : key);
            bool? oldStopPlanned = null;
            DateTime? oldWorkDate = null;
            object oldCav = null, oldStd = null;
            if (!isNew && t.Name == "Mold")       // 03/12/2026 (D3.3): đổi Cavity / StdCycleSec → tính lại OEE + Shot theo giờ (nền)
            {
                var om = Sql.Query("SELECT Cavity, StdCycleSec FROM dbo.Mold WHERE MoldId = @k", "@k", Ctx.ParseInt(key, "MoldId"));
                if (om.Rows.Count == 1) { oldCav = om.Rows[0][0]; oldStd = om.Rows[0][1]; }
            }
            if (!isNew && t.Name == "StopReason")
            {
                object op = Sql.Scalar("SELECT IsPlanned FROM dbo.StopReason WHERE Code = @k", "@k", key);
                if (op != null && !(op is DBNull)) oldStopPlanned = Convert.ToBoolean(op);
            }
            if (!isNew && t.Name == "WorkCalendar")
            {
                object ow = Sql.Scalar("SELECT WorkDate FROM dbo.WorkCalendar WHERE Id = @k", "@k", Ctx.ParseInt(key, "Id"));
                if (ow is DateTime) oldWorkDate = ((DateTime)ow).Date;
            }
            try
            {
                bool aud = HasAudit(t);
                bool updOnly = !aud && (t.Name == "WorkCalendar" || t.Name == "CrewRoster");
                if (aud || updOnly) { args.Add("@__who"); args.Add(c.Session.UserName); }
                if (isNew)
                    Sql.Exec("INSERT dbo." + t.Name + " (" + string.Join(", ", cols.Select(x => x.Name)) + (aud ? ", CreatedBy, CreatedAt" : updOnly ? ", UpdatedBy, UpdatedAt" : "") + ") VALUES (" + string.Join(", ", cols.Select(x => "@" + x.Name)) + (aud || updOnly ? ", @__who, SYSDATETIME()" : "") + ")", args.ToArray());
                else
                {
                    args.Add("@__key"); args.Add(t.Identity ? (object)Ctx.ParseInt(key, t.Key) : key);
                    int n = Sql.Exec("UPDATE dbo." + t.Name + " SET " + string.Join(", ", cols.Select(x => x.Name + " = @" + x.Name)) + (aud || updOnly ? ", UpdatedBy = @__who, UpdatedAt = SYSDATETIME()" : "") + " WHERE " + t.Key + " = @__key", args.ToArray());
                    if (n == 0) throw new ApiException(404, "Không tìm thấy dòng cần sửa.");
                }
            }
            catch (SqlException ex)
            {
                string f = Friendly(ex);
                if (f != null) throw new ApiException(409, f);
                throw;
            }
            if (oldCav != null)
            {
                decimal nc = conv.ContainsKey("Cavity") && conv["Cavity"] != null && !(conv["Cavity"] is DBNull) ? Convert.ToDecimal(conv["Cavity"]) : -1m;
                decimal ns = conv.ContainsKey("StdCycleSec") && conv["StdCycleSec"] != null && !(conv["StdCycleSec"] is DBNull) ? Convert.ToDecimal(conv["StdCycleSec"]) : -1m;
                if ((nc >= 0 && nc != Convert.ToDecimal(oldCav)) || (ns >= 0 && ns != Convert.ToDecimal(oldStd))) AnalysisApi.RecalcAfterMoldSpec(Ctx.ParseInt(key, "MoldId"));
            }
            if (oldStopPlanned.HasValue && conv.ContainsKey("IsPlanned") && conv["IsPlanned"] is bool && (bool)conv["IsPlanned"] != oldStopPlanned.Value)
            {
                var sp = Sql.Query(
                    "SELECT MIN(e.StartTime) AS MinStart, MAX(ISNULL(nx.StartTime, SYSDATETIME())) AS MaxEnd " +
                    "FROM dbo.StatusEvent e " +
                    "OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n " +
                    "  WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)) " +
                    "  ORDER BY n.StartTime, n.Id) nx " +
                    "WHERE e.ReasonCode = @k AND e.StartTime >= DATEADD(day, -93, SYSDATETIME())", "@k", key);
                if (sp.Rows.Count == 1 && sp.Rows[0]["MinStart"] is DateTime)
                    AnalysisApi.RecalcOee(((DateTime)sp.Rows[0]["MinStart"]).AddDays(-1), sp.Rows[0]["MaxEnd"] is DateTime ? (DateTime)sp.Rows[0]["MaxEnd"] : DateTime.Now);
            }
            if (t.Name == "Shift" || t.Name == "ShiftBreak") WorkCalendar.Invalidate();
            if (t.Name == "WorkCalendar")
            {
                WorkCalendar.Invalidate();
                DateTime nd = ((DateTime)conv["WorkDate"]).Date;
                DateTime f = oldWorkDate.HasValue && oldWorkDate.Value < nd ? oldWorkDate.Value : nd;
                DateTime e = oldWorkDate.HasValue && oldWorkDate.Value > nd ? oldWorkDate.Value : nd;
                if (f <= DateTime.Today) AnalysisApi.RecalcOee(f.AddDays(-1), e.AddDays(1));
            }
            object label; vals.TryGetValue(t.Cols[0].Name, out label);
            c.Audit("Sửa danh mục", t.Title + (isNew ? " + " : " ~ ") + Convert.ToString(label));
            return null;
        }

        static object CatalogDelete(Ctx c)
        {
            var t = TableOf(c);
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            string key = c.Route["key"];
            DateTime? delWorkDate = null;
            if (t.Name == "WorkCalendar")
            {
                object ow = Sql.Scalar("SELECT WorkDate FROM dbo.WorkCalendar WHERE Id = @k", "@k", Ctx.ParseInt(key, "Id"));
                if (ow is DateTime) delWorkDate = ((DateTime)ow).Date;
            }
            try
            {
                int n = Sql.Exec("DELETE FROM dbo." + t.Name + " WHERE " + t.Key + " = @k", "@k", t.Identity ? (object)Ctx.ParseInt(key, t.Key) : key);
                if (n == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
            }
            catch (SqlException ex)
            {
                string f = Friendly(ex);
                if (f != null) throw new ApiException(409, f + (t.Name == "Machine" ? " Muốn ngừng một máy, hãy bỏ dấu 'Bật thu thập'." : ""));
                throw;
            }
            if (t.Name == "Shift" || t.Name == "ShiftBreak") WorkCalendar.Invalidate();
            if (t.Name == "WorkCalendar")
            {
                WorkCalendar.Invalidate();
                if (delWorkDate.HasValue && delWorkDate.Value <= DateTime.Today)
                    AnalysisApi.RecalcOee(delWorkDate.Value.AddDays(-1), delWorkDate.Value.AddDays(1));
            }
            c.Audit("Sửa danh mục", t.Title + " − " + key);
            return null;
        }

        // ================================================================== người dùng
        static object SaveUser(Ctx c)
        {
            Role role;
            if (!Enum.TryParse(c.Need("role"), true, out role)) throw new ApiException(400, "Vai trò không hợp lệ.");
            string pass = c.S("password", ""), full = c.S("fullName", "");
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
                Sql.Exec("UPDATE dbo.AppUser SET VpnAccess = @v WHERE UserName = @u", "@v", vpn, "@u", user);
                c.Audit("Tạo người dùng", user + " (" + role + ")" + (vpn ? ", cho dùng VPN" : ""));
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
            int n = Sql.Exec("UPDATE dbo.AppUser SET UserName = @u, FullName = @f, Role = @r, Active = @a, VpnAccess = @v WHERE UserId = @id",
                "@u", newUser, "@f", full, "@r", role.ToString(), "@a", active, "@v", vpn, "@id", id);
            if (n == 0) throw new ApiException(404, "Không tìm thấy người dùng.");
            if (pass != "") Passwords.Set(id, pass, true);
            if (renamed) Access.RenameOrRemoveUser(oldUser, newUser);
            bool roleChanged = !string.Equals(oldRole, role.ToString(), StringComparison.OrdinalIgnoreCase);
            if (id == c.Session.UserId)
            {
                c.Session.UserName = newUser;
                c.Session.FullName = full;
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
