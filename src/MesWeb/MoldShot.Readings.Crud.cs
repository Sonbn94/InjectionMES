using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Ghi nhận kiểm tra / PM, xác nhận, sửa số và quản trị đọc bộ đếm khuôn (tách từ MoldShot.Readings.cs).</summary>
    internal static partial class MoldShotApi
    {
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
