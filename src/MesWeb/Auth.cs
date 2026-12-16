using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Vai trò, quyền tăng dần: Viewer &lt; Office &lt; Supervisor &lt; Engineer &lt; Admin.</summary>
    public enum Role { Viewer = 0, Office = 1, Supervisor = 2, Engineer = 3, Admin = 4 }

    internal class Session
    {
        public string Token, UserName, FullName, Client;
        public string Dept = "";
        public int UserId;
        public Role Role;
        public DateTime Expires, Checked, LastSeen;
        /// <summary>Mật khẩu do quản trị đặt: phải đổi trước khi dùng các chức năng khác.</summary>
        public bool MustChange;
        /// <summary>Tài khoản được tick "Cho dùng VPN" (SQL 43): được đăng nhập từ ngoài mạng công ty.</summary>
        public bool Vpn;
    }

    /// <summary>Phân biệt máy trong mạng công ty (LAN) và từ ngoài (VPN Tailscale 100.x / 4G...) – 27/11/2026.</summary>
    internal static class NetZone
    {
        static string _cfgText; static System.Collections.Generic.List<uint[]> _extra = new System.Collections.Generic.List<uint[]>();

        static bool V4(string ip, out uint v)
        {
            v = 0; System.Net.IPAddress a;
            if (!System.Net.IPAddress.TryParse(ip, out a)) return false;
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            var b = a.GetAddressBytes(); if (b.Length != 4) return false;
            v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; return true;
        }
        static bool In(uint v, uint net, int bits) { uint m = bits == 0 ? 0 : 0xFFFFFFFFu << (32 - bits); return (v & m) == (net & m); }

        /// <summary>true = từ trong mạng công ty (192.168/16, 10/8, 172.16/12, 127/8, 169.254/16, IPv6 nội bộ + dải thêm trong Cài đặt).</summary>
        public static bool IsLan(string ip)
        {
            System.Net.IPAddress a;
            if (!System.Net.IPAddress.TryParse(ip ?? "", out a)) return false;
            if (System.Net.IPAddress.IsLoopback(a)) return true;
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                var b6 = a.GetAddressBytes(); return a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || (b6[0] & 0xFE) == 0xFC;   // fe80::, fec0::, fc00::/7
            }
            uint v; if (!V4(a.ToString(), out v)) return false;
            if (In(v, 0xC0A80000, 16) || In(v, 0x0A000000, 8) || In(v, 0xAC100000, 12) || In(v, 0x7F000000, 8) || In(v, 0xA9FE0000, 16)) return true;
            string cfg = SysSettings.Text("lanExtra") ?? "";
            if (cfg != _cfgText)
            {
                var l = new System.Collections.Generic.List<uint[]>();
                foreach (var part in cfg.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var q = part.Split('/'); uint n; int bits = 32;
                    if (V4(q[0], out n) && (q.Length == 1 || (int.TryParse(q[1], out bits) && bits >= 0 && bits <= 32))) l.Add(new[] { n, (uint)bits });
                }
                _extra = l; _cfgText = cfg;
            }
            foreach (var e in _extra) if (In(v, e[0], (int)e[1])) return true;
            return false;
        }

        /// <summary>Từ ngoài mạng công ty mà tài khoản không được dùng VPN → chặn (nếu Quản trị bật giới hạn).</summary>
        public static bool Blocked(string ip, bool vpnFlag) { return SysSettings.Bool("vpnRestrict") && !vpnFlag && !IsLan(ip); }
        /// <summary>Từ ngoài mạng công ty dùng HTTP thường (không mã hóa) → chặn nếu Quản trị bật chỉ cho HTTPS.</summary>
        public static bool PlainOutside(string ip, bool https) { return !https && SysSettings.Bool("loginHttpsOutside") && !IsLan(ip); }
    }

    /// <summary>Phiên đăng nhập giữ trong bộ nhớ của dịch vụ (khởi động lại dịch vụ = mọi người đăng nhập lại).</summary>
    internal static class Sessions
    {
        static readonly ConcurrentDictionary<string, Session> All = new ConcurrentDictionary<string, Session>();
        /// <summary>Giờ không thao tác thì phải đăng nhập lại – Cài đặt hệ thống "sessionHours" (26/11/2026). Gán (từ config cũ) bị bỏ qua.</summary>
        public static int Hours { get { return SysSettings.Int("sessionHours"); } set { } }

        /// <summary>Mức tương thích cho giao diện cũ (Admin = 3, Engineer = 2, Supervisor = 1, Office/Viewer = 0) để không lệch các chỗ kiểm level &gt;= 3.</summary>
        public static int LevelOf(Role r)
        {
            switch (r)
            {
                case Role.Admin: return 3;
                case Role.Engineer: return 2;
                case Role.Supervisor: return 1;
                default: return 0;
            }
        }

        public static Session Create(int userId, string userName, string fullName, Role role, string client)
        {
            var b = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            var s = new Session
            {
                Token = BitConverter.ToString(b).Replace("-", ""), UserId = userId, UserName = userName, FullName = fullName,
                Role = role, Client = client, Expires = DateTime.Now.AddHours(Hours), Checked = DateTime.Now, LastSeen = DateTime.Now
            };
            All[s.Token] = s;
            foreach (var old in All.Values.Where(x => x.Expires < DateTime.Now).ToList()) { Session o; All.TryRemove(old.Token, out o); }
            return s;
        }

        /// <summary>Lấy phiên còn hạn; mỗi phút kiểm tra lại trong database xem tài khoản còn hoạt động và vai trò hiện tại.</summary>
        public static Session Get(string token)
        {
            Session s;
            if (string.IsNullOrEmpty(token) || !All.TryGetValue(token, out s)) return null;
            if (s.Expires < DateTime.Now) { Remove(token); return null; }
            if ((DateTime.Now - s.Checked).TotalSeconds > 60)
            {
                bool hasDept = CheckSheetApi.EquipInstalled();
                var t = Sql.Query("SELECT UserName, FullName, Role, Active, VpnAccess" + (hasDept ? ", Dept" : "") + " FROM dbo.AppUser WHERE UserId = @id", "@id", s.UserId);
                if (t.Rows.Count != 1 || !Convert.ToBoolean(t.Rows[0]["Active"])) { Remove(token); return null; }
                s.UserName = Convert.ToString(t.Rows[0]["UserName"]);
                s.FullName = Convert.ToString(t.Rows[0]["FullName"]);
                s.Vpn = Convert.ToBoolean(t.Rows[0]["VpnAccess"]);
                if (hasDept) s.Dept = (Convert.ToString(t.Rows[0]["Dept"]) ?? "").Trim();
                Role r;
                if (Enum.TryParse(Convert.ToString(t.Rows[0]["Role"]), true, out r)) s.Role = r;
                s.Checked = DateTime.Now;
            }
            DateTime now = DateTime.Now;
            s.Expires = now.AddHours(Hours);                 // gia hạn khi còn dùng
            s.LastSeen = now;
            return s;
        }

        public static int[] OnlineUserIds(DateTime since)
        {
            DateTime now = DateTime.Now;
            var ids = new HashSet<int>();
            foreach (var s in All.Values)
            {
                if (s != null && s.Expires >= now && s.LastSeen >= since && s.UserId > 0)
                    ids.Add(s.UserId);
            }
            return ids.ToArray();
        }

        public static void Remove(string token) { Session s; if (token != null) All.TryRemove(token, out s); }

        public static void RemoveUser(int userId, string keepToken = null)
        {
            foreach (var s in All.Values.Where(x => x.UserId == userId && x.Token != keepToken).ToList()) Remove(s.Token);
        }
    }

    /// <summary>
    /// "Ghi nhớ đăng nhập" (21/11/2026): mã ngẫu nhiên 32 byte trong cookie HttpOnly mes_rem của thiết bị, bảng dbo.LoginToken
    /// chỉ giữ SHA-256 của mã (SQL 25). Phiên trong bộ nhớ mất (khởi động lại dịch vụ, quá 12 giờ không dùng) thì dùng mã này
    /// tạo phiên mới – người dùng không phải nhập lại mật khẩu. Hết hạn sau Days ngày không dùng.
    /// Chưa chạy SQL 25 (bảng chưa có) thì mọi hàm lặng lẽ bỏ qua: đăng nhập vẫn như cũ, chỉ không ghi nhớ.
    /// </summary>
    internal static class RememberTokens
    {
        /// <summary>Số ngày ghi nhớ – Cài đặt hệ thống "rememberDays" (0 = tắt ghi nhớ).</summary>
        public static int Days { get { return SysSettings.Int("rememberDays"); } }
        static DateTime _lastErrLog = DateTime.MinValue;

        static byte[] HashOf(string token)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(token));
        }

        static void LogErr(string what, Exception ex)
        {
            if (DateTime.Now - _lastErrLog < TimeSpan.FromMinutes(10)) return;
            _lastErrLog = DateTime.Now;
            Program.Log("Ghi nhớ đăng nhập: lỗi " + what + " – " + ex.Message + " (đã chạy Database\\25_GhiNhoDangNhap.sql chưa?)");
        }

        /// <summary>Tạo mã ghi nhớ cho thiết bị; null nếu không tạo được.</summary>
        public static string Create(int userId, string client, string userAgent)
        {
            if (Days <= 0) return null;   // Quản trị tắt ghi nhớ đăng nhập
            var b = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            string token = BitConverter.ToString(b).Replace("-", "");
            try
            {
                Sql.Exec("DELETE dbo.LoginToken WHERE ExpiresAt < SYSDATETIME();" +
                         "INSERT dbo.LoginToken (TokenHash, UserId, Client, UserAgent, ExpiresAt) VALUES (@h, @u, @c, @a, DATEADD(day, @d, SYSDATETIME()))",
                         "@h", HashOf(token), "@u", userId, "@c", Cut(client, 100), "@a", Cut(userAgent, 300), "@d", Days);
                return token;
            }
            catch (Exception ex) { LogErr("tạo mã", ex); return null; }
        }

        class RecentRestore { public Session Session; public string Client; public DateTime At; }
        static readonly object _restoreLock = new object();
        static readonly Dictionary<string, object> _hashLocks = new Dictionary<string, object>();
        static readonly Dictionary<string, RecentRestore> _recent = new Dictionary<string, RecentRestore>();

        static object LockForHash(string h)
        {
            lock (_restoreLock)
            {
                object lk;
                if (!_hashLocks.TryGetValue(h, out lk))
                {
                    if (_hashLocks.Count > 256) _hashLocks.Clear();
                    lk = new object();
                    _hashLocks[h] = lk;
                }
                return lk;
            }
        }

        /// <summary>
        /// Mã còn hạn + tài khoản còn hoạt động → phiên mới; ngược lại null (mã sai/hết hạn bị xóa).
        /// 26/11/2026: mỗi lần dùng cấp mã mới (newToken, sống Days ngày); yêu cầu song song trong 2 phút không nhận mã mới (newToken = null)
        /// để không ghi đè mã vừa cấp. Mã cũ còn tối đa 1 ngày (27/11/2026 – phòng phản hồi mang mã mới bị mất).
        /// 04/12/2026 (B2): khóa theo TokenHash + tái dùng phiên vừa tạo trong 5 s để nhiều request song song sau restart không tạo 6–8 phiên RAM & Audit trùng.
        /// </summary>
        public static Session Restore(string token, string client, string userAgent, out string newToken)
        {
            newToken = null;
            string remKey = "rem|" + client;
            if (LoginThrottle.Check(remKey) > 0) return null;   // IP đoán token remember quá ngưỡng → bỏ qua cookie, không ném lỗi
            if (string.IsNullOrEmpty(token)) return null;
            if (token.Length != 64) { LoginThrottle.Hit(remKey, 20); return null; }   // 20 lần/cửa sổ: chống dò cookie remember khi mở ra Internet
            var h = HashOf(token);
            string hk = Convert.ToBase64String(h);
            lock (LockForHash(hk))
            {
                DateTime now = DateTime.Now;
                lock (_restoreLock)
                {
                    RecentRestore prev;
                    if (_recent.TryGetValue(hk, out prev) && (now - prev.At).TotalSeconds < 5 && prev.Client == client
                        && Sessions.Get(prev.Session.Token) != null)
                        return prev.Session;
                }
                try
                {
                    bool hasDept = CheckSheetApi.EquipInstalled();
                    var t = Sql.Query("SELECT u.UserId, u.UserName, u.FullName, u.Role, u.MustChangePassword, u.VpnAccess" + (hasDept ? ", u.Dept" : "") + " FROM dbo.LoginToken k " +
                                      "JOIN dbo.AppUser u ON u.UserId = k.UserId WHERE k.TokenHash = @h AND k.ExpiresAt > SYSDATETIME() AND u.Active = 1", "@h", h);
                    if (t.Rows.Count != 1) { LoginThrottle.Hit(remKey, 20); Remove(token); return null; }
                    var r = t.Rows[0];
                    Role role;
                    if (!Enum.TryParse(Convert.ToString(r["Role"]), true, out role)) return null;
                    var s = Sessions.Create(Convert.ToInt32(r["UserId"]), Convert.ToString(r["UserName"]), Convert.ToString(r["FullName"]), role, client);
                    s.MustChange = Convert.ToBoolean(r["MustChangePassword"]);
                    s.Vpn = Convert.ToBoolean(r["VpnAccess"]);
                    if (hasDept) s.Dept = (Convert.ToString(r["Dept"]) ?? "").Trim();
                    if (NetZone.Blocked(client, s.Vpn)) { Sessions.Remove(s.Token); return null; }      // ngoài mạng công ty mà không được dùng VPN
                    // 27/11/2026: chỉ 1 yêu cầu trong 2 phút được đổi mã (yêu cầu song song thấy 0 dòng → không đổi). Mã cũ còn dùng được tối đa 1 ngày
                    // kể từ lần đổi đầu (phản hồi mang mã mới có thể bị mất – tải lại trang, Wi-Fi yếu): sau 2 phút thiết bị vẫn gửi mã cũ thì cấp lại mã mới.
                    int mine = Sql.Exec("UPDATE dbo.LoginToken SET LastUsed = SYSDATETIME(), " +
                                        "ExpiresAt = CASE WHEN ExpiresAt > DATEADD(day, 1, SYSDATETIME()) THEN DATEADD(day, 1, SYSDATETIME()) ELSE ExpiresAt END " +
                                        "WHERE TokenHash = @h AND (LastUsed IS NULL OR LastUsed < DATEADD(minute, -2, SYSDATETIME()))", "@h", h);
                    if (mine == 1)
                    {
                        newToken = Create(s.UserId, client, userAgent);
                        if (newToken == null)   // không tạo được mã mới: giữ mã cũ như trước (gia hạn)
                            Sql.Exec("UPDATE dbo.LoginToken SET Client = @c, ExpiresAt = DATEADD(day, @d, SYSDATETIME()) WHERE TokenHash = @h",
                                     "@c", Cut(client, 100), "@d", Days, "@h", h);
                    }
                    Sql.Exec("UPDATE dbo.AppUser SET LastLogin = SYSDATETIME() WHERE UserId = @id", "@id", s.UserId);
                    Sql.Audit(s.UserName, client, "Đăng nhập", "tự động (ghi nhớ đăng nhập)");
                    lock (_restoreLock)
                    {
                        if (_recent.Count > 128)
                        {
                            var stale = new List<string>();
                            foreach (var kv in _recent) if ((now - kv.Value.At).TotalSeconds >= 10) stale.Add(kv.Key);
                            foreach (var k in stale) _recent.Remove(k);
                        }
                        _recent[hk] = new RecentRestore { Session = s, Client = client, At = now };
                    }
                    return s;
                }
                catch (Exception ex) { LogErr("tự đăng nhập", ex); return null; }
            }
        }

        public static void Remove(string token)
        {
            if (string.IsNullOrEmpty(token)) return;
            try { Sql.Exec("DELETE dbo.LoginToken WHERE TokenHash = @h", "@h", HashOf(token)); }
            catch (Exception ex) { LogErr("xóa mã", ex); }
        }

        /// <summary>Xóa mọi mã ghi nhớ của tài khoản, trừ mã keepToken (thiết bị đang dùng – khi tự đổi mật khẩu).</summary>
        public static void RemoveUser(int userId, string keepToken = null)
        {
            try
            {
                if (string.IsNullOrEmpty(keepToken)) Sql.Exec("DELETE dbo.LoginToken WHERE UserId = @u", "@u", userId);
                else Sql.Exec("DELETE dbo.LoginToken WHERE UserId = @u AND TokenHash <> @k", "@u", userId, "@k", HashOf(keepToken));
            }
            catch (Exception ex) { LogErr("xóa mã của tài khoản", ex); }
        }

        static object Cut(string s, int n) { return s == null ? (object)DBNull.Value : (s.Length > n ? s.Substring(0, n) : s); }
    }

    /// <summary>Chống dò mật khẩu: quá 5 lần thử (theo tên đăng nhập + địa chỉ máy) trong 15 phút thì khóa 5 phút.
    /// 24/11/2026: tính lần thử TRƯỚC khi kiểm mật khẩu (gửi song song nhiều yêu cầu cũng không vượt 5 lần), lần thử cũ quá 15 phút bỏ,
    /// dọn bớt mục cũ khi bảng lớn.</summary>
    internal static class LoginThrottle
    {
        class Entry { public int Tries; public DateTime Until, First; }
        static readonly ConcurrentDictionary<string, Entry> Map = new ConcurrentDictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Kiểm tra khóa có đang bị chặn không (không tăng đếm). Trả số giây còn lại (0 = được thử).</summary>
        public static int Check(string key)
        {
            Entry e;
            if (!Map.TryGetValue(key, out e)) return 0;
            var now = DateTime.Now;
            lock (e) { return e.Until > now ? (int)(e.Until - now).TotalSeconds + 1 : 0; }
        }

        /// <summary>Tăng đếm với ngưỡng maxTries (trả số giây bị khóa nếu vừa chạm ngưỡng, 0 = được thử).</summary>
        public static int Hit(string key, int maxTries)
        {
            var now = DateTime.Now;
            if (Map.Count > 2000)
                foreach (var kv in Map) if (kv.Value.Until < now && (now - kv.Value.First).TotalMinutes > 15) { Entry x; Map.TryRemove(kv.Key, out x); }
            var e = Map.GetOrAdd(key, k => new Entry { First = now });
            lock (e)
            {
                if (e.Until > now) return (int)(e.Until - now).TotalSeconds + 1;
                int win = SysSettings.Int("loginWindowMin"), lockMin = SysSettings.Int("loginLockMin");   // Cài đặt hệ thống
                if ((now - e.First).TotalMinutes > win) { e.Tries = 0; e.First = now; }
                if (++e.Tries > maxTries) { e.Until = now.AddMinutes(lockMin); e.Tries = 0; e.First = now; return lockMin * 60; }
                return 0;
            }
        }

        /// <summary>Gọi trước khi kiểm mật khẩu (ngưỡng factor × loginMaxFails). Trả số giây còn bị khóa (0 = được thử).</summary>
        public static int Begin(string key, int factor = 1)
        {
            return Hit(key, SysSettings.Int("loginMaxFails") * factor);
        }

        public static void Success(string key) { Entry e; Map.TryRemove(key, out e); }

        /// <summary>Khôi phục bộ đếm sai mật khẩu từ AuditLog khi khởi động lại dịch vụ.</summary>
        public static void Seed()
        {
            try
            {
                int win = SysSettings.Int("loginWindowMin");
                var dt = Sql.Query("SELECT TOP (2000) UserName, Computer, COUNT(*) AS N FROM dbo.AuditLog WHERE Action = N'Đăng nhập thất bại' AND Ts >= DATEADD(minute, -@w, SYSDATETIME()) GROUP BY UserName, Computer", "@w", win);
                foreach (DataRow r in dt.Rows)
                {
                    string user = Convert.ToString(r["UserName"]);
                    string ip = Convert.ToString(r["Computer"]);
                    int n = Convert.ToInt32(r["N"]);
                    bool lan = NetZone.IsLan(ip);
                    for (int i = 0; i < n; i++)
                    {
                        Begin("uip|" + ip + "|" + user);
                        Begin("ip|" + ip, 4);
                        if (!lan) Begin("user|" + user, 2);
                    }
                }
            }
            catch (Exception ex) { Program.Log("[WARN] Auth.LoginThrottle: lỗi nạp lịch sử khóa đăng nhập – " + ex.Message); }
        }
    }
    /// <summary>Băm mật khẩu PBKDF2 (muối ngẫu nhiên 16 byte, 100.000 vòng, kết quả 32 byte) – cùng định dạng bảng AppUser.</summary>
    internal static class Passwords
    {
        public const int DefaultIterations = 100000;

        public static byte[] Hash(string password, byte[] salt, int iterations)
        {
            using (var k = new Rfc2898DeriveBytes(password, salt, iterations)) return k.GetBytes(32);
        }

        public static byte[] NewSalt()
        {
            var s = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(s);
            return s;
        }

        public static bool Verify(string password, byte[] salt, int iterations, byte[] hash)
        {
            var h = Hash(password, salt, iterations);
            int diff = h.Length ^ hash.Length;
            for (int i = 0; i < h.Length && i < hash.Length; i++) diff |= h[i] ^ hash[i];
            return diff == 0;
        }

        static readonly HashSet<string> Common = new HashSet<string>
        {
            "12345678", "123456789", "1234567890", "87654321", "11111111", "88888888", "66668888", "12341234",
            "123123123", "123456aa", "123456a@", "a1234567", "a12345678", "abc12345", "abc123456", "abcd1234",
            "aa123456", "qwerty12", "qwerty123", "1q2w3e4r", "1qaz2wsx", "zaq12wsx", "password", "password1",
            "passw0rd", "p@ssw0rd", "admin123", "admin1234", "administrator", "welcome1", "iloveyou1", "matkhau1",
            "matkhau123", "kbtech123", "kbtech2026", "injection1", "mes12345", "mes123456", "test1234", "demo1234"
        };

        /// <summary>null nếu hợp lệ, ngược lại là thông báo lỗi.</summary>
        public static string CheckStrength(string pw, string userName = null)
        {
            int min = SysSettings.Int("pwMinLen");   // Cài đặt hệ thống
            if (pw == null || pw.Length < min) return "Mật khẩu tối thiểu " + min + " ký tự.";
            if (SysSettings.Bool("pwNeedMix") && (!pw.Any(char.IsDigit) || !pw.Any(char.IsLetter))) return "Mật khẩu phải có cả chữ và số.";
            if (SysSettings.Bool("pwBlockWeak"))
            {
                string low = pw.ToLowerInvariant();
                if (!string.IsNullOrEmpty(userName))
                {
                    string u = userName.Trim().ToLowerInvariant();
                    if (u.Length >= 3 && low.Contains(u)) return "Mật khẩu không được chứa tên đăng nhập.";
                    int dot = u.IndexOf('.');
                    if (dot >= 3 && low.Contains(u.Substring(0, dot))) return "Mật khẩu không được chứa tên đăng nhập.";
                }
                if (low.Length > 0 && low.All(ch => ch == low[0])) return "Mật khẩu không được là 1 ký tự lặp lại.";
                if ("01234567890123456789".Contains(low) || "98765432109876543210".Contains(low)
                    || "abcdefghijklmnopqrstuvwxyz".Contains(low) || "qwertyuiopasdfghjklzxcvbnm".Contains(low))
                    return "Mật khẩu là dãy liên tiếp, quá dễ đoán.";
                if (Common.Contains(low)) return "Mật khẩu này quá phổ biến, hãy chọn mật khẩu khác.";
            }
            return null;
        }

        public static void Set(int userId, string password, bool mustChange)
        {
            var salt = NewSalt();
            Sql.Exec("UPDATE dbo.AppUser SET PasswordHash = @h, Salt = @s, Iterations = @i, MustChangePassword = @m WHERE UserId = @id",
                     "@h", Hash(password, salt, DefaultIterations), "@s", salt, "@i", DefaultIterations, "@m", mustChange, "@id", userId);
        }

        public static void Create(string userName, string fullName, Role role, string password, bool mustChange)
        {
            var salt = NewSalt();
            Sql.Exec("INSERT dbo.AppUser (UserName, FullName, Role, PasswordHash, Salt, Iterations, MustChangePassword) VALUES (@u, @f, @r, @h, @s, @i, @m)",
                     "@u", userName, "@f", fullName, "@r", role.ToString(), "@h", Hash(password, salt, DefaultIterations),
                     "@s", salt, "@i", DefaultIterations, "@m", mustChange);
        }
    }
}
