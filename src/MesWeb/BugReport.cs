using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Text;

namespace MesWeb
{
    /// <summary>
    /// Trang Trợ giúp → Báo lỗi / góp ý (27/11/2026). Mọi người dùng gửi báo lỗi (giao diện, logic, dữ liệu…, kèm ảnh chụp màn hình);
    /// Quản trị xác nhận: Duyệt (cho Claude sửa) / Từ chối. Duyệt → ghi file BaoLoi\DaDuyet\BL-&lt;Id&gt;.md (+ BL-&lt;Id&gt;.jpg) cạnh thư mục cài đặt
    /// (hoặc AppSettings "BaoLoiDir") để Claude Code đọc và sửa (skill xu-ly-bao-loi). Sửa xong → file chuyển sang BaoLoi\DaXong.
    /// Bảng: Database\49_BaoLoi.sql (dbo.BugReport).
    /// </summary>
    internal static class BugApi
    {
        static readonly string[] Kinds = { "ui", "logic", "data", "other" };
        static readonly string[] KindNames = { "Giao diện", "Logic / tính toán", "Dữ liệu sai", "Khác" };
        static readonly Dictionary<string, string> StatusNames = new Dictionary<string, string>
        {
            { "Moi", "chờ Quản trị" }, { "DaDuyet", "đã duyệt" }, { "DangSua", "đang sửa" }, { "DaSua", "đã sửa" }, { "TuChoi", "từ chối" },
            { "ChoCai", "chờ đồng ý cài" }, { "DongYCai", "đã đồng ý cài" }, { "DaCai", "đã cài" }, { "HoanTac", "đã hoàn tác" }
        };

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/bugs", Role.Viewer, List);
            w.Map("POST", "/api/bugs", Role.Viewer, Create);
            w.Map("GET", "/api/bugs/photo/{id}", Role.Viewer, Photo);
            w.Map("POST", "/api/bugs/{id}/review", Role.Admin, Review);
            w.Map("DELETE", "/api/bugs/{id}", Role.Viewer, Delete);
        }

        static T Safe<T>(Func<T> f)
        {
            try { return f(); }
            catch (System.Data.SqlClient.SqlException ex)
            {
                if (ex.Message.Contains("BugReport")) throw new ApiException(503, "Chưa cài Database\\49_BaoLoi.sql – chưa dùng được Báo lỗi.");
                throw;
            }
        }

        static bool IsAdmin(Ctx c) { return c.Session.Role >= Role.Admin; }

        static int Id(Ctx c)
        {
            int id; if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ."); return id;
        }

        static object List(Ctx c)
        {
            string st = c.Q("status");
            return Safe<object>(() => Sql.Query(
                "SELECT Id, CreatedAt, CreatedBy, FullName, Kind, Title, Detail, PageId, Device, CASE WHEN PhotoFile IS NULL THEN 0 ELSE 1 END AS HasPhoto, " +
                "Status, AdminNote, ReviewedBy, ReviewedAt, DoneAt, DoneNote, Source, FixPlan, FixBranch, InstalledAt, InstalledCommit FROM dbo.BugReport " +
                "WHERE (@all = 1 OR CreatedBy = @u) AND (@st IS NULL OR Status = @st) ORDER BY CreatedAt DESC, Id DESC",
                "@all", IsAdmin(c) ? 1 : 0, "@u", c.Session.UserName, "@st", (object)st ?? DBNull.Value));
        }

