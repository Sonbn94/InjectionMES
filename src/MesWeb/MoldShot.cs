using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Globalization;
using System.IO;
using System.Threading;

namespace MesWeb
{
    /// <summary>
    /// Shot khuôn (18/11/2026): số đếm bộ đếm trên khuôn khi lắp / tháo (kèm ảnh chụp), đọc kiểm tra, bảo dưỡng,
    /// đối chiếu với shot máy đếm, cảnh báo đến hạn bảo dưỡng. Bảng dbo.MoldCounter, view vw_MoldShotStatus (Database\20_ShotKhuon.sql).
    /// Ảnh lưu file trong PhotoDir (mặc định E:\MES_AnhBoDem), giữ PhotoKeepYears năm (mặc định 3) rồi tự xóa – số đếm vẫn giữ.
    /// </summary>
    internal static class MoldShotApi
    {
        public const int DevMinShots = 50;          // lệch tối thiểu (shot) mới coi là lệch
        public const double DevPercent = 0.02;      // và lệch > 2 % shot máy
        const int MaxPhotoBytes = 4 * 1024 * 1024;

        static string _photoDir;
        public static string PhotoDir
        {
            get
            {
                if (_photoDir != null) return _photoDir;
                string d = ConfigurationManager.AppSettings["PhotoDir"];
                if (string.IsNullOrWhiteSpace(d))
                    d = Directory.Exists(@"E:\") ? @"E:\MES_AnhBoDem"
                      : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\Data\AnhBoDem"));
                return _photoDir = d;
            }
        }

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/moldshot", Role.Viewer, Status);
            w.Map("GET", "/api/moldshot/{mold}/history", Role.Viewer, History);
            w.Map("POST", "/api/moldshot/reading", Role.Supervisor, AddReading);
            w.Map("POST", "/api/moldshot/confirm/{id}", Role.Supervisor, Confirm);
            w.Map("DELETE", "/api/moldshot/reading/{id}", Role.Supervisor, DeleteReading);
            // dùng chung với trang Thay khuôn / Tổng quan (không gắn chức năng)
            w.Map("GET", "/api/moldcounter/expect", Role.Viewer, Expect);
            w.Map("GET", "/api/moldcounter/photo/{id}", Role.Viewer, Photo);
            w.Map("GET", "/api/moldcounter/summary", Role.Viewer, c => Safe(() => Sql.Query(
                "SELECT SUM(CASE WHEN MaintLevel = 1 THEN 1 ELSE 0 END) AS Due, SUM(CASE WHEN MaintLevel = 2 THEN 1 ELSE 0 END) AS Overdue, " +
                "SUM(PendingCount) AS Pending, SUM(MissingCount) AS Missing FROM dbo.vw_MoldShotStatus WHERE Active = 1")));
        }

