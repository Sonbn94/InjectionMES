// ------------------------------------------------------------ Menu & tiêu đề (27/11/2026 – Quản trị)
function pageMenuCfg(page) {
  var hubs = HUBS.map(function (x) { return { id: x.id, title: x.title, icon: x.icon || '', custom: !!x.custom, pages: x.pages.slice() }; }),
    pg = {}, out = null, dirty = false, mst = { q: '', grp: '' }, N = null;
  PAGES.filter(function (p) { return !p.hidden; }).forEach(function (p) { pg[p.id] = { title: p.title, short: p.short || '', icon: p.icon || '' }; });
  var keep = null;   // nút ▲▼ vừa bấm – vẽ lại xong giữ nguyên vị trí cuộn và đặt lại con trỏ ở đúng nút đó (không nhảy lên đầu trang)
  function scroller() { for (var e = out; e; e = e.parentElement) { var cs = getComputedStyle(e); if ((cs.overflowY === 'auto' || cs.overflowY === 'scroll') && e.scrollHeight > e.clientHeight) return e; } return document.scrollingElement || document.documentElement; }
  function mv(a, i, d, key) { var j = i + d; if (j < 0 || j >= a.length) return; var t = a[i]; a[i] = a[j]; a[j] = t; dirty = true; keep = { k: key, d: d }; draw(); }
  function pickIcon(cur, set) { iconPick(cur).then(function (n) { set(n); dirty = true; draw(); }, function () { }); }
  function iconBtn(name, set) { return h('button', { type: 'button', class: 'btn micon', title: 'Đổi biểu tượng', onclick: function () { pickIcon(name, set); } }, tiIcon(name) || '•'); }
  function arrows(a, i, key) { return [h('button', { type: 'button', class: 'btn mmv', title: 'Lên', 'data-k': key, 'data-d': '-1', disabled: i === 0, onclick: function () { mv(a, i, -1, key); } }, '▲'), h('button', { type: 'button', class: 'btn mmv', title: 'Xuống', 'data-k': key, 'data-d': '1', disabled: i === a.length - 1, onclick: function () { mv(a, i, 1, key); } }, '▼')]; }
  function draw() {
    var sc = scroller(), top = sc.scrollTop;
    drawBody();
    sc.scrollTop = top;
    if (keep) {
      var b = out.querySelector('[data-k="' + keep.k + '"][data-d="' + keep.d + '"]');
      if (!b || b.disabled) b = out.querySelector('[data-k="' + keep.k + '"][data-d="' + (-keep.d) + '"]');
      keep = null;
      if (b && !b.disabled) { try { b.focus({ preventScroll: true }); } catch (e) { b.focus(); } b.scrollIntoView({ block: 'nearest' }); }
    }
  }
  function drawBody() {
    var secs = [];
    hubs.forEach(function (hb, hi) {
      var def = MENU_DEF.hubs.filter(function (d) { return d.id === hb.id; })[0];
      var title = h('input', { type: 'text', value: hb.title, maxlength: 60, placeholder: def ? def.title : 'Tên nhóm', oninput: function (e) { hb.title = e.target.value; dirty = true; } });
      var head = h('div', { class: 'mhead' }, [iconBtn(hb.icon, function (n) { hb.icon = n; }), title].concat(arrows(hubs, hi, 'h:' + hb.id)));
      if (hb.custom) head.appendChild(h('button', { type: 'button', class: 'btn danger', text: 'Xóa nhóm', onclick: function () {
        if (!confirmBox('Xóa nhóm "' + hb.title + '"? Các trang trong nhóm chuyển về nhóm đầu tiên.')) return;
        var first = hubs.filter(function (x) { return x !== hb; })[0]; hb.pages.forEach(function (id) { first.pages.push(id); }); hubs.splice(hi, 1); dirty = true; draw(); } }));
      var box = h('div', { class: 'mhub' }, head);
      if (hb.pages.length === 1 && !hb.custom) box.appendChild(h('div', { class: 'hint', text: 'Nhóm chỉ có 1 trang: menu hiện tên trang, không hiện tên nhóm.' }));
      if (!hb.pages.length) box.appendChild(h('div', { class: 'hint', text: 'Nhóm trống – không hiện trên menu. Chuyển trang vào bằng ô "Nhóm" của từng trang.' }));
      var items = [];
      hb.pages.forEach(function (id, pi) {
        var p = pg[id], d = MENU_DEF.pages[id] || {};
        var t1 = h('input', { type: 'text', value: p.title, maxlength: 80, placeholder: 'Tên trang (máy tính): ' + (d.title || ''), title: 'Tên hiển thị trên máy tính', oninput: function (e) { p.title = e.target.value; dirty = true; } });
        var t2 = h('input', { type: 'text', value: p.short, maxlength: 40, placeholder: 'Tên ngắn (điện thoại): ' + (d.short || d.title || ''), title: 'Tên ngắn trong Menu điện thoại', oninput: function (e) { p.short = e.target.value; dirty = true; } });
        var to = h('select', { title: 'Chuyển sang nhóm', onchange: function (e) {
          var t = hubs.filter(function (x) { return x.id === e.target.value; })[0]; if (!t || t === hb) return;
          hb.pages.splice(pi, 1); t.pages.push(id); dirty = true; draw(); } },
          hubs.map(function (x) { return h('option', { value: x.id, text: x.title || x.id, selected: x === hb }); }));
        var rowEl = h('div', { class: 'mpage' }, [iconBtn(p.icon, function (n) { p.icon = n; }), t1, t2, to].concat(arrows(hb.pages, pi, 'p:' + id)));
        box.appendChild(rowEl);
        items.push({ els: [rowEl], text: (function (p2, d2, hb2) { return function () { return [p2.title, p2.short, d2.title || '', d2.short || '', hb2.title, id].join(' '); }; })(p, d, hb) });
      });
      secs.push({ id: hb.id, label: hb.title || hb.id, icon: hb.icon || 'folder', el: box, items: items });
    });
    N.setSections(secs);
  }
  function save() {
    var body = { hubs: hubs.map(function (x) { return { id: x.id, title: (x.title || '').trim(), icon: x.icon, custom: x.custom, pages: x.pages }; }), pages: {} };
    if (body.hubs.some(function (x) { return !x.title; })) return toast('Tên nhóm không được để trống.', true);
    Object.keys(pg).forEach(function (id) {
      var p = pg[id], d = MENU_DEF.pages[id], o = {};
      if ((p.title || '').trim() && p.title.trim() !== d.title) o.title = p.title.trim();
      if ((p.short || '').trim() && p.short.trim() !== d.short) o.short = p.short.trim();
      if (p.icon && p.icon !== d.icon) o.icon = p.icon;
      if (Object.keys(o).length) body.pages[id] = o;
    });
    api('POST', '/api/menu', body).then(function () { toast('Đã lưu. Đang tải lại menu…'); setTimeout(function () { location.reload(); }, 700); }, fail);
  }
  var nn = h('input', { type: 'text', placeholder: 'Tên nhóm mới, vd. Bảo trì', maxlength: 60, style: 'width:220px' });
  N = sectionNav(page, { st: mst, placeholder: 'Tìm trang, tên ngắn, nhóm…', unit: 'trang',
    tools: [btn('Lưu menu', save, 'primary'),
      btn('Hủy thay đổi', function () { if (!dirty || confirmBox('Bỏ các thay đổi chưa lưu?')) location.reload(); }),
      btn('Trả về mặc định', function () { if (confirmBox('Trả tên, biểu tượng, thứ tự và nhóm về mặc định? (Nhóm tự tạo bị xóa)')) api('POST', '/api/menu', { reset: true }).then(function () { toast('Đã trả về mặc định.'); setTimeout(function () { location.reload(); }, 600); }, fail); }),
      nn, btn('Thêm nhóm', function () {
        var t = nn.value.trim(); if (!t) return toast('Nhập tên nhóm.', true);
        hubs.push({ id: 'c_' + Date.now().toString(36), title: t, icon: 'folder', custom: true, pages: [] }); nn.value = ''; dirty = true; draw(); })] });
  out = N.box; out.classList.add('mcfg'); draw();
  return function () { };
}

// ------------------------------------------------------------ Cài đặt hệ thống (26/11/2026; nâng cấp theo mục & tìm kiếm 30/11/2026 – Quản trị)
/* Mọi tuỳ chọn khai báo ở InjectionCollector\Core\SysSettings.cs (Defs) – trang này tự vẽ ô nhập theo khai báo, không cần sửa giao diện khi thêm tuỳ chọn.
   Ô để trống = giá trị mặc định. Danh sách (lý do dừng, lỗi đúc, tên thông số, loại phế…) sửa ở Danh mục. */
