using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Threading;

namespace MesWeb
{
    /// <summary>
    /// ĐIỀU KIỆN ĐÚC theo khuôn + số máy (18/11/2026):
    ///  - Tự chụp bộ thông số cài đặt (dbo.usp_MoldConditionSnapshot) mỗi 60 giây khi máy chạy ổn định và bộ thông số khác phiên bản trước.
    ///  - Kỹ sư lưu tay, đặt / bỏ điều kiện CHUẨN, ghi chú; so sánh hiện tại với chuẩn; so sánh giữa các máy; lịch sử thay đổi theo khuôn.
    /// Bảng: dbo.MoldCondition, dbo.MoldConditionValue (Database\12_MoldCondition.sql).
    /// </summary>
    internal static class MoldConditionApi
    {
        const string MoldName = "CASE WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'') END";

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/cond/molds", Role.Viewer, Molds);
            w.Map("GET", "/api/cond/list", Role.Viewer, List);
            w.Map("GET", "/api/cond/detail", Role.Viewer, Detail);
            w.Map("GET", "/api/cond/compare", Role.Viewer, Compare);
            w.Map("GET", "/api/cond/check", Role.Viewer, Check);
            w.Map("GET", "/api/cond/checkmachine", Role.Viewer, CheckMachine);
            w.Map("GET", "/api/cond/changes", Role.Viewer, Changes);
            w.Map("POST", "/api/cond/snapshot", Role.Engineer, Snapshot);
            w.Map("POST", "/api/cond/std", Role.Engineer, SetStd);
            w.Map("POST", "/api/cond/note", Role.Engineer, SetNote);
        }

        // ================================================================== xem
        static object Molds(Ctx c)
        {
            return Sql.Query(
                "SELECT md.MoldId AS id, " + MoldName + " AS name, md.Code, md.Model, md.Item, md.MoldNo, md.ProductName, md.AssetCode, md.Active, s.Versions, s.Machines, ISNULL(s.Stds, 0) AS Stds, s.LastTs " +
                "FROM dbo.Mold md OUTER APPLY (SELECT COUNT(*) AS Versions, COUNT(DISTINCT x.MachineId) AS Machines, SUM(CAST(x.IsStd AS int)) AS Stds, MAX(x.Ts) AS LastTs " +
                "  FROM dbo.MoldCondition x WHERE x.MoldId = md.MoldId) s " +
                "WHERE md.Active = 1 OR s.Versions > 0 " +
                "ORDER BY CASE WHEN s.Versions > 0 THEN 0 ELSE 1 END, md.Model, md.Item, md.MoldNo, md.Code");
        }

        static object List(Ctx c)
        {
            int? mold = c.QInt("mold"), machine = c.QInt("machine");
            if (!mold.HasValue && !machine.HasValue) throw new ApiException(400, "Chọn khuôn hoặc máy.");
            return Sql.Query(
                "SELECT TOP (2000) x.Id, x.Ts, x.ValidFrom, x.MachineId, m.Code AS Machine, x.MoldId, " + MoldName + " AS Mold, x.Source, x.ParamCount, x.ChangedCount, " +
                "x.IsStd, x.StdBy, x.StdAt, x.Note, x.CreatedBy " +
                "FROM dbo.MoldCondition x JOIN dbo.Machine m ON m.MachineId = x.MachineId JOIN dbo.Mold md ON md.MoldId = x.MoldId " +
                "WHERE (@mo IS NULL OR x.MoldId = @mo) AND (@ma IS NULL OR x.MachineId = @ma) ORDER BY x.Ts DESC, x.Id DESC",
                "@mo", (object)mold, "@ma", (object)machine);
        }

