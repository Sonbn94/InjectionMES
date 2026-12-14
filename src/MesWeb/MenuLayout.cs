using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Menu &amp; tiêu đề (27/11/2026): Quản trị đổi tên nhóm / trang, biểu tượng, thứ tự, chuyển trang giữa các nhóm, tạo nhóm mới.
    /// Lưu cả bố cục ở dbo.WebSetting 'Menu' = { hubs: [ { id, title, icon, custom, pages: [id…] } ], pages: { id: { title, short, icon } } }.
    /// Máy chủ chỉ kiểm tra kích thước / ký tự; trình duyệt ghép với danh sách trang trong app.js (trang mới của bản cập nhật tự vào nhóm mặc định).
    /// </summary>
    internal static class MenuLayoutApi
    {
        static readonly Regex IdRe = new Regex("^[A-Za-z0-9_]{1,40}$", RegexOptions.Compiled), IconRe = new Regex("^[a-z0-9-]{0,50}$", RegexOptions.Compiled);

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/menu", Role.Viewer, c => Load());
            w.Map("POST", "/api/menu", Role.Admin, Save);
        }

        static object Load()
        {
            try
            {
                var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'Menu'") as string;
                var j = string.IsNullOrEmpty(v) ? null : MiniJson.Parse(v) as Dictionary<string, object>;
                if (j != null) return j;
            }
            catch (Exception ex) { Program.Log("[WARN] MenuLayout.Load: lỗi đọc cấu hình Menu – " + ex.Message); }
            return Json.Obj();
        }

        static string Txt(Dictionary<string, object> d, string k, int max)
        {
            string s = MiniJson.Str(d, k, "").Trim();
            if (s.Any(ch => char.IsControl(ch))) throw new ApiException(400, "Tên có ký tự không hợp lệ.");
            return s.Length > max ? s.Substring(0, max) : s;
        }

        static object Save(Ctx c)
        {
            object reset;
            if (c.Body.TryGetValue("reset", out reset) && reset is bool && (bool)reset)
            {
                Sql.Exec("DELETE dbo.WebSetting WHERE Name = N'Menu'");
                c.Audit("Menu: trả về mặc định");
                return Load();
            }
            var hubsIn = c.Body.ContainsKey("hubs") ? c.Body["hubs"] as List<object> : null;
            if (hubsIn == null || hubsIn.Count == 0 || hubsIn.Count > 30) throw new ApiException(400, "Danh sách nhóm không hợp lệ.");
            var hubs = new List<object>(); var ids = new HashSet<string>(); var seenPages = new HashSet<string>();
            foreach (var o in hubsIn)
            {
                var x = o as Dictionary<string, object>; if (x == null) continue;
                string id = MiniJson.Str(x, "id", ""), title = Txt(x, "title", 60), icon = MiniJson.Str(x, "icon", "");
                if (!IdRe.IsMatch(id) || !ids.Add(id)) throw new ApiException(400, "Mã nhóm không hợp lệ hoặc trùng.");
                if (title == "") throw new ApiException(400, "Tên nhóm không được để trống.");
                if (!IconRe.IsMatch(icon)) throw new ApiException(400, "Tên biểu tượng không hợp lệ.");
                object cu; bool custom = x.TryGetValue("custom", out cu) && cu is bool && (bool)cu;
                if (custom && !id.StartsWith("c_")) throw new ApiException(400, "Mã nhóm tự tạo phải bắt đầu bằng c_.");
                var pg = new List<object>();
                var arr = x.ContainsKey("pages") ? x["pages"] as List<object> : null;
                if (arr != null) foreach (var p in arr) { string pid = Convert.ToString(p); if (IdRe.IsMatch(pid) && seenPages.Add(pid) && pg.Count < 80) pg.Add(pid); }
                hubs.Add(Json.Obj("id", id, "title", title, "icon", icon, "custom", custom, "pages", pg));
            }
            var pages = new Dictionary<string, object>();
            var pin = c.Body.ContainsKey("pages") ? c.Body["pages"] as Dictionary<string, object> : null;
            if (pin != null)
                foreach (var kv in pin.Take(200))
                {
                    var x = kv.Value as Dictionary<string, object>; if (x == null || !IdRe.IsMatch(kv.Key)) continue;
                    string t = Txt(x, "title", 80), s = Txt(x, "short", 40), icon = MiniJson.Str(x, "icon", "");
                    if (!IconRe.IsMatch(icon)) throw new ApiException(400, "Tên biểu tượng không hợp lệ.");
                    var e = Json.Obj(); if (t != "") e["title"] = t; if (s != "") e["short"] = s; if (icon != "") e["icon"] = icon;
                    if (e.Count > 0) pages[kv.Key] = e;
                }
            string json = Json.Write(Json.Obj("hubs", hubs, "pages", pages));
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'Menu'; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'Menu', @v, SYSDATETIME(), @u);", "@v", json, "@u", c.Session.UserName);
            c.Audit("Menu: lưu bố cục", hubs.Count + " nhóm, " + pages.Count + " trang đổi tên / biểu tượng");
            return Load();
        }
    }
}
