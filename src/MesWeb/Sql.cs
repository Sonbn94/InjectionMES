using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;

namespace MesWeb
{
    /// <summary>Truy cập SQL Server (chuỗi kết nối "MES" trong MesWeb.exe.config – chỉ nằm trên server).</summary>
    internal static class Sql
    {
#pragma warning disable 0649
        /// <summary>Chỉ dùng khi kiểm thử giao diện không có SQL Server.</summary>
        internal static Func<string, object[], DataTable> QueryOverride;
#pragma warning restore 0649

        static string _cs;
        /// <summary>Nguồn mật khẩu SQL (ghi vào log lúc khởi động).</summary>
        public static string PasswordNote;

        /// <summary>Chuỗi kết nối từ MesWeb.exe.config, mật khẩu lấy từ MatKhau.txt (dòng APP=) nếu có.</summary>
        public static string ConnectionString
        {
            get
            {
                if (_cs != null) return _cs;
                var cs = ConfigurationManager.ConnectionStrings["MES"];
                if (cs == null) throw new ConfigurationErrorsException("Thiếu connectionString 'MES' trong MesWeb.exe.config");
                string note;
                _cs = InjectionCollector.Core.PasswordFile.Apply(cs.ConnectionString, "APP", out note);
                PasswordNote = note;
                return _cs;
            }
        }

        internal static SqlCommand Cmd(SqlConnection c, string sql, object[] nv, int timeoutSec = 60)
        {
            var cmd = new SqlCommand(sql, c) { CommandTimeout = timeoutSec };
            for (int i = 0; i + 1 < nv.Length; i += 2)
            {
                object v = nv[i + 1] ?? DBNull.Value;
                var p = cmd.Parameters.AddWithValue((string)nv[i], v);
                if (v is DateTime) p.SqlDbType = SqlDbType.DateTime2;
                if (v is string && ((string)v).Length > 4000) p.Size = -1;
            }
            return cmd;
        }

        /// <summary>nameValues: "@a", giá trị, "@b", giá trị, ...</summary>
        public static DataTable Query(string sql, params object[] nameValues)
        {
            if (QueryOverride != null) return QueryOverride(sql, nameValues);
            using (var c = new SqlConnection(ConnectionString))
            using (var cmd = Cmd(c, sql, nameValues))
            using (var da = new SqlDataAdapter(cmd))
            {
                var t = new DataTable();
                da.Fill(t);
                return t;
            }
        }

        public static int Exec(string sql, params object[] nameValues)
        {
            if (QueryOverride != null) return 1;
            using (var c = new SqlConnection(ConnectionString))
            using (var cmd = Cmd(c, sql, nameValues))
            {
                c.Open();
                return cmd.ExecuteNonQuery();
            }
        }

        public static object Scalar(string sql, params object[] nameValues)
        {
            var t = Query(sql, nameValues);
            return t.Rows.Count == 0 ? null : t.Rows[0][0];
        }

        /// <summary>
        /// 03/12/2026 (W2/D3): chạy nhiều lệnh trong 1 giao dịch (1 kết nối) – lỗi thì tự ROLLBACK. Dùng cùng SqlTx.AppLock để khóa theo khuôn / máy.
        /// </summary>
        public static void Tx(Action<SqlTx> body)
        {
            Tx<object>(t => { body(t); return null; });
        }

        public static T Tx<T>(Func<SqlTx, T> body)
        {
            if (QueryOverride != null) return body(SqlTx.None);       // chế độ kiểm thử giao diện không có SQL
            using (var c = new SqlConnection(ConnectionString))
            {
                c.Open();
                using (var tr = c.BeginTransaction())
                {
                    try
                    {
                        T r = body(new SqlTx(c, tr));
                        tr.Commit();
                        return r;
                    }
                    catch
                    {
                        try { tr.Rollback(); } catch { }
                        throw;
                    }
                }
            }
        }

