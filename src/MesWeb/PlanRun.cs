using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Khai báo mã hàng đang chạy trên máy (1 khuôn chạy nhiều mã hàng / nhiều màu) trong dbo.MachineItemRun.
    /// </summary>
    internal static class PlanRun
    {
        const string MoldNameSql = "CASE WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'') END";
        static readonly object _autoSyncLk = new object();
        static DateTime _lastAutoSync = DateTime.MinValue;
        static string _lastAutoShiftKey = "";

        internal static void Register(WebServer w)
        {
            w.Map("GET", "/api/runitem", Role.Viewer, Get);
            w.Map("POST", "/api/runitem", Role.Supervisor, Save);
            w.Map("DELETE", "/api/runitem/{id}", Role.Supervisor, Delete);
        }

        static string Str(DataRow dr, string col)
        {
            return dr[col] is DBNull ? "" : Convert.ToString(dr[col]).Trim();
        }

        static DateTime TruncMinute(DateTime dt)
        {
            return new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0);
        }

        static DateTime ParseTimeOrDefault(string raw, DateTime def)
        {
            string s = (raw ?? "").Trim();
            if (s == "") return TruncMinute(def);
            DateTime dt;
            if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                throw new ApiException(400, "Thời điểm không hợp lệ.");
            return TruncMinute(dt);
        }

        static DateTime ParseRequiredTime(string raw)
        {
            DateTime dt;
            if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                throw new ApiException(400, "Thời điểm không hợp lệ.");
            return TruncMinute(dt);
        }

        static Dictionary<string, object> MachineRowToObj(DataRow dr)
        {
            return Json.Obj(
                "MachineId", Convert.ToInt32(dr["MachineId"]),
                "Machine", Str(dr, "Machine"),
                "MoldId", Convert.ToInt32(dr["MoldId"]),
                "MoldName", Str(dr, "MoldName"),
                "MountedAt", (DateTime)dr["MountedAt"]
            );
        }

        static Dictionary<string, object> RunRowToObj(DataRow dr)
        {
            return Json.Obj(
                "Id", Convert.ToInt32(dr["Id"]),
                "ItemCode", Str(dr, "ItemCode"),
                "StartTime", (DateTime)dr["StartTime"],
                "CreatedBy", Str(dr, "CreatedBy")
            );
        }

        static object Get(Ctx c)
        {
            DateTime t = ParseTimeOrDefault(c.Q("t"), DateTime.Now);
            string midStr = (c.Q("machineId") ?? "").Trim();

            if (midStr == "")
            {
                string itemCode = (c.Q("itemCode") ?? "").Trim();
                if (itemCode == "") throw new ApiException(400, "Thiếu thông tin: mã hàng.");
                if (itemCode.Length > 60) throw new ApiException(400, "Mã hàng quá dài (tối đa 60 ký tự).");

                var dt = Sql.Query(
                    "SELECT m.MachineId, m.Code AS Machine, cur.MoldId, " +
                    MoldNameSql + " AS MoldName, cur.StartTime AS MountedAt " +
                    "FROM dbo.Machine m " +
                    "CROSS APPLY ( " +
                    "    SELECT TOP 1 mc.MoldId, mc.StartTime " +
                    "    FROM dbo.MoldChange mc " +
                    "    WHERE mc.MachineId = m.MachineId AND mc.StartTime <= @t " +
                    "    ORDER BY mc.StartTime DESC, mc.Id DESC " +
                    ") cur " +
                    "INNER JOIN dbo.Mold md ON md.MoldId = cur.MoldId " +
                    "WHERE cur.MoldId IS NOT NULL " +
                    "  AND EXISTS (SELECT 1 FROM dbo.PlanItemMold pim WHERE pim.MoldId = cur.MoldId AND pim.ItemCode = @c) " +
                    "ORDER BY m.Code",
                    "@t", t, "@c", itemCode);

                var machines = new List<Dictionary<string, object>>(dt.Rows.Count);
                foreach (DataRow dr in dt.Rows)
                    machines.Add(MachineRowToObj(dr));

                return Json.Obj("machines", machines);
            }

            int machineId;
            if (!int.TryParse(midStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out machineId) || machineId <= 0)
                throw new ApiException(400, "Mã máy không hợp lệ.");

            var mDt = Sql.Query(
                "SELECT m.MachineId, m.Code AS Machine, cur.MoldId, " +
                MoldNameSql + " AS MoldName, cur.StartTime AS MountedAt " +
                "FROM dbo.Machine m " +
                "CROSS APPLY ( " +
                "    SELECT TOP 1 mc.MoldId, mc.StartTime " +
                "    FROM dbo.MoldChange mc " +
                "    WHERE mc.MachineId = m.MachineId AND mc.StartTime <= @t " +
                "    ORDER BY mc.StartTime DESC, mc.Id DESC " +
                ") cur " +
                "INNER JOIN dbo.Mold md ON md.MoldId = cur.MoldId " +
                "WHERE m.MachineId = @m AND cur.MoldId IS NOT NULL",
                "@m", machineId, "@t", t);

            var machineList = new List<Dictionary<string, object>>(mDt.Rows.Count);
            var items = new List<Dictionary<string, object>>();
            Dictionary<string, object> current = null;
            var history = new List<Dictionary<string, object>>();

            if (mDt.Rows.Count > 0)
            {
                DataRow mr = mDt.Rows[0];
                machineList.Add(MachineRowToObj(mr));

                int moldId = Convert.ToInt32(mr["MoldId"]);
                DateTime mountedAt = (DateTime)mr["MountedAt"];

                DateTime shiftDate;
                int shiftId;
                WorkCalendar.ShiftOf(t, out shiftDate, out shiftId);

                var itemsDt = Sql.Query(
                    "SELECT DISTINCT pim.ItemCode, " +
                    "       ISNULL(psLatest.Model, N'') AS Model, " +
                    "       ISNULL(psLatest.Item, N'') AS Item, " +
                    "       ISNULL(psLatest.Color, N'') AS Color, " +
                    "       CASE WHEN EXISTS ( " +
                    "           SELECT 1 FROM dbo.PlanShift ps " +
                    "           WHERE ps.ItemCode = pim.ItemCode AND ps.ShiftDate = @sd AND ps.ShiftId = @sid AND ISNULL(ps.PlanQty, 0) > 0 " +
                    "       ) THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS Planned " +
                    "FROM dbo.PlanItemMold pim " +
                    "OUTER APPLY ( " +
                    "    SELECT TOP 1 ps.Model, ps.Item, ps.Color " +
                    "    FROM dbo.PlanShift ps " +
                    "    WHERE ps.ItemCode = pim.ItemCode " +
                    "    ORDER BY ps.ShiftDate DESC, ps.ShiftId DESC " +
                    ") psLatest " +
                    "WHERE pim.MoldId = @moldId",
                    "@moldId", moldId, "@sd", shiftDate, "@sid", shiftId);

                foreach (DataRow dr in itemsDt.Rows)
                {
                    items.Add(Json.Obj(
                        "ItemCode", Str(dr, "ItemCode"),
                        "Model", Str(dr, "Model"),
                        "Item", Str(dr, "Item"),
                        "Color", Str(dr, "Color"),
                        "Planned", Convert.ToBoolean(dr["Planned"])
                    ));
                }
                items.Sort((a, b) =>
                {
                    bool pa = (bool)a["Planned"];
                    bool pb = (bool)b["Planned"];
                    int cmp = pb.CompareTo(pa);
                    return cmp != 0 ? cmp : string.Compare((string)a["ItemCode"], (string)b["ItemCode"], StringComparison.OrdinalIgnoreCase);
                });

                var curDt = Sql.Query(
                    "SELECT TOP 1 Id, ItemCode, StartTime, CreatedBy " +
                    "FROM dbo.MachineItemRun " +
                    "WHERE MachineId = @m AND StartTime >= @mountedAt AND StartTime <= @t " +
                    "ORDER BY StartTime DESC, Id DESC",
                    "@m", machineId, "@mountedAt", mountedAt, "@t", t);
                if (curDt.Rows.Count > 0)
                    current = RunRowToObj(curDt.Rows[0]);

                var histDt = Sql.Query(
                    "SELECT TOP 50 Id, ItemCode, StartTime, CreatedBy " +
                    "FROM dbo.MachineItemRun " +
                    "WHERE MachineId = @m AND StartTime >= @mountedAt " +
                    "ORDER BY StartTime DESC, Id DESC",
                    "@m", machineId, "@mountedAt", mountedAt);
                foreach (DataRow dr in histDt.Rows)
                    history.Add(RunRowToObj(dr));
            }

            return Json.Obj(
                "machines", machineList,
                "items", items,
                "current", current,
                "history", history
            );
        }

        static object Save(Ctx c)
        {
            int machineId;
            if (!int.TryParse(c.Need("machineId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out machineId) || machineId <= 0)
                throw new ApiException(400, "Mã máy không hợp lệ.");

            string itemCode = c.Need("itemCode").Trim();
            if (itemCode.Length > 60)
                throw new ApiException(400, "Mã hàng quá dài (tối đa 60 ký tự).");

            DateTime startTime = ParseRequiredTime(c.Need("startTime"));
            if (startTime > DateTime.Now.AddMinutes(5))
                throw new ApiException(409, "Thời điểm ở tương lai.");

            var mDt = Sql.Query(
                "SELECT m.Code AS Machine, cur.MoldId, " +
                MoldNameSql + " AS MoldName, cur.StartTime AS MountedAt " +
                "FROM dbo.Machine m " +
                "OUTER APPLY ( " +
                "    SELECT TOP 1 mc.MoldId, mc.StartTime " +
                "    FROM dbo.MoldChange mc " +
                "    WHERE mc.MachineId = m.MachineId AND mc.StartTime <= @t " +
                "    ORDER BY mc.StartTime DESC, mc.Id DESC " +
                ") cur " +
                "LEFT JOIN dbo.Mold md ON md.MoldId = cur.MoldId " +
                "WHERE m.MachineId = @m",
                "@m", machineId, "@t", startTime);

            if (mDt.Rows.Count == 0)
                throw new ApiException(404, "Không tìm thấy máy.");

            DataRow mr = mDt.Rows[0];
            string machineCode = Str(mr, "Machine");
            if (mr["MoldId"] is DBNull)
                throw new ApiException(409, string.Format("Máy {0} không lắp khuôn lúc {1:dd/MM HH:mm}.", machineCode, startTime));

            int moldId = Convert.ToInt32(mr["MoldId"]);
            string moldName = Str(mr, "MoldName");
            DateTime mountedAt = (DateTime)mr["MountedAt"];

            object matchCnt = Sql.Scalar(
                "SELECT COUNT(*) FROM dbo.PlanItemMold WHERE MoldId = @moldId AND ItemCode = @c",
                "@moldId", moldId, "@c", itemCode);
            if (Convert.ToInt32(matchCnt) == 0)
                throw new ApiException(409, string.Format("Mã {0} không ghép với khuôn {1} (tab Ghép khuôn).", itemCode, moldName));

            string user = c.Session == null ? null : c.Session.UserName;
            bool same = false;
            int id = Sql.Tx(tx =>
            {
                tx.AppLock("runitem:" + machineId, 10000, "Đang có người khác khai báo mã chạy cho máy này – thử lại sau vài giây.");
                var curDt = tx.Query(
                    "SELECT TOP 1 Id, ItemCode " +
                    "FROM dbo.MachineItemRun " +
                    "WHERE MachineId = @m AND StartTime >= @mountedAt AND StartTime <= @t " +
                    "ORDER BY StartTime DESC, Id DESC",
                    "@m", machineId, "@mountedAt", mountedAt, "@t", startTime);
                if (curDt.Rows.Count > 0 && string.Equals(Str(curDt.Rows[0], "ItemCode"), itemCode, StringComparison.OrdinalIgnoreCase))
                {
                    same = true;
                    return Convert.ToInt32(curDt.Rows[0]["Id"]);
                }
                object existingObj = tx.Scalar(
                    "SELECT TOP 1 Id FROM dbo.MachineItemRun WHERE MachineId = @m AND StartTime = @t",
                    "@m", machineId, "@t", startTime);
                if (existingObj != null && !(existingObj is DBNull))
                {
                    int eid = Convert.ToInt32(existingObj);
                    tx.Exec(
                        "UPDATE dbo.MachineItemRun SET ItemCode = @c, CreatedBy = @u WHERE Id = @id",
                        "@c", itemCode, "@u", (object)user ?? DBNull.Value, "@id", eid);
                    return eid;
                }
                return Convert.ToInt32(tx.Scalar(
                    "INSERT INTO dbo.MachineItemRun (MachineId, ItemCode, StartTime, CreatedBy) " +
                    "OUTPUT INSERTED.Id VALUES (@m, @c, @t, @u)",
                    "@m", machineId, "@c", itemCode, "@t", startTime, "@u", (object)user ?? DBNull.Value));
            });
            if (same) return Json.Obj("ok", true, "id", id, "same", true);

            c.Audit("Mã đang chạy", string.Format("máy {0} → mã {1} từ {2:dd/MM HH:mm}", machineCode, itemCode, startTime));
            return Json.Obj("ok", true, "id", id);
        }

        static object Delete(Ctx c)
        {
            string rawId;
            int id;
            if (!c.Route.TryGetValue("id", out rawId) || !int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
                throw new ApiException(400, "Mã khai báo không hợp lệ.");

            var dt = Sql.Query(
                "SELECT r.Id, r.ItemCode, r.StartTime, m.Code AS Machine " +
                "FROM dbo.MachineItemRun r " +
                "LEFT JOIN dbo.Machine m ON m.MachineId = r.MachineId " +
                "WHERE r.Id = @id",
                "@id", id);
            if (dt.Rows.Count == 0)
                throw new ApiException(404, "Không tìm thấy khai báo mã đang chạy.");

            DataRow dr = dt.Rows[0];
            Sql.Exec("DELETE FROM dbo.MachineItemRun WHERE Id = @id", "@id", id);

            c.Audit("Xóa mã đang chạy", string.Format("máy {0} – mã {1} từ {2:dd/MM HH:mm}", Str(dr, "Machine"), Str(dr, "ItemCode"), (DateTime)dr["StartTime"]));
            return Json.Obj("ok", true);
        }

        /// <summary>
        /// Tự động gán mã hàng đang chạy (dbo.MachineItemRun) cho các máy đang lắp khuôn có duy nhất 1 mã hàng
        /// phát sinh KHSX (PlanQty > 0) trong ca hiện tại. Tuyệt đối KHÔNG ghi đè khai báo bằng tay trong ca.
        /// </summary>
        internal static int AutoSyncShiftItems(bool force = false)
        {
            DateTime now = DateTime.Now;
            DateTime shiftDate;
            int shiftId;
            DateTime shiftStart = WorkCalendar.ShiftOf(now, out shiftDate, out shiftId);
            string shiftKey = shiftDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ":" + shiftId;

            lock (_autoSyncLk)
            {
                if (!force && shiftKey == _lastAutoShiftKey && (now - _lastAutoSync).TotalMinutes < 5)
                    return 0;
                _lastAutoSync = now;
                _lastAutoShiftKey = shiftKey;
            }

            try
            {
                var dt = Sql.Query(
                    "SELECT m.MachineId, m.Code AS Machine, cur.MoldId, cur.StartTime AS MountedAt, pim.ItemCode " +
                    "FROM dbo.Machine m " +
                    "CROSS APPLY ( " +
                    "    SELECT TOP 1 mc.MoldId, mc.StartTime " +
                    "    FROM dbo.MoldChange mc " +
                    "    WHERE mc.MachineId = m.MachineId AND mc.StartTime <= @now " +
                    "    ORDER BY mc.StartTime DESC, mc.Id DESC " +
                    ") cur " +
                    "INNER JOIN dbo.PlanItemMold pim ON pim.MoldId = cur.MoldId " +
                    "INNER JOIN dbo.PlanShift ps ON ps.ItemCode = pim.ItemCode " +
                    "    AND ps.ShiftDate = @sd AND ps.ShiftId = @sid AND ISNULL(ps.PlanQty, 0) > 0 " +
                    "WHERE cur.MoldId IS NOT NULL " +
                    "GROUP BY m.MachineId, m.Code, cur.MoldId, cur.StartTime, pim.ItemCode",
                    "@now", now, "@sd", shiftDate, "@sid", shiftId);

                if (dt.Rows.Count == 0) return 0;

                var byMachine = new Dictionary<int, List<DataRow>>();
                foreach (DataRow dr in dt.Rows)
                {
                    int mid = Convert.ToInt32(dr["MachineId"]);
                    List<DataRow> list;
                    if (!byMachine.TryGetValue(mid, out list))
                    {
                        list = new List<DataRow>();
                        byMachine[mid] = list;
                    }
                    list.Add(dr);
                }

                int assigned = 0;
                var syncedNames = new List<string>();
                foreach (var kv in byMachine)
                {
                    if (kv.Value.Count != 1) continue;   // >= 2 mã cùng có KHSX trên 1 khuôn trong ca -> để chia theo KH hoặc chọn tay
                    DataRow dr = kv.Value[0];
                    int machineId = kv.Key;
                    string machineCode = Str(dr, "Machine");
                    string itemCode = Str(dr, "ItemCode");
                    if (itemCode == "") continue;

                    DateTime mountedAt = (DateTime)dr["MountedAt"];
                    DateTime effectiveStart = mountedAt > shiftStart ? mountedAt : shiftStart;
                    DateTime runStart = new DateTime(effectiveStart.Year, effectiveStart.Month, effectiveStart.Day, effectiveStart.Hour, effectiveStart.Minute, effectiveStart.Second);
                    if (runStart > now) runStart = TruncMinute(now);

                    bool changed = Sql.Tx(tx =>
                    {
                        tx.AppLock("runitem:" + machineId, 5000, "Máy đang có thao tác khai báo mã chạy.");
                        // Nếu người dùng đã khai báo bằng tay trong ca hiện tại (sau khi lắp khuôn) -> giữ nguyên tuyệt đối
                        object manualCnt = tx.Scalar(
                            "SELECT COUNT(*) FROM dbo.MachineItemRun " +
                            "WHERE MachineId = @m AND StartTime >= @eff AND StartTime <= @now " +
                            "  AND ISNULL(CreatedBy, N'') NOT LIKE N'Tự động%'",
                            "@m", machineId, "@eff", effectiveStart, "@now", now);
                        if (Convert.ToInt32(manualCnt) > 0) return false;

                        var curDt = tx.Query(
                            "SELECT TOP 1 Id, ItemCode " +
                            "FROM dbo.MachineItemRun " +
                            "WHERE MachineId = @m AND StartTime >= @mountedAt AND StartTime <= @now " +
                            "ORDER BY StartTime DESC, Id DESC",
                            "@m", machineId, "@mountedAt", mountedAt, "@now", now);
                        if (curDt.Rows.Count > 0 && string.Equals(Str(curDt.Rows[0], "ItemCode"), itemCode, StringComparison.OrdinalIgnoreCase))
                            return false;

                        var exDt = tx.Query(
                            "SELECT TOP 1 Id, CreatedBy FROM dbo.MachineItemRun WHERE MachineId = @m AND StartTime = @t",
                            "@m", machineId, "@t", runStart);
                        if (exDt.Rows.Count > 0)
                        {
                            string cb = Str(exDt.Rows[0], "CreatedBy");
                            if (!cb.StartsWith("Tự động", StringComparison.OrdinalIgnoreCase))
                                return false;
                            tx.Exec(
                                "UPDATE dbo.MachineItemRun SET ItemCode = @c, CreatedBy = N'Tự động: KHSX' WHERE Id = @id",
                                "@c", itemCode, "@id", Convert.ToInt32(exDt.Rows[0]["Id"]));
                            return true;
                        }

                        tx.Exec(
                            "INSERT INTO dbo.MachineItemRun (MachineId, ItemCode, StartTime, CreatedBy) " +
                            "VALUES (@m, @c, @t, N'Tự động: KHSX')",
                            "@m", machineId, "@c", itemCode, "@t", runStart);
                        return true;
                    });

                    if (changed)
                    {
                        assigned++;
                        syncedNames.Add(machineCode + "→" + itemCode);
                    }
                }

                if (assigned > 0)
                    Program.Log("KHSX: tự động ghép mã chạy cho " + assigned + " máy (" + string.Join(", ", syncedNames) + ")");
                return assigned;
            }
            catch (Exception ex)
            {
                Program.Log("KHSX: tự động ghép mã chạy theo KHSX lỗi – " + ex.Message);
                return 0;
            }
        }
    }
}
