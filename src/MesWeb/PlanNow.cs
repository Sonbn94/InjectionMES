using System;
using System.Collections.Generic;
using System.Data;

namespace MesWeb
{
    /// <summary>
    /// API KH ca hiện tại theo từng máy cho trang Tổng quan xưởng và cột Tiến độ ca.
    /// </summary>
    internal static class PlanNow
    {
        internal static void Register(WebServer w)
        {
            w.Map("GET", "/api/overview/plan", Role.Viewer, Get);
        }

        static object Get(Ctx c)
        {
            DateTime now = DateTime.Now;
            DateTime shiftDate;
            int shiftId;
            DateTime start = WorkCalendar.ShiftOf(now, out shiftDate, out shiftId);
            DateTime weekStart = PlanWeek.WeekStart(shiftDate);

            string shiftName = "Ca " + shiftId;
            DateTime end = start.AddHours(12);
            DataTable sdt = Sql.Query(
                "SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @sid",
                "@sid", shiftId);
            if (sdt.Rows.Count > 0)
            {
                DataRow sr = sdt.Rows[0];
                if (sr["Name"] != DBNull.Value)
                {
                    string n = Convert.ToString(sr["Name"]).Trim();
                    if (n.Length > 0) shiftName = n;
                }
                if (sr["StartTime"] != DBNull.Value && sr["EndTime"] != DBNull.Value)
                {
                    TimeSpan st = (TimeSpan)sr["StartTime"];
                    TimeSpan et = (TimeSpan)sr["EndTime"];
                    start = shiftDate.Date.Add(st);
                    end = et <= st ? shiftDate.Date.AddDays(1).Add(et) : shiftDate.Date.Add(et);
                }
            }

            double totalSec = (end - start).TotalSeconds;
            double elapsed = totalSec > 0 ? (now - start).TotalSeconds / totalSec : 0.0;
            if (elapsed < 0.0) elapsed = 0.0;
            else if (elapsed > 1.0) elapsed = 1.0;
            elapsed = Math.Round(elapsed, 4);

