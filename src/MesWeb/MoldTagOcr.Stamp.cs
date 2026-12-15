using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Đọc số đục trên thân khuôn bằng AI OCR cho MoldTagOcrApi (15/12/2026).</summary>
    internal static partial class MoldTagOcrApi
    {
        const string StampPrompt =
            "You read stamped shot numbers punched directly into the metal surface of an injection mold next to the shot counter. " +
            "Return ONLY a valid JSON object (no markdown fences, no commentary) with these exact keys: " +
            "{\"stamps\":[],\"counter\":null}. " +
            "Rules: " +
            "stamps = array of integers for EVERY number physically stamped/engraved into the mold metal (typically 4 to 7 digits per line, one integer per stamped line, ordered from top to bottom). " +
            "Do NOT include numbers shown on the counter LCD or mechanical digit wheels, paper stickers, printed labels, short cavity/position markings (like C1, C2, C4, M2, M4, 6, 8), or the timestamp/name watermark text at the bottom of the photo. " +
            "The photo may be rotated or upside down: inspect every digit carefully from left to right and never drop any digit. Return [] if no stamped numbers are visible. " +
            "counter = integer shot count currently shown on the shot counter display, or null if unreadable.";

        static object StampOcr(Ctx c)
        {
            if (!MoldStampApi.Installed())
                throw new ApiException(503, "Chưa cài Database\\109_SoDucKhuon.sql.");
            int moldId = c.NeedInt("moldId");
            string dataUrl = c.S("photo", "");
            byte[] jpeg;
            if (!string.IsNullOrWhiteSpace(dataUrl))
            {
                jpeg = DecodeJpeg(dataUrl);
            }
            else
            {
                string cs = c.S("counterId");
                if (string.IsNullOrWhiteSpace(cs)) throw new ApiException(400, "Chưa có ảnh bộ đếm.");
                int cid = Ctx.ParseInt(cs, "counterId");
                var dt = Sql.Query("SELECT PhotoFile FROM dbo.MoldCounter WHERE Id = @id AND MoldId = @m", "@id", cid, "@m", moldId);
                if (dt.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy dòng bộ đếm của khuôn này.");
                string rel = dt.Rows[0]["PhotoFile"] as string;
                if (string.IsNullOrWhiteSpace(rel)) throw new ApiException(404, "Dòng bộ đếm này chưa có ảnh.");
                jpeg = PhotoStore.Read(rel);
                if (jpeg == null) throw new ApiException(404, "Ảnh không còn (đã quá thời gian lưu hoặc bị xóa).");
            }

            string reqEngine = c.Session != null && c.Session.Role >= Role.Admin ? c.S("engine", null) : null;
            var opt = CurrentOptions(reqEngine);
            if (opt.Engine != "gemini" && opt.Engine != "claude" && opt.Engine != "openai_compat")
                throw new ApiException(400, "Bộ OCR hiện tại không đọc được số đục – chọn Gemini hoặc Claude ở Cài đặt hệ thống.");
            IMoldTagOcrProvider provider;
            if (!Providers.TryGetValue(opt.Engine, out provider))
                throw new ApiException(400, "Bộ OCR không được hỗ trợ: " + opt.Engine);

            byte[] apiJpeg = ShrinkJpegForApi(jpeg, 1024, 82);
            string usedModel;
            long ms;
            OcrRawResult res;
            if (!OcrGate.Wait(60000))
                throw new ApiException(503, "Máy chủ đang bận đọc ảnh, thử lại sau ít giây.");
            try { res = RecognizeLogged(provider, apiJpeg, opt, StampPrompt, "số đục khuôn", out usedModel, out ms); }
            finally { OcrGate.Release(); }

            var f = res.Fields ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var ocrStamps = new List<long>();
            object stObj;
            if (f.TryGetValue("stamps", out stObj) && stObj is IEnumerable<object>)
            {
                var seen = new HashSet<long>();
                foreach (var item in (IEnumerable<object>)stObj)
                {
                    if (item == null) continue;
                    string ds = Regex.Replace(Convert.ToString(item, CultureInfo.InvariantCulture), @"[^\d]", "");
                    long v;
                    if (ds != "" && long.TryParse(ds, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v >= 1 && v <= 99999999L && seen.Add(v))
                        ocrStamps.Add(v);
                }
            }

            long? counter = null;
            object co;
            if (f.TryGetValue("counter", out co) && co != null)
            {
                string ds = Regex.Replace(Convert.ToString(co, CultureInfo.InvariantCulture), @"[^\d]", "");
                long cv;
                if (ds != "" && long.TryParse(ds, NumberStyles.Integer, CultureInfo.InvariantCulture, out cv) && cv >= 0 && cv <= 999999999L)
                    counter = cv;
            }

            var dtStored = Sql.Query(
                "SELECT StampValue FROM dbo.MoldStamp WHERE MoldId = @k " +
                "ORDER BY CASE WHEN StampedAt IS NULL THEN 0 ELSE 1 END, StampedAt ASC, Id ASC",
                "@k", moldId);
            var stored = new List<long>(dtStored.Rows.Count);
            var storedSet = new HashSet<long>();
            long total = 0;
            foreach (DataRow r in dtStored.Rows)
            {
                long v = Convert.ToInt64(r[0]);
                stored.Add(v);
                storedSet.Add(v);
                total += v;
            }

            var known = new List<long>();
            var diff = new List<long>();
            foreach (long v in ocrStamps)
            {
                if (storedSet.Contains(v)) known.Add(v);
                else diff.Add(v);
            }

            long ocrSum = 0;
            foreach (long v in ocrStamps) ocrSum += v;

            var fresh = new List<long>();
            string warn = null;
            bool matchTotal = false;
            if (ocrStamps.Count == 0)
            {
                warn = "Không thấy số đục trong ảnh.";
            }
            else if (total > 0 && ocrSum == total)
            {
                // Khuôn nạp 1 dòng tổng cũ nhưng ảnh có nhiều dòng đục có tổng khớp nhau (15/12/2026)
                matchTotal = true;
            }
            else if (ocrStamps.Count > stored.Count)
            {
                fresh = diff;
            }
            else if (diff.Count > 0)
            {
                warn = "Số đục đọc được khác số đã lưu – nghi đọc sai, không đề xuất thêm.";
            }

            return Json.Obj(
                "stamps", ocrStamps,
                "counter", counter,
                "known", known,
                "fresh", fresh,
                "stored", stored,
                "total", total,
                "matchTotal", matchTotal,
                "model", usedModel,
                "ms", ms,
                "warn", warn);
        }
    }
}
