/* Sản phẩm lỗi (24/11/2026 – nhóm 7 A1): nhập nhanh nhiều loại lỗi một lần theo máy + khuôn đang lắp + ca; kiểu Lỗi / Phế khởi động;
   bấm tên lỗi = +1, ô số gõ thẳng, −1 / +10; ảnh lỗi (có dấu ngày giờ). Lỗi (cả phế khởi động) trừ vào Q của OEE. Danh mục lỗi: Danh mục → Loại lỗi đúc. */
var REJ_DEF = ['Bavia', 'Thiếu liệu', 'Co ngót / lõm', 'Cong vênh', 'Bọt khí / rỗ', 'Vệt dòng chảy / đường hàn', 'Cháy / đen', 'Vệt bạc (ẩm)', 'Trầy xước / va đập', 'Tạp chất / đốm đen', 'Sai màu', 'Sai kích thước', 'Khác'];
var REJ_KIND = [{ id: 0, name: 'Lỗi sản phẩm', startup: false }, { id: 1, name: 'Phế khởi động / chỉnh máy', startup: true }];   // dự phòng – nay theo Danh mục → Loại phế (lookups.rejectKinds)
function rejKinds() { var k = state.lookups && state.lookups.rejectKinds; return k && k.length ? k : REJ_KIND; }
/** Icon loại lỗi (Danh mục → Loại lỗi đúc, SQL 36); chưa chọn → không có icon. */
function defectIcon(name) { var d = (state.lookups.defects || []).filter(function (x) { return x.name === name; })[0]; return d && d.icon || null; }
function rejDefects() { var d = state.lookups.defects; return d && d.length ? d.map(function (x) { return x.name; }) : REJ_DEF; }
function rejPhoto(id) {
  var ov = h('div', { class: 'overlay', onclick: function () { ov.remove(); } }, h('div', { class: 'photoview' }, [
    h('img', { src: '/api/rejects/photo/' + id, alt: 'Ảnh lỗi' }), h('div', { class: 'hint', text: 'Bấm để đóng' })]));
  document.body.appendChild(ov);
}
function pageRejects(page, params) {
  var L = state.lookups, d = h('input', { type: 'date', value: dateInput(new Date()) }), shift = sel(L.shifts), machine = sel(L.machines),
    moldQ = h('input', { type: 'search', placeholder: MOLD_Q, class: 'rjmq' }),
    mold = sel([{ id: '', name: '(Khuôn đang lắp lúc cuối ca)' }].concat(L.molds || [])), note = h('input', { type: 'text', placeholder: 'Ghi chú', maxlength: 200, class: 'rjnote' }),
    kind = 0, counts = {}, tiles = {}, photo = null, mounted = null, moldTouched = false;
  function fillRejMolds() {
    var cur = mold.value, q = moldQ.value.trim().toLowerCase(), all = L.molds || [];
    var list = q ? all.filter(function (x) { return (x.name || '').toLowerCase().indexOf(q) >= 0 || String(x.id) === cur; }) : all;
    clear(mold);
    mold.appendChild(h('option', { value: '', text: '(Khuôn đang lắp lúc cuối ca)' }));
    list.forEach(function (it) { mold.appendChild(h('option', { value: it.id, text: it.name })); });
    mold.value = cur;
  }
  moldQ.addEventListener('input', fillRejMolds);
  var shiftTouched = false;                                      // máy tính bảng để sẵn trang qua giờ đổi ca: tự theo ca hiện tại khi Lưu (trừ khi đã chọn tay)
  function autoShift() { if (shiftTouched) return; var cs = curShift(L.shifts); if (cs) { shift.value = String(cs.id); d.value = dateInput(cs.date); } }
  autoShift(); [d, shift].forEach(function (e) { e.addEventListener("change", function () { shiftTouched = true; }); });
  var lastM = params && params.machine || lsGet('mes.rejMachine');   // #rejects?machine= (từ Hoạt động máy) ưu tiên hơn máy nhập lần trước
  if (lastM) { machine.value = lastM; if (!machine.value && machine.options.length) machine.selectedIndex = 0; }

  var KINDS = rejKinds(), kindStartup = false; kind = KINDS[0].id; kindStartup = !!KINDS[0].startup;
  var kindBox = h('div', { class: 'rjkind' }), kbs = KINDS.map(function (t, i) {
    var b = h('button', { type: 'button', text: t.name, onclick: function () { kind = t.id; kindStartup = !!t.startup; kbs.forEach(function (x, j) { x.classList.toggle('on', j === i); }); } });
    kindBox.appendChild(b); return b;
  });
  kbs[0].classList.add('on');

  var grid_ = h('div', { class: 'rjgrid' });
  rejDefects().forEach(function (name) {
    var inp = numInput('int', { class: 'rjnum', placeholder: '0', 'aria-label': name });
    var tile = h('div', { class: 'rjtile' });
    function set(v) { v = Math.max(0, Math.min(999999, v | 0)); inp.value = v ? String(v) : ''; counts[name] = v; upd(); }
    inp.addEventListener('input', function () { counts[name] = Number(inp.value) || 0; upd(); });
    inp.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); save.click(); } });
    tile.appendChild(h('button', { type: 'button', class: 'rjname', onclick: function () { set((counts[name] || 0) + 1); } }, [tiIcon(defectIcon(name)), h('span', { text: name })]));
    tile.appendChild(h('div', { class: 'rjctl' }, [h('button', { type: 'button', class: 'btn', text: '−1', onclick: function () { set((counts[name] || 0) - 1); } }), inp,
      h('button', { type: 'button', class: 'btn', text: '+10', onclick: function () { set((counts[name] || 0) + 10); } })]));
    tiles[name] = { el: tile, set: set }; grid_.appendChild(tile);
  });
  function total() { return Object.keys(counts).reduce(function (s, k) { return s + (counts[k] || 0); }, 0); }
  function upd() {
    Object.keys(tiles).forEach(function (k) { tiles[k].el.classList.toggle('on', (counts[k] || 0) > 0); });
    var n = total(); save.textContent = n ? 'Lưu ' + num(n) + ' sản phẩm' : 'Lưu';
  }

  var thumb = h('img', { class: 'rjthumb', alt: 'Ảnh lỗi', style: 'display:none' }), unphoto = btn('✕', function () { photo = null; thumb.style.display = 'none'; unphoto.style.display = 'none'; });
  unphoto.style.display = 'none';
  var shoot = btn('📷 Ảnh lỗi', function () {
    camera({ mode: 'photo', title: 'Ảnh sản phẩm lỗi' }).then(function (u) { photo = u; thumb.src = u; thumb.style.display = ''; unphoto.style.display = ''; }, function (e) { if (e) fail(e); });
  });

  function pickMounted() {
    if (moldTouched || !mounted) return;
    if (moldQ.value) { moldQ.value = ''; fillRejMolds(); }
    var m = mounted.filter(function (x) { return String(x.MachineId) === String(machine.value); })[0];
    mold.value = m ? String(m.MoldId) : '';
    if (m && mold.value !== String(m.MoldId)) mold.value = '';          // khuôn đã ngừng dùng: không có trong danh sách
  }
  api('GET', '/api/molds/mounted').then(function (r) { mounted = r; pickMounted(); }, function () { });
  machine.addEventListener('change', function () { moldTouched = false; pickMounted(); });
  mold.addEventListener('change', function () { moldTouched = true; });

  var save = btn('Lưu', function () {
    autoShift();
    var items = Object.keys(counts).filter(function (k) { return counts[k] > 0; }).map(function (k) { return { type: k, qty: counts[k] }; });
    if (!items.length) { toast('Bấm vào loại lỗi hoặc nhập số lượng.', true); return; }
    setBusy(save, true, 'Đang lưu…');
    api('POST', '/api/rejects', { machineId: machine.value, shiftId: shift.value, shiftDate: d.value, moldId: mold.value, kind: String(kind), items: items, note: note.value, photo: photo })
      .then(function () {
        toast('Đã lưu ' + num(total()) + ' sản phẩm ' + (kindStartup ? 'phế khởi động' : 'lỗi') + '.'); lsSet('mes.rejMachine', machine.value);
        setBusy(save, false);
        Object.keys(tiles).forEach(function (k) { tiles[k].set(0); }); note.value = ''; unphoto.click();
        if (et.histLoaded()) reload();
      }, function (e) { setBusy(save, false); fail(e); });
  }, 'primary');

  var from = h('input', { type: 'date', value: dateInput(hoursAgo(24 * 6)) }), to = h('input', { type: 'date', value: dateInput(new Date()) }), hm = sel(L.machines, null, true);
  var cols = [{ key: 'ShiftDate', label: 'Ngày', fmt: fmtD }, { key: 'Shift', label: 'Ca' }, { key: 'Machine', label: 'Máy' }, { key: 'Mold', label: 'Khuôn', wrap: true },
    { key: 'Kind', label: 'Kiểu', fmt: function (v, x) { return x.KindName || (v ? 'Phế khởi động' : 'Lỗi'); } },
    { key: 'DefectType', label: 'Loại lỗi' }, { key: 'Qty', label: 'Số lượng', num: true },
    { key: 'Note', label: 'Ghi chú', wrap: true }, { key: 'EnteredBy', label: 'Người nhập' }, { key: 'EnteredAt', label: 'Lúc nhập', fmt: fmtDT },
    { key: 'HasPhoto', label: 'Ảnh', fmt: function (v, r) { return v ? btn('📷', function () { rejPhoto(r.Id); }) : ''; }, csv: function (v) { return v ? 'có' : ''; } },
    { key: 'Id', label: '', fmt: function (v, r) { return btn('Xóa', function () {
      confirmDlg('Xóa dòng ' + r.Qty + ' sản phẩm ' + (r.Kind ? 'phế khởi động' : 'lỗi') + ' của ' + r.Machine + '?').then(function (ok) { if (ok) api('DELETE', '/api/rejects/' + v).then(reload, fail); }); }, 'danger'); }, csv: function () { return ''; } }];
  if (!canEdit('rejects')) cols = cols.filter(function (c) { return c.key !== 'Id'; });
  var et = entryTabs(page, canCreate('rejects'), 'Lịch sử nhập lỗi');
  et.entry.classList.add('rjentry');
  et.entry.appendChild(h('div', { class: 'bar rjbar' }, [].concat(field('Ngày', d), field('Ca', shift), mfield(machine), field('Khuôn', moldQ), mold)));
  et.entry.appendChild(kindBox);
  et.entry.appendChild(grid_);
  et.entry.appendChild(h('div', { class: 'bar rjfoot' }, [note, shoot, thumb, unphoto, save]));
  var reload = listPage(et.hist, { lazy: true, csvName: 'SanPhamLoi', cols: cols, filters: [].concat(field('Từ ngày', from), field('Đến ngày', to), mfield(hm)),
    barTail: [dateChips(from, to, function () { reload(); })],
    url: function () { return '/api/rejects?' + qs({ from: from.value, to: to.value, machine: hm.value }); } });
  et.onHist(reload);
}

