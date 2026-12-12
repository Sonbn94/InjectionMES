using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Quản lý hạn mức (OcrQuota), xoay vòng API key và fallback model cho MoldTagOcrApi.</summary>
    internal static partial class MoldTagOcrApi
    {
        static class OcrQuota
        {
            static readonly object _lock = new object();
            static bool _loaded;
            static string _day = "";
            static string _month = "";
            static readonly Dictionary<string, int> _count = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            static readonly HashSet<string> _out = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            static readonly Dictionary<string, Queue<DateTime>> _recent = new Dictionary<string, Queue<DateTime>>(StringComparer.OrdinalIgnoreCase);
            static readonly Dictionary<string, DateTime> _cool = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            static readonly Dictionary<string, double> _spend = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            static double _spendDay;
            static long _tokIn, _tokOut;

            public static string QuotaDay()
            {
                try
                {
                    var tz = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
                    return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                catch { return DateTime.UtcNow.AddHours(-8).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            }

            public static DateTime NextReset()
            {
                try
                {
                    var tz = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
                    DateTime pacNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
                    DateTime pacNext = DateTime.SpecifyKind(pacNow.Date.AddDays(1), DateTimeKind.Unspecified);
                    return TimeZoneInfo.ConvertTime(pacNext, tz, TimeZoneInfo.Local);
                }
                catch { return DateTime.UtcNow.AddHours(-8).Date.AddDays(1).AddHours(8).ToLocalTime(); }
            }

            static void LoadLocked()
            {
                try
                {
                    var raw = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'OcrUsage'") as string;
                    if (string.IsNullOrWhiteSpace(raw)) return;
                    var d = MiniJson.Parse(raw) as Dictionary<string, object>;
                    if (d == null) return;
                    string day = MiniJson.Str(d, "day", "") ?? "";
                    if (string.IsNullOrEmpty(day)) return;
                    _day = day;
                    string month = MiniJson.Str(d, "month", "") ?? "";
                    if (string.IsNullOrEmpty(month) && day.Length >= 7) month = day.Substring(0, 7);
                    _month = month;
                    var cnt = MiniJson.Obj(d, "count");
                    if (cnt != null)
                        foreach (var kv in cnt)
                        {
                            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                            try { int v = Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture); if (v > 0) _count[kv.Key] = v; }
                            catch { }
                        }
                    var outArr = MiniJson.Arr(d, "out");
                    if (outArr != null)
                        foreach (var item in outArr)
                        {
                            string p = item == null ? "" : Convert.ToString(item, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrEmpty(p)) _out.Add(p);
                        }
                    var sp = MiniJson.Obj(d, "spend");
                    if (sp != null)
                        foreach (var kv in sp)
                        {
                            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                            try { double v = Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture); if (v > 0) _spend[kv.Key] = v; }
                            catch { }
                        }
                    object o;
                    if (d.TryGetValue("spendDay", out o) && o != null) { try { double v = Convert.ToDouble(o, CultureInfo.InvariantCulture); if (v > 0) _spendDay = v; } catch { } }
                    if (d.TryGetValue("tokIn", out o) && o != null) { try { long v = Convert.ToInt64(o, CultureInfo.InvariantCulture); if (v > 0) _tokIn = v; } catch { } }
                    if (d.TryGetValue("tokOut", out o) && o != null) { try { long v = Convert.ToInt64(o, CultureInfo.InvariantCulture); if (v > 0) _tokOut = v; } catch { } }
                }
                catch (Exception ex) { Program.Log("OCR quota load lỗi: " + ex.Message); }
            }

            static void SaveLocked()
            {
                try
                {
                    var cntObj = new Dictionary<string, object>(_count.Count);
                    foreach (var kv in _count) cntObj[kv.Key] = kv.Value;
                    var outList = _out.Cast<object>().ToList();
                    var spObj = new Dictionary<string, object>(_spend.Count);
                    foreach (var kv in _spend) spObj[kv.Key] = kv.Value;
                    string json = Json.Write(Json.Obj(
                        "day", _day, "count", cntObj, "out", outList,
                        "month", _month, "spend", spObj, "spendDay", _spendDay,
                        "tokIn", _tokIn, "tokOut", _tokOut));
                    // 03/12/2026 (D4.3): chỉ chụp bản sao JSON trong lock _lock; ghi SQL ở luồng khác (không giữ lock toàn cục khi chờ SQL). seq chống ghi chồng sai thứ tự.
                    long seq = ++_saveSeq;
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => WriteUsage(json, seq));
                }
                catch (Exception ex) { Program.Log("OCR quota save lỗi: " + ex.Message); }
            }

            static long _saveSeq, _writtenSeq;
            static readonly object _writeLock = new object();
            static void WriteUsage(string json, long seq)
            {
                lock (_writeLock)
                {
                    if (seq < _writtenSeq) return;          // đã ghi bản mới hơn
                    _writtenSeq = seq;
                    try
                    {
                        Sql.Exec(
                            "IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL BEGIN " +
                            "UPDATE dbo.WebSetting SET Value = @v, UpdatedBy = N'OcrQuota', UpdatedAt = SYSDATETIME() WHERE Name = N'OcrUsage'; " +
                            "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedBy) VALUES (N'OcrUsage', @v, N'OcrQuota'); " +
                            "END",
                            "@v", json);
                    }
                    catch (Exception ex) { Program.Log("OCR quota save lỗi: " + ex.Message); }
                }
            }

            static void EnsureDayLocked()
            {
                if (!_loaded) { _loaded = true; LoadLocked(); }
                string today = QuotaDay();
                string curMonth = today.Length >= 7 ? today.Substring(0, 7) : "";
                bool changed = false;
                if (!string.Equals(_day, today, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(_day) && (_count.Count > 0 || _out.Count > 0 || _spendDay > 0 || _tokIn > 0 || _tokOut > 0))
                        changed = true;
                    _day = today;
                    _count.Clear();
                    _out.Clear();
                    _cool.Clear();
                    _spendDay = 0;
                    _tokIn = 0;
                    _tokOut = 0;
                }
                if (!string.Equals(_month, curMonth, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(_month) && _spend.Count > 0) changed = true;
                    _month = curMonth;
                    _spend.Clear();
                }
                if (changed) SaveLocked();
            }

            static bool OverBudgetLocked()
            {
                double budget = SysSettings.Num("moldOcrBudgetUsd");
                if (budget <= 0) return false;
                double total = 0;
                foreach (var kv in _spend) total += kv.Value;
                return total >= budget;
            }

            /// <summary>Bỏ dấu "hết hạn mức hôm nay" / tạm nghỉ của mọi cặp thuộc 1 key (VD vừa bật thanh toán cho key).</summary>
            public static void ResetKey(string keyId)
            {
                if (string.IsNullOrEmpty(keyId)) return;
                string pre = keyId + "|";
                lock (_lock)
                {
                    EnsureDayLocked();
                    int n = _out.RemoveWhere(p => p.StartsWith(pre, StringComparison.OrdinalIgnoreCase));
                    foreach (var k in _cool.Keys.Where(p => p.StartsWith(pre, StringComparison.OrdinalIgnoreCase)).ToList()) _cool.Remove(k);
                    if (n > 0) SaveLocked();
                }
            }

            public static bool OverBudget()
            {
                lock (_lock)
                {
                    EnsureDayLocked();
                    return OverBudgetLocked();
                }
            }

            public static string Pick(List<string> pairs, bool useReserve, ISet<string> paidPairs = null)
            {
                if (pairs == null || pairs.Count == 0) return null;
                lock (_lock)
                {
                    EnsureDayLocked();
                    DateTime now = DateTime.UtcNow, cutoff = now.AddSeconds(-60);
                    int limit = Math.Max(0, SysSettings.Int("moldOcrDailyLimit"));
                    int reserve = Math.Max(0, SysSettings.Int("moldOcrReserve"));
                    int rpm = Math.Max(0, SysSettings.Int("moldOcrRpm"));
                    bool overBudget = OverBudgetLocked();
                    foreach (string p in pairs)
                    {
                        if (string.IsNullOrEmpty(p) || _out.Contains(p)) continue;
                        bool isPaid = paidPairs != null && paidPairs.Contains(p);
                        if (isPaid && overBudget) continue;
                        DateTime coolUntil;
                        if (_cool.TryGetValue(p, out coolUntil)) { if (coolUntil > now) continue; _cool.Remove(p); }
                        if (!isPaid)
                        {
                            if (limit > 0)
                            {
                                int used;
                                _count.TryGetValue(p, out used);
                                if (used >= limit - (useReserve ? 0 : reserve)) continue;
                            }
                            if (rpm > 0)
                            {
                                Queue<DateTime> q;
                                if (_recent.TryGetValue(p, out q))
                                {
                                    while (q.Count > 0 && q.Peek() <= cutoff) q.Dequeue();
                                    if (q.Count >= rpm) continue;
                                }
                            }
                        }
                        return p;
                    }
                    return null;
                }
            }

            public static void Used(string pair, long inTok, long outTok, bool paid)
            {
                if (string.IsNullOrEmpty(pair)) return;
                lock (_lock)
                {
                    EnsureDayLocked();
                    _cool.Remove(pair);
                    int c;
                    _count.TryGetValue(pair, out c);
                    _count[pair] = c + 1;
                    DateTime now = DateTime.UtcNow, cutoff = now.AddSeconds(-60);
                    Queue<DateTime> q;
                    if (!_recent.TryGetValue(pair, out q)) { q = new Queue<DateTime>(); _recent[pair] = q; }
                    while (q.Count > 0 && q.Peek() <= cutoff) q.Dequeue();
                    q.Enqueue(now);
                    if (inTok > 0) _tokIn += inTok;
                    if (outTok > 0) _tokOut += outTok;
                    if (paid)
                    {
                        double pIn = Math.Max(0, SysSettings.Num("moldOcrPriceIn"));
                        double pOut = Math.Max(0, SysSettings.Num("moldOcrPriceOut"));
                        double usd = (Math.Max(0L, inTok) / 1000000.0) * pIn + (Math.Max(0L, outTok) / 1000000.0) * pOut;
                        if (usd > 0)
                        {
                            int sep = pair.IndexOf('|');
                            string keyId = sep > 0 ? pair.Substring(0, sep) : pair;
                            double cur;
                            _spend.TryGetValue(keyId, out cur);
                            _spend[keyId] = cur + usd;
                            _spendDay += usd;
                        }
                    }
                    SaveLocked();
                }
            }

            public static void Quota(string pair, string googleMsg)
            {
                if (string.IsNullOrEmpty(pair)) return;
                lock (_lock)
                {
                    EnsureDayLocked();
                    bool isDay = !string.IsNullOrEmpty(googleMsg) &&
                        (googleMsg.IndexOf("per day", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         googleMsg.IndexOf("PerDay", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         googleMsg.IndexOf("requests_per_day", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (isDay) { if (_out.Add(pair)) SaveLocked(); }
                    else _cool[pair] = DateTime.UtcNow.AddSeconds(60);
                }
            }

            public static void Cool(string pair, int sec)
            {
                if (string.IsNullOrEmpty(pair) || sec <= 0) return;
                lock (_lock)
                {
                    EnsureDayLocked();
                    DateTime until = DateTime.UtcNow.AddSeconds(sec), cur;
                    if (!_cool.TryGetValue(pair, out cur) || until > cur) _cool[pair] = until;
                }
            }

            public static object Snapshot(List<OcrKey> keys, List<string> models)
            {
                lock (_lock)
                {
                    EnsureDayLocked();
                    DateTime now = DateTime.UtcNow;
                    int limit = Math.Max(0, SysSettings.Int("moldOcrDailyLimit"));
                    int reserve = Math.Max(0, SysSettings.Int("moldOcrReserve"));
                    double budget = Math.Max(0, SysSettings.Num("moldOcrBudgetUsd"));
                    double spendMonth = 0;
                    foreach (var kv in _spend) spendMonth += kv.Value;
                    bool overBudget = OverBudgetLocked();
                    var rows = new List<object>();
                    if (keys != null && models != null)
                        foreach (var k in keys)
                        {
                            string tail = Tail(k.Key);
                            double keySpend;
                            _spend.TryGetValue(k.Id ?? "", out keySpend);
                            double keySpendRounded = Math.Round(keySpend, 4);
                            foreach (string m in models)
                            {
                                string pair = k.Id + "|" + m;
                                int used; _count.TryGetValue(pair, out used);
                                DateTime coolUntil; bool cool = false;
                                if (_cool.TryGetValue(pair, out coolUntil)) { if (coolUntil > now) cool = true; else _cool.Remove(pair); }
                                rows.Add(Json.Obj("keyId", k.Id, "label", k.Label, "tail", tail, "paid", k.Paid, "spend", keySpendRounded, "model", m, "used", used, "out", _out.Contains(pair), "cool", cool));
                            }
                        }
                    return Json.Obj(
                        "day", _day,
                        "month", _month,
                        "resetAt", NextReset().ToString("HH:mm dd/MM", CultureInfo.InvariantCulture),
                        "limit", limit,
                        "reserve", reserve,
                        "spendMonth", Math.Round(spendMonth, 4),
                        "spendDay", Math.Round(_spendDay, 4),
                        "budget", budget,
                        "overBudget", overBudget,
                        "tokIn", _tokIn,
                        "tokOut", _tokOut,
                        "rows", rows.ToArray());
                }
            }
        }

        class OcrPair { public OcrKey Key; public string Model; }

        static List<string> OcrModels(OcrOptions opt)
        {
            var models = new List<string>();
            if (!string.IsNullOrWhiteSpace(opt.Model)) models.Add(opt.Model.Trim());
            bool isGemini = string.Equals(opt.Engine, "gemini", StringComparison.OrdinalIgnoreCase);
            bool isClaude = string.Equals(opt.Engine, "claude", StringComparison.OrdinalIgnoreCase);
            if (isGemini || isClaude)
            {
                string fb = SysSettings.Text("moldOcrFallbackModels") ?? "";
                foreach (string part in fb.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string m = part.Trim();
                    if (m == "") continue;
                    bool looksClaude = m.StartsWith("claude-", StringComparison.OrdinalIgnoreCase);
                    if ((isClaude && !looksClaude) || (isGemini && looksClaude)) continue;
                    if (!models.Any(x => x.Equals(m, StringComparison.OrdinalIgnoreCase)))
                        models.Add(m);
                }
            }
            if (models.Count == 0) models.Add(opt.Model ?? "");
            return models;
        }

        /// <summary>Gọi OCR, đo thời gian, ghi log; Gemini / Claude xoay vòng cặp (API key × model) theo hạn mức ngày/phút và trần chi phí tháng.</summary>
        static OcrRawResult RecognizeLogged(IMoldTagOcrProvider provider, byte[] jpeg, OcrOptions opt, string prompt, string what, out string modelUsed, out long ms)
        {
            bool isGemini = string.Equals(opt.Engine, "gemini", StringComparison.OrdinalIgnoreCase);
            bool isClaude = string.Equals(opt.Engine, "claude", StringComparison.OrdinalIgnoreCase);
            if (!isGemini && !isClaude)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    OcrRawResult res = provider.Recognize(jpeg, opt, prompt);
                    ms = sw.ElapsedMilliseconds;
                    modelUsed = opt.Model ?? "";
                    Program.Log("OCR " + what + ": " + ms + " ms · " + modelUsed);
                    return res;
                }
                catch (Exception ex)
                {
                    Program.Log("OCR " + what + " lỗi (" + (opt.Model ?? "") + ", " + sw.ElapsedMilliseconds + " ms): " + Cut(ex.Message ?? "", 300));
                    throw;
                }
            }

            var keys = KeysForEngine(opt.Engine, LoadApiKeys());
            if (keys.Count == 0)
            {
                if (isClaude)
                    throw new ApiException(400, "Chưa cấu hình Claude API Key. Quản trị vào Hệ thống → Cài đặt hệ thống (chip OCR) để nhập API Key (sk-ant-...) hoặc cấu hình biến môi trường MES_AGENT_LLM_API_KEY trên server.");
                throw new ApiException(400, "Chưa cấu hình Gemini API Key. Quản trị vào Hệ thống → Cài đặt hệ thống (chip OCR) để nhập API Key (hoặc chuyển sang bộ OCR khác).");
            }

            var models = OcrModels(opt);
            var pairs = new List<string>();
            var pairMap = new Dictionary<string, OcrPair>(StringComparer.OrdinalIgnoreCase);
            var paidPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paidKeys = keys.Where(k => k.Paid).ToList();
            var freeKeys = keys.Where(k => !k.Paid).ToList();
            foreach (string m in models)
                foreach (var k in paidKeys)
                {
                    string pair = k.Id + "|" + m;
                    if (!pairMap.ContainsKey(pair)) { pairs.Add(pair); pairMap[pair] = new OcrPair { Key = k, Model = m }; paidPairs.Add(pair); }
                }
            foreach (string m in models)
                foreach (var k in freeKeys)
                {
                    string pair = k.Id + "|" + m;
                    if (!pairMap.ContainsKey(pair)) { pairs.Add(pair); pairMap[pair] = new OcrPair { Key = k, Model = m }; }
                }

            bool overBudget = paidKeys.Count > 0 && OcrQuota.OverBudget();
            if (overBudget)
            {
                if (freeKeys.Count == 0)
                {
                    double budget = SysSettings.Num("moldOcrBudgetUsd");
                    throw new ApiException(429, "Chi phí AI OCR tháng này đã chạm trần $" + budget.ToString("0.##", CultureInfo.InvariantCulture) + " – hãy tăng trần trong Cài đặt hệ thống hoặc đổi sang bộ OCR khác.");
                }
                Program.Log("OCR: đã chạm trần chi phí tháng – chỉ dùng key miễn phí");
            }

            string firstPair = pairs.Count > 0 ? pairs[0] : null;
            var remaining = new List<string>(pairs);
            var totalSw = Stopwatch.StartNew();
            bool busy = false;
            bool hadBadKey = false;
            bool badReply = false;
            const int MaxTotalMs = 90000;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (i > 0 && totalSw.ElapsedMilliseconds >= MaxTotalMs)
                {
                    Program.Log("OCR " + what + ": dừng xoay vòng sau " + totalSw.ElapsedMilliseconds + " ms (chạm trần 90 s)");
                    break;
                }
                string p = OcrQuota.Pick(remaining, false, paidPairs) ?? OcrQuota.Pick(remaining, true, paidPairs);
                if (p == null) break;
                remaining.Remove(p);

                var info = pairMap[p];
                var key = info.Key;
                string m = info.Model;
                int leftMs = (int)Math.Max(5000, MaxTotalMs - totalSw.ElapsedMilliseconds);
                var o2 = new OcrOptions
                {
                    Engine = opt.Engine,
                    Model = m,
                    Endpoint = opt.Endpoint,
                    ApiKey = key.Key,
                    TimeoutMs = Math.Min(opt.TimeoutMs, leftMs)
                };
                var sw = Stopwatch.StartNew();
                try
                {
                    OcrRawResult res = provider.Recognize(jpeg, o2, prompt);
                    OcrQuota.Used(p, res.InTok, res.OutTok, key.Paid);
                    ms = totalSw.ElapsedMilliseconds;
                    modelUsed = m;
                    bool isFallback = !string.Equals(p, firstPair, StringComparison.OrdinalIgnoreCase);
                    Program.Log("OCR " + what + ": " + sw.ElapsedMilliseconds + " ms · " + m + " · " + key.Label + (isFallback ? " (dự phòng)" : "") + " · " + res.InTok + "+" + res.OutTok + " tok" + (key.Paid ? " · trả phí" : ""));
                    return res;
                }
                catch (OcrQuotaException qe)
                {
                    long attemptMs = sw.ElapsedMilliseconds;
                    OcrQuota.Quota(p, qe.Message);
                    Program.Log("OCR " + what + ": " + m + " (" + key.Label + ") hết hạn mức (429) sau " + attemptMs + " ms: " + Cut(Regex.Replace(qe.Message ?? "", @"\s+", " "), 700));
                }
                catch (Exception ex)
                {
                    long attemptMs = sw.ElapsedMilliseconds;
                    string msg = ex.Message ?? "";
                    bool badKey = msg.IndexOf("API key", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  msg.IndexOf("API_KEY", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  msg.IndexOf("PERMISSION_DENIED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  msg.IndexOf("authentication_error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  msg.IndexOf("invalid x-api-key", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  msg.IndexOf("(401)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  msg.IndexOf("(403)", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (badKey)
                    {
                        hadBadKey = true;
                        foreach (var kv in pairMap)
                            if (string.Equals(kv.Value.Key.Id, key.Id, StringComparison.OrdinalIgnoreCase))
                                OcrQuota.Cool(kv.Key, 600);
                        Program.Log("OCR " + what + ": key " + key.Label + " " + Tail(key.Key) + " bị từ chối: " + Cut(Regex.Replace(msg, @"\s+", " "), 300));
                        continue;
                    }
                    if (msg.IndexOf("(529)", StringComparison.Ordinal) >= 0 || msg.IndexOf("overloaded_error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        msg.IndexOf("(503)", StringComparison.Ordinal) >= 0 || msg.IndexOf("(500)", StringComparison.Ordinal) >= 0 || msg.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        msg.IndexOf("(502)", StringComparison.Ordinal) >= 0 || msg.IndexOf("connection was closed", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("Unable to connect", StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // Nhà cung cấp AI quá tải / hết giờ chờ → nghỉ cặp này 60 s, thử cặp kế tiếp
                        OcrQuota.Cool(p, 60);
                        busy = true;
                        Program.Log("OCR " + what + ": " + m + " (" + key.Label + ") tạm lỗi sau " + attemptMs + " ms – thử cặp khác: " + Cut(Regex.Replace(msg, @"\s+", " "), 200));
                        continue;
                    }
                    if (msg.IndexOf("(404)", StringComparison.Ordinal) >= 0 || msg.IndexOf("not_found_error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // model không còn / sai tên → bỏ model này hết ngày (mọi key), thử cặp kế tiếp
                        foreach (var kv in pairMap)
                            if (string.Equals(kv.Value.Model, m, StringComparison.OrdinalIgnoreCase)) OcrQuota.Quota(kv.Key, "model not found per day");
                        Program.Log("OCR " + what + ": model " + m + " không dùng được (404) – bỏ qua hôm nay: " + Cut(Regex.Replace(msg, @"\s+", " "), 300));
                        continue;
                    }
                    if (ex is FormatException)
                    {
                        badReply = true;
                        Program.Log("OCR " + what + ": " + m + " (" + key.Label + ") trả kết quả không đọc được sau " + attemptMs + " ms – thử cặp khác: " + Cut(Regex.Replace(msg, @"\s+", " "), 200));
                        continue;
                    }
                    Program.Log("OCR " + what + " lỗi (" + m + ", " + attemptMs + " ms): " + Cut(msg, 300));
                    throw;
                }
            }

            ms = totalSw.ElapsedMilliseconds;
            modelUsed = "";
            if (badReply && !busy && !hadBadKey)
                throw new ApiException(502, "AI trả kết quả không đọc được – bấm Đọc lại OCR hoặc nhập tay.");
            if (busy)
                throw new ApiException(503, isClaude
                    ? "Máy chủ AI của Anthropic (Claude) đang quá tải – hãy nhập tay hoặc bấm Đọc lại OCR sau ít phút."
                    : "Máy chủ AI của Google đang quá tải – hãy nhập tay hoặc bấm Đọc lại OCR sau ít phút.");
            if (hadBadKey)
                throw new ApiException(502, isClaude
                    ? "Claude API Key bị từ chối hoặc không hợp lệ – Quản trị kiểm tra lại key trong Cài đặt OCR."
                    : "Gemini API Key bị từ chối hoặc không hợp lệ – Quản trị kiểm tra lại key trong Cài đặt OCR.");
            if (isClaude)
                throw new ApiException(429, "Claude API đang tạm hết hạn mức hoặc hết tín dụng – hãy nhập tay hoặc kiểm tra lại trong Cài đặt OCR.");
            throw new ApiException(429, "AI đọc ảnh đã hết hạn mức miễn phí hôm nay của mọi API key / model (tự mở lại lúc " + OcrQuota.NextReset().ToString("HH:mm", CultureInfo.InvariantCulture) + ") – hãy nhập tay. Quản trị có thể thêm API key trong Cài đặt OCR.");
        }
    }
}
