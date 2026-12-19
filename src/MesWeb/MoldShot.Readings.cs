using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Ghi nhận, kiểm tra độ lệch, cảnh báo và CRUD số đếm shot khuôn của MoldShotApi.</summary>
    internal static partial class MoldShotApi
    {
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
            public bool SerialQr;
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
            var r = Sql.Query("SELECT TOP (1) CounterValue, ReadAt, Id FROM dbo.MoldCounter WHERE MoldId = @k AND CounterValue IS NOT NULL AND ReadAt <= @t ORDER BY ReadAt DESC, Id DESC",
                              "@k", mold, "@t", before);
            return r.Rows.Count == 0 ? null : new[] { r.Rows[0][0], r.Rows[0][1], r.Rows[0][2] };
        }

        /// <summary>Mốc tháo shot / shot hỏng đầu tiên sau lần đọc cuối (đến @t, và >= @min nếu có).</summary>
        static DateTime? DetachAfter(int moldId, DateTime lastAt, int lastId, DateTime to, DateTime? minAt)
        {
            string sql = "SELECT TOP (1) ReadAt FROM dbo.MoldCounter " +
                "WHERE MoldId = @k AND Status <> 'Missing' AND CounterValue IS NULL " +
                "AND Reason IN (N'Khuôn tháo shot', N'Shot hỏng') " +
                "AND (ReadAt > @f OR (ReadAt = @f AND Id > @id)) AND ReadAt <= @t" +
                (minAt.HasValue ? " AND ReadAt >= @min" : "") +
                " ORDER BY ReadAt ASC, Id ASC";
            object o = minAt.HasValue
                ? Sql.Scalar(sql, "@k", moldId, "@f", lastAt, "@id", lastId, "@t", to, "@min", minAt.Value)
                : Sql.Scalar(sql, "@k", moldId, "@f", lastAt, "@id", lastId, "@t", to);
            return o == null || o is DBNull ? (DateTime?)null : (DateTime)o;
        }

        static long MachineShots(int machine, DateTime from, DateTime to)
        {
            object o = Sql.Scalar("SELECT SUM(CAST(ShotDelta AS bigint)) FROM dbo.Shot WHERE MachineId = @m AND Ts >= @f AND Ts < @t", "@m", machine, "@f", from, "@t", to);
            return o == null || o is DBNull ? 0 : Convert.ToInt64(o);
        }

        static bool Deviates(long dev, long baseShots) { return dev > 0 ? dev > Math.Max(DevPlusShots, DevPlusPercent * baseShots) : -dev > Math.Max(DevMinShots, DevPercent * baseShots); }

        static Pending PlanUnmount(Interval prev, DateTime t, long? value, bool reset)
        {
            var p = new Pending { MoldId = prev.MoldId, Kind = "Unmount", IntervalId = prev.Id, ReadAt = t, Value = value, Reset = reset };
            p.MachineId = Convert.ToInt32(Sql.Scalar("SELECT MachineId FROM dbo.MoldChange WHERE Id = @id", "@id", prev.Id));
            object mv = Sql.Scalar("SELECT TOP (1) CounterValue FROM dbo.MoldCounter WHERE IntervalId = @i AND MoldId = @k AND Kind = 'Mount' AND CounterValue IS NOT NULL ORDER BY Id DESC",
                                   "@i", prev.Id, "@k", prev.MoldId);
            p.MountValue = mv == null || mv is DBNull ? (long?)null : Convert.ToInt64(mv);
            p.MachineShots = MachineShots(p.MachineId.Value, prev.Start, t);
            var last = LastReading(prev.MoldId, t);
            long expShots = p.MachineShots.Value;
            if (last != null)
            {
                p.LastValue = Convert.ToInt64(last[0]); p.LastReadAt = last[1];
                DateTime? detachAt = DetachAfter(prev.MoldId, (DateTime)last[1], Convert.ToInt32(last[2]), t, prev.Start);
                if (detachAt.HasValue)
                    expShots = detachAt.Value > prev.Start ? MachineShots(p.MachineId.Value, prev.Start, detachAt.Value) : 0;
            }
            if (p.MountValue.HasValue) p.Expected = p.MountValue + expShots;
            else if (p.LastValue.HasValue && last[1] is DateTime && (DateTime)last[1] <= prev.Start) p.Expected = p.LastValue + expShots;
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
        static void Evaluate(Pending p, string what, bool bigOk = false)
        {
            if (!p.Value.HasValue) { p.Status = "Missing"; return; }
            // 03/12/2026: chặn đánh dấu về 0 khi số mới >= lần đọc trước; dòng về 0 luôn chờ Quản trị xác nhận
            if (p.Reset && p.LastValue.HasValue && p.Value >= p.LastValue)
                throw new ApiException(400, "Số đếm " + (what == "" ? "" : what + " ") + "(" + p.Value.Value.ToString("N0", Vi) + ") không nhỏ hơn lần đọc trước (" + p.LastValue.Value.ToString("N0", Vi) +
                                            " lúc " + Dt(p.LastReadAt) + ") – bộ đếm không về 0, bỏ đánh dấu \"Bộ đếm đã thay / về 0\".");
            if (p.Reset) { p.Status = "Pending"; if (string.IsNullOrWhiteSpace(p.Reason)) p.Reason = "Bộ đếm về 0"; return; }
            if (!p.Reset && p.LastValue.HasValue && p.Value < p.LastValue)
                throw new ApiException(400, "Số đếm " + (what == "" ? "" : what + " ") + "(" + p.Value.Value.ToString("N0", Vi) + ") nhỏ hơn lần đọc trước (" + p.LastValue.Value.ToString("N0", Vi) +
                                            " lúc " + Dt(p.LastReadAt) + "). Nếu bộ đếm đã thay / về 0 thì đánh dấu \"Bộ đếm đã thay / về 0\".");
            if (!p.Expected.HasValue) return;
            long dev = p.Deviation.Value;
            int big = SysSettings.Int("moldBigDevShots");
            if (!bigOk && big > 0 && Math.Abs(dev) >= big)
                throw new ApiException(400, "BIG_DEV:Số đếm " + (what == "" ? "" : what + " ") + p.Value.Value.ToString("N0", Vi) + " lệch " + (dev >= 0 ? "+" : "") + dev.ToString("N0", Vi) +
                    " so với ước tính " + p.Expected.Value.ToString("N0", Vi) + ". Kiểm tra lại có thừa / thiếu chữ số không. Số này đúng?");
            if (p.Kind == "Unmount" ? (p.MachineShots > 0 && Deviates(dev, p.MachineShots.Value)) : (dev > 0 ? dev > DevPlusShots : -dev > DevMinShots))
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
                string skipOld = SkipText(c.S("oldSkip", ""));
                if (skipOld != null)                                // khuôn tháo shot / shot hỏng: không cần số + ảnh
                {
                    var ps = PlanUnmount(prev, t, null, false);
                    ps.Status = "Confirmed"; ps.Reason = skipOld; ps.Note = Trim(c.S("note"), 300);
                    plan.Items.Add(ps);
                }
                else {
                if (!prev.NoCounter)
                {
                    if (!v.HasValue) throw new ApiException(400, "Nhập số đếm shot của khuôn tháo ra (" + prev.MoldName + ").");
                    if (string.IsNullOrEmpty(photo)) throw new ApiException(400, "Chụp ảnh bộ đếm của khuôn tháo ra (" + prev.MoldName + ").");
                }
                var p = PlanUnmount(prev, t, v, Flag(c, "oldReset"));
                p.Reason = Trim(c.S("oldReason"), 100); p.Note = Trim(c.S("note"), 300);
                p.QrOk = QrApi.Verify(c.S("oldQr"), prev.MoldId, prev.MoldName + " (khuôn tháo ra)");
                if (prev.NoCounter && !v.HasValue) { p.Reset = false; p.Status = "OK"; }
                else Evaluate(p, "khuôn tháo ra", Flag(c, "bigDevOk"));
                p.Photo = SavePhoto(photo, prev.MoldId, t, "T", c, machine);
                ReadOcr(c, "old", p);
                plan.Items.Add(p);
                }
            }
            if (newMold.HasValue)
            {
                var k = MoldInfo(newMold.Value);
                var p = new Pending { MoldId = newMold.Value, Kind = "Mount", MachineId = machine, ReadAt = t, Value = ParseCount(c.S("newValue"), "khuôn lắp vào"),
                                      Reset = Flag(c, "newReset"), Reason = Trim(c.S("newReason"), 100), Note = Trim(c.S("note"), 300) };
                string skipNew = SkipText(c.S("newSkip", ""));
                if (skipNew != null) { p.Value = null; p.Reset = false; p.Status = "Confirmed"; p.Reason = skipNew; plan.Items.Add(p); return plan; }
                var last = LastReading(newMold.Value, t);
                if (last != null) { p.LastValue = Convert.ToInt64(last[0]); p.LastReadAt = last[1]; p.Expected = p.LastValue; }
                p.QrOk = QrApi.Verify(c.S("newQr"), newMold.Value, k.Name + " (khuôn lắp vào)");
                // khuôn không có bộ đếm, không số, không ảnh: chỉ ghi khi có quét QR xác nhận
                if (k.NoCounter && !p.Value.HasValue) { if (string.IsNullOrEmpty(c.S("newPhoto")) && p.QrOk == null) return plan; p.Reset = false; p.Status = "OK"; }
                else Evaluate(p, "khuôn lắp vào", Flag(c, "bigDevOk"));
                p.Photo = SavePhoto(c.S("newPhoto"), newMold.Value, t, "L", c, machine);
                ReadOcr(c, "new", p);
                plan.Items.Add(p);
            }
            return plan;
        }

        /// <summary>Gọi SAU khi đã ghi MoldChange (id = dòng vừa tạo).</summary>
        internal static void Commit(SqlTx tx, ChangePlan plan, int changeId, string user)     // 03/12/2026: chạy trong giao dịch của AddMoldChange (SqlTx.None = không giao dịch)
        {
            foreach (var p in plan.Items)
            {
                if (p.Kind == "Mount") p.IntervalId = changeId;
                Insert(tx, p, changeId, user);
                // 02/12/2026: lắp/tháo có số đọc hoặc bỏ qua hợp lệ cũng tự đóng dòng Missing của khuôn
                if (p.Value.HasValue)
                    CloseMissing(tx, p.MoldId, p.ReadAt, "Tự đóng: đã nhập số đọc " + (p.Kind == "Mount" ? "lắp" : "tháo") + " lúc " + p.ReadAt.ToString("dd/MM/yyyy HH:mm"), user);
                else if (p.Reason == "Khuôn tháo shot" || p.Reason == "Shot hỏng")
                    CloseMissing(tx, p.MoldId, p.ReadAt, "Tự đóng: " + p.Reason + " lúc " + p.ReadAt.ToString("dd/MM/yyyy HH:mm"), user);
            }
        }

        // 02/12/2026: tự đóng dòng Missing trước hoặc tại thời điểm t khi đã có số đọc / lý do bỏ qua
        static int CloseMissing(SqlTx tx, int moldId, DateTime t, string note, string user)
        {
            return tx.Exec(
                "UPDATE dbo.MoldCounter SET Status = 'Confirmed', ConfirmedBy = @u, ConfirmedAt = SYSDATETIME(), " +
                "ConfirmNote = @n WHERE MoldId = @k AND Status = 'Missing' AND ReadAt <= @t",
                "@u", user, "@n", note, "@k", moldId, "@t", t);
        }

        /// <summary>Ghi lỗi giữa chừng: xóa ảnh đã lưu.</summary>
        internal static void Discard(ChangePlan plan)
        {
            foreach (var p in plan.Items)
                foreach (var f in new[] { p.Photo, p.Crop })
                    PhotoStore.Delete(f);
        }

        /// <summary>Xóa 1 dòng MoldChange: bỏ các số đọc tạo ra cùng lúc; số đọc lúc tháo của lần lắp này giữ lại (bỏ liên kết).</summary>
        internal static void OnChangeDeleted(SqlTx tx, int changeId)
        {
            if (!Installed()) return;
            tx.Exec("DELETE dbo.MoldCounter WHERE MoldChangeId = @id; UPDATE dbo.MoldCounter SET IntervalId = NULL WHERE IntervalId = @id;", "@id", changeId);
        }

        static void Insert(SqlTx tx, Pending p, int? changeId, string user)
        {
            bool qr = p.QrOk.HasValue && QrApi.HasVerifyColumn();
            object newId = tx.Scalar("INSERT dbo.MoldCounter (MoldId, Kind, MoldChangeId, IntervalId, MachineId, ReadAt, CounterValue, IsReset, MachineShots, ExpectedValue, Deviation, " +
                     "Status, Reason, PhotoFile, Note, CreatedBy" + (qr ? ", QrVerified" : "") + ") VALUES (@k, @kind, @c, @i, @m, @t, @v, @r, @ms, @e, @d, @s, @rs, @p, @n, @u" + (qr ? ", 1" : "") + "); SELECT CAST(SCOPE_IDENTITY() AS int);",
                     "@k", p.MoldId, "@kind", p.Kind, "@c", (object)changeId, "@i", (object)p.IntervalId, "@m", (object)p.MachineId, "@t", p.ReadAt,
                     "@v", (object)p.Value, "@r", p.Reset, "@ms", (object)p.MachineShots, "@e", (object)p.Expected, "@d", (object)p.Deviation,
                     "@s", p.Status, "@rs", (object)p.Reason, "@p", (object)p.Photo, "@n", (object)p.Note, "@u", user);
            if ((p.Serial != null || p.Crop != null || p.Geo != null || p.Glare != null) && HasOcrColumns() && newId != null && !(newId is DBNull))
                tx.Exec("UPDATE dbo.MoldCounter SET CounterSerial = @se, CropFile = @cf, Glare = @g, Sharp = @sh, Geo = @geo WHERE Id = @id",
                         "@se", (object)p.Serial, "@cf", (object)p.Crop, "@g", (object)p.Glare, "@sh", (object)p.Sharp, "@geo", (object)p.Geo, "@id", newId);
            if (HasSerialColumns() && p.SerialQr && !string.IsNullOrWhiteSpace(p.Serial) && newId != null && !(newId is DBNull))
            {
                try
                {
                    string ser = p.Serial.Trim().ToUpperInvariant();
                    if (System.Text.RegularExpressions.Regex.IsMatch(ser, @"^CSC[A-Z0-9]{4,}$"))
                    {
                        object curObj = tx.Scalar("SELECT CounterSerial FROM dbo.Mold WHERE MoldId = @k", "@k", p.MoldId);
                        string cur = curObj == null || curObj is DBNull ? null : Convert.ToString(curObj).Trim().ToUpperInvariant();
                        if (string.IsNullOrEmpty(cur))
                        {
                            object other = tx.Scalar("SELECT TOP (1) MoldId FROM dbo.Mold WHERE CounterSerial = @s AND MoldId <> @k", "@s", ser, "@k", p.MoldId);
                            if (other == null || other is DBNull)
                            {
                                int upd = tx.Exec("UPDATE dbo.Mold SET CounterSerial = @s, CounterSerialBy = @u, CounterSerialAt = SYSDATETIME() WHERE MoldId = @k AND CounterSerial IS NULL " +
                                    "AND NOT EXISTS (SELECT 1 FROM dbo.Mold x WITH (UPDLOCK, HOLDLOCK) WHERE x.CounterSerial = @s AND x.MoldId <> @k)",
                                    "@s", ser, "@u", user, "@k", p.MoldId);
                                if (upd == 0)
                                {
                                    object cur2 = tx.Scalar("SELECT CounterSerial FROM dbo.Mold WHERE MoldId = @k", "@k", p.MoldId);
                                    string s2 = cur2 == null || cur2 is DBNull ? "" : Convert.ToString(cur2).Trim().ToUpperInvariant();
                                    if (s2 != ser)   // khuôn khác vừa giữ serial này, hoặc khuôn này vừa được gắn serial khác
                                        tx.Exec("UPDATE dbo.MoldCounter SET SerialMismatch = 1 WHERE Id = @id", "@id", newId);
                                }
                            }
                            else
                                tx.Exec("UPDATE dbo.MoldCounter SET SerialMismatch = 1 WHERE Id = @id", "@id", newId);
                        }
                        else if (cur != ser)
                        {
                            tx.Exec("UPDATE dbo.MoldCounter SET SerialMismatch = 1 WHERE Id = @id", "@id", newId);
                        }
                    }
                }
                catch (Exception ex) { Program.Log("Shot khuôn: lỗi xử lý serial bộ đếm: " + ex.Message); }
            }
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

        static bool? _serialCols;
        /// <summary>Đã cài 115_SerialBoDemKhuon.sql (cột Mold.CounterSerial, MoldCounter.SerialMismatch).</summary>
        internal static bool HasSerialColumns()
        {
            if (_serialCols == true) return true;
            try { _serialCols = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldCounter', N'SerialMismatch')") is short; }
            catch { _serialCols = false; }
            return _serialCols.Value;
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
            p.SerialQr = c.S(key("SerialQr")) == "1";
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
                PhotoStore.Write(rel, data);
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

        /// <summary>"tháo" → "Khuôn tháo shot", "hỏng" → "Shot hỏng", khác → null (nhập số như thường).</summary>
        internal static string SkipText(string s) { return s == "tháo" ? "Khuôn tháo shot" : s == "hỏng" ? "Shot hỏng" : null; }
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

        /// <summary>Ảnh gửi lên dạng data URL JPEG (đã thu nhỏ trên điện thoại). Trả đường dẫn tương đối trong PhotoStore.Root, null nếu không có ảnh.</summary>
        static string SavePhoto(string dataUrl, int mold, DateTime t, string tag, Ctx c, int? machine)
        {
            if (string.IsNullOrEmpty(dataUrl)) return null;
            // Dấu thời gian làm bằng chứng (PhotoStore đóng 1 lần; lỗi đóng dấu → lưu ảnh gốc + ghi nhật ký)
            string stamp;
            try { stamp = StampText(c, mold, machine); } catch (Exception ex) { Program.Log("Shot khuôn: không lấy được nội dung dấu ảnh: " + ex.Message); stamp = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"); }
            return PhotoStore.Save(PhotoStore.BoDemShot, dataUrl, "K" + mold + "_" + tag, stamp, t);
        }

        // ================================================================== ca đêm: chốt cập nhật shot khuôn trước giờ chốt (28/11/2026)
        static void NightWindow(DateTime now, out DateTime ws, out DateTime dl)
        {
            dl = now.Date.AddHours(SysSettings.Int("moldNightDeadlineHour"));
            ws = now.Date.AddHours(SysSettings.Int("moldNightFromHour"));
            if (ws >= dl) ws = ws.AddDays(-1);                             // ca đêm bắt đầu hôm trước
        }

        // 03/12/2026: phần FROM/APPLY tính tổng shot (thật hoặc ước tính StdCycleSec) từ lần chụp có ảnh gần nhất (hoặc tháo shot/MountedSince) tới @t
        const string MoldShotsFromSql =
            "FROM dbo.vw_MoldShotStatus st " +
            "JOIN dbo.Machine m ON m.MachineId = st.MountedMachineId " +
            "LEFT JOIN dbo.Mold md ON md.MoldId = st.MoldId " +
            "OUTER APPLY (SELECT MAX(c.ReadAt) AS LastReadAt FROM dbo.MoldCounter c " +
            "WHERE c.MoldId = st.MoldId AND c.Status <> 'Missing' AND ((c.CounterValue IS NOT NULL AND c.PhotoFile IS NOT NULL) OR c.Reason IN (N'Khuôn tháo shot', N'Shot hỏng'))) lr " +
            "OUTER APPLY (SELECT MAX(c.ReadAt) AS DetachAt FROM dbo.MoldCounter c WHERE c.MoldId = st.MoldId AND c.Status <> 'Missing' AND c.Reason IN (N'Khuôn tháo shot', N'Shot hỏng')) td " +
            "CROSS APPLY (SELECT ISNULL(lr.LastReadAt, st.MountedSince) AS FromAt) f " +
            "OUTER APPLY (SELECT SUM(n.RealShots + n.EstShots) AS Shots, SUM(n.EstShots) AS EstShots FROM dbo.vw_MoldInterval i " +
            "CROSS APPLY (SELECT CASE WHEN i.StartTime > f.FromAt THEN i.StartTime ELSE f.FromAt END AS SegStart, " +
            "CASE WHEN i.EndTime IS NOT NULL AND i.EndTime < @t THEN i.EndTime ELSE @t END AS SegEnd) seg " +
            "CROSS APPLY (SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.MachineLive ml WHERE ml.MachineId = i.MachineId AND ml.ShotCount IS NOT NULL) THEN 1 ELSE 0 END AS HasShot) mch " +
            "CROSS APPLY (SELECT " +
            "CASE WHEN mch.HasShot = 1 THEN ISNULL((SELECT SUM(CAST(s.ShotDelta AS bigint)) FROM dbo.Shot s " +
            "WHERE s.MachineId = i.MachineId AND s.Ts >= seg.SegStart AND s.Ts < seg.SegEnd), 0) ELSE CAST(0 AS bigint) END AS RealShots, " +
            "CASE WHEN mch.HasShot = 0 AND md.StdCycleSec IS NOT NULL AND md.StdCycleSec > 0 AND seg.SegEnd > seg.SegStart " +
            "THEN CAST(FLOOR(CAST(DATEDIFF(second, seg.SegStart, seg.SegEnd) AS decimal(18,0)) / md.StdCycleSec) AS bigint) ELSE CAST(0 AS bigint) END AS EstShots) n " +
            "WHERE i.MoldId = st.MoldId AND i.StartTime < @t AND (i.EndTime IS NULL OR i.EndTime > f.FromAt) AND f.FromAt < @t) sh " +
            "WHERE st.Active = 1 AND st.NoCounter = 0 AND st.MountedMachineId IS NOT NULL AND f.FromAt IS NOT NULL " +
            "AND NOT (td.DetachAt IS NOT NULL AND td.DetachAt = lr.LastReadAt AND td.DetachAt >= ISNULL(st.MountedSince, td.DetachAt)) ";

        static DataTable NightMissingMolds(DateTime ws, DateTime dl, DateTime now)
        {
            if (SysSettings.Bool("holidaySkipNotify") && !WorkCalendar.IsWorkingAt(ws.AddMinutes(1))) return null;   // ca đêm nghỉ xưởng (vd. đêm Chủ nhật / Lễ)
            DateTime endAt = now < dl ? now : dl;
            int minShots = SysSettings.Int("moldNightMinShots");
            return Sql.Query(
                "SELECT st.MoldId, st.Code, st.Model, st.Item, st.MoldNo, st.MountedMachineId, m.Code AS Machine " +
                MoldShotsFromSql +
                "AND (st.MountedSince IS NULL OR st.MountedSince < @dl) " +
                "AND ISNULL(sh.Shots, 0) >= @min " +
                "ORDER BY m.Code",
                "@t", endAt, "@dl", dl, "@min", minShots);
        }

        static NotifyApi.Incident NightIncident(DataRow r, string prefix, string day, DateTime ws, DateTime dl)
        {
            int id = Convert.ToInt32(r["MoldId"]), machine = Convert.ToInt32(r["MountedMachineId"]);
            string name = r["Model"] is DBNull && r["Item"] is DBNull ? Convert.ToString(r["Code"])
                        : r["Model"] + " / " + r["Item"] + (r["MoldNo"] is DBNull ? "" : " #" + r["MoldNo"]);
            var i = new NotifyApi.Incident { Id = id, MachineId = machine, Key = prefix + id + "@" + day };
            i.Vars["khuon"] = name; i.Vars["may"] = Convert.ToString(r["Machine"]);
            i.Vars["tu_gio"] = ws.ToString("HH:mm"); i.Vars["han"] = dl.ToString("HH:mm");
            return i;
        }

        /// <summary>
        /// Mỗi khuôn đang lắp trên máy (có bộ đếm) đã chạy ≥ moldNightMinShots shot kể từ lần đọc có ảnh gần nhất (hoặc lúc lắp)
        /// đến min(hiện tại, giờ chốt) thì phải chụp lại trước giờ chốt ca đêm (mặc định 05:00). Quá giờ chốt (+ phút thêm của quy tắc)
        /// mà chưa chụp lại → sự cố "MOLD_NIGHT" (chuông + đẩy) đến hết 20:00 cùng ngày, đồng thời tạo 1 dòng "Thiếu số" / khuôn / ngày.
        /// </summary>
        internal static List<NotifyApi.Incident> DetectNightLate(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>();
            if (!Installed()) return list;
            DateTime now = DateTime.Now, ws, dl;
            NightWindow(now, out ws, out dl);
            if (now < dl.AddMinutes(rule.Thr) || now >= ws.AddDays(1)) return list;   // chưa quá giờ chốt / đã sang ca đêm mới
            var t = NightMissingMolds(ws, dl, now);
            if (t == null) return list;
            bool mark = SysSettings.Bool("moldNightMissing");
            int minShots = SysSettings.Int("moldNightMinShots");
            string day = dl.ToString("yyyyMMdd");
            foreach (DataRow r in t.Rows)
            {
                var i = NightIncident(r, "N", day, ws, dl);
                list.Add(i);
                if (!mark) continue;
                try
                {
                    string tag = "[NIGHT@" + day + "]";
                    // 02/12/2026: CHARINDEX thay LIKE vì [NIGHT@...] trong T-SQL bị hiểu nhầm là lớp ký tự [...]
                    if (Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.MoldCounter WHERE MoldId = @k AND Kind = 'Check' AND Status IN ('Missing', 'Confirmed') AND CHARINDEX(@n, Note) > 0",
                                                   "@k", i.Id, "@n", tag)) == 0)
                        Sql.Exec("INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, Reason, Note, CreatedBy) " +
                                 "VALUES (@k, 'Check', @m, @t, NULL, 'Missing', N'Ca đêm không cập nhật', @n, N'Hệ thống')",
                                 "@k", i.Id, "@m", i.MachineId.Value, "@t", ws,
                                 "@n", "Ca đêm " + ws.ToString("dd/MM") + "–" + dl.ToString("dd/MM") + ": máy đã chạy ≥ " + minShots + " shot từ lần chụp gần nhất, chưa chụp lại trước " + dl.ToString("HH:mm") + " " + tag);
                }
                catch (Exception ex) { Program.Log("Shot khuôn: không tạo được dòng Thiếu số ca đêm cho khuôn " + i.Id + " – " + ex.Message); }
            }
            return list;
        }

        /// <summary>Nhắc trước giờ chốt shot ca đêm MOLD_NIGHT_SOON (02/12/2026): chỉ báo trong [dl - Thr, dl), không tạo dòng Thiếu số.</summary>
        internal static List<NotifyApi.Incident> DetectNightSoon(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>();
            if (!Installed() || rule.Thr <= 0) return list;
            DateTime now = DateTime.Now, ws, dl;
            NightWindow(now, out ws, out dl);
            if (now < dl.AddMinutes(-rule.Thr) || now >= dl) return list;   // ngoài khung nhắc trước giờ chốt
            var t = NightMissingMolds(ws, dl, now);
            if (t == null) return list;
            string day = dl.ToString("yyyyMMdd");
            foreach (DataRow r in t.Rows) list.Add(NightIncident(r, "NS", day, ws, dl));
            return list;
        }

        // ================================================================== khuôn sắp over shot (02/12/2026)
        static string MoldDisp(DataRow r)
        {
            return r["Model"] is DBNull && r["Item"] is DBNull ? Convert.ToString(r["Code"])
                 : r["Model"] + " / " + r["Item"] + (r["MoldNo"] is DBNull ? "" : " #" + r["MoldNo"]);
        }

        /// <summary>Đọc danh sách khuôn đang lắp đạt ngưỡng phần trăm giới hạn shot kể từ lần chụp có số gần nhất.</summary>
        internal static DataTable ReadDueMolds(double thrPct, int limit, DateTime now)
        {
            // 02/12/2026: viết i.EndTime IS NOT NULL AND i.EndTime < @t để tránh ISNULL làm tròn @t về datetime2(0) khi ms < 500
            // Máy chưa từng gửi ShotCount (MachineLive.ShotCount IS NULL) → ước tính shot theo StdCycleSec
            return Sql.Query(
                "SELECT st.MoldId, st.Code, st.Model, st.Item, st.MoldNo, st.MountedMachineId, m.Code AS Machine, " +
                "f.FromAt, ISNULL(sh.Shots, 0) AS Shots, ISNULL(sh.EstShots, 0) AS EstShots " +
                MoldShotsFromSql +
                "AND ISNULL(sh.Shots, 0) * 100.0 >= @thr * @lim",
                "@t", now, "@thr", thrPct, "@lim", limit);
        }

        class NeedReadItem
        {
            public int MoldId, MachineId;
            public string Machine, Name, Kind, FromAt;
            public long? Shots;
            public int? Limit, Pct;
            public bool Est, Missing;
        }

        /// <summary>Danh sách khuôn cần nhập / chụp shot (dùng chung cho /needread và /summary).</summary>
        static List<NeedReadItem> NeedReadItems()
        {
            if (!Installed()) return new List<NeedReadItem>();
            var rules = NotifyApi.Load().Rules;
            DateTime now = DateTime.Now, ws, dl;
            var byMold = new Dictionary<int, NeedReadItem>();
            NotifyApi.Rule rNight;
            NightWindow(now, out ws, out dl);
            double soonMin = rules != null && rules.TryGetValue("MOLD_NIGHT_SOON", out rNight) ? rNight.Thr : 0;
            if (now >= dl.AddMinutes(-soonMin) && now < ws.AddDays(1))
            {
                DataTable tNight = NightMissingMolds(ws, dl, now);
                if (tNight != null)
                {
                    foreach (DataRow r in tNight.Rows)
                    {
                        int id = Convert.ToInt32(r["MoldId"]);
                        byMold[id] = new NeedReadItem
                        {
                            MoldId = id,
                            MachineId = Convert.ToInt32(r["MountedMachineId"]),
                            Machine = Convert.ToString(r["Machine"]),
                            Name = MoldDisp(r),
                            Kind = "night"
                        };
                    }
                }
            }
            DataTable tMiss = Sql.Query(
                "SELECT s.MoldId, s.Code, s.Model, s.Item, s.MoldNo, s.MountedMachineId, m.Code AS Machine " +
                "FROM dbo.vw_MoldShotStatus s JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId " +
                "WHERE s.Active = 1 AND s.NoCounter = 0 AND s.MountedMachineId IS NOT NULL AND s.MissingCount > 0");
            if (tMiss != null)
            {
                foreach (DataRow r in tMiss.Rows)
                {
                    int id = Convert.ToInt32(r["MoldId"]);
                    NeedReadItem cur;
                    if (byMold.TryGetValue(id, out cur)) { cur.Missing = true; continue; }
                    byMold[id] = new NeedReadItem
                    {
                        MoldId = id,
                        MachineId = Convert.ToInt32(r["MountedMachineId"]),
                        Machine = Convert.ToString(r["Machine"]),
                        Name = MoldDisp(r),
                        Kind = "night",
                        Missing = true
                    };
                }
            }
            var items = new List<NeedReadItem>(byMold.Values);
            items.Sort((a, b) =>
            {
                int cmp = string.Compare(a.Machine, b.Machine, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return items;
        }

        /// <summary>GET /api/moldcounter/summary: giữ nguyên 4 cột cũ + thêm số khuôn duy nhất cho menu/tổng quan (02/12/2026).</summary>
        static object Summary(Ctx c)
        {
            return Safe(() =>
            {
                DataTable dt = Sql.Query(
                    "SELECT SUM(CASE WHEN MaintLevel = 1 THEN 1 ELSE 0 END) AS Due, SUM(CASE WHEN MaintLevel = 2 THEN 1 ELSE 0 END) AS Overdue, " +
                    "SUM(PendingCount) AS Pending, SUM(CASE WHEN MissingCount > 0 THEN 1 ELSE 0 END) AS Missing FROM dbo.vw_MoldShotStatus WHERE Active = 1");
                int due = 0, overdue = 0, pending = 0, missing = 0;
                if (dt.Rows.Count > 0)
                {
                    DataRow r = dt.Rows[0];
                    due = r["Due"] == DBNull.Value ? 0 : Convert.ToInt32(r["Due"]);
                    overdue = r["Overdue"] == DBNull.Value ? 0 : Convert.ToInt32(r["Overdue"]);
                    pending = r["Pending"] == DBNull.Value ? 0 : Convert.ToInt32(r["Pending"]);
                    missing = r["Missing"] == DBNull.Value ? 0 : Convert.ToInt32(r["Missing"]);
                }
                var missingSet = new HashSet<int>();
                var pendingSet = new HashSet<int>();
                DataTable dm = Sql.Query("SELECT MoldId, MissingCount, PendingCount FROM dbo.vw_MoldShotStatus WHERE Active = 1 AND (MissingCount > 0 OR PendingCount > 0)");
                foreach (DataRow r in dm.Rows)
                {
                    int mid = Convert.ToInt32(r["MoldId"]);
                    if (r["MissingCount"] != DBNull.Value && Convert.ToInt32(r["MissingCount"]) > 0) missingSet.Add(mid);
                    if (r["PendingCount"] != DBNull.Value && Convert.ToInt32(r["PendingCount"]) > 0) pendingSet.Add(mid);
                }
                var needSet = new HashSet<int>();
                try { foreach (var x in NeedReadItems()) needSet.Add(x.MoldId); }
                catch (Exception ex) { Program.Log("[WARN] MoldShot: lỗi tính danh sách khuôn chờ nhập shot – " + ex.Message); }
                var entrySet = new HashSet<int>(needSet);
                entrySet.UnionWith(missingSet);
                var actionSet = new HashSet<int>(entrySet);
                actionSet.UnionWith(pendingSet);
                return new[]
                {
                    Json.Obj("Due", due, "Overdue", overdue, "Pending", pending, "Missing", missing,
                             "PendingMolds", pendingSet.Count, "NeedRead", needSet.Count,
                             "EntryMolds", entrySet.Count, "ActionMolds", actionSet.Count)
                };
            });
        }

        /// <summary>GET /api/moldcounter/needread: khuôn thiếu ảnh chốt ca đêm hoặc có dòng Thiếu số để cảnh báo trên Tổng quan.</summary>
        static object NeedRead(Ctx c)
        {
            return Safe(() =>
            {
                var res = new List<object>();
                foreach (var x in NeedReadItems())
                {
                    var pairs = new List<object>
                    {
                        "moldId", x.MoldId, "machineId", x.MachineId, "machine", x.Machine, "name", x.Name,
                        "kind", x.Kind, "shots", x.Shots, "limit", x.Limit, "pct", x.Pct, "fromAt", x.FromAt
                    };
                    if (x.Est) { pairs.Add("est"); pairs.Add(true); }
                    if (x.Missing) { pairs.Add("missing"); pairs.Add(true); }
                    res.Add(Json.Obj(pairs.ToArray()));
                }
                return res;
            });
        }

        /// <summary>GET /api/moldcounter/overshot: khuôn sắp over shot (đạt ≥ ngưỡng % MOLD_DAY của moldReadLimitShots) để hiện trên Tổng quan.</summary>
        static object OverShot(Ctx c)
        {
            return Safe(() =>
            {
                var res = new List<object>();
                if (!Installed()) return res;
                var rules = NotifyApi.Load().Rules;
                NotifyApi.Rule rDay;
                double thr = rules != null && rules.TryGetValue("MOLD_DAY", out rDay) ? rDay.Thr : 0;
                int limit = SysSettings.Int("moldReadLimitShots");
                if (limit <= 0 || thr <= 0) return res;
                DataTable t = ReadDueMolds(thr, limit, DateTime.Now);
                var items = new List<NeedReadItem>();
                foreach (DataRow r in t.Rows)
                {
                    long shots = Convert.ToInt64(r["Shots"]);
                    items.Add(new NeedReadItem
                    {
                        MoldId = Convert.ToInt32(r["MoldId"]),
                        MachineId = Convert.ToInt32(r["MountedMachineId"]),
                        Machine = Convert.ToString(r["Machine"]),
                        Name = MoldDisp(r),
                        Shots = shots,
                        Limit = limit,
                        Pct = (int)Math.Round(shots * 100.0 / limit),
                        FromAt = ((DateTime)r["FromAt"]).ToString("HH:mm dd/MM"),
                        Est = Convert.ToInt64(r["EstShots"]) > 0
                    });
                }
                items.Sort((a, b) =>
                {
                    int k = string.Compare(a.Machine, b.Machine, StringComparison.OrdinalIgnoreCase);
                    return k != 0 ? k : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
                foreach (var x in items)
                {
                    res.Add(Json.Obj(
                        "moldId", x.MoldId, "machineId", x.MachineId, "machine", x.Machine, "name", x.Name,
                        "shots", x.Shots, "limit", x.Limit, "pct", x.Pct, "fromAt", x.FromAt, "est", x.Est));
                }
                return res;
            });
        }

        /// <summary>
        /// Cộng tổng ShotDelta của mỗi khuôn đang lắp (Active = 1, NoCounter = 0) trên mọi máy đã lắp từ lần đọc bộ đếm có số + ảnh gần nhất
        /// (hoặc lúc lắp MountedSince nếu chưa có số đọc) đến hiện tại; đạt ≥ rule.Thr % của moldReadLimitShots → báo sự cố MOLD_DAY, tự đóng khi có số đọc mới.
        /// </summary>
        internal static List<NotifyApi.Incident> DetectMoldDay(NotifyApi.Rule rule)
        {
            var list = new List<NotifyApi.Incident>();
            int limit = SysSettings.Int("moldReadLimitShots");
            if (!Installed() || limit <= 0 || rule.Thr <= 0) return list;
            DateTime now = DateTime.Now;
            string limStr = NotifyApi.Num(limit);
            DataTable t = ReadDueMolds(rule.Thr, limit, now);
            foreach (DataRow r in t.Rows)
            {
                int id = Convert.ToInt32(r["MoldId"]), machineId = Convert.ToInt32(r["MountedMachineId"]);
                if (rule.Machines != null && rule.Machines.Count > 0 && !rule.Machines.Contains(machineId)) continue;
                DateTime fromAt = (DateTime)r["FromAt"];
                long shots = Convert.ToInt64(r["Shots"]);
                bool est = Convert.ToInt64(r["EstShots"]) > 0;
                string name = MoldDisp(r);
                string mc = Convert.ToString(r["Machine"]);
                var i = new NotifyApi.Incident { Id = id, MachineId = machineId, Key = "MR@" + id + "@" + fromAt.ToString("yyyyMMddHHmmss") };
                i.Vars["khuon"] = name;
                i.Vars["shot"] = NotifyApi.Num(shots);
                i.Vars["gioi_han"] = limStr;
                i.Vars["pt"] = Math.Round(shots * 100.0 / limit).ToString("0");
                i.Vars["uoc_tinh"] = est ? " (ước tính – máy chưa kết nối)" : "";
                i.Vars["tu_luc"] = fromAt.ToString("HH:mm dd/MM");
                i.Vars["may"] = mc;
                i.Vars["tren_may"] = string.IsNullOrEmpty(mc) ? "" : " – đang lắp " + mc;
                list.Add(i);
            }
            return list;
        }

        // ================================================================== đọc kiểm tra / bảo dưỡng / xác nhận
        /// <summary>POST /api/moldshot/reading { moldId, kind: Check|Maint, value, photo, reset, reason, note, readAt }</summary>
        static object AddReading(Ctx c)
        {
            if (!Installed()) throw new ApiException(503, "Chưa cài Database\\20_ShotKhuon.sql.");
            int mold = c.NeedInt("moldId");
            string kind = c.S("kind", "Check") == "Maint" ? "Maint" : "Check";
            DateTime t;
            if (!DateTime.TryParse(c.S("readAt", ""), CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) t = DateTime.Now;
            t = new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
            if (t > DateTime.Now.AddMinutes(10)) throw new ApiException(400, "Thời điểm không được ở tương lai.");
            var k = MoldInfo(mold);
            // 28/11/2026: "Khuôn tháo shot" / "Shot hỏng" – không cần số, không cần ảnh; ghi 1 dòng đã xác nhận (tính là đã cập nhật ca đêm, đóng các dòng Thiếu số)
            string skip = SkipText(c.S("skip", ""));
            if (skip != null)
            {
                var sp = new Pending { MoldId = mold, Kind = "Check", ReadAt = t, Value = null, Status = "Confirmed", Reason = skip, Note = Trim(c.S("note"), 300) };
                Insert(SqlTx.None, sp, null, c.Session.UserName);
                int closedSkip = CloseMissing(SqlTx.None, mold, t, "Tự đóng: " + skip + " lúc " + t.ToString("dd/MM/yyyy HH:mm"), c.Session.UserName);
                c.Audit("Đọc bộ đếm khuôn", k.Name + ": " + skip);
                return Json.Obj("ok", true, "status", "Confirmed", "deviation", null, "expected", null, "closedMissing", closedSkip);
            }
            var p = new Pending { MoldId = mold, Kind = kind, ReadAt = t, Value = ParseCount(c.S("value"), ""), Reset = Flag(c, "reset"),
                                  Reason = Trim(c.S("reason"), 100), Note = Trim(c.S("note"), 300) };
            if (!p.Value.HasValue && !(kind == "Maint" && k.NoCounter)) throw new ApiException(400, "Nhập số đếm shot.");
            if (!k.NoCounter && string.IsNullOrEmpty(c.S("photo"))) throw new ApiException(400, "Chụp ảnh bộ đếm.");
            p.QrOk = QrApi.Verify(c.S("qr"), mold, k.Name);
            var last = LastReading(mold, t);
            if (last != null)
            {
                p.LastValue = Convert.ToInt64(last[0]); p.LastReadAt = last[1];
                DateTime from = (DateTime)last[1];
                DateTime? detachAt = DetachAfter(mold, from, Convert.ToInt32(last[2]), t, null);
                DateTime to = detachAt.HasValue ? detachAt.Value : t;
                // dự kiến = lần đọc trước + shot máy đếm trên khuôn này từ đó đến nay (dừng ở mốc tháo/hỏng nếu có)
                if (to > from)
                {
                    object est = Sql.Scalar(
                        "SELECT SUM(n.Shots) FROM dbo.vw_MoldInterval i CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh " +
                        "WHERE sh.MachineId = i.MachineId AND sh.Ts >= CASE WHEN i.StartTime > @f THEN i.StartTime ELSE @f END AND sh.Ts < CASE WHEN ISNULL(i.EndTime, @t) < @t THEN i.EndTime ELSE @t END) n " +
                        "WHERE i.MoldId = @k AND i.StartTime < @t AND ISNULL(i.EndTime, '99991231') > @f", "@k", mold, "@f", from, "@t", to);
                    p.MachineShots = est == null || est is DBNull ? 0 : Convert.ToInt64(est);
                }
                else p.MachineShots = 0;
                p.Expected = p.LastValue + p.MachineShots;
            }
            if (!p.Value.HasValue) p.Reset = false;
            if (p.Value.HasValue) Evaluate(p, "", Flag(c, "bigDevOk"));
            // 03/12/2026: dòng đánh dấu về 0 không được tự hạ về OK
            if (p.Status == "Pending" && !p.Reset && kind == "Check" && p.MachineShots > 0 && !Deviates(p.Deviation ?? 0, p.MachineShots.Value)) p.Status = "OK";
            if (kind == "Maint" && p.Status == "Missing") p.Status = "OK";
            p.Photo = SavePhoto(c.S("photo"), mold, t, kind == "Maint" ? "B" : "K", c, null);
            ReadOcr(c, "", p);
            try { Insert(SqlTx.None, p, null, c.Session.UserName); }
            catch { Discard(new ChangePlan { Items = { p } }); throw; }
            // 21/11/2026: đã có số đọc mới (hoặc ghi bảo dưỡng) → các lần lắp / tháo trước đó "thiếu số" không còn chờ nhập nữa
            int closed = 0;
            if (p.Value.HasValue || kind == "Maint")
                closed = CloseMissing(SqlTx.None, mold, t, "Tự đóng: đã nhập số " + (kind == "Maint" ? "PM" : "đọc kiểm tra") + " lúc " + t.ToString("dd/MM/yyyy HH:mm"), c.Session.UserName);
            c.Audit(kind == "Maint" ? "PM khuôn" : "Đọc bộ đếm khuôn",
                    k.Name + ": " + (p.Value.HasValue ? p.Value.Value.ToString("N0", Vi) : "–") + (p.Status == "Pending" ? " (lệch " + p.Deviation + ")" : ""));
            return Json.Obj("ok", true, "status", p.Status, "deviation", p.Deviation, "expected", p.Expected, "closedMissing", closed);
        }

        static object Confirm(Ctx c)
        {
            int id = c.RInt("id");
            // 03/12/2026: dòng bộ đếm về 0 chỉ Quản trị mới được xác nhận
            var dt = Sql.Query("SELECT MoldId, ReadAt, IsReset, Status, CounterValue FROM dbo.MoldCounter WHERE Id = @id", "@id", id);
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không có dòng chờ xác nhận này.");
            string st = dt.Rows[0]["Status"] as string;
            if (st != "Pending" && st != "Missing") throw new ApiException(404, "Không có dòng chờ xác nhận này.");
            bool isReset = (bool)dt.Rows[0]["IsReset"];
            if (isReset && c.Session.Role < Role.Admin)
                throw new ApiException(403, "Bộ đếm về 0 chỉ Quản trị xác nhận.");

            int moldId = Convert.ToInt32(dt.Rows[0]["MoldId"]);
            DateTime readAt = (DateTime)dt.Rows[0]["ReadAt"];
            long? curVal = dt.Rows[0]["CounterValue"] is DBNull ? (long?)null : Convert.ToInt64(dt.Rows[0]["CounterValue"]);
            long? newVal = ParseCount(c.S("value"), "");
            if (!curVal.HasValue && isReset && !newVal.HasValue)
                throw new ApiException(400, "Nhập số đếm shot (dòng bộ đếm về 0 chưa có số).");
            string reason = Trim(c.S("reason"), 100);
            const string WrongPrev = "Lần đọc trước ghi nhầm";
            bool wrongPrev = isReset && string.Equals(reason, WrongPrev);
            if (wrongPrev)
            {
                string prevAudit = null;
                Sql.Tx(tx =>
                {
                    if (!curVal.HasValue && newVal.HasValue)
                    {
                        ApplyValueEdit(tx, id, newVal.Value, "nhập khi xác nhận", c.Session.UserName, null);
                        curVal = newVal;
                    }
                    if (curVal.HasValue)
                    {
                        var prev = tx.Query(
                            "SELECT TOP (1) Id, CounterValue FROM dbo.MoldCounter " +
                            "WHERE MoldId = @k AND CounterValue IS NOT NULL AND Id <> @id " +
                            "AND (ReadAt < @t OR (ReadAt = @t AND Id < @id)) ORDER BY ReadAt DESC, Id DESC",
                            "@k", moldId, "@id", id, "@t", readAt);
                        if (prev.Rows.Count > 0)
                        {
                            int prevId = Convert.ToInt32(prev.Rows[0]["Id"]);
                            long prevVal = Convert.ToInt64(prev.Rows[0]["CounterValue"]);
                            if (curVal.Value < prevVal)
                            {
                                int nPrev = tx.Exec(
                                    "UPDATE dbo.MoldCounter SET CounterValue = NULL, Deviation = NULL, " +
                                    "Note = RIGHT(ISNULL(Note + N' · ', N'') + @n, 300) WHERE Id = @p AND CounterValue = @old",
                                    "@n", "Số sai " + prevVal.ToString("N0", Vi) + " – bỏ khỏi tính shot (xác nhận #" + id + ", " + c.Session.UserName + ")",
                                    "@p", prevId, "@old", prevVal);
                                if (nPrev == 0) throw new ApiException(409, "Dòng đã bị thay đổi, tải lại rồi thử lại.");
                                prevAudit = "bỏ số sai #" + prevId + " = " + prevVal;
                            }
                        }
                    }
                    int nWrong = tx.Exec(
                        "UPDATE dbo.MoldCounter SET Status = 'Confirmed', IsReset = 0, Reason = @r, " +
                        "ConfirmedBy = @u, ConfirmedAt = SYSDATETIME(), ConfirmNote = @n " +
                        "WHERE Id = @id AND Status IN ('Pending', 'Missing')",
                        "@r", WrongPrev, "@u", c.Session.UserName, "@n", (object)Trim(c.S("note"), 300), "@id", id);
                    if (nWrong == 0) throw new ApiException(404, "Không có dòng chờ xác nhận này.");
                });
                c.Audit("Xác nhận số đếm khuôn", "#" + id + " lần đọc trước ghi nhầm" +
                    (prevAudit != null ? " (" + prevAudit + ")" : "") +
                    (string.IsNullOrWhiteSpace(c.S("note")) ? "" : " " + c.S("note")));
                return null;
            }

            long? newStamp = null;
            string stampSrc = "Manual";
            bool checkStamp = isReset && MoldStampApi.Installed();
            if (checkStamp)
            {
                string stampRaw = c.S("stamp");
                if (!string.IsNullOrWhiteSpace(stampRaw))
                {
                    string clean = stampRaw.Replace(".", "").Replace(",", "").Replace(" ", "").Trim();
                    long sv;
                    if (!long.TryParse(clean, NumberStyles.None, CultureInfo.InvariantCulture, out sv) || sv < 1 || sv > 99999999L)
                        throw new ApiException(400, "Số đục phải là số nguyên từ 1 đến 99.999.999.");
                    newStamp = sv;
                    string srcRaw = (c.S("stampSrc") ?? "").Trim();
                    stampSrc = string.Equals(srcRaw, "OCR", StringComparison.OrdinalIgnoreCase) ? "OCR" : "Manual";
                }
                else
                {
                    var hasStamp = Sql.Scalar("SELECT TOP (1) Id FROM dbo.MoldStamp WHERE CounterId = @id", "@id", id);
                    if (hasStamp == null || hasStamp is DBNull)
                        throw new ApiException(400, "Nhập số đục của bộ đếm cũ trước khi xác nhận bộ đếm về 0.");
                }
            }

            if (!curVal.HasValue && newVal.HasValue)
            {
                ApplyValueEdit(id, newVal.Value, "nhập khi xác nhận", c.Session.UserName, null);
                curVal = newVal;
            }

            int n = Sql.Exec("UPDATE dbo.MoldCounter SET Status = 'Confirmed', ConfirmedBy = @u, ConfirmedAt = SYSDATETIME(), ConfirmNote = @n, " +
                             "Reason = ISNULL(@r, Reason) WHERE Id = @id AND Status IN ('Pending', 'Missing')",
                             "@u", c.Session.UserName, "@n", (object)Trim(c.S("note"), 300), "@r", (object)reason, "@id", id);
            if (n == 0) throw new ApiException(404, "Không có dòng chờ xác nhận này.");

            if (newStamp.HasValue)
            {
                try
                {
                    Sql.Exec(
                        "IF NOT EXISTS (SELECT 1 FROM dbo.MoldStamp WHERE MoldId = @k AND StampValue = @v) " +
                        "INSERT dbo.MoldStamp (MoldId, StampValue, StampedAt, CounterId, Source, CreatedBy) " +
                        "VALUES (@k, @v, @at, @cid, @src, @u)",
                        "@k", moldId, "@v", newStamp.Value, "@at", readAt,
                        "@cid", id, "@src", stampSrc, "@u", c.Session.UserName);
                }
                catch (Exception ex)
                {
                    MoldStampApi.Recalc(moldId);
                    throw new ApiException(500, "Đã xác nhận bộ đếm nhưng lưu số đục lỗi: " + ex.Message);
                }
                MoldStampApi.Recalc(moldId);
            }
            c.Audit("Xác nhận số đếm khuôn", "#" + id + " " + c.S("note", ""));
            return null;
        }

        /// <summary>Xóa số đọc ghi nhầm (ảnh giữ lại tới khi hết hạn lưu). Số đọc gắn với lần lắp / tháo: xóa dòng thay khuôn đó ở trang Thay khuôn.</summary>
        static object DeleteReading(Ctx c)
        {
            int id = c.RInt("id");
            var r = Sql.Query("SELECT Kind, MoldId, CounterValue FROM dbo.MoldCounter WHERE Id = @id", "@id", id);
            if (r.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy.");
            string kind = Convert.ToString(r.Rows[0][0]);
            if ((kind == "Mount" || kind == "Unmount") && c.Session.Role < Role.Engineer)
                throw new ApiException(403, "Số đọc lúc lắp / tháo khuôn: chỉ Kỹ thuật trở lên được xóa (hoặc xóa dòng thay khuôn).");
            Sql.Exec("DELETE dbo.MoldCounter WHERE Id = @id", "@id", id);
            c.Audit("Xóa số đếm khuôn", "#" + id + " " + kind + " khuôn " + r.Rows[0][1] + " = " + r.Rows[0][2]);
            return null;
        }

        /// <summary>Quản trị sửa số đếm bộ đếm khuôn bị ghi sai (giữ nguyên Status/IsReset, kiểm tra biên trước/sau).</summary>
        static object EditReadingValue(Ctx c)
        {
            int id = c.RInt("id");
            long? v = ParseCount(c.S("value"), "mới");
            if (!v.HasValue) throw new ApiException(400, "Nhập số đếm đúng.");

            string reason = Trim(c.S("reason"), 200);
            if (string.IsNullOrEmpty(reason)) throw new ApiException(400, "Nhập lý do sửa số.");

            string audit = ApplyValueEdit(id, v.Value, reason, c.Session.UserName, null);
            c.Audit("Sửa số đếm khuôn", audit);
            return null;
        }

        static string ApplyValueEdit(int id, long v, string reason, string user, long? upperBound)
        {
            return ApplyValueEdit(SqlTx.None, id, v, reason, user, upperBound);
        }

        static string ApplyValueEdit(SqlTx tx, int id, long v, string reason, string user, long? upperBound)
        {
            var dt = tx.Query("SELECT MoldId, Kind, ReadAt, CounterValue, IsReset, ExpectedValue, IntervalId FROM dbo.MoldCounter WHERE Id = @id", "@id", id);
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy.");

            var row = dt.Rows[0];
            long? old = row["CounterValue"] is DBNull ? (long?)null : Convert.ToInt64(row["CounterValue"]);
            if (old.HasValue && v == old.Value) throw new ApiException(400, "Số mới trùng số cũ.");

            int moldId = Convert.ToInt32(row["MoldId"]);
            string kind = Convert.ToString(row["Kind"]);
            DateTime readAt = (DateTime)row["ReadAt"];
            bool isReset = (bool)row["IsReset"];
            int? intervalId = row["IntervalId"] is DBNull ? (int?)null : Convert.ToInt32(row["IntervalId"]);

            if (!isReset)
            {
                var prev = tx.Query(
                    "SELECT TOP (1) CounterValue, ReadAt FROM dbo.MoldCounter " +
                    "WHERE MoldId = @k AND CounterValue IS NOT NULL AND Id <> @id " +
                    "AND (ReadAt < @t OR (ReadAt = @t AND Id < @id)) ORDER BY ReadAt DESC, Id DESC",
                    "@k", moldId, "@id", id, "@t", readAt);
                if (prev.Rows.Count > 0)
                {
                    long pv = Convert.ToInt64(prev.Rows[0][0]);
                    if (v < pv)
                        throw new ApiException(400, "Số mới (" + v.ToString("N0", Vi) + ") nhỏ hơn lần đọc trước (" + pv.ToString("N0", Vi) + " lúc " + Dt(prev.Rows[0][1]) + ").");
                }
            }

            if (upperBound.HasValue)
            {
                if (v > upperBound.Value)
                    throw new ApiException(400, "Số mới (" + v.ToString("N0", Vi) + ") lớn hơn giới hạn (" + upperBound.Value.ToString("N0", Vi) + ").");
            }
            else
            {
                var next = tx.Query(
                    "SELECT TOP (1) CounterValue, ReadAt, IsReset FROM dbo.MoldCounter " +
                    "WHERE MoldId = @k AND CounterValue IS NOT NULL AND Id <> @id " +
                    "AND (ReadAt > @t OR (ReadAt = @t AND Id > @id)) ORDER BY ReadAt ASC, Id ASC",
                    "@k", moldId, "@id", id, "@t", readAt);
                if (next.Rows.Count > 0 && !(bool)next.Rows[0][2])
                {
                    long nv = Convert.ToInt64(next.Rows[0][0]);
                    if (v > nv)
                        throw new ApiException(400, "Số mới (" + v.ToString("N0", Vi) + ") lớn hơn lần đọc sau (" + nv.ToString("N0", Vi) + " lúc " + Dt(next.Rows[0][1]) + ").");
                }
            }

            string note = old.HasValue
                ? "Sửa số " + old.Value.ToString("N0", Vi) + " → " + v.ToString("N0", Vi) + " (" + user + "): " + reason
                : "Nhập số " + v.ToString("N0", Vi) + " (" + user + "): " + reason;
            string updateSql = "UPDATE dbo.MoldCounter SET CounterValue = @v, " +
                "Deviation = CASE WHEN ExpectedValue IS NULL THEN Deviation ELSE @v - ExpectedValue END, " +
                "Note = RIGHT(ISNULL(Note + N' · ', N'') + @n, 300) " +
                "WHERE Id = @id AND " + (old.HasValue ? "CounterValue = @old" : "CounterValue IS NULL");
            int n = old.HasValue
                ? tx.Exec(updateSql, "@v", v, "@n", note, "@id", id, "@old", old.Value)
                : tx.Exec(updateSql, "@v", v, "@n", note, "@id", id);
            if (n == 0) throw new ApiException(409, "Dòng đã bị thay đổi, tải lại rồi thử lại.");

            int cnt = 0;
            // 19/12/2026: sửa số một lần đọc → dời ExpectedValue/Deviation của các lần đọc sau phụ thuộc vào mốc này (không đổi Status)
            if (old.HasValue && !isReset)
            {
                long delta = v - old.Value;
                var shiftIds = new List<int>();
                var nxt = tx.Query(
                    "SELECT TOP (1) Id, Kind FROM dbo.MoldCounter WHERE MoldId = @k AND CounterValue IS NOT NULL AND Id <> @id " +
                    "AND (ReadAt > @t OR (ReadAt = @t AND Id > @id)) ORDER BY ReadAt ASC, Id ASC",
                    "@k", moldId, "@id", id, "@t", readAt);
                if (nxt.Rows.Count > 0 && Convert.ToString(nxt.Rows[0]["Kind"]) != "Unmount")
                    shiftIds.Add(Convert.ToInt32(nxt.Rows[0]["Id"]));
                if (kind == "Mount" && intervalId.HasValue)
                {
                    var unmounts = tx.Query(
                        "SELECT Id FROM dbo.MoldCounter WHERE Kind = 'Unmount' AND IntervalId = @iv AND MoldId = @k AND Id <> @id",
                        "@iv", intervalId.Value, "@k", moldId, "@id", id);
                    foreach (DataRow ur in unmounts.Rows)
                    {
                        int uid = Convert.ToInt32(ur["Id"]);
                        if (!shiftIds.Contains(uid)) shiftIds.Add(uid);
                    }
                }
                foreach (int x in shiftIds)
                {
                    cnt += tx.Exec(
                        "UPDATE dbo.MoldCounter SET ExpectedValue = ExpectedValue + @d, Deviation = CounterValue - (ExpectedValue + @d) " +
                        "WHERE Id = @x AND ExpectedValue IS NOT NULL AND IsReset = 0 AND CounterValue IS NOT NULL",
                        "@d", delta, "@x", x);
                }
            }

            return "#" + id + " " + kind + " khuôn " + moldId + ": " + (old.HasValue ? old.Value.ToString(CultureInfo.InvariantCulture) : "–") + " → " + v + " – " + reason +
                (cnt > 0 ? " · tính lại ước tính " + cnt + " lần đọc sau" : "");
        }
    }
}
