using System;
using System.Data.SqlClient;
using System.IO;
using System.Text;

namespace InjectionCollector.Core
{
    /// <summary>
    /// Đọc mật khẩu SQL từ file DUY NHẤT MatKhau.txt (C:\InjectionMES\MatKhau.txt).
    /// Tìm file ở thư mục chứa .exe và tối đa 3 thư mục cha
    /// (C:\InjectionMES\Collector → C:\InjectionMES; bin\Release\Web → InjectionMES).
    /// Dòng dạng KHÓA=giá trị, dòng bắt đầu bằng # là chú thích.
    /// Không có file hoặc thiếu khóa → giữ nguyên mật khẩu trong file .config.
    /// </summary>
    public static class PasswordFile
    {
        public const string FileName = "MatKhau.txt";

        public static string Find()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (int i = 0; i < 4 && dir != null; i++, dir = dir.Parent)
            {
                string p = Path.Combine(dir.FullName, FileName);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static string Read(string path, string key)
        {
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    return line.Substring(eq + 1).Trim();
            }
            return null;
        }

        /// <summary>Thay mật khẩu trong chuỗi kết nối bằng giá trị KHÓA trong MatKhau.txt. note: nguồn mật khẩu (để ghi log).</summary>
        public static string Apply(string connectionString, string key, out string note)
        {
            string path = Find();
            if (path == null) { note = "không thấy " + FileName + " – dùng mật khẩu trong file .config"; return connectionString; }
            string pwd = Read(path, key);
            if (string.IsNullOrEmpty(pwd)) { note = path + " không có dòng " + key + "= – dùng mật khẩu trong file .config"; return connectionString; }
            var b = new SqlConnectionStringBuilder(connectionString) { Password = pwd };
            note = "mật khẩu SQL lấy từ " + path + " (dòng " + key + ")";
            return b.ConnectionString;
        }
    }
}
