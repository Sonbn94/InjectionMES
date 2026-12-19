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
    internal static partial class MoldShotApi
    {
        // lệch tối thiểu (shot) mới coi là lệch, và lệch > N % shot máy – Cài đặt hệ thống (26/11/2026)
        public static int DevMinShots { get { return SysSettings.Int("moldDevShots"); } }
        public static double DevPercent { get { return SysSettings.Num("moldDevPct") / 100.0; } }
        public static int DevPlusShots { get { return SysSettings.Int("moldDevPlusShots"); } }
        public static double DevPlusPercent { get { return SysSettings.Num("moldDevPlusPct") / 100.0; } }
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
            w.Map("POST", "/api/moldshot/reading/{id}/value", Role.Admin, EditReadingValue);
            w.Map("POST", "/api/moldshot/{mold}/counterserial", Role.Admin, SetCounterSerial);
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
                (QrApi.Installed() ? "(SELECT md.AssetCode FROM dbo.Mold md WHERE md.MoldId = s.MoldId)" : "CAST(NULL AS nvarchar(30))") + " AS AssetCode, " +
                (HasSerialColumns() ? "(SELECT md.CounterSerial FROM dbo.Mold md WHERE md.MoldId = s.MoldId)" : "CAST(NULL AS varchar(60))") + " AS MoldCounterSerial " +
                "FROM dbo.vw_MoldShotStatus s LEFT JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId " +
                "WHERE s.Active = 1 OR s.LastReadAt IS NOT NULL OR s.MountedMachineId IS NOT NULL " +
                "ORDER BY s.MaintLevel DESC, s.MaintPct DESC, s.Model, s.Item, s.MoldNo"));
        }

        static object History(Ctx c)
        {
            int mold = c.RInt("mold");
            return Safe(() => Json.Obj(
                "readings", Sql.Query(
                    "SELECT r.Id, r.Kind, r.ReadAt, r.CounterValue, r.IsReset, r.MachineShots, r.ExpectedValue, r.Deviation, r.Status, r.Reason, " +
                    "CASE WHEN r.PhotoFile IS NULL THEN 0 ELSE 1 END AS HasPhoto, " + (HasOcrColumns() ? "CASE WHEN r.CropFile IS NULL THEN 0 ELSE 1 END AS HasCrop, r.CounterSerial, r.Glare, " : "0 AS HasCrop, ") + (HasSerialColumns() ? "r.SerialMismatch, " : "CAST(NULL AS bit) AS SerialMismatch, ") + (QrApi.HasVerifyColumn() ? "r.QrVerified" : "CAST(NULL AS bit) AS QrVerified") + ", r.Note, r.CreatedBy, r.CreatedAt, r.ConfirmedBy, r.ConfirmedAt, r.ConfirmNote, " +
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
                (HasSerialColumns() ? "r.SerialMismatch" : "CAST(NULL AS bit) AS SerialMismatch") + ", " +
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

        /// <summary>POST /api/moldshot/{mold}/counterserial { serial } – Quản trị gắn / đổi / gỡ serial bộ đếm cho khuôn.</summary>
        static object SetCounterSerial(Ctx c)
        {
            if (!HasSerialColumns()) throw new ApiException(400, "Chưa cài 115_SerialBoDemKhuon.sql");
            int mold = c.RInt("mold");
            var k = MoldInfo(mold);
            string serial = (c.S("serial") ?? "").Trim().ToUpperInvariant();
            if (serial == "")
            {
                Sql.Exec("UPDATE dbo.Mold SET CounterSerial = NULL, CounterSerialBy = @u, CounterSerialAt = SYSDATETIME() WHERE MoldId = @k",
                    "@u", c.Session.UserName, "@k", mold);
                c.Audit("Gỡ serial bộ đếm khuôn", k.Name);
                return Json.Obj("ok", true, "serial", null);
            }
            if (!System.Text.RegularExpressions.Regex.IsMatch(serial, @"^[A-Z0-9\-]{4,60}$"))
                throw new ApiException(400, "Serial bộ đếm không hợp lệ (4–60 ký tự: chữ, số, dấu -).");
            var used = Sql.Query("SELECT TOP (1) " + Api.MoldNameSqlPublic + " AS Name FROM dbo.Mold md WHERE md.CounterSerial = @s AND md.MoldId <> @k",
                "@s", serial, "@k", mold);
            if (used.Rows.Count > 0)
                throw new ApiException(409, "Bộ đếm " + serial + " đang gắn khuôn " + Convert.ToString(used.Rows[0]["Name"]) + " – gỡ ở khuôn đó trước.");
            int upd = Sql.Exec("UPDATE dbo.Mold SET CounterSerial = @s, CounterSerialBy = @u, CounterSerialAt = SYSDATETIME() WHERE MoldId = @k " +
                "AND NOT EXISTS (SELECT 1 FROM dbo.Mold x WITH (UPDLOCK, HOLDLOCK) WHERE x.CounterSerial = @s AND x.MoldId <> @k)",
                "@s", serial, "@u", c.Session.UserName, "@k", mold);
            if (upd == 0)
                throw new ApiException(409, "Bộ đếm " + serial + " đang gắn khuôn khác – gỡ ở khuôn đó trước.");
            c.Audit("Gắn serial bộ đếm khuôn", k.Name + ": " + serial);
            return Json.Obj("ok", true, "serial", serial);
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
    }

    /// <summary>Kết quả API dạng nhị phân (ảnh) thay cho JSON.</summary>
    internal class RawResult { public byte[] Data; public string ContentType; public string FileName; }
}