        static object Create(Ctx c)
        {
            string kind = c.S("kind", "ui"), title = (c.S("title", "") ?? "").Trim(), detail = (c.S("detail", "") ?? "").Trim();
            if (Array.IndexOf(Kinds, kind) < 0) kind = "other";
            if (title.Length < 3) throw new ApiException(400, "Nhập tiêu đề (mô tả ngắn vấn đề).");
            if (title.Length > 200) throw new ApiException(400, "Tiêu đề tối đa 200 ký tự.");
            if (detail.Length > 2000) throw new ApiException(400, "Mô tả tối đa 2000 ký tự.");
            string page = (c.S("page", "") ?? "").Trim(), device = (c.S("device", "") ?? "").Trim();
            if (page.Length > 40) page = page.Substring(0, 40);
            if (device.Length > 300) device = device.Substring(0, 300);
            string photo = null;
            if (!string.IsNullOrEmpty(c.S("photo")))
            {
                var now = DateTime.Now;
                photo = PhotoStore.Save("BaoLoi", c.S("photo"), "BL", now.ToString("dd/MM/yyyy HH:mm:ss") + " · " + (c.Session.FullName ?? c.Session.UserName) + " · báo lỗi", now);
            }
            return Safe<object>(() =>
            {
                object id = Sql.Scalar("INSERT dbo.BugReport (CreatedBy, FullName, Kind, Title, Detail, PageId, Device, PhotoFile) OUTPUT INSERTED.Id VALUES (@u, @f, @k, @t, @d, @p, @v, @ph)",
                    "@u", c.Session.UserName, "@f", (object)c.Session.FullName ?? DBNull.Value, "@k", kind, "@t", title, "@d", detail == "" ? (object)DBNull.Value : detail,
                    "@p", page == "" ? (object)DBNull.Value : page, "@v", device == "" ? (object)DBNull.Value : device, "@ph", (object)photo ?? DBNull.Value);
                c.Audit("Báo lỗi", "BL-" + id + ": " + title);
                return Json.Obj("ok", true, "id", id);
            });
        }

        static object Photo(Ctx c)
        {
            int id = Id(c);
            var t = Safe<DataTable>(() => Sql.Query("SELECT PhotoFile, CreatedBy FROM dbo.BugReport WHERE Id = @i", "@i", id));
            if (t.Rows.Count == 0 || t.Rows[0][0] == DBNull.Value) throw new ApiException(404, "Không có ảnh.");
            if (!IsAdmin(c) && !string.Equals(Convert.ToString(t.Rows[0][1]), c.Session.UserName, StringComparison.OrdinalIgnoreCase)) throw new ApiException(403, "Không xem được ảnh của người khác.");
            return PhotoStore.Send(Convert.ToString(t.Rows[0][0]));
        }

        static object Delete(Ctx c)
        {
            int id = Id(c);
            return Safe<object>(() =>
            {
                var t = Sql.Query("SELECT CreatedBy, Status, PhotoFile FROM dbo.BugReport WHERE Id = @i", "@i", id);
                if (t.Rows.Count == 0) throw new ApiException(404, "Không có báo lỗi này.");
                bool own = string.Equals(Convert.ToString(t.Rows[0][0]), c.Session.UserName, StringComparison.OrdinalIgnoreCase);
                if (!IsAdmin(c) && !(own && Convert.ToString(t.Rows[0][1]) == "Moi")) throw new ApiException(403, "Chỉ xóa được báo lỗi của mình khi Quản trị chưa duyệt.");
                Sql.Exec("DELETE FROM dbo.BugReport WHERE Id = @i", "@i", id);
                if (t.Rows[0][2] != DBNull.Value) PhotoStore.Delete(Convert.ToString(t.Rows[0][2]));
                RemoveExport(id);
                c.Audit("Xóa báo lỗi", "BL-" + id);
                return Json.Obj("ok", true);
            });
        }

