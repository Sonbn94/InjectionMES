using System;
using System.Collections.Generic;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Phân quyền theo chức năng (trang) + bật/tắt chức năng (18/11/2026).
    /// Cấu hình lưu ở dbo.WebSetting (Name = 'Access', Value = JSON); chưa có bảng / chưa lưu => quyền mặc định như cũ.
    /// Server kiểm tra ở mọi API gắn với một chức năng (RouteMap): GET cần quyền Xem, lệnh ghi cần quyền Sửa.
    /// Quản trị luôn được dùng mọi chức năng đang BẬT; Người dùng / Nhật ký / Phân quyền chỉ Quản trị, không tắt được.
    /// </summary>
    internal static class Access
    {
        internal class PageDef
        {
            public string Id, Title, EditNote;
            public Role View;
            public Role? Edit;
            public bool OfficeView, OfficeEdit;
        }

        static PageDef P(string id, string title, Role view, Role? edit, string editNote = null, bool ov = false, bool oe = false)
        { return new PageDef { Id = id, Title = title, View = view, Edit = edit, EditNote = editNote, OfficeView = ov || oe, OfficeEdit = oe }; }

        /// <summary>Các chức năng cấu hình được (thứ tự = menu). Mặc định giống phân quyền cũ + gói Kế hoạch &amp; Báo cáo cho Văn phòng (Office).</summary>
        public static readonly PageDef[] Pages =
        {
            P("overview", "Tổng quan xưởng", Role.Viewer, null, ov: true),
            P("lookup", "Tra cứu thông số", Role.Viewer, null),
            P("changes", "Thay đổi thông số", Role.Viewer, null),
            P("cond", "Điều kiện đúc", Role.Viewer, Role.Engineer, "lưu điều kiện, đặt chuẩn, ghi chú"),
            P("alarms", "Cảnh báo máy", Role.Viewer, null),
            P("oee", "OEE theo ca", Role.Viewer, null, ov: true),
            P("kpiequip", "KPI Thiết bị", Role.Viewer, Role.Engineer, "nhật ký hỏng hóc & linh kiện, hồ sơ máy", ov: true),
            P("shothour", "Shot theo giờ", Role.Viewer, null, ov: true),
            P("analysis", "Phân tích sản xuất", Role.Viewer, null, ov: true),
            P("progress", "Tiến độ sản xuất", Role.Viewer, Role.Supervisor, "thêm / sửa / xóa KHSX, đọc lại file Excel", ov: true, oe: true),
            P("downtime", "Lý do dừng", Role.Supervisor, Role.Supervisor, "nhập lý do dừng", ov: true),
            P("handover", "Bàn giao ca & Trợ lý AI", Role.Viewer, Role.Supervisor, "ghi chú ca, xác nhận cảnh báo, góp ý AI", ov: true),
            P("dtshift", "Chưa gán lý do theo ca", Role.Supervisor, null, ov: true),
            P("molds", "Thay khuôn", Role.Supervisor, Role.Supervisor, "ghi lắp / tháo khuôn, xóa"),
            P("moldshot", "Shot khuôn", Role.Viewer, Role.Supervisor, "đọc bộ đếm, ghi PM, xác nhận số lệch", ov: true),
            P("checksheet", "Check sheet", Role.Viewer, Role.Supervisor, "điền, đánh dấu không áp dụng, xác nhận phiếu", ov: true),
            P("shotreport", "Báo cáo shot khách hàng", Role.Supervisor, Role.Supervisor, "tạo báo cáo, sửa phần cộng trước bộ đếm", ov: true, oe: true),
            P("rejects", "Sản phẩm lỗi", Role.Supervisor, Role.Supervisor, "nhập / xóa sản phẩm lỗi", ov: true),
            P("catalog", "Danh mục", Role.Engineer, Role.Engineer, "thêm / sửa / xóa / nhập Excel"),
            P("comm", "Giám sát truyền thông", Role.Supervisor, null),
            P("bugs", "Báo lỗi / góp ý", Role.Viewer, Role.Viewer, "gửi báo lỗi", ov: true, oe: true),
            P("install", "Cài app lên điện thoại", Role.Viewer, null, ov: true),
        };

        /// <summary>API gắn với chức năng: phương thức ("*" = GET→Xem / POST,PUT→Nhập / DELETE→Sửa-Xóa, "W" = chỉ ghi, "R" = chỉ GET, "E" = ghi cần Sửa/Xóa).
        /// Các route "E" cụ thể đặt trước route "*" cùng tiền tố.</summary>
        static readonly string[][] RouteMap =
        {
            new[] { "*", "/api/params/series", "lookup" },
            new[] { "*", "/api/params/at", "changes" },
            new[] { "E", "/api/cond/std", "cond" },
            new[] { "E", "/api/cond/note", "cond" },
            new[] { "*", "/api/cond/", "cond" },
            new[] { "*", "/api/alarms", "alarms" },
            new[] { "*", "/api/oee", "oee" },
            new[] { "E", "/api/kpiequip/targets", "kpiequip" },
            new[] { "E", "/api/kpiequip/snapshot", "kpiequip" },
            new[] { "*", "/api/kpiequip/", "kpiequip" },
            new[] { "*", "/api/shothour", "shothour" },
            new[] { "*", "/api/analysis/changeovers/", "molds|analysis" },
            new[] { "*", "/api/analysis/cycles/apply", null },
            new[] { "*", "/api/analysis/", "analysis" },
            new[] { "E", "/api/plan/delete", "progress" },
            new[] { "E", "/api/plan/match", "progress" },
            new[] { "*", "/api/plan/", "progress" },
            new[] { "*", "/api/downtime/unassigned", "dtshift" },
            new[] { "E", "/api/downtime/clear", "downtime" },
            new[] { "*", "/api/downtime", "downtime" },
            new[] { "*", "/api/agent/ask", null },
            new[] { "*", "/api/agent/chat", null },
            new[] { "*", "/api/agent/logs", null },
            new[] { "E", "/api/agent/outbox/ack", "handover" },
            new[] { "E", "/api/agent/task/close", "handover" },
            new[] { "*", "/api/agent/", "handover" },
            new[] { "W", "/api/moldchanges", "molds" },
            new[] { "E", "/api/moldshot/confirm/", "moldshot" },
            new[] { "*", "/api/moldshot", "moldshot" },
            new[] { "*", "/api/moldstamp", "moldshot" },
            new[] { "E", "/api/checksheet/slot/na", "checksheet" },
            new[] { "E", "/api/checksheet/slot/confirm", "checksheet" },
            new[] { "E", "/api/checksheet/actions/", "checksheet" },
            new[] { "*", "/api/checksheet/", "checksheet" },
            new[] { "E", "/api/shotreport/offset", "shotreport" },
            new[] { "*", "/api/shotreport/", "shotreport" },
            new[] { "*", "/api/rejects", "rejects" },
            new[] { "*", "/api/catalog/", "catalog" },
            new[] { "*", "/api/crew/current", null },
            new[] { "*", "/api/molds/tag-", "catalog" },
            new[] { "E", "/api/qr/assign", "catalog" },
            new[] { "*", "/api/comm/", "comm" },
            new[] { "*", "/api/bugs", "bugs" },
            // 03/12/2026 (D2.1): API còn sót. "a|b" = được nếu có quyền một trong các chức năng (API dùng chung nhiều trang).
            // Không map /api/moldcounter/summary|needread|overshot|expect (Tổng quan / Thay khuôn dùng cho mọi người).
            new[] { "*", "/api/runitem", "progress|molds" },
            new[] { "*", "/api/moldcounter/ocr", "moldshot|molds" },
            new[] { "*", "/api/moldcounter/photo", "moldshot|molds" },
            // /api/moldcounter/dataset (Admin) và POST /api/molds/ocr-key (Admin) KHÔNG map: route thuộc trang bỏ qua MinRole của route.
            new[] { "R", "/api/molds/ocr-", "catalog" },       // "R" = chỉ GET (ocr-config); POST ocr-key là của Quản trị
            new[] { "*", "/api/overview/plan", "overview|progress" },
        };

        internal enum AccessAction { View, Create, Edit }

        internal class Cfg
        {
            public bool On = true;
            public HashSet<Role> View = new HashSet<Role>(), Create = new HashSet<Role>(), Edit = new HashSet<Role>();
            public HashSet<string> ViewUsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> CreateUsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> EditUsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        static readonly object _lock = new object();
        static Dictionary<string, Cfg> _cache;
        static DateTime _loaded;

        static IEnumerable<Role> From(Role min) { return Enum.GetValues(typeof(Role)).Cast<Role>().Where(r => r != Role.Office && r >= min); }

        static Dictionary<string, Cfg> Defaults()
        {
            var d = new Dictionary<string, Cfg>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Pages)
            {
                var c = new Cfg();
                foreach (var r in From(p.View)) c.View.Add(r);
                if (p.Edit.HasValue)
                    foreach (var r in From(p.Edit.Value)) { c.Create.Add(r); c.Edit.Add(r); }
                if (p.OfficeView || p.OfficeEdit) c.View.Add(Role.Office);
                if (p.OfficeEdit && p.Edit.HasValue) { c.Create.Add(Role.Office); c.Edit.Add(Role.Office); }
                d[p.Id] = c;
            }
            return d;
        }

        /// <summary>Cấu hình hiện hành (nhớ 15 giây). Lỗi đọc (chưa có bảng) => mặc định.</summary>
        public static Dictionary<string, Cfg> Current
        {
            get
            {
                lock (_lock)
                {
                    if (_cache != null && (DateTime.Now - _loaded).TotalSeconds < 15) return _cache;
                    var d = Defaults();
                    try
                    {
                        var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'Access'") as string;
                        if (!string.IsNullOrEmpty(v)) Merge(d, MiniJson.Parse(v) as Dictionary<string, object>);
                    }
                    catch (Exception) { /* chưa cài 19_PhanQuyen.sql – dùng mặc định */ }
                    _cache = d; _loaded = DateTime.Now;
                    return d;
                }
            }
        }

        static HashSet<Role> Roles(object o)
        {
            var s = new HashSet<Role>();
            var list = o as List<object>;
            if (list != null)
                foreach (var x in list)
                {
                    Role r;
                    if (x is string && Enum.TryParse((string)x, true, out r) && r != Role.Admin) s.Add(r);
                }
            s.Add(Role.Admin);
            return s;
        }

        static HashSet<string> Users(object o)
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var a = o as List<object>;
            if (a != null)
                foreach (var x in a)
                {
                    string u = Convert.ToString(x ?? "").Trim();
                    if (u != "") s.Add(u);
                }
            return s;
        }

        static List<string> UserNames(HashSet<string> s) { return s.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(); }

        /// <summary>Ghép cấu hình đã lưu { "pages": { "lookup": { "on": true, "view": [...], "edit": [...], "viewUsers": [...], "editUsers": [...] } } } vào mặc định.</summary>
        static void Merge(Dictionary<string, Cfg> d, Dictionary<string, object> j)
        {
            var pages = j == null ? null : MiniJson.Obj(j, "pages");
            if (pages == null) return;
            foreach (var p in Pages)
            {
                object o;
                if (!pages.TryGetValue(p.Id, out o)) continue;
                var x = o as Dictionary<string, object>;
                if (x == null) continue;
                var c = d[p.Id];
                object on;
                if (x.TryGetValue("on", out on) && on is bool) c.On = (bool)on;
                if (x.ContainsKey("view")) c.View = Roles(x["view"]);
                if (x.ContainsKey("edit")) c.Edit = p.Edit.HasValue ? Roles(x["edit"]) : new HashSet<Role>();
                if (x.ContainsKey("create")) c.Create = p.Edit.HasValue ? Roles(x["create"]) : new HashSet<Role>();
                else c.Create = p.Edit.HasValue ? new HashSet<Role>(c.Edit) : new HashSet<Role>();     // tương thích ngược JSON cũ chưa có 'create'
                foreach (var r in c.Edit) c.Create.Add(r);        // được sửa/xóa thì phải được nhập
                foreach (var r in c.Create) c.View.Add(r);        // được nhập thì phải được xem
                if (x.ContainsKey("viewUsers")) c.ViewUsers = Users(x["viewUsers"]);
                if (x.ContainsKey("editUsers")) c.EditUsers = p.Edit.HasValue ? Users(x["editUsers"]) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (x.ContainsKey("createUsers")) c.CreateUsers = p.Edit.HasValue ? Users(x["createUsers"]) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                else c.CreateUsers = p.Edit.HasValue ? new HashSet<string>(c.EditUsers, StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var u in c.EditUsers) c.CreateUsers.Add(u);
                foreach (var u in c.CreateUsers) c.ViewUsers.Add(u);
            }
        }

        /// <summary>Mã chức năng và mức quyền cần thiết của một API (null = API dùng chung, chỉ kiểm tra quyền gốc).</summary>
        public static string PageForRoute(string method, string path, out AccessAction action)
        {
            action = AccessAction.View;
            foreach (var m in RouteMap)
            {
                if ((m[0] == "W" || m[0] == "E") && method == "GET") continue;
                if (m[0] == "R" && method != "GET") continue;
                if (PathMatch(path, m[1]))
                {
                    if (method == "GET") action = AccessAction.View;
                    else if (m[0] == "E" || string.Equals(method, "DELETE", StringComparison.OrdinalIgnoreCase)) action = AccessAction.Edit;
                    else action = AccessAction.Create;
                    return m[2];
                }
            }
            return null;
        }

        public static string PageForRoute(string method, string path)
        {
            AccessAction a;
            return PageForRoute(method, path, out a);
        }

        /// <summary>Khớp tiền tố theo đoạn (03/12/2026, D2.2): mẫu kết thúc '/' hoặc '-' = khớp tiền tố; còn lại phải bằng đúng mẫu hoặc ký tự kế tiếp là '/'.</summary>
        internal static bool PathMatch(string path, string pat)
        {
            if (!path.StartsWith(pat, StringComparison.OrdinalIgnoreCase)) return false;
            char last = pat[pat.Length - 1];
            if (last == '/' || last == '-') return true;
            return path.Length == pat.Length || path[pat.Length] == '/';
        }

        public static bool Allowed(string page, AccessAction action, Role role, string userName = null)
        {
            if (page.IndexOf('|') >= 0)          // nhiều chức năng cùng dùng API: đủ quyền một trong số đó
            {
                foreach (var one in page.Split('|')) if (Allowed(one, action, role, userName)) return true;
                return false;
            }
            Cfg c;
            if (!Current.TryGetValue(page, out c)) return role == Role.Admin;
            if (!c.On) return false;
            if (role == Role.Admin) return true;
            if (action == AccessAction.View)
                return c.View.Contains(role) || (!string.IsNullOrEmpty(userName) && c.ViewUsers.Contains(userName));
            if (action == AccessAction.Create)
                return c.Create.Contains(role) || (!string.IsNullOrEmpty(userName) && c.CreateUsers.Contains(userName));
            return c.Edit.Contains(role) || (!string.IsNullOrEmpty(userName) && c.EditUsers.Contains(userName));
        }

        public static bool Allowed(string page, string method, Role role, string userName = null)
        {
            AccessAction act = method == "GET" ? AccessAction.View
                : string.Equals(method, "DELETE", StringComparison.OrdinalIgnoreCase) ? AccessAction.Edit
                : AccessAction.Create;
            return Allowed(page, act, role, userName);
        }

        public static void RequireEdit(string page, Ctx c, string msg = null)
        {
            if (c.Session == null || !Allowed(page, AccessAction.Edit, c.Session.Role, c.Session.UserName))
                throw new ApiException(403, msg ?? "Tài khoản chỉ có quyền Nhập mới, không có quyền Sửa / Xóa ở chức năng này.");
        }

        static List<string> Names(HashSet<Role> s) { return s.OrderBy(r => r).Select(r => r.ToString()).ToList(); }

        /// <summary>GET /api/access – mọi người đăng nhập (để web ẩn/hiện menu). Quản trị nhận thêm danh sách người dùng để phân quyền theo tên.</summary>
        public static object Get(Ctx c)
        {
            var cur = Current;
            var list = new List<object>();
            foreach (var p in Pages)
            {
                var x = cur[p.Id];
                list.Add(Json.Obj("id", p.Id, "title", p.Title, "on", x.On,
                    "view", Names(x.View), "create", Names(x.Create), "edit", Names(x.Edit),
                    "viewUsers", UserNames(x.ViewUsers), "createUsers", UserNames(x.CreateUsers), "editUsers", UserNames(x.EditUsers),
                    "hasEdit", p.Edit.HasValue, "editNote", p.EditNote,
                    "defView", p.View.ToString(), "defEdit", p.Edit.HasValue ? p.Edit.Value.ToString() : null));
            }
            var res = Json.Obj("pages", list);
            if (c.Session != null && c.Session.Role == Role.Admin)
            {
                res["users"] = Sql.Query("SELECT UserName, FullName, Role FROM dbo.AppUser WHERE Active = 1 AND Role <> N'Admin' ORDER BY FullName, UserName");
            }
            return res;
        }

        /// <summary>POST /api/access – Quản trị lưu cấu hình. body { pages: [ { id, on, view, edit, viewUsers, editUsers } ] } hoặc { reset: true }.</summary>
        public static object Save(Ctx c)
        {
            object reset;
            string json;
            if (c.Body.TryGetValue("reset", out reset) && reset is bool && (bool)reset) json = null;
            else
            {
                var arr = c.Body.ContainsKey("pages") ? c.Body["pages"] as List<object> : null;
                if (arr == null) throw new ApiException(400, "Thiếu danh sách chức năng.");
                var d = Defaults();
                var pages = new Dictionary<string, object>();
                foreach (var o in arr)
                {
                    var x = o as Dictionary<string, object>;
                    if (x == null) continue;
                    string id = MiniJson.Str(x, "id", "");
                    var def = Pages.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (def == null) continue;
                    var view = Roles(x.ContainsKey("view") ? x["view"] : null);
                    var edit = def.Edit.HasValue ? Roles(x.ContainsKey("edit") ? x["edit"] : null) : new HashSet<Role>();
                    var create = def.Edit.HasValue ? Roles(x.ContainsKey("create") ? x["create"] : (x.ContainsKey("edit") ? x["edit"] : null)) : new HashSet<Role>();
                    foreach (var r in edit) create.Add(r);
                    foreach (var r in create) view.Add(r);
                    var viewUsers = Users(x.ContainsKey("viewUsers") ? x["viewUsers"] : null);
                    var editUsers = def.Edit.HasValue ? Users(x.ContainsKey("editUsers") ? x["editUsers"] : null) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var createUsers = def.Edit.HasValue ? Users(x.ContainsKey("createUsers") ? x["createUsers"] : (x.ContainsKey("editUsers") ? x["editUsers"] : null)) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var u in editUsers) createUsers.Add(u);
                    foreach (var u in createUsers) viewUsers.Add(u);
                    object on;
                    var po = Json.Obj("on", !(x.TryGetValue("on", out on) && on is bool) || (bool)on, "view", Names(view), "create", Names(create), "edit", Names(edit));
                    if (viewUsers.Count > 0) po["viewUsers"] = UserNames(viewUsers);
                    if (createUsers.Count > 0) po["createUsers"] = UserNames(createUsers);
                    if (editUsers.Count > 0) po["editUsers"] = UserNames(editUsers);
                    pages[def.Id] = po;
                }
                json = Json.Write(Json.Obj("officeInit", true, "pages", pages));
            }
            try
            {
                if (json == null) Sql.Exec("DELETE dbo.WebSetting WHERE Name = N'Access'");
                else Sql.Exec(
                    "UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'Access'; " +
                    "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'Access', @v, SYSDATETIME(), @u);",
                    "@v", json, "@u", c.Session.UserName);
            }
            catch (System.Data.SqlClient.SqlException ex)
            {
                Program.Log("Phân quyền: không lưu được: " + ex.Message);   // 03/12/2026: không đưa lỗi SQL ra trình duyệt
                throw new ApiException(500, "Chưa lưu được – cần chạy Database\\19_PhanQuyen.sql (xem nhật ký máy chủ).");
            }
            lock (_lock) _cache = null;
            Sql.Audit(c.Session.UserName, c.Client, "Phân quyền", json == null ? "Trả về mặc định" : json);
            return Get(c);
        }

        /// <summary>Đồng bộ tên đăng nhập trong cấu hình phân quyền riêng (WebSetting 'Access') khi đổi tên hoặc xóa user.</summary>
        internal static void RenameOrRemoveUser(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName)) return;
            try
            {
                object rawObj = Sql.Scalar("SELECT Value FROM dbo.WebSetting WHERE Name = N'Access'");
                if (rawObj == null || rawObj == DBNull.Value) return;
                string raw = Convert.ToString(rawObj);
                if (string.IsNullOrWhiteSpace(raw)) return;
                var root = MiniJson.Parse(raw) as Dictionary<string, object>;
                if (root == null) return;
                object po;
                if (!root.TryGetValue("pages", out po) || !(po is Dictionary<string, object>)) return;
                var pages = (Dictionary<string, object>)po;
                bool changed = false;
                string[] keys = { "viewUsers", "createUsers", "editUsers" };
                foreach (var kv in pages)
                {
                    var p = kv.Value as Dictionary<string, object>;
                    if (p == null) continue;
                    foreach (var k in keys)
                    {
                        object arrObj;
                        if (!p.TryGetValue(k, out arrObj) || !(arrObj is List<object>)) continue;
                        var arr = (List<object>)arrObj;
                        var next = new List<object>();
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        bool listChanged = false;
                        foreach (var item in arr)
                        {
                            string u = item == null ? "" : item.ToString().Trim();
                            if (u.Length == 0) continue;
                            if (string.Equals(u, oldName, StringComparison.OrdinalIgnoreCase))
                            {
                                listChanged = true;
                                if (!string.IsNullOrWhiteSpace(newName) && seen.Add(newName)) next.Add(newName);
                            }
                            else if (seen.Add(u))
                            {
                                next.Add(u);
                            }
                        }
                        if (listChanged)
                        {
                            changed = true;
                            if (next.Count > 0) p[k] = next;
                            else p.Remove(k);
                        }
                    }
                }
                if (!changed) return;
                Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME() WHERE Name = N'Access'", "@v", Json.Write(root));
                lock (_lock) _cache = null;
            }
            catch (Exception ex)
            {
                Program.Log("Phân quyền: lỗi đồng bộ đổi/xóa user (" + oldName + "): " + ex.Message);
            }
        }
    }
}