        /// <summary>
        /// Chạy lệnh SQL trong khóa ứng dụng (sp_getapplock, Exclusive, theo phiên) – điều phối các lần tính nặng (usp_CalcOee / usp_CalcShotHour) từ MesWeb với nhau.
        /// Không lấy được khóa trong lockTimeoutMs → lỗi SQL 51000.
        /// </summary>
        public static int ExecLocked(string resource, int lockTimeoutMs, int cmdTimeoutSec, string sql, params object[] nameValues)
        {
            if (QueryOverride != null) return 1;
            string wrapped =
                "DECLARE @__lr int; EXEC @__lr = sp_getapplock @Resource = @__res, @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = @__to; " +
                "IF @__lr < 0 THROW 51000, N'Không lấy được khóa tính toán (đang có tiến trình tính khác chạy).', 1; " +
                "BEGIN TRY " + sql + "; END TRY BEGIN CATCH EXEC sp_releaseapplock @Resource = @__res, @LockOwner = N'Session'; THROW; END CATCH; " +
                "EXEC sp_releaseapplock @Resource = @__res, @LockOwner = N'Session';";
            var nv = new object[nameValues.Length + 4];
            Array.Copy(nameValues, nv, nameValues.Length);
            nv[nameValues.Length] = "@__res"; nv[nameValues.Length + 1] = resource;
            nv[nameValues.Length + 2] = "@__to"; nv[nameValues.Length + 3] = lockTimeoutMs;
            using (var c = new SqlConnection(ConnectionString))
            using (var cmd = Cmd(c, wrapped, nv, cmdTimeoutSec))
            {
                c.Open();
                return cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Ô tìm kiếm: mỗi từ (cách nhau dấu cách) phải có trong ít nhất một cột của <paramref name="cols"/>,
        /// không phân biệt hoa/thường, có/không dấu (đ = d). Trả về đoạn " AND …" và thêm tham số @w0, @w1… vào <paramref name="args"/>.
        /// </summary>
        public static string Words(string q, System.Collections.Generic.List<object> args, params string[] cols)
        {
            var parts = (q ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || cols.Length == 0) return "";
            string all = "REPLACE(CONCAT(" + string.Join(", N' | ', ", cols) + ") COLLATE Latin1_General_CI_AI, N'đ', N'd')";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < parts.Length && i < 10; i++)
            {
                string w = parts[i].Replace("đ", "d").Replace("Đ", "d").Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
                sb.Append(" AND ").Append(all).Append(" LIKE N'%' + @w").Append(i).Append(" + N'%'");
                args.Add("@w" + i); args.Add(w);
            }
            return sb.ToString();
        }

        static DateTime _lastAuditErr = DateTime.MinValue;

        /// <summary>Ghi nhật ký thao tác; lỗi ghi nhật ký không làm hỏng thao tác chính.</summary>
        public static void Audit(string user, string client, string action, string detail = null)
        {
            try
            {
                Exec("INSERT dbo.AuditLog (UserName, Computer, Action, Detail) VALUES (@u, @c, @a, @d)",
                     "@u", user ?? "?", "@c", client, "@a", action,
                     "@d", detail == null ? null : (detail.Length > 1000 ? detail.Substring(0, 1000) : detail));
            }
            catch (Exception ex)
            {
                if ((DateTime.Now - _lastAuditErr).TotalSeconds > 60)
                {
                    _lastAuditErr = DateTime.Now;
                    Program.Log("AuditLog lỗi: " + ex.Message);
                }
            }
        }
    }

    /// <summary>
    /// Ngữ cảnh giao dịch cho Sql.Tx (03/12/2026). SqlTx.None = không giao dịch (mỗi lệnh 1 kết nối riêng như Sql.Query / Sql.Exec) –
    /// để cùng một hàm dùng được cả trong lẫn ngoài giao dịch.
    /// </summary>
    internal sealed class SqlTx
    {
        public static readonly SqlTx None = new SqlTx(null, null);
        readonly SqlConnection _c; readonly SqlTransaction _t;
        internal SqlTx(SqlConnection c, SqlTransaction t) { _c = c; _t = t; }

        public DataTable Query(string sql, params object[] nv)
        {
            if (_c == null) return Sql.Query(sql, nv);
            using (var cmd = Sql.Cmd(_c, sql, nv))
            {
                cmd.Transaction = _t;
                using (var da = new SqlDataAdapter(cmd)) { var t = new DataTable(); da.Fill(t); return t; }
            }
        }

        public int Exec(string sql, params object[] nv)
        {
            if (_c == null) return Sql.Exec(sql, nv);
            using (var cmd = Sql.Cmd(_c, sql, nv)) { cmd.Transaction = _t; return cmd.ExecuteNonQuery(); }
        }

        public object Scalar(string sql, params object[] nv)
        {
            var t = Query(sql, nv);
            return t.Rows.Count == 0 ? null : t.Rows[0][0];
        }

        /// <summary>Khóa độc quyền theo tên tài nguyên tới hết giao dịch (sp_getapplock). Quá timeoutMs → 409.</summary>
        public void AppLock(string resource, int timeoutMs, string busyMessage)
        {
            if (_c == null) return;
            object r = Scalar("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = @to; SELECT @r;",
                              "@res", resource, "@to", timeoutMs);
            if (r == null || r is DBNull || Convert.ToInt32(r) < 0) throw new ApiException(409, busyMessage);
        }
    }
}
