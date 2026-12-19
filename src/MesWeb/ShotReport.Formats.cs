using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;

namespace MesWeb
{
    internal static partial class ShotReportApi
    {
        // ------------------------------------------------------------ SAMKWANG: 1 sheet / ngày
        static readonly Regex DailyRx = new Regex(@"^\s*SHOT\s*(\d{1,2})\s*\((\d{1,2})\)\s*$", RegexOptions.IgnoreCase);

        static DateTime? DailyDate(string name, DateTime around)
        {
            var m = DailyRx.Match(name ?? "");
            if (!m.Success) return null;
            int mo = int.Parse(m.Groups[1].Value), dd = int.Parse(m.Groups[2].Value);
            if (mo < 1 || mo > 12 || dd < 1 || dd > DateTime.DaysInMonth(around.Year, mo)) return null;
            var x = new DateTime(around.Year, mo, dd);
            if (x > around.AddDays(200)) x = x.AddYears(-1);
            return x;
        }

        static void Samkwang(XlsxPkg p, DateTime d, DateTime prevCut, DateTime cut, Dictionary<string, Track> tracks, Result res)
        {
            var wb = p.Doc("xl/workbook.xml");
            var sheets = p.Sheets(wb);
            var dated = sheets.Select(s => new { s, dt = DailyDate(s.Name, d) }).Where(x => x.dt.HasValue).ToList();
            if (dated.Any(x => x.dt.Value > d && x.dt.Value.Year == d.Year && x.dt.Value.Month == d.Month))
                res.Warn(null, null, null, "Đã có sheet các ngày sau – các sheet đó không tự tính lại");
            var prev = dated.Where(x => x.dt.Value < d).OrderByDescending(x => x.dt.Value).ThenByDescending(x => x.s.Index).FirstOrDefault();
            if (prev == null) throw new ApiException(400, "File gốc không có sheet SHOT của ngày trước " + d.ToString("dd/MM/yyyy") + ".");
            var same = dated.FirstOrDefault(x => x.dt.Value == d);
            string name = "SHOT " + d.ToString("MM") + " (" + d.ToString("dd") + ")";
            var target = CopySheet(p, wb, sheets, prev.s, same == null ? null : same.s, same == null ? name : same.s.Name, false);
            res.Sheet = target.Name;

            var doc = p.Doc(target.Part);
            var sst = p.SharedStrings;
            var rows = Cells.Rows(doc);
            // cột theo tiêu đề (dòng có "Asset")
            int hdr = rows.Where(r => r.Key <= 15).Select(r => r.Key).FirstOrDefault(r => r > 0 && rows[r].Elements(XlsxPkg.M + "c").Any(c => (Cells.Text(c, sst) ?? "").IndexOf("Asset", StringComparison.OrdinalIgnoreCase) >= 0));
            if (hdr == 0) throw new ApiException(400, "Không tìm thấy dòng tiêu đề (cột Asset No) trong sheet " + prev.s.Name + ".");
            Func<string, int, int> col = (text, def) =>
            {
                var c = rows[hdr].Elements(XlsxPkg.M + "c").FirstOrDefault(x => Regex.IsMatch((Cells.Text(x, sst) ?? "").Replace("\n", " "), text, RegexOptions.IgnoreCase));
                return c == null ? def : Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
            };
            int cItem = col(@"^\s*Item", 3), cAsset = col(@"Asset", 5), cPm = col(@"^\s*Shot PM", 7), cPmDate = col(@"PM Date", 8), cCur = col(@"Shot hiện tại", 9),
                cLeft = col(@"Shot chưa", 10), cStat = col(@"^\s*Status", 11), cNote = col(@"^\s*NOTE", 12), cProd = col(@"Shot sản", 14), cYest = col(@"Shot hôm qua", 15);

            // công thức gốc của nhóm công thức dùng chung (để đọc ngưỡng PM của ô Status)
            var shared = new Dictionary<string, string>();
            foreach (var f in doc.Descendants(XlsxPkg.M + "f"))
                if ((string)f.Attribute("t") == "shared" && f.Attribute("ref") != null && f.Attribute("si") != null) shared[(string)f.Attribute("si")] = f.Value;

            var pics = new List<Tuple<int, Rd>>();
            foreach (var kv in rows.Where(r => r.Key > hdr).OrderBy(r => r.Key))
            {
                var row = kv.Value;
                string asset = Cells.Text(Cells.Get(row, cAsset), sst);
                if (string.IsNullOrWhiteSpace(asset)) continue;
                string item = Cells.Text(Cells.Get(row, cItem), sst);
                var t = Find(tracks, asset);
                AddCommon(res, asset, item, t);
                WarnPendingReset(res, asset, item, t, cut);
                var cur = Cells.Get(row, cCur);
                var yest = Cells.Ensure(row, cYest, cur == null ? null : (string)cur.Attribute("s"));
                if (Cells.IsSharedMaster(yest) || Cells.IsSharedMaster(cur)) { res.Warn(asset, item, t, "Ô Shot hiện tại / hôm qua là công thức dùng chung – không điền tự động"); continue; }
                double? prevVal = Cells.Num(cur);
                string prevF = Cells.Formula(cur);
                Cells.CopyContent(cur, yest);                          // Shot hôm qua = Shot hiện tại của sheet hôm trước
                if (t != null)
                {
                    var u = Compute(t, prevCut, cut, prevVal, prevF);
                    if (u != null && u.NeedOffset) res.Warn(asset, item, t, u.Warn, true);
                    else if (u != null)
                    {
                        if (cur == null) cur = Cells.Ensure(row, cCur, (string)yest.Attribute("s"));
                        if (u.Expr == null) Cells.SetNum(cur, u.Cum); else Cells.SetFormula(cur, u.Expr, u.Cum);
                        res.Updated++;
                        if (u.Warn != null) res.Warn(asset, item, t, u.Warn);
                        if (u.Maint != null)
                        {
                            var pm = Cells.Get(row, cPm); var pmd = Cells.Get(row, cPmDate);
                            if (pm != null && !Cells.IsSharedMaster(pm)) Cells.SetNum(pm, t.Cum(u.Maint));
                            if (pmd != null && !Cells.IsSharedMaster(pmd)) Cells.SetNum(pmd, Math.Floor(Cells.Serial(u.Maint.At)));
                        }
                        var img = u.New.LastOrDefault(x => !string.IsNullOrEmpty(x.Crop));
                        if (img != null) pics.Add(Tuple.Create(kv.Key, img));
                    }
                }
                // giá trị lưu sẵn của các ô công thức trên dòng (Excel tính lại khi mở; xem trước trên điện thoại dùng số này)
                double vCur = Cells.Num(Cells.Get(row, cCur)) ?? 0, vYest = Cells.Num(yest) ?? 0, vPm = Cells.Num(Cells.Get(row, cPm)) ?? 0;
                var left = Cells.Get(row, cLeft); Cells.SetCached(left, vCur - vPm);
                Cells.SetCached(Cells.Get(row, cProd), vCur - vYest);
                var st = Cells.Get(row, cStat);
                if (st != null && st.Element(XlsxPkg.M + "f") != null)
                {
                    var f = st.Element(XlsxPkg.M + "f");
                    string ft = f.Value != "" ? f.Value : (f.Attribute("si") != null && shared.ContainsKey((string)f.Attribute("si")) ? shared[(string)f.Attribute("si")] : null);
                    string sv = StatusOf(ft, Cells.Num(left) ?? (vCur - vPm));
                    if (sv != null) Cells.SetCached(st, sv);
                }
            }
            // ô đếm PM / Cảnh báo / Dự báo, ô NOW()
            var counts = rows.Where(r => r.Key > hdr).Select(r => Cells.Text(Cells.Get(r.Value, cStat), sst)).Where(x => x != null).ToList();
            foreach (var c in doc.Descendants(XlsxPkg.M + "c").Where(x => x.Element(XlsxPkg.M + "f") != null).ToList())
            {
                string f = c.Element(XlsxPkg.M + "f").Value;
                var m = Regex.Match(f, @"^COUNTIF\(([A-Z]+)\d+:[A-Z]+\d+,""([^""]*)""\)$");
                if (m.Success && Cells.ColNum(m.Groups[1].Value) == cStat) Cells.SetCached(c, counts.Count(x => x == m.Groups[2].Value));
                else if (f.Trim().ToUpperInvariant() == "NOW()") Cells.SetCached(c, Cells.Serial(DateTime.Now));
            }
            if (pics.Count > 0) AddPictures(p, target.Part, doc, rows, cNote, pics, res);
            p.SetDoc(target.Part, doc);
            p.RemoveSheets(wb, s => { var dt = DailyDate(s.Name, d); return !dt.HasValue || (dt.Value.Year == d.Year && dt.Value.Month == d.Month); }, target.Part);
            p.RecalcOnOpen(wb);
            p.SetDoc("xl/workbook.xml", wb);
        }

