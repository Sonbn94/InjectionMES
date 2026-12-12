// ------------------------------------------------------------ Danh mục
// ============================================================ Tạo mã QR (19/11/2026) – in tem QR máy đúc, không cần thư viện ngoài
// Chuẩn QR: chế độ byte (UTF-8), mức sửa lỗi M, phiên bản 1–6 (tối đa 106 byte – đủ cho mã máy / mã khuôn).
var QRGEN = (function () {
  var EXP = [], LOG = [];
  (function () { var x = 1; for (var i = 0; i < 255; i++) { EXP[i] = x; LOG[x] = i; x <<= 1; if (x & 0x100) x ^= 0x11D; } for (i = 255; i < 512; i++) EXP[i] = EXP[i - 255]; })();
  function mul(a, b) { return a && b ? EXP[LOG[a] + LOG[b]] : 0; }
  function gen(n) { var g = [1]; for (var i = 0; i < n; i++) { var ng = []; for (var k = 0; k <= g.length; k++) ng.push(0); for (var j = 0; j < g.length; j++) { ng[j] ^= g[j]; ng[j + 1] ^= mul(g[j], EXP[i]); } g = ng; } return g; }
  function ecc(data, n) { var g = gen(n), r = []; for (var i = 0; i < n; i++) r.push(0); data.forEach(function (b) { var f = b ^ r.shift(); r.push(0); for (var i = 0; i < n; i++) r[i] ^= mul(g[i + 1], f); }); return r; }
  // phiên bản 1..6, mức M: số byte sửa lỗi mỗi khối, số khối, tổng số byte
  var EC = [0, 10, 16, 26, 18, 24, 16], BLK = [0, 1, 1, 1, 2, 2, 4], TOT = [0, 26, 44, 70, 100, 134, 172], ALIGN = [0, 0, 18, 22, 26, 30, 34];
  function make(text) {
    var bytes = Array.prototype.slice.call(new TextEncoder().encode(String(text))), ver = 0;
    for (var v = 1; v <= 6; v++) if (TOT[v] - EC[v] * BLK[v] >= bytes.length + 2) { ver = v; break; }
    if (!ver) throw new Error('Nội dung QR quá dài (tối đa 106 byte).');
    var cap = TOT[ver] - EC[ver] * BLK[ver], bits = [];
    function put(val, n) { for (var i = n - 1; i >= 0; i--) bits.push((val >>> i) & 1); }
    put(4, 4); put(bytes.length, 8); bytes.forEach(function (b) { put(b, 8); });
    put(0, Math.min(4, cap * 8 - bits.length)); while (bits.length % 8) bits.push(0);
    var data = []; for (var i = 0; i < bits.length; i += 8) { var b = 0; for (var k = 0; k < 8; k++) b = (b << 1) | bits[i + k]; data.push(b); }
    for (var p = 0; data.length < cap; p++) data.push(p % 2 ? 0x11 : 0xEC);
    // chia khối (phiên bản 1–6 mức M: các khối bằng nhau), xen kẽ
    var nb = BLK[ver], bl = cap / nb, blocks = [], ecs = [], all = [];
    for (i = 0; i < nb; i++) { blocks.push(data.slice(i * bl, (i + 1) * bl)); ecs.push(ecc(blocks[i], EC[ver])); }
    for (i = 0; i < bl; i++) for (k = 0; k < nb; k++) all.push(blocks[k][i]);
    for (i = 0; i < EC[ver]; i++) for (k = 0; k < nb; k++) all.push(ecs[k][i]);
    var size = 17 + 4 * ver, M = [], F = [];
    for (var y = 0; y < size; y++) { M.push([]); F.push([]); for (var x = 0; x < size; x++) { M[y].push(false); F[y].push(false); } }
    function set(x, y, d) { M[y][x] = d; F[y][x] = true; }
    function finder(cx, cy) { for (var dy = -4; dy <= 4; dy++) for (var dx = -4; dx <= 4; dx++) { var X = cx + dx, Y = cy + dy, d = Math.max(Math.abs(dx), Math.abs(dy)); if (X >= 0 && X < size && Y >= 0 && Y < size) set(X, Y, d !== 2 && d !== 4); } }
    for (i = 0; i < size; i++) { set(6, i, i % 2 === 0); set(i, 6, i % 2 === 0); }
    finder(3, 3); finder(size - 4, 3); finder(3, size - 4);
    if (ver >= 2) { var a = ALIGN[ver]; for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) set(a + dx, a + dy, Math.max(Math.abs(dx), Math.abs(dy)) !== 1); }
    function format(mask) {
      var d = (0 << 3) | mask, r = d; for (var k = 0; k < 10; k++) r = (r << 1) ^ ((r >>> 9) * 0x537);
      var f = ((d << 10) | r) ^ 0x5412; function bit(i) { return ((f >>> i) & 1) === 1; }
      for (var i = 0; i <= 5; i++) set(8, i, bit(i));
      set(8, 7, bit(6)); set(8, 8, bit(7)); set(7, 8, bit(8));
      for (i = 9; i < 15; i++) set(14 - i, 8, bit(i));
      for (i = 0; i < 8; i++) set(size - 1 - i, 8, bit(i));
      for (i = 8; i < 15; i++) set(8, size - 15 + i, bit(i));
      set(8, size - 8, true);
    }
    format(0);
    var n = 0;
    for (var right = size - 1; right >= 1; right -= 2) {
      if (right === 6) right = 5;
      for (var vert = 0; vert < size; vert++) for (var j = 0; j < 2; j++) {
        x = right - j; var up = ((right + 1) & 2) === 0; y = up ? size - 1 - vert : vert;
        if (!F[y][x]) { M[y][x] = n < all.length * 8 && ((all[n >>> 3] >>> (7 - (n & 7))) & 1) === 1; n++; }
      }
    }
    var MASKS = [function (x, y) { return (x + y) % 2 === 0; }, function (x, y) { return y % 2 === 0; }, function (x) { return x % 3 === 0; }, function (x, y) { return (x + y) % 3 === 0; },
      function (x, y) { return (Math.floor(y / 2) + Math.floor(x / 3)) % 2 === 0; }, function (x, y) { return x * y % 2 + x * y % 3 === 0; },
      function (x, y) { return (x * y % 2 + x * y % 3) % 2 === 0; }, function (x, y) { return ((x + y) % 2 + x * y % 3) % 2 === 0; }];
    function apply(m) { for (var y = 0; y < size; y++) for (var x = 0; x < size; x++) if (!F[y][x] && MASKS[m](x, y)) M[y][x] = !M[y][x]; }
    function penalty() {
      var p = 0, dark = 0, x, y;
      for (y = 0; y < size; y++) for (var dir = 0; dir < 2; dir++) {
        var run = 1, line = '';
        for (x = 0; x < size; x++) {
          var c = dir ? M[x][y] : M[y][x]; line += c ? '1' : '0';
          if (x > 0 && c === (dir ? M[x - 1][y] : M[y][x - 1])) { run++; if (run === 5) p += 3; else if (run > 5) p++; } else run = 1;
        }
        var re = /(?=(10111010000|00001011101))/g; while (re.exec(line)) { p += 40; re.lastIndex++; }
      }
      for (y = 0; y < size - 1; y++) for (x = 0; x < size - 1; x++) { var c0 = M[y][x]; if (c0 === M[y][x + 1] && c0 === M[y + 1][x] && c0 === M[y + 1][x + 1]) p += 3; }
      for (y = 0; y < size; y++) for (x = 0; x < size; x++) if (M[y][x]) dark++;
      return p + Math.floor(Math.abs(dark * 20 - size * size * 10) / (size * size)) * 10;
    }
    var best = 0, bestP = Infinity;
    for (var m = 0; m < 8; m++) { apply(m); format(m); var pp = penalty(); if (pp < bestP) { bestP = pp; best = m; } apply(m); }
    apply(best); format(best);
    return { size: size, version: ver, dark: function (x, y) { return M[y][x]; } };
  }
  /** Vẽ mã QR lên canvas: px = cạnh mỗi ô, viền trắng 4 ô. */
  function canvas(text, px) {
    var q = make(text), s = (q.size + 8) * px, c = document.createElement('canvas'); c.width = c.height = s;
    var g = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, s, s); g.fillStyle = '#000';
    for (var y = 0; y < q.size; y++) for (var x = 0; x < q.size; x++) if (q.dark(x, y)) g.fillRect((x + 4) * px, (y + 4) * px, px, px);
    return c;
  }
  return { make: make, canvas: canvas };
})();
/** Tem dán: mã QR + mã chữ to + dòng tên (nếu có) + dòng phụ (nếu có) bên dưới → canvas. */
function machineLabel(code, name, px, name2) {
  px = px || 8;
  var q = QRGEN.canvas(code, px), W = q.width, extra = name2 ? Math.round(W * 0.13) : 0, H = q.height + Math.round(W * 0.42) + extra, c = document.createElement('canvas'); c.width = W; c.height = H;
  var g = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, W, H); g.drawImage(q, 0, 0);
  g.fillStyle = '#000'; g.textAlign = 'center'; g.textBaseline = 'middle';
  g.font = 'bold ' + Math.round(W * 0.2) + 'px Arial, sans-serif'; g.fillText(code, W / 2, q.height + W * 0.1, W * 0.94);
  if (name && name !== code) { g.font = Math.round(W * 0.09) + 'px Arial, sans-serif'; g.fillText(name, W / 2, q.height + W * 0.29, W * 0.94); }
  if (name2) { g.font = Math.round(W * 0.075) + 'px Arial, sans-serif'; g.fillText(name2, W / 2, q.height + W * 0.41, W * 0.94); }
  g.strokeStyle = '#999'; g.lineWidth = 2; g.strokeRect(1, 1, W - 2, H - 2);
  return c;
}
/** Tem ngang cho máy in nhãn băng 36 mm (iPrint&Label): QR bên trái, chữ dàn đều bên phải, không viền. */
function tapeLabel(code, name, name2) {
  var H = 450, pad = 14, gap = 24, q = QRGEN.canvas(code, 10);
  var c = document.createElement('canvas'), g = c.getContext('2d');
  var lines = [{ text: String(code), font: 'bold ' + Math.round(H * 0.24) + 'px Arial, sans-serif' }];
  if (name && name !== code) lines.push({ text: String(name), font: Math.round(H * 0.15) + 'px Arial, sans-serif' });
  if (name2) lines.push({ text: String(name2), font: Math.round(H * 0.12) + 'px Arial, sans-serif' });
  var tw = 0;
  lines.forEach(function (ln) { g.font = ln.font; var w = g.measureText(ln.text).width; if (w > tw) tw = w; });
  tw = Math.max(H * 0.9, Math.min(H * 2.6, Math.ceil(tw)));
  c.width = H + gap + tw + pad; c.height = H;
  g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, H);
  g.imageSmoothingEnabled = false;
  g.drawImage(q, pad, pad, H - 2 * pad, H - 2 * pad);
  g.fillStyle = '#000'; g.textAlign = 'left'; g.textBaseline = 'middle';
  var ys = lines.length === 1 ? [0.5] : lines.length === 2 ? [0.36, 0.70] : [0.30, 0.60, 0.82];
  lines.forEach(function (ln, i) { g.font = ln.font; g.fillText(ln.text, H + gap, H * ys[i], tw); });
  return c;
}
function canvasPng(c) { var b = atob(c.toDataURL('image/png').split(',')[1]), u = new Uint8Array(b.length); for (var i = 0; i < b.length; i++) u[i] = b.charCodeAt(i); return u; }

