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
    /// <summary>OCR bộ đếm shot, xử lý/cắt ảnh JPEG, xuất dataset và các bộ OCR provider cho MoldTagOcrApi.</summary>
    internal static partial class MoldTagOcrApi
    {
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
            double[] quad = ParseQuad(f.ContainsKey("quad") ? f["quad"] : null);
            int[] quadInt = null;
            if (quad != null)
            {
                quadInt = new int[8];
                for (int i = 0; i < 8; i++) quadInt[i] = (int)Math.Round(quad[i]);
            }
            string cropDataUrl = CropDigitsJpeg(jpeg, box, quad, rawDigits.Length);

            var geoObj = Json.Obj("src", "api", "engine", opt.Engine);
            geoObj["model"] = usedModel;
            if (box != null) geoObj["box"] = box;
            if (quadInt != null) geoObj["quad"] = quadInt;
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
                            double lim = dev > 0 ? Math.Max(SysSettings.Int("moldDevPlusShots"), SysSettings.Num("moldDevPlusPct") / 100.0 * baseShots) : Math.Max(SysSettings.Int("moldDevShots"), SysSettings.Num("moldDevPct") / 100.0 * baseShots);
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
                "quad", quadInt,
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

        /// <summary>Phân tích tứ giác 4 góc dãy số [[x,y]×4] (thang 0..1000), kiểm tra lồi, diện tích và hướng ngang; xoay 1 bước nếu AI trả dọc 90°.</summary>
        static double[] ParseQuad(object o)
        {
            var arr = o as List<object>;
            if (arr == null || arr.Count != 4) return null;
            var q = new double[8];
            for (int i = 0; i < 4; i++)
            {
                var pt = arr[i] as List<object>;
                if (pt == null || pt.Count != 2) return null;
                double x, y;
                if (pt[0] == null || !double.TryParse(Convert.ToString(pt[0], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) || double.IsNaN(x) || double.IsInfinity(x))
                    return null;
                if (pt[1] == null || !double.TryParse(Convert.ToString(pt[1], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out y) || double.IsNaN(y) || double.IsInfinity(y))
                    return null;
                q[i * 2] = Math.Max(0.0, Math.Min(1000.0, x));
                q[i * 2 + 1] = Math.Max(0.0, Math.Min(1000.0, y));
            }

            if (!IsConvexPositiveArea(q)) return null;

            // Ngược chiều kim đồng hồ (trên ảnh, y xuống) -> đảo về TL,TR,BR,BL
            double sa = 0.0;
            for (int i = 0; i < 4; i++) { int j = (i + 1) & 3; sa += q[i * 2] * q[j * 2 + 1] - q[j * 2] * q[i * 2 + 1]; }
            if (sa < 0) q = new[] { q[0], q[1], q[6], q[7], q[4], q[5], q[2], q[3] };

            double top = EdgeLen(q, 0, 1);
            double left = EdgeLen(q, 0, 3);
            if (left > 1e-3 && top >= 1.5 * left) return q;

            if (top > 1e-3 && left >= 1.5 * top)
            {
                // Xoay vòng thứ tự điểm 1 bước (bl→tl, tl→tr, tr→br, br→bl) khi AI trả xoay 90°
                var rot = new[] { q[6], q[7], q[0], q[1], q[2], q[3], q[4], q[5] };
                if (IsConvexPositiveArea(rot))
                {
                    double rTop = EdgeLen(rot, 0, 1);
                    double rLeft = EdgeLen(rot, 0, 3);
                    if (rLeft > 1e-3 && rTop >= 1.5 * rLeft) return rot;
                }
            }
            return null;
        }

        static double EdgeLen(double[] q, int i, int j)
        {
            double dx = q[j * 2] - q[i * 2], dy = q[j * 2 + 1] - q[i * 2 + 1];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        static bool IsConvexPositiveArea(double[] q)
        {
            double area2 = 0.0;
            int sign = 0;
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) & 3, k = (i + 2) & 3;
                double x1 = q[i * 2], y1 = q[i * 2 + 1];
                double x2 = q[j * 2], y2 = q[j * 2 + 1];
                double x3 = q[k * 2], y3 = q[k * 2 + 1];
                area2 += x1 * y2 - x2 * y1;
                double cross = (x2 - x1) * (y3 - y2) - (y2 - y1) * (x3 - x2);
                if (Math.Abs(cross) < 1e-3) return false;
                int s = cross > 0 ? 1 : -1;
                if (sign == 0) sign = s;
                else if (sign != s) return false;
            }
            return Math.Abs(area2) * 0.5 > 1.0;
        }

        /// <summary>Cắt dải chữ số từ ảnh gốc (xoay thẳng, cắt sát, cao 96px) qua OcrDigitCrop; không tìm được chữ số thì OcrDigitCrop tự rơi về cắt theo box.</summary>
        static string CropDigitsJpeg(byte[] jpeg, int[] box, double[] quad, int expectDigits)
        {
            if (box == null && quad == null) return null;
            try
            {
                using (var ms = new MemoryStream(jpeg))
                using (var rawBmp = new Bitmap(ms))
                using (var crop = OcrDigitCrop.Crop(rawBmp, box, quad, expectDigits))
                {
                    if (crop == null) return null;
                    return "data:image/jpeg;base64," + Convert.ToBase64String(EncodeJpeg(crop, 92L));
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
