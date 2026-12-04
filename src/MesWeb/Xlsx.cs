using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MesWeb
{
    /// <summary>
    /// Sửa trực tiếp file .xlsx có sẵn (21/11/2026 – báo cáo shot khách hàng): mở gói zip, đọc / ghi từng phần XML,
    /// giữ nguyên mọi thứ không đụng tới (định dạng, logo, ảnh, công thức, định dạng có điều kiện...).
    /// Không dùng thư viện ngoài (.NET Framework: System.IO.Compression + System.Xml.Linq).
    /// </summary>
    internal class XlsxPkg
    {
        public static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        public static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        public static readonly XNamespace PR = "http://schemas.openxmlformats.org/package/2006/relationships";
        public static readonly XNamespace CT = "http://schemas.openxmlformats.org/package/2006/content-types";
        public static readonly XNamespace XDR = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
        public static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        public const string RelSheet = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
        public const string RelDrawing = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing";
        public const string RelImage = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
        const string Decl = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

        readonly List<string> _order = new List<string>();
        readonly Dictionary<string, byte[]> _parts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        const long MaxUnpackedBytes = 250L * 1024 * 1024;
        const int MaxEntries = 5000;

        public static XlsxPkg Load(string path)
        {
            var p = new XlsxPkg();
            long total = 0; int count = 0;
            var buf = new byte[65536];
            using (var z = ZipFile.OpenRead(path))
                foreach (var e in z.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    if (++count > MaxEntries) throw new ApiException(413, "File Excel chứa quá nhiều thành phần (vượt giới hạn an toàn).");
                    using (var s = e.Open())
                    using (var ms = new MemoryStream())
                    {
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += n;
                            if (total > MaxUnpackedBytes) throw new ApiException(413, "File Excel quá lớn sau giải nén (tối đa 250 MB).");
                            ms.Write(buf, 0, n);
                        }
                        p._order.Add(e.FullName); p._parts[e.FullName] = ms.ToArray();
                    }
                }
            if (!p.Has("xl/workbook.xml")) throw new ApiException(400, "File không phải Excel .xlsx hợp lệ (không có xl/workbook.xml).");
            return p;
        }

        /// <summary>Ghi ra file tạm rồi đổi tên (không để lại file hỏng nếu lỗi giữa chừng).</summary>
        public void Save(string path)
        {
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var n in _order)
                {
                    var e = z.CreateEntry(n, CompressionLevel.Optimal);
                    using (var s = e.Open()) { var b = _parts[n]; s.Write(b, 0, b.Length); }
                }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public bool Has(string n) { return _parts.ContainsKey(n); }
        public IEnumerable<string> Names { get { return _order; } }
        public byte[] Bytes(string n) { return _parts[n]; }

        public void Put(string n, byte[] data)
        {
            if (!_parts.ContainsKey(n)) _order.Add(n);
            _parts[n] = data;
        }

        public void Remove(string n)
        {
            if (!_parts.Remove(n)) return;
            _order.RemoveAll(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase));
        }

        public string Text(string n)
        {
            var b = _parts[n];
            int o = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            return Encoding.UTF8.GetString(b, o, b.Length - o);
        }

        public void SetText(string n, string s) { Put(n, new UTF8Encoding(false).GetBytes(s)); }
        public XDocument Doc(string n) { return XDocument.Parse(Text(n), LoadOptions.PreserveWhitespace); }
        public void SetDoc(string n, XDocument d) { SetText(n, Decl + d.Root.ToString(SaveOptions.DisableFormatting)); }

        // ------------------------------------------------------------ quan hệ (rels)
        public static string RelsOf(string part)
        {
            int i = part.LastIndexOf('/');
            return (i < 0 ? "" : part.Substring(0, i + 1)) + "_rels/" + part.Substring(i + 1) + ".rels";
        }

        /// <summary>Đường dẫn phần trong gói từ Target của quan hệ (tương đối với thư mục của phần nguồn, hoặc tuyệt đối "/xl/...").</summary>
        public static string Resolve(string fromPart, string target)
        {
            if (target.StartsWith("/")) return target.TrimStart('/');
            int i = fromPart.LastIndexOf('/');
            var segs = new List<string>((i < 0 ? "" : fromPart.Substring(0, i)).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (var s in target.Split('/'))
            {
                if (s == "..") { if (segs.Count > 0) segs.RemoveAt(segs.Count - 1); }
                else if (s != "." && s != "") segs.Add(s);
            }
            return string.Join("/", segs);
        }

        public XDocument Rels(string part)
        {
            string n = RelsOf(part);
            return Has(n) ? Doc(n) : new XDocument(new XElement(PR + "Relationships"));
        }

        public static string NewRelId(XDocument rels)
        {
            int max = 0;
            foreach (var r in rels.Root.Elements(PR + "Relationship"))
            {
                int k;
                string id = (string)r.Attribute("Id") ?? "";
                if (id.StartsWith("rId") && int.TryParse(id.Substring(3), out k) && k > max) max = k;
            }
            return "rId" + (max + 1);
        }

        /// <summary>Tên phần mới chưa dùng: prefix + số + suffix (VD "xl/worksheets/sheet" 124 ".xml").</summary>
        public string FreeName(string prefix, string suffix)
        {
            int max = 0;
            foreach (var n in _order)
                if (n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    int k;
                    if (int.TryParse(n.Substring(prefix.Length, n.Length - prefix.Length - suffix.Length), out k) && k > max) max = k;
                }
            return prefix + (max + 1) + suffix;
        }

        // ------------------------------------------------------------ [Content_Types].xml
        public void ContentOverride(string part, string type)
        {
            var d = Doc("[Content_Types].xml");
            string pn = "/" + part;
            var o = d.Root.Elements(CT + "Override").FirstOrDefault(x => string.Equals((string)x.Attribute("PartName"), pn, StringComparison.OrdinalIgnoreCase));
            if (type == null) { if (o != null) o.Remove(); }
            else if (o == null) d.Root.Add(new XElement(CT + "Override", new XAttribute("PartName", pn), new XAttribute("ContentType", type)));
            else o.SetAttributeValue("ContentType", type);
            SetDoc("[Content_Types].xml", d);
        }

        public void ContentDefault(string ext, string type)
        {
            var d = Doc("[Content_Types].xml");
            if (d.Root.Elements(CT + "Default").Any(x => string.Equals((string)x.Attribute("Extension"), ext, StringComparison.OrdinalIgnoreCase))) return;
            d.Root.AddFirst(new XElement(CT + "Default", new XAttribute("Extension", ext), new XAttribute("ContentType", type)));
            SetDoc("[Content_Types].xml", d);
        }

        // ------------------------------------------------------------ workbook
        internal class SheetRef { public string Name, RId, Part; public XElement El; public int Index; }

        public List<SheetRef> Sheets(XDocument wb)
        {
            var rels = Rels("xl/workbook.xml");
            var list = new List<SheetRef>();
            int i = 0;
            foreach (var s in wb.Root.Element(M + "sheets").Elements(M + "sheet"))
            {
                string rid = (string)s.Attribute(R + "id");
                var rel = rels.Root.Elements(PR + "Relationship").FirstOrDefault(x => (string)x.Attribute("Id") == rid);
                list.Add(new SheetRef { Name = (string)s.Attribute("name"), RId = rid, El = s, Index = i++,
                                        Part = rel == null ? null : Resolve("xl/workbook.xml", (string)rel.Attribute("Target")) });
            }
            return list;
        }

        static string OwnerOfRels(string relsPart)
        {
            if (string.Equals(relsPart, "_rels/.rels", StringComparison.OrdinalIgnoreCase)) return "";
            int idx = relsPart.LastIndexOf("/_rels/", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            string file = relsPart.Substring(idx + 7);
            if (file.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) file = file.Substring(0, file.Length - 5);
            return relsPart.Substring(0, idx + 1) + file;
        }

        static bool RefsSheet(string expr, string sheetName)
        {
            if (string.IsNullOrEmpty(expr) || string.IsNullOrEmpty(sheetName)) return false;
            string q = "'" + sheetName.Replace("'", "''") + "'!";
            if (expr.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return Regex.IsMatch(expr, @"(^|[^A-Za-z0-9_'])" + Regex.Escape(sheetName) + "!", RegexOptions.IgnoreCase);
        }

        /// <summary>Xóa các sheet không thỏa <paramref name="keep"/>, dọn rels / content-types / drawing-media mồ côi, definedNames và activeTab.</summary>
        public void RemoveSheets(XDocument wb, Func<SheetRef, bool> keep, string activePart = null)
        {
            var sheets = Sheets(wb);
            var kept = new List<SheetRef>();
            var dropped = new List<SheetRef>();
            foreach (var s in sheets)
                if (keep(s)) kept.Add(s); else dropped.Add(s);
            if (kept.Count == 0) return;

            var newIdx = new Dictionary<int, int>();
            for (int i = 0; i < kept.Count; i++) newIdx[kept[i].Index] = i;

            if (dropped.Count > 0)
            {
                var wbRels = Rels("xl/workbook.xml");
                var droppedRids = new HashSet<string>(dropped.Select(s => s.RId).Where(id => id != null));
                wbRels.Root.Elements(PR + "Relationship").Where(r => droppedRids.Contains((string)r.Attribute("Id"))).Remove();
                SetDoc(RelsOf("xl/workbook.xml"), wbRels);

                var dn = wb.Root.Element(M + "definedNames");
                if (dn != null)
                {
                    foreach (var x in dn.Elements(M + "definedName").ToList())
                    {
                        var lsid = (string)x.Attribute("localSheetId");
                        if (lsid != null)
                        {
                            int oldId, nid;
                            if (int.TryParse(lsid, out oldId) && newIdx.TryGetValue(oldId, out nid))
                                x.SetAttributeValue("localSheetId", nid);
                            else x.Remove();
                        }
                        else if (dropped.Any(s => RefsSheet(x.Value, s.Name))) x.Remove();
                    }
                    if (!dn.Elements(M + "definedName").Any()) dn.Remove();
                }

                var queue = new Queue<string>();
                var removedParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in dropped)
                {
                    s.El.Remove();
                    if (string.IsNullOrEmpty(s.Part)) continue;
                    string rp = RelsOf(s.Part);
                    if (Has(rp))
                    {
                        foreach (var r in Doc(rp).Root.Elements(PR + "Relationship"))
                        {
                            if (string.Equals((string)r.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                            string tgt = (string)r.Attribute("Target");
                            if (!string.IsNullOrEmpty(tgt) && !tgt.StartsWith("#")) queue.Enqueue(Resolve(s.Part, tgt));
                        }
                        Remove(rp); removedParts.Add(rp);
                    }
                    if (Has(s.Part)) { Remove(s.Part); removedParts.Add(s.Part); }
                }

                // Đếm tham chiếu từ mọi .rels còn lại để chỉ xóa drawing / media / printerSettings / vmlDrawing khi không còn chỗ nào dùng
                var refCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var rn in _order.Where(n => n.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    string owner = OwnerOfRels(rn);
                    foreach (var r in Doc(rn).Root.Elements(PR + "Relationship"))
                    {
                        if (string.Equals((string)r.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                        string tgt = (string)r.Attribute("Target");
                        if (string.IsNullOrEmpty(tgt) || tgt.StartsWith("#")) continue;
                        string p = Resolve(owner, tgt);
                        int c; refCount.TryGetValue(p, out c); refCount[p] = c + 1;
                    }
                }

                while (queue.Count > 0)
                {
                    string part = queue.Dequeue();
                    int c;
                    if (refCount.TryGetValue(part, out c) && c > 0) continue;
                    if (!Has(part)) continue;
                    string rp = RelsOf(part);
                    if (Has(rp))
                    {
                        foreach (var r in Doc(rp).Root.Elements(PR + "Relationship"))
                        {
                            if (string.Equals((string)r.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                            string tgt = (string)r.Attribute("Target");
                            if (string.IsNullOrEmpty(tgt) || tgt.StartsWith("#")) continue;
                            string child = Resolve(part, tgt);
                            int cc; if (refCount.TryGetValue(child, out cc) && cc > 0) refCount[child] = cc - 1;
                            queue.Enqueue(child);
                        }
                        Remove(rp); removedParts.Add(rp);
                    }
                    Remove(part); removedParts.Add(part);
                }

                if (removedParts.Count > 0 && Has("[Content_Types].xml"))
                {
                    var ct = Doc("[Content_Types].xml");
                    ct.Root.Elements(CT + "Override")
                        .Where(x => { var pn = (string)x.Attribute("PartName"); return pn != null && pn.StartsWith("/") && removedParts.Contains(pn.Substring(1)); })
                        .Remove();
                    SetDoc("[Content_Types].xml", ct);
                }
            }

            int activeIdx = 0;
            if (activePart != null)
            {
                int idx = kept.FindIndex(s => string.Equals(s.Part, activePart, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) activeIdx = idx;
                foreach (var s in kept.Where(s => s.Part != null && !string.Equals(s.Part, activePart, StringComparison.OrdinalIgnoreCase) && Has(s.Part)))
                {
                    string txt = Text(s.Part);
                    int i = txt.IndexOf("<sheetView ", StringComparison.Ordinal);
                    if (i < 0) continue;
                    int j = txt.IndexOf('>', i);
                    if (j < 0) continue;
                    string tag = txt.Substring(i, j - i);
                    if (tag.Contains(" tabSelected=\"1\"")) SetText(s.Part, txt.Substring(0, i) + tag.Replace(" tabSelected=\"1\"", "") + txt.Substring(j));
                }
            }
            var bv = wb.Root.Element(M + "bookViews");
            if (bv != null)
                foreach (var v in bv.Elements(M + "workbookView")) { v.SetAttributeValue("activeTab", activeIdx); v.SetAttributeValue("firstSheet", 0); }
        }

        /// <summary>
        /// Excel tự tính lại mọi công thức khi mở (giá trị lưu sẵn trong file vẫn được MES tính trước cho các ô chính).
        /// Bỏ calcChain.xml (danh sách ô công thức) – Excel tự dựng lại; giữ lại sẽ lỗi khi ô công thức thay đổi.
        /// </summary>
        public void RecalcOnOpen(XDocument wb)
        {
            var cp = wb.Root.Element(M + "calcPr");
            if (cp == null)
            {
                cp = new XElement(M + "calcPr");
                var after = wb.Root.Element(M + "definedNames") ?? wb.Root.Element(M + "sheets");
                after.AddAfterSelf(cp);
            }
            cp.SetAttributeValue("fullCalcOnLoad", "1");
            if (Has("xl/calcChain.xml"))
            {
                Remove("xl/calcChain.xml");
                var rels = Rels("xl/workbook.xml");
                rels.Root.Elements(PR + "Relationship").Where(x => ((string)x.Attribute("Target") ?? "").EndsWith("calcChain.xml", StringComparison.OrdinalIgnoreCase)).Remove();
                SetDoc(RelsOf("xl/workbook.xml"), rels);
                ContentOverride("xl/calcChain.xml", null);
            }
        }

        List<string> _sst;
        /// <summary>Bảng chuỗi dùng chung (sharedStrings.xml) – chỉ đọc.</summary>
        public List<string> SharedStrings
        {
            get
            {
                if (_sst != null) return _sst;
                _sst = new List<string>();
                if (!Has("xl/sharedStrings.xml")) return _sst;
                var d = XDocument.Parse(Text("xl/sharedStrings.xml"));
                foreach (var si in d.Root.Elements(M + "si"))
                    _sst.Add(string.Concat(si.Descendants(M + "t").Select(t => t.Value)));
                return _sst;
            }
        }
    }

    /// <summary>Đọc / ghi ô trong XML của sheet.</summary>
    internal static class Cells
    {
        static readonly XNamespace M = XlsxPkg.M;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static int ColNum(string col)
        {
            int n = 0;
            foreach (char ch in col.ToUpperInvariant()) if (ch >= 'A' && ch <= 'Z') n = n * 26 + (ch - 'A' + 1);
            return n;
        }

        public static string ColName(int n)
        {
            var s = "";
            while (n > 0) { int m = (n - 1) % 26; s = (char)('A' + m) + s; n = (n - 1) / 26; }
            return s;
        }

        public static string ColOf(string cellRef) { return new string(cellRef.TakeWhile(char.IsLetter).ToArray()); }

        public static Dictionary<int, XElement> Rows(XDocument sheet)
        {
            var d = new Dictionary<int, XElement>();
            foreach (var r in sheet.Root.Element(M + "sheetData").Elements(M + "row"))
            {
                int n;
                if (int.TryParse((string)r.Attribute("r"), out n)) d[n] = r;
            }
            return d;
        }

        public static XElement Get(XElement row, int col)
        {
            if (row == null) return null;
            string name = ColName(col);
            foreach (var c in row.Elements(M + "c"))
                if (string.Equals(ColOf((string)c.Attribute("r") ?? ""), name, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        /// <summary>Ô (tạo mới đúng thứ tự cột nếu chưa có, kiểu định dạng = style).</summary>
        public static XElement Ensure(XElement row, int col, string style)
        {
            var c = Get(row, col);
            if (c != null) return c;
            int rn = int.Parse((string)row.Attribute("r"));
            c = new XElement(M + "c", new XAttribute("r", ColName(col) + rn));
            if (!string.IsNullOrEmpty(style)) c.SetAttributeValue("s", style);
            var after = row.Elements(M + "c").LastOrDefault(x => ColNum(ColOf((string)x.Attribute("r"))) < col);
            if (after != null) after.AddAfterSelf(c); else row.AddFirst(c);
            UpdateSpans(row, col);
            return c;
        }

        static void UpdateSpans(XElement row, int col)
        {
            var sp = (string)row.Attribute("spans");
            if (sp == null) return;
            var p = sp.Split(':');
            int a, b;
            if (p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b))
                row.SetAttributeValue("spans", Math.Min(a, col) + ":" + Math.Max(b, col));
        }

        public static double? Num(XElement c)
        {
            if (c == null) return null;
            string t = (string)c.Attribute("t");
            if (t != null && t != "n") return null;
            var v = c.Element(M + "v");
            double d;
            return v != null && double.TryParse(v.Value, NumberStyles.Float, Inv, out d) ? d : (double?)null;
        }

        public static string Text(XElement c, List<string> sst)
        {
            if (c == null) return null;
            string t = (string)c.Attribute("t");
            if (t == "inlineStr") return string.Concat(c.Descendants(M + "t").Select(x => x.Value));
            var v = c.Element(M + "v");
            if (v == null) return null;
            if (t == "s") { int i; return int.TryParse(v.Value, out i) && i >= 0 && i < sst.Count ? sst[i] : null; }
            return v.Value;
        }

        public static string Formula(XElement c)
        {
            var f = c == null ? null : c.Element(M + "f");
            return f == null ? null : f.Value;
        }

        /// <summary>Ô là gốc của công thức dùng chung (các ô khác tham chiếu tới) – không được ghi đè.</summary>
        public static bool IsSharedMaster(XElement c)
        {
            var f = c == null ? null : c.Element(M + "f");
            return f != null && (string)f.Attribute("t") == "shared" && f.Attribute("ref") != null;
        }

        static void Strip(XElement c)
        {
            c.SetAttributeValue("t", null);
            c.Elements(M + "f").Remove(); c.Elements(M + "v").Remove(); c.Elements(M + "is").Remove();
        }

        public static void SetNum(XElement c, double v)
        {
            Strip(c);
            c.Add(new XElement(M + "v", v.ToString("R", Inv)));
        }

        public static void SetFormula(XElement c, string formula, double v)
        {
            Strip(c);
            c.Add(new XElement(M + "f", formula), new XElement(M + "v", v.ToString("R", Inv)));
        }

        public static void SetInline(XElement c, string text)
        {
            Strip(c);
            c.SetAttributeValue("t", "inlineStr");
            c.Add(new XElement(M + "is", new XElement(M + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
        }

        public static void Clear(XElement c) { if (c != null) Strip(c); }

        /// <summary>Chép nội dung (công thức + giá trị) của ô nguồn sang ô đích, giữ định dạng ô đích.</summary>
        public static void CopyContent(XElement from, XElement to)
        {
            Strip(to);
            if (from == null) return;
            var t = (string)from.Attribute("t");
            if (t != null) to.SetAttributeValue("t", t);
            var f = from.Element(M + "f");
            if (f != null && (string)f.Attribute("t") != "shared") to.Add(new XElement(M + "f", f.Value));
            else if (f != null) { var v0 = from.Element(M + "v"); if (v0 != null) to.Add(new XElement(M + "v", v0.Value)); return; }
            var v = from.Element(M + "v"); if (v != null) to.Add(new XElement(M + "v", v.Value));
            var isx = from.Element(M + "is"); if (isx != null) to.Add(new XElement(isx));
        }

        /// <summary>Giá trị lưu sẵn của ô công thức (Excel vẫn tính lại khi mở) – số hoặc chuỗi.</summary>
        public static void SetCached(XElement c, object v)
        {
            if (c == null || c.Element(M + "f") == null) return;
            c.Elements(M + "v").Remove();
            if (v is string) { c.SetAttributeValue("t", "str"); c.Add(new XElement(M + "v", (string)v)); }
            else { c.SetAttributeValue("t", null); c.Add(new XElement(M + "v", Convert.ToDouble(v).ToString("R", Inv))); }
        }

        public static double Serial(DateTime d) { return (d - new DateTime(1899, 12, 30)).TotalDays; }
    }
}
