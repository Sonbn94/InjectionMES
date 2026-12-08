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
    internal static class MoldTagOcrApi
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
            "{\"value\":null,\"raw\":\"\",\"box\":null,\"serial\":\"\"}. " +
            "Rules: " +
            "value = integer shot count read from the counter display (e.g. 280423 for \"0280423\"), or null if unreadable; " +
            "raw = exact digits string shown on the display keeping leading zeros (e.g. \"0280423\"); " +
            "box = tight bounding box [ymin, xmin, ymax, xmax] normalized 0..1000 around ONLY the numeric display window showing the digits, or null if not found; " +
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
            w.Map("GET", "/api/moldcounter/dataset", Role.Admin, ExportCounterDataset);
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
                if (oldSpec.Rows.Count == 1 && (Convert.ToInt32(oldSpec.Rows[0][0]) != cavity || Convert.ToDecimal(oldSpec.Rows[0][1]) != stdCycle))
                    AnalysisApi.RecalcAfterMoldSpec(outId);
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

        // ================================================================== OCR + tự cắt vùng số bộ đếm shot khuôn (30/11/2026)
        static object CounterOcr(Ctx c)
        {
            string dataUrl = c.S("photo", "");
            if (string.IsNullOrWhiteSpace(dataUrl)) throw new ApiException(400, "Chưa có ảnh bộ đếm.");
            byte[] jpeg = DecodeJpeg(dataUrl);
            string reqEngine = c.Session != null && c.Session.Role >= Role.Admin ? c.S("engine", null) : null;
            var opt = CurrentOptions(reqEngine);
            IMoldTagOcrProvider provider;
            if (!Providers.TryGetValue(opt.Engine, out provider))
                throw new ApiException(400, "Bộ OCR không được hỗ trợ: " + opt.Engine);

            byte[] apiJpeg = ShrinkJpegForApi(jpeg, 900, 80);
            string usedModel;
            long ms;
            OcrRawResult res;
            if (!OcrGate.Wait(60000))
                throw new ApiException(503, "Máy chủ đang bận đọc ảnh, thử lại sau ít giây.");
            try { res = RecognizeLogged(provider, apiJpeg, opt, CounterPrompt, "bộ đếm", out usedModel, out ms); }
            finally { OcrGate.Release(); }
            var f = res.Fields ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            string rawDigits = "";
            object ro;
            if (f.TryGetValue("raw", out ro) && ro != null)
                rawDigits = Regex.Replace(Convert.ToString(ro, CultureInfo.InvariantCulture), @"[^\d]", "");

            long? val = null;
            object vo;
            if (f.TryGetValue("value", out vo) && vo != null)
            {
                string ds = Regex.Replace(Convert.ToString(vo, CultureInfo.InvariantCulture), @"[^\d]", "");
                long parsedVal;
                if (ds != "" && long.TryParse(ds, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedVal) && parsedVal >= 0 && parsedVal <= 999999999L)
                    val = parsedVal;
            }
            if (!val.HasValue && rawDigits != "")
            {
                long parsedVal;
                if (long.TryParse(rawDigits, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedVal) && parsedVal >= 0 && parsedVal <= 999999999L)
                    val = parsedVal;
            }
            if (rawDigits == "" && val.HasValue) rawDigits = val.Value.ToString(CultureInfo.InvariantCulture);

            string serial = "";
            object so;
            if (f.TryGetValue("serial", out so) && so != null)
                serial = Cut(Convert.ToString(so, CultureInfo.InvariantCulture).Trim(), 60);

            int[] box = ParseBox(f.ContainsKey("box") ? f["box"] : null);
            string cropDataUrl = box != null ? CropRegionJpeg(jpeg, box) : null;

            var geoObj = Json.Obj("src", "api", "engine", opt.Engine);
            geoObj["model"] = usedModel;
            if (box != null) geoObj["box"] = box;
            if (val.HasValue) geoObj["ocrValue"] = val.Value;
            if (rawDigits != "") geoObj["ocrRaw"] = rawDigits;
            string geoJson = Json.Write(geoObj);
            if (geoJson.Length > 590) geoJson = geoJson.Substring(0, 590);

            int moldId = 0;
            string warn = null;
            long? last = null, est = null;
            try
            {
                if (val.HasValue)
                {
                    int digits = SysSettings.Int("moldOcrDigits");
                    if (digits > 0 && rawDigits.Length > 0 && rawDigits.Length < digits)
                        warn = "chỉ đọc được " + rawDigits.Length + "/" + digits + " chữ số, có thể thiếu số";

                    if (int.TryParse(c.S("moldId", ""), out moldId) && moldId > 0 && MoldShotApi.Installed())
                    {
                        var t = Sql.Query("SELECT LastValue, EstValue FROM dbo.vw_MoldShotStatus WHERE MoldId = @k", "@k", moldId);
                        if (t.Rows.Count > 0)
                        {
                            if (t.Rows[0][0] != null && !(t.Rows[0][0] is DBNull)) last = Convert.ToInt64(t.Rows[0][0]);
                            if (t.Rows[0][1] != null && !(t.Rows[0][1] is DBNull)) est = Convert.ToInt64(t.Rows[0][1]);
                        }
                        var vi = new CultureInfo("vi-VN");
                        if (warn == null && last.HasValue && val.Value < last.Value)
                            warn = "nhỏ hơn số đọc lần trước " + last.Value.ToString("N0", vi);
                        else if (warn == null && est.HasValue && last.HasValue)
                        {
                            long dev = val.Value - est.Value;
                            long baseShots = Math.Max(0, est.Value - last.Value);
                            double lim = Math.Max(SysSettings.Int("moldDevShots"), SysSettings.Num("moldDevPct") / 100.0 * baseShots);
                            if (Math.Abs(dev) > lim)
                                warn = "lệch " + (dev >= 0 ? "+" : "") + dev.ToString("N0", vi) + " so với ước tính " + est.Value.ToString("N0", vi);
                        }
                    }
                    if (warn != null)
                        Program.Log("OCR bộ đếm: khuôn #" + moldId + " AI đọc " + val + " – nghi sai: " + warn);
                }
            }
            catch (Exception ex) { Program.Log("OCR bộ đếm: lỗi kiểm tra cảnh báo: " + ex.Message); }

            return Json.Obj(
                "engine", opt.Engine,
                "model", usedModel,
                "ms", ms,
                "value", val,
                "raw", rawDigits,
                "serial", serial,
                "box", box,
                "crop", cropDataUrl,
                "geo", geoJson,
                "warn", warn,
                "last", last,
                "est", est);
        }

        static int[] ParseBox(object o)
        {
            var arr = o as List<object>;
            if (arr == null || arr.Count != 4) return null;
            var b = new int[4];
            for (int i = 0; i < 4; i++)
            {
                double v;
                if (arr[i] == null || !double.TryParse(Convert.ToString(arr[i], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    return null;
                b[i] = Math.Max(0, Math.Min(1000, (int)Math.Round(v)));
            }
            if (b[2] <= b[0] + 5 || b[3] <= b[1] + 5) return null;
            return b;
        }

        /// <summary>Cắt vùng số từ ảnh JPEG gốc theo box [ymin, xmin, ymax, xmax] (thang 0..1000), nới lề nhẹ và thu về rộng tối đa 384px.</summary>
        static string CropRegionJpeg(byte[] jpeg, int[] box)
        {
            try
            {
                using (var ms = new MemoryStream(jpeg))
                using (var src = new Bitmap(ms))
                {
                    int w = src.Width, h = src.Height;
                    if (w < 20 || h < 20) return null;
                    int y1 = box[0] * h / 1000, x1 = box[1] * w / 1000;
                    int y2 = box[2] * h / 1000, x2 = box[3] * w / 1000;
                    int bw = x2 - x1, bh = y2 - y1;
                    if (bw < 8 || bh < 8) return null;

                    int padX = Math.Max(6, (int)(bw * 0.08));
                    int padY = Math.Max(6, (int)(bh * 0.14));
                    x1 = Math.Max(0, x1 - padX); y1 = Math.Max(0, y1 - padY);
                    x2 = Math.Min(w, x2 + padX); y2 = Math.Min(h, y2 + padY);
                    int cw = x2 - x1, ch = y2 - y1;
                    if (cw < 8 || ch < 8) return null;

                    int dstW = Math.Min(384, Math.Max(cw, 240));
                    int dstH = Math.Max(24, (int)Math.Round(ch * (double)dstW / cw));
                    if (dstH > 384) { dstH = 384; dstW = Math.Max(24, (int)Math.Round(cw * (double)dstH / ch)); }

                    using (var dst = new Bitmap(dstW, dstH))
                    using (var g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, dstW, dstH), new Rectangle(x1, y1, cw, ch), GraphicsUnit.Pixel);
                        return "data:image/jpeg;base64," + Convert.ToBase64String(EncodeJpeg(dst, 92L));
                    }
                }
            }
            catch { return null; }
        }

        static byte[] EncodeJpeg(Bitmap bmp, long quality)
        {
            using (var outMs = new MemoryStream())
            {
                var enc = ImageCodecInfo.GetImageEncoders().FirstOrDefault(x => x.MimeType == "image/jpeg");
                if (enc != null)
                {
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                        bmp.Save(outMs, enc, ep);
                    }
                }
                else bmp.Save(outMs, ImageFormat.Jpeg);
                return outMs.ToArray();
            }
        }

        /// <summary>Thu gọn bản sao JPEG cạnh dài tối đa maxSide trước khi gửi API OCR để giảm băng thông và thời gian xử lý (giữ nguyên ảnh gốc để cắt).</summary>
        static byte[] ShrinkJpegForApi(byte[] jpeg, int maxSide, long quality)
        {
            try
            {
                using (var ms = new MemoryStream(jpeg))
                using (var src = new Bitmap(ms))
                {
                    int w = src.Width, h = src.Height;
                    if (w <= maxSide && h <= maxSide) return jpeg;
                    double sc = (double)maxSide / Math.Max(w, h);
                    int nw = Math.Max(1, (int)Math.Round(w * sc));
                    int nh = Math.Max(1, (int)Math.Round(h * sc));
                    using (var dst = new Bitmap(nw, nh))
                    using (var g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.DrawImage(src, 0, 0, nw, nh);
                        return EncodeJpeg(dst, quality);
                    }
                }
            }
            catch { return jpeg; }
        }

        /// <summary>GET /api/moldcounter/dataset – Xuất CSV (UTF-8 BOM) danh sách ảnh cắt + ảnh gốc + nhãn CounterValue để train model OCR offline.</summary>
        static object ExportCounterDataset(Ctx c)
        {
            if (c.Session == null || c.Session.Role != Role.Admin) throw new ApiException(403, "Chỉ Quản trị được tải bộ dữ liệu.");
            if (!MoldShotApi.Installed() || !MoldShotApi.HasOcrColumns())
                throw new ApiException(400, "Chưa có dữ liệu OCR bộ đếm trên DB.");
            var dt = Sql.Query(
                "SELECT mc.Id, mc.ReadAt, m.Code AS MoldCode, mc.Kind, mc.CounterValue, mc.CropFile, mc.PhotoFile, mc.CounterSerial, mc.Glare, mc.Sharp, mc.Geo " +
                "FROM dbo.MoldCounter mc JOIN dbo.Mold m ON m.MoldId = mc.MoldId " +
                "WHERE mc.CounterValue IS NOT NULL AND (mc.CropFile IS NOT NULL OR mc.PhotoFile IS NOT NULL) " +
                "ORDER BY mc.Id DESC");
            var sb = new StringBuilder();
            sb.AppendLine("Id,ReadAt,MoldCode,Kind,Label_CounterValue,CropFile,PhotoFile,PhotoRoot,CounterSerial,Glare,Sharp,Geo");
            string root = PhotoStore.Root;
            foreach (DataRow r in dt.Rows)
            {
                sb.Append(CsvCell(r["Id"])).Append(',')
                  .Append(CsvCell(r["ReadAt"] is DateTime ? ((DateTime)r["ReadAt"]).ToString("yyyy-MM-dd HH:mm:ss") : "")).Append(',')
                  .Append(CsvCell(r["MoldCode"])).Append(',')
                  .Append(CsvCell(r["Kind"])).Append(',')
                  .Append(CsvCell(r["CounterValue"])).Append(',')
                  .Append(CsvCell(r["CropFile"])).Append(',')
                  .Append(CsvCell(r["PhotoFile"])).Append(',')
                  .Append(CsvCell(root)).Append(',')
                  .Append(CsvCell(r["CounterSerial"])).Append(',')
                  .Append(CsvCell(r["Glare"])).Append(',')
                  .Append(CsvCell(r["Sharp"])).Append(',')
                  .AppendLine(CsvCell(r["Geo"]));
            }
            var bom = new byte[] { 0xEF, 0xBB, 0xBF };
            var body = Encoding.UTF8.GetBytes(sb.ToString());
            var all = new byte[bom.Length + body.Length];
            Buffer.BlockCopy(bom, 0, all, 0, bom.Length);
            Buffer.BlockCopy(body, 0, all, bom.Length, body.Length);
            c.Audit("Xuất dataset OCR bộ đếm", dt.Rows.Count + " mẫu");
            return new RawResult
            {
                Data = all,
                ContentType = "text/csv; charset=utf-8",
                FileName = "Dataset_ShotCounter_" + DateTime.Now.ToString("yyyyMMdd") + ".csv"
            };
        }

        static string CsvCell(object v)
        {
            string s = v == null || v == DBNull.Value ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@')) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        // ================================================================== HTTP helper dùng chung (TLS 1.2)
        static string HttpPostJson(string url, string bodyJson, int timeoutMs, Dictionary<string, string> headers = null)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect = false;
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.ServicePoint.Expect100Continue = false;
            if (headers != null)
                foreach (var kv in headers) req.Headers[kv.Key] = kv.Value;

            byte[] data = Encoding.UTF8.GetBytes(bodyJson);
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);

            try
            {
                using (var res = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                int code = ex.Response is HttpWebResponse ? (int)((HttpWebResponse)ex.Response).StatusCode : 0;
                string detail = "";
                if (ex.Response != null)
                {
                    try
                    {
                        using (var sr = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8))
                            detail = sr.ReadToEnd();
                    }
                    catch { }
                }
                if (detail.Length > 700) detail = detail.Substring(0, 700) + "…";
                if (code == 429) throw new OcrQuotaException(detail);
                throw new ApiException(502, "Bộ OCR trả lỗi (" + ex.Message + ")" + (detail == "" ? "" : ": " + detail));
            }
        }

        static Dictionary<string, object> ExtractJsonObject(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            string s = text.Trim();
            if (s.StartsWith("```"))
            {
                int nl = s.IndexOf('\n');
                if (nl > 0) s = s.Substring(nl + 1);
                int end = s.LastIndexOf("```", StringComparison.Ordinal);
                if (end > 0) s = s.Substring(0, end);
                s = s.Trim();
            }
            int first = s.IndexOf('{'), last = s.LastIndexOf('}');
            if (first >= 0 && last > first) s = s.Substring(first, last - first + 1);
            var d = MiniJson.Parse(s) as Dictionary<string, object>;
            return d ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }

        class OcrQuotaException : Exception { public OcrQuotaException(string detail) : base(detail) { } }

        // ================================================================== Provider 1: Gemini Vision API
        class GeminiOcrProvider : IMoldTagOcrProvider
        {
            public string Name { get { return "gemini"; } }

            public OcrRawResult Recognize(byte[] jpegBytes, OcrOptions opt, string prompt)
            {
                if (string.IsNullOrEmpty(opt.ApiKey))
                    throw new ApiException(400, "Chưa cấu hình Gemini API Key. Quản trị vào Hệ thống → Cài đặt hệ thống (chip OCR) để nhập API Key (hoặc chuyển sang bộ OCR offline).");
                string defaultUrl = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(opt.Model) + ":generateContent";
                string url = !string.IsNullOrEmpty(opt.Endpoint) && IsAllowedProviderEndpoint("gemini", opt.Endpoint)
                    ? opt.Endpoint
                    : defaultUrl;

                var genCfg = Json.Obj("temperature", 0.0, "responseMimeType", "application/json", "maxOutputTokens", 320);
                string mres = (SysSettings.Text("moldOcrMediaRes") ?? "").Trim().ToUpperInvariant();   // giảm token ảnh: LOW ≈ 280, MEDIUM ≈ 560, HIGH ≈ 1120 (mặc định Gemini 3)
                if (mres == "LOW" || mres == "MEDIUM" || mres == "HIGH") genCfg["mediaResolution"] = "MEDIA_RESOLUTION_" + mres;
                if (opt.Model.IndexOf("gemini-3", StringComparison.OrdinalIgnoreCase) >= 0)
                    genCfg["thinkingConfig"] = Json.Obj("thinkingLevel", "minimal");
                else if (opt.Model.IndexOf("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase) >= 0)
                    genCfg["thinkingConfig"] = Json.Obj("thinkingBudget", 0);   // 2.5 Flash: tắt suy luận – nhanh, không ăn vào 320 token đầu ra

                var payload = Json.Obj(
                    "contents", new object[] {
                        Json.Obj("parts", new object[] {
                            Json.Obj("text", prompt),
                            Json.Obj("inline_data", Json.Obj("mime_type", "image/jpeg", "data", Convert.ToBase64String(jpegBytes)))
                        })
                    },
                    "generationConfig", genCfg);

                var headers = new Dictionary<string, string> { { "x-goog-api-key", opt.ApiKey } };
                string resp;
                try { resp = HttpPostJson(url, Json.Write(payload), opt.TimeoutMs, headers); }
                catch (ApiException ex) when (genCfg.ContainsKey("thinkingConfig") && ex.Message.IndexOf("Thinking level", StringComparison.OrdinalIgnoreCase) >= 0)
                {   // model (VD gemini-3.8-flash) không nhận mức suy luận "minimal" → gửi lại với "low"
                    genCfg["thinkingConfig"] = Json.Obj("thinkingLevel", "low");
                    resp = HttpPostJson(url, Json.Write(payload), opt.TimeoutMs, headers);
                }
                var root = MiniJson.Parse(resp) as Dictionary<string, object>;
                string text = "";
                var cands = root != null ? MiniJson.Arr(root, "candidates") : null;
                if (cands != null && cands.Count > 0)
                {
                    var cand = cands[0] as Dictionary<string, object>;
                    var content = cand != null ? MiniJson.Obj(cand, "content") : null;
                    var parts = content != null ? MiniJson.Arr(content, "parts") : null;
                    if (parts != null && parts.Count > 0)
                    {
                        var p0 = parts[0] as Dictionary<string, object>;
                        text = p0 != null ? MiniJson.Str(p0, "text", "") : "";
                    }
                }
                long inTok = 0, outTok = 0;
                var usage = root != null ? MiniJson.Obj(root, "usageMetadata") : null;
                if (usage != null)
                {
                    inTok = ReadLong(usage, "promptTokenCount");
                    outTok = ReadLong(usage, "candidatesTokenCount") + ReadLong(usage, "thoughtsTokenCount");
                }
                return new OcrRawResult { Fields = ExtractJsonObject(text), RawText = text, InTok = inTok, OutTok = outTok };
            }

            static long ReadLong(Dictionary<string, object> d, string key)
            {
                object v;
                if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
                try { return Math.Max(0, Convert.ToInt64(v, CultureInfo.InvariantCulture)); }
                catch { return 0; }
            }
        }

        // ================================================================== Provider 1b: Claude Vision API (Anthropic)
        class ClaudeOcrProvider : IMoldTagOcrProvider
        {
            public string Name { get { return "claude"; } }

            public OcrRawResult Recognize(byte[] jpegBytes, OcrOptions opt, string prompt)
            {
                if (string.IsNullOrEmpty(opt.ApiKey))
                    throw new ApiException(400, "Chưa cấu hình Claude API Key. Quản trị vào Hệ thống → Cài đặt hệ thống (chip OCR) để nhập API Key (sk-ant-...) hoặc cấu hình biến môi trường MES_AGENT_LLM_API_KEY trên server.");
                string url = !string.IsNullOrEmpty(opt.Endpoint) && IsAllowedProviderEndpoint("claude", opt.Endpoint)
                    ? opt.Endpoint
                    : "https://api.anthropic.com/v1/messages";
                string model = string.IsNullOrWhiteSpace(opt.Model) ? DefaultClaudeModel : opt.Model;

                var payload = Json.Obj(
                    "model", model,
                    "max_tokens", 1024,
                    "messages", new object[] {
                        Json.Obj("role", "user", "content", new object[] {
                            Json.Obj("type", "image", "source", Json.Obj(
                                "type", "base64",
                                "media_type", "image/jpeg",
                                "data", Convert.ToBase64String(jpegBytes))),
                            Json.Obj("type", "text", "text", prompt)
                        })
                    });

                var headers = new Dictionary<string, string>
                {
                    { "x-api-key", opt.ApiKey },
                    { "anthropic-version", "2023-06-01" }
                };
                string resp = HttpPostJson(url, Json.Write(payload), opt.TimeoutMs, headers);
                var root = MiniJson.Parse(resp) as Dictionary<string, object>;
                var sb = new StringBuilder();
                var blocks = root != null ? MiniJson.Arr(root, "content") : null;
                if (blocks != null)
                {
                    foreach (var item in blocks)
                    {
                        var b = item as Dictionary<string, object>;
                        if (b == null) continue;
                        if (string.Equals(MiniJson.Str(b, "type", ""), "text", StringComparison.OrdinalIgnoreCase))
                        {
                            string t = MiniJson.Str(b, "text", "");
                            if (!string.IsNullOrEmpty(t))
                            {
                                if (sb.Length > 0) sb.Append('\n');
                                sb.Append(t);
                            }
                        }
                    }
                }
                string text = sb.ToString();
                long inTok = 0, outTok = 0;
                var usage = root != null ? MiniJson.Obj(root, "usage") : null;
                if (usage != null)
                {
                    inTok = ReadLong(usage, "input_tokens");
                    outTok = ReadLong(usage, "output_tokens");
                }
                return new OcrRawResult { Fields = ExtractJsonObject(text), RawText = text, InTok = inTok, OutTok = outTok };
            }

            static long ReadLong(Dictionary<string, object> d, string key)
            {
                object v;
                if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
                try { return Math.Max(0, Convert.ToInt64(v, CultureInfo.InvariantCulture)); }
                catch { return 0; }
            }
        }

        // ================================================================== Provider 2: OpenAI-compatible Vision (Ollama / LM Studio / vLLM offline)
        class OpenAiCompatOcrProvider : IMoldTagOcrProvider
        {
            public string Name { get { return "openai_compat"; } }

            public OcrRawResult Recognize(byte[] jpegBytes, OcrOptions opt, string prompt)
            {
                if (string.IsNullOrEmpty(opt.Endpoint))
                    throw new ApiException(400, "Chưa nhập địa chỉ API bộ OCR nội bộ (VD: http://127.0.0.1:11434/v1/chat/completions) trong Cài đặt OCR.");
                var payload = Json.Obj(
                    "model", opt.Model,
                    "temperature", 0.0,
                    "messages", new object[] {
                        Json.Obj("role", "user", "content", new object[] {
                            Json.Obj("type", "text", "text", prompt),
                            Json.Obj("type", "image_url", "image_url", Json.Obj("url", "data:image/jpeg;base64," + Convert.ToBase64String(jpegBytes)))
                        })
                    });
                var headers = new Dictionary<string, string>();
                if (!string.IsNullOrEmpty(opt.ApiKey)) headers["Authorization"] = "Bearer " + opt.ApiKey;
                string resp = HttpPostJson(opt.Endpoint, Json.Write(payload), opt.TimeoutMs, headers);
                var root = MiniJson.Parse(resp) as Dictionary<string, object>;
                string text = "";
                var choices = root != null ? MiniJson.Arr(root, "choices") : null;
                if (choices != null && choices.Count > 0)
                {
                    var ch0 = choices[0] as Dictionary<string, object>;
                    var msg = ch0 != null ? MiniJson.Obj(ch0, "message") : null;
                    text = msg != null ? MiniJson.Str(msg, "content", "") : "";
                }
                return new OcrRawResult { Fields = ExtractJsonObject(text), RawText = text };
            }
        }

        // ================================================================== Provider 3: Script / lệnh OCR offline trên server
        class LocalCmdOcrProvider : IMoldTagOcrProvider
        {
            public string Name { get { return "local_cmd"; } }

            public OcrRawResult Recognize(byte[] jpegBytes, OcrOptions opt, string prompt)
            {
                if (string.IsNullOrEmpty(opt.Endpoint))
                    throw new ApiException(400, "Chưa cấu hình lệnh chạy script OCR nội bộ (tạo file Config\\ocr_local_cmd.txt cạnh MesWeb.exe trên máy chủ).");
                string tmp = Path.Combine(Path.GetTempPath(), "mes_tag_" + Guid.NewGuid().ToString("N") + ".jpg");
                try
                {
                    File.WriteAllBytes(tmp, jpegBytes);
                    string cmd = opt.Endpoint.Contains("{file}") ? opt.Endpoint.Replace("{file}", "\"" + tmp + "\"") : (opt.Endpoint + " \"" + tmp + "\"");
                    string stdout, stderr;
                    int code = RunProcess("cmd.exe", "/c " + cmd, opt.TimeoutMs, out stdout, out stderr);
                    if (code != 0)
                        throw new ApiException(502, "Script OCR nội bộ trả lỗi (mã " + code + "): " + (stderr.Length > 200 ? stderr.Substring(0, 200) : stderr));
                    var fields = ExtractJsonObject(stdout);
                    if (fields.Count == 0 && !string.IsNullOrWhiteSpace(stdout))
                        fields = ParseSamsungTagLines(stdout);
                    return new OcrRawResult { Fields = fields, RawText = stdout };
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            }
        }

        // ================================================================== Provider 4: Windows.Media.Ocr tích hợp sẵn (offline fallback)
        class WinOcrProvider : IMoldTagOcrProvider
        {
            public string Name { get { return "winocr"; } }

            public OcrRawResult Recognize(byte[] jpegBytes, OcrOptions opt, string prompt)
            {
                string tmp = Path.Combine(Path.GetTempPath(), "mes_wocr_" + Guid.NewGuid().ToString("N") + ".jpg");
                string psFile = Path.Combine(Path.GetTempPath(), "mes_wocr_" + Guid.NewGuid().ToString("N") + ".ps1");
                try
                {
                    File.WriteAllBytes(tmp, jpegBytes);
                    string ps =
                        "param([string]$Img)\r\n" +
                        "Add-Type -AssemblyName System.Drawing\r\n" +
                        "Add-Type -AssemblyName System.Runtime.WindowsRuntime\r\n" +
                        "[Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null\r\n" +
                        "[Windows.Graphics.Imaging.BitmapDecoder, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null\r\n" +
                        "[Windows.Storage.StorageFile, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null\r\n" +
                        "[Windows.Globalization.Language, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null\r\n" +
                        "$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]\r\n" +
                        "function Await($op, $t) { $x = $asTask.MakeGenericMethod($t).Invoke($null, @($op)); $x.Wait(); return $x.Result }\r\n" +
                        "$ocr = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage((New-Object Windows.Globalization.Language('en-US')))\r\n" +
                        "if (-not $ocr) { $ocr = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages() }\r\n" +
                        "$best = ''\r\n" +
                        "foreach ($rot in @([System.Drawing.RotateFlipType]::Rotate270FlipNone, [System.Drawing.RotateFlipType]::RotateNoneFlipNone, [System.Drawing.RotateFlipType]::Rotate90FlipNone)) {\r\n" +
                        "  $b = [System.Drawing.Image]::FromFile($Img); $b.RotateFlip($rot)\r\n" +
                        "  $t2 = [System.IO.Path]::GetTempFileName() + '.jpg'; $b.Save($t2, [System.Drawing.Imaging.ImageFormat]::Jpeg); $b.Dispose()\r\n" +
                        "  $sf = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($t2)) ([Windows.Storage.StorageFile])\r\n" +
                        "  $st = Await ($sf.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])\r\n" +
                        "  $dec = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($st)) ([Windows.Graphics.Imaging.BitmapDecoder])\r\n" +
                        "  $sb = Await ($dec.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])\r\n" +
                        "  $res = Await ($ocr.RecognizeAsync($sb)) ([Windows.Media.Ocr.OcrResult])\r\n" +
                        "  $txt = ($res.Lines | ForEach-Object { $_.Text }) -join \"`n\"\r\n" +
                        "  $st.Dispose(); Remove-Item $t2 -Force -ErrorAction SilentlyContinue\r\n" +
                        "  if ($txt.Length -gt $best.Length) { $best = $txt }\r\n" +
                        "}\r\n" +
                        "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\r\n" +
                        "Write-Output $best\r\n";
                    File.WriteAllText(psFile, ps, new UTF8Encoding(true));
                    string stdout, stderr;
                    int code = RunProcess("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + psFile + "\" -Img \"" + tmp + "\"", opt.TimeoutMs, out stdout, out stderr);
                    if (code != 0)
                        throw new ApiException(502, "Windows OCR lỗi: " + (stderr.Length > 200 ? stderr.Substring(0, 200) : stderr));
                    return new OcrRawResult { Fields = prompt == CounterPrompt ? ParseCounterLines(stdout) : ParseSamsungTagLines(stdout), RawText = stdout };
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    try { if (File.Exists(psFile)) File.Delete(psFile); } catch { }
                }
            }
        }

        static Dictionary<string, object> ParseCounterLines(string raw)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(raw)) return d;
            var m = Regex.Match(raw, @"\b(\d{4,8})\b");
            if (m.Success) { d["raw"] = m.Groups[1].Value; d["value"] = long.Parse(m.Groups[1].Value); }
            var ms = Regex.Match(raw, @"\b(CSC[A-Z0-9]{6,20})\b", RegexOptions.IgnoreCase);
            if (ms.Success) d["serial"] = ms.Groups[1].Value.ToUpperInvariant();
            return d;
        }

        static Dictionary<string, object> ParseSamsungTagLines(string raw)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(raw)) return d;
            var lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
            string joined = string.Join("\n", lines);

            var mDate = Regex.Match(joined, @"\b(20\d{2})\s*[/.\-]\s*(\d{1,2})\b");
            if (mDate.Success) d["madeDate"] = mDate.Groups[1].Value + "/" + mDate.Groups[2].Value.PadLeft(2, '0');

            var mSize = Regex.Match(joined, @"(\d{2,4}(?:\.\d+)?)\s*[xX\*×]\s*(\d{2,4}(?:\.\d+)?)\s*[xX\*×]\s*(\d{2,4}(?:\.\d+)?)");
            if (mSize.Success) d["sizeMm"] = mSize.Groups[1].Value + " x " + mSize.Groups[2].Value + " x " + mSize.Groups[3].Value;

            var mCode = Regex.Match(joined, @"\b([A-Z]{2}\d{2}-\d{4,6}[A-Z]\d{2,3})\b");
            if (mCode.Success) d["partCode"] = mCode.Groups[1].Value;

            var mEd = Regex.Match(joined, @"((?:V\d+\s*/\s*)?#\s*\d+\s*/\s*\d+\s*[xX\*×]\s*\d+\s*[xX\*×]\s*\d+(?:\s*\([^\)\n]+\))?)");
            if (mEd.Success) d["editionCav"] = mEd.Groups[1].Value.Trim();

            var mAsset = Regex.Match(joined, @"\b([HJRTK]\d{5,7})\b");
            if (mAsset.Success) d["assetCode"] = mAsset.Groups[1].Value;

            var mModel = Regex.Match(joined, @"\b((?:SM|EF|XE)-[A-Z0-9()]+|XE\d+[A-Z0-9]+)\b");
            if (mModel.Success) d["model"] = mModel.Groups[1].Value;

            var mWeight = Regex.Match(joined, @"(\d{2,4}(?:\.\d+)?)\s*\(?kg\)?", RegexOptions.IgnoreCase);
            if (mWeight.Success) d["weightKg"] = mWeight.Groups[1].Value;

            return d;
        }

        static int RunProcess(string file, string args, int timeoutMs, out string stdout, out string stderr)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(psi))
            {
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    Program.KillTree(p);        // 03/12/2026 (D4.6): diệt cả cây tiến trình con (cmd → python…)
                    throw new ApiException(504, "Bộ OCR chạy quá thời gian (" + (timeoutMs / 1000) + " giây).");
                }
                stdout = outTask.Result ?? "";
                stderr = errTask.Result ?? "";
                return p.ExitCode;
            }
        }
    }
}
