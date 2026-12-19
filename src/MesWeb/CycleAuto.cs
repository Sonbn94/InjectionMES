using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Tự động cập nhật chu kỳ chuẩn (dbo.Mold.StdCycleSec) khi chu kỳ thực tế (trung vị đã lọc ngoại lai)
    /// nhỏ hơn chuẩn hiện hành sau đủ số shot hợp lệ kể từ lần đổi chuẩn gần nhất (19/12/2026).
    /// Ghi lịch sử vào dbo.MoldStdCycleHist (Source = 'auto') qua trigger tr_Mold_StdCycleHist và AuditLog.
    /// Chỉ áp dụng từ thời điểm cập nhật, không tính lại OEE ngày cũ.
    /// </summary>
    internal static class CycleAutoJob
    {
        static Timer _timer;
        static int _busy;

        internal static void Start()
        {
            if (_timer != null) return;
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(165), TimeSpan.FromMinutes(30));
        }

        internal static void StopTimer()
        {
            var t = _timer;
            _timer = null;
            if (t != null) t.Dispose();
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try { RunOnce(); }
            catch (Exception ex) { Program.Log("Tự động áp chu kỳ chuẩn: lỗi – " + ex.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        internal sealed class AutoCandidate
        {
            public int MoldId;
            public string MoldName;
            public decimal OldStd;
            public decimal NewStd;
            public long Shots;
            public double Median;
            public double DropPct;
            public DateTime EvalFrom;
        }

        /// <summary>
        /// Hàm đánh giá thuần (không truy vấn DB) cho 1 khuôn: lọc ngoại lai theo trung vị từng máy rồi gộp toàn khuôn.
        /// Trả về ứng viên cần cập nhật nếu thỏa đủ ngưỡng shot, mức giảm tối thiểu và chốt chặn nhiễu giảm tối đa.
        /// </summary>
        internal static AutoCandidate EvaluateMold(
            int moldId, string moldName, decimal oldStd, DateTime evalFrom,
            Dictionary<int, Dictionary<double, long>> byMachine,
            double loFactor, double hiFactor, int minShots,
            double minDropPct, double maxDropPct, int minMachShots = 10)
        {
            if (oldStd <= 0m || byMachine == null || byMachine.Count == 0) return null;
            if (minShots < 1 || minDropPct >= maxDropPct) return null;

            int effMinMach = Math.Min(Math.Max(1, minMachShots), minShots);
            var moldHist = new Dictionary<double, long>();
            foreach (var mkv in byMachine)
            {
                Dictionary<double, long> kept;
                var st = AnalysisApi.CalcFilteredStats(mkv.Value, loFactor, hiFactor, out kept);
                if (st == null || st.Shots < effMinMach || kept == null) continue;
                foreach (var hk in kept)
                {
                    long prev;
                    moldHist[hk.Key] = (moldHist.TryGetValue(hk.Key, out prev) ? prev : 0) + hk.Value;
                }
            }
            if (moldHist.Count == 0) return null;

            var mSt = AnalysisApi.CalcStatsFromSorted(AnalysisApi.SortBuckets(moldHist));
            if (mSt == null || mSt.Shots < minShots) return null;

            decimal newStd = Math.Round((decimal)mSt.Median, 1, MidpointRounding.AwayFromZero);
            if (newStd <= 0m || newStd > 600m || newStd >= oldStd) return null;

            double dropPct = (double)(oldStd - newStd) / (double)oldStd * 100.0;
            if (dropPct + 1e-9 < minDropPct) return null;
            if (dropPct - 1e-9 > maxDropPct) return null;

            return new AutoCandidate
            {
                MoldId = moldId,
                MoldName = moldName,
                OldStd = oldStd,
                NewStd = newStd,
                Shots = mSt.Shots,
                Median = mSt.Median,
                DropPct = Math.Round(dropPct, 1),
                EvalFrom = evalFrom
            };
        }

        /// <summary>Quét toàn bộ khuôn đủ điều kiện và tự động áp dụng chu kỳ chuẩn mới. Trả số khuôn đã cập nhật.</summary>
        internal static int RunOnce(DateTime? nowOverride = null)
        {
            if (!SysSettings.Bool("cycAutoEnabled")) return 0;
            if (!AnalysisApi.HasStdHist()) return 0;

            double lo = SysSettings.Num("cycOutLo");
            double hi = SysSettings.Num("cycOutHi");
            int minShots = SysSettings.Int("cycAutoMinShots");
            double minDropPct = SysSettings.Num("cycAutoMinDropPct");
            double maxDropPct = SysSettings.Num("cycAutoMaxDropPct");
            int winDays = SysSettings.Int("cycAutoWindowDays");
            if (minDropPct >= maxDropPct) return 0;

            DateTime now = nowOverride ?? DateTime.Now;
            DateTime winStart = now.AddDays(-winDays);

            var dtMold = Sql.Query(
                "SELECT md.MoldId, " +
                "  CASE WHEN NULLIF(md.AssetCode, N'') IS NULL THEN md.Code ELSE md.Code + N' [' + md.AssetCode + N']' END AS MoldName, " +
                "  md.StdCycleSec, " +
                "  CASE WHEN ISNULL(lh.LastEff, CAST('2000-01-01' AS datetime2(0))) > @winStart THEN lh.LastEff ELSE @winStart END AS EvalFrom " +
                "FROM dbo.Mold md " +
                "OUTER APPLY (SELECT MAX(h.EffectiveFrom) AS LastEff FROM dbo.MoldStdCycleHist h WHERE h.MoldId = md.MoldId) lh " +
                "WHERE md.StdCycleSec > 0",
                "@winStart", winStart);
            if (dtMold.Rows.Count == 0) return 0;

            var moldNames = new Dictionary<int, string>();
            var moldStds = new Dictionary<int, decimal>();
            var moldFrom = new Dictionary<int, DateTime>();
            foreach (DataRow mr in dtMold.Rows)
            {
                int id = Convert.ToInt32(mr["MoldId"]);
                moldNames[id] = Convert.ToString(mr["MoldName"]);
                moldStds[id] = Convert.ToDecimal(mr["StdCycleSec"]);
                moldFrom[id] = (DateTime)mr["EvalFrom"];
            }

            var dtHist = Sql.Query(
                "IF OBJECT_ID('tempdb..#mi') IS NOT NULL DROP TABLE #mi; " +
                "SELECT z.MachineId, z.MoldId, " +
                "  CASE WHEN z.StartTime > e.EvalFrom THEN z.StartTime ELSE e.EvalFrom END AS S0, " +
                "  CASE WHEN z.EndTime IS NULL OR z.EndTime > @now THEN @now ELSE z.EndTime END AS S1 " +
                "INTO #mi " +
                "FROM ( " +
                "  SELECT mc.MachineId, mc.MoldId, mc.StartTime, " +
                "    LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime " +
                "  FROM dbo.MoldChange mc " +
                ") z " +
                "JOIN ( " +
                "  SELECT md.MoldId, " +
                "    CASE WHEN ISNULL(lh.LastEff, CAST('2000-01-01' AS datetime2(0))) > @winStart THEN lh.LastEff ELSE @winStart END AS EvalFrom " +
                "  FROM dbo.Mold md " +
                "  OUTER APPLY (SELECT MAX(h.EffectiveFrom) AS LastEff FROM dbo.MoldStdCycleHist h WHERE h.MoldId = md.MoldId) lh " +
                "  WHERE md.StdCycleSec > 0 " +
                ") e ON e.MoldId = z.MoldId " +
                "WHERE z.StartTime < @now AND (z.EndTime IS NULL OR z.EndTime > e.EvalFrom); " +
                "CREATE CLUSTERED INDEX IX_mi ON #mi (MachineId, S0); " +
                "SELECT mi.MoldId, mi.MachineId, CAST(ROUND(s.CycleTimeSec, 1) AS decimal(7,1)) AS C, COUNT(*) AS N " +
                "FROM #mi mi " +
                "JOIN dbo.Shot s ON s.MachineId = mi.MachineId AND s.Ts >= mi.S0 AND s.Ts < mi.S1 " +
                "WHERE s.ShotDelta = 1 AND s.CycleTimeSec > 0 AND s.CycleTimeSec < 3600 " +
                "GROUP BY mi.MoldId, mi.MachineId, CAST(ROUND(s.CycleTimeSec, 1) AS decimal(7,1)) " +
                "OPTION (RECOMPILE);",
                "@winStart", winStart, "@now", now);

            if (dtHist.Rows.Count == 0) return 0;

            var byMold = new Dictionary<int, Dictionary<int, Dictionary<double, long>>>();
            foreach (DataRow r in dtHist.Rows)
            {
                int moldId = Convert.ToInt32(r["MoldId"]);
                if (!moldNames.ContainsKey(moldId)) continue;
                int machId = Convert.ToInt32(r["MachineId"]);
                double cyc = Convert.ToDouble(r["C"]);
                long cnt = Convert.ToInt64(r["N"]);

                Dictionary<int, Dictionary<double, long>> byMach;
                if (!byMold.TryGetValue(moldId, out byMach)) { byMach = new Dictionary<int, Dictionary<double, long>>(); byMold[moldId] = byMach; }
                Dictionary<double, long> hist;
                if (!byMach.TryGetValue(machId, out hist)) { hist = new Dictionary<double, long>(); byMach[machId] = hist; }
                long oldN;
                hist[cyc] = (hist.TryGetValue(cyc, out oldN) ? oldN : 0) + cnt;
            }

            int applied = 0;
            foreach (var kv in byMold)
            {
                int moldId = kv.Key;
                var cand = EvaluateMold(
                    moldId, moldNames[moldId], moldStds[moldId], moldFrom[moldId],
                    kv.Value, lo, hi, minShots, minDropPct, maxDropPct);
                if (cand == null) continue;

                string note = string.Format(CultureInfo.InvariantCulture,
                    "Tự động: trung vị {0:0.#}s < chuẩn {1:0.#}s (−{2:0.#}%, {3:N0} shot từ {4:dd/MM HH:mm})",
                    cand.Median, cand.OldStd, cand.DropPct, cand.Shots, cand.EvalFrom);
                if (note.Length > 200) note = note.Substring(0, 200);

                string batch =
                    "DECLARE @rc int = 0; " +
                    "BEGIN TRY " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_user', @value = N'Hệ thống'; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_std_src', @value = 'auto'; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_std_note', @value = @n; " +
                    "  UPDATE dbo.Mold SET StdCycleSec = @s, UpdatedBy = N'Hệ thống', UpdatedAt = SYSDATETIME() " +
                    "  WHERE MoldId = @k AND StdCycleSec = @old; " +
                    "  SET @rc = @@ROWCOUNT; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_user', @value = NULL; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_std_src', @value = NULL; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_std_note', @value = NULL; " +
                    "END TRY BEGIN CATCH " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_user', @value = NULL; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_std_src', @value = NULL; " +
                    "  EXEC sys.sp_set_session_context @key = N'mes_std_note', @value = NULL; " +
                    "  THROW; " +
                    "END CATCH; " +
                    "SELECT @rc;";

                int rc = Convert.ToInt32(Sql.Scalar(batch, "@n", note, "@s", cand.NewStd, "@k", cand.MoldId, "@old", cand.OldStd));
                if (rc <= 0) continue;

                applied++;
                string detail = cand.MoldName + " (#" + cand.MoldId + "): " +
                    cand.OldStd.ToString("0.##", CultureInfo.InvariantCulture) + "s → " +
                    cand.NewStd.ToString("0.##", CultureInfo.InvariantCulture) + "s – " + note;
                Sql.Audit("Hệ thống", "Server", "Tự động đổi chu kỳ chuẩn", detail);
                Program.Log("Tự động áp chu kỳ chuẩn: " + detail);
            }

            if (applied > 0)
            {
                AnalysisApi.RecalcOee(DateTime.Today.AddDays(-1), DateTime.Today);
                AnalysisApi.InvalidateCyclesCache();
            }
            return applied;
        }
    }
}
