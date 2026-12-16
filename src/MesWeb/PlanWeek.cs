using System;
using System.Collections.Generic;
using System.Data;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Tính lũy kế tuần (Thứ 7 → Thứ 6), tự chia KH ca cho mã chỉ có PO tuần, và tổng hợp KH/TT cho trang OEE.</summary>
    internal static class PlanWeek
    {
        sealed class ShiftAgg
        {
            public DateTime ShiftDate;
            public int ShiftId;
            public string ShiftName;
            public long PlanQty;
            public long Produced;
        }

        internal static DateTime WeekStart(DateTime d)
        {
            d = d.Date;
            return d.AddDays(-(((int)d.DayOfWeek + 1) % 7));
        }

        internal static void Register(WebServer w)
        {
            w.Map("GET", "/api/oee/plan", Role.Viewer, OeePlan);
        }

        static int ShiftRank(Dictionary<int, int> shiftOrder, int shiftId)
        {
            int idx;
            return shiftOrder.TryGetValue(shiftId, out idx) ? idx : int.MaxValue;
        }

        internal static Dictionary<DateTime, DataTable> Days(DateTime from, DateTime to, Dictionary<string, long> cumOut = null)
        {
            from = from.Date;
            to = to.Date;
            var result = new Dictionary<DateTime, DataTable>();
            if (to < from) return result;
            if ((to - from).TotalDays > 93)
                throw new ApiException(400, "Khoảng ngày tối đa 93 ngày.");

            DataTable dtShift = Sql.Query("SELECT ShiftId, StartTime FROM dbo.Shift WHERE Active = 1 ORDER BY StartTime");
            var shiftOrder = new Dictionary<int, int>();
            var activeShiftIds = new List<int>(dtShift.Rows.Count);
            foreach (DataRow dr in dtShift.Rows)
            {
                int sid = Convert.ToInt32(dr["ShiftId"]);
                shiftOrder[sid] = activeShiftIds.Count;
                activeShiftIds.Add(sid);
            }

            var cum = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            DateTime ws = WeekStart(from);
            double minPct = SysSettings.Num("poSxMinShiftPct");

            for (DateTime d = ws; d <= to; d = d.AddDays(1))
            {
                DateTime curWs = WeekStart(d);
                if (d == curWs) cum.Clear();

                DataTable dt = Sql.Query("SELECT * FROM dbo.fn_PlanShiftProgress(@d) ORDER BY ItemCode, ShiftId", "@d", d);
                if (!dt.Columns.Contains("PoOnly"))
                {
                    if (d >= from) result[d] = dt;
                    continue;
                }

                if (dt.Columns.Contains("PlanQty"))
                    dt.Columns["PlanQty"].ReadOnly = false;
                dt.Columns.Add("WeekProduced", typeof(long));
                dt.Columns.Add("PoShort", typeof(long)).AllowDBNull = true;
                dt.Columns.Add("PoSmall", typeof(bool));

                var rows = new List<DataRow>(dt.Rows.Count);
                foreach (DataRow r in dt.Rows) rows.Add(r);
                rows.Sort((a, b) =>
                {
                    int sa = ShiftRank(shiftOrder, Convert.ToInt32(a["ShiftId"]));
                    int sb = ShiftRank(shiftOrder, Convert.ToInt32(b["ShiftId"]));
                    int cmp = sa.CompareTo(sb);
                    if (cmp != 0) return cmp;
                    return string.Compare(
                        Convert.ToString(a["ItemCode"]),
                        Convert.ToString(b["ItemCode"]),
                        StringComparison.OrdinalIgnoreCase);
                });

                DateTime weekEnd = curWs.AddDays(6);
                var remainCache = new Dictionary<int, int>();
                bool hasDayCap = dt.Columns.Contains("DayCapacity");

                foreach (DataRow r in rows)
                {
                    int shiftId = Convert.ToInt32(r["ShiftId"]);
                    string itemCode = Convert.ToString(r["ItemCode"]);
                    bool poOnly = !(r["PoOnly"] is DBNull) && Convert.ToBoolean(r["PoOnly"]);
                    bool hasPo = !(r["PoWeek"] is DBNull);
                    long poWeek = hasPo ? Convert.ToInt64(r["PoWeek"]) : 0L;

                    long prevCum;
                    cum.TryGetValue(itemCode, out prevCum);

                    if (poOnly)
                    {
                        int remain;
                        if (!remainCache.TryGetValue(shiftId, out remain))
                        {
                            remain = 0;
                            int curRank = ShiftRank(shiftOrder, shiftId);
                            if (curRank < activeShiftIds.Count && WorkCalendar.IsShiftWorking(d, shiftId))
                            {
                                for (DateTime wd = d; wd <= weekEnd; wd = wd.AddDays(1))
                                {
                                    int startIdx = wd == d ? curRank : 0;
                                    for (int i = startIdx; i < activeShiftIds.Count; i++)
                                    {
                                        if (WorkCalendar.IsShiftWorking(wd, activeShiftIds[i]))
                                            remain++;
                                    }
                                }
                            }
                            remainCache[shiftId] = remain;
                        }

                        int calcQty = remain > 0
                            ? (int)Math.Ceiling(Math.Max(poWeek - prevCum, 0L) / (double)remain)
                            : 0;
                        r["PlanQty"] = calcQty;
                    }

                    long prod = r["Produced"] is DBNull ? 0L : Convert.ToInt64(r["Produced"]);
                    long nextCum = prevCum + prod;
                    cum[itemCode] = nextCum;
                    r["WeekProduced"] = nextCum;
                    r["PoShort"] = hasPo ? (object)Math.Max(poWeek - nextCum, 0L) : DBNull.Value;
                    int dayCap = hasDayCap && !(r["DayCapacity"] is DBNull) ? Convert.ToInt32(r["DayCapacity"]) : 0;
                    r["PoSmall"] = !poOnly && hasPo && minPct > 0 && dayCap > 0 && poWeek < minPct / 100.0 * dayCap / 2.0;
                }

                for (int i = dt.Rows.Count - 1; i >= 0; i--)
                {
                    DataRow r = dt.Rows[i];
                    int pq = r["PlanQty"] is DBNull ? 0 : Convert.ToInt32(r["PlanQty"]);
                    long pr = r["Produced"] is DBNull ? 0L : Convert.ToInt64(r["Produced"]);
                    if (pq == 0 && pr == 0)
                        dt.Rows.RemoveAt(i);
                }

                if (d >= from) result[d] = dt;
            }

            if (cumOut != null) foreach (var kv in cum) cumOut[kv.Key] = kv.Value;   // lũy kế tuần tới hết ngày `to` (Tổng quan)
            return result;
        }

        static object OeePlan(Ctx c)
        {
            DateTime from = c.QDate("from", DateTime.Today.AddDays(-7)).Date;
            DateTime to = c.QDate("to", DateTime.Today).Date;
            Dictionary<DateTime, DataTable> days = Days(from, to);

            // Lấy tóm tắt số lần & tổng chênh lệch đổi KHSX theo từng (ShiftDate, ShiftId)
            var chgMap = new Dictionary<string, long[]>(); // [0]=ChangeCount, [1]=NetDeltaQty
            if (PlanChanges.HasTables())
            {
                try
                {
                    DataTable cdt = Sql.Query(
                        "SELECT ShiftDate, ShiftId, COUNT(*) AS Cnt, SUM(CAST(DeltaQty AS bigint)) AS NetDelta " +
                        "FROM dbo.PlanShiftChange " +
                        "WHERE ChangeType <> 'PO_CHANGE' AND ShiftDate BETWEEN @a AND @b " +
                        "GROUP BY ShiftDate, ShiftId",
                        "@a", from, "@b", to);
                    foreach (DataRow cr in cdt.Rows)
                    {
                        string k = ((DateTime)cr["ShiftDate"]).ToString("yyyy-MM-dd") + "|" + Convert.ToInt32(cr["ShiftId"]);
                        chgMap[k] = new[]
                        {
                            Convert.ToInt64(cr["Cnt"]),
                            cr["NetDelta"] is DBNull ? 0L : Convert.ToInt64(cr["NetDelta"])
                        };
                    }
                }
                catch (Exception ex) { Program.Log("[WARN] PlanWeek: lỗi đọc thống kê đổi kế hoạch – " + ex.Message); }
            }

            var sortedDates = new List<DateTime>(days.Keys);
            sortedDates.Sort();

            var list = new List<object>();
            foreach (DateTime d in sortedDates)
            {
                DataTable dt = days[d];
                var byShift = new Dictionary<int, ShiftAgg>();
                var shiftList = new List<ShiftAgg>();

                foreach (DataRow r in dt.Rows)
                {
                    int sid = Convert.ToInt32(r["ShiftId"]);
                    ShiftAgg agg;
                    if (!byShift.TryGetValue(sid, out agg))
                    {
                        agg = new ShiftAgg
                        {
                            ShiftDate = d,
                            ShiftId = sid,
                            ShiftName = r["ShiftName"] is DBNull ? sid.ToString() : Convert.ToString(r["ShiftName"])
                        };
                        byShift[sid] = agg;
                        shiftList.Add(agg);
                    }
                    int pq = r["PlanQty"] is DBNull ? 0 : Convert.ToInt32(r["PlanQty"]);
                    long pr = r["Produced"] is DBNull ? 0L : Convert.ToInt64(r["Produced"]);
                    agg.PlanQty += pq;
                    if (pq > 0) agg.Produced += pr;
                }

                foreach (ShiftAgg agg in shiftList)
                {
                    if (agg.PlanQty <= 0) continue;
                    string dk = agg.ShiftDate.ToString("yyyy-MM-dd");
                    long[] ci;
                    long chgCnt = 0, chgNet = 0;
                    if (chgMap.TryGetValue(dk + "|" + agg.ShiftId, out ci))
                    {
                        chgCnt = ci[0];
                        chgNet = ci[1];
                    }
                    long origPlan = Math.Max(0L, agg.PlanQty - chgNet);
                    list.Add(Json.Obj(
                        "ShiftDate", dk,
                        "ShiftId", agg.ShiftId,
                        "ShiftName", agg.ShiftName,
                        "PlanQty", agg.PlanQty,
                        "Produced", agg.Produced,
                        "ChangeCount", chgCnt,
                        "NetDeltaQty", chgNet,
                        "OrigPlanQty", origPlan));
                }
            }

            return list;
        }
    }
}