        static object Safe(Func<object> f)
        {
            try { return f(); }
            catch (System.Data.SqlClient.SqlException ex)
            {
                if (ex.Message.IndexOf("MoldCounter", StringComparison.OrdinalIgnoreCase) >= 0 || ex.Message.IndexOf("vw_MoldShot", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new ApiException(503, "Chưa cài Database\\20_ShotKhuon.sql.");
                throw;
            }
        }

        // ================================================================== xem
        static object Status(Ctx c)
        {
            return Safe(() => Sql.Query(
                "SELECT s.MoldId, s.Code, s.Model, s.Item, s.MoldNo, s.ProductName, s.Cavity, s.Active, s.NoCounter, s.MaintIntervalShots, " +
                "s.LastValue, s.LastReadAt, s.LastKind, s.EstValue, s.MaintAt, s.MaintValue, s.BaseAt, s.NoMaintBase, s.ShotsSinceMaint, s.MaintPct, s.MaintLevel, " +
                "s.PendingCount, s.MissingCount, s.MountedMachineId, m.Code AS Machine, s.MountedSince, " +
                (QrApi.Installed() ? "(SELECT md.AssetCode FROM dbo.Mold md WHERE md.MoldId = s.MoldId)" : "CAST(NULL AS nvarchar(30))") + " AS AssetCode " +
                "FROM dbo.vw_MoldShotStatus s LEFT JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId " +
                "WHERE s.Active = 1 OR s.LastReadAt IS NOT NULL OR s.MountedMachineId IS NOT NULL " +
                "ORDER BY s.MaintLevel DESC, s.MaintPct DESC, s.Model, s.Item, s.MoldNo"));
        }

        static object History(Ctx c)
        {
            int mold = int.Parse(c.Route["mold"]);
            return Safe(() => Json.Obj(
                "readings", Sql.Query(
                    "SELECT r.Id, r.Kind, r.ReadAt, r.CounterValue, r.IsReset, r.MachineShots, r.ExpectedValue, r.Deviation, r.Status, r.Reason, " +
                    "CASE WHEN r.PhotoFile IS NULL THEN 0 ELSE 1 END AS HasPhoto, " + (HasOcrColumns() ? "CASE WHEN r.CropFile IS NULL THEN 0 ELSE 1 END AS HasCrop, r.CounterSerial, r.Glare, " : "0 AS HasCrop, ") + (QrApi.HasVerifyColumn() ? "r.QrVerified" : "CAST(NULL AS bit) AS QrVerified") + ", r.Note, r.CreatedBy, r.CreatedAt, r.ConfirmedBy, r.ConfirmedAt, r.ConfirmNote, " +
                    "m.Code AS Machine FROM dbo.MoldCounter r LEFT JOIN dbo.Machine m ON m.MachineId = r.MachineId " +
                    "WHERE r.MoldId = @k ORDER BY r.ReadAt DESC, r.Id DESC", "@k", mold),
                "intervals", Sql.Query(
                    "SELECT i.IntervalId, m.Code AS Machine, i.StartTime, i.EndTime, i.MachineShots, i.MountValue, i.UnmountValue, i.CounterShots, i.UsedShots " +
                    "FROM dbo.vw_MoldShotInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId WHERE i.MoldId = @k ORDER BY i.StartTime DESC", "@k", mold)));
        }

        static object Photo(Ctx c)
        {
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");
            bool crop = c.Q("crop") == "1" && HasOcrColumns();
            var f = Safe(() => Sql.Scalar("SELECT " + (crop ? "CropFile" : "PhotoFile") + " FROM dbo.MoldCounter WHERE Id = @id", "@id", id)) as string;
            if (string.IsNullOrEmpty(f)) throw new ApiException(404, "Không có ảnh.");
            string full = Path.GetFullPath(Path.Combine(PhotoDir, f));
            if (!full.StartsWith(Path.GetFullPath(PhotoDir), StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                throw new ApiException(404, "Ảnh không còn (đã quá thời gian lưu hoặc bị xóa).");
            return new RawResult { Data = File.ReadAllBytes(full), ContentType = "image/jpeg" };
        }

        /// <summary>
        /// Số dự kiến trước khi ghi lắp / tháo: khuôn đang lắp trên máy (sẽ tháo ra) và khuôn sắp lắp.
        /// GET /api/moldcounter/expect?machine=&amp;mold=&amp;t=
        /// </summary>
        static object Expect(Ctx c)
        {
            int machine = c.QInt("machine") ?? 0;
            DateTime t = c.QDate("t", DateTime.Now);
            t = t.AddSeconds(-t.Second);
            int? mold = c.QInt("mold");
            return Safe(() =>
            {
                object old = null, neu = null;
                var prev = PrevInterval(machine, t);
                if (prev != null)
                {
                    var p = PlanUnmount(prev, t, null, false);
                    old = Json.Obj("moldId", prev.MoldId, "name", prev.MoldName, "noCounter", prev.NoCounter, "asset", QrApi.AssetOf(prev.MoldId), "mountValue", p.MountValue,
                                   "machineShots", p.MachineShots, "expected", p.Expected, "lastValue", p.LastValue, "lastReadAt", p.LastReadAt, "since", prev.Start);
                }
                if (mold.HasValue)
                {
                    var k = MoldInfo(mold.Value);
                    var last = LastReading(mold.Value, t);
                    neu = Json.Obj("moldId", mold.Value, "name", k.Name, "noCounter", k.NoCounter, "asset", QrApi.AssetOf(mold.Value),
                                   "lastValue", last == null ? null : last[0], "lastReadAt", last == null ? null : last[1]);
                }
                return Json.Obj("old", old, "new", neu);
            });
        }

        // ================================================================== ghi khi lắp / tháo khuôn
        internal class Interval { public int Id, MoldId; public DateTime Start; public string MoldName; public bool NoCounter; }
        class MoldRow { public string Name, Code; public bool NoCounter; }

        /// <summary>Một số đọc chuẩn bị ghi (đã kiểm tra, ảnh đã lưu file).</summary>
        internal class Pending
        {
            public int MoldId; public string Kind; public int? IntervalId, MachineId; public DateTime ReadAt;
            public long? Value, MountValue, MachineShots, Expected, LastValue; public object LastReadAt;
            public bool Reset; public string Status = "OK", Reason, Photo, Note;
            public bool? QrOk;                                   // đã quét QR trên khuôn và đúng khuôn (21_MaTaiSan.sql)
            public string Serial, Crop, Geo; public decimal? Glare, Sharp;   // dữ liệu huấn luyện OCR (23_DuLieuOcr.sql)
            public long? Deviation { get { return Value.HasValue && Expected.HasValue ? Value - Expected : null; } }
        }

        /// <summary>Kế hoạch ghi kèm 1 lần lắp / tháo: số đọc khuôn tháo ra (old*) và khuôn lắp vào (new*).</summary>
        internal class ChangePlan { public List<Pending> Items = new List<Pending>(); }

        static MoldRow MoldInfo(int mold)
        {
            var r = Sql.Query("SELECT " + Api.MoldNameSqlPublic + ", md.Code, md.NoCounter FROM dbo.Mold md WHERE md.MoldId = @k", "@k", mold);
            if (r.Rows.Count == 0) throw new ApiException(400, "Khuôn không tồn tại.");
            return new MoldRow { Name = Convert.ToString(r.Rows[0][0]), Code = Convert.ToString(r.Rows[0][1]), NoCounter = Convert.ToBoolean(r.Rows[0][2]) };
        }

        /// <summary>Lần lắp khuôn trên máy trước thời điểm t (khuôn sẽ được tháo ra lúc t). null = máy không lắp khuôn.</summary>
        internal static Interval PrevInterval(int machine, DateTime t)
        {
            var r = Sql.Query("SELECT TOP (1) i.Id, i.MoldId, i.StartTime, " + Api.MoldNameSqlPublic + ", md.NoCounter FROM dbo.MoldChange i " +
                              "LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId WHERE i.MachineId = @m AND i.StartTime < @t ORDER BY i.StartTime DESC, i.Id DESC",
                              "@m", machine, "@t", t);
            if (r.Rows.Count == 0 || r.Rows[0][1] is DBNull) return null;
            return new Interval { Id = Convert.ToInt32(r.Rows[0][0]), MoldId = Convert.ToInt32(r.Rows[0][1]), Start = (DateTime)r.Rows[0][2],
                                  MoldName = Convert.ToString(r.Rows[0][3]), NoCounter = Convert.ToBoolean(r.Rows[0][4]) };
        }

        static object[] LastReading(int mold, DateTime before)
        {
            var r = Sql.Query("SELECT TOP (1) CounterValue, ReadAt FROM dbo.MoldCounter WHERE MoldId = @k AND CounterValue IS NOT NULL AND ReadAt <= @t ORDER BY ReadAt DESC, Id DESC",
                              "@k", mold, "@t", before);
            return r.Rows.Count == 0 ? null : new[] { r.Rows[0][0], r.Rows[0][1] };
        }

        static long MachineShots(int machine, DateTime from, DateTime to)
        {
            object o = Sql.Scalar("SELECT SUM(CAST(ShotDelta AS bigint)) FROM dbo.Shot WHERE MachineId = @m AND Ts >= @f AND Ts < @t", "@m", machine, "@f", from, "@t", to);
            return o == null || o is DBNull ? 0 : Convert.ToInt64(o);
        }

        static bool Deviates(long dev, long baseShots) { return Math.Abs(dev) > Math.Max(DevMinShots, DevPercent * baseShots); }

        static Pending PlanUnmount(Interval prev, DateTime t, long? value, bool reset)
        {
            var p = new Pending { MoldId = prev.MoldId, Kind = "Unmount", IntervalId = prev.Id, ReadAt = t, Value = value, Reset = reset };
            p.MachineId = Convert.ToInt32(Sql.Scalar("SELECT MachineId FROM dbo.MoldChange WHERE Id = @id", "@id", prev.Id));
            object mv = Sql.Scalar("SELECT TOP (1) CounterValue FROM dbo.MoldCounter WHERE IntervalId = @i AND MoldId = @k AND Kind = 'Mount' AND CounterValue IS NOT NULL ORDER BY Id DESC",
                                   "@i", prev.Id, "@k", prev.MoldId);
            p.MountValue = mv == null || mv is DBNull ? (long?)null : Convert.ToInt64(mv);
            p.MachineShots = MachineShots(p.MachineId.Value, prev.Start, t);
            var last = LastReading(prev.MoldId, t);
            if (last != null) { p.LastValue = Convert.ToInt64(last[0]); p.LastReadAt = last[1]; }
            if (p.MountValue.HasValue) p.Expected = p.MountValue + p.MachineShots;
            else if (p.LastValue.HasValue && last[1] is DateTime && (DateTime)last[1] <= prev.Start) p.Expected = p.LastValue + p.MachineShots;
            return p;
        }

        static long? ParseCount(string s, string what)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Replace(".", "").Replace(",", "").Replace(" ", "").Trim();
            long v;
            if (!long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v > 999999999999L)
                throw new ApiException(400, "Số đếm " + what + " không hợp lệ (chỉ nhập số nguyên).");
            return v;
        }

        /// <summary>Kiểm tra số đọc mới với lần đọc trước; tính trạng thái lệch.</summary>
        static void Evaluate(Pending p, string what)
        {
            if (!p.Value.HasValue) { p.Status = "Missing"; return; }
            if (!p.Reset && p.LastValue.HasValue && p.Value < p.LastValue)
                throw new ApiException(400, "Số đếm " + (what == "" ? "" : what + " ") + "(" + p.Value.Value.ToString("N0", Vi) + ") nhỏ hơn lần đọc trước (" + p.LastValue.Value.ToString("N0", Vi) +
                                            " lúc " + Dt(p.LastReadAt) + "). Nếu bộ đếm đã thay / về 0 thì đánh dấu \"Bộ đếm đã thay / về 0\".");
            if (p.Reset || !p.Expected.HasValue) return;
            long dev = p.Deviation.Value;
            if (p.Kind == "Unmount" ? (p.MachineShots > 0 && Deviates(dev, p.MachineShots.Value)) : Math.Abs(dev) > DevMinShots)
                p.Status = "Pending";
        }
        static readonly CultureInfo Vi = new CultureInfo("vi-VN");
        static string Dt(object v) { return v is DateTime ? ((DateTime)v).ToString("dd/MM/yyyy HH:mm") : ""; }

        /// <summary>
        /// Gọi TRƯỚC khi ghi MoldChange: kiểm tra số đếm + lưu ảnh. Body: oldValue, oldPhoto, oldReset, oldReason (khuôn đang lắp – tháo ra);
        /// newValue, newPhoto, newReset, newReason (khuôn lắp vào); note. Khuôn tháo ra có bộ đếm: bắt buộc số + ảnh.
        /// </summary>
        internal static ChangePlan PlanChange(Ctx c, int machine, int? newMold, DateTime t)
        {
            var plan = new ChangePlan();
            if (!Installed()) return plan;                         // chưa cài 20_ShotKhuon.sql: thay khuôn như cũ
            var prev = PrevInterval(machine, t);
            if (prev != null && !(newMold.HasValue && newMold.Value == prev.MoldId))
            {
                long? v = ParseCount(c.S("oldValue"), "khuôn tháo ra");
                string photo = c.S("oldPhoto");
                if (!prev.NoCounter)
                {
                    if (!v.HasValue) throw new ApiException(400, "Nhập số đếm shot của khuôn tháo ra (" + prev.MoldName + ").");
                    if (string.IsNullOrEmpty(photo)) throw new ApiException(400, "Chụp ảnh bộ đếm của khuôn tháo ra (" + prev.MoldName + ").");
                }
                var p = PlanUnmount(prev, t, v, Flag(c, "oldReset"));
                p.Reason = Trim(c.S("oldReason"), 100); p.Note = Trim(c.S("note"), 300);
                p.QrOk = QrApi.Verify(c.S("oldQr"), prev.MoldId, prev.MoldName + " (khuôn tháo ra)");
                if (prev.NoCounter && !v.HasValue) p.Status = "OK";
                else Evaluate(p, "khuôn tháo ra");
                p.Photo = SavePhoto(photo, prev.MoldId, t, "T", c, machine);
                ReadOcr(c, "old", p);
                plan.Items.Add(p);
            }
            if (newMold.HasValue)
            {
                var k = MoldInfo(newMold.Value);
                var p = new Pending { MoldId = newMold.Value, Kind = "Mount", MachineId = machine, ReadAt = t, Value = ParseCount(c.S("newValue"), "khuôn lắp vào"),
                                      Reset = Flag(c, "newReset"), Reason = Trim(c.S("newReason"), 100), Note = Trim(c.S("note"), 300) };
                var last = LastReading(newMold.Value, t);
                if (last != null) { p.LastValue = Convert.ToInt64(last[0]); p.LastReadAt = last[1]; p.Expected = p.LastValue; }
                p.QrOk = QrApi.Verify(c.S("newQr"), newMold.Value, k.Name + " (khuôn lắp vào)");
                // khuôn không có bộ đếm, không số, không ảnh: chỉ ghi khi có quét QR xác nhận
                if (k.NoCounter && !p.Value.HasValue) { if (string.IsNullOrEmpty(c.S("newPhoto")) && p.QrOk == null) return plan; p.Status = "OK"; }
                else Evaluate(p, "khuôn lắp vào");
                p.Photo = SavePhoto(c.S("newPhoto"), newMold.Value, t, "L", c, machine);
                ReadOcr(c, "new", p);
                plan.Items.Add(p);
            }
            return plan;
        }

        /// <summary>Gọi SAU khi đã ghi MoldChange (id = dòng vừa tạo).</summary>
        internal static void Commit(ChangePlan plan, int changeId, string user)
        {
            foreach (var p in plan.Items)
            {
                if (p.Kind == "Mount") p.IntervalId = changeId;
                Insert(p, changeId, user);
            }
        }

        /// <summary>Ghi lỗi giữa chừng: xóa ảnh đã lưu.</summary>
        internal static void Discard(ChangePlan plan)
        {
            foreach (var p in plan.Items)
                foreach (var f in new[] { p.Photo, p.Crop })
                    if (f != null) try { File.Delete(Path.Combine(PhotoDir, f)); } catch { }
        }

        /// <summary>Xóa 1 dòng MoldChange: bỏ các số đọc tạo ra cùng lúc; số đọc lúc tháo của lần lắp này giữ lại (bỏ liên kết).</summary>
        internal static void OnChangeDeleted(int changeId)
        {
            if (!Installed()) return;
            Sql.Exec("DELETE dbo.MoldCounter WHERE MoldChangeId = @id; UPDATE dbo.MoldCounter SET IntervalId = NULL WHERE IntervalId = @id;", "@id", changeId);
        }

        static void Insert(Pending p, int? changeId, string user)
        {
            bool qr = p.QrOk.HasValue && QrApi.HasVerifyColumn();
            object newId = Sql.Scalar("INSERT dbo.MoldCounter (MoldId, Kind, MoldChangeId, IntervalId, MachineId, ReadAt, CounterValue, IsReset, MachineShots, ExpectedValue, Deviation, " +
                     "Status, Reason, PhotoFile, Note, CreatedBy" + (qr ? ", QrVerified" : "") + ") VALUES (@k, @kind, @c, @i, @m, @t, @v, @r, @ms, @e, @d, @s, @rs, @p, @n, @u" + (qr ? ", 1" : "") + "); SELECT CAST(SCOPE_IDENTITY() AS int);",
                     "@k", p.MoldId, "@kind", p.Kind, "@c", (object)changeId, "@i", (object)p.IntervalId, "@m", (object)p.MachineId, "@t", p.ReadAt,
                     "@v", (object)p.Value, "@r", p.Reset, "@ms", (object)p.MachineShots, "@e", (object)p.Expected, "@d", (object)p.Deviation,
                     "@s", p.Status, "@rs", (object)p.Reason, "@p", (object)p.Photo, "@n", (object)p.Note, "@u", user);
            if ((p.Serial != null || p.Crop != null || p.Geo != null || p.Glare != null) && HasOcrColumns() && newId != null && !(newId is DBNull))
                Sql.Exec("UPDATE dbo.MoldCounter SET CounterSerial = @se, CropFile = @cf, Glare = @g, Sharp = @sh, Geo = @geo WHERE Id = @id",
                         "@se", (object)p.Serial, "@cf", (object)p.Crop, "@g", (object)p.Glare, "@sh", (object)p.Sharp, "@geo", (object)p.Geo, "@id", newId);
        }

        static bool? _ocrCols;
        /// <summary>Đã cài 23_DuLieuOcr.sql (cột CounterSerial, CropFile, Glare, Sharp, Geo).</summary>
        internal static bool HasOcrColumns()
        {
            if (_ocrCols == true) return true;
            try { _ocrCols = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldCounter', N'Geo')") is short; }
            catch { _ocrCols = false; }
            return _ocrCols.Value;
        }

        /// <summary>
        /// Dữ liệu huấn luyện OCR gửi kèm ảnh (web tự tìm tem QR bộ đếm, cắt vùng màn số): {pre}Crop (JPEG data URL vùng số),
        /// {pre}Serial, {pre}Glare, {pre}Sharp, {pre}Geo (JSON tọa độ). Thiếu / sai thì bỏ qua – không bao giờ chặn việc ghi số.
        /// Ảnh cắt lưu cạnh ảnh gốc, đuôi _so.jpg (giữ mãi, không bị dọn sau 3 năm).
        /// </summary>
        static void ReadOcr(Ctx c, string pre, Pending p)
        {
            Func<string, string> key = n => pre == "" ? n.ToLowerInvariant() : pre + n;
            p.Serial = Trim(c.S(key("Serial")), 60);
            string geo = Trim(c.S(key("Geo")), 600);
            p.Geo = geo != null && geo.StartsWith("{") && geo.EndsWith("}") ? geo : null;
            decimal d;
            if (decimal.TryParse(c.S(key("Glare")), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 && d <= 1) p.Glare = Math.Round(d, 4);
            if (decimal.TryParse(c.S(key("Sharp")), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 && d < 1e10m) p.Sharp = Math.Round(d, 1);
            string crop = c.S(key("Crop"));
            if (p.Photo == null || string.IsNullOrEmpty(crop)) return;
            try
            {
                int i = crop.IndexOf("base64,", StringComparison.Ordinal);
                byte[] data = Convert.FromBase64String(i >= 0 ? crop.Substring(i + 7) : crop);
                if (data.Length < 100 || data.Length > 512 * 1024 || data[0] != 0xFF || data[1] != 0xD8) return;
                string rel = p.Photo.Substring(0, p.Photo.Length - 4) + "_so.jpg";
                File.WriteAllBytes(Path.Combine(PhotoDir, rel), data);
                p.Crop = rel;
            }
            catch (Exception ex) { Program.Log("Shot khuôn: không lưu được ảnh vùng số: " + ex.Message); }
        }

        static bool? _installed;
        static DateTime _checked;
        internal static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _checked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Sql.Scalar("SELECT OBJECT_ID(N'dbo.MoldCounter')") is int; }
            catch { _installed = false; }
            _checked = DateTime.Now;
            return _installed.Value;
        }

        static bool Flag(Ctx c, string name) { string s = c.S(name, ""); return s == "true" || s == "1"; }
        static string Trim(string s, int max) { if (string.IsNullOrWhiteSpace(s)) return null; s = s.Trim(); return s.Length > max ? s.Substring(0, max) : s; }

        /// <summary>Nội dung dấu: ngày giờ máy chủ · họ tên người tải · Máy {mã} · Khuôn {mã}. Trường không có thì bỏ.</summary>
        static string StampText(Ctx c, int mold, int? machine)
        {
            var parts = new List<string> { DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) };
            string who = c.Session == null ? null : (string.IsNullOrWhiteSpace(c.Session.FullName) ? c.Session.UserName : c.Session.FullName);
            if (!string.IsNullOrWhiteSpace(who)) parts.Add(who.Trim());
            object mc = machine.HasValue
                ? Sql.Scalar("SELECT Code FROM dbo.Machine WHERE MachineId = @m", "@m", machine.Value)
                : Sql.Scalar("SELECT m.Code FROM dbo.vw_MoldShotStatus s JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId WHERE s.MoldId = @k", "@k", mold);
            if (mc != null && !(mc is DBNull) && Convert.ToString(mc).Trim() != "") parts.Add("Máy " + Convert.ToString(mc).Trim());
            var k = MoldInfo(mold);
            string kc = string.IsNullOrWhiteSpace(k.Code) ? k.Name : k.Code;
            if (!string.IsNullOrWhiteSpace(kc)) parts.Add("Khuôn " + kc.Trim());
            return string.Join(" · ", parts);
        }

        /// <summary>Ảnh gửi lên dạng data URL JPEG (đã thu nhỏ trên điện thoại). Trả tên file tương đối trong PhotoDir, null nếu không có ảnh.</summary>
        static string SavePhoto(string dataUrl, int mold, DateTime t, string tag, Ctx c, int? machine)
        {
            if (string.IsNullOrEmpty(dataUrl)) return null;
            int i = dataUrl.IndexOf("base64,", StringComparison.Ordinal);
            byte[] data;
            try { data = Convert.FromBase64String(i >= 0 ? dataUrl.Substring(i + 7) : dataUrl); }
            catch (FormatException) { throw new ApiException(400, "Ảnh gửi lên không hợp lệ."); }
            if (data.Length < 100 || data[0] != 0xFF || data[1] != 0xD8) throw new ApiException(400, "Ảnh phải là JPEG.");
            if (data.Length > MaxPhotoBytes) throw new ApiException(413, "Ảnh quá lớn.");
            // Dấu thời gian làm bằng chứng (đóng đúng 1 lần, tại đây). Lỗi đóng dấu → ghi nhật ký và LƯU ẢNH GỐC (không mất ảnh của người dùng).
            try { data = PhotoStamp.Apply(data, StampText(c, mold, machine)); }
            catch (Exception ex) { Program.Log("Shot khuôn: không đóng dấu được ảnh khuôn " + mold + ", lưu ảnh gốc: " + ex.Message); }
            string rel = t.ToString("yyyy") + "\\" + t.ToString("MM") + "\\" + "K" + mold + "_" + t.ToString("yyyyMMdd_HHmm") + "_" + tag + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".jpg";
            string full = Path.Combine(PhotoDir, rel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, data);
            }
            catch (Exception ex) { throw new ApiException(500, "Không lưu được ảnh vào " + PhotoDir + ": " + ex.Message); }
            return rel;
        }

        // ================================================================== đọc kiểm tra / bảo dưỡng / xác nhận
        /// <summary>POST /api/moldshot/reading { moldId, kind: Check|Maint, value, photo, reset, reason, note, readAt }</summary>
        static object AddReading(Ctx c)
        {
            if (!Installed()) throw new ApiException(503, "Chưa cài Database\\20_ShotKhuon.sql.");
            int mold = int.Parse(c.Need("moldId"));
            string kind = c.S("kind", "Check") == "Maint" ? "Maint" : "Check";
            DateTime t;
            if (!DateTime.TryParse(c.S("readAt", ""), CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) t = DateTime.Now;
            t = new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
            if (t > DateTime.Now.AddMinutes(10)) throw new ApiException(400, "Thời điểm không được ở tương lai.");
            var k = MoldInfo(mold);
            var p = new Pending { MoldId = mold, Kind = kind, ReadAt = t, Value = ParseCount(c.S("value"), ""), Reset = Flag(c, "reset"),
                                  Reason = Trim(c.S("reason"), 100), Note = Trim(c.S("note"), 300) };
            if (!p.Value.HasValue && !(kind == "Maint" && k.NoCounter)) throw new ApiException(400, "Nhập số đếm shot.");
            if (!k.NoCounter && string.IsNullOrEmpty(c.S("photo"))) throw new ApiException(400, "Chụp ảnh bộ đếm.");
            p.QrOk = QrApi.Verify(c.S("qr"), mold, k.Name);
            var last = LastReading(mold, t);
            if (last != null)
            {
                p.LastValue = Convert.ToInt64(last[0]); p.LastReadAt = last[1];
                // dự kiến = lần đọc trước + shot máy đếm trên khuôn này từ đó đến nay
                object est = Sql.Scalar(
                    "SELECT SUM(n.Shots) FROM dbo.vw_MoldInterval i CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh " +
                    "WHERE sh.MachineId = i.MachineId AND sh.Ts >= CASE WHEN i.StartTime > @f THEN i.StartTime ELSE @f END AND sh.Ts < CASE WHEN ISNULL(i.EndTime, @t) < @t THEN i.EndTime ELSE @t END) n " +
                    "WHERE i.MoldId = @k AND i.StartTime < @t AND ISNULL(i.EndTime, '99991231') > @f", "@k", mold, "@f", (DateTime)last[1], "@t", t);
                p.MachineShots = est == null || est is DBNull ? 0 : Convert.ToInt64(est);
                p.Expected = p.LastValue + p.MachineShots;
            }
            if (p.Value.HasValue) Evaluate(p, "");
            if (p.Status == "Pending" && kind == "Check" && p.MachineShots > 0 && !Deviates(p.Deviation ?? 0, p.MachineShots.Value)) p.Status = "OK";
            if (kind == "Maint" && p.Status == "Missing") p.Status = "OK";
            p.Photo = SavePhoto(c.S("photo"), mold, t, kind == "Maint" ? "B" : "K", c, null);
            ReadOcr(c, "", p);
            try { Insert(p, null, c.Session.UserName); }
            catch { Discard(new ChangePlan { Items = { p } }); throw; }
            // 21/11/2026: đã có số đọc mới (hoặc ghi bảo dưỡng) → các lần lắp / tháo trước đó "thiếu số" không còn chờ nhập nữa
            int closed = 0;
            if (p.Value.HasValue || kind == "Maint")
                closed = Sql.Exec("UPDATE dbo.MoldCounter SET Status = 'Confirmed', ConfirmedBy = @u, ConfirmedAt = SYSDATETIME(), " +
                                  "ConfirmNote = @n WHERE MoldId = @k AND Status = 'Missing' AND ReadAt <= @t",
                                  "@u", c.Session.UserName, "@n", "Tự đóng: đã nhập số " + (kind == "Maint" ? "bảo dưỡng" : "đọc kiểm tra") + " lúc " + t.ToString("dd/MM/yyyy HH:mm"),
                                  "@k", mold, "@t", t);
            c.Audit(kind == "Maint" ? "Bảo dưỡng khuôn" : "Đọc bộ đếm khuôn",
                    k.Name + ": " + (p.Value.HasValue ? p.Value.Value.ToString("N0", Vi) : "–") + (p.Status == "Pending" ? " (lệch " + p.Deviation + ")" : ""));
            return Json.Obj("ok", true, "status", p.Status, "deviation", p.Deviation, "expected", p.Expected, "closedMissing", closed);
        }

        static object Confirm(Ctx c)
        {
            int id = int.Parse(c.Route["id"]);
            int n = Sql.Exec("UPDATE dbo.MoldCounter SET Status = 'Confirmed', ConfirmedBy = @u, ConfirmedAt = SYSDATETIME(), ConfirmNote = @n, " +
                             "Reason = ISNULL(@r, Reason) WHERE Id = @id AND Status IN ('Pending', 'Missing')",
                             "@u", c.Session.UserName, "@n", (object)Trim(c.S("note"), 300), "@r", (object)Trim(c.S("reason"), 100), "@id", id);
            if (n == 0) throw new ApiException(404, "Không có dòng chờ xác nhận này.");
            c.Audit("Xác nhận số đếm khuôn", "#" + id + " " + c.S("note", ""));
            return null;
        }

        /// <summary>Xóa số đọc ghi nhầm (ảnh giữ lại tới khi hết hạn lưu). Số đọc gắn với lần lắp / tháo: xóa dòng thay khuôn đó ở trang Thay khuôn.</summary>
        static object DeleteReading(Ctx c)
        {
            int id = int.Parse(c.Route["id"]);
            var r = Sql.Query("SELECT Kind, MoldId, CounterValue FROM dbo.MoldCounter WHERE Id = @id", "@id", id);
            if (r.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy.");
            string kind = Convert.ToString(r.Rows[0][0]);
            if ((kind == "Mount" || kind == "Unmount") && c.Session.Role < Role.Engineer)
                throw new ApiException(403, "Số đọc lúc lắp / tháo khuôn: chỉ Kỹ thuật trở lên được xóa (hoặc xóa dòng thay khuôn).");
            Sql.Exec("DELETE dbo.MoldCounter WHERE Id = @id", "@id", id);
            c.Audit("Xóa số đếm khuôn", "#" + id + " " + kind + " khuôn " + r.Rows[0][1] + " = " + r.Rows[0][2]);
            return null;
        }

        // ================================================================== dọn ảnh cũ
        static Timer _cleanup;
        public static void StartCleanup()
        {
            _cleanup = new Timer(_ => CleanOld(), null, TimeSpan.FromMinutes(5), TimeSpan.FromHours(24));
        }

        static void CleanOld()
        {
            try
            {
                int years;
                if (!int.TryParse(ConfigurationManager.AppSettings["PhotoKeepYears"], out years) || years < 1) years = 3;
                if (!Directory.Exists(PhotoDir)) return;
                DateTime limit = DateTime.Now.AddYears(-years);
                int n = 0;
                foreach (var f in Directory.EnumerateFiles(PhotoDir, "*.jpg", SearchOption.AllDirectories))
                    if (!f.EndsWith("_so.jpg", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTime(f) < limit) { try { File.Delete(f); n++; } catch { } }
                if (n > 0) Program.Log("Shot khuôn: đã xóa " + n + " ảnh bộ đếm cũ hơn " + years + " năm.");
            }
            catch (Exception ex) { Program.Log("Shot khuôn: lỗi dọn ảnh cũ: " + ex.Message); }
        }
    }

    /// <summary>Kết quả API dạng nhị phân (ảnh) thay cho JSON.</summary>
    internal class RawResult { public byte[] Data; public string ContentType; public string FileName; }
}