// ------------------------------------------------------------ Phân tích sản xuất (24/11/2026 – nhóm 7 A1, A2, A3)
/** Dải thanh ngang kiểu Pareto: list [{name, v, text}] đã sắp giảm dần. */
function parBars(list, color) {
  var mx = list.length ? Math.max.apply(null, list.map(function (x) { return x.v; })) : 0, box = h('div', { class: 'cspar' });
  list.forEach(function (x) {
    // x.head: số chính ngắn (điện thoại hiện cạnh tên), x.text: chi tiết đầy đủ
    box.appendChild(h('div', { class: 'csparrow' }, [h('span', { class: 'csparname', text: x.name, title: x.name }),
      x.head ? h('b', { class: 'csparhead', text: x.head }) : null,
      h('span', { class: 'cspartrack' }, h('span', { class: 'csparbar', style: 'width:' + (mx > 0 ? Math.max(2, Math.round(100 * x.v / mx)) : 0) + '%' + (color ? ';background:' + color : '') })),
      h('span', { class: 'csparnum', text: x.text })]));
  });
  return box;
}
function ppm(rej, parts) { return parts > 0 ? Math.round(rej * 1e6 / parts) : null; }
function mins(v) { return v === null || v === undefined ? '' : num(v, 1); }

function progressPlanChanges(box, initParams) {
  var from = h('input', { type: 'date', value: (initParams && initParams.from) || dateInput(hoursAgo(24 * 6)) });
  var to = h('input', { type: 'date', value: (initParams && initParams.to) || dateInput(new Date()) });
  var typeSel = h('select', null, [
    ['', 'Tất cả thay đổi'],
    ['ADD', 'Thêm mới'],
    ['INCREASE', 'Tăng SL'],
    ['DECREASE', 'Giảm SL'],
    ['REMOVE', 'Hủy khỏi ca'],
    ['PO_CHANGE', 'Đổi PO tuần']
  ].map(function (o) { return h('option', { value: o[0], text: o[1] }); }));
  var qInp = h('input', { type: 'search', placeholder: 'Tìm mã hàng, model, item, vendor…', style: 'width:220px;max-width:100%' });
  var revFilter = 0, lastData = null;

  var bar = h('div', { class: 'bar anabar' }, [
    h('div', { class: 'af' }, field('Từ ngày', from)),
    h('div', { class: 'af' }, field('Đến ngày', to)),
    h('div', { class: 'af' }, field('Loại đổi', typeSel)),
    h('div', { class: 'af' }, field('Tìm nhanh', qInp)),
    h('div', { class: 'afb' }, [
      btn('Xem', function () { revFilter = 0; load(); }, 'primary', 'refresh'),
      btn('CSV', exportData, '', 'file-spreadsheet')
    ]),
    dateChips(from, to, function () { revFilter = 0; load(); })
  ]);
  var body = h('div', { class: 'ag-logpanel' });
  box.appendChild(bar);
  box.appendChild(body);

  [from, to, typeSel].forEach(function (el) { el.addEventListener('change', function () { revFilter = 0; load(); }); });
  var qTimer = null;
  qInp.addEventListener('input', function () { clearTimeout(qTimer); qTimer = setTimeout(load, 280); });

  var TYPE_META = {
    ADD: ['Thêm', 'good'],
    INCREASE: ['Tăng', 'good'],
    DECREASE: ['Giảm', 'warn'],
    REMOVE: ['Hủy', 'bad'],
    PO_CHANGE: ['PO tuần', 'info']
  };
  var REACT_CLS = { MET: 'good', STOP_OK: 'good', MISS: 'warn', OVER: 'bad', WAIT: 'info', PO: 'info' };

  var chgCols = [
    { key: 'ChangedAt', label: 'Lúc đổi', fmt: function (v) { return fmtDT(v).slice(0, 16); }, csv: function (v) { return fmtDT(v).slice(0, 16); } },
    { key: 'ShiftDate', label: 'Ngày / Ca', fmt: function (v, r) { return fmtD(v).slice(0, 5) + ' · ' + (r.ShiftName || ''); }, csv: function (v, r) { return fmtD(v) + ' ' + (r.ShiftName || ''); } },
    { key: 'ItemCode', label: 'Mã hàng', fmt: function (v, r) {
      var sub = [r.Model, r.Item, r.Color].filter(Boolean).join(' · ');
      return h('div', { class: 'pgday-item' }, [h('div', { text: v }), sub ? h('div', { class: 'pgday-sub', text: sub }) : null]);
    } },
    { key: 'ChangeType', label: 'Loại', fmt: function (v) {
      var m = TYPE_META[v] || [v, 'info'];
      return h('span', { class: 'ag-pill ' + (m[1] === 'bad' ? 'err' : m[1] === 'warn' ? 'warn' : m[1] === 'good' ? 'ok' : 'info'), text: m[0] });
    }, csv: function (v) { return (TYPE_META[v] || [v])[0]; } },
    { key: 'DeltaQty', label: 'KH cũ → mới (Δ)', num: true, fmt: function (v, r) {
      var d = (v > 0 ? '+' : '') + num(v || 0, 0);
      return h('span', { class: 'ag-pct ' + (v > 0 ? 'good' : v < 0 ? 'bad' : ''), text: num(r.OldQty || 0, 0) + ' → ' + num(r.NewQty || 0, 0) + ' (' + d + ')' });
    }, csv: function (v, r) { return (r.OldQty || 0) + ' -> ' + (r.NewQty || 0) + ' (' + v + ')'; } },
    { key: 'LeadTimeHours', label: 'Báo trước', num: true, fmt: function (v, r) {
      if (v === null || v === undefined) return '—';
      var cl = v < 0 ? 'bad' : v < 12 ? 'warn' : 'good';
      return h('span', { class: 'ag-pct ' + cl, title: r.PlanTiming || '', text: (v < 0 ? 'Trễ ' + num(Math.abs(v), 1) : num(v, 1)) + 'h' });
    }, csv: function (v) { return v === null || v === undefined ? '' : String(v); } },
    { key: 'ProducedAtChange', label: 'Đã chạy lúc đổi', num: true, fmt: function (v) { return v === null || v === undefined ? '—' : num(v, 0); } },
    { key: 'ProducedFinal', label: 'Thực tế cuối ca', num: true, fmt: function (v) { return v === null || v === undefined ? '—' : num(v, 0); } },
    { key: 'NewPct', label: 'Đạt KH mới', num: true, fmt: function (v) {
      if (v === null || v === undefined) return '—';
      var cl = v >= 90 ? 'good' : v >= 70 ? 'warn' : 'bad';
      return h('span', { class: 'ag-pct ' + cl, text: num(v, 1) + '%' });
    }, csv: function (v) { return v === null || v === undefined ? '' : num(v, 1) + '%'; } },
    { key: 'ReactionLabel', label: 'Phản ứng SX', fmt: function (v, r) {
      var rc = REACT_CLS[r.ReactionCode] || 'info';
      return h('span', { class: 'ag-pill ' + (rc === 'bad' ? 'err' : rc === 'warn' ? 'warn' : rc === 'good' ? 'ok' : 'info'), text: v || '' });
    } }
  ];

  function exportData() {
    if (!lastData || !lastData.changes || !lastData.changes.length) { toast('Không có dữ liệu để xuất.', true); return; }
    exportCsv('LichSuDoiKHSX_' + from.value + '_' + to.value, lastData.changes, chgCols);
  }

  function render(d) {
    clear(body);
    lastData = d;
    if (!d || !d.installed) {
      body.appendChild(h('div', { class: 'card' }, [h('div', { class: 'empty', text: 'Chưa cài bảng lịch sử KHSX (79_LichSuThayDoiKhsx.sql).' })]));
      return;
    }
    var k = d.kpi || {};
    var incTot = (k.metCount || 0) + (k.missCount || 0);
    var decTot = (k.stopOkCount || 0) + (k.overCount || 0);
    var cards = h('div', { class: 'commcards' });
    cards.appendChild(commStat('Đợt đổi KHSX', (k.revisions || 0) + ' đợt · ' + (k.totalChanges || 0) + ' dòng', (k.totalChanges || 0) > 0 ? 'warn' : 'good',
      'Δ ' + ((k.netDelta || 0) > 0 ? '+' : '') + num(k.netDelta || 0, 0) + ' sp · +' + (k.added || 0) + ' thêm · -' + (k.removed || 0) + ' hủy · ↑' + (k.increased || 0) + ' · ↓' + (k.decreased || 0)));
    cards.appendChild(commStat('Độ ổn định Kế hoạch', (k.inShiftCount || 0) + ' trong ca · ' + (k.urgentCount || 0) + ' gấp (<12h)',
      (k.inShiftCount || 0) > 0 ? 'bad' : (k.urgentCount || 0) > 0 ? 'warn' : 'good',
      'Báo trước ≥12h: ' + (k.plannedAheadCount || 0) + ' dòng'));
    cards.appendChild(commStat('Phản ứng khi Tăng / Thêm', incTot ? (k.metCount + ' / ' + incTot + ' kịp (' + Math.round(k.metCount * 100 / incTot) + '%)') : 'Chưa có',
      !incTot ? '' : (k.metCount / incTot >= 0.8 ? 'good' : k.metCount / incTot >= 0.5 ? 'warn' : 'bad'),
      'Chưa đạt KH mới: ' + (k.missCount || 0) + ' dòng'));
    cards.appendChild(commStat('Phản ứng khi Giảm / Hủy', decTot ? (k.stopOkCount + ' dừng kịp · ' + k.overCount + ' chạy lố') : 'Chưa có',
      !decTot ? '' : (k.overCount === 0 ? 'good' : k.overCount <= k.stopOkCount ? 'warn' : 'bad'),
      'Đo lúc đổi so với KH mới'));
    body.appendChild(cards);

    // 2 bảng tổng hợp cạnh nhau: Đợt đổi + Top mã hay đổi
    var topGrid = h('div', { class: 'pchg-split' });
    var revCard = h('div', { class: 'card ag-card' });
    var revHead = h('div', { class: 'ho-top' }, [
      h('h4', { class: 'ho-h', text: 'Các đợt file KHSX thay đổi' }),
      revFilter ? btn('Bỏ lọc đợt #' + revFilter, function () { revFilter = 0; load(); }, 'sm', 'x') : null
    ]);
    revCard.appendChild(revHead);
    var revTbl = h('div', { class: 'ag-tbl' });
    var revRows = d.revisions || [];
    if (!revRows.length) revTbl.appendChild(h('div', { class: 'empty', text: 'Chưa ghi nhận đợt thay đổi KHSX nào trong khoảng ngày này.' }));
    else revTbl.appendChild(grid(revRows, [
      { key: 'RevisionId', label: '#', num: true },
      { key: 'DetectedAt', label: 'Thời điểm', fmt: function (v) { return fmtDT(v).slice(0, 16); } },
      { key: 'AddedCount', label: 'Thêm', num: true },
      { key: 'IncreasedCount', label: 'Tăng', num: true },
      { key: 'DecreasedCount', label: 'Giảm', num: true },
      { key: 'RemovedCount', label: 'Hủy', num: true },
      { key: 'NetDeltaQty', label: 'Δ SL', num: true, fmt: function (v) { return (v > 0 ? '+' : '') + num(v || 0, 0); } }
    ], {
      onRow: function (r) { revFilter = (revFilter === r.RevisionId ? 0 : r.RevisionId); load(); }
    }));
    revCard.appendChild(revTbl);
    topGrid.appendChild(revCard);

    var itemCard = h('div', { class: 'card ag-card' });
    itemCard.appendChild(h('h4', { class: 'ho-h', text: 'Top mã hàng hay đổi KHSX' }));
    var itemTbl = h('div', { class: 'ag-tbl' });
    var topRows = d.topItems || [];
    if (!topRows.length) itemTbl.appendChild(h('div', { class: 'empty', text: 'Chưa có dữ liệu.' }));
    else itemTbl.appendChild(grid(topRows, [
      { key: 'ItemCode', label: 'Mã hàng' },
      { key: 'Model', label: 'Model / Item', fmt: function (v, r) { return [r.Model, r.Item].filter(Boolean).join(' · '); } },
      { key: 'ChangeCount', label: 'Số lần', num: true },
      { key: 'UrgentCount', label: 'Gấp / Trong ca', num: true },
      { key: 'NetDelta', label: 'Δ SL', num: true, fmt: function (v) { return (v > 0 ? '+' : '') + num(v || 0, 0); } }
    ], {
      onRow: function (r) { qInp.value = r.ItemCode || ''; revFilter = 0; load(); }
    }));
    itemCard.appendChild(itemTbl);
    topGrid.appendChild(itemCard);
    body.appendChild(topGrid);

    // Bảng chi tiết thay đổi & Phản ứng SX
    var detCard = h('div', { class: 'card ag-card' });
    detCard.appendChild(h('h4', { class: 'ho-h', text: 'Chi tiết thay đổi KHSX & phản ứng sản xuất (' + ((d.changes && d.changes.length) || 0) + ' dòng)' }));
    var detTbl = h('div', { class: 'ag-tbl' });
    var chRows = d.changes || [];
    if (!chRows.length) detTbl.appendChild(h('div', { class: 'empty', text: 'Không có dòng thay đổi nào khớp bộ lọc.' }));
    else detTbl.appendChild(grid(chRows, chgCols));
    detCard.appendChild(detTbl);
    body.appendChild(detCard);
  }

  function load() {
    clear(body).appendChild(h('div', { class: 'empty', text: 'Đang tải lịch sử thay đổi KHSX…' }));
    api('GET', '/api/plan/changes?' + qs({ from: from.value, to: to.value, type: typeSel.value, q: qInp.value.trim(), rev: revFilter || '' }))
      .then(render, function (e) { clear(body); fail(e); });
  }
  load();
  return function () { clearTimeout(qTimer); };
}