var SYS_APPLIES = {
  Collector: 'Collector (~1 phút)',
  SQL: 'SQL / Tự động',
  Web: 'Web (có hiệu lực ngay)',
  Agent: 'MES Agent (~12 giây)'
};
var SYS_GRP_META = {
  'Chung & hiển thị': { icon: 'settings', desc: 'Địa chỉ IP kết nối server/VPN cho app, tốc độ làm mới Tổng quan và cảnh báo sao lưu.' },
  'Thu thập dữ liệu máy': { icon: 'access-point', desc: 'Quy tắc đọc PLC phát hiện Chạy/Dừng, máy mở cửa lấy hàng, chống nhảy và bù shot khi mất kết nối.' },
  'OEE & hiệu suất': { icon: 'chart-pie', desc: 'Chu kỳ tính OEE tự động và ngưỡng màu xanh/vàng/đỏ cho OEE ca, Shot theo giờ, chu kỳ chậm.' },
  'Lịch sản xuất & ngày nghỉ': { icon: 'calendar-event', desc: 'Mặc định nghỉ Chủ nhật sau hết Ca đêm Thứ 7, ngưỡng nhận diện máy tăng ca lẻ và bỏ cảnh báo ngày nghỉ.' },
  'Lý do dừng': { icon: 'player-pause', desc: 'Gán lý do dừng cho thời gian tắt máy/mất kết nối và thời hạn tự nối lý do giữa các lần dừng liên tiếp.' },
  'Trợ lý AI (MES Agent)': { icon: 'sparkles', desc: 'Mức trần hạn mức token ngày, model AI (Live / Giao ca / Dreaming), chu kỳ quét và ngưỡng phát hiện bất thường của MES Agent.' },
  'Kế hoạch sản xuất': { icon: 'clipboard-list', desc: 'File Excel kế hoạch sản xuất (KHSX) trên server: hệ thống tự đọc mỗi 10 giây để tính tiến độ sản xuất.' },
  'Khuôn & điều kiện đúc': { icon: 'tool', desc: 'Ngưỡng thời gian thay khuôn (SMED), kiểm tra lệch bộ đếm, chốt shot ca đêm và lưu phiên bản điều kiện đúc.' },
  'Lưu trữ dữ liệu': { icon: 'database-export', desc: 'Thời hạn giữ dữ liệu shot, mẫu thông số, sự kiện, ảnh, log và file báo cáo trước khi hệ thống tự dọn.' },
  'Ngưỡng màu – Truyền thông máy đúc': { icon: 'chart-line', desc: 'Ngưỡng tô màu vàng/đỏ trên trang Giám sát truyền thông → Máy đúc (tỉ lệ kết nối, ping, độ trễ, lỗi đọc).' },
  'Ngưỡng màu – Máy chủ': { icon: 'gauge', desc: 'Ngưỡng tô màu vàng/đỏ trên trang Giám sát truyền thông → Máy chủ (CPU, RAM, ổ đĩa, SQL, Web, Collector).' },
  'Đăng nhập & bảo mật': { icon: 'lock', desc: 'Thời hạn phiên đăng nhập, ghi nhớ, khoá sai mật khẩu, độ mạnh mật khẩu và giới hạn truy cập VPN/4G.' }
};
var SYS_KEY_ALIAS = {
  serverIp: 'lan wifi nội bộ cài app điện thoại',
  vpnIp: 'tailscale 4g ngoài mạng từ xa',
  overviewRefreshSec: 'tự động cập nhật màn hình chính',
  backupLateHours: 'backup cloud drive nas quá hạn',
  runWindowFactor: 'chu kỳ dừng máy timeout',
  doorMaxCycles: 'bán tự động cửa mở emergency',
  doorLikeCount: 'bán tự động cửa mở emergency',
  recoverMaxShots: 'bù shot mất kết nối offline',
  oeeIntervalMin: 'tính toán oee tự động',
  oeeGoodPct: 'xanh đạt chỉ tiêu hiệu suất',
  oeeWarnPct: 'vàng đỏ cảnh báo hiệu suất',
  sundayDayOff: 'chủ nhật cuối tuần khsx nghỉ',
  sundayNightOff: 'chủ nhật cuối tuần đêm thứ 7 khsx nghỉ',
  holidayAutoOvertime: 'lễ chủ nhật tăng ca lẻ',
  holidayOtMinMin: 'chủ nhật lễ chạy lố tăng ca',
  holidayOtMinShots: 'chủ nhật lễ tăng ca shot',
  holidaySkipNotify: 'chủ nhật lễ thông báo chuông',
  dtIncludeOffline: 'tắt máy mất kết nối không khsx khongkh',
  moldChangeWarnMin: 'smed thay khuôn vàng',
  moldChangeBadMin: 'smed thay khuôn đỏ',
  moldDefaultMaint: 'PM bảo dưỡng định kỳ shot khuôn',
  moldNightDeadlineHour: 'chốt số ca đêm thiếu số',
  sessionHours: 'hết phiên đăng xuất tự động',
  rememberDays: 'cookie tự đăng nhập',
  vpnRestrict: '4g tailscale ngoài mạng công ty',
  agentDailyTokenBudget: 'trần hạn mức token agent ai claude ngân sách ngày',
  agentProvider: 'agent ai claude anthropic gemini',
  agentModelLive: 'agent ai model haiku sonnet opus live',
  agentModelHandover: 'agent ai model giao ca handover',
  agentModelDreaming: 'agent ai model dreaming 02:30 trí nhớ',
  agentInboxEnabled: 'agent ai trợ lý sự kiện dừng máy'
};
var SYS_QUICK_CHIPS = ['Agent AI', 'Token', 'Chủ nhật', 'OEE', 'OCR', 'Mất kết nối', 'PM', 'Sao lưu', 'VPN', 'Mật khẩu', 'Ổ đĩa'];
var SYS_ADV = {
  uploadDir: 1, uploadMaxMB: 1, uploadAllowedExt: 1,
  runWindowMinSec: 1, runWindowNoStdSec: 1, doorNoStdSec: 1, doorLikeCount: 1, doorLikeHours: 1, maxShotJump: 1, recoverMaxShots: 1, recoverMinCycleFactor: 1, offlineOnStopSec: 1,
  oeeIntervalMin: 1,
  crewOnlineMinutes: 1, crewOnlineMinUsers: 1, holidayOtHourMinMin: 1, holidayWarmupHours: 1, holidayRecalcDays: 1,
  dtInheritMaxDays: 1, dtAutoPreHolidayMin: 1, dtAutoNoShotHours: 1, dtStickyMinShots: 1,
  agentProvider: 1, agentModelLive: 1, agentModelHandover: 1, agentModelDreaming: 1, agentPollSec: 1, agentDebounceSec: 1, agentWatcherSec: 1, agentOutboxCooldownMin: 1, agentMicroStopThreshold: 1, agentParamChurnThreshold: 1, agentParamBurstGapMin: 1, agentParamBurstThreshold: 1, agentParamRunShots15: 1, alert_alarm_stale_min: 1, alert_resolve_stop_min: 1, alert_resolve_alarm_min: 1, alert_resolve_battery_hours: 1, alert_resolve_stable_min: 1, agentDataDir: 1, agentSelfAuditIntervalMin: 1, agentSelfAuditLogRepeat: 1, agentSelfAuditAutoDismiss: 1,
  khsxReloadMin: 1,
  smedWindowBeforeMin: 1, smedWindowAfterMin: 1, smedStableShots: 1, smedCycleFactor: 1, smedStableHoldMin: 1, smedLateLogMin: 1, smedMaxPureStopMin: 1, smedAutoReasonMaxBackMin: 1, smedAutoReasonMaxDurMin: 1, smedBlockBackdateSupervisor: 1, smedRunningGuardSec: 1, moldChangeWarnMin: 1, moldChangeBadMin: 1, moldCounterMinCycleSec: 1, moldOcrEndpoint: 1, moldOcrTimeoutSec: 1, moldOcrMediaRes: 1, moldOcrFallbackModels: 1, moldOcrDailyLimit: 1, moldOcrReserve: 1, moldOcrRpm: 1, moldOcrPriceIn: 1, moldOcrPriceOut: 1, moldOcrDigits: 1, qrMoldSuffix: 1,
  keepNotifyDays: 1, keepCollectorLogDays: 1, commKeepDays: 1, backupKeepBak: 1, logFileDays: 1, shotReportKeepDays: 1,
  loginMaxFails: 1, loginWindowMin: 1, loginLockMin: 1, lanExtra: 1
};
function sysIsAdv(key) { return !!(SYS_ADV[key] || /^(comm|srv)[A-Z]/.test(key)); }
var SYS_ROWS = [
  { keys: ['oeeGoodPct', 'oeeWarnPct'], label: 'Ngưỡng màu OEE', sub: ['Xanh từ', 'Vàng từ'] },
  { keys: ['sundayDayOff', 'sundayNightOff'], label: 'Chủ nhật mặc định không có KHSX', sub: ['Ca ngày', 'Ca qua đêm'] },
  { keys: ['holidayOtMinMin', 'holidayOtMinShots'], label: 'Ngày nghỉ: ngưỡng tính tăng ca lẻ', sub: ['Chạy tối thiểu', 'Shot tối thiểu'] },
  { keys: ['crewOnlineMinutes', 'crewOnlineMinUsers'], label: 'Tổ/kíp: điều kiện online', sub: ['Thao tác trong', 'Tối thiểu'] },
  { keys: ['dtShortReason', 'dtShortMinSec'], label: 'Dừng ngắn dưới ngưỡng hỏi: tự gán mã', sub: ['Mã lý do', 'Từ'] },
  { keys: ['agentSelfAuditIntervalMin', 'agentSelfAuditLogRepeat'], label: 'Agent tự kiểm: chu kỳ / lỗi lặp', sub: ['Chu kỳ', 'Lỗi lặp'] },
  { keys: ['smedTier1MaxTon', 'smedTier2MaxTon'], label: 'SMED: mốc lực kẹp', sub: ['Máy nhỏ ≤', 'Máy trung ≤'] },
  { keys: ['smedT1StopMin', 'smedT1AdjMin'], label: 'SMED Máy nhỏ: mục tiêu', sub: ['Dừng thay khuôn', 'Chỉnh máy'] },
  { keys: ['smedT2StopMin', 'smedT2AdjMin'], label: 'SMED Máy trung: mục tiêu', sub: ['Dừng thay khuôn', 'Chỉnh máy'] },
  { keys: ['smedT3StopMin', 'smedT3AdjMin'], label: 'SMED Máy lớn: mục tiêu', sub: ['Dừng thay khuôn', 'Chỉnh máy'] },
  { keys: ['smedWindowBeforeMin', 'smedWindowAfterMin'], label: 'SMED: cửa sổ tìm dừng quanh lúc ghi lắp khuôn', sub: ['Trước', 'Sau'] },
  { keys: ['smedAutoReasonMaxBackMin', 'smedAutoReasonMaxDurMin'], label: 'Thay khuôn: giới hạn tự gán lý do dừng', sub: ['Lùi tối đa', 'Dừng dài tối đa'] },
  { keys: ['moldChangeWarnMin', 'moldChangeBadMin'], label: 'Thời gian thay khuôn (dự phòng)', sub: ['Vàng từ', 'Đỏ từ'] },
  { keys: ['moldDevShots', 'moldDevPct'], label: 'Số đọc bộ đếm khuôn lệch shot máy', sub: ['Từ', 'Và từ'] },
  { keys: ['moldDevPlusShots', 'moldDevPlusPct'], label: 'Bộ đếm khuôn CAO hơn shot máy: cho phép', sub: ['Đến', 'Và đến'] },
  { keys: ['moldNightFromHour', 'moldNightDeadlineHour'], label: 'Ca đêm: kiểm cập nhật shot khuôn', sub: ['Bắt đầu', 'Chốt trước'] },
  { keys: ['moldOcrPriceIn', 'moldOcrPriceOut'], label: 'Giá token OCR (ước tính chi phí)', sub: ['Đầu vào', 'Đầu ra'] },
  { keys: ['moldOcrDailyLimit', 'moldOcrReserve', 'moldOcrRpm'], label: 'Hạn mức OCR mỗi key × model', sub: ['Mỗi ngày', 'Chuyển khi còn', 'Mỗi phút'] },
  { keys: ['keepShotParamsDays', 'shotParamsEvery'], label: 'Giữ đủ thông số đo từng shot', sub: ['Giữ đủ', 'Sau đó giữ 1 trong mỗi'] },
  { keys: ['doorLikeCount', 'doorLikeHours'], label: 'Tự nhận máy mở cửa lấy hàng', sub: ['Số lần EMERGENCY', 'Trong'] },
  { keys: ['loginMaxFails', 'loginWindowMin', 'loginLockMin'], label: 'Khoá đăng nhập khi sai mật khẩu', sub: ['Sai', 'Trong', 'Khoá'] },
  { keys: ['commUpWarn', 'commUpBad'], label: 'Kết nối 24 giờ', sub: ['Vàng', 'Đỏ'] },
  { keys: ['commLossWarn', 'commLossBad'], label: 'Mất gói ping', sub: ['Vàng', 'Đỏ'] },
  { keys: ['commReadWarnMs', 'commReadBadMs'], label: 'Độ trễ đọc TB', sub: ['Vàng', 'Đỏ'] },
  { keys: ['commFailWarnPct', 'commFailBadPct'], label: 'Lỗi đọc', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvCpuWarn', 'srvCpuBad'], label: 'CPU', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvRamWarn', 'srvRamBad'], label: 'RAM', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvDiskCWarnGB', 'srvDiskCBadGB'], label: 'Ổ C còn trống', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvDiskDataWarnGB', 'srvDiskDataBadGB'], label: 'Ổ dữ liệu còn trống', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvSqlWarnMs', 'srvSqlBadMs'], label: 'SQL trả lời', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvWebWarnMs', 'srvWebBadMs'], label: 'Web trả lời', sub: ['Vàng', 'Đỏ'] },
  { keys: ['srvCollectorWarnSec', 'srvCollectorBadSec'], label: 'Collector ghi dữ liệu cách đây', sub: ['Vàng', 'Đỏ'] }
];
function pageSysCfg(page, params) {
  var top = h('div', { class: 'bar sysbar' }), chipsBar = h('div', { class: 'sysqchips' }), layout = h('div', { class: 'syslayout' });
  var nav = h('div', { class: 'sysnav' }), box = h('div', { class: 'bkbox syscfg' });
  var D = null, inputs = {}, items = [], dirty = false;
  var activeGrp = (params && params.grp) || '', onlyChanged = false, showAdv = lsGet('mes.sysAdv') === '1';
  var q = h('input', { type: 'search', value: (params && params.q) || '', placeholder: 'Tìm mọi thông tin: tên, giải thích, giá trị, đơn vị, mã… (vd: chủ nhật, 85%)', style: 'width:340px;max-width:100%' });
  var cnt = h('span', { class: 'hint' });
  var btnChg = btn('Đã đổi', function () { onlyChanged = !onlyChanged; filter(); }, 'sysof', 'adjustments');
  var btnAdv = btn('Nâng cao', function () { showAdv = !showAdv; lsSet('mes.sysAdv', showAdv ? '1' : '0'); filter(); }, 'sysof', 'adjustments-horizontal');
  var btnSave = btn('Lưu', save, 'primary', 'device-floppy');
  var btnReset = btn('Hủy thay đổi', function () { if (!dirty || confirmBox('Bỏ các thay đổi chưa lưu?')) load(); });
  layout.appendChild(nav); layout.appendChild(box);
  page.appendChild(top); page.appendChild(chipsBar); page.appendChild(layout);

  SYS_QUICK_CHIPS.forEach(function (lbl) {
    chipsBar.appendChild(h('button', { type: 'button', class: 'syshchip', text: lbl, onclick: function () {
      q.value = fold(q.value.trim()) === fold(lbl) ? '' : lbl;
      if (q.value && activeGrp) activeGrp = '';
      filter();
    } }));
  });

  q.addEventListener('input', function () {
    if (q.value.trim() && activeGrp) {
      var ws = words(q.value);
      var hitInCur = items.some(function (it) { return it.grp === activeGrp && hasWords(it.searchText(), ws) && (!onlyChanged || it.isChanged()); });
      if (!hitInCur) activeGrp = '';
    }
    filter();
  });

  function load() { api('GET', '/api/system/settings').then(function (r) { D = r; dirty = false; draw(); }, fail); }
  function fmtDef(d) { return d.type === 'bool' ? (d.def ? 'bật' : 'tắt') : d.type === 'text' ? (d.def || '(trống)') : num(d.def, d.def % 1 ? 2 : 0) + (d.unit ? ' ' + d.unit : ''); }

  function draw() {
    clear(top); clear(nav); clear(box); inputs = {}; items = [];
    top.appendChild(q); top.appendChild(cnt); top.appendChild(btnChg); top.appendChild(btnAdv); top.appendChild(btnSave); top.appendChild(btnReset);

    var defMap = {}, rowByKey = {};
    D.defs.forEach(function (d) { defMap[d.key] = d; });
    SYS_ROWS.forEach(function (r) {
      if (r.keys.every(function (k) { return defMap[k] && defMap[k].group === defMap[r.keys[0]].group; })) {
        r.keys.forEach(function (k, idx) { rowByKey[k] = { spec: r, idx: idx }; });
      }
    });

    var groups = [];
    D.defs.forEach(function (d) { if (groups.indexOf(d.group) < 0) groups.push(d.group); });
    if (activeGrp && groups.indexOf(activeGrp) < 0) activeGrp = '';

    var navBtns = {};
    function makeNavBtn(g, label, icon) {
      var nEl = h('span', { class: 'sysnavn' }), cEl = h('span', { class: 'sysnavc' });
      var b = h('button', { type: 'button', onclick: function () { activeGrp = g; filter(); box.scrollTop = 0; } },
        [tiIcon(icon), h('span', { class: 'sysnavt', text: label }), cEl, nEl]);
      nav.appendChild(b);
      navBtns[g] = { btn: b, nEl: nEl, cEl: cEl };
    }
    makeNavBtn('', 'Tất cả mục', 'layout-list');
    groups.forEach(function (g) {
      var gm = SYS_GRP_META[g] || {};
      makeNavBtn(g, g, gm.icon || 'settings');
    });

    var secEls = {};
    groups.forEach(function (g) {
      var defs = D.defs.filter(function (d) { return d.group === g; });
      var gm = SYS_GRP_META[g] || {};
      var sec = h('div', { class: 'sysgrp', 'data-g': g });
      var secCnt = h('span', { class: 'sysgrpc' });
      sec.appendChild(h('div', { class: 'sysgrph' }, [
        h('h3', { class: 'bksec' }, [tiIcon(gm.icon || 'settings'), h('span', { text: g }), secCnt]),
        gm.desc ? h('div', { class: 'hint', text: gm.desc }) : null
      ]));
      var list = h('div', { class: 'syslist' });
      sec.appendChild(list);

      // Thẻ cài đặt khóa API OCR (DPAPI) tích hợp trong Hệ thống → Cài đặt hệ thống → Khuôn & điều kiện đúc (30/11/2026)
      if (g === 'Khuôn & điều kiện đúc') {
        var ocrBadge = h('span', { class: 'sysscope s-web', text: 'Đang kiểm tra…' });
        var ocrRow = h('div', { class: 'sysitem' }, [
          h('div', { class: 'sysinfo' }, [
            h('div', { class: 'systitle' }, [
              h('span', { class: 'sysname', text: 'Khóa API & cấu hình nhanh bộ đọc ảnh tag khuôn (OCR)' }),
              ocrBadge
            ]),
            h('div', { class: 'syshint', text: 'Nhập/xóa API Key Gemini hoặc Claude (mã hóa DPAPI trên server, không lộ lên trình duyệt; Claude tự dùng sẵn key server nếu chưa nhập riêng) hoặc chuyển sang Ollama / script OCR offline.' })
          ]),
          h('div', { class: 'sysctrl' }, [
            btn('Cài đặt khóa OCR', function () { openMoldOcrCfgDialog(function () { load(); }); }, 'primary')
          ])
        ]);
        list.appendChild(ocrRow);
        items.push({
          grp: g, el: ocrRow, adv: false,
          isChanged: function () { return false; },
          searchText: function () { return g + ' Khóa API OCR Gemini Claude Anthropic Ollama offline tag khuôn bộ đếm shot dpapi key nhiều api key hạn mức'; }
        });
        api('GET', '/api/molds/ocr-config').then(function (cfg) {
          var n = cfg.keys ? cfg.keys.length : 0;
          ocrBadge.textContent = n ? (n + ' API key' + (cfg.hasEnvClaudeKey ? ' + Claude server' : '')) : (cfg.hasEnvClaudeKey ? 'Claude server' : (cfg.hasKey ? 'Đã lưu Key (DPAPI)' : 'Chưa có Key'));
        }, function () { ocrBadge.textContent = 'Web'; });
      }

      function buildCtrl(d, inMerged) {
        var v = D.values[d.key], inp, swLab, spec = d.type === 'text' ? sysSelectSpec(d.key) : null;
        var ctrl = { d: d, onMark: null };
        function onValChange() { dirty = true; if (ctrl.onMark) ctrl.onMark(); updateCounts(); }
        if (d.type === 'bool') {
          inp = h('input', { type: 'checkbox', checked: !!v });
          swLab = h('label', { class: 'syssw' }, [inp, h('span', { text: v ? 'Đang bật' : 'Đang tắt' })]);
          inp.addEventListener('change', onValChange);
        } else if (spec && spec.kind === 'select') {
          var sVal = v === null || v === undefined ? '' : String(v).trim();
          var opts = spec.options.slice();
          if (sVal && !opts.some(function (o) { return o[0] === sVal; })) opts.push([sVal, sVal]);
          inp = h('select', { style: 'width:230px;max-width:100%' }, opts.map(function (o) {
            return h('option', { value: o[0], text: o[1], selected: o[0] === sVal });
          }));
          swLab = inp;
          inp.addEventListener('change', onValChange);
        } else if (spec && spec.kind === 'combo') {
          var combo = makeComboSelect(spec.options, v, spec.placeholder, onValChange);
          inp = combo;
          swLab = combo.el;
        } else if (spec && spec.kind === 'multi') {
          var chipsBox = h('div', { class: 'syschips' });
          var curSet = {};
          function parseList(s) {
            var m = {};
            String(s || '').split(/[,;\s]+/).forEach(function (x) { var t = x.trim().toUpperCase(); if (t) m[t] = true; });
            return m;
          }
          function syncChips() {
            chipsBox.querySelectorAll('button').forEach(function (b) {
              b.classList.toggle('on', !!curSet[b.getAttribute('data-id')]);
            });
          }
          curSet = parseList(v);
          spec.options.forEach(function (o) {
            var code = String(o[0]).toUpperCase();
            var b = h('button', { type: 'button', class: 'syschip' + (curSet[code] ? ' on' : ''), 'data-id': code, text: o[1], title: code, onclick: function () {
              if (curSet[code]) delete curSet[code]; else curSet[code] = true;
              syncChips(); onValChange();
            } });
            chipsBox.appendChild(b);
          });
          inp = {
            get value() { return Object.keys(curSet).join(','); },
            set value(val) { curSet = parseList(val); syncChips(); }
          };
          swLab = chipsBox;
        } else if (d.type === 'text') {
          inp = h('input', { type: 'text', value: v === null || v === undefined ? '' : v, maxlength: 200, style: 'width:230px;max-width:100%' });
          swLab = inp;
          inp.addEventListener('input', onValChange);
        } else {
          inp = numInput(d.type === 'int' ? 'int' : 'num', { value: v, style: inMerged ? 'width:80px' : 'width:110px' });
          swLab = inp;
          inp.addEventListener('input', onValChange);
        }
        inputs[d.key] = inp;

        var scopeText = SYS_APPLIES[d.applies] || d.applies || 'Web';
        var baseTxt = [d.label, d.hint || '', g, gm.desc || '', d.key, d.unit || '', scopeText, fmtDef(d), SYS_KEY_ALIAS[d.key] || ''].join(' ');
        ctrl.inp = inp;
        ctrl.swLab = swLab;
        ctrl.scopeText = scopeText;
        ctrl.isChanged = function () {
          var cur = d.type === 'bool' ? inp.checked : inp.value.trim();
          if (spec && spec.kind === 'multi') {
            var norm = function (s) { return String(s || '').split(/[,;\s]+/).map(function (x) { return x.trim().toUpperCase(); }).filter(Boolean).sort().join(','); };
            return norm(cur) !== norm(d.def);
          }
          return d.type === 'bool' ? cur !== !!d.def : d.type === 'text' ? (cur !== (d.def || '')) : (cur !== '' && Number(String(cur).replace(',', '.')) !== Number(d.def));
        };
        ctrl.syncBool = function () {
          if (d.type === 'bool') swLab.lastChild.textContent = inp.checked ? 'Đang bật' : 'Đang tắt';
        };
        ctrl.resetVal = function () {
          if (d.type === 'bool') inp.checked = !!d.def;
          else inp.value = d.type === 'text' ? (d.def || '') : (d.type === 'int' ? String(d.def) : String(d.def).replace('.', ','));
        };
        ctrl.searchText = function () {
          var curVal = d.type === 'bool' ? (inp.checked ? 'bật đang bật' : 'tắt đang tắt') : inp.value.trim();
          return baseTxt + ' ' + curVal + (d.unit && curVal ? ' ' + curVal + d.unit : '') + (ctrl.isChanged() ? ' đã đổi' : '');
        };
        return ctrl;
      }

      var ctrlByKey = {};
      defs.forEach(function (d) { ctrlByKey[d.key] = buildCtrl(d, !!rowByKey[d.key]); });

      defs.forEach(function (d) {
        var rm = rowByKey[d.key];
        if (rm && rm.idx > 0) return;
        var chg = h('span', { class: 'syschg', title: 'Đã đổi khỏi mặc định' });
        var itemEl = h('div', { class: 'sysitem' });
        var adv = sysIsAdv(d.key);
        var c0 = ctrlByKey[d.key];

        if (rm) {
          var ctrls = rm.spec.keys.map(function (k) { return ctrlByKey[k]; });
          var isChg = function () { return ctrls.some(function (c) { return c.isChanged(); }); };
          var mark = function () {
            var changed = isChg();
            chg.textContent = changed ? '● đã đổi' : '';
            itemEl.classList.toggle('changed', changed);
            ctrls.forEach(function (c) { c.syncBool(); });
          };
          ctrls.forEach(function (c) { c.onMark = mark; });
          mark();

          var reset = h('a', { href: 'javascript:void 0', class: 'sysreset', text: 'mặc định ' + ctrls.map(function (c) { return fmtDef(c.d); }).join(' / '), title: 'Bấm để trả về mặc định', onclick: function () {
            ctrls.forEach(function (c) { c.resetVal(); });
            dirty = true; mark(); updateCounts();
          } });

          var infoEl = h('div', { class: 'sysinfo' }, [
            h('div', { class: 'systitle' }, [
              h('span', { class: 'sysname', text: rm.spec.label }),
              h('span', { class: 'sysscope s-' + (d.applies || 'Web').toLowerCase(), text: c0.scopeText }),
              adv ? h('span', { class: 'sysscope s-adv', text: 'Nâng cao' }) : null,
              h('code', { class: 'syskey', text: rm.spec.keys.join(' · ') })
            ]),
            d.hint ? h('div', { class: 'syshint', text: d.hint }) : null
          ]);
          var subsEl = h('div', { class: 'syssubs' }, ctrls.map(function (c, i) {
            return h('div', { class: 'syssub' }, [
              h('span', { class: 'syssubl', text: rm.spec.sub[i] || '' }),
              c.swLab,
              c.d.unit ? h('span', { class: 'sysunit', text: c.d.unit }) : null
            ]);
          }));
          var ctrlEl = h('div', { class: 'sysctrl wide' }, [subsEl, h('div', { class: 'sysmeta' }, [chg, reset])]);
          itemEl.appendChild(infoEl); itemEl.appendChild(ctrlEl);
          list.appendChild(itemEl);

          items.push({
            grp: g, el: itemEl, adv: adv, isChanged: isChg,
            searchText: function () {
              return rm.spec.label + ' ' + ctrls.map(function (c) { return c.searchText(); }).join(' ');
            }
          });
          return;
        }

        var markOne = function () {
          var changed = c0.isChanged();
          chg.textContent = changed ? '● đã đổi' : '';
          itemEl.classList.toggle('changed', changed);
          c0.syncBool();
        };
        c0.onMark = markOne;
        markOne();

        var resetOne = h('a', { href: 'javascript:void 0', class: 'sysreset', text: 'mặc định ' + fmtDef(d), title: 'Bấm để trả về mặc định', onclick: function () {
          c0.resetVal(); dirty = true; markOne(); updateCounts();
        } });

        var infoEl = h('div', { class: 'sysinfo' }, [
          h('div', { class: 'systitle' }, [
            h('span', { class: 'sysname', text: d.label }),
            h('span', { class: 'sysscope s-' + (d.applies || 'Web').toLowerCase(), text: c0.scopeText }),
            adv ? h('span', { class: 'sysscope s-adv', text: 'Nâng cao' }) : null,
            h('code', { class: 'syskey', text: d.key })
          ]),
          d.hint ? h('div', { class: 'syshint', text: d.hint }) : null
        ]);
        var ctrlEl = h('div', { class: 'sysctrl' }, [
          h('div', { class: 'sysinp' }, [c0.swLab, d.unit ? h('span', { class: 'sysunit', text: d.unit }) : null]),
          h('div', { class: 'sysmeta' }, [chg, resetOne])
        ]);
        itemEl.appendChild(infoEl); itemEl.appendChild(ctrlEl);
        list.appendChild(itemEl);

        items.push({ grp: g, el: itemEl, adv: adv, isChanged: c0.isChanged, searchText: c0.searchText });
      });
      secEls[g] = { el: sec, cntEl: secCnt };
      box.appendChild(sec);
    });

    var emptyEl = h('div', { class: 'empty', style: 'display:none' }, [
      h('div', { text: 'Không tìm thấy cài đặt nào khớp bộ lọc hiện tại.' }),
      btn('Hiện tất cả cài đặt', function () { q.value = ''; onlyChanged = false; activeGrp = ''; filter(); }, 'primary')
    ]);
    box.appendChild(emptyEl);

    page._sysUpdate = { groups: groups, navBtns: navBtns, secEls: secEls, emptyEl: emptyEl };
    filter();
  }

  function updateCounts() {
    var u = page._sysUpdate; if (!u) return;
    var ws = words(q.value), chgTotal = 0, matchTotal = 0, visTotal = 0, advTotal = 0;
    var byGrp = {};
    u.groups.forEach(function (g) { byGrp[g] = { total: 0, chg: 0, match: 0 }; });
    items.forEach(function (it) {
      if (it.adv) advTotal++;
      var st = byGrp[it.grp], ch = it.isChanged(), ok = (!ws.length || hasWords(it.searchText(), ws)) && (!onlyChanged || ch) && (!it.adv || showAdv || ws.length > 0 || onlyChanged);
      st.total++;
      if (ch) { st.chg++; chgTotal++; }
      if (ok) { st.match++; matchTotal++; }
      var show = ok && (!activeGrp || it.grp === activeGrp);
      it.el.style.display = show ? '' : 'none';
      if (show) visTotal++;
    });
    u.groups.forEach(function (g) {
      var st = byGrp[g], sec = u.secEls[g], nb = u.navBtns[g];
      var showSec = st.match > 0 && (!activeGrp || g === activeGrp);
      sec.el.style.display = showSec ? '' : 'none';
      sec.cntEl.textContent = (ws.length || onlyChanged || !showAdv) ? (st.match + ' / ' + st.total + ' mục') : (st.total + ' mục');
      nb.btn.classList.toggle('on', activeGrp === g);
      nb.btn.classList.toggle('dim', (ws.length > 0 || onlyChanged || !showAdv) && st.match === 0);
      nb.nEl.textContent = (ws.length || onlyChanged || !showAdv) ? (st.match + '/' + st.total) : String(st.total);
      nb.cEl.textContent = st.chg ? String(st.chg) : '';
      nb.cEl.style.display = st.chg ? '' : 'none';
    });
    var allNb = u.navBtns[''];
    allNb.btn.classList.toggle('on', activeGrp === '');
    allNb.nEl.textContent = (ws.length || onlyChanged || !showAdv) ? (matchTotal + '/' + items.length) : String(items.length);
    allNb.cEl.textContent = chgTotal ? String(chgTotal) : '';
    allNb.cEl.style.display = chgTotal ? '' : 'none';
    [].forEach.call(chipsBar.children, function (c) { c.classList.toggle('on', fold(q.value.trim()) === fold(c.textContent)); });
    btnChg.classList.toggle('primary', onlyChanged);
    setBtn(btnChg, 'Đã đổi (' + chgTotal + ')', 'adjustments');
    btnAdv.classList.toggle('primary', showAdv);
    setBtn(btnAdv, 'Nâng cao (' + advTotal + ')', 'adjustments-horizontal');
    cnt.textContent = visTotal + ' / ' + items.length + ' mục' + (dirty ? ' · chưa lưu' : '');
    u.emptyEl.style.display = visTotal ? 'none' : '';
  }

  function filter() { updateCounts(); }

  function save() {
    var vals = {};
    D.defs.forEach(function (d) {
      var inp = inputs[d.key]; if (!inp) return;
      vals[d.key] = d.type === 'bool' ? inp.checked : d.type === 'text' ? inp.value.trim() : (inp.value.trim() === '' ? null : inp.value.trim().replace(',', '.'));
    });
    api('POST', '/api/system/settings', { values: vals }).then(function (r) {
      D = r; dirty = false; toast('Đã lưu cài đặt hệ thống.');
      api('GET', '/api/system/ui').then(function (u) { state.sys = u; }, function () { });
      draw();
    }, fail);
  }
  load();
}

