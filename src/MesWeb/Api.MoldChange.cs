using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>API đổi khuôn (MoldChange / SMED).</summary>
    internal static partial class Api
    {
        // ================================================================== lắp / tháo khuôn
        /// <summary>Tên khuôn để hiển thị: "Model / Item #Số" (hoặc mã khuôn nếu chưa khai Model/Item). Bí danh bảng khuôn = md.</summary>
        internal const string MoldNameSqlPublic = MoldNameSql;
        const string MoldNameSql ="CASE WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'') END";
        static readonly DateTime FarFuture = new DateTime(9999, 12, 31);
        static string Dt(object v) { return v == null || v is DBNull ? "nay" : ((DateTime)v).ToString("dd/MM/yyyy HH:mm"); }

        static bool? _smedInst; static DateTime _smedChk;
        /// <summary>Đã cài 83_SmedKiemSoat.sql (dbo.MoldChange có cột ChangeType)?</summary>
        internal static bool SmedInstalled()
        {
            if (_smedInst == true || (_smedInst.HasValue && (DateTime.Now - _smedChk).TotalSeconds < 60)) return _smedInst.Value;
            try { _smedInst = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldChange', N'ChangeType')") is short; } catch { _smedInst = false; }
            _smedChk = DateTime.Now; return _smedInst.Value;
        }

        static object MoldChangeTechs(Ctx c)
        {
            return Sql.Query("SELECT UserName, ISNULL(NULLIF(FullName, N''), UserName) AS FullName, Role FROM dbo.AppUser WHERE Active = 1 AND Role IN ('Supervisor', 'Engineer', 'Admin') ORDER BY ISNULL(NULLIF(FullName, N''), UserName), UserName");
        }

        static object MoldChanges(Ctx c)
        {
            // ô Khuôn: tìm theo mọi thông tin khuôn + máy + ghi chú, nhiều từ, không dấu (19/11/2026)
            var a = new List<object> { "@m", (object)c.QInt("machine"), "@f", c.QDate("from", new DateTime(2000, 1, 1)), "@t", c.QDate("to", FarFuture) };
            bool sm = SmedInstalled();
            string w = sm
                ? Sql.Words(c.Q("q", ""), a, "md.Code", "md.Model", "md.Item", "N'#' + md.MoldNo", "md.ProductName", "md.AssetCode", "m.Code", "i.Note", "i.CreatedBy", "mc.Technician", "tu.FullName")
                : Sql.Words(c.Q("q", ""), a, "md.Code", "md.Model", "md.Item", "N'#' + md.MoldNo", "md.ProductName", "md.AssetCode", "m.Code", "i.Note", "i.CreatedBy");
            if (!sm)
                return Sql.Query(
                    "SELECT TOP (5000) i.Id, m.Code AS Machine, CASE WHEN i.MoldId IS NULL THEN N'Tháo khuôn' ELSE N'Lắp khuôn' END AS Action, " +
                    "md.Model, md.Item, md.MoldNo, md.Code AS Mold, md.ProductName, md.AssetCode, md.Cavity, md.StdCycleSec, i.StartTime, i.EndTime, " +
                    "CAST(DATEDIFF(minute, i.StartTime, ISNULL(i.EndTime, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS Hours, i.Note, i.CreatedBy " +
                    "FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                    "WHERE (@m IS NULL OR i.MachineId = @m) AND ISNULL(i.EndTime, '99991231') >= @f AND i.StartTime < @t" + w + " " +
                    "ORDER BY i.StartTime DESC, i.Id DESC", a.ToArray());
            return Sql.Query(
                "SELECT TOP (5000) i.Id, m.Code AS Machine, CASE WHEN i.MoldId IS NULL THEN N'Tháo khuôn' ELSE N'Lắp khuôn' END AS Action, " +
                "md.Model, md.Item, md.MoldNo, md.Code AS Mold, md.ProductName, md.AssetCode, md.Cavity, md.StdCycleSec, i.StartTime, i.EndTime, " +
                "CAST(DATEDIFF(minute, i.StartTime, ISNULL(i.EndTime, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS Hours, i.Note, i.CreatedBy, " +
                "mc.ChangeType, mc.Technician, ISNULL(NULLIF(tu.FullName, N''), ISNULL(mc.Technician, i.CreatedBy)) AS TechnicianName, mc.BackdateReason, mc.AutoReasonApplied " +
                "FROM dbo.vw_MoldInterval i JOIN dbo.MoldChange mc ON mc.Id = i.Id JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                "LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId LEFT JOIN dbo.AppUser tu ON tu.UserName = ISNULL(mc.Technician, i.CreatedBy) " +
                "WHERE (@m IS NULL OR i.MachineId = @m) AND ISNULL(i.EndTime, '99991231') >= @f AND i.StartTime < @t" + w + " " +
                "ORDER BY i.StartTime DESC, i.Id DESC", a.ToArray());
        }

        /// <summary>
        /// Khuôn @mold có đang lắp trên máy KHÁC trong khoảng [from, to) không – 1 khuôn không thể lắp trên 2 máy cùng lúc.
        /// </summary>
        static void CheckMoldFree(SqlTx tx, int mold, int machine, DateTime from, DateTime? to, string moldName, string machineCode, string prefix)
        {
            var r = tx.Query(
                "SELECT TOP (1) m.Code, i.StartTime, i.EndTime FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                "WHERE i.MoldId = @k AND i.MachineId <> @m AND i.StartTime < @to AND ISNULL(i.EndTime, '99991231') > @f ORDER BY i.StartTime",
                "@k", mold, "@m", machine, "@f", from, "@to", to ?? FarFuture);
            if (r.Rows.Count == 0) return;
            var x = r.Rows[0];
            string other = Convert.ToString(x[0]);
            throw new ApiException(409, prefix + "Khuôn " + moldName + (x[2] is DBNull
                ? " đang lắp trên máy " + other + " (từ " + Dt(x[1]) + "). Ghi \"Tháo khuôn\" trên máy " + other + " trước rồi mới lắp sang máy " + machineCode + "."
                : " đã lắp trên máy " + other + " từ " + Dt(x[1]) + " đến " + Dt(x[2]) + " – trùng thời gian. Một khuôn không thể lắp trên 2 máy cùng lúc."));
        }

        /// <summary>Kiểm tra 1 lần lắp (mold có giá trị) hoặc tháo khuôn (mold = null) trên máy tại thời điểm t.</summary>
        static void CheckMoldChange(SqlTx tx, int machine, int? mold, DateTime t, out string machineCode, out string moldName)
        {
            moldName = null;
            if (t > DateTime.Now.AddMinutes(10)) throw new ApiException(400, "Thời điểm thay khuôn không được ở tương lai.");
            object mc = tx.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machine);
            if (mc == null || mc is DBNull) throw new ApiException(400, "Máy không tồn tại.");
            machineCode = Convert.ToString(mc);
            if (mold.HasValue)
            {
                var k = tx.Query("SELECT " + MoldNameSql + ", md.Active FROM dbo.Mold md WHERE md.MoldId = @k", "@k", mold.Value);
                if (k.Rows.Count == 0) throw new ApiException(400, "Khuôn không tồn tại.");
                moldName = Convert.ToString(k.Rows[0][0]);
                if (!Convert.ToBoolean(k.Rows[0][1])) throw new ApiException(400, "Khuôn " + moldName + " đang ở trạng thái ngừng sử dụng (Danh mục → Khuôn).");
            }
            if (Convert.ToInt32(tx.Scalar("SELECT COUNT(*) FROM dbo.MoldChange WHERE MachineId = @m AND StartTime = @t", "@m", machine, "@t", t)) > 0)
                throw new ApiException(409, "Máy " + machineCode + " đã có 1 lần lắp/tháo khuôn đúng lúc " + Dt(t) + ". Nhập sai thì xóa dòng đó trước.");

            var prev = tx.Query("SELECT TOP (1) i.MoldId, i.StartTime, " + MoldNameSql + " FROM dbo.MoldChange i LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                                 "WHERE i.MachineId = @m AND i.StartTime < @t ORDER BY i.StartTime DESC, i.Id DESC", "@m", machine, "@t", t);
            var next = tx.Query("SELECT TOP (1) i.MoldId, i.StartTime FROM dbo.MoldChange i WHERE i.MachineId = @m AND i.StartTime > @t ORDER BY i.StartTime, i.Id",
                                 "@m", machine, "@t", t);
            object prevMold = prev.Rows.Count > 0 ? prev.Rows[0][0] : DBNull.Value;
            DateTime? nextStart = next.Rows.Count > 0 ? (DateTime?)next.Rows[0][1] : null;

            if (!mold.HasValue)
            {
                if (prevMold is DBNull)
                    throw new ApiException(409, "Lúc " + Dt(t) + " máy " + machineCode + " không lắp khuôn nào – không có gì để tháo.");
            }
            else if (!(prevMold is DBNull) && Convert.ToInt32(prevMold) == mold.Value)
                throw new ApiException(409, "Khuôn " + moldName + " đã đang lắp trên máy " + machineCode + " từ " + Dt(prev.Rows[0][1]) + ".");

            if (next.Rows.Count > 0)
            {
                object nm = next.Rows[0][0];
                if (!mold.HasValue && nm is DBNull)
                    throw new ApiException(409, "Lần ghi kế tiếp trên máy " + machineCode + " (" + Dt(nm == null ? null : next.Rows[0][1]) + ") cũng là tháo khuôn – không thể tháo 2 lần liên tiếp.");
                if (mold.HasValue && !(nm is DBNull) && Convert.ToInt32(nm) == mold.Value)
                    throw new ApiException(409, "Lần ghi kế tiếp trên máy " + machineCode + " (" + Dt(next.Rows[0][1]) + ") cũng là lắp khuôn " + moldName + " – xóa dòng đó trước nếu cần nhập lại.");
            }
            if (mold.HasValue) CheckMoldFree(tx, mold.Value, machine, t, nextStart, moldName, machineCode, "");
        }

        const string MoldBusyMsg = "Khuôn / máy này đang được người khác ghi lắp / tháo – thử lại sau vài giây.";

        static object AddMoldChange(Ctx c)
        {
            DateTime t;
            if (!DateTime.TryParse(c.Need("startTime"), CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) throw new ApiException(400, "Thời điểm không hợp lệ.");
            t = t.AddSeconds(-t.Second);
            int machine;
            if (!int.TryParse(c.Need("machineId"), out machine)) throw new ApiException(400, "Mã máy không hợp lệ.");
            bool unmount = c.S("action", "mount") == "unmount";
            int? mold = null;
            if (!unmount)
            {
                int mk;
                if (!int.TryParse(c.Need("moldId"), out mk)) throw new ApiException(400, "Mã khuôn không hợp lệ.");
                mold = mk;
            }
            bool sm = SmedInstalled();
            string changeType = (c.S("changeType", "PLANNED") ?? "PLANNED").Trim().ToUpperInvariant();
            if (changeType != "UNPLANNED") changeType = "PLANNED";
            string tech = (c.S("technician", "") ?? "").Trim();
            if (tech == "") tech = c.Session.UserName;
            if (tech.Length > 50) tech = tech.Substring(0, 50);
            string backReason = (c.S("backdateReason", "") ?? "").Trim();
            if (backReason.Length > 200) backReason = backReason.Substring(0, 200);
            bool force = c.S("force", "false") == "true";

            // Chốt chặn 1: ghi lùi giờ vượt ngưỡng smedMaxBackdateMin
            int maxBack = SysSettings.Int("smedMaxBackdateMin");
            double backMin = (DateTime.Now - t).TotalMinutes;
            if (maxBack > 0 && backMin > maxBack)
            {
                if (SysSettings.Bool("smedBlockBackdateSupervisor") && c.Session.Role < Role.Engineer)
                    throw new ApiException(403, "Chỉ Kỹ sư / Quản trị mới được ghi thay khuôn lùi quá " + maxBack + " phút.");
                if (backReason.Length < 5)
                    throw new ApiException(400, "Thời điểm lùi quá " + maxBack + " phút – cần nhập lý do ghi lùi (từ 5 ký tự).");
            }
            // Chốt chặn 2: máy vừa có shot trong smedRunningGuardSec gần nhất (khi ghi theo giờ hiện tại ±5 phút)
            int guardSec = SysSettings.Int("smedRunningGuardSec");
            if (guardSec > 0 && Math.Abs(backMin) <= 5)
            {
                object lastShot = Sql.Scalar("SELECT TOP (1) Ts FROM dbo.Shot WHERE MachineId = @m AND Ts >= DATEADD(second, -@g, SYSDATETIME()) ORDER BY Ts DESC",
                                             "@m", machine, "@g", guardSec);
                if (lastShot is DateTime)
                {
                    int ago = Math.Max(0, (int)Math.Round((DateTime.Now - (DateTime)lastShot).TotalSeconds));
                    if (SysSettings.Bool("smedBlockWhenRunning"))
                        throw new ApiException(400, "Máy đang chạy (vừa có shot cách đây " + ago + " giây) – dừng máy trước khi ghi thay khuôn.");
                    if (!force)
                        throw new ApiException(409, "RUNNING_GUARD:Máy vừa có shot cách đây " + ago + " giây (có thể vẫn đang chạy). Xác nhận nếu chắc chắn đã dừng thay khuôn.");
                }
            }

            string machineCode, moldName;
            CheckMoldChange(SqlTx.None, machine, mold, t, out machineCode, out moldName);       // kiểm nhanh để báo lỗi sớm (trước khi lưu ảnh); kiểm lại dưới khóa bên dưới
            var plan = MoldShotApi.PlanChange(c, machine, mold, t);          // số đếm + ảnh bộ đếm khuôn (kiểm tra trước khi ghi)
            int id;
            string user = c.Session.UserName, note = c.S("note", "");
            try
            {
                // 03/12/2026 (D3.1/D3.2): khóa theo máy + theo khuôn, kiểm khuôn rảnh + ghi MoldChange + MoldCounter trong 1 giao dịch (lỗi → tự ROLLBACK, không còn xóa bù thủ công)
                id = Sql.Tx(tx =>
                {
                    tx.AppLock("mold:machine:" + machine, 10000, MoldBusyMsg);
                    if (mold.HasValue) tx.AppLock("mold:" + mold.Value, 10000, MoldBusyMsg);
                    string mc, mn;
                    CheckMoldChange(tx, machine, mold, t, out mc, out mn);
                    int nid = sm
                        ? Convert.ToInt32(tx.Scalar(
                            "INSERT dbo.MoldChange (MachineId, MoldId, StartTime, Note, CreatedBy, ChangeType, Technician, BackdateReason) " +
                            "VALUES (@m, @k, @t, @n, @u, @ct, @tech, @br); SELECT CAST(SCOPE_IDENTITY() AS int);",
                            "@m", machine, "@k", (object)mold, "@t", t, "@n", note, "@u", user,
                            "@ct", changeType, "@tech", tech, "@br", backReason == "" ? (object)DBNull.Value : backReason))
                        : Convert.ToInt32(tx.Scalar(
                            "INSERT dbo.MoldChange (MachineId, MoldId, StartTime, Note, CreatedBy) VALUES (@m, @k, @t, @n, @u); SELECT CAST(SCOPE_IDENTITY() AS int);",
                            "@m", machine, "@k", (object)mold, "@t", t, "@n", note, "@u", user));
                    MoldShotApi.Commit(tx, plan, nid, user);
                    return nid;
                });
            }
            catch { MoldShotApi.Discard(plan); throw; }
            // Tự động gán lý do dừng KHUONKH / KHUON theo 6 quy tắc chặt chẽ (chỉ khi Lắp khuôn)
            string autoReasonMsg = null;
            bool autoApplied = false;
            if (!unmount && SysSettings.Bool("smedAutoAssignReason"))
                autoApplied = AutoAssignMoldChangeReason(id, machine, t, changeType, moldName, user, sm, out autoReasonMsg);
            if (!unmount)
            {
                try { PlanRun.AutoSyncShiftItems(true); } catch (Exception ex) { Program.Log("Thay khuôn: tự ghép mã chạy lỗi – " + ex.Message); }
            }
            string counts = "";
            foreach (var p in plan.Items)
                counts += " · " + (p.Kind == "Mount" ? "đếm lắp " : "đếm tháo ") + (p.Value.HasValue ? p.Value.Value.ToString("N0", Vi) : "–") + (p.Status == "Pending" ? " (lệch " + p.Deviation + ")" : "");
            c.Audit(unmount ? "Tháo khuôn" : "Thay khuôn", "máy " + machineCode + (unmount ? " tháo khuôn" : " ← khuôn " + moldName + " [" + (changeType == "UNPLANNED" ? "Đột xuất" : "Theo KH") + "]") +
                    (tech != user ? " · KTV " + tech : "") + " từ " + Dt(t) + counts + (backReason != "" ? " · lùi giờ: " + backReason : ""));
            AnalysisApi.RecalcAfterMoldChange(machine, t);        // 03/12/2026 (D3.3): lùi giờ / đổi khuôn → xếp tính lại OEE + Shot theo giờ (nền)
            int pend = plan.Items.FindAll(p => p.Status == "Pending").Count;
            return Json.Obj("ok", true, "id", id, "pending", pend, "autoReason", autoApplied, "autoReasonMsg", autoReasonMsg);
        }

        /// <summary>
        /// Tự động gán lý do dừng KHUONKH (Theo KH) hoặc KHUON (Đột xuất) cho đoạn dừng khớp lần Lắp khuôn:
        /// - Chỉ chọn lần dừng gần nhất đang mở tại t hoặc kết thúc trong [t - smedAutoReasonMaxBackMin, t + 15p].
        /// - TUYỆT ĐỐI KHÔNG ghi đè lý do đã có (chỉ cập nhật ReasonCode IS NULL hoặc DUNGNGAN do hệ thống tự động gán).
        /// - Khóa an toàn: nếu tổng thời lượng chưa gán > smedAutoReasonMaxDurMin (4 giờ) thì bỏ qua (tránh nuốt dừng chờ KHONGKH).
        /// - Đánh dấu [MC#id] trong Note + UpdatedBy '(tự gán thay khuôn)' để hoàn tác chính xác nếu xóa MoldChange.
        /// </summary>
        static bool AutoAssignMoldChangeReason(int changeId, int machine, DateTime t, string changeType, string moldName, string user, bool smInstalled, out string msg)
        {
            msg = null;
            try
            {
                string reason = changeType == "UNPLANNED" ? "KHUON" : "KHUONKH";
                if (Sql.Scalar("SELECT 1 FROM dbo.StopReason WHERE Code = @r", "@r", reason) == null) return false;
                int minM, runSec; DtCfg(out minM, out runSec);
                int incOff = DtIncludeOffline() ? 1 : 0;
                int maxBack = Math.Max(10, SysSettings.Int("smedAutoReasonMaxBackMin"));
                int maxDurSec = Math.Max(1800, SysSettings.Int("smedAutoReasonMaxDurMin") * 60);
                DateTime winFrom = t.AddMinutes(-(maxBack + Math.Max(240, maxDurSec / 60)));
                DateTime winTo = t.AddMinutes(15);

                // Tìm lần dừng gần nhất chứa t hoặc kết thúc trong [t - maxBack, t + 15p]
                var grp = Sql.Query(DtGroupSql +
                    " SELECT TOP (1) a.StartTime, a.EndTime, a.StopSec, a.Ids FROM a " +
                    "WHERE a.StartTime <= @wt AND a.EndTime >= @wb ORDER BY CASE WHEN @t BETWEEN a.StartTime AND a.EndTime THEN 0 ELSE 1 END, a.EndTime DESC",
                    "@f", winFrom, "@t", t, "@m", machine, "@run", runSec, "@incOff", incOff, "@wt", winTo, "@wb", t.AddMinutes(-maxBack));
                if (grp.Rows.Count == 0) return false;
                string rawIds = Convert.ToString(grp.Rows[0]["Ids"]);
                if (string.IsNullOrEmpty(rawIds)) return false;

                // Chỉ lấy các sự kiện CHƯA có lý do (hoặc DUNGNGAN tự động) và tính đúng tổng thời lượng phần chưa gán
                var elig = Sql.Query(
                    "WITH x AS (SELECT e.Id, e.StartTime, e.ReasonCode, e.UpdatedBy, " +
                    "  ISNULL((SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n WHERE n.MachineId = e.MachineId AND n.StartTime > e.StartTime ORDER BY n.StartTime), SYSDATETIME()) AS EndTime " +
                    "  FROM dbo.StatusEvent e WHERE e.MachineId = @m AND e.Status IN (0, 2, 3) AND e.Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))) " +
                    "SELECT Id, DATEDIFF(second, StartTime, CASE WHEN EndTime > SYSDATETIME() THEN SYSDATETIME() ELSE EndTime END) AS Sec " +
                    "FROM x WHERE ReasonCode IS NULL OR (ReasonCode = 'DUNGNGAN' AND ISNULL(UpdatedBy, N'') LIKE N'%tự động%')",
                    "@m", machine, "@ids", rawIds);
                if (elig.Rows.Count == 0) return false;

                var ids = new List<long>(elig.Rows.Count);
                long totalSec = 0;
                foreach (DataRow r in elig.Rows)
                {
                    ids.Add(Convert.ToInt64(r[0]));
                    long s = r[1] is DBNull ? 0 : Convert.ToInt64(r[1]);
                    if (s > 0) totalSec += s;
                }
                if (totalSec < 30) return false;
                if (totalSec > maxDurSec)
                {
                    msg = "Lần dừng dài hơn " + (maxDurSec / 60) + " phút – hệ thống không tự gán " + reason + ", vui lòng tách/gán ở Lý do dừng.";
                    return false;
                }

                string who = user + " (tự gán thay khuôn)";
                if (who.Length > 50) who = who.Substring(0, 50);
                string noteVal = "[MC#" + changeId + "] Thay khuôn: " + (moldName ?? "");
                if (noteVal.Length > 200) noteVal = noteVal.Substring(0, 200);
                string rl2Json = changeType == "UNPLANNED" ? "[\"Thay khuôn đột xuất\"]" : "[\"Lắp / tháo khuôn\"]";
                bool hasDetail = AgentApi.HasDetailCols();
                string csv = string.Join(",", ids);

                Sql.Tx(tx =>
                {
                    DowntimeLog.WriteTx(tx, csv, reason, noteVal, who, "auto", false, rl2Json, null);
                    for (int i = 0; i < ids.Count; i += 1000)
                    {
                        string part = string.Join(",", ids.GetRange(i, Math.Min(1000, ids.Count - i)));
                        if (hasDetail)
                            tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, ReasonL2Json = @rl2, UpdatedBy = @u " +
                                    "WHERE Status IN (0, 2, 3) AND (ReasonCode IS NULL OR (ReasonCode = 'DUNGNGAN' AND ISNULL(UpdatedBy, N'') LIKE N'%tự động%')) " +
                                    "AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                    "@r", reason, "@n", noteVal, "@rl2", rl2Json, "@u", who, "@ids", part);
                        else
                            tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = @r, Note = @n, UpdatedBy = @u " +
                                    "WHERE Status IN (0, 2, 3) AND (ReasonCode IS NULL OR (ReasonCode = 'DUNGNGAN' AND ISNULL(UpdatedBy, N'') LIKE N'%tự động%')) " +
                                    "AND Id IN (SELECT CAST(value AS bigint) FROM STRING_SPLIT(@ids, ','))",
                                    "@r", reason, "@n", noteVal, "@u", who, "@ids", part);
                    }
                    if (smInstalled)
                        tx.Exec("UPDATE dbo.MoldChange SET AutoReasonApplied = 1 WHERE Id = @id", "@id", changeId);
                });
                msg = "Đã tự động gán lý do dừng " + reason + " (" + Math.Round(totalSec / 60.0, 1).ToString("0.#", Vi) + " phút).";
                return true;
            }
            catch (Exception ex)
            {
                Program.Log("Tự gán lý do thay khuôn #" + changeId + " lỗi: " + ex.Message);
                return false;
            }
        }

        /// <summary>Xóa 1 lần lắp/tháo: lần lắp trước đó trên máy sẽ kéo dài tới lần kế tiếp – không được làm khuôn đó trùng với máy khác.</summary>
        static object DeleteMoldChange(Ctx c)
        {
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");        // 03/12/2026: không ép (int) từ long
            var d0 = Sql.Query("SELECT MachineId FROM dbo.MoldChange WHERE Id = @id", "@id", id);
            if (d0.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
            int machine = Convert.ToInt32(d0.Rows[0][0]);
            DateTime t = DateTime.MinValue; string code = "";
            Sql.Tx(tx =>
            {
                tx.AppLock("mold:machine:" + machine, 10000, MoldBusyMsg);
                var d = tx.Query("SELECT i.MachineId, i.StartTime, m.Code FROM dbo.MoldChange i JOIN dbo.Machine m ON m.MachineId = i.MachineId WHERE i.Id = @id", "@id", id);
                if (d.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
                t = (DateTime)d.Rows[0][1]; code = Convert.ToString(d.Rows[0][2]);
                var prev = tx.Query("SELECT TOP (1) i.MoldId, i.StartTime, " + MoldNameSql + " FROM dbo.MoldChange i LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                                     "WHERE i.MachineId = @m AND i.Id <> @id AND (i.StartTime < @t OR (i.StartTime = @t AND i.Id < @id)) ORDER BY i.StartTime DESC, i.Id DESC",
                                     "@m", machine, "@id", id, "@t", t);
                object nx = tx.Scalar("SELECT TOP (1) StartTime FROM dbo.MoldChange WHERE MachineId = @m AND Id <> @id AND StartTime > @t ORDER BY StartTime", "@m", machine, "@id", id, "@t", t);
                if (prev.Rows.Count > 0 && !(prev.Rows[0][0] is DBNull))
                {
                    int pm = Convert.ToInt32(prev.Rows[0][0]);
                    tx.AppLock("mold:" + pm, 10000, MoldBusyMsg);
                    CheckMoldFree(tx, pm, machine, t, nx == null || nx is DBNull ? (DateTime?)null : (DateTime)nx,
                                  Convert.ToString(prev.Rows[0][2]), code,
                                  "Không xóa được: nếu xóa, khuôn lắp trên máy " + code + " từ " + Dt(prev.Rows[0][1]) + " sẽ được tính là vẫn lắp tiếp. ");
                }
                MoldShotApi.OnChangeDeleted(tx, id);
                // Hoàn tác sạch lý do dừng đã tự gán riêng cho lần thay khuôn này (theo dấu [MC#id])
                if (SmedInstalled())
                {
                    bool hasDet = AgentApi.HasDetailCols();
                    string tag = "[[]MC#" + id + "]%"; // "[[]" = chu '[' trong LIKE
                    if (hasDet)
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, ReasonL2Json = NULL, UpdatedBy = NULL " +
                                "WHERE MachineId = @m AND UpdatedBy LIKE N'%(tự gán thay khuôn)%' AND Note LIKE @tag", "@m", machine, "@tag", tag);
                    else
                        tx.Exec("UPDATE dbo.StatusEvent SET ReasonCode = NULL, Note = NULL, UpdatedBy = NULL " +
                                "WHERE MachineId = @m AND UpdatedBy LIKE N'%(tự gán thay khuôn)%' AND Note LIKE @tag", "@m", machine, "@tag", tag);
                }
                tx.Exec("DELETE FROM dbo.MoldChange WHERE Id = @id", "@id", id);
            });
            c.Audit("Xóa thay khuôn", "máy " + code + " lúc " + Dt(t) + " (#" + id + ")");
            AnalysisApi.RecalcAfterMoldChange(machine, t);        // 03/12/2026 (D3.3)
            return null;
        }

        static readonly CultureInfo Vi = new CultureInfo("vi-VN");

        static object DeleteById(Ctx c, string table, string action)
        {
            long id;
            if (!long.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");
            int n = Sql.Exec("DELETE FROM dbo." + table + " WHERE Id = @id", "@id", id);       // tên bảng là hằng trong mã, không lấy từ người dùng
            if (n == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
            c.Audit(action, table + " #" + id);
            return null;
        }
    }
}
