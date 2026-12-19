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
    /// <summary>
    /// Chức năng chụp ảnh tag khuôn để tự động đọc thông tin và thêm mới / cập nhật khuôn (30/11/2026).
    /// Thiết kế mở qua IMoldTagOcrProvider để đổi bộ OCR trong Cài đặt hệ thống:
    ///   - gemini        : Gemini Vision API (mặc định, độ chính xác cao trên tem kim loại xoay/chói)
    ///   - openai_compat : API chuẩn OpenAI Vision (Ollama, LM Studio, vLLM chạy 100% offline trên server)
    ///   - local_cmd     : gọi lệnh/script OCR offline nội bộ trên server (PaddleOCR / EasyOCR / Python...)
    ///   - winocr        : Windows.Media.Ocr tích hợp sẵn trên Windows (fallback offline không cần cài thêm)
    /// API Key được mã hóa DPAPI (LocalMachine) lưu trong dbo.WebSetting (Name = 'MoldOcrKey'), không bao giờ trả về web.
    /// </summary>
    internal static partial class MoldTagOcrApi
    {
        static readonly byte[] KeyEntropy = Encoding.UTF8.GetBytes("InjectionMES.MoldTagOcr.2026");

        const string SystemPrompt =
            "You extract structured data from an injection mold metal nameplate/tag photo (e.g. Samsung Electronics Mobile eXperience Business mold tag, which may be rotated 90 degrees or photographed at an angle). " +
            "Return ONLY a valid JSON object (no markdown fences, no commentary) with these exact keys (use empty string \"\" if a field is not present or unreadable): " +
            "{\"model\":\"\",\"item\":\"\",\"assetCode\":\"\",\"editionCav\":\"\",\"moldNo\":\"\",\"cavity\":null,\"madeDate\":\"\",\"weightKg\":null,\"sizeMm\":\"\",\"partCode\":\"\"}. " +
            "Field mapping rules: " +
            "model = Model Name (e.g. SM-A186B, SM-S928U, XE960XSAA, EF-BX620); " +
            "item = Part Name (e.g. CASE REAR (5.0-6.9\"), COVER_SPEN, BRACKET MTS); " +
            "assetCode = Asset No. (e.g. J47419, H96145, R2459277); " +
            "editionCav = exact Edition / Cav. text so moldNo and cavity can be verified (e.g. #16 / 1*1*2 (S*F*C), V1/#15/1X4X1); " +
            "moldNo = digits after # in Edition/Cav without # (e.g. 16, 15, 4); " +
            "cavity = integer cavity count computed from S*F*C or A*B*C (e.g. 1*1*2 -> 2, 1X4X1 -> 4, 1X1X32 -> 32); " +
            "madeDate = Date(Y/M) formatted as YYYY/MM (e.g. 2026/11); " +
            "weightKg = numeric Weight in kg without unit (e.g. 936.0, 160); " +
            "sizeMm = Size (mm) (e.g. 400.0 x 550.0 x 575.2); " +
            "partCode = Code No. if present (e.g. GH61-22733A016).";

        const string CounterPrompt =
            "You read the shot counter value and locate the numeric display window on an injection mold counter photo (mechanical counter like PROGRESSIVE/PRACTICABLE/HASCO or LCD counter like ShotLine/Samsung Digital Shot Counter). " +
            "Return ONLY a valid JSON object (no markdown fences, no commentary) with these exact keys: " +
            "{\"value\":null,\"raw\":\"\",\"box\":null,\"quad\":null,\"serial\":\"\"}. " +
            "Rules: " +
            "value = integer shot count read from the counter display (e.g. 280423 for \"0280423\"), or null if unreadable; " +
            "raw = exact digits string shown on the display keeping leading zeros (e.g. \"0280423\"); " +
            "box = tight bounding box [ymin, xmin, ymax, xmax] normalized 0..1000 tight around the digit cells only, or null if not found; " +
            "quad = the 4 corners of ONLY the digit area (the row of digit cells, excluding frame, labels, icons) as [[x,y],[x,y],[x,y],[x,y]] normalized 0..1000 in order top-left, top-right, bottom-right, bottom-left of the digits as they read (follow the display's tilt/perspective, not the image axes), or null; " +
            "serial = counter serial printed next to the LCD if visible (e.g. CSC2539J80252), else \"\"." +
            " Read EVERY digit cell of the display from left to right and never drop the rightmost digit: LCD counters usually show 7 digits (e.g. \"0186221\"); on mechanical counters the rightmost wheel may be rolling between two numbers or be darker – still report one digit for it (the digit occupying the larger part of its window). raw must contain exactly one character per digit cell shown on the display.";

        interface IMoldTagOcrProvider
        {
            string Name { get; }
            OcrRawResult Recognize(byte[] jpegBytes, OcrOptions opt, string prompt);
        }

        class OcrOptions
        {
            public string Engine, Model, Endpoint, ApiKey;
            public int TimeoutMs;
        }

        class OcrRawResult
        {
            public Dictionary<string, object> Fields = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            public string RawText = "";
            public long InTok, OutTok;
        }

        static readonly System.Threading.SemaphoreSlim OcrGate = new System.Threading.SemaphoreSlim(3);

        static bool IsAllowedProviderEndpoint(string engine, string endpoint)
        {
            Uri u;
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out u)) return false;
            if (!string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(engine, "gemini", StringComparison.OrdinalIgnoreCase))
                return string.Equals(u.Host, "generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(engine, "claude", StringComparison.OrdinalIgnoreCase))
                return string.Equals(u.Host, "api.anthropic.com", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        static readonly Dictionary<string, IMoldTagOcrProvider> Providers = new Dictionary<string, IMoldTagOcrProvider>(StringComparer.OrdinalIgnoreCase)
        {
            { "gemini", new GeminiOcrProvider() },
            { "claude", new ClaudeOcrProvider() },
            { "openai_compat", new OpenAiCompatOcrProvider() },
            { "local_cmd", new LocalCmdOcrProvider() },
            { "winocr", new WinOcrProvider() }
        };

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/molds/ocr-config", Role.Engineer, GetConfig);
            w.Map("POST", "/api/molds/ocr-key", Role.Admin, SaveConfig);
            w.Map("POST", "/api/molds/tag-scan", Role.Engineer, TagScan);
            w.Map("POST", "/api/molds/tag-save", Role.Engineer, TagSave);
            w.Map("GET", "/api/molds/tag-photo/{id}", Role.Viewer, TagPhoto);
            w.Map("POST", "/api/moldcounter/ocr", Role.Supervisor, CounterOcr);
            w.Map("POST", "/api/moldstamp/ocr", Role.Supervisor, StampOcr);
            w.Map("GET", "/api/moldcounter/dataset", Role.Admin, ExportCounterDataset);
            MoldStampApi.Register(w);
        }

        // ================================================================== DPAPI cho API Key
        static string ProtectKey(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            return "dp:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), KeyEntropy, DataProtectionScope.LocalMachine));
        }

        static string UnprotectKey(string enc)
        {
            if (string.IsNullOrEmpty(enc) || !enc.StartsWith("dp:")) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(enc.Substring(3)), KeyEntropy, DataProtectionScope.LocalMachine)); }
            catch { return ""; }
        }

        internal class OcrKey { public string Id; public string Label; public string Key; public bool Paid; public string Provider; }

        static string InferKeyProvider(string key, string explicitProvider = null)
        {
            string p = (explicitProvider ?? "").Trim().ToLowerInvariant();
            if (p == "claude" || p == "gemini") return p;
            if (!string.IsNullOrEmpty(key) && key.Trim().StartsWith("sk-ant-", StringComparison.OrdinalIgnoreCase)) return "claude";
            return "gemini";
        }

        static string LoadEnvClaudeKey()
        {
            foreach (string name in new[] { "MES_AGENT_LLM_API_KEY", "ANTHROPIC_API_KEY" })
            {
                string v = Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrWhiteSpace(v))
                {
                    try { v = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine); }
                    catch { v = null; }
                }
                if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            }
            return "";
        }

        static bool ParseBool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            return string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1";
        }

        static string Tail(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length < 8) return "…";
            return "…" + key.Substring(key.Length - 4);
        }

        static List<OcrKey> LoadApiKeys()
        {
            var list = new List<OcrKey>();
            try
            {
                var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'MoldOcrKey'") as string;
                string plain = UnprotectKey(v ?? "");
                if (string.IsNullOrWhiteSpace(plain)) return list;
                string trimmed = plain.Trim();
                if (!trimmed.StartsWith("[", StringComparison.Ordinal))
                {
                    string prov0 = InferKeyProvider(trimmed);
                    list.Add(new OcrKey { Id = "k1", Label = "Key 1", Key = trimmed, Provider = prov0, Paid = prov0 == "claude" });
                    return list;
                }
                var arr = MiniJson.Parse(trimmed) as List<object>;
                if (arr == null) return list;
                int idx = 0;
                foreach (var item in arr)
                {
                    idx++;
                    var d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    string key = (MiniJson.Str(d, "key", "") ?? "").Trim();
                    if (string.IsNullOrEmpty(key)) continue;
                    string id = (MiniJson.Str(d, "id", "") ?? "").Trim();
                    if (string.IsNullOrEmpty(id)) id = "k" + idx;
                    string label = (MiniJson.Str(d, "label", "") ?? "").Trim();
                    if (string.IsNullOrEmpty(label)) label = "Key " + idx;
                    string prov = InferKeyProvider(key, MiniJson.Str(d, "provider", ""));
                    list.Add(new OcrKey { Id = id, Label = Cut(label, 40), Key = key, Paid = ParseBool(d, "paid"), Provider = prov });
                }
            }
            catch { return new List<OcrKey>(); }
            return list;
        }

        static void SaveApiKeys(List<OcrKey> keys, string user)
        {
            if (keys == null || keys.Count == 0)
            {
                SaveApiKey("", user);
                return;
            }
            var arr = new List<object>(keys.Count);
            foreach (var k in keys)
            {
                if (k == null || string.IsNullOrWhiteSpace(k.Key)) continue;
                string prov = InferKeyProvider(k.Key, k.Provider);
                arr.Add(Json.Obj("id", k.Id ?? "", "label", k.Label ?? "", "key", k.Key.Trim(), "paid", k.Paid, "provider", prov));
            }
            if (arr.Count == 0)
            {
                SaveApiKey("", user);
                return;
            }
            SaveApiKey(Json.Write(arr), user);
        }

        static string LoadApiKey()
        {
            var keys = LoadApiKeys();
            return keys.Count > 0 ? keys[0].Key : "";
        }

        static bool HasApiKey()
        {
            try
            {
                var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'MoldOcrKey'") as string;
                return !string.IsNullOrEmpty(v) && v.StartsWith("dp:");
            }
            catch { return false; }
        }

        static void SaveApiKey(string plain, string user)
        {
            string enc = ProtectKey(plain);
            Sql.Exec(
                "IF EXISTS (SELECT 1 FROM dbo.WebSetting WHERE Name = N'MoldOcrKey') " +
                "UPDATE dbo.WebSetting SET Value = @v, UpdatedBy = @u, UpdatedAt = SYSDATETIME() WHERE Name = N'MoldOcrKey' " +
                "ELSE INSERT dbo.WebSetting (Name, Value, UpdatedBy) VALUES (N'MoldOcrKey', @v, @u)",
                "@v", enc, "@u", user ?? "");
        }

        /// <summary>Lệnh OCR nội bộ (engine local_cmd): dòng đầu không rỗng, không bắt đầu bằng '#', của Config\ocr_local_cmd.txt cạnh exe. Không có file → rỗng.</summary>
        static string LocalCmdFromFile()
        {
            try
            {
                string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", "ocr_local_cmd.txt");
                if (!File.Exists(f)) return "";
                foreach (var line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t != "" && !t.StartsWith("#")) return t;
                }
            }
            catch (Exception ex) { Program.Log("OCR: không đọc được Config\\ocr_local_cmd.txt: " + ex.Message); }
            return "";
        }

        const string DefaultGeminiModel = "gemini-3.1-flash-lite-preview";
        const string DefaultClaudeModel = "claude-sonnet-5-5";

        static OcrOptions CurrentOptions(string overrideEngine = null)
        {
            string eng = string.IsNullOrWhiteSpace(overrideEngine) ? SysSettings.Text("moldOcrEngine") : overrideEngine.Trim();
            if (string.IsNullOrWhiteSpace(eng)) eng = "gemini";
            eng = eng.ToLowerInvariant();
            string model = (SysSettings.Text("moldOcrModel") ?? "").Trim();
            if (eng == "claude")
            {
                if (string.IsNullOrWhiteSpace(model) || model.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase))
                    model = DefaultClaudeModel;
            }
            else if (eng == "gemini")
            {
                if (string.IsNullOrWhiteSpace(model) || model.StartsWith("claude-", StringComparison.OrdinalIgnoreCase))
                    model = DefaultGeminiModel;
            }
            else if (string.IsNullOrWhiteSpace(model))
            {
                model = DefaultGeminiModel;
            }
            string ep = SysSettings.Text("moldOcrEndpoint") ?? "";
            if (eng == "local_cmd") ep = LocalCmdFromFile();   // 03/12/2026 (D2.4): lệnh chỉ lấy từ file trên máy chủ, không lấy từ web
            int sec = SysSettings.Int("moldOcrTimeoutSec");
            if (sec < 5 || sec > 120) sec = 30;
            return new OcrOptions
            {
                Engine = eng,
                Model = model,
                Endpoint = ep.Trim(),
                ApiKey = LoadApiKey(),
                TimeoutMs = sec * 1000
            };
        }

        static List<OcrKey> KeysForEngine(string engine, List<OcrKey> allKeys)
        {
            string eng = (engine ?? "").Trim().ToLowerInvariant();
            if (eng == "claude")
            {
                var claudeKeys = (allKeys ?? new List<OcrKey>()).Where(k => string.Equals(k.Provider, "claude", StringComparison.OrdinalIgnoreCase)).ToList();
                if (claudeKeys.Count == 0)
                {
                    string envKey = LoadEnvClaudeKey();
                    if (!string.IsNullOrEmpty(envKey))
                        claudeKeys.Add(new OcrKey { Id = "env_claude", Label = "Key server (MES_AGENT)", Key = envKey, Paid = true, Provider = "claude" });
                }
                return claudeKeys;
            }
            return (allKeys ?? new List<OcrKey>()).Where(k => !string.Equals(k.Provider, "claude", StringComparison.OrdinalIgnoreCase)).ToList();
        }

        static object GetConfig(Ctx c)
        {
            var opt = CurrentOptions();
            var keyList = LoadApiKeys();
            string envClaude = LoadEnvClaudeKey();
            bool hasEnvClaude = !string.IsNullOrEmpty(envClaude);
            var keys = keyList.Select(k => Json.Obj(
                "id", k.Id,
                "label", k.Label,
                "tail", Tail(k.Key),
                "paid", k.Paid,
                "provider", InferKeyProvider(k.Key, k.Provider))).ToArray();
            var usageKeys = KeysForEngine(opt.Engine, keyList);
            return Json.Obj(
                "engine", opt.Engine,
                "model", opt.Model,
                "endpoint", opt.Engine == "local_cmd" ? "" : opt.Endpoint,
                "timeoutSec", opt.TimeoutMs / 1000,
                "hasKey", HasApiKey() || (opt.Engine == "claude" && hasEnvClaude),
                "hasEnvClaudeKey", hasEnvClaude,
                "envClaudeTail", hasEnvClaude ? Tail(envClaude) : "",
                "keys", keys,
                "usage", OcrQuota.Snapshot(usageKeys, OcrModels(opt)),
                "isAdmin", c.Session.Role >= Role.Admin,
                "installed", Api.HasMoldTagCols(),
                "engines", new object[]
                {
                    Json.Obj("id", "gemini", "name", "Gemini Vision API (mặc định – chính xác cao)"),
                    Json.Obj("id", "claude", "name", "Claude Vision API (Anthropic – chính xác cao)"),
                    Json.Obj("id", "openai_compat", "name", "AI Vision nội bộ / Ollama / vLLM (offline)"),
                    Json.Obj("id", "local_cmd", "name", "Script OCR nội bộ trên server (offline)"),
                    Json.Obj("id", "winocr", "name", "Windows OCR tích hợp sẵn (offline)")
                });
        }

        static object SaveConfig(Ctx c)
        {
            if (c.Session == null || c.Session.Role != Role.Admin) throw new ApiException(403, "Chỉ Quản trị được đổi cấu hình OCR / API key.");
            string apiKey = c.S("apiKey", null);
            string addKey = c.S("addKey", null);
            string keyLabel = c.S("keyLabel", null);
            string removeKeyId = c.S("removeKeyId", null);
            string paidKeyId = c.S("paidKeyId", null);
            object ckObj; bool clearKey = c.Body.TryGetValue("clearKey", out ckObj) && ckObj is bool && (bool)ckObj;
            object pdObj; bool paid = c.Body.TryGetValue("paid", out pdObj) && pdObj is bool && (bool)pdObj;
            var changes = new List<string>();
            if (clearKey)
            {
                SaveApiKeys(new List<OcrKey>(), c.Session.UserName);
                changes.Add("xóa mọi API key");
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(removeKeyId))
                {
                    string rid = removeKeyId.Trim();
                    var keys = LoadApiKeys();
                    int idx = keys.FindIndex(x => string.Equals(x.Id, rid, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0)
                    {
                        var rem = keys[idx];
                        keys.RemoveAt(idx);
                        SaveApiKeys(keys, c.Session.UserName);
                        changes.Add("xóa API key " + rem.Label + " " + Tail(rem.Key));
                    }
                }
                if (!string.IsNullOrWhiteSpace(paidKeyId))
                {
                    string pid = paidKeyId.Trim();
                    var keys = LoadApiKeys();
                    var target = keys.FirstOrDefault(x => string.Equals(x.Id, pid, StringComparison.OrdinalIgnoreCase));
                    if (target != null)
                    {
                        target.Paid = paid;
                        SaveApiKeys(keys, c.Session.UserName);
                        if (paid) OcrQuota.ResetKey(target.Id);
                        changes.Add("đánh dấu API key " + target.Label + " " + Tail(target.Key) + (paid ? " trả phí" : " miễn phí"));
                    }
                }
                string newKey = !string.IsNullOrWhiteSpace(addKey) ? addKey : apiKey;
                if (!string.IsNullOrWhiteSpace(newKey))
                {
                    string key = newKey.Trim();
                    var keys = LoadApiKeys();
                    if (keys.Any(x => string.Equals(x.Key, key, StringComparison.Ordinal)))
                        throw new ApiException(400, "API key này đã có trong danh sách.");
                    if (keys.Count >= 20)
                        throw new ApiException(400, "Chỉ hỗ trợ tối đa 20 API key.");
                    string prov = InferKeyProvider(key, c.S("keyProvider", null));
                    string rawLabel = (keyLabel ?? "").Trim();
                    string label = rawLabel != "" ? Cut(rawLabel, 40) : ((prov == "claude" ? "Claude " : "Key ") + (keys.Count + 1));
                    string id = "k" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    while (keys.Any(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)))
                        id = "k" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    keys.Add(new OcrKey { Id = id, Label = label, Key = key, Paid = prov == "claude", Provider = prov });
                    SaveApiKeys(keys, c.Session.UserName);
                    changes.Add("thêm API key " + label + " (" + prov + ") " + Tail(key));
                }
            }

            // Đồng bộ tùy chọn engine / model / endpoint vào WebSetting 'System' nếu có gửi lên
            var sysPatch = new Dictionary<string, string>();
            string eng = c.S("engine", null);
            string model = c.S("model", null);
            string ep = c.S("endpoint", null);
            if (eng != null)
            {
                eng = eng.Trim().ToLowerInvariant();
                if (!Providers.ContainsKey(eng)) throw new ApiException(400, "Bộ OCR không hợp lệ: " + eng);
                sysPatch["moldOcrEngine"] = eng;
                changes.Add("engine=" + eng);
            }
            if (model != null) { sysPatch["moldOcrModel"] = model.Trim(); changes.Add("model=" + model.Trim()); }
            // 03/12/2026 (D2.4): engine local_cmd (đang chọn hoặc vừa chọn) → bỏ qua endpoint gửi từ web (lệnh nằm ở Config\ocr_local_cmd.txt trên máy chủ)
            string engNow = eng ?? CurrentOptions().Engine;
            if (ep != null && engNow != "local_cmd")
            {
                string epTrim = ep.Trim();
                if (epTrim.Length > 200) throw new ApiException(400, "Địa chỉ (endpoint) tối đa 200 ký tự.");
                if (epTrim != "" && (engNow == "gemini" || engNow == "claude") && !IsAllowedProviderEndpoint(engNow, epTrim))
                    throw new ApiException(400, "Endpoint chỉ được là máy chủ chính thức của Google / Anthropic.");
                sysPatch["moldOcrEndpoint"] = epTrim; changes.Add("endpoint=" + (epTrim == "" ? "(mặc định)" : epTrim));
            }

            if (sysPatch.Count > 0)
            {
                var raw = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'System'") as string;
                var map = (string.IsNullOrEmpty(raw) ? null : MiniJson.Parse(raw) as Dictionary<string, object>) ?? new Dictionary<string, object>();
                foreach (var kv in sysPatch)
                {
                    var def = SysSettings.Defs.FirstOrDefault(x => x.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (def != null && kv.Value == (def.DefText ?? "")) map.Remove(kv.Key);
                    else map[kv.Key] = kv.Value;
                }
                string json = Json.Write(map);
                Sql.Exec(
                    "IF EXISTS (SELECT 1 FROM dbo.WebSetting WHERE Name = N'System') " +
                    "UPDATE dbo.WebSetting SET Value = @v, UpdatedBy = @u, UpdatedAt = SYSDATETIME() WHERE Name = N'System' " +
                    "ELSE INSERT dbo.WebSetting (Name, Value, UpdatedBy) VALUES (N'System', @v, @u)",
                    "@v", json, "@u", c.Session.UserName);
                SysSettings.Invalidate();
            }

            if (changes.Count > 0) c.Audit("Cài đặt OCR tag khuôn", string.Join(", ", changes));
            return GetConfig(c);
        }

        // ================================================================== Quét ảnh tag khuôn
        static object TagScan(Ctx c)
        {
            string dataUrl = c.S("photo", "");
            if (string.IsNullOrWhiteSpace(dataUrl)) throw new ApiException(400, "Chưa có ảnh tag khuôn.");
            byte[] jpeg = DecodeJpeg(dataUrl);
            string reqEngine = c.Session != null && c.Session.Role >= Role.Admin ? c.S("engine", null) : null;
            var opt = CurrentOptions(reqEngine);
            IMoldTagOcrProvider provider;
            if (!Providers.TryGetValue(opt.Engine, out provider))
                throw new ApiException(400, "Bộ OCR không được hỗ trợ: " + opt.Engine);

            byte[] apiJpeg = ShrinkJpegForApi(jpeg, 1024, 82);
            string usedModel;
            long ms;
            OcrRawResult raw;
            if (!OcrGate.Wait(60000))
                throw new ApiException(503, "Máy chủ đang bận đọc ảnh, thử lại sau ít giây.");
            try { raw = RecognizeLogged(provider, apiJpeg, opt, SystemPrompt, "tag khuôn", out usedModel, out ms); }
            finally { OcrGate.Release(); }
            var parsed = NormalizeParsed(raw.Fields);
            string matchedBy;
            var matched = FindExistingMold(parsed, out matchedBy);

            return Json.Obj(
                "engine", opt.Engine,
                "parsed", parsed,
                "matched", matched,
                "matchedBy", matchedBy,
                "rawText", raw.RawText ?? "");
        }

        static byte[] DecodeJpeg(string dataUrl)
        {
            int idx = dataUrl.IndexOf("base64,", StringComparison.Ordinal);
            byte[] bytes;
            try { bytes = Convert.FromBase64String(idx >= 0 ? dataUrl.Substring(idx + 7) : dataUrl); }
            catch (FormatException) { throw new ApiException(400, "Dữ liệu ảnh gửi lên không hợp lệ."); }
            if (bytes.Length < 100 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                throw new ApiException(400, "Ảnh tag khuôn phải ở định dạng JPEG.");
            if (bytes.Length > PhotoStore.MaxBytes)
                throw new ApiException(413, "Ảnh quá lớn (tối đa " + (PhotoStore.MaxBytes / 1048576) + " MB).");
            return bytes;
        }

        static Dictionary<string, object> NormalizeParsed(Dictionary<string, object> src)
        {
            Func<string, string> S = k =>
            {
                object v;
                if (src == null || !src.TryGetValue(k, out v) || v == null) return "";
                return Regex.Replace(Convert.ToString(v, CultureInfo.InvariantCulture).Trim(), @"\s+", " ");
            };

            string model = S("model");
            string item = S("item");
            string asset = Regex.Replace(S("assetCode"), @"\s+", "").ToUpperInvariant();
            string edCav = S("editionCav");
            string moldNo = S("moldNo").TrimStart('#').Trim();
            string madeDate = NormalizeMadeDate(S("madeDate"));
            string sizeMm = NormalizeSize(S("sizeMm"));
            string partCode = Regex.Replace(S("partCode"), @"\s+", "").ToUpperInvariant();

            // Tách MoldNo & Cavity từ Edition/Cav nếu AI/OCR chưa tách sẵn
            if (string.IsNullOrEmpty(moldNo) && !string.IsNullOrEmpty(edCav))
            {
                var mNo = Regex.Match(edCav, @"#\s*([A-Za-z0-9]+)");
                if (mNo.Success) moldNo = mNo.Groups[1].Value;
            }
            int? cavity = ParseIntNullable(src, "cavity");
            if (!cavity.HasValue || cavity.Value <= 0)
            {
                cavity = ParseCavityFromEdition(edCav);
            }
            decimal? weightKg = ParseDecNullable(src, "weightKg");

            string code = "";
            if (!string.IsNullOrEmpty(model) && !string.IsNullOrEmpty(item) && !string.IsNullOrEmpty(moldNo))
                code = model + "-" + item + "#" + moldNo;
            else if (!string.IsNullOrEmpty(model) && !string.IsNullOrEmpty(item))
                code = model + "-" + item;

            return Json.Obj(
                "Model", Cut(model, 50),
                "Item", Cut(item, 50),
                "MoldNo", Cut(moldNo, 10),
                "Code", Cut(code, 100),
                "AssetCode", Cut(asset, 100),
                "Cavity", cavity ?? 1,
                "MadeDate", Cut(madeDate, 20),
                "WeightKg", weightKg,
                "SizeMm", Cut(sizeMm, 60),
                "PartCode", Cut(partCode, 100));
        }

        static string Cut(string s, int max) { return string.IsNullOrEmpty(s) ? "" : (s.Length > max ? s.Substring(0, max) : s); }

        static string NormalizeMadeDate(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var m = Regex.Match(s, @"(20\d{2})\D+(\d{1,2})");
            if (m.Success) return m.Groups[1].Value + "/" + m.Groups[2].Value.PadLeft(2, '0');
            return s;
        }

        static string NormalizeSize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s, @"\s*[xX\*×]\s*", " x ").Trim();
        }

        static int? ParseIntNullable(Dictionary<string, object> src, string k)
        {
            object v;
            if (src == null || !src.TryGetValue(k, out v) || v == null) return null;
            int n;
            if (int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                return n;
            return null;
        }

        static decimal? ParseDecNullable(Dictionary<string, object> src, string k)
        {
            object v;
            if (src == null || !src.TryGetValue(k, out v) || v == null) return null;
            var s = Regex.Match(Convert.ToString(v, CultureInfo.InvariantCulture), @"\d+(?:[.,]\d+)?");
            decimal d;
            if (s.Success && decimal.TryParse(s.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                return Math.Round(d, 1);
            return null;
        }

        static int? ParseCavityFromEdition(string ed)
        {
            if (string.IsNullOrEmpty(ed)) return null;
            var m = Regex.Match(ed, @"(\d+)\s*[xX\*×]\s*(\d+)\s*[xX\*×]\s*(\d+)");
            if (m.Success)
            {
                int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value), c = int.Parse(m.Groups[3].Value);
                int prod = a * b * c;
                if (prod > 0 && prod <= 512) return prod;
            }
            var m2 = Regex.Match(ed, @"(\d+)\s*[xX\*×]\s*(\d+)");
            if (m2.Success)
            {
                int a = int.Parse(m2.Groups[1].Value), b = int.Parse(m2.Groups[2].Value);
                int prod = a * b;
                if (prod > 0 && prod <= 512) return prod;
            }
            return null;
        }

        static string NormKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s.Trim().ToUpperInvariant(), @"[\s_\-]+", "");
        }

        static Dictionary<string, object> FindExistingMold(Dictionary<string, object> parsed, out string matchedBy)
        {
            matchedBy = null;
            string cols = "MoldId, Code, Model, Item, MoldNo, ProductName, Cavity, StdCycleSec, Active, NoCounter, MaintIntervalShots, AssetCode" +
                          (Api.HasMoldTagCols() ? ", MadeDate, WeightKg, SizeMm, PartCode, TagPhoto" : "");

            string asset = Convert.ToString(parsed["AssetCode"] ?? "").Trim();
            DataTable dt = null;
            if (!string.IsNullOrEmpty(asset))
            {
                dt = Sql.Query("SELECT TOP (1) " + cols + " FROM dbo.Mold WHERE UPPER(LTRIM(RTRIM(ISNULL(AssetCode, N'')))) = @a", "@a", asset.ToUpperInvariant());
                if (dt.Rows.Count == 1) matchedBy = "AssetCode";
            }
            if (dt == null || dt.Rows.Count == 0)
            {
                string nm = NormKey(Convert.ToString(parsed["Model"] ?? ""));
                string ni = NormKey(Convert.ToString(parsed["Item"] ?? ""));
                string nn = Convert.ToString(parsed["MoldNo"] ?? "").Trim().TrimStart('#').Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(nm) && !string.IsNullOrEmpty(ni) && !string.IsNullOrEmpty(nn))
                {
                    dt = Sql.Query(
                        "SELECT TOP (1) " + cols + " FROM dbo.Mold " +
                        "WHERE REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Model,N'')))),N'_',N''),N'-',N''),N' ',N'') = @m " +
                        "  AND REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Item,N'')))),N'_',N''),N'-',N''),N' ',N'') = @i " +
                        "  AND UPPER(LTRIM(RTRIM(REPLACE(ISNULL(MoldNo,N''),N'#',N'')))) = @n " +
                        "ORDER BY Active DESC, MoldId",
                        "@m", nm, "@i", ni, "@n", nn);
                    if (dt.Rows.Count == 1) matchedBy = "Model+Item+MoldNo";
                }
            }
            if (dt == null || dt.Rows.Count == 0)
            {
                string nc = NormKey(Convert.ToString(parsed["Code"] ?? ""));
                if (!string.IsNullOrEmpty(nc))
                {
                    dt = Sql.Query(
                        "SELECT TOP (1) " + cols + " FROM dbo.Mold " +
                        "WHERE REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Code,N'')))),N'_',N''),N'-',N''),N' ',N'') = @c " +
                        "ORDER BY Active DESC, MoldId",
                        "@c", nc);
                    if (dt.Rows.Count == 1) matchedBy = "Code";
                }
            }
            if (dt == null || dt.Rows.Count == 0) return null;
            var row = dt.Rows[0];
            var o = new Dictionary<string, object>();
            foreach (DataColumn col in dt.Columns)
                o[col.ColumnName] = row[col] == DBNull.Value ? null : row[col];
            return o;
        }

        // ================================================================== Lưu khuôn từ tag (thêm mới hoặc cập nhật)
        static object TagSave(Ctx c)
        {
            if (!Api.HasMoldTagCols())
                throw new ApiException(400, "Chưa cài Database\\54_KhuonTagOcr.sql (thiếu các cột thuộc tính tag khuôn trên bảng Mold).");

            object midObj; int? moldId = null;
            if (c.Body.TryGetValue("moldId", out midObj) && midObj != null && Convert.ToString(midObj) != "")
                moldId = Convert.ToInt32(midObj, CultureInfo.InvariantCulture);
            if (moldId.HasValue && moldId.Value > 0)
                Access.RequireEdit("catalog", c, "Tài khoản chỉ có quyền Nhập mới, không được cập nhật khuôn đã có.");
            object vo;
            var vals = c.Body.TryGetValue("values", out vo) ? vo as Dictionary<string, object> : null;
            if (vals == null) throw new ApiException(400, "Thiếu dữ liệu khuôn cần lưu.");

            Func<string, string> S = k =>
            {
                object v;
                return vals.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : "";
            };
            Func<string, object> SNull = k => { string s = S(k); return s == "" ? (object)DBNull.Value : s; };

            string model = Cut(S("Model"), 50);
            string item = Cut(S("Item"), 50);
            string moldNo = Cut(S("MoldNo").TrimStart('#').Trim(), 10);
            string code = Cut(S("Code"), 100);
            if (string.IsNullOrEmpty(model)) throw new ApiException(400, "Chưa nhập Model.");
            if (string.IsNullOrEmpty(item)) throw new ApiException(400, "Chưa nhập Item (Part Name).");
            if (string.IsNullOrEmpty(moldNo)) throw new ApiException(400, "Chưa nhập Số # khuôn.");
            if (string.IsNullOrEmpty(code)) code = Cut(model + "-" + item + "#" + moldNo, 100);

            int cavity;
            if (!int.TryParse(S("Cavity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out cavity) || cavity < 1)
                throw new ApiException(400, "Số cavity phải là số nguyên ≥ 1.");
            decimal stdCycle;
            if (!decimal.TryParse(S("StdCycleSec").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out stdCycle) || stdCycle <= 0)
                throw new ApiException(400, "Chu kỳ chuẩn (giây) phải > 0.");

            object maint = DBNull.Value;
            string maintS = S("MaintIntervalShots");
            if (maintS != "")
            {
                int mi;
                if (!int.TryParse(maintS, NumberStyles.Integer, CultureInfo.InvariantCulture, out mi) || mi < 100)
                    throw new ApiException(400, "Chu kỳ PM không hợp lệ.");
                maint = mi;
            }
            object weight = DBNull.Value;
            string weightS = S("WeightKg");
            if (weightS != "")
            {
                decimal wd;
                if (!decimal.TryParse(weightS.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out wd) || wd < 0)
                    throw new ApiException(400, "Trọng lượng (kg) không hợp lệ.");
                weight = Math.Round(wd, 1);
            }

            bool active = !vals.ContainsKey("Active") || vals["Active"] == null || Convert.ToBoolean(vals["Active"]);
            bool noCounter = vals.ContainsKey("NoCounter") && vals["NoCounter"] != null && Convert.ToBoolean(vals["NoCounter"]);
            string asset = Cut(S("AssetCode").ToUpperInvariant(), 100);

            // Kiểm tra trùng mã khuôn, mã tài sản hoặc trùng bộ (Model, Item, Số #) chuẩn hóa (bỏ _, -, khoảng trắng) với khuôn khác
            var dupCode = Sql.Scalar(
                "SELECT TOP (1) MoldId FROM dbo.Mold WHERE REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Code,N'')))),N'_',N''),N'-',N''),N' ',N'') = @c AND (@id IS NULL OR MoldId <> @id)",
                "@c", NormKey(code), "@id", (object)moldId ?? DBNull.Value);
            if (dupCode != null && dupCode != DBNull.Value)
                throw new ApiException(409, "Mã khuôn \"" + code + "\" đã tồn tại (MoldId #" + dupCode + ") – hãy chọn chế độ Cập nhật khuôn đó thay vì thêm mới.");
            var dupKey = Sql.Query(
                "SELECT TOP (1) MoldId, Code, AssetCode FROM dbo.Mold " +
                "WHERE REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Model,N'')))),N'_',N''),N'-',N''),N' ',N'') = @m " +
                "  AND REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Item,N'')))),N'_',N''),N'-',N''),N' ',N'') = @i " +
                "  AND UPPER(LTRIM(RTRIM(REPLACE(ISNULL(MoldNo,N''),N'#',N'')))) = @n " +
                "  AND (@id IS NULL OR MoldId <> @id)",
                "@m", NormKey(model), "@i", NormKey(item), "@n", moldNo.ToUpperInvariant(), "@id", (object)moldId ?? DBNull.Value);
            if (dupKey.Rows.Count > 0)
            {
                var r0 = dupKey.Rows[0];
                throw new ApiException(409, "Đã có khuôn cùng Model / Item / Số #: \"" + r0["Code"] + "\" (ID #" + r0["MoldId"] +
                    (r0["AssetCode"] != DBNull.Value && Convert.ToString(r0["AssetCode"]) != "" ? ", mã tài sản " + r0["AssetCode"] : "") +
                    ") – hãy chọn khuôn đó ở mục Đối tượng lưu để Cập nhật thay vì tạo trùng.");
            }
            if (!string.IsNullOrEmpty(asset))
            {
                var dupAsset = Sql.Scalar(
                    "SELECT TOP (1) Code FROM dbo.Mold WHERE UPPER(LTRIM(RTRIM(ISNULL(AssetCode, N'')))) = @a AND (@id IS NULL OR MoldId <> @id)",
                    "@a", asset, "@id", (object)moldId ?? DBNull.Value);
                if (dupAsset != null && dupAsset != DBNull.Value)
                    throw new ApiException(409, "Mã tài sản \"" + asset + "\" đã gán cho khuôn \"" + dupAsset + "\".");
            }

            // Lưu ảnh tag nếu người dùng có chụp ảnh mới
            string photoDataUrl = c.S("photo", "");
            string savedPhoto = null;
            if (!string.IsNullOrWhiteSpace(photoDataUrl))
            {
                string prefix = !string.IsNullOrEmpty(asset) ? asset : code;
                string stamp = DateTime.Now.ToString("dd/MM/yyyy HH:mm") + " | " + (c.Session.FullName ?? c.Session.UserName) + " | " + code;
                savedPhoto = PhotoStore.Save("TagKhuon", photoDataUrl, prefix, stamp);
            }

            bool hasAudit = Api.HasMoldAudit();
            string mode;
            int outId;
            if (moldId.HasValue && moldId.Value > 0)
            {
                mode = "update";
                outId = moldId.Value;
                string oldPhoto = Sql.Scalar("SELECT TagPhoto FROM dbo.Mold WHERE MoldId = @id", "@id", outId) as string;
                var oldSpec = Sql.Query("SELECT Cavity, StdCycleSec FROM dbo.Mold WHERE MoldId = @id", "@id", outId);       // 03/12/2026 (D3.3)
                string sql =
                    "UPDATE dbo.Mold SET Model=@Model, Item=@Item, MoldNo=@MoldNo, Code=@Code, ProductName=@ProductName, " +
                    "Cavity=@Cavity, StdCycleSec=@StdCycleSec, Active=@Active, NoCounter=@NoCounter, MaintIntervalShots=@Maint, " +
                    "AssetCode=@Asset, MadeDate=@Made, WeightKg=@W, SizeMm=@Sz, PartCode=@Part" +
                    (savedPhoto != null ? ", TagPhoto=@Photo" : "") +
                    (hasAudit ? ", UpdatedBy=@User, UpdatedAt=SYSDATETIME()" : "") +
                    " WHERE MoldId=@Id";
                int n = Sql.Exec(sql,
                    "@Model", model, "@Item", item, "@MoldNo", moldNo, "@Code", code, "@ProductName", SNull("ProductName"),
                    "@Cavity", cavity, "@StdCycleSec", stdCycle, "@Active", active, "@NoCounter", noCounter, "@Maint", maint,
                    "@Asset", asset == "" ? (object)DBNull.Value : asset,
                    "@Made", SNull("MadeDate"), "@W", weight, "@Sz", SNull("SizeMm"), "@Part", SNull("PartCode"),
                    "@Photo", (object)savedPhoto ?? DBNull.Value, "@User", c.Session.UserName, "@Id", outId);
                if (n == 0) throw new ApiException(404, "Không tìm thấy khuôn cần cập nhật (#" + outId + ").");
                // 19/12/2026: đổi chu kỳ chuẩn chỉ hiệu lực từ lúc đổi (trigger ghi MoldStdCycleHist), không tính lại ngày cũ
                if (oldSpec.Rows.Count == 1)
                {
                    if (Convert.ToInt32(oldSpec.Rows[0][0]) != cavity) AnalysisApi.RecalcAfterMoldSpec(outId);
                    if (Convert.ToDecimal(oldSpec.Rows[0][1]) != stdCycle) { AnalysisApi.InvalidateCyclesCache(); AnalysisApi.RecalcOee(DateTime.Today.AddDays(-1), DateTime.Today); }
                }
                if (savedPhoto != null && !string.IsNullOrEmpty(oldPhoto) && oldPhoto != savedPhoto) PhotoStore.Delete(oldPhoto);
                c.Audit("Cập nhật khuôn từ ảnh tag", code + " (#" + outId + ", Asset=" + asset + ")");
            }
            else
            {
                mode = "insert";
                string sql =
                    "INSERT dbo.Mold (Model, Item, MoldNo, Code, ProductName, Cavity, StdCycleSec, Active, NoCounter, MaintIntervalShots, " +
                    "AssetCode, MadeDate, WeightKg, SizeMm, PartCode, TagPhoto" +
                    (hasAudit ? ", CreatedBy, CreatedAt" : "") + ") " +
                    "VALUES (@Model, @Item, @MoldNo, @Code, @ProductName, @Cavity, @StdCycleSec, @Active, @NoCounter, @Maint, " +
                    "@Asset, @Made, @W, @Sz, @Part, @Photo" +
                    (hasAudit ? ", @User, SYSDATETIME()" : "") + "); SELECT CAST(SCOPE_IDENTITY() AS INT);";
                outId = Convert.ToInt32(Sql.Scalar(sql,
                    "@Model", model, "@Item", item, "@MoldNo", moldNo, "@Code", code, "@ProductName", SNull("ProductName"),
                    "@Cavity", cavity, "@StdCycleSec", stdCycle, "@Active", active, "@NoCounter", noCounter, "@Maint", maint,
                    "@Asset", asset == "" ? (object)DBNull.Value : asset,
                    "@Made", SNull("MadeDate"), "@W", weight, "@Sz", SNull("SizeMm"), "@Part", SNull("PartCode"),
                    "@Photo", (object)savedPhoto ?? DBNull.Value, "@User", c.Session.UserName));
                c.Audit("Thêm khuôn từ ảnh tag", code + " (#" + outId + ", Asset=" + asset + ")");
            }

            return Json.Obj("ok", true, "moldId", outId, "mode", mode, "code", code, "tagPhoto", savedPhoto);
        }

        static object TagPhoto(Ctx c)
        {
            if (!Api.HasMoldTagCols()) throw new ApiException(404, "Chưa có cột ảnh tag khuôn.");
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã khuôn không hợp lệ.");
            var rel = Sql.Scalar("SELECT TagPhoto FROM dbo.Mold WHERE MoldId = @id", "@id", id) as string;
            if (string.IsNullOrEmpty(rel)) throw new ApiException(404, "Khuôn này chưa có ảnh tag.");
            return PhotoStore.Send(rel, "Ảnh tag khuôn không còn trên ổ đĩa.");
        }
    }
}
