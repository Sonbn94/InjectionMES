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
    /// <summary>
    /// Shot khuôn (18/11/2026): số đếm bộ đếm trên khuôn khi lắp / tháo (kèm ảnh chụp), đọc kiểm tra, bảo dưỡng,
    /// đối chiếu với shot máy đếm, cảnh báo đến hạn bảo dưỡng. Bảng dbo.MoldCounter, view vw_MoldShotStatus (Database\20_ShotKhuon.sql).
    /// Ảnh lưu qua PhotoStore (mục BoDemShot), giữ PhotoKeepYears năm (mặc định 3) rồi tự xóa – số đếm vẫn giữ.
    /// </summary>
    internal static class MoldShotApi
    {
        // lệch tối thiểu (shot) mới coi là lệch, và lệch > N % shot máy – Cài đặt hệ thống (26/11/2026)
        public static int DevMinShots { get { return SysSettings.Int("moldDevShots"); } }
        public static double DevPercent { get { return SysSettings.Num("moldDevPct") / 100.0; } }
        const int MaxPhotoBytes = 4 * 1024 * 1024;


        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/moldshot", Role.Viewer, Status);
            w.Map("GET", "/api/moldshot/{mold}/history", Role.Viewer, History);
            w.Map("GET", "/api/moldshot/log", Role.Viewer, Log);
            w.Map("GET", "/api/moldshot/logxlsx", Role.Viewer, LogXlsx);
            w.Map("GET", "/api/moldshot/pmlog", Role.Viewer, PmLog);
            w.Map("GET", "/api/moldshot/pmlogxlsx", Role.Viewer, PmLogXlsx);
            w.Map("POST", "/api/moldshot/reading", Role.Supervisor, AddReading);
            w.Map("POST", "/api/moldshot/confirm/{id}", Role.Supervisor, Confirm);
            w.Map("DELETE", "/api/moldshot/reading/{id}", Role.Supervisor, DeleteReading);
            // dùng chung với trang Thay khuôn / Tổng quan (không gắn chức năng)
            w.Map("GET", "/api/moldcounter/expect", Role.Viewer, Expect);
            w.Map("GET", "/api/moldcounter/photo/{id}", Role.Viewer, Photo);
            w.Map("GET", "/api/moldcounter/summary", Role.Viewer, Summary);
            w.Map("GET", "/api/moldcounter/needread", Role.Viewer, NeedRead);
            w.Map("GET", "/api/moldcounter/overshot", Role.Viewer, OverShot);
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

        static int LogDays(Ctx c, int def = 7, int max = 366)
        {
            int days;
            if (!int.TryParse(c.Q("days"), out days)) days = def;
            if (days < 1) days = 1;
            if (days > max) days = max;
            return days;
        }

        static bool? _hasConfirmNote;
        static bool HasConfirmNote()
        {
            if (_hasConfirmNote == true) return true;
            try { _hasConfirmNote = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldCounter', N'ConfirmNote')") is short; }
            catch { _hasConfirmNote = false; }
            return _hasConfirmNote.Value;
        }

        static string BuildLogSql(bool ocr, string extraCols = "")
        {
            return
                "SELECT TOP (3000) r.Id, r.MoldId, md.Code AS MoldCode, " + Api.MoldNameSqlPublic + " AS MoldName, md.ProductName, " +
                (QrApi.Installed() ? "md.AssetCode" : "CAST(NULL AS nvarchar(30))") + " AS AssetCode, " +
                "r.Kind, r.ReadAt, r.CounterValue, r.IsReset, r.ExpectedValue, r.Deviation, r.Status, r.Reason, r.Note, r.CreatedBy, r.CreatedAt, r.ConfirmedBy, r.ConfirmedAt, " +
                "CASE WHEN r.PhotoFile IS NULL THEN 0 ELSE 1 END AS HasPhoto, " +
                (ocr
                    ? "CASE WHEN r.CropFile IS NULL THEN 0 ELSE 1 END AS HasCrop, r.CounterSerial, r.Glare, o.V AS OcrValue, " +
                      "CASE WHEN r.CounterValue IS NULL THEN 'none' WHEN o.V IS NULL THEN 'manual' WHEN o.V = r.CounterValue THEN 'ai' ELSE 'ai_edit' END AS Source, "
                    : "0 AS HasCrop, CAST(NULL AS varchar(60)) AS CounterSerial, CAST(NULL AS decimal(6,4)) AS Glare, CAST(NULL AS bigint) AS OcrValue, " +
                      "CASE WHEN r.CounterValue IS NULL THEN 'none' ELSE 'manual' END AS Source, ") +
                (QrApi.HasVerifyColumn() ? "r.QrVerified" : "CAST(NULL AS bit) AS QrVerified") + ", " +
                "m.Code AS Machine" +
                (string.IsNullOrEmpty(extraCols) ? "" : ", " + extraCols) + " " +
                "FROM dbo.MoldCounter r JOIN dbo.Mold md ON md.MoldId = r.MoldId LEFT JOIN dbo.Machine m ON m.MachineId = r.MachineId " +
                (ocr ? "CROSS APPLY (SELECT CASE WHEN ISJSON(r.Geo) = 1 THEN TRY_CAST(JSON_VALUE(r.Geo, '$.ocrValue') AS bigint) END AS V) o " : "") +
                "WHERE r.ReadAt >= DATEADD(day, 1 - @d, CAST(CAST(SYSDATETIME() AS date) AS datetime2)) " +
                "ORDER BY r.ReadAt DESC, r.Id DESC";
        }

        /// <summary>GET /api/moldshot/log?days=7 – lịch sử mọi lần nhập số đếm khuôn (mọi khuôn), mới nhất trước, tối đa 3000 dòng.
        /// OcrValue = số AI OCR đọc (lấy từ Geo.ocrValue, chỉ có từ 30/11/2026); Source: ai = giữ nguyên số AI, ai_edit = người sửa số AI, manual = nhập tay, none = không có số.</summary>
        static object Log(Ctx c)
        {
            int days = LogDays(c);
            string sql = BuildLogSql(HasOcrColumns());
            return Safe(() => Json.Obj("days", days, "rows", Sql.Query(sql, "@d", days)));
        }

        /// <summary>GET /api/moldshot/logxlsx?days=7 – xuất Excel (.xlsx) một sheet kèm ảnh bộ đếm đã cắt nhúng trong ô (giới hạn tổng ảnh 80 MB).</summary>
        static object LogXlsx(Ctx c)
        {
            const long MaxXlsxPhotoBytes = 80L * 1024 * 1024;
            int days = LogDays(c);
            bool ocr = HasOcrColumns();
            string extra = (HasConfirmNote() ? "r.ConfirmNote" : "CAST(NULL AS nvarchar(300)) AS ConfirmNote") + ", r.PhotoFile, " +
                           (ocr ? "r.CropFile" : "CAST(NULL AS nvarchar(260)) AS CropFile");
            DataTable dt = (DataTable)Safe(() => (object)Sql.Query(BuildLogSql(ocr, extra), "@d", days));

            var wb = new XlsxWriter("Lịch sử nhập shot");
            wb.SetFreeze(1, 1);
            wb.EnableAutoFilter(true);
            wb.SetColumns(9, 17, 28, 14, 15, 26, 11, 12, 13, 8, 13, 18, 13, 11, 15, 22, 28, 16, 19, 16, 19, 26, 10, 16, 10, 25);
            wb.AddHeader(
                "Id", "Thời điểm đọc", "Khuôn", "Mã khuôn", "Mã QR", "Sản phẩm", "Máy", "Loại",
                "Số shot", "Reset", "Số AI OCR", "Nguồn", "Số dự kiến", "Độ lệch", "Trạng thái",
                "Lý do", "Ghi chú", "Người nhập", "Giờ nhập hệ thống", "Người xác nhận", "Giờ xác nhận",
                "Ghi chú xác nhận", "QR khớp", "Serial bộ đếm", "Độ chói", "Ảnh bộ đếm (đã cắt)"
            );

            long totalBytes = 0;
            bool overLimit = false;
            int photoCount = 0;

            foreach (DataRow r in dt.Rows)
            {
                string photoMsg;
                byte[] picBytes;
                bool isPng;
                int imgW, imgH;
                bool hasPic = ReadRowPhoto(r["CropFile"], r["PhotoFile"], MaxXlsxPhotoBytes, ref totalBytes, ref overLimit, out photoMsg, out picBytes, out isPng, out imgW, out imgH);
                if (hasPic) photoCount++;

                var cells = new[]
                {
                    XlsxCell.FromValue(r["Id"]),
                    XlsxCell.Str(CsvDt(r["ReadAt"], "dd/MM/yyyy HH:mm")),
                    XlsxCell.Str(Str(r["MoldName"])),
                    XlsxCell.Str(Str(r["MoldCode"])),
                    XlsxCell.Str(Str(r["AssetCode"])),
                    XlsxCell.Str(Str(r["ProductName"])),
                    XlsxCell.Str(Str(r["Machine"])),
                    XlsxCell.Str(LogKindText(r["Kind"])),
                    XlsxCell.FromValue(r["CounterValue"]),
                    XlsxCell.Str(CsvBool(r["IsReset"], false)),
                    XlsxCell.FromValue(r["OcrValue"]),
                    XlsxCell.Str(LogSourceText(r["Source"])),
                    XlsxCell.FromValue(r["ExpectedValue"]),
                    XlsxCell.FromValue(r["Deviation"]),
                    XlsxCell.Str(LogStatusText(r["Status"])),
                    XlsxCell.Str(Str(r["Reason"])),
                    XlsxCell.Str(Str(r["Note"])),
                    XlsxCell.Str(Str(r["CreatedBy"])),
                    XlsxCell.Str(CsvDt(r["CreatedAt"], "dd/MM/yyyy HH:mm:ss")),
                    XlsxCell.Str(Str(r["ConfirmedBy"])),
                    XlsxCell.Str(CsvDt(r["ConfirmedAt"], "dd/MM/yyyy HH:mm:ss")),
                    XlsxCell.Str(Str(r["ConfirmNote"])),
                    XlsxCell.Str(CsvBool(r["QrVerified"], true)),
                    XlsxCell.Str(Str(r["CounterSerial"])),
                    XlsxCell.FromValue(r["Glare"]),
                    hasPic ? XlsxCell.Blank() : XlsxCell.Str(photoMsg)
                };

                int rowNum = wb.AddRow(cells, hasPic ? 62.0 : (double?)null);
                if (hasPic) wb.AddImage(rowNum, 26, picBytes, isPng, imgW, imgH);
            }

            byte[] xlsxBytes = wb.Build();
            c.Audit("Xuất lịch sử nhập shot (Excel)", dt.Rows.Count + " dòng, " + photoCount + " ảnh");
            return new RawResult
            {
                Data = xlsxBytes,
                ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                FileName = "LichSuNhapShot_" + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) + ".xlsx"
            };
        }

        static string BuildPmLogSql(bool ocr, string extraCols = "")
        {
            return
                ";WITH pm AS (" +
                "  SELECT TOP (3000) r.Id, r.MoldId, r.MachineId, r.ReadAt, r.CounterValue, r.IsReset, " +
                "         r.Note, r.CreatedBy, r.CreatedAt, r.PhotoFile" + (ocr ? ", r.CropFile" : "") + " " +
                "  FROM dbo.MoldCounter r " +
                "  WHERE r.Kind = 'Maint' " +
                "    AND r.ReadAt >= DATEADD(day, 1 - @d, CAST(CAST(SYSDATETIME() AS date) AS datetime2)) " +
                "  ORDER BY r.ReadAt DESC, r.Id DESC" +
                ") " +
                "SELECT pm.Id, pm.MoldId, md.Code AS MoldCode, " + Api.MoldNameSqlPublic + " AS MoldName, md.ProductName, " +
                (QrApi.Installed() ? "md.AssetCode" : "CAST(NULL AS nvarchar(30))") + " AS AssetCode, " +
                "pm.ReadAt, pm.CounterValue, pm.IsReset, m.Code AS Machine, pm.Note, pm.CreatedBy, pm.CreatedAt, " +
                "CASE WHEN pm.PhotoFile IS NULL THEN 0 ELSE 1 END AS HasPhoto, " +
                (ocr ? "CASE WHEN pm.CropFile IS NULL THEN 0 ELSE 1 END" : "0") + " AS HasCrop, " +
                "pv.PrevAt, bt.NoPrev, ISNULL(sm.Shots, 0) AS ShotsBetween, st.MaintIntervalShots, " +
                "CASE WHEN st.MaintIntervalShots > 0 THEN CAST(ISNULL(sm.Shots, 0) * 1.0 / st.MaintIntervalShots AS decimal(12,4)) END AS Pct" +
                (string.IsNullOrEmpty(extraCols) ? "" : ", " + extraCols) + " " +
                "FROM pm " +
                "JOIN dbo.Mold md ON md.MoldId = pm.MoldId " +
                "LEFT JOIN dbo.Machine m ON m.MachineId = pm.MachineId " +
                "LEFT JOIN dbo.vw_MoldShotStatus st ON st.MoldId = pm.MoldId " +
                "OUTER APPLY (SELECT TOP (1) c.ReadAt AS PrevAt FROM dbo.MoldCounter c " +
                "             WHERE c.MoldId = pm.MoldId AND c.Kind = 'Maint' " +
                "               AND (c.ReadAt < pm.ReadAt OR (c.ReadAt = pm.ReadAt AND c.Id < pm.Id)) " +
                "             ORDER BY c.ReadAt DESC, c.Id DESC) pv " +
                "OUTER APPLY (SELECT MIN(t) AS FirstAt FROM (" +
                "               SELECT MIN(c.ReadAt) AS t FROM dbo.MoldCounter c WHERE pv.PrevAt IS NULL AND c.MoldId = pm.MoldId " +
                "               UNION ALL " +
                "               SELECT MIN(mc.StartTime) FROM dbo.MoldChange mc WHERE pv.PrevAt IS NULL AND mc.MoldId = pm.MoldId" +
                "             ) z) fa " +
                "CROSS APPLY (SELECT ISNULL(pv.PrevAt, fa.FirstAt) AS BaseAt, CASE WHEN pv.PrevAt IS NULL THEN 1 ELSE 0 END AS NoPrev) bt " +
                "OUTER APPLY (" +
                "  SELECT SUM(v.Shots) AS Shots " +
                "  FROM dbo.vw_MoldShotInterval si " +
                "  OUTER APPLY (" +
                "    SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots " +
                "    FROM dbo.Shot sh " +
                "    WHERE (si.StartTime < bt.BaseAt OR si.EndTime IS NULL OR si.EndTime > pm.ReadAt) " +
                "      AND sh.MachineId = si.MachineId " +
                "      AND sh.Ts >= CASE WHEN si.StartTime > bt.BaseAt THEN si.StartTime ELSE bt.BaseAt END " +
                "      AND sh.Ts < CASE WHEN si.EndTime IS NOT NULL AND si.EndTime < pm.ReadAt THEN si.EndTime ELSE pm.ReadAt END" +
                "  ) p " +
                "  CROSS APPLY (" +
                "    SELECT CASE WHEN si.StartTime >= bt.BaseAt AND si.EndTime IS NOT NULL AND si.EndTime <= pm.ReadAt " +
                "                THEN si.UsedShots ELSE ISNULL(p.Shots, 0) END AS Shots" +
                "  ) v " +
                "  WHERE bt.BaseAt IS NOT NULL AND bt.BaseAt < pm.ReadAt " +
                "    AND si.MoldId = pm.MoldId AND si.StartTime < pm.ReadAt AND ISNULL(si.EndTime, '99991231') > bt.BaseAt" +
                ") sm " +
                "ORDER BY pm.ReadAt DESC, pm.Id DESC";
        }

        /// <summary>GET /api/moldshot/pmlog?days=365 – lịch sử các lần ghi PM khuôn (Kind = 'Maint'), mới nhất trước, tối đa 3000 dòng.</summary>
        static object PmLog(Ctx c)
        {
            int days = LogDays(c, 365, 1500);
            string sql = BuildPmLogSql(HasOcrColumns());
            return Safe(() => Json.Obj("days", days, "rows", Sql.Query(sql, "@d", days)));
        }

        /// <summary>GET /api/moldshot/pmlogxlsx?days=365 – xuất Excel (.xlsx) lịch sử PM khuôn kèm ảnh bộ đếm đã cắt (giới hạn tổng ảnh 80 MB).</summary>
        static object PmLogXlsx(Ctx c)
        {
            const long MaxXlsxPhotoBytes = 80L * 1024 * 1024;
            int days = LogDays(c, 365, 1500);
            bool ocr = HasOcrColumns();
            string extra = "pm.PhotoFile, " + (ocr ? "pm.CropFile" : "CAST(NULL AS nvarchar(260)) AS CropFile");
            DataTable dt = (DataTable)Safe(() => (object)Sql.Query(BuildPmLogSql(ocr, extra), "@d", days));

            var wb = new XlsxWriter("Lịch sử PM khuôn");
            wb.SetFreeze(1, 1);
            wb.EnableAutoFilter(true);
            wb.SetColumns(17, 28, 15, 26, 12, 16, 17, 16, 13, 11, 16, 28, 25);
            wb.AddHeader(
                "Ngày PM", "Khuôn", "Mã tài sản", "Sản phẩm", "Máy",
                "Số bộ đếm", "PM trước", "Shot chạy giữa 2 lần PM", "Chu kỳ PM",
                "% chu kỳ", "Người ghi", "Ghi chú", "Ảnh"
            );

            long totalBytes = 0;
            bool overLimit = false;
            int photoCount = 0;

            foreach (DataRow r in dt.Rows)
            {
                string photoMsg;
                byte[] picBytes;
                bool isPng;
                int imgW, imgH;
                bool hasPic = ReadRowPhoto(r["CropFile"], r["PhotoFile"], MaxXlsxPhotoBytes, ref totalBytes, ref overLimit, out photoMsg, out picBytes, out isPng, out imgW, out imgH);
                if (hasPic) photoCount++;

                string mold = Str(r["MoldName"]);
                if (string.IsNullOrEmpty(mold)) mold = Str(r["MoldCode"]);

                bool isReset = r["IsReset"] != DBNull.Value && Convert.ToBoolean(r["IsReset"], CultureInfo.InvariantCulture);
                XlsxCell counterCell;
                if (isReset)
                {
                    string cTxt = r["CounterValue"] == DBNull.Value
                        ? "–"
                        : Convert.ToInt64(r["CounterValue"], CultureInfo.InvariantCulture).ToString("#,##0", CultureInfo.InvariantCulture);
                    counterCell = XlsxCell.Str(cTxt + " (reset)");
                }
                else
                {
                    counterCell = r["CounterValue"] == DBNull.Value ? XlsxCell.Str("–") : XlsxCell.FromValue(r["CounterValue"]);
                }

                string prevTxt = r["PrevAt"] == DBNull.Value ? "Lần đầu có dữ liệu" : CsvDt(r["PrevAt"], "dd/MM/yyyy HH:mm");
                XlsxCell intervalCell = r["MaintIntervalShots"] == DBNull.Value ? XlsxCell.Str("–") : XlsxCell.FromValue(r["MaintIntervalShots"]);
                string pctTxt = r["Pct"] == DBNull.Value
                    ? "–"
                    : Math.Round(Convert.ToDouble(r["Pct"], CultureInfo.InvariantCulture) * 100.0, 0).ToString("0", CultureInfo.InvariantCulture) + "%";

                var cells = new[]
                {
                    XlsxCell.Str(CsvDt(r["ReadAt"], "dd/MM/yyyy HH:mm")),
                    XlsxCell.Str(mold),
                    XlsxCell.Str(Str(r["AssetCode"])),
                    XlsxCell.Str(Str(r["ProductName"])),
                    XlsxCell.Str(Str(r["Machine"])),
                    counterCell,
                    XlsxCell.Str(prevTxt),
                    XlsxCell.FromValue(r["ShotsBetween"]),
                    intervalCell,
                    XlsxCell.Str(pctTxt),
                    XlsxCell.Str(Str(r["CreatedBy"])),
                    XlsxCell.Str(Str(r["Note"])),
                    hasPic ? XlsxCell.Blank() : XlsxCell.Str(photoMsg)
                };

                int rowNum = wb.AddRow(cells, hasPic ? 62.0 : (double?)null);
                if (hasPic) wb.AddImage(rowNum, 13, picBytes, isPng, imgW, imgH);
            }

            byte[] xlsxBytes = wb.Build();
            c.Audit("Xuất lịch sử PM khuôn (Excel)", dt.Rows.Count + " dòng, " + photoCount + " ảnh");
            return new RawResult
            {
                Data = xlsxBytes,
                ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                FileName = "LichSuPMKhuon.xlsx"
            };
        }

        static bool ReadRowPhoto(object rawCrop, object rawPhoto, long maxBytes, ref long totalBytes, ref bool overLimit,
            out string statusText, out byte[] bytes, out bool isPng, out int imgW, out int imgH)
        {
            statusText = "";
            bytes = null;
            isPng = false;
            imgW = 0;
            imgH = 0;

            string cropRel = Str(rawCrop);
            string photoRel = Str(rawPhoto);
            string rel = !string.IsNullOrWhiteSpace(cropRel) ? cropRel : photoRel;
            if (string.IsNullOrWhiteSpace(rel))
            {
                statusText = "Không có ảnh";
                return false;
            }
            if (overLimit)
            {
                statusText = "Bỏ qua (quá lớn, chọn ít ngày hơn)";
                return false;
            }

            string full = PhotoStore.Full(rel);
            if (full == null)
            {
                statusText = "Ảnh không còn";
                return false;
            }
            var fi = new FileInfo(full);
            if (!fi.Exists)
            {
                statusText = "Ảnh không còn";
                return false;
            }
            if (totalBytes + fi.Length > maxBytes)
            {
                overLimit = true;
                statusText = "Bỏ qua (quá lớn, chọn ít ngày hơn)";
                return false;
            }

            try { bytes = File.ReadAllBytes(full); }
            catch
            {
                statusText = "Ảnh không còn";
                return false;
            }
            if (totalBytes + bytes.Length > maxBytes)
            {
                bytes = null;
                overLimit = true;
                statusText = "Bỏ qua (quá lớn, chọn ít ngày hơn)";
                return false;
            }

            if (!XlsxWriter.TryGetImageSize(bytes, out isPng, out imgW, out imgH))
            {
                bytes = null;
                return false;
            }

            totalBytes += bytes.Length;
            return true;
        }

        static string Str(object v) { return v == null || v == DBNull.Value ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }
        static string CsvDt(object v, string fmt) { return v is DateTime ? ((DateTime)v).ToString(fmt, CultureInfo.InvariantCulture) : ""; }
        static string CsvBool(object v, bool emptyOnNull)
        {
            if (v == null || v == DBNull.Value) return emptyOnNull ? "" : "Không";
            return Convert.ToBoolean(v) ? "Có" : "Không";
        }
        static string LogKindText(object v)
        {
            string s = Str(v);
            switch (s)
            {
                case "Check": return "Kiểm tra";
                case "Maint": return "Bảo dưỡng";
                case "Mount": return "Lắp";
                case "Unmount": return "Tháo";
                default: return s;
            }
        }
        static string LogSourceText(object v)
        {
            string s = Str(v);
            switch (s)
            {
                case "ai": return "AI OCR giữ nguyên";
                case "ai_edit": return "Người sửa số AI";
                case "manual": return "Nhập tay";
                case "none": return "Không có số";
                default: return s;
            }
        }
        static string LogStatusText(object v)
        {
            string s = Str(v);
            switch (s)
            {
                case "OK": return "OK";
                case "Pending": return "Chờ xác nhận";
                case "Confirmed": return "Đã xác nhận";
                case "Missing": return "Thiếu số";
                default: return s;
            }
        }

        static object Photo(Ctx c)
        {
            int id;
            if (!int.TryParse(c.Route["id"], out id)) throw new ApiException(400, "Mã không hợp lệ.");
            bool crop = c.Q("crop") == "1" && HasOcrColumns();
            var f = Safe(() => Sql.Scalar("SELECT " + (crop ? "CropFile" : "PhotoFile") + " FROM dbo.MoldCounter WHERE Id = @id", "@id", id)) as string;
            if (string.IsNullOrEmpty(f)) throw new ApiException(404, "Không có ảnh.");
            return PhotoStore.Send(f);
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
        static void Evaluate(Pending p, string what)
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
                else Evaluate(p, "khuôn tháo ra");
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
                else Evaluate(p, "khuôn lắp vào");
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
                catch { }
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
            int mold = int.Parse(c.Need("moldId"));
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
            if (p.Value.HasValue) Evaluate(p, "");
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
            int id = int.Parse(c.Route["id"]);
            // 03/12/2026: dòng bộ đếm về 0 chỉ Quản trị mới được xác nhận
            var dt = Sql.Query("SELECT IsReset, Status FROM dbo.MoldCounter WHERE Id = @id", "@id", id);
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không có dòng chờ xác nhận này.");
            string st = dt.Rows[0]["Status"] as string;
            if (st != "Pending" && st != "Missing") throw new ApiException(404, "Không có dòng chờ xác nhận này.");
            if ((bool)dt.Rows[0]["IsReset"] && c.Session.Role < Role.Admin)
                throw new ApiException(403, "Bộ đếm về 0 chỉ Quản trị xác nhận.");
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
    }

    /// <summary>Kết quả API dạng nhị phân (ảnh) thay cho JSON.</summary>
    internal class RawResult { public byte[] Data; public string ContentType; public string FileName; }
}