        /// <summary>Trạng thái theo công thức của khách: IF(J>=a,"PM",IF(AND(J>=b..),"Cảnh báo",IF(AND(..,J>=c),"Dự báo","-"))).</summary>
        static string StatusOf(string formula, double left)
        {
            if (formula == null) return null;
            var nums = Regex.Matches(formula, @"[A-Z]+\d+>=(\d+)").Cast<Match>().Select(m => double.Parse(m.Groups[1].Value, Inv)).ToList();
            var strs = Regex.Matches(formula, "\"([^\"]*)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (nums.Count < 1 || strs.Count < nums.Count + 1) return null;
            for (int i = 0; i < nums.Count; i++) if (left >= nums[i]) return strs[i];
            return strs[nums.Count];
        }

        /// <summary>
        /// Chép sheet <paramref name="src"/> thành sheet mới (cuối danh sách) hoặc ghi đè lên <paramref name="replace"/> (giữ vị trí, tên).
        /// keepDrawing: chép cả ảnh / hình của sheet nguồn. Sheet mới là sheet đang mở khi mở file.
        /// </summary>
        static XlsxPkg.SheetRef CopySheet(XlsxPkg p, XDocument wb, List<XlsxPkg.SheetRef> sheets, XlsxPkg.SheetRef src, XlsxPkg.SheetRef replace, string name, bool keepDrawing)
        {
            var M = XlsxPkg.M; var PR = XlsxPkg.PR;
            string part;
            XlsxPkg.SheetRef target;
            if (replace != null)
            {
                part = replace.Part; target = replace;
                var oldRels = p.Rels(part);                            // bỏ ảnh cũ của sheet đang ghi đè
                foreach (var r in oldRels.Root.Elements(PR + "Relationship").Where(x => (string)x.Attribute("Type") == XlsxPkg.RelDrawing))
                {
                    string dp = XlsxPkg.Resolve(part, (string)r.Attribute("Target"));
                    if (!sheets.Any(s => s.Part != part && s.Part != null && p.Has(XlsxPkg.RelsOf(s.Part)) && p.Text(XlsxPkg.RelsOf(s.Part)).Contains(dp.Substring(dp.LastIndexOf('/') + 1))))
                    { p.Remove(dp); p.Remove(XlsxPkg.RelsOf(dp)); p.ContentOverride(dp, null); }
                }
            }
            else
            {
                part = p.FreeName("xl/worksheets/sheet", ".xml");
                var wbRels = p.Rels("xl/workbook.xml");
                string rid = XlsxPkg.NewRelId(wbRels);
                wbRels.Root.Add(new XElement(PR + "Relationship", new XAttribute("Id", rid), new XAttribute("Type", XlsxPkg.RelSheet),
                                             new XAttribute("Target", part.Substring("xl/".Length))));
                p.SetDoc(XlsxPkg.RelsOf("xl/workbook.xml"), wbRels);
                var sh = wb.Root.Element(M + "sheets");
                int sid = sh.Elements(M + "sheet").Select(x => (int?)x.Attribute("sheetId") ?? 0).DefaultIfEmpty(0).Max() + 1;
                var el = new XElement(M + "sheet", new XAttribute("name", name), new XAttribute("sheetId", sid), new XAttribute(XlsxPkg.R + "id", rid));
                sh.Add(el);
                target = new XlsxPkg.SheetRef { Name = name, RId = rid, Part = part, El = el, Index = sheets.Count };
                // tên định nghĩa riêng của sheet nguồn (vùng lọc, vùng in) → chép cho sheet mới
                var dn = wb.Root.Element(M + "definedNames");
                if (dn != null)
                    foreach (var x in dn.Elements(M + "definedName").Where(x => (string)x.Attribute("localSheetId") == src.Index.ToString(Inv)).ToList())
                    {
                        var n = new XElement(x);
                        n.SetAttributeValue("localSheetId", target.Index);
                        n.Value = x.Value.Replace("'" + src.Name.Replace("'", "''") + "'!", "'" + name.Replace("'", "''") + "'!").Replace(src.Name + "!", "'" + name + "'!");
                        // Excel xếp tên theo thứ tự chữ: đặt ngay sau tên cùng loại cuối cùng
                        var lastSame = dn.Elements(M + "definedName").LastOrDefault(y => (string)y.Attribute("name") == (string)x.Attribute("name"));
                        lastSame.AddAfterSelf(n);
                    }
                p.ContentOverride(part, "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
            }
            // nội dung = sheet nguồn
            var doc = p.Doc(src.Part);
            var rels = p.Rels(src.Part);
            var drop = new HashSet<string>();
            foreach (var r in rels.Root.Elements(PR + "Relationship").ToList())
            {
                string type = (string)r.Attribute("Type") ?? "";
                bool isDraw = type == XlsxPkg.RelDrawing;
                if (isDraw && keepDrawing)
                {
                    string dp = XlsxPkg.Resolve(src.Part, (string)r.Attribute("Target"));
                    string np = p.FreeName("xl/drawings/drawing", ".xml");
                    p.Put(np, p.Bytes(dp));
                    if (p.Has(XlsxPkg.RelsOf(dp))) p.Put(XlsxPkg.RelsOf(np), p.Bytes(XlsxPkg.RelsOf(dp)));
                    p.ContentOverride(np, "application/vnd.openxmlformats-officedocument.drawing+xml");
                    r.SetAttributeValue("Target", "../drawings/" + np.Substring("xl/drawings/".Length));
                }
                else if (isDraw || type.EndsWith("/vmlDrawing") || type.EndsWith("/comments") || type.EndsWith("/table") || type.EndsWith("/threadedComment"))
                { drop.Add((string)r.Attribute("Id")); r.Remove(); }
            }
            foreach (var e in doc.Root.Elements().Where(e => (e.Name.LocalName == "drawing" || e.Name.LocalName == "legacyDrawing" || e.Name.LocalName == "tableParts") &&
                                                         (e.Name.LocalName == "tableParts" || drop.Contains((string)e.Attribute(XlsxPkg.R + "id")))).ToList())
                e.Remove();
            p.SetDoc(XlsxPkg.RelsOf(part), rels);
            // chỉ sheet đích được chọn
            foreach (var s in sheets.Where(s => s.Part != null && s.Part != part && p.Has(s.Part)))
            {
                string txt = p.Text(s.Part);
                int i = txt.IndexOf("<sheetView ", StringComparison.Ordinal);
                if (i < 0) continue;
                int j = txt.IndexOf('>', i);
                string tag = txt.Substring(i, j - i);
                if (tag.Contains(" tabSelected=\"1\"")) p.SetText(s.Part, txt.Substring(0, i) + tag.Replace(" tabSelected=\"1\"", "") + txt.Substring(j));
            }
            foreach (var sv in doc.Descendants(M + "sheetView")) { sv.SetAttributeValue("tabSelected", "1"); sv.Elements(M + "selection").Remove(); }
            p.SetDoc(part, doc);
            var bv = wb.Root.Element(M + "bookViews");
            if (bv != null) foreach (var v in bv.Elements(M + "workbookView")) { v.SetAttributeValue("activeTab", target.Index); if ((int?)v.Attribute("firstSheet") > target.Index) v.SetAttributeValue("firstSheet", null); }
            target.El.SetAttributeValue("state", null);
            return target;
        }

        /// <summary>Ảnh cắt số bộ đếm (MoldCounter.CropFile) đặt vào ô NOTE của dòng khuôn – như ảnh khách đang dán.</summary>
        static void AddPictures(XlsxPkg p, string sheetPart, XDocument doc, Dictionary<int, XElement> rows, int col, List<Tuple<int, Rd>> pics, Result res)
        {
            var XDR = XlsxPkg.XDR; var A = XlsxPkg.A; var R = XlsxPkg.R; var PR = XlsxPkg.PR;
            // kích thước ô (điểm ảnh) từ độ rộng cột / chiều cao dòng
            double colW = 8.43;
            var cols = doc.Root.Element(XlsxPkg.M + "cols");
            if (cols != null)
                foreach (var c in cols.Elements(XlsxPkg.M + "col"))
                    if ((int)c.Attribute("min") <= col && (int)c.Attribute("max") >= col) colW = double.Parse((string)c.Attribute("width"), Inv);
            double defHt = 15;
            var fmt = doc.Root.Element(XlsxPkg.M + "sheetFormatPr");
            if (fmt != null && fmt.Attribute("defaultRowHeight") != null) defHt = double.Parse((string)fmt.Attribute("defaultRowHeight"), Inv);
            double cellW = Math.Floor(colW * 7 + 5), pad = 4;

            string dp = p.FreeName("xl/drawings/drawing", ".xml");
            var dr = new XElement(XDR + "wsDr", new XAttribute(XNamespace.Xmlns + "xdr", XDR.NamespaceName), new XAttribute(XNamespace.Xmlns + "a", A.NamespaceName));
            var drRels = new XDocument(new XElement(PR + "Relationships"));
            int n = 0;
            foreach (var pc in pics)
            {
                byte[] data = PhotoStore.Read(pc.Item2.Crop);
                if (data == null) continue;
                int iw, ih;
                if (!JpegSize(data, out iw, out ih)) continue;
                XElement row; rows.TryGetValue(pc.Item1, out row);
                double ht = row != null && row.Attribute("ht") != null ? double.Parse((string)row.Attribute("ht"), Inv) : defHt;
                double cellH = ht * 96 / 72;
                double sc = Math.Min((cellW - 2 * pad) / iw, (cellH - 2 * pad) / ih);
                long cx = (long)(iw * sc * 9525), cy = (long)(ih * sc * 9525);
                long offX = (long)((cellW * 9525 - cx) / 2), offY = (long)((cellH * 9525 - cy) / 2);
                n++;
                string media = p.FreeName("xl/media/mes_bodem", ".jpeg");
                p.Put(media, data);
                string rid = "rId" + n;
                drRels.Root.Add(new XElement(PR + "Relationship", new XAttribute("Id", rid), new XAttribute("Type", XlsxPkg.RelImage),
                                             new XAttribute("Target", "../media/" + media.Substring("xl/media/".Length))));
                dr.Add(new XElement(XDR + "oneCellAnchor",
                    new XElement(XDR + "from", new XElement(XDR + "col", col - 1), new XElement(XDR + "colOff", Math.Max(0, offX)),
                                               new XElement(XDR + "row", pc.Item1 - 1), new XElement(XDR + "rowOff", Math.Max(0, offY))),
                    new XElement(XDR + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                    new XElement(XDR + "pic",
                        new XElement(XDR + "nvPicPr", new XElement(XDR + "cNvPr", new XAttribute("id", n + 1), new XAttribute("name", "Bo dem " + n)),
                                     new XElement(XDR + "cNvPicPr", new XElement(A + "picLocks", new XAttribute("noChangeAspect", "1")))),
                        new XElement(XDR + "blipFill", new XElement(A + "blip", new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName), new XAttribute(R + "embed", rid)),
                                     new XElement(A + "stretch", new XElement(A + "fillRect"))),
                        new XElement(XDR + "spPr", new XElement(A + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                                                                 new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                                     new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")))),
                    new XElement(XDR + "clientData")));
            }
            if (n == 0) return;
            p.ContentDefault("jpeg", "image/jpeg");
            p.SetDoc(dp, new XDocument(dr));
            p.SetDoc(XlsxPkg.RelsOf(dp), drRels);
            p.ContentOverride(dp, "application/vnd.openxmlformats-officedocument.drawing+xml");
            var rels = p.Rels(sheetPart);
            string sid = XlsxPkg.NewRelId(rels);
            rels.Root.Add(new XElement(PR + "Relationship", new XAttribute("Id", sid), new XAttribute("Type", XlsxPkg.RelDrawing),
                                       new XAttribute("Target", "../drawings/" + dp.Substring("xl/drawings/".Length))));
            p.SetDoc(XlsxPkg.RelsOf(sheetPart), rels);
            var el = new XElement(XlsxPkg.M + "drawing", new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName), new XAttribute(R + "id", sid));
            var before = doc.Root.Elements().FirstOrDefault(e => new[] { "legacyDrawing", "legacyDrawingHF", "drawingHF", "picture", "oleObjects", "controls", "webPublishItems", "tableParts", "extLst" }.Contains(e.Name.LocalName));
            if (before != null) before.AddBeforeSelf(el); else doc.Root.Add(el);
            res.Images.Add(dp);
        }

        static bool JpegSize(byte[] b, out int w, out int h)
        {
            w = h = 0;
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return false;
            int i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) { i++; continue; }
                byte m = b[i + 1];
                if (m == 0xD8 || m == 0x01 || (m >= 0xD0 && m <= 0xD7)) { i += 2; continue; }
                int len = (b[i + 2] << 8) | b[i + 3];
                if ((m >= 0xC0 && m <= 0xC3) || (m >= 0xC5 && m <= 0xC7) || (m >= 0xC9 && m <= 0xCB) || (m >= 0xCD && m <= 0xCF))
                { h = (b[i + 5] << 8) | b[i + 6]; w = (b[i + 7] << 8) | b[i + 8]; return w > 0 && h > 0; }
                i += 2 + len;
            }
            return false;
        }

        // ------------------------------------------------------------ SEOWON: 1 sheet / tháng, mỗi khuôn 3 dòng
        static void Seowon(XlsxPkg p, DateTime d, DateTime prevCut, DateTime cut, Dictionary<string, Track> tracks, Result res)
        {
            var M = XlsxPkg.M;
            var wb = p.Doc("xl/workbook.xml");
            var sheets = p.Sheets(wb);
            Func<DateTime, XlsxPkg.SheetRef> monthSheet = m => sheets.FirstOrDefault(s => s.Name.Trim() == m.ToString("MM.yyyy"));
            var sh = monthSheet(d);
            var sst = p.SharedStrings;
            bool newMonth = false;
            if (sh == null)
            {
                var pm = monthSheet(new DateTime(d.Year, d.Month, 1).AddMonths(-1));
                if (pm == null) throw new ApiException(400, "File gốc không có sheet tháng " + d.ToString("MM.yyyy") + " hoặc tháng trước.");
                sh = CopySheet(p, wb, sheets, pm, null, d.ToString("MM.yyyy") + (pm.Name.EndsWith(" ") ? " " : ""), true);
                newMonth = true;
            }
            res.Sheet = sh.Name;
            var doc = p.Doc(sh.Part);
            var rows = Cells.Rows(doc);
            // dòng tiêu đề: có ô "Asset No"; cột ngày 1..31 = số trong dòng tiêu đề
            int hdr = rows.Where(r => r.Key <= 15).Select(r => r.Key).FirstOrDefault(r => r > 0 && rows[r].Elements(M + "c").Any(c => (Cells.Text(c, sst) ?? "").Trim().StartsWith("Asset", StringComparison.OrdinalIgnoreCase)));
            if (hdr == 0) throw new ApiException(400, "Không tìm thấy dòng tiêu đề (Asset No) trong sheet " + sh.Name + ".");
            var dayCol = new Dictionary<int, int>();
            int cAsset = 5, cItem = 4, cKind = 11;
            foreach (var c in rows[hdr].Elements(M + "c"))
            {
                int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
                string tx = (Cells.Text(c, sst) ?? "").Trim();
                double? nv = Cells.Num(c);
                if (nv.HasValue && nv >= 1 && nv <= 31 && nv == Math.Floor(nv.Value)) dayCol[(int)nv.Value] = ci;
                else if (tx.StartsWith("Asset", StringComparison.OrdinalIgnoreCase)) cAsset = ci;
                else if (tx.Equals("Item", StringComparison.OrdinalIgnoreCase)) cItem = ci;
                else if (tx.StartsWith("Hạng mục", StringComparison.OrdinalIgnoreCase)) cKind = ci;
            }
            if (!dayCol.ContainsKey(1) || !dayCol.ContainsKey(d.Day)) throw new ApiException(400, "Sheet " + sh.Name + " không có cột ngày " + d.Day + ".");
            int c1 = dayCol[1], cLast = dayCol.Values.Max(), cD = dayCol[d.Day], cStart = c1 - 1;
            int daysIn = DateTime.DaysInMonth(d.Year, d.Month);

            if (newMonth)
            {
                // tiêu đề "THÁNG mm/yyyy", hiện lại mọi cột ngày
                foreach (var c in doc.Descendants(M + "c").Where(x => Regex.IsMatch(Cells.Text(x, sst) ?? "", @"THÁNG\s*\d{1,2}/\d{4}", RegexOptions.IgnoreCase)).ToList())
                    Cells.SetInline(c, Regex.Replace(Cells.Text(c, sst), @"(THÁNG\s*)\d{1,2}/\d{4}", "${1}" + d.ToString("MM/yyyy"), RegexOptions.IgnoreCase));
                var colsEl = doc.Root.Element(M + "cols");
                if (colsEl != null) foreach (var c in colsEl.Elements(M + "col").Where(x => (int)x.Attribute("max") >= c1 && (int)x.Attribute("min") <= cLast)) c.SetAttributeValue("hidden", null);
            }

            foreach (var kv in rows.Where(r => r.Key > hdr).OrderBy(r => r.Key).ToList())
            {
                if (!string.Equals((Cells.Text(Cells.Get(kv.Value, cKind), sst) ?? "").Trim(), "Shot ngày", StringComparison.OrdinalIgnoreCase)) continue;
                int r0 = kv.Key;
                XElement rowDay = kv.Value, rowCum, rowPm;
                rows.TryGetValue(r0 + 1, out rowCum); rows.TryGetValue(r0 + 2, out rowPm);
                if (rowCum == null) continue;
                string asset = Cells.Text(Cells.Get(rowCum, cAsset), sst);
                string item = Cells.Text(Cells.Get(rowCum, cItem), sst);
                if (string.IsNullOrWhiteSpace(asset)) continue;
                var t = Find(tracks, asset);
                AddCommon(res, asset, item, t);
                WarnPendingReset(res, asset, item, t, cut);
                if (newMonth)
                {
                    // đầu tháng: cộng dồn / shot PM đầu kỳ = số cuối tháng trước, xóa shot ngày
                    var st = Cells.Get(rowCum, cStart); double? lastCum = Cells.Num(Cells.Get(rowCum, cLast));
                    if (st != null && lastCum.HasValue && !Cells.IsSharedMaster(st)) Cells.SetNum(st, lastCum.Value);
                    if (rowPm != null)
                    {
                        var sp = Cells.Get(rowPm, cStart); double? lastPm = Cells.Num(Cells.Get(rowPm, cLast));
                        if (sp != null && lastPm.HasValue && !Cells.IsSharedMaster(sp)) Cells.SetNum(sp, lastPm.Value);
                    }
                    for (int ci = c1; ci <= cLast; ci++) { var x = Cells.Get(rowDay, ci); if (x != null && !Cells.IsSharedMaster(x)) Cells.Clear(x); }
                }
                if (t != null)
                {
                    int cPrev = cD - 1;
                    double? prevVal = Cells.Num(Cells.Get(rowCum, cPrev));
                    var u = Compute(t, prevCut, cut, prevVal, null);
                    if (u != null && u.NeedOffset) res.Warn(asset, item, t, u.Warn, true);
                    else if (u != null)
                    {
                        string style = DayStyle(rowDay, rows, c1, cLast, cKind, sst);
                        var cell = Cells.Ensure(rowDay, cD, style);
                        if (Cells.IsSharedMaster(cell)) res.Warn(asset, item, t, "Ô shot ngày là công thức dùng chung – không điền tự động");
                        else
                        {
                            string expr = u.Expr ?? u.Cum.ToString(Inv);
                            Cells.SetFormula(cell, expr + "-" + Cells.ColName(cPrev) + (r0 + 1), u.Cum - (prevVal ?? 0));
                            res.Updated++;
                            if (u.Warn != null) res.Warn(asset, item, t, u.Warn);
                        }
                    }
                }
                // giá trị lưu sẵn: cộng dồn / shot PM theo shot ngày
                double cum = Cells.Num(Cells.Get(rowCum, cStart)) ?? 0, pmv = rowPm == null ? 0 : (Cells.Num(Cells.Get(rowPm, cStart)) ?? 0);
                for (int ci = c1; ci <= cLast; ci++)
                {
                    double sd = Cells.Num(Cells.Get(rowDay, ci)) ?? 0;
                    var cc = Cells.Get(rowCum, ci);
                    if (cc != null && cc.Element(M + "f") != null) { cum += sd; Cells.SetCached(cc, cum); } else cum = Cells.Num(cc) ?? cum + sd;
                    if (rowPm != null)
                    {
                        var pc = Cells.Get(rowPm, ci);
                        if (pc != null && pc.Element(M + "f") != null) { pmv += sd; Cells.SetCached(pc, pmv); } else pmv = Cells.Num(pc) ?? pmv + sd;
                    }
                }
            }
            p.SetDoc(sh.Part, doc);
            p.RecalcOnOpen(wb);
            p.SetDoc("xl/workbook.xml", wb);
        }

        /// <summary>Định dạng ô shot ngày: lấy theo các ô shot ngày khách đã nhập trong sheet (phổ biến nhất).</summary>
        static string _dayStyle;
        static string DayStyle(XElement row, Dictionary<int, XElement> rows, int c1, int cLast, int cKind, List<string> sst)
        {
            var styles = new Dictionary<string, int>();
            foreach (var r in rows.Values)
            {
                if (!string.Equals((Cells.Text(Cells.Get(r, cKind), sst) ?? "").Trim(), "Shot ngày", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var c in r.Elements(XlsxPkg.M + "c"))
                {
                    int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
                    if (ci < c1 || ci > cLast || c.Element(XlsxPkg.M + "v") == null) continue;
                    string s = (string)c.Attribute("s") ?? "";
                    int n; styles.TryGetValue(s, out n); styles[s] = n + 1;
                }
            }
            _dayStyle = styles.Count == 0 ? null : styles.OrderByDescending(x => x.Value).First().Key;
            return _dayStyle;
        }

        // ------------------------------------------------------------ UIL: 1 sheet cả năm, ngày = 2 cột Day / Counter, dòng Location = KB
        static XlsxPkg.SheetRef UilSheet(List<XlsxPkg.SheetRef> sheets)
        {
            return sheets.FirstOrDefault(s => s.Name.IndexOf("INECTION", StringComparison.OrdinalIgnoreCase) >= 0 || s.Name.IndexOf("INJECTION", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static void Uil(XlsxPkg p, DateTime d, DateTime prevCut, DateTime cut, Dictionary<string, Track> tracks, Result res)
        {
            var wb = p.Doc("xl/workbook.xml");
            var sheets = p.Sheets(wb);
            var sh = UilSheet(sheets);
            if (sh == null) throw new ApiException(400, "File không có sheet RUBBER,INECTION.");
            res.Sheet = sh.Name;
            var sst = p.SharedStrings;
            string text = p.Text(sh.Part);                             // ~90 MB – sửa từng dòng bằng chuỗi, không dựng cả cây XML
            int rootEnd = text.IndexOf('>', text.IndexOf("<worksheet", StringComparison.Ordinal));
            string rootOpen = text.Substring(text.IndexOf("<worksheet", StringComparison.Ordinal), rootEnd - text.IndexOf("<worksheet", StringComparison.Ordinal) + 1);

            Func<int, Tuple<int, int>> span = rn =>
            {
                int a = text.IndexOf("<row r=\"" + rn + "\"", StringComparison.Ordinal);
                if (a < 0) return null;
                int gt = text.IndexOf('>', a);
                if (text[gt - 1] == '/') return Tuple.Create(a, gt + 1);
                int b = text.IndexOf("</row>", gt, StringComparison.Ordinal);
                return Tuple.Create(a, b + 6);
            };
            Func<Tuple<int, int>, XElement> parse = sp => XElement.Parse(rootOpen + text.Substring(sp.Item1, sp.Item2 - sp.Item1) + "</worksheet>").Elements().First();

            // tiêu đề: dòng có ô "Asset" + dòng ngày phía trên (số ngày Excel ở cột Counter)
            int hdr = 0; XElement hdrRow = null;
            for (int rn = 1; rn <= 10 && hdr == 0; rn++)
            {
                var sp = span(rn); if (sp == null) continue;
                var row = parse(sp);
                if (row.Elements(XlsxPkg.M + "c").Any(c => (Cells.Text(c, sst) ?? "").StartsWith("Asset", StringComparison.OrdinalIgnoreCase))) { hdr = rn; hdrRow = row; }
            }
            if (hdr == 0) throw new ApiException(400, "Không tìm thấy dòng tiêu đề (Asset No) trong sheet " + sh.Name + ".");
            int cAsset = 0, cLoc = 0, cItem = 0, cFirst = 0;
            foreach (var c in hdrRow.Elements(XlsxPkg.M + "c"))
            {
                string tx = (Cells.Text(c, sst) ?? "").Trim(); int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r")));
                if (tx.StartsWith("Asset", StringComparison.OrdinalIgnoreCase)) cAsset = ci;
                else if (tx.Equals("Location", StringComparison.OrdinalIgnoreCase)) cLoc = ci;
                else if (tx.Equals("Production Name", StringComparison.OrdinalIgnoreCase)) cItem = ci;
                else if (tx.Equals("Day", StringComparison.OrdinalIgnoreCase) && cFirst == 0) cFirst = ci;
            }
            var dsp = span(hdr - 1);
            if (dsp == null || cAsset == 0 || cLoc == 0) throw new ApiException(400, "Sheet " + sh.Name + " không đúng mẫu UIL (thiếu Asset No / Location / dòng ngày).");
            double serial = Math.Floor(Cells.Serial(d));
            var dateCell = parse(dsp).Elements(XlsxPkg.M + "c").FirstOrDefault(c => Cells.Num(c) == serial);
            if (dateCell == null) throw new ApiException(400, "Sheet " + sh.Name + " không có cột ngày " + d.ToString("dd/MM/yyyy") + " (file năm khác?).");
            int cCnt = Cells.ColNum(Cells.ColOf((string)dateCell.Attribute("r"))), cDay = cCnt - 1;

            // các dòng Location = KB
            var kb = new HashSet<string>();
            for (int i = 0; i < sst.Count; i++) if (sst[i].Trim().Equals("KB", StringComparison.OrdinalIgnoreCase)) kb.Add(i.ToString(Inv));
            string locCol = Cells.ColName(cLoc);
            var rx = new Regex("<c r=\"" + locCol + "(\\d+)\"([^>]*)>(?:<f[^>]*>[^<]*</f>|<f[^>]*/>)?<v>([^<]*)</v>");
            var kbRows = new List<int>();
            foreach (Match m in rx.Matches(text))
            {
                string attrs = m.Groups[2].Value, v = m.Groups[3].Value;
                bool isKb = attrs.Contains("t=\"s\"") ? kb.Contains(v) : v.Trim().Equals("KB", StringComparison.OrdinalIgnoreCase);
                if (isKb) kbRows.Add(int.Parse(m.Groups[1].Value, Inv));
            }
            var kbSet = new HashSet<int>(kbRows.Where(x => x > hdr));
            var edits = new List<Tuple<int, int, string>>();
            foreach (int rn in kbSet.OrderBy(x => x))
            {
                var sp = span(rn); if (sp == null) continue;
                var wrap = XElement.Parse(rootOpen + text.Substring(sp.Item1, sp.Item2 - sp.Item1) + "</worksheet>");
                var row = wrap.Elements().First();
                string asset = Cells.Text(Cells.Get(row, cAsset), sst), item = cItem > 0 ? Cells.Text(Cells.Get(row, cItem), sst) : null;
                if (string.IsNullOrWhiteSpace(asset)) continue;
                var t = Find(tracks, asset);
                AddCommon(res, asset, item, t);
                WarnPendingReset(res, asset, item, t, cut);
                if (t == null) continue;
                var u = t.Window(prevCut, cut);
                if (u.Count == 0) continue;
                var last = u[u.Count - 1];
                var cntCell = Cells.Ensure(row, cCnt, null);
                if (Cells.IsSharedMaster(cntCell)) { res.Warn(asset, item, t, "Ô Counter là công thức dùng chung – không điền tự động"); continue; }
                if (cntCell.Attribute("s") == null) { var nb = Cells.Get(row, cCnt - 2); if (nb != null && nb.Attribute("s") != null) cntCell.SetAttributeValue("s", (string)nb.Attribute("s")); }
                Cells.SetNum(cntCell, last.V);                          // UIL ghi số trên bộ đếm, cột Day tự trừ số lớn nhất trước đó
                double maxPrev = row.Elements(XlsxPkg.M + "c").Where(c => { int ci = Cells.ColNum(Cells.ColOf((string)c.Attribute("r"))); return ci >= (cFirst > 0 ? cFirst : 1) && ci < cDay; })
                                    .Select(c => Cells.Num(c) ?? double.MinValue).DefaultIfEmpty(0).Max();
                if (maxPrev == double.MinValue) maxPrev = 0;
                var dayCell = Cells.Ensure(row, cDay, null);
                if (dayCell.Attribute("s") == null) { var nb = Cells.Get(row, cDay - 2); if (nb != null && nb.Attribute("s") != null) dayCell.SetAttributeValue("s", (string)nb.Attribute("s")); }
                if (dayCell.Element(XlsxPkg.M + "f") == null && !Cells.IsSharedMaster(dayCell))
                {
                    string cn = Cells.ColName(cCnt), first = Cells.ColName(cFirst > 0 ? cFirst : cDay);
                    Cells.SetFormula(dayCell, "IF(" + cn + rn + "=0,\"\"," + cn + rn + "-MAX($" + first + rn + ":" + Cells.ColName(cDay - 1) + rn + "))", last.V - maxPrev);
                }
                else Cells.SetCached(dayCell, last.V - maxPrev);
                res.Updated++;
                if (last.V < maxPrev) res.Warn(asset, item, t, "Số bộ đếm " + last.V.ToString("N0", Vi) + " nhỏ hơn số đã ghi trước " + maxPrev.ToString("N0", Vi) + (u.Any(x => x.Reset) ? " (bộ đếm đã thay / về 0)" : ""));
                string s = wrap.ToString(SaveOptions.DisableFormatting);
                int a = s.IndexOf("<row", StringComparison.Ordinal), b = s.LastIndexOf("</worksheet>", StringComparison.Ordinal);
                edits.Add(Tuple.Create(sp.Item1, sp.Item2, s.Substring(a, b - a)));
            }
            if (edits.Count > 0)
            {
                var sb = new StringBuilder(text.Length + 4096);
                int pos = 0;
                foreach (var e in edits.OrderBy(x => x.Item1)) { sb.Append(text, pos, e.Item1 - pos); sb.Append(e.Item3); pos = e.Item2; }
                sb.Append(text, pos, text.Length - pos);
                text = sb.ToString();
                p.SetText(sh.Part, text);
            }
            UilKeepKb(p, wb, sheets, sh, hdr, cAsset, kbSet, text, sst, res);
            text = null;
            p.RecalcOnOpen(wb);
            p.SetDoc("xl/workbook.xml", wb);
        }

    }
}
