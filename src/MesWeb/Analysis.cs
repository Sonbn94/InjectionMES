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
            w.Map("GET", "/api/analysis/changeovers", Role.Viewer, Changeovers);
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
            var t = Sql.Query(Api.DtGroupSql +
                ", z AS (SELECT a.MachineId, a.StopSec, a.ErrSec, CASE WHEN a.StopSec < @sec THEN N'Dừng ngắn (dưới ' + CAST(@min AS nvarchar(5)) + N' phút)' " +
                "  WHEN a.Reasons = 0 THEN N'Chưa có lý do' WHEN a.Reasons > 1 THEN N'Nhiều lý do' ELSE r.Name END AS Reason, " +
                "  CASE WHEN a.StopSec < @sec THEN 'SHORT' WHEN a.Reasons = 0 THEN 'NONE' WHEN a.Reasons > 1 THEN 'MULTI' ELSE a.ReasonCode END AS Code, " +
                "  CASE WHEN a.Reasons = 1 AND r.IsPlanned = 1 THEN 1 ELSE 0 END AS Planned " +
                "  FROM a LEFT JOIN dbo.StopReason r ON r.Code = a.ReasonCode WHERE a.StartTime >= @f AND a.StartTime < @t) " +
                "SELECT z.Code, z.Reason, z.Planned, m.Code AS Machine, COUNT(*) AS Stops, CAST(SUM(z.StopSec) / 60.0 AS decimal(12,1)) AS Minutes, " +
                "CAST(SUM(z.ErrSec) / 60.0 AS decimal(12,1)) AS ErrMinutes FROM z JOIN dbo.Machine m ON m.MachineId = z.MachineId " +
                "GROUP BY z.Code, z.Reason, z.Planned, m.Code ORDER BY Minutes DESC",
                "@f", from, "@t", to.AddDays(1), "@m", (object)c.QInt("machine"), "@run", run, "@sec", minM * 60, "@min", minM, "@incOff", Api.DtIncludeOffline() ? 1 : 0);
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
                "WITH s AS (SELECT s.MachineId, i.MoldId, s.ShotDelta, s.CycleTimeSec, md.StdCycleSec, md.Cavity, " +
                "  CASE WHEN s.ShotDelta = 1 AND s.CycleTimeSec > 0 AND s.CycleTimeSec <= 3 * md.StdCycleSec THEN 1 ELSE 0 END AS Norm " +
                "  FROM dbo.Shot s JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime) " +
                "  JOIN dbo.Mold md ON md.MoldId = i.MoldId WHERE s.Ts >= @a AND s.Ts < @b AND (@m IS NULL OR s.MachineId = @m)), " +
                "g AS (SELECT MoldId, MAX(StdCycleSec) AS StdCycle, MAX(Cavity) AS Cavity, SUM(CAST(ShotDelta AS bigint)) AS Shots, " +
                "  SUM(CAST(ShotDelta AS bigint) * Cavity) AS Parts, SUM(Norm) AS NormShots, " +
                "  SUM(CASE WHEN Norm = 1 THEN CAST(CycleTimeSec AS float) END) AS CycleSum, " +
                "  SUM(CASE WHEN Norm = 1 AND CycleTimeSec > StdCycleSec THEN CAST(CycleTimeSec - StdCycleSec AS float) ELSE 0 END) AS SlowSec, " +
                "  COUNT(DISTINCT MachineId) AS Machines FROM s GROUP BY MoldId), " +
                (inst ? "r AS (SELECT r.MoldId, SUM(CAST(r.Qty AS bigint)) AS Rejects FROM dbo.Reject r WHERE r.MoldId IS NOT NULL AND " +
                        "  r.ShiftDate BETWEEN @f AND @t AND (@m IS NULL OR r.MachineId = @m) GROUP BY r.MoldId) "
                      : "r AS (SELECT CAST(NULL AS int) AS MoldId, CAST(0 AS bigint) AS Rejects WHERE 1 = 0) ") +
                "SELECT TOP (500) g.MoldId, " + MoldName + " AS Mold, md.ProductName, " +
                "  STUFF((SELECT DISTINCT N', ' + mm.Code FROM s JOIN dbo.Machine mm ON mm.MachineId = s.MachineId WHERE s.MoldId = g.MoldId FOR XML PATH(''), TYPE).value('.', 'nvarchar(400)'), 1, 2, N'') AS Machines, " +
                "  g.Cavity, g.StdCycle, CAST(g.CycleSum / NULLIF(g.NormShots, 0) AS decimal(9,2)) AS AvgCycle, g.Shots, g.Parts, " +
                "  CAST(g.CycleSum / 3600.0 AS decimal(12,2)) AS RunHours, CAST(g.SlowSec / 3600.0 AS decimal(12,2)) AS SlowHours, " +
                "  CAST(CASE WHEN g.CycleSum > 0 THEN g.StdCycle * g.NormShots / g.CycleSum END AS decimal(12,4)) AS P, " +
                "  ISNULL(r.Rejects, 0) AS Rejects, " +
                "  CAST(CASE WHEN g.Parts > 0 THEN 1.0 - CAST(CASE WHEN ISNULL(r.Rejects, 0) > g.Parts THEN g.Parts ELSE ISNULL(r.Rejects, 0) END AS float) / g.Parts END AS decimal(6,4)) AS Q, " +
                "  CAST(CASE WHEN g.Parts > 0 THEN ISNULL(r.Rejects, 0) * 1000000.0 / g.Parts END AS decimal(12,0)) AS Ppm " +
                "FROM g JOIN dbo.Mold md ON md.MoldId = g.MoldId LEFT JOIN r ON r.MoldId = g.MoldId ORDER BY g.SlowSec DESC",
                "@a", from, "@b", to.AddDays(1), "@f", from, "@t", to, "@m", (object)c.QInt("machine"));
        }

        // ================================================================== A2: thời gian thay khuôn (SMED)
        internal class ShotPt { public DateTime Ts; public double Cycle; public int Delta; }

        /// <summary>
        /// GET /api/analysis/changeovers?from&amp;to&amp;machine – mỗi lần LẮP khuôn trong các ngày đã chọn:
        ///   shot cuối của khuôn trước → (dừng thay khuôn) → shot đầu khuôn mới → (chỉnh máy) → shot ổn định đầu tiên
        ///   = 5 shot liền nhau, chu kỳ ≤ max(1,2 × chuẩn, 1,1 × trung vị chu kỳ thực), cách nhau ≤ 2 × ngưỡng đó + 5 giây.
        /// Giờ ghi lắp khuôn là lúc bấm Ghi (có thể trễ) → lần dừng thay khuôn = khoảng trống shot dài nhất quanh lúc ghi tháo / lắp (± 60 phút).
        /// </summary>
        static object Changeovers(Ctx c)
        {
            DateTime from, to; Days(c, out from, out to);
            var mounts = Sql.Query(
                "SELECT TOP (400) mc.Id, mc.MachineId, m.Code AS Machine, mc.MoldId, " + MoldName + " AS Mold, md.Cavity, md.StdCycleSec, mc.StartTime, mc.CreatedBy, " +
                "  pv.MoldId AS PrevMoldId, pv.Mold AS PrevMold, pv.StartTime AS PrevStart, un.StartTime AS UnmountTime, nx.StartTime AS NextStart " +
                "FROM dbo.MoldChange mc JOIN dbo.Machine m ON m.MachineId = mc.MachineId JOIN dbo.Mold md ON md.MoldId = mc.MoldId " +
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
            foreach (DataRow r in mounts.Rows)
            {
                DateTime start = (DateTime)r["StartTime"];
                DateTime unmount = r["UnmountTime"] is DBNull ? start : (DateTime)r["UnmountTime"];
                double std = r["StdCycleSec"] is DBNull ? 0 : Convert.ToDouble(r["StdCycleSec"]);
                int cav = r["Cavity"] is DBNull ? 1 : Convert.ToInt32(r["Cavity"]);
                DateTime lo = start.AddHours(-8), hi = start.AddHours(8);
                if (!(r["PrevStart"] is DBNull) && (DateTime)r["PrevStart"] > lo) lo = (DateTime)r["PrevStart"];
                if (!(r["NextStart"] is DBNull) && (DateTime)r["NextStart"] < hi) hi = (DateTime)r["NextStart"];
                var t = Sql.Query("SELECT Ts, CycleTimeSec, ShotDelta FROM dbo.Shot WHERE MachineId = @m AND Ts >= @lo AND Ts < @hi ORDER BY Ts",
                                  "@m", r["MachineId"], "@lo", lo, "@hi", hi);
                var shots = new List<ShotPt>(t.Rows.Count);
                foreach (DataRow s in t.Rows)
                    shots.Add(new ShotPt { Ts = (DateTime)s[0], Cycle = s[1] is DBNull ? 0 : Convert.ToDouble(s[1]), Delta = s[2] is DBNull ? 1 : Convert.ToInt32(s[2]) });
                var o = Smed(shots, unmount < start ? unmount : start, start, std);
                o["Id"] = r["Id"]; o["Machine"] = r["Machine"]; o["MoldId"] = r["MoldId"]; o["Mold"] = r["Mold"]; o["PrevMold"] = r["PrevMold"];
                o["MountTime"] = start; o["UnmountTime"] = r["UnmountTime"]; o["CreatedBy"] = r["CreatedBy"]; o["StdCycle"] = std;
                o["StartupParts"] = o["StartupShots"] == null ? null : (object)(Convert.ToInt64(o["StartupShots"]) * cav);
                list.Add(o);
            }
            return Json.Obj("from", from.ToString("yyyy-MM-dd"), "to", to.ToString("yyyy-MM-dd"), "rows", list);
        }

        /// <summary>Tính các mốc thay khuôn từ dãy shot quanh lúc ghi tháo (a) / lắp (b). Tách riêng để dễ kiểm tra.</summary>
        internal static Dictionary<string, object> Smed(List<ShotPt> shots, DateTime a, DateTime b, double std)
        {
            var o = new Dictionary<string, object> { { "LastShot", null }, { "FirstShot", null }, { "StableShot", null }, { "StopMin", null }, { "AdjustMin", null },
                                                     { "TotalMin", null }, { "StartupShots", null }, { "Status", "" } };
            DateTime wa = a.AddMinutes(-60), wb = b.AddMinutes(60);
            // khoảng trống dài nhất giữa 2 shot liền nhau giao với [wa, wb]; i = -1: không có shot trước (máy chưa chạy trong 8 giờ trước)
            int best = -2; double bestGap = -1;
            for (int i = -1; i < shots.Count; i++)
            {
                DateTime g0 = i < 0 ? DateTime.MinValue : shots[i].Ts, g1 = i + 1 < shots.Count ? shots[i + 1].Ts : DateTime.MaxValue;
                if (g1 < wa || g0 > wb) continue;
                if (g1 == DateTime.MaxValue) continue;                      // không có shot sau – chưa chạy khuôn mới
                double gap = i < 0 ? double.MaxValue / 4 : (g1 - g0).TotalSeconds;
                if (gap > bestGap) { bestGap = gap; best = i; }
            }
            if (best == -2) { o["Status"] = shots.Count == 0 || shots[shots.Count - 1].Ts < a ? "Chưa chạy khuôn mới" : "Không tìm thấy lần dừng"; return o; }
            int j = best + 1;
            DateTime first = shots[j].Ts;
            o["FirstShot"] = first;
            if (best >= 0) { o["LastShot"] = shots[best].Ts; o["StopMin"] = Math.Round((first - shots[best].Ts).TotalMinutes, 1); }
            // ngưỡng chu kỳ "chạy ổn định": 1,2 × chuẩn, nhưng không chặt hơn 1,1 × trung vị chu kỳ thực của khuôn sau khi chạy
            // (chu kỳ chuẩn khai báo lạc quan thì vẫn nhận ra lúc máy chạy đều)
            var cyc = new List<double>();
            for (int s = j; s < shots.Count && cyc.Count < 300; s++) if (shots[s].Delta == 1 && shots[s].Cycle > 0) cyc.Add(shots[s].Cycle);
            cyc.Sort();
            double med = cyc.Count >= 10 ? cyc[cyc.Count / 2] : 0;
            double thr = Math.Max(std > 0 ? std * 1.2 : 0, med * 1.1);
            int k = -1;
            for (int s = j; s + 4 < shots.Count && k < 0; s++)
            {
                bool ok = true;
                for (int q = s; q <= s + 4 && ok; q++)
                {
                    if (thr > 0 && (shots[q].Cycle <= 0 || shots[q].Cycle > thr)) ok = false;
                    if (q > s && (shots[q].Ts - shots[q - 1].Ts).TotalSeconds > (thr > 0 ? thr * 2 + 5 : 120)) ok = false;
                }
                if (ok) k = s;
            }
            if (k < 0) { o["Status"] = "Chưa chạy ổn định trong 8 giờ"; return o; }
            DateTime stable = shots[k].Ts;
            o["StableShot"] = stable;
            o["AdjustMin"] = Math.Round((stable - first).TotalMinutes, 1);
            if (best >= 0) o["TotalMin"] = Math.Round((stable - shots[best].Ts).TotalMinutes, 1);
            long n = 0; for (int s = j; s < k; s++) n += Math.Max(1, shots[s].Delta);
            o["StartupShots"] = n;
            o["Status"] = best >= 0 ? "OK" : "Không có shot khuôn trước";
            return o;
        }
    }
}
