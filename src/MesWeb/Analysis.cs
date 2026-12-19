using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Nhập lỗi đúc nhanh + Phân tích sản xuất (24/11/2026, KE_HOACH_MO_RONG.md nhóm 7 – A1, A2, A3).
    /// - Sản phẩm lỗi: nhập nhiều loại lỗi một lần theo máy + khuôn + ca, kiểu Lỗi / Phế khởi động, ảnh lỗi (có dấu ngày giờ).
    /// - Phân tích: Pareto lỗi đúc + PPM, Pareto dừng máy theo lý do, hiệu suất theo khuôn (mất do chạy chậm), thời gian thay khuôn (SMED).
    /// Bảng: Database\33_LoiDucPhanTich.sql (DefectType, Reject.MoldId / Kind / PhotoFile). Chưa cài script thì nhập lỗi kiểu cũ vẫn chạy.
    /// </summary>
    internal static class AnalysisApi
    {
        static readonly CultureInfo Vi = new CultureInfo("vi-VN");
        const string MoldName = "CASE WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'') END";

        static bool? _installed; static DateTime _checked;
        /// <summary>Điều kiện "dòng phế khởi động / chỉnh máy": theo danh mục Loại phế (SQL 42) hoặc Kind = 1 như trước.</summary>
        /// Mã lấy từ danh mục (nhớ 60 giây) rồi ghép số nguyên vào câu lệnh – không dùng truy vấn con (SQL không cho SUM / GROUP BY trên truy vấn con).
        static string StartupSql
        {
            get
            {
                if (!Api.SysCatalogInstalled()) return "r.Kind = 1";
                if (_stSql == null || (DateTime.Now - _stAt).TotalSeconds > 60)
                {
                    try
                    {
                        var ids = Sql.Query("SELECT Kind FROM dbo.RejectKind WHERE IsStartup = 1").Rows.Cast<DataRow>().Select(x => Convert.ToInt32(x[0]).ToString(CultureInfo.InvariantCulture)).ToList();
                        _stSql = ids.Count == 0 ? "1 = 0" : "r.Kind IN (" + string.Join(", ", ids) + ")"; _stAt = DateTime.Now;
                    }
                    catch { if (_stSql == null) return "r.Kind = 1"; }
                }
                return _stSql;
            }
        }
        static string _stSql; static DateTime _stAt;

        /// <summary>Đã cài 33_LoiDucPhanTich.sql (Reject có cột Kind)?</summary>
        internal static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _checked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Sql.Scalar("SELECT COL_LENGTH(N'dbo.Reject', N'Kind')") is short; } catch { _installed = false; }
            _checked = DateTime.Now; return _installed.Value;
        }

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/rejects", Role.Viewer, RejectList);
            w.Map("POST", "/api/rejects", Role.Supervisor, AddRejects);
            w.Map("GET", "/api/rejects/photo/{id}", Role.Viewer, RejectPhoto);
            w.Map("GET", "/api/analysis/defects", Role.Viewer, Defects);
            w.Map("GET", "/api/analysis/stops", Role.Viewer, Stops);
            w.Map("GET", "/api/analysis/molds", Role.Viewer, Molds);
            w.Map("GET", "/api/analysis/cycles", Role.Viewer, Cycles);
            w.Map("GET", "/api/analysis/cycles/series", Role.Viewer, CyclesSeries);
            w.Map("GET", "/api/analysis/cycles/hist", Role.Viewer, CyclesHist);
            w.Map("POST", "/api/analysis/cycles/apply", Role.Admin, CyclesApply);
            w.Map("GET", "/api/analysis/changeovers", Role.Viewer, Changeovers);
            w.Map("POST", "/api/analysis/changeovers/{id}/explain", Role.Supervisor, ExplainChangeover);
        }

        /// <summary>Khoảng ngày [from, to] (cả 2 ngày) từ ?from=yyyy-MM-dd&amp;to=; mặc định 7 ngày gần nhất, tối đa 366 ngày.</summary>
        static void Days(Ctx c, out DateTime from, out DateTime to)
        {
            to = c.QDate("to", DateTime.Today).Date;
            from = c.QDate("from", to.AddDays(-6)).Date;
            if (to < from) throw new ApiException(400, "'Đến ngày' phải từ 'Từ ngày' trở đi.");
            if ((to - from).TotalDays > 366) throw new ApiException(400, "Chọn tối đa 1 năm.");
        }

        // ================================================================== sản phẩm lỗi
        static object RejectList(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            int? m = c.QInt("machine");
            if (!Installed())
                return Sql.Query(
                    "SELECT TOP (2000) r.Id, r.ShiftDate, s.Name AS Shift, m.Code AS Machine, NULL AS Mold, 0 AS Kind, r.Qty, r.DefectType, r.Note, r.EnteredBy, r.EnteredAt, 0 AS HasPhoto " +
                    "FROM dbo.Reject r JOIN dbo.Machine m ON m.MachineId = r.MachineId JOIN dbo.Shift s ON s.ShiftId = r.ShiftId " +
                    "WHERE r.ShiftDate BETWEEN @f AND @t AND (@m IS NULL OR r.MachineId = @m) ORDER BY r.ShiftDate DESC, r.EnteredAt DESC",
                    "@f", from, "@t", to, "@m", (object)m);
            return Sql.Query(
                "SELECT TOP (2000) r.Id, r.ShiftDate, s.Name AS Shift, m.Code AS Machine, " + MoldName + " AS Mold, CASE WHEN " + StartupSql + " THEN 1 ELSE 0 END AS Kind, " +
                (Api.SysCatalogInstalled() ? "(SELECT rk.Name FROM dbo.RejectKind rk WHERE rk.Kind = r.Kind)" : "NULL") + " AS KindName, r.Qty, r.DefectType, r.Note, r.EnteredBy, r.EnteredAt, " +
                "CASE WHEN r.PhotoFile IS NULL THEN 0 ELSE 1 END AS HasPhoto " +
                "FROM dbo.Reject r JOIN dbo.Machine m ON m.MachineId = r.MachineId JOIN dbo.Shift s ON s.ShiftId = r.ShiftId LEFT JOIN dbo.Mold md ON md.MoldId = r.MoldId " +
                "WHERE r.ShiftDate BETWEEN @f AND @t AND (@m IS NULL OR r.MachineId = @m) AND (@k IS NULL OR r.MoldId = @k) ORDER BY r.ShiftDate DESC, r.EnteredAt DESC",
                "@f", from, "@t", to, "@m", (object)m, "@k", (object)c.QInt("mold"));
        }

        /// <summary>
        /// POST /api/rejects { machineId, shiftId, shiftDate, moldId, kind: 0|1, items: [{ type, qty }], note, photo }
        /// (kiểu cũ { qty, defectType } vẫn nhận). Mọi dòng ghi trong 1 giao dịch; tổng lỗi của ca không vượt số sản phẩm máy làm ra.
        /// </summary>
        static object AddRejects(Ctx c)
        {
            DateTime d;
            if (!DateTime.TryParse(c.Need("shiftDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) throw new ApiException(400, "Ngày không hợp lệ.");
            d = d.Date;
            int machine, shift;
            if (!int.TryParse(c.Need("machineId"), out machine) || !int.TryParse(c.Need("shiftId"), out shift)) throw new ApiException(400, "Chưa chọn máy / ca.");
            var items = new List<KeyValuePair<string, int>>();
            object raw;
            if (c.Body.TryGetValue("items", out raw) && raw is List<object>)
            {
                foreach (var o in (List<object>)raw)
                {
                    var x = o as Dictionary<string, object>; if (x == null) continue;
                    object t, q; x.TryGetValue("type", out t); x.TryGetValue("qty", out q);
                    int n; if (q == null || !int.TryParse(Convert.ToString(q, CultureInfo.InvariantCulture), out n) || n <= 0) continue;
                    string type = (Convert.ToString(t) ?? "").Trim();
                    if (type.Length > 50) type = type.Substring(0, 50);
                    items.Add(new KeyValuePair<string, int>(type, n));
                }
            }
            else
            {
                int n; if (int.TryParse(c.S("qty", ""), out n) && n > 0) items.Add(new KeyValuePair<string, int>((c.S("defectType", "") ?? "").Trim(), n));
            }
            if (items.Count == 0) throw new ApiException(400, "Nhập số lượng lỗi.");
            if (items.Count > 50) throw new ApiException(400, "Tối đa 50 loại lỗi mỗi lần lưu.");
            long total = items.Sum(x => (long)x.Value);
            if (total > 1000000) throw new ApiException(400, "Số lượng lỗi quá lớn.");
            CheckReject(SqlTx.None, machine, shift, d, total);
            string note = (c.S("note", "") ?? "").Trim(); if (note.Length > 200) note = note.Substring(0, 200);
            string lockKey = "reject:" + machine + ":" + shift + ":" + d.ToString("yyyyMMdd");

            if (!Installed())
            {
                Sql.Tx(tx =>
                {
                    tx.AppLock(lockKey, 10000, "Đang có người khác nhập lỗi cho máy/ca này – thử lại sau vài giây.");
                    CheckReject(tx, machine, shift, d, total);
                    foreach (var it in items)
                        tx.Exec("INSERT dbo.Reject (MachineId, ShiftDate, ShiftId, Qty, DefectType, Note, EnteredBy) VALUES (@m, @d, @s, @q, @t, @n, @u)",
                                "@m", machine, "@d", d, "@s", shift, "@q", it.Value, "@t", it.Key, "@n", note, "@u", c.Session.UserName);
                });
                c.Audit("Nhập lỗi", "máy " + machine + " " + d.ToString("dd/MM/yyyy") + " ca " + shift + ": " + string.Join(", ", items.Select(x => x.Value + " " + x.Key)));
                return Json.Obj("rows", items.Count);
            }

            int kind; if (!int.TryParse(c.S("kind", "0"), out kind) || kind < 0 || kind > 255) kind = 0;
            bool startupKind = kind == 1;
            if (Api.SysCatalogInstalled())   // loại phế theo danh mục (SQL 42)
            {
                var kr = Sql.Query("SELECT IsStartup FROM dbo.RejectKind WHERE Kind = @k", "@k", kind);
                if (kr.Rows.Count == 0) throw new ApiException(400, "Loại phế không có trong danh mục.");
                startupKind = Convert.ToBoolean(kr.Rows[0][0]);
            }
            int? mold = null; int mm;
            if (int.TryParse(c.S("moldId", ""), out mm) && mm > 0)
            {
                if (Sql.Scalar("SELECT 1 FROM dbo.Mold WHERE MoldId = @k", "@k", mm) == null) throw new ApiException(400, "Khuôn không tồn tại.");
                mold = mm;
            }
            else mold = MountedMold(machine, shift, d);

            string photo = null;
            if (!string.IsNullOrEmpty(c.S("photo")))
            {
                var now = DateTime.Now;
                string mcode = Convert.ToString(Sql.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machine));
                string mname = mold.HasValue ? Convert.ToString(Sql.Scalar("SELECT " + MoldName + " FROM dbo.Mold md WHERE md.MoldId = @k", "@k", mold.Value)) : "";
                string stamp = now.ToString("dd/MM/yyyy HH:mm:ss") + " · " + (c.Session.FullName ?? c.Session.UserName) + " · Máy " + mcode +
                               (mname != "" ? " · Khuôn " + mname : "") + " · " + (startupKind ? "Phế khởi động" : "Lỗi: " + string.Join(", ", items.Select(x => x.Key)));
                photo = PhotoStore.Save(PhotoStore.LoiDuc, c.S("photo"), "L" + machine, stamp, now);
            }

            try
            {
                Sql.Tx(tx =>
                {
                    tx.AppLock(lockKey, 10000, "Đang có người khác nhập lỗi cho máy/ca này – thử lại sau vài giây.");
                    CheckReject(tx, machine, shift, d, total);
                    foreach (var it in items)
                        tx.Exec("INSERT dbo.Reject (MachineId, ShiftDate, ShiftId, Qty, DefectType, Note, EnteredBy, MoldId, Kind, PhotoFile) VALUES (@m, @d, @s, @q, @t, @n, @u, @k, @kind, @p)",
                                "@m", machine, "@d", d, "@s", shift, "@q", it.Value, "@t", it.Key, "@n", note, "@u", c.Session.UserName,
                                "@k", (object)mold ?? DBNull.Value, "@kind", kind, "@p", (object)photo ?? DBNull.Value);
                });
            }
            catch
            {
                if (photo != null) PhotoStore.Delete(photo);
                throw;
            }
            c.Audit(kind == 1 ? "Nhập phế khởi động" : "Nhập lỗi",
                    "máy " + machine + (mold.HasValue ? " khuôn " + mold : "") + " " + d.ToString("dd/MM/yyyy") + " ca " + shift + ": " + string.Join(", ", items.Select(x => x.Value + " " + x.Key)));
            RecalcOee(d, d);
            return Json.Obj("rows", items.Count, "moldId", (object)mold);
        }

        // ================================================================== tính lại OEE / ShotHour – hàng đợi nền (03/12/2026, D3.6)
        // Trước đây chạy ngay trên luồng HTTP (≤ 93 ngày, timeout 60 s, nuốt lỗi, không điều phối với ShotHourApi.Tick).
        // Nay: yêu cầu chỉ xếp vào hàng đợi (gộp khoảng ngày chồng nhau), 1 luồng nền chạy lần lượt, SQL bọc sp_getapplock 'CalcOee'
        // (dùng chung với ShotHourApi.Tick); lỗi thì ghi nhật ký + thử lại 1 lần.
        class RecalcRange { public DateTime From, To; }
        static readonly object _rqLock = new object();
        static readonly List<RecalcRange> _rqOee = new List<RecalcRange>(), _rqHour = new List<RecalcRange>();
        static readonly System.Threading.AutoResetEvent _rqEvt = new System.Threading.AutoResetEvent(false);
        static System.Threading.Thread _rqThread;
        static volatile bool _rqStop;
        internal const string CalcLock = "CalcOee";

        static void RqAdd(List<RecalcRange> list, DateTime from, DateTime to)
        {
            list.Add(new RecalcRange { From = from, To = to });
            list.Sort((a, b) => a.From.CompareTo(b.From));
            for (int i = 0; i + 1 < list.Count;)
            {
                if (list[i + 1].From <= list[i].To.AddDays(1)) { if (list[i + 1].To > list[i].To) list[i].To = list[i + 1].To; list.RemoveAt(i + 1); }
                else i++;
            }
        }

        static void RqStart()
        {
            if (_rqThread != null || _rqStop) return;
            _rqThread = new System.Threading.Thread(RecalcLoop) { IsBackground = true, Name = "RecalcOee" };
            _rqThread.Start();
        }

        /// <summary>Dừng luồng tính lại khi tắt dịch vụ (Program.OnStop).</summary>
        internal static void StopRecalc() { _rqStop = true; try { _rqEvt.Set(); } catch { } }

        /// <summary>Xếp yêu cầu tính lại OEE ca + Shot theo giờ cho các ngày [from, to] (trả về ngay, tính ở luồng nền). Lỗi chỉ ghi nhật ký.</summary>
        internal static void RecalcOee(DateTime from, DateTime to)
        {
            from = from.Date; to = to.Date; if (to > DateTime.Today) to = DateTime.Today;
            if (from < DateTime.Today.AddDays(-93)) from = DateTime.Today.AddDays(-93);
            if (to < from) return;
            lock (_rqLock) { RqAdd(_rqOee, from, to); RqStart(); }
            _rqEvt.Set();
        }

        /// <summary>Chỉ tính lại Shot theo giờ (khoảng giờ cũ chưa có dữ liệu mà người dùng mở xem) – nền, gộp khoảng trùng.</summary>
        internal static void RecalcShotHourRange(DateTime from, DateTime to)
        {
            if (from < DateTime.Today.AddDays(-60)) from = DateTime.Today.AddDays(-60);
            if (to > DateTime.Now.AddHours(1)) to = DateTime.Now.AddHours(1);
            if (to <= from) return;
            lock (_rqLock) { RqAdd(_rqHour, from, to); RqStart(); }
            _rqEvt.Set();
        }

        /// <summary>Thêm / xóa 1 lần lắp-tháo khuôn lúc t trên máy: tính lại từ ngày t tới lần lắp-tháo kế tiếp (hoặc hôm nay).</summary>
        internal static void RecalcAfterMoldChange(int machine, DateTime t)
        {
            try
            {
                object nx = Sql.Scalar("SELECT TOP (1) StartTime FROM dbo.MoldChange WHERE MachineId = @m AND StartTime > @t ORDER BY StartTime", "@m", machine, "@t", t);
                RecalcOee(t.Date.AddDays(-1), nx is DateTime ? ((DateTime)nx).Date.AddDays(1) : DateTime.Today);
            }
            catch (Exception ex) { Program.Log("Tính lại OEE sau đổi khuôn: không xếp được – " + ex.Message); }
        }

        /// <summary>Đổi Cavity / StdCycleSec của khuôn: tính lại mọi ngày (≤ 93) khuôn đã lắp.</summary>
        internal static void RecalcAfterMoldSpec(int moldId)
        {
            try
            {
                object a = Sql.Scalar("SELECT MIN(StartTime) FROM dbo.vw_MoldInterval WHERE MoldId = @k AND ISNULL(EndTime, '99991231') >= DATEADD(day, -93, SYSDATETIME())", "@k", moldId);
                if (a is DateTime) RecalcOee(((DateTime)a).Date.AddDays(-1), DateTime.Today);
            }
            catch (Exception ex) { Program.Log("Tính lại OEE sau đổi thông số khuôn: không xếp được – " + ex.Message); }
        }

        static void RecalcLoop()
        {
            while (!_rqStop)
            {
                _rqEvt.WaitOne();
                while (!_rqStop)
                {
                    RecalcRange o = null, hr = null;
                    lock (_rqLock)
                    {
                        if (_rqOee.Count > 0) { o = _rqOee[0]; _rqOee.RemoveAt(0); }
                        else if (_rqHour.Count > 0) { hr = _rqHour[0]; _rqHour.RemoveAt(0); }
                    }
                    if (o == null && hr == null) break;
                    for (int attempt = 1; attempt <= 2; attempt++)
                    {
                        try
                        {
                            if (o != null) RecalcRun(o.From, o.To); else RecalcHourRun(hr.From, hr.To);
                            break;
                        }
                        catch (Exception ex)
                        {
                            DateTime f = o != null ? o.From : hr.From, t2 = o != null ? o.To : hr.To;
                            Program.Log("Tính lại " + (o != null ? "OEE" : "Shot theo giờ") + " " + f.ToString("dd/MM") + "–" + t2.ToString("dd/MM") + " lỗi (lần " + attempt + "): " + ex.Message);
                            if (attempt == 1) System.Threading.Thread.Sleep(5000);
                        }
                    }
                }
            }
        }

        static void RecalcRun(DateTime from, DateTime to)
        {
            Sql.ExecLocked(CalcLock, 120000, 600, "EXEC dbo.usp_CalcOee @FromDate = @f, @ToDate = @t", "@f", from, "@t", to);
            if (ShotHourApi.Installed())
            {
                DateTime minH = DateTime.Today.AddDays(-60), hf = from < minH ? minH : from, ht = to.AddDays(2), maxH = DateTime.Now.AddHours(1);
                if (ht > maxH) ht = maxH;
                if (ht > hf) RecalcHourRun(hf, ht);
            }
        }

        static void RecalcHourRun(DateTime hf, DateTime ht)
        {
            if (!ShotHourApi.Installed()) return;
            Sql.ExecLocked(CalcLock, 120000, 600, "EXEC dbo.usp_CalcShotHour @From = @f, @To = @t", "@f", hf, "@t", ht);
        }
        /// <summary>Khuôn lắp trên máy trong ca: lúc kết thúc ca (hoặc bây giờ nếu ca chưa hết).</summary>
        static int? MountedMold(int machine, int shift, DateTime date)
        {
            var s = Sql.Query("SELECT StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @s", "@s", shift);
            DateTime t = DateTime.Now;
            if (s.Rows.Count == 1)
            {
                TimeSpan st = (TimeSpan)s.Rows[0][0], en = (TimeSpan)s.Rows[0][1];
                DateTime b = (en <= st ? date.AddDays(1) : date) + en;
                if (b < t) t = b.AddSeconds(-1);
            }
            var v = Sql.Scalar("SELECT TOP (1) MoldId FROM dbo.MoldChange WHERE MachineId = @m AND StartTime <= @t ORDER BY StartTime DESC, Id DESC", "@m", machine, "@t", t);
            return v == null || v is DBNull ? (int?)null : Convert.ToInt32(v);
        }

        /// <summary>Số lỗi nhập (cộng các lần đã nhập) không được vượt số sản phẩm máy làm ra trong ca đó; ca chưa bắt đầu thì chưa nhập được.</summary>
        internal static void CheckReject(int machine, int shift, DateTime date, long qty)
        {
            CheckReject(SqlTx.None, machine, shift, date, qty);
        }

        internal static void CheckReject(SqlTx tx, int machine, int shift, DateTime date, long qty)
        {
            var s = tx.Query("SELECT Name, StartTime, EndTime, Active FROM dbo.Shift WHERE ShiftId = @s", "@s", shift);
            if (s.Rows.Count == 0) throw new ApiException(400, "Ca không tồn tại.");
            if (tx.Scalar("SELECT 1 FROM dbo.Machine WHERE MachineId = @m", "@m", machine) == null) throw new ApiException(400, "Máy không tồn tại.");
            TimeSpan st = (TimeSpan)s.Rows[0][1], en = (TimeSpan)s.Rows[0][2];
            DateTime a = date + st, b = (en <= st ? date.AddDays(1) : date) + en;
            if (a > DateTime.Now) throw new ApiException(400, Convert.ToString(s.Rows[0][0]) + " ngày " + date.ToString("dd/MM/yyyy") + " chưa bắt đầu – chưa nhập lỗi được.");
            long parts = Convert.ToInt64(tx.Scalar(
                "SELECT ISNULL(SUM(CAST(s.ShotDelta AS bigint) * ISNULL(md.Cavity, 1)), 0) FROM dbo.Shot s " +
                "OUTER APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc WHERE mc.MachineId = s.MachineId AND mc.StartTime <= s.Ts ORDER BY mc.StartTime DESC, mc.Id DESC) cm " +
                "LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId WHERE s.MachineId = @m AND s.Ts >= @a AND s.Ts < @b", "@m", machine, "@a", a, "@b", b));
            long done = Convert.ToInt64(tx.Scalar("SELECT ISNULL(SUM(CAST(Qty AS bigint)), 0) FROM dbo.Reject WHERE MachineId = @m AND ShiftDate = @d AND ShiftId = @s",
                                                  "@m", machine, "@d", date, "@s", shift));
            if (done + qty > parts)
                throw new ApiException(400, "Tổng số lỗi (" + (done + qty).ToString("N0", Vi) + (done > 0 ? ", gồm " + done.ToString("N0", Vi) + " đã nhập trước" : "") +
                                            ") vượt số sản phẩm máy làm ra trong ca (" + parts.ToString("N0", Vi) + "). Kiểm tra lại máy, ngày, ca.");
        }

        static object RejectPhoto(Ctx c)
        {
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");
            if (!Installed()) throw new ApiException(404, "Không có ảnh.");
            var f = Sql.Scalar("SELECT PhotoFile FROM dbo.Reject WHERE Id = @id", "@id", id) as string;
            if (string.IsNullOrEmpty(f)) throw new ApiException(404, "Không có ảnh.");
            return PhotoStore.Send(f);
        }

        // ================================================================== A1: Pareto lỗi đúc + PPM
        /// <summary>GET /api/analysis/defects?from&amp;to&amp;machine&amp;mold – sản phẩm tính theo shot × cavity của khuôn lắp lúc đó (giờ máy trong các ngày đã chọn).</summary>
        static object Defects(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            int? m = c.QInt("machine"), k = c.QInt("mold");
            bool inst = Installed();
            string rf = "r.ShiftDate BETWEEN @f AND @t AND (@m IS NULL OR r.MachineId = @m)" + (inst ? " AND (@k IS NULL OR r.MoldId = @k)" : "");
            var args = new object[] { "@f", from, "@t", to, "@m", (object)m, "@k", (object)k, "@a", from, "@b", to.AddDays(1) };
            var byType = Sql.Query(
                "SELECT ISNULL(NULLIF(r.DefectType, N''), N'(Không ghi loại)') AS Name, " + (inst ? "CASE WHEN " + StartupSql + " THEN 1 ELSE 0 END" : "0") + " AS Kind, SUM(CAST(r.Qty AS bigint)) AS Qty " +
                "FROM dbo.Reject r WHERE " + rf + " GROUP BY ISNULL(NULLIF(r.DefectType, N''), N'(Không ghi loại)'), " + (inst ? "CASE WHEN " + StartupSql + " THEN 1 ELSE 0 END" : "0") + " ORDER BY Qty DESC", args);
            // sản phẩm theo khuôn / máy từ shot (khuôn lắp lúc bắn)
            const string partsCte =
                "WITH p AS (SELECT s.MachineId, i.MoldId, SUM(CAST(s.ShotDelta AS bigint)) AS Shots, SUM(CAST(s.ShotDelta AS bigint) * ISNULL(md.Cavity, 1)) AS Parts " +
                "  FROM dbo.Shot s JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime) " +
                "  LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                "  WHERE s.Ts >= @a AND s.Ts < @b AND (@m IS NULL OR s.MachineId = @m) AND (@k IS NULL OR i.MoldId = @k) GROUP BY s.MachineId, i.MoldId) ";
            DataTable byMold = null;
            if (inst)
                byMold = Sql.Query(partsCte +
                    ", r AS (SELECT r.MoldId, SUM(CASE WHEN " + StartupSql + " THEN 0 ELSE CAST(r.Qty AS bigint) END) AS Defects, SUM(CASE WHEN " + StartupSql + " THEN CAST(r.Qty AS bigint) ELSE 0 END) AS Startup " +
                    "  FROM dbo.Reject r WHERE " + rf + " GROUP BY r.MoldId), " +
                    "pm AS (SELECT MoldId, SUM(Shots) AS Shots, SUM(Parts) AS Parts FROM p WHERE MoldId IS NOT NULL GROUP BY MoldId) " +
                    "SELECT TOP (300) x.MoldId, ISNULL(" + MoldName + ", N'(Chưa ghi khuôn)') AS Mold, ISNULL(pm.Shots, 0) AS Shots, ISNULL(pm.Parts, 0) AS Parts, " +
                    "ISNULL(r.Defects, 0) AS Defects, ISNULL(r.Startup, 0) AS Startup " +
                    "FROM (SELECT MoldId FROM pm UNION SELECT MoldId FROM r) x LEFT JOIN pm ON pm.MoldId = x.MoldId LEFT JOIN r ON (r.MoldId = x.MoldId OR (r.MoldId IS NULL AND x.MoldId IS NULL)) " +
                    "LEFT JOIN dbo.Mold md ON md.MoldId = x.MoldId ORDER BY ISNULL(r.Defects, 0) + ISNULL(r.Startup, 0) DESC, ISNULL(pm.Parts, 0) DESC", args);
            var byMachine = Sql.Query(partsCte +
                ", r AS (SELECT r.MachineId, SUM(" + (inst ? "CASE WHEN " + StartupSql + " THEN 0 ELSE CAST(r.Qty AS bigint) END" : "CAST(r.Qty AS bigint)") + ") AS Defects, " +
                "  SUM(" + (inst ? "CASE WHEN " + StartupSql + " THEN CAST(r.Qty AS bigint) ELSE 0 END" : "0") + ") AS Startup FROM dbo.Reject r WHERE " + rf + " GROUP BY r.MachineId), " +
                "pm AS (SELECT MachineId, SUM(Shots) AS Shots, SUM(Parts) AS Parts FROM p GROUP BY MachineId) " +
                "SELECT m.Code AS Machine, ISNULL(pm.Shots, 0) AS Shots, ISNULL(pm.Parts, 0) AS Parts, ISNULL(r.Defects, 0) AS Defects, ISNULL(r.Startup, 0) AS Startup " +
                "FROM dbo.Machine m LEFT JOIN pm ON pm.MachineId = m.MachineId LEFT JOIN r ON r.MachineId = m.MachineId " +
                "WHERE (pm.MachineId IS NOT NULL OR r.MachineId IS NOT NULL) ORDER BY ISNULL(r.Defects, 0) + ISNULL(r.Startup, 0) DESC, m.SortOrder, m.Code", args);
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "installed", inst,
                            "byType", byType, "byMold", (object)byMold ?? new object[0], "byMachine", byMachine);
        }

        // ================================================================== A3: Pareto dừng máy
        /// <summary>GET /api/analysis/stops?from&amp;to&amp;machine – lần dừng đã gộp (như trang Lý do dừng) bắt đầu trong các ngày đã chọn.</summary>
        static object Stops(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            int minM, run; Api.DtCfg(out minM, out run);
            string cr = Api.CrewShiftFnInstalled() ? Api.CrewParam(c) : null;
            string crewJoin = cr != null ? "OUTER APPLY dbo.fn_ShiftOfTime(a.StartTime) sh OUTER APPLY dbo.fn_CrewOfShift(sh.ShiftDate, sh.ShiftId) cw " : "";
            string crewWhere = cr != null ? " AND cw.CrewCode = @cr" : "";
            var t = Sql.Query(Api.DtGroupSql +
                ", z AS (SELECT a.MachineId, a.StopSec, a.ErrSec, CASE WHEN a.StopSec < @sec THEN N'Dừng ngắn (dưới ' + CAST(@min AS nvarchar(5)) + N' phút)' " +
                "  WHEN a.Reasons = 0 THEN N'Chưa có lý do' WHEN a.Reasons > 1 THEN N'Nhiều lý do' ELSE r.Name END AS Reason, " +
                "  CASE WHEN a.StopSec < @sec THEN 'SHORT' WHEN a.Reasons = 0 THEN 'NONE' WHEN a.Reasons > 1 THEN 'MULTI' ELSE a.ReasonCode END AS Code, " +
                "  CASE WHEN a.Reasons = 1 AND r.IsPlanned = 1 THEN 1 ELSE 0 END AS Planned " +
                "  FROM a LEFT JOIN dbo.StopReason r ON r.Code = a.ReasonCode " + crewJoin + "WHERE a.StartTime >= @f AND a.StartTime < @t" + crewWhere + ") " +
                "SELECT z.Code, z.Reason, z.Planned, m.Code AS Machine, COUNT(*) AS Stops, CAST(SUM(z.StopSec) / 60.0 AS decimal(12,1)) AS Minutes, " +
                "CAST(SUM(z.ErrSec) / 60.0 AS decimal(12,1)) AS ErrMinutes FROM z JOIN dbo.Machine m ON m.MachineId = z.MachineId " +
                "GROUP BY z.Code, z.Reason, z.Planned, m.Code ORDER BY Minutes DESC",
                "@f", from, "@t", to.AddDays(1), "@m", (object)c.QInt("machine"), "@run", run, "@sec", minM * 60, "@min", minM, "@incOff", Api.DtIncludeOffline() ? 1 : 0, "@cr", (object)cr);
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "minMinutes", minM, "rows", t);
        }

        // ================================================================== A3: hiệu suất theo khuôn
        /// <summary>
        /// GET /api/analysis/molds?from&amp;to&amp;machine – theo khuôn: shot, sản phẩm, chu kỳ chuẩn / thực tế, giờ mất do chạy chậm, P, lỗi, Q, PPM.
        /// Chu kỳ thực tế chỉ tính shot liền mạch (ShotDelta = 1, chu kỳ ≤ 3 × chuẩn) – khoảng dài hơn là dừng máy, đã tính ở Dừng máy.
        /// </summary>
        static object Molds(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            bool inst = Installed();
            return Sql.Query(
                "WITH s AS (SELECT s.MachineId, i.MoldId, s.ShotDelta, s.CycleTimeSec, ISNULL(h.StdCycleSec, md.StdCycleSec) AS StdCycleSec, md.Cavity, " +
                "  CASE WHEN s.ShotDelta = 1 AND s.CycleTimeSec > 0 AND s.CycleTimeSec <= 3 * ISNULL(h.StdCycleSec, md.StdCycleSec) THEN 1 ELSE 0 END AS Norm " +
                "  FROM dbo.Shot s JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime) " +
                "  JOIN dbo.Mold md ON md.MoldId = i.MoldId " +
                "  LEFT JOIN dbo.vw_MoldStdCycle h ON h.MoldId = i.MoldId AND s.Ts >= h.ValidFrom AND s.Ts < h.ValidTo " +
                "  WHERE s.Ts >= @a AND s.Ts < @b AND (@m IS NULL OR s.MachineId = @m)), " +
                "g AS (SELECT MoldId, CAST(ISNULL(SUM(CASE WHEN Norm = 1 THEN CAST(StdCycleSec AS float) END) / NULLIF(SUM(Norm), 0), MAX(StdCycleSec)) AS decimal(9,2)) AS StdCycle, MAX(Cavity) AS Cavity, SUM(CAST(ShotDelta AS bigint)) AS Shots, " +
                "  SUM(CAST(ShotDelta AS bigint) * Cavity) AS Parts, SUM(Norm) AS NormShots, " +
                "  SUM(CASE WHEN Norm = 1 THEN CAST(CycleTimeSec AS float) END) AS CycleSum, " +
                "  SUM(CASE WHEN Norm = 1 THEN CAST(StdCycleSec AS float) END) AS StdSum, " +
                "  SUM(CASE WHEN Norm = 1 AND CycleTimeSec > StdCycleSec THEN CAST(CycleTimeSec - StdCycleSec AS float) ELSE 0 END) AS SlowSec, " +
                "  COUNT(DISTINCT MachineId) AS Machines FROM s GROUP BY MoldId), " +
                (inst ? "r AS (SELECT r.MoldId, SUM(CAST(r.Qty AS bigint)) AS Rejects FROM dbo.Reject r WHERE r.MoldId IS NOT NULL AND " +
                        "  r.ShiftDate BETWEEN @f AND @t AND (@m IS NULL OR r.MachineId = @m) GROUP BY r.MoldId) "
                      : "r AS (SELECT CAST(NULL AS int) AS MoldId, CAST(0 AS bigint) AS Rejects WHERE 1 = 0) ") +
                "SELECT TOP (500) g.MoldId, " + MoldName + " AS Mold, md.ProductName, " +
                "  STUFF((SELECT DISTINCT N', ' + mm.Code FROM s JOIN dbo.Machine mm ON mm.MachineId = s.MachineId WHERE s.MoldId = g.MoldId FOR XML PATH(''), TYPE).value('.', 'nvarchar(400)'), 1, 2, N'') AS Machines, " +
                "  g.Cavity, g.StdCycle, CAST(g.CycleSum / NULLIF(g.NormShots, 0) AS decimal(9,2)) AS AvgCycle, g.Shots, g.Parts, " +
                "  CAST(g.CycleSum / 3600.0 AS decimal(12,2)) AS RunHours, CAST(g.SlowSec / 3600.0 AS decimal(12,2)) AS SlowHours, " +
                "  CAST(CASE WHEN g.CycleSum > 0 THEN g.StdSum / g.CycleSum END AS decimal(12,4)) AS P, " +
                "  ISNULL(r.Rejects, 0) AS Rejects, " +
                "  CAST(CASE WHEN g.Parts > 0 THEN 1.0 - CAST(CASE WHEN ISNULL(r.Rejects, 0) > g.Parts THEN g.Parts ELSE ISNULL(r.Rejects, 0) END AS float) / g.Parts END AS decimal(6,4)) AS Q, " +
                "  CAST(CASE WHEN g.Parts > 0 THEN ISNULL(r.Rejects, 0) * 1000000.0 / g.Parts END AS decimal(12,0)) AS Ppm " +
                "FROM g JOIN dbo.Mold md ON md.MoldId = g.MoldId LEFT JOIN r ON r.MoldId = g.MoldId ORDER BY g.SlowSec DESC",
                "@a", from, "@b", to.AddDays(1), "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
        }

        // ================================================================== A2: thời gian thay khuôn (SMED – GĐ 1+2, 07/12/2026)
        internal class ShotPt { public DateTime Ts; public double Cycle; public int Delta; }
        internal class EvPt { public DateTime Start, End; public int Status; public string Reason; }
        internal class ShiftDef { public int Id; public string Name; public TimeSpan Start, End; }
        internal class SmedCfg
        {
            public int WinBefore, WinAfter, StableShots, StableHoldMin, LateLogMin, MaxPureStopMin;
            public double CycleFactor, BadFactor;
            public int T1Max, T2Max, T1Stop, T1Adj, T2Stop, T2Adj, T3Stop, T3Adj;
            public static SmedCfg Load()
            {
                return new SmedCfg
                {
                    WinBefore = Math.Max(30, SysSettings.Int("smedWindowBeforeMin")),
                    WinAfter = Math.Max(15, SysSettings.Int("smedWindowAfterMin")),
                    StableShots = Math.Max(3, SysSettings.Int("smedStableShots")),
                    CycleFactor = Math.Max(1.05, SysSettings.Num("smedCycleFactor")),
                    StableHoldMin = Math.Max(0, SysSettings.Int("smedStableHoldMin")),
                    LateLogMin = Math.Max(5, SysSettings.Int("smedLateLogMin")),
                    MaxPureStopMin = Math.Max(60, SysSettings.Int("smedMaxPureStopMin")),
                    T1Max = SysSettings.Int("smedTier1MaxTon"),
                    T2Max = SysSettings.Int("smedTier2MaxTon"),
                    T1Stop = SysSettings.Int("smedT1StopMin"),
                    T1Adj = SysSettings.Int("smedT1AdjMin"),
                    T2Stop = SysSettings.Int("smedT2StopMin"),
                    T2Adj = SysSettings.Int("smedT2AdjMin"),
                    T3Stop = SysSettings.Int("smedT3StopMin"),
                    T3Adj = SysSettings.Int("smedT3AdjMin"),
                    BadFactor = Math.Max(1.0, SysSettings.Num("smedBadFactor"))
                };
            }
        }

        static object ExplainChangeover(Ctx c)
        {
            if (!Api.SmedInstalled()) throw new ApiException(400, "Chưa cài đặt 83_SmedKiemSoat.sql.");
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã thay khuôn không hợp lệ.");
            string reason = (c.S("overReason", "") ?? "").Trim();
            string note = (c.S("overNote", "") ?? "").Trim();
            if (reason == "") throw new ApiException(400, "Chọn nguyên nhân vượt chuẩn SMED.");
            if (reason.Length > 100) reason = reason.Substring(0, 100);
            if (note.Length > 300) note = note.Substring(0, 300);
            int n = Sql.Exec(
                "UPDATE dbo.MoldChange SET OverReason = @r, OverNote = @n, OverBy = @u, OverAt = SYSDATETIME() WHERE Id = @id AND MoldId IS NOT NULL",
                "@r", reason, "@n", note == "" ? (object)DBNull.Value : note, "@u", c.Session.UserName, "@id", id);
            if (n == 0) throw new ApiException(404, "Không tìm thấy lần lắp khuôn này.");
            c.Audit("Giải trình SMED", "Lần lắp khuôn #" + id + ": " + reason + (note != "" ? " – " + note : ""));
            return Json.Obj("ok", true, "id", id, "overReason", reason, "overNote", note, "overBy", c.Session.UserName, "overAt", DateTime.Now);
        }

        static double? Median(List<double> xs)
        {
            if (xs == null || xs.Count == 0) return null;
            xs.Sort();
            int n = xs.Count;
            double m = (n % 2 == 1) ? xs[n / 2] : (xs[n / 2 - 1] + xs[n / 2]) / 2.0;
            return Math.Round(m, 1);
        }

        static double? Avg(List<double> xs)
        {
            return xs == null || xs.Count == 0 ? (double?)null : Math.Round(xs.Average(), 1);
        }

        static void ResolveShift(List<ShiftDef> shifts, DateTime t, out int shiftId, out DateTime shiftDate, out string shiftName)
        {
            shiftId = 0; shiftDate = t.Date; shiftName = "";
            TimeSpan tod = t.TimeOfDay;
            foreach (var s in shifts)
            {
                if (s.End > s.Start)
                {
                    if (tod >= s.Start && tod < s.End) { shiftId = s.Id; shiftDate = t.Date; shiftName = s.Name; return; }
                }
                else
                {
                    if (tod >= s.Start) { shiftId = s.Id; shiftDate = t.Date; shiftName = s.Name; return; }
                    if (tod < s.End) { shiftId = s.Id; shiftDate = t.Date.AddDays(-1); shiftName = s.Name; return; }
                }
            }
        }

        static Dictionary<string, object> AggGroup(string key, string label, List<Dictionary<string, object>> rows)
        {
            var stops = new List<double>(); var adjs = new List<double>(); var tots = new List<double>();
            int onT = 0, eval = 0, red = 0; long sShots = 0;
            foreach (var r in rows)
            {
                bool valid = Convert.ToString(r["Quality"]) != "WAIT_MIXED";
                if (valid && r["StopMin"] != null) stops.Add(Convert.ToDouble(r["StopMin"]));
                if (r["AdjustMin"] != null) adjs.Add(Convert.ToDouble(r["AdjustMin"]));
                if (valid && r["TotalMin"] != null)
                {
                    tots.Add(Convert.ToDouble(r["TotalMin"]));
                    eval++;
                    if (r["OnTarget"] is bool && (bool)r["OnTarget"]) onT++;
                    if (r["Level"] != null && Convert.ToInt32(r["Level"]) == 2) red++;
                }
                if (r["StartupShots"] != null) sShots += Convert.ToInt64(r["StartupShots"]);
            }
            return new Dictionary<string, object>
            {
                { "Key", key }, { "Label", label }, { "Count", rows.Count }, { "EvalCount", eval },
                { "AvgStop", Avg(stops) }, { "AvgAdj", Avg(adjs) }, { "AvgTotal", Avg(tots) }, { "MedTotal", Median(tots) },
                { "OnTargetPct", eval > 0 ? (object)Math.Round(onT * 100.0 / eval, 1) : null },
                { "RedCount", red }, { "StartupShots", sShots }
            };
        }

        /// <summary>
        /// GET /api/analysis/changeovers?from&amp;to&amp;machine – phân tích SMED nâng cao (GĐ 1+2):
        /// - Bỏ N+1 query (gộp Shot, StatusEvent, Reject, Shift).
        /// - Cắt đoạn dừng ngoài khuôn (KHONGKH/BAOTRI...) khỏi StopMin, gắn cờ Dính chờ KH / Ghi trễ.
        /// - Siết StableShot (số shot ổn định + giữ ổn định không dừng > 3 phút).
        /// - Áp định mức theo cỡ máy (ClampTon), đối chiếu Phế khởi động, trả thêm summary (Median, % Đạt, xu hướng, KTV/Ca/Cỡ máy/Pareto vượt chuẩn).
        /// </summary>
        static object Changeovers(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            bool sm = Api.SmedInstalled(), inst = Installed();
            var cfg = SmedCfg.Load();
            string extraCols = sm
                ? ", m.ClampTon, mc.ChangeType, ISNULL(mc.Technician, mc.CreatedBy) AS Technician, ISNULL(NULLIF(tu.FullName, N''), ISNULL(mc.Technician, mc.CreatedBy)) AS TechName, " +
                  "mc.BackdateReason, mc.OverReason, mc.OverNote, mc.OverBy, mc.OverAt, mc.AutoReasonApplied "
                : ", CAST(NULL AS int) AS ClampTon, 'PLANNED' AS ChangeType, mc.CreatedBy AS Technician, mc.CreatedBy AS TechName, " +
                  "CAST(NULL AS nvarchar(200)) AS BackdateReason, CAST(NULL AS nvarchar(100)) AS OverReason, CAST(NULL AS nvarchar(300)) AS OverNote, CAST(NULL AS nvarchar(50)) AS OverBy, CAST(NULL AS datetime2(0)) AS OverAt, CAST(0 AS bit) AS AutoReasonApplied ";
            var mounts = Sql.Query(
                "SELECT TOP (400) mc.Id, mc.MachineId, m.Code AS Machine, mc.MoldId, " + MoldName + " AS Mold, md.Cavity, md.StdCycleSec, mc.StartTime, mc.CreatedBy, " +
                "  pv.MoldId AS PrevMoldId, pv.Mold AS PrevMold, pv.StartTime AS PrevStart, un.StartTime AS UnmountTime, nx.StartTime AS NextStart" + extraCols +
                "FROM dbo.MoldChange mc JOIN dbo.Machine m ON m.MachineId = mc.MachineId JOIN dbo.Mold md ON md.MoldId = mc.MoldId " +
                (sm ? "LEFT JOIN dbo.AppUser tu ON tu.UserName = ISNULL(mc.Technician, mc.CreatedBy) " : "") +
                "OUTER APPLY (SELECT TOP (1) p.MoldId, p.StartTime, CASE WHEN x.Model IS NULL AND x.Item IS NULL THEN x.Code ELSE ISNULL(x.Model, N'') + N' / ' + ISNULL(x.Item, N'') + ISNULL(N' #' + x.MoldNo, N'') END AS Mold " +
                "  FROM dbo.MoldChange p JOIN dbo.Mold x ON x.MoldId = p.MoldId WHERE p.MachineId = mc.MachineId AND p.MoldId IS NOT NULL " +
                "  AND (p.StartTime < mc.StartTime OR (p.StartTime = mc.StartTime AND p.Id < mc.Id)) ORDER BY p.StartTime DESC, p.Id DESC) pv " +
                "OUTER APPLY (SELECT TOP (1) u.StartTime FROM dbo.MoldChange u WHERE u.MachineId = mc.MachineId AND u.MoldId IS NULL " +
                "  AND u.StartTime <= mc.StartTime AND u.StartTime >= ISNULL(pv.StartTime, '19000101') ORDER BY u.StartTime DESC, u.Id DESC) un " +
                "OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.MoldChange n WHERE n.MachineId = mc.MachineId " +
                "  AND (n.StartTime > mc.StartTime OR (n.StartTime = mc.StartTime AND n.Id > mc.Id)) ORDER BY n.StartTime, n.Id) nx " +
                "WHERE mc.MoldId IS NOT NULL AND mc.StartTime >= @a AND mc.StartTime < @b AND (@m IS NULL OR mc.MachineId = @m) ORDER BY mc.StartTime DESC",
                "@a", from, "@b", to.AddDays(1), "@m", (object)c.QInt("machine"));

            var list = new List<Dictionary<string, object>>();
            if (mounts.Rows.Count == 0)
                return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "smedInstalled", sm, "rows", list,
                                "summary", Json.Obj("total", 0, "evalCount", 0, "onTargetPct", null, "redCount", 0, "redUnexplained", 0,
                                    "lateLogCount", 0, "waitMixedCount", 0, "avgStop", null, "avgAdj", null, "avgTotal", null,
                                    "medStop", null, "medAdj", null, "medTotal", null, "totalStartupShots", 0, "totalStartupParts", 0,
                                    "totalReportedStartupRejects", 0, "byTech", new object[0], "byShift", new object[0], "byTier", new object[0],
                                    "byOverReason", new object[0], "trend", new object[0]));

            // Gộp truy vấn Shot, StatusEvent, Shift, Reject (chỉ 4 query cố định thay vì N+1)
            var mIds = new HashSet<int>();
            DateTime minLo = DateTime.MaxValue, maxHi = DateTime.MinValue;
            var rowBounds = new Tuple<DateTime, DateTime>[mounts.Rows.Count];
            for (int idx = 0; idx < mounts.Rows.Count; idx++)
            {
                DataRow r = mounts.Rows[idx];
                int mid = Convert.ToInt32(r["MachineId"]);
                mIds.Add(mid);
                DateTime start = (DateTime)r["StartTime"];
                DateTime lo = start.AddHours(-8), hi = start.AddHours(8);
                if (!(r["PrevStart"] is DBNull) && (DateTime)r["PrevStart"] > lo) lo = (DateTime)r["PrevStart"];
                if (!(r["NextStart"] is DBNull) && (DateTime)r["NextStart"] < hi) hi = (DateTime)r["NextStart"];
                rowBounds[idx] = Tuple.Create(lo, hi);
                if (lo < minLo) minLo = lo;
                if (hi > maxHi) maxHi = hi;
            }
            string mCsv = string.Join(",", mIds);

            // 1. Shots gộp theo MachineId
            var shotsByM = new Dictionary<int, List<ShotPt>>();
            var tShots = Sql.Query(
                "SELECT MachineId, Ts, CycleTimeSec, ShotDelta FROM dbo.Shot " +
                "WHERE MachineId IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@ms, ',')) AND Ts >= @lo AND Ts < @hi ORDER BY MachineId, Ts",
                "@ms", mCsv, "@lo", minLo, "@hi", maxHi);
            foreach (DataRow s in tShots.Rows)
            {
                int mid = Convert.ToInt32(s[0]);
                List<ShotPt> bucket;
                if (!shotsByM.TryGetValue(mid, out bucket)) { bucket = new List<ShotPt>(); shotsByM[mid] = bucket; }
                bucket.Add(new ShotPt { Ts = (DateTime)s[1], Cycle = s[2] is DBNull ? 0 : Convert.ToDouble(s[2]), Delta = s[3] is DBNull ? 1 : Convert.ToInt32(s[3]) });
            }

            // 2. StatusEvent gộp theo MachineId (lấy dư 12h trước minLo để lấy đủ đoạn dừng vắt qua mốc)
            var evsByM = new Dictionary<int, List<EvPt>>();
            var tEvs = Sql.Query(
                "SELECT MachineId, StartTime, Status, ReasonCode FROM dbo.StatusEvent " +
                "WHERE MachineId IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@ms, ',')) AND StartTime >= @lo AND StartTime < @hi ORDER BY MachineId, StartTime, Id",
                "@ms", mCsv, "@lo", minLo.AddHours(-12), "@hi", maxHi);
            foreach (DataRow e in tEvs.Rows)
            {
                int mid = Convert.ToInt32(e[0]);
                List<EvPt> bucket;
                if (!evsByM.TryGetValue(mid, out bucket)) { bucket = new List<EvPt>(); evsByM[mid] = bucket; }
                bucket.Add(new EvPt { Start = (DateTime)e[1], End = DateTime.Now, Status = Convert.ToInt32(e[2]), Reason = e[3] is DBNull ? null : Convert.ToString(e[3]) });
            }
            foreach (var kv in evsByM)
            {
                var b = kv.Value;
                for (int i = 0; i + 1 < b.Count; i++) b[i].End = b[i + 1].Start;
            }

            // 3. Ca làm việc
            var shifts = new List<ShiftDef>();
            var tSh = Sql.Query("SELECT ShiftId, Name, StartTime, EndTime FROM dbo.Shift WHERE Active = 1 ORDER BY ShiftId");
            foreach (DataRow sr in tSh.Rows)
                shifts.Add(new ShiftDef { Id = Convert.ToInt32(sr[0]), Name = Convert.ToString(sr[1]), Start = (TimeSpan)sr[2], End = (TimeSpan)sr[3] });

            // 4. Phế khởi động (IsStartup = 1) gộp theo MachineId + MoldId + ShiftDate + ShiftId
            var startupRej = new Dictionary<string, long>();
            if (inst)
            {
                var tRej = Sql.Query(
                    "SELECT r.MachineId, ISNULL(r.MoldId, 0) AS MoldId, r.ShiftDate, r.ShiftId, SUM(CAST(r.Qty AS bigint)) AS Qty " +
                    "FROM dbo.Reject r WHERE r.ShiftDate BETWEEN @f AND @t AND " + StartupSql +
                    " AND r.MachineId IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@ms, ',')) GROUP BY r.MachineId, ISNULL(r.MoldId, 0), r.ShiftDate, r.ShiftId",
                    "@f", from.AddDays(-1), "@t", to.AddDays(1), "@ms", mCsv);
                foreach (DataRow rr in tRej.Rows)
                {
                    string rk = Convert.ToInt32(rr[0]) + ":" + Convert.ToInt32(rr[1]) + ":" + ((DateTime)rr[2]).ToString("yyyyMMdd") + ":" + Convert.ToInt32(rr[3]);
                    startupRej[rk] = Convert.ToInt64(rr[4]);
                }
            }

            // Tính từng dòng SMED
            var validStops = new List<double>(); var validAdjs = new List<double>(); var validTots = new List<double>();
            int evalCount = 0, onTargetCount = 0, redCount = 0, redUnexplained = 0, lateLogCount = 0, waitMixedCount = 0;
            long totalStartupShots = 0, totalStartupParts = 0, totalRepRej = 0;
            var grpTech = new Dictionary<string, Tuple<string, List<Dictionary<string, object>>>>();
            var grpShift = new Dictionary<string, Tuple<string, List<Dictionary<string, object>>>>();
            var grpTier = new Dictionary<string, Tuple<string, List<Dictionary<string, object>>>>();
            var grpTrend = new Dictionary<string, List<Dictionary<string, object>>>();
            var overCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int idx = 0; idx < mounts.Rows.Count; idx++)
            {
                DataRow r = mounts.Rows[idx];
                int mid = Convert.ToInt32(r["MachineId"]);
                int moldId = Convert.ToInt32(r["MoldId"]);
                DateTime start = (DateTime)r["StartTime"];
                DateTime unmount = r["UnmountTime"] is DBNull ? start : (DateTime)r["UnmountTime"];
                double std = r["StdCycleSec"] is DBNull ? 0 : Convert.ToDouble(r["StdCycleSec"]);
                int cav = r["Cavity"] is DBNull ? 1 : Convert.ToInt32(r["Cavity"]);
                int? ton = r["ClampTon"] is DBNull ? (int?)null : Convert.ToInt32(r["ClampTon"]);
                DateTime lo = rowBounds[idx].Item1, hi = rowBounds[idx].Item2;

                // Cắt dãy shot của máy trong [lo, hi) bằng tìm kiếm nhị phân
                var subShots = SliceShots(shotsByM.ContainsKey(mid) ? shotsByM[mid] : null, lo, hi);
                var evs = evsByM.ContainsKey(mid) ? evsByM[mid] : null;
                var o = Smed(subShots, evs, unmount < start ? unmount : start, start, std, cfg);

                // Định mức theo cỡ máy
                int tier = !ton.HasValue ? 2 : (ton.Value <= cfg.T1Max ? 1 : (ton.Value <= cfg.T2Max ? 2 : 3));
                string tierLabel = tier == 1 ? "Nhỏ (≤" + cfg.T1Max + "T)" : (tier == 2 ? "Trung (" + (cfg.T1Max + 1) + "–" + cfg.T2Max + "T)" : "Lớn (>" + cfg.T2Max + "T)");
                int tStop = tier == 1 ? cfg.T1Stop : (tier == 2 ? cfg.T2Stop : cfg.T3Stop);
                int tAdj = tier == 1 ? cfg.T1Adj : (tier == 2 ? cfg.T2Adj : cfg.T3Adj);
                int tTot = tStop + tAdj;
                double badTot = Math.Round(tTot * cfg.BadFactor, 1);

                double? stopM = o["StopMin"] == null ? (double?)null : Convert.ToDouble(o["StopMin"]);
                double? adjM = o["AdjustMin"] == null ? (double?)null : Convert.ToDouble(o["AdjustMin"]);
                double? totM = o["TotalMin"] == null ? (double?)null : Convert.ToDouble(o["TotalMin"]);
                string qual = Convert.ToString(o["Quality"]);
                bool isValidStop = qual != "WAIT_MIXED";

                int level = 0;
                bool? onTarget = null;
                if (totM.HasValue && isValidStop)
                {
                    onTarget = totM.Value <= tTot;
                    if (totM.Value > badTot || (stopM.HasValue && stopM.Value > tStop * 1.5) || (adjM.HasValue && adjM.Value > tAdj * 1.5)) level = 2;
                    else if (totM.Value > tTot) level = 1;
                }
                else if (adjM.HasValue && adjM.Value > tAdj * 1.5) level = 2;

                int shId; DateTime shDate; string shName;
                ResolveShift(shifts, o["FirstShot"] is DateTime ? (DateTime)o["FirstShot"] : start, out shId, out shDate, out shName);
                long? sParts = o["StartupShots"] == null ? (long?)null : Convert.ToInt64(o["StartupShots"]) * cav;
                long repRej = 0;
                if (inst && shId > 0)
                {
                    string rk1 = mid + ":" + moldId + ":" + shDate.ToString("yyyyMMdd") + ":" + shId;
                    string rk0 = mid + ":0:" + shDate.ToString("yyyyMMdd") + ":" + shId;
                    long q1, q0;
                    if (startupRej.TryGetValue(rk1, out q1)) repRej += q1;
                    if (startupRej.TryGetValue(rk0, out q0)) repRej += q0;
                }

                string techKey = Convert.ToString(r["Technician"]) ?? "";
                string techName = Convert.ToString(r["TechName"]) ?? techKey;
                string overReason = r["OverReason"] is DBNull ? null : Convert.ToString(r["OverReason"]);
                string overNote = r["OverNote"] is DBNull ? null : Convert.ToString(r["OverNote"]);

                o["Id"] = r["Id"]; o["Machine"] = r["Machine"]; o["MoldId"] = moldId; o["Mold"] = r["Mold"]; o["PrevMold"] = r["PrevMold"];
                o["MountTime"] = start; o["UnmountTime"] = r["UnmountTime"]; o["CreatedBy"] = r["CreatedBy"]; o["StdCycle"] = std;
                o["ClampTon"] = ton; o["Tier"] = tier; o["TierLabel"] = tierLabel;
                o["TargetStopMin"] = tStop; o["TargetAdjMin"] = tAdj; o["TargetTotalMin"] = tTot; o["BadTotalMin"] = badTot;
                o["Level"] = level; o["OnTarget"] = onTarget;
                o["ChangeType"] = Convert.ToString(r["ChangeType"]);
                o["Technician"] = techKey; o["TechnicianName"] = techName;
                o["ShiftName"] = shName; o["ShiftDate"] = shDate.ToString("yyyy-MM-dd");
                o["BackdateReason"] = r["BackdateReason"] is DBNull ? null : Convert.ToString(r["BackdateReason"]);
                o["OverReason"] = overReason; o["OverNote"] = overNote;
                o["OverBy"] = r["OverBy"] is DBNull ? null : Convert.ToString(r["OverBy"]);
                o["OverAt"] = r["OverAt"] is DBNull ? null : r["OverAt"];
                o["AutoReasonApplied"] = !(r["AutoReasonApplied"] is DBNull) && Convert.ToBoolean(r["AutoReasonApplied"]);
                o["StartupParts"] = sParts;
                o["ReportedStartupRejects"] = inst ? (object)repRej : null;
                o["RejectGap"] = (inst && sParts.HasValue && sParts.Value >= 10 && repRej == 0);
                list.Add(o);

                // Cộng dồn summary
                if (qual == "LATE_LOG") lateLogCount++;
                if (qual == "WAIT_MIXED") waitMixedCount++;
                if (isValidStop && stopM.HasValue) validStops.Add(stopM.Value);
                if (adjM.HasValue) validAdjs.Add(adjM.Value);
                if (isValidStop && totM.HasValue)
                {
                    validTots.Add(totM.Value);
                    evalCount++;
                    if (onTarget == true) onTargetCount++;
                }
                if (level == 2)
                {
                    redCount++;
                    if (string.IsNullOrEmpty(overReason)) redUnexplained++;
                }
                if (!string.IsNullOrEmpty(overReason))
                    overCounts[overReason] = (overCounts.ContainsKey(overReason) ? overCounts[overReason] : 0) + 1;
                if (o["StartupShots"] != null) totalStartupShots += Convert.ToInt64(o["StartupShots"]);
                if (sParts.HasValue) totalStartupParts += sParts.Value;
                totalRepRej += repRej;

                // Nhóm theo KTV, Ca, Cỡ máy, Ngày xu hướng
                if (!grpTech.ContainsKey(techKey)) grpTech[techKey] = Tuple.Create(techName, new List<Dictionary<string, object>>());
                grpTech[techKey].Item2.Add(o);
                string shKey = shName == "" ? "(Khác)" : shName;
                if (!grpShift.ContainsKey(shKey)) grpShift[shKey] = Tuple.Create(shKey, new List<Dictionary<string, object>>());
                grpShift[shKey].Item2.Add(o);
                string tk = "T" + tier;
                if (!grpTier.ContainsKey(tk)) grpTier[tk] = Tuple.Create(tierLabel, new List<Dictionary<string, object>>());
                grpTier[tk].Item2.Add(o);
                string dayKey = shDate.ToString("yyyy-MM-dd");
                if (!grpTrend.ContainsKey(dayKey)) grpTrend[dayKey] = new List<Dictionary<string, object>>();
                grpTrend[dayKey].Add(o);
            }

            var byTech = grpTech.Select(kv => AggGroup(kv.Key, kv.Value.Item1, kv.Value.Item2)).OrderByDescending(x => Convert.ToDouble(x["AvgTotal"] ?? 0)).ToList();
            var byShift = grpShift.Select(kv => AggGroup(kv.Key, kv.Value.Item1, kv.Value.Item2)).OrderBy(x => Convert.ToString(x["Label"])).ToList();
            var byTier = grpTier.Select(kv => AggGroup(kv.Key, kv.Value.Item1, kv.Value.Item2)).OrderBy(x => Convert.ToString(x["Key"])).ToList();
            var byOverReason = overCounts.OrderByDescending(kv => kv.Value).Select(kv => Json.Obj("Reason", kv.Key, "Count", kv.Value)).ToList();
            var trend = grpTrend.OrderBy(kv => kv.Key).Select(kv =>
            {
                var tots = new List<double>(); var tgts = new List<double>(); int onT = 0;
                foreach (var r in kv.Value)
                {
                    if (Convert.ToString(r["Quality"]) != "WAIT_MIXED" && r["TotalMin"] != null)
                    {
                        tots.Add(Convert.ToDouble(r["TotalMin"]));
                        tgts.Add(Convert.ToDouble(r["TargetTotalMin"]));
                        if (r["OnTarget"] is bool && (bool)r["OnTarget"]) onT++;
                    }
                }
                return Json.Obj("Day", kv.Key, "Count", kv.Value.Count, "EvalCount", tots.Count,
                                "AvgTotal", Avg(tots), "MedTotal", Median(tots), "AvgTarget", Avg(tgts),
                                "OnTargetPct", tots.Count > 0 ? (object)Math.Round(onT * 100.0 / tots.Count, 1) : null);
            }).ToList();

            return Json.Obj(
                "from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "smedInstalled", sm, "rows", list,
                "summary", Json.Obj(
                    "total", list.Count, "evalCount", evalCount, "onTargetCount", onTargetCount,
                    "onTargetPct", evalCount > 0 ? (object)Math.Round(onTargetCount * 100.0 / evalCount, 1) : null,
                    "redCount", redCount, "redUnexplained", redUnexplained, "lateLogCount", lateLogCount, "waitMixedCount", waitMixedCount,
                    "avgStop", Avg(validStops), "avgAdj", Avg(validAdjs), "avgTotal", Avg(validTots),
                    "medStop", Median(validStops), "medAdj", Median(validAdjs), "medTotal", Median(validTots),
                    "totalStartupShots", totalStartupShots, "totalStartupParts", totalStartupParts, "totalReportedStartupRejects", totalRepRej,
                    "byTech", byTech, "byShift", byShift, "byTier", byTier, "byOverReason", byOverReason, "trend", trend));
        }

        static List<ShotPt> SliceShots(List<ShotPt> all, DateTime lo, DateTime hi)
        {
            var res = new List<ShotPt>();
            if (all == null || all.Count == 0) return res;
            int l = 0, r = all.Count;
            while (l < r) { int m = (l + r) >> 1; if (all[m].Ts < lo) l = m + 1; else r = m; }
            for (int i = l; i < all.Count && all[i].Ts < hi; i++) res.Add(all[i]);
            return res;
        }

        /// <summary>Tính tổng phút dừng ngoài khuôn (KHONGKH, BAOTRI, thiếu nhựa...) giao với khoảng [t0, t1].</summary>
        static double NonMoldWaitMin(List<EvPt> evs, DateTime t0, DateTime t1)
        {
            if (evs == null || evs.Count == 0 || t1 <= t0) return 0;
            double sec = 0;
            for (int i = 0; i < evs.Count; i++)
            {
                var e = evs[i];
                if (e.End <= t0) continue;
                if (e.Start >= t1) break;
                if (e.Status == 1) continue;
                if (string.IsNullOrEmpty(e.Reason)) continue;
                string rc = e.Reason.Trim().ToUpperInvariant();
                if (rc == "KHUON" || rc == "KHUONKH" || rc == "DUNGNGAN") continue;
                DateTime a = e.Start < t0 ? t0 : e.Start;
                DateTime b = e.End > t1 ? t1 : e.End;
                if (b > a) sec += (b - a).TotalSeconds;
            }
            return sec / 60.0;
        }

        /// <summary>Giữ chữ ký cũ cho tương thích (dùng mặc định SysSettings).</summary>
        internal static Dictionary<string, object> Smed(List<ShotPt> shots, DateTime a, DateTime b, double std)
        {
            return Smed(shots, null, a, b, std, SmedCfg.Load());
        }

        /// <summary>Tính các mốc thay khuôn từ dãy shot + StatusEvent quanh lúc ghi tháo (a) / lắp (b).</summary>
        internal static Dictionary<string, object> Smed(List<ShotPt> shots, List<EvPt> evs, DateTime a, DateTime b, double std, SmedCfg cfg)
        {
            var o = new Dictionary<string, object>
            {
                { "LastShot", null }, { "FirstShot", null }, { "StableShot", null }, { "StopMin", null }, { "RawStopMin", null },
                { "ExcludedWaitMin", 0.0 }, { "AdjustMin", null }, { "TotalMin", null }, { "StartupShots", null },
                { "Status", "" }, { "Quality", "OK" }, { "LateLogMin", null }
            };
            DateTime wa = a.AddMinutes(-cfg.WinBefore), wb = b.AddMinutes(cfg.WinAfter);
            int best = -2; double bestGap = -1;
            for (int i = -1; i < shots.Count; i++)
            {
                DateTime g0 = i < 0 ? DateTime.MinValue : shots[i].Ts, g1 = i + 1 < shots.Count ? shots[i + 1].Ts : DateTime.MaxValue;
                if (g1 < wa || g0 > wb) continue;
                if (g1 == DateTime.MaxValue) continue;                      // không có shot sau – chưa chạy khuôn mới
                double gap = i < 0 ? double.MaxValue / 4 : (g1 - g0).TotalSeconds;
                if (gap > bestGap) { bestGap = gap; best = i; }
            }
            if (best == -2)
            {
                bool noRun = shots.Count == 0 || shots[shots.Count - 1].Ts < a;
                o["Status"] = noRun ? "Chưa chạy khuôn mới" : "Không tìm thấy lần dừng";
                o["Quality"] = noRun ? "NO_RUN" : "NO_STOP";
                return o;
            }
            int j = best + 1;
            DateTime first = shots[j].Ts;
            o["FirstShot"] = first;
            double? stopMin = null;
            if (best >= 0)
            {
                DateTime last = shots[best].Ts;
                o["LastShot"] = last;
                double rawMin = Math.Round((first - last).TotalMinutes, 1);
                double exclMin = Math.Round(NonMoldWaitMin(evs, last, first), 1);
                double pureMin = Math.Max(0, Math.Round(rawMin - exclMin, 1));
                o["RawStopMin"] = rawMin;
                o["ExcludedWaitMin"] = exclMin;
                o["StopMin"] = pureMin;
                stopMin = pureMin;
            }
            double lateMin = (b - first).TotalMinutes;
            if (lateMin > cfg.LateLogMin) o["LateLogMin"] = Math.Round(lateMin, 0);

            // Ngưỡng chu kỳ "chạy ổn định": max(CycleFactor × chuẩn, 1.1 × trung vị chu kỳ thực)
            var cyc = new List<double>();
            for (int s = j; s < shots.Count && cyc.Count < 300; s++) if (shots[s].Delta == 1 && shots[s].Cycle > 0) cyc.Add(shots[s].Cycle);
            cyc.Sort();
            double med = cyc.Count >= 10 ? cyc[cyc.Count / 2] : 0;
            double thr = Math.Max(std > 0 ? std * cfg.CycleFactor : 0, med * 1.1);
            int need = Math.Max(3, cfg.StableShots);
            double gapLim = thr > 0 ? thr * 2 + 5 : 120;
            int k = -1;
            for (int s = j; s + need - 1 < shots.Count && k < 0; s++)
            {
                bool ok = true;
                for (int q = s; q < s + need && ok; q++)
                {
                    if (thr > 0 && (shots[q].Cycle <= 0 || shots[q].Cycle > thr)) ok = false;
                    if (q > s && (shots[q].Ts - shots[q - 1].Ts).TotalSeconds > gapLim) ok = false;
                }
                // Điều kiện giữ ổn định: sau shot đầu của chuỗi, trong StableHoldMin phút không bị dừng > 180s (tránh chốt sớm lúc bắn mẫu chờ QC)
                if (ok && cfg.StableHoldMin > 0)
                {
                    DateTime holdUntil = shots[s].Ts.AddMinutes(cfg.StableHoldMin);
                    for (int q = s + 1; q < shots.Count && shots[q - 1].Ts < holdUntil; q++)
                    {
                        if ((shots[q].Ts - shots[q - 1].Ts).TotalSeconds > 180) { ok = false; break; }
                    }
                }
                if (ok) k = s;
            }
            if (k < 0)
            {
                o["Status"] = "Chưa chạy ổn định trong 8 giờ";
                o["Quality"] = "UNSTABLE";
                return o;
            }
            DateTime stable = shots[k].Ts;
            double adjMin = Math.Round((stable - first).TotalMinutes, 1);
            o["StableShot"] = stable;
            o["AdjustMin"] = adjMin;
            if (stopMin.HasValue) o["TotalMin"] = Math.Round(stopMin.Value + adjMin, 1);
            long n = 0; for (int s = j; s < k; s++) n += Math.Max(1, shots[s].Delta);
            o["StartupShots"] = n;

            if (best < 0) { o["Status"] = "Không có shot khuôn trước"; o["Quality"] = "NO_PREV"; }
            else if (stopMin.HasValue && stopMin.Value > cfg.MaxPureStopMin) { o["Status"] = "Dính chờ KH (>" + cfg.MaxPureStopMin + "p)"; o["Quality"] = "WAIT_MIXED"; }
            else if (lateMin > cfg.LateLogMin) { o["Status"] = "Ghi trễ +" + Math.Round(lateMin, 0) + "p"; o["Quality"] = "LATE_LOG"; }
            else { o["Status"] = "OK"; o["Quality"] = "OK"; }
            return o;
        }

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
