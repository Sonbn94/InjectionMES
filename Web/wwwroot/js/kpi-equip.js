'use strict';

/** Trang KPI Thiết bị & Độ tin cậy (37–40+ máy, lưu trữ 3–5 năm) — đặt cạnh OEE theo ca. */
function pageKpiEquip(page) {
  var L = state.lookups;
  var curYm = (function () { var d = new Date(); return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0'); })();
  var monthIn = h('input', { type: 'month', value: curYm });
  var tab = 'summary';
  var cache = { sum: null, mach: null, bd: null, trend: null };
  var canEd = canEdit('kpiequip');
  var isAdm = state.user && state.user.level >= 3;

  var CAUSES = ['Hỏng cơ khí', 'Hỏng điện / PLC / Servo', 'Hỏng thủy lực / Gia nhiệt', 'Lỗi Robot / Ngoại vi'];
  var COMPS = ['Trục vít & Xilanh', 'Mũi trục vít', 'Servo & Driver', 'Thủy lực & Gia nhiệt', 'Robot', 'Khác'];
  var SOURCES = ['Kho nội bộ', 'Đặt hàng trong nước', 'Đặt hàng nước ngoài'];
  var STATUSES = ['Đang chẩn đoán', 'Đang chờ linh kiện', 'Đang xử lý', 'Đã khắc phục'];
  var DRIVES = ['Điện hoàn toàn', 'Thủy lực', 'Hybrid'];
  var EQ_ST = ['Đang chạy', 'Chờ linh kiện', 'Bảo trì', 'Ngừng dùng'];

  function fmtN(v, d) { return v === null || v === undefined ? '–' : num(v, d === undefined ? 1 : d); }
  function fmtPct(v) { return v === null || v === undefined ? '–' : num(v, 1) + '%'; }
  function fmtVnd(v) { return !v ? '0' : num(v, 0); }
  function stBadge(st) {
    var bg = st === 'Đạt' ? 'var(--run)' : st === 'Cảnh báo' ? 'var(--idle)' : st === 'Chưa đạt' ? 'var(--alarm)' : 'var(--dim)';
    return h('span', { class: 'badge', style: 'background:' + bg, text: st || '–' });
  }
  function kpiValFmt(v, unit) {
    if (v === null || v === undefined) return '–';
    if (unit === '%') return num(v, 2) + '%';
    if (unit === 'Máy' || unit === 'Lần') return num(v, 0);
    return num(v, 1);
  }
  function kpiBox(label, val, sub, color) {
    return h('div', { class: 'anabox' }, [
      h('div', { class: 'anal', text: label }),
      h('div', { class: 'anav', style: 'color:' + (color || 'var(--ink)'), text: val }),
      sub ? h('div', { style: 'font-size:11.5px;color:var(--dim);margin-top:2px', text: sub }) : null
    ]);
  }

  var tabBar = h('div', { class: 'tabs' });
  var tabs = [
    ['summary', 'Tổng quan KPI'],
    ['machines', 'Chi tiết Máy'],
    ['breakdowns', 'Nhật ký Hỏng hóc & LK'],
    ['trend', 'Xu hướng 3 Năm']
  ];
  var tabBtns = {};
  tabs.forEach(function (t) {
    var b = h('button', { type: 'button', class: t[0] === tab ? 'on' : '', text: t[1], onclick: function () { setTab(t[0]); } });
    tabBtns[t[0]] = b;
    tabBar.appendChild(b);
  });

  var todayStr = (function () {
    var d = new Date();
    return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
  })();
  var expMode = h('select', {}, [
    h('option', { value: 'month', text: 'Tháng' }),
    h('option', { value: 'week', text: 'Tuần' })
  ]);
  var dateIn = h('input', { type: 'date', value: todayStr, style: 'display:none' });
  expMode.addEventListener('change', function () {
    dateIn.style.display = expMode.value === 'week' ? '' : 'none';
  });

  var lockInfo = h('span', { class: 'hint' });
  var btnRecalc = isAdm ? btn('Tính lại', function () { doSnapshot('recalc'); }, '', 'refresh') : null;
  var btnTargets = isAdm ? btn('Mục tiêu', openTargetsDialog, '', 'target') : null;
  var btnExport = btn('Xuất Excel', exportExcel5Sheets, '', 'file-spreadsheet');
  var bar = h('div', { class: 'bar' }, [
    h('label', { text: 'Tháng' }), monthIn,
    btn('Xem', function () { loadCurrent(true); }, 'primary', 'refresh'),
    h('label', { text: 'Kỳ xuất' }), expMode, dateIn,
    btnExport, btnTargets, btnRecalc, lockInfo
  ]);

  var body = h('div', { class: 'anaout anaprog', style: 'gap:10px;overflow:auto' });
  page.appendChild(tabBar);
  page.appendChild(bar);
  page.appendChild(body);

  function setTab(t) {
    tab = t;
    Object.keys(tabBtns).forEach(function (k) { tabBtns[k].classList.toggle('on', k === tab); });
    loadCurrent(false);
  }

  function doSnapshot(action) {
    api('POST', '/api/kpiequip/snapshot', { month: monthIn.value, action: action }).then(function () {
      toast('Đã tính lại số liệu tháng ' + monthIn.value);
      loadCurrent(true);
    }, fail);
  }

  function updateLockUi(sum) {
    if (!sum || !sum.installed) { lockInfo.textContent = ''; return; }
    lockInfo.textContent = sum.cutoffLabel || (sum.isLocked ? 'Đã chốt tròn tháng' : '');
  }

  function loadCurrent(force) {
    if (force) { cache.sum = null; cache.mach = null; cache.bd = null; cache.trend = null; }
    if (tab === 'summary') loadSummary();
    else if (tab === 'machines') loadMachines();
    else if (tab === 'breakdowns') loadBreakdowns();
    else loadTrend();
  }

  // ---- TAB 1: TONG QUAN KPI
  function renderSummary(d) {
    updateLockUi(d);
    clear(body);
    if (!d.installed) { body.appendChild(h('div', { class: 'card', text: 'Chưa cài đặt bảng KPI Thiết bị (SQL 104).' })); return; }
    var t = d.totals || {};
    var km = {}; (d.kpis || []).forEach(function (x) { km[x.code] = x; });
    var oeeV = km.OEE && km.OEE.actual;
    var avV = km.AVAIL && km.AVAIL.actual;
    var mtbfV = km.MTBF && km.MTBF.actual;
    var mtbrV = km.MTBR && km.MTBR.actual;
    var mtbiV = km.MTBI && km.MTBI.actual;
    var mttrV = km.MTTR && km.MTTR.actual;
    var mwtV = km.MWT && km.MWT.actual;

    var cards = h('div', { class: 'anakpi' }, [
      kpiBox('OEE xưởng', fmtPct(oeeV), 'A ' + fmtPct(avV), oeeV >= 80 ? 'var(--run)' : oeeV >= 60 ? 'var(--idle)' : 'var(--alarm)'),
      kpiBox('MTBF (Hỏng >1h)', fmtN(mtbfV, 0) + ' h', '12T: ' + fmtN(t.mtbf12M, 0) + ' h (' + (t.bd12M || 0) + ' lần)', 'var(--accent-ink)'),
      kpiBox('MTBR (Sửa/LK)', fmtN(mtbrV, 0) + ' h', '12T: ' + fmtN(t.mtbr12M, 0) + ' h (' + (t.rep12M || 0) + ' lượt)', 'var(--accent-ink)'),
      kpiBox('MTBI (Gián đoạn)', fmtN(mtbiV, 1) + ' h', 'Chạy ' + fmtN(t.runH, 0) + ' h', 'var(--ink)'),
      kpiBox('MTTR / MWT', fmtN(mttrV, 1) + 'h / ' + fmtN(mwtV, 1) + 'h', 'Sửa ' + fmtN(t.repairH, 1) + 'h · Chờ LK ' + fmtN(t.waitH, 1) + 'h', 'var(--idle)'),
      kpiBox('Chi phí LK (VNĐ)', fmtVnd(t.partsCostVnd), 'PM: ' + fmtN(t.pmH, 1) + ' h', 'var(--ink)')
    ]);
    body.appendChild(cards);

    var kCols = [
      { key: 'sort', label: 'STT', num: true },
      { key: 'group', label: 'Nhóm KPI' },
      { key: 'name', label: 'Chỉ số KPI' },
      { key: 'unit', label: 'ĐVT' },
      { key: 'actual', label: 'Thực tế', num: true, fmt: function (v, r) { return kpiValFmt(v, r.unit); } },
      { key: 'target', label: 'Mục tiêu', num: true, fmt: function (v, r) { return r.direction + ' ' + kpiValFmt(v, r.unit); } },
      { key: 'diff', label: 'Chênh lệch', num: true, fmt: function (v, r) { return v === null || v === undefined ? '–' : (v > 0 ? '+' : '') + kpiValFmt(v, r.unit); } },
      { key: 'status', label: 'Đánh giá', fmt: stBadge }
    ];
    body.appendChild(h('h4', { text: 'Bảng tổng hợp 17 chỉ số KPI' }));
    body.appendChild(grid(d.kpis || [], kCols));

    var cCols = [
      { key: 'cause', label: 'Nhóm nguyên nhân' },
      { key: 'count', label: 'Số sự cố', num: true },
      { key: 'repairH', label: 'Sửa chữa (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'waitH', label: 'Chờ LK (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'totalH', label: 'Tổng dừng (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'costVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd }
    ];
    var compCols = [
      { key: 'component', label: 'Cụm linh kiện (MTBR)' },
      { key: 'count', label: 'Số lượt', num: true },
      { key: 'mtbrH', label: 'MTBR cụm (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
      { key: 'repairH', label: 'Sửa (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'waitH', label: 'Chờ LK (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'costVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd }
    ];
    var split = h('div', { style: 'display:grid;grid-template-columns:repeat(auto-fit,minmax(320px,1fr));gap:10px' }, [
      h('div', { class: 'anaout' }, [h('h4', { text: 'Phân tích theo nhóm nguyên nhân' }), grid(d.causes || [], cCols)]),
      h('div', { class: 'anaout' }, [h('h4', { text: 'MTBR theo cụm linh kiện' }), grid(d.components || [], compCols)])
    ]);
    body.appendChild(split);
  }

  function loadSummary() {
    var ym = monthIn.value || curYm;
    if (cache.sum && cache.sum.month === ym) { renderSummary(cache.sum); return; }
    clear(body);
    body.appendChild(h('div', { class: 'hint', text: 'Đang tải…' }));
    api('GET', '/api/kpiequip/summary?month=' + encodeURIComponent(ym)).then(function (d) {
      cache.sum = d;
      renderSummary(d);
    }, fail);
  }

  // ---- TAB 2: CHI TIET 37-40 MAY
  function renderMachines(d) {
    clear(body);
    var rows = d.rows || [];
    var cols = [
      { key: 'code', label: 'Máy' },
      { key: 'area', label: 'Dãy' },
      { key: 'driveType', label: 'Truyền động' },
      { key: 'clampTon', label: 'Tấn', num: true },
      { key: 'manufactureDate', label: 'Tháng/Năm SX' },
      { key: 'equipStatus', label: 'Trạng thái' },
      { key: 'oee', label: 'OEE', num: true, fmt: fmtPct },
      { key: 'avail', label: 'Avail', num: true, fmt: fmtPct },
      { key: 'runH', label: 'Chạy (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'bdCount', label: 'Hỏng >1h', num: true },
      { key: 'mtbf', label: 'MTBF (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
      { key: 'mtbf12M', label: 'MTBF 12T', num: true, fmt: function (v) { return fmtN(v, 0); } },
      { key: 'mtbr', label: 'MTBR (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
      { key: 'mtbi', label: 'MTBI (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'mttr', label: 'MTTR (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'mwt', label: 'MWT (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'microCount', label: 'Dừng ngắn', num: true },
      { key: 'repairH', label: 'Sửa (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'waitH', label: 'Chờ LK (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'pmH', label: 'PM (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
      { key: 'partsCostVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd },
      { key: 'mesOnlinePct', label: 'MES %', num: true, fmt: fmtPct }
    ];
    var g = grid(rows, cols, {
      onRow: function (r) { openMachineDetailModal(r, monthIn.value || curYm); }
    });
    body.appendChild(g);
  }

  function loadMachines() {
    var ym = monthIn.value || curYm;
    if (cache.mach && cache.mach.month === ym) { renderMachines(cache.mach); return; }
    clear(body);
    body.appendChild(h('div', { class: 'hint', text: 'Đang tải…' }));
    api('GET', '/api/kpiequip/machines?month=' + encodeURIComponent(ym)).then(function (d) {
      cache.mach = d;
      renderMachines(d);
    }, fail);
  }

  function openMachineDetailModal(r, ym) {
    var close = function () { ov.remove(); document.removeEventListener('keydown', onEsc); };
    function onEsc(e) {
      if (e.key === 'Escape') {
        var all = document.querySelectorAll('.overlay');
        if (!all.length || all[all.length - 1] === ov) { e.preventDefault(); close(); }
      }
    }
    var metaTxt = [
      r.area || null,
      r.driveType || null,
      r.clampTon ? (r.clampTon + 'T') : null,
      r.manufactureDate ? ('SX ' + r.manufactureDate) : null,
      r.equipStatus || null,
      r.mesOnlinePct !== null && r.mesOnlinePct !== undefined ? ('MES ' + fmtPct(r.mesOnlinePct)) : null
    ].filter(Boolean).join(' · ');

    var cards = h('div', { class: 'anakpi' }, [
      kpiBox('OEE máy', fmtPct(r.oee), 'A ' + fmtPct(r.avail) + ' · P ' + fmtPct(r.perf) + ' · Q ' + fmtPct(r.qual), r.oee >= 80 ? 'var(--run)' : r.oee >= 60 ? 'var(--idle)' : 'var(--alarm)'),
      kpiBox('Giờ chạy / KH', fmtN(r.runH, 1) + ' h', 'Kế hoạch ' + fmtN(r.plannedH, 1) + ' h', 'var(--ink)'),
      kpiBox('MTBF (Hỏng >1h)', fmtN(r.mtbf, 0) + ' h', '12T: ' + fmtN(r.mtbf12M, 0) + ' h · ' + (r.bdCount || 0) + ' lần', 'var(--accent-ink)'),
      kpiBox('MTBR / MTBI', fmtN(r.mtbr, 0) + 'h / ' + fmtN(r.mtbi, 1) + 'h', 'Dừng ngắn: ' + (r.microCount || 0) + ' lần', 'var(--accent-ink)'),
      kpiBox('MTTR / MWT', fmtN(r.mttr, 1) + 'h / ' + fmtN(r.mwt, 1) + 'h', 'Sửa ' + fmtN(r.repairH, 1) + 'h · Chờ LK ' + fmtN(r.waitH, 1) + 'h', 'var(--idle)'),
      kpiBox('Chi phí LK (VNĐ)', fmtVnd(r.partsCostVnd), 'PM: ' + fmtN(r.pmH, 1) + ' h', 'var(--ink)')
    ]);

    var bdBox = h('div', { class: 'anaout' }, [h('h4', { text: 'Sự cố hỏng hóc & linh kiện trong tháng ' + ym }), h('div', { class: 'hint', text: 'Đang tải…' })]);
    var trBox = h('div', { class: 'anaout' }, [h('h4', { text: 'Xu hướng 12 tháng gần nhất' }), h('div', { class: 'hint', text: 'Đang tải…' })]);

    var dlgBody = h('div', { class: 'body', style: 'display:flex;flex-direction:column;gap:10px' }, [
      metaTxt ? h('div', { class: 'hint', text: metaTxt }) : null,
      cards,
      bdBox,
      trBox
    ]);
    var head = h('div', { class: 'dlghead' }, [
      h('h3', { text: 'Chi tiết máy ' + r.code + ' – Tháng ' + ym }),
      h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', title: 'Đóng (Esc)', onclick: close }, '✕')
    ]);
    var foot = h('div', { class: 'foot' }, [btn('Đóng', close, 'primary')]);
    var dlg = h('div', { class: 'dialog wide', style: 'width:960px', role: 'dialog', 'aria-modal': 'true' }, [head, dlgBody, foot]);
    var ov = h('div', { class: 'overlay' }, dlg);
    ov.addEventListener('click', function (e) { if (e.target === ov) close(); });
    document.addEventListener('keydown', onEsc);
    document.body.appendChild(ov);

    Promise.all([
      api('GET', '/api/kpiequip/breakdowns?machineId=' + encodeURIComponent(r.machineId) + '&month=' + encodeURIComponent(ym)),
      api('GET', '/api/kpiequip/trend?months=12&machineId=' + encodeURIComponent(r.machineId) + '&month=' + encodeURIComponent(ym))
    ]).then(function (res) {
      var bdRows = (res[0] && res[0].rows) || [];
      clear(bdBox);
      bdBox.appendChild(h('h4', { text: 'Sự cố hỏng hóc & linh kiện trong tháng ' + ym + ' (' + bdRows.length + ')' }));
      var bdCols = [
        { key: 'Code', label: 'Mã' },
        { key: 'StartTime', label: 'Phát sinh', fmt: fmtDT },
        { key: 'EventKind', label: 'Loại', fmt: function (v) { return v === 'MINOR_REPAIR' ? 'Sửa/LK ≤1h' : 'Hỏng lớn >1h'; } },
        { key: 'CauseGroup', label: 'Nhóm nguyên nhân' },
        { key: 'ComponentGroup', label: 'Cụm LK' },
        { key: 'Description', label: 'Mô tả sự cố' },
        { key: 'PartName', label: 'Linh kiện' },
        { key: 'PartsCostVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd },
        { key: 'Status', label: 'Trạng thái' }
      ];
      bdBox.appendChild(grid(bdRows, bdCols, {
        empty: 'Không có sự cố hỏng lớn / linh kiện trong tháng này.',
        onRow: canEd ? function (b) { openBdDialog(b); } : null
      }));

      var trRows = (res[1] && res[1].rows) || [];
      clear(trBox);
      trBox.appendChild(h('h4', { text: 'Xu hướng 12 tháng gần nhất – ' + r.code }));
      var trCols = [
        { key: 'month', label: 'Tháng' },
        { key: 'oee', label: 'OEE', num: true, fmt: fmtPct },
        { key: 'avail', label: 'Avail', num: true, fmt: fmtPct },
        { key: 'runH', label: 'Chạy (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
        { key: 'bdCount', label: 'Hỏng >1h', num: true },
        { key: 'mtbf', label: 'MTBF (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
        { key: 'mtbr', label: 'MTBR (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
        { key: 'mtbi', label: 'MTBI (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
        { key: 'mttr', label: 'MTTR (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
        { key: 'mwt', label: 'MWT (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
        { key: 'partsCostVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd }
      ];
      trBox.appendChild(grid(trRows, trCols));
    }, fail);
  }

  // ---- TAB 3: NHAT KY HONG HOC & LINH KIEN
  function loadBreakdowns() {
    var ym = monthIn.value || curYm;
    clear(body);
    var mSel = sel(L.machines, null, true);
    var allChk = h('input', { type: 'checkbox' });
    var subBar = h('div', { class: 'bar' }, [
      h('label', { text: 'Máy' }), mSel,
      h('label', { style: 'display:inline-flex;align-items:center;gap:4px' }, [allChk, h('span', { text: 'Tất cả thời gian' })]),
      btn('Lọc', fetchBd),
      canEd ? btn('Thêm sự cố / LK', function () { openBdDialog(null); }, 'primary', 'plus') : null
    ]);
    var listWrap = h('div', { style: 'flex:1;min-height:0;display:flex;flex-direction:column' });
    body.appendChild(subBar);
    body.appendChild(listWrap);

    function fetchBd() {
      clear(listWrap);
      listWrap.appendChild(h('div', { class: 'hint', style: 'padding:10px', text: 'Đang tải…' }));
      var q = '?machineId=' + encodeURIComponent(mSel.value || 0) + (allChk.checked ? '' : '&month=' + encodeURIComponent(ym));
      api('GET', '/api/kpiequip/breakdowns' + q).then(function (d) {
        cache.bd = d;
        clear(listWrap);
        var cols = [
          { key: 'Code', label: 'Mã' },
          { key: 'StartTime', label: 'Phát sinh', fmt: fmtDT },
          { key: 'MachineCode', label: 'Máy' },
          { key: 'EventKind', label: 'Loại', fmt: function (v) { return v === 'MINOR_REPAIR' ? 'Sửa/LK ≤1h' : 'Hỏng lớn >1h'; } },
          { key: 'CauseGroup', label: 'Nhóm nguyên nhân' },
          { key: 'ComponentGroup', label: 'Cụm LK' },
          { key: 'Description', label: 'Mô tả sự cố' },
          { key: 'PartName', label: 'Linh kiện' },
          { key: 'PartSource', label: 'Nguồn LK' },
          { key: 'PartsCostVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd },
          { key: 'Status', label: 'Trạng thái' }
        ];
        listWrap.appendChild(grid(d.rows || [], cols, {
          onRow: canEd ? function (r) { openBdDialog(r); } : null
        }));
      }, fail);
    }
    fetchBd();
  }

  function dtLocalVal(v) {
    if (!v) return '';
    return String(v).replace(' ', 'T').slice(0, 16);
  }

  function openBdDialog(r) {
    var mOpts = (L.machines || []).map(function (x) { return { id: x.id, name: x.name }; });
    var defMid = r ? r.MachineId : (mOpts.length ? mOpts[0].id : 0);
    var d = dialog(r ? ('Sửa sự cố ' + r.Code) : 'Thêm sự cố hỏng hóc & linh kiện', [
      { name: 'machineId', label: 'Máy đúc', type: 'select', value: defMid, options: mOpts },
      { name: 'eventKind', label: 'Phân loại', type: 'select', value: (r && r.EventKind === 'MINOR_REPAIR') ? 'MINOR_REPAIR' : 'MAJOR',
        options: [{ id: 'MAJOR', name: 'Hỏng lớn (> 1 giờ)' }, { id: 'MINOR_REPAIR', name: 'Sửa chữa / thay linh kiện nhỏ (≤ 1 giờ)' }] },
      { name: 'causeGroup', label: 'Nhóm nguyên nhân', type: 'select', value: (r && r.CauseGroup) || CAUSES[0],
        options: CAUSES.map(function (x) { return { id: x, name: x }; }) },
      { name: 'componentGroup', label: 'Cụm linh kiện (MTBR)', type: 'select', value: (r && r.ComponentGroup) || COMPS[0],
        options: COMPS.map(function (x) { return { id: x, name: x }; }) },
      { name: 'description', label: 'Mô tả sự cố', type: 'text', value: (r && r.Description) || '' },
      { name: 'partName', label: 'Linh kiện cần thay', type: 'text', value: (r && r.PartName) || '' },
      { name: 'partSource', label: 'Nguồn linh kiện', type: 'select', value: (r && r.PartSource) || '',
        options: [{ id: '', name: '–' }].concat(SOURCES.map(function (x) { return { id: x, name: x }; })) },
      { name: 'startTime', label: 'Thời điểm phát sinh', type: 'datetime-local', value: r ? dtLocalVal(r.StartTime) : localInput(new Date()) },
      { name: 'waitPartsStart', label: 'Bắt đầu chờ linh kiện', type: 'datetime-local', value: r ? dtLocalVal(r.WaitPartsStart) : '' },
      { name: 'waitPartsEnd', label: 'Kết thúc chờ linh kiện', type: 'datetime-local', value: r ? dtLocalVal(r.WaitPartsEnd) : '' },
      { name: 'fixedAt', label: 'Thời điểm sửa xong', type: 'datetime-local', value: r ? dtLocalVal(r.FixedAt) : '' },
      { name: 'repairHoursOverride', label: 'Giờ sửa thực tế (trống = tự tính)', type: 'num',
        value: r && r.RepairHoursOverride !== null && r.RepairHoursOverride !== undefined ? r.RepairHoursOverride : '' },
      { name: 'partsCostVnd', label: 'Chi phí linh kiện (VNĐ)', type: 'count', value: r ? (r.PartsCostVnd || 0) : 0 },
      { name: 'status', label: 'Trạng thái xử lý', type: 'select', value: (r && r.Status) || STATUSES[0],
        options: STATUSES.map(function (x) { return { id: x, name: x }; }) },
      { name: 'note', label: 'Ghi chú', type: 'text', value: (r && r.Note) || '' }
    ], function (v) {
      if (!String(v.description || '').trim()) throw new Error('Chưa nhập mô tả sự cố.');
      return api('POST', '/api/kpiequip/breakdowns', {
        breakdownId: r ? r.BreakdownId : 0,
        machineId: Number(v.machineId),
        eventKind: v.eventKind,
        causeGroup: v.causeGroup,
        componentGroup: v.componentGroup,
        description: String(v.description).trim(),
        partName: String(v.partName || '').trim(),
        partSource: v.partSource || '',
        startTime: v.startTime,
        waitPartsStart: v.waitPartsStart,
        waitPartsEnd: v.waitPartsEnd,
        fixedAt: v.fixedAt,
        repairHoursOverride: v.repairHoursOverride === '' ? null : Number(v.repairHoursOverride),
        partsCostVnd: Number(v.partsCostVnd || 0),
        status: v.status,
        note: String(v.note || '').trim()
      }).then(function () { toast('Đã lưu phiếu sự cố'); cache.sum = null; cache.mach = null; loadBreakdowns(); });
    }, { wide: true });

    if (r) {
      var foot = document.querySelector('.overlay:last-of-type .foot');
      if (foot) {
        var delBtn = btn('Xóa phiếu', function () {
          if (!confirm('Xóa phiếu sự cố ' + r.Code + '?')) return;
          api('DELETE', '/api/kpiequip/breakdowns/' + r.BreakdownId).then(function () {
            toast('Đã xóa ' + r.Code);
            d.close();
            cache.sum = null; cache.mach = null;
            loadBreakdowns();
          }, fail);
        }, 'danger', 'trash');
        delBtn.style.marginRight = 'auto';
        foot.insertBefore(delBtn, foot.firstChild);
      }
    }
  }

  // ---- TAB 4: XU HUONG 3 NAM (12 / 24 / 36 THANG)
  function loadTrend() {
    clear(body);
    var mSel = sel(L.machines, null, true);
    var rangeSel = h('select', {}, [
      h('option', { value: '12', text: '12 tháng' }),
      h('option', { value: '24', text: '24 tháng' }),
      h('option', { value: '36', text: '36 tháng (3 năm)', selected: true })
    ]);
    var subBar = h('div', { class: 'bar' }, [
      h('label', { text: 'Phạm vi' }), mSel,
      h('label', { text: 'Kỳ' }), rangeSel,
      btn('Xem xu hướng', fetchTrend, 'primary')
    ]);
    var wrap = h('div', { style: 'flex:1;min-height:0;display:flex;flex-direction:column' });
    body.appendChild(subBar);
    body.appendChild(wrap);

    function fetchTrend() {
      clear(wrap);
      wrap.appendChild(h('div', { class: 'hint', style: 'padding:10px', text: 'Đang tải…' }));
      var q = '?months=' + encodeURIComponent(rangeSel.value) + '&machineId=' + encodeURIComponent(mSel.value || 0) + '&month=' + encodeURIComponent(monthIn.value || curYm);
      api('GET', '/api/kpiequip/trend' + q).then(function (d) {
        cache.trend = d;
        clear(wrap);
        var cols = [
          { key: 'month', label: 'Tháng' },
          { key: 'isLocked', label: 'Chốt', fmt: function (v) { return v ? '🔒' : 'Mở'; } },
          { key: 'oee', label: 'OEE', num: true, fmt: fmtPct },
          { key: 'avail', label: 'Avail', num: true, fmt: fmtPct },
          { key: 'perf', label: 'Perf', num: true, fmt: fmtPct },
          { key: 'qual', label: 'Qual', num: true, fmt: fmtPct },
          { key: 'runH', label: 'Chạy (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
          { key: 'bdCount', label: 'Hỏng >1h', num: true },
          { key: 'mtbf', label: 'MTBF (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
          { key: 'mtbr', label: 'MTBR (h)', num: true, fmt: function (v) { return fmtN(v, 0); } },
          { key: 'mtbi', label: 'MTBI (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
          { key: 'mttr', label: 'MTTR (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
          { key: 'mwt', label: 'MWT (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
          { key: 'microCount', label: 'Dừng ngắn', num: true },
          { key: 'repairH', label: 'Sửa (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
          { key: 'waitH', label: 'Chờ LK (h)', num: true, fmt: function (v) { return fmtN(v, 1); } },
          { key: 'partsCostVnd', label: 'Chi phí LK', num: true, fmt: fmtVnd }
        ];
        wrap.appendChild(grid(d.rows || [], cols));
      }, fail);
    }
    fetchTrend();
  }

  // ---- MUC TIEU KPI THEO NAM
  function openTargetsDialog() {
    var yr = Number((monthIn.value || curYm).slice(0, 4));
    api('GET', '/api/kpiequip/targets?year=' + yr).then(function (d) {
      var rows = d.rows || [];
      var flds = rows.map(function (r) {
        return {
          name: r.KpiCode,
          label: r.KpiCode + ' · ' + r.KpiName + ' (' + r.Direction + ' ' + r.Unit + ')',
          type: 'num',
          value: r.TargetValue
        };
      });
      dialog('Mục tiêu KPI Thiết bị năm ' + yr, flds, function (v) {
        var items = rows.map(function (r) { return { code: r.KpiCode, target: Number(v[r.KpiCode] || 0) }; });
        return api('POST', '/api/kpiequip/targets', { year: yr, items: items }).then(function () {
          toast('Đã lưu mục tiêu năm ' + yr);
          loadCurrent(true);
        });
      }, { wide: true });
    }, fail);
  }

  // ---- XUAT EXCEL THEO TUNG TAB
  function exportExcel5Sheets() {
    if (expMode.value === 'week') {
      if (!dateIn.value) { toast('Chọn ngày trong tuần cần xuất.', true); return; }
      window.location.href = '/api/kpiequip/export?week=' + encodeURIComponent(dateIn.value);
      return;
    }
    var ym = monthIn.value || curYm;
    if (tab === 'summary') {
      // Tab Tong quan KPI: xuat dung form file mau 5 sheet (cong thuc + mau nen + 2 bieu do)
      window.location.href = '/api/kpiequip/export?month=' + encodeURIComponent(ym);
      return;
    }
    if (tab === 'machines') {
      var pMach = (cache.mach && cache.mach.month === ym) ? Promise.resolve(cache.mach) : api('GET', '/api/kpiequip/machines?month=' + encodeURIComponent(ym));
      pMach.then(function (d) {
        var rows = [['Mã máy', 'Dãy', 'Truyền động', 'Lực kẹp (T)', 'Tháng/Năm SX', 'Trạng thái', 'OEE (%)', 'Avail (%)', 'Chạy (h)', 'Hỏng >1h', 'MTBF (h)', 'MTBF 12T', 'MTBR (h)', 'MTBI (h)', 'MTTR (h)', 'MWT (h)', 'Dừng ngắn', 'Sửa (h)', 'Chờ LK (h)', 'PM (h)', 'Chi phí LK', 'MES (%)']].concat(
          (d.rows || []).map(function (r) {
            return [r.code, r.area, r.driveType, r.clampTon, r.manufactureDate, r.equipStatus, r.oee, r.avail, r.runH, r.bdCount, r.mtbf, r.mtbf12M, r.mtbr, r.mtbi, r.mttr, r.mwt, r.microCount, r.repairH, r.waitH, r.pmH, r.partsCostVnd, r.mesOnlinePct];
          })
        );
        download(makeXlsx('Chi tiết Máy', rows, [10, 10, 16, 10, 14, 14, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 14, 10]), 'ChiTietMay_KPI_' + ym + '.xlsx');
      }, fail);
      return;
    }
    if (tab === 'breakdowns') {
      var pBd = cache.bd ? Promise.resolve(cache.bd) : api('GET', '/api/kpiequip/breakdowns?month=' + encodeURIComponent(ym));
      pBd.then(function (d) {
        var rows = [['Mã', 'Phát sinh', 'Máy', 'Loại', 'Nhóm nguyên nhân', 'Cụm LK', 'Mô tả sự cố', 'Linh kiện', 'Nguồn LK', 'Chi phí LK (VNĐ)', 'Trạng thái']].concat(
          (d.rows || []).map(function (r) {
            return [r.Code, fmtDT(r.StartTime), r.MachineCode, r.EventKind === 'MINOR_REPAIR' ? 'Sửa/LK ≤1h' : 'Hỏng lớn >1h', r.CauseGroup, r.ComponentGroup, r.Description, r.PartName, r.PartSource, r.PartsCostVnd, r.Status];
          })
        );
        download(makeXlsx('Nhật ký Sự cố & LK', rows, [14, 18, 10, 14, 22, 18, 36, 22, 18, 16, 18]), 'NhatKySuCo_' + ym + '.xlsx');
      }, fail);
      return;
    }
    // Tab Xu huong 3 Nam
    var pTr = cache.trend ? Promise.resolve(cache.trend) : api('GET', '/api/kpiequip/trend?months=36&month=' + encodeURIComponent(ym));
    pTr.then(function (d) {
      var rows = [['Tháng', 'Chốt', 'OEE (%)', 'Avail (%)', 'Perf (%)', 'Qual (%)', 'Chạy (h)', 'Hỏng >1h', 'MTBF (h)', 'MTBR (h)', 'MTBI (h)', 'MTTR (h)', 'MWT (h)', 'Dừng ngắn', 'Sửa (h)', 'Chờ LK (h)', 'Chi phí LK']].concat(
        (d.rows || []).map(function (r) {
          return [r.month, r.isLocked ? 'Đã chốt' : 'Đang mở', r.oee, r.avail, r.perf, r.qual, r.runH, r.bdCount, r.mtbf, r.mtbr, r.mtbi, r.mttr, r.mwt, r.microCount, r.repairH, r.waitH, r.partsCostVnd];
        })
      );
      download(makeXlsx('Xu hướng KPI', rows, [10, 12, 10, 10, 10, 10, 12, 10, 10, 10, 10, 10, 10, 10, 10, 10, 14]), 'XuHuongKPI_' + ym + '.xlsx');
    }, fail);
  }

  loadSummary();
}
