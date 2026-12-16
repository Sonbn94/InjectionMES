/** Báo cáo shot khách hàng (21/11/2026): MES điền số đọc bộ đếm vào chính file Excel của khách (Samkwang / Seowon / UIL). */
function pageShotReport(page) {
  var S = null, create = canCreate('shotreport'), edit = canEdit('shotreport'), admin = state.user.level >= 3, last = null;
  var cust = h('select'), day = h('input', { type: 'date', value: dateInput(new Date()) });
  var res = h('div', { class: 'srres' }), files = h('div', { class: 'srfiles' });
  var KNAME = { daily: '1 sheet / ngày', monthly: '1 sheet / tháng', yearly: '1 sheet / năm' };
  function cur() { return S && S.custs.filter(function (c) { return c.id === cust.value; })[0]; }
  function kb(n) { return n >= 1048576 ? num(n / 1048576, 1) + ' MB' : num(n / 1024, 0) + ' KB'; }
  function getFile(f) {
    toast('Đang tải ' + f.name + '…');
    fetch('/api/shotreport/file?' + qs({ cust: cust.value, date: f.date.slice(0, 10), uploaded: f.uploaded ? 1 : '' }), { credentials: 'same-origin' }).then(function (r) {
      if (r.ok) return r.blob().then(function (b) { download(b, f.name.replace(/^\d{4}-\d{2}-\d{2}__/, '')); });
      return r.json().then(function (j) { throw new Error(j.error || 'Lỗi ' + r.status); });
    }).catch(fail);
  }
  function load() {
    return api('GET', '/api/shotreport/list').then(function (r) {
      S = r; var v = cust.value;
      clear(cust); r.custs.forEach(function (c) { cust.appendChild(h('option', { value: c.id, text: c.name })); });
      if (v) cust.value = v;
      drawFiles();
    }, fail);
  }
  function drawFiles() {
    var c = cur(); clear(files); if (!c) return;
    files.appendChild(h('h3', { style: 'margin:10px 0 4px', text: c.name + ' – ' + KNAME[c.kind] }));
    files.appendChild(grid(c.files, [
      { key: 'date', label: 'Ngày', fmt: fmtD },
      { key: 'uploaded', label: 'Loại', fmt: function (v) { return v ? 'File khách (gốc)' : 'MES tạo'; }, cls: function (v) { return v ? 'warn' : ''; } },
      { key: 'name', label: 'Tên file', wrap: true, fmt: function (v) { return v.replace(/^\d{4}-\d{2}-\d{2}__/, ''); } },
      { key: 'size', label: 'Cỡ', num: true, fmt: kb },
      { key: 'at', label: 'Lúc', fmt: fmtDT },
      { key: 'x', label: '', sort: false, fmt: function (v, f) { return btn('Tải về', function (e) { e.stopPropagation(); getFile(f); }); } }],
      { onRow: getFile, sortId: 'shotreport-files', empty: 'Chưa có file.' }));
  }
  function drawResult(r) {
    clear(res); if (!r) return;
    res.appendChild(h('div', { class: 'bar' }, [
      h('b', { text: r.file }), h('span', { class: 'hint', text: 'Sheet ' + r.sheet + ' · ' + r.rows + ' khuôn · ' + r.inMes + ' có trong MES · ' + r.updated + ' có số mới' }),
      btn('Tải về', function () { getFile({ date: r.date, uploaded: false, name: r.file }); }, 'primary')]));
    if (!r.warnings.length) return;
    res.appendChild(grid(r.warnings, [
      { key: 'asset', label: 'Asset No' }, { key: 'item', label: 'Item', wrap: true }, { key: 'mold', label: 'Khuôn MES' },
      { key: 'msg', label: 'Lưu ý', wrap: true, cls: function (v, w) { return w.needOffset ? 'warn' : ''; } },
      { key: 'moldId', label: '', sort: false, fmt: function (v, w) { return v && edit ? btn('Phần cộng trước', function (e) { e.stopPropagation(); offset(w); }) : ''; } }],
      { sortId: 'shotreport-warn', limit: 500 }));
  }
  function offset(w) {
    dialog('Phần cộng trước bộ đếm – ' + (w.mold || w.asset), [{ name: 'offset', label: 'Shot cộng trước (Shot hiện tại = số này + số trên bộ đếm)', type: 'count' }], function (v) {
      return api('POST', '/api/shotreport/offset', { mold: w.moldId, offset: numVal(v.offset, 'count') }).then(function () { toast('Đã lưu – bấm Tạo báo cáo lại.'); });
    });
  }
  function make() {
    if (!day.value) return toast('Chọn ngày.', true);
    var b = this; b.disabled = true; toast('Đang tạo báo cáo ' + cust.options[cust.selectedIndex].text + '…');
    api('POST', '/api/shotreport/make', { cust: cust.value, date: day.value }).then(function (r) { last = r; drawResult(r); toast('Đã tạo ' + r.file + '.'); return load(); }, fail)
      .then(function () { b.disabled = false; });
  }
  function upload() {
    var inp = h('input', { type: 'file', accept: '.xlsx', style: 'display:none', onchange: function () {
      var f = inp.files[0]; inp.remove(); if (!f) return;
      if (!/\.xlsx$/i.test(f.name)) return toast('Chỉ nhận file .xlsx.', true);
      toast('Đang nạp ' + f.name + ' (' + kb(f.size) + ')…');
      fetch('/api/shotreport-admin/base?' + qs({ cust: cust.value, name: f.name, date: day.value }), { method: 'POST', credentials: 'same-origin',
        headers: { 'X-MES': '1', 'Content-Type': 'application/octet-stream' }, body: f }).then(function (r) {
        return r.json().then(function (j) { if (!r.ok) throw new Error(j.error || 'Lỗi ' + r.status); return j; });
      }).then(function (j) { toast('Đã nạp file khách (ngày ' + fmtD(j.date) + ').'); load(); }, fail);
    } });
    document.body.appendChild(inp); inp.click();
  }
  function settings() {
    dialog('Cài đặt báo cáo shot khách hàng', [
      { name: 'cutoff', label: 'Giờ chốt số mỗi ngày', type: 'time', value: S.cutoff },
      { name: 'auto', label: 'Tự tạo file mỗi ngày sau giờ chốt', type: 'bool', check: true, value: S.auto },
      { name: 'skipSunday', label: 'Nghỉ chủ nhật (số sáng CN tính vào thứ 2)', type: 'bool', check: true, value: S.skipSunday !== false }], function (v) {
      return api('POST', '/api/shotreport-admin/settings', { cutoff: v.cutoff, auto: v.auto, skipSunday: v.skipSunday }).then(function (r) { S = r; toast('Đã lưu cài đặt.'); drawFiles(); });
    });
  }
  cust.addEventListener('change', function () { drawResult(last && last.cust === cust.value ? last : null); drawFiles(); });
  page.appendChild(h('div', { class: 'bar' }, [].concat(field('Khách hàng', cust), field('Ngày', day),
    create ? [btn('Tạo báo cáo', make, 'primary')] : [], admin ? [btn('Nạp file khách', upload), btn('Cài đặt', settings)] : [])));
  page.appendChild(res); page.appendChild(files);
  load();
}

// ============================================================ Check sheet điện tử (23/11/2026 – specs\002-electronic-checksheet)
/* Trang "Check sheet": điền theo cột (ngày / ca / khung giờ), ảnh theo hạng mục (tải riêng, máy chủ đóng dấu ngày giờ), bảng tháng, xác nhận.
   Trang "Mẫu check sheet" (Quản trị): dựng / sửa mẫu, mỗi lần lưu = 1 phiên bản mới (phiếu cũ giữ nguyên). */
function csIsNg(it, v) {
  if (!v) return false;
  if (it.type === 'sym') { var s = (it.symbols || []).filter(function (x) { return x.code === v.symbol; })[0]; return !!(s && s.abnormal); }
  if (it.type === 'num') {
    if (v.num === '' || v.num === null || v.num === undefined) return false;
    var n = Number(String(v.num).replace(',', '.')); if (isNaN(n)) return false;
    return (it.min !== null && it.min !== undefined && n < it.min) || (it.max !== null && it.max !== undefined && n > it.max);
  }
  return false;
}
function csHas(it, v) {
  if (!v) return false;
  if (it.type === 'sym') return !!v.symbol;
  if (it.type === 'num') return v.num !== '' && v.num !== null && v.num !== undefined && !isNaN(Number(String(v.num).replace(',', '.')));
  return !!(v.text && v.text.trim());
}
function csNeedPhoto(it, v) { return it.photo === 'always' || (it.photo === 'abnormal' && csIsNg(it, v)); }
function csViewPhotos(ids, i) {
  var ov = h('div', { class: 'overlay', onclick: function () { ov.remove(); } }, h('div', { class: 'photoview' }, [
    h('img', { src: '/api/checksheet/photo/' + ids[i], alt: 'Ảnh check sheet' }),
    ids.length > 1 ? h('div', { class: 'hint', text: (i + 1) + ' / ' + ids.length }) : null]));
  document.body.appendChild(ov);
}
function csFmtNum(n) { return n === null || n === undefined ? '' : String(Math.round(n * 1000) / 1000).replace('.', ','); }

