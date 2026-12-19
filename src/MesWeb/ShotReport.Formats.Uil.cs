using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MesWeb
{
    /// <summary>Xử lý định dạng file Excel khách hàng UIL (tách từ ShotReport.Formats.cs).</summary>
    internal static partial class ShotReportApi
    {
        sealed class UilSharedMaster { public int Col, Row; public string Formula; }
        sealed class UilRowSpan { public int Rn, Start, End; public bool Keep; }

        static string NormAssetNoSpace(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s) if (!char.IsWhiteSpace(ch)) sb.Append(char.ToUpperInvariant(ch));
            return sb.ToString();
        }

        /// <summary>15/12/2026: chỉ giữ lại các dòng Location = KB ở sheet chính và các dòng khớp Asset của KB ở "Theo dõi PM", "Sheet2".</summary>
        static void UilKeepKb(XlsxPkg p, XDocument wb, List<XlsxPkg.SheetRef> sheets, XlsxPkg.SheetRef mainSheet, int mainHdr, int mainAssetCol, HashSet<int> kbRows, string mainText, List<string> sst, Result res)
        {
            var kbAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            UilFilterSheet(p, wb, mainSheet, mainText, mainHdr, mainAssetCol, kbRows, null, kbAssets, sst, res, true);
            foreach (string subName in new[] { "Theo dõi PM", "Sheet2" })
            {
                var sub = sheets.FirstOrDefault(s => s.Part != null && !string.Equals(s.Part, mainSheet.Part, StringComparison.OrdinalIgnoreCase) && string.Equals((s.Name ?? "").Trim(), subName, StringComparison.OrdinalIgnoreCase));
                if (sub == null || !p.Has(sub.Part)) continue;
                string subText = p.Text(sub.Part);
                int subHdr, subAssetCol;
                if (!UilFindHeader(subText, sst, out subHdr, out subAssetCol)) continue;
                UilFilterSheet(p, wb, sub, subText, subHdr, subAssetCol, null, kbAssets, null, sst, res, false);
            }
        }

        static bool UilFindHeader(string text, List<string> sst, out int hdr, out int cAsset)
        {
            hdr = 0; cAsset = 0;
            int wsIdx = text.IndexOf("<worksheet", StringComparison.Ordinal);
            if (wsIdx < 0) return false;
            int rootEnd = text.IndexOf('>', wsIdx);
            if (rootEnd < 0) return false;
            string rootOpen = text.Substring(wsIdx, rootEnd - wsIdx + 1);
            int fbHdr = 0, fbCol = 0;
            for (int rn = 1; rn <= 10; rn++)
            {
                int a = text.IndexOf("<row r=\"" + rn + "\"", StringComparison.Ordinal);
                if (a < 0) continue;
                int gt = text.IndexOf('>', a);
                if (gt < 0) continue;
                int b = text[gt - 1] == '/' ? gt + 1 : text.IndexOf("</row>", gt, StringComparison.Ordinal) + 6;
                if (b <= a) continue;
                var row = XElement.Parse(rootOpen + text.Substring(a, b - a) + "</worksheet>").Elements().First();
                var cells = row.Elements(XlsxPkg.M + "c").ToList();
                var acNo = cells.FirstOrDefault(c => NormAssetNoSpace(Cells.Text(c, sst)).StartsWith("ASSETNO", StringComparison.Ordinal));
                if (acNo != null)
                {
                    hdr = rn;
                    cAsset = Cells.ColNum(Cells.ColOf((string)acNo.Attribute("r")));
                    return true;
                }
                if (fbHdr == 0)
                {
                    var ac = cells.FirstOrDefault(c => (Cells.Text(c, sst) ?? "").Trim().StartsWith("Asset", StringComparison.OrdinalIgnoreCase));
                    if (ac != null)
                    {
                        fbHdr = rn;
                        fbCol = Cells.ColNum(Cells.ColOf((string)ac.Attribute("r")));
                    }
                }
            }
            if (fbHdr > 0) { hdr = fbHdr; cAsset = fbCol; return true; }
            return false;
        }

        static void UilFilterSheet(XlsxPkg p, XDocument wb, XlsxPkg.SheetRef sh, string text, int hdr, int cAsset, HashSet<int> keepRows, HashSet<string> kbAssetsFilter, HashSet<string> collectAssets, List<string> sst, Result res, bool warnDropped)
        {
            var M = XlsxPkg.M;
            int wsIdx = text.IndexOf("<worksheet", StringComparison.Ordinal);
            if (wsIdx < 0) return;
            int rootEnd = text.IndexOf('>', wsIdx);
            if (rootEnd < 0) return;
            string rootOpen = text.Substring(wsIdx, rootEnd - wsIdx + 1);

            int sdOpen = text.IndexOf("<sheetData", rootEnd, StringComparison.Ordinal);
            if (sdOpen < 0) return;
            int sdGt = text.IndexOf('>', sdOpen);
            if (sdGt < 0 || text[sdGt - 1] == '/') return;
            int sdStart = sdGt + 1;
            int sdEnd = text.IndexOf("</sheetData>", sdStart, StringComparison.Ordinal);
            if (sdEnd < 0) return;

            string assetColName = Cells.ColName(cAsset);
            var rows = new List<UilRowSpan>();
            var masters = new Dictionary<string, UilSharedMaster>(StringComparer.Ordinal);
            int maxOldRow = hdr;
            int droppedData = 0;
            bool hasSharedInKept = false, hasHiddenInKept = false;

            // Pass 1: quét tuần tự từng <row> trong <sheetData> mà không dựng cả cây XML
            int pos = sdStart;
            while (pos < sdEnd)
            {
                int rStart = text.IndexOf("<row", pos, StringComparison.Ordinal);
                if (rStart < 0 || rStart >= sdEnd) break;
                char afterTag = text[rStart + 4];
                if (afterTag != ' ' && afterTag != '>') { pos = rStart + 4; continue; }
                int gt = text.IndexOf('>', rStart);
                if (gt < 0 || gt >= sdEnd) break;
                int rEnd = text[gt - 1] == '/' ? gt + 1 : text.IndexOf("</row>", gt, StringComparison.Ordinal) + 6;
                if (rEnd <= rStart || rEnd > sdEnd) break;
                pos = rEnd;

                int rn = UilReadRowNum(text, rStart, gt);
                if (rn <= 0) continue;
                if (rn > maxOldRow) maxOldRow = rn;

                // Thu thập công thức gốc của mọi nhóm t="shared" (kể cả trên dòng sắp xóa)
                int rLen = rEnd - rStart;
                if (text.IndexOf("shared", rStart, rLen, StringComparison.Ordinal) >= 0)
                    UilCollectSharedMasters(text, rStart, rEnd, rootOpen, masters);

                bool keep;
                if (rn <= hdr) keep = true;
                else if (keepRows != null) keep = keepRows.Contains(rn);
                else keep = UilRowMatchesAsset(text, rStart, rEnd, assetColName, rn, kbAssetsFilter, rootOpen, sst);

                if (!keep)
                {
                    if (rn > hdr) droppedData++;
                    continue;
                }

                if (rn > hdr && text.IndexOf("hidden=", rStart, gt - rStart, StringComparison.Ordinal) >= 0) hasHiddenInKept = true;
                if (text.IndexOf("shared", rStart, rLen, StringComparison.Ordinal) >= 0) hasSharedInKept = true;
                rows.Add(new UilRowSpan { Rn = rn, Start = rStart, End = rEnd, Keep = true });
            }

            var rowMap = new Dictionary<int, int>();
            int nextRn = hdr + 1;
            bool rowNumberChanged = false;
            foreach (var r in rows)
            {
                if (r.Rn <= hdr) { rowMap[r.Rn] = r.Rn; continue; }
                rowMap[r.Rn] = nextRn;
                if (nextRn != r.Rn) rowNumberChanged = true;
                nextRn++;
            }
            int lastNewRow = nextRn > hdr + 1 ? nextRn - 1 : hdr;

            // Khi đã chỉ còn KB (idempotent), vẫn thu thập kbAssets nếu là sheet chính trước khi thoát sớm
            if (droppedData == 0 && !rowNumberChanged && !hasHiddenInKept && !hasSharedInKept)
            {
                if (collectAssets != null)
                    foreach (var r in rows)
                        if (r.Rn > hdr)
                        {
                            string a = UilExtractCellText(text, r.Start, r.End, assetColName, r.Rn, rootOpen, sst);
                            string na = NormAssetNoSpace(a);
                            if (na != "") collectAssets.Add(na);
                        }
                return;
            }

            bool warnedMissingRef = false, warnedOtherSheet = false;
            var sb = new StringBuilder(Math.Min(text.Length, 4 * 1024 * 1024));

            // Head (<worksheet ...> ... <sheetData>)
            string head = text.Substring(0, sdStart);
            if (droppedData > 0 || rowNumberChanged || lastNewRow != maxOldRow)
                head = Regex.Replace(head, @"(<dimension\b[^>]*\bref="")([A-Z]+\d+:)?([A-Z]+)(\d+)("")", m =>
                {
                    int endR = int.Parse(m.Groups[4].Value, Inv);
                    int targetR = lastNewRow;
                    if (!string.IsNullOrEmpty(m.Groups[2].Value))
                    {
                        var sm = Regex.Match(m.Groups[2].Value, @"(\d+):");
                        if (sm.Success && targetR < int.Parse(sm.Groups[1].Value, Inv)) targetR = int.Parse(sm.Groups[1].Value, Inv);
                    }
                    else if (endR <= targetR) return m.Value;
                    return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + targetR.ToString(Inv) + m.Groups[5].Value;
                });
            sb.Append(head);

            // Pass 2: dựng lại nội dung <sheetData> cho các dòng giữ lại
            foreach (var r in rows)
            {
                int newRn = rowMap[r.Rn];
                int rLen = r.End - r.Start;
                bool hasFormula = text.IndexOf("<f", r.Start, rLen, StringComparison.Ordinal) >= 0;
                if (r.Rn <= hdr && !hasFormula)
                {
                    sb.Append(text, r.Start, rLen);
                    continue;
                }
                var wrap = XElement.Parse(rootOpen + text.Substring(r.Start, rLen) + "</worksheet>");
                var rowEl = wrap.Elements().First();
                rowEl.SetAttributeValue("r", newRn.ToString(Inv));
                if (r.Rn > hdr) rowEl.SetAttributeValue("hidden", null);

                if (collectAssets != null && r.Rn > hdr)
                {
                    string na = NormAssetNoSpace(Cells.Text(Cells.Get(rowEl, cAsset), sst));
                    if (na != "") collectAssets.Add(na);
                }

                foreach (var c in rowEl.Elements(M + "c"))
                {
                    string cr = (string)c.Attribute("r") ?? "";
                    string colPart = Cells.ColOf(cr);
                    if (colPart != "") c.SetAttributeValue("r", colPart + newRn.ToString(Inv));
                    var f = c.Element(M + "f");
                    if (f == null) continue;

                    string ft = (string)f.Attribute("t");
                    if (ft == "shared")
                    {
                        string si = (string)f.Attribute("si");
                        if (f.Attribute("ref") == null && string.IsNullOrEmpty(f.Value))
                        {
                            UilSharedMaster m;
                            if (si != null && masters.TryGetValue(si, out m))
                                f.Value = UilShiftFormula(m.Formula, Cells.ColNum(colPart) - m.Col, r.Rn - m.Row);
                            else
                            {
                                if (!warnedMissingRef)
                                {
                                    warnedMissingRef = true;
                                    res.Warn(null, null, null, "Sheet " + sh.Name + ": có ô công thức dùng chung không tìm thấy công thức gốc (si=" + si + ")");
                                }
                                f.Remove();
                                continue;
                            }
                        }
                        f.SetAttributeValue("t", null);
                        f.SetAttributeValue("ref", null);
                        f.SetAttributeValue("si", null);
                    }
                    else if (f.Attribute("ref") != null)
                    {
                        string nfRef = UilRemapSqref((string)f.Attribute("ref"), hdr, maxOldRow, rowMap);
                        if (nfRef != "") f.SetAttributeValue("ref", nfRef);
                    }

                    if (!string.IsNullOrEmpty(f.Value))
                    {
                        bool hitDel, hitOther;
                        f.Value = UilRemapFormula(f.Value, sh.Name, hdr, r.Rn, newRn, maxOldRow, rowMap, out hitDel, out hitOther);
                        if (hitDel && !warnedMissingRef)
                        {
                            warnedMissingRef = true;
                            res.Warn(null, null, null, "Sheet " + sh.Name + ": có công thức tham chiếu tới dòng đã xóa (đã giữ nguyên tham chiếu)");
                        }
                        if (hitOther && !warnedOtherSheet)
                        {
                            warnedOtherSheet = true;
                            res.Warn(null, null, null, "Sheet " + sh.Name + ": có công thức tham chiếu dòng cụ thể ở sheet khác (đã giữ nguyên)");
                        }
                    }
                }

                string rs = wrap.ToString(SaveOptions.DisableFormatting);
                int ra = rs.IndexOf("<row", StringComparison.Ordinal), rb = rs.LastIndexOf("</worksheet>", StringComparison.Ordinal);
                sb.Append(rs, ra, rb - ra);
            }

            sb.Append("</sheetData>");

            // Tail (sau </sheetData> đến </worksheet>)
            string tail = text.Substring(sdEnd + 12);
            if (droppedData > 0 || rowNumberChanged || lastNewRow != maxOldRow)
            {
                var tailWrap = XElement.Parse(rootOpen + tail);
                var af = tailWrap.Element(M + "autoFilter");
                if (af != null)
                {
                    Func<string, string> remapRangeEnd = r => Regex.Replace(r, @"^(\$?[A-Z]+\$?(\d+):\$?[A-Z]+\$?)(\d+)$", m =>
                    {
                        int sRow = int.Parse(m.Groups[2].Value, Inv);
                        return m.Groups[1].Value + Math.Max(sRow, lastNewRow).ToString(Inv);
                    });
                    if (af.Attribute("ref") != null) af.SetAttributeValue("ref", remapRangeEnd((string)af.Attribute("ref")));
                    var ss = af.Element(M + "sortState");
                    if (ss != null)
                    {
                        if (ss.Attribute("ref") != null) ss.SetAttributeValue("ref", remapRangeEnd((string)ss.Attribute("ref")));
                        foreach (var sc in ss.Elements(M + "sortCondition"))
                            if (sc.Attribute("ref") != null) sc.SetAttributeValue("ref", remapRangeEnd((string)sc.Attribute("ref")));
                    }
                }

                foreach (var cf in tailWrap.Elements(M + "conditionalFormatting").ToList())
                {
                    string sq = (string)cf.Attribute("sqref");
                    if (sq == null) continue;
                    string nsq = UilRemapSqref(sq, hdr, maxOldRow, rowMap);
                    if (nsq == "") cf.Remove();
                    else cf.SetAttributeValue("sqref", nsq);
                }

                var dvs = tailWrap.Element(M + "dataValidations");
                if (dvs != null)
                {
                    foreach (var dv in dvs.Elements(M + "dataValidation").ToList())
                    {
                        string sq = (string)dv.Attribute("sqref");
                        if (sq == null) continue;
                        string nsq = UilRemapSqref(sq, hdr, maxOldRow, rowMap);
                        if (nsq == "") dv.Remove();
                        else dv.SetAttributeValue("sqref", nsq);
                    }
                    int cnt = dvs.Elements(M + "dataValidation").Count();
                    if (cnt == 0) dvs.Remove();
                    else dvs.SetAttributeValue("count", cnt);
                }

                var mcs = tailWrap.Element(M + "mergeCells");
                if (mcs != null)
                {
                    foreach (var mc in mcs.Elements(M + "mergeCell").ToList())
                    {
                        string mr = (string)mc.Attribute("ref");
                        if (mr == null) continue;
                        string nmr = UilRemapSqref(mr, hdr, maxOldRow, rowMap);
                        if (nmr == "" || UilIsSingleCellRef(nmr)) mc.Remove();
                        else mc.SetAttributeValue("ref", nmr);
                    }
                    int cnt = mcs.Elements(M + "mergeCell").Count();
                    if (cnt == 0) mcs.Remove();
                    else mcs.SetAttributeValue("count", cnt);
                }

                string tailOut = tailWrap.ToString(SaveOptions.DisableFormatting);
                int tGt = tailOut.IndexOf('>');
                tail = tailWrap.IsEmpty ? "</worksheet>" : (tGt >= 0 ? tailOut.Substring(tGt + 1) : tail);

                UilUpdateFilterDatabase(wb, sh, lastNewRow);
            }

            sb.Append(tail);
            p.SetText(sh.Part, sb.ToString());

            if (warnDropped && droppedData > 0)
                res.Warn(null, null, null, "Đã bỏ " + droppedData + " dòng khuôn không phải KB");
        }

        static int UilReadRowNum(string text, int rStart, int gt)
        {
            int idx = text.IndexOf("r=\"", rStart, gt - rStart, StringComparison.Ordinal);
            if (idx < 0) return 0;
            idx += 3;
            int n = 0;
            while (idx < gt && text[idx] >= '0' && text[idx] <= '9') { n = n * 10 + (text[idx] - '0'); idx++; }
            return n;
        }

        static void UilCollectSharedMasters(string text, int rStart, int rEnd, string rootOpen, Dictionary<string, UilSharedMaster> masters)
        {
            int p = rStart;
            while (p < rEnd)
            {
                int idx = text.IndexOf("shared", p, rEnd - p, StringComparison.Ordinal);
                if (idx < 0) break;
                p = idx + 6;
                int fOpen = text.LastIndexOf("<f", idx, idx - rStart, StringComparison.Ordinal);
                if (fOpen < 0) continue;
                int fGt = text.IndexOf('>', fOpen);
                if (fGt < 0 || idx > fGt) continue;
                if (text.IndexOf("ref=", fOpen, fGt - fOpen, StringComparison.Ordinal) < 0) continue;

                int cOpen = text.LastIndexOf("<c", fOpen, fOpen - rStart, StringComparison.Ordinal);
                if (cOpen < 0) continue;
                int cClose = text.IndexOf("</c>", fGt, rEnd - fGt, StringComparison.Ordinal);
                if (cClose < 0) continue;

                var cEl = XElement.Parse(rootOpen + text.Substring(cOpen, cClose + 4 - cOpen) + "</worksheet>").Elements().First();
                var fEl = cEl.Element(XlsxPkg.M + "f");
                if (fEl == null || (string)fEl.Attribute("t") != "shared" || fEl.Attribute("ref") == null) continue;
                string si = (string)fEl.Attribute("si");
                string cr = (string)cEl.Attribute("r") ?? "";
                string col = Cells.ColOf(cr);
                int row;
                if (si != null && col != "" && int.TryParse(cr.Substring(col.Length), out row))
                    masters[si] = new UilSharedMaster { Col = Cells.ColNum(col), Row = row, Formula = fEl.Value ?? "" };
            }
        }

        static string UilExtractCellText(string text, int rStart, int rEnd, string colName, int rn, string rootOpen, List<string> sst)
        {
            string target = "r=\"" + colName + rn.ToString(Inv) + "\"";
            int idx = text.IndexOf(target, rStart, rEnd - rStart, StringComparison.Ordinal);
            if (idx < 0) return null;
            int cOpen = text.LastIndexOf("<c", idx, idx - rStart, StringComparison.Ordinal);
            if (cOpen < 0) return null;
            int cGt = text.IndexOf('>', idx);
            if (cGt < 0 || cGt >= rEnd) return null;
            int cEnd = text[cGt - 1] == '/' ? cGt + 1 : text.IndexOf("</c>", cGt, rEnd - cGt, StringComparison.Ordinal) + 4;
            if (cEnd <= cOpen || cEnd > rEnd) return null;
            var cEl = XElement.Parse(rootOpen + text.Substring(cOpen, cEnd - cOpen) + "</worksheet>").Elements().First();
            return Cells.Text(cEl, sst);
        }

        static bool UilRowMatchesAsset(string text, int rStart, int rEnd, string colName, int rn, HashSet<string> kbAssets, string rootOpen, List<string> sst)
        {
            string a = UilExtractCellText(text, rStart, rEnd, colName, rn, rootOpen, sst);
            if (string.IsNullOrWhiteSpace(a)) return false;
            return kbAssets.Contains(NormAssetNoSpace(a));
        }

        static readonly Regex UilFormulaTokenRx = new Regex(
            @"(?<str>""(?:""""|[^""])*"")" +
            @"|(?<shq>'(?:''|[^'])*'!)" +
            @"|(?<sh>[A-Za-z0-9_.\u0080-\uFFFF]+!)" +
            @"|(?<![A-Za-z0-9_.])(?<ac>\$?)(?<col>[A-Z]{1,3})(?<ar>\$?)(?<row>\d+)(?![A-Za-z0-9_(!])",
            RegexOptions.Compiled);

        static string UilTransformFormula(string formula, Func<string, bool, string, bool, int, string, string> onCellRef)
        {
            if (string.IsNullOrEmpty(formula)) return formula;
            var sb = new StringBuilder(formula.Length + 16);
            int pos = 0;
            string curSheet = null;
            foreach (Match m in UilFormulaTokenRx.Matches(formula))
            {
                if (m.Index > pos)
                {
                    string gap = formula.Substring(pos, m.Index - pos);
                    if (curSheet != null && gap.Trim() != ":") curSheet = null;
                    sb.Append(gap);
                }
                if (m.Groups["str"].Success)
                {
                    curSheet = null;
                    sb.Append(m.Value);
                }
                else if (m.Groups["shq"].Success)
                {
                    string raw = m.Value.Substring(1, m.Value.Length - 3).Replace("''", "'");
                    curSheet = raw;
                    sb.Append(m.Value);
                }
                else if (m.Groups["sh"].Success)
                {
                    curSheet = m.Value.Substring(0, m.Value.Length - 1);
                    sb.Append(m.Value);
                }
                else
                {
                    string ac = m.Groups["ac"].Value, col = m.Groups["col"].Value, ar = m.Groups["ar"].Value;
                    int row;
                    int colNum = Cells.ColNum(col);
                    if (colNum >= 1 && colNum <= 16384 && int.TryParse(m.Groups["row"].Value, NumberStyles.None, Inv, out row) && row >= 1 && row <= 1048576)
                        sb.Append(onCellRef(ac, ac == "$", col, ar == "$", row, curSheet));
                    else
                        sb.Append(m.Value);
                }
                pos = m.Index + m.Length;
            }
            if (pos < formula.Length) sb.Append(formula, pos, formula.Length - pos);
            return sb.ToString();
        }

        static string UilShiftFormula(string formula, int dCol, int dRow)
        {
            if (dCol == 0 && dRow == 0) return formula;
            return UilTransformFormula(formula, (ac, absC, col, absR, row, curSheet) =>
            {
                string nc = absC ? col : Cells.ColName(Math.Max(1, Cells.ColNum(col) + dCol));
                int nr = absR ? row : Math.Max(1, row + dRow);
                return (absC ? "$" : "") + nc + (absR ? "$" : "") + nr.ToString(Inv);
            });
        }

        static string UilRemapFormula(string formula, string curSheetName, int hdr, int oldRn, int newRn, int maxOldRow, Dictionary<int, int> rowMap, out bool hitDeleted, out bool hitOtherSheet)
        {
            bool del = false, other = false;
            string res = UilTransformFormula(formula, (ac, absC, col, absR, row, refSheet) =>
            {
                if (refSheet != null && !string.Equals(refSheet, curSheetName, StringComparison.OrdinalIgnoreCase))
                {
                    other = true;
                    return (absC ? "$" : "") + col + (absR ? "$" : "") + row.ToString(Inv);
                }
                int nr = row;
                if (row == oldRn) nr = newRn;
                else if (row <= hdr + 1) nr = row;
                else
                {
                    int mapped;
                    if (rowMap.TryGetValue(row, out mapped)) nr = mapped;
                    else if (row <= maxOldRow) del = true;
                }
                return (absC ? "$" : "") + col + (absR ? "$" : "") + nr.ToString(Inv);
            });
            hitDeleted = del;
            hitOtherSheet = other;
            return res;
        }

        static string UilRemapSqref(string sqref, int hdr, int maxOldRow, Dictionary<int, int> rowMap)
        {
            var kept = new List<string>();
            foreach (string tok in sqref.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var m = Regex.Match(tok, @"^(\$?[A-Z]+)(\$?)(\d+)(?::(\$?[A-Z]+)(\$?)(\d+))?$");
                if (!m.Success) { kept.Add(tok); continue; }
                string c1 = m.Groups[1].Value, d1 = m.Groups[2].Value;
                int r1 = int.Parse(m.Groups[3].Value, Inv);
                if (!m.Groups[4].Success)
                {
                    if (r1 <= hdr) kept.Add(tok);
                    else
                    {
                        int nr;
                        if (rowMap.TryGetValue(r1, out nr)) kept.Add(c1 + d1 + nr.ToString(Inv));
                    }
                    continue;
                }
                string c2 = m.Groups[4].Value, d2 = m.Groups[5].Value;
                int r2 = int.Parse(m.Groups[6].Value, Inv);
                int lo = Math.Min(r1, r2), hi = Math.Max(r1, r2);
                if (hi >= 1048576)
                {
                    int newLo = lo;
                    if (lo > hdr + 1)
                    {
                        int firstAbove = rowMap.Where(kv => kv.Key > hdr && kv.Key >= lo).Select(kv => kv.Value).DefaultIfEmpty(0).Min();
                        if (firstAbove == 0) continue;
                        newLo = firstAbove;
                    }
                    kept.Add(c1 + d1 + newLo.ToString(Inv) + ":" + c2 + d2 + hi.ToString(Inv));
                    continue;
                }
                int minNew = int.MaxValue, maxNew = 0;
                if (lo <= hdr)
                {
                    minNew = lo;
                    maxNew = Math.Min(hi, hdr);
                }
                if (hi > hdr)
                {
                    foreach (var kv in rowMap)
                        if (kv.Key > hdr && kv.Key >= lo && kv.Key <= hi)
                        {
                            if (kv.Value < minNew) minNew = kv.Value;
                            if (kv.Value > maxNew) maxNew = kv.Value;
                        }
                }
                if (maxNew == 0 || minNew > maxNew) continue;
                kept.Add(c1 + d1 + minNew.ToString(Inv) + ":" + c2 + d2 + maxNew.ToString(Inv));
            }
            return string.Join(" ", kept);
        }

        static bool UilIsSingleCellRef(string r)
        {
            if (string.IsNullOrWhiteSpace(r)) return true;
            if (r.IndexOf(':') < 0) return true;
            var m = Regex.Match(r.Trim(), @"^\$?([A-Z]+)\$?(\d+):\$?([A-Z]+)\$?(\d+)$");
            if (!m.Success) return false;
            return string.Equals(m.Groups[1].Value, m.Groups[3].Value, StringComparison.OrdinalIgnoreCase)
                && m.Groups[2].Value == m.Groups[4].Value;
        }

        static void UilUpdateFilterDatabase(XDocument wb, XlsxPkg.SheetRef sh, int lastNewRow)
        {
            var dnRoot = wb.Root.Element(XlsxPkg.M + "definedNames");
            if (dnRoot == null) return;
            string lsid = sh.Index.ToString(Inv);
            foreach (var dn in dnRoot.Elements(XlsxPkg.M + "definedName"))
            {
                if ((string)dn.Attribute("name") != "_xlnm._FilterDatabase") continue;
                string id = (string)dn.Attribute("localSheetId");
                if (id != null && id != lsid) continue;
                if (id == null && dn.Value.IndexOf(sh.Name + "!", StringComparison.OrdinalIgnoreCase) < 0 &&
                    dn.Value.IndexOf("'" + sh.Name.Replace("'", "''") + "'!", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string val = dn.Value.Trim();
                var m = Regex.Match(val, @"^(.+!\$?[A-Z]+\$?(\d+):\$?[A-Z]+\$?)(\d+)$");
                if (m.Success)
                {
                    int sRow = int.Parse(m.Groups[2].Value, Inv);
                    dn.Value = m.Groups[1].Value + Math.Max(sRow, lastNewRow).ToString(Inv);
                }
            }
        }
    }
}