// ------------------------------------------------------------ Sao lưu dữ liệu (26/11/2026 – TaiLieu\PHUONG_AN_SAO_LUU_CLOUD.md), chỉ Quản trị
/* 3 tab: Cài đặt (lịch, thư mục, mật khẩu mã hóa, nơi lưu ngoài, nút Thử kết nối / Sao lưu ngay), Lịch sử (BackupRun), Khôi phục (file trên server
   + nơi lưu ngoài, Tải về .7z, Khôi phục thử). Mật khẩu không bao giờ gửi về trình duyệt: ô trống = giữ mật khẩu đã lưu. */
var BK_DAYS = [[1, 'T2'], [2, 'T3'], [3, 'T4'], [4, 'T5'], [5, 'T6'], [6, 'T7'], [0, 'CN']];
function bkKind(k) { return { Auto: 'Tự động', Manual: 'Bấm tay', Test: 'Thử kết nối', Restore: 'Khôi phục thử' }[k] || k; }
function pageBackup(page) {
  var tabs = h('div', { class: 'tabs' }), head = h('div', { class: 'commcards' }), box = h('div', { class: 'bkbox', style: 'display:flex;flex-direction:column' }), tab = 'cfg', S = null, poll = null, bst = { q: '', grp: '' };
  [['cfg', 'Cài đặt'], ['log', 'Lịch sử'], ['files', 'Khôi phục']].forEach(function (t) {
    tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], class: t[0] === tab ? 'on' : '', onclick: function () { tab = t[0]; [].forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === tab); }); draw(); } }));
  });
  page.appendChild(tabs); page.appendChild(head); page.appendChild(box);
  function alive() { return document.body.contains(box); }
  function load(silent) {
    return api('GET', '/api/backup/settings').then(function (r) {
      var was = S && S.running; S = r; drawHead();
      if (r.running && !poll) poll = setInterval(function () { if (!alive()) { clearInterval(poll); poll = null; return; } load(true); }, 3000);
      if (!r.running && poll) { clearInterval(poll); poll = null; }
      if (was && !r.running) {   // kết quả của đúng lần vừa chạy (thử kết nối / sao lưu / khôi phục thử), không lấy lần sao lưu cũ
        api('GET', '/api/backup/runs').then(function (rs) {
          var L = (rs || []).filter(function (x) { return x.Id === r.runId; })[0] || (rs || [])[0];
          if (L) toast(bkKind(L.Kind) + ': ' + (L.Error ? 'LỖI – ' + L.Error : (L.Note || 'xong') + (L.CloudPath ? ' → ' + L.CloudPath : '')), !!L.Error);
        }, fail);
        if (tab !== 'cfg') draw();
      }
      if (!silent) draw();
    }, function (e) { if (!silent) fail(e); });
  }
  function ago(s) { if (!s) return null; var hrs = (Date.now() - new Date(s).getTime()) / 3600e3; return hrs; }
  function drawHead() {
    clear(head); if (!S) return;
    var L = S.last && S.last[0], lb = S.lastBak, hb = lb ? ago(lb.at) : null, hc = ago(S.lastCloud);
    head.appendChild(commStat('Bản trên server gần nhất', lb ? fmtDT(lb.at).slice(0, 16) : 'chưa có', !lb || hb > sysv('backupLateHours') ? 'bad' : 'good', lb ? lb.file + ' · ' + num(lb.mb, 1) + ' MB' : ''));
    head.appendChild(commStat('Nơi lưu ngoài gần nhất', S.lastCloud ? fmtDT(S.lastCloud).slice(0, 16) : (S.cfg.cloudOn ? 'chưa có' : 'chưa bật'), !S.cfg.cloudOn ? '' : !S.lastCloud || hc > sysv('backupLateHours') ? 'bad' : 'good'));
    head.appendChild(commStat('Lần chạy gần nhất', L ? fmtDT(L.StartAt).slice(0, 16) + ' · ' + bkKind(L.Kind) : 'chưa có', !L ? '' : L.Error ? 'bad' : 'good', L && L.Error ? L.Error : ''));
    head.appendChild(commStat('Lịch tự động trên web', S.cfg.auto ? S.cfg.time + (S.cfg.days.length ? ' · ' + BK_DAYS.filter(function (d) { return S.cfg.days.indexOf(d[0]) >= 0; }).map(function (d) { return d[1]; }).join(' ') : ' mỗi ngày') : 'tắt', S.cfg.auto ? 'good' : 'warn', 'Tác vụ Windows 02:00 (backup_database.bat) vẫn chạy làm dự phòng.'));
    if (S.running) head.appendChild(commStat('Đang chạy: ' + bkKind(S.running), S.step || '…', 'warn'));
  }
  function draw() { clear(box); if (!S) return; if (!S.installed) { box.appendChild(h('div', { class: 'empty', text: 'Chưa cài Database\\41_SaoLuuWeb.sql.' })); return; } if (tab === 'cfg') drawCfg(); else if (tab === 'log') drawLog(); else drawFiles(); }

  // ---------------- cài đặt
  function drawCfg() {
    var c = JSON.parse(JSON.stringify(S.cfg)), f = h('div', { class: 'bkform' });
    function row(label, el, hint) { f.appendChild(h('label', { text: label })); f.appendChild(h('div', { class: 'bkrow' }, [el].concat(hint ? [h('small', { class: 'hint', text: hint })] : []))); }
    function sec(t) { f.appendChild(h('h3', { class: 'bksec', text: t })); }
    function txt(v, ph, w) { return h('input', { type: 'text', value: v || '', placeholder: ph || '', style: 'width:' + (w || 320) + 'px;max-width:100%' }); }
    function pw(ph) { return h('input', { type: 'password', value: '', placeholder: ph, autocomplete: 'new-password', style: 'width:220px' }); }
    function cb(v, label) { var i = h('input', { type: 'checkbox', checked: !!v }); return [h('label', { class: 'chk' }, [i, ' ' + label]), i]; }
    sec('Lịch');
    var auto = cb(c.auto, 'Tự sao lưu theo lịch'); row('Tự động', auto[0], 'Tác vụ Windows 02:00 vẫn chạy làm dự phòng; lịch trên web dùng lại bản .bak tác vụ đó vừa tạo.');
    var time = h('input', { type: 'time', value: c.time }); row('Giờ chạy', time);
    var dayBox = h('div', { class: 'bkdays' }), dayCb = {};
    BK_DAYS.forEach(function (d) { var x = cb(c.days.indexOf(d[0]) >= 0, d[1]); dayCb[d[0]] = x[1]; dayBox.appendChild(x[0]); });
    row('Ngày chạy', dayBox, 'Không chọn ngày nào = mỗi ngày.');
    sec('Bản trên server');
    var dir = txt(c.dir, S.defaultDir); row('Thư mục sao lưu', dir, 'Trống = ' + S.defaultDir + '. Thư mục mới phải cho dịch vụ SQL Server quyền ghi.');
    var keep = numInput('int', { value: c.keepDays, style: 'width:80px' }); row('Giữ (ngày)', keep);
    var copy = txt(c.copyDir, 'vd. E:\\MES_Backup2 hoặc \\\\NAS\\MES'); row('Chép thêm sang', copy, 'Ổ cứng khác / ổ mạng (máy server phải có quyền ghi). Trống = không chép.');
    var photos = cb(c.incPhotos, 'Chép cả ảnh mới (MES_Anh) sang thư mục này'); row('', photos[0]);
    sec('Mã hóa');
    var zp = pw(c.hasZipPass ? 'đã lưu ●●●● – nhập để đổi' : 'tối thiểu 8 ký tự'), zp2 = pw('nhập lại');
    row('Mật khẩu mã hóa', h('span', null, [zp, ' ', zp2]), 'Mất mật khẩu này = không mở được bản sao lưu. Ghi ra giấy / cất ngoài server. Đang dùng mật khẩu số ' + (c.zipPassNo || 0) + '.');
    var clearZ = cb(false, 'Xóa mật khẩu mã hóa (không nén / mã hóa nữa)'); if (c.hasZipPass) row('', clearZ[0]);
    var hint = txt(c.hint, 'vd. sổ IT trang 3 (không ghi mật khẩu ở đây)'); row('Gợi ý nhớ', hint);
    var cfgf = cb(c.incConfig, 'Gói kèm file cấu hình (MesWeb.exe.config, InjectionCollector.exe.config)'); row('', cfgf[0]);
    sec('Nơi lưu ngoài');
    var on = cb(c.cloudOn, 'Gửi bản đã mã hóa ra nơi lưu ngoài'); row('Bật', on[0]);
    var type = sel(S.types, c.cloudType); row('Loại', type);
    var url = txt(c.url, ''), user = txt(c.user, '', 240), pass = pw(c.hasPass ? 'đã lưu ●●●● – nhập để đổi' : ''), folder = txt(c.folder, 'MES_Backup', 200);
    var clearP = cb(false, 'Xóa mật khẩu đã lưu');
    var smtpHost = txt(c.smtpHost, 'mail.kbtech.biz', 220), smtpPort = numInput('int', { value: c.smtpPort, style: 'width:70px' }), smtpSsl = cb(c.smtpSsl, 'SSL/TLS');
    var mailTo = txt(c.mailTo, 'mes-backup@kbtech.biz', 240), maxMB = numInput('int', { value: c.maxMB, style: 'width:70px' });
    var dyn = h('div', { class: 'bkform bkdyn' }); f.appendChild(dyn);
    function drow(label, el, hint2) { dyn.appendChild(h('label', { text: label })); dyn.appendChild(h('div', { class: 'bkrow' }, [el].concat(hint2 ? [h('small', { class: 'hint', text: hint2 })] : []))); }
    function drawType() {
      clear(dyn); var t = type.value;
      if (t === 'folder') { url.placeholder = '\\\\NAS\\MES_Backup hoặc E:\\MES_Cloud'; drow('Đường dẫn', url); drow('Tài khoản NAS', user, 'Chỉ khi ổ mạng cần đăng nhập (vd. NAS\\backup).'); drow('Mật khẩu NAS', pass); }
      else if (t === 'email') { drow('Máy chủ SMTP', h('span', null, [smtpHost, ' cổng ', smtpPort, ' ', smtpSsl[0]])); drow('Tài khoản gửi', user, 'Email đăng nhập SMTP (cũng là người gửi).'); drow('Mật khẩu', pass); drow('Gửi tới', mailTo); drow('Giới hạn file (MB)', maxMB, 'Bản .7z lớn hơn sẽ báo lỗi (hộp thư thường giới hạn 20–25 MB).'); }
      else { url.placeholder = 'https://mail.kbtech.biz'; drow('Địa chỉ', url); drow('Tài khoản', user, 'Email đăng nhập (vd. mes-backup@kbtech.biz) – hộp thư riêng cho sao lưu, không bật xác thực 2 lớp.'); drow('Mật khẩu', pass); }
      if (t !== 'email') drow('Thư mục trên nơi lưu', folder, 'Bản sao lưu nằm ở <thư mục>/<năm>/MES_yyyyMMdd_HHmm.7z');
      if (c.hasPass) drow('', clearP[0]);
      if (typeof N !== 'undefined' && N) N.redraw();
    }
    type.addEventListener('change', drawType); drawType();
    var kd = numInput('int', { value: c.keepDaily, style: 'width:70px' }), km = numInput('int', { value: c.keepMonthly, style: 'width:70px' }), rt = numInput('int', { value: c.retries, style: 'width:60px' });
    row('Giữ trên nơi lưu', h('span', null, [kd, ' ngày gần nhất + ', km, ' bản đầu tháng']), 'Email không tự xóa được bản cũ.');
    row('Thử lại khi lỗi', h('span', null, [rt, ' lần, cách 10 phút']));
    function collect() {
      return { auto: auto[1].checked, time: time.value, days: BK_DAYS.filter(function (d) { return dayCb[d[0]].checked; }).map(function (d) { return d[0]; }),
        dir: dir.value.trim(), keepDays: keep.value, copyDir: copy.value.trim(), incPhotos: photos[1].checked, incConfig: cfgf[1].checked,
        zipPass: zp.value, zipPass2: zp2.value, clearZipPass: clearZ[1].checked, hint: hint.value.trim(),
        cloudOn: on[1].checked, cloudType: type.value, url: url.value.trim(), user: user.value.trim(), pass: pass.value, clearPass: clearP[1].checked, folder: folder.value.trim(),
        smtpHost: smtpHost.value.trim(), smtpPort: smtpPort.value, smtpSsl: smtpSsl[1].checked, mailTo: mailTo.value.trim(), maxMB: maxMB.value,
        keepDaily: kd.value, keepMonthly: km.value, retries: rt.value };
    }
    function save() { return api('POST', '/api/backup/settings', collect()).then(function (r) { S = r; drawHead(); toast('Đã lưu cài đặt sao lưu.'); draw(); return r; }); }
    function startJob(url2, msg) { return api('POST', url2, {}).then(function (r) { S = r; toast(msg); load(true); }); }
    var N = sectionNav(box, { st: bst, placeholder: 'Tìm cài đặt sao lưu: lịch, thư mục, mật khẩu, nơi lưu…', unit: 'mục',
      tools: [
        btn('Lưu cài đặt', function (e) { var b = e.currentTarget; b.disabled = true; save().catch(fail).then(function () { b.disabled = false; }); }, 'primary', 'device-floppy'),
        btn('Thử kết nối nơi lưu ngoài', function () { save().then(function () { return startJob('/api/backup/test', 'Đang thử kết nối…'); }).catch(fail); }, '', 'plug-connected'),
        btn('Sao lưu ngay', function () { if (!confirmBox('Lưu cài đặt rồi sao lưu ngay?')) return; save().then(function () { return startJob('/api/backup/run', 'Đang sao lưu…'); }).catch(fail); }, '', 'database-export'),
        h('span', { class: 'hint', text: 'DB: ' + S.db + (S.sevenZip ? '' : ' · CHƯA CÀI 7-Zip trên server') })
      ],
      chips: ['Lịch', 'Mật khẩu', 'Nơi lưu ngoài', 'Email'] });
    N.setSections(bkFormSections(f, { 'Lịch': 'calendar-time', 'Bản trên server': 'server', 'Mã hóa': 'lock', 'Nơi lưu ngoài': 'cloud-upload' }));
  }

  // ---------------- lịch sử
  function drawLog() {
    var from = h('input', { type: 'date', value: dateInput(hoursAgo(24 * 60)) });
    var cols = [{ key: 'StartAt', label: 'Bắt đầu', fmt: fmtDT }, { key: 'Kind', label: 'Loại', fmt: bkKind }, { key: 'UserName', label: 'Người bấm' },
      { key: 'EndAt', label: 'Thời gian', num: true, fmt: function (v, r) { return v ? Math.max(0, Math.round((new Date(v) - new Date(r.StartAt)) / 1000)) + ' s' : 'đang chạy'; } },
      { key: 'BakMB', label: '.bak (MB)', num: true, fmt: function (v) { return v === null ? '' : num(v, 1); } }, { key: 'ZipMB', label: '.7z (MB)', num: true, fmt: function (v) { return v === null ? '' : num(v, 1); } },
      { key: 'PasswordNo', label: 'Mật khẩu số', num: true }, { key: 'CopyOk', label: 'Chép', fmt: function (v) { return v === true ? '✓' : v === false ? '✗' : ''; } },
      { key: 'CloudOk', label: 'Nơi lưu ngoài', fmt: function (v, r) { return v === true ? '✓ ' + (r.CloudPath || '') : v === false ? '✗' : ''; } },
      { key: 'Note', label: 'Ghi chú', wrap: true }, { key: 'Error', label: 'Lỗi', wrap: true, cls: function (v) { return v ? 'bad' : ''; } }];
    var shown = [];
    var F = navSearchPage(box, { placeholder: 'Tìm loại, người bấm, ghi chú, lỗi…', unit: 'lần',
      tools: [].concat(field('Từ ngày', from), [btn('Tải', go, 'primary', 'refresh'), btn('Xuất CSV', function () { exportCsv('LichSuSaoLuu', shown, cols); }, '', 'file-spreadsheet')]),
      chips: ['Lỗi', 'Thành công', 'Nơi lưu ngoài'],
      groups: function () { return [{ id: 'Auto', label: bkKind('Auto'), icon: 'clock' }, { id: 'Manual', label: bkKind('Manual'), icon: 'hand-click' }, { id: 'Test', label: bkKind('Test'), icon: 'plug-connected' }, { id: 'Restore', label: bkKind('Restore'), icon: 'database-import' }]; },
      groupOf: function (r) { return r.Kind; },
      text: function (r) { return [fmtDT(r.StartAt), bkKind(r.Kind), r.UserName, r.Note, r.Error ? 'lỗi ' + r.Error : 'thành công', r.CloudOk === true ? 'nơi lưu ngoài ' + (r.CloudPath || '') : ''].join(' '); },
      draw: function (rows, b) { shown = rows; b.appendChild(grid(rows, cols, { sortId: 'backup-log' })); } });
    function go() { api('GET', '/api/backup/runs?' + qs({ from: from.value })).then(function (r) { F.setRows(r); }, fail); }
    go();
  }

  // ---------------- khôi phục
  function drawFiles() {
    var fst = { q: '', grp: '' };
    var N = sectionNav(box, { st: fst, placeholder: 'Tìm tên file, thư mục…', unit: 'phần' });
    api('GET', '/api/backup/files').then(function (r) {
      var s1 = h('div', { class: 'sysgrp' }, [h('h3', { class: 'bksec', text: 'Trên server – ' + r.dir }), grid(r.files, [{ key: 'name', label: 'File' }, { key: 'kind', label: 'Loại' }, { key: 'at', label: 'Lúc', fmt: fmtDT }, { key: 'mb', label: 'MB', num: true, fmt: function (v) { return num(v, 1); } },
        { key: 'x', label: '', sort: false, fmt: function (v, x) {
          return h('span', null, [
            x.name.slice(-3) === '.7z' ? h('a', { class: 'btn', href: '/api/backup/download?' + qs({ name: x.name }), text: 'Tải về' }) : '',
            btn('Khôi phục thử', function () {
              if (!confirmBox('Khôi phục thử ' + x.name + ' vào DB tạm MES_KIEMTRA_SAOLUU (không đụng DB đang chạy), đếm dữ liệu rồi xóa DB tạm?')) return;
              api('POST', '/api/backup/restoretest', { name: x.name }).then(function (s2) { S = s2; toast('Đang khôi phục thử… kết quả ở tab Lịch sử.'); load(true); }, fail);
            })]);
        } }], { noSort: true })]);
      var s2 = h('div', { class: 'sysgrp' }, [h('h3', { class: 'bksec', text: 'Nơi lưu ngoài' }),
        r.cloud ? grid(r.cloud, [{ key: 'dir', label: 'Thư mục' }, { key: 'name', label: 'File' }, { key: 'at', label: 'Lúc', fmt: fmtDT }, { key: 'mb', label: 'MB', num: true, fmt: function (v) { return num(v, 1); } }]) : h('div', { class: 'info', text: r.cloudErr || 'Chưa bật nơi lưu ngoài.' }),
        h('div', { class: 'info', text: 'Khôi phục đè DB đang chạy: làm trên server theo HUONG_DAN_CAI_DAT.md (không làm từ web). Mở file .7z bằng 7-Zip với mật khẩu mã hóa' + (S.cfg.hint ? ' (gợi ý: ' + S.cfg.hint + ')' : '') + '.' })]);
      N.setSections([
        { id: 'srv', label: 'Trên server', icon: 'server', el: s1, items: [{ els: [], text: function () { return s1.textContent; } }] },
        { id: 'cloud', label: 'Nơi lưu ngoài', icon: 'cloud', el: s2, items: [{ els: [], text: function () { return s2.textContent; } }] }]);
    }, fail);
  }
  load();
}