// ------------------------------------------------------------ Check sheet: xuất Excel / in A4 / báo cáo (23/11/2026 – specs\003-checksheet-reports)
/** Mô hình bảng tháng dùng chung cho Excel và trang in: { title, doc, target, ym, days:[{d, span}], slots, rows:[{group}|{text,std,cells:[{t,c}]}], conf:[], filler:[], legend }. */
function csMonthModel(m) {
  var ym = m.ym, y = Number(ym.slice(0, 4)), mo = Number(ym.slice(5, 7)), nd = new Date(y, mo, 0).getDate(), days = {};
  m.days.forEach(function (x) { days[x.date] = x; });
  var todayS = String(m.today).slice(0, 10), model = { title: m.template.name, doc: m.template.docCode || '', target: m.target.label, ym: mo + '/' + y, nd: nd, slots: m.slots, rows: [], conf: [], filler: [] }, group = null;
  var legend = {}; m.items.forEach(function (it) { (it.symbols || []).forEach(function (s) { legend[s.code] = s.label; }); });
  model.legend = Object.keys(legend).map(function (k) { return k + ': ' + legend[k]; }).join('   ·   ') + '   ·   bù = điền trễ   ·   – = không áp dụng';
  m.items.forEach(function (it) {
    if (it.group && it.group !== group) { group = it.group; model.rows.push({ group: group }); }
    var cells = [];
    for (var d = 1; d <= nd; d++) {
      var ds = ym + '-' + (d < 10 ? '0' : '') + d, day = days[ds];
      m.slots.forEach(function (s) {
        var sl = day && day.slots[s.key], r = day && day.results[s.key + '|' + it.key], c = { t: '', c: 'blank' };
        if (sl && sl.na) c = { t: '–', c: 'na' };
        else if (r) c = { t: it.type === 'sym' ? (r.symbol || '') : it.type === 'num' ? csFmtNum(r.num) : String(r.text || '').slice(0, 14), c: (r.status === 'NG' ? 'ng' : (sl && sl.late ? 'bu' : 'ok')) };
        else if (ds < todayS && day) c = { t: '·', c: 'miss' };
        cells.push(c);
      });
    }
    model.rows.push({ text: it.text, std: [it.std, it.unit && !it.std ? it.unit : ''].filter(Boolean).join(' '), cells: cells, removed: it.removed });
  });
  for (var d2 = 1; d2 <= nd; d2++) {
    var ds2 = ym + '-' + (d2 < 10 ? '0' : '') + d2, day2 = days[ds2];
    m.slots.forEach(function (s) {
      var sl = day2 && day2.slots[s.key];
      model.conf.push({ t: sl && sl.confirmedBy ? '✔ ' + String(sl.confirmedBy).slice(0, 10) : '', c: sl && sl.confirmedBy ? 'ok' : 'blank' });
      model.filler.push({ t: sl && sl.by ? String(sl.by).slice(0, 10) : '', c: 'blank' });
    });
  }
  return model;
}
var CS_XLS_STYLES = (function () {
  var fonts = ['<font><sz val="10"/><name val="Arial"/></font>', '<font><b/><sz val="10"/><name val="Arial"/></font>', '<font><b/><sz val="14"/><name val="Arial"/></font>', '<font><b/><sz val="9"/><color rgb="FFB91C1C"/><name val="Arial"/></font>', '<font><sz val="9"/><name val="Arial"/></font>', '<font><sz val="9"/><color rgb="FF6B7280"/><name val="Arial"/></font>'];
  var fills = ['<fill><patternFill patternType="none"/></fill>', '<fill><patternFill patternType="gray125"/></fill>'].concat(['DDEBF7', 'FEE2E2', 'ECFDF5', 'FEF3C7', 'F3F4F6', 'FFF7ED'].map(function (c) { return '<fill><patternFill patternType="solid"><fgColor rgb="FF' + c + '"/></patternFill></fill>'; }));
  var border = '<border><left style="thin"><color rgb="FF9CA3AF"/></left><right style="thin"><color rgb="FF9CA3AF"/></right><top style="thin"><color rgb="FF9CA3AF"/></top><bottom style="thin"><color rgb="FF9CA3AF"/></bottom><diagonal/></border>';
  function xf(font, fill, bd, h, wrap) { return '<xf numFmtId="0" fontId="' + font + '" fillId="' + fill + '" borderId="' + bd + '" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="' + h + '" vertical="center"' + (wrap ? ' wrapText="1"' : '') + '/></xf>'; }
  var xfs = [xf(0, 0, 0, 'left'), xf(1, 2, 0, 'left'),                      // 0 mặc định, 1 tiêu đề cột kiểu cũ
    xf(2, 0, 0, 'left'), xf(1, 0, 0, 'left'),                               // 2 tên mẫu, 3 nhãn đậm
    xf(1, 2, 1, 'center', true), xf(5, 2, 1, 'center', true),               // 4 ngày, 5 cột (ca / giờ)
    xf(4, 0, 1, 'left', true), xf(4, 4, 1, 'center'), xf(3, 3, 1, 'center'), // 6 hạng mục, 7 OK, 8 NG
    xf(4, 5, 1, 'center'), xf(5, 6, 1, 'center'), xf(3, 7, 1, 'center'),    // 9 bù, 10 không áp dụng, 11 chưa điền
    xf(1, 6, 1, 'left'), xf(4, 0, 1, 'center'), xf(5, 0, 0, 'left')];       // 12 nhóm, 13 ô trống, 14 chú giải
  return '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="' + fonts.length + '">' + fonts.join('') + '</fonts><fills count="' + fills.length + '">' + fills.join('') +
    '</fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border>' + border + '</borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="' + xfs.length + '">' + xfs.join('') + '</cellXfs></styleSheet>';
})();
var CS_XLS_CLS = { ok: 7, ng: 8, bu: 9, na: 10, miss: 11, blank: 13 };