// Excel (.xlsx) / CSV đọc & ghi + xuất OEE Excel đã tách sang js/xlsx-io.js

/** Ghép dữ liệu bảng (dòng đầu = tiêu đề) với cột danh mục → [{__line, Cột: giá trị}] + cột không nhận ra. */
var QR_COLS = ['nội dung qr', 'tem qr (in dán lên máy)', 'tem qr (in dán lên khuôn)'];   // cột thêm khi xuất Excel danh mục Máy / Khuôn – nhập lại thì bỏ qua
function mapCatalogRows(meta, cols, table) {
  var norm = function (s) { return String(s === null || s === undefined ? '' : s).replace(/\*/g, '').replace(/\s+/g, ' ').trim().toLowerCase(); };
  table = table.filter(function (r) { return r.some(function (x) { return String(x).trim() !== ''; }); });
  if (!table.length) return { rows: [], unknown: [], noHeader: false };
  var head = table[0].map(norm), idx = {}, unknown = [], hit = 0;
  head.forEach(function (hd, i) {
    var hd0 = hd.split(' (')[0].trim();                    // file mẫu: "Mã khuôn (để trống = …)" · file cũ: tên cột cũ (aliases)
    var c = cols.filter(function (c) {
      return norm(c.name) === hd || norm(c.label) === hd || norm(c.label) === hd0 || (c.aliases || []).some(function (a) { a = norm(a); return a === hd || a.split(' (')[0] === hd0; });
    })[0];
    if (c) { idx[i] = c; hit++; } else if (hd && QR_COLS.indexOf(hd) < 0) unknown.push(table[0][i]);
  });
  var noHeader = hit === 0, start = 1;
  if (noHeader) { idx = {}; cols.forEach(function (c, i) { idx[i] = c; }); unknown = []; start = 0; }   // dán không có dòng tiêu đề: theo thứ tự cột của file mẫu
  var rows = table.slice(start).map(function (r, k) {
    var o = { __line: k + start + 1 };
    Object.keys(idx).forEach(function (i) {
      var c = idx[i], v = r[i];
      if (v === undefined || v === null) v = '';
      if (c.type === 'time' && typeof v === 'number') { var mins = Math.round((v % 1) * 1440); v = pad(Math.floor(mins / 60) % 24) + ':' + pad(mins % 60); }
      else if (c.type === 'date' && typeof v === 'number') {
        var xd = new Date(Math.round((v - 25569) * 86400 * 1000));
        v = xd.getUTCFullYear() + '-' + pad(xd.getUTCMonth() + 1) + '-' + pad(xd.getUTCDate());
      }
      else if (c.type === 'date') {
        var ds = String(v).trim(), dm = ds.match(/^(\d{1,2})[\/\-](\d{1,2})[\/\-](\d{4})$/);
        v = dm ? (dm[3] + '-' + pad(+dm[2]) + '-' + pad(+dm[1])) : ds.slice(0, 10);
      }
      else if (c.type === 'bool') { var s = norm(v); v = ['1', 'true', 'x', 'có', 'co', 'yes', 'y', '✓', 'bật', 'on'].indexOf(s) >= 0; }
      else v = typeof v === 'number' ? String(v) : String(v).trim();
      o[c.name] = v;
    });
    return o;
  });
  return { rows: rows, unknown: unknown, noHeader: noHeader };
}

/** Ô icon trong bảng danh mục: icon + tên. */
function iconCell(v) { return v ? h('span', { class: 'icell' }, [tiIcon(v), h('small', { text: v })]) : ''; }
/** Sửa danh sách Tags của cấu hình máy dạng bảng (26/11/2026). ta = ô JSON; Lưu = ghi lại JSON (mỗi tag 1 dòng), giữ nguyên khóa khác. */
var TAG_COLS = [['Name', 'Tên', 'text', 150], ['Source', 'Nguồn', ['Pmc', 'Macro', 'Param'], 70], ['Area', 'Vùng', 'text', 44], ['Address', 'Địa chỉ', 'int', 70],
  ['Bit', 'Bit', 'int', 44], ['DataType', 'Kiểu', ['Byte', 'Word', 'UWord', 'Long', 'Float', 'Double', 'MsSec'], 80], ['Scale', 'Hệ số', 'num', 110],
  ['Offset', 'Cộng thêm', 'num', 90], ['Round', 'Làm tròn', 'int', 60], ['Kind', 'Nhóm', ['Process', 'Setpoint', 'Monitor'], 90]];
var TAG_COLS_SUMI = [['Name', 'Tên', 'text', 150], ['Code', 'Mã cột', 'text', 70], ['Scale', 'Hệ số', 'num', 90], ['Offset', 'Cộng thêm', 'num', 80],
  ['Unit', 'Đơn vị', 'text', 60], ['Kind', 'Nhóm', ['Process', 'Monitor'], 90], ['Desc', 'Mô tả', 'text', 300]];
