using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Phân tích chu kỳ thực tế và lịch sử chu kỳ chuẩn theo khuôn (tách từ Analysis.cs).</summary>
    internal static partial class AnalysisApi
    {
        // ================================================================== A4: Chu kỳ thực tế & lịch sử chu kỳ chuẩn (19/12/2026)
        class CycCacheEntry { public DateTime At; public object Data; }
        static readonly object _cycLock = new object();
        static readonly Dictionary<string, CycCacheEntry> _cycCache = new Dictionary<string, CycCacheEntry>();
        static bool? _stdHist; static DateTime _stdHistChecked;

        internal static void InvalidateCyclesCache()
        {
            lock (_cycLock) _cycCache.Clear();
        }

        internal static bool HasStdHist()
        {
            if (_stdHist == true || (_stdHist.HasValue && (DateTime.Now - _stdHistChecked).TotalSeconds < 60)) return _stdHist.Value;
            try
            {
                _stdHist = Convert.ToInt32(Sql.Scalar(
                    "SELECT CASE WHEN OBJECT_ID(N'dbo.MoldStdCycleHist', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.vw_MoldStdCycle', N'V') IS NOT NULL THEN 1 ELSE 0 END")) == 1;
            }
            catch { _stdHist = false; }
            _stdHistChecked = DateTime.Now;
            return _stdHist.Value;
        }

        internal sealed class CycBucket { public double C; public long N; }
        internal sealed class CycSummary { public long Shots; public double Median, P10, P90, Avg; }

        internal static List<CycBucket> SortBuckets(Dictionary<double, long> hist)
        {
            return hist.OrderBy(kv => kv.Key).Select(kv => new CycBucket { C = kv.Key, N = kv.Value }).ToList();
        }

        static double CycQuantile(List<CycBucket> sorted, long total, double p)
        {
            if (sorted.Count == 1 || total <= 1) return sorted[0].C;
            double pos = p * (total - 1);
            long loIdx = (long)Math.Floor(pos), hiIdx = (long)Math.Ceiling(pos);
            double vLo = sorted[0].C, vHi = sorted[sorted.Count - 1].C;
            long acc = 0; bool gotLo = false;
            for (int i = 0; i < sorted.Count; i++)
            {
                acc += sorted[i].N;
                if (!gotLo && loIdx < acc) { vLo = sorted[i].C; gotLo = true; }
                if (hiIdx < acc) { vHi = sorted[i].C; break; }
            }
            return vLo + (vHi - vLo) * (pos - loIdx);
        }

        internal static CycSummary CalcStatsFromSorted(List<CycBucket> sorted)
        {
            long n = 0; double sum = 0;
            for (int i = 0; i < sorted.Count; i++) { n += sorted[i].N; sum += sorted[i].C * sorted[i].N; }
            if (n <= 0) return null;
            return new CycSummary
            {
                Shots = n,
                Median = Math.Round(CycQuantile(sorted, n, 0.5), 2),
                P10 = Math.Round(CycQuantile(sorted, n, 0.1), 2),
                P90 = Math.Round(CycQuantile(sorted, n, 0.9), 2),
                Avg = Math.Round(sum / n, 2)
            };
        }

        internal static CycSummary CalcFilteredStats(Dictionary<double, long> hist, double loFactor, double hiFactor, out Dictionary<double, long> filtered)
        {
            filtered = null;
            if (hist == null || hist.Count == 0) return null;
            var raw = SortBuckets(hist);
            long rawN = 0;
            for (int i = 0; i < raw.Count; i++) rawN += raw[i].N;
            if (rawN <= 0) return null;
            double m0 = CycQuantile(raw, rawN, 0.5);
            double loB = loFactor * m0 - 1e-9, hiB = hiFactor * m0 + 1e-9;

            var kept = new List<CycBucket>(raw.Count);
            filtered = new Dictionary<double, long>();
            for (int i = 0; i < raw.Count; i++)
            {
                var b = raw[i];
                if (b.C < loB || b.C > hiB) continue;
                kept.Add(b);
                filtered[b.C] = b.N;
            }
            return CalcStatsFromSorted(kept);
        }

        /// <summary>GET /api/analysis/cycles?from&amp;to&amp;machine – thống kê chu kỳ thực tế đã lọc ngoại lai theo trung vị (không lọc theo chuẩn).</summary>
        static object Cycles(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            if ((to - from).TotalDays > 91) throw new ApiException(400, "Chọn tối đa 92 ngày.");
            int? m = c.QInt("machine");
            double lo = SysSettings.Num("cycOutLo"), hi = SysSettings.Num("cycOutHi"), devPct = SysSettings.Num("cycDevPct");
            int minShots = SysSettings.Int("cycMinShots");

            string ck = from.ToString("yyyyMMdd") + "|" + to.ToString("yyyyMMdd") + "|" + (m.HasValue ? m.Value.ToString(CultureInfo.InvariantCulture) : "") +
                        "|" + lo.ToString(CultureInfo.InvariantCulture) + "|" + hi.ToString(CultureInfo.InvariantCulture) + "|" + minShots + "|" + devPct.ToString(CultureInfo.InvariantCulture);
            lock (_cycLock)
            {
                CycCacheEntry ce;
                if (_cycCache.TryGetValue(ck, out ce) && (DateTime.Now - ce.At).TotalMinutes < 5)
                    return ce.Data;
            }

            var dtHist = Sql.Query(
                "SELECT i.MoldId, s.MachineId, CAST(ROUND(s.CycleTimeSec, 1) AS decimal(7,1)) AS C, COUNT(*) AS N " +
                "FROM dbo.Shot s JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime) " +
                "WHERE i.MoldId IS NOT NULL AND s.Ts >= @a AND s.Ts < @b AND s.ShotDelta = 1 AND s.CycleTimeSec > 0 AND s.CycleTimeSec < 3600 AND (@m IS NULL OR s.MachineId = @m) " +
                "GROUP BY i.MoldId, s.MachineId, CAST(ROUND(s.CycleTimeSec, 1) AS decimal(7,1))",
                "@a", from, "@b", to.AddDays(1), "@m", (object)m);

            var byMold = new Dictionary<int, Dictionary<int, Dictionary<double, long>>>();
            foreach (DataRow r in dtHist.Rows)
            {
                int moldId = Convert.ToInt32(r[0]), machId = Convert.ToInt32(r[1]);
                double cyc = Convert.ToDouble(r[2]); long cnt = Convert.ToInt64(r[3]);
                Dictionary<int, Dictionary<double, long>> byMach;
                if (!byMold.TryGetValue(moldId, out byMach)) { byMach = new Dictionary<int, Dictionary<double, long>>(); byMold[moldId] = byMach; }
                Dictionary<double, long> hist;
                if (!byMach.TryGetValue(machId, out hist)) { hist = new Dictionary<double, long>(); byMach[machId] = hist; }
                long oldN; hist[cyc] = (hist.TryGetValue(cyc, out oldN) ? oldN : 0) + cnt;
            }

            var rows = new List<Dictionary<string, object>>();
            if (byMold.Count > 0)
            {
                var mNames = new Dictionary<int, string>();
                foreach (DataRow mr in Sql.Query("SELECT MachineId, Code FROM dbo.Machine").Rows)
                    mNames[Convert.ToInt32(mr[0])] = Convert.ToString(mr[1]);

                bool hasHist = HasStdHist();
                var moldInfo = new Dictionary<int, DataRow>();
                var dtMold = Sql.Query(
                    "SELECT md.MoldId, " + MoldName + " AS Mold, md.ProductName, md.StdCycleSec, md.Cavity, " +
                    (hasHist ? "(SELECT MAX(h.EffectiveFrom) FROM dbo.MoldStdCycleHist h WHERE h.MoldId = md.MoldId AND h.Source <> 'goc')" : "CAST(NULL AS datetime2(0))") + " AS StdSince " +
                    "FROM dbo.Mold md");
                foreach (DataRow kr in dtMold.Rows)
                    moldInfo[Convert.ToInt32(kr["MoldId"])] = kr;

                foreach (var kv in byMold)
                {
                    int moldId = kv.Key;
                    DataRow kr;
                    if (!moldInfo.TryGetValue(moldId, out kr)) continue;
                    double std = kr["StdCycleSec"] is DBNull ? 0 : Math.Round(Convert.ToDouble(kr["StdCycleSec"]), 2);
                    int cav = kr["Cavity"] is DBNull ? 1 : Convert.ToInt32(kr["Cavity"]);
                    object stdSince = kr["StdSince"] is DBNull ? null : kr["StdSince"];

                    var machList = new List<Dictionary<string, object>>();
                    var moldHist = new Dictionary<double, long>();
                    foreach (var mkv in kv.Value)
                    {
                        Dictionary<double, long> kept;
                        var st = CalcFilteredStats(mkv.Value, lo, hi, out kept);
                        if (st == null || st.Shots < minShots) continue;
                        foreach (var hk in kept)
                        {
                            long prev; moldHist[hk.Key] = (moldHist.TryGetValue(hk.Key, out prev) ? prev : 0) + hk.Value;
                        }
                        string mCode; mNames.TryGetValue(mkv.Key, out mCode);
                        double? mDev = std > 0 ? (double?)Math.Round((st.Median - std) / std * 100.0, 1) : null;
                        machList.Add(Json.Obj("MachineId", mkv.Key, "Machine", mCode ?? ("#" + mkv.Key),
                            "Shots", st.Shots, "Median", st.Median, "P10", st.P10, "P90", st.P90, "Avg", st.Avg, "DevPct", mDev));
                    }
                    if (machList.Count == 0) continue;
                    machList.Sort((a, b) => Convert.ToInt64(b["Shots"]).CompareTo(Convert.ToInt64(a["Shots"])));

                    var mSt = CalcStatsFromSorted(SortBuckets(moldHist));
                    if (mSt == null) continue;
                    double? kDev = std > 0 ? (double?)Math.Round((mSt.Median - std) / std * 100.0, 1) : null;
                    rows.Add(Json.Obj(
                        "MoldId", moldId, "Mold", Convert.ToString(kr["Mold"]), "ProductName", kr["ProductName"] is DBNull ? null : Convert.ToString(kr["ProductName"]),
                        "Std", std, "StdSince", stdSince, "Cavity", cav,
                        "Shots", mSt.Shots, "Median", mSt.Median, "P10", mSt.P10, "P90", mSt.P90, "DevPct", kDev,
                        "machines", machList));
                }

                rows.Sort((a, b) =>
                {
                    double da = a["DevPct"] == null ? -1.0 : Math.Abs(Convert.ToDouble(a["DevPct"]));
                    double db = b["DevPct"] == null ? -1.0 : Math.Abs(Convert.ToDouble(b["DevPct"]));
                    int cmp = db.CompareTo(da);
                    return cmp != 0 ? cmp : Convert.ToInt64(b["Shots"]).CompareTo(Convert.ToInt64(a["Shots"]));
                });
            }

            var res = Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"),
                "lo", lo, "hi", hi, "minShots", minShots, "devPct", devPct, "rows", rows);
            lock (_cycLock)
            {
                if (_cycCache.Count > 32) _cycCache.Clear();
                _cycCache[ck] = new CycCacheEntry { At = DateTime.Now, Data = res };
            }
            return res;
        }

        /// <summary>GET /api/analysis/cycles/series?mold&amp;from&amp;to&amp;machine – chuỗi trung vị theo giờ của 1 khuôn và bậc thang chu kỳ chuẩn.</summary>
        static object CyclesSeries(Ctx c)
        {
            int moldId = c.QInt("mold") ?? 0;
            if (moldId <= 0) throw new ApiException(400, "Chưa chọn khuôn.");
            DateTime from, to; Days(c, out from, out to);
            if ((to - from).TotalDays > 91) throw new ApiException(400, "Chọn tối đa 92 ngày.");
            int? m = c.QInt("machine");
            double lo = SysSettings.Num("cycOutLo"), hi = SysSettings.Num("cycOutHi");
            DateTime rangeA = from, rangeB = to.AddDays(1);

            var dt = Sql.Query(
                "SELECT s.MachineId, DATEADD(hour, DATEDIFF(hour, '20000101', s.Ts), CAST('20000101' AS datetime2(0))) AS H0, " +
                "  CAST(ROUND(s.CycleTimeSec, 1) AS decimal(7,1)) AS C, COUNT(*) AS N " +
                "FROM dbo.Shot s JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime) " +
                "WHERE i.MoldId = @k AND s.Ts >= @a AND s.Ts < @b AND s.ShotDelta = 1 AND s.CycleTimeSec > 0 AND s.CycleTimeSec < 3600 AND (@m IS NULL OR s.MachineId = @m) " +
                "GROUP BY s.MachineId, DATEADD(hour, DATEDIFF(hour, '20000101', s.Ts), CAST('20000101' AS datetime2(0))), CAST(ROUND(s.CycleTimeSec, 1) AS decimal(7,1))",
                "@k", moldId, "@a", rangeA, "@b", rangeB, "@m", (object)m);

            var allByM = new Dictionary<int, Dictionary<double, long>>();
            var hrByM = new Dictionary<int, SortedDictionary<DateTime, Dictionary<double, long>>>();
            foreach (DataRow r in dt.Rows)
            {
                int machId = Convert.ToInt32(r[0]); DateTime h0 = (DateTime)r[1];
                double cyc = Convert.ToDouble(r[2]); long cnt = Convert.ToInt64(r[3]);
                Dictionary<double, long> tot;
                if (!allByM.TryGetValue(machId, out tot)) { tot = new Dictionary<double, long>(); allByM[machId] = tot; }
                long oldN; tot[cyc] = (tot.TryGetValue(cyc, out oldN) ? oldN : 0) + cnt;

                SortedDictionary<DateTime, Dictionary<double, long>> hMap;
                if (!hrByM.TryGetValue(machId, out hMap)) { hMap = new SortedDictionary<DateTime, Dictionary<double, long>>(); hrByM[machId] = hMap; }
                Dictionary<double, long> hHist;
                if (!hMap.TryGetValue(h0, out hHist)) { hHist = new Dictionary<double, long>(); hMap[h0] = hHist; }
                long oldHn; hHist[cyc] = (hHist.TryGetValue(cyc, out oldHn) ? oldHn : 0) + cnt;
            }

            var mNames = new Dictionary<int, string>();
            if (allByM.Count > 0)
                foreach (DataRow mr in Sql.Query("SELECT MachineId, Code FROM dbo.Machine").Rows)
                    mNames[Convert.ToInt32(mr[0])] = Convert.ToString(mr[1]);

            var machines = new List<Dictionary<string, object>>();
            foreach (var kv in allByM)
            {
                int machId = kv.Key;
                var allSorted = SortBuckets(kv.Value);
                long allN = 0;
                for (int i = 0; i < allSorted.Count; i++) allN += allSorted[i].N;
                if (allN <= 0) continue;
                double m0 = CycQuantile(allSorted, allN, 0.5);
                double loB = lo * m0 - 1e-9, hiB = hi * m0 + 1e-9;

                var pts = new List<object[]>();
                foreach (var hkv in hrByM[machId])
                {
                    var kept = new List<CycBucket>();
                    long hn = 0;
                    foreach (var bk in hkv.Value)
                    {
                        if (bk.Key < loB || bk.Key > hiB) continue;
                        kept.Add(new CycBucket { C = bk.Key, N = bk.Value });
                        hn += bk.Value;
                    }
                    if (hn < 5) continue;
                    kept.Sort((a, b) => a.C.CompareTo(b.C));
                    pts.Add(new object[] { hkv.Key, Math.Round(CycQuantile(kept, hn, 0.5), 2) });
                }
                if (pts.Count == 0) continue;
                string mCode; mNames.TryGetValue(machId, out mCode);
                machines.Add(Json.Obj("MachineId", machId, "Machine", mCode ?? ("#" + machId), "points", pts));
            }
            machines.Sort((a, b) => string.Compare(Convert.ToString(a["Machine"]), Convert.ToString(b["Machine"]), StringComparison.OrdinalIgnoreCase));

            var stdPts = new List<object[]>();
            if (HasStdHist())
            {
                var dtStd = Sql.Query(
                    "SELECT StdCycleSec, ValidFrom FROM dbo.vw_MoldStdCycle WHERE MoldId = @k AND ValidFrom < @b AND ValidTo > @a ORDER BY ValidFrom",
                    "@k", moldId, "@a", rangeA, "@b", rangeB);
                foreach (DataRow sr in dtStd.Rows)
                {
                    DateTime vf = (DateTime)sr["ValidFrom"];
                    stdPts.Add(new object[] { vf < rangeA ? rangeA : vf, Math.Round(Convert.ToDouble(sr["StdCycleSec"]), 2) });
                }
            }
            else
            {
                object v = Sql.Scalar("SELECT StdCycleSec FROM dbo.Mold WHERE MoldId = @k", "@k", moldId);
                if (v != null && !(v is DBNull))
                    stdPts.Add(new object[] { rangeA, Math.Round(Convert.ToDouble(v), 2) });
            }

            return Json.Obj("machines", machines, "std", stdPts);
        }

        /// <summary>GET /api/analysis/cycles/hist?mold – tối đa 200 dòng lịch sử đổi chu kỳ chuẩn của khuôn.</summary>
        static object CyclesHist(Ctx c)
        {
            int moldId = c.QInt("mold") ?? 0;
            if (moldId <= 0) throw new ApiException(400, "Chưa chọn khuôn.");
            if (!HasStdHist()) return new object[0];
            return Sql.Query(
                "SELECT TOP (200) Id, EffectiveFrom, OldStdCycleSec, StdCycleSec, ChangedBy, Source, Note " +
                "FROM dbo.MoldStdCycleHist WHERE MoldId = @k ORDER BY EffectiveFrom DESC, Id DESC",
                "@k", moldId);
        }

        /// <summary>POST /api/analysis/cycles/apply { mold, std, note } – Quản trị cập nhật chu kỳ chuẩn hiệu lực từ lúc lưu.</summary>
        static object CyclesApply(Ctx c)
        {
            int moldId = c.NeedInt("mold");
            string stdRaw = c.S("std", "");
            double stdVal;
            if (!double.TryParse((stdRaw ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out stdVal)
                || double.IsNaN(stdVal) || double.IsInfinity(stdVal) || stdVal <= 0 || stdVal > 600)
                throw new ApiException(400, "Chu kỳ chuẩn phải lớn hơn 0 và tối đa 600 giây.");
            decimal newStd = Math.Round((decimal)stdVal, 2, MidpointRounding.AwayFromZero);
            if (newStd <= 0 || newStd > 600m)
                throw new ApiException(400, "Chu kỳ chuẩn phải lớn hơn 0 và tối đa 600 giây.");
            string note = (c.S("note", "") ?? "").Trim();
            if (note.Length > 200) note = note.Substring(0, 200);

            var dt = Sql.Query("SELECT " + MoldName + " AS Mold, StdCycleSec FROM dbo.Mold md WHERE md.MoldId = @k", "@k", moldId);
            if (dt.Rows.Count != 1) throw new ApiException(404, "Không tìm thấy khuôn.");
            string moldName = Convert.ToString(dt.Rows[0]["Mold"]);
            decimal oldStd = Convert.ToDecimal(dt.Rows[0]["StdCycleSec"]);
            if (newStd == oldStd) throw new ApiException(400, "Chu kỳ chuẩn không đổi.");

            bool hasHist = HasStdHist();
            string batch =
                "BEGIN TRY " +
                "  EXEC sys.sp_set_session_context @key = N'mes_user', @value = @u; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_std_src', @value = 'cyc'; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_std_note', @value = @n; " +
                "  UPDATE dbo.Mold SET StdCycleSec = @s, UpdatedBy = @u, UpdatedAt = SYSDATETIME() WHERE MoldId = @k; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_user', @value = NULL; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_std_src', @value = NULL; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_std_note', @value = NULL; " +
                "END TRY BEGIN CATCH " +
                "  EXEC sys.sp_set_session_context @key = N'mes_user', @value = NULL; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_std_src', @value = NULL; " +
                "  EXEC sys.sp_set_session_context @key = N'mes_std_note', @value = NULL; " +
                "  THROW; " +
                "END CATCH; " +
                (hasHist ? "SELECT TOP (1) EffectiveFrom FROM dbo.MoldStdCycleHist WHERE MoldId = @k ORDER BY EffectiveFrom DESC, Id DESC;" : "SELECT CAST(SYSDATETIME() AS datetime2(0));");

            object effObj = Sql.Scalar(batch, "@u", c.Session.UserName, "@n", note == "" ? (object)DBNull.Value : note, "@s", newStd, "@k", moldId);
            DateTime eff = effObj is DateTime ? (DateTime)effObj : DateTime.Now;

            c.Audit("Đổi chu kỳ chuẩn", moldName + " (#" + moldId + "): " + oldStd.ToString("0.##", CultureInfo.InvariantCulture) + "s → " + newStd.ToString("0.##", CultureInfo.InvariantCulture) + "s" + (note != "" ? " – " + note : ""));
            RecalcOee(DateTime.Today.AddDays(-1), DateTime.Today);   // ca đêm sau 00:00 thuộc ShiftDate hôm qua
            InvalidateCyclesCache();
            return Json.Obj("ok", true, "std", newStd, "effectiveFrom", eff);
        }
    }
}