function csAscii(t) { return String(t).normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').replace(/[^\w]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 40); }
function csMonthXlsx(m) {
  var M = csMonthModel(m), ns = M.slots.length, cols = 2 + M.nd * ns, rows = [], merges = [], blank = function (n) { var a = []; for (var i = 0; i < n; i++) a.push(null); return a; };
  rows.push([{ v: M.title, s: 2 }].concat(blank(cols - 1)));
  rows.push([{ v: 'Mã tài liệu: ' + (M.doc || '–') + '     Đối tượng: ' + M.target + '     Tháng: ' + M.ym, s: 3 }].concat(blank(cols - 1)));
  rows.push(blank(cols));
  var h1 = [{ v: 'Hạng mục', s: 4 }, { v: 'Tiêu chuẩn', s: 4 }], h2 = [{ v: '', s: 4 }, { v: '', s: 4 }];
  for (var d = 1; d <= M.nd; d++) for (var k = 0; k < ns; k++) { h1.push({ v: k === 0 ? d : '', s: 4 }); h2.push({ v: M.slots[k].label, s: 5 }); }
  rows.push(h1); rows.push(h2);
  merges.push('A4:A5', 'B4:B5');
  if (ns > 1) for (var d2 = 0; d2 < M.nd; d2++) merges.push(colName(2 + d2 * ns) + '4:' + colName(2 + d2 * ns + ns - 1) + '4');
  M.rows.forEach(function (r) {
    if (r.group) { rows.push([{ v: r.group, s: 12 }].concat(blank(cols - 1).map(function () { return { v: '', s: 12 }; }))); return; }
    rows.push([{ v: r.text, s: 6 }, { v: r.std, s: 6 }].concat(r.cells.map(function (c) { return { v: c.t, s: CS_XLS_CLS[c.c] || 13 }; })));
  });
  rows.push([{ v: 'Người điền', s: 6 }, { v: '', s: 6 }].concat(M.filler.map(function (c) { return { v: c.t, s: 13 }; })));
  rows.push([{ v: 'Xác nhận', s: 6 }, { v: '', s: 6 }].concat(M.conf.map(function (c) { return { v: c.t, s: c.c === 'ok' ? 7 : 13 }; })));
  rows.push(blank(cols)); rows.push([{ v: M.legend, s: 14 }].concat(blank(cols - 1)));
  var widths = [44, 16]; for (var i = 0; i < M.nd * ns; i++) widths.push(ns > 4 ? 6 : 8);
  var heights = { 3: 22, 4: 30 };
  return makeXlsx('Bảng tháng ' + M.ym.replace('/', '-'), rows, widths, { plain: true, stylesXml: CS_XLS_STYLES, merges: merges, freeze: { x: 2, y: 5 }, landscape: true, rowHeights: heights });
}

function csPrintMonth(m) {
  var M = csMonthModel(m), ns = M.slots.length, old = document.getElementById('csprint'); if (old) old.remove();
  var box = h('div', { id: 'csprint' }), t = h('table', { class: 'csptab' }), th1 = h('tr'), th2 = h('tr');
  th1.appendChild(h('th', { rowspan: 2, class: 'cspl', text: 'Hạng mục' }));
  for (var d = 1; d <= M.nd; d++) th1.appendChild(h('th', { colspan: ns, text: d }));
  for (var d2 = 1; d2 <= M.nd; d2++) M.slots.forEach(function (s) { th2.appendChild(h('th', { class: 'csps', text: s.label.slice(0, 5) })); });
  t.appendChild(h('thead', null, [th1, th2]));
  var tb = h('tbody');
  M.rows.forEach(function (r) {
    if (r.group) { tb.appendChild(h('tr', { class: 'cspg' }, h('td', { colspan: 1 + M.nd * ns, text: r.group }))); return; }
    var tr = h('tr'); tr.appendChild(h('td', { class: 'cspl', text: r.text + (r.std ? ' (' + r.std + ')' : '') }));
    r.cells.forEach(function (c) { tr.appendChild(h('td', { class: 'cspc ' + c.c, text: c.t })); }); tb.appendChild(tr);
  });
  [['Người điền', M.filler], ['Xác nhận', M.conf]].forEach(function (x) {
    var tr = h('tr'); tr.appendChild(h('td', { class: 'cspl', text: x[0] })); x[1].forEach(function (c) { tr.appendChild(h('td', { class: 'cspc small', text: c.t })); }); tb.appendChild(tr);
  });
  t.appendChild(tb);
  box.appendChild(h('div', { class: 'csphead' }, [h('b', { text: M.title }), h('span', { text: 'Mã tài liệu: ' + (M.doc || '–') + '   ·   Đối tượng: ' + M.target + '   ·   Tháng ' + M.ym })]));
  box.appendChild(t); box.appendChild(h('div', { class: 'cspleg', text: M.legend }));
  box.appendChild(h('div', { class: 'cspsign' }, [h('span', { text: 'Người lập' }), h('span', { text: 'Kiểm tra' }), h('span', { text: 'Phê duyệt' })]));
  document.body.appendChild(box); document.body.classList.add('csprinting');
  var done = function () { document.body.classList.remove('csprinting'); box.remove(); window.removeEventListener('afterprint', done); };
  window.addEventListener('afterprint', done); setTimeout(function () { window.print(); }, 150);
}

/** Biểu đồ xu hướng số đo: điểm theo thời gian, vùng giữa giới hạn dưới – trên, điểm NG màu đỏ. */
function csTrendChart(box, r) {
  clear(box); var P = r.points || [];
  if (!P.length) { box.appendChild(h('div', { class: 'empty', text: 'Không có số đo trong khoảng đã chọn.' })); return; }
  var cv = h('canvas', { style: 'width:100%;height:300px;display:block' }), tip = h('div', { class: 'cstip', style: 'display:none' }); box.appendChild(cv); box.appendChild(tip);
  var ts = P.map(function (p) { return new Date(p.t).getTime(); }), vs = P.map(function (p) { return p.v; });
  var lo = Math.min.apply(null, vs), hi = Math.max.apply(null, vs);
  if (r.min !== null && r.min !== undefined) lo = Math.min(lo, r.min); if (r.max !== null && r.max !== undefined) hi = Math.max(hi, r.max);
  if (hi - lo < 1e-9) { lo -= 1; hi += 1; } var pad = (hi - lo) * 0.1; lo -= pad; hi += pad;
  var t0 = Math.min.apply(null, ts), t1 = Math.max.apply(null, ts); if (t1 - t0 < 3600000) { t0 -= 1800000; t1 += 1800000; }
  var ML = 54, MR = 14, MT = 12, MB = 26, pos = [];
  function draw() {
    var W = box.clientWidth, H = 300, dpr = window.devicePixelRatio || 1; cv.width = W * dpr; cv.height = H * dpr;
    var g = cv.getContext('2d'); g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, W, H); g.font = '12px "Segoe UI", Arial, sans-serif';
    var px = function (t) { return ML + (t - t0) / (t1 - t0) * (W - ML - MR); }, py = function (v) { return H - MB - (v - lo) / (hi - lo) * (H - MT - MB); };
    if (r.min !== null && r.min !== undefined && r.max !== null && r.max !== undefined) { g.fillStyle = 'rgba(22,163,74,.10)'; g.fillRect(ML, py(r.max), W - ML - MR, py(r.min) - py(r.max)); }
    g.strokeStyle = cssv('--head'); g.fillStyle = cssv('--dim'); g.textAlign = 'right'; g.textBaseline = 'middle'; g.lineWidth = 1;
    for (var k = 0; k <= 4; k++) { var v = lo + (hi - lo) * k / 4, y = Math.round(py(v)) + 0.5; g.beginPath(); g.moveTo(ML, y); g.lineTo(W - MR, y); g.stroke(); g.fillText(csFmtNum(Math.round(v * 10) / 10), ML - 6, y); }
    g.textAlign = 'center'; g.textBaseline = 'top';
    for (var j = 0; j <= 5; j++) { var tt = t0 + (t1 - t0) * j / 5, dd = new Date(tt); g.fillText(dd.getDate() + '/' + (dd.getMonth() + 1), px(tt), H - MB + 6); }
    [['min', r.min], ['max', r.max]].forEach(function (l) { if (l[1] === null || l[1] === undefined) return; g.strokeStyle = cssv('--alarm'); g.setLineDash([6, 4]); g.beginPath(); g.moveTo(ML, py(l[1])); g.lineTo(W - MR, py(l[1])); g.stroke(); g.setLineDash([]); g.fillStyle = cssv('--alarm'); g.textAlign = 'left'; g.textBaseline = 'bottom'; g.fillText((l[0] === 'min' ? 'Dưới ' : 'Trên ') + csFmtNum(l[1]), ML + 4, py(l[1]) - 2); });
    g.strokeStyle = cssv('--accent'); g.lineWidth = 1.4; g.beginPath(); pos = [];
    P.forEach(function (p, i) { var x = px(ts[i]), y = py(vs[i]); pos.push([x, y]); if (i === 0) g.moveTo(x, y); else g.lineTo(x, y); }); g.stroke();
    P.forEach(function (p, i) { g.fillStyle = p.st === 'NG' ? cssv('--alarm') : cssv('--accent'); g.beginPath(); g.arc(pos[i][0], pos[i][1], p.st === 'NG' ? 4.5 : 3, 0, 7); g.fill(); });
  }
  cv.addEventListener('mousemove', function (e) {
    var rc = cv.getBoundingClientRect(), x = e.clientX - rc.left, y = e.clientY - rc.top, best = -1, bd = 14;
    pos.forEach(function (p, i) { var d = Math.hypot(p[0] - x, p[1] - y); if (d < bd) { bd = d; best = i; } });
    if (best < 0) { tip.style.display = 'none'; return; }
    var p = P[best]; tip.textContent = fmtDT(p.t).slice(0, 16) + (p.slot ? ' (' + p.slot + ')' : '') + ' · ' + csFmtNum(p.v) + ' ' + (r.unit || '') + ' · ' + (p.by || '') + (p.st === 'NG' ? ' · NG' : '');
    tip.style.display = ''; tip.style.left = Math.min(x + 10, rc.width - 220) + 'px'; tip.style.top = (y + 14) + 'px';
  });
  cv.addEventListener('mouseleave', function () { tip.style.display = 'none'; });
  draw(); var ro = function () { if (box.isConnected) draw(); else window.removeEventListener('resize', ro); }; window.addEventListener('resize', ro);   // biểu đồ đã bị gỡ thì tự bỏ listener (không rò)
}

/** Xuất báo cáo check sheet đang xem ra Excel (mỗi bảng 1 khối, tiêu đề cột có màu). */
function csReportXlsx(cur) {
  var rows = [], H = function (a) { return a.map(function (x) { return { v: x, s: 4 }; }); }, C = function (a) { return a.map(function (x) { return { v: x === undefined ? null : x, s: 6 }; }); };
  function block(title, head, data) { rows.push([{ v: title, s: 3 }]); rows.push(H(head)); data.forEach(function (d) { rows.push(C(d)); }); rows.push([]); }
  var name = cur.type, r = cur.r;
  if (name === 'comp') {
    block('Điền đúng giờ theo mẫu và đối tượng (' + r.from + ' → ' + r.to + ')', ['Mẫu', 'Đối tượng', 'Cần điền', 'Đúng hạn', 'Điền bù', 'Bỏ trống', 'Chưa đến hạn bù', 'Không áp dụng', 'Đúng hạn %'],
      r.rows.map(function (x) { return [x.template, x.target, x.expected, x.onTime, x.late, x.missing, x.pending, x.na, x.rate]; }));
    block('Theo cột (ca / giờ)', ['Mẫu', 'Cột', 'Cần điền', 'Đúng hạn', 'Điền bù', 'Bỏ trống'], r.slots.map(function (x) { return [x.template, x.slot, x.expected, x.onTime, x.late, x.missing]; }));
    block('Theo người điền', ['Người điền', 'Đã điền', 'Đúng hạn', 'Điền bù'], r.users.map(function (x) { return [x.user, x.filled, x.onTime, x.late]; }));
  } else if (name === 'par') {
    block('Hạng mục hay NG nhất (' + r.from + ' → ' + r.to + ')', ['Mẫu', 'Hạng mục', 'Số lần NG', 'Tổng số lần kiểm', 'Tỉ lệ NG %', 'Lũy kế %'], r.items.map(function (x) { return [x.template, x.name, x.ng, x.total, x.rate, x.cum]; }));
    block('Đối tượng hay NG nhất', ['Mẫu', 'Đối tượng', 'Số lần NG', 'Tổng số lần kiểm', 'Tỉ lệ NG %', 'Lũy kế %'], r.targets.map(function (x) { return [x.template, x.name, x.ng, x.total, x.rate, x.cum]; }));
  } else {
    block(r.text + ' – ' + r.target + (r.unit ? ' (' + r.unit + ')' : '') + ' – giới hạn ' + (r.min === null ? '' : r.min) + ' … ' + (r.max === null ? '' : r.max), ['Thời điểm', 'Cột', 'Giá trị', 'Kết quả', 'Người điền'],
      r.points.map(function (p) { return [fmtDT(p.t).slice(0, 16), p.slot, p.v, p.st, p.by]; }));
  }
  var wid = [34, 26, 14, 14, 14, 14, 16, 16, 12];
  download(makeXlsx('Báo cáo', rows, wid, { plain: true, stylesXml: CS_XLS_STYLES }), 'CheckSheet_BaoCao_' + { comp: 'DungGio', par: 'Pareto', trend: 'XuHuong' }[name] + '_' + r.from + '_' + r.to + '.xlsx');
}