        /// <summary>action: approve | reject | done | reopen (về chờ Quản trị) | approve_fix | reject_fix.</summary>
        static object Review(Ctx c)
        {
            // Phân quyền theo trang (Access) ghi đè quyền của Map → kiểm tra Quản trị ngay tại đây: chỉ Quản trị được duyệt / từ chối / đóng.
            if (!IsAdmin(c)) throw new ApiException(403, "Chỉ Quản trị được duyệt / từ chối báo lỗi.");
            int id = Id(c); string act = c.S("action", ""), note = (c.S("note", "") ?? "").Trim();
            if (note.Length > 1000) throw new ApiException(400, "Ghi chú tối đa 1000 ký tự.");
            return Safe<object>(() =>
            {
                var t = Sql.Query("SELECT Status FROM dbo.BugReport WHERE Id = @i", "@i", id);
                if (t.Rows.Count == 0) throw new ApiException(404, "Không có báo lỗi này.");
                string cur = Convert.ToString(t.Rows[0][0]);
                string to;
                switch (act)
                {
                    case "approve": to = "DaDuyet"; break;
                    case "reject": to = "TuChoi"; break;
                    case "done": to = "DaSua"; break;
                    case "reopen": to = "Moi"; break;
                    case "approve_fix":
                        if (cur != "ChoCai") throw new ApiException(409, "Chỉ đồng ý cài khi đề xuất đang chờ đồng ý cài.");
                        to = "DongYCai"; break;
                    case "reject_fix":
                        if (cur != "ChoCai") throw new ApiException(409, "Chỉ từ chối đề xuất khi đang chờ đồng ý cài.");
                        to = "TuChoi"; break;
                    default: throw new ApiException(400, "Thao tác không hợp lệ.");
                }
                if ((act == "reject" || act == "reject_fix") && note == "") throw new ApiException(400, "Từ chối: nhập lý do vào ô ghi chú.");
                Sql.Exec("UPDATE dbo.BugReport SET Status = @s, AdminNote = CASE WHEN @a = 1 THEN NULLIF(@n, N'') ELSE AdminNote END, " +
                         "ReviewedBy = CASE WHEN @s IN (N'DaDuyet', N'TuChoi', N'DongYCai') THEN @u ELSE ReviewedBy END, ReviewedAt = CASE WHEN @s IN (N'DaDuyet', N'TuChoi', N'DongYCai') THEN SYSDATETIME() ELSE ReviewedAt END, " +
                         "DoneAt = CASE WHEN @s = N'DaSua' THEN SYSDATETIME() WHEN @s = N'Moi' THEN NULL ELSE DoneAt END, " +
                         "DoneNote = CASE WHEN @s = N'DaSua' THEN NULLIF(@n, N'') ELSE DoneNote END WHERE Id = @i",
                         "@s", to, "@a", act == "done" ? 0 : 1, "@n", note, "@u", c.Session.UserName, "@i", id);
                string exportFile = null;
                if (to == "DaDuyet") exportFile = Export(id);
                else if (to == "DaSua") MoveToDone(id);
                else if (to != "DongYCai") RemoveExport(id);
                c.Audit("Báo lỗi " + StatusNames[to], "BL-" + id + (note != "" ? ": " + note : ""));
                return Json.Obj("ok", true, "status", to, "export", exportFile);
            });
        }

        // ------------------------------------------------------------------ xuất file cho Claude
        static string Dir()
        {
            string d = System.Configuration.ConfigurationManager.AppSettings["BaoLoiDir"];
            if (string.IsNullOrWhiteSpace(d)) d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\BaoLoi");
            return Path.GetFullPath(d.Trim());
        }