// ------------------------------------------------------------ Thông báo (19/11/2026 – PHUONG_AN_THONG_BAO.md)
/* Chuông 🔔 (mọi người): thông báo 7 ngày gần nhất của mình. "Thông báo trên máy này": bật / tắt Web Push cho điện thoại / trình duyệt đang dùng.
   Trang Quản trị → Thông báo: công tắc gửi push, giờ yên lặng, từng loại thông báo (bật, ngưỡng, người nhận, máy, nhắc lại, mức, mẫu tin). */
var NOTI = { me: null };
var NOTI_SAMPLE = { may: 'A-05', phut: '25', gio: '08:15', so_lan: '4', loi: 'EMERGENCY', khuon: 'SM-X236B / BRACKET_MAIN CAM #1', shot: '45.120', chu_ky_bd: '50.000',
  pt: '90', tren_may: ' – đang lắp A-05', van_de: 'Collector ngừng ghi dữ liệu', noi_dung: 'Không có dữ liệu máy mới từ 08:00 20/11.',
  mau: '3D5S', doi_tuong: 'A-05', hang_muc: 'Nhiệt độ bracket', gia_tri: '155 °C', cot: 'Ca ngày, 9h', so_cot: '2', nguoi: 'Nguyễn Văn A', han: '09:00', ngay: '23/11',
  shot_24h: '4.250', nguong: '4.000', gioi_han: '4.000', tu_luc: '06:30 02/12', tu_gio: '20:00' };