/** Tab Báo cáo: điền đúng giờ / Pareto NG / xu hướng số đo. S = trạng thái của pageCheckSheet. */
function csReport(box, S) {
  var type = 'comp', cur = null, now = new Date(), from = ym1(now), to = localInput(now).slice(0, 10), out = h('div', { class: 'csrep' });
  function ym1(d) { return d.getFullYear() + '-' + ('0' + (d.getMonth() + 1)).slice(-2) + '-01'; }
  var tsel = sel([{ id: 'comp', name: 'Điền đúng giờ' }, { id: 'par', name: 'Pareto hạng mục NG' }, { id: 'trend', name: 'Xu hướng số đo' }], type);
  var tpl = sel([{ id: '', name: 'Tất cả mẫu' }].concat(S.tpls.map(function (t) { return { id: t.id, name: t.name }; })), '');
  var fi = h('input', { type: 'date', value: from }), ti = h('input', { type: 'date', value: to });
  var item = h('select', { class: 'csitemsel' });
  var bar = h('div', { class: 'bar csbar' }, [tsel, tpl, item, h('label', { text: 'Từ' }), fi, h('label', { text: 'đến' }), ti, btn('Xuất Excel', function () { if (cur) csReportXlsx(cur); }), dateChips(fi, ti)]);
  box.appendChild(bar); box.appendChild(out);
  function curTpl() { return S.tpl; }
  function fillItems() {
    clear(item); var t = tpl.value ? S.tpls.filter(function (x) { return String(x.id) === tpl.value; })[0] : S.tpl; (t && t.numItems || []).forEach(function (n) { item.appendChild(h('option', { value: n.key, text: n.text + (n.unit ? ' (' + n.unit + ')' : '') })); });
  }
  function syncUi() {
    var tr = tsel.value === 'trend'; item.style.display = tr ? '' : 'none';
    if (tr) { tpl.value = tpl.value || String(S.tpl.id); fillItems(); }
  }
  function load() {
    var q = { from: fi.value, to: ti.value };
    if (tsel.value === 'comp') {
      if (tpl.value) q.template = tpl.value;
      S.ctx.api('GET', '/api/checksheet/stats/compliance?' + qs(q), undefined, 'rep').then(function (r) {
        cur = { type: 'comp', r: r };
        clear(out);
        out.appendChild(h('h4', { text: 'Theo mẫu và đối tượng' }));
        out.appendChild(grid(r.rows, [
          { key: 'template', label: 'Mẫu' }, { key: 'target', label: 'Đối tượng' }, { key: 'expected', label: 'Cần điền', num: true }, { key: 'onTime', label: 'Đúng hạn', num: true },
          { key: 'late', label: 'Điền bù', num: true, cls: function (v) { return v ? 'warn' : ''; } }, { key: 'missing', label: 'Bỏ trống', num: true, cls: function (v) { return v ? 'bad' : ''; } },
          { key: 'pending', label: 'Chưa đến hạn bù', num: true }, { key: 'na', label: 'Không áp dụng', num: true },
          { key: 'rate', label: 'Đúng hạn %', num: true, fmt: function (v) { return v === null ? '–' : num(v, 1) + '%'; }, cls: function (v) { return v === null ? '' : v >= 95 ? 'good' : v >= 80 ? 'warn' : 'bad'; } }], { noSort: true }));
        out.appendChild(h('h4', { text: 'Theo cột (ca / khung giờ)' }));
        out.appendChild(grid(r.slots, [{ key: 'template', label: 'Mẫu' }, { key: 'slot', label: 'Cột' }, { key: 'expected', label: 'Cần điền', num: true }, { key: 'onTime', label: 'Đúng hạn', num: true },
          { key: 'late', label: 'Điền bù', num: true }, { key: 'missing', label: 'Bỏ trống', num: true, cls: function (v) { return v ? 'bad' : ''; } }], { noSort: true }));
        out.appendChild(h('h4', { text: 'Theo người điền' }));
        out.appendChild(grid(r.users, [{ key: 'user', label: 'Người điền' }, { key: 'filled', label: 'Đã điền', num: true }, { key: 'onTime', label: 'Đúng hạn', num: true }, { key: 'late', label: 'Điền bù', num: true, cls: function (v) { return v ? 'warn' : ''; } }], { noSort: true }));
      }, fail);
    } else if (tsel.value === 'par') {
      if (tpl.value) q.template = tpl.value;
      S.ctx.api('GET', '/api/checksheet/stats/pareto?' + qs(q), undefined, 'rep').then(function (r) {
        cur = { type: 'par', r: r };
        clear(out);
        function bars(title, list, label) {
          out.appendChild(h('h4', { text: title })); if (!list.length) { out.appendChild(h('div', { class: 'empty', text: 'Không có mục NG trong khoảng đã chọn.' })); return; }
          var mx = list[0].ng, box2 = h('div', { class: 'cspar' });
          list.forEach(function (x) { box2.appendChild(h('div', { class: 'csparrow' }, [h('span', { class: 'csparname', text: (tpl.value ? '' : x.template + ' · ') + x.name }),
            h('span', { class: 'cspartrack' }, h('span', { class: 'csparbar', style: 'width:' + Math.max(2, Math.round(100 * x.ng / mx)) + '%' })),
            h('span', { class: 'csparnum', text: x.ng + ' / ' + x.total + ' (' + num(x.rate, 1) + '%) · lũy kế ' + num(x.cum, 0) + '%' })])); });
          out.appendChild(box2);
        }
        bars('Hạng mục hay NG nhất', r.items); bars('Đối tượng hay NG nhất', r.targets);
      }, fail);
    } else {
      if (!tpl.value) { clear(out); return; }
      var t = S.tpls.filter(function (x) { return String(x.id) === tpl.value; })[0];
      if (!item.value) { clear(out).appendChild(h('div', { class: 'empty', text: 'Mẫu này không có hạng mục số đo.' })); return; }
      var tgt = S.tpl && String(S.tpl.id) === tpl.value && S.target ? S.target : (t && t.targets && t.targets[0] ? (t.targets[0].id !== undefined ? t.targets[0].id : t.targets[0]) : '');
      S.ctx.api('GET', '/api/checksheet/stats/trend?' + qs({ from: fi.value, to: ti.value, template: tpl.value, target: tgt, item: item.value }), undefined, 'rep').then(function (r) {
        cur = { type: 'trend', r: r };
        clear(out); out.appendChild(h('h4', { text: r.text + ' – ' + r.target + (r.unit ? ' (' + r.unit + ')' : '') })); var cb = h('div', { class: 'cstrend' }); out.appendChild(cb); csTrendChart(cb, r);
      }, fail);
    }
  }
  [tsel, tpl, item, fi, ti].forEach(function (e) { e.addEventListener('change', function () { if (e === tsel || e === tpl) syncUi(); load(); }); });
  syncUi(); load();
}

// ------------------------------------------------------------ Check sheet: việc cần xử lý, thư viện ảnh NG, nháp ngoại tuyến, cờ máy (24/11/2026 – specs\004-checksheet-actions)
var CS_ACT = { New: ['Mới', 'var(--alarm)'], Doing: ['Đang xử lý', 'var(--idle)'], Review: ['Chờ duyệt', 'var(--warn-2)'], Done: ['Đã xử lý', 'var(--run)'], Cancel: ['Hủy', 'var(--off)'] };

/** Chụp ảnh bằng camera của app rồi trả data URL (dùng trong hộp thoại xử lý việc). */
function csPickPhoto(thumb, state) {
  return btn('📷 Chụp ảnh', function () {
    camera({ mode: 'photo', title: 'Ảnh sau xử lý', noGuide: true }).then(function (d) { state.photo = d; thumb.src = d; thumb.style.display = ''; }, function (e) { if (e) fail(e); });
  });
}