        /// <summary>Ghi BaoLoi\DaDuyet\BL-id.md (+ ảnh). Trả đường dẫn file, null nếu không ghi được (lỗi chỉ ghi nhật ký; bấm Duyệt lần nữa để xuất lại).</summary>
        static string Export(int id)
        {
            try
            {
                var t = Sql.Query("SELECT Id, Title, Kind, FullName, CreatedBy, CreatedAt, PageId, Device, AdminNote, ReviewedBy, ReviewedAt, PhotoFile, Detail, " +
                                  "Source, Signature, HitCount, LastSeenAt, Evidence FROM dbo.BugReport WHERE Id = @i", "@i", id);
                if (t.Rows.Count == 0) return null;
                var r = t.Rows[0];
                string dir = Path.Combine(Dir(), "DaDuyet"); Directory.CreateDirectory(dir);
                string baseName = "BL-" + id, photoRel = r["PhotoFile"] == DBNull.Value ? null : Convert.ToString(r["PhotoFile"]);
                bool hasPhoto = false;
                if (photoRel != null) { var b = PhotoStore.Read(photoRel); if (b != null) { File.WriteAllBytes(Path.Combine(dir, baseName + ".jpg"), b); hasPhoto = true; } }
                int ki = Array.IndexOf(Kinds, Convert.ToString(r["Kind"]));
                string src = r["Source"] == DBNull.Value ? "web" : Convert.ToString(r["Source"]);
                bool isAgent = string.Equals(src, "agent", StringComparison.OrdinalIgnoreCase);
                var sb = new StringBuilder();
                sb.AppendLine("# " + baseName + " – " + Convert.ToString(r["Title"]));
                sb.AppendLine();
                sb.AppendLine("- Trạng thái: Đã duyệt (Quản trị " + Convert.ToString(r["ReviewedBy"]) + " duyệt " + Convert.ToDateTime(r["ReviewedAt"]).ToString("dd/MM/yyyy HH:mm") + ") – cho Claude sửa");
                if (isAgent)
                {
                    int hit = r["HitCount"] == DBNull.Value ? 1 : Convert.ToInt32(r["HitCount"]);
                    string lastSeen = r["LastSeenAt"] == DBNull.Value ? "(không rõ)" : Convert.ToDateTime(r["LastSeenAt"]).ToString("dd/MM/yyyy HH:mm");
                    sb.AppendLine("- **Nguồn:** MES Agent tự kiểm (lặp " + hit + " lần, gần nhất " + lastSeen + ")");
                }
                sb.AppendLine("- Loại: " + (ki >= 0 ? KindNames[ki] : "Khác"));
                sb.AppendLine("- Người báo: " + (r["FullName"] == DBNull.Value ? "" : Convert.ToString(r["FullName"]) + " / ") + Convert.ToString(r["CreatedBy"]) + " lúc " + Convert.ToDateTime(r["CreatedAt"]).ToString("dd/MM/yyyy HH:mm"));
                sb.AppendLine("- Trang gặp lỗi: " + (r["PageId"] == DBNull.Value ? "(không rõ)" : "#" + Convert.ToString(r["PageId"])));
                sb.AppendLine("- Thiết bị: " + (r["Device"] == DBNull.Value ? "(không rõ)" : Convert.ToString(r["Device"])));
                if (r["AdminNote"] != DBNull.Value) sb.AppendLine("- Ghi chú của Quản trị: " + Convert.ToString(r["AdminNote"]));
                if (hasPhoto) sb.AppendLine("- Ảnh chụp màn hình: " + baseName + ".jpg (cùng thư mục)");
                sb.AppendLine();
                sb.AppendLine("## Mô tả");
                sb.AppendLine();
                sb.AppendLine(r["Detail"] == DBNull.Value ? "(người báo không mô tả thêm – xem tiêu đề + ảnh)" : Convert.ToString(r["Detail"]));
                if (isAgent)
                {
                    sb.AppendLine();
                    sb.AppendLine("## Hồ sơ của Agent");
                    sb.AppendLine();
                    sb.AppendLine(r["Evidence"] == DBNull.Value ? "" : Convert.ToString(r["Evidence"]));
                }
                string file = Path.Combine(dir, baseName + ".md");
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
                return file;
            }
            catch (Exception ex) { Program.Log("Báo lỗi: không xuất được file BL-" + id + ": " + ex.Message); return null; }
        }

        static void RemoveExport(int id)
        {
            try
            {
                foreach (var ext in new[] { ".md", ".jpg" })
                { string f = Path.Combine(Dir(), "DaDuyet", "BL-" + id + ext); if (File.Exists(f)) File.Delete(f); }
            }
            catch (Exception ex) { Program.Log("Báo lỗi: không xóa được file BL-" + id + ": " + ex.Message); }
        }

        static void MoveToDone(int id)
        {
            try
            {
                string from = Path.Combine(Dir(), "DaDuyet"), to = Path.Combine(Dir(), "DaXong"); Directory.CreateDirectory(to);
                foreach (var ext in new[] { ".md", ".jpg" })
                {
                    string f = Path.Combine(from, "BL-" + id + ext), g = Path.Combine(to, "BL-" + id + ext);
                    if (File.Exists(f)) { if (File.Exists(g)) File.Delete(g); File.Move(f, g); }
                }
            }
            catch (Exception ex) { Program.Log("Báo lỗi: không chuyển được file BL-" + id + ": " + ex.Message); }
        }
    }
}