        /// <summary>1 phiên bản: giá trị từng thông số + bản trước + bản chuẩn (cùng khuôn + máy) + giá trị hiện tại trên máy.</summary>
        static object Detail(Ctx c)
        {
            int id = c.QInt("id") ?? throw new ApiException(400, "Chưa chọn phiên bản.");
            var head = Sql.Query(
                "SELECT x.Id, x.Ts, x.ValidFrom, x.MachineId, m.Code AS Machine, x.MoldId, " + MoldName + " AS Mold, x.Source, x.ParamCount, x.ChangedCount, " +
                "x.IsStd, x.StdBy, x.StdAt, x.Note, x.CreatedBy, " +
                "(SELECT TOP (1) p.Id FROM dbo.MoldCondition p WHERE p.MoldId = x.MoldId AND p.MachineId = x.MachineId AND (p.Ts < x.Ts OR (p.Ts = x.Ts AND p.Id < x.Id)) ORDER BY p.Ts DESC, p.Id DESC) AS PrevId, " +
                "(SELECT TOP (1) s.Id FROM dbo.MoldCondition s WHERE s.MoldId = x.MoldId AND s.MachineId = x.MachineId AND s.IsStd = 1 ORDER BY s.Ts DESC) AS StdId, " +
                "CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.vw_MoldInterval i WHERE i.MachineId = x.MachineId AND i.MoldId = x.MoldId AND i.EndTime IS NULL AND i.StartTime <= SYSDATETIME()) THEN 1 ELSE 0 END AS bit) AS MountedNow " +
                "FROM dbo.MoldCondition x JOIN dbo.Machine m ON m.MachineId = x.MachineId JOIN dbo.Mold md ON md.MoldId = x.MoldId WHERE x.Id = @id", "@id", id);
            if (head.Rows.Count == 0) throw new ApiException(404, "Không có phiên bản này.");
            var h = head.Rows[0];
            var rows = Sql.Query(
                "SELECT v.ParamName, v.Value, p.Value AS PrevValue, s.Value AS StdValue, pc.Value AS NowValue " +
                "FROM dbo.MoldConditionValue v " +
                "LEFT JOIN dbo.MoldConditionValue p ON p.ConditionId = @prev AND p.ParamName = v.ParamName " +
                "LEFT JOIN dbo.MoldConditionValue s ON s.ConditionId = @std AND s.ParamName = v.ParamName " +
                "LEFT JOIN dbo.ParamCurrent pc ON pc.MachineId = @m AND pc.ParamName = v.ParamName AND pc.Kind = 'Setpoint' " +
                "WHERE v.ConditionId = @id ORDER BY v.ParamName",
                "@id", id, "@prev", h["PrevId"], "@std", h["StdId"], "@m", h["MachineId"]);
            return Json.Obj("head", head, "rows", rows);
        }

        /// <summary>1 khuôn trên các máy: mỗi máy lấy bản chuẩn, chưa có chuẩn thì lấy bản mới nhất.</summary>
        static object Compare(Ctx c)
        {
            int mold = c.QInt("mold") ?? throw new ApiException(400, "Chưa chọn khuôn.");
            return Sql.Query(
                "WITH pick AS (SELECT x.MachineId, x.Id, x.IsStd, x.Ts, ROW_NUMBER() OVER (PARTITION BY x.MachineId ORDER BY x.IsStd DESC, x.Ts DESC, x.Id DESC) AS rn " +
                "  FROM dbo.MoldCondition x WHERE x.MoldId = @mo) " +
                "SELECT m.Code AS Machine, p.Id, p.IsStd, p.Ts, v.ParamName, v.Value FROM pick p " +
                "JOIN dbo.Machine m ON m.MachineId = p.MachineId JOIN dbo.MoldConditionValue v ON v.ConditionId = p.Id " +
                "WHERE p.rn = 1 ORDER BY m.SortOrder, m.Code, v.ParamName", "@mo", mold);
        }

        /// <summary>Máy đang lắp khuôn: có điều kiện chuẩn chưa, hiện tại lệch chuẩn bao nhiêu thông số.</summary>
        static object Check(Ctx c)
        {
            return Sql.Query(
                "SELECT m.MachineId, m.Code AS Machine, i.MoldId, " + MoldName + " AS Mold, i.StartTime AS MountStart, " +
                "s.Id AS StdId, s.Ts AS StdTs, l.Id AS LastId, l.Ts AS LastTs, ISNULL(n.Versions, 0) AS Versions, " +
                "(SELECT COUNT(*) FROM dbo.ParamCurrent pc JOIN dbo.MoldConditionValue v ON v.ConditionId = s.Id AND v.ParamName = pc.ParamName " +
                "  WHERE pc.MachineId = m.MachineId AND pc.Kind = 'Setpoint' AND (pc.Value IS NULL OR v.Value IS NULL OR ABS(pc.Value - v.Value) > 1e-6)) AS DiffCount, " +
                "(SELECT MAX(pc.UpdatedAt) FROM dbo.ParamCurrent pc WHERE pc.MachineId = m.MachineId AND pc.Kind = 'Setpoint') AS ParamsAt " +
                "FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                "OUTER APPLY (SELECT TOP (1) x.Id, x.Ts FROM dbo.MoldCondition x WHERE x.MoldId = i.MoldId AND x.MachineId = i.MachineId AND x.IsStd = 1 ORDER BY x.Ts DESC) s " +
                "OUTER APPLY (SELECT TOP (1) x.Id, x.Ts FROM dbo.MoldCondition x WHERE x.MoldId = i.MoldId AND x.MachineId = i.MachineId ORDER BY x.Ts DESC, x.Id DESC) l " +
                "OUTER APPLY (SELECT COUNT(*) AS Versions FROM dbo.MoldCondition x WHERE x.MoldId = i.MoldId AND x.MachineId = i.MachineId) n " +
                "WHERE i.EndTime IS NULL AND i.StartTime <= SYSDATETIME() ORDER BY m.SortOrder, m.Code");
        }