function tagEditor(ta) {
  var cfg;
  try { cfg = ta.value.trim() ? JSON.parse(ta.value) : {}; } catch (e) { toast('JSON đang sai cú pháp, sửa trước khi mở bảng: ' + e.message, true); return; }
  if (!cfg || typeof cfg !== 'object' || Array.isArray(cfg)) { toast('Cấu hình phải là đối tượng JSON { … }.', true); return; }
  var rows = (Array.isArray(cfg.Tags) ? cfg.Tags : []).map(function (t) { return Object.assign({}, t); });
  // Sumitomo (iii-System): tag ánh xạ theo MÃ cột của record SHOT (C300, T300…), không có địa chỉ PMC
  var sumi = rows.some(function (t) { return t.Code !== undefined; }) || 'SyncPollMs' in cfg, COLS = sumi ? TAG_COLS_SUMI : TAG_COLS;
  var q = h('input', { type: 'search', placeholder: 'Tìm tên / địa chỉ…', style: 'width:220px' }), cnt = h('span', { class: 'hint' });
  var wrap = h('div', { class: 'tagwrap' }), err = h('div', { class: 'err' });
  function cell(r, c) {
    var k = c[0], v = r[k] === undefined || r[k] === null ? '' : r[k], el;
    if (Array.isArray(c[2])) {
      el = sel([{ id: '', name: '' }].concat(c[2].map(function (o) { return { id: o, name: o }; })), String(v));
      el.addEventListener('change', function () { if (el.value === '') delete r[k]; else r[k] = el.value; check(); });
    } else {
      el = h('input', { type: 'text', value: String(v), inputmode: c[2] === 'text' ? null : 'decimal', style: 'width:' + c[3] + 'px' });
      el.addEventListener('input', function () {
        var x = el.value.trim();
        if (x === '') delete r[k];
        else if (c[2] === 'text') r[k] = k === 'Area' ? x.toUpperCase() : x;
        else { var n = Number(x.replace(',', '.')); r[k] = isNaN(n) ? x : (c[2] === 'int' ? Math.round(n) : n); }
        check();
      });
    }
    return h('td', null, el);
  }
  function draw() {
    var ws = words(q.value), body = h('tbody'), shown = 0;
    rows.forEach(function (r, i) {
      if (ws.length && !hasWords([r.Name, sumi ? r.Code : (r.Area || 'D') + r.Address, r.Kind, r.Desc].join(' '), ws)) return;
      shown++;
      var tr = h('tr', { 'data-i': i }, [h('td', { class: 'num', text: String(i + 1) })].concat(COLS.map(function (c) { return cell(r, c); })).concat([
        h('td', null, btn('', function () { rows.splice(i, 1); draw(); }, 'danger', 'trash'))]));
      body.appendChild(tr);
    });
    clear(wrap).appendChild(h('table', { class: 'grid tagtbl' }, [h('thead', null, h('tr', null, [h('th', { text: '#' })].concat(COLS.map(function (c) { return h('th', { text: c[1] }); })).concat([h('th')]))), body]));
    cnt.textContent = (ws.length ? shown + ' / ' : '') + rows.length + ' tag';
    check();
  }
  /** Tô đỏ tag trùng tên / trùng địa chỉ PMC (giống kiểm tra trên máy chủ). */
  function check() {
    var names = {}, addr = {}, bad = {}, msgs = [];
    rows.forEach(function (r, i) {
      var n = String(r.Name || '').trim().toLowerCase();
      if (!n) { bad[i] = 1; msgs.push('dòng ' + (i + 1) + ' chưa có tên'); }
      else if (names[n] !== undefined) { bad[i] = bad[names[n]] = 1; msgs.push('trùng tên ' + r.Name); } else names[n] = i;
      if (sumi ? r.Code !== undefined && r.Code !== '' : r.Address !== undefined && (!r.Source || r.Source === 'Pmc')) {
        var a = sumi ? 'mã ' + String(r.Code).toUpperCase() : String(r.Area || 'D').toUpperCase() + r.Address + (r.Bit === undefined || r.Bit === -1 ? '' : '.' + r.Bit);
        if (addr[a] !== undefined) { bad[i] = bad[addr[a]] = 1; msgs.push(r.Name + ' trùng ' + (sumi ? '' : 'địa chỉ ') + a); } else addr[a] = i;
      }
    });
    wrap.querySelectorAll('tr[data-i]').forEach(function (tr) { tr.classList.toggle('bad', !!bad[tr.getAttribute('data-i')]); });
    err.textContent = msgs.length ? msgs.slice(0, 5).join(' · ') + (msgs.length > 5 ? ' …' : '') : '';
    return !msgs.length;
  }
  q.addEventListener('input', draw);
  function save() {
    if (!check()) { toast('Còn tag trùng / thiếu tên – đã tô đỏ.', true); return; }
    cfg.Tags = rows;
    var keys = Object.keys(cfg);
    ta.value = '{\n' + keys.map(function (k) {
      var v = cfg[k];
      if (k === 'Tags') return '  "Tags": [\n' + v.map(function (t) {
        return '    { ' + Object.keys(t).map(function (x) { return JSON.stringify(x) + ': ' + JSON.stringify(t[x]); }).join(', ') + ' }';
      }).join(',\n') + '\n  ]';
      return '  ' + JSON.stringify(k) + ': ' + JSON.stringify(v);
    }).join(',\n') + '\n}';
    ta.dispatchEvent(new Event('input'));
    ov.remove(); toast('Đã cập nhật ' + rows.length + ' tag vào ô cấu hình – bấm Lưu để ghi.');
  }
  var ov = h('div', { class: 'overlay' }, h('div', { class: 'dialog wide tagdlg' }, [h('h3', { text: 'Bảng tag – ' + rows.length + ' tag' }),
    h('div', { class: 'body' }, [h('div', { class: 'bar' }, [q, cnt, btn('Thêm tag', function () {
      var last = rows[rows.length - 1] || {};
      rows.push(sumi ? { Name: '', Code: '', Kind: 'Process' } : { Name: '', Source: 'Pmc', Area: last.Area || 'D', Address: (Number(last.Address) || 0) + 4, DataType: last.DataType || 'Long', Kind: 'Setpoint' });
      q.value = ''; draw(); var tr = wrap.querySelector('tr[data-i="' + (rows.length - 1) + '"]'); if (tr) { tr.scrollIntoView({ block: 'center' }); tr.querySelector('input').focus(); }
    }, '', 'plus')]),
      h('div', { class: 'note', text: sumi ? 'Máy Sumitomo gửi mỗi shot 1 chuỗi giá trị đo thực tế; Mã cột = mã trong danh sách cột máy gửi (C300 bộ đếm, T300 chu kỳ…). Giá trị = số máy gửi × Hệ số + Cộng thêm.'
        : 'Hệ số: giá trị = số đọc × Hệ số + Cộng thêm. Nhóm Process đọc mỗi chu kỳ; Setpoint / Monitor đọc 5 giây một lần. Để trống = mặc định.' }), wrap]), err,
    h('div', { class: 'foot' }, [btn('Hủy', function () { ov.remove(); }), btn('Xong', save, 'primary')])]));
  document.body.appendChild(ov);
  draw();
}