function csActUrl(a) { return (a.GroupCode ? '/api/checksheet/equip/action/' : '/api/checksheet/actions/') + a.Id; }
/** Tab "Việc cần xử lý": danh sách việc tự tạo từ mục NG; nhận việc → đã xử lý (ghi cách xử lý + ảnh sau). */
function csActionsView(box, S, init) {
  var st = sel([{ id: 'open', name: 'Đang mở' }, { id: 'review', name: 'Chờ duyệt' }, { id: 'mine', name: 'Của tôi' }, { id: 'done', name: 'Đã đóng' }], init && init.status || 'open');
  var grp = sel([{ id: '', name: 'Tất cả nhóm' }, { id: 'EQUIP', name: 'Thiết bị' }], init && init.group || '');
  var out = h('div', { class: 'csacts' }), machine = init && init.machine || '';
  box.appendChild(h('div', { class: 'bar csbar' }, [st, grp, btn('Tải lại', function () { load(); })])); box.appendChild(out);
  st.addEventListener('change', function () { load(); });
  grp.addEventListener('change', function () { load(); });
  function load() {
    var q = { status: st.value === 'mine' ? 'open' : st.value };
    if (st.value === 'mine') q.mine = 1;
    if (machine) q.machine = machine;
    if (grp.value) q.group = grp.value;
    api('GET', '/api/checksheet/actions?' + qs(q)).then(render, fail);
  }
  function post(a, body, msg) { return api('POST', csActUrl(a), body).then(function () { toast(msg); load(); refreshCsBadge(); }, fail); }
  function dueText(a) {
    if (!a.DueAt || a.Status === 'Done' || a.Status === 'Cancel') return null;
    var ms = new Date(a.DueAt).getTime() - Date.now();
    if (a.overdue || ms < 0) return { txt: 'Quá hạn', bad: true };
    return { txt: 'còn ' + Math.max(1, Math.ceil(ms / 3600000)) + ' giờ', bad: false };
  }
  function render(r) {
    clear(out);
    if (!r.actions.length) { out.appendChild(h('div', { class: 'empty', text: st.value === 'done' ? 'Chưa có việc nào đã đóng.' : st.value === 'review' ? 'Không có việc chờ duyệt.' : 'Không có việc cần xử lý.' })); return; }
    r.actions.forEach(function (a) {
      var s = CS_ACT[a.Status] || [a.Status, 'var(--off)'], open = a.Status === 'New' || a.Status === 'Doing';
      var issLbl = a.IssueType === '5S_TECH' ? 'Lỗi 5S / Kỹ thuật' : (a.IssueType === 'EQUIPMENT' ? 'Lỗi thiết bị' : '');
      var due = dueText(a);
      var meta = [issLbl, a.Tpl, 'phát hiện ' + fmtDT(a.CreatedAt).slice(0, 16) + (a.CreatedBy ? ' bởi ' + a.CreatedBy : ''), a.AssignedTo ? 'giao ' + a.AssignedTo : ''].filter(Boolean).join(' · ');
      var card = h('div', { class: 'csact' }, [
        h('div', { class: 'csacthead' }, [h('span', { class: 'badge', style: 'background:' + s[1], text: s[0] }), h('b', { text: a.Title })]),
        h('div', { class: 'hint' }, [
          h('span', { text: meta }),
          due ? h('span', { class: due.bad ? 'bad' : '', style: due.bad ? 'font-weight:700;margin-left:6px' : 'margin-left:6px', text: '· ' + due.txt }) : null
        ]),
        a.Detail ? h('div', { text: a.Detail }) : null,
        h('div', { class: 'csph' }, [a.PhotoBefore ? h('img', { class: 'cthumb big', src: '/api/checksheet/photo/' + a.PhotoBefore + '?w=240', alt: 'ảnh NG', title: 'Ảnh lúc phát hiện', onclick: function () { csViewPhotos([a.PhotoBefore], 0); } }) : null,
          a.PhotoAfter ? h('img', { class: 'cthumb big', src: '/api/checksheet/photo/' + a.PhotoAfter + '?w=240', alt: 'ảnh sau xử lý', title: 'Ảnh sau xử lý', onclick: function () { csViewPhotos([a.PhotoAfter], 0); } }) : null]),
        a.DoneNote ? h('div', { class: 'good', text: 'Xử lý: ' + a.DoneNote + ' – ' + (a.DoneBy || '') + ' ' + fmtDT(a.DoneAt).slice(0, 16) }) : null,
        a.RejectNote ? h('div', { class: 'bad', text: 'Trả lại: ' + a.RejectNote }) : null,
        a.ClosedBy ? h('div', { class: 'hint', text: 'Duyệt đóng: ' + a.ClosedBy + (a.ClosedAt ? ' ' + fmtDT(a.ClosedAt).slice(0, 16) : '') }) : null]);
      var foot = h('div', { class: 'csfoot2' });
      if (a.Status === 'New') foot.appendChild(btn('Nhận việc', function () { post(a, { op: 'take' }, 'Đã nhận việc.'); }, 'primary'));
      if (open) foot.appendChild(btn('Đã xử lý', function () { doneDialog(a); }, a.Status === 'Doing' ? 'primary' : ''));
      if (a.Status === 'Review' && a.canApprove) {
        foot.appendChild(btn('Duyệt đóng', function () { post(a, { op: 'approve' }, 'Đã duyệt đóng.'); }, 'primary'));
        foot.appendChild(btn('Trả lại', function () {
          dialog('Trả lại việc: ' + (a.TargetLabel || ''), [{ name: 'note', label: 'Lý do trả lại (ít nhất 3 ký tự)' }], function (v) {
            if (String(v.note || '').trim().length < 3) return Promise.reject(new Error('Ghi lý do trả lại (ít nhất 3 ký tự).'));
            return api('POST', csActUrl(a), { op: 'reject', note: v.note }).then(function () { toast('Đã trả lại để xử lý lại.'); load(); refreshCsBadge(); });
          }, { okText: 'Trả lại' });
        }, 'danger'));
      }
      if (open && r.canAssign) {
        foot.appendChild(btn('Giao việc', function () {
          dialog('Giao việc', [{ name: 'to', label: 'Giao cho', type: 'select', value: a.AssignedTo || '', options: [{ id: '', name: '(chưa giao)' }].concat((r.users || []).map(function (u) { return { id: u.UserName, name: (u.FullName || u.UserName) + ' (' + u.UserName + ')' }; })) }],
            function (v) { return api('POST', csActUrl(a), { op: 'assign', assignedTo: v.to }).then(function () { toast('Đã giao.'); load(); }); }, { okText: 'Giao' }); }));
        foot.appendChild(btn('Hủy việc', function () {
          dialog('Hủy việc', [{ name: 'note', label: 'Lý do hủy' }], function (v) { return api('POST', csActUrl(a), { op: 'cancel', note: v.note }).then(function () { toast('Đã hủy.'); load(); refreshCsBadge(); }); }, { okText: 'Hủy việc' }); }, 'danger'));
      }
      if (!open && a.Status !== 'Review' && r.canAssign) foot.appendChild(btn('Mở lại', function () { post(a, { op: 'reopen' }, 'Đã mở lại.'); }));
      card.appendChild(foot); out.appendChild(card);
    });
  }
  function doneDialog(a) {
    var isEq = a.GroupCode === 'EQUIP' || a.GroupCode === 'EQUIPW';
    var ps = { photo: null }, thumb = h('img', { class: 'cthumb big', style: 'display:none', alt: 'ảnh' });
    var d = dialog('Đã xử lý: ' + a.TargetLabel, [{ name: 'note', label: 'Cách xử lý' }], function (v) {
      if (isEq && !ps.photo) return Promise.reject(new Error('Việc check sheet thiết bị bắt buộc chụp ảnh sau xử lý.'));
      var b = { op: 'done', note: v.note }; if (ps.photo) b.photo = ps.photo;
      return api('POST', csActUrl(a), b).then(function () { toast(isEq ? 'Đã gửi chờ duyệt.' : 'Đã đóng việc.'); load(); refreshCsBadge(); });
    }, { okText: isEq ? 'Gửi chờ duyệt' : 'Đóng việc' });
    var bd = d.inputs.note.parentNode.parentNode; bd.appendChild(h('div', { class: 'row' }, [csPickPhoto(thumb, ps), thumb]));
  }
  load();
}

/** Tab "Ảnh": thư viện ảnh check sheet (mặc định chỉ ảnh mục NG), lọc theo mẫu / đối tượng / ngày. */
function csPhotosView(box, S) {
  var now = new Date(), to = localInput(now).slice(0, 10), from = localInput(new Date(now.getTime() - 30 * 864e5)).slice(0, 10), list = [];
  var tpl = sel([{ id: '', name: 'Tất cả mẫu' }].concat(S.tpls.map(function (t) { return { id: t.id, name: t.name }; })), ''), tg = h('select'), kind = sel([{ id: '', name: 'Chỉ ảnh mục NG' }, { id: '1', name: 'Tất cả ảnh' }], '');
  var fi = h('input', { type: 'date', value: from }), ti = h('input', { type: 'date', value: to }), grid2 = h('div', { class: 'csgal' });
  var bar = h('div', { class: 'bar csbar' }, [kind, tpl, tg, h('label', { text: 'Từ' }), fi, h('label', { text: 'đến' }), ti, btn('Xuất Excel', function () { if (list.length) exportList(); }), dateChips(fi, ti)]);
  box.appendChild(bar); box.appendChild(grid2);
  function fillTargets() {
    clear(tg); tg.appendChild(h('option', { value: '', text: 'Tất cả đối tượng' }));
    var t = S.tpls.filter(function (x) { return String(x.id) === tpl.value; })[0];
    ((t && t.targets) || []).forEach(function (x) { var lbl = x.label !== undefined ? x.label : x; tg.appendChild(h('option', { value: lbl, text: lbl })); });
    tg.style.display = t && t.targets && t.targets.length ? '' : 'none';
  }
  function load() {
    api('GET', '/api/checksheet/photos?' + qs({ from: fi.value, to: ti.value, template: tpl.value, target: tg.value, all: kind.value })).then(function (r) {
      list = r.photos; clear(grid2);
      if (!list.length) { grid2.appendChild(h('div', { class: 'empty', text: 'Không có ảnh trong khoảng đã chọn.' })); return; }
      var ids = list.map(function (p) { return p.id; });
      list.forEach(function (p, i) {
        grid2.appendChild(h('figure', { class: 'csgalitem' + (p.status === 'NG' ? ' ng' : '') }, [
          h('img', { src: '/api/checksheet/photo/' + p.id + '?w=240', loading: 'lazy', alt: 'ảnh', onclick: function () { viewer(i); } }),
          h('figcaption', null, [h('b', { text: p.target }), h('span', { text: p.item }), h('small', { text: p.date + ' · ' + p.slot + (p.value ? ' · ' + p.value : '') })])]));
      });
    }, fail);
  }
  function viewer(i) {
    var ov = h('div', { class: 'overlay' }), pos = i;
    function draw() {
      var p = list[pos]; clear(ov);
      ov.appendChild(h('div', { class: 'photoview' }, [h('img', { src: '/api/checksheet/photo/' + p.id, alt: 'ảnh' }),
        h('div', { class: 'hint', text: p.template + ' · ' + p.target + ' · ' + p.item + ' · ' + p.date + ' ' + p.slot + ' · ' + (p.value || '') + (p.note ? ' · ' + p.note : '') + ' · ' + (p.by || '') + ' (' + (pos + 1) + '/' + list.length + ')' }),
        h('div', { class: 'csviewbtns' }, [btn('‹', function (e) { e.stopPropagation(); pos = (pos + list.length - 1) % list.length; draw(); }), h('a', { class: 'btn', href: '/api/checksheet/photo/' + p.id, download: 'CheckSheet_' + p.id + '.jpg', text: 'Tải ảnh', onclick: function (e) { e.stopPropagation(); } }),
          btn('Đóng', function (e) { e.stopPropagation(); ov.remove(); }), btn('›', function (e) { e.stopPropagation(); pos = (pos + 1) % list.length; draw(); })])]));
    }
    ov.addEventListener('click', function (e) { if (e.target === ov) ov.remove(); }); draw(); document.body.appendChild(ov);
  }
  function exportList() {
    var H = function (a) { return a.map(function (x) { return { v: x, s: 4 }; }); }, rows = [H(['Ngày', 'Cột', 'Mẫu', 'Đối tượng', 'Hạng mục', 'Giá trị', 'Kết quả', 'Ghi chú', 'Người chụp', 'Giờ tải ảnh', 'Mã ảnh'])];
    list.forEach(function (p) { rows.push([p.date, p.slot, p.template, p.target, p.item, p.value, p.status, p.note, p.by, fmtDT(p.at).slice(0, 16), p.id].map(function (x) { return { v: x === null ? '' : x, s: 6 }; })); });
    download(makeXlsx('Ảnh check sheet', rows, [12, 14, 34, 16, 44, 14, 10, 30, 16, 18, 10], { plain: true, stylesXml: CS_XLS_STYLES }), 'CheckSheet_Anh_' + fi.value + '_' + ti.value + '.xlsx');
  }
  [kind, tpl, tg, fi, ti].forEach(function (e) { e.addEventListener('change', function () { if (e === tpl) fillTargets(); load(); }); });
  fillTargets(); load();
}