function notiFill(t, v) { return String(t || '').replace(/\{(\w+)\}/g, function (m, k) { return v[k] !== undefined ? v[k] : m; }); }
function b64uToBytes(s) { s = s.replace(/-/g, '+').replace(/_/g, '/'); while (s.length % 4) s += '='; var r = atob(s), a = new Uint8Array(r.length); for (var i = 0; i < r.length; i++) a[i] = r.charCodeAt(i); return a; }
function bytesToB64u(buf) { var b = new Uint8Array(buf), s = ''; for (var i = 0; i < b.length; i++) s += String.fromCharCode(b[i]); return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, ''); }
function pushSupport() { return window.isSecureContext && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window; }
function isIos() { return /iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1); }
function swReady() { return Promise.race([navigator.serviceWorker.ready, new Promise(function (_, no) { setTimeout(function () { no(new Error('Service worker chưa sẵn sàng – tải lại trang rồi thử lại.')); }, 5000); })]); }
function currentSub() { return pushSupport() ? swReady().then(function (reg) { return reg.pushManager.getSubscription(); }).catch(function () { return null; }) : Promise.resolve(null); }
function refreshBell() {
  var el = state.bell; if (!el) return Promise.resolve();
  return api('GET', '/api/notify/me').then(function (r) {
    NOTI.me = r; el.style.display = r.installed ? '' : 'none'; if (!r.installed) return;
    var c = el.querySelector('.navcount'); c.textContent = r.unread > 99 ? '99+' : r.unread || ''; c.style.display = r.unread ? '' : 'none';
    el.title = r.unread ? r.unread + ' thông báo chưa đọc' : 'Thông báo';
  }, function () { });
}
/** Mở app: máy này đã bật thông báo thì gửi lại đăng ký cho máy chủ (chưa có subscription hoặc đổi khóa thì tự đăng ký lại im lặng). */
function syncPushSub() {
  if (!NOTI.me || !NOTI.me.installed || !pushSupport() || Notification.permission !== 'granted') return Promise.resolve();
  return currentSub().then(function (s) {
    var k = s && s.options && s.options.applicationServerKey;
    if (!s || (k && bytesToB64u(k) !== NOTI.me.vapid)) return pushSubscribe(true).then(refreshBell, function () { });
    var j = s.toJSON();
    return api('POST', '/api/notify/subscribe', { endpoint: j.endpoint, p256dh: j.keys.p256dh, auth: j.keys.auth, silent: true }).then(function () { }, function () { });
  }).catch(function () { });
}
function pushSubscribe(silent) {
  return swReady().then(function (reg) {
    return reg.pushManager.getSubscription().then(function (old) {
      var k = old && old.options && old.options.applicationServerKey;
      if (old && k && bytesToB64u(k) !== NOTI.me.vapid) return old.unsubscribe().then(function () { return null; });
      return old;
    }).then(function (s) { return s || reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: b64uToBytes(NOTI.me.vapid) }); });
  }).then(function (s) {
    var j = s.toJSON(), body = { endpoint: j.endpoint, p256dh: j.keys.p256dh, auth: j.keys.auth };
    if (silent) body.silent = true;
    return api('POST', '/api/notify/subscribe', body);
  });
}
function enablePush() {
  var ask = Notification.requestPermission();                              // phải gọi ngay trong lúc bấm nút (iPhone)
  return Promise.resolve(ask).then(function (p) {
    if (p !== 'granted') throw new Error(p === 'denied' ? 'Máy đang CHẶN thông báo của app MES – mở Cài đặt điện thoại (hoặc biểu tượng ổ khóa trên thanh địa chỉ) cho phép lại.' : 'Chưa cho phép thông báo.');
    return pushSubscribe(false);
  });
}
function pushNudge() {
  if (!state.user || state.user.role === 'Viewer' || !NOTI.me || !NOTI.me.installed || !NOTI.me.push) return;
  if (!(window.matchMedia && matchMedia('(pointer: coarse)').matches) && (NOTI.me.subs || 0) > 0) return;
  if (Number(lsGet('mes.pushNudgeUntil') || 0) > Date.now()) return;
  currentSub().then(function (s) {
    if (s) return;
    setTimeout(function () { if (state.user && !document.querySelector('.overlay')) noticeDialog({ nudge: true }); }, 1500);
  });
}
function disablePush() {
  return currentSub().then(function (s) { if (!s) return; var ep = s.endpoint; return s.unsubscribe().then(function () { return api('POST', '/api/notify/unsubscribe', { endpoint: ep }); }); });
}
if ('serviceWorker' in navigator) navigator.serviceWorker.addEventListener('message', function (e) {   // bấm thông báo khi app đang mở → sang đúng trang
  if (e.data && e.data.go) { location.hash = e.data.go; refreshBell(); }
});

