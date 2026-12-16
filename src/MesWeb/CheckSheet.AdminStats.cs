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
    internal static partial class CheckSheetApi
    {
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
            if (on && EquipInstalled())
                Sql.Exec("UPDATE dbo.CsTemplate SET Active = 1, ActivatedAt = SYSDATETIME() WHERE Id = @i", "@i", t.Id);
            else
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
            try { if (ActionsInstalled()) actions = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsAction WHERE Status IN ('New','Doing','Review')")); } catch (Exception ex) { Program.Log("Check sheet: tóm tắt hành động NG: " + ex.Message); }
            try { foreach (var p in PendingAfterMold()) { mold++; moldList.Add(Json.Obj("templateId", p["templateId"], "template", p["template"], "machineId", p["machineId"], "machine", p["machine"], "mold", p["mold"], "since", p["since"])); } } catch (Exception ex) { Program.Log("Check sheet: tóm tắt sau thay khuôn: " + ex.Message); }
            // lateList / moldList: chi tiết để trang Check sheet chỉ rõ mẫu / máy nào đang quá hạn (26/11/2026)
            return Json.Obj("late", late, "ng", ng, "actions", actions, "mold", mold, "lateList", lateList, "moldList", moldList);
        }

        // ================================================================== việc cần xử lý từ NG, cờ máy, thư viện ảnh (24/11/2026 – specs\004-checksheet-actions)
        static bool ActionsInstalled()
        {
            try { return Sql.Scalar("SELECT OBJECT_ID(N'dbo.CsAction')") is int; } catch { return false; }
        }

        class NgInfo { public Item It; public string Value, Note, IssueType; public int? Photo; }

        /// <summary>Sau khi lưu cột: mục NG → tạo việc cần xử lý (nếu chưa có việc đang mở); mục đã sửa thành OK → hủy việc đang mở.</summary>
        static void SyncActions(Tpl t, SheetRow sh, Target tg, Slot slot, List<NgInfo> ngs, List<string> okKeys, string user)
        {
            if (!ActionsInstalled()) return;
            try
            {
                bool eqInst = EquipInstalled();
                bool isEquip = eqInst && IsEquip(t);
                int fixH = isEquip ? SysSettings.Int("csFix5sHours") : 24;
                foreach (var g in ngs)
                {
                    if (eqInst)
                    {
                        var ex = Sql.Query("SELECT Id, IssueType FROM dbo.CsAction WHERE SheetId = @s AND SlotKey = @k AND ItemKey = @i AND Status IN ('New','Doing','Review')", "@s", sh.Id, "@k", slot.Key, "@i", g.It.Key);
                        if (ex.Rows.Count > 0)
                        {
                            string oldIt = ex.Rows[0]["IssueType"] as string;
                            if (isEquip && !string.Equals(oldIt, g.IssueType, StringComparison.OrdinalIgnoreCase))
                            {
                                if (g.IssueType == "5S_TECH")
                                    Sql.Exec("UPDATE dbo.CsAction SET IssueType = @it, DueAt = DATEADD(hour, @h, SYSDATETIME()) WHERE Id = @id", "@it", g.IssueType, "@h", fixH, "@id", ex.Rows[0]["Id"]);
                                else
                                    Sql.Exec("UPDATE dbo.CsAction SET IssueType = @it, DueAt = NULL WHERE Id = @id", "@it", (object)g.IssueType, "@id", ex.Rows[0]["Id"]);
                            }
                            continue;
                        }
                    }
                    else
                    {
                        if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsAction WHERE SheetId = @s AND SlotKey = @k AND ItemKey = @i AND Status IN ('New','Doing')", "@s", sh.Id, "@k", slot.Key, "@i", g.It.Key)) > 0) continue;
                    }
                    string title = (tg.Label + ": " + g.It.Text + (string.IsNullOrEmpty(g.Value) ? "" : " – " + g.Value)); if (title.Length > 300) title = title.Substring(0, 300);
                    try
                    {
                        if (isEquip)
                        {
                            Sql.Exec("INSERT dbo.CsAction (TemplateId, SheetId, SlotKey, ItemKey, MachineId, TargetLabel, Title, Detail, CreatedBy, PhotoBefore, IssueType, DueAt) " +
                                     "VALUES (@t, @s, @k, @i, @m, @l, @ti, @d, @u, @p, @it, " + (g.IssueType == "5S_TECH" ? "DATEADD(hour, @h, SYSDATETIME())" : "NULL") + ")",
                                     "@t", t.Id, "@s", sh.Id, "@k", slot.Key, "@i", g.It.Key, "@m", (object)(t.Kind == "Machine" ? tg.Id : null), "@l", tg.Label, "@ti", title,
                                     "@d", (object)(string.IsNullOrWhiteSpace(g.Note) ? null : g.Note), "@u", user, "@p", (object)g.Photo, "@it", (object)g.IssueType, "@h", fixH);
                        }
                        else
                        {
                            Sql.Exec("INSERT dbo.CsAction (TemplateId, SheetId, SlotKey, ItemKey, MachineId, TargetLabel, Title, Detail, CreatedBy, PhotoBefore) VALUES (@t, @s, @k, @i, @m, @l, @ti, @d, @u, @p)",
                                     "@t", t.Id, "@s", sh.Id, "@k", slot.Key, "@i", g.It.Key, "@m", (object)(t.Kind == "Machine" ? tg.Id : null), "@l", tg.Label, "@ti", title,
                                     "@d", (object)(string.IsNullOrWhiteSpace(g.Note) ? null : g.Note), "@u", user, "@p", (object)g.Photo);
                        }
                    }
                    catch (System.Data.SqlClient.SqlException ex) { if (ex.Number != 2627 && ex.Number != 2601) throw; }
                }
                foreach (var k in okKeys)
                    Sql.Exec("UPDATE dbo.CsAction SET Status = 'Cancel', DoneAt = SYSDATETIME(), DoneBy = @u, DoneNote = N'Kết quả đã được sửa thành OK' WHERE SheetId = @s AND SlotKey = @k AND ItemKey = @i AND Status IN ('New','Doing','Review')",
                             "@u", user, "@s", sh.Id, "@k", slot.Key, "@i", k);
            }
            catch (Exception ex) { Program.Log("Check sheet: lỗi đồng bộ việc cần xử lý: " + ex.Message); }
        }

        static object Actions(Ctx c)
        {
            NeedInstalled(); if (!ActionsInstalled()) throw new ApiException(503, "Chưa cài Database\\30_CheckSheetViec.sql.");
            bool eqInst = EquipInstalled();
            string status = c.Q("status", "open"), where = " WHERE 1 = 1"; var p = new List<object>();
            if (status == "open") where += " AND a.Status IN ('New','Doing','Review')";
            else if (status == "review") where += " AND a.Status = 'Review'";
            else if (status == "done") where += " AND a.Status IN ('Done','Cancel')";
            int? mach = c.QInt("machine"); if (mach.HasValue) { where += " AND a.MachineId = @m"; p.Add("@m"); p.Add(mach.Value); }
            if (c.Q("mine") == "1") { where += " AND a.AssignedTo = @me"; p.Add("@me"); p.Add(c.Session.UserName); }
            string grp = c.Q("group", "");
            if (eqInst && string.Equals(grp, "EQUIP", StringComparison.OrdinalIgnoreCase)) where += " AND t.GroupCode IN ('EQUIP','EQUIPW')";
            string eqCols = eqInst ? ", a.IssueType, a.ClosedBy, a.ClosedAt, a.RejectNote, t.GroupCode" : "";
            var rows = Sql.Query("SELECT TOP (200) a.Id, a.CreatedAt, a.CreatedBy, t.Name AS Tpl, a.TemplateId, a.SheetId, a.SlotKey, a.MachineId, a.TargetLabel, a.Title, a.Detail, a.Status, a.AssignedTo, a.DueAt, a.StartedAt, a.DoneAt, a.DoneBy, a.DoneNote, a.PhotoBefore, a.PhotoAfter" + eqCols + " " +
                                 "FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId" + where + " ORDER BY CASE WHEN a.Status IN ('New','Doing','Review') THEN 0 ELSE 1 END, a.CreatedAt DESC", p.ToArray());
            EnrichActionRows(rows, c, eqInst);
            object users = c.Session.Role >= Role.Engineer ? (object)Sql.Query("SELECT UserName, FullName FROM dbo.AppUser WHERE Active = 1 AND Role IN ('Supervisor','Engineer','Admin') ORDER BY FullName, UserName") : null;
            return Json.Obj("actions", rows, "users", users, "canAssign", c.Session.Role >= Role.Engineer);
        }

        static object ActionUpdate(Ctx c)
        {
            NeedInstalled();
            int id; if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã việc không hợp lệ.");
            string op = c.Need("op");
            bool eqInst = EquipInstalled();
            var r = Sql.Query("SELECT a.*, t.Name AS Tpl" + (eqInst ? ", t.GroupCode" : "") + " FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId WHERE a.Id = @i", "@i", id);
            if (r.Rows.Count == 0) throw new ApiException(404, "Không có việc này."); var a = r.Rows[0]; string st = (string)a["Status"]; string me = c.Session.UserName;
            bool isEqRow = eqInst && IsEquipRow(a);
            bool open = st == "New" || st == "Doing";
            if (op == "take")
            {
                if (c.Session.Role < Role.Supervisor) throw new ApiException(403, "Chỉ Tổ trưởng trở lên nhận việc xử lý.");
                if (!open) throw new ApiException(409, "Việc đã đóng hoặc đang chờ duyệt.");
                int n = Sql.Exec("UPDATE dbo.CsAction SET Status = 'Doing', StartedAt = ISNULL(StartedAt, SYSDATETIME()), AssignedTo = ISNULL(AssignedTo, @u) WHERE Id = @i AND Status IN ('New','Doing')", "@u", me, "@i", id);
                if (n == 0) throw new ApiException(409, "Trạng thái việc đã thay đổi.");
            }
            else if (op == "assign")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên giao việc.");
                if (!open) throw new ApiException(409, "Việc đã đóng hoặc đang chờ duyệt.");
                string to = c.S("assignedTo", "").Trim(); if (to.Length > 50) throw new ApiException(400, "Tên người nhận không hợp lệ.");
                if (to.Length > 0 && Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE UserName = @u AND Active = 1", "@u", to)) == 0) throw new ApiException(400, "Người dùng không tồn tại.");
                int n = Sql.Exec("UPDATE dbo.CsAction SET AssignedTo = @a WHERE Id = @i AND Status IN ('New','Doing')", "@a", (object)(to.Length == 0 ? null : to), "@i", id);
                if (n == 0) throw new ApiException(409, "Trạng thái việc đã thay đổi.");
            }
            else if (op == "done")
            {
                if (c.Session.Role < Role.Supervisor) throw new ApiException(403, "Chỉ Tổ trưởng trở lên đóng việc xử lý.");
                if (!open) throw new ApiException(409, "Việc đã đóng hoặc đang chờ duyệt.");
                string note = c.S("note", "").Trim(); if (note.Length < 3) throw new ApiException(400, "Ghi cách xử lý (ít nhất 3 ký tự).");
                if (note.Length > 500) note = note.Substring(0, 500);
                int? photo = null; string dataUrl = c.S("photo");
                if (isEqRow && string.IsNullOrEmpty(dataUrl)) throw new ApiException(400, "Việc check sheet thiết bị bắt buộc có ảnh sau xử lý.");
                if (!string.IsNullOrEmpty(dataUrl))
                {
                    var now = DateTime.Now; string who = string.IsNullOrWhiteSpace(c.Session.FullName) ? me : c.Session.FullName.Trim();
                    string stamp = now.ToString("dd/MM/yyyy HH:mm:ss") + " · " + who + " · Đã xử lý · " + Convert.ToString(a["TargetLabel"]);
                    string rel = PhotoStore.Save(PhotoStore.XuLyBatThuong, dataUrl, "A" + id, stamp, now);
                    photo = Convert.ToInt32(Sql.Scalar("INSERT dbo.CsPhoto (SheetId, SlotKey, ItemKey, FileName, UploadedBy, Attached) OUTPUT INSERTED.Id VALUES (@s, 'ACT', @i, @f, @u, 1)", "@s", a["SheetId"], "@i", "A" + id, "@f", rel, "@u", me));
                }
                string nextSt = isEqRow ? "Review" : "Done";
                int n = Sql.Exec("UPDATE dbo.CsAction SET Status = @ns, DoneAt = SYSDATETIME(), DoneBy = @u, DoneNote = @n, PhotoAfter = @p, StartedAt = ISNULL(StartedAt, SYSDATETIME()), AssignedTo = ISNULL(AssignedTo, @u) WHERE Id = @i AND Status IN ('New','Doing')", "@ns", nextSt, "@u", me, "@n", note, "@p", (object)photo, "@i", id);
                if (n == 0) throw new ApiException(409, "Trạng thái việc đã thay đổi.");
            }
            else if (op == "approve")
            {
                if (!eqInst) throw new ApiException(503, "Chưa cài Database\\117_CheckSheetThietBi.sql.");
                if (!isEqRow) throw new ApiException(400, "Chỉ việc check sheet thiết bị mới cần duyệt.");
                if (c.Session.Role != Role.Admin && !IsDeptTb(c)) throw new ApiException(403, "Chỉ Quản trị hoặc bộ phận Thiết bị (TB) mới được duyệt.");
                if (st != "Review") throw new ApiException(409, "Việc không ở trạng thái Chờ duyệt.");
                if (c.Session.Role != Role.Admin && string.Equals(a["DoneBy"] as string, me, StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(403, "Không thể tự duyệt việc do chính mình xử lý.");
                int n = Sql.Exec("UPDATE dbo.CsAction SET Status = 'Done', ClosedBy = @u, ClosedAt = SYSDATETIME() WHERE Id = @i AND Status = 'Review'", "@u", me, "@i", id);
                if (n == 0) throw new ApiException(409, "Việc đã được duyệt hoặc đổi trạng thái.");
            }
            else if (op == "reject")
            {
                if (!eqInst) throw new ApiException(503, "Chưa cài Database\\117_CheckSheetThietBi.sql.");
                if (!isEqRow) throw new ApiException(400, "Chỉ việc check sheet thiết bị mới có thao tác trả lại.");
                if (c.Session.Role != Role.Admin && !IsDeptTb(c)) throw new ApiException(403, "Chỉ Quản trị hoặc bộ phận Thiết bị (TB) mới được trả lại.");
                if (st != "Review") throw new ApiException(409, "Việc không ở trạng thái Chờ duyệt.");
                if (c.Session.Role != Role.Admin && string.Equals(a["DoneBy"] as string, me, StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(403, "Không thể tự trả lại việc do chính mình xử lý.");
                string note = c.S("note", "").Trim(); if (note.Length < 3) throw new ApiException(400, "Ghi lý do trả lại (ít nhất 3 ký tự).");
                if (note.Length > 500) note = note.Substring(0, 500);
                int n = Sql.Exec("UPDATE dbo.CsAction SET Status = 'Doing', RejectNote = @rn, DoneAt = NULL, DoneBy = NULL WHERE Id = @i AND Status = 'Review'", "@rn", note, "@i", id);
                if (n == 0) throw new ApiException(409, "Việc đã được xử lý hoặc đổi trạng thái.");
            }
            else if (op == "reopen")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên mở lại việc.");
                Sql.Exec("UPDATE dbo.CsAction SET Status = 'New', DoneAt = NULL, DoneBy = NULL, DoneNote = NULL" + (eqInst ? ", ClosedBy = NULL, ClosedAt = NULL, RejectNote = NULL" : "") + " WHERE Id = @i", "@i", id);
            }
            else if (op == "cancel")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên hủy việc.");
                string note = c.S("note", "").Trim(); if (note.Length < 3) throw new ApiException(400, "Ghi lý do hủy.");
                int n = Sql.Exec("UPDATE dbo.CsAction SET Status = 'Cancel', DoneAt = SYSDATETIME(), DoneBy = @u, DoneNote = @n WHERE Id = @i AND Status IN ('New','Doing','Review')", "@u", me, "@n", note.Length > 500 ? note.Substring(0, 500) : note, "@i", id);
                if (n == 0) throw new ApiException(409, "Việc đã đóng.");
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
                    foreach (DataRow r in Sql.Query("SELECT MachineId, COUNT(*) AS N FROM dbo.CsAction WHERE Status IN ('New','Doing','Review') AND MachineId IS NOT NULL GROUP BY MachineId").Rows)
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
            bool eqInst = EquipInstalled();
            var eqTpls = new List<Tpl>();
            foreach (DataRow r in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND CurrentVerId IS NOT NULL").Rows)
            {
                var t = ReadTpl(r); if (t.Kind == "Mold") continue;
                var curDef = ParseDef(VerJson(t.CurrentVerId)); if (!curDef.NotifyLate || curDef.Trigger != "" || (eqInst && t.GroupCode == "EQUIPW")) continue;
                if (eqInst && string.Equals(t.GroupCode, "EQUIP", StringComparison.OrdinalIgnoreCase)) { eqTpls.Add(t); continue; }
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
            if (eqInst && eqTpls.Count > 0)
            {
                var mayTpl = eqTpls.FirstOrDefault(x => x.Code == "CS_TB_MAY") ?? eqTpls[0];
                var eqDefs = eqTpls.ToDictionary(x => x.Id, x => ParseDef(VerJson(x.CurrentVerId)));
                var eqVerAt = eqTpls.ToDictionary(x => x.Id, x => (Sql.Scalar("SELECT CreatedAt FROM dbo.CsTemplateVer WHERE Id = @i", "@i", x.CurrentVerId) as DateTime?) ?? DateTime.MinValue);
                var eqTargets = eqTpls.ToDictionary(x => x.Id, x => ExpectedTargets(x));
                DateTime maxAct = DateTime.MinValue;
                foreach (var et in eqTpls)
                    if (et.ActivatedAt.HasValue && et.ActivatedAt.Value > maxAct) maxAct = et.ActivatedAt.Value;
                var slots = eqDefs[mayTpl.Id].Slots;
                foreach (var date in new[] { now.Date, now.Date.AddDays(-1) })
                {
                    var doneSet = new HashSet<string>(Sql.Query(
                        "SELECT s.TemplateId, s.TargetKey, k.SlotKey FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                        "WHERE t.GroupCode = 'EQUIP' AND s.WorkDate = @d", "@d", date).Rows.Cast<DataRow>().Select(x => x[0] + "|" + x[1] + "|" + x[2]));
                    foreach (var s in slots)
                    {
                        var due = DueAt(date, s);
                        if (now >= due || now < due.AddMinutes(-lead)) continue;
                        if (due < maxAct) continue;
                        if (SysSettings.Bool("holidaySkipNotify") && !WorkCalendar.IsWorkingAt(due.AddMinutes(-1))) continue;
                        var runningSet = RunningMachines(OpenFrom(date, s), now);
                        int missing = 0;
                        foreach (var et in eqTpls)
                        {
                            if (due < eqVerAt[et.Id] || !eqDefs[et.Id].Slots.Any(x => x.Key == s.Key)) continue;
                            foreach (var tg in eqTargets[et.Id])
                            {
                                if (doneSet.Contains(et.Id + "|" + tg.Key + "|" + s.Key)) continue;
                                if (et.Kind == "Machine" && tg.Id.HasValue && !runningSet.Contains(tg.Id.Value)) continue;
                                missing++;
                            }
                        }
                        if (missing > 0)
                        {
                            var inc = new NotifyApi.Incident { Id = mayTpl.Id, Key = "DUEEQ:" + date.ToString("yyyyMMdd") + ":" + s.Key };
                            inc.Vars["mau"] = "Check sheet thiết bị";
                            inc.Vars["doi_tuong"] = "còn " + missing + " điểm";
                            inc.Vars["cot"] = s.Label;
                            inc.Vars["han"] = due.ToString("HH:mm");
                            inc.Vars["phut"] = Math.Max(0, (int)Math.Ceiling((due - now).TotalMinutes)).ToString();
                            list.Add(inc);
                        }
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
            bool eqInst = EquipInstalled();
            bool skipStopped = eqInst && SysSettings.Bool("csSkipStopped");
            HashSet<string> eqShotBuckets = null;
            int eqOffMin = 480;
            var rows = new List<object>(); var users = new Dictionary<string, int[]>(); var slotAgg = new Dictionary<string, object[]>();
            foreach (DataRow tr in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE CurrentVerId IS NOT NULL" + (onlyTpl > 0 ? " AND Id = " + onlyTpl : " AND Active = 1") + " ORDER BY Sort, Name").Rows)
            {
                var t = ReadTpl(tr);
                var curDef = ParseDef(VerJson(t.CurrentVerId)); if (curDef.Trigger != "" || (eqInst && t.GroupCode == "EQUIPW")) continue;
                var targets = ExpectedTargets(t); if (targets.Count == 0) continue;
                bool isEquipMach = eqInst && string.Equals(t.GroupCode, "EQUIP", StringComparison.OrdinalIgnoreCase) && t.Kind == "Machine";
                if (isEquipMach && skipStopped && eqShotBuckets == null)
                {
                    var d0 = new DateTime(2000, 1, 1);
                    var ord = curDef.Slots.OrderBy(x => OpenFrom(d0, x)).ToList();
                    eqOffMin = ord.Count > 0 ? (int)(OpenFrom(d0, ord[0]) - d0).TotalMinutes : 480;
                    DateTime startDate = t.ActivatedAt.HasValue && t.ActivatedAt.Value.Date > from ? t.ActivatedAt.Value.Date : from;
                    eqShotBuckets = new HashSet<string>();
                    if (startDate <= to && ord.Count > 0)
                    {
                        DateTime qFrom = OpenFrom(startDate, ord[0]);
                        DateTime qTo = OpenFrom(to, ord[ord.Count - 1]).AddHours(12);
                        if (now < qTo) qTo = now;
                        if (qFrom <= qTo)
                        {
                            foreach (DataRow sr in Sql.Query(
                                "SELECT DISTINCT MachineId, CAST(DATEADD(minute, -@off, Ts) AS date) AS ShiftDate, " +
                                "CASE WHEN DATEPART(hour, DATEADD(minute, -@off, Ts)) < 12 THEN 0 ELSE 1 END AS Half " +
                                "FROM dbo.Shot WHERE Ts >= @f AND Ts <= @t AND ISNULL(ShotDelta, 1) > 0",
                                "@off", eqOffMin, "@f", qFrom, "@t", qTo).Rows)
                                eqShotBuckets.Add(sr["MachineId"] + "|" + ((DateTime)sr["ShiftDate"]).ToString("yyyyMMdd") + "|" + sr["Half"]);
                        }
                    }
                }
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
                            if (row == null && isEquipMach && skipStopped && tg.Id.HasValue)
                            {
                                var shifted = OpenFrom(d, s).AddMinutes(-eqOffMin);
                                if (!eqShotBuckets.Contains(tg.Id.Value + "|" + shifted.Date.ToString("yyyyMMdd") + "|" + (shifted.Hour < 12 ? 0 : 1))) continue;
                            }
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
            bool eqInst = EquipInstalled();
            var t = Sql.Query("SELECT r.Id, r.SheetId, r.SlotKey, r.ItemKey, r.Symbol, r.NumValue, r.TextValue, r.Note, r.FilledBy, r.FilledAt, s.TemplateId, s.TargetLabel, s.VerId, t.Name" +
                              (eqInst ? ", t.GroupCode" : "") +
                              " FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                              "JOIN dbo.CsSlot k ON k.SheetId = r.SheetId AND k.SlotKey = r.SlotKey " +
                              "WHERE r.Status = 'NG' AND k.ConfirmedAt IS NULL AND k.NotApplicable = 0 AND r.FilledAt >= DATEADD(minute, -@m, SYSDATETIME())", "@m", (int)(Math.Max(1, rule.Thr) * 60));
            var defs = new Dictionary<int, Def>();
            foreach (DataRow r in t.Rows)
            {
                int ver = Convert.ToInt32(r["VerId"]); Def d; if (!defs.TryGetValue(ver, out d)) defs[ver] = d = ParseDef(VerJson(ver));
                if (!d.NotifyNg) continue;
                var it = d.Items.FirstOrDefault(x => x.Key == (string)r["ItemKey"]); if (it == null) continue;
                var sl = d.Slots.FirstOrDefault(x => x.Key == (string)r["SlotKey"]);
                string val;
                if (eqInst && IsEquipRow(r))
                {
                    string note = (r["Note"] as string ?? "").Trim();
                    if (it.Type == "num" && !(r["NumValue"] is DBNull))
                    {
                        string numStr = Convert.ToDouble(r["NumValue"]).ToString("0.##", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(it.Unit) ? "" : " " + it.Unit);
                        val = numStr + (note != "" ? " – " + note : "");
                    }
                    else val = "NG" + (note != "" ? " – " + note : "");
                }
                else
                {
                    val = it.Type == "sym" ? (string)r["Symbol"] : it.Type == "num" ? (r["NumValue"] is DBNull ? "" : Convert.ToDouble(r["NumValue"]).ToString("0.##", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(it.Unit) ? "" : " " + it.Unit)) : (r["TextValue"] as string ?? "");
                }
                var inc = new NotifyApi.Incident { Id = Convert.ToInt32(r["SheetId"]), Key = "CHK:" + r["SheetId"] + ":" + r["SlotKey"] + ":" + r["ItemKey"] };
                inc.Vars["mau"] = (string)r["Name"]; inc.Vars["doi_tuong"] = (string)r["TargetLabel"]; inc.Vars["hang_muc"] = it.Text; inc.Vars["gia_tri"] = val;
                inc.Vars["cot"] = sl == null ? (string)r["SlotKey"] : sl.Label; inc.Vars["nguoi"] = r["FilledBy"] as string ?? ""; inc.Vars["gio"] = ((DateTime)r["FilledAt"]).ToString("HH:mm");
                list.Add(inc);
            }
            return list;
        }

        /// <summary>CHECK_5S_LATE: việc 5S_TECH đang mở và quá DueAt.</summary>
        internal static List<NotifyApi.Incident> Detect5sLate(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>();
            if (!Installed() || !ActionsInstalled() || !EquipInstalled()) return list;
            int extraMin = (int)Math.Max(0, rule.Thr);
            var t = Sql.Query(
                "SELECT Id, TargetLabel, Title, DueAt FROM dbo.CsAction " +
                "WHERE IssueType = '5S_TECH' AND Status IN ('New','Doing','Review') AND DueAt IS NOT NULL AND DATEADD(minute, @m, DueAt) < SYSDATETIME()",
                "@m", extraMin);
            foreach (DataRow r in t.Rows)
            {
                int id = Convert.ToInt32(r["Id"]);
                var inc = new NotifyApi.Incident { Id = id, Key = "CS5S:" + id };
                inc.Vars["doi_tuong"] = Convert.ToString(r["TargetLabel"]);
                inc.Vars["tieu_de"] = Convert.ToString(r["Title"]);
                inc.Vars["han"] = ((DateTime)r["DueAt"]).ToString("HH:mm dd/MM");
                list.Add(inc);
            }
            return list;
        }

        /// <summary>CHECK_LATE: cột đã quá hạn (+ rule.Thr phút) mà chưa điền / chưa đánh dấu Không áp dụng; chỉ xét 2 ngày làm việc gần nhất và đối tượng khai báo trong mẫu.</summary>
        internal static List<NotifyApi.Incident> DetectLate(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>(); if (!Installed()) return list;
            var now = DateTime.Now;
            bool eqInst = EquipInstalled();
            var eqTpls = new List<Tpl>();
            foreach (DataRow r in Sql.Query("SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND CurrentVerId IS NOT NULL").Rows)
            {
                var t = ReadTpl(r); if (t.Kind == "Mold") continue;           // khuôn không có danh sách bắt buộc
                if (eqInst && IsEquip(t))
                {
                    if (string.Equals(t.GroupCode, "EQUIP", StringComparison.OrdinalIgnoreCase)) eqTpls.Add(t);
                    continue;
                }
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
            if (eqInst && eqTpls.Count > 0)
            {
                var activeEq = new List<Tpl>();
                var eqDefs = new Dictionary<int, Def>();
                var eqVerAt = new Dictionary<int, DateTime>();
                var eqTargets = new Dictionary<int, List<Target>>();
                foreach (var et in eqTpls)
                {
                    var d = ParseDef(VerJson(et.CurrentVerId));
                    if (!d.NotifyLate || d.Trigger != "") continue;
                    var tgts = ExpectedTargets(et);
                    if (tgts.Count == 0) continue;
                    activeEq.Add(et);
                    eqDefs[et.Id] = d;
                    eqVerAt[et.Id] = (Sql.Scalar("SELECT CreatedAt FROM dbo.CsTemplateVer WHERE Id = @i", "@i", et.CurrentVerId) as DateTime?) ?? DateTime.MinValue;
                    eqTargets[et.Id] = tgts;
                }
                if (activeEq.Count > 0)
                {
                    var mayTpl = activeEq.FirstOrDefault(x => x.Code == "CS_TB_MAY") ?? activeEq[0];
                    var slots = eqDefs[mayTpl.Id].Slots;
                    DateTime maxAct = DateTime.MinValue;
                    foreach (var et in activeEq)
                        if (et.ActivatedAt.HasValue && et.ActivatedAt.Value > maxAct) maxAct = et.ActivatedAt.Value;
                    bool skipStopped = SysSettings.Bool("csSkipStopped");
                    foreach (var date in new[] { now.Date, now.Date.AddDays(-1) })
                    {
                        var doneSet = new HashSet<string>(Sql.Query(
                            "SELECT s.TemplateId, s.TargetKey, k.SlotKey FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                            "WHERE t.GroupCode = 'EQUIP' AND s.WorkDate = @d", "@d", date).Rows.Cast<DataRow>().Select(x => x[0] + "|" + x[1] + "|" + x[2]));
                        foreach (var s in slots)
                        {
                            var due = DueAt(date, s);
                            if (due < maxAct) continue;
                            var due1 = due.AddMinutes(rule.Thr);
                            var due2 = GraceEnd(date, s).AddMinutes(rule.Thr);
                            if (due2 < due1) due1 = due2;
                            if (now < due1 || now > due.AddHours(12)) continue;
                            if (SysSettings.Bool("holidaySkipNotify") && !WorkCalendar.IsWorkingAt(due.AddMinutes(-1))) continue;
                            int milestone = now < due2 ? 1 : 2;
                            DateTime openFrom = OpenFrom(date, s);
                            HashSet<int> runningSet = null;
                            if (milestone == 1)
                                runningSet = RunningMachines(openFrom, now);
                            else if (skipStopped)
                            {
                                DateTime to2 = now.AddMinutes(-60);
                                runningSet = to2 >= openFrom ? RunningMachines(openFrom, to2) : new HashSet<int>();
                            }
                            int missing = 0;
                            foreach (var et in activeEq)
                            {
                                if (due < eqVerAt[et.Id] || !eqDefs[et.Id].Slots.Any(x => x.Key == s.Key)) continue;
                                foreach (var tg in eqTargets[et.Id])
                                {
                                    if (doneSet.Contains(et.Id + "|" + tg.Key + "|" + s.Key)) continue;
                                    if (runningSet != null && et.Kind == "Machine" && tg.Id.HasValue && !runningSet.Contains(tg.Id.Value)) continue;
                                    missing++;
                                }
                            }
                            if (missing > 0)
                            {
                                var inc = new NotifyApi.Incident { Id = mayTpl.Id, Key = "LATEEQ:" + date.ToString("yyyyMMdd") + ":" + s.Key + ":" + milestone };
                                inc.Vars["mau"] = "Check sheet thiết bị";
                                inc.Vars["doi_tuong"] = "còn " + missing + " điểm";
                                inc.Vars["cot"] = s.Label;
                                inc.Vars["so_cot"] = missing.ToString();
                                inc.Vars["han"] = due.ToString("HH:mm");
                                inc.Vars["ngay"] = date.ToString("dd/MM");
                                inc.Vars["target_id"] = "";
                                inc.Vars["date"] = date.ToString("yyyy-MM-dd");
                                list.Add(inc);
                            }
                        }
                    }
                }
            }
            return list;
        }
    }
}
