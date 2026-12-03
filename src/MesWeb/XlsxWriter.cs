using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MesWeb
{
    /// <summary>Kiểu giá trị một ô Excel khi tạo file .xlsx thuần bằng ZipArchive.</summary>
    internal struct XlsxCell
    {
        public byte Kind;      // 0 = trống, 1 = chuỗi (inlineStr), 2 = số, 3 = tiêu đề
        public string Text;
        public string NumRaw;

        public static XlsxCell Blank() { return new XlsxCell(); }

        public static XlsxCell Str(string text)
        {
            return new XlsxCell { Kind = 1, Text = text ?? "" };
        }

        public static XlsxCell Header(string text)
        {
            return new XlsxCell { Kind = 3, Text = text ?? "" };
        }

        public static XlsxCell FromValue(object v)
        {
            if (v == null || v == DBNull.Value) return Blank();
            if (v is int || v is long || v is short || v is byte || v is sbyte || v is ushort || v is uint || v is ulong || v is decimal)
                return new XlsxCell { Kind = 2, NumRaw = Convert.ToString(v, CultureInfo.InvariantCulture) };
            if (v is double)
            {
                double d = (double)v;
                if (double.IsNaN(d) || double.IsInfinity(d)) return Blank();
                return new XlsxCell { Kind = 2, NumRaw = d.ToString("R", CultureInfo.InvariantCulture) };
            }
            if (v is float)
            {
                float f = (float)v;
                if (float.IsNaN(f) || float.IsInfinity(f)) return Blank();
                return new XlsxCell { Kind = 2, NumRaw = f.ToString("R", CultureInfo.InvariantCulture) };
            }
            return Str(Convert.ToString(v, CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Tạo file Excel (.xlsx) một sheet từ đầu bằng System.IO.Compression.ZipArchive (không NuGet).
    /// Hỗ trợ dòng tiêu đề đậm có nền nhạt, freeze pane, autoFilter, kiểu số/chuỗi an toàn và nhúng ảnh JPEG/PNG vào ô.
    /// </summary>
    internal sealed class XlsxWriter
    {
        sealed class RowItem
        {
            public XlsxCell[] Cells;
            public double? HeightPt;
        }

        sealed class PicItem
        {
            public int Row1;
            public int Col1;
            public byte[] Data;
            public bool IsPng;
            public int ImgW;
            public int ImgH;
        }

        const long EmuPerPx = 9525L;
        const double MaxPicPxW = 160.0;
        const double MaxPicPxH = 56.0;

        readonly string _sheetName;
        readonly List<RowItem> _rows = new List<RowItem>();
        readonly List<PicItem> _pics = new List<PicItem>();
        double[] _colWidths = new double[0];
        int _freezeRows;
        int _freezeCols;
        bool _autoFilter;
        int _maxCols;

        public XlsxWriter(string sheetName)
        {
            _sheetName = string.IsNullOrWhiteSpace(sheetName) ? "Sheet1" : sheetName.Trim();
            if (_sheetName.Length > 31) _sheetName = _sheetName.Substring(0, 31);
        }

        public void SetColumns(params double[] widths)
        {
            _colWidths = widths ?? new double[0];
            if (_colWidths.Length > _maxCols) _maxCols = _colWidths.Length;
        }

        public void SetFreeze(int rows, int cols)
        {
            _freezeRows = rows < 0 ? 0 : rows;
            _freezeCols = cols < 0 ? 0 : cols;
        }

        public void EnableAutoFilter(bool enabled = true)
        {
            _autoFilter = enabled;
        }

        public int AddHeader(params string[] headers)
        {
            var cells = new XlsxCell[headers.Length];
            for (int i = 0; i < headers.Length; i++) cells[i] = XlsxCell.Header(headers[i]);
            return AddRow(cells, 26.0);
        }

        public int AddRow(XlsxCell[] cells, double? heightPt = null)
        {
            if (cells == null) cells = new XlsxCell[0];
            if (cells.Length > _maxCols) _maxCols = cells.Length;
            _rows.Add(new RowItem { Cells = cells, HeightPt = heightPt });
            return _rows.Count; // 1-based row index
        }

        public void AddImage(int row1Based, int col1Based, byte[] data, bool isPng, int imgW, int imgH)
        {
            if (row1Based < 1 || col1Based < 1 || data == null || data.Length == 0 || imgW <= 0 || imgH <= 0) return;
            _pics.Add(new PicItem
            {
                Row1 = row1Based,
                Col1 = col1Based,
                Data = data,
                IsPng = isPng,
                ImgW = imgW,
                ImgH = imgH
            });
        }

        /// <summary>Kiểm tra 2 byte đầu JPEG hoặc chữ ký PNG và đọc kích thước ảnh (trả false nếu file ảnh hỏng).</summary>
        public static bool TryGetImageSize(byte[] data, out bool isPng, out int w, out int h)
        {
            isPng = false;
            w = 0;
            h = 0;
            if (data == null || data.Length < 10) return false;

            if (data.Length >= 24 &&
                data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
                data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A &&
                data[12] == (byte)'I' && data[13] == (byte)'H' && data[14] == (byte)'D' && data[15] == (byte)'R')
            {
                w = (data[16] << 24) | (data[17] << 16) | (data[18] << 8) | data[19];
                h = (data[20] << 24) | (data[21] << 16) | (data[22] << 8) | data[23];
                isPng = true;
                return w > 0 && h > 0;
            }

            if (data[0] != 0xFF || data[1] != 0xD8) return false;
            int i = 2;
            while (i + 3 < data.Length)
            {
                if (data[i] != 0xFF) { i++; continue; }
                byte m = data[i + 1];
                if (m == 0xFF) { i++; continue; }
                if (m == 0xD9) break;
                if (m == 0xD8 || m == 0x00 || m == 0x01 || (m >= 0xD0 && m <= 0xD7)) { i += 2; continue; }
                int len = (data[i + 2] << 8) | data[i + 3];
                if (len < 2 || i + 2 + len > data.Length) break;
                if ((m >= 0xC0 && m <= 0xC3) || (m >= 0xC5 && m <= 0xC7) || (m >= 0xC9 && m <= 0xCB) || (m >= 0xCD && m <= 0xCF))
                {
                    if (i + 8 >= data.Length) break;
                    h = (data[i + 5] << 8) | data[i + 6];
                    w = (data[i + 7] << 8) | data[i + 8];
                    return w > 0 && h > 0;
                }
                i += 2 + len;
            }
            return false;
        }

        public byte[] Build()
        {
            bool hasPics = _pics.Count > 0;
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    WriteUtf8(zip, "[Content_Types].xml", BuildContentTypes(hasPics));
                    WriteUtf8(zip, "_rels/.rels", BuildRootRels());
                    WriteUtf8(zip, "xl/workbook.xml", BuildWorkbook());
                    WriteUtf8(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRels());
                    WriteUtf8(zip, "xl/styles.xml", BuildStyles());
                    WriteUtf8(zip, "xl/worksheets/sheet1.xml", BuildSheet(hasPics));

                    if (hasPics)
                    {
                        WriteUtf8(zip, "xl/worksheets/_rels/sheet1.xml.rels", BuildSheetRels());
                        WriteUtf8(zip, "xl/drawings/drawing1.xml", BuildDrawing());
                        WriteUtf8(zip, "xl/drawings/_rels/drawing1.xml.rels", BuildDrawingRels());
                        for (int i = 0; i < _pics.Count; i++)
                        {
                            var p = _pics[i];
                            string mediaName = "xl/media/image" + (i + 1).ToString(CultureInfo.InvariantCulture) + (p.IsPng ? ".png" : ".jpeg");
                            var entry = zip.CreateEntry(mediaName, CompressionLevel.NoCompression);
                            using (var es = entry.Open()) es.Write(p.Data, 0, p.Data.Length);
                        }
                    }
                }
                return ms.ToArray();
            }
        }

        static void WriteUtf8(ZipArchive zip, string path, string content)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Fastest);
            byte[] bytes = new UTF8Encoding(false).GetBytes(content);
            using (var es = entry.Open()) es.Write(bytes, 0, bytes.Length);
        }

        static string BuildContentTypes(bool hasPics)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/>");
            sb.Append("<Default Extension=\"png\" ContentType=\"image/png\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            if (hasPics)
                sb.Append("<Override PartName=\"/xl/drawings/drawing1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawing+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        static string BuildRootRels()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                   "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                   "</Relationships>";
        }

        string BuildWorkbook()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                   "<sheets><sheet name=\"" + EscapeAttr(CleanXml(_sheetName)) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
                   "</workbook>";
        }

        static string BuildWorkbookRels()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                   "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                   "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
                   "</Relationships>";
        }

        static string BuildStyles()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                   "<fonts count=\"2\">" +
                   "<font><sz val=\"10\"/><name val=\"Calibri\"/></font>" +
                   "<font><b/><sz val=\"10\"/><name val=\"Calibri\"/></font>" +
                   "</fonts>" +
                   "<fills count=\"3\">" +
                   "<fill><patternFill patternType=\"none\"/></fill>" +
                   "<fill><patternFill patternType=\"gray125\"/></fill>" +
                   "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE8EEF5\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
                   "</fills>" +
                   "<borders count=\"2\">" +
                   "<border><left/><right/><top/><bottom/><diagonal/></border>" +
                   "<border><left style=\"thin\"><color rgb=\"FFD0D7DE\"/></left><right style=\"thin\"><color rgb=\"FFD0D7DE\"/></right><top style=\"thin\"><color rgb=\"FFD0D7DE\"/></top><bottom style=\"thin\"><color rgb=\"FFD0D7DE\"/></bottom><diagonal/></border>" +
                   "</borders>" +
                   "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                   "<cellXfs count=\"4\">" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"center\"/></xf>" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" wrapText=\"1\"/></xf>" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
                   "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" +
                   "</cellXfs>" +
                   "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
                   "</styleSheet>";
        }

        string BuildSheet(bool hasPics)
        {
            var sb = new StringBuilder(Math.Max(4096, _rows.Count * 512));
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");

            sb.Append("<sheetViews><sheetView tabSelected=\"1\" workbookViewId=\"0\">");
            if (_freezeRows > 0 || _freezeCols > 0)
            {
                string topLeft = ColName(_freezeCols + 1) + (_freezeRows + 1).ToString(CultureInfo.InvariantCulture);
                string activePane = _freezeRows > 0 && _freezeCols > 0 ? "bottomRight" : (_freezeRows > 0 ? "bottomLeft" : "topRight");
                sb.Append("<pane");
                if (_freezeCols > 0) sb.Append(" xSplit=\"").Append(_freezeCols).Append('"');
                if (_freezeRows > 0) sb.Append(" ySplit=\"").Append(_freezeRows).Append('"');
                sb.Append(" topLeftCell=\"").Append(topLeft).Append("\" activePane=\"").Append(activePane).Append("\" state=\"frozen\"/>");
                sb.Append("<selection pane=\"").Append(activePane).Append("\" activeCell=\"").Append(topLeft).Append("\" sqref=\"").Append(topLeft).Append("\"/>");
            }
            sb.Append("</sheetView></sheetViews>");
            sb.Append("<sheetFormatPr defaultRowHeight=\"18\"/>");

            if (_colWidths.Length > 0)
            {
                sb.Append("<cols>");
                for (int i = 0; i < _colWidths.Length; i++)
                {
                    int col = i + 1;
                    double w = _colWidths[i] > 0 ? _colWidths[i] : 12.0;
                    sb.Append("<col min=\"").Append(col).Append("\" max=\"").Append(col)
                      .Append("\" width=\"").Append(w.ToString("0.##", CultureInfo.InvariantCulture))
                      .Append("\" customWidth=\"1\"/>");
                }
                sb.Append("</cols>");
            }

            sb.Append("<sheetData>");
            for (int r = 0; r < _rows.Count; r++)
            {
                int rowNum = r + 1;
                var row = _rows[r];
                sb.Append("<row r=\"").Append(rowNum).Append('"');
                if (row.HeightPt.HasValue)
                    sb.Append(" ht=\"").Append(row.HeightPt.Value.ToString("0.##", CultureInfo.InvariantCulture)).Append("\" customHeight=\"1\"");
                sb.Append('>');

                for (int c = 0; c < row.Cells.Length; c++)
                {
                    var cell = row.Cells[c];
                    string cellRef = ColName(c + 1) + rowNum.ToString(CultureInfo.InvariantCulture);
                    if (cell.Kind == 0)
                    {
                        sb.Append("<c r=\"").Append(cellRef).Append("\" s=\"1\"/>");
                    }
                    else if (cell.Kind == 2)
                    {
                        sb.Append("<c r=\"").Append(cellRef).Append("\" s=\"2\"><v>").Append(cell.NumRaw).Append("</v></c>");
                    }
                    else
                    {
                        string style = cell.Kind == 3 ? "3" : "1";
                        string safeText = cell.Kind == 3 ? CleanXml(cell.Text) : SafeFormulaText(CleanXml(cell.Text));
                        sb.Append("<c r=\"").Append(cellRef).Append("\" s=\"").Append(style)
                          .Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                          .Append(EscapeText(safeText))
                          .Append("</t></is></c>");
                    }
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData>");

            if (_autoFilter && _rows.Count > 0 && _maxCols > 0)
            {
                string endRef = ColName(_maxCols) + _rows.Count.ToString(CultureInfo.InvariantCulture);
                sb.Append("<autoFilter ref=\"A1:").Append(endRef).Append("\"/>");
            }

            if (hasPics)
                sb.Append("<drawing r:id=\"rId1\"/>");

            sb.Append("</worksheet>");
            return sb.ToString();
        }

        static string BuildSheetRels()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                   "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing\" Target=\"../drawings/drawing1.xml\"/>" +
                   "</Relationships>";
        }

        string BuildDrawing()
        {
            var sb = new StringBuilder(Math.Max(1024, _pics.Count * 512));
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" ");
            sb.Append("xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" ");
            sb.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");

            for (int i = 0; i < _pics.Count; i++)
            {
                var p = _pics[i];
                int n = i + 1;
                double colW = p.Col1 - 1 < _colWidths.Length && _colWidths[p.Col1 - 1] > 0 ? _colWidths[p.Col1 - 1] : 25.0;
                double rowPt = p.Row1 - 1 < _rows.Count && _rows[p.Row1 - 1].HeightPt.HasValue ? _rows[p.Row1 - 1].HeightPt.Value : 62.0;
                double cellPxW = Math.Floor(colW * 7.0 + 5.0);
                double cellPxH = rowPt * 96.0 / 72.0;

                double sc = Math.Min(MaxPicPxW / p.ImgW, MaxPicPxH / p.ImgH);
                long pxW = Math.Max(1L, (long)Math.Round(p.ImgW * sc));
                long pxH = Math.Max(1L, (long)Math.Round(p.ImgH * sc));
                long cx = pxW * EmuPerPx;
                long cy = pxH * EmuPerPx;
                long offX = Math.Max(0L, (long)Math.Round((cellPxW - pxW) / 2.0 * EmuPerPx));
                long offY = Math.Max(0L, (long)Math.Round((cellPxH - pxH) / 2.0 * EmuPerPx));

                int col0 = p.Col1 - 1;
                int row0 = p.Row1 - 1;
                string rid = "rId" + n.ToString(CultureInfo.InvariantCulture);

                sb.Append("<xdr:twoCellAnchor editAs=\"oneCell\">");
                sb.Append("<xdr:from><xdr:col>").Append(col0).Append("</xdr:col><xdr:colOff>").Append(offX)
                  .Append("</xdr:colOff><xdr:row>").Append(row0).Append("</xdr:row><xdr:rowOff>").Append(offY).Append("</xdr:rowOff></xdr:from>");
                sb.Append("<xdr:to><xdr:col>").Append(col0).Append("</xdr:col><xdr:colOff>").Append(offX + cx)
                  .Append("</xdr:colOff><xdr:row>").Append(row0).Append("</xdr:row><xdr:rowOff>").Append(offY + cy).Append("</xdr:rowOff></xdr:to>");
                sb.Append("<xdr:pic>");
                sb.Append("<xdr:nvPicPr><xdr:cNvPr id=\"").Append(n + 1).Append("\" name=\"Anh ").Append(n)
                  .Append("\"/><xdr:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></xdr:cNvPicPr></xdr:nvPicPr>");
                sb.Append("<xdr:blipFill><a:blip r:embed=\"").Append(rid).Append("\"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>");
                sb.Append("<xdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"").Append(cx).Append("\" cy=\"").Append(cy)
                  .Append("\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></xdr:spPr>");
                sb.Append("</xdr:pic><xdr:clientData/></xdr:twoCellAnchor>");
            }

            sb.Append("</xdr:wsDr>");
            return sb.ToString();
        }

        string BuildDrawingRels()
        {
            var sb = new StringBuilder(Math.Max(512, _pics.Count * 160));
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < _pics.Count; i++)
            {
                int n = i + 1;
                string ext = _pics[i].IsPng ? ".png" : ".jpeg";
                sb.Append("<Relationship Id=\"rId").Append(n)
                  .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/image")
                  .Append(n).Append(ext).Append("\"/>");
            }
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        static string ColName(int n)
        {
            string s = "";
            while (n > 0)
            {
                int m = (n - 1) % 26;
                s = (char)('A' + m) + s;
                n = (n - 1) / 26;
            }
            return s;
        }

        static string SafeFormulaText(string s)
        {
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@')) return "'" + s;
            return s;
        }

        static string CleanXml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\t' || ch == '\n' || ch == '\r' || (ch >= 0x20 && ch <= 0xD7FF) || (ch >= 0xE000 && ch <= 0xFFFD))
                {
                    sb.Append(ch);
                }
                else if (char.IsHighSurrogate(ch) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    sb.Append(ch);
                    sb.Append(s[++i]);
                }
            }
            return sb.ToString();
        }

        static string EscapeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        static string EscapeAttr(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return EscapeText(s).Replace("\"", "&quot;").Replace("'", "&apos;");
        }
    }
}