function bellDialog() {
  var body = h('div', { class: 'body' }), ov;
  function close() { ov.remove(); }
  function draw() {
    clear(body);
    var it = (NOTI.me && NOTI.me.items) || [];
    if (!it.length) { body.appendChild(h('div', { class: 'empty', text: 'Chưa có thông báo nào trong 7 ngày qua.' })); return; }
    it.forEach(function (n) {
      var d = h('div', { class: 'noti' + (n.ReadAt ? '' : ' unread') + (n.Urgent ? ' urgent' : '') }, [h('b', { text: n.Title }), n.Body ? h('div', { text: n.Body }) : null,
        h('small', { text: fmtDT(n.CreatedAt).slice(0, 16) + (n.ResolvedAt && n.RuleCode !== 'TEST' ? ' · đã hết' : '') })]);
      d.addEventListener('click', function () {
        api('POST', '/api/notify/read', { ids: [n.Id] }).then(function () { refreshBell(); }, function () { });
        close(); if (n.Url) location.hash = n.Url;
      });
      body.appendChild(d);
    });
  }
  var dlg = h('div', { class: 'dialog wide' }, [h('h3', { text: '🔔 Thông báo (7 ngày)' }), body, h('div', { class: 'foot' }, [
    btn('Bật / tắt trên máy này', function () { close(); noticeDialog(); }),
    btn('Đã đọc hết', function () { api('POST', '/api/notify/read', { all: true }).then(function () { return refreshBell(); }).then(draw, fail); }),
    btn('Đóng', close, 'primary')])]);
  ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) close(); } }, dlg);
  document.body.appendChild(ov);
  refreshBell().then(draw);
}