// ---- nháp ngoại tuyến: phiếu lưu khi mất mạng được giữ trong IndexedDB, tự gửi lại khi có mạng ----
function csIdb() {
  return new Promise(function (ok, bad) {
    if (!window.indexedDB) { bad(new Error('Trình duyệt không hỗ trợ lưu nháp ngoại tuyến.')); return; }
    var rq = indexedDB.open('mes_cs', 2);   // v2: thêm kho 'drafts' (ảnh nháp chưa gửi)
    rq.onupgradeneeded = function () {
      var d = rq.result;
      if (!d.objectStoreNames.contains('queue')) d.createObjectStore('queue', { keyPath: 'id' });
      if (!d.objectStoreNames.contains('drafts')) d.createObjectStore('drafts', { keyPath: 'id' });
    };
    rq.onsuccess = function () { ok(rq.result); }; rq.onerror = function () { bad(rq.error); };
  });
}
function csQ(mode, fn, store) {
  store = store || 'queue';
  return csIdb().then(function (db) { return new Promise(function (ok, bad) { var tx = db.transaction(store, mode), st = tx.objectStore(store), rq = fn(st); tx.oncomplete = function () { ok(rq && rq.result); db.close(); }; tx.onerror = function () { bad(tx.error); }; }); });
}
function csQAll() { return csQ('readonly', function (st) { return st.getAll(); }).then(function (r) { return r || []; }); }
function csQPut(e) { return csQ('readwrite', function (st) { return st.put(e); }); }
function csQDel(id) { return csQ('readwrite', function (st) { return st.delete(id); }); }
var csSyncing = false, csSent = {};   // csSent: kết quả máy chủ của phiếu vừa gửi (id → {ng…}) cho nút Lưu cột
/** Gửi lại các phiếu chờ: tải ảnh trước, rồi lưu cột. Dừng khi còn mất mạng. Trả Promise<số phiếu đã gửi> (-1 = đang có lượt gửi khác chạy). Gửi tuần tự, xóa khỏi hàng đợi ngay khi 2xx. */
function csSyncQueue() {
  if (csSyncing) return Promise.resolve(-1); csSyncing = true; var sent = 0;
  function one(list, i) {
    if (i >= list.length) return Promise.resolve();
    var e = list[i], b = e.body, ups = e.uploads || [], p = Promise.resolve();
    ups.forEach(function (u) {
      p = p.then(function () {
        if (u.id) return; return api('POST', '/api/checksheet/photo', { template: b.template, target: b.target, date: b.date, slot: b.slot, item: u.item, photo: u.data }).then(function (r) {
          u.id = r.id; var it = b.items.filter(function (x) { return x.key === u.item; })[0]; if (it) (it.photos = it.photos || []).push(r.id); });
      });
    });
    // 24/11/2026: không tự lưu đè – người khác đã sửa cột này trong lúc mất mạng thì báo xung đột, người dùng bấm "Gửi đè" mới đè
    return p.then(function () { b.force = e.forceOk ? 'true' : 'false'; return api('POST', '/api/checksheet/slot/save', b); }).then(function (res) { sent++; csSent[e.id] = res || {}; return csQDel(e.id); }).then(function () { return one(list, i + 1); }, function (err) {
      if (/Không kết nối/.test(err.message)) return csQPut(e).then(function () { throw err; }, function () { throw err; });   // còn mất mạng: dừng; nhớ ảnh đã tải (u.id) để lần sau không tải lại
      e.error = err.message; e.conflict = /vừa sửa/.test(err.message); e.forceOk = false;
      return csQPut(e).then(function () { return one(list, i + 1); });   // lỗi nghiệp vụ: ghi lỗi, để người dùng xử lý
    });
  }
  return csQAll().then(function (list) { return one(list, 0); }).then(function () { csSyncing = false; return sent; }, function () { csSyncing = false; return sent; });
}