            const string sql = @"
WITH mc_last AS (
    SELECT MachineId, MoldId, StartTime,
           ROW_NUMBER() OVER (PARTITION BY MachineId ORDER BY StartTime DESC, Id DESC) AS rn
    FROM dbo.MoldChange
),
cur_mold AS (
    SELECT mc.MachineId, mc.MoldId, mc.StartTime AS MoldStart,
           CASE WHEN ISNULL(mo.Cavity, 0) > 0 THEN mo.Cavity ELSE 1 END AS Cavity
    FROM mc_last mc
    JOIN dbo.Mold mo ON mo.MoldId = mc.MoldId
    WHERE mc.rn = 1 AND mc.MoldId IS NOT NULL
),
run_decl AS (
    SELECT cm.MachineId, mir.ItemCode,
           ROW_NUMBER() OVER (PARTITION BY cm.MachineId ORDER BY mir.StartTime DESC, mir.Id DESC) AS rn
    FROM cur_mold cm
    JOIN dbo.MachineItemRun mir ON mir.MachineId = cm.MachineId AND mir.StartTime >= cm.MoldStart
    JOIN dbo.PlanItemMold pim ON pim.MoldId = cm.MoldId AND pim.ItemCode = mir.ItemCode
),
cand_cnt AS (
    SELECT cm.MachineId, COUNT(*) AS Cnt
    FROM cur_mold cm
    JOIN dbo.PlanItemMold pim ON pim.MoldId = cm.MoldId
    GROUP BY cm.MachineId
),
cand_rank AS (
    SELECT cm.MachineId, pim.ItemCode,
           ROW_NUMBER() OVER (
               PARTITION BY cm.MachineId
               ORDER BY
                   CASE WHEN ISNULL(ps_cur.PlanQty, 0) > 0 THEN 1 ELSE 0 END DESC,
                   ISNULL(ps_cur.PlanQty, 0) DESC,
                   CASE WHEN ps_last.ShiftDate IS NOT NULL THEN 1 ELSE 0 END DESC,
                   ISNULL(ps_last.DayCapacity, 0) DESC,
                   ps_last.ShiftDate DESC,
                   pim.ItemCode ASC
           ) AS rn
    FROM cur_mold cm
    JOIN dbo.PlanItemMold pim ON pim.MoldId = cm.MoldId
    LEFT JOIN dbo.PlanShift ps_cur
           ON ps_cur.ItemCode = pim.ItemCode
          AND ps_cur.ShiftDate = @shiftDate
          AND ps_cur.ShiftId = @shiftId
    OUTER APPLY (
        SELECT TOP 1 ps.DayCapacity, ps.ShiftDate
        FROM dbo.PlanShift ps
        WHERE ps.ItemCode = pim.ItemCode AND ISNULL(ps.DayCapacity, 0) > 0
        ORDER BY ps.ShiftDate DESC, ps.ShiftId DESC
    ) ps_last
),
picked AS (
    SELECT cm.MachineId, cm.MoldStart, cm.Cavity,
           COALESCE(rd.ItemCode, cr.ItemCode) AS ItemCode,
           CASE WHEN rd.ItemCode IS NULL AND ISNULL(cc.Cnt, 0) > 1 THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS Estimated
    FROM cur_mold cm
    LEFT JOIN run_decl rd ON rd.MachineId = cm.MachineId AND rd.rn = 1
    LEFT JOIN cand_cnt cc ON cc.MachineId = cm.MachineId
    LEFT JOIN cand_rank cr ON cr.MachineId = cm.MachineId AND cr.rn = 1
    WHERE COALESCE(rd.ItemCode, cr.ItemCode) IS NOT NULL
),
item_info AS (
    SELECT p.MachineId, p.ItemCode, p.MoldStart, p.Cavity, p.Estimated,
           ISNULL(ps_info.DayCapacity, ISNULL(po_info.DayCapacity, 0)) AS DayCap,
           CASE WHEN ps_info.DayCapacity IS NOT NULL THEN ISNULL(ps_info.Model, N'') ELSE ISNULL(po_info.Model, N'') END AS Model,
           CASE WHEN ps_info.DayCapacity IS NOT NULL THEN ISNULL(ps_info.Item, N'') ELSE ISNULL(po_info.Item, N'') END AS Item,
           CASE WHEN ps_info.DayCapacity IS NOT NULL THEN ISNULL(ps_info.Color, N'') ELSE ISNULL(po_info.Color, N'') END AS Color,
           CASE WHEN EXISTS (
               SELECT 1 FROM dbo.PlanShift ps
               WHERE ps.ItemCode = p.ItemCode AND ps.ShiftDate = @shiftDate AND ps.ShiftId = @shiftId AND ps.PlanQty > 0
           ) THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS InPlan   -- chỉ KH đúng ca hiện tại (01/12/2026: chạy ngoài KH ca → báo riêng)
    FROM picked p
    OUTER APPLY (
        SELECT TOP 1 ps.DayCapacity, ps.Model, ps.Item, ps.Color
        FROM dbo.PlanShift ps
        WHERE ps.ItemCode = p.ItemCode AND ISNULL(ps.DayCapacity, 0) > 0
        ORDER BY ps.ShiftDate DESC, ps.ShiftId DESC
    ) ps_info
    OUTER APPLY (
        SELECT TOP 1 po.DayCapacity, po.Model, po.Item, po.Color
        FROM dbo.PlanWeekPo po
        WHERE po.ItemCode = p.ItemCode AND ISNULL(po.DayCapacity, 0) > 0
        ORDER BY po.WeekStart DESC
    ) po_info
)
SELECT ii.MachineId, ii.ItemCode, ii.Model, ii.Item, ii.Color,
       ii.DayCap, ii.Cavity, ii.InPlan, ii.Estimated,
       ISNULL(sh.Shots, 0) AS Shots
FROM item_info ii
OUTER APPLY (
    SELECT SUM(CAST(s.ShotDelta AS bigint)) AS Shots
    FROM dbo.Shot s
    WHERE s.MachineId = ii.MachineId
      AND s.Ts >= @start
      AND s.Ts >= ii.MoldStart
      AND s.Ts < @end
      AND s.ShotDelta > 0
) sh
WHERE ii.DayCap > 0
ORDER BY ii.MachineId";

            DataTable dt = Sql.Query(
                sql,
                "@shiftDate", shiftDate.Date,
                "@shiftId", shiftId,
                "@weekStart", weekStart.Date,
                "@start", start,
                "@end", end);

