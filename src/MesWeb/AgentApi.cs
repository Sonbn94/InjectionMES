using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>API cầu nối giữa MesWeb và Always-on MES Agent (SQL 72_AgentMes.sql).
    /// Mọi thao tác đọc/ghi chỉ chạm 3 bảng riêng của Agent; hoàn toàn tách biệt với vòng đời sản xuất.</summary>
    internal static class AgentApi
    {
        internal const string TechOutboxCond = "(ISNULL(DedupKey, '') LIKE 'CODE[_]FIX%' OR ISNULL(DedupKey, '') LIKE 'DREAM[_]ERR%' OR ISNULL(DedupKey, '') LIKE 'DREAM[_]FAIL%' OR ISNULL(DedupKey, '') LIKE 'AI[_]FAIL%')";

        static bool IsAdmin(Ctx c)
        {
            return c.Session != null && c.Session.Role >= Role.Admin;
        }

        static void RequireAdminIfTechOutbox(Ctx c, long outboxId)
        {
            if (IsAdmin(c)) return;
            object hit = Sql.Scalar("SELECT 1 FROM dbo.AgentOutbox WHERE OutboxId = @id AND " + TechOutboxCond, "@id", outboxId);
            if (hit != null && hit != DBNull.Value)
                throw new ApiException(403, "Chỉ Quản trị xử lý tin kỹ thuật của Trợ lý AI.");
        }

        static bool? _hasInbox;
        static bool? _hasDetailCols;
        static bool? _hasChat;

        static bool HasChatTable()
        {
            if (_hasChat == true) return true;
            try
            {
                object o = Sql.Scalar("SELECT OBJECT_ID(N'dbo.AgentChat', N'U')");
                _hasChat = o != null && o != DBNull.Value;
                return _hasChat == true;
            }
            catch { return false; }
        }

        static Role ChatMinRole()
        {
            string raw = (SysSettings.Text("agentChatMinRole") ?? "").Trim();
            Role r;
            int tmp;
            if (!int.TryParse(raw, out tmp) && Enum.TryParse(raw, true, out r) && Enum.IsDefined(typeof(Role), r))
                return r;
            return Role.Supervisor;
        }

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
            s.Map("GET", "/api/agent/logs", Role.Engineer, Logs);
            s.Map("POST", "/api/agent/shift-note", Role.Supervisor, ShiftNote);
            s.Map("POST", "/api/agent/outbox/ack", Role.Supervisor, OutboxAck);
            s.Map("POST", "/api/agent/task/close", Role.Supervisor, TaskClose);
            s.Map("POST", "/api/agent/feedback", Role.Supervisor, Feedback);
            s.Map("POST", "/api/agent/handover/trigger", Role.Supervisor, TriggerHandover);
            s.Map("POST", "/api/agent/ask", Role.Viewer, Ask);
            s.Map("GET", "/api/agent/chat", Role.Viewer, ChatHistory);
            s.Map("GET", "/api/agent/chat/threads", Role.Viewer, ChatThreads);
        }

        static string GetAgentDir()
        {
            string d = SysSettings.Text("agentDataDir");
            return string.IsNullOrWhiteSpace(d) ? @"C:\InjectionMES\MesAgent" : d.Trim();
        }

        static string GetAgentLogDir()
        {
            return Path.Combine(GetAgentDir(), "logs");
        }

        static readonly Regex RxUsageFile = new Regex(@"^usage_(\d{8})\.json$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxLogFile = new Regex(@"^(worker|dreaming)_(\d{8})\.log$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxHhMm = new Regex(@"^\d{2}:\d{2}$", RegexOptions.Compiled);

        static Dictionary<string, object> EnsureDict(Dictionary<string, object> parent, string key)
        {
            object o;
            if (parent.TryGetValue(key, out o) && o is Dictionary<string, object>)
                return (Dictionary<string, object>)o;
            var d = new Dictionary<string, object>();
            parent[key] = d;
            return d;
        }

        /// <summary>Đồng bộ các tuỳ chọn nhóm Trợ lý AI từ SysSettings sang MesAgent\config.json (giữ nguyên SQL/API env).</summary>
        internal static void SyncConfigFromSettings()
        {
            try
            {
                string cfgPath = Path.Combine(GetAgentDir(), "config.json");
                if (!File.Exists(cfgPath)) return;
                string raw = File.ReadAllText(cfgPath, Encoding.UTF8);
                var root = MiniJson.Parse(raw) as Dictionary<string, object>;
                if (root == null) return;

                var w = EnsureDict(root, "worker");
                w["daily_token_budget"] = SysSettings.Int("agentDailyTokenBudget");
                w["poll_interval_sec"] = SysSettings.Int("agentPollSec");
                w["debounce_sec"] = SysSettings.Int("agentDebounceSec");
                w["watcher_interval_sec"] = SysSettings.Int("agentWatcherSec");
                w["outbox_cooldown_min"] = SysSettings.Int("agentOutboxCooldownMin");
                w["micro_stop_threshold"] = SysSettings.Int("agentMicroStopThreshold");
                w["param_churn_threshold_2h"] = SysSettings.Int("agentParamChurnThreshold");
                w["param_burst_gap_min"] = SysSettings.Int("agentParamBurstGapMin");
                w["param_burst_threshold"] = SysSettings.Int("agentParamBurstThreshold");
                w["param_run_shots_15"] = SysSettings.Int("agentParamRunShots15");
                w["cond_stable_shots"] = SysSettings.Int("condStableShots");
                w["alert_alarm_stale_min"] = SysSettings.Int("alert_alarm_stale_min");
                w["alert_resolve_stop_min"] = SysSettings.Int("alert_resolve_stop_min");
                w["alert_resolve_alarm_min"] = SysSettings.Int("alert_resolve_alarm_min");
                w["alert_resolve_battery_hours"] = SysSettings.Int("alert_resolve_battery_hours");
                w["alert_resolve_stable_min"] = SysSettings.Int("alert_resolve_stable_min");
                w["self_audit_enabled"] = SysSettings.Bool("agentSelfAuditEnabled");
                w["self_audit_interval_min"] = SysSettings.Int("agentSelfAuditIntervalMin");
                w["self_audit_log_repeat"] = SysSettings.Int("agentSelfAuditLogRepeat");
                w["self_audit_log_ignore"] = SysSettings.Text("agentSelfAuditLogIgnore");
                w["self_audit_auto_dismiss"] = SysSettings.Bool("agentSelfAuditAutoDismiss");
                w["drift_enabled"] = SysSettings.Bool("agentDriftEnabled");
                w["drift_pct"] = SysSettings.Int("agentDriftPct");
                w["drift_params"] = SysSettings.Text("agentDriftParams");
                w["drift_cluster_min"] = SysSettings.Int("agentDriftClusterMin");

                string dEff = (SysSettings.Text("agentDreamingEffort") ?? "").Trim().ToLowerInvariant();
                if (dEff != "low" && dEff != "medium" && dEff != "high" && dEff != "xhigh") dEff = "high";
                w["dreaming_effort"] = dEff;
                string dP2 = (SysSettings.Text("agentDreamingPhase2") ?? "").Trim().ToLowerInvariant();
                if (dP2 != "auto" && dP2 != "on" && dP2 != "off") dP2 = "auto";
                w["dreaming_phase2"] = dP2;
                w["deep_dreaming_weekday"] = SysSettings.Int("agentDeepDreamingWeekday");
                w["summary_drift_pct"] = SysSettings.Int("agentSummaryDriftPct");

                var htRaw = (SysSettings.Text("agentHandoverTimes") ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var htList = new List<object>();
                foreach (var t in htRaw)
                {
                    string s = t.Trim();
                    if (RxHhMm.IsMatch(s) && !htList.Contains(s)) htList.Add(s);
                }
                if (htList.Count == 0) { htList.Add("07:45"); htList.Add("19:45"); }
                w["handover_times"] = htList;

                var chat = EnsureDict(root, "chat");
                chat["daily_tokens"] = SysSettings.Int("agentChatDailyTokens");

                var llm = EnsureDict(root, "llm");
                string prov = (SysSettings.Text("agentProvider") ?? "anthropic").Trim().ToLowerInvariant();
                if (prov != "anthropic" && prov != "gemini" && prov != "mock") prov = "anthropic";
                llm["provider"] = prov;

                if (prov == "anthropic" || prov == "gemini")
                {
                    var models = EnsureDict(llm, "models");
                    var pm = EnsureDict(models, prov);
                    string mLive = SysSettings.Text("agentModelLive");
                    string mHo = SysSettings.Text("agentModelHandover");
                    string mDr = SysSettings.Text("agentModelDreaming");
                    if (!string.IsNullOrWhiteSpace(mLive)) pm["live"] = mLive;
                    if (!string.IsNullOrWhiteSpace(mHo)) pm["handover"] = mHo;
                    if (!string.IsNullOrWhiteSpace(mDr)) pm["dreaming"] = mDr;
                }

                string json = Json.Write(root);
                string tmp = cfgPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Copy(tmp, cfgPath, true);
                try { File.Delete(tmp); } catch { }
            }
            catch (Exception ex)
            {
                Program.Log("AgentSyncConfig: " + ex.Message);
            }
        }

        static bool IsWorkerRunning()
        {
            try
            {
                object o = Sql.Scalar("SELECT APPLOCK_TEST('public', N'MesAgentWorker', 'Exclusive', 'Session')");
                if (o != null && o != DBNull.Value) return Convert.ToInt32(o) == 0;
            }
            catch (Exception ex) { Program.Log("AgentApi: lỗi kiểm tra trạng thái worker: " + ex.Message); }
            return false;
        }

        static Dictionary<string, object> ReadUsageFile(string filePath, string ymd, int budget)
        {
            long inTok = 0, outTok = 0; int calls = 0;
            try
            {
                if (File.Exists(filePath))
                {
                    var j = MiniJson.Parse(File.ReadAllText(filePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (j != null)
                    {
                        object v;
                        if (j.TryGetValue("input_tokens", out v) && v != null) inTok = Convert.ToInt64(v, CultureInfo.InvariantCulture);
                        if (j.TryGetValue("output_tokens", out v) && v != null) outTok = Convert.ToInt64(v, CultureInfo.InvariantCulture);
                        if (j.TryGetValue("calls", out v) && v != null) calls = Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception ex) { Program.Log("AgentApi: lỗi đọc file usage " + filePath + ": " + ex.Message); }
            long total = inTok + outTok;
            double pct = budget > 0 ? Math.Round(total * 100.0 / budget, 1) : 0;
            string dateIso = ymd.Length == 8 ? (ymd.Substring(0, 4) + "-" + ymd.Substring(4, 2) + "-" + ymd.Substring(6, 2)) : ymd;
            return new Dictionary<string, object>
            {
                { "date", dateIso },
                { "ymd", ymd },
                { "inputTokens", inTok },
                { "outputTokens", outTok },
                { "totalTokens", total },
                { "calls", calls },
                { "budget", budget },
                { "pct", pct }
            };
        }

        static int ReadEffectiveDailyBudget()
        {
            int def = SysSettings.Int("agentDailyTokenBudget");
            try
            {
                string cfgPath = Path.Combine(GetAgentDir(), "config.json");
                if (File.Exists(cfgPath))
                {
                    var root = MiniJson.Parse(File.ReadAllText(cfgPath, Encoding.UTF8)) as Dictionary<string, object>;
                    object wo, bo;
                    if (root != null && root.TryGetValue("worker", out wo) && wo is Dictionary<string, object> &&
                        ((Dictionary<string, object>)wo).TryGetValue("daily_token_budget", out bo) && bo != null)
                        return Convert.ToInt32(bo, CultureInfo.InvariantCulture);
                }
            }
            catch { }
            return def;
        }

        static string[] ReadAllLinesShared(string path)
        {
            var list = new List<string>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                string line;
                while ((line = sr.ReadLine()) != null) list.Add(line);
            }
            return list.ToArray();
        }

        static object Logs(Ctx c)
        {
            int days = 14;
            int.TryParse(c.Q("days"), out days);
            if (days < 1 || days > 30) days = 14;
            string logKind = (c.Q("log") ?? "worker").Trim().ToLowerInvariant();
            if (logKind != "worker" && logKind != "dreaming") logKind = "worker";
            string reqDate = (c.Q("date") ?? "").Trim();
            string level = (c.Q("level") ?? "ALL").Trim().ToUpperInvariant();
            if (level != "ALL" && level != "WARN" && level != "ERROR") level = "ALL";

            string logDir = GetAgentLogDir();
            int budget = ReadEffectiveDailyBudget();
            bool dirOk = Directory.Exists(logDir);
            string todayYmd = DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

            // 1. Thống kê token theo ngày
            var usageList = new List<object>();
            var usageByDay = new Dictionary<string, Dictionary<string, object>>();
            if (dirOk)
            {
                foreach (var fp in Directory.GetFiles(logDir, "usage_*.json"))
                {
                    var m = RxUsageFile.Match(Path.GetFileName(fp));
                    if (!m.Success) continue;
                    string ymd = m.Groups[1].Value;
                    usageByDay[ymd] = ReadUsageFile(fp, ymd, budget);
                }
            }
            if (!usageByDay.ContainsKey(todayYmd))
                usageByDay[todayYmd] = ReadUsageFile(Path.Combine(logDir, "usage_" + todayYmd + ".json"), todayYmd, budget);
            foreach (var kv in usageByDay.OrderByDescending(x => x.Key).Take(days))
                usageList.Add(kv.Value);

            // 2. Danh sách tệp log có sẵn
            var availableDates = new List<string>();
            string lastDreamingAt = null;
            if (dirOk)
            {
                foreach (var fp in Directory.GetFiles(logDir, "*.log"))
                {
                    var m = RxLogFile.Match(Path.GetFileName(fp));
                    if (!m.Success) continue;
                    string k = m.Groups[1].Value.ToLowerInvariant();
                    string ymd = m.Groups[2].Value;
                    if (k == logKind) availableDates.Add(ymd);
                    if (k == "dreaming")
                    {
                        var wt = File.GetLastWriteTime(fp).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        if (lastDreamingAt == null || string.CompareOrdinal(wt, lastDreamingAt) > 0) lastDreamingAt = wt;
                    }
                }
            }
            availableDates = availableDates.Distinct().OrderByDescending(x => x).Take(14).ToList();
            string selDate = (reqDate.Length == 8 && availableDates.Contains(reqDate))
                ? reqDate
                : (availableDates.Count > 0 ? availableDates[0] : todayYmd);

            // 3. Đọc nội dung log được chọn (tối đa 150 dòng cuối sau khi lọc)
            int totalLines = 0, errLines = 0, warnLines = 0, infoLines = 0;
            var pickedLines = new List<string>();
            string logFileName = logKind + "_" + selDate + ".log";
            string logPath = Path.Combine(logDir, logFileName);
            string logLastWrite = null;
            if (dirOk && RxLogFile.IsMatch(logFileName) && File.Exists(logPath))
            {
                try
                {
                    logLastWrite = File.GetLastWriteTime(logPath).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    var all = ReadAllLinesShared(logPath);
                    totalLines = all.Length;
                    var filtered = new List<string>();
                    foreach (var ln in all)
                    {
                        bool isErr = ln.IndexOf("[ERROR]", StringComparison.OrdinalIgnoreCase) >= 0 || ln.StartsWith("Traceback") || ln.IndexOf("Error:", StringComparison.Ordinal) >= 0;
                        bool isWarn = ln.IndexOf("[WARNING]", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool isInfo = ln.IndexOf("[INFO]", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isErr) errLines++;
                        else if (isWarn) warnLines++;
                        else if (isInfo) infoLines++;

                        if (level == "ERROR" && !isErr) continue;
                        if (level == "WARN" && !isErr && !isWarn) continue;
                        filtered.Add(ln);
                    }
                    int take = Math.Min(150, filtered.Count);
                    for (int i = filtered.Count - take; i < filtered.Count; i++) pickedLines.Add(filtered[i]);
                }
                catch (Exception ex)
                {
                    pickedLines.Add("[Lỗi đọc tệp log: " + ex.Message + "]");
                }
            }

            // 4. Hàng đợi & thống kê sự kiện từ DB
            object eventSummary = new object[0];
            object recentEvents = new object[0];
            if (HasInbox())
            {
                eventSummary = Sql.Query(
                    "SELECT Status, COUNT(*) AS Cnt, MAX(CreatedAt) AS LastAt FROM dbo.AgentEventInbox GROUP BY Status ORDER BY Status");
                recentEvents = Sql.Query(
                    "SELECT TOP (30) EventId, Source, EventType, MachineCode, Status, RetryCount, ErrorText, CreatedAt, ProcessedAt " +
                    "FROM dbo.AgentEventInbox ORDER BY EventId DESC");
            }

            return new Dictionary<string, object>
            {
                { "installed", HasInbox() },
                { "logDirOk", dirOk },
                { "runtime", new Dictionary<string, object> {
                    { "workerRunning", IsWorkerRunning() },
                    { "dailyBudget", budget },
                    { "provider", SysSettings.Text("agentProvider") },
                    { "modelLive", SysSettings.Text("agentModelLive") },
                    { "modelDreaming", SysSettings.Text("agentModelDreaming") },
                    { "lastDreamingAt", lastDreamingAt },
                    { "today", usageByDay[todayYmd] },
                    { "chatToday", ReadUsageFile(Path.Combine(logDir, "chatusage_" + todayYmd + ".json"), todayYmd, SysSettings.Int("agentChatDailyTokens")) }
                } },
                { "usage", usageList },
                { "eventSummary", eventSummary },
                { "recentEvents", recentEvents },
                { "log", new Dictionary<string, object> {
                    { "kind", logKind },
                    { "date", selDate },
                    { "fileName", logFileName },
                    { "lastWrite", logLastWrite },
                    { "level", level },
                    { "availableDates", availableDates },
                    { "totalLines", totalLines },
                    { "errorCount", errLines },
                    { "warnCount", warnLines },
                    { "infoCount", infoLines },
                    { "lines", pickedLines }
                } }
            };
        }

        static object Badge(Ctx c)
        {
            if (!HasInbox())
                return new Dictionary<string, object> { { "installed", false }, { "count", 0 }, { "handovers", 0 }, { "alerts", 0 } };
            string filter = IsAdmin(c) ? "" : "AND NOT " + TechOutboxCond + " ";
            var dt = Sql.Query(
                "SELECT Kind, COUNT(*) AS Cnt FROM dbo.AgentOutbox " +
                "WHERE Status = 'NEW' AND CreatedAt >= DATEADD(hour, -24, SYSDATETIME()) " + filter + "GROUP BY Kind");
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
            string alertFilter = IsAdmin(c) ? "" : "AND NOT " + TechOutboxCond + " ";
            var alerts = Sql.Query(
                "SELECT TOP (40) OutboxId, Severity, MachineCode, RefTaskId, Title, BodyMd, KakaoText, Status, CreatedAt, AckBy, AckAt " +
                "FROM dbo.AgentOutbox WHERE Kind = 'ALERT' AND Status IN ('NEW','ACK') AND CreatedAt >= DATEADD(day, -7, SYSDATETIME()) " +
                alertFilter +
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
            var health = new Dictionary<string, object> { { "pending", 0 }, { "processing", 0 }, { "errors24h", 0 }, { "lastProcessed", null }, { "workerRunning", IsWorkerRunning() } };
            if (h.Rows.Count == 1)
            {
                var r = h.Rows[0];
                health["pending"] = r["PendingCnt"] is DBNull ? 0 : Convert.ToInt32(r["PendingCnt"]);
                health["processing"] = r["ProcCnt"] is DBNull ? 0 : Convert.ToInt32(r["ProcCnt"]);
                health["errors24h"] = r["Err24h"] is DBNull ? 0 : Convert.ToInt32(r["Err24h"]);
                health["lastProcessed"] = r["LastProcessed"] is DBNull ? null : r["LastProcessed"];
            }
            string todayYmd = DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var usageToday = ReadUsageFile(Path.Combine(GetAgentLogDir(), "usage_" + todayYmd + ".json"), todayYmd, ReadEffectiveDailyBudget());
            return new Dictionary<string, object>
            {
                { "installed", true },
                { "handovers", handovers },
                { "alerts", alerts },
                { "tasks", tasks },
                { "notes", notes },
                { "health", health },
                { "usageToday", usageToday }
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
            if (st != "ACK" && st != "COPIED" && st != "DISMISSED" && st != "RESOLVED")
                throw new ApiException(400, "Trạng thái cập nhật không hợp lệ.");
            RequireAdminIfTechOutbox(c, outboxId);
            if (st == "RESOLVED")
            {
                string note = (c.S("note", "") ?? "").Trim();
                if (note.Length > 300) note = note.Substring(0, 300);
                int nr = Sql.Exec(
                    "UPDATE dbo.AgentOutbox SET Status = 'RESOLVED', AckBy = @u, AckAt = SYSDATETIME(), UpdatedAt = SYSDATETIME() " +
                    "WHERE OutboxId = @id AND Kind = 'ALERT' AND Status IN ('NEW','ACK')",
                    "@u", c.Session.UserName, "@id", outboxId);
                if (nr == 0) throw new ApiException(409, "Cảnh báo không còn mở (đã được xử lý hoặc tự đóng).");

                var metaDt = Sql.Query("SELECT MachineCode, RefTaskId FROM dbo.AgentOutbox WHERE OutboxId = @id", "@id", outboxId);
                string machine = metaDt.Rows.Count > 0 && !(metaDt.Rows[0]["MachineCode"] is DBNull) ? Convert.ToString(metaDt.Rows[0]["MachineCode"]).Trim() : "";
                string taskId = metaDt.Rows.Count > 0 && !(metaDt.Rows[0]["RefTaskId"] is DBNull) ? Convert.ToString(metaDt.Rows[0]["RefTaskId"]).Trim() : "";

                var payload = new Dictionary<string, object>
                {
                    { "outboxId", outboxId },
                    { "machineCode", machine == "" ? null : machine },
                    { "refTaskId", taskId == "" ? null : taskId },
                    { "note", note == "" ? null : note },
                    { "by", c.Session.UserName }
                };
                Sql.Exec(
                    "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, RefTaskId, ActorName, ActorRole, PayloadJson) " +
                    "VALUES ('USER_ACTION', 'ALERT_RESOLVED', @m, @t, @actor, @role, @pl)",
                    "@m", machine == "" ? (object)DBNull.Value : machine,
                    "@t", taskId == "" ? (object)DBNull.Value : taskId,
                    "@actor", c.Session.UserName,
                    "@role", MapRole(c.Session.Role),
                    "@pl", Json.Write(payload));
                c.Audit("Đã xử lý cảnh báo Trợ lý AI", (machine != "" ? machine + ": " : "") + (note != "" ? (note.Length > 120 ? note.Substring(0, 120) + "…" : note) : "#" + outboxId));
                return new Dictionary<string, object> { { "ok", true }, { "status", st } };
            }
            DataRow dismissOld = null;
            if (st == "DISMISSED")
            {
                var od = Sql.Query("SELECT Kind, Status, MachineCode, RefTaskId, Title, DedupKey FROM dbo.AgentOutbox WHERE OutboxId = @id", "@id", outboxId);
                if (od.Rows.Count > 0) dismissOld = od.Rows[0];
            }
            int n = Sql.Exec(
                "UPDATE dbo.AgentOutbox SET Status = @st, AckBy = @u, AckAt = SYSDATETIME(), UpdatedAt = SYSDATETIME() WHERE OutboxId = @id",
                "@st", st, "@u", c.Session.UserName, "@id", outboxId);
            if (n == 0) throw new ApiException(404, "Không tìm thấy bản ghi Outbox.");
            if (dismissOld != null)
            {
                try
                {
                    string oKind = Convert.ToString(dismissOld["Kind"]).Trim();
                    string oSt = Convert.ToString(dismissOld["Status"]).Trim();
                    if (oKind == "ALERT" && (oSt == "NEW" || oSt == "ACK" || oSt == "COPIED"))
                    {
                        string dm = dismissOld["MachineCode"] is DBNull ? "" : Convert.ToString(dismissOld["MachineCode"]).Trim();
                        string dt = dismissOld["RefTaskId"] is DBNull ? "" : Convert.ToString(dismissOld["RefTaskId"]).Trim();
                        string dTitle = dismissOld["Title"] is DBNull ? "" : Convert.ToString(dismissOld["Title"]);
                        if (dTitle.Length > 200) dTitle = dTitle.Substring(0, 200);
                        string dKey = dismissOld["DedupKey"] is DBNull ? "" : Convert.ToString(dismissOld["DedupKey"]).Trim();
                        var dpl = new Dictionary<string, object>
                        {
                            { "outboxId", outboxId },
                            { "machineCode", dm == "" ? null : dm },
                            { "refTaskId", dt == "" ? null : dt },
                            { "title", dTitle == "" ? null : dTitle },
                            { "dedupKey", dKey == "" ? null : dKey },
                            { "by", c.Session.UserName }
                        };
                        Sql.Exec(
                            "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, RefTaskId, ActorName, ActorRole, PayloadJson) " +
                            "VALUES ('USER_ACTION', 'ALERT_DISMISSED', @m, @t, @actor, @role, @pl)",
                            "@m", dm == "" ? (object)DBNull.Value : dm,
                            "@t", dt == "" ? (object)DBNull.Value : dt,
                            "@actor", c.Session.UserName,
                            "@role", MapRole(c.Session.Role),
                            "@pl", Json.Write(dpl));
                    }
                }
                catch { }   // không làm hỏng thao tác Bỏ qua
            }
            return new Dictionary<string, object> { { "ok", true }, { "status", st } };
        }

        static object TaskClose(Ctx c)
        {
            if (!HasInbox()) throw new ApiException(400, "Chưa cài bảng Agent.");
            long outboxId;
            if (!long.TryParse(c.Need("outboxId"), out outboxId) || outboxId <= 0)
                throw new ApiException(400, "Mã Outbox không hợp lệ.");
            string note = (c.S("note", "") ?? "").Trim();
            if (note.Length > 300) note = note.Substring(0, 300);

            var dt = Sql.Query(
                "SELECT RefTaskId, MachineCode FROM dbo.AgentOutbox WHERE OutboxId = @id AND Kind = 'TASK_SNAPSHOT'",
                "@id", outboxId);
            if (dt.Rows.Count == 0)
                throw new ApiException(404, "Không tìm thấy task theo dõi.");
            string taskId = dt.Rows[0]["RefTaskId"] is DBNull ? "" : Convert.ToString(dt.Rows[0]["RefTaskId"]).Trim();
            string machine = dt.Rows[0]["MachineCode"] is DBNull ? "" : Convert.ToString(dt.Rows[0]["MachineCode"]).Trim();

            int nt = Sql.Exec(
                "UPDATE dbo.AgentOutbox SET Status = 'RESOLVED', AckBy = @u, AckAt = SYSDATETIME(), UpdatedAt = SYSDATETIME() " +
                "WHERE OutboxId = @id AND Kind = 'TASK_SNAPSHOT' AND Status IN ('NEW','ACK')",
                "@u", c.Session.UserName, "@id", outboxId);
            if (nt == 0) throw new ApiException(409, "Task không còn mở (đã được đóng).");

            var payload = new Dictionary<string, object>
            {
                { "taskId", taskId == "" ? null : taskId },
                { "machineCode", machine == "" ? null : machine },
                { "note", note == "" ? null : note },
                { "by", c.Session.UserName }
            };
            Sql.Exec(
                "INSERT INTO dbo.AgentEventInbox (Source, EventType, MachineCode, RefTaskId, ActorName, ActorRole, PayloadJson) " +
                "VALUES ('USER_ACTION', 'TASK_CLOSE', @m, @t, @actor, @role, @pl)",
                "@m", machine == "" ? (object)DBNull.Value : machine,
                "@t", taskId == "" ? (object)DBNull.Value : taskId,
                "@actor", c.Session.UserName,
                "@role", MapRole(c.Session.Role),
                "@pl", Json.Write(payload));
            c.Audit("Đóng task Trợ lý AI", (machine != "" ? machine + " · " : "") + (taskId != "" ? taskId : "#" + outboxId) + (note != "" ? ": " + (note.Length > 100 ? note.Substring(0, 100) + "…" : note) : ""));
            return new Dictionary<string, object> { { "ok", true }, { "status", "RESOLVED" }, { "taskId", taskId == "" ? null : taskId } };
        }

        static object Feedback(Ctx c)
        {
            if (!HasInbox()) throw new ApiException(400, "Chưa cài bảng Agent.");
            string text = c.Need("text").Trim();
            if (text.Length < 3 || text.Length > 1000) throw new ApiException(400, "Nội dung góp ý từ 3 đến 1.000 ký tự.");
            long tmpId;
            long? outboxId = long.TryParse(c.S("outboxId", ""), out tmpId) && tmpId > 0 ? tmpId : (long?)null;
            if (outboxId.HasValue) RequireAdminIfTechOutbox(c, outboxId.Value);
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
            int dismissed = 0;
            if (outboxId.HasValue)
            {
                dismissed = Sql.Exec(
                    "UPDATE dbo.AgentOutbox SET Status = 'DISMISSED', AckBy = @u, AckAt = SYSDATETIME(), UpdatedAt = SYSDATETIME() " +
                    "WHERE OutboxId = @oid AND Kind = 'ALERT' AND Status IN ('NEW','ACK')",
                    "@u", c.Session.UserName, "@oid", outboxId.Value);
            }
            c.Audit("Góp ý sửa sai Trợ lý AI", (machine != "" ? machine + ": " : "") + (text.Length > 120 ? text.Substring(0, 120) + "…" : text));
            return new Dictionary<string, object> { { "eventId", id }, { "dismissed", dismissed > 0 } };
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

        static object Ask(Ctx c)
        {
            if (c.Session.Role < ChatMinRole())
                throw new ApiException(403, "Tài khoản không có quyền sử dụng Trợ lý AI.");
            if (!HasChatTable())
                throw new ApiException(400, "Chưa cài bảng hỏi đáp Agent (SQL 85_AgentHoiDap.sql).");
            if (SysSettings.Int("agentChatDailyTokens") <= 0)
                throw new ApiException(403, "Trợ lý hỏi đáp đang tắt.");

            string question = (c.S("question", "") ?? "").Trim();
            if (question.Length == 0)
                throw new ApiException(400, "Vui lòng nhập câu hỏi.");
            if (question.Length > 2000)
                throw new ApiException(400, "Câu hỏi tối đa 2.000 ký tự.");

            string tidRaw = (c.S("threadId", "") ?? "").Trim();
            Guid tid;
            if (tidRaw == "") tid = Guid.NewGuid();
            else if (!Guid.TryParse(tidRaw, out tid))
                throw new ApiException(400, "Mã hội thoại không hợp lệ.");

            string pageCtx = (c.S("pageCtx", "") ?? "").Trim();
            if (pageCtx.Length > 200) pageCtx = pageCtx.Substring(0, 200);

            int limitToday = SysSettings.Int("agentChatPerUserDaily");
            int usedToday = Convert.ToInt32(Sql.Scalar(
                "SELECT COUNT(*) FROM dbo.AgentChat WHERE UserName = @u AND CreatedAt >= CAST(CAST(SYSDATETIME() AS date) AS datetime2(0))",
                "@u", c.Session.UserName) ?? 0);
            if (usedToday >= limitToday)
                throw new ApiException(429, "Đã hết lượt hỏi hôm nay (" + usedToday + "/" + limitToday + ").");

            object idObj = Sql.Scalar(
                "INSERT INTO dbo.AgentChat (ThreadId, UserName, UserRole, Question, PageCtx) " +
                "OUTPUT INSERTED.Id VALUES (@tid, @u, @r, @q, @ctx)",
                "@tid", tid,
                "@u", c.Session.UserName,
                "@r", c.Session.Role.ToString(),
                "@q", question,
                "@ctx", pageCtx == "" ? (object)DBNull.Value : pageCtx);

            return new Dictionary<string, object>
            {
                { "id", Convert.ToInt64(idObj) },
                { "threadId", tid.ToString() },
                { "usedToday", usedToday + 1 },
                { "limitToday", limitToday }
            };
        }

        static object ChatHistory(Ctx c)
        {
            if (c.Session.Role < ChatMinRole())
                throw new ApiException(403, "Tài khoản không có quyền sử dụng Trợ lý AI.");
            int limitToday = SysSettings.Int("agentChatPerUserDaily");
            bool enabled = SysSettings.Int("agentChatDailyTokens") > 0;
            if (!HasChatTable())
            {
                return new Dictionary<string, object>
                {
                    { "installed", false },
                    { "items", new object[0] },
                    { "workerRunning", false },
                    { "usedToday", 0 },
                    { "limitToday", limitToday },
                    { "enabled", enabled }
                };
            }

            int usedToday = Convert.ToInt32(Sql.Scalar(
                "SELECT COUNT(*) FROM dbo.AgentChat WHERE UserName = @u AND CreatedAt >= CAST(CAST(SYSDATETIME() AS date) AS datetime2(0))",
                "@u", c.Session.UserName) ?? 0);
            string tidRaw = (c.Q("threadId") ?? "").Trim();
            object items = new object[0];
            if (tidRaw != "")
            {
                Guid tid;
                if (!Guid.TryParse(tidRaw, out tid))
                    throw new ApiException(400, "Mã hội thoại không hợp lệ.");
                long afterId = 0;
                long.TryParse(c.Q("afterId"), out afterId);
                items = Sql.Query(
                    "SELECT TOP (100) Id, ThreadId, Question, Answer, Status, ErrorText, CreatedAt, AnsweredAt " +
                    "FROM dbo.AgentChat WHERE ThreadId = @tid AND UserName = @u AND Id > @after ORDER BY Id ASC",
                    "@tid", tid,
                    "@u", c.Session.UserName,
                    "@after", afterId);
            }
            return new Dictionary<string, object>
            {
                { "installed", true },
                { "items", items },
                { "workerRunning", IsWorkerRunning() },
                { "usedToday", usedToday },
                { "limitToday", limitToday },
                { "enabled", enabled }
            };
        }

        static object ChatThreads(Ctx c)
        {
            if (c.Session.Role < ChatMinRole())
                throw new ApiException(403, "Tài khoản không có quyền sử dụng Trợ lý AI.");
            if (!HasChatTable())
                return new Dictionary<string, object> { { "installed", false }, { "threads", new object[0] } };

            var threads = Sql.Query(
                "WITH g AS (" +
                "  SELECT ThreadId, COUNT(*) AS MessageCount, MIN(CreatedAt) AS CreatedAt, MAX(CreatedAt) AS LastAt, MIN(Id) AS FirstId " +
                "  FROM dbo.AgentChat WHERE UserName = @u GROUP BY ThreadId" +
                ") " +
                "SELECT TOP (10) g.ThreadId, c.Question AS FirstQuestion, g.MessageCount, g.CreatedAt, g.LastAt " +
                "FROM g JOIN dbo.AgentChat c ON c.Id = g.FirstId " +
                "ORDER BY g.LastAt DESC, g.FirstId DESC",
                "@u", c.Session.UserName);
            return new Dictionary<string, object> { { "installed", true }, { "threads", threads } };
        }
    }
}
