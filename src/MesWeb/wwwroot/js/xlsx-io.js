'use strict';
// ============================================================ Excel (.xlsx) / CSV – đọc & ghi không cần thư viện ngoài
var CRC_T = (function () { var t = new Uint32Array(256); for (var n = 0; n < 256; n++) { var c = n; for (var k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
function crc32(b) { var c = 0xFFFFFFFF; for (var i = 0; i < b.length; i++) c = CRC_T[(c ^ b[i]) & 255] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; }
function xmlEsc(s) { return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F]/g, ''); }
function colName(i) { var s = ''; i++; while (i > 0) { var m = (i - 1) % 26; s = String.fromCharCode(65 + m) + s; i = Math.floor((i - 1) / 26); } return s; }

/**
 * Tạo file .xlsx (1 sheet). rows: mảng mảng giá trị; dòng 0 là tiêu đề (in đậm).
 * opts.images: [{ row, col (đếm từ 0, dòng 0 = tiêu đề), png: Uint8Array, w, h (điểm ảnh) }] – ảnh nằm trong ô; opts.rowHeights: { chỉ số dòng: chiều cao (pt) }.
 */
function xlsxRowsXml(rows, opts) {
  var rh = (opts && opts.rowHeights) || {};
  return rows.map(function (r, ri) {
    return '<row r="' + (ri + 1) + '"' + (rh[ri] ? ' ht="' + rh[ri] + '" customHeight="1"' : '') + '>' + r.map(function (v, ci) {
      var ref = colName(ci) + (ri + 1), st = ri === ((opts && opts.hdr) || 0) && !(opts && opts.plain) ? ' s="1"' : '', fm = null;
      if (v !== null && typeof v === 'object') { st = ' s="' + v.s + '"'; fm = v.f || null; v = v.v; }
      if (fm) {
        var valXml = (typeof v === 'number' && isFinite(v)) ? '<v>' + v + '</v>' : '';
        return '<c r="' + ref + '"' + st + '><f>' + xmlEsc(fm) + '</f>' + valXml + '</c>';
      }
      if (v === null || v === undefined || v === '') return st ? '<c r="' + ref + '"' + st + '/>' : '';
      if (typeof v === 'number' && isFinite(v)) return '<c r="' + ref + '"' + st + '><v>' + v + '</v></c>';
      return '<c r="' + ref + '"' + st + ' t="inlineStr"><is><t xml:space="preserve">' + xmlEsc(v) + '</t></is></c>';
    }).join('') + '</row>';
  }).join('');
}
function xlsxColsXml(widths) { return (widths || []).map(function (w, i) { return '<col min="' + (i + 1) + '" max="' + (i + 1) + '" width="' + w + '" customWidth="1"/>'; }).join(''); }
/** Ô chọn trong Excel: [{ sqref: 'F2:F300', list: ['Ký hiệu', 'Số đo'] }] (danh sách ≤ 255 ký tự). */
function xlsxValidXml(v) {
  return v && v.length ? '<dataValidations count="' + v.length + '">' + v.map(function (x) {
    return '<dataValidation type="list" allowBlank="1" showErrorMessage="1" sqref="' + x.sqref + '"><formula1>"' + xmlEsc(x.list.join(',')) + '"</formula1></dataValidation>'; }).join('') + '</dataValidations>' : '';
}
/** Sheet phụ (sheet2…) cho makeXlsx(opts.extraSheets): { name, rows, widths, opts: { plain, validations, merges, rowHeights } } – không ảnh. */
function xlsxExtraSheetXml(x) {
  var o = x.opts || {}, cols = xlsxColsXml(x.widths), fy = o.freezeY || 1;
  return '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">' +
    (o.landscape ? '<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>' : '') + '<sheetViews><sheetView workbookViewId="0"><pane ySplit="' + fy + '" topLeftCell="A' + (fy + 1) + '" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>' + (cols ? '<cols>' + cols + '</cols>' : '') +
    '<sheetData>' + xlsxRowsXml(x.rows, o) + '</sheetData>' + (o.merges && o.merges.length ? '<mergeCells count="' + o.merges.length + '">' + o.merges.map(function (r) { return '<mergeCell ref="' + r + '"/>'; }).join('') + '</mergeCells>' : '') +
    xlsxValidXml(o.validations) + (o.landscape ? '<pageMargins left="0.4" right="0.4" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape" fitToWidth="1" fitToHeight="0"/>' : '') + '</worksheet>';
}
/** Tạo XML biểu đồ cột/thanh chuẩn OpenXML (chart1.xml, chart2.xml) cho makeXlsx(opts.charts). */
function xlsxChartXml(ch) {
  var dir = ch.barDir || 'col', clr = ch.color || '2F5597', numFmt = ch.numFmt || '0.0';
  return '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
    '<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">' +
    '<c:roundedCorners val="0"/><c:chart>' +
    '<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz="1100" b="1"><a:solidFill><a:srgbClr val="1F3864"/></a:solidFill></a:defRPr></a:pPr><a:r><a:rPr lang="vi-VN" sz="1100" b="1"/><a:t>' + xmlEsc(ch.title || '') + '</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title>' +
    '<c:autoTitleDeleted val="0"/><c:plotArea><c:layout/>' +
    '<c:barChart><c:barDir val="' + dir + '"/><c:grouping val="clustered"/><c:varyColors val="0"/>' +
    '<c:ser><c:idx val="0"/><c:order val="0"/>' +
    '<c:tx><c:v>' + xmlEsc(ch.series || '') + '</c:v></c:tx>' +
    '<c:spPr><a:solidFill><a:srgbClr val="' + clr + '"/></a:solidFill><a:ln><a:noFill/></a:ln></c:spPr>' +
    '<c:dLbls><c:numFmt formatCode="' + numFmt + '" sourceLinked="0"/><c:showLegendKey val="0"/><c:showVal val="1"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/></c:dLbls>' +
    '<c:cat><c:strRef><c:f>' + xmlEsc(ch.catRef) + '</c:f></c:strRef></c:cat>' +
    '<c:val><c:numRef><c:f>' + xmlEsc(ch.valRef) + '</c:f></c:numRef></c:val>' +
    '</c:ser><c:gapWidth val="80"/><c:axId val="1001"/><c:axId val="1002"/></c:barChart>' +
    '<c:catAx><c:axId val="1001"/><c:scaling><c:orientation val="' + (dir === 'bar' ? 'maxMin' : 'minMax') + '"/></c:scaling><c:delete val="0"/><c:axPos val="' + (dir === 'bar' ? 'l' : 'b') + '"/><c:tickLblPos val="nextTo"/><c:crossAx val="1002"/><c:crosses val="autoZero"/></c:catAx>' +
    '<c:valAx><c:axId val="1002"/><c:scaling><c:orientation val="minMax"/>' + (ch.maxVal ? '<c:max val="' + ch.maxVal + '"/>' : '') + '</c:scaling><c:delete val="0"/><c:axPos val="' + (dir === 'bar' ? 'b' : 'l') + '"/><c:majorGridlines><c:spPr><a:ln w="6350"><a:solidFill><a:srgbClr val="E5E7EB"/></a:solidFill></a:ln></c:spPr></c:majorGridlines><c:numFmt formatCode="' + numFmt + '" sourceLinked="0"/><c:tickLblPos val="nextTo"/><c:crossAx val="1001"/><c:crosses val="autoZero"/></c:valAx>' +
    '</c:plotArea><c:plotVisOnly val="1"/></c:chart>' +
    '<c:spPr><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill><a:ln w="9525"><a:solidFill><a:srgbClr val="D1D5DB"/></a:solidFill></a:ln></c:spPr>' +
    '</c:chartSpace>';
}
function makeXlsx(sheetName, rows, widths, opts) {
  var imgs = (opts && opts.images) || [], charts = (opts && opts.charts) || [], extra = (opts && opts.extraSheets) || [];
  var sd = xlsxRowsXml(rows, opts);
  var cols = xlsxColsXml(widths);
  var hasDraw = imgs.length > 0 || charts.length > 0;
  var EMU = 9525, NS_R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
  var drawParts = imgs.map(function (m, i) {
    var cx = Math.round(m.w * EMU), cy = Math.round(m.h * EMU);
    return '<xdr:oneCellAnchor><xdr:from><xdr:col>' + m.col + '</xdr:col><xdr:colOff>' + 4 * EMU + '</xdr:colOff><xdr:row>' + m.row + '</xdr:row><xdr:rowOff>' + 4 * EMU + '</xdr:rowOff></xdr:from>' +
      '<xdr:ext cx="' + cx + '" cy="' + cy + '"/><xdr:pic><xdr:nvPicPr><xdr:cNvPr id="' + (i + 2) + '" name="QR ' + (i + 1) + '"/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr>' +
      '<xdr:blipFill><a:blip r:embed="rId' + (i + 1) + '"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="' + cx + '" cy="' + cy + '"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic><xdr:clientData/></xdr:oneCellAnchor>';
  }).concat(charts.map(function (ch, i) {
    var rid = imgs.length + i + 1;
    return '<xdr:twoCellAnchor><xdr:from><xdr:col>' + ch.fromCol + '</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>' + ch.fromRow + '</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>' +
      '<xdr:to><xdr:col>' + ch.toCol + '</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>' + ch.toRow + '</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>' +
      '<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="' + (imgs.length + i + 10) + '" name="Chart ' + (i + 1) + '"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>' +
      '<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>' +
      '<a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="' + NS_R + '" r:id="rId' + rid + '"/></a:graphicData></a:graphic>' +
      '</xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>';
  }));
  var drawing = hasDraw ? '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="' + NS_R + '">' + drawParts.join('') + '</xdr:wsDr>' : null;
  var files = [
    ['[Content_Types].xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>' + (imgs.length ? '<Default Extension="png" ContentType="image/png"/>' : '') + (hasDraw ? '<Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>' : '') + charts.map(function (_, i) { return '<Override PartName="/xl/charts/chart' + (i + 1) + '.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/>'; }).join('') + '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>' + extra.map(function (x, i) { return '<Override PartName="/xl/worksheets/sheet' + (i + 2) + '.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>'; }).join('') + '<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>'],
    ['_rels/.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'],
    ['xl/workbook.xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="' + xmlEsc(sheetName.slice(0, 31)) + '" sheetId="1" r:id="rId1"/>' + extra.map(function (x, i) { return '<sheet name="' + xmlEsc(x.name.slice(0, 31)) + '" sheetId="' + (i + 2) + '" r:id="rId' + (i + 3) + '"/>'; }).join('') + '</sheets><calcPr calcId="191029" fullCalcOnLoad="1"/></workbook>'],
    ['xl/_rels/workbook.xml.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>' + extra.map(function (x, i) { return '<Relationship Id="rId' + (i + 3) + '" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet' + (i + 2) + '.xml"/>'; }).join('') + '</Relationships>'],
    ['xl/styles.xml', (opts && opts.stylesXml) || '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFDDEBF7"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/></cellXfs></styleSheet>'],
    ['xl/worksheets/sheet1.xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="' + NS_R + '">' + (opts && opts.landscape ? '<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>' : '') + (opts && opts.freeze ? '<sheetViews><sheetView workbookViewId="0"><pane xSplit="' + opts.freeze.x + '" ySplit="' + opts.freeze.y + '" topLeftCell="' + colName(opts.freeze.x) + (opts.freeze.y + 1) + '" activePane="bottomRight" state="frozen"/></sheetView></sheetViews>' : opts && opts.noFreeze ? '<sheetViews><sheetView showGridLines="0" workbookViewId="0"/></sheetViews>' : '<sheetViews><sheetView workbookViewId="0"><pane ySplit="' + (((opts && opts.hdr) || 0) + 1) + '" topLeftCell="A' + (((opts && opts.hdr) || 0) + 2) + '" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>') + (cols ? '<cols>' + cols + '</cols>' : '') + '<sheetData>' + sd + '</sheetData>' + (opts && opts.merges && opts.merges.length ? '<mergeCells count="' + opts.merges.length + '">' + opts.merges.map(function (r) { return '<mergeCell ref="' + r + '"/>'; }).join('') + '</mergeCells>' : '') + xlsxValidXml(opts && opts.validations) + (opts && opts.landscape ? '<pageMargins left="0.4" right="0.4" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape" fitToWidth="1" fitToHeight="0"/>' : '') + (hasDraw ? '<drawing r:id="rId1"/>' : '') + '</worksheet>']
  ];
  extra.forEach(function (x, i) { files.push(['xl/worksheets/sheet' + (i + 2) + '.xml', xlsxExtraSheetXml(x)]); });
  if (hasDraw) {
    files.push(['xl/worksheets/_rels/sheet1.xml.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="' + NS_R + '/drawing" Target="../drawings/drawing1.xml"/></Relationships>']);
    files.push(['xl/drawings/drawing1.xml', drawing]);
    var drawRels = imgs.map(function (m, i) {
      return '<Relationship Id="rId' + (i + 1) + '" Type="' + NS_R + '/image" Target="../media/image' + (i + 1) + '.png"/>';
    }).concat(charts.map(function (_, i) {
      return '<Relationship Id="rId' + (imgs.length + i + 1) + '" Type="' + NS_R + '/chart" Target="../charts/chart' + (i + 1) + '.xml"/>';
    }));
    files.push(['xl/drawings/_rels/drawing1.xml.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' + drawRels.join('') + '</Relationships>']);
    imgs.forEach(function (m, i) { files.push(['xl/media/image' + (i + 1) + '.png', m.png]); });
    charts.forEach(function (ch, i) { files.push(['xl/charts/chart' + (i + 1) + '.xml', xlsxChartXml(ch)]); });
  }
  return zipStoredBlob(files);
}
/** Gói các file [[tên, chuỗi | Uint8Array]] thành .xlsx (zip không nén) – dùng chung cho makeXlsx và xlBook. */
function zipStoredBlob(files) {
  var enc = new TextEncoder();
  var parts = [], central = [], off = 0;
  files.forEach(function (f) {
    var name = enc.encode(f[0]), data = typeof f[1] === 'string' ? enc.encode(f[1]) : f[1], crc = crc32(data);
    var lh = new DataView(new ArrayBuffer(30));
    lh.setUint32(0, 0x04034b50, true); lh.setUint16(4, 20, true); lh.setUint16(6, 0x0800, true); lh.setUint16(8, 0, true);
    lh.setUint32(14, crc, true); lh.setUint32(18, data.length, true); lh.setUint32(22, data.length, true); lh.setUint16(26, name.length, true);
    var ch = new DataView(new ArrayBuffer(46));
    ch.setUint32(0, 0x02014b50, true); ch.setUint16(4, 20, true); ch.setUint16(6, 20, true); ch.setUint16(8, 0x0800, true);
    ch.setUint32(16, crc, true); ch.setUint32(20, data.length, true); ch.setUint32(24, data.length, true); ch.setUint16(28, name.length, true); ch.setUint32(42, off, true);
    parts.push(lh.buffer, name, data); central.push(ch.buffer, name);
    off += 30 + name.length + data.length;
  });
  var csize = central.reduce(function (a, b) { return a + (b.byteLength !== undefined ? b.byteLength : b.length); }, 0);
  var end = new DataView(new ArrayBuffer(22));
  end.setUint32(0, 0x06054b50, true); end.setUint16(8, files.length, true); end.setUint16(10, files.length, true); end.setUint32(12, csize, true); end.setUint32(16, off, true);
  return new Blob(parts.concat(central, [end.buffer]), { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
}
function download(blob, fileName) {
  var a = h('a', { href: URL.createObjectURL(blob), download: fileName }); document.body.appendChild(a); a.click();
  setTimeout(function () { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
}
/** Bộ style cho file Excel OEE (đồng bộ phong cách KPI Thiết bị): S({ f, fill: 1..8, b, nf: 0..3, h, wrap }) → chỉ số xf. */
function xlStyleBook() {
  var FONTS = [['', 10, '000000'], ['b', 10, '000000'], ['b', 16, '1F3864'], ['i', 9, '6B7280'], ['b', 9, 'FFFFFF'], ['b', 14, '1F3864'], ['b', 10, '15803D'], ['b', 10, 'B45309'], ['b', 10, 'B91C1C'],
    ['b', 11, '1F3864'], ['b', 9, '1F3864'], ['b', 14, 'B91C1C'], ['b', 14, 'B45309'], ['b', 14, '15803D'], ['b', 15, 'FFFFFF'], ['i', 9.5, '1F3864']];
  var FILLS = ['1F3864', 'F8FAFC', 'E2E8F0', '2F5597', 'D9E1F2', 'DCFCE7', 'FEF3C7', 'FEE2E2'];   // 1 navy, 2 zebra, 3 tổng, 4 dải nhóm, 5 xanh nhạt mục, 6 đạt, 7 cảnh báo, 8 chưa đạt
  var NF = [0, 3, 2, 164], xfs = [], map = {};
  function S(o) {
    o = o || {};
    var f = o.f || 0, fl = o.fill || 0, b = o.b ? 1 : 0, nf = o.nf || 0, hz = o.h || 'left', wr = o.wrap ? 1 : 0, key = [f, fl, b, nf, hz, wr].join('|');
    if (map[key] === undefined) {
      map[key] = xfs.length;
      xfs.push('<xf numFmtId="' + NF[nf] + '" fontId="' + f + '" fillId="' + (fl ? fl + 1 : 0) + '" borderId="' + b + '" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="' + hz + '" vertical="center"' + (wr ? ' wrapText="1"' : '') + '/></xf>');
    }
    return map[key];
  }
  function xml() {
    var bd = function (t) { return '<' + t + ' style="thin"><color rgb="FFD1D5DB"/></' + t + '>'; };
    return '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="1"><numFmt numFmtId="164" formatCode="0.0%"/></numFmts>' +
      '<fonts count="' + FONTS.length + '">' + FONTS.map(function (x) { return '<font>' + (x[0] === 'b' ? '<b/>' : x[0] === 'i' ? '<i/>' : '') + '<sz val="' + x[1] + '"/><color rgb="FF' + x[2] + '"/><name val="Calibri"/></font>'; }).join('') + '</fonts>' +
      '<fills count="' + (FILLS.length + 2) + '"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>' +
      FILLS.map(function (c) { return '<fill><patternFill patternType="solid"><fgColor rgb="FF' + c + '"/><bgColor indexed="64"/></patternFill></fill>'; }).join('') + '</fills>' +
      '<borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border>' + bd('left') + bd('right') + bd('top') + bd('bottom') + '<diagonal/></border></borders>' +
      '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="' + xfs.length + '">' + xfs.join('') + '</cellXfs></styleSheet>';
  }
  S({});                                                              // xf 0 = mặc định
  return { S: S, xml: xml };
}
/** Dựng 1 sheet: put([{ v, s, span }], chiềuCao) – span > 1 tự gộp ô; blank() thêm dòng trống. */
function xlSheet() {
  var rows = [], merges = [], heights = {};
  return {
    rows: rows, merges: merges, heights: heights,
    put: function (cells, ht) {
      var ri = rows.length, row = [], ci = 0;
      cells.forEach(function (c) {
        var span = c.span || 1;
        row.push({ v: c.v === undefined ? null : c.v, f: c.f || null, s: c.s || 0 });
        for (var k = 1; k < span; k++) row.push({ v: null, s: c.s || 0 });
        if (span > 1) merges.push(colName(ci) + (ri + 1) + ':' + colName(ci + span - 1) + (ri + 1));
        ci += span;
      });
      rows.push(row);
      if (ht) heights[ri] = ht;
    },
    blank: function () { rows.push([]); }
  };
}
/** Cộng nhóm dòng OEE (máy × ca): tổng + A / P / OEE tính từ tổng giờ, không lấy trung bình %. Chất lượng chỉ dùng nội bộ để ra OEE. */
function oeeAggRows(list) {
  var a = { shots: 0, parts: 0, rej: 0, planQty: 0, plSec: 0, pstop: 0, run: 0, idle: 0, alarm: 0, off: 0, pn: 0, pd: 0 };
  list.forEach(function (r) {
    a.shots += r.Shots || 0; a.parts += r.TotalParts || 0; a.rej += r.RejectParts || 0; a.planQty += r.PlanQty || 0;
    a.plSec += r.PlannedSec || 0; a.pstop += r.PlannedStopSec || 0; a.run += r.RunSec || 0; a.idle += r.IdleSec || 0; a.alarm += r.AlarmSec || 0; a.off += r.OfflineSec || 0;
    if (r.Performance !== null && r.Performance !== undefined && (r.RunSec || 0) > 0) { a.pn += r.Performance * r.RunSec; a.pd += r.RunSec; }
  });
  a.A = a.plSec > 0 ? Math.min(1, a.run / a.plSec) : null;
  a.P = a.pd > 0 ? a.pn / a.pd : (a.A !== null ? 1 : null);
  var q = a.parts > 0 ? Math.min(1, (a.parts - Math.min(a.rej, a.parts)) / a.parts) : (a.A !== null ? 1 : null);
  a.O = a.A === null ? null : (a.run === 0 ? 0 : a.A * a.P * q);
  a.stopSec = Math.max(0, a.plSec - a.run);
  a.S = a.plSec > 0 ? a.stopSec / a.plSec : null;
  a.planPct = a.planQty > 0 ? a.parts / a.planQty : null;
  return a;
}
/** Xuất Excel trang HS tổng hợp (OEE) theo mẫu 3 sheet: Tổng hợp · Chi tiết ca - máy · Danh sách dừng.
 *  o = { rows, from, to, machineLabel, crewLabel, shiftLabel?, machine?, crew?, button?, file }. Lấy thêm khuôn / KH ca từ /api/oee/shift-detail và các lần dừng từ /api/downtime. */
function oeeExportExcel(o) {
  var rows = o.rows || [];
  if (!rows.length) { toast('Chưa có dữ liệu để xuất.', true); return; }
  if (o.button) o.button.disabled = true;
  var finish = function () { if (o.button) o.button.disabled = false; };
  toast('Đang tạo file Excel…');
  var seen = {}, shifts = [], det = {}, evs = [];
  rows.forEach(function (r) {
    var d = String(r.ShiftDate).slice(0, 10), k = d + '|' + r.ShiftId;
    if (r.ShiftId && !seen[k]) { seen[k] = 1; shifts.push({ k: k, date: d, id: r.ShiftId }); }
  });
  var chain = Promise.resolve();
  for (var i = 0; i < shifts.length; i += 6) (function (batch) {
    chain = chain.then(function () {
      return Promise.all(batch.map(function (s) {
        return api('GET', '/api/oee/shift-detail?' + qs({ date: s.date, shiftId: s.id })).then(function (d) { det[s.k] = d; }, function () { });
      }));
    });
  })(shifts.slice(i, i + 6));
  chain.then(function () {
    return api('GET', '/api/downtime?' + qs({ machine: o.machine || '', crew: o.crew || '', from: o.from, to: o.to, onlyNoReason: '0', minMinutes: '1' }))
      .then(function (d) { evs = d || []; }, function () { evs = []; toast('Không tải được danh sách dừng – phần lý do dừng sẽ để trống.', true); });
  }).then(function () {
    if (evs.length >= 5000) toast('Danh sách dừng quá dài (5000 dòng) – chỉ lấy các lần dừng mới nhất; nên chọn kỳ ngắn hơn.', true);
    oeeBuildXlsx(o, rows, det, evs);
  }).then(finish, function (e) { finish(); toast('Xuất Excel lỗi: ' + (e && e.message ? e.message : e), true); });
}
function oeeBuildXlsx(o, rows, det, evs) {
  var X = xlStyleBook(), S = X.S, r6 = function (v) { return Math.round(v * 1e6) / 1e6; };
  var hrs = function (sec) { return sec === null || sec === undefined ? null : sec / 3600; };
  var pad = function (n) { return (n < 10 ? '0' : '') + n; }, dt = function (s) { return s ? fmtD(String(s)) + ' ' + String(s).slice(11, 16) : ''; };
  // 1. bổ sung khuôn / cavity / KH ca từ chi tiết từng ca
  rows.forEach(function (r) {
    var d = det[String(r.ShiftDate).slice(0, 10) + '|' + r.ShiftId], x = null;
    ((d && d.machines) || []).forEach(function (m) { if (m.MachineId === r.MachineId) x = m; });
    r.MoldName = x ? (x.MoldName || x.MoldCode || '') : (r.MoldName || '');
    r.Cavity = x && x.Cavity ? x.Cavity : (r.Cavity || null);
    r.PlanQty = x && x.PlanQty ? x.PlanQty : (r.PlanQty || null);
    r._rs = {};
  });
  rows = rows.slice().sort(function (a, b) {
    var sa = String(a.ShiftStart), sb = String(b.ShiftStart);
    return sa < sb ? -1 : sa > sb ? 1 : (a.MachineCode < b.MachineCode ? -1 : a.MachineCode > b.MachineCode ? 1 : 0);
  });
  // 2. gán mỗi lần dừng vào ca × máy chứa thời điểm bắt đầu
  var byM = {}, rmap = {}, rorder = [], tot = {}, mach = {}, list = [];
  rows.forEach(function (r) { (byM[r.MachineCode] = byM[r.MachineCode] || []).push(r); });
  (state.lookups.reasons || []).forEach(function (x) { rmap[x.id] = x; rorder.push(String(x.name).replace(/ \(có kế hoạch\)$/, '')); });
  (evs || []).forEach(function (e) {
    var st = String(e.StartTime).slice(0, 19), arr = byM[e.Machine] || [], row = null;
    for (var i = 0; i < arr.length; i++) if (st >= String(arr[i].ShiftStart).slice(0, 19) && st < String(arr[i].ShiftEnd).slice(0, 19)) { row = arr[i]; break; }
    if (!row) return;
    var rm = e.ReasonCode ? rmap[e.ReasonCode] : null, s = Number(e.Status), mi = Number(e.Minutes) || 0;
    var name = e.ReasonName || (s === 0 ? 'Mất kết nối' : 'Chưa có lý do'), grp = rm ? (rm.cat || '') : (s === 0 ? 'Hệ thống' : 'Khác');
    var t = tot[name] || (tot[name] = { name: name, grp: grp, n: 0, min: 0 }); t.n += 1; t.min += mi;
    var mm = mach[row.MachineCode] || (mach[row.MachineCode] = {}); mm[name] = (mm[name] || 0) + mi;
    row._rs[name] = (row._rs[name] || 0) + mi;
    list.push({ row: row, e: e, name: name, grp: grp, planned: !!(rm && rm.planned), type: s === 3 ? 'Lỗi' : s === 0 ? 'Mất KN' : 'Dừng', min: mi });
  });
  var rcols = [], used = {};
  rorder.forEach(function (n) { if (tot[n] && !used[n]) { used[n] = 1; rcols.push(n); } });
  Object.keys(tot).forEach(function (n) { if (!used[n] && n !== 'Chưa có lý do') { used[n] = 1; rcols.push(n); } });
  if (tot['Chưa có lý do']) rcols.push('Chưa có lý do');
  // 3. style (đồng bộ màu nền & bảng màu của form KPI Thiết bị)
  var sTitle = S({ f: 14, fill: 1, h: 'left' }), sSub = S({ f: 15, fill: 5, h: 'left' }), sSec = S({ f: 9, fill: 5, b: 1, h: 'left' }), sHdr = S({ f: 4, fill: 1, b: 1, h: 'center', wrap: 1 }), sBand = S({ f: 4, fill: 4, b: 1, h: 'center' });
  var cell = function (nf, h, tt, f, fl) { return S({ f: f === undefined ? (tt ? 1 : 0) : f, fill: fl !== undefined ? fl : (tt ? 3 : 0), b: 1, nf: nf, h: h || (nf ? 'right' : 'left') }); };
  var lvlF = [8, 7, 6], lvlBig = [11, 12, 13], lvlFill = [8, 7, 6];       // 0 đỏ (fill 8) · 1 vàng (fill 7) · 2 xanh (fill 6)
  var pctC = function (v, inv, tt, alt) {
    if (v === null || v === undefined) return cell(3, 'right', tt, undefined, tt ? 3 : (alt ? 2 : 0));
    var lv = oeeLvl(r6(inv ? 1 - v : v));
    return cell(3, 'right', tt, lvlF[lv], lvlFill[lv]);
  };
  var hd = function (t, span) { return { v: t, s: sHdr, span: span }; };
  var statRow = function (a, rNum, alt) {                                 // dòng ca (có công thức động cho Đạt KH, Tổng dừng, Tỉ lệ dừng, A)
    var fl = alt ? 2 : 0;
    return [{ v: a.shots, s: cell(1, 'right', false, 0, fl) }, { v: a.parts, s: cell(1, 'right', false, 0, fl) }, { v: a.rej, s: cell(1, 'right', false, 0, fl) }, { v: a.planQty || null, s: cell(1, 'right', false, 0, fl) },
      { v: a.planPct, f: 'IFERROR(F' + rNum + '/H' + rNum + ',0)', s: cell(3, 'right', false, 0, fl) },
      { v: hrs(a.plSec), s: cell(2, 'right', false, 0, fl) }, { v: hrs(a.run), s: cell(2, 'right', false, 0, fl) },
      { v: hrs(a.stopSec), f: 'MAX(0,J' + rNum + '-K' + rNum + ')', s: cell(2, 'right', false, 0, fl) },
      { v: a.S, f: 'IFERROR(L' + rNum + '/J' + rNum + ',0)', s: pctC(a.S, true, false, alt) },
      { v: a.A, f: 'IFERROR(MIN(1,K' + rNum + '/J' + rNum + '),0)', s: pctC(a.A, false, false, alt) },
      { v: a.P, s: pctC(a.P, false, false, alt) }, { v: a.O, s: pctC(a.O, false, false, alt) }];
  };
  var A = oeeAggRows(rows), now = new Date();
  var shList = groupOeeByShift(rows).sort(function (a, b) { return String(a.ShiftStart) < String(b.ShiftStart) ? -1 : String(a.ShiftStart) > String(b.ShiftStart) ? 1 : 0; });
  var shStartRow = 9, shEndRow = shStartRow + Math.max(1, shList.length) - 1, shTotRow = shStartRow + shList.length;
  // ===== Sheet 1: Tổng hợp =====
  var d1 = xlSheet();
  d1.put([{ v: '  BÁO CÁO HIỆU SUẤT THIẾT BỊ (OEE) – KB TECH', s: sTitle, span: 16 }], 30);
  d1.put([{ v: '  Kỳ báo cáo: ' + fmtD(o.from) + ' – ' + fmtD(o.to) + ' · Máy: ' + (o.machineLabel || 'Tất cả') + ' · Tổ: ' + (o.crewLabel || 'Tất cả') + (o.shiftLabel ? ' · Ca: ' + o.shiftLabel : '') +
    ' · Xuất lúc: ' + pad(now.getDate()) + '/' + pad(now.getMonth() + 1) + '/' + now.getFullYear() + ' ' + pad(now.getHours()) + ':' + pad(now.getMinutes()), s: sSub, span: 16 }], 20);
  d1.blank();
  var kl = S({ f: 10, fill: 5, b: 1, h: 'center' }), kn = S({ f: 5, fill: 2, b: 1, nf: 2, h: 'center' });
  var kbig = function (v, inv) {
    if (v === null || v === undefined) return kn;
    var lv = oeeLvl(r6(inv ? 1 - v : v));
    return S({ f: lvlBig[lv], fill: lvlFill[lv], b: 1, nf: 3, h: 'center' });
  };
  var spans = [3, 2, 2, 2, 2, 2, 3];
  var kpi = [
    ['Giờ kế hoạch (h)', hrs(A.plSec), kn, 'J' + shTotRow],
    ['Giờ chạy (h)', hrs(A.run), kn, 'K' + shTotRow],
    ['Tổng dừng (h)', hrs(A.stopSec), kn, 'L' + shTotRow],
    ['Tỉ lệ dừng', A.S, kbig(A.S, true), 'M' + shTotRow],
    ['HS thời gian (A)', A.A, kbig(A.A), 'N' + shTotRow],
    ['HS tính năng (P)', A.P, kbig(A.P), 'O' + shTotRow],
    ['OEE TỔNG THỂ', A.O, kbig(A.O), 'P' + shTotRow]
  ];
  d1.put(kpi.map(function (k, i) { return { v: k[0], s: kl, span: spans[i] }; }), 20);
  d1.put(kpi.map(function (k, i) { return { v: k[1], f: shList.length ? k[3] : null, s: k[2], span: spans[i] }; }), 32);
  d1.blank();
  d1.put([{ v: '  BẢNG 1: TỔNG HỢP THEO CA', s: sSec, span: 16 }], 22);
  d1.put(['Ngày', 'Ca', 'Tổ', 'Số máy', 'Shot', 'Sản phẩm', 'SP lỗi', 'KH ca (sp)', 'Đạt KH', 'Kế hoạch (h)', 'Chạy (h)', 'Tổng dừng (h)', 'Tỉ lệ dừng', 'HS thời gian', 'HS tính năng', 'OEE'].map(function (t) { return hd(t); }), 30);
  shList.forEach(function (g, idx) {
    var rn = shStartRow + idx, alt = idx % 2 === 1, fl = alt ? 2 : 0;
    d1.put([{ v: fmtD(g.ShiftDate), s: cell(0, 'center', false, 0, fl) }, { v: g.ShiftName, s: cell(0, 'center', false, 0, fl) }, { v: g.CrewName || '', s: cell(0, 'center', false, 0, fl) }, { v: g._rows.length, s: cell(1, 'right', false, 0, fl) }].concat(statRow(oeeAggRows(g._rows), rn, alt)), 19);
  });
  var mcodes = Object.keys(byM);
  var sumRange = function (col) { return shList.length ? 'SUM(' + col + shStartRow + ':' + col + shEndRow + ')' : null; };
  d1.put([
    { v: 'TỔNG KỲ', s: cell(0, 'center', true), span: 3 },
    { v: mcodes.length, s: cell(1, 'right', true) },
    { v: A.shots, f: sumRange('E'), s: cell(1, 'right', true) },
    { v: A.parts, f: sumRange('F'), s: cell(1, 'right', true) },
    { v: A.rej, f: sumRange('G'), s: cell(1, 'right', true) },
    { v: A.planQty || null, f: sumRange('H'), s: cell(1, 'right', true) },
    { v: A.planPct, f: 'IFERROR(F' + shTotRow + '/H' + shTotRow + ',0)', s: cell(3, 'right', true) },
    { v: hrs(A.plSec), f: sumRange('J'), s: cell(2, 'right', true) },
    { v: hrs(A.run), f: sumRange('K'), s: cell(2, 'right', true) },
    { v: hrs(A.stopSec), f: 'MAX(0,J' + shTotRow + '-K' + shTotRow + ')', s: cell(2, 'right', true) },
    { v: A.S, f: 'IFERROR(L' + shTotRow + '/J' + shTotRow + ',0)', s: pctC(A.S, true, true) },
    { v: A.A, f: 'IFERROR(MIN(1,K' + shTotRow + '/J' + shTotRow + '),0)', s: pctC(A.A, false, true) },
    { v: A.P, s: pctC(A.P, false, true) },
    { v: A.O, s: pctC(A.O, false, true) }
  ], 22);
  d1.blank();
  var topSecRow = d1.rows.length;
  d1.put([{ v: '  BẢNG 2: TOP 10 LÝ DO DỪNG (CẢ KỲ)', s: sSec, span: 11 }], 22);
  d1.put([hd('STT'), hd('Lý do', 3), hd('Nhóm', 2), hd('Số lần'), hd('Phút'), hd('Giờ'), hd('% tổng dừng'), hd('Lũy kế %')], 30);
  var topAll = Object.keys(tot).map(function (k) { return tot[k]; }).sort(function (a, b) { return b.min - a.min; });
  var topSlice = topAll.slice(0, 10), topStartRow = d1.rows.length + 1, topEndRow = topStartRow + topSlice.length - 1, topTotRow = topEndRow + 1;
  var allMin = topAll.reduce(function (s, x) { return s + x.min; }, 0), cum = 0, tn = 0, tm = 0;
  topSlice.forEach(function (x, i) {
    cum += x.min; tn += x.n; tm += x.min;
    var rn = topStartRow + i, fl = i % 2 === 1 ? 2 : 0;
    d1.put([
      { v: i + 1, s: cell(0, 'center', false, 0, fl) },
      { v: x.name, s: cell(0, 'left', false, 0, fl), span: 3 },
      { v: x.grp, s: cell(0, 'left', false, 0, fl), span: 2 },
      { v: x.n, s: cell(1, 'right', false, 0, fl) },
      { v: Math.round(x.min), s: cell(1, 'right', false, 0, fl) },
      { v: x.min / 60, f: 'H' + rn + '/60', s: cell(2, 'right', false, 0, fl) },
      { v: allMin > 0 ? x.min / allMin : null, f: 'IFERROR(H' + rn + '/$H$' + topTotRow + ',0)', s: cell(3, 'right', false, 0, fl) },
      { v: allMin > 0 ? cum / allMin : null, f: i === 0 ? 'J' + rn : ('K' + (rn - 1) + '+J' + rn), s: cell(3, 'right', false, 0, fl) }
    ], 19);
  });
  if (topSlice.length) d1.put([
    { v: 'TỔNG TOP ' + topSlice.length, s: cell(0, 'center', true), span: 6 },
    { v: tn, f: 'SUM(G' + topStartRow + ':G' + topEndRow + ')', s: cell(1, 'right', true) },
    { v: Math.round(tm), f: 'SUM(H' + topStartRow + ':H' + topEndRow + ')', s: cell(1, 'right', true) },
    { v: tm / 60, f: 'SUM(I' + topStartRow + ':I' + topEndRow + ')', s: cell(2, 'right', true) },
    { v: allMin > 0 ? tm / allMin : null, f: 'SUM(J' + topStartRow + ':J' + topEndRow + ')', s: cell(3, 'right', true) },
    { v: null, s: cell(3, 'right', true) }
  ], 21);
  d1.blank();
  var machSecRow = d1.rows.length;
  d1.put([{ v: '  BẢNG 3: TỔNG HỢP THEO MÁY', s: sSec, span: 12 }], 22);
  d1.put([hd('Máy'), hd('Kế hoạch (h)'), hd('Chạy (h)'), hd('Tổng dừng (h)'), hd('Tỉ lệ dừng'), hd('HS thời gian'), hd('HS tính năng'), hd('OEE'), hd('Lý do dừng nhiều nhất', 4)], 30);
  var mList = mcodes.map(function (c) { return { code: c, a: oeeAggRows(byM[c]) }; }).sort(function (x, y) { return y.a.stopSec - x.a.stopSec; });
  var mStartRow = d1.rows.length + 1, mEndRow = mStartRow + mList.length - 1, mTotRow = mEndRow + 1;
  mList.forEach(function (m, idx) {
    var mm = mach[m.code] || {}, best = null, a = m.a, rn = mStartRow + idx, alt = idx % 2 === 1, fl = alt ? 2 : 0;
    Object.keys(mm).forEach(function (n) { if (best === null || mm[n] > mm[best]) best = n; });
    d1.put([
      { v: m.code, s: cell(0, 'center', false, 1, fl) },
      { v: hrs(a.plSec), s: cell(2, 'right', false, 0, fl) },
      { v: hrs(a.run), s: cell(2, 'right', false, 0, fl) },
      { v: hrs(a.stopSec), f: 'MAX(0,B' + rn + '-C' + rn + ')', s: cell(2, 'right', false, 0, fl) },
      { v: a.S, f: 'IFERROR(D' + rn + '/B' + rn + ',0)', s: pctC(a.S, true, false, alt) },
      { v: a.A, f: 'IFERROR(MIN(1,C' + rn + '/B' + rn + '),0)', s: pctC(a.A, false, false, alt) },
      { v: a.P, s: pctC(a.P, false, false, alt) },
      { v: a.O, s: pctC(a.O, false, false, alt) },
      { v: best === null ? '' : best + ' (' + (Math.round(mm[best] / 6) / 10) + ' h)', s: cell(0, 'left', false, 0, fl), span: 4 }
    ], 19);
  });
  if (mList.length) d1.put([
    { v: 'TỔNG / TB', s: cell(0, 'center', true) },
    { v: hrs(A.plSec), f: 'SUM(B' + mStartRow + ':B' + mEndRow + ')', s: cell(2, 'right', true) },
    { v: hrs(A.run), f: 'SUM(C' + mStartRow + ':C' + mEndRow + ')', s: cell(2, 'right', true) },
    { v: hrs(A.stopSec), f: 'SUM(D' + mStartRow + ':D' + mEndRow + ')', s: cell(2, 'right', true) },
    { v: A.S, f: 'IFERROR(D' + mTotRow + '/B' + mTotRow + ',0)', s: pctC(A.S, true, true) },
    { v: A.A, f: 'IFERROR(MIN(1,C' + mTotRow + '/B' + mTotRow + '),0)', s: pctC(A.A, false, true) },
    { v: A.P, s: pctC(A.P, false, true) },
    { v: A.O, s: pctC(A.O, false, true) },
    { v: mList.length + ' máy', s: cell(0, 'center', true), span: 4 }
  ], 22);
  // 2 biểu đồ Native Excel Charts đặt gọn vùng trống bên phải Bảng 2 & Bảng 3 (không đè chữ)
  var charts = [];
  if (topSlice.length) {
    charts.push({
      title: 'TOP LÝ DO DỪNG MÁY (GIỜ)', series: 'Giờ dừng', barDir: 'bar', color: 'C55A11', numFmt: '0.0',
      catRef: "'Tổng hợp'!$B$" + topStartRow + ":$B$" + topEndRow,
      valRef: "'Tổng hợp'!$I$" + topStartRow + ":$I$" + topEndRow,
      fromCol: 11, fromRow: topSecRow, toCol: 16, toRow: Math.max(topSecRow + 13, topTotRow)
    });
  }
  if (shList.length) {
    var c2Start = Math.max(machSecRow, topSlice.length ? Math.max(topSecRow + 14, topTotRow + 1) : machSecRow);
    charts.push({
      title: 'XU HƯỚNG OEE (%) THEO CA', series: 'OEE (%)', barDir: 'col', color: '2F5597', numFmt: '0.0%', maxVal: 1,
      catRef: "'Tổng hợp'!$A$" + shStartRow + ":$B$" + shEndRow,
      valRef: "'Tổng hợp'!$P$" + shStartRow + ":$P$" + shEndRow,
      fromCol: 12, fromRow: c2Start, toCol: 16, toRow: c2Start + 14
    });
  }
  // ===== Sheet 2: Chi tiết ca - máy =====
  var d2 = xlSheet(), band = [['THÔNG TIN', 6], ['SẢN LƯỢNG', 5], ['THỜI GIAN (giờ)', 7], ['HIỆU SUẤT', 4]];
  if (rcols.length) band.push(['DỪNG THEO LÝ DO (phút)', rcols.length]);
  d2.put(band.map(function (g) { return { v: g[0], s: sBand, span: g[1] }; }), 22);
  d2.put(['Ngày', 'Ca', 'Tổ', 'Máy', 'Khuôn / Sản phẩm', 'Cav', 'Shot', 'Sản phẩm', 'SP lỗi', 'KH ca (sp)', 'Đạt KH', 'Kế hoạch (h)', 'Dừng có KH (h)', 'Chạy (h)', 'Dừng (h)', 'Lỗi (h)', 'Mất KN (h)',
    'Tổng dừng (h)', 'Tỉ lệ dừng', 'HS thời gian', 'HS tính năng', 'OEE'].concat(rcols).map(function (t) { return hd(t); }), 32);
  var d2Start = 3, d2End = d2Start + rows.length - 1, d2Tot = d2End + 1;
  rows.forEach(function (r, idx) {
    var a = oeeAggRows([r]), rn = d2Start + idx, alt = idx % 2 === 1, fl = alt ? 2 : 0;
    d2.put([{ v: fmtD(r.ShiftDate), s: cell(0, 'center', false, 0, fl) }, { v: r.ShiftName, s: cell(0, 'center', false, 0, fl) }, { v: r.CrewName || '', s: cell(0, 'center', false, 0, fl) }, { v: r.MachineCode, s: cell(0, 'center', false, 1, fl) }, { v: r.MoldName || '', s: cell(0, 'left', false, 0, fl) },
      { v: r.Cavity, s: cell(1, 'center', false, 0, fl) }, { v: a.shots, s: cell(1, 'right', false, 0, fl) }, { v: a.parts, s: cell(1, 'right', false, 0, fl) }, { v: a.rej, s: cell(1, 'right', false, 0, fl) }, { v: a.planQty || null, s: cell(1, 'right', false, 0, fl) },
      { v: a.planPct, f: 'IFERROR(H' + rn + '/J' + rn + ',0)', s: cell(3, 'right', false, 0, fl) },
      { v: hrs(a.plSec), s: cell(2, 'right', false, 0, fl) }, { v: hrs(a.pstop), s: cell(2, 'right', false, 0, fl) }, { v: hrs(a.run), s: cell(2, 'right', false, 0, fl) }, { v: hrs(a.idle), s: cell(2, 'right', false, 0, fl) }, { v: hrs(a.alarm), s: cell(2, 'right', false, 0, fl) }, { v: hrs(a.off), s: cell(2, 'right', false, 0, fl) },
      { v: hrs(a.stopSec), f: 'MAX(0,L' + rn + '-N' + rn + ')', s: cell(2, 'right', false, 0, fl) },
      { v: a.S, f: 'IFERROR(R' + rn + '/L' + rn + ',0)', s: pctC(a.S, true, false, alt) }, { v: a.A, f: 'IFERROR(MIN(1,N' + rn + '/L' + rn + '),0)', s: pctC(a.A, false, false, alt) }, { v: a.P, s: pctC(a.P, false, false, alt) }, { v: a.O, s: pctC(a.O, false, false, alt) }]
      .concat(rcols.map(function (n) { return { v: r._rs[n] ? Math.round(r._rs[n]) : null, s: cell(1, 'right', false, 0, fl) }; })), 19);
  });
  var sum2 = function (ci) { var col = colName(ci); return rows.length ? 'SUM(' + col + d2Start + ':' + col + d2End + ')' : null; };
  d2.put([{ v: 'TỔNG', s: cell(0, 'center', true), span: 6 },
    { v: A.shots, f: sum2(6), s: cell(1, 'right', true) }, { v: A.parts, f: sum2(7), s: cell(1, 'right', true) }, { v: A.rej, f: sum2(8), s: cell(1, 'right', true) }, { v: A.planQty || null, f: sum2(9), s: cell(1, 'right', true) },
    { v: A.planPct, f: 'IFERROR(H' + d2Tot + '/J' + d2Tot + ',0)', s: cell(3, 'right', true) },
    { v: hrs(A.plSec), f: sum2(11), s: cell(2, 'right', true) }, { v: hrs(A.pstop), f: sum2(12), s: cell(2, 'right', true) }, { v: hrs(A.run), f: sum2(13), s: cell(2, 'right', true) }, { v: hrs(A.idle), f: sum2(14), s: cell(2, 'right', true) }, { v: hrs(A.alarm), f: sum2(15), s: cell(2, 'right', true) },
    { v: hrs(A.off), f: sum2(16), s: cell(2, 'right', true) }, { v: hrs(A.stopSec), f: 'MAX(0,L' + d2Tot + '-N' + d2Tot + ')', s: cell(2, 'right', true) },
    { v: A.S, f: 'IFERROR(R' + d2Tot + '/L' + d2Tot + ',0)', s: pctC(A.S, true, true) }, { v: A.A, f: 'IFERROR(MIN(1,N' + d2Tot + '/L' + d2Tot + '),0)', s: pctC(A.A, false, true) }, { v: A.P, s: pctC(A.P, false, true) }, { v: A.O, s: pctC(A.O, false, true) }]
    .concat(rcols.map(function (n, idx) { return { v: Math.round(tot[n].min), f: sum2(22 + idx), s: cell(1, 'right', true) }; })), 22);
  // ===== Sheet 3: Danh sách dừng =====
  var d3 = xlSheet();
  d3.put(['Ngày ca', 'Ca', 'Máy', 'Khuôn', 'Bắt đầu', 'Kết thúc', 'Thời lượng (phút)', 'Loại', 'Lý do', 'Nhóm lý do', 'Có kế hoạch', 'Người nhập', 'Ghi chú'].map(function (t) { return hd(t); }), 30);
  list.sort(function (a, b) { var x = String(a.e.StartTime), y = String(b.e.StartTime); return x < y ? -1 : x > y ? 1 : 0; }).forEach(function (x, idx) {
    var e = x.e, r = x.row, fl = idx % 2 === 1 ? 2 : 0;
    d3.put([{ v: fmtD(r.ShiftDate), s: cell(0, 'center', false, 0, fl) }, { v: r.ShiftName, s: cell(0, 'center', false, 0, fl) }, { v: r.MachineCode, s: cell(0, 'center', false, 1, fl) }, { v: r.MoldName || '', s: cell(0, 'left', false, 0, fl) },
      { v: dt(e.StartTime), s: cell(0, 'center', false, 0, fl) }, { v: dt(e.EndTime), s: cell(0, 'center', false, 0, fl) }, { v: Math.round(x.min), s: cell(1, 'right', false, 0, fl) }, { v: x.type, s: cell(0, 'center', false, 0, fl) }, { v: x.name, s: cell(0, 'left', false, 0, fl) }, { v: x.grp, s: cell(0, 'left', false, 0, fl) },
      { v: x.planned ? 'x' : '', s: cell(0, 'center', false, 0, fl) }, { v: e.UpdatedBy || '', s: cell(0, 'left', false, 0, fl) }, { v: e.Note || '', s: cell(0, 'left', false, 0, fl) }], 19);
  });
  var w2 = [12, 10, 8, 8, 22, 6, 9, 10, 8, 11, 9, 11, 11, 10, 10, 9, 10, 11, 10, 11, 11, 9].concat(rcols.map(function () { return 11; }));
  download(makeXlsx('Tổng hợp', d1.rows, [12, 10, 9, 9, 9, 11, 9, 12, 10, 12, 11, 12, 10, 11, 11, 10],
    { plain: true, stylesXml: X.xml(), merges: d1.merges, rowHeights: d1.heights, noFreeze: true, landscape: true, charts: charts,
      extraSheets: [{ name: 'Chi tiết ca - máy', rows: d2.rows, widths: w2, opts: { plain: true, merges: d2.merges, rowHeights: d2.heights, freezeY: 2, landscape: true } },
        { name: 'Danh sách dừng', rows: d3.rows, widths: [12, 10, 8, 22, 17, 17, 11, 8, 26, 14, 9, 16, 30], opts: { plain: true, merges: d3.merges, rowHeights: d3.heights, freezeY: 1, landscape: true } }] }),
    o.file || 'OEE.xlsx');
}

/** Đọc sheet đầu tiên của file .xlsx → mảng mảng chuỗi/số. all = true → mọi sheet: [{ name, rows }]. */
function readXlsx(buf, all) {
  var u = new Uint8Array(buf), dv = new DataView(buf), dec = new TextDecoder();
  var eocd = -1;
  for (var i = u.length - 22; i >= Math.max(0, u.length - 65557); i--) if (dv.getUint32(i, true) === 0x06054b50) { eocd = i; break; }
  if (eocd < 0) return Promise.reject(new Error('File không phải Excel .xlsx hợp lệ.'));
  var n = dv.getUint16(eocd + 10, true), p = dv.getUint32(eocd + 16, true), ents = {};
  for (var k = 0; k < n; k++) {
    var method = dv.getUint16(p + 10, true), csz = dv.getUint32(p + 20, true), nl = dv.getUint16(p + 28, true), el = dv.getUint16(p + 30, true), cl = dv.getUint16(p + 32, true), lo = dv.getUint32(p + 42, true);
    ents[dec.decode(u.subarray(p + 46, p + 46 + nl))] = { method: method, csz: csz, lo: lo };
    p += 46 + nl + el + cl;
  }
  function get(name) {
    var e = ents[name]; if (!e) return Promise.resolve(null);
    var start = e.lo + 30 + dv.getUint16(e.lo + 26, true) + dv.getUint16(e.lo + 28, true), data = u.subarray(start, start + e.csz);
    if (e.method === 0) return Promise.resolve(dec.decode(data));
    if (e.method !== 8) return Promise.reject(new Error('Kiểu nén không hỗ trợ.'));
    if (typeof DecompressionStream === 'undefined') return Promise.reject(new Error('Trình duyệt quá cũ để đọc .xlsx – hãy dùng Chrome/Edge mới, hoặc lưu file thành CSV.'));
    return new Response(new Blob([data]).stream().pipeThrough(new DecompressionStream('deflate-raw'))).text();
  }
  var X = function (s) { return s ? new DOMParser().parseFromString(s, 'application/xml') : null; };
  var tags = function (d, name) { return d ? Array.from(d.getElementsByTagNameNS('*', name)) : []; };
  return Promise.all([get('xl/workbook.xml'), get('xl/_rels/workbook.xml.rels'), get('xl/sharedStrings.xml')]).then(function (r) {
    var wb = X(r[0]), rels = X(r[1]), sst = tags(X(r[2]), 'si').map(function (si) { return tags(si, 't').map(function (t) { return t.textContent; }).join(''); });
    var sheets = tags(wb, 'sheet'); if (!sheets.length) throw new Error('File Excel không có sheet.');
    if (!all) sheets = sheets.slice(0, 1);
    return Promise.all(sheets.map(function (sh, si) {
      var rid = sh.getAttributeNS('http://schemas.openxmlformats.org/officeDocument/2006/relationships', 'id') || sh.getAttribute('r:id');
      var rel = tags(rels, 'Relationship').filter(function (x) { return x.getAttribute('Id') === rid; })[0];
      var target = rel ? rel.getAttribute('Target') : 'worksheets/sheet' + (si + 1) + '.xml';
      target = target.charAt(0) === '/' ? target.slice(1) : 'xl/' + target.replace(/^\.\//, '');
      return get(target).then(function (s) { return { name: sh.getAttribute('name') || '', rows: rowsOf(s) }; });
    })).then(function (list) { return all ? list : list[0].rows; });
    function rowsOf(s) {
      var out = [];
      tags(X(s), 'row').forEach(function (row) {
        var ri = parseInt(row.getAttribute('r'), 10) - 1, arr = [];
        if (isNaN(ri)) ri = out.length;
        tags(row, 'c').forEach(function (c, idx) {
          var ref = c.getAttribute('r') || '', m = /^([A-Z]+)/.exec(ref), ci = idx;
          if (m) { ci = 0; for (var j = 0; j < m[1].length; j++) ci = ci * 26 + m[1].charCodeAt(j) - 64; ci--; }
          var t = c.getAttribute('t'), v = tags(c, 'v')[0], val;
          if (t === 's') val = sst[parseInt(v.textContent, 10)];
          else if (t === 'inlineStr') val = tags(c, 't').map(function (x) { return x.textContent; }).join('');
          else if (t === 'b') val = v && v.textContent === '1' ? '1' : '0';
          else val = v ? (t === 'str' || t === 'e' ? v.textContent : Number(v.textContent)) : '';
          arr[ci] = val;
        });
        out[ri] = arr;
      });
      return Array.from(out, function (r) { return r ? Array.from(r, function (x) { return x === undefined ? '' : x; }) : []; });
    }
  });
}

/** Tách văn bản CSV / dán từ Excel (tab) → mảng mảng. Tự nhận dấu phân cách tab ; , */
function parseDelimited(text) {
  text = text.replace(/^﻿/, '');
  var first = text.split(/\r?\n/)[0] || '', cnt = function (ch) { return first.split(ch).length - 1; };
  var d = cnt('\t') ? '\t' : cnt(';') > cnt(',') ? ';' : ',';
  var rows = [], row = [], f = '', q = false;
  for (var i = 0; i < text.length; i++) {
    var c = text[i];
    if (q) { if (c === '"') { if (text[i + 1] === '"') { f += '"'; i++; } else q = false; } else f += c; }
    else if (c === '"' && f === '') q = true;
    else if (c === d) { row.push(f); f = ''; }
    else if (c === '\n' || c === '\r') { if (c === '\r' && text[i + 1] === '\n') i++; row.push(f); rows.push(row); row = []; f = ''; }
    else f += c;
  }
  if (f !== '' || row.length) { row.push(f); rows.push(row); }
  return rows;
}
