using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Trang Hệ thống → Cài đặt hệ thống (26/11/2026). Khai báo tuỳ chọn: InjectionCollector\Core\SysSettings.cs (dùng chung với Collector).
    /// Lưu dbo.WebSetting 'System' (JSON chỉ chứa khoá đã đổi khỏi mặc định). Trình duyệt lấy ngưỡng hiển thị qua /api/system/ui.
    /// </summary>
    internal static class SystemApi
    {
        public static void Register(WebServer w)
        {
            SysSettings.Loader = () => Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'System'") as string;
            w.Map("GET", "/api/system/ui", Role.Viewer, c => SysSettings.Current(true));
            w.Map("GET", "/api/system/settings", Role.Admin, Get);
            w.Map("POST", "/api/system/settings", Role.Admin, Save);
        }

        static object Get(Ctx c)
        {
            var saved = Saved();
            var defs = SysSettings.Defs.Select(d => (object)Json.Obj("key", d.Key, "group", d.Group, "label", d.Label, "type", d.Type, "unit", d.Unit, "hint", d.Hint,
                "def", d.Type == "text" ? (object)d.DefText : d.Type == "bool" ? (object)(d.Def >= 0.5) : d.Def, "min", d.Min, "max", d.Max, "applies", d.Applies,
                "changed", saved.ContainsKey(d.Key))).ToList();
            return Json.Obj("defs", defs, "values", SysSettings.Current(false));
        }

        static Dictionary<string, object> Saved()
        {
            try
            {
                var s = Sql.Scalar("SELECT Value FROM dbo.WebSetting WHERE Name = N'System'") as string;
                return (string.IsNullOrEmpty(s) ? null : MiniJson.Parse(s) as Dictionary<string, object>) ?? new Dictionary<string, object>();
            }
            catch { return new Dictionary<string, object>(); }
        }

        static object Save(Ctx c)
        {
            object vo; var vals = c.Body.TryGetValue("values", out vo) ? vo as Dictionary<string, object> : null;
            if (vals == null) throw new ApiException(400, "Thiếu dữ liệu cài đặt.");
            var saved = Saved(); var changes = new List<string>();
            var changedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in vals)
            {
                var d = SysSettings.Defs.FirstOrDefault(x => x.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                if (d == null) continue;
                object nv;
                if (kv.Value == null || (kv.Value is string && ((string)kv.Value).Trim() == "" && d.Type != "text")) nv = null;   // trống = về mặc định
                else if (d.Type == "bool") nv = kv.Value is bool ? kv.Value : (object)(Convert.ToString(kv.Value) == "true");
                else if (d.Type == "text")
                {
                    string t = Convert.ToString(kv.Value).Trim(); if (t.Length > 4000) throw new ApiException(400, d.Label + ": quá dài.");
                    nv = t == "" || t == d.DefText ? null : t;
                }
                else
                {
                    double x;
                    if (!double.TryParse(Convert.ToString(kv.Value, CultureInfo.InvariantCulture).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out x))
                        throw new ApiException(400, d.Label + ": không phải số.");
                    if (x < d.Min || x > d.Max) throw new ApiException(400, d.Label + ": phải từ " + d.Min.ToString(CultureInfo.InvariantCulture) + " đến " + d.Max.ToString(CultureInfo.InvariantCulture) + " " + d.Unit + ".");
                    if (d.Type == "int" && Math.Abs(x - Math.Round(x)) > 1e-9) throw new ApiException(400, d.Label + ": phải là số nguyên.");
                    nv = Math.Abs(x - d.Def) < 1e-9 ? null : (object)x;
                }
                if (nv is bool && ((bool)nv ? 1 : 0) == (int)d.Def) nv = null;
                object old; bool had = saved.TryGetValue(d.Key, out old);
                string oldS = had ? Json.Write(old) : "mặc định", newS = nv == null ? "mặc định" : Json.Write(nv);
                if (oldS == newS) continue;
                if (nv == null) saved.Remove(d.Key); else saved[d.Key] = nv;
                changes.Add(d.Key == "kakaoUploadKey" ? d.Key + ": (đã đổi)" : d.Key + ": " + oldS + " → " + newS);
                changedKeys.Add(d.Key);
            }
            // ràng buộc giữa các cặp ngưỡng
            Func<string, double> V = k => { object o; return saved.TryGetValue(k, out o) && o != null ? Convert.ToDouble(o, CultureInfo.InvariantCulture) : SysSettings.Def(k).Def; };
            if (V("oeeWarnPct") > V("oeeGoodPct")) throw new ApiException(400, "OEE cảnh báo phải nhỏ hơn hoặc bằng OEE đạt.");
            if (V("moldChangeWarnMin") > V("moldChangeBadMin")) throw new ApiException(400, "Thời gian thay khuôn vàng phải nhỏ hơn đỏ.");
            if (V("smedTier1MaxTon") >= V("smedTier2MaxTon")) throw new ApiException(400, "Mốc lực kẹp Máy nhỏ phải nhỏ hơn mốc Máy trung.");
            if (V("cycAutoMinDropPct") >= V("cycAutoMaxDropPct")) throw new ApiException(400, "Tự động áp chuẩn: mức giảm tối thiểu phải nhỏ hơn mức chặn nhiễu tối đa.");
            if (changes.Count > 0)
            {
                string json = Json.Write(saved);
                Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'System'; " +
                         "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'System', @v, SYSDATETIME(), @u);", "@v", json, "@u", c.Session.UserName);
                SysSettings.Invalidate();
                WorkCalendar.Invalidate();
                c.Audit("Cài đặt hệ thống", string.Join("; ", changes).Length > 1000 ? string.Join("; ", changes).Substring(0, 1000) : string.Join("; ", changes));
                // Đổi tuỳ chọn OEE / ngày nghỉ → tính lại OEE ca & Shot theo giờ ngay
                string[] oeeKeys = { "sundayDayOff", "sundayNightOff", "holidayAutoOvertime", "holidayOtMinMin", "holidayOtMinShots", "holidayOtHourMinMin", "dtIncludeOffline", "dtInheritMaxDays" };
                if (oeeKeys.Any(k => changedKeys.Contains(k)))
                {
                    int days = Math.Max(1, SysSettings.Int("holidayRecalcDays"));
                    AnalysisApi.RecalcOee(DateTime.Today.AddDays(-(days - 1)), DateTime.Today);
                }
                // Đổi tuỳ chọn MES Agent → đồng bộ ngay sang MesAgent\config.json (Worker tự nạp nóng sau ~12s)
                if (changedKeys.Any(k => k.StartsWith("agent", StringComparison.OrdinalIgnoreCase) || k.StartsWith("alert_", StringComparison.OrdinalIgnoreCase) || k == "condStableShots"))
                    AgentApi.SyncConfigFromSettings();
            }
            return Get(c);
        }
    }
}