function pageAnalysis(page, params) {
  var L = state.lookups, cur = null, stopProg = null, cycSelMoldId = null, cycDetSeq = 0;
  var machine = sel(L.machines, params && params.machine || null, true), crew = crewSel(), from = h('input', { type: 'date', value: dateInput(hoursAgo(24 * 6)) }), to = h('input', { type: 'date', value: dateInput(new Date()) });
  var TABS = (canView(pageById('progress')) ? [['prog', 'Tiến độ', 'list-check'], ['planchg', 'Đổi KHSX', 'history']] : []).concat([['def', 'Lỗi đúc', 'circle-x'], ['stop', 'Dừng máy', 'player-pause'], ['mold', 'Theo khuôn', 'tool'], ['co', 'Thay khuôn', 'replace'], ['cyc', 'Chu kỳ thực tế', 'stopwatch']]);
  var tab = (params && params.tab) || lsGet('mes.anaTab') || TABS[0][0];
  if (!TABS.some(function (t) { return t[0] === tab; })) tab = TABS[0][0];
  var tabs = h('div', { class: 'tabs anatabs' }), out = h('div', { class: 'anaout' }), info = h('div', { class: 'info' });
  TABS.forEach(function (t) { tabs.appendChild(h('button', { 'data-id': t[0], onclick: function () { tab = t[0]; lsSet('mes.anaTab', tab); load(); } }, [tiIcon(t[2]), h('span', { text: t[1] })])); });
  // điện thoại (26/11/2026): bộ lọc gọn – Từ / Đến 1 dòng, Máy + QR 1 dòng, nút 1 dòng (CSS .anabar)
  var crewBox = crew ? h('div', { class: 'af' }, field('Tổ', crew)) : null;
  var bar = h('div', { class: 'bar anabar' }, [h('div', { class: 'af' }, field('Từ ngày', from)), h('div', { class: 'af' }, field('Đến ngày', to)),
    h('div', { class: 'af afm' }, mfield(machine)), crewBox, h('div', { class: 'afb' }, [btn('Tải', function () { load(); }, 'primary', 'refresh'), btn('Excel', function () { xlsx(); }, '', 'file-spreadsheet')]),
    dateChips(from, to)]);
  [from, to, machine].forEach(function (e) { e.addEventListener('change', function () { load(); }); });
  if (crew) crew.addEventListener('change', function () { if (tab === 'stop') load(); });
  page.appendChild(tabs); page.appendChild(bar); page.appendChild(out); page.appendChild(info);

  function stop() { if (stopProg) { stopProg(); stopProg = null; } }
  function goFn(id, arg) {
    if (id === 'match') location.hash = '#catalog?tab=planmatch' + (arg ? '&q=' + encodeURIComponent(arg) : '');
  }
  function q(t) { return qs({ from: from.value, to: to.value, machine: machine.value, crew: t === 'stop' && crew ? crew.value : '' }); }
  function h4(t) { out.appendChild(h('h4', { text: t })); }
  function load() {
    stop();
    Array.prototype.forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === tab); });
    var isProg = tab === 'prog' || tab === 'planchg';
    bar.style.display = isProg ? 'none' : '';
    info.style.display = isProg ? 'none' : '';
    if (crewBox) crewBox.style.display = tab === 'stop' ? '' : 'none';
    out.classList.toggle('anaprog', isProg);
    if (tab === 'prog') {
      clear(out); info.textContent = ''; cur = null;
      stopProg = progressDay(out, goFn) || null;
      return;
    }
    if (tab === 'planchg') {
      clear(out); info.textContent = ''; cur = null;
      stopProg = progressPlanChanges(out, params) || null;
      return;
    }
    clear(out).appendChild(h('div', { class: 'empty', text: 'Đang tải…' })); info.textContent = ''; cur = null;
    var t = tab;
    var done = function (r) { if (t !== tab) return; clear(out); cur = { tab: t, r: r }; ({ def: showDef, stop: showStop, mold: showMold, co: showCo, cyc: showCyc })[t](r); };
    api('GET', '/api/analysis/' + { def: 'defects', stop: 'stops', mold: 'molds', co: 'changeovers', cyc: 'cycles' }[t] + '?' + q(t)).then(done, function (e) { clear(out); fail(e); });
  }

  // ---- Lỗi đúc: Pareto loại lỗi, PPM theo khuôn / máy
  function showDef(r) {
    var types = {}, totDef = 0, totSt = 0;
    r.byType.forEach(function (x) { var k = x.Name; types[k] = (types[k] || 0) + (x.Kind ? 0 : x.Qty); if (x.Kind) totSt += x.Qty; else totDef += x.Qty; });
    var parts = r.byMachine.reduce(function (s, x) { return s + x.Parts; }, 0);
    var list = Object.keys(types).filter(function (k) { return types[k] > 0; }).map(function (k) { return { name: k, v: types[k] }; }).sort(function (a, b) { return b.v - a.v; });
    var cum = 0; list.forEach(function (x) { cum += x.v; x.cum = totDef ? cum * 100 / totDef : 0; x.text = num(x.v) + ' sp · ' + num(x.v * 100 / (totDef || 1), 1) + '% · lũy kế ' + num(x.cum, 0) + '%'; x.head = num(x.v) + ' sp'; });
    cur.list = list;
    out.appendChild(h('div', { class: 'anakpi' }, [kpi('Sản phẩm', num(parts)), kpi('Lỗi', num(totDef)), kpi('Phế khởi động', num(totSt)),
      kpi('Tỉ lệ lỗi (PPM)', parts ? num(ppm(totDef + totSt, parts)) : '–'), kpi('Q', parts ? pct(1 - Math.min(1, (totDef + totSt) / parts)) : '–')]));
    h4('Pareto loại lỗi');
    out.appendChild(list.length ? parBars(list) : h('div', { class: 'empty', text: 'Chưa có sản phẩm lỗi nào được nhập trong khoảng này.' }));
    var pc = function (k) { return { key: k, label: k === 'Ppm' ? 'PPM' : 'Q', num: true, fmt: function (v, x) { var n = x.Defects + x.Startup; return k === 'Ppm' ? (x.Parts ? num(ppm(n, x.Parts)) : '') : (x.Parts ? pct(1 - Math.min(1, n / x.Parts)) : ''); },
      sortBy: function (v, x) { return x.Parts ? (x.Defects + x.Startup) / x.Parts : null; } }; };
    if (r.installed) {
      h4('Theo khuôn');
      out.appendChild(grid(r.byMold, [{ key: 'Mold', label: 'Khuôn', wrap: true }, { key: 'Shots', label: 'Shot', num: true }, { key: 'Parts', label: 'Sản phẩm', num: true },
        { key: 'Defects', label: 'Lỗi', num: true, cls: function (v) { return v ? 'bad' : ''; } }, { key: 'Startup', label: 'Phế khởi động', num: true }, pc('Ppm'), pc('Q')], { sortId: 'ana-def-mold', empty: 'Không có dữ liệu.' }));
    }
    h4('Theo máy');
    out.appendChild(grid(r.byMachine, [{ key: 'Machine', label: 'Máy' }, { key: 'Shots', label: 'Shot', num: true }, { key: 'Parts', label: 'Sản phẩm', num: true },
      { key: 'Defects', label: 'Lỗi', num: true, cls: function (v) { return v ? 'bad' : ''; } }, { key: 'Startup', label: 'Phế khởi động', num: true }, pc('Ppm'), pc('Q')], { sortId: 'ana-def-mc', empty: 'Không có dữ liệu.' }));
  }
  function kpi(label, value) { return h('div', { class: 'anabox' }, [h('div', { class: 'anav', text: value }), h('div', { class: 'anal', text: label })]); }

  // ---- Dừng máy: Pareto lý do (phút), theo máy
  function showStop(r) {
    var by = {}, mc = {}, tot = 0, cnt = 0;
    r.rows.forEach(function (x) {
      var b = by[x.Code] || (by[x.Code] = { name: x.Reason, code: x.Code, planned: x.Planned, v: 0, n: 0 }); b.v += x.Minutes; b.n += x.Stops;
      var m = mc[x.Machine] || (mc[x.Machine] = { Machine: x.Machine, Minutes: 0, Stops: 0, NoReason: 0, Short: 0, ErrMinutes: 0 });
      m.Minutes += x.Minutes; m.Stops += x.Stops; m.ErrMinutes += x.ErrMinutes; if (x.Code === 'NONE') m.NoReason += x.Minutes; if (x.Code === 'SHORT') m.Short += x.Minutes;
      tot += x.Minutes; cnt += x.Stops;
    });
    var list = Object.keys(by).map(function (k) { return by[k]; }).sort(function (a, b) { return b.v - a.v; }), cum = 0;
    list.forEach(function (x) { cum += x.v; x.cum = tot ? cum * 100 / tot : 0; x.text = num(x.v / 60, 1) + ' giờ · ' + x.n + ' lần · ' + num(x.v * 100 / (tot || 1), 1) + '% · lũy kế ' + num(x.cum, 0) + '%'; x.head = num(x.v / 60, 1) + ' giờ'; });
    cur.list = list; cur.machines = Object.keys(mc).map(function (k) { return mc[k]; }).sort(function (a, b) { return b.Minutes - a.Minutes; });
    var none = by.NONE ? by.NONE.v : 0;
    out.appendChild(h('div', { class: 'anakpi' }, [kpi('Thời gian dừng', num(tot / 60, 1) + ' giờ'), kpi('Số lần dừng', num(cnt)),
      kpi('Chưa có lý do', tot ? num(none * 100 / tot, 0) + '%' : '–'), kpi('Dừng ngắn', by.SHORT ? num(by.SHORT.v / 60, 1) + ' giờ' : '0')]));
    h4('Pareto lý do dừng (giờ)');
    out.appendChild(list.length ? parBars(list.map(function (x) {
      return { name: x.name + (x.planned ? ' (có kế hoạch)' : ''), v: x.v, text: x.text, head: x.head };
    }), 'var(--idle)') : h('div', { class: 'empty', text: 'Không có lần dừng trong khoảng này.' }));
    h4('Theo máy');
    out.appendChild(grid(cur.machines, [{ key: 'Machine', label: 'Máy' }, { key: 'Stops', label: 'Số lần', num: true },
      { key: 'Minutes', label: 'Giờ dừng', num: true, fmt: function (v) { return num(v / 60, 1); } }, { key: 'ErrMinutes', label: 'Giờ lỗi máy', num: true, fmt: function (v) { return num(v / 60, 1); } },
      { key: 'NoReason', label: 'Giờ chưa có lý do', num: true, fmt: function (v) { return num(v / 60, 1); }, cls: function (v) { return v ? 'warn' : ''; } },
      { key: 'Short', label: 'Giờ dừng ngắn', num: true, fmt: function (v) { return num(v / 60, 1); } }], { sortId: 'ana-stop-mc', empty: 'Không có dữ liệu.' }));
  }

  // ---- Theo khuôn: chu kỳ thực tế so với chuẩn, giờ mất do chạy chậm, P, Q
  function showMold(rows) {
    var slow = rows.reduce(function (s, x) { return s + (x.SlowHours || 0); }, 0), run = rows.reduce(function (s, x) { return s + (x.RunHours || 0); }, 0);
    out.appendChild(h('div', { class: 'anakpi' }, [kpi('Khuôn đã chạy', num(rows.length)), kpi('Giờ chạy', num(run, 1)), kpi('Mất do chạy chậm', num(slow, 1) + ' giờ'),
      kpi('Tỉ lệ mất', run ? num(slow * 100 / run, 1) + '%' : '–')]));
    var top = rows.filter(function (x) { return x.SlowHours > 0; }).slice(0, 10);
    if (top.length) { h4('Khuôn mất nhiều giờ nhất do chạy chậm hơn chu kỳ chuẩn'); out.appendChild(parBars(top.map(function (x) {
      return { name: x.Mold, v: x.SlowHours, head: num(x.SlowHours, 1) + ' giờ', text: num(x.SlowHours, 1) + ' giờ · chuẩn ' + num(x.StdCycle) + ' s, thực ' + num(x.AvgCycle) + ' s' }; }), 'var(--accent)')); }
    h4('Chi tiết theo khuôn');
    out.appendChild(grid(rows, [{ key: 'Mold', label: 'Khuôn', wrap: true }, { key: 'Machines', label: 'Máy' }, { key: 'Cavity', label: 'Cavity', num: true },
      { key: 'StdCycle', label: 'Chu kỳ chuẩn (s)', num: true }, { key: 'AvgCycle', label: 'Chu kỳ thực (s)', num: true, cls: function (v, x) { return v && x.StdCycle && v > x.StdCycle * (1 + sysv('cycleSlowPct') / 100) ? 'warn' : ''; } },
      { key: 'Shots', label: 'Shot', num: true }, { key: 'Parts', label: 'Sản phẩm', num: true }, { key: 'RunHours', label: 'Giờ chạy', num: true, fmt: function (v) { return num(v, 1); } },
      { key: 'SlowHours', label: 'Giờ mất do chậm', num: true, fmt: function (v) { return num(v, 1); }, cls: function (v) { return v >= 1 ? 'warn' : ''; } },
      { key: 'P', label: 'P', num: true, fmt: pct }, { key: 'Rejects', label: 'Lỗi', num: true }, { key: 'Q', label: 'Q', num: true, fmt: pct }, { key: 'Ppm', label: 'PPM', num: true }],
      { sortId: 'ana-mold', empty: 'Không có shot nào trên khuôn đã khai báo trong khoảng này.' }));
  }

  // ---- Thay khuôn (SMED GĐ 1+2 – 07/12/2026)
  function showCo(r) {
    var rows = r.rows || [], S = r.summary || {}, canExplain = canCreate('molds') || canCreate('analysis');
    var avg = function (k, a) { a = a.filter(function (x) { return x[k] !== null && x[k] !== undefined; }); return a.length ? a.reduce(function (s, x) { return s + x[k]; }, 0) / a.length : null; };
    var fmtPair = function (a, m) { return a === null || a === undefined ? '–' : num(a, 0) + 'p' + (m !== null && m !== undefined ? ' · TV ' + num(m, 0) + 'p' : ''); };
    var kpiList = [
      kpi('Lần lắp khuôn', num(S.total != null ? S.total : rows.length)),
      kpi('Đạt mục tiêu', S.onTargetPct != null ? num(S.onTargetPct, 0) + '% (' + S.onTargetCount + '/' + S.evalCount + ')' : '–'),
      kpi('Dừng thay (TB · TV)', fmtPair(S.avgStop, S.medStop)),
      kpi('Chỉnh máy (TB · TV)', fmtPair(S.avgAdj, S.medAdj)),
      kpi('Tổng SMED (TB · TV)', fmtPair(S.avgTotal, S.medTotal)),
      kpi('Vượt chuẩn đỏ', num(S.redCount || 0) + (S.redUnexplained ? ' (' + S.redUnexplained + ' chưa giải trình)' : '')),
      kpi('Shot chỉnh / Phế KĐ', num(S.totalStartupShots || 0) + ' shot' + (S.totalStartupParts ? ' · ' + num(S.totalReportedStartupRejects || 0) + '/' + num(S.totalStartupParts) + ' SP' : ''))
    ];
    out.appendChild(h('div', { class: 'anakpi' }, kpiList));

    // Biểu đồ xu hướng SMED theo ngày + Pareto nguyên nhân vượt chuẩn
    var trend = S.trend || [], overR = S.byOverReason || [];
    if (trend.length > 0 || overR.length > 0) {
      var chartRow = h('div', { class: 'smed-charts' });
      if (trend.length > 0) {
        var tBox = h('div', { class: 'smed-card' }, [h('h4', { text: 'Xu hướng SMED theo ngày (phút)' })]);
        var maxV = 10;
        trend.forEach(function (x) { if (x.AvgTotal > maxV) maxV = x.AvgTotal; if (x.AvgTarget > maxV) maxV = x.AvgTarget; });
        var bars = h('div', { class: 'smed-trend' });
        trend.forEach(function (x) {
          var v = x.AvgTotal || 0, tgt = x.AvgTarget || 0;
          var pctH = Math.min(100, Math.round(v * 100 / maxV));
          var tgtH = Math.min(100, Math.round(tgt * 100 / maxV));
          var col = v === 0 ? 'var(--dim)' : (tgt && v <= tgt ? 'var(--run)' : (tgt && v > tgt * (sysv('smedBadFactor') || 1.25) ? 'var(--alarm)' : 'var(--idle)'));
          bars.appendChild(h('div', { class: 'smed-col', title: fmtD(x.Day) + ': TB ' + (x.AvgTotal != null ? num(x.AvgTotal, 1) + 'p' : '–') + ' · Mục tiêu ' + (tgt ? num(tgt, 0) + 'p' : '–') + ' · ' + x.Count + ' lần' }, [
            h('div', { class: 'smed-val', text: x.AvgTotal != null ? num(x.AvgTotal, 0) : '' }),
            h('div', { class: 'smed-barw' }, [
              tgt ? h('div', { class: 'smed-tgt', style: 'bottom:' + tgtH + '%' }) : null,
              h('div', { class: 'smed-bar', style: 'height:' + pctH + '%;background:' + col })
            ]),
            h('div', { class: 'smed-day', text: String(x.Day).slice(5).replace('-', '/') })
          ]));
        });
        tBox.appendChild(bars);
        chartRow.appendChild(tBox);
      }
      if (overR.length > 0) {
        var pBox = h('div', { class: 'smed-card' }, [h('h4', { text: 'Pareto nguyên nhân vượt chuẩn SMED' })]);
        var totO = overR.reduce(function (s, x) { return s + x.Count; }, 0), cum = 0;
        var pList = overR.map(function (x) { cum += x.Count; return { name: x.Reason, v: x.Count, cum: totO ? cum * 100 / totO : 0 }; });
        pBox.appendChild(parBars(pList, function (x) { return x.v + ' lần'; }));
        chartRow.appendChild(pBox);
      }
      out.appendChild(chartRow);
    }

    function openExplain(row) {
      var l2 = (L.stopReasonL2 || []).filter(function (x) { return x.reason === 'KHUONKH' || x.reason === 'KHUON'; });
      var seen = {}, opts = [];
      l2.forEach(function (x) { if (!seen[x.name]) { seen[x.name] = 1; opts.push({ id: x.name, name: x.name }); } });
      if (!opts.length) opts = ['Lắp / tháo khuôn', 'Chờ cẩu / thiết bị nâng', 'Lên nhiệt / Sấy liệu', 'Chỉnh thông số đầu lô', 'Chờ QC mẫu đầu', 'Kẹt bu-lông / cơ khí lắp khuôn'].map(function (s) { return { id: s, name: s }; });
      if (row.OverReason && !seen[row.OverReason]) opts.unshift({ id: row.OverReason, name: row.OverReason });
      dialog('Giải trình vượt chuẩn SMED – ' + row.Machine, [
        { name: 'overReason', label: 'Nguyên nhân chính', type: 'select', options: opts, value: row.OverReason || opts[0].id },
        { name: 'overNote', label: 'Chi tiết / biện pháp', value: row.OverNote || '' }
      ], function (v) {
        return api('POST', '/api/analysis/changeovers/' + row.Id + '/explain', v).then(function () { toast('Đã lưu giải trình SMED.'); load(); });
      }, { okText: 'Lưu giải trình', note: row.Mold + ' · Tổng ' + (row.TotalMin != null ? num(row.TotalMin, 1) : '–') + 'p (mục tiêu ' + row.TargetTotalMin + 'p)' });
    }

    var bm = {}; rows.forEach(function (x) { var b = bm[x.Mold] || (bm[x.Mold] = { Mold: x.Mold, n: 0, a: [] }); b.n++; b.a.push(x); });
    cur.byMold = Object.keys(bm).map(function (k) {
      var b = bm[k], valid = b.a.filter(function (x) { return x.Quality !== 'WAIT_MIXED' && x.TotalMin !== null; });
      var onT = valid.filter(function (x) { return x.OnTarget === true; }).length;
      return {
        Label: b.Mold, Mold: b.Mold, Count: b.n, EvalCount: valid.length,
        AvgStop: avg('StopMin', valid), StopMin: avg('StopMin', valid),
        AvgAdj: avg('AdjustMin', b.a), AdjustMin: avg('AdjustMin', b.a),
        AvgTotal: avg('TotalMin', valid), TotalMin: avg('TotalMin', valid),
        OnTargetPct: valid.length ? Math.round(onT * 1000 / valid.length) / 10 : null,
        RedCount: b.a.filter(function (x) { return x.Level === 2; }).length,
        StartupShots: b.a.reduce(function (s, x) { return s + (x.StartupShots || 0); }, 0)
      };
    }).sort(function (a, b) { return (b.TotalMin || 0) - (a.TotalMin || 0); });

    h4('Từng lần lắp khuôn');
    var coCols = [
      { key: 'Machine', label: 'Máy / Cỡ', fmt: function (v, x) {
        var sub = (x.ClampTon ? x.ClampTon + 'T · ' : '') + 'MT ' + x.TargetTotalMin + 'p';
        return h('div', null, [h('b', { text: v }), h('div', { style: 'color:var(--dim);font-size:11px', text: sub })]);
      } },
      { key: 'ChangeType', label: 'Loại', fmt: function (v) { return v === 'UNPLANNED' ? h('span', { class: 'badge', style: 'background:var(--alarm)', text: 'Đột xuất' }) : h('span', { class: 'badge', style: 'background:var(--accent)', text: 'Theo KH' }); } },
      { key: 'Mold', label: 'Khuôn lắp / trước', wrap: true, fmt: function (v, x) {
        return h('div', null, [h('div', { text: v || '' }), x.PrevMold ? h('div', { style: 'color:var(--dim);font-size:11px', text: '← ' + x.PrevMold }) : null]);
      } },
      { key: 'MountTime', label: 'Mốc thời gian', wrap: true, fmt: function (v, x) {
        var a = [x.LastShot ? 'Cuối: ' + fmtDT(x.LastShot).slice(11, 16) : '', 'Ghi: ' + fmtDT(v).slice(0, 16), x.FirstShot ? 'Đầu: ' + fmtDT(x.FirstShot).slice(11, 16) : '', x.StableShot ? 'Ổn định: ' + fmtDT(x.StableShot).slice(11, 16) : ''].filter(Boolean);
        return h('div', { style: 'font-size:12px' }, [h('div', { text: a[1] || '' }), h('div', { style: 'color:var(--dim);font-size:11px', text: [a[0], a[2], a[3]].filter(Boolean).join(' · ') })]);
      } },
      { key: 'StopMin', label: 'Dừng thay', num: true, fmt: function (v, x) {
        if (v === null || v === undefined) return '–';
        return x.ExcludedWaitMin > 0 ? h('div', null, [h('div', { text: mins(v) }), h('div', { style: 'color:var(--dim);font-size:11px', text: 'trừ ' + num(x.ExcludedWaitMin, 0) + 'p chờ' })]) : mins(v);
      } },
      { key: 'AdjustMin', label: 'Chỉnh máy', num: true, fmt: mins },
      { key: 'TotalMin', label: 'Tổng (phút)', num: true, fmt: mins,
        cls: function (v, x) { return x.Quality === 'WAIT_MIXED' ? 'warn' : (x.Level === 2 ? 'bad' : x.Level === 1 ? 'warn' : (x.OnTarget === true ? 'good' : '')); } },
      { key: 'StartupShots', label: 'Shot chỉnh / Phế KĐ', num: true, fmt: function (v, x) {
        if (v === null || v === undefined) return '–';
        var sub = x.StartupParts != null ? (x.ReportedStartupRejects != null ? num(x.ReportedStartupRejects) + '/' + num(x.StartupParts) + ' SP' : num(x.StartupParts) + ' SP') : '';
        return h('div', null, [h('div', { text: num(v) + ' shot' }), sub ? h('div', { style: 'font-size:11px;color:' + (x.RejectGap ? 'var(--alarm)' : 'var(--dim)'), text: sub + (x.RejectGap ? ' (!)' : '') }) : null]);
      } },
      { key: 'TechnicianName', label: 'KTV / Ca', wrap: true, fmt: function (v, x) {
        return h('div', null, [h('div', { text: v || x.CreatedBy || '' }), x.ShiftName ? h('div', { style: 'color:var(--dim);font-size:11px', text: x.ShiftName }) : null]);
      } },
      { key: 'Status', label: 'Trạng thái / Giải trình', wrap: true, fmt: function (v, x) {
        var box = h('div');
        if (v && v !== 'OK') box.appendChild(h('div', { style: 'font-size:12px;color:' + (x.Quality === 'WAIT_MIXED' || x.Quality === 'LATE_LOG' ? 'var(--idle)' : 'var(--dim)'), text: v }));
        if (x.OverReason) box.appendChild(h('div', { style: 'font-size:12px', text: x.OverReason + (x.OverNote ? ' – ' + x.OverNote : '') }));
        if (r.smedInstalled && canExplain && (x.Level === 2 || x.OverReason)) {
          box.appendChild(btn(x.OverReason ? 'Sửa giải trình' : 'Giải trình', function () { openExplain(x); }, x.OverReason ? 'sm' : 'sm danger'));
        }
        return box;
      } }
    ];
    out.appendChild(grid(rows, coCols, { sortId: 'ana-co', empty: 'Không có lần lắp khuôn nào trong khoảng này.' }));

    // Bảng tổng hợp 4 góc nhìn: Theo khuôn | Theo KTV | Theo Ca | Theo cỡ máy
    var aggTabs = [
      ['mold', 'Theo khuôn', cur.byMold],
      ['tech', 'Theo KTV', S.byTech || []],
      ['shift', 'Theo Ca', S.byShift || []],
      ['tier', 'Theo cỡ máy', S.byTier || []]
    ];
    var aggBar = h('div', { class: 'smed-tabs' }), aggBox = h('div'), curAgg = 'mold';
    function drawAgg() {
      Array.prototype.forEach.call(aggBar.children, function (b) { b.classList.toggle('on', b.getAttribute('data-k') === curAgg); });
      var item = aggTabs.filter(function (x) { return x[0] === curAgg; })[0];
      clear(aggBox).appendChild(grid(item[2], [
        { key: 'Label', label: item[1].replace('Theo ', ''), wrap: true },
        { key: 'Count', label: 'Số lần', num: true },
        { key: 'AvgStop', label: 'TB dừng (p)', num: true, fmt: mins },
        { key: 'AvgAdj', label: 'TB chỉnh (p)', num: true, fmt: mins },
        { key: 'AvgTotal', label: 'TB tổng (p)', num: true, fmt: mins },
        { key: 'MedTotal', label: 'Trung vị (p)', num: true, fmt: mins },
        { key: 'OnTargetPct', label: 'Đạt MT %', num: true, fmt: function (v) { return v === null || v === undefined ? '–' : num(v, 0) + '%'; }, cls: function (v) { return v !== null && v !== undefined ? (v >= 80 ? 'good' : v < 50 ? 'bad' : 'warn') : ''; } },
        { key: 'RedCount', label: 'Vượt đỏ', num: true, cls: function (v) { return v > 0 ? 'bad' : ''; } },
        { key: 'StartupShots', label: 'Shot chỉnh', num: true }
      ], { sortId: 'ana-co-' + curAgg, empty: 'Chưa có dữ liệu.' }));
    }
    aggTabs.forEach(function (t) {
      aggBar.appendChild(h('button', { class: 'chip', 'data-k': t[0], text: t[1], onclick: function () { curAgg = t[0]; drawAgg(); } }));
    });
    h4('Tổng hợp SMED');
    out.appendChild(aggBar); out.appendChild(aggBox); drawAgg();
  }

  // ---- Chu kỳ thực tế & lịch sử chu kỳ chuẩn
  function parseCycMs(s) {
    if (typeof s === 'number') return s;
    var p = String(s || '').match(/^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?/);
    return p ? Date.UTC(+p[1], +p[2] - 1, +p[3], +p[4], +p[5], +(p[6] || 0)) : Date.parse(s);
  }
  function cycChart(box, data, moldRow) {
    clear(box);
    var mList = (data && data.machines) || [], stdRaw = (data && data.std) || [];
    var parsedM = mList.map(function (mc) {
      return { name: mc.Machine, pts: (mc.points || []).map(function (p) { return { t: parseCycMs(p[0]), v: Number(p[1]) }; }).filter(function (p) { return isFinite(p.t) && isFinite(p.v); }) };
    }).filter(function (mc) { return mc.pts.length > 0; });
    if (!parsedM.length) { box.appendChild(h('div', { class: 'empty', text: 'Không có dữ liệu chuỗi thời gian.' })); return; }

    var tMin = Infinity, tMax = -Infinity, minV = Infinity, maxV = -Infinity;
    parsedM.forEach(function (mc) {
      mc.pts.forEach(function (p) {
        if (p.t < tMin) tMin = p.t; if (p.t > tMax) tMax = p.t;
        if (p.v < minV) minV = p.v; if (p.v > maxV) maxV = p.v;
      });
    });
    if (tMax <= tMin) { tMin -= 1800e3; tMax += 1800e3; }
    var stdPts = stdRaw.map(function (p) { return { t: parseCycMs(p[0]), v: Number(p[1]) }; }).filter(function (p) { return isFinite(p.t) && isFinite(p.v); });
    stdPts.forEach(function (p) { if (p.v < minV) minV = p.v; if (p.v > maxV) maxV = p.v; });
    var medVal = moldRow && moldRow.Median != null ? Number(moldRow.Median) : null;
    if (medVal !== null && isFinite(medVal)) { if (medVal < minV) minV = medVal; if (medVal > maxV) maxV = medVal; }
    if (maxV - minV < 1e-6) { minV -= 1; maxV += 1; }
    var padY = (maxV - minV) * 0.1, yLo = Math.max(0, minV - padY), yHi = maxV + padY;

    var pal = ['--accent', '--orange', '--run', '--nomold', '--idle', '--slate-500'].map(cssv);
    var cv = h('canvas'); box.appendChild(cv);
    var ML = 46, MR = 12, MT = 10, MB = 24, hoverX = -1;

    function draw() {
      var W = box.clientWidth, H = box.clientHeight;
      if (W < 60 || H < 60) return;
      var dpr = window.devicePixelRatio || 1;
      cv.width = W * dpr; cv.height = H * dpr;
      var g = cv.getContext('2d'); g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, W, H);
      var plotW = W - ML - MR, plotH = H - MT - MB;
      if (plotW < 40 || plotH < 30) return;
      var px = function (t) { return ML + (t - tMin) / (tMax - tMin) * plotW; };
      var py = function (v) { return MT + (yHi - v) / (yHi - yLo) * plotH; };

      g.font = '11.5px "Segoe UI", Arial, sans-serif'; g.textBaseline = 'middle';
      var ySteps = 4;
      for (var yi = 0; yi <= ySteps; yi++) {
        var v = yLo + (yHi - yLo) * yi / ySteps, yy = Math.round(py(v)) + 0.5;
        g.strokeStyle = cssv('--line-soft'); g.lineWidth = 1;
        g.beginPath(); g.moveTo(ML, yy); g.lineTo(W - MR, yy); g.stroke();
        g.fillStyle = cssv('--dim'); g.textAlign = 'right';
        g.fillText(num(v, yHi - yLo < 10 ? 1 : 0), ML - 6, yy);
      }

      var span = tMax - tMin, fmt = span <= 2 * 86400e3 ? 'dt' : 'd';
      var xTicks = Math.max(2, Math.min(W > 500 ? 6 : 3, Math.floor(plotW / 95)));
      g.strokeStyle = cssv('--line'); g.beginPath(); g.moveTo(ML, MT + plotH + 0.5); g.lineTo(W - MR, MT + plotH + 0.5); g.stroke();
      g.fillStyle = cssv('--dim'); g.textBaseline = 'top';
      for (var xi = 0; xi <= xTicks; xi++) {
        var xt = tMin + span * xi / xTicks, xx = px(xt);
        g.beginPath(); g.moveTo(xx, MT + plotH); g.lineTo(xx, MT + plotH + 4); g.stroke();
        g.textAlign = xi === 0 ? 'left' : xi === xTicks ? 'right' : 'center';
        g.fillText(msFmt(xt, fmt), xx, MT + plotH + 6);
      }

      g.save(); g.beginPath(); g.rect(ML, MT, plotW, plotH); g.clip();
      if (stdPts.length) {
        g.strokeStyle = cssv('--alarm'); g.lineWidth = 2; g.setLineDash([7, 5]);
        g.beginPath();
        var sStarted = false, prevSy = 0;
        for (var si = 0; si < stdPts.length; si++) {
          var sx = Math.max(ML, Math.min(W - MR, px(stdPts[si].t))), sy = py(stdPts[si].v);
          if (!sStarted) { g.moveTo(sx, sy); sStarted = true; }
          else { g.lineTo(sx, prevSy); g.lineTo(sx, sy); }
          prevSy = sy;
        }
        if (sStarted) g.lineTo(W - MR, prevSy);
        g.stroke(); g.setLineDash([]);
      }
      if (medVal !== null && isFinite(medVal)) {
        var my = py(medVal);
        g.strokeStyle = cssv('--run'); g.lineWidth = 2; g.setLineDash([2, 4]);
        g.beginPath(); g.moveTo(ML, my); g.lineTo(W - MR, my); g.stroke();
        g.setLineDash([]);
      }
      parsedM.forEach(function (mc, idx) {
        var col = pal[idx % pal.length];
        g.strokeStyle = col; g.fillStyle = col; g.lineWidth = 2; g.lineJoin = 'round';
        g.beginPath();
        for (var i = 0; i < mc.pts.length; i++) {
          var pt = mc.pts[i], x = px(pt.t), y = py(pt.v);
          var brk = i === 0 || (pt.t - mc.pts[i - 1].t > 2 * 3600e3);
          if (brk) g.moveTo(x, y); else g.lineTo(x, y);
        }
        g.stroke();
        for (var j = 0; j < mc.pts.length; j++) {
          var prevGap = j === 0 || (mc.pts[j].t - mc.pts[j - 1].t > 2 * 3600e3);
          var nextGap = j === mc.pts.length - 1 || (mc.pts[j + 1].t - mc.pts[j].t > 2 * 3600e3);
          if (prevGap && nextGap) { g.beginPath(); g.arc(px(mc.pts[j].t), py(mc.pts[j].v), 2.8, 0, 6.3); g.fill(); }
        }
      });
      g.restore();

      if (hoverX >= ML && hoverX <= W - MR) {
        var tH = tMin + (hoverX - ML) / plotW * span;
        var maxDist = Math.max(3600e3, span * 0.03), hits = [];
        parsedM.forEach(function (mc, idx) {
          var best = null, bd = Infinity;
          for (var i = 0; i < mc.pts.length; i++) {
            var d = Math.abs(mc.pts[i].t - tH);
            if (d < bd) { bd = d; best = mc.pts[i]; }
          }
          if (best && bd <= maxDist) hits.push({ name: mc.name, v: best.v, t: best.t, col: pal[idx % pal.length] });
        });
        g.strokeStyle = cssv('--dim'); g.lineWidth = 1; g.setLineDash([4, 3]);
        g.beginPath(); g.moveTo(hoverX + 0.5, MT); g.lineTo(hoverX + 0.5, MT + plotH); g.stroke();
        g.setLineDash([]);
        hits.forEach(function (ht) {
          g.fillStyle = ht.col; g.beginPath(); g.arc(px(ht.t), py(ht.v), 4, 0, 6.3); g.fill();
        });
        var lines = [msFmt(tH, 'dt')].concat(hits.map(function (ht) { return ht.name + ': ' + num(ht.v, 1) + ' s'; }));
        g.font = '12px "Segoe UI", Arial, sans-serif';
        var bw = 0; lines.forEach(function (ln, li) { var w = g.measureText(ln).width + (li > 0 ? 14 : 0); if (w > bw) bw = w; });
        bw += 14; var bh = lines.length * 17 + 10;
        var bx = hoverX + 10 + bw <= W - MR ? hoverX + 10 : Math.max(ML, hoverX - bw - 10), by = MT + 6;
        g.fillStyle = cssv('--surface'); g.strokeStyle = cssv('--line'); g.lineWidth = 1;
        g.fillRect(bx, by, bw, bh); g.strokeRect(bx, by, bw, bh);
        g.textAlign = 'left'; g.textBaseline = 'top';
        lines.forEach(function (ln, li) {
          if (li === 0) { g.fillStyle = cssv('--ink'); g.fillText(ln, bx + 7, by + 5); }
          else {
            g.fillStyle = hits[li - 1].col; g.fillRect(bx + 7, by + 5 + li * 17 + 3, 8, 8);
            g.fillStyle = cssv('--ink'); g.fillText(ln, bx + 20, by + 5 + li * 17);
          }
        });
      }
    }

    function setPos(cx) { var rc = cv.getBoundingClientRect(); hoverX = cx - rc.left; draw(); }
    cv.addEventListener('mousemove', function (e) { setPos(e.clientX); });
    cv.addEventListener('mouseleave', function () { hoverX = -1; draw(); });
    cv.addEventListener('touchstart', function (e) { if (e.touches && e.touches[0]) setPos(e.touches[0].clientX); }, { passive: true });
    cv.addEventListener('touchmove', function (e) { if (e.touches && e.touches[0]) setPos(e.touches[0].clientX); }, { passive: true });
    var ro = new ResizeObserver(function () { if (!box.isConnected) { ro.disconnect(); return; } draw(); });
    ro.observe(box);
    draw();
  }

  function showCyc(r) {
    var isAdmin = state.user && state.user.level >= 3;
    var rows = r.rows || [];
    var loPct = Math.round((r.lo || sysv('cycOutLo') || 0.5) * 100);
    var hiPct = Math.round((r.hi || sysv('cycOutHi') || 1.5) * 100);
    var minS = r.minShots != null ? r.minShots : (sysv('cycMinShots') || 50);
    var devThr = Number(sysv('cycDevPct')); if (isNaN(devThr)) devThr = Number(r.devPct || 10);

    function openSettings() {
      dialog('Cài đặt chu kỳ thực tế', [
        { name: 'cycOutLo', label: 'Lọc shot nhanh (% trung vị)', type: 'num', value: Math.round(sysv('cycOutLo') * 1000) / 10 },
        { name: 'cycOutHi', label: 'Lọc shot chậm (% trung vị)', type: 'num', value: Math.round(sysv('cycOutHi') * 1000) / 10 },
        { name: 'cycMinShots', label: 'Số shot tối thiểu', type: 'int', value: sysv('cycMinShots') },
        { name: 'cycDevPct', label: 'Lệch tô màu (%)', type: 'num', value: sysv('cycDevPct') },
        { name: 'cycAutoEnabled', label: 'Tự động áp dụng chuẩn khi thực tế nhanh hơn', type: 'bool', check: true, value: sysv('cycAutoEnabled') !== false },
        { name: 'cycAutoMinShots', label: 'Tự động áp chuẩn: số shot tối thiểu', type: 'int', value: sysv('cycAutoMinShots') || 1000 },
        { name: 'cycAutoMinDropPct', label: 'Tự động áp chuẩn: giảm ít nhất (%)', type: 'num', value: sysv('cycAutoMinDropPct') != null ? sysv('cycAutoMinDropPct') : 2 },
        { name: 'cycAutoMaxDropPct', label: 'Tự động áp chuẩn: chặn giảm quá (%)', type: 'num', value: sysv('cycAutoMaxDropPct') != null ? sysv('cycAutoMaxDropPct') : 50 },
        { name: 'cycAutoWindowDays', label: 'Tự động áp chuẩn: xét tối đa (ngày)', type: 'int', value: sysv('cycAutoWindowDays') || 30 }
      ], function (v) {
        var loP = Number(v.cycOutLo), hiP = Number(v.cycOutHi), ms = Number(v.cycMinShots), dv = Number(v.cycDevPct);
        var aShots = Number(v.cycAutoMinShots), aMin = Number(v.cycAutoMinDropPct), aMax = Number(v.cycAutoMaxDropPct), aDays = Number(v.cycAutoWindowDays);
        if (!(loP >= 10 && loP <= 95)) throw new Error('Lọc shot nhanh phải từ 10% đến 95%.');
        if (!(hiP >= 105 && hiP <= 500)) throw new Error('Lọc shot chậm phải từ 105% đến 500%.');
        if (!(ms >= 1 && ms <= 100000)) throw new Error('Số shot tối thiểu phải từ 1 đến 100.000.');
        if (!(dv >= 0 && dv <= 100)) throw new Error('Lệch tô màu phải từ 0% đến 100%.');
        if (!(aShots >= 100 && aShots <= 1000000)) throw new Error('Tự động áp chuẩn: số shot tối thiểu phải từ 100 đến 1.000.000.');
        if (!(aMin >= 0 && aMin <= 50)) throw new Error('Tự động áp chuẩn: giảm ít nhất phải từ 0% đến 50%.');
        if (!(aMax >= 5 && aMax <= 90)) throw new Error('Tự động áp chuẩn: chặn giảm quá phải từ 5% đến 90%.');
        if (aMin >= aMax) throw new Error('Tự động áp chuẩn: mức giảm tối thiểu phải nhỏ hơn mức chặn nhiễu tối đa.');
        if (!(aDays >= 1 && aDays <= 92)) throw new Error('Tự động áp chuẩn: số ngày xét phải từ 1 đến 92.');
        return api('POST', '/api/system/settings', { values: {
          cycOutLo: Math.round(loP * 100) / 10000,
          cycOutHi: Math.round(hiP * 100) / 10000,
          cycMinShots: String(Math.round(ms)),
          cycDevPct: String(dv),
          cycAutoEnabled: !!v.cycAutoEnabled,
          cycAutoMinShots: String(Math.round(aShots)),
          cycAutoMinDropPct: String(aMin),
          cycAutoMaxDropPct: String(aMax),
          cycAutoWindowDays: String(Math.round(aDays))
        } }).then(function () {
          return api('GET', '/api/system/ui').then(function (u) { state.sys = u; toast('Đã lưu cài đặt chu kỳ thực tế.'); load(); });
        });
      });
    }

    function openApply(m) {
      var pickMap = { all: Math.round(m.Median * 10) / 10 };
      var pickOpts = [{ id: 'all', name: 'Tất cả máy – ' + num(m.Median, 1) + ' s' }];
      (m.machines || []).forEach(function (mc) {
        var k = 'm:' + mc.MachineId;
        pickMap[k] = Math.round(mc.Median * 10) / 10;
        pickOpts.push({ id: k, name: mc.Machine + ' – ' + num(mc.Median, 1) + ' s' });
      });
      var dlg = dialog('Áp dụng chu kỳ chuẩn', [
        { name: 'moldName', label: 'Khuôn', value: m.Mold, readonly: true },
        { name: 'oldStd', label: 'Chuẩn hiện tại', value: m.Std ? num(m.Std, 1) + ' s' : '–', readonly: true },
        { name: 'pick', label: 'Lấy theo', type: 'select', options: pickOpts, value: 'all' },
        { name: 'std', label: 'Chu kỳ chuẩn mới (s)', type: 'num', value: pickMap.all },
        { name: 'note', label: 'Ghi chú' }
      ], function (v) {
        var stdVal = Number(v.std);
        if (!stdVal || stdVal <= 0 || stdVal > 600) throw new Error('Chu kỳ chuẩn phải lớn hơn 0 và tối đa 600 giây.');
        return api('POST', '/api/analysis/cycles/apply', { mold: m.MoldId, std: v.std, note: v.note }).then(function () {
          cycSelMoldId = m.MoldId;
          toast('Đã cập nhật chu kỳ chuẩn cho ' + m.Mold + '.');
          load();
        });
      }, { okText: 'Áp dụng', okIcon: 'check' });
      dlg.inputs.pick.addEventListener('change', function () {
        dlg.inputs.std.value = cleanNum(pickMap[dlg.inputs.pick.value], 'num');
      });
      var bd = dlg.inputs.note.closest('.body');
      if (bd) bd.appendChild(h('div', { class: 'waitbar', style: 'margin:8px 0 0;color:var(--warn-ink)' }, [tiIcon('alert-triangle'), 'Có hiệu lực từ bây giờ, OEE trước đó giữ nguyên.']));
    }

    if (isAdmin) out.appendChild(h('div', { class: 'cyc-top' }, [btn('Cài đặt', openSettings, '', 'settings')]));
    if (!rows.length) {
      out.appendChild(h('div', { class: 'empty', text: 'Không có cặp khuôn × máy nào đạt số shot tối thiểu.' }));
      info.textContent = '0 khuôn · lọc shot ' + loPct + '%–' + hiPct + '% trung vị · tối thiểu ' + num(minS, 0) + ' shot';
      return;
    }

    if (!cycSelMoldId || !rows.some(function (x) { return x.MoldId === cycSelMoldId; })) cycSelMoldId = rows[0].MoldId;
    var flat = [];
    rows.forEach(function (m) {
      flat.push({ _isMold: true, _mold: m, Mold: m.Mold, Shots: m.Shots, Median: m.Median, P10: m.P10, P90: m.P90, Std: m.Std, StdSince: m.StdSince, DevPct: m.DevPct });
      (m.machines || []).forEach(function (mc) {
        flat.push({ _isMold: false, _mold: m, Mold: mc.Machine, Shots: mc.Shots, Median: mc.Median, P10: mc.P10, P90: mc.P90, Std: null, DevPct: mc.DevPct });
      });
    });

    var cycCols = [
      { key: 'Mold', label: 'Khuôn / Máy', cls: function (v, x) { return x._isMold ? 'cyc-mold' : ''; }, fmt: function (v, x) { return x._isMold ? h('span', { text: v || '', title: v || '' }) : (v || ''); } },
      { key: 'Shots', label: 'Shot', num: true, hideMob: true, cls: function () { return 'cyc-hide-m'; }, fmt: function (v) { return num(v, 0); } },
      { key: 'Median', label: 'Chu kỳ thực (trung vị)', num: true, fmt: function (v) { return v == null ? '' : num(v, 1) + ' s'; } },
      { key: 'P10', label: 'Dao động (10–90%)', num: true, hideMob: true, cls: function () { return 'cyc-hide-m'; }, fmt: function (v, x) { return x.P10 != null && x.P90 != null ? num(x.P10, 1) + ' – ' + num(x.P90, 1) : ''; } },
      { key: 'Std', label: 'Chuẩn hiện tại', num: true, fmt: function (v, x) {
        if (!x._isMold) return '';
        if (!v) return '–';
        var t = num(v, 1) + ' s';
        return x.StdSince ? h('span', { text: t, title: 'từ ' + fmtDT(x.StdSince).slice(0, 16) }) : t;
      } },
      { key: 'DevPct', label: 'Lệch', num: true,
        fmt: function (v) {
          if (v === null || v === undefined) return '';
          var a = Math.abs(v);
          return a < 0.05 ? '0%' : (v > 0 ? '+' : '−') + num(a, a < 10 ? 1 : 0) + '%';
        },
        cls: function (v) {
          if (v === null || v === undefined || Math.abs(v) < devThr) return '';
          return v > 0 ? 'bad' : 'warn';
        }
      }
    ];
    if (isAdmin) {
      cycCols.push({ key: '_act', label: '', hideMob: true, cls: function () { return 'cyc-hide-m'; }, fmt: function (v, x) {
        return x._isMold ? btn('Áp dụng', function (ev) { ev.stopPropagation(); openApply(x._mold); }, 'primary sm', 'check') : '';
      } });
    }

    var detBox = h('div');
    var tblWrap = grid(flat, cycCols, {
      noSort: true,
      rowClass: function (x) { return x._isMold ? ('cyc-m' + (x._mold.MoldId === cycSelMoldId ? ' sel' : '')) : 'cyc-sub'; },
      onRow: function (x) {
        cycSelMoldId = x._mold.MoldId;
        var trs = tblWrap.querySelectorAll('tbody tr'), fi = 0;
        for (var i = 0; i < trs.length && fi < flat.length; i++, fi++) {
          if (flat[fi]._isMold) trs[i].classList.toggle('sel', flat[fi]._mold.MoldId === cycSelMoldId);
        }
        renderDetail(x._mold);
      }
    });
    tblWrap.classList.add('cyc-tbl');
    var ths = tblWrap.querySelectorAll('thead th');
    cycCols.forEach(function (c, i) { if (c.hideMob && ths[i]) ths[i].classList.add('cyc-hide-m'); });

    out.appendChild(tblWrap);
    out.appendChild(detBox);

    var palVars = ['--accent', '--orange', '--run', '--nomold', '--idle', '--slate-500'];
    var SRC_TXT = { goc: 'Ban đầu', sua: 'Sửa danh mục', cyc: 'Áp dụng chu kỳ thực tế', auto: 'Tự động áp dụng' };
    var histCols = [
      { key: 'EffectiveFrom', label: 'Thời điểm áp dụng', fmt: function (v) { return fmtDT(v).slice(0, 16); } },
      { key: 'OldStdCycleSec', label: 'Cũ', num: true, fmt: function (v) { return v == null ? '–' : num(v, 1) + ' s'; } },
      { key: 'StdCycleSec', label: 'Mới', num: true, fmt: function (v) { return v == null ? '–' : num(v, 1) + ' s'; } },
      { key: 'ChangedBy', label: 'Người đổi' },
      { key: 'Source', label: 'Nguồn', fmt: function (v) { return SRC_TXT[v] || v || ''; } },
      { key: 'Note', label: 'Ghi chú', wrap: true }
    ];

    function renderDetail(m) {
      var mySeq = ++cycDetSeq;
      clear(detBox);
      var lg = h('div', { class: 'cyc-lg' });
      var cbox = h('div', { class: 'cyc-cbox' }, [h('div', { class: 'empty', text: 'Đang tải biểu đồ…' })]);
      var mobBtn = isAdmin ? btn('Áp dụng làm chuẩn (' + num(m.Median, 1) + ' s)', function () { openApply(m); }, 'primary cyc-mob-apply', 'check') : null;
      var histWrap = h('div', { class: 'cyc-hist' }, [h('h4', { text: 'Lịch sử chu kỳ chuẩn' }), h('div', { class: 'empty', text: 'Đang tải…' })]);
      detBox.appendChild(h('div', { class: 'cyc-detail' }, [
        h('h4', { class: 'cyc-dtitle', text: m.Mold + ' – chu kỳ theo giờ (trung vị)', title: m.Mold }),
        lg, cbox, mobBtn, histWrap
      ]));

      api('GET', '/api/analysis/cycles/series?' + qs({ mold: m.MoldId, from: from.value, to: to.value, machine: machine.value })).then(function (sd) {
        if (mySeq !== cycDetSeq || !detBox.isConnected) return;
        clear(lg);
        ((sd && sd.machines) || []).forEach(function (mc, idx) {
          if ((mc.points || []).length) lg.appendChild(h('span', null, [h('i', { style: 'border-color:var(' + palVars[idx % palVars.length] + ')' }), mc.Machine]));
        });
        if (m.Std) lg.appendChild(h('span', null, [h('i', { style: 'border-top-style:dashed;border-color:var(--alarm)' }), 'Chuẩn ' + num(m.Std, 1) + ' s']));
        if (m.Median != null) lg.appendChild(h('span', null, [h('i', { style: 'border-top-style:dotted;border-color:var(--run)' }), 'Thực tế ' + num(m.Median, 1) + ' s']));
        cycChart(cbox, sd, m);
      }, function (e) {
        if (mySeq === cycDetSeq && detBox.isConnected) clear(cbox).appendChild(h('div', { class: 'empty', text: e.message || String(e) }));
      });

      api('GET', '/api/analysis/cycles/hist?' + qs({ mold: m.MoldId })).then(function (hr) {
        if (mySeq !== cycDetSeq || !detBox.isConnected) return;
        clear(histWrap).appendChild(h('h4', { text: 'Lịch sử chu kỳ chuẩn' }));
        histWrap.appendChild(grid(Array.isArray(hr) ? hr : [], histCols, { noSort: true, empty: 'Chưa có lịch sử đổi chu kỳ chuẩn.' }));
      }, function (e) {
        if (mySeq === cycDetSeq && detBox.isConnected) clear(histWrap).appendChild(h('div', { class: 'empty', text: e.message || String(e) }));
      });
    }

    var selMold = rows.filter(function (x) { return x.MoldId === cycSelMoldId; })[0] || rows[0];
    renderDetail(selMold);
    info.textContent = num(rows.length, 0) + ' khuôn · lọc shot ' + loPct + '%–' + hiPct + '% trung vị · tối thiểu ' + num(minS, 0) + ' shot';
  }

  // ---- Xuất Excel đúng bảng đang xem
  function xlsx() {
    if (!cur) { toast('Chưa có dữ liệu để xuất.', true); return; }
    var rows = [], H = function (a) { return a.map(function (x) { return { v: x, s: 4 }; }); }, C = function (a) { return a.map(function (x) { return { v: x === undefined ? null : x, s: 6 }; }); };
    function block(title, head, data) { rows.push([{ v: title, s: 3 }]); rows.push(H(head)); data.forEach(function (x) { rows.push(C(x)); }); rows.push([]); }
    var r = cur.r, rg = ' (' + fmtD(from.value) + ' → ' + fmtD(to.value) + (machine.value ? ', máy ' + machine.options[machine.selectedIndex].text : '') + (cur.tab === 'stop' && crew && crew.value ? ' · Tổ ' + crew.options[crew.selectedIndex].text : '') + ')', name;
    var P = function (x) { return x.Parts ? Math.round((x.Defects + x.Startup) * 1e6 / x.Parts) : null; };
    if (cur.tab === 'def') {
      name = 'LoiDuc';
      block('Pareto loại lỗi' + rg, ['Loại lỗi', 'Số lượng', 'Lũy kế %'], cur.list.map(function (x) { return [x.name, x.v, Math.round(x.cum * 10) / 10]; }));
      if (r.installed) block('Theo khuôn', ['Khuôn', 'Shot', 'Sản phẩm', 'Lỗi', 'Phế khởi động', 'PPM'], r.byMold.map(function (x) { return [x.Mold, x.Shots, x.Parts, x.Defects, x.Startup, P(x)]; }));
      block('Theo máy', ['Máy', 'Shot', 'Sản phẩm', 'Lỗi', 'Phế khởi động', 'PPM'], r.byMachine.map(function (x) { return [x.Machine, x.Shots, x.Parts, x.Defects, x.Startup, P(x)]; }));
    } else if (cur.tab === 'stop') {
      name = 'DungMay';
      block('Pareto lý do dừng' + rg, ['Lý do', 'Có kế hoạch', 'Số lần', 'Giờ dừng', 'Lũy kế %'], cur.list.map(function (x) { return [x.name, x.planned ? 'có' : '', x.n, Math.round(x.v / 6) / 10, Math.round(x.cum * 10) / 10]; }));
      block('Theo máy', ['Máy', 'Số lần', 'Giờ dừng', 'Giờ lỗi máy', 'Giờ chưa có lý do', 'Giờ dừng ngắn'], cur.machines.map(function (x) {
        return [x.Machine, x.Stops, Math.round(x.Minutes / 6) / 10, Math.round(x.ErrMinutes / 6) / 10, Math.round(x.NoReason / 6) / 10, Math.round(x.Short / 6) / 10]; }));
    } else if (cur.tab === 'mold') {
      name = 'TheoKhuon';
      block('Hiệu suất theo khuôn' + rg, ['Khuôn', 'Máy', 'Cavity', 'Chu kỳ chuẩn (s)', 'Chu kỳ thực (s)', 'Shot', 'Sản phẩm', 'Giờ chạy', 'Giờ mất do chậm', 'P %', 'Lỗi', 'Q %', 'PPM'],
        r.map(function (x) { return [x.Mold, x.Machines, x.Cavity, x.StdCycle, x.AvgCycle, x.Shots, x.Parts, x.RunHours, x.SlowHours, x.P === null ? null : Math.round(x.P * 1000) / 10, x.Rejects, x.Q === null ? null : Math.round(x.Q * 1000) / 10, x.Ppm]; }));
    } else if (cur.tab === 'cyc') {
      name = 'ChuKyThucTe';
      var cycRows = [];
      (r.rows || []).forEach(function (m) {
        cycRows.push([m.Mold, 'Tất cả', m.Shots, m.Median, m.P10, m.P90, null, m.Std || null, m.StdSince ? fmtDT(m.StdSince).slice(0, 16) : '', m.DevPct]);
        (m.machines || []).forEach(function (mc) {
          cycRows.push([m.Mold, mc.Machine, mc.Shots, mc.Median, mc.P10, mc.P90, mc.Avg, null, '', mc.DevPct]);
        });
      });
      block('Chu kỳ thực tế' + rg, ['Khuôn', 'Máy', 'Shot', 'Trung vị (s)', 'P10 (s)', 'P90 (s)', 'TB (s)', 'Chuẩn hiện tại (s)', 'Chuẩn từ', 'Lệch %'], cycRows);
    } else {
      name = 'ThayKhuon';
      var T = function (v) { return v ? fmtDT(v).slice(0, 16) : ''; }, S = r.summary || {};
      block('Thời gian thay khuôn (SMED)' + rg, ['Máy', 'Lực kẹp (T)', 'Loại', 'Khuôn trước', 'Khuôn lắp', 'Ghi lắp', 'Shot đầu', 'Chạy ổn định', 'Dừng thay (p)', 'Chỉnh máy (p)', 'Tổng (p)', 'Mục tiêu (p)', 'Đạt MT', 'Shot chỉnh', 'Phế KĐ đã nhập', 'KTV', 'Ca', 'Trạng thái', 'Giải trình vượt chuẩn'],
        r.rows.map(function (x) { return [x.Machine, x.ClampTon, x.ChangeType === 'UNPLANNED' ? 'Đột xuất' : 'Theo KH', x.PrevMold, x.Mold, T(x.MountTime), T(x.FirstShot), T(x.StableShot), x.StopMin, x.AdjustMin, x.TotalMin, x.TargetTotalMin, x.OnTarget === true ? 'Đạt' : x.OnTarget === false ? 'Vượt' : '', x.StartupShots, x.ReportedStartupRejects, x.TechnicianName || x.CreatedBy, x.ShiftName, x.Status === 'OK' ? '' : x.Status, [x.OverReason, x.OverNote].filter(Boolean).join(' – ')]; }));
      block('Tổng hợp theo khuôn', ['Khuôn', 'Số lần', 'TB dừng (p)', 'TB chỉnh (p)', 'TB tổng (p)', 'Đạt MT %', 'Vượt đỏ', 'Shot chỉnh'],
        cur.byMold.map(function (x) { var R = function (v) { return v === null || v === undefined ? null : Math.round(v * 10) / 10; }; return [x.Mold, x.Count, R(x.AvgStop), R(x.AvgAdj), R(x.AvgTotal), x.OnTargetPct, x.RedCount, x.StartupShots]; }));
      if (S.byTech && S.byTech.length)
        block('Tổng hợp theo KTV', ['KTV', 'Số lần', 'TB dừng (p)', 'TB chỉnh (p)', 'TB tổng (p)', 'Trung vị (p)', 'Đạt MT %', 'Vượt đỏ', 'Shot chỉnh'],
          S.byTech.map(function (x) { return [x.Label, x.Count, x.AvgStop, x.AvgAdj, x.AvgTotal, x.MedTotal, x.OnTargetPct, x.RedCount, x.StartupShots]; }));
      if (S.byShift && S.byShift.length)
        block('Tổng hợp theo Ca', ['Ca', 'Số lần', 'TB dừng (p)', 'TB chỉnh (p)', 'TB tổng (p)', 'Trung vị (p)', 'Đạt MT %', 'Vượt đỏ', 'Shot chỉnh'],
          S.byShift.map(function (x) { return [x.Label, x.Count, x.AvgStop, x.AvgAdj, x.AvgTotal, x.MedTotal, x.OnTargetPct, x.RedCount, x.StartupShots]; }));
    }
    download(makeXlsx('Phân tích', rows, [34, 18, 18, 16, 16, 16, 16, 14, 14, 14, 12, 14, 16], { plain: true, stylesXml: CS_XLS_STYLES }), 'PhanTich_' + name + '_' + from.value + '_' + to.value + '.xlsx');
  }
  load();
  return stop;
}