function noticeDialog(opt) {
  var nudge = !!(opt && opt.nudge), body = h('div', { class: 'body' }), ov;
  function close() { ov.remove(); }
  function snooze() { lsSet('mes.pushNudgeUntil', String(Date.now() + 20 * 3600000)); close(); }
  function line(k, v, cls) { return h('div', { class: 'row' }, [h('label', { text: k }), h('span', { class: cls || '', text: v })]); }
  function draw() {
    clear(body);
    var me = NOTI.me || {};
    if (!me.installed) { body.appendChild(h('div', { class: 'note', text: 'Máy chủ chưa cài phần thông báo (Database\\24_ThongBao.sql).' })); return; }
    body.appendChild(line('Máy chủ gửi thông báo', me.push ? 'Đang BẬT' : 'Đang TẮT (Quản trị bật ở Quản trị → Thông báo). Vẫn bật trước được trên máy này.', me.push ? 'good' : 'warn'));
    body.appendChild(line('Bạn đã bật trên', (me.subs || 0) + ' thiết bị'));
    if (!pushSupport()) {
      body.appendChild(line('Máy này', 'Chưa dùng được', 'warn'));
      body.appendChild(h('div', { class: 'note', text: !window.isSecureContext ? 'Trang đang mở bằng http. Thông báo chỉ chạy khi mở app MES bằng https://…:8443 (Menu → Cài app lên điện thoại).'
        : isIos() && !isStandalone() ? 'iPhone / iPad: mở bằng Safari → nút Chia sẻ → "Thêm vào MH chính", rồi mở app MES từ biểu tượng đó (cần iOS 16.4 trở lên).'
        : 'Trình duyệt này không hỗ trợ thông báo đẩy. Android: dùng Chrome; iPhone: cập nhật iOS 16.4 trở lên.' }));
      return;
    }
    var st = line('Máy này', 'đang kiểm tra…'), acts = h('div', { class: 'row' });
    body.appendChild(st); body.appendChild(acts);
    currentSub().then(function (s) {
      var perm = Notification.permission, v = st.lastChild;
      v.textContent = s ? 'Đã bật thông báo' : perm === 'denied' ? 'Đang CHẶN thông báo' : 'Chưa bật'; v.className = s ? 'good' : 'warn';
      clear(acts);
      if (!s) acts.appendChild(btn('🔔 Bật thông báo trên máy này', function () {
        enablePush().then(function () {
          toast('Đã bật thông báo trên máy này.');
          if (nudge) { close(); return refreshBell(); }
          return refreshBell().then(draw);
        }, fail);
      }, 'primary'));
      else acts.appendChild(btn('Tắt trên máy này', function () { disablePush().then(function () { toast('Đã tắt thông báo trên máy này.'); return refreshBell(); }).then(draw, fail); }));
      acts.appendChild(btn('Gửi thử cho tôi', function () {
        api('POST', '/api/notify/test').then(function (r) {
          toast(r.devices ? 'Đã gửi tới ' + r.ok + ' / ' + r.devices + ' thiết bị' + (r.fail ? ' – lỗi: ' + r.errors[0] : '.') : 'Bạn chưa bật thông báo trên thiết bị nào.', !!r.fail || !r.devices);
          refreshBell();
        }, fail);
      }));
      if (perm === 'denied') body.appendChild(h('div', { class: 'note', text: 'Máy đang chặn thông báo của app MES: mở Cài đặt điện thoại → Thông báo → InjectionMES (Android: giữ biểu tượng app → Thông tin ứng dụng → Thông báo) để cho phép lại.' }));
    });
  }
  var dlg = h('div', { class: 'dialog' }, [h('h3', { text: nudge ? '🔔 Bật thông báo MES' : 'Thông báo trên máy này' }), body, h('div', { class: 'foot' }, [nudge ? btn('Để sau', snooze) : btn('Đóng', close, 'primary')])]);
  ov = h('div', { class: 'overlay' }, dlg);
  document.body.appendChild(ov);
  draw(); refreshBell().then(draw);
}

