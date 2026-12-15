using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Quản lý lịch sử số đục trên khuôn (dbo.MoldStamp) và đồng bộ tổng vào dbo.Mold.ShotOffset (15/12/2026).</summary>
    internal static class MoldStampApi
    {
        static readonly CultureInfo Vi = new CultureInfo("vi-VN");
        static bool? _installed;
        static DateTime _checked;

        internal static bool Installed()
        {
            if (_installed == true || (_installed.HasValue && (DateTime.Now - _checked).TotalSeconds < 60)) return _installed.Value;
            try { _installed = Sql.Scalar("SELECT OBJECT_ID(N'dbo.MoldStamp')") is int; }
            catch { _installed = false; }
            _checked = DateTime.Now;
            return _installed.Value;
        }

        static void RequireInstalled()
        {
            if (!Installed()) throw new ApiException(503, "Chưa cài Database\\109_SoDucKhuon.sql.");
        }

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/moldstamp/{mold}", Role.Viewer, List);
            w.Map("POST", "/api/moldstamp", Role.Supervisor, Add);
            w.Map("DELETE", "/api/moldstamp/{id}", Role.Admin, Delete);
        }

        static long ParseStampValue(string raw)
        {
            string clean = (raw ?? "").Replace(".", "").Replace(",", "").Replace(" ", "").Trim();
            long v;
            if (!long.TryParse(clean, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v < 1 || v > 99999999L)
                throw new ApiException(400, "Số đục phải là số nguyên từ 1 đến 99.999.999.");
            return v;
        }

        static object List(Ctx c)
        {
            RequireInstalled();
            int mold = c.RInt("mold");
            var m = Sql.Query("SELECT ShotOffset, ShotOffsetAt FROM dbo.Mold WHERE MoldId = @k", "@k", mold);
            if (m.Rows.Count == 0) throw new ApiException(404, "Khuôn không tồn tại.");
            object offset = m.Rows[0]["ShotOffset"] is DBNull ? null : (object)Convert.ToInt64(m.Rows[0]["ShotOffset"]);
            object offsetAt = m.Rows[0]["ShotOffsetAt"] is DateTime
                ? ((DateTime)m.Rows[0]["ShotOffsetAt"]).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)
                : null;

            var dt = Sql.Query(
                "SELECT Id, StampValue, StampedAt, Source, CounterId, Note, CreatedBy " +
                "FROM dbo.MoldStamp WHERE MoldId = @k " +
                "ORDER BY CASE WHEN StampedAt IS NULL THEN 0 ELSE 1 END, StampedAt ASC, Id ASC",
                "@k", mold);
            var stamps = new List<object>(dt.Rows.Count);
            long total = 0;
            foreach (DataRow r in dt.Rows)
            {
                long val = Convert.ToInt64(r["StampValue"]);
                total += val;
                stamps.Add(Json.Obj(
                    "id", Convert.ToInt32(r["Id"]),
                    "value", val,
                    "stampedAt", r["StampedAt"] is DateTime ? ((DateTime)r["StampedAt"]).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture) : null,
                    "source", Convert.ToString(r["Source"]),
                    "counterId", r["CounterId"] is DBNull ? null : (object)Convert.ToInt32(r["CounterId"]),
                    "note", r["Note"] is DBNull ? null : Convert.ToString(r["Note"]),
                    "createdBy", r["CreatedBy"] is DBNull ? null : Convert.ToString(r["CreatedBy"])));
            }
            return Json.Obj("stamps", stamps, "total", total, "offset", offset, "offsetAt", offsetAt);
        }

        static object Add(Ctx c)
        {
            RequireInstalled();
            int moldId = c.NeedInt("moldId");
            var mName = Sql.Scalar("SELECT " + Api.MoldNameSqlPublic + " FROM dbo.Mold md WHERE md.MoldId = @k", "@k", moldId);
            if (mName == null || mName is DBNull) throw new ApiException(400, "Khuôn không tồn tại.");
            string moldName = Convert.ToString(mName);

            long val = ParseStampValue(c.Need("value"));

            DateTime? stampedAt = null;
            string sa = c.S("stampedAt");
            if (!string.IsNullOrWhiteSpace(sa))
            {
                DateTime dt;
                if (!DateTime.TryParse(sa.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    throw new ApiException(400, "Thời điểm số đục không hợp lệ.");
                stampedAt = new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0);
            }

            int? counterId = null;
            string cs = c.S("counterId");
            if (!string.IsNullOrWhiteSpace(cs))
            {
                int cid = Ctx.ParseInt(cs, "counterId");
                var cr = Sql.Query("SELECT MoldId, IsReset, ReadAt FROM dbo.MoldCounter WHERE Id = @id", "@id", cid);
                if (cr.Rows.Count == 0 || Convert.ToInt32(cr.Rows[0]["MoldId"]) != moldId || !Convert.ToBoolean(cr.Rows[0]["IsReset"]))
                    throw new ApiException(400, "Dòng bộ đếm liên kết không hợp lệ.");
                counterId = cid;
                var used = Sql.Scalar("SELECT TOP (1) Id FROM dbo.MoldStamp WHERE MoldId = @k AND CounterId = @cid", "@k", moldId, "@cid", cid);
                if (used != null && !(used is DBNull))
                    throw new ApiException(409, "Dòng bộ đếm về 0 này đã có số đục.");
                if (!stampedAt.HasValue && cr.Rows[0]["ReadAt"] is DateTime)
                    stampedAt = (DateTime)cr.Rows[0]["ReadAt"];
            }

            string srcRaw = (c.S("source") ?? "").Trim();
            string source;
            if (srcRaw == "" || string.Equals(srcRaw, "Manual", StringComparison.OrdinalIgnoreCase)) source = "Manual";
            else if (string.Equals(srcRaw, "OCR", StringComparison.OrdinalIgnoreCase)) source = "OCR";
            else throw new ApiException(400, "Nguồn số đục không hợp lệ (chỉ nhận OCR hoặc Manual).");

            string note = c.S("note");
            note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            if (note != null && note.Length > 300) note = note.Substring(0, 300);

            object insObj = Sql.Scalar(
                "IF NOT EXISTS (SELECT 1 FROM dbo.MoldStamp WHERE MoldId = @k AND StampValue = @v) " +
                "BEGIN " +
                "INSERT dbo.MoldStamp (MoldId, StampValue, StampedAt, CounterId, Source, Note, CreatedBy) " +
                "VALUES (@k, @v, @at, @cid, @src, @n, @u); " +
                "SELECT CAST(SCOPE_IDENTITY() AS int); " +
                "END",
                "@k", moldId, "@v", val, "@at", (object)stampedAt ?? DBNull.Value,
                "@cid", (object)counterId ?? DBNull.Value, "@src", source,
                "@n", (object)note ?? DBNull.Value, "@u", c.Session == null ? null : c.Session.UserName);
            if (insObj == null || insObj is DBNull)
                throw new ApiException(409, "Số đục này đã có");
            int newId = Convert.ToInt32(insObj);

            Recalc(moldId);
            c.Audit("Thêm số đục khuôn", moldName + ": " + val.ToString("N0", Vi));
            return Json.Obj("ok", true, "id", newId);
        }

        static object Delete(Ctx c)
        {
            RequireInstalled();
            if (c.Session == null || c.Session.Role < Role.Admin)
                throw new ApiException(403, "Chỉ Quản trị được xóa số đục khuôn.");
            int id = c.RInt("id");
            var r = Sql.Query(
                "SELECT s.MoldId, s.StampValue, " + Api.MoldNameSqlPublic + " AS MoldName " +
                "FROM dbo.MoldStamp s LEFT JOIN dbo.Mold md ON md.MoldId = s.MoldId WHERE s.Id = @id",
                "@id", id);
            if (r.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy số đục.");
            int moldId = Convert.ToInt32(r.Rows[0]["MoldId"]);
            long val = Convert.ToInt64(r.Rows[0]["StampValue"]);
            string moldName = Convert.ToString(r.Rows[0]["MoldName"]);

            Sql.Exec("DELETE dbo.MoldStamp WHERE Id = @id", "@id", id);
            Recalc(moldId);
            c.Audit("Xóa số đục khuôn", moldName + ": " + val.ToString("N0", Vi) + " (#" + id + ")");
            return Json.Obj("ok", true);
        }

        internal static void Recalc(int moldId)
        {
            var dt = Sql.Query(
                "SELECT COUNT(*) AS Cnt, SUM(StampValue) AS Total, MAX(StampedAt) AS MaxAt FROM dbo.MoldStamp WHERE MoldId = @k",
                "@k", moldId);
            int cnt = dt.Rows.Count > 0 ? Convert.ToInt32(dt.Rows[0]["Cnt"]) : 0;
            if (cnt > 0)
            {
                long total = Convert.ToInt64(dt.Rows[0]["Total"]);
                object maxAt = dt.Rows[0]["MaxAt"];
                Sql.Exec(
                    "UPDATE dbo.Mold SET ShotOffset = @total, ShotOffsetAt = ISNULL(@maxAt, ShotOffsetAt) WHERE MoldId = @k",
                    "@total", total, "@maxAt", maxAt == null || maxAt is DBNull ? (object)DBNull.Value : maxAt, "@k", moldId);
            }
            else
            {
                Sql.Exec("UPDATE dbo.Mold SET ShotOffset = NULL, ShotOffsetAt = NULL WHERE MoldId = @k", "@k", moldId);
            }
        }
    }
}
