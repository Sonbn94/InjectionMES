using System;
using System.Collections.Generic;
using System.Data;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Quét QR (18/11/2026): tem QR trên khuôn chứa mã tài sản khuôn (dbo.Mold.AssetCode, VD R2679BD8),
    /// tem QR trên máy đúc chứa mã máy (dbo.Machine.Code, VD A-01). Điện thoại tự giải mã QR, gửi chuỗi đọc được lên đây để tìm khuôn / máy.
    /// Cột AssetCode: Database\21_MaTaiSan.sql.
    /// </summary>
    internal static class QrApi
    {
        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/qr/resolve", Role.Viewer, Resolve);
            w.Map("POST", "/api/qr/assign", Role.Supervisor, Assign);
        }

        static bool? _has;
        static DateTime _checked;
        /// <summary>Đã cài 21_MaTaiSan.sql (có cột Mold.AssetCode).</summary>
        internal static bool Installed()
        {
            if (_has == true || (_has.HasValue && (DateTime.Now - _checked).TotalSeconds < 60)) return _has.Value;
            try { _has = Sql.Scalar("SELECT COL_LENGTH(N'dbo.Mold', N'AssetCode')") is short; }
            catch { _has = false; }
            _checked = DateTime.Now;
            return _has.Value;
        }

        static bool? _qrCol;
        /// <summary>Có cột MoldCounter.QrVerified.</summary>
        internal static bool HasVerifyColumn()
        {
            if (_qrCol == true) return true;
            try { _qrCol = Sql.Scalar("SELECT COL_LENGTH(N'dbo.MoldCounter', N'QrVerified')") is short; }
            catch { _qrCol = false; }
            return _qrCol.Value;
        }

        static readonly Regex AssetRe = new Regex(@"^[A-Z0-9][A-Z0-9\-_./]{1,29}$");

        /// <summary>Chuẩn hóa mã tài sản: bỏ khoảng trắng 2 đầu, viết HOA. "" = không có. Sai dạng → lỗi.</summary>
        internal static string NormalizeAsset(string s)
        {
            s = (s ?? "").Trim().ToUpperInvariant();
            if (s == "") return "";
            if (!AssetRe.IsMatch(s)) throw new ApiException(400, "Mã tài sản \"" + s + "\" không hợp lệ (2–30 ký tự: chữ, số, - _ . /).");
            return s;
        }

        /// <summary>
        /// Các mã có thể có trong chuỗi QR: cả chuỗi; nếu là đường link thì đoạn cuối đường dẫn và các giá trị sau '?';
        /// rồi từng cụm chữ-số (tem có thể ghi "Asset: R2679BD8").
        /// </summary>
        internal static List<string> Candidates(string text)
        {
            var list = new List<string>();
            Action<string> add = s => { s = (s ?? "").Trim().ToUpperInvariant(); if (s.Length >= 2 && s.Length <= 100 && !list.Contains(s)) list.Add(s); };
            text = (text ?? "").Trim();
            if (text.Length > 500) text = text.Substring(0, 500);
            add(text);
            if (text.IndexOf("://", StringComparison.Ordinal) > 0)
            {
                int q = text.IndexOf('?');
                string u = (q >= 0 ? text.Substring(0, q) : text).TrimEnd('/');
                try { add(Uri.UnescapeDataString(u.Substring(u.LastIndexOf('/') + 1))); } catch (UriFormatException) { }   // đoạn cuối đường dẫn trước
                if (q >= 0)
                    foreach (var kv in text.Substring(q + 1).Split('&'))
                    { int e = kv.IndexOf('='); try { add(Uri.UnescapeDataString(e < 0 ? kv : kv.Substring(e + 1))); } catch (UriFormatException) { } }
            }
            foreach (Match m in Regex.Matches(text, @"[A-Za-z0-9][A-Za-z0-9\-_.#/]*")) add(m.Value.TrimEnd('.', '/'));
            return list;
        }

        /// <summary>
        /// Tìm khuôn theo chuỗi QR (mã tài sản, hoặc mã khuôn). null = không thấy.
        /// Tem QR = mã tài sản + số tem (VD J40997 → QR J4099701 / J4099702): không khớp nguyên mã thì thử bỏ số tem ở cuối
        /// (danh sách số tem: Cài đặt hệ thống → Khuôn → qrMoldSuffix, "0" = tắt).
        /// </summary>
        internal static DataRow FindMold(string text)
        {
            if (!Installed()) return null;
            var all = Candidates(text);
            var sufs = new List<string>();
            foreach (var t in (SysSettings.Text("qrMoldSuffix") ?? "").ToUpperInvariant().Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (t != "0" && !sufs.Contains(t)) sufs.Add(t);
            foreach (var x in all.ToArray())
                foreach (var sf in sufs)
                    if (x.Length >= sf.Length + 3 && x.EndsWith(sf, StringComparison.Ordinal) && !all.Contains(x.Substring(0, x.Length - sf.Length))) all.Add(x.Substring(0, x.Length - sf.Length));
            foreach (var code in all)
            {
                var r = Sql.Query("SELECT TOP (1) md.MoldId, " + Api.MoldNameSqlPublic + " AS Name, md.AssetCode, md.Active, md.Code FROM dbo.Mold md " +
                                  "WHERE md.AssetCode = @c OR UPPER(md.Code) = @c ORDER BY CASE WHEN md.AssetCode = @c THEN 0 ELSE 1 END", "@c", code);
                if (r.Rows.Count > 0) return r.Rows[0];
            }
            return null;
        }

        static DataRow FindMachine(string text)
        {
            foreach (var code in Candidates(text))
            {
                string flat = Regex.Replace(code, @"[\s\-_]", "");
                var r = Sql.Query("SELECT TOP (1) MachineId, Code, Name FROM dbo.Machine WHERE UPPER(LTRIM(RTRIM(Code))) = @c " +
                                  "OR REPLACE(REPLACE(REPLACE(UPPER(Code), N'-', N''), N' ', N''), N'_', N'') = @f ORDER BY CASE WHEN UPPER(LTRIM(RTRIM(Code))) = @c THEN 0 ELSE 1 END",
                                  "@c", code, "@f", flat);
                if (r.Rows.Count > 0) return r.Rows[0];
            }
            return null;
        }

        /// <summary>
        /// GET /api/qr/resolve?text=…&amp;want=mold|machine – trả { kind: 'mold'|'machine'|null, id, name, code, active, mounted, text }.
        /// want = loại đang cần (ưu tiên tìm loại đó trước).
        /// </summary>
        static object Resolve(Ctx c)
        {
            string text = (c.Q("text") ?? "").Trim();
            if (text == "") throw new ApiException(400, "Chưa có nội dung QR.");
            bool machineFirst = c.Q("want") == "machine";
            for (int pass = 0; pass < 2; pass++)
            {
                bool lookMachine = (pass == 0) == machineFirst;
                if (lookMachine)
                {
                    var m = FindMachine(text);
                    if (m != null) return Json.Obj("kind", "machine", "id", m["MachineId"], "name", m["Code"], "code", m["Code"], "text", text);
                }
                else
                {
                    var k = FindMold(text);
                    if (k != null)
                    {
                        object mounted = Sql.Scalar("SELECT TOP (1) m.Code FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                                                    "WHERE i.MoldId = @k AND i.EndTime IS NULL AND i.StartTime <= SYSDATETIME() ORDER BY i.StartTime DESC", "@k", k["MoldId"]);
                        return Json.Obj("kind", "mold", "id", k["MoldId"], "name", k["Name"], "code", k["AssetCode"], "active", k["Active"],
                                        "mounted", mounted is DBNull ? null : mounted, "text", text);
                    }
                }
            }
            // chưa gán: mã gợi ý để gán = cụm đầu tiên đúng dạng mã tài sản (link: lấy tham số / đoạn cuối đường dẫn)
            string code = Candidates(text).Find(s => s.Length >= 3 && s.Length <= 30 && AssetRe.IsMatch(s) && s != "HTTP" && s != "HTTPS");
            return Json.Obj("kind", null, "text", text, "code", code, "installed", Installed());
        }

        /// <summary>POST /api/qr/assign { moldId, code, replace } – gán mã tài sản (từ QR vừa quét) cho khuôn.</summary>
        static object Assign(Ctx c)
        {
            if (!Installed()) throw new ApiException(503, "Chưa cài Database\\21_MaTaiSan.sql.");
            int mold = int.Parse(c.Need("moldId"));
            string code = NormalizeAsset(c.Need("code"));
            var cur = Sql.Query("SELECT " + Api.MoldNameSqlPublic + ", md.AssetCode FROM dbo.Mold md WHERE md.MoldId = @k", "@k", mold);
            if (cur.Rows.Count == 0) throw new ApiException(404, "Khuôn không tồn tại.");
            string name = Convert.ToString(cur.Rows[0][0]), old = cur.Rows[0][1] as string;
            if (old == code) return Json.Obj("ok", true);
            object other = Sql.Scalar("SELECT TOP (1) " + Api.MoldNameSqlPublic + " FROM dbo.Mold md WHERE md.AssetCode = @c AND md.MoldId <> @k", "@c", code, "@k", mold);
            if (other != null && !(other is DBNull)) throw new ApiException(409, "Mã " + code + " đang gán cho khuôn " + other + ". Sửa ở Danh mục → Khuôn nếu gán nhầm.");
            if (!string.IsNullOrEmpty(old) && c.S("replace") != "true")
                throw new ApiException(409, "Khuôn " + name + " đã có mã tài sản " + old + ".");
            Sql.Exec("UPDATE dbo.Mold SET AssetCode = @c" + (Api.HasMoldAudit() ? ", UpdatedBy = @u, UpdatedAt = SYSDATETIME()" : "") + " WHERE MoldId = @k", "@c", code, "@k", mold, "@u", c.Session.UserName);
            c.Audit("Gán mã tài sản khuôn", name + ": " + (old ?? "–") + " → " + code);
            return Json.Obj("ok", true);
        }

        /// <summary>Mã tài sản của khuôn (null = chưa gán / chưa cài 21_MaTaiSan.sql).</summary>
        internal static string AssetOf(int mold)
        {
            if (!Installed()) return null;
            return Sql.Scalar("SELECT AssetCode FROM dbo.Mold WHERE MoldId = @k", "@k", mold) as string;
        }

        /// <summary>
        /// Kiểm tra QR quét trên khuôn khi ghi số đếm: null = không quét; true = đúng khuôn; sai khuôn → lỗi.
        /// </summary>
        internal static bool? Verify(string text, int mold, string moldName)
        {
            if (string.IsNullOrWhiteSpace(text) || !Installed()) return null;
            var k = FindMold(text);
            if (k == null) throw new ApiException(400, "QR \"" + text.Trim() + "\" chưa gán cho khuôn nào – không xác nhận được " + moldName + ".");
            if (Convert.ToInt32(k["MoldId"]) != mold) throw new ApiException(400, "QR quét được là khuôn " + k["Name"] + ", không phải " + moldName + ".");
            return true;
        }
    }
}
