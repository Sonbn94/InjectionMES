using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Security.Cryptography;

namespace MesWeb
{
    /// <summary>Vai trò, quyền tăng dần: Viewer &lt; Supervisor &lt; Engineer &lt; Admin.</summary>
    public enum Role { Viewer = 0, Supervisor = 1, Engineer = 2, Admin = 3 }

    internal class Session
    {
        public string Token, UserName, FullName, Client;
        public int UserId;
        public Role Role;
        public DateTime Expires, Checked;
        /// <summary>Mật khẩu do quản trị đặt: phải đổi trước khi dùng các chức năng khác.</summary>
        public bool MustChange;
    }

    /// <summary>Phiên đăng nhập giữ trong bộ nhớ của dịch vụ (khởi động lại dịch vụ = mọi người đăng nhập lại).</summary>
    internal static class Sessions
    {
        static readonly ConcurrentDictionary<string, Session> All = new ConcurrentDictionary<string, Session>();
        public static int Hours = 12;

        public static Session Create(int userId, string userName, string fullName, Role role, string client)
        {
            var b = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            var s = new Session
            {
                Token = BitConverter.ToString(b).Replace("-", ""), UserId = userId, UserName = userName, FullName = fullName,
                Role = role, Client = client, Expires = DateTime.Now.AddHours(Hours), Checked = DateTime.Now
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
                var t = Sql.Query("SELECT Role, Active FROM dbo.AppUser WHERE UserId = @id", "@id", s.UserId);
                if (t.Rows.Count != 1 || !Convert.ToBoolean(t.Rows[0]["Active"])) { Remove(token); return null; }
                Role r;
                if (Enum.TryParse(Convert.ToString(t.Rows[0]["Role"]), true, out r)) s.Role = r;
                s.Checked = DateTime.Now;
            }
            s.Expires = DateTime.Now.AddHours(Hours);        // gia hạn khi còn dùng
            return s;
        }

        public static void Remove(string token) { Session s; if (token != null) All.TryRemove(token, out s); }

        public static void RemoveUser(int userId)
        {
            foreach (var s in All.Values.Where(x => x.UserId == userId).ToList()) Remove(s.Token);
        }
    }

    /// <summary>Chống dò mật khẩu: sai 5 lần liên tiếp (theo tên đăng nhập + địa chỉ máy) thì khóa 5 phút.</summary>
    internal static class LoginThrottle
    {
        class Entry { public int Fails; public DateTime Until; }
        static readonly ConcurrentDictionary<string, Entry> Map = new ConcurrentDictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        public static int LockedSeconds(string key)
        {
            Entry e;
            if (Map.TryGetValue(key, out e) && e.Until > DateTime.Now) return (int)(e.Until - DateTime.Now).TotalSeconds + 1;
            return 0;
        }

        public static void Fail(string key)
        {
            var e = Map.GetOrAdd(key, k => new Entry());
            lock (e)
            {
                e.Fails++;
                if (e.Fails >= 5) { e.Until = DateTime.Now.AddMinutes(5); e.Fails = 0; }
            }
        }

        public static void Success(string key) { Entry e; Map.TryRemove(key, out e); }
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

        /// <summary>null nếu hợp lệ, ngược lại là thông báo lỗi.</summary>
        public static string CheckStrength(string pw)
        {
            if (pw == null || pw.Length < 8) return "Mật khẩu tối thiểu 8 ký tự.";
            if (!pw.Any(char.IsDigit) || !pw.Any(char.IsLetter)) return "Mật khẩu phải có cả chữ và số.";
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
