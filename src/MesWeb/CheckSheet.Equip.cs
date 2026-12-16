using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    internal static partial class CheckSheetApi
    {
        static bool? _equipInstalled; static DateTime _equipChecked;
        internal static bool EquipInstalled()
        {
            if (_equipInstalled == true || (_equipInstalled.HasValue && (DateTime.Now - _equipChecked).TotalSeconds < 60)) return _equipInstalled.Value;
            try
            {
                var v = Sql.Scalar("SELECT CASE WHEN COL_LENGTH(N'dbo.CsTemplate', N'GroupCode') IS NOT NULL AND COL_LENGTH(N'dbo.CsTemplate', N'ActivatedAt') IS NOT NULL THEN 1 ELSE 0 END");
                _equipInstalled = v != null && !(v is DBNull) && Convert.ToInt32(v) == 1;
            }
            catch { _equipInstalled = false; }
            _equipChecked = DateTime.Now;
            return _equipInstalled.Value;
        }

        static void NeedEquipInstalled()
        {
            NeedInstalled();
            if (!EquipInstalled()) throw new ApiException(503, "Chưa cài Database\\117_CheckSheetThietBi.sql.");
        }

        internal static bool IsDeptTb(Ctx c)
        {
            return c.Session != null && string.Equals(c.Session.Dept, "TB", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsEquip(Tpl t)
        {
            return t != null && (string.Equals(t.GroupCode, "EQUIP", StringComparison.OrdinalIgnoreCase) || string.Equals(t.GroupCode, "EQUIPW", StringComparison.OrdinalIgnoreCase));
        }

        static bool IsEquipRow(DataRow r)
        {
            string gc = r.Table.Columns.Contains("GroupCode") ? (r["GroupCode"] as string) : null;
            return string.Equals(gc, "EQUIP", StringComparison.OrdinalIgnoreCase) || string.Equals(gc, "EQUIPW", StringComparison.OrdinalIgnoreCase);
        }

        static string MachineArea(object areaObj, string code)
        {
            string a = (Convert.ToString(areaObj) ?? "").Trim().ToUpperInvariant();
            if (a == "B" || a.EndsWith(" B") || (a == "" && (code ?? "").StartsWith("B", StringComparison.OrdinalIgnoreCase))) return "B";
            return "A";
        }

        static void DefaultEquipShift(DateTime now, out DateTime defDate, out string defSlot)
        {
            if (now.Hour >= 8 && now.Hour < 20) { defDate = now.Date; defSlot = "s1"; }
            else if (now.Hour >= 20) { defDate = now.Date; defSlot = "s2"; }
            else { defDate = now.Date.AddDays(-1); defSlot = "s2"; }
        }

        static List<Tpl> LoadEquipTemplates(bool onlyDaily)
        {
            var list = new List<Tpl>();
            string sql = "SELECT * FROM dbo.CsTemplate WHERE Active = 1 AND CurrentVerId IS NOT NULL AND " +
                         (onlyDaily ? "GroupCode = 'EQUIP'" : "GroupCode IN ('EQUIP','EQUIPW')") + " ORDER BY Sort, Name";
            foreach (DataRow r in Sql.Query(sql).Rows) list.Add(ReadTpl(r));
            return list;
        }

        static void EnrichActionRows(DataTable rows, Ctx c, bool eqInst)
        {
            if (!rows.Columns.Contains("canApprove")) rows.Columns.Add("canApprove", typeof(bool));
            if (!rows.Columns.Contains("overdue")) rows.Columns.Add("overdue", typeof(bool));
            bool canAppRole = c.Session != null && (c.Session.Role == Role.Admin || IsDeptTb(c));
            string me = c.Session == null ? "" : c.Session.UserName;
            DateTime now = DateTime.Now;
            foreach (DataRow r in rows.Rows)
            {
                string st = Convert.ToString(r["Status"]);
                string doneBy = r["DoneBy"] as string;
                bool isOpen = st == "New" || st == "Doing" || st == "Review";
                r["canApprove"] = eqInst && IsEquipRow(r) && st == "Review" && canAppRole && (c.Session.Role == Role.Admin || !string.Equals(doneBy, me, StringComparison.OrdinalIgnoreCase));
                r["overdue"] = isOpen && !(r["DueAt"] is DBNull) && Convert.ToDateTime(r["DueAt"]) < now;
            }
        }

        static Slot EquipSlotDef(List<Tpl> dailyTpls, string slotKey)
        {
            var refTpl = dailyTpls.FirstOrDefault(t => t.Code == "CS_TB_MAY") ?? dailyTpls.FirstOrDefault();
            var slotDef = new Slot
            {
                Key = slotKey,
                Label = slotKey == "s1" ? "Ca ngày" : "Ca đêm",
                Due = slotKey == "s1" ? "09:00" : "21:00",
                NextDay = false,
                Grace = 60,
                OpenBefore = 60
            };
            if (refTpl != null)
            {
                var found = ParseDef(VerJson(refTpl.CurrentVerId)).Slots.FirstOrDefault(s => s.Key == slotKey);
                if (found != null) slotDef = found;
            }
            return slotDef;
        }

        /// <summary>30 phút đầu ca: tính cả shot của 30 phút trước giờ mở, để máy đang chạy chưa kịp ra shot không bị coi là dừng.</summary>
        static DateTime EquipRunFrom(DateTime openFrom, DateTime now) { return now < openFrom.AddMinutes(30) ? openFrom.AddMinutes(-30) : openFrom; }

        static HashSet<int> RunningMachines(DateTime from, DateTime to)
        {
            var set = new HashSet<int>();
            foreach (DataRow r in Sql.Query("SELECT DISTINCT MachineId FROM dbo.Shot WHERE Ts >= @f AND Ts <= @t AND ISNULL(ShotDelta, 1) > 0", "@f", from, "@t", to).Rows)
                set.Add(Convert.ToInt32(r["MachineId"]));
            return set;
        }

        // ------------------------------------------------------------------ GET /api/checksheet/equip
        static object EquipDashboard(Ctx c)
        {
            NeedEquipInstalled();
            DateTime now = DateTime.Now, defDate; string defSlot;
            DefaultEquipShift(now, out defDate, out defSlot);
            DateTime date = ParseDate(c.Q("date"), defDate);
            string slotKey = c.Q("slot", defSlot);
            if (slotKey != "s1" && slotKey != "s2") throw new ApiException(400, "Ca không hợp lệ.");

            var allTpls = LoadEquipTemplates(false);
            var dailyTpls = allTpls.Where(t => string.Equals(t.GroupCode, "EQUIP", StringComparison.OrdinalIgnoreCase)).ToList();
            var weekTpl = allTpls.FirstOrDefault(t => string.Equals(t.GroupCode, "EQUIPW", StringComparison.OrdinalIgnoreCase));

            var slotDef = EquipSlotDef(dailyTpls, slotKey);
            DateTime due = DueAt(date, slotDef);
            DateTime due2 = GraceEnd(date, slotDef);
            DateTime openFrom = OpenFrom(date, slotDef);
            DateTime winEnd = openFrom.AddHours(12);
            if (now < winEnd) winEnd = now;
            bool working = WorkCalendar.IsWorkingAt(due.AddMinutes(-1));

            // 1 truy vấn danh sách máy Enabled + IsStandard + Area
            var machinesDt = Sql.Query("SELECT MachineId, Code, Area, IsStandard FROM dbo.Machine WHERE Enabled = 1 ORDER BY Code");
            var machines = new List<Tuple<int, string, string, bool>>();
            foreach (DataRow m in machinesDt.Rows)
                machines.Add(Tuple.Create(Convert.ToInt32(m["MachineId"]), Convert.ToString(m["Code"]), MachineArea(m["Area"], Convert.ToString(m["Code"])), Convert.ToBoolean(m["IsStandard"])));

            // 1 truy vấn các máy có shot trong ca tính từ giờ mở cột
            bool skipStopped = SysSettings.Bool("csSkipStopped");
            var runningSet = RunningMachines(EquipRunFrom(openFrom, now), winEnd);

            // 2 truy vấn gộp trạng thái cột + số lượng NG của ngày đang xem cho nhóm EQUIP/EQUIPW
            var slotMap = new Dictionary<string, DataRow>();
            foreach (DataRow r in Sql.Query(
                "SELECT s.TemplateId, s.TargetKey, k.SlotKey, k.FilledBy, k.FilledAt, k.NotApplicable, k.ViaQr, k.IsFast " +
                "FROM dbo.CsSheet s JOIN dbo.CsSlot k ON k.SheetId = s.Id JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                "WHERE s.WorkDate = @d AND t.GroupCode IN ('EQUIP','EQUIPW')", "@d", date).Rows)
                slotMap[r["TemplateId"] + "|" + r["TargetKey"] + "|" + r["SlotKey"]] = r;

            var ngMap = new Dictionary<string, int>();
            foreach (DataRow r in Sql.Query(
                "SELECT s.TemplateId, s.TargetKey, r.SlotKey, COUNT(*) AS N " +
                "FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                "WHERE s.WorkDate = @d AND t.GroupCode IN ('EQUIP','EQUIPW') AND r.Status = 'NG' " +
                "GROUP BY s.TemplateId, s.TargetKey, r.SlotKey", "@d", date).Rows)
                ngMap[r["TemplateId"] + "|" + r["TargetKey"] + "|" + r["SlotKey"]] = Convert.ToInt32(r["N"]);

            var points = new List<object>();
            int done = 0, reqTotal = 0;
            foreach (var t in dailyTpls)
            {
                if (t.Kind == "Machine")
                {
                    var ids = new HashSet<int>(TargetListOf(t).Select(x => Convert.ToInt32(x)));
                    foreach (var m in machines)
                    {
                        if (ids.Count > 0 && !ids.Contains(m.Item1)) continue;
                        string key = t.Id + "|M" + m.Item1 + "|" + slotKey;
                        DataRow sr; slotMap.TryGetValue(key, out sr);
                        int ng; ngMap.TryGetValue(key, out ng);
                        string st = sr == null ? "none" : (ng > 0 ? "ng" : "ok");
                        if (sr != null) done++;
                        bool running = runningSet.Contains(m.Item1);
                        bool required = sr != null || running || !skipStopped;
                        if (required) reqTotal++;
                        points.Add(Json.Obj(
                            "templateId", t.Id,
                            "target", m.Item1.ToString(CultureInfo.InvariantCulture),
                            "label", m.Item2,
                            "area", m.Item3,
                            "state", st,
                            "ng", ng,
                            "running", running,
                            "required", required,
                            "isStd", m.Item4,
                            "filledBy", sr == null ? null : sr["FilledBy"],
                            "filledAt", sr == null ? null : sr["FilledAt"],
                            "viaQr", sr != null && !(sr["ViaQr"] is DBNull) && Convert.ToBoolean(sr["ViaQr"]),
                            "fast", sr != null && !(sr["IsFast"] is DBNull) && Convert.ToBoolean(sr["IsFast"])));
                    }
                }
                else if (t.Kind == "Other" || t.Kind == "Line")
                {
                    foreach (var x in TargetListOf(t))
                    {
                        string lbl = Convert.ToString(x);
                        string key = t.Id + "|L:" + lbl + "|" + slotKey;
                        DataRow sr; slotMap.TryGetValue(key, out sr);
                        int ng; ngMap.TryGetValue(key, out ng);
                        string st = sr == null ? "none" : (ng > 0 ? "ng" : "ok");
                        if (sr != null) done++;
                        reqTotal++;
                        points.Add(Json.Obj(
                            "templateId", t.Id,
                            "target", lbl,
                            "label", lbl,
                            "area", "OUT",
                            "state", st,
                            "ng", ng,
                            "running", false,
                            "required", true,
                            "isStd", false,
                            "filledBy", sr == null ? null : sr["FilledBy"],
                            "filledAt", sr == null ? null : sr["FilledAt"],
                            "viaQr", sr != null && !(sr["ViaQr"] is DBNull) && Convert.ToBoolean(sr["ViaQr"]),
                            "fast", sr != null && !(sr["IsFast"] is DBNull) && Convert.ToBoolean(sr["IsFast"])));
                    }
                }
            }

            // Chốt phiên ca
            object completedAt = null, completedBy = null;
            var runDt = Sql.Query("SELECT TOP (1) CompletedAt, CompletedBy FROM dbo.CsShiftRun WHERE GroupCode = 'EQUIP' AND WorkDate = @d AND SlotKey = @sk", "@d", date, "@sk", slotKey);
            if (runDt.Rows.Count > 0) { completedAt = runDt.Rows[0]["CompletedAt"]; completedBy = runDt.Rows[0]["CompletedBy"]; }

            // KPI việc đang mở của EQUIP/EQUIPW
            var kpiDt = Sql.Query(
                "SELECT " +
                "SUM(CASE WHEN ISNULL(a.IssueType, 'EQUIPMENT') <> '5S_TECH' THEN 1 ELSE 0 END) AS OpenEquip, " +
                "SUM(CASE WHEN a.IssueType = '5S_TECH' THEN 1 ELSE 0 END) AS Open5s, " +
                "SUM(CASE WHEN a.Status = 'Review' THEN 1 ELSE 0 END) AS Review, " +
                "SUM(CASE WHEN a.DueAt IS NOT NULL AND a.DueAt < SYSDATETIME() THEN 1 ELSE 0 END) AS Overdue " +
                "FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId " +
                "WHERE t.GroupCode IN ('EQUIP','EQUIPW') AND a.Status IN ('New','Doing','Review')");
            Func<DataRow, string, int> KpiInt = (r, col) => r[col] is DBNull ? 0 : Convert.ToInt32(r[col]);
            var kr = kpiDt.Rows[0];
            var kpi = Json.Obj("openEquip", KpiInt(kr, "OpenEquip"), "open5s", KpiInt(kr, "Open5s"), "review", KpiInt(kr, "Review"), "overdue", KpiInt(kr, "Overdue"));

            // Kiểm tra tuần: chỉ ca s1, trừ Chủ nhật, thứ tự máy % 6 == (Mon=0..Sat=5)
            var weekly = new List<object>();
            if (weekTpl != null && slotKey == "s1" && date.DayOfWeek != DayOfWeek.Sunday)
            {
                int dow = ((int)date.DayOfWeek + 6) % 7;
                var wIds = new HashSet<int>(TargetListOf(weekTpl).Select(x => Convert.ToInt32(x)));
                var wMachines = wIds.Count > 0 ? machines.Where(m => wIds.Contains(m.Item1)).ToList() : machines;
                for (int i = 0; i < wMachines.Count; i++)
                {
                    if (i % 6 != dow) continue;
                    var m = wMachines[i];
                    string key = weekTpl.Id + "|M" + m.Item1 + "|s1";
                    DataRow sr; slotMap.TryGetValue(key, out sr);
                    int ng; ngMap.TryGetValue(key, out ng);
                    string st = sr == null ? "none" : (ng > 0 ? "ng" : "ok");
                    weekly.Add(Json.Obj("templateId", weekTpl.Id, "target", m.Item1.ToString(CultureInfo.InvariantCulture), "label", m.Item2, "state", st));
                }
            }

            // Tối đa 30 việc đang mở của EQUIP/EQUIPW
            var openActions = Sql.Query(
                "SELECT TOP (30) a.Id, a.CreatedAt, a.CreatedBy, t.Name AS Tpl, a.TemplateId, a.SheetId, a.SlotKey, a.MachineId, a.TargetLabel, " +
                "a.Title, a.Detail, a.Status, a.AssignedTo, a.DueAt, a.StartedAt, a.DoneAt, a.DoneBy, a.DoneNote, a.PhotoBefore, a.PhotoAfter, " +
                "a.IssueType, a.ClosedBy, a.ClosedAt, a.RejectNote, t.GroupCode " +
                "FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId " +
                "WHERE t.GroupCode IN ('EQUIP','EQUIPW') AND a.Status IN ('New','Doing','Review') " +
                "ORDER BY CASE WHEN a.Status = 'Review' THEN 0 ELSE 1 END, a.CreatedAt DESC");
            EnrichActionRows(openActions, c, true);

            // Bàn giao máy mẫu chờ xác nhận
            var handovers = Sql.Query(
                "SELECT h.Id, h.MachineId, m.Code AS MachineCode, h.Note, CASE WHEN h.PhotoFile IS NOT NULL THEN 1 ELSE 0 END AS HasPhoto, h.Status, h.CreatedBy, h.CreatedAt " +
                "FROM dbo.EquipHandover h JOIN dbo.Machine m ON m.MachineId = h.MachineId WHERE h.Status = 'Pending' ORDER BY h.CreatedAt DESC");
            handovers.Columns.Add("canConfirm", typeof(bool));
            foreach (DataRow hr in handovers.Rows)
                hr["canConfirm"] = c.Session.Role >= Role.Engineer && (c.Session.Role == Role.Admin || !string.Equals(hr["CreatedBy"] as string, c.Session.UserName, StringComparison.OrdinalIgnoreCase));

            bool isAdmin = c.Session.Role == Role.Admin;
            bool canFill = isAdmin || (IsDeptTb(c) && c.Session.Role >= Role.Supervisor);
            bool canApprove = isAdmin || IsDeptTb(c);
            bool canHandover = isAdmin || IsDeptTb(c);

            return Json.Obj(
                "date", date.ToString("yyyy-MM-dd"),
                "slot", slotKey,
                "slotLabel", slotDef.Label,
                "due", due,
                "due2", due2,
                "working", working,
                "active", dailyTpls.Count > 0,
                "canFill", canFill,
                "canApprove", canApprove,
                "canHandover", canHandover,
                "isAdmin", isAdmin,
                "points", points,
                "done", done,
                "total", reqTotal,
                "completedAt", completedAt,
                "completedBy", completedBy,
                "kpi", kpi,
                "weekly", weekly,
                "openActions", openActions,
                "handovers", handovers);
        }

        // ------------------------------------------------------------------ POST /api/checksheet/equip/complete
        /// <summary>Xử lý việc của nhóm Thiết bị: quyền Nhập mới ở Check sheet là đủ (Phân quyền đang chỉ cho Văn phòng / Quản trị Sửa); việc của mẫu thường vẫn đi /actions/{id}.</summary>
        static object EquipAction(Ctx c)
        {
            NeedInstalled(); NeedEquipInstalled();
            if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId WHERE a.Id = @i AND t.GroupCode IN ('EQUIP','EQUIPW')", "@i", c.RInt("id"))) == 0)
                throw new ApiException(404, "Không có việc này trong nhóm Thiết bị.");
            return ActionUpdate(c);
        }

        static object EquipComplete(Ctx c)
        {
            NeedEquipInstalled();
            if (c.Session.Role != Role.Admin && !(IsDeptTb(c) && c.Session.Role >= Role.Supervisor))
                throw new ApiException(403, "Bạn không có quyền hoàn tất check sheet thiết bị.");

            DateTime date = ParseDate(c.Need("date"), DateTime.Now.Date);
            string slotKey = c.Need("slot");
            if (slotKey != "s1" && slotKey != "s2") throw new ApiException(400, "Ca không hợp lệ.");

            var dailyTpls = LoadEquipTemplates(true);
            if (dailyTpls.Count == 0) throw new ApiException(400, "Chưa có mẫu check sheet thiết bị nào đang bật.");

            var filled = new HashSet<string>();
            foreach (DataRow r in Sql.Query(
                "SELECT s.TemplateId, s.TargetKey FROM dbo.CsSlot k JOIN dbo.CsSheet s ON s.Id = k.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                "WHERE t.GroupCode = 'EQUIP' AND s.WorkDate = @d AND k.SlotKey = @sk", "@d", date, "@sk", slotKey).Rows)
                filled.Add(r["TemplateId"] + "|" + r["TargetKey"]);

            bool skipStopped = SysSettings.Bool("csSkipStopped");
            HashSet<int> runningSet = null;
            if (skipStopped)
            {
                DateTime now = DateTime.Now;
                var slotDef = EquipSlotDef(dailyTpls, slotKey);
                DateTime openFrom = OpenFrom(date, slotDef);
                DateTime winEnd = openFrom.AddHours(12);
                if (now < winEnd) winEnd = now;
                runningSet = RunningMachines(EquipRunFrom(openFrom, now), winEnd);
            }

            var missing = new List<string>();
            foreach (var t in dailyTpls)
            {
                foreach (var tg in ExpectedTargets(t))
                {
                    if (filled.Contains(t.Id + "|" + tg.Key)) continue;
                    if (skipStopped && t.Kind == "Machine" && tg.Id.HasValue && !runningSet.Contains(tg.Id.Value)) continue;
                    missing.Add(tg.Label);
                }
            }
            if (missing.Count > 0)
                throw new ApiException(409, "Còn " + missing.Count + " điểm chưa kiểm: " + string.Join(", ", missing.Take(8)) + (missing.Count > 8 ? ", …" : ""));

            try
            {
                Sql.Exec("INSERT dbo.CsShiftRun (GroupCode, WorkDate, SlotKey, CompletedBy) VALUES ('EQUIP', @d, @sk, @u)",
                         "@d", date, "@sk", slotKey, "@u", c.Session.UserName);
            }
            catch (System.Data.SqlClient.SqlException ex)
            {
                if (ex.Number == 2627 || ex.Number == 2601)
                    throw new ApiException(409, "Ca này đã được đánh dấu hoàn tất trước đó.");
                throw;
            }
            c.Audit("Hoàn tất check sheet thiết bị", date.ToString("yyyy-MM-dd") + " / " + slotKey);
            return Json.Obj("ok", true, "completedBy", c.Session.UserName, "completedAt", DateTime.Now);
        }

        // ------------------------------------------------------------------ GET /api/checksheet/equip/history
        static object EquipHistory(Ctx c)
        {
            NeedEquipInstalled();
            int machineId = c.QInt("machine") ?? 0;
            if (machineId <= 0) throw new ApiException(400, "Chưa chọn máy.");
            DateTime to = ParseDate(c.Q("to"), DateTime.Now.Date);
            DateTime from = ParseDate(c.Q("from"), new DateTime(to.Year, to.Month, 1));
            if (from > to) { var t = from; from = to; to = t; }
            if ((to - from).TotalDays > 190) from = to.AddDays(-190);

            var resDt = Sql.Query(
                "SELECT r.ItemKey, s.VerId, r.FilledAt " +
                "FROM dbo.CsResult r JOIN dbo.CsSheet s ON s.Id = r.SheetId JOIN dbo.CsTemplate t ON t.Id = s.TemplateId " +
                "WHERE t.GroupCode IN ('EQUIP','EQUIPW') AND s.TargetId = @m AND s.WorkDate BETWEEN @a AND @b AND r.Status = 'NG' " +
                "ORDER BY r.FilledAt DESC", "@m", machineId, "@a", from, "@b", to);

            var verTexts = new Dictionary<int, Dictionary<string, string>>();
            var counts = new Dictionary<string, int>();
            var lasts = new Dictionary<string, DateTime>();
            var texts = new Dictionary<string, string>();
            foreach (DataRow r in resDt.Rows)
            {
                string ik = Convert.ToString(r["ItemKey"]);
                int verId = Convert.ToInt32(r["VerId"]);
                Dictionary<string, string> vm;
                if (!verTexts.TryGetValue(verId, out vm))
                {
                    verTexts[verId] = vm = new Dictionary<string, string>();
                    foreach (var it in ParseDef(VerJson(verId)).Items) vm[it.Key] = it.Text;
                }
                string txt; if (!vm.TryGetValue(ik, out txt)) txt = ik;
                if (!texts.ContainsKey(ik)) texts[ik] = txt;
                int cnt; counts.TryGetValue(ik, out cnt); counts[ik] = cnt + 1;
                DateTime at = Convert.ToDateTime(r["FilledAt"]);
                DateTime prev; if (!lasts.TryGetValue(ik, out prev) || at > prev) lasts[ik] = at;
            }
            var items = counts.OrderByDescending(kv => kv.Value).ThenByDescending(kv => lasts[kv.Key])
                .Select(kv => (object)Json.Obj("itemKey", kv.Key, "text", texts[kv.Key], "count", kv.Value, "last", lasts[kv.Key])).ToList();

            var actions = Sql.Query(
                "SELECT TOP (100) a.Id, a.CreatedAt, a.CreatedBy, t.Name AS Tpl, a.TemplateId, a.SheetId, a.SlotKey, a.MachineId, a.TargetLabel, " +
                "a.Title, a.Detail, a.Status, a.AssignedTo, a.DueAt, a.StartedAt, a.DoneAt, a.DoneBy, a.DoneNote, a.PhotoBefore, a.PhotoAfter, " +
                "a.IssueType, a.ClosedBy, a.ClosedAt, a.RejectNote, t.GroupCode " +
                "FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId " +
                "WHERE t.GroupCode IN ('EQUIP','EQUIPW') AND a.MachineId = @m AND CAST(a.CreatedAt AS date) BETWEEN @a AND @b " +
                "ORDER BY a.CreatedAt DESC", "@m", machineId, "@a", from, "@b", to);
            EnrichActionRows(actions, c, true);

            return Json.Obj("machineId", machineId, "from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "items", items, "actions", actions);
        }

        // ------------------------------------------------------------------ bàn giao máy mẫu
        static object EquipHandoverCreate(Ctx c)
        {
            NeedEquipInstalled();
            if (c.Session.Role != Role.Admin && !IsDeptTb(c))
                throw new ApiException(403, "Chỉ bộ phận Thiết bị (TB) hoặc Quản trị được tạo bàn giao máy mẫu.");
            int machineId = c.NeedInt("machineId");
            string note = c.S("note", "").Trim();
            if (note.Length > 500) note = note.Substring(0, 500);
            string dataUrl = c.Need("photo");

            var mr = Sql.Query("SELECT Code, IsStandard FROM dbo.Machine WHERE MachineId = @m", "@m", machineId);
            if (mr.Rows.Count == 0) throw new ApiException(404, "Máy không tồn tại.");
            if (Convert.ToBoolean(mr.Rows[0]["IsStandard"])) throw new ApiException(409, "Máy này đã là máy mẫu.");
            string mCode = Convert.ToString(mr.Rows[0]["Code"]);

            int hid = Sql.Tx(tx =>
            {
                tx.AppLock("cs:ho:" + machineId, 5000, "Đang có thao tác bàn giao cho máy này – thử lại.");
                if (Convert.ToBoolean(tx.Scalar("SELECT IsStandard FROM dbo.Machine WHERE MachineId = @m", "@m", machineId)))
                    throw new ApiException(409, "Máy này đã là máy mẫu.");
                if (Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.EquipHandover WHERE MachineId = @m AND Status = 'Pending'", "@m", machineId)) > 0)
                    throw new ApiException(409, "Máy này đang có phiếu bàn giao chờ xác nhận.");

                var now = DateTime.Now;
                string who = string.IsNullOrWhiteSpace(c.Session.FullName) ? c.Session.UserName : c.Session.FullName.Trim();
                string stamp = now.ToString("dd/MM/yyyy HH:mm:ss") + " · " + who + " · Bàn giao máy mẫu · " + mCode;
                string rel = PhotoStore.Save(PhotoStore.XuLyBatThuong, dataUrl, "HO_M" + machineId, stamp, now);
                try
                {
                    return Convert.ToInt32(tx.Scalar(
                        "INSERT dbo.EquipHandover (MachineId, Note, PhotoFile, Status, CreatedBy) OUTPUT INSERTED.Id VALUES (@m, @n, @p, 'Pending', @u)",
                        "@m", machineId, "@n", (object)(note == "" ? null : note), "@p", rel, "@u", c.Session.UserName));
                }
                catch { PhotoStore.Delete(rel); throw; }
            });

            c.Audit("Bàn giao máy mẫu", mCode + " (#" + hid + ")");
            return Json.Obj("ok", true, "id", hid);
        }

        static object EquipHandoverUpdate(Ctx c)
        {
            NeedEquipInstalled();
            int id = c.RInt("id");
            string op = c.Need("op");
            var dt = Sql.Query("SELECT h.*, m.Code AS MachineCode FROM dbo.EquipHandover h JOIN dbo.Machine m ON m.MachineId = h.MachineId WHERE h.Id = @i", "@i", id);
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không có phiếu bàn giao này.");
            var hr = dt.Rows[0];
            string st = Convert.ToString(hr["Status"]);
            string createdBy = hr["CreatedBy"] as string;
            int machineId = Convert.ToInt32(hr["MachineId"]);
            string mCode = Convert.ToString(hr["MachineCode"]);

            if (op == "accept")
            {
                if (c.Session.Role < Role.Engineer) throw new ApiException(403, "Chỉ Kỹ thuật trở lên được xác nhận nhận máy mẫu.");
                if (c.Session.Role != Role.Admin && string.Equals(createdBy, c.Session.UserName, StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(403, "Người tạo bàn giao không tự xác nhận nhận máy mẫu.");
                if (st != "Pending") throw new ApiException(409, "Phiếu bàn giao không ở trạng thái chờ xác nhận.");
                Sql.Tx(tx =>
                {
                    int n = tx.Exec("UPDATE dbo.EquipHandover SET Status = 'Accepted', AcceptedBy = @u, AcceptedAt = SYSDATETIME() WHERE Id = @i AND Status = 'Pending'",
                                    "@u", c.Session.UserName, "@i", id);
                    if (n == 0) throw new ApiException(409, "Phiếu bàn giao đã được xử lý trước đó.");
                    tx.Exec("UPDATE dbo.Machine SET IsStandard = 1 WHERE MachineId = @m", "@m", machineId);
                });
                c.Audit("Xác nhận nhận máy mẫu", mCode + " (#" + id + ")");
            }
            else if (op == "cancel")
            {
                if (c.Session.Role != Role.Admin && c.Session.Role < Role.Engineer && !IsDeptTb(c) && !string.Equals(createdBy, c.Session.UserName, StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(403, "Bạn không có quyền hủy phiếu bàn giao này.");
                if (st != "Pending") throw new ApiException(409, "Phiếu bàn giao không ở trạng thái chờ xác nhận.");
                int n = Sql.Exec("UPDATE dbo.EquipHandover SET Status = 'Cancel' WHERE Id = @i AND Status = 'Pending'", "@i", id);
                if (n == 0) throw new ApiException(409, "Phiếu bàn giao đã được xử lý trước đó.");
                c.Audit("Hủy bàn giao máy mẫu", mCode + " (#" + id + ")");
            }
            else throw new ApiException(400, "Thao tác không hợp lệ.");

            return Json.Obj("ok", true);
        }

        static object EquipHandoverPhoto(Ctx c)
        {
            NeedEquipInstalled();
            int id = c.RInt("id");
            var f = Sql.Scalar("SELECT PhotoFile FROM dbo.EquipHandover WHERE Id = @i", "@i", id) as string;
            if (string.IsNullOrWhiteSpace(f)) throw new ApiException(404, "Không có ảnh.");
            byte[] bytes = PhotoStore.Read(f);
            if (bytes == null) throw new ApiException(404, "Ảnh đã được dọn.");
            int tw = c.QInt("w") ?? 0;
            if (tw >= 60 && tw <= 800) { try { bytes = Thumb(bytes, tw); } catch { } }
            return new RawResult { Data = bytes, ContentType = "image/jpeg" };
        }

        static object EquipStdToggle(Ctx c)
        {
            NeedEquipInstalled();
            if (c.Session.Role != Role.Admin) throw new ApiException(403, "Chỉ Quản trị được thay đổi cờ máy mẫu.");
            int machineId = c.RInt("machineId");
            bool on = c.S("on", "false") == "true";
            var code = Sql.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machineId) as string;
            if (code == null) throw new ApiException(404, "Máy không tồn tại.");
            Sql.Exec("UPDATE dbo.Machine SET IsStandard = @on WHERE MachineId = @m", "@on", on, "@m", machineId);
            c.Audit("Cờ máy mẫu check sheet thiết bị", code + " → " + (on ? "Bật" : "Tắt"));
            return Json.Obj("ok", true, "isStd", on);
        }
    }
}
