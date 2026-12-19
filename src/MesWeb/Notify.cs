using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Thông báo (19/11/2026, PHUONG_AN_THONG_BAO.md): luồng nền 30 giây/lần dò sự cố theo từng loại (máy dừng lâu, lỗi, mất kết nối,
    /// khuôn sắp / quá hạn bảo dưỡng, hệ thống) → ghi dbo.Notification (chuông 🔔 trong app) → gửi Web Push tới điện thoại người nhận
    /// (chỉ khi Quản trị bật "Gửi thông báo đẩy"). Một sự cố chỉ báo 1 lần, nhắc lại theo cài đặt, tự hết khi sự cố hết.
    /// Cài đặt: dbo.WebSetting 'Notify' (JSON), khóa VAPID: 'NotifyVapid'.
    /// </summary>
    internal static class NotifyApi
    {
        // ================================================================== định nghĩa loại thông báo
        internal class Def
        {
            public string Code, Name, Group, ThrLabel, Unit, Title, Body, Url;
            public double Thr; public string[] Roles; public bool Urgent, Quiet = true, MachineRule; public int RepeatMin, RepeatMax;
            public string[][] Vars;
        }
        static readonly string[] VarMay = { "may", "mã máy (A-05)" }, VarPhut = { "phut", "số phút" }, VarGio = { "gio", "giờ bắt đầu (HH:mm)" };
        internal static readonly Def[] Defs =
        {
            new Def { Code = "STOP_LONG", Name = "Máy dừng lâu", Group = "Máy", MachineRule = true, ThrLabel = "Dừng từ", Unit = "phút", Thr = 15,
                Roles = new[] { "Supervisor", "Engineer" }, RepeatMin = 30, RepeatMax = 2,     // xưởng chưa có tài khoản Tổ trưởng (19/11) → gửi cả Kỹ thuật
                Title = "{may} dừng {phut} phút", Body = "Từ {gio}, chưa có lý do dừng. Bấm để gán lý do.", Url = "#downtime?machine={id}",
                Vars = new[] { VarMay, VarPhut, VarGio, new[] { "so_lan", "số lần dừng / lỗi đã gộp" }, new[] { "loi", "lỗi máy (nếu có)" } } },
            new Def { Code = "ALARM", Name = "Máy lỗi", Group = "Máy", MachineRule = true, ThrLabel = "Lỗi từ", Unit = "phút", Thr = 5,
                Roles = new[] { "Engineer", "Supervisor" }, RepeatMin = 0, RepeatMax = 0,
                Title = "{may} lỗi {phut} phút", Body = "{loi} (từ {gio})", Url = "#machine?id={id}",
                Vars = new[] { VarMay, VarPhut, VarGio, new[] { "loi", "nội dung lỗi máy" } } },
            new Def { Code = "OFFLINE", Name = "Máy mất kết nối", Group = "Máy", MachineRule = true, ThrLabel = "Mất kết nối từ", Unit = "phút", Thr = 10,
                Roles = new[] { "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "{may} mất kết nối", Body = "Không đọc được máy từ {gio} ({phut} phút). Kiểm tra nguồn / dây mạng.", Url = "#machine?id={id}",
                Vars = new[] { VarMay, VarPhut, VarGio } },
            new Def { Code = "MOLD_DUE", Name = "Khuôn sắp đến hạn PM", Group = "Khuôn", ThrLabel = "Từ", Unit = "% chu kỳ", Thr = 90,
                Roles = new[] { "Engineer" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Khuôn {khuon} sắp đến hạn PM", Body = "{shot} / {chu_ky_bd} shot ({pt}%){tren_may}.", Url = "#moldshot?mold={id}",
                Vars = new[] { new[] { "khuon", "tên khuôn" }, new[] { "shot", "shot từ lần PM" }, new[] { "chu_ky_bd", "chu kỳ PM" },
                               new[] { "pt", "% chu kỳ" }, new[] { "may", "máy đang lắp" }, new[] { "tren_may", "\" – đang lắp A-05\" (trống nếu không lắp)" } } },
            new Def { Code = "MOLD_OVER", Name = "Khuôn quá hạn PM", Group = "Khuôn", ThrLabel = "Từ", Unit = "% chu kỳ", Thr = 100, Urgent = true,
                Roles = new[] { "Engineer", "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Khuôn {khuon} QUÁ HẠN PM", Body = "{shot} / {chu_ky_bd} shot ({pt}%){tren_may}.", Url = "#moldshot?mold={id}",
                Vars = new[] { new[] { "khuon", "tên khuôn" }, new[] { "shot", "shot từ lần PM" }, new[] { "chu_ky_bd", "chu kỳ PM" },
                               new[] { "pt", "% chu kỳ" }, new[] { "may", "máy đang lắp" }, new[] { "tren_may", "\" – đang lắp A-05\" (trống nếu không lắp)" } } },
            new Def { Code = "MOLD_NIGHT", Name = "Khuôn đã chạy hàng chưa chụp lại shot trước giờ chốt", Group = "Khuôn", ThrLabel = "Quá giờ chốt thêm", Unit = "phút", Thr = 0,
                Roles = new[] { "Supervisor", "Engineer" }, RepeatMin = 60, RepeatMax = 2,
                Title = "Khuôn {khuon} đã chạy hàng chưa chụp lại shot ca đêm", Body = "{may}: khuôn đã chạy từ ngưỡng tối thiểu sau lần chụp gần nhất, chưa chụp lại trước {han} (ca đêm từ {tu_gio}). Bấm để nhập.", Url = "#moldshot?mold={id}",
                Vars = new[] { new[] { "khuon", "tên khuôn" }, new[] { "may", "máy đang lắp" }, new[] { "tu_gio", "giờ bắt đầu ca đêm (HH:mm)" }, new[] { "han", "giờ chốt (HH:mm)" } } },
            // 02/12/2026: nhắc trước giờ chốt shot ca đêm + đổi MOLD_DAY sang đếm shot từ lần chụp gần nhất
            new Def { Code = "MOLD_NIGHT_SOON", Name = "Sắp đến giờ chốt chụp lại shot ca đêm", Group = "Khuôn", ThrLabel = "Nhắc trước giờ chốt", Unit = "phút", Thr = 60,
                Roles = new[] { "Supervisor", "Engineer" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Khuôn {khuon} sắp đến giờ chốt shot ca đêm", Body = "{may}: khuôn đã chạy đạt ngưỡng tối thiểu từ lần chụp gần nhất, cần chụp lại trước {han} (ca đêm từ {tu_gio}). Bấm để nhập.", Url = "#moldshot?mold={id}",
                Vars = new[] { new[] { "khuon", "tên khuôn" }, new[] { "may", "máy đang lắp" }, new[] { "tu_gio", "giờ bắt đầu ca đêm (HH:mm)" }, new[] { "han", "giờ chốt (HH:mm)" } } },
            new Def { Code = "MOLD_DAY", Name = "Khuôn sắp over shot", Group = "Khuôn", ThrLabel = "Từ", Unit = "% giới hạn", Thr = 90,
                Roles = new[] { "Supervisor", "Engineer", "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Khuôn {khuon} sắp over shot", Body = "Khuôn {khuon} trên máy {may} sắp over shot: {shot}/{gioi_han} shot ({pt}%){uoc_tinh} từ lần chụp {tu_luc}.", Url = "#moldshot?mold={id}",
                Vars = new[] { new[] { "khuon", "tên khuôn" }, new[] { "shot", "shot từ lần chụp gần nhất" }, new[] { "gioi_han", "giới hạn shot giữa 2 lần chụp" },
                               new[] { "pt", "% giới hạn" }, new[] { "uoc_tinh", "ghi chú ước tính khi máy chưa kết nối" }, new[] { "tu_luc", "thời điểm lần chụp gần nhất (HH:mm dd/MM)" },
                               new[] { "may", "máy đang lắp" }, new[] { "tren_may", "\" – đang lắp A-05\" (trống nếu không lắp)" } } },
            new Def { Code = "SYSTEM", Name = "Sự cố hệ thống MES", Group = "Hệ thống", ThrLabel = "Collector ngừng ghi từ", Unit = "phút", Thr = 5, Urgent = true,
                Roles = new[] { "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "MES: {van_de}", Body = "{noi_dung}", Url = "#overview",
                Vars = new[] { new[] { "van_de", "tên sự cố" }, new[] { "noi_dung", "chi tiết" } } },
            new Def { Code = "CHECK_NG", Name = "Check sheet bất thường", Group = "Check sheet", ThrLabel = "Tự đóng sau", Unit = "giờ", Thr = 24,
                Roles = new[] { "Engineer", "Supervisor" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Check sheet: {doi_tuong} bất thường", Body = "{mau} – {hang_muc}: {gia_tri} ({cot}, {nguoi} {gio})", Url = "#checksheet?sheet={id}",
                Vars = new[] { new[] { "mau", "tên check sheet" }, new[] { "doi_tuong", "máy / khuôn / line" }, new[] { "hang_muc", "nội dung hạng mục" }, new[] { "gia_tri", "giá trị / ký hiệu đã ghi" },
                               new[] { "cot", "cột (ngày / ca / giờ)" }, new[] { "nguoi", "người điền" }, new[] { "gio", "giờ điền (HH:mm)" } } },
            new Def { Code = "CHECK_LATE", Name = "Check sheet quá hạn chưa điền", Group = "Check sheet", ThrLabel = "Quá hạn thêm", Unit = "phút", Thr = 0,
                Roles = new[] { "Supervisor", "Engineer" }, RepeatMin = 60, RepeatMax = 2,
                Title = "Check sheet quá hạn: {doi_tuong}", Body = "{mau}: {so_cot} cột chưa điền ({cot}), hạn sớm nhất {han} ngày {ngay}.", Url = "#checksheet?template={id}",
                Vars = new[] { new[] { "mau", "tên check sheet" }, new[] { "doi_tuong", "máy / khuôn / line" }, new[] { "cot", "các cột quá hạn (tối đa 4)" }, new[] { "so_cot", "số cột quá hạn" }, new[] { "han", "giờ hạn sớm nhất (HH:mm)" }, new[] { "ngay", "ngày làm việc (dd/MM)" } } },
            new Def { Code = "CHECK_DUE", Name = "Sắp đến giờ điền check sheet", Group = "Check sheet", ThrLabel = "Nhắc trước hạn", Unit = "phút", Thr = 10,
                Roles = new[] { "Supervisor" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Sắp đến giờ check sheet: {doi_tuong}", Body = "{mau}: cột {cot} hạn {han} (còn {phut} phút).", Url = "#checksheet?template={id}",
                Vars = new[] { new[] { "mau", "tên check sheet" }, new[] { "doi_tuong", "máy / khuôn / line" }, new[] { "cot", "cột (ngày / ca / giờ)" }, new[] { "han", "giờ hạn (HH:mm)" }, new[] { "phut", "số phút còn lại" } } },
            new Def { Code = "COMM_SLOW", Name = "Máy phản hồi chậm", Group = "Truyền thông", MachineRule = true, ThrLabel = "Độ trễ đọc TB 5 phút từ", Unit = "ms", Thr = 1000,
                Roles = new[] { "Engineer", "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "{may} phản hồi chậm ({ms} ms)", Body = "Thời gian đọc dữ liệu máy {may} trung bình {ms} ms trong 5 phút qua. Kiểm tra mạng / máy.", Url = "#comm",
                Vars = new[] { new[] { "may", "mã máy" }, new[] { "ms", "độ trễ đọc trung bình (ms)" } } },
            new Def { Code = "COMM_FLAP", Name = "Máy mất kết nối nhiều lần", Group = "Truyền thông", MachineRule = true, ThrLabel = "Số lần mất kết nối trong 60 phút từ", Unit = "lần", Thr = 3,
                Roles = new[] { "Engineer", "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "{may} chập chờn: mất kết nối {so_lan} lần / giờ", Body = "Máy {may} mất kết nối {so_lan} lần trong 60 phút qua. Kiểm tra dây mạng / nguồn / switch.", Url = "#comm",
                Vars = new[] { new[] { "may", "mã máy" }, new[] { "so_lan", "số lần mất kết nối" } } },
            new Def { Code = "SYS_DISK", Name = "Ổ đĩa máy chủ sắp đầy", Group = "Hệ thống", ThrLabel = "Còn trống dưới", Unit = "GB", Thr = 20, Urgent = true,
                Roles = new[] { "Admin" }, RepeatMin = 360, RepeatMax = 3,
                Title = "Ổ {o} máy chủ chỉ còn {gb} GB", Body = "Ổ {o} còn {gb} GB trống. Dọn dữ liệu / sao lưu cũ hoặc mở rộng ổ.", Url = "#comm",
                Vars = new[] { new[] { "o", "ổ đĩa (C: / E:)" }, new[] { "gb", "dung lượng còn trống (GB)" } } },
            new Def { Code = "CHECK_MOLD", Name = "Chưa kiểm sau thay khuôn", Group = "Check sheet", MachineRule = true, ThrLabel = "Chưa kiểm sau", Unit = "phút", Thr = 30,
                Roles = new[] { "Supervisor", "Engineer" }, RepeatMin = 30, RepeatMax = 2,
                Title = "{may}: chưa kiểm sau thay khuôn", Body = "Khuôn {khuon} lắp lúc {gio} ({phut} phút), chưa có phiếu \"{mau}\".", Url = "#machine?id={id}",
                Vars = new[] { new[] { "may", "mã máy" }, new[] { "khuon", "tên khuôn" }, new[] { "mau", "tên phiếu" }, new[] { "gio", "giờ lắp khuôn (HH:mm)" }, new[] { "phut", "số phút từ lúc lắp" } } },
            new Def { Code = "CHECK_5S_LATE", Name = "Lỗi 5S quá hạn khắc phục", Group = "Check sheet", ThrLabel = "Quá hạn thêm", Unit = "phút", Thr = 0,
                Roles = new[] { "Admin" }, RepeatMin = 60, RepeatMax = 2,
                Title = "Lỗi 5S quá hạn: {doi_tuong}", Body = "{tieu_de} (hạn {han}).", Url = "#checksheet?tab=actions",
                Vars = new[] { new[] { "doi_tuong", "máy / đối tượng" }, new[] { "tieu_de", "nội dung việc 5S" }, new[] { "han", "giờ hạn (HH:mm dd/MM)" } } },
            new Def { Code = "AGENT_HANDOVER", Name = "Bản nháp giao ca AI sẵn sàng", Group = "Trợ lý AI", ThrLabel = "Giữ mới trong", Unit = "giờ", Thr = 12,
                Roles = new[] { "Supervisor", "Engineer", "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Giao ca AI: {tieu_de}", Body = "{noi_dung}", Url = "#handover",
                Vars = new[] { new[] { "tieu_de", "tiêu đề bản giao ca" }, new[] { "noi_dung", "tóm tắt ngắn" } } },
            new Def { Code = "AGENT_ALERT", Name = "Cảnh báo khẩn từ Trợ lý AI", Group = "Trợ lý AI", ThrLabel = "Giữ mới trong", Unit = "giờ", Thr = 12, Urgent = true,
                Roles = new[] { "Supervisor", "Engineer", "Admin" }, RepeatMin = 0, RepeatMax = 0,
                Title = "Trợ lý AI: {tieu_de}", Body = "{noi_dung}", Url = "#handover",
                Vars = new[] { new[] { "tieu_de", "tiêu đề cảnh báo" }, new[] { "noi_dung", "chi tiết cảnh báo" }, new[] { "may", "mã máy (nếu có)" } } },
            new Def { Code = "AGENT_DOWN", Name = "Trợ lý AI ngừng chạy", Group = "Trợ lý AI", ThrLabel = "Ngừng quá", Unit = "phút", Thr = 15, Urgent = true,
                Roles = new[] { "Engineer", "Admin" }, RepeatMin = 360, RepeatMax = 3,
                Title = "Trợ lý AI ngừng chạy {phut} phút", Body = "Tác vụ InjectionMES_AgentWorker không giữ khóa MesAgentWorker – kiểm tra Task Scheduler / log MesAgent.", Url = "#handover",
                Vars = new[] { new[] { "phut", "số phút ngừng" } } },

        };
        static DateTime? _agentFreeSince;
        static readonly object _agentFreeLock = new object();
        static Def DefOf(string code) { return Defs.FirstOrDefault(d => d.Code == code); }

        // ================================================================== cài đặt
        internal class Rule
        {
            public bool On = true, Quiet = true, Urgent; public double Thr; public int RepeatMin, RepeatMax;
            public List<string> Roles = new List<string>(); public List<int> Users = new List<int>(), Machines = new List<int>();
            public string Title, Body;
        }
        internal class Cfg
        {
            public bool Push;                     // công tắc chính: gửi thông báo đẩy tới điện thoại (mặc định TẮT)
            public string Contact = "";           // VAPID "sub": mailto:… hoặc https://… (Apple bắt buộc)
            public string QuietFrom = "22:00", QuietTo = "06:00";
            public Dictionary<string, Rule> Rules = new Dictionary<string, Rule>();
        }
        static Rule DefaultRule(Def d)
        {
            return new Rule { On = true, Quiet = !d.Urgent, Urgent = d.Urgent, Thr = d.Thr, RepeatMin = d.RepeatMin, RepeatMax = d.RepeatMax,
                              Roles = d.Roles.ToList(), Title = d.Title, Body = d.Body };
        }
        static List<int> Ints(object o) { var r = new List<int>(); var l = o as List<object>; if (l != null) foreach (var x in l) try { r.Add(Convert.ToInt32(x, CultureInfo.InvariantCulture)); } catch { } return r; }
        static List<string> Strs(object o) { var r = new List<string>(); var l = o as List<object>; if (l != null) foreach (var x in l) if (x != null) r.Add(Convert.ToString(x)); return r; }

        internal static Cfg Load()
        {
            var c = new Cfg();
            Dictionary<string, object> j = null;
            try { var v = Sql.Scalar("SELECT Value FROM dbo.WebSetting WHERE Name = N'Notify'") as string; if (!string.IsNullOrEmpty(v)) j = MiniJson.Parse(v) as Dictionary<string, object>; } catch (Exception ex) { Program.Log("Thông báo: lỗi đọc cấu hình WebSetting: " + ex.Message); }
            if (j != null) Fill(c, j);
            foreach (var d in Defs) if (!c.Rules.ContainsKey(d.Code)) c.Rules[d.Code] = DefaultRule(d);
            return c;
        }
        // 03/12/2026: bỏ chữ mặc định cũ đã lưu để dùng chữ mới (Sắp over shot / ca đêm theo số shot)
        static readonly Dictionary<string, string[]> OldDefaults = new Dictionary<string, string[]>
        {
            { "MOLD_NIGHT", new[] { "Khuôn {khuon} chưa cập nhật shot ca đêm", "{may}: chưa có số đọc bộ đếm từ {tu_gio} hôm trước đến {han}. Bấm để nhập." } },
            { "MOLD_NIGHT_SOON", new[] { "Khuôn {khuon} chưa chụp shot ca đêm", "{may}: chưa có số đọc bộ đếm từ {tu_gio}, hạn {han}. Bấm để nhập." } },
            { "MOLD_DAY", new[] { "Khuôn {khuon} đã chạy {shot} shot chưa chụp bộ đếm", "{shot} / {gioi_han} shot ({pt}%){uoc_tinh} từ lần chụp {tu_luc}{tren_may}. Chụp bộ đếm shot ngay." } }
        };
        /// <summary>Đọc JSON cài đặt (từ DB hoặc từ trang cài đặt) vào Cfg; thiếu trường thì giữ mặc định.</summary>
        static void Fill(Cfg c, Dictionary<string, object> j)
        {
            object o;
            if (j.TryGetValue("push", out o) && o is bool) c.Push = (bool)o;
            c.Contact = MiniJson.Str(j, "contact", c.Contact) ?? "";
            c.QuietFrom = MiniJson.Str(j, "quietFrom", c.QuietFrom) ?? ""; c.QuietTo = MiniJson.Str(j, "quietTo", c.QuietTo) ?? "";
            var rules = MiniJson.Obj(j, "rules");
            if (rules == null) return;
            foreach (var d in Defs)
            {
                var r = DefaultRule(d); object ro;
                var x = rules.TryGetValue(d.Code, out ro) ? ro as Dictionary<string, object> : null;
                if (x != null)
                {
                    if (x.TryGetValue("on", out o) && o is bool) r.On = (bool)o;
                    if (x.TryGetValue("quiet", out o) && o is bool) r.Quiet = (bool)o;
                    if (x.TryGetValue("urgent", out o) && o is bool) r.Urgent = (bool)o;
                    r.Thr = MiniJson.Num(x, "thr", r.Thr);
                    r.RepeatMin = (int)MiniJson.Num(x, "repeatMin", r.RepeatMin); r.RepeatMax = (int)MiniJson.Num(x, "repeatMax", r.RepeatMax);
                    if (x.ContainsKey("roles")) r.Roles = Strs(x["roles"]);
                    if (x.ContainsKey("users")) r.Users = Ints(x["users"]);
                    if (x.ContainsKey("machines")) r.Machines = Ints(x["machines"]);
                    string[] oldDef; OldDefaults.TryGetValue(d.Code, out oldDef);
                    var t = MiniJson.Str(x, "title", null); if (!string.IsNullOrWhiteSpace(t)) { var tt = t.Trim(); if (oldDef == null || !string.Equals(tt, oldDef[0], StringComparison.Ordinal)) r.Title = tt; }
                    var b = MiniJson.Str(x, "body", null); if (b != null) { var bt = b.Trim(); if (oldDef == null || !string.Equals(bt, oldDef[1], StringComparison.Ordinal)) r.Body = bt; }
                }
                c.Rules[d.Code] = r;
            }
        }
        static object CfgJson(Cfg c)
        {
            var rules = new Dictionary<string, object>();
            foreach (var kv in c.Rules)
                rules[kv.Key] = Json.Obj("on", kv.Value.On, "quiet", kv.Value.Quiet, "urgent", kv.Value.Urgent, "thr", kv.Value.Thr, "repeatMin", kv.Value.RepeatMin,
                                         "repeatMax", kv.Value.RepeatMax, "roles", kv.Value.Roles, "users", kv.Value.Users, "machines", kv.Value.Machines,
                                         "title", kv.Value.Title, "body", kv.Value.Body);
            return Json.Obj("push", c.Push, "contact", c.Contact, "quietFrom", c.QuietFrom, "quietTo", c.QuietTo, "rules", rules);
        }
        static void SaveSetting(string name, string value, string user)
        {
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = @n; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (@n, @v, SYSDATETIME(), @u);", "@n", name, "@v", value, "@u", user);
        }

        /// <summary>Khóa VAPID của server (tạo 1 lần, lưu WebSetting). Đổi khóa = mọi thiết bị phải bật thông báo lại.</summary>
        static string _vapidPub, _vapidPriv;
        static readonly object VapidLock = new object();
        internal static bool Vapid(out string pub, out string priv)
        {
            lock (VapidLock)
            {
                if (_vapidPub == null)
                {
                    var v = Sql.Scalar("SELECT Value FROM dbo.WebSetting WHERE Name = N'NotifyVapid'") as string;
                    var d = string.IsNullOrEmpty(v) ? null : MiniJson.Parse(v) as Dictionary<string, object>;
                    if (d != null) { _vapidPub = MiniJson.Str(d, "public", null); _vapidPriv = MiniJson.Str(d, "private", null); }
                    if (string.IsNullOrEmpty(_vapidPub) || string.IsNullOrEmpty(_vapidPriv))
                    {
                        WebPush.NewVapid(out _vapidPub, out _vapidPriv);
                        SaveSetting("NotifyVapid", "{\"public\":\"" + _vapidPub + "\",\"private\":\"" + _vapidPriv + "\"}", "MesWeb");
                        Program.Log("Thông báo: đã tạo khóa VAPID mới cho server.");
                    }
                }
                pub = _vapidPub; priv = _vapidPriv;
                return true;
            }
        }

        static bool? _installed; static DateTime _instChecked;
        static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _instChecked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Sql.Scalar("SELECT OBJECT_ID(N'dbo.Notification')") is int; } catch { _installed = false; }
            _instChecked = DateTime.Now; return _installed.Value;
        }
        static object NeedTables() { throw new ApiException(503, "Chưa cài Database\\24_ThongBao.sql."); }

        // ================================================================== API
        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/notify/me", Role.Viewer, Me);
            w.Map("POST", "/api/notify/read", Role.Viewer, Read);
            w.Map("POST", "/api/notify/subscribe", Role.Viewer, Subscribe);
            w.Map("POST", "/api/notify/unsubscribe", Role.Viewer, Unsubscribe);
            w.Map("POST", "/api/notify/test", Role.Viewer, Test);
            w.Map("GET", "/api/notify/settings", Role.Admin, SettingsGet);
            w.Map("POST", "/api/notify/settings", Role.Admin, SettingsSave);
            w.Map("GET", "/api/notify/log", Role.Admin, c => Sql.Query(
                "SELECT TOP (500) n.Id, n.CreatedAt, n.RuleCode, n.Title, n.Body, n.Urgent, n.ResolvedAt, n.SendCount, n.LastSentAt, n.PushOk, n.PushFail, n.PushNote, " +
                "(SELECT COUNT(*) FROM dbo.NotificationUser u WHERE u.NotificationId = n.Id) AS Recipients, " +
                "(SELECT COUNT(*) FROM dbo.NotificationUser u WHERE u.NotificationId = n.Id AND u.ReadAt IS NOT NULL) AS ReadCount " +
                "FROM dbo.Notification n WHERE n.CreatedAt >= @f ORDER BY n.Id DESC", "@f", c.QDate("from", DateTime.Today.AddDays(-7))));
            w.Map("GET", "/api/notify/subs", Role.Admin, c => Sql.Query(
                "SELECT s.Id, u.UserName, u.FullName, u.Role, s.UserAgent, s.CreatedAt, s.LastOkAt, s.LastError, s.FailCount, " +
                "CASE WHEN s.Endpoint LIKE '%apple.com%' THEN N'Apple' WHEN s.Endpoint LIKE '%googleapis%' THEN N'Google' WHEN s.Endpoint LIKE '%mozilla%' THEN N'Mozilla' " +
                "WHEN s.Endpoint LIKE '%windows%' OR s.Endpoint LIKE '%microsoft%' THEN N'Microsoft' ELSE N'Khác' END AS Service " +
                "FROM dbo.PushSubscription s JOIN dbo.AppUser u ON u.UserId = s.UserId ORDER BY u.UserName, s.CreatedAt DESC"));
            w.Map("DELETE", "/api/notify/subs/{id}", Role.Admin, c =>
            {
                int id = c.RInt("id");
                Sql.Exec("DELETE dbo.PushSubscription WHERE Id = @id", "@id", id);
                c.Audit("Xóa thiết bị nhận thông báo", "#" + id); return null;
            });
        }

        static object Me(Ctx c)
        {
            if (!Installed()) return Json.Obj("installed", false);
            var cfg = Load(); string pub, priv; Vapid(out pub, out priv);
            int uid = c.Session.UserId;
            var items = Sql.Query(
                "SELECT TOP (50) n.Id, n.CreatedAt, n.RuleCode, n.Title, n.Body, n.Url, n.Urgent, n.ResolvedAt, u.ReadAt " +
                "FROM dbo.NotificationUser u JOIN dbo.Notification n ON n.Id = u.NotificationId " +
                "WHERE u.UserId = @u AND n.CreatedAt >= DATEADD(day, -7, SYSDATETIME()) ORDER BY ISNULL(n.LastSentAt, n.CreatedAt) DESC", "@u", uid);
            int unread = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.NotificationUser u JOIN dbo.Notification n ON n.Id = u.NotificationId " +
                                                   "WHERE u.UserId = @u AND u.ReadAt IS NULL AND n.CreatedAt >= DATEADD(day, -7, SYSDATETIME())", "@u", uid));
            int subs = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.PushSubscription WHERE UserId = @u", "@u", uid));
            return Json.Obj("installed", true, "push", cfg.Push, "vapid", pub, "unread", unread, "subs", subs, "items", items);
        }

        static object Read(Ctx c)
        {
            object o; var ids = c.Body.TryGetValue("ids", out o) ? Ints(o) : new List<int>();
            if (c.S("all", "") == "true")
                Sql.Exec("UPDATE dbo.NotificationUser SET ReadAt = SYSDATETIME() WHERE UserId = @u AND ReadAt IS NULL", "@u", c.Session.UserId);
            else if (ids.Count > 0)
                Sql.Exec("UPDATE dbo.NotificationUser SET ReadAt = SYSDATETIME() WHERE UserId = @u AND ReadAt IS NULL AND NotificationId IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                         "@u", c.Session.UserId, "@ids", string.Join(",", ids));
            return null;
        }

        static object Subscribe(Ctx c)
        {
            if (!Installed()) return NeedTables();
            string ep = c.Need("endpoint"), p = c.Need("p256dh"), a = c.Need("auth");
            Uri u;
            if (!Uri.TryCreate(ep, UriKind.Absolute, out u) || u.Scheme != "https" || ep.Length > 1000 || !WebPush.AllowedEndpoint(u)) throw new ApiException(400, "Địa chỉ đăng ký thông báo không hợp lệ.");
            try { if (WebPush.FromB64u(p).Length != 65 || WebPush.FromB64u(a).Length < 16) throw new Exception(); }
            catch { throw new ApiException(400, "Khóa thông báo của thiết bị không hợp lệ."); }
            string ua = c.Http.Request.UserAgent ?? ""; if (ua.Length > 300) ua = ua.Substring(0, 300);
            // app tự gửi lại đăng ký mỗi lần mở (giữ khớp với máy chủ): đã có đúng người + thiết bị thì chỉ cập nhật khóa, không ghi nhật ký
            if (Sql.Exec("UPDATE dbo.PushSubscription SET P256dh = @p, Auth = @a, UserAgent = @ua WHERE Endpoint = @e AND UserId = @u",
                         "@u", c.Session.UserId, "@e", ep, "@p", p, "@a", a, "@ua", ua) > 0 && c.S("silent", "") == "true") return Json.Obj("fresh", false);
            Sql.Exec("DELETE dbo.PushSubscription WHERE Endpoint = @e; " +
                     "INSERT dbo.PushSubscription (UserId, Endpoint, P256dh, Auth, UserAgent) VALUES (@u, @e, @p, @a, @ua)",
                     "@u", c.Session.UserId, "@e", ep, "@p", p, "@a", a, "@ua", ua);
            c.Audit("Bật thông báo trên thiết bị", ua.Length > 120 ? ua.Substring(0, 120) : ua);
            return Json.Obj("fresh", true);
        }
        static object Unsubscribe(Ctx c)
        {
            if (!Installed()) return NeedTables();
            Sql.Exec("DELETE dbo.PushSubscription WHERE Endpoint = @e AND UserId = @u", "@e", c.Need("endpoint"), "@u", c.Session.UserId);
            c.Audit("Tắt thông báo trên thiết bị");
            return null;
        }

        /// <summary>Gửi thử cho chính mình – gửi cả khi công tắc chính đang tắt (người dùng tự bấm).</summary>
        static object Test(Ctx c)
        {
            if (!Installed()) return NeedTables();
            var cfg = Load();
            long id = Convert.ToInt64(Sql.Scalar(
                "INSERT dbo.Notification (RuleCode, EventKey, Title, Body, Url, ResolvedAt) OUTPUT INSERTED.Id VALUES ('TEST', @k, @t, @b, '#overview', SYSDATETIME()); ",
                "@k", "TEST:" + c.Session.UserName + ":" + DateTime.Now.Ticks, "@t", "Thử thông báo MES",
                "@b", "Xin chào " + (c.Session.FullName ?? c.Session.UserName) + ". Nhận được tin này là thiết bị đã bật thông báo đúng."));
            Sql.Exec("INSERT dbo.NotificationUser (NotificationId, UserId) VALUES (@n, @u)", "@n", id, "@u", c.Session.UserId);
            var r = Push(id, new List<int> { c.Session.UserId }, cfg, "Thử thông báo MES", "Nhận được tin này là thiết bị đã bật thông báo đúng.", "#overview", false, true);
            c.Audit("Gửi thử thông báo", r.Ok + " thiết bị nhận, " + r.Fail + " lỗi");
            return Json.Obj("devices", r.Ok + r.Fail, "ok", r.Ok, "fail", r.Fail, "errors", r.Errors);
        }

        static object SettingsGet(Ctx c)
        {
            if (!Installed()) return NeedTables();
            var cfg = Load(); string pub, priv; Vapid(out pub, out priv);
            var defs = Defs.Select(d => (object)Json.Obj("code", d.Code, "name", d.Name, "group", d.Group, "thrLabel", d.ThrLabel, "unit", d.Unit, "machineRule", d.MachineRule,
                "vars", d.Vars.Select(v => (object)Json.Obj("name", v[0], "desc", v[1])).ToList(), "def", Json.Obj("thr", d.Thr, "title", d.Title, "body", d.Body))).ToList();
            var users = Sql.Query("SELECT u.UserId, u.UserName, u.FullName, u.Role, (SELECT COUNT(*) FROM dbo.PushSubscription s WHERE s.UserId = u.UserId) AS Devices " +
                                  "FROM dbo.AppUser u WHERE u.Active = 1 ORDER BY u.Role DESC, u.UserName");
            return Json.Obj("cfg", CfgJson(cfg), "defs", defs, "users", users, "vapid", pub);
        }

        static object SettingsSave(Ctx c)
        {
            if (!Installed()) return NeedTables();
            object o; var j = c.Body.TryGetValue("cfg", out o) ? o as Dictionary<string, object> : null;
            if (j == null) throw new ApiException(400, "Thiếu cài đặt.");
            var cfg = new Cfg(); Fill(cfg, j);
            foreach (var d in Defs) if (!cfg.Rules.ContainsKey(d.Code)) cfg.Rules[d.Code] = DefaultRule(d);
            if (cfg.Push && !(cfg.Contact.StartsWith("mailto:") || cfg.Contact.StartsWith("https://")) )
                throw new ApiException(400, "Bật gửi thông báo đẩy cần ô Liên hệ dạng mailto:email@congty hoặc https://… (Apple bắt buộc).");
            if (cfg.Contact != "" && System.Text.RegularExpressions.Regex.IsMatch(cfg.Contact, @"(\.invalid|\.local|\.test|localhost|example\.)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new ApiException(400, "Liên hệ phải là email / trang web thật của công ty (Apple từ chối tên miền ảo: .invalid, .local, localhost, example…).");
            TimeSpan t;
            foreach (var q in new[] { cfg.QuietFrom, cfg.QuietTo })
                if (q != "" && !TimeSpan.TryParseExact(q, "hh\\:mm", CultureInfo.InvariantCulture, out t)) throw new ApiException(400, "Giờ yên lặng dạng HH:mm, ví dụ 22:00.");
            foreach (var kv in cfg.Rules)
            {
                var d = DefOf(kv.Key); var r = kv.Value;
                if (r.Thr < 0 || (r.Thr == 0 && d.Thr > 0) || r.Thr > 100000) throw new ApiException(400, d.Name + ": ngưỡng không hợp lệ.");   // loại có ngưỡng mặc định 0 (CHECK_LATE) được để 0 – 24/11/2026
                if (d.Code == "MOLD_DAY" && (r.Thr < 1 || r.Thr > 100)) throw new ApiException(400, d.Name + ": ngưỡng % phải từ 1 đến 100.");   // 02/12/2026
                if (r.RepeatMin < 0 || r.RepeatMin > 1440 || r.RepeatMax < 0 || r.RepeatMax > 20) throw new ApiException(400, d.Name + ": nhắc lại 0–1440 phút, tối đa 0–20 lần.");
                if (string.IsNullOrWhiteSpace(r.Title) || r.Title.Length > 150 || (r.Body ?? "").Length > 500) throw new ApiException(400, d.Name + ": tiêu đề bắt buộc (≤150 ký tự), nội dung ≤500 ký tự.");
            }
            var json = Json.Write(CfgJson(cfg));
            SaveSetting("Notify", json, c.Session.UserName);
            c.Audit("Lưu cài đặt thông báo", (cfg.Push ? "Gửi push: BẬT" : "Gửi push: TẮT") + " · bật: " +
                    string.Join(", ", cfg.Rules.Where(x => x.Value.On).Select(x => DefOf(x.Key).Name)));
            return null;
        }

        // ================================================================== gửi
        internal class PushResult { public int Ok, Fail; public List<string> Errors = new List<string>(); }

        static PushResult Push(long notificationId, List<int> users, Cfg cfg, string title, string body, string url, bool urgent, bool force, string tag = null)
        {
            var res = new PushResult();
            string note = null;
            if (!cfg.Push && !force) note = "Chưa bật gửi thông báo đẩy (chỉ hiện chuông trong app)";
            else if (users.Count == 0) note = "Không có người nhận";
            else
            {
                string pub, priv; Vapid(out pub, out priv);
                string sub = cfg.Contact.StartsWith("mailto:") || cfg.Contact.StartsWith("https://") ? cfg.Contact : "mailto:mes@injectionmes.invalid";
                var subs = Sql.Query("SELECT Id, Endpoint, P256dh, Auth FROM dbo.PushSubscription WHERE UserId IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@u, ','))",
                                     "@u", string.Join(",", users));
                if (subs.Rows.Count == 0) note = "Người nhận chưa bật thông báo trên điện thoại";
                string pushTag = string.IsNullOrWhiteSpace(tag) ? ("mes-" + notificationId) : tag;
                string payload = Json.Write(Json.Obj("title", title, "body", body, "url", url, "tag", pushTag, "urgent", urgent, "id", notificationId));
                // 03/12/2026 (D4.7): gửi song song tối đa 4 thiết bị (mỗi thiết bị timeout 5 s), ghi SQL tuần tự sau đó
                var rowsList = subs.Rows.Cast<DataRow>().ToList();
                var sent = new WebPush.Result[rowsList.Count];
                var eps = rowsList.Select(x => new[] { (string)x["Endpoint"], (string)x["P256dh"], (string)x["Auth"] }).ToList();
                System.Threading.Tasks.Parallel.For(0, rowsList.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                {
                    sent[i] = WebPush.Send(eps[i][0], eps[i][1], eps[i][2], payload, pub, priv, sub, urgent, urgent ? 86400 : 4 * 3600);
                });
                for (int si = 0; si < rowsList.Count; si++)
                {
                    var s = rowsList[si];
                    var r = sent[si];
                    if (r.Ok) { res.Ok++; Sql.Exec("UPDATE dbo.PushSubscription SET LastOkAt = SYSDATETIME(), FailCount = 0, LastError = NULL WHERE Id = @i", "@i", s["Id"]); }
                    else
                    {
                        res.Fail++;
                        string err = "HTTP " + r.Status + (r.Error != null ? ": " + r.Error : "");
                        if (err.IndexOf("BadJwtToken", StringComparison.OrdinalIgnoreCase) >= 0)
                            err += " – Apple từ chối: điền ô Liên hệ (Quản trị → Thông báo) bằng email / trang web THẬT của công ty";
                        if (res.Errors.Count < 5) res.Errors.Add(err);
                        if (r.Gone) Sql.Exec("DELETE dbo.PushSubscription WHERE Id = @i", "@i", s["Id"]);      // thiết bị đã gỡ / hết hạn
                        else Sql.Exec("UPDATE dbo.PushSubscription SET FailCount = FailCount + 1, LastError = @e WHERE Id = @i", "@i", s["Id"], "@e", err.Length > 400 ? err.Substring(0, 400) : err);
                    }
                }
                if (res.Fail > 0) note = "Lỗi: " + res.Errors[0];
            }
            // SendCount / LastSentAt = số lần đã "đến lượt gửi" (kể cả khi push tắt / chưa ai bật) – để nhắc lại đúng số lần, không lặp mãi
            Sql.Exec("UPDATE dbo.Notification SET SendCount = SendCount + 1, LastSentAt = SYSDATETIME(), " +
                     "PushOk = PushOk + @ok, PushFail = PushFail + @f, PushNote = @n WHERE Id = @id",
                     "@ok", res.Ok, "@f", res.Fail, "@n", note == null ? null : (note.Length > 300 ? note.Substring(0, 300) : note), "@id", notificationId);
            return res;
        }

        // ================================================================== luồng nền
        static Timer _timer;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static int _busy;
        static DateTime _lastErr = DateTime.MinValue, _cleaned = DateTime.MinValue;
        static bool _missingLogged;

        public static void Start() { _timer = new Timer(_ => Tick(), null, 70000, 30000); }

        internal class Incident { public string Key; public int? MachineId; public int Id; public Dictionary<string, string> Vars = new Dictionary<string, string>(); }

        static void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                if (!Installed()) { if (!_missingLogged) { _missingLogged = true; Program.Log("Thông báo: chưa cài Database\\24_ThongBao.sql – tạm không chạy."); } return; }
                var cfg = Load();
                foreach (var d in Defs)
                {
                    var rule = cfg.Rules[d.Code];
                    var open = new Dictionary<string, DataRow>();
                    foreach (DataRow r in Sql.Query("SELECT Id, EventKey, SendCount, LastSentAt, CreatedAt FROM dbo.Notification WHERE RuleCode = @c AND ResolvedAt IS NULL", "@c", d.Code).Rows)
                        open[(string)r["EventKey"]] = r;
                    var now = new List<Incident>();
                    if (rule.On)
                        try { now = Detect(d, rule); }
                        catch (Exception ex) { LogErr("Thông báo – dò " + d.Code + ": " + ex.Message); continue; }
                    if (d.MachineRule && rule.Machines.Count > 0) now = now.Where(i => i.MachineId.HasValue && rule.Machines.Contains(i.MachineId.Value)).ToList();
                    var keys = new HashSet<string>(now.Select(i => i.Key));
                    foreach (var k in open.Keys.Where(k => !keys.Contains(k)).ToList())
                        Sql.Exec("UPDATE dbo.Notification SET ResolvedAt = SYSDATETIME() WHERE Id = @i", "@i", open[k]["Id"]);
                    foreach (var inc in now)
                    {
                        DataRow ex;
                        if (!open.TryGetValue(inc.Key, out ex))
                        {
                            // Chống tái tạo trùng cùng (RuleCode, EventKey) vừa mới đóng trong vòng >= 30 phút (07/12/2026)
                            int coolMin = Math.Max(30, rule.RepeatMin);
                            object recentId = Sql.Scalar(
                                "SELECT TOP (1) Id FROM dbo.Notification WHERE RuleCode = @c AND EventKey = @k AND CreatedAt >= DATEADD(minute, -@m, SYSDATETIME())",
                                "@c", d.Code, "@k", inc.Key, "@m", coolMin);
                            if (recentId == null || recentId == DBNull.Value)
                                Create(d, rule, cfg, inc);
                        }
                        else if (Convert.ToInt32(ex["SendCount"]) == 0 && cfg.Push && !(rule.Quiet && !rule.Urgent && QuietNow(cfg)))
                            FirstSend(d, rule, cfg, inc, Convert.ToInt64(ex["Id"]));       // 03/12/2026 (D4.7): sự cố tạo trong Giờ yên lặng, nay hết giờ → gửi bản tin ĐẦU (không "(Nhắc lại)")
                        else if (rule.RepeatMin > 0 && Convert.ToInt32(ex["SendCount"]) <= rule.RepeatMax &&
                                 (ex["LastSentAt"] is DBNull ? (DateTime)ex["CreatedAt"] : (DateTime)ex["LastSentAt"]).AddMinutes(rule.RepeatMin) <= DateTime.Now)
                            Repeat(d, rule, cfg, inc, Convert.ToInt64(ex["Id"]));
                    }
                }
                CheckSheetApi.Cleanup();        // 03/12/2026 (D4.1): dọn ảnh check sheet chờ > 24 giờ (tối đa 1 lần / giờ) – trước đây chạy trong GET /api/checksheet/templates
                if (_cleaned != DateTime.Today)
                {
                    _cleaned = DateTime.Today;
                    int keepDays = InjectionCollector.Core.SysSettings.Int("keepNotifyDays");
                    int n = Sql.Exec("DELETE dbo.Notification WHERE CreatedAt < DATEADD(day, -@k, SYSDATETIME())", "@k", keepDays);
                    if (n > 0) Program.Log("Thông báo: đã xóa " + n + " thông báo cũ hơn " + keepDays + " ngày.");
                }
            }
            catch (Exception ex) { LogErr("Thông báo: " + ex.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
        static void LogErr(string m) { if ((DateTime.Now - _lastErr).TotalMinutes >= 30) { _lastErr = DateTime.Now; Program.Log(m); } }

        static readonly ConcurrentDictionary<string, DateTime> _secSent = new ConcurrentDictionary<string, DateTime>();

        internal static void Security(string key, string title, string body)
        {
            if (!InjectionCollector.Core.SysSettings.Bool("loginAlert") || string.IsNullOrEmpty(key)) return;
            DateTime now = DateTime.UtcNow, prev;
            if (_secSent.TryGetValue(key, out prev) && (now - prev).TotalMinutes < 30) return;
            _secSent[key] = now;
            if (_secSent.Count > 500)
                foreach (var k in _secSent.Where(kv => (now - kv.Value).TotalMinutes >= 30).Select(kv => kv.Key).ToList())
                { DateTime old; _secSent.TryRemove(k, out old); }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (!Installed()) return;
                    string ek = key.Length > 200 ? key.Substring(0, 200) : key;
                    string t = string.IsNullOrEmpty(title) ? "Cảnh báo bảo mật" : (title.Length > 200 ? title.Substring(0, 200) : title);
                    string b = body == null ? "" : (body.Length > 1000 ? body.Substring(0, 1000) : body);
                    long id = Convert.ToInt64(Sql.Scalar(
                        "INSERT dbo.Notification (RuleCode, EventKey, Title, Body, Url, Urgent, MachineId, ResolvedAt) OUTPUT INSERTED.Id VALUES ('SECURITY', @k, @t, @b, '#audit', 0, @m, SYSDATETIME())",
                        "@k", ek, "@t", t, "@b", b, "@m", DBNull.Value));
                    var dt = Sql.Query("SELECT UserId FROM dbo.AppUser WHERE Active = 1 AND Role = 'Admin'");
                    var users = new List<int>();
                    foreach (DataRow r in dt.Rows) users.Add(Convert.ToInt32(r["UserId"]));
                    if (users.Count > 0)
                        Sql.Exec("INSERT dbo.NotificationUser (NotificationId, UserId) SELECT @n, CAST(value AS int) FROM STRING_SPLIT(@u, ',')", "@n", id, "@u", string.Join(",", users));
                    Push(id, users, Load(), t, b, "#audit", false, false, "mes-sec-" + ek);
                }
                catch (Exception ex) { LogErr("Thông báo bảo mật: " + ex.Message); }
            });
        }

        internal static string FillText(string tpl, Dictionary<string, string> vars)
        {
            if (string.IsNullOrEmpty(tpl)) return tpl ?? "";
            foreach (var kv in vars) tpl = tpl.Replace("{" + kv.Key + "}", kv.Value ?? "");
            return tpl;
        }
        static List<int> Recipients(Rule r)
        {
            var t = Sql.Query("SELECT UserId, Role FROM dbo.AppUser WHERE Active = 1");
            var list = new List<int>();
            foreach (DataRow x in t.Rows)
            {
                int id = Convert.ToInt32(x["UserId"]);
                if (r.Users.Contains(id) || r.Roles.Contains(Convert.ToString(x["Role"]))) list.Add(id);
            }
            return list;
        }
        static bool QuietNow(Cfg cfg)
        {
            TimeSpan a, b;
            if (!TimeSpan.TryParseExact(cfg.QuietFrom ?? "", "hh\\:mm", CultureInfo.InvariantCulture, out a) ||
                !TimeSpan.TryParseExact(cfg.QuietTo ?? "", "hh\\:mm", CultureInfo.InvariantCulture, out b) || a == b) return false;
            var t = DateTime.Now.TimeOfDay;
            return a < b ? t >= a && t < b : t >= a || t < b;
        }
        static string Url(Def d, Incident inc) { return d.Url.Replace("{id}", inc.Id.ToString()); }

        static void Create(Def d, Rule rule, Cfg cfg, Incident inc)
        {
            string title = FillText(rule.Title, inc.Vars), body = FillText(rule.Body, inc.Vars);
            if (title.Length > 200) title = title.Substring(0, 200); if (body.Length > 1000) body = body.Substring(0, 1000);
            long id = Convert.ToInt64(Sql.Scalar(
                "INSERT dbo.Notification (RuleCode, EventKey, Title, Body, Url, Urgent, MachineId) OUTPUT INSERTED.Id VALUES (@c, @k, @t, @b, @url, @ug, @m)",
                "@c", d.Code, "@k", inc.Key, "@t", title, "@b", body, "@url", Url(d, inc), "@ug", rule.Urgent, "@m", (object)inc.MachineId));
            var users = Recipients(rule);
            if (users.Count > 0)
                Sql.Exec("INSERT dbo.NotificationUser (NotificationId, UserId) SELECT @n, CAST(value AS int) FROM STRING_SPLIT(@u, ',')", "@n", id, "@u", string.Join(",", users));
            if (cfg.Push && rule.Quiet && !rule.Urgent && QuietNow(cfg))
                Sql.Exec("UPDATE dbo.Notification SET PushNote = N'Giờ yên lặng – chỉ hiện chuông trong app' WHERE Id = @i", "@i", id);
            else Push(id, users, cfg, title, body, Url(d, inc), rule.Urgent, false, "mes-" + d.Code + "-" + inc.Key);
        }
        static void FirstSend(Def d, Rule rule, Cfg cfg, Incident inc, long id)
        {
            string title = FillText(rule.Title, inc.Vars), body = FillText(rule.Body, inc.Vars);
            if (title.Length > 200) title = title.Substring(0, 200); if (body.Length > 1000) body = body.Substring(0, 1000);
            Push(id, Recipients(rule), cfg, title, body, Url(d, inc), rule.Urgent, false, "mes-" + d.Code + "-" + inc.Key);     // Push tăng SendCount 0 → 1 như bản tin đầu của Create: nhắc lại vẫn đúng RepeatMax
        }
        static void Repeat(Def d, Rule rule, Cfg cfg, Incident inc, long id)
        {
            if (!cfg.Push || (rule.Quiet && !rule.Urgent && QuietNow(cfg))) return;
            string title = FillText(rule.Title, inc.Vars), body = FillText(rule.Body, inc.Vars);
            if (title.Length > 200) title = title.Substring(0, 200); if (body.Length > 1000) body = body.Substring(0, 1000);
            Sql.Exec("UPDATE dbo.Notification SET Title = @t, Body = @b WHERE Id = @i; UPDATE dbo.NotificationUser SET ReadAt = NULL WHERE NotificationId = @i",
                     "@t", title, "@b", body, "@i", id);
            Push(id, Recipients(rule), cfg, "(Nhắc lại) " + title, body, Url(d, inc), rule.Urgent, false, "mes-" + d.Code + "-" + inc.Key);
        }

        // ------------------------------------------------------------------ dò sự cố từng loại
        static string Min(double sec) { return Math.Round(sec / 60).ToString("0", CultureInfo.InvariantCulture); }
        internal static string Num(double v) { return v.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", "."); }

        internal static List<Incident> Detect(Def d, Rule rule)
        {
            var list = new List<Incident>();
            switch (d.Code)
            {
                case "STOP_LONG":      // lần dừng đã gộp (giống trang Lý do dừng) đang diễn ra, chưa có lý do, đủ số phút
                    {
                        bool skipHol = InjectionCollector.Core.SysSettings.Bool("holidaySkipNotify");
                        if (skipHol && !WorkCalendar.IsWorkingAt(DateTime.Now)) break;
                        int minM, run; Api.DtCfg(out minM, out run); Api.DtInherit(run);
                        var t = Sql.Query(Api.DtGroupSql +
                            "SELECT a.MachineId, m.Code, a.StartTime, a.StopSec, a.Events, " +
                            "a.AlarmText " +
                            "FROM a JOIN dbo.Machine m ON m.MachineId = a.MachineId " +
                            "WHERE a.EndTime >= DATEADD(second, -5, SYSDATETIME()) AND a.NoReason > 0 AND a.StopSec >= @sec " +
                            "AND EXISTS (SELECT 1 FROM dbo.MachineLive l WHERE l.MachineId = a.MachineId AND l.Status IN (2, 3)) " +
                            "AND EXISTS (SELECT 1 FROM dbo.StatusEvent nr WHERE nr.MachineId = a.MachineId AND nr.StartTime >= a.StartTime " +
                            "  AND nr.StartTime <= DATEADD(second, -60, SYSDATETIME()) AND nr.Status IN (0, 2, 3) AND nr.ReasonCode IS NULL)",
                            "@f", DateTime.Now.AddHours(-24), "@m", DBNull.Value, "@run", run, "@sec", (int)(rule.Thr * 60),
                            "@incOff", Api.DtIncludeOffline() ? 1 : 0);
                        DateTime now = DateTime.Now;
                        foreach (DataRow r in t.Rows)
                        {
                            DateTime st = (DateTime)r["StartTime"];
                            double stopSec = Convert.ToDouble(r["StopSec"]);
                            if (skipHol)
                            {
                                double ws = WorkCalendar.WorkingSeconds(st, now);
                                if (ws < rule.Thr * 60) continue;
                                stopSec = Math.Min(stopSec, ws);
                            }
                            var i = new Incident { MachineId = Convert.ToInt32(r["MachineId"]), Id = Convert.ToInt32(r["MachineId"]),
                                                   Key = "M" + r["MachineId"] + "@" + st.ToString("yyyyMMddHHmmss") };
                            i.Vars["may"] = (string)r["Code"]; i.Vars["phut"] = Min(stopSec);
                            i.Vars["gio"] = st.ToString("HH:mm"); i.Vars["so_lan"] = Convert.ToString(r["Events"]);
                            i.Vars["loi"] = r["AlarmText"] as string ?? "";
                            list.Add(i);
                        }
                        break;
                    }
                case "ALARM":
                case "OFFLINE":        // trạng thái hiện tại của máy (MachineLive) đã kéo dài đủ số phút
                    {
                        bool skipHolOff = d.Code == "OFFLINE" && InjectionCollector.Core.SysSettings.Bool("holidaySkipNotify");
                        if (skipHolOff && !WorkCalendar.IsWorkingAt(DateTime.Now)) break;
                        bool skipPlannedOff = d.Code == "OFFLINE" && Api.DtIncludeOffline();
                        if (skipPlannedOff) { int minM, run; Api.DtCfg(out minM, out run); Api.DtInherit(run); }
                        var t = Sql.Query("SELECT l.MachineId, m.Code, l.StatusSince, l.AlarmText, DATEDIFF(second, l.StatusSince, SYSDATETIME()) AS Sec " +
                                          "FROM dbo.MachineLive l JOIN dbo.Machine m ON m.MachineId = l.MachineId " +
                                          "WHERE l.Status = @s AND l.StatusSince <= DATEADD(second, -@sec, SYSDATETIME())" +
                                          (skipPlannedOff
                                              ? " AND NOT EXISTS (SELECT 1 FROM (SELECT TOP (1) e.Status, e.ReasonCode FROM dbo.StatusEvent e WHERE e.MachineId = l.MachineId ORDER BY e.StartTime DESC, e.Id DESC) le " +
                                                "JOIN dbo.StopReason r ON r.Code = le.ReasonCode WHERE le.Status = 0 AND r.IsPlanned = 1)"
                                              : ""),
                                          "@s", d.Code == "ALARM" ? 3 : 0, "@sec", (int)(rule.Thr * 60));
                        DateTime now = DateTime.Now;
                        foreach (DataRow r in t.Rows)
                        {
                            DateTime since = (DateTime)r["StatusSince"];
                            double sec = Convert.ToDouble(r["Sec"]);
                            if (skipHolOff)
                            {
                                double ws = WorkCalendar.WorkingSeconds(since, now);
                                if (ws < rule.Thr * 60) continue;
                                sec = Math.Min(sec, ws);
                            }
                            var i = new Incident { MachineId = Convert.ToInt32(r["MachineId"]), Id = Convert.ToInt32(r["MachineId"]),
                                                   Key = "M" + r["MachineId"] + "@" + since.ToString("yyyyMMddHHmmss") };
                            i.Vars["may"] = (string)r["Code"]; i.Vars["phut"] = Min(sec);
                            i.Vars["gio"] = since.ToString("HH:mm"); i.Vars["loi"] = r["AlarmText"] as string ?? "Lỗi máy";
                            list.Add(i);
                        }
                        break;
                    }
                case "MOLD_DUE":
                case "MOLD_OVER":      // % shot từ lần bảo dưỡng (vw_MoldShotStatus, giống trang Shot khuôn). "Sắp đến hạn" dừng ở ngưỡng "quá hạn".
                    {
                        if (Sql.Scalar("SELECT OBJECT_ID(N'dbo.vw_MoldShotStatus')") == null || Sql.Scalar("SELECT OBJECT_ID(N'dbo.vw_MoldShotStatus')") is DBNull) break;
                        double over = d.Code == "MOLD_DUE" ? Load().Rules["MOLD_OVER"].Thr : 1e9;
                        var t = Sql.Query("SELECT s.MoldId, s.Model, s.Item, s.MoldNo, s.Code, s.ShotsSinceMaint, s.MaintIntervalShots, s.MaintPct, s.MaintAt, m.Code AS Machine " +
                                          "FROM dbo.vw_MoldShotStatus s LEFT JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId " +
                                          "WHERE s.Active = 1 AND s.NoCounter = 0 AND s.MaintPct * 100 >= @a AND s.MaintPct * 100 < @b",
                                          "@a", rule.Thr, "@b", d.Code == "MOLD_DUE" && over > rule.Thr ? over : 1e9);
                        foreach (DataRow r in t.Rows)
                        {
                            int id = Convert.ToInt32(r["MoldId"]);
                            var i = new Incident { Id = id, Key = "K" + id + "@" + (r["MaintAt"] is DBNull ? "0" : ((DateTime)r["MaintAt"]).ToString("yyyyMMddHHmmss")) };
                            string name = r["Model"] is DBNull && r["Item"] is DBNull ? Convert.ToString(r["Code"])
                                        : r["Model"] + " / " + r["Item"] + (r["MoldNo"] is DBNull ? "" : " #" + r["MoldNo"]);
                            i.Vars["khuon"] = name; i.Vars["shot"] = Num(Convert.ToDouble(r["ShotsSinceMaint"]));
                            i.Vars["chu_ky_bd"] = Num(r["MaintIntervalShots"] is DBNull ? InjectionCollector.Core.SysSettings.Int("moldDefaultMaint") : Convert.ToDouble(r["MaintIntervalShots"]));
                            i.Vars["pt"] = Math.Round(Convert.ToDouble(r["MaintPct"]) * 100).ToString("0");
                            i.Vars["may"] = r["Machine"] as string ?? ""; i.Vars["tren_may"] = r["Machine"] is DBNull ? "" : " – đang lắp " + r["Machine"];
                            list.Add(i);
                        }
                        break;
                    }
                case "MOLD_NIGHT": list = MoldShotApi.DetectNightLate(rule); break;
                case "MOLD_NIGHT_SOON": list = MoldShotApi.DetectNightSoon(rule); break;
                case "MOLD_DAY": list = MoldShotApi.DetectMoldDay(rule); break;
                case "CHECK_NG": list = CheckSheetApi.DetectNg(rule); break;
                case "CHECK_LATE": list = CheckSheetApi.DetectLate(rule); break;
                case "CHECK_DUE": list = CheckSheetApi.DetectDue(rule); break;
                case "CHECK_MOLD": list = CheckSheetApi.DetectMold(rule); break;
                case "CHECK_5S_LATE": list = CheckSheetApi.Detect5sLate(rule); break;
                case "COMM_SLOW": list = CommMonitorApi.DetectSlow(rule); break;
                case "COMM_FLAP": list = CommMonitorApi.DetectFlap(rule); break;
                case "SYS_DISK": list = CommMonitorApi.DetectDisk(rule); break;
                case "AGENT_DOWN":
                    {
                        var inboxOid = Sql.Scalar("SELECT OBJECT_ID(N'dbo.AgentEventInbox')");
                        if (inboxOid == null || inboxOid is DBNull) break;
                        var lk = Sql.Scalar("SELECT APPLOCK_TEST('public', N'MesAgentWorker', 'Exclusive', 'Session')");
                        bool free = lk != null && !(lk is DBNull) && Convert.ToInt32(lk) == 1;
                        int downMin = -1;
                        lock (_agentFreeLock)
                        {
                            if (!free) _agentFreeSince = null;
                            else
                            {
                                if (_agentFreeSince == null) _agentFreeSince = DateTime.Now;
                                downMin = (int)(DateTime.Now - _agentFreeSince.Value).TotalMinutes;
                            }
                        }
                        if (free && downMin >= rule.Thr)
                        {
                            var i = new Incident { Key = "AGENT_DOWN" };
                            i.Vars["phut"] = downMin.ToString();
                            list.Add(i);
                        }
                        break;
                    }
                case "AGENT_HANDOVER":
                case "AGENT_ALERT":
                    {
                        var oidObj = Sql.Scalar("SELECT OBJECT_ID(N'dbo.AgentOutbox')");
                        if (oidObj == null || oidObj is DBNull) break;
                        int hrs = Math.Max(1, Math.Min(72, (int)Math.Round(rule.Thr)));
                        string q = d.Code == "AGENT_HANDOVER"
                            ? "SELECT TOP 3 OutboxId, MachineCode, Title, ISNULL(KakaoText, BodyMd) AS Txt FROM dbo.AgentOutbox " +
                              "WHERE Kind = 'SHIFT_HANDOVER' AND Status = 'NEW' AND CreatedAt >= DATEADD(hour, -@h, SYSDATETIME()) ORDER BY OutboxId DESC"
                            : "SELECT TOP 10 OutboxId, MachineCode, Title, BodyMd AS Txt FROM dbo.AgentOutbox " +
                              "WHERE Kind = 'ALERT' AND Severity = 'HIGH' AND Status = 'NEW' AND CreatedAt >= DATEADD(hour, -@h, SYSDATETIME()) AND NOT " + AgentApi.TechOutboxCond + " ORDER BY OutboxId DESC";
                        var t = Sql.Query(q, "@h", hrs);
                        foreach (DataRow r in t.Rows)
                        {
                            long oid = Convert.ToInt64(r["OutboxId"]);
                            string raw = (r["Txt"] as string ?? "").Replace("**", "").Replace("\r", " ").Replace("\n", " · ").Trim();
                            while (raw.Contains("  ")) raw = raw.Replace("  ", " ");
                            if (raw.Length > 160) raw = raw.Substring(0, 157) + "...";
                            var i = new Incident { Key = (d.Code == "AGENT_HANDOVER" ? "AGENT_HO:" : "AGENT_AL:") + oid };
                            i.Vars["tieu_de"] = r["Title"] as string ?? "Thông báo mới";
                            i.Vars["noi_dung"] = raw != "" ? raw : "Mở mục Giao ca AI để xem chi tiết.";
                            i.Vars["may"] = r["MachineCode"] as string ?? "";
                            list.Add(i);
                        }
                        break;
                    }
                case "SYSTEM":
                    {
                        var last = Sql.Scalar("SELECT MAX(LastUpdate) FROM dbo.MachineLive");
                        if (last is DateTime && ((DateTime)last).AddMinutes(rule.Thr) < DateTime.Now)
                        {
                            var i = new Incident { Key = "COLLECTOR@" + ((DateTime)last).ToString("yyyyMMddHHmmss") };
                            i.Vars["van_de"] = "Collector ngừng ghi dữ liệu";
                            i.Vars["noi_dung"] = "Không có dữ liệu máy mới từ " + ((DateTime)last).ToString("HH:mm dd/MM") + ". Kiểm tra dịch vụ MesCollector trên server.";
                            list.Add(i);
                        }
                        try { list.AddRange(BackupApi.Detect()); } catch (Exception ex) { Program.Log("Thông báo: lỗi kiểm tra sao lưu (BackupApi.Detect): " + ex.Message); }   // trang Sao lưu dữ liệu: lần sao lưu lỗi / nơi lưu ngoài quá hạn (26/11/2026)
                        try   // sao lưu DB (02:00 mỗi đêm): quá 26 giờ chưa có bản mới → báo (26/11/2026)
                        {
                            int nb; var bk = CommMonitorApi.LastBackup(out nb);
                            if (bk == null || bk.LastWriteTime.AddHours(InjectionCollector.Core.SysSettings.Num("backupLateHours")) < DateTime.Now)
                            {
                                var i = new Incident { Key = "BACKUP@" + (bk == null ? "none" : bk.Name) };
                                i.Vars["van_de"] = "Sao lưu dữ liệu quá hạn";
                                i.Vars["noi_dung"] = bk == null ? "Không thấy bản sao lưu MES_*.bak trong <ổ>\\MES_Backup. Chạy CongCu\\CAI_SAO_LUU.bat trên server."
                                    : "Bản sao lưu mới nhất lúc " + bk.LastWriteTime.ToString("HH:mm dd/MM") + " (" + bk.FullName + "). Kiểm tra tác vụ 'InjectionMES Backup' (02:00) trên server.";
                                list.Add(i);
                            }
                        }
                        catch (Exception ex) { Program.Log("Thông báo: lỗi kiểm tra sao lưu DB gần nhất: " + ex.Message); }
                        // ổ sắp đầy: báo qua loại "Ổ đĩa máy chủ sắp đầy" (SYS_DISK, ngưỡng GB sửa được) – bỏ báo trùng < 10 % ở đây (anh Sơn 26/11/2026)
                        break;
                    }
            }
            return list;
        }
    }
}
