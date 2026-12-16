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
    internal static partial class CheckSheetApi
    {
        // ================================================================== định nghĩa mẫu (JSON bất biến)
        internal class Slot { public string Key, Label, Due = "08:00"; public bool NextDay; public int Grace = 60, OpenBefore = 120; }
        internal class Sym { public string Code, Label; public bool Abnormal; }
        internal class Item
        {
            public string Key, Group, Text, Std, Method, Type = "sym", Unit, Photo = "none", Note = "none", Only = "";
            public List<Sym> Syms = new List<Sym>(); public double? Min, Max; public bool Optional;
        }
        internal class Def { public List<Slot> Slots = new List<Slot>(); public List<Item> Items = new List<Item>(); public bool NotifyNg = true, NotifyLate = true; public string Trigger = ""; }
        internal class Tpl
        {
            public int Id, CurrentVerId; public string Code, Name, DocCode, Kind, FillRole, ConfirmRole, GroupCode; public bool Active; public string TargetList; public int Sort; public DateTime? ActivatedAt;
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
                string only = Str(d, "only", 10, ""); if (only != "std") only = "";
                outItems.Add(Json.Obj("key", key, "group", Str(d, "group", 60, ""), "text", text, "std", Str(d, "std", 300, ""), "method", Str(d, "method", 100, ""),
                    "type", type, "symbols", syms, "unit", Str(d, "unit", 12, ""), "min", min, "max", max, "photo", photo, "note", note, "optional", Bool(d, "optional", false), "only", only));
            }
            var nt = MiniJson.Obj(raw, "notify");
            var outDef = Json.Obj("slots", outSlots, "items", outItems, "notify", Json.Obj("onAbnormal", Bool(nt, "onAbnormal", true), "onLate", Bool(nt, "onLate", true)));
            string trig = Str(raw, "trigger", 12, "");
            if (trig == "moldchange" || trig == "weekly") outDef["trigger"] = trig;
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
                                    Only = MiniJson.Str(s, "only", "") ?? "",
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

        static DateTime DefaultDateFor(Tpl t, Def def, DateTime now)
        {
            if (EquipInstalled() && t != null && string.Equals(t.GroupCode, "EQUIP", StringComparison.OrdinalIgnoreCase))
            {
                DateTime d; string sk;
                DefaultEquipShift(now, out d, out sk);
                return d;
            }
            return DefaultDate(def, now);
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
                             CurrentVerId = r["CurrentVerId"] is DBNull ? 0 : Convert.ToInt32(r["CurrentVerId"]), Sort = Convert.ToInt32(r["Sort"]),
                             GroupCode = r.Table.Columns.Contains("GroupCode") ? (r["GroupCode"] as string) : null,
                             ActivatedAt = r.Table.Columns.Contains("ActivatedAt") && !(r["ActivatedAt"] is DBNull) ? Convert.ToDateTime(r["ActivatedAt"]) : (DateTime?)null };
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

        static bool CanFill(Ctx c, Tpl t)
        {
            if (EquipInstalled() && IsEquip(t))
                return c.Session.Role == Role.Admin || (IsDeptTb(c) && c.Session.Role >= Role.Supervisor);
            return c.Session.Role >= RoleOf(t.FillRole);
        }
        static bool OwnOpenEquipSlot(SheetRow sh, string slotKey, DateTime date, string user)
        {
            return sh != null && Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k AND FilledBy = @u AND NOT EXISTS (SELECT 1 FROM dbo.CsShiftRun WHERE GroupCode = 'EQUIP' AND WorkDate = @d AND SlotKey = @k)",
                                                            "@s", sh.Id, "@k", slotKey, "@u", user, "@d", date)) > 0;
        }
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
            w.Map("GET", "/api/checksheet-admin/slot/delete-info", Role.Admin, SlotDeleteInfo);
            w.Map("POST", "/api/checksheet-admin/slot/delete", Role.Admin, SlotDelete);
            w.Map("GET", "/api/checksheet/equip", Role.Viewer, EquipDashboard);
            w.Map("POST", "/api/checksheet/equip/complete", Role.Supervisor, EquipComplete);
            w.Map("POST", "/api/checksheet/equip/action/{id}", Role.Supervisor, EquipAction);
            w.Map("GET", "/api/checksheet/equip/history", Role.Viewer, EquipHistory);
            w.Map("POST", "/api/checksheet/equip/handover", Role.Supervisor, EquipHandoverCreate);
            w.Map("POST", "/api/checksheet/equip/handover/{id}", Role.Supervisor, EquipHandoverUpdate);
            w.Map("GET", "/api/checksheet/equip/handover/{id}/photo", Role.Viewer, EquipHandoverPhoto);
            w.Map("POST", "/api/checksheet/equip/std/{machineId}", Role.Admin, EquipStdToggle);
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
                list.Add(Json.Obj("id", t.Id, "name", t.Name, "docCode", t.DocCode, "kind", t.Kind, "groupCode", t.GroupCode, "canFill", CanFill(c, t), "canConfirm", CanConfirm(c, t),
                                  "targets", targets, "slots", def.Slots.Count, "numItems", def.Items.Where(i => i.Type == "num").Select(i => Json.Obj("key", i.Key, "text", i.Text, "unit", i.Unit, "min", i.Min, "max", i.Max)).ToList(), "defaultDate", DefaultDateFor(t, def, DateTime.Now).ToString("yyyy-MM-dd")));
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
                date = c.Q("date") == null ? DefaultDateFor(t, ParseDef(VerJson(t.CurrentVerId)), DateTime.Now) : ParseDate(c.Q("date"), DateTime.Now.Date);
                sh = FindSheet(t.Id, tg.Key, date);
            }
            bool eqInst = EquipInstalled();
            bool isEquip = eqInst && IsEquip(t);
            bool isStd = false;
            if (eqInst && t.Kind == "Machine" && tg.Id.HasValue)
                isStd = Convert.ToBoolean(Sql.Scalar("SELECT IsStandard FROM dbo.Machine WHERE MachineId = @i", "@i", tg.Id.Value));

            string defJson = VerJson(sh != null ? sh.VerId : t.CurrentVerId); var def = ParseDef(defJson); var now = DateTime.Now;
            var defObj = MiniJson.Parse(defJson) as Dictionary<string, object>;
            if (eqInst && !isStd && defObj != null)
            {
                var rawItems = MiniJson.Arr(defObj, "items");
                if (rawItems != null)
                {
                    var kept = new List<object>();
                    foreach (var o in rawItems)
                    {
                        var d = o as Dictionary<string, object>;
                        if (d != null && MiniJson.Str(d, "only", "") == "std") continue;
                        kept.Add(o);
                    }
                    defObj["items"] = kept;
                }
            }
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
                foreach (DataRow r in Sql.Query("SELECT SlotKey, ItemKey, Symbol, NumValue, TextValue, Status, Note, FilledBy, FilledAt" + (eqInst ? ", IssueType" : "") + " FROM dbo.CsResult WHERE SheetId = @s", "@s", sh.Id).Rows)
                {
                    string k = r["SlotKey"] + "|" + r["ItemKey"]; List<object> l; photos.TryGetValue(k, out l);
                    var ro = Json.Obj("symbol", r["Symbol"], "num", r["NumValue"], "text", r["TextValue"], "status", r["Status"], "note", r["Note"], "by", r["FilledBy"], "at", r["FilledAt"], "photos", l ?? new List<object>());
                    if (eqInst) ro["issue"] = r["IssueType"];
                    results[k] = ro;
                }
                foreach (var kv in photos) if (!results.ContainsKey(kv.Key)) results[kv.Key] = Json.Obj("photos", kv.Value);       // ảnh chờ của ô chưa lưu
            }
            var presets = new Dictionary<string, string>();
            if (isEquip)
            {
                foreach (DataRow pr in Sql.Query(
                    "SELECT r.ItemKey, r.Symbol FROM (" +
                    "SELECT r.ItemKey, r.Symbol, ROW_NUMBER() OVER (PARTITION BY r.ItemKey ORDER BY s.WorkDate DESC, r.FilledAt DESC, r.Id DESC) AS rn " +
                    "FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId WHERE s.TemplateId = @t AND s.TargetKey = @k AND s.WorkDate <= @d" +
                    ") r WHERE r.rn = 1 AND r.Symbol = N'KC'", "@t", t.Id, "@k", tg.Key, "@d", date).Rows)
                    presets[Convert.ToString(pr["ItemKey"])] = "KC";
                if (t.Kind == "Machine" && tg.Id.HasValue)
                {
                    DateTime curShiftDate; string curShiftSlot;
                    DefaultEquipShift(now, out curShiftDate, out curShiftSlot);
                    string reqSlot = c.Q("slot");
                    bool isCurShift = date == curShiftDate && (string.IsNullOrEmpty(reqSlot)
                        ? def.Slots.Any(s => s.Key == curShiftSlot)
                        : string.Equals(reqSlot, curShiftSlot, StringComparison.OrdinalIgnoreCase));
                    if (isCurShift)
                    {
                        bool hasShot30 = Convert.ToInt32(Sql.Scalar(
                            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.Shot WHERE MachineId = @m AND Ts >= DATEADD(minute, -30, SYSDATETIME()) AND ISNULL(ShotDelta, 1) > 0) THEN 1 ELSE 0 END",
                            "@m", tg.Id.Value)) == 1;
                        if (!hasShot30)
                            foreach (var it in def.Items)
                                if ((it.Only != "std" || isStd) && !presets.ContainsKey(it.Key) && it.Syms.Any(y => y.Code == "MD"))
                                    presets[it.Key] = "MD";
                    }
                }
            }
            var info = new Dictionary<string, object>();
            foreach (var s in def.Slots)
            {
                string state = def.Trigger != "" ? "open" : now < OpenFrom(date, s) ? "future" : now > BuEnd(date) ? "closed" : now > GraceEnd(date, s) ? "late" : "open";
                info[s.Key] = Json.Obj("due", DueAt(date, s), "openFrom", OpenFrom(date, s), "graceEnd", GraceEnd(date, s), "state", state);
            }
            return Json.Obj("template", Json.Obj("id", t.Id, "name", t.Name, "docCode", t.DocCode, "kind", t.Kind, "groupCode", t.GroupCode, "active", t.Active, "canFill", CanFill(c, t), "canConfirm", CanConfirm(c, t), "confirmRole", t.ConfirmRole),
                            "def", defObj, "sheet", Json.Obj("id", sh == null ? (int?)null : sh.Id, "target", tg.Id.HasValue ? tg.Id.Value.ToString() : tg.Label, "targetLabel", tg.Label, "workDate", date.ToString("yyyy-MM-dd"), "isStd", isStd),
                            "isStd", isStd, "presets", presets, "slots", slots, "results", results, "info", info, "now", now);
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
            // nhóm Thiết bị: người vừa điền được tự sửa phiếu của mình tới khi ca bấm Hoàn tất (16/12/2026)
            if (existing && !(IsEquip(t) && OwnOpenEquipSlot(sh0, slotKey, date, c.Session.UserName))) Access.RequireEdit("checksheet", c, "Tài khoản chỉ có quyền Nhập mới, không được sửa cột check sheet đã điền.");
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
            bool eqInst = EquipInstalled();
            bool isEquip = eqInst && IsEquip(t);
            bool isStd = false;
            if (eqInst && t.Kind == "Machine" && tg.Id.HasValue)
                isStd = Convert.ToBoolean(Sql.Scalar("SELECT IsStandard FROM dbo.Machine WHERE MachineId = @i", "@i", tg.Id.Value));
            foreach (var it in def.Items)
            {
                if (eqInst && it.Only == "std" && !isStd)
                {
                    if (oldRes.ContainsKey(it.Key)) { n++; sb.Append("DELETE dbo.CsResult WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = @ik" + n + ";"); P("@ik" + n, it.Key); }
                    oks.Add(it.Key);
                    continue;
                }
                Dictionary<string, object> d; byKey.TryGetValue(it.Key, out d);
                string symbol = null, text = null, note = null; double? num = null;
                string issue = isEquip && d != null ? (MiniJson.Str(d, "issue", "") ?? "").Trim().ToUpperInvariant() : null;
                if (string.IsNullOrEmpty(issue)) issue = null;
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
                if ((it.Photo == "always" || ((it.Photo == "abnormal" || isEquip) && status == "NG")) && mine.Count == 0) errors.Add(Short(it) + ": " + (it.Photo == "always" ? "bắt buộc chụp ảnh" : "bất thường – bắt buộc chụp ảnh"));
                if (isEquip && status == "NG")
                {
                    if (issue != "EQUIPMENT" && issue != "5S_TECH") errors.Add(Short(it) + ": bất thường – chọn phân loại lỗi (Thiết bị hoặc 5S / Kỹ thuật)");
                    if (note == null || note.Length < 5) errors.Add(Short(it) + ": bất thường – ghi chú tối thiểu 5 ký tự");
                }
                else if (it.Note == "abnormal" && status == "NG" && note == null) errors.Add(Short(it) + ": bất thường – bắt buộc ghi chú");
                if (status != "NG") issue = null;
                if (status == "NG") { anyNg++; ngs.Add(new NgInfo { It = it, Value = ValText(it, symbol, num, text) + (it.Type == "num" && !string.IsNullOrEmpty(it.Unit) ? " " + it.Unit : ""), Note = note, Photo = mine.Count > 0 ? (int?)Convert.ToInt32(mine[0]["Id"]) : null, IssueType = issue }); } else oks.Add(it.Key);
                n++;
                string a = "@ik" + n, sy2 = "@sy" + n, nu = "@nu" + n, tx = "@tx" + n, st = "@st" + n, nt = "@nt" + n;
                P(a, it.Key); P(sy2, (object)symbol); P(nu, (object)num); P(tx, (object)text); P(st, status); P(nt, (object)note);
                if (isEquip)
                {
                    string isn = "@is" + n; P(isn, (object)issue);
                    sb.Append("IF EXISTS (SELECT 1 FROM dbo.CsResult WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a + ") UPDATE dbo.CsResult SET Symbol = " + sy2 + ", NumValue = " + nu + ", TextValue = " + tx +
                              ", Status = " + st + ", Note = " + nt + ", IssueType = " + isn + ", FilledBy = @u, FilledAt = SYSDATETIME() WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a +
                              " ELSE INSERT dbo.CsResult (SheetId, SlotKey, ItemKey, Symbol, NumValue, TextValue, Status, Note, IssueType, FilledBy) VALUES (@sh, @sk, " + a + ", " + sy2 + ", " + nu + ", " + tx + ", " + st + ", " + nt + ", " + isn + ", @u);");
                }
                else
                {
                    sb.Append("IF EXISTS (SELECT 1 FROM dbo.CsResult WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a + ") UPDATE dbo.CsResult SET Symbol = " + sy2 + ", NumValue = " + nu + ", TextValue = " + tx +
                              ", Status = " + st + ", Note = " + nt + ", FilledBy = @u, FilledAt = SYSDATETIME() WHERE SheetId = @sh AND SlotKey = @sk AND ItemKey = " + a +
                              " ELSE INSERT dbo.CsResult (SheetId, SlotKey, ItemKey, Symbol, NumValue, TextValue, Status, Note, FilledBy) VALUES (@sh, @sk, " + a + ", " + sy2 + ", " + nu + ", " + tx + ", " + st + ", " + nt + ", @u);");
                }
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
            string slotSql;
            if (isEquip)
            {
                bool viaQr = c.S("viaQr", "") == "true";
                DateTime clientAt = now;
                string rawCa = c.S("clientAt", null);
                DateTime parsedCa;
                if (!string.IsNullOrWhiteSpace(rawCa) && DateTime.TryParse(rawCa, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsedCa))
                {
                    if (parsedCa.Kind == DateTimeKind.Utc) parsedCa = parsedCa.ToLocalTime();
                    else if (parsedCa.Kind == DateTimeKind.Unspecified) parsedCa = DateTime.SpecifyKind(parsedCa, DateTimeKind.Local);
                    if (parsedCa >= now.AddHours(-24) && parsedCa <= now.AddMinutes(5))
                        clientAt = parsedCa;
                }
                clientAt = new DateTime(clientAt.Year, clientAt.Month, clientAt.Day, clientAt.Hour, clientAt.Minute, clientAt.Second);
                bool isFast = false;
                int fastSec = SysSettings.Int("csFastSec");
                if (fastSec > 0)
                {
                    var prevAt = Sql.Scalar(
                        "SELECT TOP (1) k.ClientAt FROM dbo.CsSlot k " +
                        "JOIN dbo.CsSheet s ON s.Id = k.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                        "WHERE k.FilledBy = @u AND t.GroupCode IN ('EQUIP','EQUIPW') AND k.ClientAt IS NOT NULL " +
                        "AND NOT (k.SheetId = @sh AND k.SlotKey = @sk) AND s.TargetKey <> @tk " +
                        "AND k.ClientAt <= @ca ORDER BY k.ClientAt DESC",
                        "@u", c.Session.UserName, "@sh", sh.Id, "@sk", slotKey, "@tk", tg.Key, "@ca", clientAt) as DateTime?;
                    if (prevAt.HasValue && (clientAt - prevAt.Value).TotalSeconds < fastSec)
                        isFast = true;
                }
                slotSql = "IF EXISTS (SELECT 1 FROM dbo.CsSlot WHERE SheetId = @sh AND SlotKey = @sk) " +
                          "UPDATE dbo.CsSlot SET FilledBy = @u, FilledAt = SYSDATETIME(), ViaQr = @vq, ClientAt = @ca, IsFast = @fs WHERE SheetId = @sh AND SlotKey = @sk " +
                          "ELSE INSERT dbo.CsSlot (SheetId, SlotKey, FilledBy, IsLate, LateReason, ViaQr, ClientAt, IsFast) VALUES (@sh, @sk, @u, @late, @lr, @vq, @ca, @fs);";
                P("@vq", viaQr); P("@ca", clientAt); P("@fs", isFast);
            }
            else
            {
                slotSql = "IF EXISTS (SELECT 1 FROM dbo.CsSlot WHERE SheetId = @sh AND SlotKey = @sk) UPDATE dbo.CsSlot SET FilledBy = @u, FilledAt = SYSDATETIME() WHERE SheetId = @sh AND SlotKey = @sk " +
                          "ELSE INSERT dbo.CsSlot (SheetId, SlotKey, FilledBy, IsLate, LateReason) VALUES (@sh, @sk, @u, @late, @lr);";
            }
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

        static object SlotDeleteInfo(Ctx c)
        {
            NeedInstalled();
            int shId = c.QInt("sheetId") ?? 0; string slotKey = c.Q("slot") ?? "";
            if (shId <= 0 || string.IsNullOrEmpty(slotKey) || Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey)) == 0)
                throw new ApiException(404, "Cột này chưa có dữ liệu.");
            int results = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsResult WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey));
            int actions = 0, actPhotos = 0;
            if (ActionsInstalled())
            {
                actions = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsAction WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey));
                actPhotos = Convert.ToInt32(Sql.Scalar(
                    "SELECT COUNT(*) FROM dbo.CsPhoto WHERE SheetId = @s AND SlotKey = 'ACT' AND ItemKey IN (SELECT 'A' + CAST(Id AS varchar(20)) FROM dbo.CsAction WHERE SheetId = @s AND SlotKey = @k)",
                    "@s", shId, "@k", slotKey));
            }
            int photos = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsPhoto WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey)) + actPhotos;
            return Json.Obj("results", results, "actions", actions, "photos", photos);
        }

        static object SlotDelete(Ctx c)
        {
            NeedInstalled();
            int shId = c.NeedInt("sheetId"); string slotKey = c.Need("slot");
            string reason = (c.S("reason", "") ?? "").Trim();
            if (reason.Length < 3) throw new ApiException(400, "Ghi lý do xóa (ít nhất 3 ký tự).");
            if (reason.Length > 200) reason = reason.Substring(0, 200);

            bool actInst = ActionsInstalled(), eqInst = EquipInstalled();
            var files = new List<string>();
            string tplName = "", targetLabel = ""; DateTime workDate = DateTime.MinValue;

            Sql.Tx(tx =>
            {
                var dt = tx.Query(
                    "SELECT s.TemplateId, s.TargetLabel, s.WorkDate, t.Name AS TplName" + (eqInst ? ", t.GroupCode" : "") + " " +
                    "FROM dbo.CsSheet s JOIN dbo.CsSlot k ON k.SheetId = s.Id JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                    "WHERE s.Id = @s AND k.SlotKey = @k",
                    "@s", shId, "@k", slotKey);
                if (dt.Rows.Count == 0) throw new ApiException(404, "Cột này chưa có dữ liệu.");
                var row = dt.Rows[0];
                tplName = Convert.ToString(row["TplName"]);
                targetLabel = Convert.ToString(row["TargetLabel"]);
                workDate = ((DateTime)row["WorkDate"]).Date;
                string groupCode = eqInst ? (row["GroupCode"] as string) : null;

                var phSql = actInst
                    ? "SELECT Id, FileName FROM dbo.CsPhoto WHERE SheetId = @s AND (SlotKey = @k OR (SlotKey = 'ACT' AND ItemKey IN (SELECT 'A' + CAST(Id AS varchar(20)) FROM dbo.CsAction WHERE SheetId = @s AND SlotKey = @k)))"
                    : "SELECT Id, FileName FROM dbo.CsPhoto WHERE SheetId = @s AND SlotKey = @k";
                var phDt = tx.Query(phSql, "@s", shId, "@k", slotKey);
                var delPhotoIds = new List<int>();
                foreach (DataRow pr in phDt.Rows)
                {
                    delPhotoIds.Add(Convert.ToInt32(pr["Id"]));
                    string fn = pr["FileName"] as string;
                    if (!string.IsNullOrEmpty(fn)) files.Add(fn);
                }
                if (delPhotoIds.Count > 0)
                    tx.Exec("DELETE dbo.CsPhoto WHERE Id IN (" + string.Join(",", delPhotoIds) + ")");

                int actCount = actInst ? tx.Exec("DELETE dbo.CsAction WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey) : 0;
                int resCount = tx.Exec("DELETE dbo.CsResult WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey);
                int slotDel = tx.Exec("DELETE dbo.CsSlot WHERE SheetId = @s AND SlotKey = @k", "@s", shId, "@k", slotKey);
                if (slotDel == 0) throw new ApiException(404, "Cột này chưa có dữ liệu.");

                bool hasMoreSlots = Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.CsSlot WHERE SheetId = @s", "@s", shId)) > 0;
                bool hasMoreActions = actInst && Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.CsAction WHERE SheetId = @s", "@s", shId)) > 0;
                if (!hasMoreSlots && !hasMoreActions)
                {
                    foreach (DataRow rr in tx.Query("SELECT FileName FROM dbo.CsPhoto WHERE SheetId = @s", "@s", shId).Rows)
                    {
                        string fn = rr["FileName"] as string;
                        if (!string.IsNullOrEmpty(fn)) files.Add(fn);
                    }
                    tx.Exec("DELETE dbo.CsSheet WHERE Id = @s", "@s", shId);
                }

                if (eqInst && string.Equals(groupCode, "EQUIP", StringComparison.OrdinalIgnoreCase))
                    tx.Exec("DELETE dbo.CsShiftRun WHERE GroupCode = 'EQUIP' AND WorkDate = @d AND SlotKey = @k", "@d", workDate, "@k", slotKey);

                string oldVal = tplName + " / " + targetLabel + " / " + workDate.ToString("yyyy-MM-dd") + " / " + resCount + " kết quả, " + actCount + " việc, " + phDt.Rows.Count + " ảnh";
                if (oldVal.Length > 300) oldVal = oldVal.Substring(0, 300);
                tx.Exec("INSERT dbo.CsHistory (ByUser, Action, SheetId, SlotKey, OldValue, Reason) VALUES (@u, 'Delete', @s, @k, @ov, @r)",
                        "@u", c.Session.UserName, "@s", shId, "@k", slotKey, "@ov", oldVal, "@r", reason);
            });

            foreach (var f in files.Distinct())
            {
                try { PhotoStore.Delete(f); }
                catch (Exception ex) { Program.Log("Check sheet xóa ảnh " + f + ": " + ex.Message); }
            }
            c.Audit("Check sheet xóa phiếu", tplName + " / " + targetLabel + " / " + workDate.ToString("yyyy-MM-dd") + " / " + slotKey + ": " + reason);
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
    }
}