function pageCatalog(page, params) {
  var CAT_GROUPS = [
    { id: 'equip', name: 'Máy & khuôn', tabs: [['machine', 'Máy'], ['machinetemplate', 'Mẫu cấu hình máy'], ['mold', 'Khuôn']].concat(canView(pageById('progress')) ? [['planmatch', 'Ghép khuôn']] : []) },
    { id: 'people', name: 'Ca & nhân sự', tabs: [['shift', 'Ca'], ['shiftbreak', 'Giờ nghỉ'], ['workcalendar', 'Lịch sản xuất'], ['crew', 'Tổ / kíp'], ['employee', 'Nhân viên'], ['crewroster', 'Lịch chuyển ca']] },
    { id: 'stop', name: 'Dừng máy & chất lượng', tabs: [['stopreason', 'Lý do dừng'], ['stopreasonl2', 'Lý do dừng cấp 2'], ['dtnote', 'Ghi chú nhanh (dừng máy)'], ['defecttype', 'Loại lỗi đúc'], ['rejectkind', 'Loại phế']] },
    { id: 'param', name: 'Thông số', tabs: [['paramlabel', 'Tên thông số'], ['paramgroup', 'Nhóm thông số']] }
  ];   // workcalendar: SQL 53 (29/11/2026); crew/employee/crewroster: SQL 87 (08/12/2026)
  var TABLES = [];
  CAT_GROUPS.forEach(function (g) { TABLES = TABLES.concat(g.tabs); });
  function groupOf(id) {
    for (var i = 0; i < CAT_GROUPS.length; i++) {
      if (CAT_GROUPS[i].tabs.some(function (t) { return t[0] === id; })) return CAT_GROUPS[i].id;
    }
    return 'equip';
  }
  var cur = (params && params.tab && TABLES.some(function (t) { return t[0] === params.tab; })) ? params.tab : 'machine';
  var matchQ = params && params.q ? String(params.q) : '', tabStop = null;
  var grpBar = h('div', { class: 'csseg', style: 'margin-bottom:8px;flex-wrap:wrap;max-width:100%' });
  CAT_GROUPS.forEach(function (g) {
    grpBar.appendChild(h('button', {
      text: g.name, 'data-g': g.id,
      onclick: function () { if (groupOf(cur) !== g.id) { cur = g.tabs[0][0]; catQ.value = ''; load(); } }
    }));
  });
  var tabs = h('div', { class: 'tabs' }), body = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
  CAT_GROUPS.forEach(function (g) {
    g.tabs.forEach(function (t) {
      tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], 'data-g': g.id, onclick: function () { if (cur !== t[0]) catQ.value = ''; cur = t[0]; load(); } }));
    });
  });
  // ô tìm (19/11/2026): lọc theo mọi cột, nhiều từ, không dấu – vd. "seowon pogo" ra khuôn của khách SEOWON có chữ POGO
  var catQ = h('input', { type: 'search', style: 'width:280px' }), catN = h('span', { class: 'hint' });
  page.appendChild(grpBar); page.appendChild(tabs); page.appendChild(body);

  function isCrewCol(name) { return (cur === 'employee' && name === 'CrewCode') || (cur === 'crewroster' && (name === 'DayCrew' || name === 'NightCrew')); }
  function crewText(v) { return !v ? '' : (state._crewMap && state._crewMap[v]) || v; }
  function crewOptName(o) { return (state._crewMap && state._crewMap[o]) ? state._crewMap[o] + ' (' + o + ')' : o; }
  /** Lựa chọn của cột select; cột không bắt buộc có thêm dòng trống (vd. Mẫu cấu hình = không dùng mẫu). */
  function selOpts(c) { return (c.required ? [] : [{ id: '', name: '(không chọn)' }]).concat((c.options || []).map(function (o) { return { id: o, name: isCrewCol(c.name) ? crewOptName(o) : o }; })); }
  /** Danh sách chọn ca cho tab Lịch sản xuất (trống = cả ngày). */
  function wcShiftOpts() {
    return [{ id: '', name: 'Cả ngày (mọi ca)' }].concat((state.lookups && state.lookups.shifts || []).map(function (x) {
      return { id: String(x.id), name: x.name + ' (' + x.s + '–' + x.e + ')' };
    }));
  }
  function wcShiftText(v) {
    if (v === null || v === undefined || v === '') return 'Cả ngày';
    var sh = (state.lookups && state.lookups.shifts || []).filter(function (x) { return String(x.id) === String(v); })[0];
    return sh ? sh.name + ' (' + sh.s + '–' + sh.e + ')' : 'Ca ' + v;
  }
  function fmtDateWd(v) {
    if (!v) return '';
    var s = String(v).slice(0, 10), p = s.split('-');
    if (p.length !== 3) return fmtD(v);
    var wd = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'][new Date(+p[0], +p[1] - 1, +p[2]).getDay()];
    return p[2] + '/' + p[1] + '/' + p[0] + ' (' + wd + ')';
  }
  /** Cột nhập được (bỏ ID tự tăng). */
  function editCols(meta) { return meta.columns.filter(function (c) { return !c.readonly && !(meta.identity && c.name === meta.key); }); }

  /** row = null: thêm mới · row + copy: thêm mới từ bản sao của dòng đã có · row: sửa dòng đó. */
  function edit(meta, row, copy, more) {
    more = more || {};
    var isNew = !row || copy, uniq = meta.unique || [];
    var fields = editCols(meta).map(function (c) {
      var v = row ? row[c.name] : (c.type === 'bool' ? c.name !== 'IsPlanned' && c.name !== 'NoCounter' : c.type === 'date' ? dateInput(new Date()) : c.name === 'SortOrder' ? 0 : c.name === 'Cavity' ? 1 : c.name === 'Brand' ? 'FANUC' : '');
      if (c.type === 'date' && v) v = String(v).slice(0, 10);
      if (copy) {
        if (uniq.indexOf(c.name) >= 0 && !(cur === 'shiftbreak') && !(cur === 'workcalendar' && c.name === 'ShiftId')) v = '';   // mã / ngày phải nhập mới
        if (cur === 'mold' && (c.name === 'MoldNo' || c.name === 'Code' || c.name === 'AssetCode')) v = '';   // khuôn: nhập số # mới, mã tự tạo, mã tài sản riêng
        if (cur === 'machine' && (c.name === 'IpAddress')) v = '';
        if (cur === 'machine' && c.name === 'Enabled') v = false;                              // máy mới: bật thu thập sau khi kiểm tra
        if (cur === 'employee' && c.name === 'UserName') v = '';
      }
      var isWcShift = cur === 'workcalendar' && c.name === 'ShiftId';
      return { name: c.name, label: c.label + (c.required ? ' *' : ''), type: isWcShift ? 'select' : (c.type === 'text' ? 'text' : c.type),
        value: isWcShift ? (v === null || v === undefined ? '' : String(v)) : v, placeholder: c.hint || null, hint: c.hint || null,
        options: isWcShift ? wcShiftOpts() : (c.type === 'select' ? selOpts(c) : null), tags: cur === 'machinetemplate' && c.name === 'ConfigJson',
        readonly: !isNew && !meta.identity && c.name === meta.key };
    });
    var lab = row ? (cur === 'workcalendar' ? fmtDateWd(row.WorkDate) : cur === 'crewroster' ? fmtDateWd(row.FromDate) : (row.Code || row.Name || row[meta.columns[0].name])) : '';
    dialog((more.step ? '(' + more.step + ') ' : '') + (copy ? 'Thêm từ bản sao "' + lab + '" – ' : isNew ? 'Thêm – ' : 'Sửa – ') + meta.title, fields, function (v) {
      return api('POST', '/api/catalog/' + cur, { key: isNew ? null : String(row[meta.key]), values: v }).then(function () {
        if (!isNew) flashKeys.add(String(row[meta.key]));
        toast((isNew ? 'Đã thêm.' : 'Đã lưu.') + (cur === 'machine' || cur === 'machinetemplate' ? ' Dịch vụ thu thập tự áp dụng trong vòng 1 phút.' : cur === 'workcalendar' ? ' Đã tính lại OEE.' : '')); load(); refreshLookups();
        if (more.onDone) setTimeout(more.onDone, 0);
      });
    }, { wide: cur === 'machine' || cur === 'machinetemplate', okText: more.step ? 'Lưu & tiếp' : null,
         note: copy ? 'Đã chép giá trị của dòng cũ – nhập mã mới' + (cur === 'mold' ? ' (Số # khuôn; mã khuôn và mã tài sản để trống / nhập mới)' : cur === 'machine' ? ', IP; "Bật thu thập" đang tắt' : '') + ' rồi bấm Lưu.' + (more.step ? ' Hủy = dừng sao chép các dòng còn lại.' : '') : null });
  }
  function refreshLookups() { api('GET', '/api/lookups').then(function (l) { state.lookups = l; applyParamCatalog(l); }, function () { }); }

  // ---- file mẫu / xuất ra Excel
  var FILENAME = { machine: 'May', machinetemplate: 'MauCauHinhMay', mold: 'Khuon', shift: 'Ca', shiftbreak: 'GioNghi', workcalendar: 'LichSanXuat', crew: 'ToKip', employee: 'NhanVien', crewroster: 'LichChuyenCa', stopreason: 'LyDoDung', stopreasonl2: 'LyDoDungCap2', defecttype: 'LoaiLoiDuc', shotreason: 'LyDoLechSoDem', dtnote: 'GhiChuNhanhDungMay', paramlabel: 'TenThongSo', paramgroup: 'NhomThongSo', rejectkind: 'LoaiPhe' };
  /** hints = true: file mẫu – tiêu đề kèm ghi chú cách nhập trong ngoặc, vd. "Mã khuôn (để trống = tự tạo Model-Item#Số)". */
  function sheetOf(meta, rows, hints) {
    var cols = editCols(meta);
    var data = [cols.map(function (c) { return c.label + (hints && c.hint ? ' (' + c.hint + ')' : '') + (c.required ? ' *' : ''); })].concat((rows || []).map(function (r) {
      return cols.map(function (c) { var v = r[c.name]; return c.type === 'bool' ? (v ? 1 : 0) : c.type === 'date' ? (v ? String(v).slice(0, 10) : '') : v; });
    }));
    var widths = cols.map(function (c, i) { return c.type === 'json' ? 60 : Math.max(12, Math.min(hints ? 48 : 40, String(data[0][i]).length + 2)); });
    return makeXlsx(meta.title, hints ? data : [exportInfoRow()].concat(data), widths, hints ? undefined : { hdr: 1 });
  }
  /** Dòng đầu file xuất: thời gian xuất + người xuất (28/11/2026). */
  function pad2(n) { return (n < 10 ? '0' : '') + n; }
  function stamp(d) { return d.getFullYear() + pad2(d.getMonth() + 1) + pad2(d.getDate()) + '_' + pad2(d.getHours()) + pad2(d.getMinutes()) + pad2(d.getSeconds()); }
  function exportInfoRow() {
    var d = new Date(), u = state.user || {};
    return ['Xuất lúc ' + pad2(d.getDate()) + '/' + pad2(d.getMonth() + 1) + '/' + d.getFullYear() + ' ' + pad2(d.getHours()) + ':' + pad2(d.getMinutes()) + ':' + pad2(d.getSeconds()) + ' – người xuất: ' + (u.fullName || u.FullName || u.userName || u.UserName || '?')];
  }
  function template(meta) { download(sheetOf(meta, [], true), 'Mau_' + FILENAME[cur] + '.xlsx'); toast('Đã tải file mẫu. Ghi chú cách nhập nằm trong ngoặc ở dòng tiêu đề; cột có dấu * là bắt buộc; ô Đúng/Sai ghi 1 hoặc 0.'); }
  /** Tem QR theo danh mục (19/11/2026): Máy – nội dung QR = mã máy; Khuôn – nội dung QR = mã tài sản (web quét để chọn khuôn). */
  var QRSPEC = {
    machine: { what: 'máy', where: 'máy', val: function (r) { return r.Code; }, l1: function (r) { return r.Name; }, l2: function () { return ''; } },
    mold: { what: 'khuôn', where: 'khuôn', val: function (r) { return r.AssetCode; },
      l1: function (r) { return [r.Model, r.Item].filter(Boolean).join(' / ') + (r.MoldNo ? ' #' + r.MoldNo : ''); }, l2: function (r) { return String(r.ProductName || '').split('|')[0].trim(); } }
  };
  function qrLabel(sp, r, px) { return machineLabel(sp.val(r), sp.l1(r), px, sp.l2(r)); }
  function exportAll(meta) {
    var sp = QRSPEC[cur];
    var fname = 'DanhMuc_' + FILENAME[cur] + '_' + stamp(new Date()) + '.xlsx';
    try { exportAll2(meta, sp, fname); } catch (e) { toast('Xuất Excel lỗi: ' + (e && e.message || e), true); }
  }
  function exportAll2(meta, sp, fname) {
    if (!sp) { download(sheetOf(meta, meta.rows), fname); return; }
    // thêm cột "Nội dung QR" và "Tem QR" (ảnh tem in dán, ~3,2 cm)
    var cols = editCols(meta), qc = cols.length, imgs = [], hts = {}, n = 0;
    var data = [exportInfoRow(), cols.map(function (c) { return c.label + (c.required ? ' *' : ''); }).concat(['Nội dung QR', 'Tem QR (in dán lên ' + sp.where + ')'])].concat(meta.rows.map(function (r, i) {
      var v = sp.val(r);
      if (v) {
        try {                                                          // 1 khuôn lỗi QR (mã quá dài…) không làm hỏng cả file
          var lab = qrLabel(sp, r, 4), w = 120, hh = Math.round(w * lab.height / lab.width);
          imgs.push({ row: i + 2, col: qc + 1, png: canvasPng(lab), w: w, h: hh }); hts[i + 2] = Math.ceil((hh + 8) * 0.75); n++;
        } catch (e) { }
      }
      return cols.map(function (c) { var x = r[c.name]; return c.type === 'bool' ? (x ? 1 : 0) : (x !== null && typeof x === 'object' ? String(x) : x); }).concat([v || '', '']);
    }));
    var widths = cols.map(function (c) { return c.type === 'json' ? 60 : Math.max(12, Math.min(40, c.label.length + 4)); }).concat([14, 20]);
    download(makeXlsx(meta.title, data, widths, { images: imgs, rowHeights: hts, hdr: 1 }), fname);
    toast('Đã xuất Excel kèm tem QR (' + n + ' / ' + meta.rows.length + ' ' + sp.what + ') – in trang tính rồi cắt dán (hoặc dùng nút "In tem QR").');
  }
  function downloadFiles(files) {
    files.forEach(function (f, i) { setTimeout(function () { download(f, f.name); }, i * 300); });
    toast('Đã tải ' + files.length + ' ảnh tem – mở iPrint&Label, chọn ảnh để in (băng 36 mm).');
  }
  function shareTape(sp, list, dlOnly) {
    var files = [];
    list.forEach(function (r) {
      try {
        var c = tapeLabel(sp.val(r), sp.l1(r), sp.l2(r));
        var safe = String(sp.val(r)).replace(/[^\w\-]+/g, '_');
        files.push(new File([canvasPng(c)], 'Tem_' + safe + '.png', { type: 'image/png' }));
      } catch (e) { }
    });
    if (!files.length) { toast('Không tạo được tem.', true); return; }
    if (!dlOnly && navigator.canShare && navigator.canShare({ files: files })) {
      return navigator.share({ files: files, title: 'Tem QR' }).then(function () {
        toast('Đã gửi ' + files.length + ' tem sang ứng dụng in.');
      }, function (e) {
        if (e && e.name === 'AbortError') return;
        downloadFiles(files);
      });
    }
    downloadFiles(files);
  }
  /** In tem QR: rows = dòng đã tích (không tích = tất cả). */
  function printQr(rows) {
    var sp = QRSPEC[cur], ok = rows.filter(function (r) { return sp.val(r); });
    if (!ok.length) { toast('Không có ' + sp.what + ' nào có mã QR' + (cur === 'mold' ? ' (mã tài sản)' : '') + '.', true); return; }
    var defMode = window.matchMedia && matchMedia('(max-width: 900px)').matches ? 'tape' : 'a4';
    dialog('In tem QR ' + sp.what + ' (' + ok.length + ' ' + sp.what + ')', [
      { name: 'mode', label: 'Máy in', type: 'select', options: [{ id: 'tape', name: 'Máy in nhãn 36 mm (iPrint&Label) – chia sẻ' }, { id: 'tapedl', name: 'Máy in nhãn 36 mm – tải ảnh PNG' }, { id: 'a4', name: 'Máy in thường (A4)' }], value: defMode },
      { name: 'size', label: 'Cỡ tem', type: 'select', options: [{ id: '30', name: '3 cm' }, { id: '40', name: '4 cm' }, { id: '50', name: '5 cm' }, { id: '60', name: '6 cm' }, { id: '80', name: '8 cm' }], value: cur === 'mold' ? '40' : '50' },
      { name: 'copies', label: 'Số tem mỗi ' + sp.what, type: 'select', options: [1, 2, 3, 4].map(function (n) { return { id: String(n), name: String(n) }; }), value: '1' }],
      function (v) {
        if (v.mode === 'tape') return shareTape(sp, ok);
        if (v.mode === 'tapedl') return shareTape(sp, ok, true);
        var sheet = h('div', { class: 'printsheet' }), mm = Number(v.size);
        ok.forEach(function (r) {
          var src = qrLabel(sp, r, 10).toDataURL('image/png');
          for (var k = 0; k < Number(v.copies); k++) sheet.appendChild(h('img', { src: src, alt: sp.val(r), style: 'width:' + mm + 'mm' }));
        });
        document.body.appendChild(sheet); document.body.classList.add('printing');
        function done() { document.body.classList.remove('printing'); sheet.remove(); window.removeEventListener('afterprint', done); }
        window.addEventListener('afterprint', done);
        setTimeout(function () { window.print(); setTimeout(done, 60000); }, 300);
      }, { note: rows.length > ok.length ? 'Bỏ qua ' + (rows.length - ok.length) + ' ' + sp.what + ' chưa có mã.' : null, okText: 'In' });
  }

  // ---- nhập nhiều dòng: file .xlsx / .csv hoặc dán từ Excel. Chỉ thêm mới, dòng trùng bỏ qua.
  function importDlg(meta) {
    var cols = editCols(meta), parsed = null;
    var file = h('input', { type: 'file', accept: '.xlsx,.csv,.txt' });
    var paste = h('textarea', { spellcheck: 'false', placeholder: 'Hoặc copy vùng ô trong Excel (gồm dòng tiêu đề như file mẫu) rồi dán (Ctrl+V) vào đây…', style: 'height:130px;width:100%;white-space:pre' });
    var info = h('div', { class: 'note' }), prev = h('div', { style: 'max-height:300px;overflow:auto' }), err = h('div', { class: 'err' });
    var ok = btn('Thêm vào danh mục', run, 'primary'); ok.disabled = true;
    var close = function () { ov.remove(); };
    var dlg = h('div', { class: 'dialog wide' }, [h('h3', { text: 'Nhập nhiều dòng – ' + meta.title }), h('div', { class: 'body' }, [
      h('div', { class: 'row' }, [h('label', { text: 'File' }), file, btn('Tải file mẫu', function () { template(meta); })]), paste, info, prev]), err,
      h('div', { class: 'foot' }, [btn('Đóng', close), ok])]);
    var ov = h('div', { class: 'overlay' }, dlg); document.body.appendChild(ov);

    function show(table) {
      var m = mapCatalogRows(meta, cols, table);
      parsed = m.rows; clear(prev); err.textContent = '';
      var miss = cols.filter(function (c) { return c.required && c.type !== 'bool' && parsed.some(function (r) { return !r[c.name] && r[c.name] !== false; }); }).map(function (c) { return c.label; });
      info.textContent = parsed.length + ' dòng dữ liệu' + (m.noHeader ? ' · không thấy dòng tiêu đề → đọc theo thứ tự cột của file mẫu' : '')
        + (m.unknown.length ? ' · bỏ qua cột không nhận ra: ' + m.unknown.join(', ') : '') + (miss.length ? ' · có dòng thiếu: ' + miss.join(', ') : '');
      if (parsed.length) prev.appendChild(grid(parsed, [{ key: '__line', label: 'Dòng', num: true }].concat(cols.map(function (c) {
        return { key: c.name, label: c.label, fmt: c.type === 'icon' ? iconCell : c.type === 'bool' ? function (v) { return v ? '✓' : ''; } : c.type === 'json' ? function (v) { return v ? String(v).slice(0, 40) + (String(v).length > 40 ? '…' : '') : ''; } : null };
      })), { limit: 300 }));
      ok.disabled = !parsed.length; ok.textContent = 'Thêm ' + parsed.length + ' dòng vào danh mục';
    }
    file.addEventListener('change', function () {
      var f = file.files[0]; if (!f) return;
      paste.value = ''; info.textContent = 'Đang đọc ' + f.name + '…';
      var p = /\.xlsx$/i.test(f.name) ? f.arrayBuffer().then(readXlsx)
        : f.arrayBuffer().then(function (b) {
          var t; try { t = new TextDecoder('utf-8', { fatal: true }).decode(b); } catch (e) { t = new TextDecoder('windows-1258').decode(b); }   // CSV không phải UTF-8: Excel lưu mã Windows
          return parseDelimited(t);
        });
      p.then(show, function (e) { info.textContent = ''; err.textContent = 'Không đọc được file: ' + e.message; });
    });
    var tmr; paste.addEventListener('input', function () { clearTimeout(tmr); tmr = setTimeout(function () { if (paste.value.trim()) { file.value = ''; show(parseDelimited(paste.value)); } }, 300); });

    function run() {
      if (!parsed || !parsed.length) return;
      ok.disabled = true; err.textContent = ''; info.textContent = 'Đang thêm ' + parsed.length + ' dòng…';
      api('POST', '/api/catalog/' + cur + '/import', { rows: parsed }).then(function (r) {
        info.textContent = 'Đã thêm ' + r.added.length + ' dòng · bỏ qua ' + r.skipped.length + ' dòng trùng · ' + r.errors.length + ' dòng lỗi.';
        var res = r.skipped.map(function (x) { x.kq = 'Bỏ qua (trùng)'; return x; }).concat(r.errors.map(function (x) { x.kq = 'LỖI'; return x; }))
          .sort(function (a, b) { return a.line - b.line; });
        clear(prev);
        if (res.length) prev.appendChild(grid(res, [{ key: 'line', label: 'Dòng', num: true }, { key: 'label', label: 'Mã' }, { key: 'kq', label: 'Kết quả', cls: function (v) { return v === 'LỖI' ? 'bad' : ''; } },
          { key: 'message', label: 'Chi tiết', wrap: true }]));
        parsed = null; ok.textContent = 'Đã xong'; file.value = ''; paste.value = '';
        toast('Đã thêm ' + r.added.length + ' dòng' + (r.skipped.length ? ', bỏ qua ' + r.skipped.length + ' dòng trùng' : '') + (r.errors.length ? ', ' + r.errors.length + ' dòng lỗi' : '') + '.', r.errors.length > 0);
        load(); refreshLookups();
      }, function (e) { info.textContent = ''; err.textContent = e.message; ok.disabled = false; });
    }
  }

  // ---- thao tác nhiều dòng kiểu Ecount: tích ô đầu dòng → Sửa / Sao chép / Xóa cho tất cả dòng đã chọn (19/11/2026)
  var selKeys = new Set(), flashKeys = new Set(), lastTab = null;
  function keyOf(meta, r) { return String(r[meta.key]); }
  function labelOf(meta, r) { return cur === 'workcalendar' ? fmtDateWd(r.WorkDate) : cur === 'crewroster' ? fmtDateWd(r.FromDate) : (r.Code || r.Name || r[meta.columns[0].name]); }
  /** Sửa nhiều dòng cùng lúc: chọn cột muốn đổi (tích "Đổi"), nhập giá trị mới → áp cho mọi dòng đã chọn; cột không tích giữ nguyên từng dòng. */
  function bulkEdit(meta, rows) {
    var skip = (meta.unique || []).concat([meta.key], cur === 'mold' ? ['MoldNo', 'Code', 'AssetCode'] : cur === 'machine' ? ['IpAddress'] : []);
    var cols = editCols(meta).filter(function (c) { return skip.indexOf(c.name) < 0; });
    var use = {}, inp = {}, err = h('div', { class: 'err' }), bodyEl = h('div', { class: 'body' });
    bodyEl.appendChild(h('div', { class: 'note', text: 'Áp cho ' + rows.length + ' dòng: ' + rows.slice(0, 8).map(function (r) { return labelOf(meta, r); }).join(', ') + (rows.length > 8 ? '…' : '') +
      '. Tích "Đổi" ở cột muốn sửa rồi nhập giá trị mới; cột không tích giữ nguyên từng dòng. Mã / số riêng của từng dòng sửa từng dòng một.' }));
    cols.forEach(function (c) {
      var first = rows[0][c.name], same = rows.every(function (r) { return String(r[c.name]) === String(first); });
      var firstVal = c.type === 'date' && first ? String(first).slice(0, 10) : first;
      var i = c.type === 'select' ? sel(selOpts(c), same ? first : (c.required ? null : ''))
        : c.type === 'icon' ? iconInput(same ? first : '')
        : c.type === 'bool' ? h('input', { type: 'checkbox', checked: same && !!first })
        : c.type === 'json' ? h('textarea', { spellcheck: 'false', value: same && first ? first : '' })
        : NUMK[c.type] ? numInput(c.type, { value: same && first !== null && first !== undefined ? first : '', placeholder: same ? '' : '(các dòng khác nhau)' })
        : h('input', { type: c.type === 'time' ? 'time' : c.type === 'date' ? 'date' : 'text', value: same && firstVal !== null && firstVal !== undefined ? firstVal : '', placeholder: same ? '' : '(các dòng khác nhau)' });
      var u = h('input', { type: 'checkbox', title: 'Đổi cột này cho mọi dòng đã chọn' });
      i.addEventListener('input', function () { u.checked = true; }); i.addEventListener('change', function () { u.checked = true; });
      use[c.name] = u; inp[c.name] = i;
      bodyEl.appendChild(h('div', { class: 'row bulkrow' }, [h('label', { class: 'bulkuse' }, [u, ' Đổi']), h('label', { text: c.label + (c.required ? ' *' : '') }), i]));
    });
    var ok = btn('Lưu ' + rows.length + ' dòng', save, 'primary');
    var ov = h('div', { class: 'overlay' }, h('div', { class: 'dialog wide' }, [h('h3', { text: 'Sửa ' + rows.length + ' dòng – ' + meta.title }), bodyEl, err,
      h('div', { class: 'foot' }, [btn('Hủy', function () { ov.remove(); }), ok])]));
    document.body.appendChild(ov);
    function save() {
      var ch = {}; cols.forEach(function (c) { if (use[c.name].checked) ch[c.name] = c.type === 'bool' ? inp[c.name].checked : NUMK[c.type] ? numVal(inp[c.name].value, c.type) : inp[c.name].value; });
      if (!Object.keys(ch).length) { err.textContent = 'Chưa tích "Đổi" ở cột nào.'; return; }
      ok.disabled = true; err.textContent = '';
      runEach(rows, function (r) {
        var v = {}; meta.columns.forEach(function (c) { v[c.name] = r[c.name]; });
        Object.keys(ch).forEach(function (k) { v[k] = ch[k]; });
        return api('POST', '/api/catalog/' + cur, { key: keyOf(meta, r), values: v });
      }, 'Sửa').then(function (res) {
        ok.disabled = false;
        res.done.forEach(function (r) { flashKeys.add(keyOf(meta, r)); });
        if (!res.errors.length) ov.remove(); else err.textContent = res.errors.length + ' dòng lỗi – xem thông báo.';
        load(); refreshLookups();
      });
    }
  }
  /** Chạy lần lượt cho từng dòng; trả {done, errors}. Lỗi từng dòng không dừng các dòng khác. */
  function runEach(rows, fn, verb) {
    var done = [], errors = [];
    return rows.reduce(function (p, r) {
      return p.then(function () { return fn(r).then(function () { done.push(r); }, function (e) { errors.push({ r: r, m: e.message }); }); });
    }, Promise.resolve()).then(function () {
      var meta = state._catMeta;
      if (errors.length) toast(verb + ' xong ' + done.length + ' dòng, LỖI ' + errors.length + ' dòng: ' + errors.slice(0, 4).map(function (x) { return labelOf(meta, x.r) + ' – ' + x.m; }).join(' · ') + (errors.length > 4 ? ' …' : ''), true);
      else toast(verb + ' xong ' + done.length + ' dòng.');
      return { done: done, errors: errors };
    });
  }
  function bulkDelete(meta, rows) {
    var names = rows.slice(0, 10).map(function (r) { return '• ' + labelOf(meta, r); }).join('\n') + (rows.length > 10 ? '\n… và ' + (rows.length - 10) + ' dòng khác' : '');
    confirmDlg('Xóa ' + rows.length + ' dòng khỏi danh mục ' + meta.title + '?\n' + names + '\n\nKhông hoàn tác được. Dòng đang được dữ liệu khác dùng sẽ không xóa được (ngừng sử dụng thay vì xóa).').then(function (ok) {
      if (!ok) return;
      runEach(rows, function (r) { return api('DELETE', '/api/catalog/' + cur + '/' + encodeURIComponent(r[meta.key])); }, 'Xóa').then(function (res) {
        res.done.forEach(function (r) { selKeys.delete(keyOf(meta, r)); });
        load(); refreshLookups();
      });
    });
  }
  /** Sao chép nhiều dòng: mở lần lượt hộp "Thêm từ bản sao" cho từng dòng (mã mới phải nhập riêng); Hủy = dừng. */
  function bulkCopy(meta, rows) {
    var i = 0;
    (function next() {
      if (i >= rows.length) return;
      var r = rows[i++];
      edit(meta, r, true, { step: i + ' / ' + rows.length, onDone: next });
    })();
  }

  function stopTab() { if (tabStop) { tabStop(); tabStop = null; } }
  function load() {
    stopTab();
    var tabChanged = lastTab !== cur; lastTab = cur;
    if (tabChanged) { selKeys.clear(); flashKeys.clear(); }
    // nhớ vị trí cuộn (bảng trên máy tính, cả trang trên điện thoại) để tải lại không nhảy về đầu
    var oldWrap = body.querySelector('.tablewrap'), pageEl = body.closest('.page');
    var pos = tabChanged ? null : { t: oldWrap ? oldWrap.scrollTop : 0, l: oldWrap ? oldWrap.scrollLeft : 0, p: pageEl ? pageEl.scrollTop : 0, w: window.scrollY };
    var oldKeys = state._catMeta && !tabChanged ? new Set(state._catMeta.rows.map(function (r) { return String(r[state._catMeta.key]); })) : null;
    var curGrp = groupOf(cur);
    grpBar.querySelectorAll('button').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-g') === curGrp); });
    tabs.querySelectorAll('button').forEach(function (b) {
      b.classList.toggle('on', b.getAttribute('data-id') === cur);
      b.style.display = b.getAttribute('data-g') === curGrp ? '' : 'none';
    });
    if (cur === 'planmatch') {
      clear(body);
      var q0 = matchQ; matchQ = '';
      tabStop = progressMatch(body, q0) || null;
      return;
    }
    api('GET', '/api/catalog/' + cur).then(function (meta) {
      state._catMeta = meta;
      if (cur === 'crew') {
        state._crewMap = {};
        meta.rows.forEach(function (r) { state._crewMap[r.Code] = r.Name; });
      }
      if (oldKeys) meta.rows.forEach(function (r) { var k = keyOf(meta, r); if (!oldKeys.has(k)) flashKeys.add(k); });   // dòng vừa thêm
      var still = new Set(meta.rows.map(function (r) { return keyOf(meta, r); }));
      Array.from(selKeys).forEach(function (k) { if (!still.has(k)) selKeys.delete(k); });
      var minH = body.offsetHeight; if (pos) body.style.minHeight = minH + 'px';   // tránh trang co lại rồi mất vị trí cuộn
      clear(body);
      var cr = canCreate('catalog'), ce = canEdit('catalog');
      var cols = [{ key: meta.key, label: meta.identity ? 'ID' : 'Mã' }].concat(meta.columns.filter(function (c) { return c.name !== meta.key; }).map(function (c) {
        var fmt = c.type === 'datetime' ? function (v) { return v ? fmtDT(v) : ''; }
          : c.type === 'date' ? fmtDateWd
          : c.type === 'icon' ? iconCell
          : c.type === 'photo' ? function (v, r) {
            if (!v) return '';
            return btn('Xem ảnh', function (e) {
              if (e && e.stopPropagation) e.stopPropagation();
              var ov = h('div', { class: 'overlay', onclick: function () { ov.remove(); } }, h('div', { class: 'photoview' }, [
                h('img', { src: '/api/molds/tag-photo/' + r.MoldId, alt: r.Code || '' }),
                h('div', { class: 'hint', text: (r.Code || '') + ' · Bấm để đóng' })
              ]));
              document.body.appendChild(ov);
            });
          }
          : (cur === 'workcalendar' && c.name === 'ShiftId') ? wcShiftText
          : (cur === 'workcalendar' && c.name === 'IsWorking') ? function (v) { return h('span', { class: 'badge', style: 'background:' + (v ? 'var(--run)' : 'var(--off)'), text: v ? 'Có KHSX' : 'Nghỉ xưởng' }); }
          : isCrewCol(c.name) ? crewText
          : c.type === 'bool' ? function (v) { return v ? '✓' : ''; }
          : c.type === 'json' ? function (v) { return v ? (v.length > 60 ? v.slice(0, 60).replace(/\s+/g, ' ') + '…' : v) : ''; } : null;
        return { key: c.name, label: c.label, hint: c.hint, num: (c.type === 'int' || c.type === 'num') && !(cur === 'workcalendar' && c.name === 'ShiftId'), fmt: fmt, csv: c.type === 'photo' ? function () { return ''; } : null };
      }));
      if (cur === 'mold') cols.push({ key: '_qr', label: 'Tem QR', sort: false, fmt: function (v, r) {        // in nhanh tem QR (mã tài sản; để trống = mã khuôn) của từng khuôn – 28/11/2026
        var b = btn('In QR', function (e) { if (e && e.stopPropagation) e.stopPropagation(); printQr([r]); }, '', 'printer'); b.title = 'In tem QR mã tài sản của khuôn này'; return b; }, csv: function () { return ''; } });
      var nSel = h('span', { class: 'selcount' }), bEdit, bCopy, bDel, bNone, g;
      function picked() { return g ? g.selected() : []; }
      function upd(list) {
        selKeys.clear(); list.forEach(function (r) { selKeys.add(keyOf(meta, r)); });
        var n = list.length;
        nSel.textContent = n ? 'Đã chọn ' + n + ' dòng' : '';
        [bEdit, bCopy, bDel, bNone].forEach(function (b) { if (b) b.disabled = !n; });
        if (bEdit) bEdit.textContent = n > 1 ? 'Sửa ' + n + ' dòng' : 'Sửa';
        if (bCopy) bCopy.textContent = n > 1 ? 'Sao chép ' + n + ' dòng' : 'Sao chép';
        if (bDel) bDel.textContent = n > 1 ? 'Xóa ' + n + ' dòng' : 'Xóa';
      }
      if (ce) {
        bEdit = btn('Sửa', function () { var p = picked(); if (p.length === 1) edit(meta, p[0]); else if (p.length) bulkEdit(meta, p); });
        bCopy = btn('Sao chép', function () { var p = picked(); if (p.length) bulkCopy(meta, p); });
        bDel = btn('Xóa', function () { var p = picked(); if (p.length) bulkDelete(meta, p); }, 'danger');
        bNone = btn('Bỏ chọn', function () { if (g) g.clearSel(); });
      }
      // thanh thao tác dính trên cùng khi cuộn (danh sách dài, nhất là trên điện thoại)
      if (cr || ce) body.appendChild(h('div', { class: 'bar catbar' }, [
        cr ? btn('Thêm mới', function () { edit(meta, null); }, 'primary') : null,
        cr && cur === 'mold' ? btn('Chụp ảnh tag khuôn', function () { openMoldTagDialog({ rows: meta.rows, onSaved: function (r) { flashKeys.add(String(r.moldId)); load(); refreshLookups(); } }); }, 'primary') : null,
        bEdit, bCopy, bDel, bNone, nSel
      ]));
      body.appendChild(h('div', { class: 'bar' }, [
        cr ? btn('Nhập nhiều dòng (Excel/CSV/dán)', function () { importDlg(meta); }) : null, cr ? btn('Tải file mẫu', function () { template(meta); }) : null, btn('Xuất ra Excel', function () { exportAll(meta); }),
        QRSPEC[cur] ? qrIcon('In tem QR', function () { var p = g ? g.selected() : []; printQr(p.length ? p : meta.rows); }, 'qrprint') : null]));
      catQ.placeholder = cur === 'mold' ? MOLD_Q : 'Tìm trong mọi cột…';
      body.appendChild(h('div', { class: 'bar' }, [catQ, cur === 'mold' || cur === 'machine' ? qrFindBtn(catQ, cur) : null, catN]));
      var crewSt = cur === 'crewroster' ? h('div', { class: 'bar', style: 'font-weight:600' }) : null;
      if (crewSt) {
        body.appendChild(crewSt);
        api('GET', '/api/crew/current').then(function (r) {
          var ca = r.shiftName || ('Ca ' + (r.shiftId || ''));
          var to = r.crewName || r.crewCode || 'Chưa xếp lịch';
          var src = r.crewSource === 'online' ? ' (theo online)' : (r.crewSource === 'lich' ? ' (theo lịch)' : '');
          var ld = r.leader || '—';
          var onl = (r.online && r.online.length)
            ? r.online.map(function (o) { return (o.crewName || o.crewCode) + ' ' + (o.now || 0); }).join(' · ')
            : '—';
          var sw = r.nextSwitch ? (r.nextSwitch.slice(8, 10) + '/' + r.nextSwitch.slice(5, 7)) : '—';
          crewSt.textContent = 'Ca hiện tại: ' + ca + ' – ' + to + src + ' · Trưởng ca: ' + ld + ' · Online: ' + onl + ' · Đổi ca dự kiến: ' + sw;
        }, function () { crewSt.textContent = ''; });
      }
      var gbox = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
      body.appendChild(gbox);
      function draw() {
        var ws = words(catQ.value), rows = !ws.length ? meta.rows : meta.rows.filter(function (r) {
          return hasWords(cols.map(function (c) {
            var v = r[c.key];
            if (cur === 'workcalendar' && c.key === 'WorkDate') return fmtDateWd(v);
            if (cur === 'workcalendar' && c.key === 'ShiftId') return wcShiftText(v);
            if (cur === 'workcalendar' && c.key === 'IsWorking') return v ? 'Có KHSX đi làm' : 'Nghỉ xưởng không KHSX';
            if (isCrewCol(c.key)) return crewText(v) + ' ' + (v || '');
            return v === null || v === undefined || typeof v === 'boolean' ? '' : v;
          }).join(' ') + (r.MoldNo ? ' #' + r.MoldNo : ''), ws);
        });
        catN.textContent = ws.length ? rows.length + ' / ' + meta.rows.length + ' dòng khớp' : meta.rows.length + ' dòng';
        g = grid(rows, cols, ce ? {
          select: true, onRow: function (r) { edit(meta, r); }, sortId: 'catalog-' + cur,
          preselect: function (r) { return selKeys.has(keyOf(meta, r)); }, onSelect: upd,
          rowClass: function (r) { return flashKeys.has(keyOf(meta, r)) ? 'flash' : ''; },
          empty: 'Không có dòng nào khớp "' + catQ.value.trim() + '".'
        } : { sortId: 'catalog-' + cur, empty: 'Không có dòng nào khớp "' + catQ.value.trim() + '".' });
        clear(gbox).appendChild(g);
        if (ce) upd(g.selected());            // dòng đã chọn nhưng bị lọc ẩn thì bỏ chọn – Sửa/Xóa chỉ tác động dòng đang thấy
      }
      catQ.oninput = draw;
      draw();
      if ((cur === 'employee' || cur === 'crewroster') && !state._crewMap) {
        api('GET', '/api/catalog/crew').then(function (cm) {
          state._crewMap = {};
          (cm.rows || []).forEach(function (r) { state._crewMap[r.Code] = r.Name; });
          if (cur === 'employee' || cur === 'crewroster') draw();
        }, function () { });
      }
      // trả lại vị trí cuộn; nếu không có (đổi tab) thì đưa dòng vừa thêm vào tầm nhìn
      var w = body.querySelector('.tablewrap');
      if (pos) { if (w) { w.scrollTop = pos.t; w.scrollLeft = pos.l; } if (pageEl) pageEl.scrollTop = pos.p; window.scrollTo(0, pos.w); }
      body.style.minHeight = '0';                                       // trả lại min-height:0 – bỏ trống thì bảng giãn hết cỡ, thanh cuộn ngang tụt xuống cuối trang
      var fl = body.querySelector('tr.flash');
      if (fl && oldKeys && meta.rows.length > oldKeys.size) fl.scrollIntoView({ block: 'nearest' });
      setTimeout(function () { flashKeys.clear(); }, 0);
    }, fail);
  }
  load();
  return stopTab;
}