            // Đã sản xuất / PO tuần (01/12/2026): lũy kế tuần từ PlanWeek, PO từ dbo.PlanWeekPo
            var cum = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var po = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long poSum = 0, prodSum = 0;
            try
            {
                PlanWeek.Days(shiftDate, shiftDate, cum);
                foreach (DataRow pr in Sql.Query("SELECT ItemCode, PoProdQty AS PoQty FROM dbo.PlanWeekPo WHERE WeekStart = @w AND PoProdQty > 0",   /* 15/12/2026: PO = PO Sản xuất */ "@w", weekStart.Date).Rows)
                {
                    string k = Convert.ToString(pr["ItemCode"]); long q = Convert.ToInt64(pr["PoQty"]), cv;
                    cum.TryGetValue(k, out cv);
                    po[k] = q; poSum += q; prodSum += Math.Min(cv, q);
                }
            }
            catch (Exception ex) { Program.Log("Tổng quan: lỗi tính PO tuần – " + ex.Message); }
            // Tiến độ ca / PO tuần toàn xưởng theo KH ca – cùng công thức Grafana (10/12/2026)
            object caProd = null, caPlan = null, caFrac = null, wkProd = null, wkPo = null, wkFrac = null;
            try
            {
                DataTable sd = Sql.Query(
                    "SELECT SUM(CAST(ShiftProduced AS float)) AS CaSl, " +
                    "SUM(CAST(CASE WHEN ShiftPlan > 0 THEN ShiftPlan END AS float)) AS CaKh, " +
                    "SUM(CASE WHEN PoWeek > 0 THEN CAST(CASE WHEN WeekProduced > PoWeek THEN PoWeek ELSE WeekProduced END AS float) END) AS TSl, " +
                    "SUM(CAST(CASE WHEN PoWeek > 0 THEN PoWeek END AS float)) AS TPo, " +
                    "MAX(ShiftFrac) AS Sf, MAX(WeekFrac) AS Wf " +
                    "FROM dbo.PlanNowSnap WHERE UpdatedAt >= DATEADD(minute, -10, SYSDATETIME())");
                if (sd.Rows.Count > 0)
                {
                    DataRow s = sd.Rows[0];
                    caProd = s["CaSl"] is DBNull ? null : (object)Convert.ToDouble(s["CaSl"]);
                    caPlan = s["CaKh"] is DBNull ? null : (object)Convert.ToDouble(s["CaKh"]);
                    wkProd = s["TSl"] is DBNull ? null : (object)Convert.ToDouble(s["TSl"]);
                    wkPo = s["TPo"] is DBNull ? null : (object)Convert.ToDouble(s["TPo"]);
                    caFrac = s["Sf"] is DBNull ? null : (object)Convert.ToDouble(s["Sf"]);
                    wkFrac = s["Wf"] is DBNull ? null : (object)Convert.ToDouble(s["Wf"]);
                }
            }
            catch (Exception ex) { Program.Log("Tổng quan: lỗi đọc PlanNowSnap – " + ex.Message); }
            var machines = new List<Dictionary<string, object>>();
            foreach (DataRow r in dt.Rows)
            {
                int dayCap = Convert.ToInt32(r["DayCap"]);
                int capa = (int)Math.Round(dayCap / 2.0, MidpointRounding.AwayFromZero);
                if (capa <= 0) continue;

                int cavity = Convert.ToInt32(r["Cavity"]);
                long shots = Convert.ToInt64(r["Shots"]);
                long parts = shots * cavity;

                machines.Add(Json.Obj(
                    "MachineId", Convert.ToInt32(r["MachineId"]),
                    "ItemCode", Convert.ToString(r["ItemCode"]),
                    "Model", Convert.ToString(r["Model"]),
                    "Item", Convert.ToString(r["Item"]),
                    "Color", Convert.ToString(r["Color"]),
                    "Capa", capa,
                    "Parts", parts,
                    "InPlan", Convert.ToBoolean(r["InPlan"]),
                    "Estimated", Convert.ToBoolean(r["Estimated"]),
                    "PoWeek", po.ContainsKey(Convert.ToString(r["ItemCode"])) ? (object)po[Convert.ToString(r["ItemCode"])] : null,
                    "WeekProd", cum.ContainsKey(Convert.ToString(r["ItemCode"])) ? cum[Convert.ToString(r["ItemCode"])] : 0L
                ));
            }

            return Json.Obj(
                "shiftDate", shiftDate.ToString("yyyy-MM-dd"),
                "shiftId", shiftId,
                "shiftName", shiftName,
                "start", start,
                "end", end,
                "elapsed", elapsed,
                "poWeek", poSum,
                "weekProd", prodSum,
                "caProd", caProd,
                "caPlan", caPlan,
                "caFrac", caFrac,
                "wkProd", wkProd,
                "wkPo", wkPo,
                "wkFrac", wkFrac,
                "machines", machines
            );
        }
    }
}