/** Chờ lượt gửi đang chạy xong rồi gửi (nút Lưu cột: phiếu vừa ghi hàng đợi phải được gửi, không bị bỏ qua vì vòng nền đang chạy). */
function csSyncWait() {
  return new Promise(function (ok) { (function t(i) { if (!csSyncing || i > 240) ok(); else setTimeout(function () { t(i + 1); }, 500); })(0); }).then(csSyncQueue);
}
/** Huy hiệu số phiếu chờ gửi cạnh chuông (E2.2). */
function csQueuePaint() {
  return csQAll().then(function (l) {
    var el = state.csqEl, n = l.length; state.csqN = n;
    if (el) {
      el.style.display = n ? '' : 'none'; var nc = el.querySelector('.navcount'); nc.textContent = n ? String(n) : ''; nc.style.display = n ? '' : 'none'; el.title = n + ' phiếu Check sheet chờ gửi (đã lưu trên máy)';
      if (state.bell) state.bell.style.marginLeft = n ? '0' : '';
    }
    return l;
  }, function () { return []; });
}
/** Gửi bù hàng đợi Check sheet; phát sự kiện 'mes-csq' để trang Check sheet (nếu đang mở) vẽ lại danh sách chờ. */
function csQueueSync(manual) {
  return csSyncQueue().then(function (sent) {
    if (sent < 0) return 0;
    if (sent) { toast('Đã gửi ' + sent + ' phiếu chờ.'); refreshCsBadge(); }
    return csQueuePaint().then(function (left) {
      if (!sent && manual) toast(left.length ? 'Chưa gửi được (kiểm tra mạng).' : 'Không còn phiếu chờ gửi.', !!left.length); try { window.dispatchEvent(new CustomEvent('mes-csq', { detail: { sent: sent } })); } catch (x) { } return sent; });
  });
}
/** Khởi động vòng gửi bù ở khung (mọi trang khi đã đăng nhập): 40 giây/lần + khi mạng trở lại. stopShellTimers dừng khi đăng xuất. */
function csQueueStart(bell) {
  var el = h('button', { class: 'bellbtn', type: 'button', style: 'display:none', onclick: function () { if (!/^#checksheet/.test(location.hash)) location.hash = '#checksheet'; } },
    [h('span', { text: '⏳' }), h('span', { class: 'navcount', style: 'display:none' })]);
  bell.parentNode.insertBefore(el, bell); state.csqEl = el;
  state.csqTimer = pollLoop(function () {
    if (!state.user) { state.csqTimer.stop(); return; }
    return csQAll().then(function (l) { if (l.length) return csQueueSync(false); return csQueuePaint(); }, function () { });
  }, 40000, true);
  state.csqOnline = function () { if (state.user) csQueueSync(false); };
  window.addEventListener('online', state.csqOnline);
}

/** Cờ theo máy (Tổng quan): việc check sheet đang mở + phiếu sau thay khuôn còn thiếu. */
var _csFlagsCache = null;
function csTileFlags(tiles, fetchNew) {
  if (!PAGES.some(function (p) { return p.id === 'checksheet' && canView(p); })) return;
  function apply(r) {
    Array.prototype.slice.call(tiles.querySelectorAll('.csflags')).forEach(function (e) { e.parentNode.removeChild(e); });
    r.machines.forEach(function (m) {
      var t = tiles.querySelector('.tile[data-mid="' + m.machineId + '"]'); if (!t) return;
      var line = h('div', { class: 'csflags' });
      if (m.actions) line.appendChild(h('a', { class: 'csflag bad', href: '#checksheet?tab=act&machine=' + m.machineId, title: 'Việc check sheet đang mở', text: '🛠 ' + m.actions + ' việc', onclick: function (e) { e.stopPropagation(); } }));
      (m.afterMold || []).forEach(function (a) { line.appendChild(h('a', { class: 'csflag warn', href: '#checksheet?template=' + a.templateId + '&target=' + m.machineId, title: a.template + ' – khuôn ' + a.mold, text: '⏳ chưa kiểm sau thay khuôn', onclick: function (e) { e.stopPropagation(); } })); });
      if (line.childNodes.length) t.appendChild(line);
    });
  }
  if (_csFlagsCache) apply(_csFlagsCache);
  if (fetchNew !== false) api('GET', '/api/checksheet/machine-flags').then(function (r) { _csFlagsCache = r; apply(r); }, function () { });
}

// ============================================================ Giám sát truyền thông máy đúc + máy chủ (24/11/2026 – specs\005-giam-sat-truyen-thong)
function commAge(s) {
  if (s === null || s === undefined) return '–'; s = Number(s);
  return s < 90 ? s + ' giây' : s < 5400 ? Math.round(s / 60) + ' phút' : s < 172800 ? Math.round(s / 3600) + ' giờ' : Math.round(s / 86400) + ' ngày';
}
function commMin(m) { m = Number(m || 0); return m < 1 ? '< 1 phút' : m < 90 ? Math.round(m) + ' phút' : m < 2880 ? num(m / 60, 1) + ' giờ' : num(m / 1440, 1) + ' ngày'; }
function commHealth(m) {
  var h1 = m.h1 || {}, h24 = m.h24 || {}, loss = h24.lossAvg, p95 = h24.readP95, avg = h1.readAvg !== undefined && h1.readAvg !== null ? h1.readAvg : h24.readAvg;
  if (m.status === 0) return ['Mất kết nối', 'bad'];
  if (m.ageSec !== null && m.ageSec > sysv('commDataOldSec')) return ['Dữ liệu cũ', 'bad'];
  if (m.up24 < sysv('commUpBad') || (loss !== null && loss !== undefined && loss > sysv('commLossBad')) || (p95 !== null && p95 !== undefined && p95 > sysv('commReadBadMs'))) return ['Kém', 'bad'];
  if (m.up24 < sysv('commUpWarn') || (loss !== null && loss !== undefined && loss > sysv('commLossWarn')) || (avg !== null && avg !== undefined && avg > sysv('commReadWarnMs')) || m.outages24 >= sysv('commOutWarn')) return ['Chú ý', 'warn'];
  return ['Tốt', 'good'];
}
function commStat(label, value, cls, title) { return h('div', { class: 'commcard ' + (cls || ''), title: title || '' }, [h('small', { text: label }), h('b', { text: value })]); }

function pageComm(page, params, ctx) {
  var tab = 'm', box = h('div', { class: 'commbox' }), tabs = h('div', { class: 'tabs' }), stop = false;
  [['m', 'Máy đúc'], ['s', 'Máy chủ'], ['e', 'Mất kết nối']].filter(function (t) { return t[0] !== 's' || state.user.level >= 2; }).forEach(function (t) {
    tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], class: t[0] === 'm' ? 'on' : '', onclick: function () { tab = t[0]; [].forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === tab); }); mf = null; draw(); } }));
  });
  page.appendChild(tabs); page.appendChild(box);
  ctx.poll(function () { if (!stop && document.body.contains(box) && tab !== 'e') draw(true); }, 30000);
  function draw(silent) { if (tab === 'm') drawMachines(silent); else if (tab === 's') drawSystem(silent); else drawOutages(); }

  // ---------------- máy đúc
  var selected = null, hours = '6';
  var mf = null, mCards = null;
  function drawMachines(silent) {
    api('GET', '/api/comm/overview').then(function (r) {
      if (tab !== 'm') return;
      var rows = r.machines.map(function (m) { m._h = commHealth(m); return m; });
      var cnt = { good: 0, warn: 0, bad: 0 }; rows.forEach(function (m) { cnt[m._h[1]]++; });
      var cols = [
        { key: 'code', label: 'Máy' }, { key: 'ip', label: 'Địa chỉ IP' },
        { key: '_h', label: 'Sức khỏe', fmt: function (v) { return h('span', { class: 'commchip ' + v[1], text: v[0] }); }, sortBy: function (v) { return ['bad', 'warn', 'good'].indexOf(v[1]); } },
        { key: 'ageSec', label: 'Dữ liệu cũ', num: true, fmt: function (v) { return commAge(v); }, cls: function (v) { return v > sysv('commDataOldSec') ? 'bad' : ''; } },
        { key: 'up24', label: 'Kết nối 24 giờ', num: true, fmt: function (v) { return num(v, 2) + '%'; }, cls: function (v) { return v < sysv('commUpBad') ? 'bad' : v < sysv('commUpWarn') ? 'warn' : ''; } },
        { key: 'up7', label: 'Kết nối 7 ngày', num: true, fmt: function (v) { return num(v, 2) + '%'; }, cls: function (v) { return v < sysv('commUpBad') ? 'bad' : v < sysv('commUpWarn') ? 'warn' : ''; } },
        { key: 'outages24', label: 'Mất KN 24 giờ', num: true, fmt: function (v, x) { return v ? v + ' lần · ' + commMin(x.outMin24) : '0'; }, cls: function (v) { return v >= sysv('commOutWarn') ? 'warn' : ''; } },
        { key: 'outages7', label: 'Mất KN 7 ngày', num: true, fmt: function (v, x) { return v ? v + ' lần · ' + commMin(x.outMin7) : '0'; } },
        { key: 'h1', label: 'Đọc TB 1 giờ (ms)', num: true, sortBy: function (v) { return v ? v.readAvg : -1; }, fmt: function (v) { return v && v.readAvg !== null && v.readAvg !== undefined ? num(v.readAvg, 0) : '–'; }, cls: function (v) { return v && v.readAvg > sysv('commReadBadMs') ? 'bad' : v && v.readAvg > sysv('commReadWarnMs') ? 'warn' : ''; } },
        { key: 'h24', label: 'Đọc p95 / lớn nhất 24 giờ (ms)', num: true, sortBy: function (v) { return v && v.readP95 ? v.readP95 : -1; }, fmt: function (v) { return v && v.readP95 !== null && v.readP95 !== undefined ? num(v.readP95, 0) + ' / ' + num(v.readMax, 0) : '–'; }, cls: function (v) { return v && v.readP95 > sysv('commReadBadMs') ? 'bad' : ''; } },
        { key: 'h24', label: 'Lỗi đọc 24 giờ', num: true, sortBy: function (v) { return v && v.failPct ? v.failPct : -1; }, fmt: function (v) { return v && v.failPct !== null && v.failPct !== undefined ? num(v.failPct, 2) + '%' : '–'; }, cls: function (v) { return v && v.failPct > sysv('commFailBadPct') ? 'bad' : v && v.failPct > sysv('commFailWarnPct') ? 'warn' : ''; } },
        { key: 'h24', label: 'Ping TB (ms)', num: true, sortBy: function (v) { return v && v.pingAvg ? v.pingAvg : -1; }, fmt: function (v) { return v && v.pingAvg !== null && v.pingAvg !== undefined ? num(v.pingAvg, 1) : '–'; } },
        { key: 'h24', label: 'Mất gói ping', num: true, sortBy: function (v) { return v && v.lossAvg ? v.lossAvg : -1; }, fmt: function (v) { return v && v.lossAvg !== null && v.lossAvg !== undefined ? num(v.lossAvg, 1) + '%' : '–'; }, cls: function (v) { return v && v.lossAvg > sysv('commLossBad') ? 'bad' : v && v.lossAvg > sysv('commLossWarn') ? 'warn' : ''; } },
        { key: 'lastError', label: 'Lỗi gần nhất', fmt: function (v, x) { return x.status === 0 && v ? h('span', { class: 'commerr', title: v, text: v }) : ''; } }];
      if (!mf) {
        clear(box); mCards = h('div', { class: 'commcards' });
        mf = navSearchPage(box, { placeholder: 'Tìm máy, IP, tình trạng, lỗi…', unit: 'máy', before: [mCards],
          chips: ['Mất kết nối', 'Dữ liệu cũ', 'Kém', 'Chú ý'],
          groups: function () { return [{ id: 'bad', label: 'Kém / mất kết nối', icon: 'circle-x' }, { id: 'warn', label: 'Chú ý', icon: 'alert-triangle' }, { id: 'good', label: 'Tốt', icon: 'circle-check' }]; },
          groupOf: function (m) { return m._h[1]; },
          text: function (m) { return [m.code, m.ip, m._h[0], m.status === 0 ? m.lastError : ''].join(' '); },
          draw: function (vis, b) {
            b.appendChild(grid(vis, cols, { noSort: false, onRow: function (x) { selected = x.machineId; drawDetail(x); } }));
            var det = h('div', { class: 'commdet' }); b.appendChild(det); detBox = det;
            if (selected) { var cur = vis.filter(function (m) { return m.machineId === selected; })[0]; if (cur) drawDetail(cur); }
          } });
      }
      clear(mCards);
      [commStat('Tổng máy', rows.length), commStat('Tốt', cnt.good, 'good'), commStat('Chú ý', cnt.warn, cnt.warn ? 'warn' : ''), commStat('Kém / mất kết nối', cnt.bad, cnt.bad ? 'bad' : '')].forEach(function (c) { mCards.appendChild(c); });
      var keep = mf.box.scrollTop; mf.setRows(rows); mf.box.scrollTop = keep;
    }, function (e) { if (!silent) fail(e); });
  }
  var detBox = null;
  function drawDetail(m) {
    if (!detBox) return; clear(detBox);
    var hs = sel([{ id: '1', name: '1 giờ' }, { id: '6', name: '6 giờ' }, { id: '24', name: '24 giờ' }, { id: '72', name: '3 ngày' }, { id: '168', name: '7 ngày' }, { id: '720', name: '30 ngày' }], hours);
    detBox.appendChild(h('div', { class: 'bar' }, [h('b', { text: 'Máy ' + m.code + (m.ip ? ' – ' + m.ip : '') }), field('Khoảng', hs)[1], btn('Đóng', function () { selected = null; clear(detBox); })]));
    var cb = h('div', { class: 'chartbox commchart' }); detBox.appendChild(cb);
    hs.addEventListener('change', function () { hours = hs.value; load(); });
    function load() {
      api('GET', '/api/comm/machine?' + qs({ id: m.machineId, hours: hours })).then(function (r) {
        var P = r.points, T = function (p) { return new Date(p.t).getTime(); };
        function ser(name, key) { return { name: name, points: P.filter(function (p) { return p[key] !== null && p[key] !== undefined; }).map(function (p) { return [T(p), Number(p[key])]; }) }; }
        chart(cb, [ser('Độ trễ đọc trung bình (ms)', 'readAvg'), ser('Độ trễ đọc lớn nhất (ms)', 'readMax'), ser('Ping tới máy (ms)', 'pingAvg'), ser('Mất gói ping (%)', 'loss'), ser('Lỗi đọc (%)', 'failPct')], new Date(r.from).getTime(), new Date(r.to).getTime());
      }, fail);
    }
    load(); detBox.scrollIntoView({ block: 'nearest' });
  }

  // ---------------- máy chủ
  function drawSystem(silent) {
    api('GET', '/api/comm/system?hours=' + hours).then(function (r) {
      clear(box); var L = r.last && r.last[0] || null;
      var hs = sel([{ id: '1', name: '1 giờ' }, { id: '6', name: '6 giờ' }, { id: '24', name: '24 giờ' }, { id: '72', name: '3 ngày' }, { id: '168', name: '7 ngày' }, { id: '720', name: '30 ngày' }], hours);
      hs.addEventListener('change', function () { hours = hs.value; drawSystem(); });
      if (L) box.appendChild(h('div', { class: 'commcards' }, [
        commStat('CPU', L.CpuPct === null ? '–' : L.CpuPct + '%', lvl(L.CpuPct, 'srvCpuWarn', 'srvCpuBad')),
        commStat('RAM đang dùng', L.MemPct === null ? '–' : L.MemPct + '%', lvl(L.MemPct, 'srvRamWarn', 'srvRamBad'), 'Còn trống ' + num(L.MemFreeMB, 0) + ' MB'),
        commStat('Ổ C còn trống', L.DiskCFreeGB === null ? '–' : num(L.DiskCFreeGB, 1) + ' GB', lvl(L.DiskCFreeGB, 'srvDiskCWarnGB', 'srvDiskCBadGB', true)),
        commStat('Ổ ' + (r.dataDrive || 'E:') + ' còn trống (ảnh, sao lưu)', L.DiskEFreeGB === null ? '–' : num(L.DiskEFreeGB, 1) + ' GB', lvl(L.DiskEFreeGB, 'srvDiskDataWarnGB', 'srvDiskDataBadGB', true)),
        commStat('Sao lưu gần nhất', r.backup ? fmtDT(r.backup.at).slice(0, 16) : 'chưa có', !r.backup || r.backup.ageH > sysv('backupLateHours') ? 'bad' : 'good',
          r.backup ? r.backup.file + ' · ' + num(r.backup.mb, 1) + ' MB · ' + r.backup.count + ' bản' : 'Không thấy MES_*.bak trong <ổ>\\MES_Backup'),
        commStat('SQL trả lời', L.SqlPingMs === null ? '–' : L.SqlPingMs + ' ms', lvl(L.SqlPingMs, 'srvSqlWarnMs', 'srvSqlBadMs')),
        commStat('Web trả lời (TB)', L.WebAvgMs === null ? 'không có yêu cầu' : L.WebAvgMs + ' ms', lvl(L.WebAvgMs, 'srvWebWarnMs', 'srvWebBadMs'), 'Yêu cầu API trong phút qua: ' + (L.WebReqs || 0)),
        commStat('Collector ghi dữ liệu cách đây', commAge(L.CollectorAgeSec), lvl(L.CollectorAgeSec, 'srvCollectorWarnSec', 'srvCollectorBadSec'))]));
      else box.appendChild(h('div', { class: 'empty', text: 'Chưa có mẫu máy chủ (MesWeb lấy mẫu mỗi phút sau khi cài).' }));
      box.appendChild(h('div', { class: 'bar' }, [field('Khoảng', hs)[0], hs]));
      var cb = h('div', { class: 'chartbox commchart' }); box.appendChild(cb);
      var P = r.points, T = function (p) { return new Date(p.t).getTime(); };
      function ser(name, key) { return { name: name, points: P.filter(function (p) { return p[key] !== null && p[key] !== undefined; }).map(function (p) { return [T(p), Number(p[key])]; }) }; }
      chart(cb, [ser('CPU (%)', 'cpu'), ser('RAM (%)', 'mem'), ser('SQL trả lời (ms)', 'sqlMs'), ser('Web trả lời (ms)', 'webMs'), ser('Ổ ' + (r.dataDrive || 'E:') + ' còn trống (GB)', 'diskE'), ser('Collector ghi dữ liệu cách đây (giây)', 'age')], new Date(r.from).getTime(), new Date(r.to).getTime());
    }, function (e) { if (!silent) fail(e); });
  }

  // ---------------- các lần mất kết nối
  function drawOutages() {
    clear(box);
    var L = state.lookups, mach = sel([{ id: '', name: 'Tất cả máy' }].concat(L.machines.map(function (x) { return { id: x.id, name: x.name }; })), ''), hs = sel([{ id: '24', name: '24 giờ' }, { id: '168', name: '7 ngày' }, { id: '720', name: '30 ngày' }], '168'),
      mn = sel([{ id: '0', name: 'Mọi lần' }, { id: '1', name: 'Từ 1 phút' }, { id: '5', name: 'Từ 5 phút' }, { id: '30', name: 'Từ 30 phút' }], '0'), shown = [], cap = h('span', { class: 'hint' });
    var cols = [{ key: 'Machine', label: 'Máy' }, { key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT }, { key: 'EndTime', label: 'Kết thúc', fmt: function (v) { return v ? fmtDT(v) : h('span', { class: 'bad', text: 'đang mất kết nối' }); } },
      { key: 'Minutes', label: 'Thời gian', num: true, fmt: function (v) { return commMin(v); }, cls: function (v) { return v >= 30 ? 'bad' : v >= 5 ? 'warn' : ''; } }];
    var F = navSearchPage(box, { placeholder: 'Tìm máy, thời gian…', unit: 'lần',
      tools: [mach, hs, mn, btn('Xuất Excel', function () { if (!shown.length) return; var Hd = function (a) { return a.map(function (x) { return { v: x, s: 4 }; }); }, rows = [Hd(['Máy', 'Bắt đầu', 'Kết thúc', 'Số phút'])]; shown.forEach(function (o) { rows.push([o.Machine, fmtDT(o.StartTime), o.EndTime ? fmtDT(o.EndTime) : 'đang mất', o.Minutes].map(function (x) { return { v: x, s: 6 }; })); }); download(makeXlsx('Mất kết nối', rows, [10, 20, 20, 12], { plain: true, stylesXml: CS_XLS_STYLES }), 'MatKetNoi_' + localInput(new Date()).slice(0, 10) + '.xlsx'); }), cap],
      chips: ['Đang mất', 'Từ 30 phút'],
      groups: function (rows) { var c = {}, ids = []; rows.forEach(function (o) { var k = o.Machine || '?'; if (!(k in c)) { c[k] = 0; ids.push(k); } c[k]++; }); ids.sort(function (a, b) { return c[b] - c[a] || (a < b ? -1 : 1); }); return ids.map(function (k) { return { id: k, label: k, icon: 'plug-connected-x' }; }); },
      groupOf: function (o) { return o.Machine || '?'; },
      text: function (o) { return [o.Machine, fmtDT(o.StartTime), o.EndTime ? fmtDT(o.EndTime) : 'đang mất', o.Minutes >= 30 ? 'từ 30 phút' : ''].join(' '); },
      draw: function (rows, b) { shown = rows; b.appendChild(grid(rows, cols, { empty: 'Không có lần mất kết nối nào.' })); } });
    function load() {
      api('GET', '/api/comm/outages?' + qs({ hours: hs.value, machine: mach.value, minMin: mn.value })).then(function (r) {
        cap.textContent = r.outages.length >= 300 ? 'hiển thị 300 lần mới nhất' : '';
        F.setRows(r.outages);
      }, fail);
    }
    [mach, hs, mn].forEach(function (e) { e.addEventListener('change', load); }); load();
  }
  draw();
  return function () { stop = true; };
}
