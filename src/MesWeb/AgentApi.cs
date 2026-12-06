using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>API cầu nối giữa MesWeb và Always-on MES Agent (SQL 72_AgentMes.sql).
    /// Mọi thao tác đọc/ghi chỉ chạm 3 bảng riêng của Agent; hoàn toàn tách biệt với vòng đời sản xuất.</summary>
    internal static class AgentApi
    {
        static bool? _hasInbox;
        static bool? _hasDetailCols;

        static readonly HashSet<string> AllowedWorkflows = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "REPORTED_TECH", "WAITING_REPAIR", "WAITING_QC", "WAITING_PARTS", "RESOLVED"
        };

        internal static bool HasInbox()
        {
            if (_hasInbox == true) return true;
            try
            {
                object o = Sql.Scalar("SELECT OBJECT_ID(N'dbo.AgentEventInbox', N'U')");
                _hasInbox = o != null && o != DBNull.Value;
                return _hasInbox == true;
            }
            catch { return false; }
        }

        internal static bool HasDetailCols()
        {
            if (_hasDetailCols == true) return true;
            try
            {
                object o = Sql.Scalar("SELECT COL_LENGTH(N'dbo.StatusEvent', N'WorkflowStatus')");
                _hasDetailCols = o != null && o != DBNull.Value;
                return _hasDetailCols == true;
            }
            catch { return false; }
        }

        internal static string NormalizeWorkflow(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim().ToUpperInvariant();
            if (!AllowedWorkflows.Contains(s))
                throw new ApiException(400, "Trạng thái xử lý không hợp lệ: " + raw);
            return s;
        }

        internal static string NormalizeReasonL2(object rawObj, out int count)
        {
            count = 0;
            if (rawObj == null) return null;
            var list = new List<string>();
            var arr = rawObj as List<object>;
            if (arr != null)
            {
                foreach (var x in arr)
                {
                    string s = x == null ? "" : x.ToString().Trim();
                    if (s.Length == 0) continue;
                    if (s.Length > 80) s = s.Substring(0, 80);
                    if (!list.Contains(s)) list.Add(s);
                    if (list.Count >= 10) break;
                }
            }
            else
            {
                string s = rawObj.ToString().Trim();
                if (s.Length > 0 && s.StartsWith("["))
                {
                    var parsed = MiniJson.Parse(s) as List<object>;
                    if (parsed != null) return NormalizeReasonL2(parsed, out count);
                }
            }
            count = list.Count;
            if (count == 0) return null;
            string json = Json.Write(list);
            if (json.Length > 500)
                throw new ApiException(400, "Danh sách lý do chi tiết cấp 2 quá dài (tối đa 500 ký tự).");
            return json;
        }

        static string MapRole(Role r)
        {
            switch (r)
            {
                case Role.Admin: return "ADMIN";
                case Role.Engineer: return "ENGINEER";
                case Role.Supervisor: return "SHIFT_LEAD";
                case Role.Office: return "OFFICE";
                default: return "OPERATOR";
            }
        }

        /// <summary>Đẩy sự kiện DOWNTIME_SUBMIT vào dbo.AgentEventInbox (an toàn: lỗi chỉ ghi log, không làm hỏng lưu lý do dừng).</summary>
        internal static void PushDowntimeEvent(List<long> ids, string reason, string reasonName, bool isPlanned,
            string reasonL2Json, string workflowStatus, string note, string actorName, Role actorRole)
        {
            if (ids == null || ids.Count == 0) return;
            if (!SysSettings.Bool("agentInboxEnabled") || !HasInbox()) return;
            try
            {
                string idsCsv = string.Join(",", ids.Take(5000));
                var dt = Sql.Query(
                    "WITH Ids AS (SELECT DISTINCT TRY_CAST(value AS bigint) AS Id FROM STRING_SPLIT(@ids, ',') WHERE TRY_CAST(value AS bigint) IS NOT NULL), " +
                    "Ev AS (SELECT e.Id, e.MachineId, e.StartTime, ISNULL(nx.StartTime, SYSDATETIME()) AS EndTime " +
                    "  FROM dbo.StatusEvent e JOIN Ids i ON i.Id = e.Id " +
                    "  OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n WHERE n.MachineId = e.MachineId AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)) ORDER BY n.StartTime, n.Id) nx " +
                    "  WHERE e.Status IN (0, 2, 3)) " +
                    "SELECT m.Code AS MachineCode, MIN(ev.Id) AS FirstId, MIN(ev.StartTime) AS StartTime, MAX(ev.EndTime) AS EndTime, " +
                    "  SUM(DATEDIFF(second, ev.StartTime, ev.EndTime)) AS StopSec, COUNT(*) AS EventCount " +
                    "FROM Ev ev JOIN dbo.Machine m ON m.MachineId = ev.MachineId GROUP BY m.Code",
                    "@ids", idsCsv);

                foreach (DataRow r in dt.Rows)
                {
                    string mCode = Convert.ToString(r["MachineCode"]);
                    long firstId = Convert.ToInt64(r["FirstId"]);
                    long stopSec = r["StopSec"] is DBNull ? 0 : Convert.ToInt64(r["StopSec"]);
                    var payload = new Dictionary<string, object>
                    {
                        { "machineCode", mCode },
                        { "firstEventId", firstId },
                        { "eventCount", Convert.ToInt32(r["EventCount"]) },
                        { "startTime", r["StartTime"] is DateTime ? ((DateTime)r["StartTime"]).ToString("yyyy-MM-dd HH:mm:ss") : null },
                        { "endTime", r["EndTime"] is DateTime ? ((DateTime)r["EndTime"]).ToString("yyyy-MM-dd HH:mm:ss") : null },
                        { "stopSec", stopSec },
                        { "reason", reason },
                        { "reasonName", reasonName ?? reason },
                        { "isPlanned", isPlanned },
                        { "reasonL2", string.IsNullOrEmpty(reasonL2Json) ? null : MiniJson.Parse(reasonL2Json) },
                        { "workflowStatus", workflowStatus },
                        { "note", note }
                    };
                    string dedup = "DT:" + mCode + ":" + firstId;
                    Sql.Exec(
                        "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, DedupKey, ActorName, ActorRole, PayloadJson) " +
                        "VALUES ('WEB_MES', 'DOWNTIME_SUBMIT', @m, @dk, @actor, @role, @pl)",
                        "@m", mCode,
                        "@dk", dedup,
                        "@actor", actorName ?? "unknown",
                        "@role", MapRole(actorRole),
                        "@pl", Json.Write(payload));
                }
            }
            catch (Exception ex)
            {
                Program.Log("AgentInbox (DOWNTIME_SUBMIT): " + ex.Message);
            }
        }

        internal static void Register(WebServer s)
        {
            s.Map("GET", "/api/agent/dashboard", Role.Viewer, Dashboard);
            s.Map("GET", "/api/agent/badge", Role.Viewer, Badge);
            s.Map("POST", "/api/agent/shift-note", Role.Supervisor, ShiftNote);
            s.Map("POST", "/api/agent/outbox/ack", Role.Supervisor, OutboxAck);
            s.Map("POST", "/api/agent/feedback", Role.Supervisor, Feedback);
            s.Map("POST", "/api/agent/handover/trigger", Role.Supervisor, TriggerHandover);
        }

        static object Badge(Ctx c)
        {
            if (!HasInbox())
                return new Dictionary<string, object> { { "installed", false }, { "count", 0 }, { "handovers", 0 }, { "alerts", 0 } };
            var dt = Sql.Query(
                "SELECT Kind, COUNT(*) AS Cnt FROM dbo.AgentOutbox " +
                "WHERE Status = 'NEW' AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME()) GROUP BY Kind");
            int ho = 0, al = 0;
            foreach (DataRow r in dt.Rows)
            {
                string k = Convert.ToString(r["Kind"]);
                int n = Convert.ToInt32(r["Cnt"]);
                if (k == "SHIFT_HANDOVER") ho += n;
                else if (k == "ALERT") al += n;
            }
            return new Dictionary<string, object> { { "installed", true }, { "count", ho + al }, { "handovers", ho }, { "alerts", al } };
        }

        static object Dashboard(Ctx c)
        {
            if (!HasInbox())
            {
                return new Dictionary<string, object>
                {
                    { "installed", false },
                    { "handovers", new object[0] },
                    { "alerts", new object[0] },
                    { "tasks", new object[0] },
                    { "notes", new object[0] },
                    { "health", new Dictionary<string, object> { { "pending", 0 }, { "processing", 0 }, { "errors24h", 0 }, { "lastProcessed", null } } }
                };
            }
            var handovers = Sql.Query(
                "SELECT TOP (14) OutboxId, Severity, ShiftDate, ShiftId, Title, BodyMd, KakaoText, Status, CreatedAt, UpdatedAt, AckBy, AckAt " +
                "FROM dbo.AgentOutbox WHERE Kind = 'SHIFT_HANDOVER' ORDER BY CreatedAt DESC, OutboxId DESC");
            var alerts = Sql.Query(
                "SELECT TOP (40) OutboxId, Severity, MachineCode, RefTaskId, Title, BodyMd, KakaoText, Status, CreatedAt, AckBy, AckAt " +
                "FROM dbo.AgentOutbox WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND CreatedAt >= DATEADD(day, -7, SYSDATETIME()) " +
                "ORDER BY CASE Status WHEN 'NEW' THEN 0 ELSE 1 END, CASE Severity WHEN 'HIGH' THEN 0 WHEN 'WARN' THEN 1 ELSE 2 END, CreatedAt DESC");
            var tasks = Sql.Query(
                "SELECT TOP (40) OutboxId, Severity, MachineCode, RefTaskId, Title, BodyMd, Status, CreatedAt, UpdatedAt " +
                "FROM dbo.AgentOutbox WHERE Kind = 'TASK_SNAPSHOT' AND Status IN ('NEW','ACK') " +
                "ORDER BY UpdatedAt DESC, OutboxId DESC");
            var notes = Sql.Query(
                "SELECT TOP (15) EventId, ActorName, ActorRole, PayloadJson, Status, CreatedAt " +
                "FROM dbo.AgentEventInbox WHERE EventType = 'SHIFT_NOTE' AND CreatedAt >= DATEADD(day, -3, SYSDATETIME()) " +
                "ORDER BY CreatedAt DESC, EventId DESC");
            var h = Sql.Query(
                "SELECT " +
                "  SUM(CASE WHEN Status = 'PENDING' THEN 1 ELSE 0 END) AS PendingCnt, " +
                "  SUM(CASE WHEN Status = 'PROCESSING' THEN 1 ELSE 0 END) AS ProcCnt, " +
                "  SUM(CASE WHEN Status = 'ERROR' AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME()) THEN 1 ELSE 0 END) AS Err24h, " +
                "  MAX(ProcessedAt) AS LastProcessed " +
                "FROM dbo.AgentEventInbox");
            var health = new Dictionary<string, object> { { "pending", 0 }, { "processing", 0 }, { "errors24h", 0 }, { "lastProcessed", null } };
            if (h.Rows.Count == 1)
            {
                var r = h.Rows[0];
                health["pending"] = r["PendingCnt"] is DBNull ? 0 : Convert.ToInt32(r["PendingCnt"]);
                health["processing"] = r["ProcCnt"] is DBNull ? 0 : Convert.ToInt32(r["ProcCnt"]);
                health["errors24h"] = r["Err24h"] is DBNull ? 0 : Convert.ToInt32(r["Err24h"]);
                health["lastProcessed"] = r["LastProcessed"] is DBNull ? null : r["LastProcessed"];
            }
            return new Dictionary<string, object>
            {
                { "installed", true },
                { "handovers", handovers },
                { "alerts", alerts },
                { "tasks", tasks },
                { "notes", notes },
                { "health", health }
            };
        }

        static object ShiftNote(Ctx c)
        {
            if (!HasInbox()) throw new ApiException(400, "Chưa cài bảng Agent (SQL 72_AgentMes.sql).");
            string note = c.Need("note").Trim();
            if (note.Length > 1000) throw new ApiException(400, "Ghi chú ca tối đa 1.000 ký tự.");
            string priority = (c.S("priority", "NORMAL") ?? "NORMAL").Trim().ToUpperInvariant();
            if (priority != "HIGH" && priority != "NORMAL") priority = "NORMAL";
            string machine = (c.S("machineCode", "") ?? "").Trim();
            if (machine.Length > 20) machine = machine.Substring(0, 20);

            var payload = new Dictionary<string, object>
            {
                { "note", note },
                { "priority", priority },
                { "machineCode", machine == "" ? null : machine }
            };
            object id = Sql.Scalar(
                "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, ActorName, ActorRole, PayloadJson) " +
                "OUTPUT INSERTED.EventId VALUES ('WEB_MES', 'SHIFT_NOTE', @m, @actor, @role, @pl)",
                "@m", machine == "" ? (object)DBNull.Value : machine,
                "@actor", c.Session.UserName,
                "@role", MapRole(c.Session.Role),
                "@pl", Json.Write(payload));
            c.Audit("Ghi chú bàn giao ca", (priority == "HIGH" ? "[Ưu tiên] " : "") + (note.Length > 120 ? note.Substring(0, 120) + "…" : note));
            return new Dictionary<string, object> { { "eventId", id } };
        }

        static object OutboxAck(Ctx c)
        {
            if (!HasInbox()) throw new ApiException(400, "Chưa cài bảng Agent.");
            long outboxId;
            if (!long.TryParse(c.Need("outboxId"), out outboxId) || outboxId <= 0)
                throw new ApiException(400, "Mã Outbox không hợp lệ.");
            string st = c.Need("status").Trim().ToUpperInvariant();
            if (st != "ACK" && st != "COPIED" && st != "DISMISSED")
                throw new ApiException(400, "Trạng thái cập nhật không hợp lệ.");
            int n = Sql.Exec(
                "UPDATE dbo.AgentOutbox SET Status = @st, AckBy = @u, AckAt = SYSDATETIME(), UpdatedAt = SYSDATETIME() WHERE OutboxId = @id",
                "@st", st, "@u", c.Session.UserName, "@id", outboxId);
            if (n == 0) throw new ApiException(404, "Không tìm thấy bản ghi Outbox.");
            return new Dictionary<string, object> { { "ok", true }, { "status", st } };
        }

        static object Feedback(Ctx c)
        {
            if (!HasInbox()) throw new ApiException(400, "Chưa cài bảng Agent.");
            string text = c.Need("text").Trim();
            if (text.Length < 3 || text.Length > 1000) throw new ApiException(400, "Nội dung góp ý từ 3 đến 1.000 ký tự.");
            long tmpId;
            long? outboxId = long.TryParse(c.S("outboxId", ""), out tmpId) && tmpId > 0 ? tmpId : (long?)null;
            string machine = (c.S("machineCode", "") ?? "").Trim();
            string taskId = (c.S("refTaskId", "") ?? "").Trim();

            var payload = new Dictionary<string, object>
            {
                { "outboxId", outboxId },
                { "machineCode", machine == "" ? null : machine },
                { "refTaskId", taskId == "" ? null : taskId },
                { "feedback", text }
            };
            object id = Sql.Scalar(
                "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, RefTaskId, ActorName, ActorRole, PayloadJson) " +
                "OUTPUT INSERTED.EventId VALUES ('USER_FEEDBACK', 'AGENT_FEEDBACK', @m, @t, @actor, @role, @pl)",
                "@m", machine == "" ? (object)DBNull.Value : machine,
                "@t", taskId == "" ? (object)DBNull.Value : taskId,
                "@actor", c.Session.UserName,
                "@role", MapRole(c.Session.Role),
                "@pl", Json.Write(payload));
            c.Audit("Góp ý sửa sai Trợ lý AI", (machine != "" ? machine + ": " : "") + (text.Length > 120 ? text.Substring(0, 120) + "…" : text));
            return new Dictionary<string, object> { { "eventId", id } };
        }

        static object TriggerHandover(Ctx c)
        {
            if (!HasInbox()) throw new ApiException(400, "Chưa cài bảng Agent.");
            object recent = Sql.Scalar(
                "SELECT TOP (1) EventId FROM dbo.AgentEventInbox " +
                "WHERE EventType = 'SHIFT_HANDOVER' AND Status IN ('PENDING','PROCESSING') AND CreatedAt >= DATEADD(minute, -2, SYSDATETIME())");
            if (recent != null && recent != DBNull.Value)
                throw new ApiException(429, "Đang có yêu cầu tạo bản nháp bàn giao ca trong hàng đợi, vui lòng chờ vài giây.");

            DateTime sd; int shId;
            WorkCalendar.ShiftOf(DateTime.Now, out sd, out shId);
            var payload = new Dictionary<string, object>
            {
                { "manual", true },
                { "shiftDate", sd.ToString("yyyy-MM-dd") },
                { "shiftId", shId }
            };
            object id = Sql.Scalar(
                "INSERT INTO dbo.AgentEventInbox (Source, EventType, ActorName, ActorRole, PayloadJson) " +
                "OUTPUT INSERTED.EventId VALUES ('WEB_MES', 'SHIFT_HANDOVER', @actor, @role, @pl)",
                "@actor", c.Session.UserName,
                "@role", MapRole(c.Session.Role),
                "@pl", Json.Write(payload));
            c.Audit("Yêu cầu tạo nháp bàn giao ca", sd.ToString("dd/MM/yyyy") + " (ca #" + shId + ")");
            return new Dictionary<string, object> { { "eventId", id } };
        }
    }
}
