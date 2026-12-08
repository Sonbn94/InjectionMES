using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Check sheet điện tử (23/11/2026, specs\002-electronic-checksheet): mẫu tùy chỉnh (phiên bản bất biến), điền theo cột (ngày / ca / khung giờ),
    /// ảnh bắt buộc theo hạng mục (tải riêng từng ảnh, có dấu ngày giờ), số đo tự đánh giá OK / NG, bảng tháng, xác nhận / khóa, thông báo.
    /// Bảng: Database\28_CheckSheet.sql.
    /// </summary>
    internal static class CheckSheetApi
    {
        // ================================================================== định nghĩa mẫu (JSON bất biến)
        internal class Slot { public string Key, Label, Due = "08:00"; public bool NextDay; public int Grace = 60, OpenBefore = 120; }
        internal class Sym { public string Code, Label; public bool Abnormal; }
        internal class Item
        {
            public string Key, Group, Text, Std, Method, Type = "sym", Unit, Photo = "none", Note = "none";
            public List<Sym> Syms = new List<Sym>(); public double? Min, Max; public bool Optional;
        }
        internal class Def { public List<Slot> Slots = new List<Slot>(); public List<Item> Items = new List<Item>(); public bool NotifyNg = true, NotifyLate = true; public string Trigger = ""; }
        class Tpl
        {
            public int Id, CurrentVerId; public string Code, Name, DocCode, Kind, FillRole, ConfirmRole; public bool Active; public string TargetList; public int Sort;
        }

        const int MaxSlots = 24, MaxItems = 120, MaxSyms = 12, MaxPhotosPerItem = 3, MaxDefBytes = 100 * 1024;
        static readonly Regex KeyRx = new Regex("^[A-Za-z0-9_]{1,20}$");
        static readonly string[] Kinds = { "Machine", "Mold", "Line", "Other" };

        static string Str(Dictionary<string, object> d, string k, int max, string def = null)
        {
            var s = MiniJson.Str(d, k, def); if (s == null) return def; s = s.Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }
        static bool Bool(Dictionary<string, object> d, string k, bool def)
        { object o; return d != null && d.TryGetValue(k, out o) && o is bool ? (bool)o : def; }
        static double? NumOrNull(Dictionary<string, object> d, string k)
        {
            object o; if (d == null || !d.TryGetValue(k, out o) || o == null) return null;
            if (o is string) { double v; return double.TryParse(((string)o).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : (double?)null; }
            try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { return null; }
        }

        /// <summary>Kiểm tra + chuẩn hóa định nghĩa mẫu từ trang cài đặt; trả JSON chuẩn. Lỗi → ApiException 400 (nói rõ chỗ sai).</summary>
        internal static string NormalizeDef(Dictionary<string, object> raw)
        {
            if (raw == null) throw new ApiException(400, "Thiếu nội dung mẫu.");
            var slots = MiniJson.Arr(raw, "slots") ?? new List<object>(); var items = MiniJson.Arr(raw, "items") ?? new List<object>();
            if (slots.Count < 1) throw new ApiException(400, "Mẫu cần ít nhất 1 cột (ngày / ca / khung giờ).");
            if (slots.Count > MaxSlots) throw new ApiException(400, "Tối đa " + MaxSlots + " cột.");
            if (items.Count < 1) throw new ApiException(400, "Mẫu cần ít nhất 1 hạng mục.");
            if (items.Count > MaxItems) throw new ApiException(400, "Tối đa " + MaxItems + " hạng mục.");
            var outSlots = new List<object>(); var keys = new HashSet<string>(); int n = 0;
            foreach (var o in slots) { var d = o as Dictionary<string, object>; string k = d == null ? null : Str(d, "key", 20); if (k != null && Regex.IsMatch(k, @"^s(\d+)$")) n = Math.Max(n, int.Parse(k.Substring(1))); }
            foreach (var o in slots)
            {
                var d = o as Dictionary<string, object>; if (d == null) throw new ApiException(400, "Cột không hợp lệ.");
                string key = Str(d, "key", 20); if (string.IsNullOrEmpty(key)) key = "s" + (++n);
                if (!KeyRx.IsMatch(key) || !keys.Add(key)) throw new ApiException(400, "Mã cột không hợp lệ hoặc trùng: " + key);
                string label = Str(d, "label", 40); if (string.IsNullOrEmpty(label)) throw new ApiException(400, "Mỗi cột cần có tên (ví dụ Ngày, Đêm, 9h).");
                string due = Str(d, "due", 5, "08:00"); TimeSpan ts;
                if (!TimeSpan.TryParseExact(due, "hh\\:mm", CultureInfo.InvariantCulture, out ts)) throw new ApiException(400, "Giờ hạn của cột \"" + label + "\" phải dạng HH:mm.");
                int grace = (int)Math.Max(0, Math.Min(720, MiniJson.Num(d, "grace", 60))), open = (int)Math.Max(0, Math.Min(1440, MiniJson.Num(d, "openBefore", 120)));
                outSlots.Add(Json.Obj("key", key, "label", label, "due", due, "nextDay", Bool(d, "nextDay", false), "grace", grace, "openBefore", open));
            }
            var outItems = new List<object>(); var ik = new HashSet<string>(); n = 0;
            foreach (var o in items) { var d = o as Dictionary<string, object>; string k = d == null ? null : Str(d, "key", 20); if (k != null && Regex.IsMatch(k, @"^i(\d+)$")) n = Math.Max(n, int.Parse(k.Substring(1))); }
            foreach (var o in items)
            {
                var d = o as Dictionary<string, object>; if (d == null) throw new ApiException(400, "Hạng mục không hợp lệ.");
                string key = Str(d, "key", 20); if (string.IsNullOrEmpty(key)) key = "i" + (++n);
                if (!KeyRx.IsMatch(key) || !ik.Add(key)) throw new ApiException(400, "Mã hạng mục không hợp lệ hoặc trùng: " + key);
                string text = Str(d, "text", 300); if (string.IsNullOrEmpty(text)) throw new ApiException(400, "Mỗi hạng mục cần có nội dung kiểm tra.");
                string type = Str(d, "type", 5, "sym"); if (type != "sym" && type != "num" && type != "text") throw new ApiException(400, "Kiểu kết quả không hợp lệ: " + text);
                string photo = Str(d, "photo", 10, "none"); if (photo != "none" && photo != "always" && photo != "abnormal") photo = "none";
                string note = Str(d, "note", 10, "none"); if (note != "none" && note != "abnormal") note = "none";
                var syms = new List<object>();
                if (type == "sym")
                {
                    var sl = MiniJson.Arr(d, "symbols") ?? new List<object>();
                    if (sl.Count < 1 || sl.Count > MaxSyms) throw new ApiException(400, "Hạng mục \"" + text + "\" cần 1–" + MaxSyms + " ký hiệu kết quả.");
                    var codes = new HashSet<string>();
                    foreach (var so in sl)
                    {
                        var sd = so as Dictionary<string, object>; string code = sd == null ? null : Str(sd, "code", 4);
                        if (string.IsNullOrEmpty(code) || !codes.Add(code)) throw new ApiException(400, "Ký hiệu trống hoặc trùng ở hạng mục \"" + text + "\".");
                        syms.Add(Json.Obj("code", code, "label", Str(sd, "label", 30, code), "abnormal", Bool(sd, "abnormal", false)));
                    }
                }
                double? min = type == "num" ? NumOrNull(d, "min") : null, max = type == "num" ? NumOrNull(d, "max") : null;
                if (min.HasValue && max.HasValue && min > max) throw new ApiException(400, "Giới hạn dưới lớn hơn giới hạn trên ở hạng mục \"" + text + "\".");
                outItems.Add(Json.Obj("key", key, "group", Str(d, "group", 60, ""), "text", text, "std", Str(d, "std", 300, ""), "method", Str(d, "method", 100, ""),
                    "type", type, "symbols", syms, "unit", Str(d, "unit", 12, ""), "min", min, "max", max, "photo", photo, "note", note, "optional", Bool(d, "optional", false)));
            }
            var nt = MiniJson.Obj(raw, "notify");
            var outDef = Json.Obj("slots", outSlots, "items", outItems, "notify", Json.Obj("onAbnormal", Bool(nt, "onAbnormal", true), "onLate", Bool(nt, "onLate", true)));
            if (Str(raw, "trigger", 12, "") == "moldchange") outDef["trigger"] = "moldchange";
            string json = Json.Write(outDef);
            if (Encoding.UTF8.GetByteCount(json) > MaxDefBytes) throw new ApiException(400, "Mẫu quá lớn.");
            return json;
        }

        internal static Def ParseDef(string json)
        {
            var d = new Def();
            var j = MiniJson.Parse(json) as Dictionary<string, object>; if (j == null) return d;
            foreach (var o in MiniJson.Arr(j, "slots") ?? new List<object>())
            {
                var s = o as Dictionary<string, object>; if (s == null) continue;
                d.Slots.Add(new Slot { Key = MiniJson.Str(s, "key", ""), Label = MiniJson.Str(s, "label", ""), Due = MiniJson.Str(s, "due", "08:00"), NextDay = Bool(s, "nextDay", false),
                                       Grace = (int)MiniJson.Num(s, "grace", 60), OpenBefore = (int)MiniJson.Num(s, "openBefore", 120) });
            }
            foreach (var o in MiniJson.Arr(j, "items") ?? new List<object>())
            {
                var s = o as Dictionary<string, object>; if (s == null) continue;
                var it = new Item { Key = MiniJson.Str(s, "key", ""), Group = MiniJson.Str(s, "group", ""), Text = MiniJson.Str(s, "text", ""), Std = MiniJson.Str(s, "std", ""), Method = MiniJson.Str(s, "method", ""),
                                    Type = MiniJson.Str(s, "type", "sym"), Unit = MiniJson.Str(s, "unit", ""), Photo = MiniJson.Str(s, "photo", "none"), Note = MiniJson.Str(s, "note", "none"),
                                    Min = NumOrNull(s, "min"), Max = NumOrNull(s, "max"), Optional = Bool(s, "optional", false) };
                foreach (var so in MiniJson.Arr(s, "symbols") ?? new List<object>())
                { var sd = so as Dictionary<string, object>; if (sd != null) it.Syms.Add(new Sym { Code = MiniJson.Str(sd, "code", ""), Label = MiniJson.Str(sd, "label", ""), Abnormal = Bool(sd, "abnormal", false) }); }
                d.Items.Add(it);
            }
            var nt = MiniJson.Obj(j, "notify"); d.NotifyNg = Bool(nt, "onAbnormal", true); d.NotifyLate = Bool(nt, "onLate", true); d.Trigger = MiniJson.Str(j, "trigger", "") ?? "";
            return d;
        }

        // ================================================================== thời gian: ngày làm việc, hạn, cửa sổ điền
        static DateTime DueAt(DateTime workDate, Slot s)
        {
            TimeSpan t; TimeSpan.TryParseExact(s.Due ?? "08:00", "hh\\:mm", CultureInfo.InvariantCulture, out t);
            return workDate.Date.AddDays(s.NextDay ? 1 : 0).Add(t);
        }
        static DateTime GraceEnd(DateTime workDate, Slot s) { return DueAt(workDate, s).AddMinutes(s.Grace); }
        static DateTime OpenFrom(DateTime workDate, Slot s) { return DueAt(workDate, s).AddMinutes(-s.OpenBefore); }
        static DateTime BuEnd(DateTime workDate) { return workDate.Date.AddDays(2); }           // hết ngày làm việc kế tiếp

        /// <summary>Ngày làm việc mặc định lúc mở: hôm nay nếu có cột đang trong cửa sổ điền; không thì hôm qua nếu có; không thì hôm nay.</summary>
        static DateTime DefaultDate(Def def, DateTime now)
        {
            foreach (var d in new[] { now.Date, now.Date.AddDays(-1) })
                if (def.Slots.Any(s => now >= OpenFrom(d, s) && now <= GraceEnd(d, s))) return d;
            return now.Date;
        }

        // ================================================================== truy cập mẫu / phiếu
        static bool? _installed; static DateTime _checked;
        internal static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _checked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Sql.Scalar("SELECT OBJECT_ID(N'dbo.CsSheet')") is int; } catch { _installed = false; }
            _checked = DateTime.Now; return _installed.Value;
        }
        static void NeedInstalled() { if (!Installed()) throw new ApiException(503, "Chưa cài Database\\28_CheckSheet.sql."); }

        static Role RoleOf(string s) { Role r; return Enum.TryParse(s, out r) ? r : Role.Admin; }
        static Tpl ReadTpl(DataRow r)
        {
            return new Tpl { Id = Convert.ToInt32(r["Id"]), Code = (string)r["Code"], Name = (string)r["Name"], DocCode = r["DocCode"] as string, Kind = (string)r["TargetKind"],
                             TargetList = r["TargetList"] as string, FillRole = (string)r["FillRole"], ConfirmRole = (string)r["ConfirmRole"], Active = Convert.ToBoolean(r["Active"]),
                             CurrentVerId = r["CurrentVerId"] is DBNull ? 0 : Convert.ToInt32(r["CurrentVerId"]), Sort = Convert.ToInt32(r["Sort"]) };
        }
        static Tpl LoadTpl(int id)
        {
            var t = Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Id = @i", "@i", id);
            if (t.Rows.Count == 0) throw new ApiException(404, "Không có loại check sheet này.");
            return ReadTpl(t.Rows[0]);
        }
        static string VerJson(int verId)
        {
            var s = Sql.Scalar("SELECT Definition FROM dbo.CsTemplateVer WHERE Id = @i", "@i", verId) as string;
            if (s == null) throw new ApiException(500, "Thiếu phiên bản mẫu.");
            return s;
        }
        static List<object> TargetListOf(Tpl t)
        { try { return string.IsNullOrEmpty(t.TargetList) ? new List<object>() : (MiniJson.Parse(t.TargetList) as List<object>) ?? new List<object>(); } catch { return new List<object>(); } }

        class Target { public string Key, Label; public int? Id; }
        static Target ResolveTarget(Tpl t, string target)
        {
            if (string.IsNullOrWhiteSpace(target)) throw new ApiException(400, "Chọn đối tượng cần kiểm tra.");
            var list = TargetListOf(t);
            if (t.Kind == "Machine" || t.Kind == "Mold")
            {
                int id; if (!int.TryParse(target, out id)) throw new ApiException(400, "Đối tượng không hợp lệ.");
                if (t.Kind == "Machine")
                {
                    if (list.Count > 0 && !list.Any(x => Convert.ToString(x) == id.ToString())) throw new ApiException(400, "Máy này không thuộc loại check sheet này.");
                    var r = Sql.Query("SELECT Code FROM dbo.Machine WHERE MachineId = @i", "@i", id);
                    if (r.Rows.Count == 0) throw new ApiException(400, "Máy không tồn tại.");
                    return new Target { Key = "M" + id, Id = id, Label = (string)r.Rows[0][0] };
                }
                var m = Sql.Query("SELECT " + Api.MoldNameSqlPublic + " FROM dbo.Mold md WHERE md.MoldId = @i", "@i", id);
                if (m.Rows.Count == 0) throw new ApiException(400, "Khuôn không tồn tại.");
                return new Target { Key = "K" + id, Id = id, Label = Convert.ToString(m.Rows[0][0]) };
            }
            string label = target.Trim(); if (label.Length > 80) label = label.Substring(0, 80);
            if (list.Count > 0 && !list.Any(x => Convert.ToString(x) == label)) throw new ApiException(400, "Đối tượng không thuộc danh sách của loại check sheet này.");
            return new Target { Key = "L:" + label, Label = label };
        }

        static DateTime ParseDate(string s, DateTime def)
        { DateTime d; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.Date : def; }

        class SheetRow { public int Id, VerId; public Target T; public DateTime WorkDate; }
        static SheetRow FindSheet(int tplId, string key, DateTime date)
        {
            var r = Sql.Query("SELECT Id, VerId, TargetId, TargetLabel FROM dbo.CsSheet WHERE TemplateId = @t AND TargetKey = @k AND WorkDate = @d", "@t", tplId, "@k", key, "@d", date);
            if (r.Rows.Count == 0) return null;
            return new SheetRow { Id = Convert.ToInt32(r.Rows[0]["Id"]), VerId = Convert.ToInt32(r.Rows[0]["VerId"]), WorkDate = date,
                                  T = new Target { Key = key, Id = r.Rows[0]["TargetId"] is DBNull ? (int?)null : Convert.ToInt32(r.Rows[0]["TargetId"]), Label = (string)r.Rows[0]["TargetLabel"] } };
        }
        static SheetRow EnsureSheet(Tpl t, Target tg, DateTime date, string user)
        {
            var s = FindSheet(t.Id, tg.Key, date); if (s != null) return s;
            try { Sql.Exec("INSERT dbo.CsSheet (TemplateId, VerId, TargetKey, TargetId, TargetLabel, WorkDate, CreatedBy) VALUES (@t, @v, @k, @i, @l, @d, @u)",
                           "@t", t.Id, "@v", t.CurrentVerId, "@k", tg.Key, "@i", (object)tg.Id, "@l", tg.Label, "@d", date, "@u", user); }
            catch (System.Data.SqlClient.SqlException ex) { if (ex.Number != 2627 && ex.Number != 2601) throw; }     // trùng: người khác vừa tạo
            s = FindSheet(t.Id, tg.Key, date); if (s == null) throw new ApiException(500, "Không tạo được phiếu.");
            return s;
        }

        static bool CanFill(Ctx c, Tpl t) { return c.Session.Role >= RoleOf(t.FillRole); }
        static bool CanConfirm(Ctx c, Tpl t) { return c.Session.Role >= RoleOf(t.ConfirmRole); }
        static string IsoMs(object o) { return o is DateTime ? ((DateTime)o).ToString("yyyy-MM-ddTHH:mm:ss") : null; }

        // ================================================================== đăng ký API
        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/checksheet/templates", Role.Viewer, Templates);
            w.Map("GET", "/api/checksheet/sheet", Role.Viewer, GetSheet);
            w.Map("GET", "/api/checksheet/month", Role.Viewer, Month);
            w.Map("GET", "/api/checksheet/photo/{id}", Role.Viewer, Photo);
            w.Map("GET", "/api/checksheet/summary", Role.Viewer, Summary);
            w.Map("GET", "/api/checksheet/actions", Role.Viewer, Actions);
            w.Map("POST", "/api/checksheet/actions/{id}", Role.Supervisor, ActionUpdate);
            w.Map("GET", "/api/checksheet/machine-flags", Role.Viewer, MachineFlags);
            w.Map("GET", "/api/checksheet/photos", Role.Viewer, PhotoLibrary);
            w.Map("GET", "/api/checksheet/stats/compliance", Role.Viewer, StatsCompliance);
            w.Map("GET", "/api/checksheet/stats/pareto", Role.Viewer, StatsPareto);
            w.Map("GET", "/api/checksheet/stats/trend", Role.Viewer, StatsTrend);
            w.Map("POST", "/api/checksheet/photo", Role.Supervisor, UploadPhoto);
            w.Map("POST", "/api/checksheet/slot/save", Role.Supervisor, SaveSlot);
            w.Map("POST", "/api/checksheet/slot/na", Role.Supervisor, SlotNa);
            w.Map("POST", "/api/checksheet/slot/confirm", Role.Supervisor, SlotConfirm);
            w.Map("GET", "/api/checksheet-admin/templates", Role.Admin, AdminTemplates);
            w.Map("POST", "/api/checksheet-admin/templates", Role.Admin, AdminSave);
            w.Map("POST", "/api/checksheet-admin/templates/{id}/copy", Role.Admin, AdminCopy);
            w.Map("POST", "/api/checksheet-admin/templates/{id}/active", Role.Admin, AdminActive);
            w.Map("DELETE", "/api/checksheet-admin/templates/{id}", Role.Admin, AdminDelete);
            w.Map("POST", "/api/checksheet-admin/slot/unlock", Role.Admin, SlotUnlock);
        }

        // ------------------------------------------------------------------ danh sách mẫu cho người dùng
        static object Templates(Ctx c)
        {
            NeedInstalled();       // 03/12/2026 (D4.1): GET chỉ đọc – dọn ảnh chờ chuyển sang timer Notify (Tick) + lúc tải ảnh lên
            var list = new List<object>(); bool needMolds = false;
            foreach (DataRow r in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND CurrentVerId IS NOT NULL ORDER BY Sort, Name").Rows)
            {
                var t = ReadTpl(r); var def = ParseDef(VerJson(t.CurrentVerId)); object targets = null;
                if (t.Kind == "Machine")
                {
                    var ids = TargetListOf(t).Select(x => Convert.ToInt32(x)).ToList();
                    targets = Sql.Query("SELECT MachineId AS id, Code AS label FROM dbo.Machine WHERE Enabled = 1" +
                                        (ids.Count > 0 ? " AND MachineId IN (" + string.Join(",", ids) + ")" : "") + " ORDER BY Code");
                }
                else if (t.Kind == "Line" || t.Kind == "Other") targets = TargetListOf(t);
                else needMolds = true;
                list.Add(Json.Obj("id", t.Id, "name", t.Name, "docCode", t.DocCode, "kind", t.Kind, "canFill", CanFill(c, t), "canConfirm", CanConfirm(c, t),
                                  "targets", targets, "slots", def.Slots.Count, "numItems", def.Items.Where(i => i.Type == "num").Select(i => Json.Obj("key", i.Key, "text", i.Text, "unit", i.Unit, "min", i.Min, "max", i.Max)).ToList(), "defaultDate", DefaultDate(def, DateTime.Now).ToString("yyyy-MM-dd")));
            }
            object molds = needMolds ? (object)Sql.Query("SELECT md.MoldId AS id, " + Api.MoldNameSqlPublic + " AS label FROM dbo.Mold md WHERE md.Active = 1 ORDER BY 2") : null;
            return Json.Obj("templates", list, "molds", molds, "now", DateTime.Now);
        }

        // ------------------------------------------------------------------ một phiếu (hoặc phiếu ảo nếu chưa có)
        static object GetSheet(Ctx c)
        {
            NeedInstalled();
            Tpl t; SheetRow sh = null; Target tg; DateTime date; int shId = c.QInt("sheet") ?? 0;
            if (shId > 0)
            {
                var r = Sql.Query("SELECT TemplateId, TargetKey, WorkDate FROM dbo.CsSheet WHERE Id = @i", "@i", shId);
                if (r.Rows.Count == 0) throw new ApiException(404, "Không có phiếu này.");
                t = LoadTpl(Convert.ToInt32(r.Rows[0]["TemplateId"])); date = ((DateTime)r.Rows[0]["WorkDate"]).Date;
                sh = FindSheet(t.Id, (string)r.Rows[0]["TargetKey"], date); tg = sh.T;
            }
            else
            {
                t = LoadTpl(c.QInt("template") ?? 0);
                string target = c.Q("target");
                tg = ResolveTarget(t, target);
                date = c.Q("date") == null ? DefaultDate(ParseDef(VerJson(t.CurrentVerId)), DateTime.Now) : ParseDate(c.Q("date"), DateTime.Now.Date);
                sh = FindSheet(t.Id, tg.Key, date);
            }
            string defJson = VerJson(sh != null ? sh.VerId : t.CurrentVerId); var def = ParseDef(defJson); var now = DateTime.Now;
            var slots = new Dictionary<string, object>(); var results = new Dictionary<string, object>();
            if (sh != null)
            {
                foreach (DataRow r in Sql.Query("SELECT SlotKey, FilledBy, FilledAt, IsLate, LateReason, NotApplicable, NaReason, ConfirmedBy, ConfirmedAt FROM dbo.CsSlot WHERE SheetId = @s", "@s", sh.Id).Rows)
                    slots[(string)r["SlotKey"]] = Json.Obj("filledBy", r["FilledBy"], "filledAt", r["FilledAt"], "late", r["IsLate"], "lateReason", r["LateReason"], "na", r["NotApplicable"], "naReason", r["NaReason"],
                                                          "confirmedBy", r["ConfirmedBy"], "confirmedAt", r["ConfirmedAt"]);
                var photos = new Dictionary<string, List<object>>();
                foreach (DataRow r in Sql.Query("SELECT Id, SlotKey, ItemKey, Attached FROM dbo.CsPhoto WHERE SheetId = @s AND (Attached = 1 OR UploadedBy = @u) ORDER BY Id", "@s", sh.Id, "@u", c.Session.UserName).Rows)
                {
                    string k = r["SlotKey"] + "|" + r["ItemKey"]; List<object> l; if (!photos.TryGetValue(k, out l)) photos[k] = l = new List<object>();
                    l.Add(Json.Obj("id", r["Id"], "pending", !Convert.ToBoolean(r["Attached"])));
                }
                foreach (DataRow r in Sql.Query("SELECT SlotKey, ItemKey, Symbol, NumValue, TextValue, Status, Note, FilledBy, FilledAt FROM dbo.CsResult WHERE SheetId = @s", "@s", sh.Id).Rows)
                {
                    string k = r["SlotKey"] + "|" + r["ItemKey"]; List<object> l; photos.TryGetValue(k, out l);
                    results[k] = Json.Obj("symbol", r["Symbol"], "num", r["NumValue"], "text", r["TextValue"], "status", r["Status"], "note", r["Note"], "by", r["FilledBy"], "at", r["FilledAt"], "photos", l ?? new List<object>());
                }
                foreach (var kv in photos) if (!results.ContainsKey(kv.Key)) results[kv.Key] = Json.Obj("photos", kv.Value);       // ảnh chờ của ô chưa lưu
            }
            var info = new Dictionary<string, object>();
            foreach (var s in def.Slots)
            {
                string state = def.Trigger != "" ? "open" : now < OpenFrom(date, s) ? "future" : now > BuEnd(date) ? "closed" : now > GraceEnd(date, s) ? "late" : "open";
                info[s.Key] = Json.Obj("due", DueAt(date, s), "openFrom", OpenFrom(date, s), "graceEnd", GraceEnd(date, s), "state", state);
            }
            return Json.Obj("template", Json.Obj("id", t.Id, "name", t.Name, "docCode", t.DocCode, "kind", t.Kind, "active", t.Active, "canFill", CanFill(c, t), "canConfirm", CanConfirm(c, t), "confirmRole", t.ConfirmRole),
                            "def", MiniJson.Parse(defJson), "sheet", Json.Obj("id", sh == null ? (int?)null : sh.Id, "target", tg.Id.HasValue ? tg.Id.Value.ToString() : tg.Label, "targetLabel", tg.Label, "workDate", date.ToString("yyyy-MM-dd")),
                            "slots", slots, "results", results, "info", info, "now", now);
        }

        // ------------------------------------------------------------------ ảnh
        static DateTime _cleanAt = DateTime.MinValue;
        internal static void Cleanup()
        {
            if ((DateTime.Now - _cleanAt).TotalMinutes < 60) return; _cleanAt = DateTime.Now;
            try
            {
                foreach (DataRow r in Sql.Query("SELECT Id, FileName FROM dbo.CsPhoto WHERE Attached = 0 AND UploadedAt < DATEADD(hour, -24, SYSDATETIME())").Rows)
                {
                    PhotoStore.Delete((string)r["FileName"]);
                    Sql.Exec("DELETE dbo.CsPhoto WHERE Id = @i", "@i", r["Id"]);
                }
            }
            catch (Exception ex) { Program.Log("Check sheet: lỗi dọn ảnh chờ: " + ex.Message); }
        }

        /// <summary>Ảnh nhỏ (cạnh dài tw px) cho lưới thư viện ảnh – đỡ tải ảnh gốc 1600 px.</summary>
        static byte[] Thumb(byte[] jpeg, int tw)
        {
            using (var ms = new MemoryStream(jpeg)) using (var src = Image.FromStream(ms))
            {
                double k = Math.Min(1.0, (double)tw / Math.Max(src.Width, src.Height)); int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
                using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
                    var enc = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
                    using (var ep = new EncoderParameters(1)) using (var o = new MemoryStream()) { ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L); bmp.Save(o, enc, ep); return o.ToArray(); }
                }
            }
        }

        static object Photo(Ctx c)
        {
            NeedInstalled();
            var dt = Sql.Query("SELECT FileName, Attached, UploadedBy FROM dbo.CsPhoto WHERE Id = @i", "@i", c.RInt("id"));
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không có ảnh.");
            var r = dt.Rows[0];
            bool attached = !(r["Attached"] is DBNull) && Convert.ToBoolean(r["Attached"]);
            string uploader = r["UploadedBy"] as string;
            if (!attached && (c.Session == null || (c.Session.Role != Role.Admin && !string.Equals(uploader, c.Session.UserName, StringComparison.OrdinalIgnoreCase))))
                throw new ApiException(404, "Không có ảnh.");
            var f = r["FileName"] as string;
            if (f == null) throw new ApiException(404, "Không có ảnh.");
            byte[] bytes = PhotoStore.Read(f);
            if (bytes == null) throw new ApiException(404, "Ảnh đã được dọn.");
            int tw = c.QInt("w") ?? 0;
            if (tw >= 60 && tw <= 800) { try { bytes = Thumb(bytes, tw); } catch { } }
            return new RawResult { Data = bytes, ContentType = "image/jpeg" };
        }

        /// <summary>Kiểm tra được phép ghi vào cột (quyền, cửa sổ thời gian, khóa). Trả cột; ném ApiException nếu không.</summary>
        static Slot CheckWritable(Ctx c, Tpl t, Def def, DateTime date, string slotKey, SheetRow sh, out bool existing)
        {
            if (!t.Active) throw new ApiException(400, "Loại check sheet này đang tắt.");
            if (!CanFill(c, t)) throw new ApiException(403, "Bạn không có quyền điền check sheet này.");
            var slot = def.Slots.FirstOrDefault(s => s.Key == slotKey); if (slot == null) throw new ApiException(400, "Cột không tồn tại.");
            var now = DateTime.Now;
            if (def.Trigger == "" && now < OpenFrom(date, slot)) throw new ApiException(400, "Chưa đến giờ điền cột \"" + slot.Label + "\" (từ " + OpenFrom(date, slot).ToString("HH:mm dd/MM") + ").");
            existing = false;
            if (sh != null)
            {
                var r = Sql.Query("SELECT ConfirmedAt, NotApplicable FROM dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k", "@s", sh.Id, "@k", slotKey);
                if (r.Rows.Count > 0)
                {
                    existing = true;
                    if (!(r.Rows[0]["ConfirmedAt"] is DBNull)) throw new ApiException(409, "Cột này đã được xác nhận và khóa.");
                    if (Convert.ToBoolean(r.Rows[0]["NotApplicable"])) throw new ApiException(409, "Cột này đang đánh dấu Không áp dụng – bỏ đánh dấu trước khi điền.");
                }
            }
            return slot;
        }

        static object UploadPhoto(Ctx c)
        {
            NeedInstalled(); Cleanup();
            var t = LoadTpl(c.NeedInt("template")); var tg = ResolveTarget(t, c.Need("target")); var date = ParseDate(c.S("date"), DateTime.Now.Date);
            string slotKey = c.Need("slot"), itemKey = c.Need("item");
            var sh0 = FindSheet(t.Id, tg.Key, date); var def = ParseDef(VerJson(sh0 != null ? sh0.VerId : t.CurrentVerId));
            bool ex; CheckWritable(c, t, def, date, slotKey, sh0, out ex);
            var item = def.Items.FirstOrDefault(i => i.Key == itemKey); if (item == null) throw new ApiException(400, "Hạng mục không tồn tại.");
            var sh = sh0 ?? EnsureSheet(t, tg, date, c.Session.UserName);
            int count = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsPhoto WHERE SheetId = @s AND SlotKey = @k AND ItemKey = @i AND (Attached = 1 OR UploadedBy = @u)",
                                                  "@s", sh.Id, "@k", slotKey, "@i", itemKey, "@u", c.Session.UserName));
            if (count >= MaxPhotosPerItem) throw new ApiException(400, "Tối đa " + MaxPhotosPerItem + " ảnh cho mỗi hạng mục.");
            var now = DateTime.Now;
            string who = string.IsNullOrWhiteSpace(c.Session.FullName) ? c.Session.UserName : c.Session.FullName.Trim();
            string it = item.Text.Length > 40 ? item.Text.Substring(0, 40) + "…" : item.Text;
            string stamp = now.ToString("dd/MM/yyyy HH:mm:ss") + " · " + who + " · " + t.Name + " · " + tg.Label + " · " + it;
            string rel = PhotoStore.Save(PhotoStore.CheckSheet, c.Need("photo"), "S" + sh.Id + "_" + slotKey + "_" + itemKey, stamp, now);
            int id = Convert.ToInt32(Sql.Scalar("INSERT dbo.CsPhoto (SheetId, SlotKey, ItemKey, FileName, UploadedBy) OUTPUT INSERTED.Id VALUES (@s, @k, @i, @f, @u)",
                                                "@s", sh.Id, "@k", slotKey, "@i", itemKey, "@f", rel, "@u", c.Session.UserName));
            return Json.Obj("id", id, "sheetId", sh.Id);
        }

        // ------------------------------------------------------------------ lưu một cột (nguyên tử)
        static string ValText(Item it, string symbol, double? num, string text)
        { return it.Type == "sym" ? symbol : it.Type == "num" ? (num.HasValue ? num.Value.ToString(CultureInfo.InvariantCulture) : null) : text; }

        static object SaveSlot(Ctx c)
        {
            NeedInstalled();
            var t = LoadTpl(c.NeedInt("template")); var tg = ResolveTarget(t, c.Need("target")); var date = ParseDate(c.S("date"), DateTime.Now.Date);
            string slotKey = c.Need("slot");
            var sh0 = FindSheet(t.Id, tg.Key, date); var def = ParseDef(VerJson(sh0 != null ? sh0.VerId : t.CurrentVerId));
            bool existing; var slot = CheckWritable(c, t, def, date, slotKey, sh0, out existing);
            if (existing) Access.RequireEdit("checksheet", c, "Tài khoản chỉ có quyền Nhập mới, không được sửa cột check sheet đã điền.");
            var now = DateTime.Now; string lateReason = null; bool trig = def.Trigger != ""; bool late = !trig && now > GraceEnd(date, slot);
            if (!trig && now > BuEnd(date))
            {
                lateReason = c.S("lateReason", "").Trim();
                if (lateReason.Length < 3) throw new ApiException(400, "Đã quá thời hạn điền bù: ghi lý do (ít nhất 3 ký tự).");
            }
            // xung đột (FR-027): có người đã sửa cột này kể từ lúc mở phiếu
            if (existing && c.S("force") != "true")
            {
                var last = Sql.Scalar("SELECT FilledAt FROM dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k", "@s", sh0.Id, "@k", slotKey) as DateTime?;
                var since = c.S("since", "");
                DateTime sd; bool hasSince = DateTime.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.None, out sd);
                if (last.HasValue && (!hasSince || new DateTime(last.Value.Year, last.Value.Month, last.Value.Day, last.Value.Hour, last.Value.Minute, last.Value.Second) > sd))
                    throw new ApiException(409, "Có người vừa sửa cột này. Tải lại phiếu để xem giá trị mới (hoặc lưu đè nếu chắc chắn).");
            }
            var body = MiniJson.Arr(c.Body, "items") ?? new List<object>();
            var byKey = new Dictionary<string, Dictionary<string, object>>();
            foreach (var o in body) { var d = o as Dictionary<string, object>; if (d != null) byKey[MiniJson.Str(d, "key", "")] = d; }
            var sh = sh0 ?? EnsureSheet(t, tg, date, c.Session.UserName);
            // ảnh đang có của cột (để kiểm tra + dọn)
            var photoRows = Sql.Query("SELECT Id, ItemKey, FileName, Attached, UploadedBy FROM dbo.CsPhoto WHERE SheetId = @s AND SlotKey = @k", "@s", sh.Id, "@k", slotKey).Rows.Cast<DataRow>().ToList();
            var oldRes = new Dictionary<string, DataRow>();
            foreach (DataRow r in Sql.Query("SELECT ItemKey, Symbol, NumValue, TextValue, Note FROM dbo.CsResult WHERE SheetId = @s AND SlotKey = @k", "@s", sh.Id, "@k", slotKey).Rows) oldRes[(string)r["ItemKey"]] = r;

            var errors = new List<string>(); var sb = new StringBuilder(); var pars = new List<object>(); int n = 0; var ngs = new List<NgInfo>(); var oks = new List<string>();
            Action<string, object> P = (nm, v) => { pars.Add(nm); pars.Add(v); };
            P("@sh", sh.Id); P("@sk", slotKey); P("@u", c.Session.UserName);
            var delFiles = new List<string>(); int anyNg = 0;
            foreach (var it in def.Items)
            {
                Dictionary<string, object> d; byKey.TryGetValue(it.Key, out d);
                string symbol = null, text = null, note = null; double? num = null;
                if (d != null)
                {
                    note = MiniJson.Str(d, "note", null); note = string.IsNullOrWhiteSpace(note) ? null : (note.Trim().Length > 300 ? note.Trim().Substring(0, 300) : note.Trim());
                    if (it.Type == "sym") { symbol = MiniJson.Str(d, "symbol", null); if (!string.IsNullOrEmpty(symbol) && !it.Syms.Any(s => s.Code == symbol)) { errors.Add("\"" + it.Text + "\": ký hiệu không hợp lệ"); continue; } }
                    else if (it.Type == "num") { num = NumOrNull(d, "num"); if (!num.HasValue && !string.IsNullOrWhiteSpace(MiniJson.Str(d, "num", null))) { errors.Add("\"" + it.Text + "\": giá trị phải là số"); continue; } }
                    else { text = MiniJson.Str(d, "text", null); text = string.IsNullOrWhiteSpace(text) ? null : (text.Trim().Length > 300 ? text.Trim().Substring(0, 300) : text.Trim()); }
                }
                bool has = it.Type == "sym" ? !string.IsNullOrEmpty(symbol) : it.Type == "num" ? num.HasValue : text != null;
                var photoIds = new List<int>();
                if (d != null) foreach (var po in MiniJson.Arr(d, "photos") ?? new List<object>()) { try { photoIds.Add(Convert.ToInt32(po)); } catch { } }
                if (!has)
                {
                    if (!it.Optional) errors.Add("Chưa nhập: " + Short(it));
                    // ô bỏ trống (tùy chọn): xóa kết quả cũ nếu có
                    if (oldRes.ContainsKey(it.Key)) { n++; sb.Append("DELETE dbo.CsResult WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = @ik" + n + ";"); P("@ik" + n, it.Key); }
                    continue;
                }
                string status = "OK";
                if (it.Type == "sym") { var sy = it.Syms.First(s => s.Code == symbol); if (sy.Abnormal) status = "NG"; }
                else if (it.Type == "num") { if ((it.Min.HasValue && num < it.Min) || (it.Max.HasValue && num > it.Max)) status = "NG"; }
                // ảnh phải là ảnh của đúng ô này (đã tải lên bởi hệ thống), tối đa 3
                var mine = photoRows.Where(p => (string)p["ItemKey"] == it.Key && photoIds.Contains(Convert.ToInt32(p["Id"])) &&
                                                (Convert.ToBoolean(p["Attached"]) || (string)p["UploadedBy"] == c.Session.UserName)).ToList();
                if (mine.Count != photoIds.Count) { errors.Add(Short(it) + ": ảnh không hợp lệ, chụp lại"); continue; }
                if (mine.Count > MaxPhotosPerItem) { errors.Add(Short(it) + ": tối đa " + MaxPhotosPerItem + " ảnh"); continue; }
                if ((it.Photo == "always" || (it.Photo == "abnormal" && status == "NG")) && mine.Count == 0) errors.Add(Short(it) + ": " + (it.Photo == "always" ? "bắt buộc chụp ảnh" : "bất thường – bắt buộc chụp ảnh"));
                if (it.Note == "abnormal" && status == "NG" && note == null) errors.Add(Short(it) + ": bất thường – bắt buộc ghi chú");
                if (status == "NG") { anyNg++; ngs.Add(new NgInfo { It = it, Value = ValText(it, symbol, num, text) + (it.Type == "num" && !string.IsNullOrEmpty(it.Unit) ? " " + it.Unit : ""), Note = note, Photo = mine.Count > 0 ? (int?)Convert.ToInt32(mine[0]["Id"]) : null }); } else oks.Add(it.Key);
                n++;
                string a = "@ik" + n, sy2 = "@sy" + n, nu = "@nu" + n, tx = "@tx" + n, st = "@st" + n, nt = "@nt" + n;
                P(a, it.Key); P(sy2, (object)symbol); P(nu, (object)num); P(tx, (object)text); P(st, status); P(nt, (object)note);
                sb.Append("IF EXISTS (SELECT 1 FROM dbo.CsResult WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a + ") UPDATE dbo.CsResult SET Symbol = " + sy2 + ", NumValue = " + nu + ", TextValue = " + tx +
                          ", Status = " + st + ", Note = " + nt + ", FilledBy = @u, FilledAt = SYSDATETIME() WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a +
                          " ELSE INSERT dbo.CsResult (SheetId, SlotKey, ItemKey, Symbol, NumValue, TextValue, Status, Note, FilledBy) VALUES (@sh, @sk, " + a + ", " + sy2 + ", " + nu + ", " + tx + ", " + st + ", " + nt + ", @u);");
                DataRow o2; if (oldRes.TryGetValue(it.Key, out o2))
                {
                    string ov = ValText(it, o2["Symbol"] as string, o2["NumValue"] is DBNull ? (double?)null : Convert.ToDouble(o2["NumValue"]), o2["TextValue"] as string), nv = ValText(it, symbol, num, text);
                    string onote = o2["Note"] as string;
                    if (ov != nv || onote != note)
                    { n++; sb.Append("INSERT dbo.CsHistory (ByUser, Action, SheetId, SlotKey, ItemKey, OldValue, NewValue) VALUES (@u, 'Edit', @sh, @sk, @ik" + n + ", @ov" + n + ", @nv" + n + ");");
                      P("@ik" + n, it.Key); P("@ov" + n, ((ov ?? "") + (onote != null ? " | " + onote : "")).Length > 300 ? ov : (ov ?? "") + (onote != null ? " | " + onote : ""));
                      P("@nv" + n, ((nv ?? "") + (note != null ? " | " + note : "")).Length > 300 ? nv : (nv ?? "") + (note != null ? " | " + note : "")); }
                }
                // gắn ảnh được chọn; xóa ảnh cũ của ô không còn được chọn
                if (mine.Count > 0) sb.Append("UPDATE dbo.CsPhoto SET Attached = 1 WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a + " AND Id IN (" + string.Join(",", mine.Select(p => Convert.ToInt32(p["Id"]))) + ");");
                foreach (var p in photoRows.Where(p => (string)p["ItemKey"] == it.Key && !photoIds.Contains(Convert.ToInt32(p["Id"])) && Convert.ToBoolean(p["Attached"])))
                { sb.Append("DELETE dbo.CsPhoto WHERE Id = " + Convert.ToInt32(p["Id"]) + ";"); delFiles.Add((string)p["FileName"]); }
            }
            if (errors.Count > 0) throw new ApiException(400, string.Join("; ", errors.Take(8)) + (errors.Count > 8 ? "; … (" + errors.Count + " mục)" : ""));
            string slotSql = "IF EXISTS (SELECT 1 FROM dbo.CsSlot WHERE SheetId = @sh AND SlotKey = @sk) UPDATE dbo.CsSlot SET FilledBy = @u, FilledAt = SYSDATETIME() WHERE SheetId = @sh AND SlotKey = @sk " +
                             "ELSE INSERT dbo.CsSlot (SheetId, SlotKey, FilledBy, IsLate, LateReason) VALUES (@sh, @sk, @u, @late, @lr);";
            P("@late", late); P("@lr", (object)lateReason);
            Sql.Exec("SET XACT_ABORT ON; BEGIN TRAN; " + slotSql + sb + " COMMIT;", pars.ToArray());
            foreach (var f in delFiles) PhotoStore.Delete(f);
            SyncActions(t, sh, tg, slot, ngs, oks, c.Session.UserName);
            c.Audit("Check sheet lưu cột", t.Name + " / " + tg.Label + " / " + date.ToString("yyyy-MM-dd") + " / " + slot.Label + (anyNg > 0 ? " (" + anyNg + " mục bất thường)" : ""));
            return Json.Obj("ok", true, "sheetId", sh.Id, "ng", anyNg, "late", late);
        }
        static string Short(Item it) { return it.Text.Length > 50 ? it.Text.Substring(0, 50) + "…" : it.Text; }

        // ------------------------------------------------------------------ không áp dụng / xác nhận / mở khóa
        static object SlotNa(Ctx c)
        {
            NeedInstalled();
            var t = LoadTpl(c.NeedInt("template")); var tg = ResolveTarget(t, c.Need("target")); var date = ParseDate(c.S("date"), DateTime.Now.Date);
            string slotKey = c.Need("slot"); bool undo = c.S("undo") == "true";
            var sh0 = FindSheet(t.Id, tg.Key, date); var def = ParseDef(VerJson(sh0 != null ? sh0.VerId : t.CurrentVerId));
            if (!CanFill(c, t)) throw new ApiException(403, "Bạn không có quyền.");
            if (!def.Slots.Any(s => s.Key == slotKey)) throw new ApiException(400, "Cột không tồn tại.");
            if (undo)
            {
                if (sh0 == null) return Json.Obj("ok", true);
                int n = Sql.Exec("DELETE dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k AND NotApplicable = 1 AND ConfirmedAt IS NULL", "@s", sh0.Id, "@k", slotKey);
                Sql.Exec("INSERT dbo.CsHistory (ByUser, Action, SheetId, SlotKey, Reason) VALUES (@u, 'NA', @s, @k, N'Bỏ đánh dấu Không áp dụng')", "@u", c.Session.UserName, "@s", sh0.Id, "@k", slotKey);
                return Json.Obj("ok", n > 0);
            }
            string reason = c.S("reason", "").Trim(); if (reason.Length < 2) throw new ApiException(400, "Ghi lý do không áp dụng (ví dụ: máy nghỉ).");
            if (reason.Length > 200) reason = reason.Substring(0, 200);
            var sh = sh0 ?? EnsureSheet(t, tg, date, c.Session.UserName);
            if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k", "@s", sh.Id, "@k", slotKey)) > 0) throw new ApiException(409, "Cột này đã có dữ liệu.");
            Sql.Exec("INSERT dbo.CsSlot (SheetId, SlotKey, FilledBy, NotApplicable, NaReason) VALUES (@s, @k, @u, 1, @r); INSERT dbo.CsHistory (ByUser, Action, SheetId, SlotKey, Reason) VALUES (@u, 'NA', @s, @k, @r)",
                     "@s", sh.Id, "@k", slotKey, "@u", c.Session.UserName, "@r", reason);
            return Json.Obj("ok", true, "sheetId", sh.Id);
        }

        static object SlotConfirm(Ctx c)
        {
            NeedInstalled();
            int shId = c.NeedInt("sheetId"); string slotKey = c.Need("slot");
            var r = Sql.Query("SELECT s.TemplateId, k.FilledBy, k.ConfirmedAt, k.NotApplicable FROM dbo.CsSheet s JOIN dbo.CsSlot k ON k.SheetId = s.Id WHERE s.Id = @s AND k.SlotKey = @k", "@s", shId, "@k", slotKey);
            if (r.Rows.Count == 0) throw new ApiException(404, "Cột chưa có dữ liệu để xác nhận.");
            var t = LoadTpl(Convert.ToInt32(r.Rows[0]["TemplateId"]));
            if (!CanConfirm(c, t)) throw new ApiException(403, "Bạn không có quyền xác nhận check sheet này.");
            if (Convert.ToBoolean(r.Rows[0]["NotApplicable"])) throw new ApiException(400, "Cột Không áp dụng không cần xác nhận.");
            if (!(r.Rows[0]["ConfirmedAt"] is DBNull)) throw new ApiException(409, "Cột này đã được xác nhận.");
            if ((r.Rows[0]["FilledBy"] as string) == c.Session.UserName && c.Session.Role != Role.Admin) throw new ApiException(403, "Người điền không tự xác nhận cột của mình.");
            Sql.Exec("UPDATE dbo.CsSlot SET ConfirmedBy = @u, ConfirmedAt = SYSDATETIME() WHERE SheetId = @s AND SlotKey = @k AND ConfirmedAt IS NULL; " +
                     "INSERT dbo.CsHistory (ByUser, Action, SheetId, SlotKey) VALUES (@u, 'Confirm', @s, @k)", "@u", c.Session.UserName, "@s", shId, "@k", slotKey);
            c.Audit("Check sheet xác nhận", t.Name + " phiếu " + shId + " cột " + slotKey);
            return Json.Obj("ok", true);
        }

        static object SlotUnlock(Ctx c)
        {
            NeedInstalled();
            int shId = c.NeedInt("sheetId"); string slotKey = c.Need("slot"); string reason = c.Need("reason");
            if (reason.Length > 200) reason = reason.Substring(0, 200);
            int n = Sql.Exec("UPDATE dbo.CsSlot SET ConfirmedBy = NULL, ConfirmedAt = NULL WHERE SheetId = @s AND SlotKey = @k AND ConfirmedAt IS NOT NULL", "@s", shId, "@k", slotKey);
            if (n == 0) throw new ApiException(400, "Cột này chưa được xác nhận.");
            Sql.Exec("INSERT dbo.CsHistory (ByUser, Action, SheetId, SlotKey, Reason) VALUES (@u, 'Unlock', @s, @k, @r)", "@u", c.Session.UserName, "@s", shId, "@k", slotKey, "@r", reason);
            c.Audit("Check sheet mở khóa", "phiếu " + shId + " cột " + slotKey + ": " + reason);
            return Json.Obj("ok", true);
        }

        // ------------------------------------------------------------------ bảng tháng
        static object Month(Ctx c)
        {
            NeedInstalled();
            var t = LoadTpl(c.QInt("template") ?? 0); var tg = ResolveTarget(t, c.Q("target"));
            DateTime ym; if (!DateTime.TryParseExact((c.Q("ym") ?? DateTime.Now.ToString("yyyy-MM")) + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out ym)) ym = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            var to = ym.AddMonths(1);
            var sheets = Sql.Query("SELECT Id, VerId, WorkDate FROM dbo.CsSheet WHERE TemplateId = @t AND TargetKey = @k AND WorkDate >= @a AND WorkDate < @b ORDER BY WorkDate", "@t", t.Id, "@k", tg.Key, "@a", ym, "@b", to).Rows.Cast<DataRow>().ToList();
            var ids = sheets.Select(r => Convert.ToInt32(r["Id"])).ToList(); string inList = ids.Count == 0 ? "0" : string.Join(",", ids);
            // gộp hạng mục / cột của mọi phiên bản dùng trong tháng + bản hiện tại
            var verIds = sheets.Select(r => Convert.ToInt32(r["VerId"])).Distinct().ToList(); if (t.CurrentVerId > 0 && !verIds.Contains(t.CurrentVerId)) verIds.Add(t.CurrentVerId);
            var items = new List<Item>(); var slots = new List<Slot>(); var curItems = new HashSet<string>();
            foreach (int v in verIds.OrderByDescending(x => x == t.CurrentVerId).ThenByDescending(x => x))
            {
                var d = ParseDef(VerJson(v));
                foreach (var s in d.Slots) if (!slots.Any(x => x.Key == s.Key)) slots.Add(s);
                foreach (var it in d.Items) if (!items.Any(x => x.Key == it.Key)) { items.Add(it); if (v == t.CurrentVerId) curItems.Add(it.Key); }
            }
            var days = new List<object>();
            var slotRows = Sql.Query("SELECT SheetId, SlotKey, FilledBy, FilledAt, IsLate, NotApplicable, NaReason, ConfirmedBy, ConfirmedAt FROM dbo.CsSlot WHERE SheetId IN (" + inList + ")").Rows.Cast<DataRow>().ToList();
            var resRows = Sql.Query("SELECT SheetId, SlotKey, ItemKey, Symbol, NumValue, TextValue, Status, Note, FilledBy, FilledAt FROM dbo.CsResult WHERE SheetId IN (" + inList + ")").Rows.Cast<DataRow>().ToList();
            var phRows = Sql.Query("SELECT Id, SheetId, SlotKey, ItemKey FROM dbo.CsPhoto WHERE Attached = 1 AND SheetId IN (" + inList + ") ORDER BY Id").Rows.Cast<DataRow>().ToList();
            foreach (var s in sheets)
            {
                int id = Convert.ToInt32(s["Id"]); var sl = new Dictionary<string, object>(); var rs = new Dictionary<string, object>();
                foreach (var r in slotRows.Where(r => Convert.ToInt32(r["SheetId"]) == id))
                    sl[(string)r["SlotKey"]] = Json.Obj("by", r["FilledBy"], "at", r["FilledAt"], "late", r["IsLate"], "na", r["NotApplicable"], "naReason", r["NaReason"], "confirmedBy", r["ConfirmedBy"], "confirmedAt", r["ConfirmedAt"]);
                foreach (var r in resRows.Where(r => Convert.ToInt32(r["SheetId"]) == id))
                {
                    string k = r["SlotKey"] + "|" + r["ItemKey"];
                    rs[k] = Json.Obj("symbol", r["Symbol"], "num", r["NumValue"], "text", r["TextValue"], "status", r["Status"], "by", r["FilledBy"], "at", r["FilledAt"],
                                     "photos", phRows.Where(p => Convert.ToInt32(p["SheetId"]) == id && (string)p["SlotKey"] == (string)r["SlotKey"] && (string)p["ItemKey"] == (string)r["ItemKey"]).Select(p => (object)Convert.ToInt32(p["Id"])).ToList());
                }
                days.Add(Json.Obj("sheetId", id, "verId", s["VerId"], "date", ((DateTime)s["WorkDate"]).ToString("yyyy-MM-dd"), "slots", sl, "results", rs));
            }
            return Json.Obj("template", Json.Obj("id", t.Id, "name", t.Name, "docCode", t.DocCode, "kind", t.Kind, "canConfirm", CanConfirm(c, t)),
                            "target", Json.Obj("target", tg.Id.HasValue ? tg.Id.Value.ToString() : tg.Label, "label", tg.Label), "ym", ym.ToString("yyyy-MM"),
                            "slots", slots.Select(s => Json.Obj("key", s.Key, "label", s.Label)).ToList(),
                            "items", items.Select(i => Json.Obj("key", i.Key, "group", i.Group, "text", i.Text, "std", i.Std, "type", i.Type, "unit", i.Unit, "min", i.Min, "max", i.Max, "removed", !curItems.Contains(i.Key), "symbols", i.Syms.Select(y => Json.Obj("code", y.Code, "label", y.Label)).ToList())).ToList(),
                            "days", days, "today", DateTime.Now.Date);
        }

        // ================================================================== quản trị: mẫu
        static object AdminTemplates(Ctx c)
        {
            NeedInstalled();
            var list = new List<object>();
            foreach (DataRow r in Sql.Query("SELECT t.*, (SELECT COUNT(*) FROM dbo.CsSheet s WHERE s.TemplateId = t.Id) AS Sheets, " +
                                            "(SELECT Ver FROM dbo.CsTemplateVer v WHERE v.Id = t.CurrentVerId) AS Ver FROM dbo.CsTemplate t ORDER BY t.Sort, t.Name").Rows)
            {
                var t = ReadTpl(r);
                list.Add(Json.Obj("id", t.Id, "code", t.Code, "name", t.Name, "docCode", t.DocCode, "kind", t.Kind, "targetList", TargetListOf(t), "fillRole", t.FillRole, "confirmRole", t.ConfirmRole,
                                  "active", t.Active, "sort", t.Sort, "sheets", r["Sheets"], "ver", r["Ver"], "def", t.CurrentVerId > 0 ? MiniJson.Parse(VerJson(t.CurrentVerId)) : null));
            }
            var machines = Sql.Query("SELECT MachineId AS id, Code AS label FROM dbo.Machine WHERE Enabled = 1 ORDER BY Code");
            return Json.Obj("templates", list, "machines", machines);
        }

        static string NewCode() { return "CS" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(); }

        static string RoleName(string s, string def)
        { Role r; if (Enum.TryParse(s ?? "", out r) && r >= Role.Supervisor) return r.ToString(); return def; }

        static object AdminSave(Ctx c)
        {
            NeedInstalled();
            int id = c.SInt("id", 0); string name = c.Need("name"); if (name.Length > 120) name = name.Substring(0, 120);
            string kind = c.S("kind", "Machine"); if (!Kinds.Contains(kind)) throw new ApiException(400, "Loại đối tượng không hợp lệ.");
            string doc = c.S("docCode", "").Trim(); if (doc.Length > 60) doc = doc.Substring(0, 60);
            string fill = RoleName(c.S("fillRole"), "Supervisor"), conf = RoleName(c.S("confirmRole"), "Engineer");
            int sort = c.SInt("sort", 100);
            var tl = MiniJson.Arr(c.Body, "targetList") ?? new List<object>();
            if (tl.Count > 200) throw new ApiException(400, "Danh sách đối tượng tối đa 200.");
            var tlClean = tl.Select(x => Convert.ToString(x)).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim().Length > 80 ? x.Trim().Substring(0, 80) : x.Trim()).Distinct().ToList();
            if (kind == "Machine") foreach (var x in tlClean) { int tmp; if (!int.TryParse(x, out tmp)) throw new ApiException(400, "Danh sách máy không hợp lệ."); }
            string tlJson = kind == "Mold" || tlClean.Count == 0 ? null : Json.Write(tlClean.Select(x => kind == "Machine" ? (object)int.Parse(x) : x).ToList());
            string defJson = NormalizeDef(c.Body.ContainsKey("def") ? c.Body["def"] as Dictionary<string, object> : null);
            if (id == 0)
            {
                string code = c.S("code", "").Trim(); if (code.Length == 0) code = NewCode();
                if (!Regex.IsMatch(code, "^[A-Za-z0-9_\\-]{1,30}$")) throw new ApiException(400, "Mã loại chỉ gồm chữ, số, gạch.");
                id = Sql.Tx(tx =>
                {
                    tx.AppLock("cs:tpl:new", 10000, "Đang có người khác tạo mẫu check sheet – thử lại sau vài giây.");
                    if (Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.CsTemplate WHERE Code = @c", "@c", code)) > 0) throw new ApiException(409, "Mã loại đã tồn tại.");
                    int nid = Convert.ToInt32(tx.Scalar("INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy) OUTPUT INSERTED.Id VALUES (@c, @n, @d, @k, @tl, @f, @cf, 1, @s, @u)",
                                                        "@c", code, "@n", name, "@d", (object)(doc.Length == 0 ? null : doc), "@k", kind, "@tl", (object)tlJson, "@f", fill, "@cf", conf, "@s", sort, "@u", c.Session.UserName));
                    AddVersion(tx, nid, defJson, c.Session.UserName);
                    return nid;
                });
                c.Audit("Check sheet thêm loại", name);
                return Json.Obj("ok", true, "id", id);
            }
            bool changed = Sql.Tx(tx =>
            {
                tx.AppLock("cs:tpl:" + id, 10000, "Đang có người khác sửa mẫu check sheet này – thử lại sau vài giây.");
                var cur = LoadTpl(id);
                bool hasSheets = Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.CsSheet WHERE TemplateId = @t", "@t", id)) > 0;
                if (hasSheets && cur.Kind != kind) throw new ApiException(400, "Loại đã có phiếu, không đổi được loại đối tượng. Hãy sao chép sang loại mới.");
                tx.Exec("UPDATE dbo.CsTemplate SET Name = @n, DocCode = @d, TargetKind = @k, TargetList = @tl, FillRole = @f, ConfirmRole = @cf, Sort = @s WHERE Id = @i",
                        "@n", name, "@d", (object)(doc.Length == 0 ? null : doc), "@k", kind, "@tl", (object)tlJson, "@f", fill, "@cf", conf, "@s", sort, "@i", id);
                bool ch = cur.CurrentVerId == 0 || VerJson(cur.CurrentVerId) != defJson;
                if (ch) AddVersion(tx, id, defJson, c.Session.UserName);
                return ch;
            });
            c.Audit("Check sheet sửa loại", name + (changed ? " (phiên bản mới)" : ""));
            return Json.Obj("ok", true, "id", id, "newVersion", changed);
        }
        static void AddVersion(SqlTx tx, int tplId, string defJson, string user)
        {
            int ver = Convert.ToInt32(tx.Scalar("SELECT ISNULL(MAX(Ver), 0) + 1 FROM dbo.CsTemplateVer WHERE TemplateId = @t", "@t", tplId));
            int vid = Convert.ToInt32(tx.Scalar("INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) OUTPUT INSERTED.Id VALUES (@t, @v, @d, @u)", "@t", tplId, "@v", ver, "@d", defJson, "@u", user));
            tx.Exec("UPDATE dbo.CsTemplate SET CurrentVerId = @v WHERE Id = @t; INSERT dbo.CsHistory (ByUser, Action, NewValue) VALUES (@u, 'Template', @nv)", "@v", vid, "@t", tplId, "@u", user, "@nv", "mẫu " + tplId + " phiên bản " + ver);
        }

        static object AdminCopy(Ctx c)
        {
            NeedInstalled();
            var t = LoadTpl(c.RInt("id"));
            string verJson = t.CurrentVerId > 0 ? VerJson(t.CurrentVerId) : null;
            int id = Sql.Tx(tx =>
            {
                int nid = Convert.ToInt32(tx.Scalar("INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy) OUTPUT INSERTED.Id " +
                                                    "VALUES (@c, @n, @d, @k, @tl, @f, @cf, 0, @s, @u)",
                                                    "@c", NewCode(), "@n", (t.Name + " (bản sao)").Length > 120 ? t.Name.Substring(0, 100) + " (bản sao)" : t.Name + " (bản sao)", "@d", (object)t.DocCode, "@k", t.Kind,
                                                    "@tl", (object)t.TargetList, "@f", t.FillRole, "@cf", t.ConfirmRole, "@s", t.Sort + 1, "@u", c.Session.UserName));
                if (verJson != null) AddVersion(tx, nid, verJson, c.Session.UserName);
                return nid;
            });
            c.Audit("Check sheet sao chép loại", t.Name);
            return Json.Obj("ok", true, "id", id);
        }

        static object AdminActive(Ctx c)
        {
            NeedInstalled();
            var t = LoadTpl(c.RInt("id")); bool on = c.S("active") == "true";
            if (on && t.CurrentVerId == 0) throw new ApiException(400, "Loại chưa có nội dung.");
            Sql.Exec("UPDATE dbo.CsTemplate SET Active = @a WHERE Id = @i", "@a", on, "@i", t.Id);
            c.Audit("Check sheet " + (on ? "bật" : "tắt") + " loại", t.Name);
            return Json.Obj("ok", true);
        }

        static object AdminDelete(Ctx c)
        {
            NeedInstalled();
            var t = LoadTpl(c.RInt("id"));
            if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsSheet WHERE TemplateId = @t", "@t", t.Id)) > 0) throw new ApiException(409, "Loại đã có phiếu, không xóa được – hãy tắt.");
            Sql.Exec("UPDATE dbo.CsTemplate SET CurrentVerId = NULL WHERE Id = @t; DELETE dbo.CsTemplateVer WHERE TemplateId = @t; DELETE dbo.CsTemplate WHERE Id = @t", "@t", t.Id);
            c.Audit("Check sheet xóa loại", t.Name);
            return Json.Obj("ok", true);
        }

        /// <summary>Số việc cần chú ý cho huy hiệu trên menu: cột quá hạn chưa điền (gộp theo mẫu + đối tượng + ngày) và mục NG chưa xác nhận trong 24 giờ.</summary>
        static object Summary(Ctx c)
        {
            if (!Installed()) return Json.Obj("late", 0, "ng", 0);
            int late = 0, ng = 0; var lateList = new List<object>(); var moldList = new List<object>();
            try
            {
                foreach (var i in DetectLate(new NotifyApi.Rule { Thr = 0 }))
                {
                    late++;
                    lateList.Add(Json.Obj("templateId", i.Id, "template", i.Vars["mau"], "target", i.Vars["doi_tuong"], "targetId", i.Vars["target_id"], "date", i.Vars["date"],
                                          "cols", i.Vars["cot"], "count", i.Vars["so_cot"], "due", i.Vars["han"]));
                }
            }
            catch (Exception ex) { Program.Log("Check sheet: tóm tắt quá hạn: " + ex.Message); }
            try { ng = DetectNg(new NotifyApi.Rule { Thr = 24 }).Count; } catch (Exception ex) { Program.Log("Check sheet: tóm tắt NG: " + ex.Message); }
            int actions = 0, mold = 0;
            try { if (ActionsInstalled()) actions = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsAction WHERE Status IN ('New','Doing')")); } catch { }
            try { foreach (var p in PendingAfterMold()) { mold++; moldList.Add(Json.Obj("templateId", p["templateId"], "template", p["template"], "machineId", p["machineId"], "machine", p["machine"], "mold", p["mold"], "since", p["since"])); } } catch { }
            // lateList / moldList: chi tiết để trang Check sheet chỉ rõ mẫu / máy nào đang quá hạn (26/11/2026)
            return Json.Obj("late", late, "ng", ng, "actions", actions, "mold", mold, "lateList", lateList, "moldList", moldList);
        }

        // ================================================================== việc cần xử lý từ NG, cờ máy, thư viện ảnh (24/11/2026 – specs\004-checksheet-actions)
        static bool ActionsInstalled()
        {
            try { return Sql.Scalar("SELECT OBJECT_ID(N'dbo.CsAction')") is int; } catch { return false; }
        }

        class NgInfo { public Item It; public string Value, Note; public int? Photo; }

        /// <summary>Sau khi lưu cột: mục NG → tạo việc cần xử lý (nếu chưa có việc đang mở); mục đã sửa thành OK → hủy việc đang mở.</summary>
        static void SyncActions(Tpl t, SheetRow sh, Target tg, Slot slot, List<NgInfo> ngs, List<string> okKeys, string user)
        {
            if (!ActionsInstalled()) return;
            try
            {
                foreach (var g in ngs)
                {
                    if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsAction WHERE SheetId = @s AND SlotKey = @k AND ItemKey = @i AND Status IN ('New','Doing')", "@s", sh.Id, "@k", slot.Key, "@i", g.It.Key)) > 0) continue;
                    string title = (tg.Label + ": " + g.It.Text + (string.IsNullOrEmpty(g.Value) ? "" : " – " + g.Value)); if (title.Length > 300) title = title.Substring(0, 300);
                    try
                    {
                        Sql.Exec("INSERT dbo.CsAction (TemplateId, SheetId, SlotKey, ItemKey, MachineId, TargetLabel, Title, Detail, CreatedBy, PhotoBefore) VALUES (@t, @s, @k, @i, @m, @l, @ti, @d, @u, @p)",
                                 "@t", t.Id, "@s", sh.Id, "@k", slot.Key, "@i", g.It.Key, "@m", (object)(t.Kind == "Machine" ? tg.Id : null), "@l", tg.Label, "@ti", title,
                                 "@d", (object)(string.IsNullOrWhiteSpace(g.Note) ? null : g.Note), "@u", user, "@p", (object)g.Photo);
                    }
                    catch (System.Data.SqlClient.SqlException ex) { if (ex.Number != 2627 && ex.Number != 2601) throw; }
                }
                foreach (var k in okKeys)
                    Sql.Exec("UPDATE dbo.CsAction SET Status = 'Cancel', DoneAt = SYSDATETIME(), DoneBy = @u, DoneNote = N'Kết quả đã được sửa thành OK' WHERE SheetId = @s AND SlotKey = @k AND ItemKey = @i AND Status IN ('New','Doing')",
                             "@u", user, "@s", sh.Id, "@k", slot.Key, "@i", k);
            }
            catch (Exception ex) { Program.Log("Check sheet: lỗi đồng bộ việc cần xử lý: " + ex.Message); }
        }

        static object Actions(Ctx c)
        {
            NeedInstalled(); if (!ActionsInstalled()) throw new ApiException(503, "Chưa cài Database\\30_CheckSheetViec.sql.");
            string status = c.Q("status", "open"), where = " WHERE 1 = 1"; var p = new List<object>();
            if (status == "open") where += " AND a.Status IN ('New','Doing')"; else if (status == "done") where += " AND a.Status IN ('Done','Cancel')";
            int? mach = c.QInt("machine"); if (mach.HasValue) { where += " AND a.MachineId = @m"; p.Add("@m"); p.Add(mach.Value); }
            if (c.Q("mine") == "1") { where += " AND a.AssignedTo = @me"; p.Add("@me"); p.Add(c.Session.UserName); }
            var rows = Sql.Query("SELECT TOP (200) a.Id, a.CreatedAt, a.CreatedBy, t.Name AS Tpl, a.TemplateId, a.SheetId, a.SlotKey, a.MachineId, a.TargetLabel, a.Title, a.Detail, a.Status, a.AssignedTo, a.DueAt, a.StartedAt, a.DoneAt, a.DoneBy, a.DoneNote, a.PhotoBefore, a.PhotoAfter " +
                                 "FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId" + where + " ORDER BY CASE WHEN a.Status IN ('New','Doing') THEN 0 ELSE 1 END, a.CreatedAt DESC", p.ToArray());
            object users = c.Session.Role >= Role.Engineer ? (object)Sql.Query("SELECT UserName, FullName FROM dbo.AppUser WHERE Active = 1 AND Role IN ('Supervisor','Engineer','Admin') ORDER BY FullName, UserName") : null;
            return Json.Obj("actions", rows, "users", users, "canAssign", c.Session.Role >= Role.Engineer);
        }

        static object ActionUpdate(Ctx c)
        {
            NeedInstalled();
            int id; if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã việc không hợp lệ.");
            string op = c.Need("op");
            var r = Sql.Query("SELECT a.*, t.Name AS Tpl FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId WHERE a.Id = @i", "@i", id);
            if (r.Rows.Count == 0) throw new ApiException(404, "Không có việc này."); var a = r.Rows[0]; string st = (string)a["Status"]; string me = c.Session.UserName;
            bool open = st == "New" || st == "Doing";
            if (op == "take")
            {
                if (c.Session.Role < Role.Supervisor) throw new ApiException(403, "Chỉ Tổ trưởng trở lên nhận việc xử lý.");
                if (!open) throw new ApiException(409, "Việc đã đóng.");
                Sql.Exec("UPDATE dbo.CsAction SET Status = 'Doing', StartedAt = ISNULL(StartedAt, SYSDATETIME()), AssignedTo = ISNULL(AssignedTo, @u) WHERE Id = @i", "@u", me, "@i", id);
            }
            else if (op == "assign")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên giao việc.");
                if (!open) throw new ApiException(409, "Việc đã đóng.");
                string to = c.S("assignedTo", "").Trim(); if (to.Length > 50) throw new ApiException(400, "Tên người nhận không hợp lệ.");
                if (to.Length > 0 && Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE UserName = @u AND Active = 1", "@u", to)) == 0) throw new ApiException(400, "Người dùng không tồn tại.");
                Sql.Exec("UPDATE dbo.CsAction SET AssignedTo = @a WHERE Id = @i", "@a", (object)(to.Length == 0 ? null : to), "@i", id);
            }
            else if (op == "done")
            {
                if (c.Session.Role < Role.Supervisor) throw new ApiException(403, "Chỉ Tổ trưởng trở lên đóng việc xử lý.");
                if (!open) throw new ApiException(409, "Việc đã đóng.");
                string note = c.S("note", "").Trim(); if (note.Length < 3) throw new ApiException(400, "Ghi cách xử lý (ít nhất 3 ký tự).");
                if (note.Length > 500) note = note.Substring(0, 500);
                int? photo = null; string dataUrl = c.S("photo");
                if (!string.IsNullOrEmpty(dataUrl))
                {
                    var now = DateTime.Now; string who = string.IsNullOrWhiteSpace(c.Session.FullName) ? me : c.Session.FullName.Trim();
                    string stamp = now.ToString("dd/MM/yyyy HH:mm:ss") + " · " + who + " · Đã xử lý · " + Convert.ToString(a["TargetLabel"]);
                    string rel = PhotoStore.Save(PhotoStore.XuLyBatThuong, dataUrl, "A" + id, stamp, now);
                    photo = Convert.ToInt32(Sql.Scalar("INSERT dbo.CsPhoto (SheetId, SlotKey, ItemKey, FileName, UploadedBy, Attached) OUTPUT INSERTED.Id VALUES (@s, 'ACT', @i, @f, @u, 1)", "@s", a["SheetId"], "@i", "A" + id, "@f", rel, "@u", me));
                }
                Sql.Exec("UPDATE dbo.CsAction SET Status = 'Done', DoneAt = SYSDATETIME(), DoneBy = @u, DoneNote = @n, PhotoAfter = @p, StartedAt = ISNULL(StartedAt, SYSDATETIME()), AssignedTo = ISNULL(AssignedTo, @u) WHERE Id = @i", "@u", me, "@n", note, "@p", (object)photo, "@i", id);
            }
            else if (op == "reopen")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên mở lại việc.");
                Sql.Exec("UPDATE dbo.CsAction SET Status = 'New', DoneAt = NULL, DoneBy = NULL, DoneNote = NULL WHERE Id = @i", "@i", id);
            }
            else if (op == "cancel")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên hủy việc.");
                string note = c.S("note", "").Trim(); if (note.Length < 3) throw new ApiException(400, "Ghi lý do hủy.");
                Sql.Exec("UPDATE dbo.CsAction SET Status = 'Cancel', DoneAt = SYSDATETIME(), DoneBy = @u, DoneNote = @n WHERE Id = @i AND Status IN ('New','Doing')", "@u", me, "@n", note.Length > 500 ? note.Substring(0, 500) : note, "@i", id);
            }
            else throw new ApiException(400, "Thao tác không hợp lệ.");
            c.Audit("Check sheet việc cần xử lý " + op, "#" + id + " " + Convert.ToString(a["Title"]));
            return Json.Obj("ok", true);
        }

        /// <summary>Máy đang lắp khuôn nhưng chưa có phiếu "sau thay khuôn" sau lúc lắp.</summary>
        static List<Dictionary<string, object>> PendingAfterMold()
        {
            var list = new List<Dictionary<string, object>>();
            if (!Installed()) return list;
            foreach (DataRow tr in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND TargetKind = 'Machine' AND CurrentVerId IS NOT NULL").Rows)
            {
                var t = ReadTpl(tr); var def = ParseDef(VerJson(t.CurrentVerId)); if (def.Trigger != "moldchange") continue;
                var ids = TargetListOf(t).Select(x => Convert.ToInt32(x)).ToList();
                var cur = Sql.Query("SELECT i.MachineId, m.Code, i.StartTime, " + Api.MoldNameSqlPublic + " AS MoldName FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                                    "WHERE i.EndTime IS NULL AND i.MoldId IS NOT NULL AND i.StartTime >= DATEADD(day, -14, SYSDATETIME())");
                foreach (DataRow r in cur.Rows)
                {
                    int mid = Convert.ToInt32(r["MachineId"]); if (ids.Count > 0 && !ids.Contains(mid)) continue;
                    var since = (DateTime)r["StartTime"];
                    int done = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId WHERE s.TemplateId = @t AND s.TargetKey = @k AND k.FilledAt > @a",
                                                          "@t", t.Id, "@k", "M" + mid, "@a", since));
                    if (done > 0) continue;
                    list.Add(new Dictionary<string, object> { { "machineId", mid }, { "machine", r["Code"] }, { "templateId", t.Id }, { "template", t.Name }, { "since", since }, { "mold", Convert.ToString(r["MoldName"]) } });
                }
            }
            return list;
        }

        /// <summary>Cờ theo máy cho Tổng quan / Hoạt động máy: số việc đang mở + phiếu sau thay khuôn còn thiếu.</summary>
        static object MachineFlags(Ctx c)
        {
            var map = new Dictionary<int, Dictionary<string, object>>();
            Func<int, Dictionary<string, object>> M = id => { Dictionary<string, object> d; if (!map.TryGetValue(id, out d)) map[id] = d = new Dictionary<string, object> { { "machineId", id }, { "actions", 0 }, { "afterMold", new List<object>() } }; return d; };
            if (Installed())
            {
                if (ActionsInstalled())
                    foreach (DataRow r in Sql.Query("SELECT MachineId, COUNT(*) AS N FROM dbo.CsAction WHERE Status IN ('New','Doing') AND MachineId IS NOT NULL GROUP BY MachineId").Rows)
                        M(Convert.ToInt32(r["MachineId"]))["actions"] = Convert.ToInt32(r["N"]);
                foreach (var p in PendingAfterMold()) ((List<object>)M((int)p["machineId"])["afterMold"]).Add(Json.Obj("templateId", p["templateId"], "template", p["template"], "since", p["since"], "mold", p["mold"]));
            }
            return Json.Obj("machines", map.Values.ToList());
        }

        /// <summary>Thư viện ảnh check sheet: mặc định chỉ ảnh của mục NG; lọc theo mẫu, đối tượng, hạng mục, ngày.</summary>
        static object PhotoLibrary(Ctx c)
        {
            NeedInstalled(); DateTime from, to; Range(c, out from, out to);
            if ((to - from).TotalDays < 1) from = to.AddDays(-30);
            string where = " WHERE p.Attached = 1 AND p.SlotKey <> 'ACT' AND s.WorkDate BETWEEN @a AND @b"; var pr = new List<object> { "@a", from, "@b", to };
            if (c.Q("all") != "1") where += " AND r.Status = 'NG'";
            int tpl = c.QInt("template") ?? 0; if (tpl > 0) where += " AND s.TemplateId = " + tpl;
            string tgt = c.Q("target"); if (tgt != null) { where += " AND s.TargetLabel = @g"; pr.Add("@g"); pr.Add(tgt); }
            string item = c.Q("item"); if (item != null && KeyRx.IsMatch(item)) { where += " AND p.ItemKey = @ik"; pr.Add("@ik"); pr.Add(item); }
            var t = Sql.Query("SELECT TOP (120) p.Id, p.UploadedAt, p.UploadedBy, s.Id AS SheetId, s.TemplateId, tp.Name AS Tpl, s.TargetLabel, s.WorkDate, s.VerId, p.SlotKey, p.ItemKey, r.Status, r.Symbol, r.NumValue, r.TextValue, r.Note " +
                              "FROM dbo.CsPhoto p JOIN dbo.CsResult r ON r.SheetId = p.SheetId AND r.SlotKey = p.SlotKey AND r.ItemKey = p.ItemKey JOIN dbo.CsSheet s ON s.Id = p.SheetId JOIN dbo.CsTemplate tp ON tp.Id = s.TemplateId" + where + " ORDER BY p.Id DESC", pr.ToArray());
            var defs = new Dictionary<int, Def>(); var list = new List<object>();
            foreach (DataRow r in t.Rows)
            {
                int ver = Convert.ToInt32(r["VerId"]); Def d; if (!defs.TryGetValue(ver, out d)) defs[ver] = d = ParseDef(VerJson(ver));
                var it = d.Items.FirstOrDefault(x => x.Key == (string)r["ItemKey"]); var sl = d.Slots.FirstOrDefault(x => x.Key == (string)r["SlotKey"]);
                string val = it == null ? "" : it.Type == "sym" ? Convert.ToString(r["Symbol"]) : it.Type == "num" ? (r["NumValue"] is DBNull ? "" : csNum(r["NumValue"]) + (string.IsNullOrEmpty(it.Unit) ? "" : " " + it.Unit)) : Convert.ToString(r["TextValue"]);
                list.Add(Json.Obj("id", r["Id"], "at", r["UploadedAt"], "by", r["UploadedBy"], "template", r["Tpl"], "target", r["TargetLabel"], "date", ((DateTime)r["WorkDate"]).ToString("yyyy-MM-dd"),
                                  "slot", sl == null ? "" : sl.Label, "item", it == null ? (string)r["ItemKey"] : it.Text, "itemKey", r["ItemKey"], "status", r["Status"], "value", val, "note", r["Note"], "sheetId", r["SheetId"]));
            }
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "photos", list);
        }
        static string csNum(object o) { return Convert.ToDouble(o).ToString("0.###", CultureInfo.InvariantCulture); }

        // ================================================================== nhắc trước giờ điền / chưa kiểm sau thay khuôn (Notify.cs gọi)
        /// <summary>CHECK_DUE: cột sắp đến hạn (trong rule.Thr phút) mà chưa điền; gộp theo mẫu + đối tượng + ngày.</summary>
        internal static List<NotifyApi.Incident> DetectDue(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            var now = DateTime.Now; int lead = (int)Math.Max(1, rule.Thr);
            foreach (DataRow r in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND CurrentVerId IS NOT NULL").Rows)
            {
                var t = ReadTpl(r); if (t.Kind == "Mold") continue;
                var curDef = ParseDef(VerJson(t.CurrentVerId)); if (!curDef.NotifyLate || curDef.Trigger != "") continue;
                var targets = ExpectedTargets(t); if (targets.Count == 0) continue;
                foreach (var date in new[] { now.Date, now.Date.AddDays(-1) })
                {
                    var sheets = Sql.Query("SELECT Id, VerId, TargetKey FROM dbo.CsSheet WHERE TemplateId = @t AND WorkDate = @d", "@t", t.Id, "@d", date).Rows.Cast<DataRow>().ToList();
                    var done = new HashSet<string>(Sql.Query("SELECT k.SheetId, k.SlotKey FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId WHERE s.TemplateId = @t AND s.WorkDate = @d", "@t", t.Id, "@d", date).Rows.Cast<DataRow>().Select(x => x[0] + "|" + x[1]));
                    foreach (var tg in targets)
                    {
                        var sh = sheets.FirstOrDefault(x => (string)x["TargetKey"] == tg.Key);
                        var def = sh == null ? curDef : ParseDef(VerJson(Convert.ToInt32(sh["VerId"])));
                        Slot first = null;
                        foreach (var s in def.Slots)
                        {
                            var due = DueAt(date, s); if (now >= due || now < due.AddMinutes(-lead)) continue;
                            if (InjectionCollector.Core.SysSettings.Bool("holidaySkipNotify") && !WorkCalendar.IsWorkingAt(due.AddMinutes(-1))) continue;
                            if (sh != null && done.Contains(sh["Id"] + "|" + s.Key)) continue;
                            if (first == null || due < DueAt(date, first)) first = s;
                        }
                        if (first == null) continue;
                        var inc = new NotifyApi.Incident { Id = t.Id, MachineId = tg.Id, Key = "DUE:" + t.Id + ":" + tg.Key + ":" + date.ToString("yyyyMMdd") + ":" + first.Key };
                        inc.Vars["mau"] = t.Name; inc.Vars["doi_tuong"] = tg.Label; inc.Vars["cot"] = first.Label; inc.Vars["han"] = DueAt(date, first).ToString("HH:mm");
                        inc.Vars["phut"] = Math.Max(0, (int)Math.Ceiling((DueAt(date, first) - now).TotalMinutes)).ToString();
                        list.Add(inc);
                    }
                }
            }
            return list;
        }

        /// <summary>CHECK_MOLD: máy đã lắp khuôn quá rule.Thr phút mà chưa có phiếu "sau thay khuôn".</summary>
        internal static List<NotifyApi.Incident> DetectMold(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>();
            foreach (var p in PendingAfterMold())
            {
                var since = (DateTime)p["since"]; if ((DateTime.Now - since).TotalMinutes < rule.Thr) continue;
                var inc = new NotifyApi.Incident { Id = (int)p["machineId"], MachineId = (int)p["machineId"], Key = "MOLD:" + p["templateId"] + ":" + p["machineId"] + ":" + since.ToString("yyyyMMddHHmm") };
                inc.Vars["may"] = Convert.ToString(p["machine"]); inc.Vars["khuon"] = Convert.ToString(p["mold"]); inc.Vars["mau"] = Convert.ToString(p["template"]); inc.Vars["gio"] = since.ToString("HH:mm");
                inc.Vars["phut"] = ((int)(DateTime.Now - since).TotalMinutes).ToString();
                list.Add(inc);
            }
            return list;
        }

        // ================================================================== thống kê (23/11/2026 – specs\003-checksheet-reports)
        static void Range(Ctx c, out DateTime from, out DateTime to)
        {
            to = ParseDate(c.Q("to"), DateTime.Now.Date); from = ParseDate(c.Q("from"), new DateTime(to.Year, to.Month, 1));
            if (from > to) { var t = from; from = to; to = t; }
            if ((to - from).TotalDays > 92) from = to.AddDays(-92);
        }
        static List<Target> ExpectedTargets(Tpl t)
        {
            var list = new List<Target>();
            if (t.Kind == "Machine")
            {
                var ids = TargetListOf(t).Select(x => Convert.ToInt32(x)).ToList();
                foreach (DataRow m in Sql.Query("SELECT MachineId, Code FROM dbo.Machine WHERE Enabled = 1" + (ids.Count > 0 ? " AND MachineId IN (" + string.Join(",", ids) + ")" : "") + " ORDER BY Code").Rows)
                    list.Add(new Target { Key = "M" + m["MachineId"], Id = Convert.ToInt32(m["MachineId"]), Label = (string)m["Code"] });
            }
            else if (t.Kind == "Line" || t.Kind == "Other") foreach (var x in TargetListOf(t)) list.Add(new Target { Key = "L:" + Convert.ToString(x), Label = Convert.ToString(x) });
            return list;
        }

        /// <summary>Tỉ lệ điền đúng hạn: mẫu × đối tượng, theo cột (ca / giờ) và theo người điền. Chỉ mẫu có danh sách đối tượng bắt buộc (máy / line / khác).</summary>
        static object StatsCompliance(Ctx c)
        {
            NeedInstalled(); DateTime from, to; Range(c, out from, out to); var now = DateTime.Now;
            int onlyTpl = c.QInt("template") ?? 0;
            var rows = new List<object>(); var users = new Dictionary<string, int[]>(); var slotAgg = new Dictionary<string, object[]>();
            foreach (DataRow tr in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE CurrentVerId IS NOT NULL" + (onlyTpl > 0 ? " AND Id = " + onlyTpl : " AND Active = 1") + " ORDER BY Sort, Name").Rows)
            {
                var t = ReadTpl(tr); var targets = ExpectedTargets(t); if (targets.Count == 0) continue;
                var curDef = ParseDef(VerJson(t.CurrentVerId)); if (curDef.Trigger != "") continue;
                var first = (Sql.Scalar("SELECT MIN(CreatedAt) FROM dbo.CsTemplateVer WHERE TemplateId = @t", "@t", t.Id) as DateTime?) ?? DateTime.MinValue;
                var sheets = new Dictionary<string, Tuple<int, int>>();
                foreach (DataRow s in Sql.Query("SELECT Id, VerId, TargetKey, WorkDate FROM dbo.CsSheet WHERE TemplateId = @t AND WorkDate BETWEEN @a AND @b", "@t", t.Id, "@a", from, "@b", to).Rows)
                    sheets[s["TargetKey"] + "|" + ((DateTime)s["WorkDate"]).ToString("yyyyMMdd")] = Tuple.Create(Convert.ToInt32(s["Id"]), Convert.ToInt32(s["VerId"]));
                var slotRows = new Dictionary<string, DataRow>();
                foreach (DataRow s in Sql.Query("SELECT k.SheetId, k.SlotKey, k.FilledBy, k.FilledAt, k.IsLate, k.NotApplicable FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId WHERE s.TemplateId = @t AND s.WorkDate BETWEEN @a AND @b", "@t", t.Id, "@a", from, "@b", to).Rows)
                    slotRows[s["SheetId"] + "|" + s["SlotKey"]] = s;
                var defs = new Dictionary<int, Def>();
                foreach (var tg in targets)
                {
                    int ontime = 0, late = 0, missing = 0, pending = 0, na = 0;
                    for (var d = from; d <= to; d = d.AddDays(1))
                    {
                        Tuple<int, int> sh; sheets.TryGetValue(tg.Key + "|" + d.ToString("yyyyMMdd"), out sh);
                        Def def; if (sh == null) def = curDef; else { if (!defs.TryGetValue(sh.Item2, out def)) defs[sh.Item2] = def = ParseDef(VerJson(sh.Item2)); }
                        foreach (var s in def.Slots)
                        {
                            if (DueAt(d, s) > now || (DueAt(d, s) < first && sh == null)) continue;
                            DataRow row = null; if (sh != null) slotRows.TryGetValue(sh.Item1 + "|" + s.Key, out row);
                            string sk = t.Name + "|" + s.Label; object[] a; if (!slotAgg.TryGetValue(sk, out a)) slotAgg[sk] = a = new object[] { t.Name, s.Label, 0, 0, 0, 0 };
                            if (row != null && Convert.ToBoolean(row["NotApplicable"])) { na++; continue; }
                            if (row != null)
                            {
                                bool isLate = Convert.ToBoolean(row["IsLate"]) || (DateTime)row["FilledAt"] > GraceEnd(d, s);
                                if (isLate) { late++; a[4] = (int)a[4] + 1; } else { ontime++; a[3] = (int)a[3] + 1; }
                                a[2] = (int)a[2] + 1;
                                string u = row["FilledBy"] as string ?? "?"; int[] ua; if (!users.TryGetValue(u, out ua)) users[u] = ua = new int[3];
                                ua[0]++; if (isLate) ua[2]++; else ua[1]++;
                            }
                            else if (now > BuEnd(d)) { missing++; a[2] = (int)a[2] + 1; a[5] = (int)a[5] + 1; }
                            else { pending++; a[2] = (int)a[2] + 1; }
                        }
                    }
                    int expected = ontime + late + missing + pending;
                    if (expected + na > 0) rows.Add(Json.Obj("template", t.Name, "target", tg.Label, "expected", expected, "onTime", ontime, "late", late, "missing", missing, "pending", pending, "na", na,
                                                              "rate", expected - pending > 0 ? (object)Math.Round(100.0 * ontime / (expected - pending), 1) : null));
                }
            }
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "rows", rows,
                            "slots", slotAgg.Values.Select(a => Json.Obj("template", a[0], "slot", a[1], "expected", a[2], "onTime", a[3], "late", a[4], "missing", a[5])).ToList(),
                            "users", users.OrderByDescending(kv => kv.Value[0]).Select(kv => Json.Obj("user", kv.Key, "filled", kv.Value[0], "onTime", kv.Value[1], "late", kv.Value[2])).ToList());
        }

        /// <summary>Pareto hạng mục NG: số lần NG / tổng số lần kiểm theo hạng mục và theo đối tượng.</summary>
        static object StatsPareto(Ctx c)
        {
            NeedInstalled(); DateTime from, to; Range(c, out from, out to);
            int tpl = c.QInt("template") ?? 0; string tgt = c.Q("target");
            string where = " WHERE s.WorkDate BETWEEN @a AND @b" + (tpl > 0 ? " AND s.TemplateId = " + tpl : "") + (tgt != null ? " AND s.TargetLabel = @g" : "");
            object[] p = tgt != null ? new object[] { "@a", from, "@b", to, "@g", tgt } : new object[] { "@a", from, "@b", to };
            var ng = Sql.Query("SELECT s.TemplateId, t.Name AS Tpl, r.ItemKey, s.TargetLabel, COUNT(*) AS N FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId" +
                               where + " AND r.Status = 'NG' GROUP BY s.TemplateId, t.Name, r.ItemKey, s.TargetLabel", p);
            var tot = Sql.Query("SELECT s.TemplateId, r.ItemKey, s.TargetLabel, COUNT(*) AS N FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId" + where + " GROUP BY s.TemplateId, r.ItemKey, s.TargetLabel", p);
            var texts = new Dictionary<int, Dictionary<string, string>>();
            Func<int, string, string> TextOf = (ti, ik) =>
            {
                Dictionary<string, string> m; if (!texts.TryGetValue(ti, out m))
                {
                    texts[ti] = m = new Dictionary<string, string>();
                    foreach (DataRow v in Sql.Query("SELECT Definition FROM dbo.CsTemplateVer WHERE TemplateId = @t ORDER BY Ver", "@t", ti).Rows)
                        foreach (var it in ParseDef((string)v[0]).Items) m[it.Key] = it.Text;
                }
                string x; return m.TryGetValue(ik, out x) ? x : ik;
            };
            var items = new Dictionary<string, object[]>(); var targets = new Dictionary<string, object[]>();
            foreach (DataRow r in tot.Rows)
            {
                string ik = r["TemplateId"] + "|" + r["ItemKey"]; object[] a; if (!items.TryGetValue(ik, out a)) items[ik] = a = new object[] { null, null, 0, 0 }; a[3] = (int)a[3] + Convert.ToInt32(r["N"]);
                string tk = r["TemplateId"] + "|" + r["TargetLabel"]; if (!targets.TryGetValue(tk, out a)) targets[tk] = a = new object[] { null, r["TargetLabel"], 0, 0 }; a[3] = (int)a[3] + Convert.ToInt32(r["N"]);
            }
            foreach (DataRow r in ng.Rows)
            {
                int ti = Convert.ToInt32(r["TemplateId"]); int n = Convert.ToInt32(r["N"]);
                var a = items[ti + "|" + r["ItemKey"]]; a[0] = r["Tpl"]; a[1] = TextOf(ti, (string)r["ItemKey"]); a[2] = (int)a[2] + n;
                var b = targets[ti + "|" + r["TargetLabel"]]; b[0] = r["Tpl"]; b[2] = (int)b[2] + n;
            }
            Func<IEnumerable<object[]>, List<object>> Fmt = src =>
            {
                var l = src.Where(a => (int)a[2] > 0).OrderByDescending(a => (int)a[2]).Take(15).ToList(); int sum = l.Sum(a => (int)a[2]), cum = 0; var o = new List<object>();
                foreach (var a in l) { cum += (int)a[2]; o.Add(Json.Obj("template", a[0], "name", a[1], "ng", a[2], "total", a[3], "rate", (int)a[3] > 0 ? Math.Round(100.0 * (int)a[2] / (int)a[3], 1) : 0, "cum", sum > 0 ? Math.Round(100.0 * cum / sum, 1) : 0)); }
                return o;
            };
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "items", Fmt(items.Values), "targets", Fmt(targets.Values));
        }

        /// <summary>Xu hướng một hạng mục số đo của một đối tượng: các điểm + giới hạn trên / dưới của mẫu hiện tại.</summary>
        static object StatsTrend(Ctx c)
        {
            NeedInstalled(); DateTime from, to; Range(c, out from, out to);
            var t = LoadTpl(c.QInt("template") ?? 0); var tg = ResolveTarget(t, c.Q("target")); string key = c.Q("item"); if (string.IsNullOrEmpty(key)) throw new ApiException(400, "Chọn hạng mục.");
            var it = ParseDef(VerJson(t.CurrentVerId)).Items.FirstOrDefault(x => x.Key == key && x.Type == "num");
            if (it == null) throw new ApiException(400, "Hạng mục không phải số đo.");
            var pts = new List<object>(); var defs = new Dictionary<int, Def>();
            foreach (DataRow r in Sql.Query("SELECT r.NumValue, r.Status, r.FilledAt, r.FilledBy, r.SlotKey, s.WorkDate, s.VerId FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId " +
                                            "WHERE s.TemplateId = @t AND s.TargetKey = @k AND r.ItemKey = @i AND r.NumValue IS NOT NULL AND s.WorkDate BETWEEN @a AND @b ORDER BY s.WorkDate, r.SlotKey",
                                            "@t", t.Id, "@k", tg.Key, "@i", key, "@a", from, "@b", to).Rows)
            {
                // thời điểm đo = ngày làm việc + giờ của cột (không dùng giờ nhập, vì điền bù sẽ lệch)
                int ver = Convert.ToInt32(r["VerId"]); Def d; if (!defs.TryGetValue(ver, out d)) defs[ver] = d = ParseDef(VerJson(ver));
                var sl = d.Slots.FirstOrDefault(x => x.Key == (string)r["SlotKey"]); var wd = ((DateTime)r["WorkDate"]).Date;
                var when = sl == null ? wd.AddHours(12) : DueAt(wd, sl);
                pts.Add(Json.Obj("t", when, "v", r["NumValue"], "st", r["Status"], "by", r["FilledBy"], "slot", sl == null ? "" : sl.Label, "date", wd.ToString("yyyy-MM-dd")));
            }
            pts = pts.OrderBy(p => (DateTime)((Dictionary<string, object>)p)["t"]).ToList();
            
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "text", it.Text, "unit", it.Unit, "min", it.Min, "max", it.Max, "target", tg.Label, "points", pts);
        }

        // ================================================================== thông báo (Notify.cs gọi)
        /// <summary>CHECK_NG: ô bất thường vừa lưu, cột chưa xác nhận, trong vòng rule.Thr giờ.</summary>
        internal static List<NotifyApi.Incident> DetectNg(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            var t = Sql.Query("SELECT r.Id, r.SheetId, r.SlotKey, r.ItemKey, r.Symbol, r.NumValue, r.TextValue, r.FilledBy, r.FilledAt, s.TemplateId, s.TargetLabel, s.VerId, t.Name " +
                              "FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                              "JOIN dbo.CsSlot k ON k.SheetId = r.SheetId AND k.SlotKey = r.SlotKey " +
                              "WHERE r.Status = 'NG' AND k.ConfirmedAt IS NULL AND k.NotApplicable = 0 AND r.FilledAt >= DATEADD(minute, -@m, SYSDATETIME())", "@m", (int)(Math.Max(1, rule.Thr) * 60));
            var defs = new Dictionary<int, Def>();
            foreach (DataRow r in t.Rows)
            {
                int ver = Convert.ToInt32(r["VerId"]); Def d; if (!defs.TryGetValue(ver, out d)) defs[ver] = d = ParseDef(VerJson(ver));
                if (!d.NotifyNg) continue;
                var it = d.Items.FirstOrDefault(x => x.Key == (string)r["ItemKey"]); if (it == null) continue;
                var sl = d.Slots.FirstOrDefault(x => x.Key == (string)r["SlotKey"]);
                string val = it.Type == "sym" ? (string)r["Symbol"] : it.Type == "num" ? (r["NumValue"] is DBNull ? "" : Convert.ToDouble(r["NumValue"]).ToString("0.##", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(it.Unit) ? "" : " " + it.Unit)) : (r["TextValue"] as string ?? "");
                var inc = new NotifyApi.Incident { Id = Convert.ToInt32(r["SheetId"]), Key = "CHK:" + r["SheetId"] + ":" + r["SlotKey"] + ":" + r["ItemKey"] };
                inc.Vars["mau"] = (string)r["Name"]; inc.Vars["doi_tuong"] = (string)r["TargetLabel"]; inc.Vars["hang_muc"] = it.Text; inc.Vars["gia_tri"] = val;
                inc.Vars["cot"] = sl == null ? (string)r["SlotKey"] : sl.Label; inc.Vars["nguoi"] = r["FilledBy"] as string ?? ""; inc.Vars["gio"] = ((DateTime)r["FilledAt"]).ToString("HH:mm");
                list.Add(inc);
            }
            return list;
        }

        /// <summary>CHECK_LATE: cột đã quá hạn (+ rule.Thr phút) mà chưa điền / chưa đánh dấu Không áp dụng; chỉ xét 2 ngày làm việc gần nhất và đối tượng khai báo trong mẫu.</summary>
        internal static List<NotifyApi.Incident> DetectLate(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            var now = DateTime.Now;
            foreach (DataRow r in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND CurrentVerId IS NOT NULL").Rows)
            {
                var t = ReadTpl(r); if (t.Kind == "Mold") continue;           // khuôn không có danh sách bắt buộc
                var targets = new List<Target>();
                if (t.Kind == "Machine")
                {
                    var ids = TargetListOf(t).Select(x => Convert.ToInt32(x)).ToList();
                    foreach (DataRow m in Sql.Query("SELECT MachineId, Code FROM dbo.Machine WHERE Enabled = 1" + (ids.Count > 0 ? " AND MachineId IN (" + string.Join(",", ids) + ")" : "")).Rows)
                        targets.Add(new Target { Key = "M" + m["MachineId"], Id = Convert.ToInt32(m["MachineId"]), Label = (string)m["Code"] });
                }
                else foreach (var x in TargetListOf(t)) targets.Add(new Target { Key = "L:" + Convert.ToString(x), Label = Convert.ToString(x) });
                var curDef = ParseDef(VerJson(t.CurrentVerId)); if (!curDef.NotifyLate || curDef.Trigger != "") continue;
                var verCreated = (Sql.Scalar("SELECT CreatedAt FROM dbo.CsTemplateVer WHERE Id = @i", "@i", t.CurrentVerId) as DateTime?) ?? DateTime.MinValue;
                foreach (var date in new[] { now.Date, now.Date.AddDays(-1) })
                {
                    var sheets = Sql.Query("SELECT Id, VerId, TargetKey FROM dbo.CsSheet WHERE TemplateId = @t AND WorkDate = @d", "@t", t.Id, "@d", date).Rows.Cast<DataRow>().ToList();
                    var done = new HashSet<string>(Sql.Query("SELECT k.SheetId, k.SlotKey FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId WHERE s.TemplateId = @t AND s.WorkDate = @d", "@t", t.Id, "@d", date)
                                                        .Rows.Cast<DataRow>().Select(x => x[0] + "|" + x[1]));
                    foreach (var tg in targets)
                    {
                        var sh = sheets.FirstOrDefault(x => (string)x["TargetKey"] == tg.Key);
                        var def = sh == null ? curDef : ParseDef(VerJson(Convert.ToInt32(sh["VerId"])));
                        // gộp theo (mẫu, đối tượng, ngày): 1 thông báo cho mọi cột quá hạn – tránh báo từng giờ với mẫu nhiều cột
                        var late = new List<Slot>();
                        foreach (var s in def.Slots)
                        {
                            var due = GraceEnd(date, s).AddMinutes(rule.Thr);
                            if (now < due || now > due.AddHours(24)) continue;
                            if (DueAt(date, s) < verCreated) continue;                   // mẫu chưa tồn tại lúc đó
                            if (InjectionCollector.Core.SysSettings.Bool("holidaySkipNotify") && !WorkCalendar.IsWorkingAt(DueAt(date, s).AddMinutes(-1))) continue;
                            if (sh != null && done.Contains(sh["Id"] + "|" + s.Key)) continue;
                            late.Add(s);
                        }
                        if (late.Count > 0)
                        {
                            var inc = new NotifyApi.Incident { Id = t.Id, MachineId = tg.Id, Key = "LATE:" + t.Id + ":" + tg.Key + ":" + date.ToString("yyyyMMdd") };
                            inc.Vars["mau"] = t.Name; inc.Vars["doi_tuong"] = tg.Label; inc.Vars["ngay"] = date.ToString("dd/MM");
                            inc.Vars["so_cot"] = late.Count.ToString();
                            inc.Vars["cot"] = string.Join(", ", late.Take(4).Select(x => x.Label)) + (late.Count > 4 ? "…" : "");
                            inc.Vars["han"] = DueAt(date, late[0]).ToString("HH:mm");
                            inc.Vars["target_id"] = tg.Id.HasValue ? tg.Id.Value.ToString() : tg.Label;     // mở đúng phiếu từ danh sách "Cần làm" (26/11/2026)
                            inc.Vars["date"] = date.ToString("yyyy-MM-dd");
                            list.Add(inc);
                        }
                    }
                }
            }
            return list;
        }
    }
}