        static object CheckMachine(Ctx c)
        {
            int machine = c.QInt("machine") ?? throw new ApiException(400, "Chưa chọn máy.");
            int? std = c.QInt("std"), last = c.QInt("last");
            return Sql.Query(
                "SELECT pc.ParamName, pc.Value AS NowValue, s.Value AS StdValue, l.Value AS LastValue, pc.UpdatedAt " +
                "FROM dbo.ParamCurrent pc " +
                "LEFT JOIN dbo.MoldConditionValue s ON s.ConditionId = @std AND s.ParamName = pc.ParamName " +
                "LEFT JOIN dbo.MoldConditionValue l ON l.ConditionId = @last AND l.ParamName = pc.ParamName " +
                "WHERE pc.MachineId = @m AND pc.Kind = 'Setpoint' ORDER BY pc.ParamName",
                "@m", machine, "@std", (object)std, "@last", (object)last);
        }

        /// <summary>Lịch sử thay đổi thông số cài đặt theo khuôn (khuôn đang lắp lúc đổi) và/hoặc theo máy.</summary>
        static object Changes(Ctx c)
        {
            int? mold = c.QInt("mold"), machine = c.QInt("machine");
            if (!mold.HasValue && !machine.HasValue) throw new ApiException(400, "Chọn khuôn hoặc máy.");
            DateTime to = c.QDate("to", DateTime.Now), from = c.QDate("from", to.AddDays(-90));
            if (to <= from) throw new ApiException(400, "Thời điểm 'Đến' phải sau 'Từ'.");
            return Sql.Query(
                "SELECT TOP (20000) ch.Ts, m.Code AS Machine, " + MoldName + " AS Mold, ch.ParamName, ch.OldValue, ch.NewValue, ch.NewValue - ch.OldValue AS Delta " +
                "FROM dbo.ParamChange ch JOIN dbo.Machine m ON m.MachineId = ch.MachineId " +
                "CROSS APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc WHERE mc.MachineId = ch.MachineId AND mc.StartTime <= ch.Ts ORDER BY mc.StartTime DESC, mc.Id DESC) cm " +
                "JOIN dbo.Mold md ON md.MoldId = cm.MoldId " +
                "WHERE ch.Ts >= @f AND ch.Ts < @t AND (@mo IS NULL OR cm.MoldId = @mo) AND (@ma IS NULL OR ch.MachineId = @ma) " +
                "AND (@n = N'' OR ch.ParamName LIKE N'%' + @n + N'%') AND (@ns = N'' OR ch.ParamName IN (SELECT value FROM STRING_SPLIT(@ns, N'|'))) ORDER BY ch.Ts DESC",
                "@f", from, "@t", to, "@mo", (object)mold, "@ma", (object)machine, "@n", c.Q("q", ""), "@ns", c.Q("names", ""));
        }