function pageNotify(page) {
  var tabs = h('div', { class: 'tabs' }), box = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }), S = null, dirty = false, nf = null;
  var RNAME = { Viewer: 'Chỉ xem', Office: 'Văn phòng', Supervisor: 'Tổ trưởng', Engineer: 'Kỹ thuật', Admin: 'Quản trị' };
  function show(id) {
    Array.prototype.forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === id); });
    clear(box);
    if (id === 'cfg') { if (S) draw(); else load(); }
    else if (id === 'log') logTab(); else subsTab();
  }
  [['cfg', 'Cài đặt'], ['log', 'Nhật ký gửi'], ['subs', 'Thiết bị đã bật']].forEach(function (t) {
    tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], onclick: function () { if (t[0] !== 'cfg' && dirty && !confirmBox('Có thay đổi chưa lưu – vẫn chuyển tab?')) return; show(t[0]); } }));
  });
  page.appendChild(tabs); page.appendChild(box);

  function load() { api('GET', '/api/notify/settings').then(function (r) { S = r; dirty = false; draw(); }, fail); }
  function save(msg) {
    return api('POST', '/api/notify/settings', { cfg: S.cfg }).then(function () { dirty = false; toast(msg || 'Đã lưu cài đặt thông báo.'); refreshBell(); draw(); });
  }
  function ruleOf(d) { return S.cfg.rules[d.code]; }
  function whoText(r) {
    var a = (r.roles || []).map(function (x) { return RNAME[x] || x; });
    if (r.users && r.users.length) a.push(r.users.length + ' người');
    return a.join(', ') || '(không ai)';
  }
  function draw() {
    if (!box.querySelector || !tabs.querySelector('.on') || tabs.querySelector('.on').getAttribute('data-id') !== 'cfg') return;
    var keepQ = nf ? nf.q.value : ''; clear(box);
    var c = S.cfg;
    var push = h('input', { type: 'checkbox', checked: c.push, onchange: function (e) { c.push = e.target.checked; dirty = true; } });
    var contact = h('input', { type: 'text', value: c.contact || '', placeholder: 'mailto:it@congty.com', style: 'width:230px', oninput: function (e) { c.contact = e.target.value.trim(); dirty = true; } });
    var qf = h('input', { type: 'time', value: c.quietFrom || '', onchange: function (e) { c.quietFrom = e.target.value; dirty = true; } });
    var qt = h('input', { type: 'time', value: c.quietTo || '', onchange: function (e) { c.quietTo = e.target.value; dirty = true; } });
    var rows = S.defs.map(function (d) { var r = ruleOf(d); return { d: d, r: r }; });
    var cols = [
      { key: 'name', label: 'Loại thông báo', fmt: function (v, x) { return x.d.name; } },
      { key: 'on', label: 'Bật', fmt: function (v, x) { return x.r.on ? '✓' : '–'; }, cls: function (v, x) { return x.r.on ? 'good' : ''; } },
      { key: 'thr', label: 'Gửi khi', fmt: function (v, x) { return x.d.thrLabel + ' ' + num(x.r.thr) + ' ' + x.d.unit; } },
      { key: 'who', label: 'Gửi cho', wrap: true, cls: function () { return 'whocell'; }, fmt: function (v, x) { return whoText(x.r); } },
      { key: 'mc', label: 'Máy', fmt: function (v, x) { return x.d.machineRule ? (x.r.machines && x.r.machines.length ? x.r.machines.length + ' máy' : 'Tất cả') : '–'; } },
      { key: 'rep', label: 'Nhắc lại', fmt: function (v, x) { return x.r.repeatMin > 0 && x.r.repeatMax > 0 ? 'sau ' + x.r.repeatMin + ' phút, tối đa ' + x.r.repeatMax + ' lần' : 'Không'; } },
      { key: 'lv', label: 'Mức', fmt: function (v, x) { return x.r.urgent ? 'Khẩn' : x.r.quiet ? 'Thường' : 'Thường, cả giờ yên lặng'; }, cls: function (v, x) { return x.r.urgent ? 'warn' : ''; } },
      { key: 'pv', label: 'Ví dụ tin', wrap: true, cls: function () { return 'pvcell'; }, fmt: function (v, x) { return h('span', null, [h('b', { text: notiFill(x.r.title, NOTI_SAMPLE) }), h('br'), notiFill(x.r.body, NOTI_SAMPLE)]); } },
      { key: 'ed', label: '', sort: false, fmt: function (v, x) { return btn('Sửa', function () { editRule(x.d); }); } }];
    nf = navSearchPage(box, { placeholder: 'Tìm loại thông báo, người nhận, nội dung…', q0: keepQ, unit: 'loại',
      tools: [h('label', { class: 'pushsw' }, [push, ' Gửi thông báo đẩy tới điện thoại']), h('label', { text: 'Liên hệ' }), contact, h('label', { text: 'Giờ yên lặng' }), qf, h('span', { text: '–' }), qt,
        btn('Lưu', function () { save().catch(fail); }, 'primary'), btn('Hủy thay đổi', function () { if (!dirty || confirmBox('Bỏ các thay đổi chưa lưu?')) load(); }),
        h('span', { class: 'hint', text: 'Thiết bị đã bật: ' + S.users.reduce(function (s, u) { return s + u.Devices; }, 0) + '.' })],
      chips: ['Đang bật', 'Đang tắt', 'Khẩn', 'Nhắc lại'],
      groups: function (rs) { var ids = []; rs.forEach(function (x) { var g = x.d.group || 'Khác'; if (ids.indexOf(g) < 0) ids.push(g); }); return ids.map(function (g) { return { id: g, label: g, icon: 'bell' }; }); },
      groupOf: function (x) { return x.d.group || 'Khác'; },
      text: function (x) { return [x.d.name, x.d.group, x.d.code, x.r.on ? 'đang bật' : 'đang tắt', whoText(x.r), x.r.urgent ? 'khẩn' : 'thường', x.r.repeatMin > 0 && x.r.repeatMax > 0 ? 'nhắc lại' : '', x.r.title, x.r.body].join(' '); },
      draw: function (vis, b) { b.appendChild(grid(vis, cols, { noSort: true, onRow: function (x) { editRule(x.d); } })); } });
    nf.setRows(rows);
  }
  function editRule(d) {
    var r = JSON.parse(JSON.stringify(ruleOf(d))), ov, err = h('div', { class: 'err' }), body = h('div', { class: 'body' }), focusEl = null;
    function close() { ov.remove(); }
    function cbx(on, label, fn) { return h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: on, onchange: function (e) { fn(e.target.checked); } }), ' ' + label]); }
    function toggle(arr, v, on) { var i = arr.indexOf(v); if (on && i < 0) arr.push(v); if (!on && i >= 0) arr.splice(i, 1); }
    var on = h('input', { type: 'checkbox', checked: r.on, onchange: function (e) { r.on = e.target.checked; } });
    var thr = numInput('num', { value: r.thr, style: 'width:90px' });
    var title = h('input', { type: 'text', value: r.title, maxlength: 150 }), text = h('textarea', { value: r.body || '', maxlength: 500, style: 'height:70px;font:inherit;white-space:normal' });
    var repM = numInput('int', { value: r.repeatMin, style: 'width:70px' }), repX = numInput('int', { value: r.repeatMax, style: 'width:70px' });
    var urgent = h('input', { type: 'checkbox', checked: r.urgent }), quiet = h('input', { type: 'checkbox', checked: r.quiet });
    var pv = h('div', { class: 'notipv' });
    function preview() { clear(pv).appendChild(h('b', { text: notiFill(title.value, NOTI_SAMPLE) })); pv.appendChild(h('div', { text: notiFill(text.value, NOTI_SAMPLE) })); }
    [title, text].forEach(function (x) { x.addEventListener('input', preview); x.addEventListener('focus', function () { focusEl = x; }); });
    function row(label, kids) { return h('div', { class: 'row' }, [h('label', { text: label })].concat(kids)); }
    body.appendChild(h('div', { class: 'note', text: d.group + ' · mã ' + d.code }));
    body.appendChild(row('Bật', [on]));
    body.appendChild(row(d.thrLabel + ' (' + d.unit + ')', [thr]));
    body.appendChild(row('Gửi cho vai trò', [h('div', { class: 'chks' }, ['Office', 'Supervisor', 'Engineer', 'Admin', 'Viewer'].map(function (x) {
      return cbx(r.roles.indexOf(x) >= 0, RNAME[x], function (v) { toggle(r.roles, x, v); }); }))]));
    body.appendChild(row('Và từng người', [h('div', { class: 'chks scroll' }, S.users.map(function (u) {
      return cbx(r.users.indexOf(u.UserId) >= 0, (u.FullName || u.UserName) + ' (' + (RNAME[u.Role] || u.Role) + (u.Devices ? ', ' + u.Devices + ' máy' : '') + ')', function (v) { toggle(r.users, u.UserId, v); }); }))]));
    if (d.machineRule) body.appendChild(row('Chỉ các máy (bỏ trống = tất cả)', [h('div', { class: 'chks scroll' }, state.lookups.machines.map(function (m) {
      return cbx(r.machines.indexOf(m.id) >= 0, m.name, function (v) { toggle(r.machines, m.id, v); }); }))]));
    body.appendChild(row('Nhắc lại nếu chưa hết sau (phút)', [repM, h('span', { class: 'hint', text: 'tối đa' }), repX, h('span', { class: 'hint', text: 'lần (0 = không nhắc)' })]));
    body.appendChild(row('Khẩn', [urgent]));
    body.appendChild(row('Theo giờ yên lặng', [quiet]));
    body.appendChild(row('Tiêu đề', [title]));
    body.appendChild(row('Nội dung', [text]));
    body.appendChild(row('Chèn biến', [h('div', { class: 'chks' }, d.vars.map(function (v) {
      return h('button', { type: 'button', class: 'btn varbtn', title: v.desc, text: '{' + v.name + '}', onclick: function () {
        var el = focusEl || text, s = el.selectionStart || el.value.length, t = '{' + v.name + '}';
        el.value = el.value.slice(0, s) + t + el.value.slice(el.selectionEnd || s); el.focus(); el.setSelectionRange(s + t.length, s + t.length); preview(); } }); }))]));
    body.appendChild(h('div', { class: 'note', text: 'Biến: ' + d.vars.map(function (v) { return '{' + v.name + '} = ' + v.desc; }).join(' · ') }));
    body.appendChild(row('Xem trước', [pv])); preview();
    var dlg = h('div', { class: 'dialog wide' }, [h('h3', { text: 'Thông báo: ' + d.name }), body, err, h('div', { class: 'foot' }, [
      btn('Nội dung mặc định', function () { title.value = d.def.title; text.value = d.def.body; thr.value = d.def.thr; preview(); }),
      btn('Hủy', close),
      btn('Lưu', function () {
        var n = parseFloat(numVal(thr.value, 'num'));
        if (!(n > 0) && !(n === 0 && d.def.thr === 0)) { err.textContent = 'Ngưỡng phải lớn hơn 0.'; return; }
        if (!title.value.trim()) { err.textContent = 'Tiêu đề bắt buộc.'; return; }
        r.thr = n; r.title = title.value.trim(); r.body = text.value.trim(); r.urgent = urgent.checked; r.quiet = quiet.checked;
        r.repeatMin = +numVal(repM.value, 'int') || 0; r.repeatMax = +numVal(repX.value, 'int') || 0;
        var old = S.cfg.rules[d.code]; S.cfg.rules[d.code] = r;
        save('Đã lưu "' + d.name + '".').then(close, function (e) { S.cfg.rules[d.code] = old; err.textContent = e.message; });
      }, 'primary')])]);
    ov = h('div', { class: 'overlay' }, dlg);
    document.body.appendChild(ov);
  }
  function logTab() {
    var from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }), names = {}, shown = [];
    (S ? S.defs : []).forEach(function (d) { names[d.code] = d.name; }); names.TEST = 'Gửi thử'; names.SECURITY = 'Bảo mật';
    var cols = [{ key: 'CreatedAt', label: 'Lúc', fmt: fmtDT }, { key: 'RuleCode', label: 'Loại', fmt: function (v) { return names[v] || v; } },
      { key: 'Title', label: 'Tiêu đề', wrap: true }, { key: 'Body', label: 'Nội dung', wrap: true },
      { key: 'Recipients', label: 'Người nhận / đã đọc', fmt: function (v, r) { return v + ' / ' + r.ReadCount; } },
      { key: 'SendCount', label: 'Lần gửi', num: true }, { key: 'PushOk', label: 'Máy nhận', num: true },
      { key: 'PushFail', label: 'Lỗi', num: true, cls: function (v) { return v ? 'warn' : ''; } }, { key: 'PushNote', label: 'Ghi chú', wrap: true },
      { key: 'ResolvedAt', label: 'Sự cố hết lúc', fmt: function (v) { return v ? fmtDT(v) : 'đang'; } }];
    var F = navSearchPage(box, { placeholder: 'Tìm loại, tiêu đề, nội dung, ghi chú…', unit: 'tin',
      tools: [].concat(field('Từ ngày', from), [btn('Tải', load, 'primary', 'refresh'), btn('CSV', function () { exportCsv('NhatKyThongBao', shown, cols); }, '', 'file-spreadsheet')]),
      chips: ['Chưa hết', 'Lỗi gửi', 'Gửi thử'],
      groups: function (rows) { var c = {}, ids = []; rows.forEach(function (r) { var k = r.RuleCode || '_none'; if (!(k in c)) { c[k] = 0; ids.push(k); } c[k]++; }); ids.sort(function (a, b) { return c[b] - c[a]; }); return ids.map(function (k) { return { id: k, label: names[k] || (k === '_none' ? '(khác)' : k), icon: k === 'TEST' ? 'send' : 'bell' }; }); },
      groupOf: function (r) { return r.RuleCode || '_none'; },
      text: function (r) { return [fmtDT(r.CreatedAt), names[r.RuleCode] || r.RuleCode, r.Title, r.Body, r.PushNote, r.ResolvedAt ? 'đã hết' : 'chưa hết', r.PushFail ? 'lỗi gửi' : '', r.RuleCode === 'TEST' ? 'gửi thử' : ''].join(' '); },
      draw: function (rows, b) { shown = rows; b.appendChild(grid(rows, cols, { sortId: 'notify-log' })); } });
    function load() { api('GET', '/api/notify/log?' + qs({ from: from.value + 'T00:00' })).then(function (rows) { F.setRows(rows); }, fail); }
    load();
  }
  function subsTab() {
    var cols = [{ key: 'UserName', label: 'Người dùng', fmt: function (v, r) { return (r.FullName || v) + ' (' + v + ')'; } }, { key: 'Role', label: 'Vai trò', fmt: function (v) { return RNAME[v] || v; } },
      { key: 'Service', label: 'Dịch vụ' }, { key: 'UserAgent', label: 'Thiết bị', wrap: true }, { key: 'CreatedAt', label: 'Bật lúc', fmt: fmtDT },
      { key: 'LastOkAt', label: 'Nhận được gần nhất', fmt: fmtDT }, { key: 'LastError', label: 'Lỗi gần nhất', wrap: true, cls: function (v) { return v ? 'warn' : ''; } },
      { key: 'Id', label: '', sort: false, fmt: function (v, r) { return btn('Xóa', function () {
        if (confirmBox('Xóa thiết bị của ' + r.UserName + '? Thiết bị đó sẽ không nhận thông báo cho tới khi bật lại.')) api('DELETE', '/api/notify/subs/' + v).then(function () { load(); }, fail); }, 'danger'); } }];
    function devOf(r) { var u = (r.UserAgent || '').toLowerCase(); return u.indexOf('android') >= 0 ? 'Android' : (u.indexOf('iphone') >= 0 || u.indexOf('ipad') >= 0) ? 'iPhone' : u.indexOf('windows') >= 0 ? 'Windows' : 'Khác'; }
    var shown = [];
    var F = navSearchPage(box, { placeholder: 'Tìm người dùng, vai trò, thiết bị, lỗi…', unit: 'thiết bị',
      tools: [btn('Tải', load, 'primary', 'refresh'), btn('CSV', function () { exportCsv('ThietBiThongBao', shown, cols); }, '', 'file-spreadsheet')],
      chips: ['Android', 'iPhone', 'Windows', 'Lỗi'],
      groups: function () { return [{ id: 'Admin', label: RNAME.Admin, icon: 'shield-lock' }, { id: 'Engineer', label: RNAME.Engineer, icon: 'tool' }, { id: 'Supervisor', label: RNAME.Supervisor, icon: 'user-check' }, { id: 'Office', label: RNAME.Office, icon: 'clipboard-list' }, { id: 'Viewer', label: RNAME.Viewer, icon: 'eye' }]; },
      groupOf: function (r) { return r.Role; },
      text: function (r) { return [r.UserName, r.FullName, RNAME[r.Role] || r.Role, r.Service, devOf(r), r.UserAgent, r.LastError ? 'lỗi ' + r.LastError : ''].join(' '); },
      draw: function (rows, b) { shown = rows; b.appendChild(grid(rows, cols, { sortId: 'notify-subs' })); } });
    function load() { api('GET', '/api/notify/subs').then(function (rows) { F.setRows(rows); }, fail); }
    load();
  }
  show('cfg');
}
