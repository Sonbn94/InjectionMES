using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading;

namespace MesWeb
{
    /// <summary>
    /// Ghi tóm tắt tiến độ KH ca / PO tuần hiện tại vào dbo.PlanNowSnap mỗi 60 giây cho Grafana đọc.
    /// </summary>
    internal static class PlanSnapJob
    {
        sealed class SnapRow
        {
            public string ItemCode;
            public int ShiftPlan;
            public long ShiftProduced;
            public long WeekProduced;
            public int? PoWeek;
        }

        static Timer _timer;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static int _busy;
        static DateTime _lastErrLog = DateTime.MinValue;

        public static void Start()
        {
            _timer = new Timer(_ => Tick(), null, 25000, 60000);
        }

        internal static void TriggerNow()
        {
            ThreadPool.QueueUserWorkItem(_ => Tick());
        }

        static void Tick()
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            try
            {
                if (Sql.QueryOverride != null) return;

                DateTime now = DateTime.Now;
                DateTime shiftDate;
                int shiftId;
                DateTime start = WorkCalendar.ShiftOf(now, out shiftDate, out shiftId);
                DateTime weekStart = PlanWeek.WeekStart(shiftDate);

                // Tính tỷ lệ thời gian ca hiện tại giống hệt PlanNow.Get
                DateTime end = start.AddHours(12);
                DataTable sdt = Sql.Query(
                    "SELECT StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @sid",
                    "@sid", shiftId);
                if (sdt.Rows.Count > 0)
                {
                    DataRow sr = sdt.Rows[0];
                    if (sr["StartTime"] != DBNull.Value && sr["EndTime"] != DBNull.Value)
                    {
                        TimeSpan st = (TimeSpan)sr["StartTime"];
                        TimeSpan et = (TimeSpan)sr["EndTime"];
                        start = shiftDate.Date.Add(st);
                        end = et <= st ? shiftDate.Date.AddDays(1).Add(et) : shiftDate.Date.Add(et);
                    }
                }
                double totalSec = (end - start).TotalSeconds;
                double shiftFrac = totalSec > 0 ? (now - start).TotalSeconds / totalSec : 0.0;
                shiftFrac = Clamp01(Math.Round(shiftFrac, 4));

                double weekFrac = CalcWeekFrac(weekStart, shiftDate.Date, shiftId, shiftFrac);

                var cum = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                var days = PlanWeek.Days(shiftDate.Date, shiftDate.Date, cum);
                var byItem = new Dictionary<string, SnapRow>(StringComparer.OrdinalIgnoreCase);
                var rows = new List<SnapRow>();

                DataTable dt;
                if (days.TryGetValue(shiftDate.Date, out dt))
                {
                    bool hasWeekProd = dt.Columns.Contains("WeekProduced");
                    bool hasPoWeek = dt.Columns.Contains("PoWeek");
                    foreach (DataRow r in dt.Rows)
                    {
                        if (Convert.ToInt32(r["ShiftId"]) != shiftId) continue;
                        string itemCode = r["ItemCode"] is DBNull ? "" : Convert.ToString(r["ItemCode"]).Trim();
                        if (itemCode.Length == 0) continue;

                        int planQty = r["PlanQty"] is DBNull ? 0 : Convert.ToInt32(r["PlanQty"]);
                        long produced = r["Produced"] is DBNull ? 0L : Convert.ToInt64(r["Produced"]);
                        long weekProd = hasWeekProd && !(r["WeekProduced"] is DBNull)
                            ? Convert.ToInt64(r["WeekProduced"])
                            : produced;
                        int? poWeek = hasPoWeek && !(r["PoWeek"] is DBNull)
                            ? (int?)Convert.ToInt32(r["PoWeek"])
                            : null;

                        SnapRow agg;
                        if (!byItem.TryGetValue(itemCode, out agg))
                        {
                            agg = new SnapRow
                            {
                                ItemCode = itemCode,
                                ShiftPlan = planQty,
                                ShiftProduced = produced,
                                WeekProduced = weekProd,
                                PoWeek = poWeek
                            };
                            byItem[itemCode] = agg;
                            rows.Add(agg);
                        }
                        else
                        {
                            agg.ShiftPlan += planQty;
                            agg.ShiftProduced += produced;
                            if (weekProd > agg.WeekProduced) agg.WeekProduced = weekProd;
                            if (poWeek.HasValue && (!agg.PoWeek.HasValue || poWeek.Value > agg.PoWeek.Value))
                                agg.PoWeek = poWeek;
                        }
                    }
                }

                DataTable poDt = Sql.Query(
                    "SELECT ItemCode, PoProdQty AS PoQty FROM dbo.PlanWeekPo WHERE WeekStart = @ws AND PoProdQty > 0",   // 15/12/2026: PO = PO Sản xuất (cột "Sản xuất" KHSX)
                    "@ws", weekStart.Date);
                foreach (DataRow pr in poDt.Rows)
                {
                    string itemCode = pr["ItemCode"] is DBNull ? "" : Convert.ToString(pr["ItemCode"]).Trim();
                    if (itemCode.Length == 0 || pr["PoQty"] is DBNull) continue;
                    int poQty = Convert.ToInt32(pr["PoQty"]);
                    if (poQty <= 0) continue;

                    SnapRow agg;
                    if (byItem.TryGetValue(itemCode, out agg))
                    {
                        if (!agg.PoWeek.HasValue) agg.PoWeek = poQty;
                    }
                    else
                    {
                        long weekProd;
                        cum.TryGetValue(itemCode, out weekProd);
                        agg = new SnapRow
                        {
                            ItemCode = itemCode,
                            ShiftPlan = 0,
                            ShiftProduced = 0,
                            WeekProduced = weekProd,
                            PoWeek = poQty
                        };
                        byItem[itemCode] = agg;
                        rows.Add(agg);
                    }
                }

                SaveSnapshot(shiftDate.Date, shiftId, weekStart.Date, shiftFrac, weekFrac, rows);
            }
            catch (Exception ex)
            {
                if (DateTime.Now - _lastErrLog > TimeSpan.FromHours(1))
                {
                    _lastErrLog = DateTime.Now;
                    Program.Log("Tiến độ KH (Grafana): lỗi – " + ex.Message);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        static double CalcWeekFrac(DateTime weekStart, DateTime shiftDate, int shiftId, double shiftFrac)
        {
            DataTable dtShift = Sql.Query("SELECT ShiftId FROM dbo.Shift WHERE Active = 1 ORDER BY StartTime");
            var activeShiftIds = new List<int>(dtShift.Rows.Count);
            int curRank = -1;
            foreach (DataRow dr in dtShift.Rows)
            {
                int sid = Convert.ToInt32(dr["ShiftId"]);
                if (sid == shiftId) curRank = activeShiftIds.Count;
                activeShiftIds.Add(sid);
            }

            int totalWorking = 0;
            double passed = 0.0;
            for (int dayOff = 0; dayOff < 7; dayOff++)
            {
                DateTime d = weekStart.AddDays(dayOff);
                for (int i = 0; i < activeShiftIds.Count; i++)
                {
                    int sid = activeShiftIds[i];
                    if (!WorkCalendar.IsShiftWorking(d, sid)) continue;

                    totalWorking++;
                    if (d < shiftDate || (d == shiftDate && curRank >= 0 && i < curRank))
                        passed += 1.0;
                    else if (d == shiftDate && sid == shiftId)
                        passed += shiftFrac;
                }
            }

            double frac = totalWorking > 0 ? passed / totalWorking : 0.0;
            return Clamp01(Math.Round(frac, 4));
        }

        static double Clamp01(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
        }

        static void SaveSnapshot(DateTime shiftDate, int shiftId, DateTime weekStart, double shiftFrac, double weekFrac, List<SnapRow> rows)
        {
            using (var conn = new SqlConnection(Sql.ConnectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var del = new SqlCommand("DELETE FROM dbo.PlanNowSnap;", conn, tx) { CommandTimeout = 60 })
                    {
                        del.ExecuteNonQuery();
                    }

                    if (rows.Count > 0)
                    {
                        const string sqlIns = @"
INSERT INTO dbo.PlanNowSnap
    (ItemCode, ShiftDate, ShiftId, ShiftPlan, ShiftProduced, WeekStart, WeekProduced, PoWeek, ShiftFrac, WeekFrac, UpdatedAt)
VALUES
    (@ItemCode, @ShiftDate, @ShiftId, @ShiftPlan, @ShiftProduced, @WeekStart, @WeekProduced, @PoWeek, @ShiftFrac, @WeekFrac, SYSDATETIME());";

                        using (var ins = new SqlCommand(sqlIns, conn, tx) { CommandTimeout = 60 })
                        {
                            var pItem = ins.Parameters.Add("@ItemCode", SqlDbType.NVarChar, 60);
                            var pShiftDate = ins.Parameters.Add("@ShiftDate", SqlDbType.Date);
                            var pShiftId = ins.Parameters.Add("@ShiftId", SqlDbType.Int);
                            var pShiftPlan = ins.Parameters.Add("@ShiftPlan", SqlDbType.Int);
                            var pShiftProd = ins.Parameters.Add("@ShiftProduced", SqlDbType.BigInt);
                            var pWeekStart = ins.Parameters.Add("@WeekStart", SqlDbType.Date);
                            var pWeekProd = ins.Parameters.Add("@WeekProduced", SqlDbType.BigInt);
                            var pPoWeek = ins.Parameters.Add("@PoWeek", SqlDbType.Int);
                            var pShiftFrac = ins.Parameters.Add("@ShiftFrac", SqlDbType.Decimal);
                            pShiftFrac.Precision = 6; pShiftFrac.Scale = 4;
                            var pWeekFrac = ins.Parameters.Add("@WeekFrac", SqlDbType.Decimal);
                            pWeekFrac.Precision = 6; pWeekFrac.Scale = 4;

                            pShiftDate.Value = shiftDate;
                            pShiftId.Value = shiftId;
                            pWeekStart.Value = weekStart;
                            pShiftFrac.Value = Convert.ToDecimal(shiftFrac);
                            pWeekFrac.Value = Convert.ToDecimal(weekFrac);

                            foreach (var row in rows)
                            {
                                pItem.Value = row.ItemCode;
                                pShiftPlan.Value = row.ShiftPlan;
                                pShiftProd.Value = row.ShiftProduced;
                                pWeekProd.Value = row.WeekProduced;
                                pPoWeek.Value = row.PoWeek.HasValue ? (object)row.PoWeek.Value : DBNull.Value;
                                ins.ExecuteNonQuery();
                            }
                        }
                    }

                    tx.Commit();
                }
            }
        }
    }
}