        // ================================================================== kỹ sư
        static int BodyInt(Ctx c, string name)
        {
            double d;
            if (!double.TryParse(c.S(name, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new ApiException(400, "Thiếu thông tin: " + name);
            return (int)d;
        }

        static object Snapshot(Ctx c)
        {
            int machine = BodyInt(c, "machineId");
            string note = c.S("note", "");
            if (note.Length > 300) note = note.Substring(0, 300);
            DataTable r;
            try
            {
                r = Sql.Query("EXEC dbo.usp_MoldConditionSnapshot @MachineId = @m, @Force = 1, @User = @u, @Note = @n",
                              "@m", machine, "@u", c.Session.UserName, "@n", note == "" ? null : note);
            }
            catch (SqlException ex) when (ex.Number == 50000) { throw new ApiException(400, ex.Message); }
            if (r.Rows.Count == 0) throw new ApiException(400, "Không lưu được (máy không lắp khuôn hoặc chưa có thông số).");
            int id = Convert.ToInt32(r.Rows[0]["ConditionId"]);
            string mc = Convert.ToString(Sql.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machine));
            c.Audit("Lưu điều kiện đúc", "Máy " + mc + ", phiên bản #" + id + (note == "" ? "" : " – " + note));
            if (c.S("std", "false") == "true")
            {
                Access.RequireEdit("cond", c, "Tài khoản chỉ có quyền lưu phiên bản mới, không có quyền đặt làm điều kiện CHUẨN.");
                Std(c, id, true);
            }
            return Json.Obj("id", id);
        }

        static object SetStd(Ctx c)
        {
            Access.RequireEdit("cond", c, "Tài khoản chỉ có quyền Nhập mới, không có quyền đặt / bỏ điều kiện CHUẨN.");
            int id = BodyInt(c, "id");
            bool on = c.S("on", "true") != "false";
            Std(c, id, on);
            return null;
        }

        static void Std(Ctx c, int id, bool on)
        {
            var t = Sql.Query("SELECT x.MoldId, x.MachineId, m.Code AS Machine, " + MoldName + " AS Mold FROM dbo.MoldCondition x " +
                              "JOIN dbo.Machine m ON m.MachineId = x.MachineId JOIN dbo.Mold md ON md.MoldId = x.MoldId WHERE x.Id = @id", "@id", id);
            if (t.Rows.Count == 0) throw new ApiException(404, "Không có phiên bản này.");
            Sql.Exec(
                "SET XACT_ABORT ON; BEGIN TRAN; " +
                "IF @on = 1 BEGIN " +
                "  UPDATE dbo.MoldCondition SET IsStd = 0, StdBy = NULL, StdAt = NULL WHERE MoldId = @mo AND MachineId = @ma AND IsStd = 1 AND Id <> @id; " +
                "  UPDATE dbo.MoldCondition SET IsStd = 1, StdBy = @u, StdAt = SYSDATETIME() WHERE Id = @id; " +
                "END ELSE UPDATE dbo.MoldCondition SET IsStd = 0, StdBy = NULL, StdAt = NULL WHERE Id = @id; " +
                "COMMIT;",
                "@on", on ? 1 : 0, "@mo", t.Rows[0]["MoldId"], "@ma", t.Rows[0]["MachineId"], "@id", id, "@u", c.Session.UserName);
            c.Audit(on ? "Đặt điều kiện đúc chuẩn" : "Bỏ điều kiện đúc chuẩn",
                    "Khuôn " + t.Rows[0]["Mold"] + ", máy " + t.Rows[0]["Machine"] + ", phiên bản #" + id);
        }

        static object SetNote(Ctx c)
        {
            int id = BodyInt(c, "id");
            string note = c.S("note", "");
            if (note.Length > 300) throw new ApiException(400, "Ghi chú tối đa 300 ký tự.");
            if (Sql.Exec("UPDATE dbo.MoldCondition SET Note = @n WHERE Id = @id", "@id", id, "@n", note == "" ? null : note) == 0)
                throw new ApiException(404, "Không có phiên bản này.");
            c.Audit("Ghi chú điều kiện đúc", "Phiên bản #" + id + ": " + note);
            return null;
        }

        // ================================================================== tự động chụp
        static Timer _timer;   // giữ tham chiếu để Timer không bị thu hồi
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static int _busy;
        static DateTime _lastErrLog = DateTime.MinValue;

        /// <summary>Gọi usp_MoldConditionSnapshot mỗi 60 giây (lần đầu sau 30 giây).</summary>
        public static void StartAuto()
        {
            _timer = new Timer(_ => Tick(), null, 30000, 60000);
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                var r = Sql.Query("EXEC dbo.usp_MoldConditionSnapshot");
                if (r.Rows.Count > 0)
                {
                    var t = Sql.Query("SELECT m.Code AS Machine, x.Id, x.Source, x.ChangedCount FROM dbo.MoldCondition x JOIN dbo.Machine m ON m.MachineId = x.MachineId " +
                                      "WHERE x.Id >= @a ORDER BY x.Id", "@a", Convert.ToInt32(r.Rows[0]["ConditionId"]));
                    var parts = new System.Collections.Generic.List<string>();
                    foreach (DataRow x in t.Rows)
                        parts.Add(x["Machine"] + " #" + x["Id"] + " " + x["Source"] + (x["ChangedCount"] is DBNull ? "" : " (" + x["ChangedCount"] + " thông số đổi)"));
                    Program.Log("Điều kiện đúc: tự lưu " + string.Join(", ", parts));
                }
            }
            catch (Exception ex)
            {
                if (DateTime.Now - _lastErrLog > TimeSpan.FromHours(1)) { _lastErrLog = DateTime.Now; Program.Log("Điều kiện đúc: lỗi tự lưu – " + ex.Message); }
            }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
    }
}
