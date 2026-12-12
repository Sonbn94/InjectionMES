/* InjectionMES – giao diện web (JavaScript thuần, không dùng thư viện ngoài, chạy được trong mạng nội bộ không có Internet).
   Mọi nội dung đưa lên trang đều qua textContent / h() nên không chèn được mã HTML từ dữ liệu. */
'use strict';

// Mọi ô nhập một dòng: bấm Enter / nút "Xong" trên bàn phím điện thoại → ẩn bàn phím (bỏ focus). Chạy sau xử lý Enter riêng của từng ô (tìm kiếm, nhảy ô…).
document.addEventListener('keydown', function (ev) {
  if (ev.key !== 'Enter' && ev.keyCode !== 13) return;
  var t = ev.target;
  if (t && t.tagName === 'INPUT' && !/^(checkbox|radio|button|submit|file|range|color|image|reset)$/i.test(t.type)) setTimeout(function () { if (document.activeElement === t) t.blur(); }, 0);
});
document.addEventListener('focusin', function (ev) {
  var t = ev.target;
  if (t && t.tagName === 'INPUT' && !t.getAttribute('enterkeyhint') && !/^(checkbox|radio|button|submit|file|range|color|image|reset)$/i.test(t.type)) t.setAttribute('enterkeyhint', t.type === 'search' ? 'search' : 'done');   // phím Enter trên bàn phím hiện chữ "Xong"
});

// Vuốt ngang để đổi tab (điện thoại): mọi trang có thanh tab (.tabs) – vuốt trái = tab kế, vuốt phải = tab trước. (Tab khu ở Tổng quan có xử lý vuốt riêng.)
(function () {
  var sx = 0, sy = 0, t0 = 0, tgt = null;
  function blocked(el) {                                           // không vuốt khi đang thao tác ô nhập, hộp thoại, bảng/khung cuộn ngang, ảnh/camera
    for (var n = el; n && n.nodeType === 1 && n.id !== 'app'; n = n.parentNode) {
      if (/^(INPUT|TEXTAREA|SELECT|CANVAS|VIDEO)$/.test(n.tagName) || n.classList.contains('dialog') || n.classList.contains('tabs')) return true;
      if (n.scrollWidth > n.clientWidth + 4) { var ox = getComputedStyle(n).overflowX; if (ox === 'auto' || ox === 'scroll') return true; }
    }
    return false;
  }
  document.addEventListener('touchstart', function (e) {
    if (e.touches.length !== 1) { t0 = 0; return; }
    sx = e.touches[0].clientX; sy = e.touches[0].clientY; t0 = Date.now(); tgt = e.target;
  }, { passive: true });
  document.addEventListener('touchend', function (e) {
    if (!t0 || !e.changedTouches.length) return;
    var dx = e.changedTouches[0].clientX - sx, dy = e.changedTouches[0].clientY - sy, quick = Date.now() - t0 < 700; t0 = 0;
    if (!quick || Math.abs(dx) < 60 || Math.abs(dx) < Math.abs(dy) * 1.5) return;
    if (document.querySelector('.dialog') || !tgt || blocked(tgt)) return;
    var bars = document.querySelectorAll('#app .tabs:not(.zonetabs)'), bar = null, i;
    for (i = 0; i < bars.length; i++) if (bars[i].offsetParent !== null) { bar = bars[i]; break; }
    if (!bar) return;
    var bs = Array.prototype.filter.call(bar.children, function (b) { return b.tagName === 'BUTTON' && b.offsetParent !== null && !b.disabled; });
    var cur = -1; bs.forEach(function (b, k) { if (b.classList.contains('on')) cur = k; });
    var nx = bs[cur + (dx < 0 ? 1 : -1)];
    if (cur < 0 || !nx) return;
    nx.click();
    try { nx.scrollIntoView({ inline: 'center', block: 'nearest' }); } catch (x) { }
  }, { passive: true });
})();

// ============================================================ tiện ích
function h(tag, attrs, kids) {
  var e = document.createElement(tag);
  if (attrs) Object.keys(attrs).forEach(function (k) {
    var v = attrs[k];
    if (v === null || v === undefined || v === false) return;
    if (k === 'class') e.className = v;
    else if (k === 'text') e.textContent = v;
    else if (k.slice(0, 2) === 'on') e.addEventListener(k.slice(2), v);
    else if (k === 'style') e.style.cssText = v;
    else if (k === 'value') e.value = v;
    else if (k === 'checked' || k === 'disabled' || k === 'selected') e[k] = !!v;
    else e.setAttribute(k, v);
  });
  [].concat(kids === undefined ? [] : kids).forEach(function (c) {
    if (c === null || c === undefined || c === false) return;
    e.appendChild(typeof c === 'object' ? c : document.createTextNode(String(c)));
  });
  return e;
}
function cssv(name) { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); }
/** Ô nhập số (19/11/2026): chỉ nhận chữ số, điện thoại hiện bàn phím số.
    kind 'count' = số đếm shot (tự chia nhóm 1.234.567, gửi đi chỉ chữ số) · 'int' = số nguyên · 'num' = số thập phân (1 dấu , hoặc .). */
function cleanNum(s, kind) {
  s = String(s === null || s === undefined ? '' : s);
  if (kind !== 'num') { var d = s.replace(/[^\d]/g, ''); return kind === 'count' && d ? Number(d).toLocaleString('vi-VN') : d; }
  var neg = /^\s*-/.test(s) ? '-' : '';                                 // số âm (sai lệch kích thước, giới hạn dưới) – 24/11/2026
  s = s.replace(/,/g, '.').replace(/[^\d.]/g, ''); var p = s.indexOf('.');
  return neg + (p < 0 ? s : s.slice(0, p + 1) + s.slice(p + 1).replace(/\./g, ''));
}
var NUMK = { count: 1, 'int': 1, num: 1 };
function numVal(s, kind) { return kind === 'num' ? cleanNum(s, 'num') : String(s || '').replace(/[^\d]/g, ''); }
function numInput(kind, attrs) {
  var a = { type: 'text', inputmode: kind === 'num' ? 'decimal' : 'numeric', pattern: kind === 'num' ? null : '[0-9]*', autocomplete: 'off', enterkeyhint: 'done' };
  Object.keys(attrs || {}).forEach(function (k) { a[k] = attrs[k]; });
  if (a.value !== undefined && a.value !== null) a.value = cleanNum(a.value, kind);
  var e = h('input', a);
  e.addEventListener('input', function () {
    var pos = e.selectionStart === null ? e.value.length : e.selectionStart, keep = e.value.slice(0, pos).replace(/[^\d.,]/g, '').length, v = cleanNum(e.value, kind);
    if (v === e.value) return;
    e.value = v;
    for (var i = 0, n = 0; i < v.length && n < keep; i++) if (/[\d]/.test(v[i]) || (kind === 'num' && v[i] === '.')) n++;
    try { e.setSelectionRange(i, i); } catch (x) { }
  });
  e.addEventListener('focus', function () { if (e.value) setTimeout(function () { try { e.select(); } catch (x) { } }, 0); });   // chạm vào = chọn hết, gõ đè luôn
  return e;
}
function clear(e) { while (e.firstChild) e.removeChild(e.firstChild); return e; }
function pad(n) { return (n < 10 ? '0' : '') + n; }

function toast(msg, isErr) {
  var d = h('div', { class: isErr ? 'err' : '', title: 'Bấm để đóng' }, [h('span', { text: msg }), h('span', { class: 'toastx', text: '×' })]);
  var t = setTimeout(function () { d.remove(); }, isErr ? 7000 : 3500);
  d.addEventListener('click', function () { clearTimeout(t); d.remove(); });
  document.getElementById('toast').appendChild(d);
}
var _netOff = false;
function setNetOff(off) {
  _netOff = !!off;
  document.querySelectorAll('.netoff').forEach(function (e) { e.style.display = _netOff ? '' : 'none'; });
}
window.addEventListener('offline', function () { setNetOff(true); });
window.addEventListener('online', function () { setNetOff(false); });
function setBusy(b, on, txt) {
  if (!b) return;
  if (on) {
    if (!b._busySaved) { b._busySaved = Array.prototype.slice.call(b.childNodes); }
    b.disabled = true; b.classList.add('busy'); b.textContent = txt || 'Đang lưu…';
  } else {
    b.disabled = false; b.classList.remove('busy');
    if (b._busySaved) { clear(b); b._busySaved.forEach(function (n) { b.appendChild(n); }); b._busySaved = null; }
  }
}

var onUnauthorized = null;
function api(method, url, body, signal) {
  var opt = { method: method, credentials: 'same-origin', headers: {} };
  if (method !== 'GET') opt.headers['X-MES'] = '1';
  if (body !== undefined) { opt.headers['Content-Type'] = 'application/json'; opt.body = JSON.stringify(body); }
  // thời gian chờ tối đa (26/11/2026): Wi-Fi yếu không làm nút Lưu khóa mãi; lỗi chứa "Không kết nối" → nháp ngoại tuyến xử lý như mất mạng
  var ctl = typeof AbortController === 'function' ? new AbortController() : null, tmr = null;
  if (ctl) { opt.signal = ctl.signal; tmr = setTimeout(function () { ctl.abort(); }, opt.body && opt.body.length > 200000 ? 180000 : 60000); }
  // signal ngoài (PageContext): rời trang / đổi bộ lọc thì hủy request; lỗi mang cờ aborted để ctx.api bỏ qua im lặng
  var outer = false;
  if (ctl && signal) { if (signal.aborted) ctl.abort(); else signal.addEventListener('abort', function () { outer = true; ctl.abort(); }); }
  return fetch(url, opt).then(function (r) {
    clearTimeout(tmr);
    if (_netOff) setNetOff(false);
    return r.json().catch(function () { return { error: 'Máy chủ trả lời không hợp lệ (' + r.status + ').' }; }).then(function (j) {
      if (r.ok) return j;
      if (r.status === 401 && onUnauthorized && url !== '/api/login') onUnauthorized();
      var e = new Error((j && j.error) || ('Lỗi ' + r.status)); e.status = r.status; throw e;
    });
  }, function (e) {
    clearTimeout(tmr);
    if (outer || (signal && signal.aborted)) { var ab = new Error('aborted'); ab.aborted = true; throw ab; }
    setNetOff(true);
    throw new Error(e && e.name === 'AbortError' ? 'Không kết nối được máy chủ (quá lâu không trả lời) – kiểm tra lại trước khi lưu lần nữa.' : 'Không kết nối được máy chủ.');
  });
}
function qs(o) {
  return Object.keys(o).filter(function (k) { return o[k] !== null && o[k] !== undefined && o[k] !== ''; })
    .map(function (k) { return encodeURIComponent(k) + '=' + encodeURIComponent(o[k]); }).join('&');
}
function fail(e) { toast(e.message || String(e), true); }

// ---- Cài đặt hệ thống (26/11/2026): ngưỡng hiển thị do Quản trị cài ở Hệ thống → Cài đặt hệ thống (/api/system/ui); chưa tải được = mặc định dưới đây
var SYS_DEF = { oeeGoodPct: 85, oeeWarnPct: 60, moldChangeWarnMin: 60, moldChangeBadMin: 120, cycleSlowPct: 5, backupLateHours: 26, overviewRefreshSec: 10,
  commUpWarn: 99, commUpBad: 95, commLossWarn: 2, commLossBad: 10, commReadWarnMs: 300, commReadBadMs: 1000, commFailWarnPct: 1, commFailBadPct: 5, commOutWarn: 3, commDataOldSec: 120,
  srvCpuWarn: 70, srvCpuBad: 90, srvRamWarn: 80, srvRamBad: 90, srvDiskCWarnGB: 50, srvDiskCBadGB: 20, srvDiskDataWarnGB: 100, srvDiskDataBadGB: 20, srvSqlWarnMs: 50, srvSqlBadMs: 200,
  srvWebWarnMs: 300, srvWebBadMs: 1000, srvCollectorWarnSec: 120, srvCollectorBadSec: 300, rememberDays: 30, pwMinLen: 8, pwNeedMix: true, dtDetailMinMinutes: 30,
  dtOtherSuggest: 'KHUON:Vệ sinh khuôn,KHUON:Đứt gate / Tắc nhựa,VATLIEU:Hết SUS / Insert,VATLIEU:Hết nhựa,MAYHONG:Robot lấy SP,THUKHUON:Test máy / Hiệu chuẩn,KHUON:Chỉnh thông số ép',
  dtOtherKeywords: 'MAYHONG:Jig=jig|jic|dap get|dap gate|cat gate|cat get|khoan get|khoan gate;MAYHONG:Robot lấy SP=robot;MAYHONG:Gia nhiệt / Đầu phun=hong nhiet|gia nhiet;MAYHONG:Máy phụ trợ=may nuoc|bom mo|bang tai;THUKHUON:Test máy / Hiệu chuẩn=test may|tet may;THUKHUON:Test mẫu R&D=rd|r&d;THUKHUON:Thử khuôn mới=test khuon|tet khuon|thu khuon;KHONGKH=het kh|het ke hoach|du ke hoach|du kh|khong co ke hoach|ko co ke hoach|kg co ke hoach|khong kh|ko kh|stop 5h|nghi ca;NHANSU:Không có người thay máy=nguoi thay may|thay may;NHANSU:Dừng giải lao=giai lao|an com|gio an|di an;VATLIEU:Hết SUS / Insert=het sus|het insert|sus;VATLIEU:Hết nhựa=het nhua;KHUON:Vệ sinh khuôn=ve sinh khuon;KHUON:Đứt gate / Tắc nhựa=gate|get|gete|tac nhua|ket nhua;KHUON:Kẹt pin / Chốt đẩy / Slide=ket pin|ket bin|chot day|slide;CHATLUONG:Tẩy nòng / Làm sạch trục vít=tay nong|lam sach truc vit|cham den|long mau;KHUON:Đổi màu / Vệ sinh nòng=doi mau|phoi nhua;KHUON:Chỉnh thông số ép=chinh cam|chinh thong so;CHATLUONG:Chờ QC duyệt mẫu=qc',
  serverIp: '192.168.70.250', vpnIp: '100.111.198.54',
  agentChatMinRole: 'Supervisor', agentChatDailyTokens: 300000 };
function sysv(k) { var x = state.sys; return x && x[k] !== undefined && x[k] !== null ? x[k] : SYS_DEF[k]; }
/** Màu OEE theo ngưỡng cài đặt: 0 đỏ, 1 vàng, 2 xanh (v là tỉ lệ 0–1). */
function oeeLvl(v) { return v >= sysv('oeeGoodPct') / 100 ? 2 : v >= sysv('oeeWarnPct') / 100 ? 1 : 0; }
/** Mức theo 2 ngưỡng: lớn hơn bad → 'bad', lớn hơn warn → 'warn' (hoặc ngược lại khi low = true: nhỏ hơn). */
function lvl(v, warnKey, badKey, low) {
  if (v === null || v === undefined || v === '') return '';
  var w = sysv(warnKey), b = sysv(badKey);
  return low ? (v < b ? 'bad' : v < w ? 'warn' : 'good') : (v > b ? 'bad' : v > w ? 'warn' : 'good');
}

// ---- thời gian: máy chủ gửi "yyyy-MM-ddTHH:mm:ss" theo giờ xưởng; hiển thị nguyên văn, không đổi múi giờ
function fmtDT(s) { return s ? s.slice(8, 10) + '/' + s.slice(5, 7) + '/' + s.slice(0, 4) + ' ' + s.slice(11, 19) : ''; }
function fmtD(s) { return s ? s.slice(8, 10) + '/' + s.slice(5, 7) + '/' + s.slice(0, 4) : ''; }
function localInput(d) { return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + 'T' + pad(d.getHours()) + ':' + pad(d.getMinutes()); }
function dateInput(d) { return localInput(d).slice(0, 10); }
function lsGet(k) { try { return localStorage.getItem(k); } catch (e) { return null; } }
function lsSet(k, v) { try { localStorage.setItem(k, v); } catch (e) { } }
/** Ca đang chạy theo giờ máy (lookups shifts có s/e 'HH:mm'); ca qua nửa đêm, sau 0 h → ngày ca = hôm trước. */
function curShift(shifts, now) {
  now = now || new Date();
  var m = now.getHours() * 60 + now.getMinutes(), r = null;
  function mi(s) { var p = String(s || '').split(':'); return Number(p[0]) * 60 + Number(p[1]); }
  (shifts || []).forEach(function (x) {
    if (r || !x.s || !x.e) return;
    var a = mi(x.s), b = mi(x.e);
    if (a < b ? m >= a && m < b : m >= a || m < b) { var d = new Date(now); if (a >= b && m < b) d.setDate(d.getDate() - 1); r = { id: x.id, date: d }; }
  });
  return r;
}
function hoursAgo(n) { return new Date(Date.now() - n * 3600e3); }
// mốc thời gian của biểu đồ (ms theo giờ xưởng) -> chuỗi
function msFmt(ms, f) {
  var d = new Date(ms), D = pad(d.getUTCDate()) + '/' + pad(d.getUTCMonth() + 1), T = pad(d.getUTCHours()) + ':' + pad(d.getUTCMinutes());
  if (f === 'd') return D;
  if (f === 't') return T + ':' + pad(d.getUTCSeconds());
  if (f === 'full') return D + '/' + d.getUTCFullYear() + ' ' + T + ':' + pad(d.getUTCSeconds());
  return D + ' ' + T;
}
function num(v, digits) {
  if (v === null || v === undefined || v === '') return '';
  var n = Number(v);
  if (isNaN(n)) return String(v);
  if (digits !== undefined) return n.toLocaleString('vi-VN', { minimumFractionDigits: digits, maximumFractionDigits: digits });
  var a = Math.abs(n);
  return n.toLocaleString('vi-VN', { maximumFractionDigits: a >= 1000 ? 1 : a >= 100 ? 2 : a >= 1 ? 3 : 5 });
}
/** Số chữ số lẻ khi hiển thị một thông số: áp suất (tên chứa Press) và lực đẩy % = số nguyên (anh Sơn 18/11/2026); undefined = tự động. */
function pDec(name) { return name && (/Press/.test(name) || /^EjectForce/.test(name)) ? 0 : undefined; }
function pnum(name, v) { var d = pDec(name); return d === undefined ? num(v) : num(v, d); }
/** Bỏ dấu tiếng Việt + chữ thường – để tìm "ap giu" ra "Áp giữ". */
function fold(t) { return String(t || '').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').toLowerCase(); }
/** Ô tìm kiếm (19/11/2026): tách chữ gõ vào thành các từ (không dấu); hasWords = mọi từ đều có trong text (ở bất kỳ thông tin nào). */
function words(q) { return fold(String(q || '').trim()).split(/\s+/).filter(Boolean); }
function hasWords(text, ws) { var k = fold(text); return ws.every(function (w) { return k.indexOf(w) >= 0; }); }
/** Mọi thông tin của 1 khuôn để tìm: tên hiển thị, mã, model, item, số #, sản phẩm / khách hàng, mã tài sản (QR). */
function moldText(m) { return [m.name, m.Code, m.Model, m.Item, m.MoldNo ? '#' + m.MoldNo : '', m.ProductName, m.AssetCode].join(' '); }
var MOLD_Q = 'Tìm khuôn: model, item, số #, khách hàng, mã tài sản…';
function pct(v) { return v === null || v === undefined ? '' : num(v * 100, 1) + '%'; }

var STATUS = [
  { text: 'MẤT KẾT NỐI', name: 'Mất kết nối', color: 'var(--off)' }, { text: 'CHẠY', name: 'Chạy', color: 'var(--run)' },
  { text: 'DỪNG', name: 'Dừng', color: 'var(--idle)' }, { text: 'LỖI', name: 'Lỗi', color: 'var(--alarm)' }];
var ROLES = { Viewer: 'Chỉ xem', Office: 'Văn phòng', Supervisor: 'Tổ trưởng', Engineer: 'Kỹ thuật', Admin: 'Quản trị' };
var KINDS = { Process: 'Quá trình', Setpoint: 'Cài đặt', Monitor: 'Theo dõi' };

// ---- Icon: Tabler Icons (https://tabler.io/icons, MIT) nhúng sẵn – chạy được khi không có internet (26/11/2026)
// <TABLER-ICONS> (tự sinh bằng Scripts\TaoIconTabler.py – không sửa tay)
var TI = {"layout-dashboard":"<path d=\"M5 4h4a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1\"/><path d=\"M5 16h4a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-2a1 1 0 0 1 1 -1\"/><path d=\"M15 12h4a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1\"/><path d=\"M15 4h4a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1v-2a1 1 0 0 1 1 -1\"/>",
  "search":"<path d=\"M10 10m-7 0a7 7 0 1 0 14 0a7 7 0 1 0 -14 0\"/><path d=\"M21 21l-6 -6\"/>",
  "arrows-diff":"<path d=\"M11 16h10\"/><path d=\"M11 16l4 4\"/><path d=\"M11 16l4 -4\"/><path d=\"M13 8h-10\"/><path d=\"M13 8l-4 4\"/><path d=\"M13 8l-4 -4\"/>",
  "adjustments-horizontal":"<path d=\"M14 6m-2 0a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/><path d=\"M4 6l8 0\"/><path d=\"M16 6l4 0\"/><path d=\"M8 12m-2 0a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/><path d=\"M4 12l2 0\"/><path d=\"M10 12l10 0\"/><path d=\"M17 18m-2 0a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/><path d=\"M4 18l11 0\"/><path d=\"M19 18l1 0\"/>",
  "alert-triangle":"<path d=\"M12 9v4\"/><path d=\"M10.363 3.591l-8.106 13.534a1.914 1.914 0 0 0 1.636 2.871h16.214a1.914 1.914 0 0 0 1.636 -2.87l-8.106 -13.536a1.914 1.914 0 0 0 -3.274 0z\"/><path d=\"M12 16h.01\"/>",
  "chart-pie":"<path d=\"M10 3.2a9 9 0 1 0 10.8 10.8a1 1 0 0 0 -1 -1h-6.8a2 2 0 0 1 -2 -2v-7a.9 .9 0 0 0 -1 -.8\"/><path d=\"M15 3.5a9 9 0 0 1 5.5 5.5h-4.5a1 1 0 0 1 -1 -1v-4.5\"/>",
  "clock-hour-4":"<path d=\"M12 12m-9 0a9 9 0 1 0 18 0a9 9 0 1 0 -18 0\"/><path d=\"M12 12l3 2\"/><path d=\"M12 7v5\"/>",
  "chart-line":"<path d=\"M4 19l16 0\"/><path d=\"M4 15l4 -6l4 2l4 -5l4 4\"/>",
  "player-pause":"<path d=\"M6 5m0 1a1 1 0 0 1 1 -1h2a1 1 0 0 1 1 1v12a1 1 0 0 1 -1 1h-2a1 1 0 0 1 -1 -1z\"/><path d=\"M14 5m0 1a1 1 0 0 1 1 -1h2a1 1 0 0 1 1 1v12a1 1 0 0 1 -1 1h-2a1 1 0 0 1 -1 -1z\"/>",
  "replace":"<path d=\"M3 3m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M15 15m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M21 11v-3a2 2 0 0 0 -2 -2h-6l3 3m0 -6l-3 3\"/><path d=\"M3 13v3a2 2 0 0 0 2 2h6l-3 -3m0 6l3 -3\"/>",
  "numbers":"<path d=\"M8 10v-7l-2 2\"/><path d=\"M6 16a2 2 0 1 1 4 0c0 .591 -.601 1.46 -1 2l-3 3h4\"/><path d=\"M15 14a2 2 0 1 0 2 -2a2 2 0 1 0 -2 -2\"/><path d=\"M6.5 10h3\"/>",
  "clipboard-check":"<path d=\"M9 5h-2a2 2 0 0 0 -2 2v12a2 2 0 0 0 2 2h10a2 2 0 0 0 2 -2v-12a2 2 0 0 0 -2 -2h-2\"/><path d=\"M9 3m0 2a2 2 0 0 1 2 -2h2a2 2 0 0 1 2 2v0a2 2 0 0 1 -2 2h-2a2 2 0 0 1 -2 -2z\"/><path d=\"M9 14l2 2l4 -4\"/>",
  "file-export":"<path d=\"M14 3v4a1 1 0 0 0 1 1h4\"/><path d=\"M11.5 21h-4.5a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2h7l5 5v5m-5 6h7m-3 -3l3 3l-3 3\"/>",
  "circle-x":"<path d=\"M12 12m-9 0a9 9 0 1 0 18 0a9 9 0 1 0 -18 0\"/><path d=\"M10 10l4 4m0 -4l-4 4\"/>",
  "list-details":"<path d=\"M13 5h8\"/><path d=\"M13 9h5\"/><path d=\"M13 15h8\"/><path d=\"M13 19h5\"/><path d=\"M3 4m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M3 14m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/>",
  "access-point":"<path d=\"M12 12l0 .01\"/><path d=\"M14.828 9.172a4 4 0 0 1 0 5.656\"/><path d=\"M17.657 6.343a8 8 0 0 1 0 11.314\"/><path d=\"M9.168 14.828a4 4 0 0 1 0 -5.656\"/><path d=\"M6.337 17.657a8 8 0 0 1 0 -11.314\"/>",
  "users":"<path d=\"M9 7m-4 0a4 4 0 1 0 8 0a4 4 0 1 0 -8 0\"/><path d=\"M3 21v-2a4 4 0 0 1 4 -4h4a4 4 0 0 1 4 4v2\"/><path d=\"M16 3.13a4 4 0 0 1 0 7.75\"/><path d=\"M21 21v-2a4 4 0 0 0 -3 -3.85\"/>",
  "lock":"<path d=\"M5 13a2 2 0 0 1 2 -2h10a2 2 0 0 1 2 2v6a2 2 0 0 1 -2 2h-10a2 2 0 0 1 -2 -2v-6z\"/><path d=\"M11 16a1 1 0 1 0 2 0a1 1 0 0 0 -2 0\"/><path d=\"M8 11v-4a4 4 0 1 1 8 0v4\"/>",
  "history":"<path d=\"M12 8l0 4l2 2\"/><path d=\"M3.05 11a9 9 0 1 1 .5 4m-.5 5v-5h5\"/>",
  "speakerphone":"<path d=\"M18 8a3 3 0 0 1 0 6\"/><path d=\"M10 8v11a1 1 0 0 1 -1 1h-1a1 1 0 0 1 -1 -1v-5\"/><path d=\"M12 8h0l4.524 -3.77a.9 .9 0 0 1 1.476 .692v12.156a.9 .9 0 0 1 -1.476 .692l-4.524 -3.77h-8a1 1 0 0 1 -1 -1v-4a1 1 0 0 1 1 -1h8\"/>",
  "puzzle":"<path d=\"M4 7h3a1 1 0 0 0 1 -1v-1a2 2 0 0 1 4 0v1a1 1 0 0 0 1 1h3a1 1 0 0 1 1 1v3a1 1 0 0 0 1 1h1a2 2 0 0 1 0 4h-1a1 1 0 0 0 -1 1v3a1 1 0 0 1 -1 1h-3a1 1 0 0 1 -1 -1v-1a2 2 0 0 0 -4 0v1a1 1 0 0 1 -1 1h-3a1 1 0 0 1 -1 -1v-3a1 1 0 0 1 1 -1h1a2 2 0 0 0 0 -4h-1a1 1 0 0 1 -1 -1v-3a1 1 0 0 1 1 -1\"/>",
  "device-mobile-down":"<path d=\"M12.5 21h-4.5a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2h8a2 2 0 0 1 2 2v7\"/><path d=\"M11 4h2\"/><path d=\"M12 17v.01\"/><path d=\"M19 16v6\"/><path d=\"M22 19l-3 3l-3 -3\"/>",
  "book":"<path d=\"M3 19a9 9 0 0 1 9 0a9 9 0 0 1 9 0\"/><path d=\"M3 6a9 9 0 0 1 9 0a9 9 0 0 1 9 0\"/><path d=\"M3 6l0 13\"/><path d=\"M12 6l0 13\"/><path d=\"M21 6l0 13\"/>",
  "gauge":"<path d=\"M12 12m-9 0a9 9 0 1 0 18 0a9 9 0 1 0 -18 0\"/><path d=\"M12 12m-1 0a1 1 0 1 0 2 0a1 1 0 1 0 -2 0\"/><path d=\"M13.41 10.59l2.59 -2.59\"/><path d=\"M7 12a5 5 0 0 1 5 -5\"/>",
  "pencil":"<path d=\"M4 20h4l10.5 -10.5a2.828 2.828 0 1 0 -4 -4l-10.5 10.5v4\"/><path d=\"M13.5 6.5l4 4\"/>",
  "chart-bar":"<path d=\"M3 13a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M15 9a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v10a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M9 5a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v14a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M4 20h14\"/>",
  "settings":"<path d=\"M10.325 4.317c.426 -1.756 2.924 -1.756 3.35 0a1.724 1.724 0 0 0 2.573 1.066c1.543 -.94 3.31 .826 2.37 2.37a1.724 1.724 0 0 0 1.065 2.572c1.756 .426 1.756 2.924 0 3.35a1.724 1.724 0 0 0 -1.066 2.573c.94 1.543 -.826 3.31 -2.37 2.37a1.724 1.724 0 0 0 -2.572 1.065c-.426 1.756 -2.924 1.756 -3.35 0a1.724 1.724 0 0 0 -2.573 -1.066c-1.543 .94 -3.31 -.826 -2.37 -2.37a1.724 1.724 0 0 0 -1.065 -2.572c-1.756 -.426 -1.756 -2.924 0 -3.35a1.724 1.724 0 0 0 1.066 -2.573c-.94 -1.543 .826 -3.31 2.37 -2.37c1 .608 2.296 .07 2.572 -1.065z\"/><path d=\"M9 12a3 3 0 1 0 6 0a3 3 0 0 0 -6 0\"/>",
  "help-circle":"<path d=\"M3 12a9 9 0 1 0 18 0a9 9 0 0 0 -18 0\"/><path d=\"M12 16v.01\"/><path d=\"M12 13a2 2 0 0 0 .914 -3.782a1.98 1.98 0 0 0 -2.414 .483\"/>",
  "menu-2":"<path d=\"M4 6l16 0\"/><path d=\"M4 12l16 0\"/><path d=\"M4 18l16 0\"/>",
  "bell":"<path d=\"M10 5a2 2 0 1 1 4 0a7 7 0 0 1 4 6v3a4 4 0 0 0 2 3h-16a4 4 0 0 0 2 -3v-3a7 7 0 0 1 4 -6\"/><path d=\"M9 17v1a3 3 0 0 0 6 0v-1\"/>",
  "key":"<path d=\"M16.555 3.843l3.602 3.602a2.877 2.877 0 0 1 0 4.069l-2.643 2.643a2.877 2.877 0 0 1 -4.069 0l-.301 -.301l-6.558 6.558a2 2 0 0 1 -1.239 .578l-.175 .008h-1.172a1 1 0 0 1 -.993 -.883l-.007 -.117v-1.172a2 2 0 0 1 .467 -1.284l.119 -.13l.414 -.414h2v-2h2v-2l2.144 -2.144l-.301 -.301a2.877 2.877 0 0 1 0 -4.069l2.643 -2.643a2.877 2.877 0 0 1 4.069 0z\"/><path d=\"M15 9h.01\"/>",
  "logout":"<path d=\"M14 8v-2a2 2 0 0 0 -2 -2h-7a2 2 0 0 0 -2 2v12a2 2 0 0 0 2 2h7a2 2 0 0 0 2 -2v-2\"/><path d=\"M9 12h12l-3 -3\"/><path d=\"M18 15l3 -3\"/>",
  "camera":"<path d=\"M5 7h1a2 2 0 0 0 2 -2a1 1 0 0 1 1 -1h6a1 1 0 0 1 1 1a2 2 0 0 0 2 2h1a2 2 0 0 1 2 2v9a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-9a2 2 0 0 1 2 -2\"/><path d=\"M9 13a3 3 0 1 0 6 0a3 3 0 0 0 -6 0\"/>",
  "bulb":"<path d=\"M3 12h1m8 -9v1m8 8h1m-15.4 -6.4l.7 .7m12.1 -.7l-.7 .7\"/><path d=\"M9 16a5 5 0 1 1 6 0a3.5 3.5 0 0 0 -1 3a2 2 0 0 1 -4 0a3.5 3.5 0 0 0 -1 -3\"/><path d=\"M9.7 17l4.6 0\"/>",
  "x":"<path d=\"M18 6l-12 12\"/><path d=\"M6 6l12 12\"/>",
  "arrow-up":"<path d=\"M12 5l0 14\"/><path d=\"M18 11l-6 -6\"/><path d=\"M6 11l6 -6\"/>",
  "arrow-down":"<path d=\"M12 5l0 14\"/><path d=\"M18 13l-6 6\"/><path d=\"M6 13l6 6\"/>",
  "arrow-left":"<path d=\"M5 12l14 0\"/><path d=\"M5 12l6 6\"/><path d=\"M5 12l6 -6\"/>",
  "check":"<path d=\"M5 12l5 5l10 -10\"/>",
  "hourglass":"<path d=\"M6.5 7h11\"/><path d=\"M6.5 17h11\"/><path d=\"M6 20v-2a6 6 0 1 1 12 0v2a1 1 0 0 1 -1 1h-10a1 1 0 0 1 -1 -1z\"/><path d=\"M6 4v2a6 6 0 1 0 12 0v-2a1 1 0 0 0 -1 -1h-10a1 1 0 0 0 -1 1z\"/>",
  "tool":"<path d=\"M7 10h3v-3l-3.5 -3.5a6 6 0 0 1 8 8l6 6a2 2 0 0 1 -3 3l-6 -6a6 6 0 0 1 -8 -8l3.5 3.5\"/>",
  "star":"<path d=\"M12 17.75l-6.172 3.245l1.179 -6.873l-5 -4.867l6.9 -1l3.086 -6.253l3.086 6.253l6.9 1l-5 4.867l1.179 6.873z\"/>",
  "qrcode":"<path d=\"M4 4m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M7 17l0 .01\"/><path d=\"M14 4m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M7 7l0 .01\"/><path d=\"M4 14m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z\"/><path d=\"M17 7l0 .01\"/><path d=\"M14 14l3 0\"/><path d=\"M20 14l0 .01\"/><path d=\"M14 14l0 3\"/><path d=\"M14 20l3 0\"/><path d=\"M17 17l3 0\"/><path d=\"M20 17l0 3\"/>",
  "file-spreadsheet":"<path d=\"M14 3v4a1 1 0 0 0 1 1h4\"/><path d=\"M17 21h-10a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2h7l5 5v11a2 2 0 0 1 -2 2z\"/><path d=\"M8 11h8v7h-8z\"/><path d=\"M8 15h8\"/><path d=\"M11 11v7\"/>",
  "printer":"<path d=\"M17 17h2a2 2 0 0 0 2 -2v-4a2 2 0 0 0 -2 -2h-14a2 2 0 0 0 -2 2v4a2 2 0 0 0 2 2h2\"/><path d=\"M17 9v-4a2 2 0 0 0 -2 -2h-6a2 2 0 0 0 -2 2v4\"/><path d=\"M7 13m0 2a2 2 0 0 1 2 -2h6a2 2 0 0 1 2 2v4a2 2 0 0 1 -2 2h-6a2 2 0 0 1 -2 -2z\"/>",
  "shield-check":"<path d=\"M11.46 20.846a12 12 0 0 1 -7.96 -14.846a12 12 0 0 0 8.5 -3a12 12 0 0 0 8.5 3a12 12 0 0 1 -.09 7.06\"/><path d=\"M15 19l2 2l4 -4\"/>",
  "user-off":"<path d=\"M8.18 8.189a4.01 4.01 0 0 0 2.616 2.627m3.507 -.545a4 4 0 1 0 -5.59 -5.552\"/><path d=\"M6 21v-2a4 4 0 0 1 4 -4h4c.412 0 .81 .062 1.183 .178m2.633 2.618c.12 .38 .184 .785 .184 1.204v2\"/><path d=\"M3 3l18 18\"/>",
  "calendar-off":"<path d=\"M9 5h9a2 2 0 0 1 2 2v9m-.184 3.839a2 2 0 0 1 -1.816 1.161h-12a2 2 0 0 1 -2 -2v-12a2 2 0 0 1 1.158 -1.815\"/><path d=\"M16 3v4\"/><path d=\"M8 3v1\"/><path d=\"M4 11h7m4 0h5\"/><path d=\"M3 3l18 18\"/>",
  "dots":"<path d=\"M5 12m-1 0a1 1 0 1 0 2 0a1 1 0 1 0 -2 0\"/><path d=\"M12 12m-1 0a1 1 0 1 0 2 0a1 1 0 1 0 -2 0\"/><path d=\"M19 12m-1 0a1 1 0 1 0 2 0a1 1 0 1 0 -2 0\"/>",
  "calendar-event":"<path d=\"M4 5m0 2a2 2 0 0 1 2 -2h12a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2h-12a2 2 0 0 1 -2 -2z\"/><path d=\"M16 3l0 4\"/><path d=\"M8 3l0 4\"/><path d=\"M4 11l16 0\"/><path d=\"M8 15h2v2h-2z\"/>",
  "tools":"<path d=\"M3 21h4l13 -13a1.5 1.5 0 0 0 -4 -4l-13 13v4\"/><path d=\"M14.5 5.5l4 4\"/><path d=\"M12 8l-5 -5l-4 4l5 5\"/><path d=\"M7 8l-1.5 1.5\"/><path d=\"M16 12l5 5l-4 4l-5 -5\"/><path d=\"M16 17l-1.5 1.5\"/>",
  "alert-octagon":"<path d=\"M12.802 2.165l5.575 2.389c.48 .206 .863 .589 1.07 1.07l2.388 5.574c.22 .512 .22 1.092 0 1.604l-2.389 5.575c-.206 .48 -.589 .863 -1.07 1.07l-5.574 2.388c-.512 .22 -1.092 .22 -1.604 0l-5.575 -2.389a2.036 2.036 0 0 1 -1.07 -1.07l-2.388 -5.574a2.036 2.036 0 0 1 0 -1.604l2.389 -5.575c.206 -.48 .589 -.863 1.07 -1.07l5.574 -2.388a2.036 2.036 0 0 1 1.604 0z\"/><path d=\"M12 8v4\"/><path d=\"M12 16h.01\"/>",
  "package":"<path d=\"M12 3l8 4.5l0 9l-8 4.5l-8 -4.5l0 -9l8 -4.5\"/><path d=\"M12 12l8 -4.5\"/><path d=\"M12 12l0 9\"/><path d=\"M12 12l-8 -4.5\"/><path d=\"M16 5.25l-8 4.5\"/>",
  "circle-dot":"<path d=\"M12 12m-1 0a1 1 0 1 0 2 0a1 1 0 1 0 -2 0\"/><path d=\"M12 12m-9 0a9 9 0 1 0 18 0a9 9 0 1 0 -18 0\"/>",
  "device-floppy":"<path d=\"M6 4h10l4 4v10a2 2 0 0 1 -2 2h-12a2 2 0 0 1 -2 -2v-12a2 2 0 0 1 2 -2\"/><path d=\"M12 14m-2 0a2 2 0 1 0 4 0a2 2 0 1 0 -4 0\"/><path d=\"M14 4l0 4l-6 0l0 -4\"/>",
  "refresh":"<path d=\"M20 11a8.1 8.1 0 0 0 -15.5 -2m-.5 -4v4h4\"/><path d=\"M4 13a8.1 8.1 0 0 0 15.5 2m.5 4v-4h-4\"/>",
  "plus":"<path d=\"M12 5l0 14\"/><path d=\"M5 12l14 0\"/>",
  "trash":"<path d=\"M4 7l16 0\"/><path d=\"M10 11l0 6\"/><path d=\"M14 11l0 6\"/><path d=\"M5 7l1 12a2 2 0 0 0 2 2h8a2 2 0 0 0 2 -2l1 -12\"/><path d=\"M9 7v-3a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v3\"/>",
  "edit":"<path d=\"M7 7h-1a2 2 0 0 0 -2 2v9a2 2 0 0 0 2 2h9a2 2 0 0 0 2 -2v-1\"/><path d=\"M20.385 6.585a2.1 2.1 0 0 0 -2.97 -2.97l-8.415 8.385v3h3l8.385 -8.415z\"/><path d=\"M16 5l3 3\"/>",
  "crop":"<path d=\"M8 5v10a1 1 0 0 0 1 1h10\"/><path d=\"M5 8h10a1 1 0 0 1 1 1v10\"/>",
  "note":"<path d=\"M13 20l7 -7\"/><path d=\"M13 20v-6a1 1 0 0 1 1 -1h6v-7a2 2 0 0 0 -2 -2h-12a2 2 0 0 0 -2 2v12a2 2 0 0 0 2 2h7\"/>",
  "hand-click":"<path d=\"M8 13v-8.5a1.5 1.5 0 0 1 3 0v7.5\"/><path d=\"M11 11.5v-2a1.5 1.5 0 0 1 3 0v2.5\"/><path d=\"M14 10.5a1.5 1.5 0 0 1 3 0v1.5\"/><path d=\"M17 11.5a1.5 1.5 0 0 1 3 0v4.5a6 6 0 0 1 -6 6h-2h.208a6 6 0 0 1 -5.012 -2.7l-.196 -.3c-.312 -.479 -1.407 -2.388 -3.286 -5.728a1.5 1.5 0 0 1 .536 -2.022a1.867 1.867 0 0 1 2.28 .28l1.47 1.47\"/><path d=\"M5 3l-1 -1\"/><path d=\"M4 7h-1\"/><path d=\"M14 3l1 -1\"/><path d=\"M15 6h1\"/>",
  "icons":"<path d=\"M6.5 6.5m-3.5 0a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0 -7 0\"/><path d=\"M2.5 21h8l-4 -7z\"/><path d=\"M14 3l7 7\"/><path d=\"M14 10l7 -7\"/><path d=\"M14 14h7v7h-7z\"/>",
  "plug-off":"<path d=\"M16.123 16.092l-.177 .177a5.81 5.81 0 1 1 -8.215 -8.215l.159 -.159\"/><path d=\"M4 20l3.5 -3.5\"/><path d=\"M15 4l-3.5 3.5\"/><path d=\"M20 9l-3.5 3.5\"/><path d=\"M3 3l18 18\"/>",
  "alert-circle":"<path d=\"M3 12a9 9 0 1 0 18 0a9 9 0 0 0 -18 0\"/><path d=\"M12 8v4\"/><path d=\"M12 16h.01\"/>",
  "alarm":"<path d=\"M12 13m-7 0a7 7 0 1 0 14 0a7 7 0 1 0 -14 0\"/><path d=\"M12 10l0 3l2 0\"/><path d=\"M7 4l-2.75 2\"/><path d=\"M17 4l2.75 2\"/>",
  "copy":"<path d=\"M7 7m0 2.667a2.667 2.667 0 0 1 2.667 -2.667h8.666a2.667 2.667 0 0 1 2.667 2.667v8.666a2.667 2.667 0 0 1 -2.667 2.667h-8.666a2.667 2.667 0 0 1 -2.667 -2.667z\"/><path d=\"M4.012 16.737a2.005 2.005 0 0 1 -1.012 -1.737v-10c0 -1.1 .9 -2 2 -2h10c.75 0 1.158 .385 1.5 1\"/>",
  "chevron-down":"<path d=\"M6 9l6 6l6 -6\"/>",
  "chevron-right":"<path d=\"M9 6l6 6l-6 6\"/>",
  "list-check":"<path d=\"M3.5 5.5l1.5 1.5l2.5 -2.5\"/><path d=\"M3.5 11.5l1.5 1.5l2.5 -2.5\"/><path d=\"M3.5 17.5l1.5 1.5l2.5 -2.5\"/><path d=\"M11 6l9 0\"/><path d=\"M11 12l9 0\"/><path d=\"M11 18l9 0\"/>",
  "database-export":"<path d=\"M4 6c0 1.657 3.582 3 8 3s8 -1.343 8 -3s-3.582 -3 -8 -3s-8 1.343 -8 3\"/><path d=\"M4 6v6c0 1.657 3.582 3 8 3c1.118 0 2.183 -.086 3.15 -.241\"/><path d=\"M20 12v-6\"/><path d=\"M4 12v6c0 1.657 3.582 3 8 3c.157 0 .312 -.002 .466 -.005\"/><path d=\"M16 19h6\"/><path d=\"M19 16l3 3l-3 3\"/>",
  "layout-list":"<path d=\"M4 4m0 2a2 2 0 0 1 2 -2h12a2 2 0 0 1 2 2v2a2 2 0 0 1 -2 2h-12a2 2 0 0 1 -2 -2z\"/><path d=\"M4 14m0 2a2 2 0 0 1 2 -2h12a2 2 0 0 1 2 2v2a2 2 0 0 1 -2 2h-12a2 2 0 0 1 -2 -2z\"/>",
  "adjustments":"<path d=\"M4 10a2 2 0 1 0 4 0a2 2 0 0 0 -4 0\"/><path d=\"M6 4v4\"/><path d=\"M6 12v8\"/><path d=\"M10 16a2 2 0 1 0 4 0a2 2 0 0 0 -4 0\"/><path d=\"M12 4v10\"/><path d=\"M12 18v2\"/><path d=\"M16 7a2 2 0 1 0 4 0a2 2 0 0 0 -4 0\"/><path d=\"M18 4v1\"/><path d=\"M18 9v11\"/>",
  "bug":"<path d=\"M9 9v-1a3 3 0 0 1 6 0v1\"/><path d=\"M8 9h8a6 6 0 0 1 1 3v3a5 5 0 0 1 -10 0v-3a6 6 0 0 1 1 -3\"/><path d=\"M3 13l4 0\"/><path d=\"M17 13l4 0\"/><path d=\"M12 20l0 -6\"/><path d=\"M4 19l3.35 -2\"/><path d=\"M20 19l-3.35 -2\"/><path d=\"M4 7l3.75 2.4\"/><path d=\"M20 7l-3.75 2.4\"/>",
  "folder":"<path d=\"M5 4h4l3 3h7a2 2 0 0 1 2 2v8a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-11a2 2 0 0 1 2 -2\"/>",
  "microphone":"<path d=\"M9 2m0 3a3 3 0 0 1 3 -3h0a3 3 0 0 1 3 3v5a3 3 0 0 1 -3 3h0a3 3 0 0 1 -3 -3z\"/><path d=\"M5 10a7 7 0 0 0 14 0\"/><path d=\"M8 21l8 0\"/><path d=\"M12 17l0 4\"/>",
  "photo":"<path d=\"M15 8h.01\"/><path d=\"M3 6a3 3 0 0 1 3 -3h12a3 3 0 0 1 3 3v12a3 3 0 0 1 -3 3h-12a3 3 0 0 1 -3 -3v-12z\"/><path d=\"M3 16l5 -5c.928 -.893 2.072 -.893 3 0l5 5\"/><path d=\"M14 14l1 -1c.928 -.893 2.072 -.893 3 0l3 3\"/>"};
// </TABLER-ICONS>
/** Icon Tabler theo tên (vd. 'camera') → <svg class="ti">. Tên chưa có trong TI (icon chọn ở Danh mục) → khung trống,
    tải tabler-icons.json (~1100 icon) một lần rồi tự vẽ. Tên rỗng → null. */
function tiIcon(name, cls) {
  if (!name) return null;
  var w = document.createElement('span');
  w.innerHTML = '<svg class="ti ' + (cls || '') + '" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + (TI[name] || '') + '</svg>';
  var svg = w.firstChild;
  if (!TI[name]) { svg.setAttribute('data-ti', name); tiAll().then(tiFill); }
  return svg;
}
var TI_ALL = null;
/** Bộ icon để chọn (tabler-icons.json: {icons, tags}) – tải 1 lần. */
function tiAll() {
  if (!TI_ALL) TI_ALL = fetch('tabler-icons.json').then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
    .then(function (d) { Object.keys(d.icons).forEach(function (k) { if (!TI[k]) TI[k] = d.icons[k]; }); return d; }, function (e) { TI_ALL = null; throw e; });
  return TI_ALL;
}
function tiFill() {
  document.querySelectorAll('svg[data-ti]').forEach(function (e) {
    var n = e.getAttribute('data-ti'); e.removeAttribute('data-ti');
    e.innerHTML = TI[n] || TI['circle-dot'];
  });
}
/** Từ tiếng Việt → từ khóa tiếng Anh để tìm icon. */
var TI_VI = { 'máy': 'machine engine settings', 'khuôn': 'tool box mold', 'người': 'user', 'nhân': 'user', 'lỗi': 'alert error bug x', 'hỏng': 'alert tool',
  'sửa': 'tool hammer', 'điện': 'bolt plug electric', 'nước': 'droplet water', 'nhiệt': 'temperature flame', 'nóng': 'flame temperature',
  'lạnh': 'snowflake temperature', 'liệu': 'package box', 'vật tư': 'package box', 'kế hoạch': 'calendar', 'lịch': 'calendar', 'giờ': 'clock',
  'thời gian': 'clock hourglass', 'chờ': 'hourglass clock', 'an toàn': 'shield', 'chất lượng': 'rosette shield check', 'kiểm': 'check search',
  'xe': 'truck car', 'kho': 'building warehouse', 'sạch': 'spray clean', 'bụi': 'wind', 'dầu': 'oil droplet', 'khí': 'wind', 'áp': 'gauge',
  'đo': 'ruler gauge', 'cân': 'scale', 'ảnh': 'photo camera', 'ghi chú': 'note', 'họp': 'users', 'ăn': 'tools-kitchen', 'nghỉ': 'coffee',
  'bảo trì': 'tool settings', 'vệ sinh': 'spray', 'màu': 'palette', 'hàng': 'package box', 'đóng gói': 'package box', 'cắt': 'scissors',
  'sấy': 'flame wind', 'trầy': 'scratch', 'bavia': 'scissors', 'vênh': 'wave', 'bọt': 'bubble', 'cháy': 'flame', 'mất': 'plug-off wifi-off' };
/** Bảng chọn icon (Danh mục). Promise<tên icon | ''> ('' = bỏ icon); Hủy → reject(null). */
function iconPick(cur) {
  return new Promise(function (ok, no) {
    var q = h('input', { type: 'search', placeholder: 'Tìm: máy, khuôn, tool, alert…', style: 'width:100%' }), list = h('div', { class: 'tipick' }),
      info = h('div', { class: 'hint', text: 'Đang tải bộ icon…' });
    function close() { ov.remove(); document.removeEventListener('keydown', key); }
    function key(e) { if (e.key === 'Escape') { close(); no(null); } }
    var ov = h('div', { class: 'overlay' }, h('div', { class: 'dialog wide tipickd' }, [h('h3', { text: 'Chọn icon' }),
      h('div', { class: 'body' }, [q, info, list]),
      h('div', { class: 'foot' }, [btn('Không dùng icon', function () { close(); ok(''); }), btn('Hủy', function () { close(); no(null); })])]));
    document.addEventListener('keydown', key); document.body.appendChild(ov); q.focus();
    tiAll().then(function (d) {
      var names = Object.keys(d.icons);
      function show() {
        var words = q.value.trim().toLowerCase(), extra = '';
        Object.keys(TI_VI).forEach(function (k) { if (words.indexOf(k) >= 0) extra += ' ' + TI_VI[k]; });
        var terms = (words + extra).split(/\s+/).filter(Boolean), out = [];
        names.forEach(function (n) {
          if (!terms.length) { out.push(n); return; }
          var hay = n + ' ' + (d.tags[n] || '');
          if (terms.some(function (t) { return hay.indexOf(t) >= 0; })) out.push(n);
        });
        if (cur && out.indexOf(cur) > 0) { out.splice(out.indexOf(cur), 1); out.unshift(cur); }
        clear(list);
        out.slice(0, 400).forEach(function (n) {
          list.appendChild(h('button', { type: 'button', class: n === cur ? 'on' : '', title: n, onclick: function () { close(); ok(n); } }, [tiIcon(n), h('small', { text: n })]));
        });
        info.textContent = out.length ? (out.length > 400 ? 'Hiện 400 / ' + out.length + ' icon – gõ thêm để lọc.' : out.length + ' icon') : 'Không thấy icon – thử từ tiếng Anh (vd. tool, alert, box).';
      }
      q.addEventListener('input', show); show();
    }, function (e) { info.textContent = 'Không tải được bộ icon: ' + e.message; });
  });
}
/** Ô chọn icon trong biểu mẫu: nút hiện icon + tên; .value = tên icon. */
function iconInput(value) {
  var b = h('button', { type: 'button', class: 'btn iconin' });
  function draw() { setBtn(b, b.value || 'Chọn icon', b.value || 'icons'); }
  b.value = value || ''; draw();
  b.addEventListener('click', function () { iconPick(b.value).then(function (n) { b.value = n; draw(); b.dispatchEvent(new Event('change')); }, function () { }); });
  return b;
}
/** Ký tự / emoji cũ đứng đầu chữ của nút → icon Tabler tương ứng. */
var GLYPH_TI = { '📷': 'camera', '💡': 'bulb', '⚙': 'settings', '✎': 'pencil', '☰': 'history', '⇄': 'replace', '▤': 'numbers', '⏸': 'player-pause',
  '✕': 'x', '✗': 'x', '🔔': 'bell', '↑': 'arrow-up', '↓': 'arrow-down', '←': 'arrow-left', '✓': 'check', '✔': 'check', '⏳': 'hourglass', '📖': 'book',
  '🛠': 'tool', '⚠': 'alert-triangle', '🔒': 'lock', '★': 'star', '🔑': 'key', '▦': 'qrcode', '🖨': 'printer', '💾': 'device-floppy' };
/** Đặt chữ cho nút: chữ bắt đầu bằng ký tự trong GLYPH_TI (hoặc icon = tên Tabler) → icon + chữ. */
function setBtn(b, text, icon) {
  text = text === null || text === undefined ? '' : String(text);
  var m = !icon && /^(\S{1,2}?)️?(?:\s+|$)/.exec(text);
  if (m && GLYPH_TI[m[1]]) { icon = GLYPH_TI[m[1]]; text = text.slice(m[0].length); }
  var ic = icon ? tiIcon(icon) : null;
  clear(b);
  if (ic) { b.classList.add('hasti'); b.appendChild(ic); if (text) b.appendChild(h('span', { text: text })); else if (!b.title) b.setAttribute('aria-label', icon); }
  else { b.classList.remove('hasti'); b.textContent = text; }
  return b;
}
// ---- các thành phần dựng sẵn
function btn(text, onclick, cls, icon) { return setBtn(h('button', { class: 'btn ' + (cls || ''), type: 'button', onclick: onclick }), text, icon); }
function sel(items, value, withAll) {
  var s = h('select');
  if (withAll) s.appendChild(h('option', { value: '', text: '(Tất cả)' }));
  (items || []).forEach(function (it) { s.appendChild(h('option', { value: it.id, text: it.name })); });
  if (value !== undefined && value !== null) s.value = value;
  return s;
}
function field(label, input) { return [h('label', { text: label }), input]; }
function crewSel() {
  var cs = state.lookups && state.lookups.crews;
  return cs && cs.length ? sel([{ id: '', name: 'Tất cả tổ' }].concat(cs), '') : null;
}
function crewFmt(v, r) { return (r && (r.CrewName || r.CrewCode)) || ''; }
/** Hàng chip chọn nhanh khoảng ngày cho cặp input[type=date] Từ ngày / Đến ngày (02/12/2026). */
function dateChips(from, to, onPick) {
  var defs = [
    ['Hôm nay', function () { var t = dateInput(new Date()); return [t, t]; }],
    ['Hôm qua', function () { var d = new Date(); d.setDate(d.getDate() - 1); var s = dateInput(d); return [s, s]; }],
    ['Hôm kia', function () { var d = new Date(); d.setDate(d.getDate() - 2); var s = dateInput(d); return [s, s]; }],
    ['7 ngày', function () { var n = new Date(), a = new Date(n); a.setDate(a.getDate() - 6); return [dateInput(a), dateInput(n)]; }],
    ['30 ngày', function () { var n = new Date(), a = new Date(n); a.setDate(a.getDate() - 29); return [dateInput(a), dateInput(n)]; }],
    ['Tháng này', function () { var n = new Date(); return [dateInput(new Date(n.getFullYear(), n.getMonth(), 1)), dateInput(n)]; }]
  ];
  if (!to) defs = defs.slice(0, 3);
  var btns = [];
  function sync() {
    var fv = from.value, tv = to ? to.value : '';
    btns.forEach(function (x) {
      var r = x.range();
      x.el.classList.toggle('on', fv === r[0] && (!to || tv === r[1]));
    });
  }
  var bar = h('div', { class: 'datechips' }, defs.map(function (d) {
    var b = h('button', { type: 'button', class: 'dchip', text: d[0], onclick: function () {
      var r = d[1]();
      from.value = r[0];
      if (to) to.value = r[1];
      sync();
      if (onPick) onPick();
      else (to || from).dispatchEvent(new Event('change', { bubbles: true }));
    } });
    btns.push({ el: b, range: d[1] });
    return b;
  }));
  from.addEventListener('change', sync);
  from.addEventListener('input', sync);
  if (to) {
    to.addEventListener('change', sync);
    to.addEventListener('input', sync);
  }
  sync();
  return bar;
}

/** Bảng dữ liệu. cols: [{key, label, num, fmt(v,row), cls(v,row), wrap}]. opts: {select, onRow, rowClass, limit} */
var SORTS = {};      // cột đang sắp xếp của từng loại bảng (nhớ khi tải lại dữ liệu)
/** Bảng dữ liệu. Bấm tiêu đề cột để sắp xếp tăng / giảm / bỏ (c.sortBy(v, r) = giá trị dùng để sắp; mặc định giá trị gốc). */
/** Tên cột trên web không ghi phần trong ngoặc (25/11/2026) – "Chu kỳ chuẩn (s)" → "Chu kỳ chuẩn"; đầy đủ ở chú thích khi rê chuột và ở file Excel / CSV xuất ra. */
function shortLabel(s) { s = String(s === null || s === undefined ? '' : s); var t = s.replace(/\s*\([^()]*\)/g, '').replace(/\s{2,}/g, ' ').trim(); return t || s; }
/** Dựng lại nội dung el bằng fn() mà giữ nguyên vị trí cuộn (26/11/2026): nút vừa bấm bị xóa khi dựng lại làm trình duyệt
    chuyển tiêu điểm và cuộn khung lên đầu – lưu scrollTop của mọi khung cuộn chứa el, bỏ tiêu điểm, dựng lại rồi trả vị trí. */
function keepScroll(el, fn) {
  var list = [];
  for (var p = el; p && p !== document.documentElement; p = p.parentElement) if (p.scrollHeight > p.clientHeight) list.push([p, p.scrollTop]);
  var se = document.scrollingElement; if (se) list.push([se, se.scrollTop]);
  var ae = document.activeElement; if (ae && ae !== document.body && el.contains(ae)) ae.blur();
  fn();
  function back() { list.forEach(function (x) { x[0].scrollTop = x[1]; }); }
  back(); requestAnimationFrame(back); setTimeout(back, 60);
}
/** Dòng tóm tắt cho điện thoại: tiêu đề (đậm) + dòng phụ bên trái, phần phải (vd. huy hiệu OEE). */
function mline(title, sub, right) {
  return h('div', { class: 'mline' }, [h('div', { class: 'mmain' }, [h('b', { text: title, title: title || null }), sub ? h('small', { text: sub }) : null]), right ? h('div', { class: 'mright' }, right) : null]);
}
function oeeBadge(v) { return v === null || v === undefined ? null : h('span', { class: 'badge', style: 'background:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) }); }
function grid(rows, cols, opts) {
  opts = opts || {};
  var limit = opts.limit || 2000, selected = new Set();
  if (opts.select && opts.preselect) rows.forEach(function (r) { if (opts.preselect(r)) selected.add(r); });   // giữ dòng đã chọn khi tải lại
  function changed() { if (opts.onSelect) opts.onSelect(Array.from(selected)); }
  // opts.mobile(r): điện thoại hiện 1 dòng tóm tắt thay cho thẻ đủ cột (chạm dòng để mở / đóng chi tiết) – máy tính không đổi (26/11/2026)
  var table = h('table', { class: 'grid' + (opts.mobile ? ' hasm' + (!opts.onRow && !opts.select ? ' hasm-exp' : '') : '') });
  var head = h('tr'), ths = [];
  var sid = opts.sortId || cols.map(function (c) { return c.key + ':' + c.label; }).join('|'), st = SORTS[sid] || null;
  if (opts.select) {
    head.appendChild(h('th', null, h('input', { type: 'checkbox', onchange: function (e) {
      selected.clear();
      table.querySelectorAll('tbody tr').forEach(function (tr, i) {
        tr.firstChild.firstChild.checked = e.target.checked; tr.classList.toggle('sel', e.target.checked);
        if (e.target.checked) selected.add(rows[i]);
      });
      changed();
    }, title: 'Chọn / bỏ chọn tất cả' })));
  }
  if (opts.mobile) head.appendChild(h('th', { class: 'mrow' }));
  cols.forEach(function (c, ci) {
    var canSort = !!c.label && c.sort !== false && !opts.noSort, lab = shortLabel(c.label), tip = c.hint || (lab !== c.label ? c.label : '');
    var th = h('th', { class: (c.num ? 'num' : '') + (canSort ? ' sort' : ''), text: lab, title: (tip ? tip + (canSort ? ' · ' : '') : '') + (canSort ? 'Bấm để sắp xếp' : '') || null });
    if (canSort) th.addEventListener('click', function () {
      var k = c.key + ':' + c.label;
      st = st && st.k === k ? (st.d === 1 ? { k: k, d: -1 } : null) : { k: k, d: 1 };
      if (st) SORTS[sid] = st; else delete SORTS[sid];
      applySort(); fillBody();
    });
    ths.push(th); head.appendChild(th);
  });
  table.appendChild(h('thead', null, head));
  var body = h('tbody');
  function sval(c, r) { var v = r[c.key]; return c.sortBy ? c.sortBy(v, r) : v; }
  function applySort() {
    ths.forEach(function (th, ci) { var c = cols[ci], on = st && st.k === c.key + ':' + c.label; th.classList.toggle('asc', !!on && st.d === 1); th.classList.toggle('desc', !!on && st.d === -1); });
    if (!st) { if (rows._orig) { rows.length = 0; Array.prototype.push.apply(rows, rows._orig); } return; }
    var c = cols.filter(function (x) { return x.key + ':' + x.label === st.k; })[0]; if (!c) return;
    if (!rows._orig) Object.defineProperty(rows, '_orig', { value: rows.slice(), writable: true });
    rows.sort(function (a, b) {
      var x = sval(c, a), y = sval(c, b), nx = x === null || x === undefined || x === '', ny = y === null || y === undefined || y === '';
      if (nx || ny) return nx === ny ? 0 : nx ? 1 : -1;                       // ô trống luôn ở cuối
      var r = typeof x === 'number' && typeof y === 'number' ? x - y : typeof x === 'boolean' ? (x === y ? 0 : x ? 1 : -1)
        : String(x).localeCompare(String(y), 'vi', { numeric: true, sensitivity: 'base' });
      return st.d * r;
    });
  }
  function appendCells(tr, r, isFoot) {
    if (opts.select) tr.appendChild(h('td', { class: 'selc' }, isFoot ? null : h('input', { type: 'checkbox', checked: selected.has(r), onchange: function (e) {
      if (e.target.checked) selected.add(r); else selected.delete(r);
      tr.classList.toggle('sel', e.target.checked);
      changed();
    } })));
    if (opts.mobile) {
      var m = opts.mobile(r);
      if (isFoot && m && m.classList) m.classList.add('gridfoot');
      tr.appendChild(h('td', { class: 'mrow' }, m));
    }
    cols.forEach(function (c) {
      var v = r[c.key], t = c.fmt ? c.fmt(v, r) : (c.num ? (c.pv ? pnum(c.pn || r.ParamName || r.tag || r.name, v) : num(v)) : (v === null || v === undefined ? '' : v));
      var td = h('td', { class: (c.num ? 'num ' : '') + (c.wrap ? 'wrap ' : '') + (c.cls ? c.cls(v, r) : ''), 'data-label': c.label || null });
      if (t && typeof t === 'object') td.appendChild(t); else td.textContent = t;
      tr.appendChild(td);
    });
  }
  function fillBody() {
    clear(body);
    rows.slice(0, limit).forEach(function (r) {
      var tr = h('tr', { class: (opts.rowClass ? opts.rowClass(r) : '') + (opts.onRow ? ' click' : '') + (selected.has(r) ? ' sel' : '') });
      appendCells(tr, r, false);
      if (opts.mobile && !opts.onRow && !opts.select) tr.addEventListener('click', function (e) { if (!e.target.closest('input,button,a,select')) tr.classList.toggle('open'); });
      if (opts.onRow) tr.addEventListener('click', function (e) { if (!e.target.closest('input,button,a,select')) opts.onRow(r); });
      else if (opts.select) tr.addEventListener('click', function (e) {          // bấm vào dòng (thẻ trên điện thoại) = đánh dấu
        if (e.target.closest('input,button,a,select')) return;
        var cb = tr.firstChild.firstChild; cb.checked = !cb.checked; cb.dispatchEvent(new Event('change'));
      });
      body.appendChild(tr);
    });
  }
  applySort(); fillBody();
  table.appendChild(body);
  if (opts.foot) {
    var ftr = h('tr', { class: 'gridfoot' });
    appendCells(ftr, opts.foot, true);
    if (opts.mobile) ftr.addEventListener('click', function (e) { if (!e.target.closest('input,button,a,select')) ftr.classList.toggle('open'); });
    table.appendChild(h('tfoot', null, ftr));
  }
  var wrap = h('div', { class: 'tablewrap' }, rows.length ? table : h('div', { class: 'empty', text: opts.empty || 'Không có dữ liệu.' }));
  wrap.selected = function () { return Array.from(selected); };
  wrap.clearSel = function () { selected.clear(); table.querySelectorAll('input[type=checkbox]').forEach(function (c) { c.checked = false; }); table.querySelectorAll('tr.sel').forEach(function (t) { t.classList.remove('sel'); }); changed(); };
  wrap.note = rows.length > limit ? 'Hiển thị ' + limit + ' / ' + rows.length + ' dòng – xuất CSV để có đủ.' : '';
  return wrap;
}

/** Xuất CSV (UTF-8 có BOM, mở được bằng Excel). */
function exportCsv(name, rows, cols) {
  if (!rows || !rows.length) { toast('Chưa có dữ liệu để xuất.', true); return; }
  var esc = function (v) {
    v = v === null || v === undefined ? '' : String(v);
    if (/^[=+\-@\t\r]/.test(v) && !/^[-+]?\d[\d.,]*$/.test(v)) v = "'" + v;   // chặn công thức Excel (=, +, -, @) – số âm giữ nguyên
    return /[",\n\r]/.test(v) ? '"' + v.replace(/"/g, '""') + '"' : v;
  };
  var lines = [cols.map(function (c) { return esc(c.label); }).join(',')];
  rows.forEach(function (r) {
    lines.push(cols.map(function (c) {
      var v = r[c.key];
      if (c.csv) v = c.csv(v, r);
      else if (typeof v === 'string' && /^\d{4}-\d\d-\d\dT/.test(v)) v = v.replace('T', ' ');
      return esc(v);
    }).join(','));
  });
  var blob = new Blob(['﻿' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' });
  var a = h('a', { href: URL.createObjectURL(blob), download: name + '_' + localInput(new Date()).replace(/[-:T]/g, '') + '.csv' });
  document.body.appendChild(a); a.click(); a.remove();
  setTimeout(function () { URL.revokeObjectURL(a.href); }, 1000);
}

/** Hộp thoại biểu mẫu. fields: [{name, label, type, value, options, note}]; onOk(values) trả Promise. */
function dialog(title, fields, onOk, opts) {
  opts = opts || {};
  var inputs = {}, err = h('div', { class: 'err' });
  var body = h('div', { class: 'body' });
  if (opts.note) body.appendChild(h('div', { class: 'note', text: opts.note }));
  fields.forEach(function (f) {
    var inp;
    if (f.type === 'select') inp = sel(f.options, f.value);
    else if (f.type === 'icon') inp = iconInput(f.value);
    else if (f.type === 'bool') inp = h('input', { type: 'checkbox', checked: !!f.value });
    else if (f.type === 'json') inp = h('textarea', { spellcheck: 'false', value: f.value || '' });
    else if (NUMK[f.type]) inp = numInput(f.type, { value: f.value, disabled: f.readonly, placeholder: f.placeholder });
    else inp = h('input', { type: f.type || 'text', value: f.value === null || f.value === undefined ? '' : f.value,
      disabled: f.readonly, name: f.autocomplete ? f.name : null, id: f.autocomplete ? 'f_' + f.name : null,
      autocomplete: f.autocomplete || (f.type === 'password' ? 'new-password' : 'off'), placeholder: f.placeholder });
    inputs[f.name] = inp;
    if (f.type === 'json') {
      body.appendChild(h('div', { class: 'note' }, [f.label, f.tags ? ' ' : null, f.tags ? btn('Bảng tag', function () { tagEditor(inp); }, '', 'list-details') : null]));
      body.appendChild(h('div', { class: 'row' }, inp));
    }
    else if (f.type === 'bool' && f.check) body.appendChild(h('label', { class: 'row checkrow' }, [inp, h('span', { text: f.label })]));   // ô tích đứng trước chữ, bấm chữ cũng tích
    else body.appendChild(h('div', { class: 'row' }, [h('label', { text: f.label, title: f.hint || null }), inp]));
    if (f.note) body.appendChild(h('div', { class: 'note', text: f.note }));
  });
  var close = function () { ov.remove(); document.removeEventListener('keydown', onEsc); };
  var cancel = function () { close(); if (opts.onCancel) opts.onCancel(); };
  function onEsc(e) {
    if (e.key === 'Escape' && !opts.noCancel && !opts.inline) {
      var all = document.querySelectorAll('.overlay');
      if (!all.length || all[all.length - 1] === ov) { e.preventDefault(); cancel(); }
    }
  }
  var ok = btn(opts.okText || 'Lưu', submit, 'primary');
  function submit() {
    if (ok.disabled) return;                                   // Enter khi đang gửi: không gửi lần 2 (24/11/2026)
    var v = {};
    fields.forEach(function (f) { var i = inputs[f.name]; v[f.name] = f.type === 'bool' ? i.checked : NUMK[f.type] ? numVal(i.value, f.type) : i.value; });
    err.textContent = ''; setBusy(ok, true, opts.busyText || 'Đang lưu…');
    Promise.resolve().then(function () { return onOk(v); }).then(function (keep) { if (!keep) close(); }, function (e) { err.textContent = e.message; })
      .then(function () { setBusy(ok, false); });
  }
  // opts.form: khung là <form> để Chrome / Safari nhận ra ô đăng nhập và đề nghị lưu, tự điền mật khẩu (21/11/2026)
  var head = !opts.noCancel && !opts.inline
    ? h('div', { class: 'dlghead' }, [h('h3', { text: title }), h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', title: 'Đóng (Esc)', onclick: cancel }, '✕')])
    : h('h3', { text: title });
  var dlg = h(opts.form ? 'form' : 'div', { class: 'dialog' + (opts.wide ? ' wide' : ''), role: opts.inline ? null : 'dialog', 'aria-modal': opts.inline ? null : 'true',
    method: opts.form ? 'post' : null, action: opts.form ? '#' : null, onsubmit: opts.form ? function (e) { e.preventDefault(); } : null }, [head, body, err,
    h('div', { class: 'foot' }, [opts.noCancel ? null : btn('Hủy', cancel), ok])]);
  dlg.addEventListener('keydown', function (e) {
    if (e.key === 'Enter' && e.target.tagName !== 'TEXTAREA') { e.preventDefault(); submit(); }
  });
  var ov = h('div', { class: opts.inline ? 'loginwrap' : 'overlay' }, dlg);
  if (!opts.noCancel && !opts.inline) document.addEventListener('keydown', onEsc);
  (opts.parent || document.body).appendChild(ov);
  var first = dlg.querySelector('input:not([disabled]),select,textarea'); if (first && !(opts && opts.noFocus)) first.focus();
  return { close: close, inputs: inputs };
}
function confirmBox(text) { return window.confirm(text); }
/** Hộp thoại xác nhận chuẩn của app (dễ bấm trên điện thoại, nút nguy hiểm tách riêng, hỗ trợ Esc). */
function confirmDlg(text, opts) {
  opts = opts || {};
  return new Promise(function (resolve) {
    var done = false;
    function fin(v) { if (done) return; done = true; ov.remove(); document.removeEventListener('keydown', onKey); resolve(v); }
    function onKey(e) {
      var all = document.querySelectorAll('.overlay');
      if (all.length && all[all.length - 1] !== ov) return;
      if (e.key === 'Escape') { e.preventDefault(); fin(false); }
    }
    var okCls = opts.danger === false ? 'primary' : 'danger';
    var okBtn = btn(opts.okText || (okCls === 'danger' ? 'Xóa' : 'Xác nhận'), function () { fin(true); }, okCls);
    var cancelBtn = btn(opts.cancelText || 'Hủy', function () { fin(false); });
    var ov = h('div', { class: 'overlay' }, h('div', { class: 'dialog confirmdlg', role: 'dialog', 'aria-modal': 'true' }, [
      h('div', { class: 'dlghead' }, [h('h3', { text: opts.title || 'Xác nhận' }), h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', onclick: function () { fin(false); } }, '✕')]),
      h('div', { class: 'body', text: text }),
      h('div', { class: 'foot' }, [cancelBtn, okBtn])
    ]));
    document.addEventListener('keydown', onKey);
    document.body.appendChild(ov);
    cancelBtn.focus();
  });
}

// ============================================================ biểu đồ (canvas)
var PALETTE = ['#2563eb', '#dc2626', '#16a34a', '#d97706', '#9333ea', '#0891b2', '#db2777', '#4b5563']; // bảng màu biểu đồ – giữ mã cố định
/** Mỗi thông số một khung xếp chồng, chung trục thời gian; rê chuột xem giá trị. series: [{name, step, points:[[ms,v]]}] */
function chart(box, series, from, to) {
  clear(box);
  series = series.filter(function (s) { return s.points.length; });
  if (!series.length) { box.appendChild(h('div', { class: 'empty', text: 'Không có dữ liệu trong khoảng thời gian đã chọn.' })); return; }
  var cv = h('canvas'); box.appendChild(cv);
  var ML = 76, MR = 16, MT = 6, MB = 28, mouseX = -1;
  if (to <= from) to = from + 1000;

  function valueAt(s, t) {            // điểm gần nhất (đường thường) hoặc giá trị đang giữ (bậc thang)
    var p = s.points, lo = 0, hi = p.length - 1;
    while (lo < hi) { var mid = (lo + hi + 1) >> 1; if (p[mid][0] <= t) lo = mid; else hi = mid - 1; }
    if (!s.step && lo + 1 < p.length && Math.abs(p[lo + 1][0] - t) < Math.abs(p[lo][0] - t)) lo++;
    return p[lo];
  }

  function draw() {
    var W = box.clientWidth, H = box.clientHeight, dpr = window.devicePixelRatio || 1;
    cv.width = W * dpr; cv.height = H * dpr;
    var g = cv.getContext('2d'); g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, W, H);
    var n = series.length, paneH = (H - MT - MB) / n, plotW = W - ML - MR;
    if (paneH < 34 || plotW < 60) return;
    var px = function (t) { return ML + (t - from) / (to - from) * plotW; };
    var hover = mouseX >= ML && mouseX <= W - MR, tHover = from + (mouseX - ML) / plotW * (to - from);
    g.font = '12px "Segoe UI", Arial, sans-serif'; g.textBaseline = 'middle';

    series.forEach(function (s, i) {
      var col = PALETTE[i % PALETTE.length], y0 = MT + i * paneH + 22, y1 = MT + (i + 1) * paneH - 6;
      var min = Infinity, max = -Infinity, sum = 0;
      s.points.forEach(function (p) { if (p[1] < min) min = p[1]; if (p[1] > max) max = p[1]; sum += p[1]; });
      var lo = min, hi = max; if (hi - lo < 1e-12) { lo -= 1; hi += 1; }
      var padv = (hi - lo) * 0.08; lo -= padv; hi += padv;
      var py = function (v) { return y1 - (v - lo) / (hi - lo) * (y1 - y0); };

      g.strokeStyle = cssv('--head'); g.fillStyle = cssv('--dim'); g.lineWidth = 1; g.textAlign = 'right';
      [0, 1, 2].forEach(function (k) {
        if (k > 0 && max - min < 1e-12) return;
        var v = min + (max - min) * k / 2, y = Math.round(py(v)) + 0.5;
        g.beginPath(); g.moveTo(ML, y); g.lineTo(W - MR, y); g.stroke();
        g.fillText(num(v), ML - 6, y);
      });
      g.strokeStyle = cssv('--line'); g.beginPath(); g.moveTo(ML + 0.5, y0 - 2); g.lineTo(ML + 0.5, y1); g.stroke();

      // đường dữ liệu; gộp theo pixel khi quá nhiều điểm
      g.save(); g.beginPath(); g.rect(ML, y0 - 4, plotW + 1, y1 - y0 + 8); g.clip();
      g.strokeStyle = col; g.lineWidth = 1.6; g.lineJoin = 'round'; g.beginPath();
      var started = false, lastPx = null, bMin = 0, bMax = 0, lastY = 0, P = s.points;
      for (var k = 0; k < P.length; k++) {
        var x = px(P[k][0]), y = py(P[k][1]), ix = Math.round(x);
        if (s.step) {
          if (!started) { g.moveTo(x, y); started = true; } else { g.lineTo(x, lastY); g.lineTo(x, y); }
          lastY = y; continue;
        }
        if (ix === lastPx) { if (y < bMin) bMin = y; if (y > bMax) bMax = y; continue; }
        if (lastPx !== null && bMax > bMin) { g.lineTo(lastPx, bMin); g.lineTo(lastPx, bMax); }
        if (!started) { g.moveTo(x, y); started = true; } else g.lineTo(x, y);
        lastPx = ix; bMin = bMax = y;
      }
      if (s.step) g.lineTo(px(to), lastY);
      else if (lastPx !== null && bMax > bMin) { g.lineTo(lastPx, bMin); g.lineTo(lastPx, bMax); }
      g.stroke();
      if (P.length <= 80) { g.fillStyle = col; P.forEach(function (p) { g.beginPath(); g.arc(px(p[0]), py(p[1]), 2.6, 0, 6.3); g.fill(); }); }
      g.restore();

      // tiêu đề khung
      g.fillStyle = col; g.fillRect(ML + 2, MT + i * paneH + 5, 10, 10);
      g.textAlign = 'left'; g.fillStyle = cssv('--ink'); g.font = 'bold 12.5px "Segoe UI", Arial, sans-serif';
      g.fillText(s.name, ML + 17, MT + i * paneH + 10);
      var tw = g.measureText(s.name).width; g.font = '12px "Segoe UI", Arial, sans-serif'; g.fillStyle = cssv('--dim');
      var stat = s.step ? '(cài đặt · ' + (P.length - 1) + ' lần đổi)   nhỏ nhất ' + num(min) + '   lớn nhất ' + num(max)
        : 'nhỏ nhất ' + num(min) + '   trung bình ' + num(sum / P.length) + '   lớn nhất ' + num(max) + '   (' + P.length.toLocaleString('vi-VN') + ' điểm)';
      if (ML + 28 + tw + g.measureText(stat).width < W - MR - (hover ? 190 : 0)) g.fillText(stat, ML + 26 + tw, MT + i * paneH + 10);

      if (hover) {
        var hp = valueAt(s, tHover), hx = s.step ? mouseX : px(hp[0]), hy = py(hp[1]);
        g.fillStyle = col; g.beginPath(); g.arc(hx, hy, 4, 0, 6.3); g.fill();
        g.fillStyle = cssv('--ink'); g.font = 'bold 12.5px "Segoe UI", Arial, sans-serif'; g.textAlign = 'right';
        g.fillText(pnum(s.tag || s.name, hp[1]) + '  @ ' + msFmt(s.step ? tHover : hp[0], 'full').slice(0, 5) + ' ' + msFmt(s.step ? tHover : hp[0], 't'), W - MR, MT + i * paneH + 10);
        g.font = '12px "Segoe UI", Arial, sans-serif';
      }
    });

    // trục thời gian
    var ay = H - MB + 2.5, span = to - from, f = span <= 2 * 3600e3 ? 't' : span <= 2 * 86400e3 ? 'dt' : 'd';
    g.strokeStyle = cssv('--line'); g.fillStyle = cssv('--dim'); g.textAlign = 'center';
    g.beginPath(); g.moveTo(ML, ay); g.lineTo(W - MR, ay); g.stroke();
    var ticks = Math.max(2, Math.min(8, Math.floor(plotW / 130)));
    for (var k2 = 0; k2 <= ticks; k2++) {
      var t = from + span * k2 / ticks, x2 = px(t);
      g.beginPath(); g.moveTo(x2, ay); g.lineTo(x2, ay + 4); g.stroke();
      g.textAlign = k2 === 0 ? 'left' : k2 === ticks ? 'right' : 'center';
      g.fillText(msFmt(t, f), x2, ay + 14);
    }
    if (hover) { g.strokeStyle = 'rgba(17,24,39,.5)'; g.setLineDash([4, 4]); g.beginPath(); g.moveTo(mouseX + 0.5, MT); g.lineTo(mouseX + 0.5, ay); g.stroke(); g.setLineDash([]); }
  }
  cv.addEventListener('mousemove', function (e) { mouseX = e.offsetX; draw(); });
  cv.addEventListener('mouseleave', function () { mouseX = -1; draw(); });
  var ro = new ResizeObserver(function () { if (!box.isConnected) { ro.disconnect(); return; } draw(); }); ro.observe(box);   // box đã gỡ khỏi trang thì ngắt quan sát
  draw();
}

// ============================================================ ứng dụng
var app = document.getElementById('app');
var state = { user: null, lookups: null, cleanup: null };

// ============================================================ web-app trên điện thoại (PWA)
var SERVER_IP = '192.168.70.250';      // IP server trong Wi-Fi văn phòng – nay theo Cài đặt hệ thống "serverIp" (sysv), giá trị này chỉ dự phòng
var installPrompt = null;               // Android Chrome: sự kiện cho phép bấm nút "Cài app"
window.addEventListener('beforeinstallprompt', function (e) { e.preventDefault(); installPrompt = e; });
if ('serviceWorker' in navigator && window.isSecureContext) navigator.serviceWorker.register('/sw.js').catch(function () { });
function isStandalone() { return (window.matchMedia && matchMedia('(display-mode: standalone)').matches) || navigator.standalone === true; }

/* Cài app (20/11/2026 – anh Sơn): thứ tự bắt buộc  Bước 1 cài chứng chỉ → Bước 2 mở bằng HTTPS → Bước 3 cài app.
   Trang mở bằng http: bước 3 bị khóa (cài từ http thì app không có camera khung quét, không nhận thông báo, Android chỉ tạo lối tắt).
   Trang https: thử đăng ký service worker – lỗi chứng chỉ (người dùng bấm bỏ qua cảnh báo) → báo chưa tin chứng chỉ, khóa bước 3.
   Máy chủ chưa bật HTTPS (không có /ca.cer): không khóa, cài từ http như trước. */
function pageInstall(page) {
  var ua = navigator.userAgent, ios = /iPhone|iPad|iPod/i.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1), android = /Android/i.test(ua);
  var https = location.protocol === 'https:', host = location.hostname, httpsUrl = 'https://' + (host === 'localhost' ? sysv('serverIp') : host) + ':8443/', box = h('div', { class: 'install' });
  var noCa = false, certBad = false;
  page.appendChild(box);
  function sec(t, kids, on) { return h('div', { class: 'isec' + (on ? ' on' : '') }, [h('h3', { text: t })].concat(kids)); }
  function ol(items) { return h('ol', null, items.map(function (x) { return h('li', null, x); })); }
  var state = h('div', { class: 'istate' }), s1 = h('div'), s2 = h('div'), s3 = h('div');
  box.appendChild(state); box.appendChild(s1); box.appendChild(s2); box.appendChild(s3);
  function stateBox() {
    var ok = https && !certBad, t = isStandalone() ? '✓ Đang chạy dạng app trên điện thoại'
      : noCa ? 'Máy chủ chưa bật HTTPS – cài app từ địa chỉ http (bước 3)'
      : !https ? 'Đang mở bằng HTTP → làm Bước 1 (cài chứng chỉ) rồi Bước 2 (mở bằng HTTPS) trước khi cài app'
      : certBad ? '⚠ Trình duyệt CHƯA tin chứng chỉ → làm lại Bước 1 rồi mở lại trang'
      : '✓ Đã mở bằng HTTPS, chứng chỉ hợp lệ → làm Bước 3: cài app';
    clear(state).appendChild(h('b', { text: t, style: !isStandalone() && !noCa && !ok ? 'color:var(--alarm)' : '' }));
    state.appendChild(h('div', { text: 'Địa chỉ đang mở: ' + location.origin + (https ? ' (HTTPS – bảo mật)' : ' (HTTP)') }));
    state.appendChild(h('div', { text: 'Địa chỉ chuẩn (Wi-Fi công ty): HTTPS https://' + sysv('serverIp') + ':8443  ·  http://' + sysv('serverIp') + ':8080' }));
    if (sysv('vpnIp')) state.appendChild(h('div', { text: 'Địa chỉ VPN (ở ngoài, 4G – bật Tailscale trước): HTTPS https://' + sysv('vpnIp') + ':8443  ·  http://' + sysv('vpnIp') + ':8080' }));
    if (host !== sysv('serverIp') && host !== sysv('vpnIp') && host !== 'localhost') state.appendChild(h('div', { class: 'hint', style: 'color:var(--idle)', text: 'Nên cài app từ một trong các địa chỉ chuẩn ở trên – app ghi nhớ địa chỉ lúc cài. App cài từ địa chỉ Wi-Fi công ty không mở được khi ở ngoài; muốn dùng cả hai nơi thì cài từ địa chỉ VPN (luôn bật Tailscale).' }));
  }
  function step1() {
    clear(s1);
    if (noCa) return;
    /* máy tính Windows (27/11/2026 – anh Sơn): Chrome / Edge báo NET::ERR_CERT_AUTHORITY_INVALID → tải CaiChungChi_MES.bat (chứa sẵn chứng chỉ, Scripts\TaoBatChungChi.ps1) */
    var pc = [h('p', null, h('b', { text: 'Máy tính Windows (Chrome / Edge):' })),
      h('div', { class: 'bar' }, [h('a', { class: 'btn' + (ios || android ? '' : ' primary'), href: '/CaiChungChi_MES.bat', download: 'CaiChungChi_MES.bat', text: 'Tải file cài chứng chỉ cho máy tính' })]),
      ol(['Bấm nút trên. Chrome có thể hỏi "file có thể gây hại" → bấm Giữ lại (Keep).', 'Mở file CaiChungChi_MES.bat vừa tải → Windows hỏi quyền quản trị → Yes (không có quyền quản trị: file tự cài cho riêng tài khoản Windows đó, bấm Yes khi được hỏi).', 'Thấy dòng [OK] → tắt hẳn Chrome / Edge (đóng mọi cửa sổ) rồi mở lại https://' + sysv('serverIp') + ' – hết báo "Kết nối không riêng tư".'])];
    var kids = (ios || android ? [] : pc).concat([h('p', null, h('b', { text: 'Điện thoại:' })), h('div', { class: 'bar' }, [h('a', { class: 'btn' + (ios || android ? ' primary' : ''), href: '/ca.cer', download: 'InjectionMES-CA.cer', text: 'Tải chứng chỉ InjectionMES-CA' })]),
      h('p', null, h('b', { text: 'Android:' })),
      ol(['Bấm "Tải chứng chỉ" ở trên.', 'Cài đặt → Bảo mật → Mã hóa & thông tin xác thực → Cài đặt chứng chỉ → Chứng chỉ CA → chọn file InjectionMES-CA.cer (tên menu khác nhau tùy hãng; có thể tìm "chứng chỉ" trong Cài đặt).']),
      h('p', null, h('b', { text: 'iPhone:' })),
      ol(['Mở trang này bằng Safari, bấm "Tải chứng chỉ" → Cho phép.', 'Cài đặt → Đã tải về hồ sơ → Cài đặt.', 'Cài đặt → Cài đặt chung → Giới thiệu → Cài đặt tin cậy chứng nhận → bật InjectionMES Local CA.'])]).concat(ios || android ? pc : []);
    if (https && !certBad) { s1.appendChild(sec('Bước 1 – Cài chứng chỉ HTTPS ✓', [h('p', { class: 'hint', text: 'Thiết bị này đã tin chứng chỉ – không cần làm lại. Máy tính khác chưa cài: ' }), h('div', { class: 'bar' }, [h('a', { class: 'btn', href: '/CaiChungChi_MES.bat', download: 'CaiChungChi_MES.bat', text: 'Tải file cài chứng chỉ cho máy tính' })])], false)); return; }
    s1.appendChild(sec('Bước 1 – Cài chứng chỉ HTTPS (1 lần cho mỗi điện thoại / máy tính)', kids, true));
  }
  function step2() {
    clear(s2);
    if (noCa) return;
    s2.appendChild(sec(https ? 'Bước 2 – Mở bằng HTTPS ✓' : 'Bước 2 – Mở app bằng HTTPS', https ? [h('p', { class: 'hint', text: 'Đang mở bằng ' + location.origin + '.' })] : [
      h('p', { text: 'Sau khi cài chứng chỉ, mở địa chỉ ' + httpsUrl + (ios ? ' bằng Safari' : android ? ' bằng Chrome' : '') + ' (bấm nút dưới), đăng nhập lại.' }),
      h('div', { class: 'bar' }, [h('a', { class: 'btn primary', href: httpsUrl, text: 'Mở bằng HTTPS' })])], false));
  }
  function step3() {
    clear(s3);
    var ready = noCa || (https && !certBad), t = noCa ? 'Cài app lên điện thoại' : 'Bước 3 – Cài app lên điện thoại';
    if (!ready) {
      s3.appendChild(h('div', { class: 'isec', style: 'opacity:.75;border-style:dashed' }, [h('h3', { text: '🔒 ' + t }),
        h('p', { text: 'Chỉ cài app sau khi đã cài chứng chỉ và mở trang bằng HTTPS (Bước 1, 2).' })]));
      return;
    }
    var kids = [];
    if (installPrompt) kids.push(h('div', { class: 'bar' }, [btn('Cài app ngay', function () {
      installPrompt.prompt(); installPrompt.userChoice.then(function () { installPrompt = null; step3(); });
    }, 'primary')]));
    kids.push(h('p', null, h('b', { text: 'iPhone / iPad (Safari):' })));
    kids.push(ol(['Bấm nút Chia sẻ (ô vuông có mũi tên lên) ở thanh dưới.', 'Chọn "Thêm vào MH chính" (Add to Home Screen) → Thêm.', 'Mở biểu tượng MES trên màn hình chính – app chạy toàn màn hình, đăng nhập 1 lần.']));
    kids.push(h('p', null, h('b', { text: 'Android (Chrome):' })));
    kids.push(ol([installPrompt ? 'Bấm "Cài app ngay" ở trên, hoặc ⋮ (góc trên phải) → "Cài đặt ứng dụng" / "Thêm vào màn hình chính".' : 'Bấm ⋮ (góc trên phải) → "Cài đặt ứng dụng" / "Thêm vào màn hình chính".', 'Mở biểu tượng MES trên màn hình chính.']));
    s3.appendChild(sec(isStandalone() ? t + ' ✓' : t, kids, !isStandalone()));
  }
  function all() { stateBox(); step1(); step2(); step3(); }
  all();
  window.addEventListener('beforeinstallprompt', function on() { if (!box.isConnected) { window.removeEventListener('beforeinstallprompt', on); return; } setTimeout(step3, 0); });
  fetch('/ca.cer', { method: 'HEAD' }).then(function (r) { if (!r.ok) { noCa = true; all(); } }, function () { });
  if (https && 'serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').then(function () { }, function (e) {
    if (/ssl|certificate|chứng chỉ/i.test(String(e && e.message))) { certBad = true; all(); }
  });
  box.appendChild(sec('Lưu ý', [h('ul', null, [
    h('li', { text: 'Điện thoại phải kết nối Wi-Fi của công ty (cùng mạng với server).' }),
    h('li', { text: 'App luôn dùng bản mới nhất trên server – không cần cập nhật trên điện thoại.' }),
    h('li', { text: 'Mỗi người đăng nhập bằng tài khoản riêng; quyền nhập liệu theo vai trò.' }),
    h('li', { text: 'Hướng dẫn có ảnh từng bước: Menu → Hướng dẫn sử dụng.' })])]));
}

function boot() {
  api('GET', '/api/session').then(function (s) {
    if (s.user) { state.user = s.user; return s.user.mustChange ? forcePassword() : shell(); }
    if (s.needSetup) return setupForm();
    loginForm();
  }, function (e) {
    clear(app).appendChild(h('div', { class: 'empty' }, [h('p', { text: e.message }), btn('Thử lại', boot, 'primary')]));
  });
}
onUnauthorized = function () { if (state.user) { state.user = null; stopShellTimers(); stopPage(); window.onhashchange = null; loginForm(); toast('Phiên đăng nhập đã hết hạn.', true); } };

function loginForm() {
  clear(app);
  // Ghi nhớ đăng nhập (21/11/2026): máy chủ cấp mã ghi nhớ 30 ngày (cookie HttpOnly, không lưu mật khẩu) → mở app là vào thẳng,
  // kể cả sau khi cài gói cập nhật. Máy dùng chung thì bỏ tích. Lựa chọn lần trước nhớ trong localStorage.
  var rem = lsGet('mes.remember') !== '0';
  dialog('InjectionMES', [{ name: 'userName', label: 'Tên đăng nhập', autocomplete: 'username', value: lsGet('mes.lastUser') || '' },
    { name: 'password', label: 'Mật khẩu', type: 'password', autocomplete: 'current-password' },
    { name: 'remember', label: 'Ghi nhớ đăng nhập', type: 'bool', check: true, value: rem }], function (v) {
    return api('POST', '/api/login', v).then(function (r) {
      lsSet('mes.remember', v.remember ? '1' : '0'); lsSet('mes.lastUser', v.remember ? v.userName : '');
      state.user = r.user; clear(app); if (r.user.mustChange) forcePassword(); else shell();
    });
  }, { okText: 'Đăng nhập', noCancel: true, inline: true, parent: app, form: true });
  var pw = app.querySelector('#f_password'), un = app.querySelector('#f_userName');
  if (pw && un && un.value) pw.focus();
  var dlg = app.querySelector('.loginwrap .dialog');                  // người mới: xem hướng dẫn trước khi đăng nhập (20/11/2026)
  if (dlg) dlg.appendChild(h('a', { href: GUIDE_URL, style: 'display:block;text-align:center;margin-top:14px;color:var(--accent)',
    text: '📖 Hướng dẫn sử dụng (đăng nhập lần đầu, cài app)', onclick: function (e) { e.preventDefault(); guideOverlay(); } }));
}
/** Hướng dẫn bằng hình cho kỹ thuật viên (20/11/2026): file tĩnh wwwroot/huongdan.html (ảnh nhúng sẵn).
    Nguồn: HuongDan\KyThuatVien\HuongDan.html → TaoFileGuiDi.ps1 tạo lại file này.
    Máy chủ cấm nhúng trang vào iframe (X-Frame-Options DENY) → tải nội dung rồi hiện trong Shadow DOM (CSS của hướng dẫn không lẫn với app).
    Liên kết #mục trong hướng dẫn: cuộn tới mục đó, không đổi #trang của app. */
var GUIDE_URL = '/huongdan.html';
function guideInto(host) {
  var root = host.attachShadow({ mode: 'open' });
  root.innerHTML = '<p style="padding:16px;color:var(--dim)">Đang tải hướng dẫn…</p>';
  fetch(GUIDE_URL, { cache: 'no-cache' }).then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.text(); }).then(function (t) {
    var d = new DOMParser().parseFromString(t, 'text/html'), st = document.createElement('style'), wrap = document.createElement('div');
    st.textContent = Array.prototype.map.call(d.querySelectorAll('style'), function (s) { return s.textContent; }).join('\n')
      .replace(/:root\b/g, ':host').replace(/(^|[\s,}])body(\s*\{)/g, '$1.gbody$2');
    wrap.className = 'gbody';
    while (d.body.firstChild) wrap.appendChild(d.body.firstChild);
    root.innerHTML = ''; root.appendChild(st); root.appendChild(wrap);
  }).catch(function (e) { root.innerHTML = ''; root.appendChild(h('p', { style: 'padding:16px;color:var(--alarm)', text: 'Không tải được hướng dẫn (' + e.message + ').' })); });
  root.addEventListener('click', function (e) {
    var a = e.target.closest && e.target.closest('a[href^="#"]'); if (!a) return;
    e.preventDefault(); var t = root.getElementById(a.getAttribute('href').slice(1)); if (t) t.scrollIntoView({ behavior: 'smooth', block: 'start' });
  });
  return host;
}
function guideOverlay() {
  var ov = h('div', { style: 'position:fixed;top:0;left:0;right:0;bottom:0;z-index:1000;background:var(--bg);display:flex;flex-direction:column' }, [
    h('div', { style: 'display:flex;align-items:center;gap:8px;padding:8px 10px;background:var(--side);color:var(--surface)' }, [
      h('b', { style: 'flex:1', text: '📖 Hướng dẫn sử dụng' }), btn('Đóng', function () { ov.remove(); }, 'primary')]),
    h('div', { style: 'flex:1;overflow:auto;min-height:0;-webkit-overflow-scrolling:touch' }, guideInto(h('div')))]);
  document.body.appendChild(ov);
}
function pageGuide(page) {
  page.appendChild(h('div', { class: 'bar' }, [
    h('span', { style: 'flex:1' }),
    h('a', { class: 'btn', href: GUIDE_URL, target: '_blank', rel: 'noopener', text: 'Mở riêng / In' })]));
  page.appendChild(guideInto(h('div', { style: 'flex:none' })));
}
function setupForm() {
  clear(app);
  dialog('Tạo tài khoản quản trị đầu tiên', [{ name: 'userName', label: 'Tên đăng nhập', value: 'admin' }, { name: 'fullName', label: 'Họ tên' },
    { name: 'password', label: 'Mật khẩu', type: 'password' }, { name: 'again', label: 'Nhập lại', type: 'password' }], function (v) {
    if (v.password !== v.again) throw new Error('Hai lần nhập mật khẩu không giống nhau.');
    return api('POST', '/api/setup', v).then(function () { toast('Đã tạo tài khoản – hãy đăng nhập.'); loginForm(); return true; });
  }, { okText: 'Tạo tài khoản', noCancel: true, inline: true, parent: app,
       note: 'Hệ thống chưa có người dùng. Tạo tài khoản Quản trị để bắt đầu (mật khẩu tối thiểu 8 ký tự, có chữ và số).' });
}
function passwordDialog(forced, done) {
  dialog('Đổi mật khẩu', [{ name: 'oldPassword', label: 'Mật khẩu hiện tại', type: 'password', autocomplete: 'current-password' },
    { name: 'newPassword', label: 'Mật khẩu mới', type: 'password', autocomplete: 'new-password' },
    { name: 'again', label: 'Nhập lại', type: 'password', autocomplete: 'new-password' }], function (v) {
    if (v.newPassword !== v.again) throw new Error('Hai lần nhập mật khẩu mới không giống nhau.');
    return api('POST', '/api/password', v).then(function () { toast('Đã đổi mật khẩu.'); if (done) done(); });
  }, { okText: 'Đổi mật khẩu', noCancel: forced, inline: forced, parent: forced ? app : null, form: true,
       note: forced ? 'Mật khẩu của bạn do quản trị đặt. Hãy đổi mật khẩu mới trước khi sử dụng.' : 'Tối thiểu ' + sysv('pwMinLen') + ' ký tự' + (sysv('pwNeedMix') ? ', có cả chữ và số.' : '.') });
}
function forcePassword() { clear(app); passwordDialog(true, function () { state.user.mustChange = false; clear(app); shell(); }); }

/** Vòng lặp định kỳ an toàn: không gọi chồng khi lần trước chưa xong, tạm dừng khi màn hình khóa / tab ẩn và gọi bù khi hiện lại. */
function pollLoop(fn, ms, immediate) {
  var tm = null, busy = false, stopped = false, due = false;
  function done() { busy = false; }
  function run() {
    if (stopped) return;
    if (document.hidden) { due = true; return; }
    if (busy) return;
    due = false; busy = true;
    try { var r = fn(); if (r && typeof r.then === 'function') r.then(done, done); else done(); } catch (e) { done(); }
  }
  function vis() { if (!document.hidden && due) run(); }
  document.addEventListener('visibilitychange', vis);
  tm = setInterval(run, ms);
  if (immediate) run();
  return { run: run, stop: function () { stopped = true; clearInterval(tm); document.removeEventListener('visibilitychange', vis); } };
}
var NEVER = new Promise(function () { });   // lời hứa không bao giờ xong: kết quả của trang đã rời / bộ lọc cũ bị bỏ im lặng
/** Ngữ cảnh một lần hiển thị trang (E3): request tự hủy khi rời trang, chỉ nhận kết quả mới nhất, poll / listener tự dọn. */
function PageContext() {
  var ac = typeof AbortController === 'function' ? new AbortController() : null, live = [], keyed = {}, polls = [], offs = [], seqs = {}, dead = false;
  var ctx = {
    signal: ac ? ac.signal : null,
    alive: function () { return !dead; },
    /** api có hủy: key (tùy chọn) = request mới cùng key hủy request cũ (đổi bộ lọc nhanh). */
    api: function (method, url, body, key) {
      if (dead) return NEVER;
      var c = ac ? new AbortController() : null;
      if (c) { if (key && keyed[key]) keyed[key].abort(); if (key) keyed[key] = c; live.push(c); }
      function fin() { if (!c) return; var i = live.indexOf(c); if (i >= 0) live.splice(i, 1); if (key && keyed[key] === c) delete keyed[key]; }
      var pageSig = ac ? ac.signal : null;
      if (c && pageSig) pageSig.addEventListener('abort', function () { c.abort(); });
      return api(method, url, body, c ? c.signal : null).then(function (r) { fin(); return dead || (c && c.signal.aborted) ? NEVER : r; },
        function (er) { fin(); if (dead || er.aborted || (c && c.signal.aborted)) return NEVER; throw er; });
    },
    /** Chỉ nhận kết quả của lời gọi MỚI NHẤT theo key. */
    latest: function (key, p) {
      var n = seqs[key] = (seqs[key] || 0) + 1;
      return p.then(function (r) { return dead || seqs[key] !== n ? NEVER : r; }, function (er) { if (dead || seqs[key] !== n) return NEVER; throw er; });
    },
    poll: function (fn, ms, immediate) { var p = pollLoop(function () { return dead ? null : fn(); }, ms, immediate); polls.push(p); return p; },
    on: function (target, ev, fn, opt) { target.addEventListener(ev, fn, opt); offs.push(function () { target.removeEventListener(ev, fn, opt); }); },
    dispose: function () {
      dead = true; if (ac) ac.abort();
      polls.forEach(function (p) { p.stop(); }); polls = [];
      offs.forEach(function (f) { try { f(); } catch (e) { } }); offs = [];
    }
  };
  return ctx;
}
/** Đóng mọi hộp thoại / camera còn mở khi đổi trang; camera phải dừng track (đèn camera tắt). */
function closeFloating() {
  Array.prototype.slice.call(document.querySelectorAll('.camera')).forEach(function (el) {
    try {
      if (el.__cancel) { el.__cancel(); }
      else { var v = el.querySelector('video'); if (v && v.srcObject) v.srcObject.getTracks().forEach(function (t) { t.stop(); }); }
    } catch (x) { }
    if (el.parentNode) el.parentNode.removeChild(el);
  });
  Array.prototype.slice.call(document.querySelectorAll('.overlay')).forEach(function (el) { if (el.parentNode) el.parentNode.removeChild(el); });
}
function stopPage() {
  if (state.cleanup) { try { state.cleanup(); } catch (e) { } state.cleanup = null; }
  if (state.ctx) { try { state.ctx.dispose(); } catch (e) { } state.ctx = null; }
  state.csTodo = null;
  closeFloating();
}
/** Đăng xuất / hết phiên: dừng mọi timer của khung và xóa dữ liệu của người dùng cũ (máy dùng chung). */
function stopShellTimers() {
  if (typeof aiChatStop === 'function') aiChatStop();
  ['msTimer', 'dtTimer', 'csTimer', 'bellTimer', 'csqTimer', 'agentTimer'].forEach(function (k) { if (state[k] && state[k].stop) state[k].stop(); state[k] = null; });
  if (state.csqOnline) { window.removeEventListener('online', state.csqOnline); state.csqOnline = null; }
  state.msOn = false; state.dtOn = false; state.csOn = false; state.agentOn = false; state.csSum = null; state.csTodo = null; state.csqN = 0; state.csqEl = null;
  Object.keys(BADGE).forEach(function (k) { delete BADGE[k]; });
  _csFlagsCache = null;
}

var PAGES = [
  // short + icon: ô trong Menu điện thoại (bảng ô trượt từ dưới, 21/11/2026)
  { id: 'overview', title: 'Tổng quan xưởng', short: 'Tổng quan', icon: 'layout-dashboard', level: 0, render: pageOverview },
  { id: 'lookup', title: 'Tra cứu thông số', short: 'Tra cứu', icon: 'search', level: 0, render: pageLookup },
  { id: 'changes', title: 'Thay đổi thông số', short: 'Đổi thông số', icon: 'arrows-diff', level: 0, render: pageChanges },
  { id: 'cond', title: 'Điều kiện đúc', short: 'Điều kiện đúc', icon: 'adjustments-horizontal', level: 0, render: pageCond },
  { id: 'alarms', title: 'Cảnh báo máy', short: 'Cảnh báo', icon: 'alert-triangle', level: 0, render: pageAlarms },
  { id: 'oee', title: 'OEE theo ca', short: 'OEE', icon: 'chart-pie', level: 0, render: pageOee },
  { id: 'shothour', title: 'Shot theo giờ', short: 'Shot/giờ', icon: 'clock-hour-4', level: 0, render: pageShotHour },   // shot + OEE theo giờ (25/11/2026)
  { id: 'analysis', title: 'Phân tích sản xuất', short: 'Phân tích', icon: 'chart-line', level: 0, render: pageAnalysis },   // lỗi đúc, dừng máy, theo khuôn, thay khuôn (24/11/2026)
  { id: 'progress', title: 'Tiến độ sản xuất', short: 'Tiến độ', icon: 'list-check', level: 0, hidden: true, render: function () { location.hash = '#analysis?tab=prog'; } },   // chuyển sang Phân tích sản xuất -> tab Tiến độ (02/12/2026)
  { id: 'downtime', title: 'Lý do dừng', short: 'Lý do dừng', icon: 'player-pause', level: 1, render: pageDowntime },
  { id: 'handover', title: 'Bàn giao ca & Trợ lý AI', short: 'Giao ca AI', icon: 'clipboard-list', level: 0, render: pageHandover },
  { id: 'dtshift', title: 'Chưa gán lý do theo ca', short: 'Chưa gán LD', icon: 'alert-circle', level: 1, hidden: true, render: function () { location.hash = '#downtime?tab=shift'; } },
  { id: 'molds', title: 'Thay khuôn', short: 'Thay khuôn', icon: 'replace', level: 1, render: pageMolds },
  { id: 'moldshot', title: 'Shot khuôn', short: 'Shot khuôn', icon: 'numbers', level: 0, render: pageMoldShot },
  { id: 'checksheet', title: 'Check sheet', short: 'Check sheet', icon: 'clipboard-check', level: 0, render: pageCheckSheet },   // check sheet điện tử (23/11/2026)
  { id: 'shotreport', title: 'Báo cáo shot khách hàng', short: 'Báo cáo KH', icon: 'file-export', level: 1, render: pageShotReport },   // 21/11/2026
  { id: 'rejects', title: 'Sản phẩm lỗi', short: 'SP lỗi', icon: 'circle-x', level: 1, render: pageRejects },
  { id: 'catalog', title: 'Danh mục', short: 'Danh mục', icon: 'list-details', level: 2, render: pageCatalog },
  { id: 'comm', title: 'Giám sát truyền thông', short: 'Truyền thông', icon: 'access-point', level: 1, render: pageComm },   // 24/11/2026
  { id: 'syshome', title: 'Tổng quan hệ thống', short: 'Hệ thống', icon: 'settings', level: 3, render: pageSysHome },        // 30/11/2026 – điều hướng & tìm kiếm toàn phần Hệ thống
  { id: 'users', title: 'Người dùng', short: 'Người dùng', icon: 'users', level: 3, render: pageUsers },
  { id: 'access', title: 'Phân quyền & tính năng', short: 'Phân quyền', icon: 'lock', level: 3, render: pageAccess },
  { id: 'audit', title: 'Nhật ký thao tác', short: 'Nhật ký', icon: 'history', level: 3, render: pageAudit },
  { id: 'notify', title: 'Thông báo', short: 'Cài thông báo', icon: 'speakerphone', level: 3, render: pageNotify },              // thông báo đẩy (19/11/2026)
  { id: 'backup', title: 'Sao lưu dữ liệu', short: 'Sao lưu', icon: 'database-export', level: 3, render: pageBackup },            // 26/11/2026
  { id: 'upload', title: 'Tải file lên server', short: 'Tải file', icon: 'cloud-upload', level: 3, render: pageUpload }, // 30/11/2026 – tải ảnh/zip từ điện thoại về server
  { id: 'menucfg', title: 'Menu & tiêu đề', short: 'Menu', icon: 'layout-list', level: 3, render: pageMenuCfg },                       // 27/11/2026
  { id: 'vpn', title: 'VPN truy cập từ ngoài', short: 'VPN', icon: 'adjustments', level: 3, render: pageVpn },                  // 27/11/2026
  { id: 'syscfg', title: 'Cài đặt hệ thống', short: 'Cài đặt', icon: 'adjustments', level: 3, render: pageSysCfg },            // 26/11/2026 – mọi tuỳ chọn
  { id: 'checksheetcfg', title: 'Mẫu check sheet', short: 'Mẫu check sheet', icon: 'puzzle', level: 3, render: pageCheckSheetCfg },
  { id: 'bugs', title: 'Báo lỗi / góp ý', short: 'Báo lỗi', icon: 'bug', level: 0, render: pageBugs },                     // 27/11/2026 – báo lỗi → Quản trị duyệt → Claude sửa
  { id: 'install', title: 'Cài app lên điện thoại', short: 'Cài app', icon: 'device-mobile-down', level: 0, render: pageInstall },
  { id: 'guide', title: 'Hướng dẫn sử dụng', short: 'Hướng dẫn', icon: 'book', level: 0, render: pageGuide },          // 20/11/2026 – mọi người xem được
  { id: 'machine', title: 'Hoạt động máy', level: 0, render: pageMachine, hidden: true }     // mở từ Quét QR / bấm ô máy, không có trên menu
];
/** Phân quyền (18/11/2026): cấu hình từ /api/access (Quản trị sửa ở trang Phân quyền & tính năng); máy chủ cũ không có => theo level như trước. */
/** Menu gọn (25/11/2026): thanh bên chỉ còn các mục chung; mục có nhiều trang thì các trang hiện thành thẻ phía trên trang.
    Đường dẫn #id của từng trang giữ nguyên (thông báo, QR, liên kết cũ vẫn mở đúng). */
var HUBS = [
  { id: 'overview', title: 'Tổng quan xưởng', icon: 'layout-dashboard', pages: ['overview'] },
  { id: 'h_param', title: 'Thông số máy', icon: 'gauge', pages: ['lookup', 'changes', 'cond', 'alarms'] },
  { id: 'h_entry', title: 'Nhập liệu sản xuất', icon: 'pencil', pages: ['downtime', 'handover', 'molds', 'moldshot', 'rejects'] },
  { id: 'checksheet', title: 'Check sheet', icon: 'clipboard-check', pages: ['checksheet'] },
  { id: 'h_perf', title: 'Hiệu suất & báo cáo', icon: 'chart-bar', pages: ['oee', 'shothour', 'analysis', 'shotreport'] },
  { id: 'catalog', title: 'Danh mục', icon: 'list-details', pages: ['catalog'] },
  { id: 'h_sys', title: 'Hệ thống', icon: 'settings', pages: ['syshome', 'users', 'access', 'syscfg', 'menucfg', 'vpn', 'notify', 'checksheetcfg', 'comm', 'backup', 'audit', 'upload'] },
  { id: 'h_help', title: 'Trợ giúp', icon: 'help-circle', pages: ['guide', 'bugs', 'install'] }
];
/* ---- Menu & tiêu đề (27/11/2026): Quản trị đổi tên / biểu tượng / thứ tự / nhóm ở trang "Menu & tiêu đề"; lưu dbo.WebSetting 'Menu'.
   MENU_DEF giữ bản mặc định trong code (để Trả về mặc định + hiện tên gốc); applyMenu ghép bản đã lưu lên PAGES / HUBS. */
var MENU_DEF = { hubs: HUBS.map(function (x) { return { id: x.id, title: x.title, icon: x.icon, pages: x.pages.slice() }; }),
  pages: (function () { var o = {}; PAGES.forEach(function (p) { o[p.id] = { title: p.title, short: p.short || '', icon: p.icon || '' }; }); return o; })() };
function applyMenu(m) {
  if (!m || (!m.hubs && !m.pages)) return;
  var ov = m.pages || {};
  PAGES.forEach(function (p) { var o = ov[p.id]; if (o) { if (o.title) p.title = o.title; if (o.short) p.short = o.short; if (o.icon) p.icon = o.icon; } });
  if (m.hubs && m.hubs.length) {
    var seen = {}, hubs = [], inSaved = {};
    m.hubs.forEach(function (x) {
      var def = MENU_DEF.hubs.filter(function (d) { return d.id === x.id; })[0]; inSaved[x.id] = 1;
      if (!def && !x.custom) return;
      var pg = (x.pages || []).filter(function (id) { var p = pageById(id); if (!p || p.hidden || seen[id]) return false; seen[id] = 1; return true; });
      hubs.push({ id: x.id, title: x.title || (def && def.title) || x.id, icon: x.icon || (def && def.icon) || '', pages: pg, custom: !!x.custom });
    });
    MENU_DEF.hubs.forEach(function (d) { if (!inSaved[d.id]) hubs.push({ id: d.id, title: d.title, icon: d.icon, pages: [] }); });   // nhóm mới của bản cập nhật
    PAGES.forEach(function (p) {          // trang mới (bản cập nhật sau khi lưu) hoặc chưa xếp: về nhóm mặc định
      if (seen[p.id] || p.hidden) return;
      var dh = MENU_DEF.hubs.filter(function (d) { return d.pages.indexOf(p.id) >= 0; })[0];
      var t = (dh && hubs.filter(function (x) { return x.id === dh.id; })[0]) || hubs[hubs.length - 1]; t.pages.push(p.id); seen[p.id] = 1;
    });
    HUBS.length = 0; hubs.forEach(function (x) { HUBS.push(x); });
  }
  MOBILE_TABS.forEach(function (t) { var p = pageById(t[0]); if (p) { t[1] = p.short || p.title; t[2] = p.icon || t[2]; } });
}
/* ---- Số đỏ (26/11/2026): 1 nơi giữ số đếm, mọi chỗ trỏ tới mục đó cùng hiện – menu nhóm (tổng các trang con), thẻ trang con, thanh dưới,
   Menu điện thoại, tab trong trang (vd. 'cs:act'). Thêm số mới: setBadge(id, n, chú thích) + badgeEl(id) ở chỗ muốn hiện. */
var BADGE = {};
function badgeVal(id) {
  if (id.indexOf('hub:') === 0) {
    var hub = HUBS.filter(function (x) { return x.id === id.slice(4); })[0], n = 0, t = [];
    (hub ? hub.pages : []).forEach(function (pid) { var x = BADGE[pid]; if (x && x.n) { n += x.n; t.push((pageById(pid) || {}).title + ': ' + x.n); } });
    return { n: n, title: t.join(' · ') };
  }
  return BADGE[id] || { n: 0 };
}
function paintBadge(b) { var x = badgeVal(b.getAttribute('data-b')); b.textContent = x.n > 99 ? '99+' : x.n || ''; b.style.display = x.n ? '' : 'none'; b.title = x.n ? x.title || '' : ''; }
function badgeEl(id) { var b = h('span', { class: 'navcount', 'data-b': id }); paintBadge(b); return b; }
function setBadge(id, n, title) { BADGE[id] = { n: n || 0, title: title || '' }; document.querySelectorAll('.navcount[data-b]').forEach(paintBadge); }
function pageById(id) { return PAGES.filter(function (p) { return p.id === id; })[0]; }
function hubOf(id) { return HUBS.filter(function (x) { return x.pages.indexOf(id) >= 0; })[0] || null; }
/** Trang trong mục mà người dùng được xem (bỏ trang ẩn). */
function hubPages(hub) { return hub.pages.map(pageById).filter(function (p) { return p && !p.hidden && canView(p); }); }
var ADMIN_PAGES = { syshome: 1, users: 1, audit: 1, access: 1, notify: 1, checksheetcfg: 1, backup: 1, syscfg: 1, vpn: 1, menucfg: 1, upload: 1 }, DEF_EDIT = { cond: 2, downtime: 1, handover: 1, molds: 1, moldshot: 1, checksheet: 1, shotreport: 1, rejects: 1, catalog: 2 };
function hasUser(list, uName) {
  if (!list || !list.length || !uName) return false;
  var low = String(uName).toLowerCase();
  return list.some(function (x) { return String(x).toLowerCase() === low; });
}
function canView(p) {
  var u = state.user; if (ADMIN_PAGES[p.id]) return u.level >= 3;
  var a = state.access && state.access[p.id]; if (!a) return u.level >= p.level;
  return a.on && (u.role === 'Admin' || a.view.indexOf(u.role) >= 0 || hasUser(a.viewUsers, u.userName));
}
function canEdit(id) {
  var u = state.user, a = state.access && state.access[id];
  if (!a) return DEF_EDIT[id] !== undefined && u.level >= DEF_EDIT[id];
  return a.on && (u.role === 'Admin' || a.edit.indexOf(u.role) >= 0 || hasUser(a.editUsers, u.userName));
}
function canCreate(id) {
  var u = state.user; if (!u) return false;
  var a = state.access && state.access[id];
  if (!a) return DEF_EDIT[id] !== undefined && u.level >= DEF_EDIT[id];
  var cr = a.create || a.edit || [], cu = a.createUsers || a.editUsers || [];
  return a.on && (u.role === 'Admin' || cr.indexOf(u.role) >= 0 || hasUser(cu, u.userName) || canEdit(id));
}
/** Thanh điều hướng dưới cùng trên điện thoại (chỉ hiện trang người dùng được phép). */
/** 21/11/2026: 5 nút – Tổng quan · Lý do dừng · [Quét QR giữa] · Shot khuôn · Menu. Thay khuôn: bấm máy / quét QR máy hoặc Menu. */
var MOBILE_TABS = [['overview', 'Tổng quan', 'layout-dashboard'], ['downtime', 'Lý do dừng', 'player-pause'], ['moldshot', 'Shot khuôn', 'numbers']];   // icon: tên Tabler

function shell() {
  Promise.all([
    api('GET', '/api/access').then(function (r) { state.access = {}; r.pages.forEach(function (x) { state.access[x.id] = x; }); }, function () { state.access = null; }),
    api('GET', '/api/system/ui').then(function (r) { state.sys = r; }, function () { state.sys = null; }),   // ngưỡng hiển thị (26/11/2026)
    api('GET', '/api/menu').then(function (r) { applyMenu(r); }, function () { })                          // bố cục menu do Quản trị đặt (27/11/2026)
  ]).then(shellBuild);
}
function shellBuild() {
  var u = state.user, nav = h('div', { class: 'nav' }), title = h('span', { class: 'htitle' }), page = h('div', { class: 'page' });
  var menuBtn = h('button', { class: 'menubtn', type: 'button', 'aria-label': 'Menu', onclick: function () { shellEl.classList.toggle('open'); } }, tiIcon('menu-2'));
  var netOffEl = h('span', { class: 'netoff', style: navigator.onLine === false || _netOff ? '' : 'display:none', title: 'Mất kết nối mạng / máy chủ' }, [tiIcon('alert-triangle'), h('span', { text: 'Mất mạng' })]);
  var bell = h('button', { class: 'bellbtn', type: 'button', title: 'Thông báo', style: 'display:none', onclick: function () { bellDialog(); } }, [tiIcon('bell'), h('span', { class: 'navcount', style: 'display:none' })]);
  var header = h('div', { class: 'header' }, [menuBtn, title, netOffEl, bell]);
  var links = {}, hubLast = state.hubLast || (state.hubLast = {});
  HUBS.forEach(function (hub) {
    var ps = hubPages(hub); if (!ps.length) return;
    var go = ps.filter(function (p) { return p.id === hubLast[hub.id]; })[0] || ps[0];   // mở lại trang con xem gần nhất trong mục
    links[hub.id] = nav.appendChild(h('a', { href: '#' + go.id, title: ps.length > 1 ? ps.map(function (p) { return p.title; }).join(' · ') : null },
      [tiIcon(hub.icon || ps[0].icon), h('span', { text: ps.length > 1 || hub.custom ? hub.title : ps[0].title }), ps.length > 1 ? h('small', { class: 'hubn', text: String(ps.length) }) : null]));
  });
  var hubbar = h('div', { class: 'hubbar', style: 'display:none' });
  var side = h('div', { class: 'side' }, [h('div', { class: 'brand', text: 'InjectionMES' }), nav,
    h('div', { class: 'userbox' }, [
      h('div', { class: 'who' }, [h('div', { text: u.fullName || u.userName }), h('small', { text: ROLES[u.role] + ' · ' + u.userName })]),
      setBtn(h('button', { onclick: function () { noticeDialog(); } }), 'Thông báo trên máy này', 'bell'),
      setBtn(h('button', { onclick: function () { passwordDialog(false); } }), 'Đổi mật khẩu', 'key'),
      setBtn(h('button', { onclick: function () { logout(); } }), 'Đăng xuất', 'logout')])]);
  // Thanh dưới điện thoại: 2 nút trang · Quét QR nổi giữa · 1 nút trang · Menu (trang không được xem thì bỏ nút)
  var tabLinks = {}, tabs = MOBILE_TABS.filter(function (t) { return PAGES.some(function (p) { return p.id === t[0] && canView(p); }); })
    .map(function (t) { return tabLinks[t[0]] = h('a', { href: '#' + t[0] }, [h('b', null, tiIcon(t[2])), h('span', { text: t[1] })]); });
  var qrBtn = h('button', { type: 'button', class: 'qrnav', 'aria-label': 'Quét QR', onclick: quickScan }, [h('b', null, tiIcon('qrcode')), h('span', { text: 'Quét QR' })]);
  var menuTab = h('button', { type: 'button', class: 'menutab', onclick: function () { toggleSheet(); } }, [h('b', null, tiIcon('menu-2')), h('span', { text: 'Menu' })]);
  var bottom = h('div', { class: 'bottomnav' }, tabs.slice(0, 2).concat([qrBtn], tabs.slice(2), [menuTab]));

  // Menu điện thoại: bảng ô trượt từ dưới lên (21/11/2026) – ô theo nhóm, tài khoản 1 dòng cuối
  var sheetLinks = {}, sheetBody = h('div', { class: 'sheetbody' }), singles = [];
  function sheetGroup(title, ps) {
    if (!ps.length) return;
    sheetBody.appendChild(h('div', { class: 'sgroup', text: title.toUpperCase() }));
    var g = sheetBody.appendChild(h('div', { class: 'sgrid' }));
    ps.forEach(function (p) { g.appendChild(sheetLinks[p.id] = h('a', { href: '#' + p.id }, [h('b', null, tiIcon(p.icon) || '•'), h('span', { text: p.short || p.title })])); });
  }
  HUBS.forEach(function (hub) { var ps = hubPages(hub); if (ps.length === 1 && hub.pages.length === 1 && !hub.custom) singles.push(ps[0]); });
  sheetGroup('Chung', singles);
  HUBS.forEach(function (hub) { if (hub.pages.length > 1 || hub.custom) sheetGroup(hub.title, hubPages(hub)); });
  sheetBody.appendChild(h('div', { class: 'suser' }, [
    h('div', { class: 'who' }, [h('b', { text: u.fullName || u.userName }), h('small', { text: ROLES[u.role] + ' · ' + u.userName })]),
    h('button', { type: 'button', title: 'Thông báo trên máy này', onclick: function () { toggleSheet(false); noticeDialog(); } }, tiIcon('bell')),
    h('button', { type: 'button', title: 'Đổi mật khẩu', onclick: function () { toggleSheet(false); passwordDialog(false); } }, tiIcon('key')),
    setBtn(h('button', { type: 'button', class: 'out', onclick: logout }), 'Đăng xuất', 'logout')]));
  var grab = h('div', { class: 'sgrab' }, h('i'));
  var sheet = h('div', { class: 'sheet', role: 'dialog', 'aria-label': 'Menu' }, [grab, sheetBody]);
  function toggleSheet(on) { shellEl.classList.toggle('sheet-open', on === undefined ? !shellEl.classList.contains('sheet-open') : on); sheet.style.transform = ''; }
  (function () {                                    // vuốt xuống để đóng (Android / iOS)
    var y0 = null, dy = 0;
    sheet.addEventListener('touchstart', function (e) { if (sheetBody.scrollTop > 0 && e.target !== grab && !grab.contains(e.target)) return; y0 = e.touches[0].clientY; dy = 0; }, { passive: true });
    sheet.addEventListener('touchmove', function (e) { if (y0 === null) return; dy = Math.max(0, e.touches[0].clientY - y0); if (dy > 0) sheet.style.transform = 'translateY(' + dy + 'px)'; }, { passive: true });
    sheet.addEventListener('touchend', function () { if (y0 === null) return; y0 = null; if (dy > 70) toggleSheet(false); else sheet.style.transform = ''; });
  })();
  function logout() {
    stopShellTimers();
    api('POST', '/api/logout').then(function () { }, function () { }).then(function () { state.user = null; stopPage(); window.onhashchange = null; location.hash = ''; loginForm(); });
  }
  var shellEl = h('div', { class: 'shell' }, [side, h('div', { class: 'scrim', onclick: function () { shellEl.classList.remove('open'); toggleSheet(false); } }),
    h('div', { class: 'main' }, [header, hubbar, page, bottom]), sheet]);
  state.closeSheet = function () { toggleSheet(false); };
  if (!state.sheetKey) state.sheetKey = document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && state.closeSheet) state.closeSheet(); }) || 1;
  clear(app).appendChild(shellEl);
  // số đỏ: menu nhóm = tổng các trang con; thanh dưới / Menu điện thoại = từng trang (thẻ trang con gắn ở route())
  Object.keys(links).forEach(function (k) { links[k].insertBefore(badgeEl('hub:' + k), links[k].querySelector('.hubn')); });
  Object.keys(tabLinks).forEach(function (k) { tabLinks[k].appendChild(badgeEl(k)); });
  Object.keys(sheetLinks).forEach(function (k) { sheetLinks[k].appendChild(badgeEl(k)); });
  stopShellTimers();                                                // dừng vòng cũ (đăng nhập lại tài khoản khác) – các vòng dưới dùng pollLoop: không chồng, nghỉ khi khóa màn hình
  if (canView(pageById('downtime')) && canCreate('downtime')) {       // số lần dừng chưa có lý do (19/11/2026)
    state.dtOn = true; state.dtTimer = pollLoop(function () { if (!state.user) { state.dtTimer.stop(); return; } return refreshDtBadge(); }, 120000, true);
  }
  setBadge('moldshot', 0); setBadge('ms:entry', 0); setBadge('ms:hist', 0);   // khuôn chờ nhập số shot + số đếm chờ xác nhận (02/12/2026)
  if (canView(pageById('moldshot')) && canCreate('moldshot')) {
    state.msOn = true; state.msTimer = pollLoop(function () { if (!state.user) { state.msTimer.stop(); return; } return refreshMsBadge(); }, 120000, true);
  }
  if (links.checksheet) {                                           // việc check sheet cần chú ý (24/11/2026)
    state.csOn = true; state.csTimer = pollLoop(function () { if (!state.user) { state.csTimer.stop(); return; } return refreshCsBadge(); }, 120000, true);
  }
  if (canView(pageById('handover'))) {                              // bản nháp bàn giao ca & cảnh báo AI (06/12/2026)
    state.agentOn = true; state.agentTimer = pollLoop(function () { if (!state.user) { state.agentTimer.stop(); return; } return refreshAgentBadge(); }, 120000, true);
  }
  state.bell = bell;                                                // chuông 🔔 thông báo (19/11/2026): 60 giây/lần
  refreshBell().then(syncPushSub).then(pushNudge).catch(function () { });
  state.bellTimer = pollLoop(function () { if (!state.user) { state.bellTimer.stop(); return; } return refreshBell(); }, 60000);
  csQueueStart(bell);                                               // gửi bù phiếu Check sheet chờ gửi ở MỌI trang (E2.2)
  aiChatInit(shellEl);                                              // nút nổi Hỏi đáp Trợ lý AI (nếu đủ quyền) – giữ mở khi đổi trang

  function route() {
    var parts = location.hash.replace(/^#/, '').split('?'), id = parts[0] || 'overview', params = {};
    (parts[1] || '').split('&').forEach(function (kv) { var a = kv.split('='); if (a[0]) params[decodeURIComponent(a[0])] = decodeURIComponent(a[1] || ''); });
    var p = PAGES.filter(function (x) { return x.id === id && canView(x); })[0] || PAGES.filter(canView)[0] || PAGES.filter(function (x) { return x.id === 'install'; })[0];
    stopPage();
    var hub = hubOf(p.id), ps = hub ? hubPages(hub) : [];
    Object.keys(links).forEach(function (k) { links[k].classList.toggle('on', !!hub && k === hub.id); });
    if (hub) { hubLast[hub.id] = p.id; if (links[hub.id]) links[hub.id].setAttribute('href', '#' + p.id); }
    clear(hubbar); hubbar.style.display = ps.length > 1 ? '' : 'none';
    if (ps.length > 1) {
      var onHub = null;
      ps.forEach(function (x) {
        var a = hubbar.appendChild(h('a', { href: '#' + x.id, class: x.id === p.id ? 'on' : '' }, [tiIcon(x.icon), h('span', { text: x.short && x.title.length > 22 ? x.short : x.title }), badgeEl(x.id)]));
        if (x.id === p.id) onHub = a;
      });
      if (onHub) setTimeout(function () { try { onHub.scrollIntoView({ inline: 'nearest', block: 'nearest' }); } catch (e) { } }, 0);
    }
    Object.keys(tabLinks).forEach(function (k) { tabLinks[k].classList.toggle('on', k === p.id); });
    Object.keys(sheetLinks).forEach(function (k) { sheetLinks[k].classList.toggle('on', k === p.id); });
    shellEl.classList.remove('open'); toggleSheet(false);
    title.textContent = p.title; document.title = p.title + ' – InjectionMES';
    clear(page);
    state.ctx = PageContext();
    try { state.cleanup = p.render(page, params, state.ctx) || null; } catch (e) { fail(e); }
  }
  window.onhashchange = route;
  api('GET', '/api/lookups').then(function (l) { state.lookups = l; applyParamCatalog(l); route(); }, fail);
}

// ------------------------------------------------------------ Tổng quan
function pageOverview(page, params, ctx) {
  var summary = h('div', { class: 'summary ovsum' }), tiles = h('div', { class: 'tiles' }), info = h('div', { class: 'info' });
  // Tab khu (27/11/2026): khu = chữ cái đầu mã máy (A-01 → Khu A, B-03 → Khu B) – chọn máy trên điện thoại đỡ phải cuộn dài. Nhớ khu đã chọn.
  var zoneBar = h('div', { class: 'tabs zonetabs' }), zone = '', rowsData = [];
  try { zone = localStorage.getItem('overviewZone') || ''; } catch (e) { }
  function zoneOf(r) { var m = /^\s*([A-Za-z]+)/.exec(r.MachineCode || ''); return m ? m[1].toUpperCase() : '?'; }
  var zoneKeys = [];
  // Vuốt ngang để đổi tab khu (vuốt trái = khu kế, vuốt phải = khu trước)
  var sx = 0, sy = 0, st0 = 0;
  page.addEventListener('touchstart', function (e) { if (e.touches.length !== 1) { st0 = 0; return; } sx = e.touches[0].clientX; sy = e.touches[0].clientY; st0 = Date.now(); }, { passive: true });
  page.addEventListener('touchend', function (e) {
    if (!st0 || !e.changedTouches.length) return;
    var dx = e.changedTouches[0].clientX - sx, dy = e.changedTouches[0].clientY - sy, i = zoneKeys.indexOf(zone);
    var quick = Date.now() - st0 < 700; st0 = 0;
    if (!quick || Math.abs(dx) < 60 || Math.abs(dx) < Math.abs(dy) * 1.5 || i < 0) return;
    var n = zoneKeys[i + (dx < 0 ? 1 : -1)];
    if (n) setZone(n);
  }, { passive: true });
  var stFilter = null;   // bấm ô tổng Chạy / Dừng / Lỗi / Mất kết nối → chỉ hiện máy trạng thái đó, bấm lại bỏ lọc (10/12/2026)
  function setZone(z) { zone = z; try { localStorage.setItem('overviewZone', z); } catch (e) { } draw(false); }
  page.appendChild(zoneBar); page.appendChild(summary); page.appendChild(tiles); page.appendChild(info);
  function dur(m) {
    if (m === null || m === undefined) return '';
    m = Math.max(0, m);
    return m < 60 ? m + ' phút' : m < 1440 ? Math.floor(m / 60) + ' giờ ' + (m % 60) + ' phút' : Math.floor(m / 1440) + ' ngày ' + Math.floor(m % 1440 / 60) + ' giờ';
  }
  function sbox(title, value, color, tip, sub) {
    var attrs = { class: 'sbox', style: 'border-left-color:' + color };
    if (tip) attrs.title = tip;
    return h('div', attrs, [h('div', { class: 't', text: title }), h('div', { class: 'v', style: 'color:' + color, text: value }), sub ? h('div', { class: 'sub', text: sub }) : null]);
  }
  function shortQty(x) {
    if (x >= 1000000) return num(x / 1000000, 2) + 'tr';
    if (x >= 10000) return num(Math.round(x / 1000), 0) + 'k';
    if (x >= 1000) return num(x / 1000, 1) + 'k';
    return num(x, 0);
  }
  // Thẻ chia đôi Tiến độ ca | PO tuần – tính theo KH ca toàn xưởng, màu theo nhịp như Grafana (10/12/2026)
  function progBox() {
    var sm = planCache.sum || {};
    function half(title, sl, kh, frac, minFrac) {
      var has = kh !== null && kh !== undefined && kh > 0;
      var s = sl || 0, col = 'var(--ink-2)';
      if (has && frac !== null && frac !== undefined && frac >= minFrac) {
        var g = 100 * s / (kh * Math.min(frac, 1));
        col = g >= 90 ? 'var(--run)' : g >= 75 ? 'var(--idle)' : 'var(--alarm)';
      }
      return { col: col, el: h('div', { class: 'half' }, [h('div', { class: 't', text: title }), h('div', { class: 'v', style: 'color:' + col, text: has ? num(100 * s / kh, 0) + '%' : '–' }), has ? h('div', { class: 'sub', text: shortQty(s) + '/' + shortQty(kh) }) : null]) };
    }
    var a = half('Ca', sm.caProd, sm.caPlan, sm.caFrac, 0.02), b = half('PO tuần', sm.wkProd, sm.wkPo, sm.wkFrac, 0.005);
    var tip = 'Tiến độ ca: ' + num(sm.caProd || 0) + ' / ' + num(sm.caPlan || 0) + ' sp (KH ca + KH tự chia từ PO, toàn xưởng) · PO tuần: ' + num(sm.wkProd || 0) + ' / ' + num(sm.wkPo || 0) + ' sp';
    return h('div', { class: 'sbox dual', style: 'border-left-color:' + a.col, title: tip }, [a.el, b.el]);
  }
  function drawZoneBar() {
    var zs = {}, order = [];
    rowsData.forEach(function (r) { var z = zoneOf(r); if (!zs[z]) { zs[z] = { n: 0, bad: 0 }; order.push(z); } zs[z].n++; if (r.Status === 3 || r.Status === 0) zs[z].bad++; });
    order.sort();
    if (zone !== 'ALL' && !zs[zone]) zone = order[0] || 'ALL';   // lần đầu: mở Khu đầu tiên (A)
    zoneKeys = ['ALL'].concat(order);
    clear(zoneBar);
    zoneBar.style.display = order.length > 1 ? '' : 'none';           // chỉ có một khu → không cần tab
    [['ALL', 'Tất cả', rowsData.length, 0]].concat(order.map(function (z) { return [z, 'Khu ' + z, zs[z].n, zs[z].bad]; })).forEach(function (x) {
      zoneBar.appendChild(h('button', { class: x[0] === zone ? 'on' : '', title: x[3] ? x[3] + ' máy đang lỗi / mất kết nối' : '', onclick: function () { setZone(x[0]); } },
        [x[1] + ' (' + x[2] + ')', x[3] ? h('span', { class: 'zbad', text: ' ● ' + x[3] }) : null]));
    });
  }
  var planCache = { ts: 0, elapsed: 0, byMid: {} };
  function loadPlan() {
    var nowMs = Date.now();
    if (nowMs - planCache.ts < 60000) return;
    planCache.ts = nowMs;
    ctx.api('GET', '/api/overview/plan', undefined, 'plan').then(function (p) {
      if (!p) return;
      var byMid = {};
      (p.machines || []).forEach(function (m) { byMid[m.MachineId] = m; });
      planCache.elapsed = p.elapsed || 0;
      planCache.poWeek = p.poWeek || 0; planCache.weekProd = p.weekProd || 0;   // đã SX / PO tuần toàn xưởng (01/12/2026)
      planCache.sum = { caProd: p.caProd, caPlan: p.caPlan, caFrac: p.caFrac, wkProd: p.wkProd, wkPo: p.wkPo, wkFrac: p.wkFrac };   // thẻ Tiến độ ca | PO tuần theo KH ca, khớp Grafana (10/12/2026)
      planCache.byMid = byMid;
      if (rowsData.length && document.body.contains(tiles)) draw(false);
    }, function () { });
  }
  function load() {
    loadPlan();
    return ctx.api('GET', '/api/overview', undefined, 'ov').then(function (all) { rowsData = all; draw(true); }, function (e) { info.textContent = 'Không tải được dữ liệu: ' + e.message; });   // trả Promise: ctx.poll không gọi chồng khi mạng chậm
  }
  // Ô cảnh báo thêm (check sheet, shot khuôn): giữ kết quả lần trước trong xc → vẽ lại ngay cùng ô tổng quan, không biến mất rồi hiện lại khi làm mới
  var xc = { cs: null, ms: null, nr: null, os: null }, nrBusy = false;
  function nrLabel(x) {
    return x.machine + ' · ' + x.name + ' · ' + (x.kind === 'night' ? (x.missing ? 'chưa nhập số ca đêm' : 'chưa chụp ca đêm') : 'thiếu số shot');
  }
  function drawNrFlags() {
    Array.prototype.slice.call(tiles.querySelectorAll('.msflag')).forEach(function (e) {
      if (e.parentNode) e.parentNode.removeChild(e);
    });
    Array.prototype.slice.call(tiles.querySelectorAll('.tile.hasms')).forEach(function (t) {
      t.classList.remove('hasms');
    });
    (xc.nr || []).forEach(function (x) {
      var t = tiles.querySelector('.tile[data-mid="' + x.machineId + '"]'); if (!t) return;
      t.classList.add('hasms');
      t.appendChild(h('a', { class: 'msflag', href: '#moldshot?mold=' + x.moldId, title: nrLabel(x), text: 'Shot', onclick: function (e) { e.stopPropagation(); } }));
    });
  }
  function syncNrFlags() {
    nrBusy = true; drawNrFlags(); nrBusy = false;
    if (nrObs) nrObs.takeRecords();
  }
  function drawNeedRead(list) {
    xc.nr = Array.isArray(list) ? list : [];
    drawExtras();
    syncNrFlags();
  }
  window.__drawNeedRead = drawNeedRead;
  var nrObs = typeof MutationObserver !== 'undefined' ? new MutationObserver(function () {
    if (xc.nr && xc.nr.length && !nrBusy && !tiles.querySelector('.msflag')) syncNrFlags();
  }) : null;
  if (nrObs) nrObs.observe(tiles, { childList: true, subtree: true });
  function drawExtras() {
    Array.prototype.slice.call(summary.querySelectorAll('.xbox')).forEach(function (e) { e.parentNode.removeChild(e); });
    function add(b) { b.classList.add('xbox'); b.style.cursor = 'pointer'; summary.appendChild(b); }
    var c2 = xc.cs, s = xc.ms, nr = xc.nr;
    var nrN = s && s.EntryMolds != null ? s.EntryMolds : (nr ? nr.length : 0);
    if (nrN > 0) {
      var b0 = sbox('Chưa chụp shot', nrN, 'var(--alarm)');
      var tips = (nr || []).map(nrLabel);
      if (s && s.Missing > 0) tips.unshift(s.Missing + ' khuôn có dòng Thiếu số');
      b0.title = tips.join('\n');
      b0.onclick = function () {
        if (nr && nr.length === 1 && nrN <= 1) location.hash = '#moldshot?mold=' + nr[0].moldId;
        else if (s && s.Missing > 0) location.hash = '#moldshot?only=miss&_=' + Date.now();
        else location.hash = '#moldshot';
      };
      add(b0);
    }
    var os = xc.os;
    if (os && os.length > 0) {
      var bos = sbox('Sắp over shot', os.length, 'var(--warn)');
      bos.title = os.map(function (x) {
        return x.machine + ' · ' + x.name + ' · ' + num(x.shots, 0) + '/' + num(x.limit, 0) + ' (' + num(x.pct, 0) + '%)' + (x.est ? ' – ước tính' : '');
      }).join('\n');
      bos.onclick = function () {
        location.hash = os.length === 1 ? '#moldshot?mold=' + os[0].moldId : '#moldshot';
      };
      add(bos);
    }
    if (c2) { var k = (c2.actions || 0) + (c2.late || 0) + (c2.mold || 0); if (k > 0) { var b = sbox('Việc check sheet', k, 'var(--alarm)'); b.title = 'Check sheet cần xử lý: ' + (c2.actions || 0) + ' việc mở, ' + (c2.late || 0) + ' mẫu quá hạn, ' + (c2.mold || 0) + ' máy chưa kiểm sau thay khuôn'; b.onclick = function () { location.hash = '#checksheet?tab=act'; }; add(b); } }
    if (s) {
      // 21/11/2026: bấm → mở Shot khuôn lọc sẵn đúng các khuôn đó; 02/12/2026: Shot chờ duyệt đếm theo khuôn
      var pendM = s.PendingMolds != null ? s.PendingMolds : s.Pending;
      [['Quá hạn PM', s.Overdue, 'var(--alarm)', 'warn', 'Khuôn quá hạn PM'], ['Sắp đến hạn PM', s.Due, 'var(--idle)', 'warn', 'Khuôn sắp đến hạn PM'],
        ['Shot chờ duyệt', pendM, 'var(--idle)', 'pend', 'Khuôn có số đếm chờ xác nhận']]
        .forEach(function (x) { if (x[1] > 0) { var b = sbox(x[0], x[1], x[2]); b.title = x[4] + ' · Bấm để xem danh sách khuôn'; b.onclick = function () { location.hash = '#moldshot?only=' + x[3] + '&_=' + Date.now(); }; add(b); } });
    }
  }
  function draw(fetchExtras) {
    drawZoneBar();
    var rows = rowsData.filter(function (r) { return zone === 'ALL' || zoneOf(r) === zone; });
    {
      var cnt = [0, 0, 0, 0], oeeSum = 0, oeeN = 0, hasW = false, sumPl = 0, sumRun = 0, sumStd = 0, sumRunStd = 0, sumParts = 0, sumRej = 0;
      var elap = planCache.elapsed || 0;
      clear(tiles);
      rows.forEach(function (r) {
        var st = r.Status || 0, S = STATUS[st] || STATUS[0];
        cnt[st]++;
        if (r.OEE !== null && r.OEE !== undefined) { oeeSum += r.OEE; oeeN++; }
        if (r.PlannedSec !== undefined) {
          hasW = true;
          sumPl += r.PlannedSec || 0;
          sumRun += r.RunSec || 0;
          if (r.StdRunSec !== null && r.StdRunSec !== undefined) { sumStd += r.StdRunSec; sumRunStd += r.RunSec || 0; }
          sumParts += r.ShiftParts || 0;
          sumRej += r.RejectParts || 0;
        }
        var mp = planCache.byMid[r.MachineId];
        var planCell;
        if (mp && mp.Capa > 0) {
          var pRatio = (mp.Parts || 0) / mp.Capa;
          var pCol = pRatio >= elap * 0.9 ? 'var(--run)' : 'var(--idle)';
          var pTitle = mp.ItemCode + ' · ' + num(mp.Parts || 0) + ' / ' + num(mp.Capa) + ' sp'
            + (mp.Estimated ? ' (≈ đoán mã)' : '')
            + (mp.InPlan ? '' : ' · ngoài KH ca');
          planCell = h('div', { class: 'cplan', title: (mp.InPlan ? 'Đã SX / KH ca của máy: ' : 'Ca này KHSX không xếp mã ' + mp.ItemCode + ' – so với công suất 1 ca (1 day working ÷ 2): ') + pTitle }, [h('small', null, [mp.InPlan ? 'SX / KH ca ' : h('i', { style: 'color:var(--idle)', text: 'Ngoài KH ca ' }), h('i', { style: 'color:' + pCol, text: num(pRatio * 100, 0) + '%' })]), h('b', null, [h('span', { style: 'color:' + pCol, text: num(mp.Parts || 0) }), ' / ' + num(mp.Capa)])]);   // thực tế / kế hoạch cùng cỡ chữ + % (01/12/2026)
        } else {
          planCell = h('div', { class: 'cplan' }, [h('small', { text: 'SX / KH ca' }), h('b', { text: '–' })]);
        }
        var noteText = st === 3 ? r.AlarmText : st === 0 ? r.LastError : r.ProductName;
        var poShort = mp && mp.PoWeek ? Math.max(0, mp.PoWeek - (mp.WeekProd || 0)) : 0;
        var poTxt = mp && mp.PoWeek ? 'PO tuần ' + num(mp.WeekProd || 0) + '/' + num(mp.PoWeek) + (!mp.InPlan && poShort > 0 ? ' · thiếu ' + num(poShort) : '') : '';   // ngoài KH ca mà PO còn thiếu → vẫn cần SX (01/12/2026)
        var poTitle = poTxt ? mp.ItemCode + ' · đã SX / PO tuần của mã (mọi máy, từ Thứ 7): ' + num(mp.WeekProd || 0) + ' / ' + num(mp.PoWeek) + ' sp' + (noteText ? ' · ' + noteText : '') : '';
        if (poTxt && st !== 3 && st !== 0) noteText = poTxt;
        var noMoldRun = st === 1 && !r.MoldCode;   // máy chạy mà chưa khai báo khuôn → màu riêng (01/12/2026)
        var moldLine = !r.MoldCode ? 'Chưa khai báo khuôn'
          : (r.MoldModel || r.MoldItem ? (r.MoldModel || '') + ' / ' + (r.MoldItem || '') + (r.MoldNo ? ' #' + r.MoldNo : '') : 'Khuôn ' + r.MoldCode)
            ;   // chu kỳ chuẩn đã hiện ở ô Chu kỳ (09/12/2026)
        var cySlow = r.LastCycleSec && r.StdCycleSec && r.LastCycleSec > r.StdCycleSec * (1 + sysv('cycleSlowPct') / 100);
        if (stFilter !== null && st !== stFilter) return;   // ô tổng vẫn đếm đủ, chỉ ẩn thẻ
        var stM = r.StatusMinutes || 0, stCls = st === 2 ? ' idle-y' : st === 3 && stM < 5 ? ' al-new' : '';   // Dừng vàng; Lỗi <5 / 5–30 / ≥30 phút (10/12/2026)
        tiles.appendChild(h('div', { class: 'tile' + (st === 3 && stM >= 30 ? ' al-long' : ''), 'data-mid': r.MachineId, title: 'Bấm để mở Hoạt động máy ' + r.MachineCode + ' (thay khuôn, shot khuôn, lý do dừng…)',
          onclick: function () { location.hash = '#machine?id=' + r.MachineId; } }, [
          h('div', { class: 'top' + stCls, style: stCls ? '' : 'background:' + (noMoldRun ? 'var(--nomold)' : S.color), title: noMoldRun ? 'Máy đang chạy nhưng chưa khai báo khuôn' : '' }, [h('div', { class: 'code', text: r.MachineCode }),
            h('div', { class: 'st' }, [S.text, h('small', { text: dur(r.StatusMinutes) })])]),
          h('div', { class: 'cells' }, [
            planCell,
            h('div', { class: 'ccy', title: 'Chu kỳ thực / chuẩn (giây)' }, [h('small', { text: 'Chu kỳ' }), h('b', null, [h('span', { style: r.LastCycleSec && r.StdCycleSec ? 'color:' + (cySlow ? 'var(--idle)' : 'var(--run)') : '', text: r.LastCycleSec ? num(r.LastCycleSec, 1) : '–' }), r.StdCycleSec ? h('span', { class: 'cstd', text: '/' + num(r.StdCycleSec) }) : ''])]),   // thực màu xanh/cam theo cycleSlowPct (09/12/2026)
            h('div', { class: 'coee' }, [h('small', { text: 'OEE' }), h('b', { text: r.OEE === null || r.OEE === undefined ? '–' : num(r.OEE * 100, 0) + '%' })])]),
          h('div', { class: 'line', title: moldLine + (r.ItemStart ? ' · chạy item từ ' + fmtDT(r.ItemStart) : ''), text: moldLine }),
          h('div', { class: 'line dim', style: st === 3 || st === 0 ? 'color:' + S.color : '', title: poTitle, text: noteText || ' ' })]));
      });
      clear(summary);
      [['Đang chạy', 1, 'var(--run)'], ['Dừng', 2, 'var(--warn)'], ['Lỗi', 3, 'var(--alarm)'], ['Mất kết nối', 0, 'var(--off)']].forEach(function (x) {
        var b = sbox(x[0], cnt[x[1]], x[2], x[0] + ' · Bấm để chỉ hiện các máy này, bấm lại để hiện tất cả');
        b.className += ' flt' + (stFilter === x[1] ? ' on' : ''); b.onclick = function () { stFilter = stFilter === x[1] ? null : x[1]; draw(false); }; summary.appendChild(b);
      });
      var oeeAll = null, wA = null, wP = null, wQ = null;
      if (hasW) {
        if (sumPl > 0) {
          wA = Math.min(1, sumRun / sumPl); wP = sumRunStd > 0 ? Math.min(1, sumStd / sumRunStd) : 1;
          wQ = sumParts > 0 ? Math.min(1, (sumParts - Math.min(sumRej, sumParts)) / sumParts) : 1;
          oeeAll = sumRun === 0 ? 0 : wA * wP * wQ;
        }
      } else if (oeeN) oeeAll = oeeSum / oeeN;
      var oeeSub = wA !== null ? ('TG ' + num(wA * 100, 0) + '% · TN ' + num((wP || 0) * 100, 0) + '%') : '';
      var oeeTip = 'Hiệu suất tổng hợp (OEE) ca hiện tại' + (wA !== null ? ' · HS thời gian ' + num(wA * 100, 1) + '% · HS tính năng ' + num((wP || 0) * 100, 1) + '% · Chất lượng ' + num((wQ || 0) * 100, 1) + '%' : '');
      summary.appendChild(sbox('HS tổng hợp', oeeAll !== null ? num(oeeAll * 100, 1) + '%' : '–', 'var(--accent)', oeeTip, oeeSub));
      summary.appendChild(progBox());
      csTileFlags(tiles, fetchExtras);                              // cờ trên thẻ máy: vẽ ngay từ bộ nhớ đệm, rồi cập nhật (không nhấp nháy mỗi 10 giây)
      drawExtras();
      syncNrFlags();
      if (fetchExtras) {
        if (PAGES.some(function (p) { return p.id === 'checksheet' && canView(p); })) ctx.api('GET', '/api/checksheet/summary', undefined, 'cs').then(function (c2) { xc.cs = c2; drawExtras(); }, function () { });
        if (canView({ id: 'moldshot', level: 0 })) {
          ctx.api('GET', '/api/moldcounter/summary', undefined, 'ms').then(function (s) { xc.ms = s && s[0] || {}; drawExtras(); applyMsBadge(xc.ms); }, function () { });
          ctx.api('GET', '/api/moldcounter/needread', undefined, 'nr').then(function (nr) { drawNeedRead(nr || []); }, function () { });
          ctx.api('GET', '/api/moldcounter/overshot', undefined, 'os').then(function (os) { xc.os = Array.isArray(os) ? os : []; drawExtras(); }, function () { });
        }
      }
      if (!rows.length) tiles.appendChild(h('div', { class: 'empty', text: 'Chưa có máy nào được bật thu thập (Danh mục → Máy → Bật thu thập).' }));
      var now = new Date();
      info.textContent = 'Cập nhật lúc ' + pad(now.getHours()) + ':' + pad(now.getMinutes()) + ':' + pad(now.getSeconds()) + ' · tự làm mới mỗi 10 giây · bấm vào một máy để mở Hoạt động máy (thay khuôn, shot khuôn, lý do dừng, tra cứu thông số)';
    }
  }
  ctx.poll(load, sysv('overviewRefreshSec') * 1000, true);   // gọi ngay + định kỳ; không chồng request, nghỉ khi khóa màn hình, tự dừng khi rời trang
  return function () { if (nrObs) nrObs.disconnect(); delete window.__drawNeedRead; };
}

// ============================================================ Báo lỗi / góp ý (27/11/2026)
/* Mọi người dùng gửi báo lỗi (giao diện, logic, dữ liệu…) kèm ảnh chụp màn hình; Quản trị xác nhận (Duyệt / Từ chối) rồi mới đưa cho Claude sửa:
   Duyệt → máy chủ xuất file BaoLoi\DaDuyet\BL-<Id>.md (+ ảnh) → Claude Code đọc (skill xu-ly-bao-loi). Bảng dbo.BugReport (SQL 49). */
var BUG_KIND = [{ id: 'ui', name: 'Giao diện (hiển thị, bố cục, nút…)' }, { id: 'logic', name: 'Logic / tính toán sai' }, { id: 'data', name: 'Dữ liệu sai / thiếu' }, { id: 'other', name: 'Khác / góp ý' }];
var BUG_ST = { Moi: ['Chờ Quản trị', 'var(--idle)'], DaDuyet: ['Đã duyệt – chờ Claude sửa', 'var(--accent)'], DangSua: ['Đang sửa', 'var(--accent)'], DaSua: ['Đã sửa', 'var(--run)'], TuChoi: ['Từ chối', 'var(--alarm)'] };
var _lastPage = '';                                                 // trang người dùng đứng trước khi mở Báo lỗi → điền sẵn "Trang gặp lỗi"
window.addEventListener('hashchange', function (e) {
  var id = String(e.oldURL || '').split('#')[1] || ''; id = id.split('?')[0];
  if (id && id !== 'bugs') _lastPage = id;
});
/** Chọn ảnh có sẵn (ảnh chụp màn hình) → JPEG thu nhỏ (data URL). */
function pickImage() {
  return new Promise(function (ok) {
    var f = h('input', { type: 'file', accept: 'image/*' });
    f.onchange = function () {
      var file = f.files && f.files[0]; if (!file) return;
      var u = URL.createObjectURL(file), im = new Image();
      im.onload = function () {
        var k = Math.min(1, 1600 / Math.max(im.width, im.height)), cv = document.createElement('canvas');
        cv.width = Math.round(im.width * k); cv.height = Math.round(im.height * k);
        cv.getContext('2d').drawImage(im, 0, 0, cv.width, cv.height); URL.revokeObjectURL(u); ok(cv.toDataURL('image/jpeg', 0.82));
      };
      im.onerror = function () { URL.revokeObjectURL(u); fail(new Error('Không đọc được ảnh này.')); };
      im.src = u;
    };
    f.click();
  });
}
function pageBugs(page) {
  var admin = state.user.level >= 3;
  var et = entryTabs(page, true, admin ? 'Danh sách báo lỗi (tất cả)' : 'Báo lỗi của tôi');
  var kind = sel(BUG_KIND, 'ui'), title = h('input', { type: 'text', maxlength: 200, placeholder: 'Tóm tắt vấn đề (VD: nút Ghi lắp khuôn bị che trên điện thoại)', style: 'width:100%' }),
    detail = h('textarea', { rows: 5, maxlength: 2000, placeholder: 'Mô tả: đang làm gì → thấy gì → mong muốn thế nào. Ghi rõ máy / khuôn / giờ nếu liên quan.', style: 'width:100%' }),
    where = sel([{ id: '', name: '– không rõ –' }].concat(PAGES.filter(function (p) { return !p.hidden && p.id !== 'bugs'; }).map(function (p) { return { id: p.id, name: p.title }; })), _lastPage);
  var photo = null, img = h('img', { alt: '', style: 'display:none;max-width:100%;max-height:220px;border:1px solid var(--line);margin-top:8px' });
  var clearPhotoBtn = btn('Bỏ ảnh', function () { photo = null; img.style.display = 'none'; img.removeAttribute('src'); clearPhotoBtn.style.display = 'none'; });
  clearPhotoBtn.style.display = 'none';
  function setPhoto(d) { photo = d; img.src = d; img.style.display = ''; clearPhotoBtn.style.display = ''; }
  var send = btn('Gửi báo lỗi', function () {
    if (title.value.trim().length < 3) { toast('Nhập tiêu đề (mô tả ngắn vấn đề).', true); title.focus(); return; }
    setBusy(send, true, 'Đang gửi…');
    api('POST', '/api/bugs', { kind: kind.value, title: title.value.trim(), detail: detail.value.trim(), page: where.value, photo: photo,
      device: (navigator.userAgent + ' · màn hình ' + window.innerWidth + 'x' + window.innerHeight).slice(0, 300) }).then(function (r) {
      toast('Đã gửi báo lỗi BL-' + r.id + '. Quản trị sẽ xác nhận trước khi sửa.');
      title.value = ''; detail.value = ''; photo = null; img.style.display = 'none'; img.removeAttribute('src'); clearPhotoBtn.style.display = 'none';
      var was = et.histLoaded(); et.show('hist'); if (was) reload();
    }, fail).then(function () { setBusy(send, false); });
  }, 'primary');
  et.entry.appendChild(h('div', { class: 'bugform', style: 'max-width:720px;display:flex;flex-direction:column;gap:8px' }, [
    h('div', { class: 'bar', style: 'margin:0' }, [].concat(field('Loại', kind), field('Trang gặp lỗi', where))),
    title, detail,
    h('div', { class: 'bar', style: 'margin:0' }, [
      btn('Chụp ảnh', function () { camera({ mode: 'photo' }).then(setPhoto, function (e) { if (e) fail(e); }); }, '', 'camera'),
      btn('Chọn ảnh có sẵn', function () { pickImage().then(setPhoto); }, '', 'photo'),
      clearPhotoBtn]),
    img, h('div', null, send)]));

  function viewPhoto(id) {
    var ov = h('div', { class: 'overlay', onclick: function () { ov.remove(); } }, h('div', { class: 'photoview' }, [
      h('img', { src: '/api/bugs/photo/' + id, alt: 'Ảnh báo lỗi' }), h('div', { class: 'hint', text: 'Bấm để đóng' })]));
    document.body.appendChild(ov);
  }
  function pageName(id) { var p = id && pageById(id); return p ? p.title : (id || ''); }
  function review(r) {
    var st = BUG_ST[r.Status] || [r.Status, 'var(--dim)'], ov, note = h('input', { type: 'text', placeholder: 'Ghi chú / lý do (bắt buộc khi từ chối)', maxlength: 1000, style: 'width:100%' });
    function close() { ov.remove(); }
    function act(a, okMsg) {
      api('POST', '/api/bugs/' + r.Id + '/review', { action: a, note: note.value.trim() }).then(function (x) {
        toast(a === 'approve' ? (x.export ? 'Đã duyệt BL-' + r.Id + ' – file cho Claude: ' + x.export : 'Đã duyệt BL-' + r.Id + ' nhưng chưa ghi được file BaoLoi (xem nhật ký máy chủ) – bấm Duyệt lại để xuất.') : okMsg);
        close(); reload();
      }, fail);
    }
    var foot = [];
    if (admin) {
      if (r.Status === 'Moi') { foot.push(btn('Duyệt', function () { act('approve'); }, 'primary')); foot.push(btn('Từ chối', function () { act('reject', 'Đã từ chối BL-' + r.Id + '.'); }, 'danger')); }
      if (r.Status === 'DaDuyet' || r.Status === 'DangSua') foot.push(btn('Đã sửa xong', function () { act('done', 'Đã đánh dấu BL-' + r.Id + ' sửa xong.'); }, 'primary'));
      if (r.Status !== 'Moi') foot.push(btn('Mở lại (chờ duyệt)', function () { act('reopen', 'Đã mở lại BL-' + r.Id + '.'); }));
    }
    if (admin || (r.Status === 'Moi' && r.CreatedBy === state.user.userName)) foot.push(btn('Xóa', function () {
      confirmDlg('Xóa báo lỗi BL-' + r.Id + '?').then(function (ok) { if (ok) api('DELETE', '/api/bugs/' + r.Id).then(function () { close(); reload(); }, fail); }); }, 'danger'));
    foot.push(btn('Đóng', close));
    ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) close(); } }, h('div', { class: 'dialog' }, [
      h('h3', { text: 'BL-' + r.Id + ' – ' + r.Title }),
      h('div', { class: 'body' }, [
        h('div', { class: 'hint', text: (r.FullName || r.CreatedBy) + ' · ' + fmtDT(r.CreatedAt) + ' · ' + (BUG_KIND.filter(function (k) { return k.id === r.Kind; })[0] || { name: r.Kind }).name + (r.PageId ? ' · trang: ' + pageName(r.PageId) : '') }),
        h('div', { style: 'margin:6px 0;font-weight:700;color:' + st[1], text: st[0] }),
        r.Detail ? h('div', { style: 'white-space:pre-wrap;margin:6px 0', text: r.Detail }) : null,
        r.HasPhoto ? h('img', { src: '/api/bugs/photo/' + r.Id, alt: 'ảnh', style: 'max-width:100%;max-height:45vh;border:1px solid var(--line);cursor:pointer', onclick: function () { viewPhoto(r.Id); } }) : null,
        r.Device ? h('div', { class: 'hint', style: 'margin-top:6px', text: r.Device }) : null,
        r.AdminNote ? h('div', { class: 'hint', text: 'Quản trị (' + (r.ReviewedBy || '') + '): ' + r.AdminNote }) : null,
        r.DoneNote ? h('div', { class: 'hint', text: 'Cách đã sửa: ' + r.DoneNote }) : null,
        admin ? h('div', { style: 'margin-top:8px' }, note) : null]),
      h('div', { class: 'foot' }, foot)]));
    document.body.appendChild(ov);
  }
  var stSel = sel([{ id: '', name: 'Mọi trạng thái' }].concat(Object.keys(BUG_ST).map(function (k) { return { id: k, name: BUG_ST[k][0] }; })), '');
  var cols = [{ key: 'Id', label: 'Mã', fmt: function (v) { return 'BL-' + v; } },
    { key: 'CreatedAt', label: 'Ngày báo', fmt: fmtDT },
    { key: 'FullName', label: 'Người báo', fmt: function (v, r) { return v || r.CreatedBy; } },
    { key: 'Kind', label: 'Loại', fmt: function (v) { return (BUG_KIND.filter(function (k) { return k.id === v; })[0] || { name: v }).name.split(' (')[0]; } },
    { key: 'Title', label: 'Vấn đề', wrap: true },
    { key: 'PageId', label: 'Trang', fmt: pageName },
    { key: 'Status', label: 'Trạng thái', fmt: function (v) { var s = BUG_ST[v] || [v, 'var(--off)']; return h('span', { class: 'badge', style: 'background:' + s[1], text: s[0] }); }, csv: function (v) { return (BUG_ST[v] || [v])[0]; } },
    { key: 'AdminNote', label: 'Ghi chú Quản trị', wrap: true },
    { key: 'HasPhoto', label: 'Ảnh', sort: false, fmt: function (v, r) { return v ? btn('Xem', function (e) { e.stopPropagation(); viewPhoto(r.Id); }) : ''; }, csv: function (v) { return v ? 'có' : ''; } },
    { key: 'Id', label: '', fmt: function (v, r) { return btn(admin ? 'Xử lý' : 'Chi tiết', function () { review(r); }, admin && r.Status === 'Moi' ? 'primary' : ''); }, csv: function () { return ''; } }];
  var reload = listPage(et.hist, { lazy: true, csvName: 'BaoLoi', cols: cols, filters: [].concat(field('Trạng thái', stSel)),
    url: function () { return '/api/bugs?' + qs({ status: stSel.value }); } });
  stSel.addEventListener('change', function () { reload(); });
  et.onHist(reload);
}

// Màn hình kiểu FANUC ROBOSHOT đã tách sang js/fanuc-screen.js

// ------------------------------------------------------------ Tra cứu thông số
function pageLookup(page, params, ctx) {
  var CYCLE = 'Chu kỳ shot (s)', MAXCHART = 8;
  var L = state.lookups, machine = sel(L.machines, params.machine), from = h('input', { type: 'datetime-local', value: localInput(hoursAgo(8)) }),
    to = h('input', { type: 'datetime-local', value: localInput(new Date()) }),
    source = sel([{ id: 'shot', name: 'Theo từng shot' }, { id: 'sample', name: 'Theo thời gian (mẫu mỗi phút)' }]);
  var moldSel = h('select', { title: 'Chọn 1 lần lắp khuôn: Từ – Đến đặt theo thời gian chạy khuôn đó' });
  var bar = h('div', { class: 'bar' }, [].concat(mfield(machine), field('Từ', from), field('Đến', to), field('Theo khuôn', moldSel)));
  function fillMoldSel() {                // các lần lắp khuôn của máy (1 năm gần nhất)
    clear(moldSel).appendChild(h('option', { value: '', text: '(theo Từ / Đến)' }));
    var m = machine.value; if (!m) return;
    ctx.api('GET', '/api/moldchanges?' + qs({ machine: m, from: localInput(hoursAgo(24 * 365)) }), undefined, 'molds').then(function (r) {
      if (machine.value !== m) return;
      r.filter(function (x) { return x.Mold; }).slice(0, 200).forEach(function (x) {
        var name = x.Model || x.Item ? (x.Model || '') + ' / ' + (x.Item || '') + (x.MoldNo ? ' #' + x.MoldNo : '') : x.Mold;
        moldSel.appendChild(h('option', { value: x.StartTime + '|' + (x.EndTime || ''), text: name + ' · ' + fmtDT(x.StartTime).slice(0, 16) + ' → ' + (x.EndTime ? fmtDT(x.EndTime).slice(0, 16) : 'nay') }));
      });
    }, function () { });
  }
  moldSel.addEventListener('change', function () {
    if (!moldSel.value) return;
    var a = moldSel.value.split('|'); from.value = a[0].slice(0, 16); to.value = a[1] ? a[1].slice(0, 16) : localInput(new Date());
    if (checked.size) load();
  });
  var quickBar = h('div', { class: 'lquick' });
  [['1 giờ', 1], ['8 giờ', 8], ['24 giờ', 24], ['7 ngày', 168], ['30 ngày', 720]].forEach(function (q) {
    quickBar.appendChild(btn(q[0], function () { to.value = localInput(new Date()); from.value = localInput(hoursAgo(q[1])); load(); }));
  });
  bar.appendChild(quickBar);
  [].concat(field('Nguồn', source)).forEach(function (e) { bar.appendChild(e); });
  bar.appendChild(btn('Tải dữ liệu', load, 'primary')); bar.appendChild(btn('Xuất CSV', csv));
  page.appendChild(bar);

  var filter = h('input', { type: 'text', placeholder: 'Tìm: tên (có/không dấu) hoặc mã…' }), items = h('div', { class: 'items' }), count = h('div', { class: 'info' });
  var gSel = sel([{ id: '', name: 'Mọi nhóm' }].concat(['Chu kỳ'].concat(PGROUPS).map(function (g) { return { id: g, name: g }; }))),
    kSel = sel([{ id: '', name: 'Mọi loại' }].concat(Object.keys(KINDS).map(function (k) { return { id: k, name: KINDS[k] }; }))),
    onlySel = h('input', { type: 'checkbox' }), chgOnly = h('input', { type: 'checkbox' });
  var plist = h('div', { class: 'plist' }, [h('h4', { text: 'Thông số (đánh dấu để xem)' }), filter, h('div', { class: 'pfil' }, [gSel, kSel]),
    h('label', { class: 'onlysel' }, [onlySel, ' Chỉ hiện thông số đã chọn']), items, count,
    h('div', { class: 'pfil' }, [btn('Chọn hết (đang lọc)', function () { all.forEach(function (p) { if (passes(p)) checked.add(p.name); }); refilter(); }),
      btn('Bỏ chọn tất cả', function () { checked.clear(); refilter(); })])]);
  /** Thông số có qua bộ lọc bên trái không (chữ tìm, nhóm, loại, chỉ đã chọn) – dùng cho danh sách và bảng Giá trị hiện tại. */
  function passes(p) {
    var f = fold(filter.value.trim());
    return (!f || p.key.indexOf(f) >= 0) && (!gSel.value || p.group === gSel.value) && (!kSel.value || p.kind === kSel.value) && (!onlySel.checked || checked.has(p.name));
  }
  function filtering() { return !!(filter.value.trim() || gSel.value || kSel.value || onlySel.checked); }
  function refilter() { fill(); if (tab === 'current') show(); }
  var tabs = h('div', { class: 'tabs' }), view = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }), info = h('div', { class: 'info' });
  page.appendChild(h('div', { class: 'lookup' }, [plist, h('div', { style: 'flex:1;min-width:0;min-height:0;display:flex;flex-direction:column' }, [tabs, view, info])]));

  var all = [], checked = new Set(), data = null, tab = 'chart', current = [], fanucTab = 'inject', fx = { loaded: false };
  function loadFx() {                 // dữ liệu thêm cho màn hình kiểu FANUC: trạng thái, shot gần nhất, thay đổi 24 giờ
    var m = machine.value; if (!m) return;
    fx.loaded = true;
    Promise.all([ctx.api('GET', '/api/overview?' + qs({ machine: m }), undefined, 'fx0'), ctx.api('GET', '/api/shots/recent?' + qs({ machine: m, n: 30 }), undefined, 'fx1'),
      ctx.api('GET', '/api/params/changes?' + qs({ machine: m, from: localInput(hoursAgo(24)), to: localInput(new Date(Date.now() + 60000)) }), undefined, 'fx2')]).then(function (r) {
      if (machine.value !== m) return;
      fx.live = r[0].filter(function (x) { return String(x.MachineId) === m; })[0] || {}; fx.shots = r[1]; fx.changes = r[2];
      if (tab === 'current') show();
    }, function (e) { fx.loaded = false; fail(e); });
  }
  function refreshCurrent() {         // tự làm mới mỗi 15 giây khi đang xem Giá trị hiện tại
    if (tab !== 'current' || !machine.value || document.hidden) return;
    var m0 = machine.value; return ctx.api('GET', '/api/params/list?machine=' + m0, undefined, 'cur').then(function (rows) { if (machine.value !== m0) return; current = rows; fx.loaded = false; show(); }, function () { });
  }
  ctx.poll(refreshCurrent, 15000);
  var TABS = [['chart', 'Biểu đồ'], ['table', 'Bảng dữ liệu'], ['stats', 'Thống kê'], ['current', 'Giá trị hiện tại (mọi thông số)']];
  TABS.forEach(function (t) { tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], onclick: function () { tab = t[0]; show(); } })); });

  function fill() {
    var lastG = null, shown = 0;
    clear(items);
    all.forEach(function (p) {
      if (!passes(p)) return;
      shown++;
      if (p.group !== lastG) { lastG = p.group; items.appendChild(h('div', { class: 'grp', text: p.group })); }
      items.appendChild(h('label', { title: 'Mã: ' + p.name }, [h('input', { type: 'checkbox', checked: checked.has(p.name), onchange: function (e) {
        if (e.target.checked) checked.add(p.name); else checked.delete(p.name);
        count.textContent = 'Đã chọn ' + checked.size + ' / ' + all.length + ' thông số';
      } }), h('span', { text: p.label }), h('span', { class: 'k', text: KINDS[p.kind] || '' })]));
    });
    count.textContent = (filtering() ? 'Đang hiện ' + shown + ' · ' : '') + 'Đã chọn ' + checked.size + ' / ' + all.length + ' thông số';
  }
  filter.addEventListener('input', refilter); gSel.addEventListener('change', refilter); kSel.addEventListener('change', refilter); onlySel.addEventListener('change', refilter);
  chgOnly.addEventListener('change', function () { show(); });

  function machineChanged() {
    if (!machine.value) return;
    fx = { loaded: false };
    var m0 = machine.value;                                       // đổi máy nhanh: bỏ kết quả của máy trước (24/11/2026)
    ctx.api('GET', '/api/params/list?machine=' + m0, undefined, 'plist').then(function (rows) {
      if (machine.value !== m0) return;
      current = rows;
      all = [{ name: CYCLE, kind: 'Process', label: CYCLE, group: 'Chu kỳ', o: -1 }].concat(rows.map(function (r) {
        var pi = pInfo(r.name); return { name: r.name, kind: r.kind, label: pi.l, group: pi.g, o: pi.gi * 10000 + pi.o };
      })).sort(function (a, b) { return a.o - b.o || (a.name < b.name ? -1 : 1); });
      all.forEach(function (p) { p.key = fold(p.label + ' ' + p.name + ' ' + p.group); });
      var names = new Set(all.map(function (p) { return p.name; }));
      checked.forEach(function (n) { if (!names.has(n)) checked.delete(n); });
      fill(); data = null; fillMoldSel();
      if (checked.size) load(); else show();
    }, fail);
  }
  machine.addEventListener('change', machineChanged);

  function load() {
    if (!machine.value) { toast('Chọn máy.', true); return; }
    if (!checked.size) { toast('Đánh dấu ít nhất một thông số trong danh sách.', true); return; }
    var names = all.filter(function (p) { return checked.has(p.name); }).map(function (p) { return p.name; });
    info.textContent = 'Đang tải…';
    ctx.api('GET', '/api/params/series?' + qs({ machine: machine.value, from: from.value, to: to.value, source: source.value, names: names.join('|') }), undefined, 'series').then(function (d) {   // đổi khoảng thời gian nhanh: request cũ bị hủy, chỉ hiện kết quả mới nhất
      var byName = {}; d.series.forEach(function (s) { byName[s.name] = s; });
      d.series = names.map(function (n) { return byName[n]; }).filter(Boolean);
      d.series.forEach(function (s) { s.tag = s.name; if (s.name !== CYCLE) s.name = pLabel(s.name); });
      data = d; show();
    }, function (e) { info.textContent = ''; fail(e); });
  }

  function rowsOf(d) {            // gộp các chuỗi theo mốc thời gian; thông số cài đặt được điền giá trị đang giữ
    var map = new Map();
    d.series.forEach(function (s, i) { s.points.forEach(function (p) { var r = map.get(p[0]); if (!r) map.set(p[0], r = { t: p[0] }); r['c' + i] = p[1]; }); });
    var rows = Array.from(map.values()).sort(function (a, b) { return a.t - b.t; });
    d.series.forEach(function (s, i) { if (!s.step) return; var last; rows.forEach(function (r) { if (r['c' + i] !== undefined) last = r['c' + i]; else if (last !== undefined) r['c' + i] = last; }); });
    return rows;
  }
  function colsOf(d) {
    return [{ key: 't', label: 'Thời gian', fmt: function (v) { return msFmt(v, 'full'); }, csv: function (v) { return msFmt(v, 'full'); } }]
      .concat(d.series.map(function (s, i) { return { key: 'c' + i, label: s.name, num: true, pv: true, pn: s.tag }; }));
  }
  function csv() { if (!data) { toast('Chưa có dữ liệu để xuất.', true); return; } exportCsv('ThongSo_' + machine.options[machine.selectedIndex].text, rowsOf(data), colsOf(data)); }

  function show() {
    tabs.querySelectorAll('button').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-id') === tab); });
    clear(view); info.textContent = '';
    var hidePlist = tab === 'current' && fanucTab !== 'all' && (isSumiSet(current) || isFanucSet(current));
    plist.style.display = hidePlist ? 'none' : '';
    if (tab === 'current' && fanucTab !== 'all' && isSumiSet(current)) {          // máy Sumitomo – giao diện kiểu Z-INJ / TEMP / CLAMP (27/11/2026)
      view.appendChild(h('div', { class: 'fscroll' }, sumiScreen({ cur: current, live: fx.live, shots: fx.shots, changes: fx.changes, tab: fanucTab },
        function (t) { fanucTab = t; show(); })));
      if (!fx.loaded) loadFx();
      return;
    }
    if (tab === 'current' && fanucTab !== 'all' && isFanucSet(current)) {
      view.appendChild(h('div', { class: 'fscroll' }, fanucScreen({ cur: current, live: fx.live, shots: fx.shots, changes: fx.changes, tab: fanucTab },
        function (t) { fanucTab = t; show(); })));
      if (!fx.loaded) loadFx();
      return;
    }
    if (tab === 'current') {
      if (isFanucSet(current)) view.appendChild(h('div', { class: 'bar' }, [btn('← Màn hình kiểu máy FANUC', function () { fanucTab = 'inject'; show(); }, 'primary')]));
      else if (isSumiSet(current)) view.appendChild(h('div', { class: 'bar' }, [btn('← Màn hình kiểu máy SUMITOMO', function () { fanucTab = 'zinj'; show(); }, 'primary')]));
      var curRows = current.map(function (r) { var pi = pInfo(r.name); return { name: r.name, label: pi.l, group: pi.g, kind: r.kind, value: r.value, updatedAt: r.updatedAt, _o: pi.gi * 10000 + pi.o }; })
        .sort(function (a, b) { return a._o - b._o || (a.name < b.name ? -1 : 1); });
      var pm = {}; all.forEach(function (p) { pm[p.name] = p; });
      var nAll = curRows.length; curRows = curRows.filter(function (r) { return !pm[r.name] || passes(pm[r.name]); });
      if (filtering()) info.textContent = 'Đang lọc: ' + curRows.length + ' / ' + nAll + ' thông số';
      view.appendChild(grid(curRows, [{ key: 'group', label: 'Nhóm' }, { key: 'label', label: 'Thông số' }, { key: 'kind', label: 'Loại', fmt: function (v) { return KINDS[v] || v; } },
        { key: 'value', label: 'Giá trị', num: true, pv: true }, { key: 'updatedAt', label: 'Cập nhật lúc', fmt: fmtDT }],
        { empty: 'Máy này chưa có thông số nào (dịch vụ thu thập chưa đọc được máy).' }));
      return;
    }
    if (!data) { view.appendChild(h('div', { class: 'tablewrap' }, h('div', { class: 'empty', text: 'Chọn máy, đánh dấu thông số rồi bấm Tải dữ liệu.' }))); return; }
    var empty = data.series.filter(function (s) { return !s.points.length; }).map(function (s) { return s.name; });
    var notes = [];
    if (tab === 'chart') {
      var box = h('div', { class: 'chartbox' }); view.appendChild(box);
      chart(box, data.series.slice(0, MAXCHART), data.from, data.to);
      if (data.series.length > MAXCHART) notes.push('biểu đồ vẽ ' + MAXCHART + ' thông số đầu, bảng có đủ ' + data.series.length);
      notes.push('rê chuột trên biểu đồ để xem giá trị');
    } else if (tab === 'table') {
      var rows = rowsOf(data), nRows = rows.length;
      if (chgOnly.checked) rows = rows.filter(function (r, i, a) { return !i || data.series.some(function (s, k) { return r['c' + k] !== a[i - 1]['c' + k]; }); });
      rows.reverse();
      var g = grid(rows, colsOf(data));
      view.appendChild(h('div', { class: 'bar' }, [h('label', null, [chgOnly, ' Chỉ hiện dòng có giá trị thay đổi so với dòng trước']),
        chgOnly.checked ? h('span', { class: 'hint', text: rows.length + ' / ' + nRows + ' dòng' }) : null]));
      view.appendChild(g); notes.push(rows.length.toLocaleString('vi-VN') + ' dòng'); if (g.note) notes.push(g.note);
    } else {
      var stats = data.series.map(function (s) {
        var v = s.points.map(function (p) { return p[1]; }), n = v.length; if (!n) return { name: s.name, n: 0 };
        var sum = v.reduce(function (a, b) { return a + b; }, 0), avg = sum / n, sd = Math.sqrt(v.reduce(function (a, b) { return a + (b - avg) * (b - avg); }, 0) / n);
        var mn = Math.min.apply(null, v.length > 50000 ? v.slice(0, 50000) : v), mx = Math.max.apply(null, v.length > 50000 ? v.slice(0, 50000) : v);
        if (v.length > 50000) v.forEach(function (x) { if (x < mn) mn = x; if (x > mx) mx = x; });
        return { name: s.name, tag: s.tag, kind: s.kind, n: s.step ? n - 1 : n, min: mn, avg: s.step ? null : avg, max: mx, range: mx - mn, sd: s.step ? null : sd, first: v[0], last: v[n - 1] };
      });
      view.appendChild(grid(stats, [{ key: 'name', label: 'Thông số' }, { key: 'kind', label: 'Loại', fmt: function (v) { return KINDS[v] || ''; } },
        { key: 'n', label: 'Số điểm / số lần đổi', num: true }, { key: 'min', label: 'Nhỏ nhất', num: true, pv: true }, { key: 'avg', label: 'Trung bình', num: true },
        { key: 'max', label: 'Lớn nhất', num: true, pv: true }, { key: 'range', label: 'Biên độ', num: true, pv: true }, { key: 'sd', label: 'Độ lệch chuẩn', num: true },
        { key: 'first', label: 'Giá trị đầu', num: true, pv: true }, { key: 'last', label: 'Giá trị cuối', num: true, pv: true }]));
    }
    if (empty.length) notes.push('không có dữ liệu: ' + empty.slice(0, 5).join(', ') + (empty.length > 5 ? '…' : ''));
    if (data.truncated) notes.push('DỮ LIỆU BỊ CẮT ở 400.000 giá trị – thu hẹp khoảng thời gian');
    info.textContent = notes.join(' · ');
  }
  show(); machineChanged();
}

// ------------------------------------------------------------ Thay đổi thông số
function pageChanges(page, params, ctx) {
  var L = state.lookups, tab = 'history', tabs = h('div', { class: 'tabs' }), body = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
  [['history', 'Lịch sử thay đổi'], ['at', 'Bộ thông số cài đặt tại một thời điểm']].forEach(function (t) {
    tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], onclick: function () { tab = t[0]; show(); } }));
  });
  page.appendChild(tabs); page.appendChild(body);

  function history() {
    var machine = sel(L.machines, null, true), from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }), to = h('input', { type: 'date', value: dateInput(new Date()) }),
      q = h('input', { type: 'text', placeholder: 'vd. áp giữ, tốc độ phun' }), out = h('div', { class: 'split' }), info = h('div', { class: 'info' }), rows = [];
    var cols = [{ key: 'Ts', label: 'Thời gian', fmt: fmtDT }, { key: 'Machine', label: 'Máy' }, { key: 'ParamName', label: 'Thông số', fmt: function (v) { return pLabel(v); }, csv: function (v) { return pLabel(v); }, sortBy: function (v) { return pLabel(v); } },
      { key: 'OldValue', pv: true, label: 'Giá trị cũ', num: true }, { key: 'NewValue', pv: true, label: 'Giá trị mới', num: true },
      { key: 'Delta', pv: true, label: 'Chênh lệch', num: true, cls: function (v) { return v > 0 ? 'pos' : v < 0 ? 'neg' : ''; } }, { key: 'Mold', label: 'Khuôn lúc đó' }];
    function load() {
      var qq = fold(q.value.trim()), names = qq ? Object.keys(PLABELS).filter(function (n) { return fold(PLABELS[n][1] + ' ' + n).indexOf(qq) >= 0; }).join('|') : '';
      ctx.api('GET', '/api/params/changes?' + qs({ machine: machine.value, from: from.value + 'T00:00', to: to.value + 'T23:59:59', q: names ? '' : q.value.trim(), names: names }), undefined, 'chg').then(function (r) {
        rows = r; clear(out);
        var by = {}; rows.forEach(function (x) { var b = by[x.ParamName] || (by[x.ParamName] = { name: x.ParamName, n: 0, last: x.Ts }); b.n++; if (x.Ts > b.last) b.last = x.Ts; });
        var sum = Object.keys(by).map(function (k) { return by[k]; }).sort(function (a, b) { return b.n - a.n; });
        var g = grid(rows, cols, { empty: 'Không có thay đổi nào trong khoảng thời gian này.' });
        out.appendChild(h('div', { class: 'grow' }, g));
        out.appendChild(h('div', { class: 'sidecol' }, [h('h4', { text: 'Số lần thay đổi theo thông số' }),
          grid(sum, [{ key: 'name', label: 'Thông số', fmt: function (v) { return pLabel(v); }, sortBy: function (v) { return pLabel(v); } }, { key: 'n', label: 'Số lần', num: true }, { key: 'last', label: 'Lần gần nhất', fmt: function (v) { return fmtDT(v).slice(0, 16); } }])]));
        info.textContent = rows.length.toLocaleString('vi-VN') + ' lần thay đổi' + (rows.length >= 20000 ? ' (đã cắt ở 20.000 dòng)' : '') + (g.note ? ' · ' + g.note : '')
          + ' · chỉ thông số loại Cài đặt (Kind = Setpoint) được theo dõi thay đổi';
      }, fail);
    }
    body.appendChild(h('div', { class: 'bar' }, [].concat(mfield(machine), field('Từ ngày', from), field('Đến ngày', to), field('Thông số chứa', q),
      [btn('Tải', load, 'primary'), btn('Xuất CSV', function () { exportCsv('ThayDoiThongSo', rows, cols); }), dateChips(from, to, load)])));
    body.appendChild(out); body.appendChild(info);
    load();
  }

  function at() {
    var machine = sel(L.machines), t = h('input', { type: 'datetime-local', value: localInput(new Date()) }), only = h('input', { type: 'checkbox' }),
      out = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }), info = h('div', { class: 'info' }), rows = [];
    var cols = [{ key: 'Group', label: 'Nhóm' }, { key: 'Label', label: 'Thông số' }, { key: 'ValueAt', pv: true, label: 'Giá trị tại thời điểm', num: true }, { key: 'ValueNow', pv: true, label: 'Giá trị hiện tại', num: true },
      { key: 'LastChange', label: 'Lần đổi gần nhất trước đó', fmt: fmtDT }, { key: 'Differs', label: 'Khác hiện tại', fmt: function (v) { return v ? '●' : ''; }, csv: function (v) { return v ? 'x' : ''; } }];
    function show2() {
      var r = only.checked ? rows.filter(function (x) { return x.Differs; }) : rows;
      clear(out).appendChild(grid(r, cols, { rowClass: function (x) { return x.Differs ? 'mark' : ''; },
        empty: rows.length ? 'Không có thông số nào khác hiện tại.' : 'Máy này chưa có thông số cài đặt nào được theo dõi.' }));
      info.textContent = rows.length + ' thông số cài đặt · ' + rows.filter(function (x) { return x.Differs; }).length + ' thông số khác giá trị hiện tại (tô vàng)';
    }
    function load() { if (!machine.value) return; ctx.api('GET', '/api/params/at?' + qs({ machine: machine.value, t: t.value }), undefined, 'at').then(function (r) { rows = withLabels(r); show2(); }, fail); }
    only.addEventListener('change', show2);
    body.appendChild(h('div', { class: 'bar' }, [].concat(mfield(machine), field('Tại thời điểm', t),
      [btn('Xem', load, 'primary'), h('label', null, [only, ' Chỉ hiện thông số khác hiện tại']),
       btn('Xuất CSV', function () { exportCsv('ThongSoCaiDat_' + machine.options[machine.selectedIndex].text, rows, cols); })])));
    body.appendChild(out); body.appendChild(info);
    load();
  }
  function show() {
    tabs.querySelectorAll('button').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-id') === tab); });
    clear(body); if (tab === 'history') history(); else at();
  }
  show();
}

// ------------------------------------------------------------ Điều kiện đúc theo khuôn + máy (18/11/2026)
var PGROUPS = ['Phun', 'Giữ áp', 'Lấy nhựa / làm nguội', 'Nhiệt độ', 'Khuôn / kẹp', 'Đẩy', 'Khác'];
var PLABELS = (function () {
  var m = {}, i;
  function a(g, n, l) { m[n] = [g, l]; }
  a(0, 'InjAccel', 'Gia tốc phun user (mm/s²)'); a(0, 'InjAccelMode', 'Chế độ gia tốc phun'); a(0, 'InjSteps', 'Số bước phun'); a(0, 'SwitchMode', 'Chế độ chuyển V-P');
  for (i = 1; i <= 10; i++) a(0, 'InjSpeed' + i, 'Tốc độ phun ' + i);
  for (i = 1; i <= 9; i++) a(0, 'InjPos' + i, 'Vị trí đổi tốc độ phun ' + i);
  a(0, 'VPPos', 'Vị trí chuyển V-P'); a(0, 'InjPressMax', 'Áp phun tối đa'); a(0, 'InjTimeMax', 'Thời gian phun tối đa'); a(0, 'HoldSpeedMax', 'Tốc độ giữ áp tối đa');
  a(1, 'HoldSteps', 'Số bước giữ áp');
  for (i = 1; i <= 6; i++) { a(1, 'HoldPress' + i, 'Áp giữ ' + i); a(1, 'HoldTime' + i, 'Thời gian giữ áp ' + i); }
  a(2, 'PreRecPress', 'Áp trước lấy nhựa'); a(2, 'PreRecTime', 'Thời gian trước lấy nhựa'); a(2, 'RecSteps', 'Số bước lấy nhựa'); a(2, 'RecOnOff', 'Lấy nhựa bật/tắt');
  for (i = 1; i <= 6; i++) { a(2, 'BackPress' + i, 'Áp lưng ' + i); a(2, 'ScrewRpm' + i, 'Tốc độ trục vít ' + i); }
  for (i = 1; i <= 5; i++) a(2, 'RecPos' + i, 'Vị trí lấy nhựa ' + i);
  a(2, 'RecSwitchPos', 'Vị trí chuyển lấy nhựa'); a(2, 'RecStroke', 'Hành trình lấy nhựa'); a(2, 'Decompress', 'Hút lui'); a(2, 'DecompSpeed', 'Tốc độ hút lui');
  a(2, 'ManRecPos', 'Vị trí lấy nhựa (tay)'); a(2, 'ManBackPress', 'Áp lưng (tay)'); a(2, 'ManScrewRpm', 'Tốc độ trục vít (tay)'); a(2, 'CoolTime', 'Thời gian làm nguội');
  a(3, 'TempNozzle', 'Nhiệt độ vòi phun'); a(3, 'TempN1', 'Nhiệt độ xi lanh N1'); a(3, 'TempN2', 'Nhiệt độ xi lanh N2'); a(3, 'TempN3', 'Nhiệt độ xi lanh N3'); a(3, 'TempHopper', 'Nhiệt độ họng liệu');
  a(4, 'ClampForce', 'Lực kẹp (Ton)'); a(4, 'MoldOpenDelay', 'Trễ mở khuôn'); a(4, 'MoldProtectTime', 'Thời gian bảo vệ khuôn'); a(4, 'MoldClosePos1', 'Vị trí đóng khuôn 1');
  a(4, 'MoldProtectPos', 'Vị trí bảo vệ khuôn'); a(4, 'MoldTouchPos', 'Vị trí chạm khuôn'); a(4, 'MoldOpenPos1', 'Vị trí mở khuôn 1'); a(4, 'MoldOpenPos2', 'Vị trí mở khuôn 2');
  a(4, 'MoldOpenPos3', 'Vị trí mở khuôn 3'); a(4, 'MoldOpenFull', 'Vị trí mở hết');
  a(5, 'EjectFwdTime', 'Đẩy – đợi tiến'); a(5, 'EjectDelay', 'Đẩy – trễ'); a(5, 'EjectRetWait', 'Đẩy – đợi lùi');
  // địa chỉ mới 18/11/2026
  a(0, 'InjPAlarmMode', 'Lỗi áp phun – chế độ (2 bật, 0 tắt)'); a(0, 'InjPressAlarm', 'Lỗi áp phun – cài đặt'); a(1, 'InjDelay', 'Dừng trước phun');
  a(3, 'HeatScrewOn', 'Nhiệt trục vít bật/tắt (1 bật)'); a(3, 'HeatSyncMode', 'Điều khiển nhiệt đồng bộ (0/1/11/21)'); a(3, 'HeatNozzleOn', 'Nhiệt vòi phun bật/tắt (3 bật, 2 tắt)');
  a(3, 'HeatN1On', 'Nhiệt N1 bật/tắt (3 bật, 2 tắt)'); a(3, 'HeatN2On', 'Nhiệt N2 bật/tắt (3 bật, 2 tắt)'); a(3, 'HeatN3On', 'Nhiệt N3 bật/tắt (3 bật, 2 tắt)'); a(3, 'HeatHopperOn', 'Nhiệt họng liệu bật/tắt (3 bật, 2 tắt)');
  a(4, 'MoldCloseSteps', 'Số bước đóng khuôn'); a(4, 'MoldOpenSteps', 'Số bước mở khuôn');
  a(5, 'EjectMode', 'Chế độ đẩy (0 tắt,1 1 bước,2–4 2 bước A–C,98 2 bước D)'); a(5, 'EjectStartMode', 'Bắt đầu đẩy (6 mở hết, 4 cài đặt)'); a(5, 'EjectStartPos', 'Vị trí bắt đầu đẩy');
  a(5, 'EjectForceMax', 'Lực đẩy MAX % (D3068)'); a(5, 'EjectForceMax2', 'Lực đẩy MAX % (D3070)');
  a(6, 'ShotCount', 'Bộ đếm shot của máy');
  // máy SUMITOMO (iii-System, 26/11/2026): giá trị ĐO THỰC TẾ mỗi shot – nghĩa còn suy luận, xem TaiLieu\Sumitomo_iii.md
  a(6, 'CycleTime_s', 'Chu kỳ (s)'); a(0, 'InjTime_s', 'Thời gian phun (s)'); a(2, 'ChargeTime_s', 'Thời gian định lượng (s)'); a(0, 'VpTime_s', 'Thời gian tới chuyển V-P (s)');
  a(6, 'T307_s', 'T307 (s, chưa rõ)'); a(0, 'Cushion_mm', 'Đệm nhỏ nhất (mm)'); a(1, 'CushionEnd_mm', 'Đệm cuối giữ áp (mm)'); a(2, 'ChargeEnd_mm', 'Vị trí kết thúc định lượng (mm)');
  a(4, 'S301_mm', 'S301 (mm, chưa rõ)'); a(0, 'InjPressPeak', 'Áp phun đỉnh');
  a(3, 'TempH301', 'Nhiệt H301 (sau, gần phễu)'); a(3, 'TempH302', 'Nhiệt H302'); a(3, 'TempH304', 'Nhiệt H304'); a(3, 'TempH305', 'Nhiệt H305 (trước, gần đầu phun)');
  a(3, 'TempH306', 'Nhiệt H306'); a(3, 'TempH307', 'Nhiệt H307 (họng liệu / dầu?)'); a(6, 'III1', 'Cờ iii 1'); a(6, 'III2', 'Cờ iii 2'); a(6, 'III3', 'Cờ iii 3');
  return m;
})();
var PORDER = (function () { var o = {}, k = 0; Object.keys(PLABELS).forEach(function (n) { o[n] = k++; }); return o; })();
/** 26/11/2026: tên / nhóm thông số sửa ở Danh mục → Tên thông số / Nhóm thông số (lookups.paramLabels); danh mục trống = danh sách có sẵn ở trên. */
function applyParamCatalog(l) {
  if (!l || !l.paramLabels || !l.paramLabels.length) return;
  var gs = (l.paramGroups || []).slice().sort(function (a, b) { return a.o - b.o; }).map(function (g) { return g.name; });
  l.paramLabels.forEach(function (x) { if (gs.indexOf(x.g) < 0) gs.push(x.g); });
  if (gs.indexOf('Khác') < 0) gs.push('Khác');
  var m = {}, o = {};
  l.paramLabels.slice().sort(function (a, b) { return a.o - b.o || (a.n < b.n ? -1 : 1); }).forEach(function (x, i) { m[x.n] = [gs.indexOf(x.g), x.l]; o[x.n] = i; });
  PGROUPS = gs; PLABELS = m; PORDER = o;
}
function pLabel(n) { var x = PLABELS[n]; return x ? x[1] : n; }
function pInfo(n) { var x = PLABELS[n]; return x ? { g: PGROUPS[x[0]], gi: x[0], l: x[1], o: PORDER[n] } : { g: 'Khác', gi: Math.max(0, PGROUPS.indexOf('Khác')), l: n, o: 9999 }; }
/** Thêm Nhóm / Tên thông số và sắp theo nhóm như màn hình máy. */
function withLabels(rows) {
  rows.forEach(function (r) { var p = pInfo(r.ParamName); r.Group = p.g; r.Label = p.l; r._o = p.gi * 10000 + p.o; });
  return rows.sort(function (a, b) { return a._o - b._o || (a.ParamName < b.ParamName ? -1 : 1); });
}
function sameVal(a, b, name) {
  var na = a === null || a === undefined, nb = b === null || b === undefined;
  if (na || nb) return na === nb;
  if (pDec(name) === 0) return Math.round(a) === Math.round(b);     // áp suất / % so theo số nguyên
  return Math.abs(a - b) <= 1e-6;
}
var CSRC = { MOUNT: 'Lắp khuôn (tự động)', CHANGE: 'Đổi thông số (tự động)', MANUAL: 'Lưu tay' };

function pageCond(page, params, ctx) {
  var L = state.lookups, canSave = canCreate('cond'), eng = canEdit('cond'), tab = params.tab || 'check';
  var tabs = h('div', { class: 'tabs' }), body = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
  [['check', 'Hiện tại so với chuẩn'], ['mold', 'Điều kiện đúc theo khuôn'], ['changes', 'Lịch sử thay đổi theo khuôn / máy']].forEach(function (t) {
    tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], onclick: function () { tab = t[0]; show(); } }));
  });
  page.appendChild(tabs); page.appendChild(body);
  var goMold = null, goMachine = null;           // chuyển sang tab "theo khuôn" với khuôn / máy đã chọn

  var lblCols = [{ key: 'Group', label: 'Nhóm' }, { key: 'Label', label: 'Thông số' }];
  function diffCls(a, b) { return function (v, r) { return sameVal(r[a], r[b], r.ParamName) ? '' : 'warn'; }; }

  function saveDialog(machineId, machineName, after) {
    var flds = [{ name: 'note', label: 'Ghi chú', value: '' }];
    if (eng) flds.push({ name: 'std', label: 'Đặt làm điều kiện CHUẨN', type: 'bool', value: false });
    dialog('Lưu điều kiện đúc – máy ' + machineName, flds,
      function (v) {
        return api('POST', '/api/cond/snapshot', { machineId: machineId, note: v.note, std: eng ? v.std : false }).then(function (r) {
          toast('Đã lưu phiên bản #' + r.id + (eng && v.std ? ' và đặt làm chuẩn.' : '.')); if (after) after(r.id);
        });
      }, { okText: 'Lưu' });
  }

  // ---------------------------------------------------------------- tab 1: hiện tại so với chuẩn
  function check() {
    var top = h('div', { style: 'flex:0 0 auto;max-height:38%;display:flex;flex-direction:column;min-height:120px' }),
      det = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0;margin-top:8px' }), info = h('div', { class: 'info' }), cur = null;
    var cols = [{ key: 'Machine', label: 'Máy' }, { key: 'Mold', label: 'Khuôn đang lắp' }, { key: 'MountStart', label: 'Lắp từ', fmt: fmtDT },
      { key: 'StdTs', label: 'Điều kiện chuẩn', fmt: function (v) { return v ? 'có (lưu ' + fmtDT(v).slice(0, 16) + ')' : 'chưa có'; }, cls: function (v) { return v ? '' : 'warn'; } },
      { key: 'Versions', label: 'Số phiên bản', num: true },
      { key: 'DiffCount', label: 'Lệch chuẩn', fmt: function (v, r) { return !r.StdId ? '' : v ? h('span', { class: 'badge', style: 'background:var(--alarm)', text: v + ' thông số' }) : h('span', { class: 'badge', style: 'background:var(--run)', text: 'khớp' }); },
        csv: function (v, r) { return r.StdId ? v : ''; } },
      { key: 'ParamsAt', label: 'Thông số đọc lúc', fmt: fmtDT }];
    function detail(r) {
      cur = r; clear(det);
      ctx.api('GET', '/api/cond/checkmachine?' + qs({ machine: r.MachineId, std: r.StdId, last: r.LastId }), undefined, 'cm').then(function (rows) {
        withLabels(rows);
        var only = h('input', { type: 'checkbox', checked: !!r.StdId }), out = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
        var dc = lblCols.concat([{ key: 'NowValue', pv: true, label: 'Hiện tại', num: true, cls: diffCls('NowValue', 'StdValue') }, { key: 'StdValue', pv: true, label: 'Chuẩn', num: true },
          { key: 'Diff', pv: true, label: 'Lệch', num: true, cls: function (v) { return v > 0 ? 'pos' : v < 0 ? 'neg' : ''; } }, { key: 'LastValue', pv: true, label: 'Phiên bản mới nhất', num: true }]);
        rows.forEach(function (x) { x.Diff = x.NowValue !== null && x.StdValue !== null && x.StdValue !== undefined ? x.NowValue - x.StdValue : null; x.Dev = r.StdId && !sameVal(x.NowValue, x.StdValue, x.ParamName); });
        function draw() {
          var rr = only.checked ? rows.filter(function (x) { return x.Dev; }) : rows;
          clear(out).appendChild(grid(rr, dc, { rowClass: function (x) { return x.Dev ? 'mark' : ''; }, limit: 500,
            empty: r.StdId ? 'Tất cả thông số khớp điều kiện chuẩn.' : 'Không có thông số.' }));
        }
        only.addEventListener('change', draw);
        det.appendChild(h('div', { class: 'bar' }, [h('b', { text: r.Machine + ' · ' + r.Mold }),
          h('label', null, [only, ' Chỉ hiện thông số lệch chuẩn']),
          canSave ? btn('Lưu bộ hiện tại…', function () { saveDialog(r.MachineId, r.Machine, function () { load(); }); }, 'primary') : null,
          btn('Xem các phiên bản của khuôn', function () { goMold = r.MoldId; goMachine = r.MachineId; tab = 'mold'; show(); }),
          btn('Xuất CSV', function () { exportCsv('DieuKienDuc_HienTai_' + r.Machine, rows, dc); }),
          r.StdId ? null : h('span', { class: 'hint', style: 'color:var(--idle)', text: 'Chưa có điều kiện chuẩn trên máy ' + r.Machine + '.' })]));
        det.appendChild(out); draw();
      }, fail);
    }
    function load() {
      ctx.api('GET', '/api/cond/check', undefined, 'check').then(function (rows) {
        clear(top).appendChild(grid(rows, cols, { onRow: detail, rowClass: function (x) { return cur && x.MachineId === cur.MachineId ? 'sel' : ''; },
          empty: 'Không có máy nào đang lắp khuôn – ghi Thay khuôn trước.' }));
        info.textContent = rows.length + ' máy đang lắp khuôn · ' + rows.filter(function (x) { return x.StdId && x.DiffCount; }).length + ' máy lệch chuẩn · bấm 1 dòng để xem chi tiết';
        var again = cur && rows.filter(function (x) { return x.MachineId === cur.MachineId; })[0];
        if (again) detail(again); else if (rows.length === 1) detail(rows[0]);
      }, fail);
    }
    body.appendChild(h('div', { class: 'bar' }, [btn('Tải lại', load, 'primary')]));
    body.appendChild(top); body.appendChild(info); body.appendChild(det);
    load();
  }

  // ---------------------------------------------------------------- tab 2: theo khuôn
  function byMold() {
    var moldSel = h('select', { style: 'min-width:280px;max-width:420px' }), filt = h('input', { type: 'search', placeholder: MOLD_Q, style: 'width:230px' }),
      machine = sel(L.machines, goMachine, true), molds = [], versions = [];
    var top = h('div', { style: 'flex:0 0 auto;max-height:36%;display:flex;flex-direction:column;min-height:110px' }),
      det = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0;margin-top:8px' }), info = h('div', { class: 'info' }), curId = null;
    function fillMolds() {
      var ws = words(filt.value), v = moldSel.value || (goMold ? String(goMold) : '');
      clear(moldSel); moldSel.appendChild(h('option', { value: '', text: '(Chọn khuôn)' }));
      molds.filter(function (m) { return !ws.length || hasWords(moldText(m), ws) || String(m.id) === v; }).forEach(function (m) {
        moldSel.appendChild(h('option', { value: m.id, text: m.name + (m.Versions ? '  · ' + m.Versions + ' bản' + (m.Stds ? ', ' + m.Stds + ' chuẩn' : '') : '') + (m.Active ? '' : ' (ngừng dùng)') }));
      });
      moldSel.value = v;
    }
    var vcols = [{ key: 'IsStd', label: 'Chuẩn', fmt: function (v) { return v ? h('span', { class: 'badge', style: 'background:var(--run)', text: '★ CHUẨN' }) : ''; }, csv: function (v) { return v ? 'x' : ''; } },
      { key: 'Ts', label: 'Lúc lưu', fmt: fmtDT }, { key: 'Machine', label: 'Máy' }, { key: 'Mold', label: 'Khuôn' }, { key: 'Source', label: 'Nguồn', fmt: function (v) { return CSRC[v] || v; } },
      { key: 'ParamCount', label: 'Số thông số', num: true }, { key: 'ChangedCount', label: 'Đổi so với bản trước', num: true, fmt: function (v) { return v === null ? 'bản đầu' : num(v); } },
      { key: 'ValidFrom', label: 'Hiệu lực từ', fmt: fmtDT }, { key: 'StdBy', label: 'Người duyệt' }, { key: 'Note', label: 'Ghi chú', wrap: true }, { key: 'CreatedBy', label: 'Người lưu' }, { key: 'Id', label: '#' }];
    function detail(id) {
      curId = id; clear(det);
      ctx.api('GET', '/api/cond/detail?id=' + id, undefined, 'detail').then(function (d) {
        var hd = d.head[0], rows = withLabels(d.rows);
        rows.forEach(function (x) { x.Chg = hd.PrevId && !sameVal(x.Value, x.PrevValue, x.ParamName); x.Dev = hd.StdId && hd.StdId !== hd.Id && !sameVal(x.Value, x.StdValue, x.ParamName); });
        var only = h('input', { type: 'checkbox' }), out = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
        var dc = lblCols.concat([{ key: 'Value', pv: true, label: 'Giá trị phiên bản #' + hd.Id, num: true, cls: diffCls('Value', 'PrevValue') },
          { key: 'PrevValue', pv: true, label: hd.PrevId ? 'Bản trước #' + hd.PrevId : 'Bản trước (không có)', num: true }]);
        if (hd.StdId && hd.StdId !== hd.Id) dc.push({ key: 'StdValue', pv: true, label: 'Chuẩn #' + hd.StdId, num: true, cls: diffCls('Value', 'StdValue') });
        if (hd.MountedNow) dc.push({ key: 'NowValue', pv: true, label: 'Hiện tại trên máy', num: true, cls: diffCls('Value', 'NowValue') });
        function draw() {
          var rr = only.checked ? rows.filter(function (x) { return x.Chg || x.Dev; }) : rows;
          clear(out).appendChild(grid(rr, dc, { rowClass: function (x) { return x.Chg || x.Dev ? 'mark' : ''; }, limit: 500, empty: 'Không có thông số nào khác.' }));
        }
        only.addEventListener('change', draw);
        det.appendChild(h('div', { class: 'bar' }, [h('b', { text: '#' + hd.Id + ' · ' + hd.Machine + ' · ' + hd.Mold + ' · ' + fmtDT(hd.Ts) + (hd.IsStd ? ' · ★ CHUẨN' : '') }),
          h('label', null, [only, ' Chỉ hiện thông số khác bản trước / chuẩn']),
          eng ? btn(hd.IsStd ? 'Bỏ chuẩn' : 'Đặt làm chuẩn', function () {
            var on = !hd.IsStd;
            if (!confirmBox((on ? 'Đặt phiên bản #' + hd.Id + ' làm điều kiện CHUẨN' : 'Bỏ điều kiện chuẩn #' + hd.Id) + ' cho khuôn ' + hd.Mold + ' trên máy ' + hd.Machine + '?')) return;
            api('POST', '/api/cond/std', { id: hd.Id, on: on }).then(function () { toast(on ? 'Đã đặt làm chuẩn.' : 'Đã bỏ chuẩn.'); loadVersions(); }, fail);
          }, hd.IsStd ? 'danger' : 'primary') : null,
          eng ? btn('Ghi chú…', function () {
            dialog('Ghi chú phiên bản #' + hd.Id, [{ name: 'note', label: 'Ghi chú', value: hd.Note || '' }], function (v) {
              return api('POST', '/api/cond/note', { id: hd.Id, note: v.note }).then(function () { loadVersions(); });
            });
          }) : null,
          btn('Xuất CSV', function () { exportCsv('DieuKienDuc_' + hd.Machine + '_' + hd.Id, rows, dc); })]));
        det.appendChild(out); draw();
      }, fail);
    }
    function compare() {
      if (!moldSel.value) { toast('Chọn khuôn.', true); return; }
      ctx.api('GET', '/api/cond/compare?mold=' + moldSel.value, undefined, 'cmp').then(function (r) {
        clear(det); curId = null;
        var mach = [], vals = {}, heads = {};
        r.forEach(function (x) {
          if (mach.indexOf(x.Machine) < 0) { mach.push(x.Machine); heads[x.Machine] = x.Machine + (x.IsStd ? ' ★ #' : ' (mới nhất) #') + x.Id; }
          (vals[x.ParamName] = vals[x.ParamName] || {})[x.Machine] = x.Value;
        });
        var rows = withLabels(Object.keys(vals).map(function (n) {
          var o = { ParamName: n }; mach.forEach(function (m, i) { o['m' + i] = vals[n][m]; });
          o.Differs = mach.some(function (m, i) { return !sameVal(o['m' + i], o.m0, n); }); return o;
        }));
        var cc = lblCols.concat(mach.map(function (m, i) { return { key: 'm' + i, label: heads[m], num: true }; }));
        det.appendChild(h('div', { class: 'bar' }, [h('b', { text: 'So sánh khuôn ' + (molds.filter(function (m) { return String(m.id) === moldSel.value; })[0] || {}).name + ' trên ' + mach.length + ' máy' }),
          btn('Xuất CSV', function () { exportCsv('DieuKienDuc_SoSanhMay', rows, cc); })]));
        det.appendChild(grid(rows, cc, { rowClass: function (x) { return x.Differs ? 'mark' : ''; }, limit: 500, empty: 'Khuôn này chưa có điều kiện đúc nào được lưu.' }));
      }, fail);
    }
    function loadVersions() {
      if (!moldSel.value && !machine.value) { clear(top).appendChild(h('div', { class: 'empty', text: 'Chọn khuôn (hoặc máy) để xem các phiên bản điều kiện đúc.' })); clear(det); info.textContent = ''; return; }
      api('GET', '/api/cond/list?' + qs({ mold: moldSel.value, machine: machine.value })).then(function (r) {
        versions = r;
        clear(top).appendChild(grid(r, vcols, { onRow: function (x) { detail(x.Id); }, rowClass: function (x) { return x.Id === curId ? 'sel' : ''; },
          empty: 'Chưa có phiên bản nào. Hệ thống tự lưu khi máy chạy khuôn này ổn định; kỹ sư có thể bấm "Lưu bộ hiện tại" ở tab đầu.' }));
        info.textContent = r.length + ' phiên bản · ' + r.filter(function (x) { return x.IsStd; }).length + ' bản chuẩn · bấm 1 dòng để xem bộ thông số';
        var keep = curId && r.filter(function (x) { return x.Id === curId; })[0];
        if (keep) detail(curId); else if (r.length) detail(r[0].Id); else clear(det);
      }, fail);
    }
    filt.addEventListener('input', fillMolds);
    moldSel.addEventListener('change', function () { curId = null; loadVersions(); });
    machine.addEventListener('change', function () { curId = null; loadVersions(); });
    body.appendChild(h('div', { class: 'bar' }, [].concat([h('label', { text: 'Khuôn' }), filt, qrFindBtn(filt, 'mold', function (r) { fillMolds(); moldSel.value = String(r.id); moldSel.dispatchEvent(new Event('change')); }), moldSel], mfield(machine),
      [btn('Tải', loadVersions, 'primary'), btn('So sánh các máy', compare),
       btn('Xuất CSV danh sách', function () { exportCsv('DieuKienDuc_PhienBan', versions, vcols); })])));
    body.appendChild(top); body.appendChild(info); body.appendChild(det);
    api('GET', '/api/cond/molds').then(function (r) { molds = r; fillMolds(); goMold = null; goMachine = null; loadVersions(); }, fail);
  }

  // ---------------------------------------------------------------- tab 3: lịch sử thay đổi theo khuôn / máy
  function changes() {
    var moldSel = h('select', { style: 'min-width:240px;max-width:380px' }), machine = sel(L.machines, null, true), mq = h('input', { type: 'search', placeholder: MOLD_Q, style: 'width:200px' }), cmolds = [],
      from = h('input', { type: 'date', value: dateInput(hoursAgo(24 * 30)) }), to = h('input', { type: 'date', value: dateInput(new Date()) }),
      q = h('input', { type: 'search', placeholder: 'vd. áp giữ, HoldPress', style: 'width:150px' }), out = h('div', { class: 'split' }), info = h('div', { class: 'info' }), rows = [];
    function fillCm() {
      var ws = words(mq.value), v = moldSel.value, n = 0;
      clear(moldSel); moldSel.appendChild(h('option', { value: '', text: ws.length ? '(Chọn khuôn)' : '(Tất cả khuôn)' }));
      cmolds.forEach(function (m) {
        if (ws.length && !hasWords(moldText(m), ws) && String(m.id) !== v) return;
        n++; moldSel.appendChild(h('option', { value: m.id, text: m.name + (m.Active ? '' : ' (ngừng dùng)') }));
      });
      moldSel.value = v;
      if (!moldSel.value && ws.length && n) moldSel.selectedIndex = 1;      // gõ tìm → tự chọn khuôn khớp đầu tiên
    }
    mq.addEventListener('input', fillCm);
    var cols = [{ key: 'Ts', label: 'Thời gian', fmt: fmtDT }, { key: 'Machine', label: 'Máy' }, { key: 'Mold', label: 'Khuôn' }, { key: 'Group', label: 'Nhóm' },
      { key: 'Label', label: 'Thông số' }, { key: 'OldValue', pv: true, label: 'Giá trị cũ', num: true }, { key: 'NewValue', pv: true, label: 'Giá trị mới', num: true },
      { key: 'Delta', pv: true, label: 'Chênh lệch', num: true, cls: function (v) { return v > 0 ? 'pos' : v < 0 ? 'neg' : ''; } }];
    function load() {
      if (!moldSel.value && !machine.value) { toast('Chọn khuôn hoặc máy.', true); return; }
      var qq = fold(q.value.trim()), names = qq ? Object.keys(PLABELS).filter(function (n) { return fold(PLABELS[n][1] + ' ' + n).indexOf(qq) >= 0; }).join('|') : '';
      api('GET', '/api/cond/changes?' + qs({ mold: moldSel.value, machine: machine.value, from: from.value + 'T00:00', to: to.value + 'T23:59:59', q: names ? '' : q.value.trim(), names: names })).then(function (r) {
        rows = r; r.forEach(function (x) { var p = pInfo(x.ParamName); x.Group = p.g; x.Label = p.l; });
        clear(out);
        var by = {}; r.forEach(function (x) { var k = x.Machine + '|' + x.Mold, b = by[k] || (by[k] = { m: x.Machine, k: x.Mold, n: 0, last: x.Ts }); b.n++; if (x.Ts > b.last) b.last = x.Ts; });
        var g = grid(r, cols, { empty: 'Không có thay đổi nào trong khoảng thời gian này.' });
        out.appendChild(h('div', { class: 'grow' }, g));
        out.appendChild(h('div', { class: 'sidecol' }, [h('h4', { text: 'Số lần đổi theo máy + khuôn' }),
          grid(Object.keys(by).map(function (k) { return by[k]; }), [{ key: 'm', label: 'Máy' }, { key: 'k', label: 'Khuôn' }, { key: 'n', label: 'Số lần', num: true },
            { key: 'last', label: 'Gần nhất', fmt: function (v) { return fmtDT(v).slice(0, 16); } }])]));
        info.textContent = r.length.toLocaleString('vi-VN') + ' lần thay đổi' + (r.length >= 20000 ? ' (đã cắt ở 20.000 dòng)' : '') + (g.note ? ' · ' + g.note : '')
          + ' · khuôn = khuôn đang lắp trên máy lúc đổi thông số';
      }, fail);
    }
    body.appendChild(h('div', { class: 'bar' }, [].concat(field('Tìm khuôn', mq), [qrFindBtn(mq, 'mold', function (r) { moldSel.value = String(r.id); })], field('Khuôn', moldSel), mfield(machine), field('Từ ngày', from), field('Đến ngày', to), field('Thông số chứa', q),
      [btn('Tải', load, 'primary'), btn('Xuất CSV', function () { exportCsv('ThayDoiThongSo_TheoKhuon', rows, cols); }), dateChips(from, to, function () { if (moldSel.value || machine.value) load(); })])));
    body.appendChild(out); body.appendChild(info);
    api('GET', '/api/cond/molds').then(function (r) { cmolds = r; fillCm(); }, fail);
  }

  function show() {
    tabs.querySelectorAll('button').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-id') === tab); });
    clear(body);
    if (tab === 'mold') byMold(); else if (tab === 'changes') changes(); else check();
  }
  show();
}

// ------------------------------------------------------------ trang dạng "bộ lọc + bảng"
function listPage(page, o) {
  var out = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }), info = h('div', { class: 'info' }), rows = [];
  var seq = 0;
  function load() {
    var my = ++seq;                                              // đổi bộ lọc nhanh: bỏ kết quả của lần tải cũ về sau (24/11/2026)
    api('GET', o.url()).then(function (r) {
      if (my !== seq) return;
      rows = r; clear(out);
      var g = o.render ? o.render(rows, out) : grid(rows, o.cols, o.gridOpts);
      if (g) out.appendChild(g);
      info.textContent = rows.length.toLocaleString('vi-VN') + ' dòng' + (g && g.note ? ' · ' + g.note : '') + (o.hint ? ' · ' + o.hint : '');
    }, fail);
  }
  var bar = h('div', { class: 'bar' + (o.barClass ? ' ' + o.barClass : '') }, (o.filters || []).concat([btn('Tải', load, 'primary', o.barClass ? 'refresh' : null),
    o.cols && !o.noCsv ? btn(o.barClass ? 'CSV' : 'Xuất CSV', function () { exportCsv(o.csvName, rows, o.cols); }, '', o.barClass ? 'file-spreadsheet' : null) : null], o.barTail || []));
  bar.addEventListener('qrpick', function () { load(); });          // quét QR máy trong bộ lọc → tải luôn
  page.appendChild(bar); page.appendChild(out); page.appendChild(info);
  if (!o.lazy) load();
  return load;
}
/** Trang nhập liệu (19/11/2026): tab "Nhập liệu" chỉ có các ô cần nhập; tra lịch sử ở tab riêng (tải khi mở tab lần đầu).
    Người chỉ có quyền xem: không có tab, chỉ hiện lịch sử. Trả {entry, hist, onHist(fn)}. */
function entryTabs(page, canIn, histTitle, extra, badges) {
  var entry = h('div'), hist = h('div', { style: 'flex:1;display:none;flex-direction:column;min-height:0' }), tabs = h('div', { class: 'tabs' }), loaded = false, loader = null;
  var xDivs = {}, xLoad = {}, xDone = {}, list = extra || [];
  list.forEach(function (x) { xDivs[x.id] = h('div', { style: 'flex:1;display:none;flex-direction:column;min-height:0' }); });
  function show(t) {
    entry.style.display = t === 'in' ? '' : 'none'; hist.style.display = t === 'hist' ? 'flex' : 'none';
    list.forEach(function (x) { xDivs[x.id].style.display = t === x.id ? 'flex' : 'none'; });
    Array.prototype.forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === t); });
    if (t === 'hist' && !loaded && loader) { loaded = true; loader(); }
    if (xLoad[t] && !xDone[t]) { xDone[t] = true; xLoad[t](); }
  }
  function tabBtn(id, title) {
    var bId = badges && badges[id];
    return h('button', { 'data-id': id, onclick: function () { show(id); } },
      bId ? [h('span', { text: title }), badgeEl(bId)] : title);
  }
  if (canIn) tabs.appendChild(tabBtn('in', '✎ Nhập liệu'));
  tabs.appendChild(tabBtn('hist', '☰ ' + (histTitle || 'Lịch sử')));
  list.forEach(function (x) { tabs.appendChild(tabBtn(x.id, x.title)); });
  if (canIn || list.length) page.appendChild(tabs);
  if (canIn) page.appendChild(entry);
  page.appendChild(hist);
  list.forEach(function (x) { page.appendChild(xDivs[x.id]); });
  return { entry: entry, hist: hist, x: xDivs,
           onHist: function (fn) { loader = function () { loaded = true; fn(); }; show(canIn ? 'in' : 'hist'); },
           onTab: function (id, fn) { xLoad[id] = fn; },
           histLoaded: function () { return loaded; },
           show: function (t) { show(t === 'in' && canIn ? 'in' : xDivs[t] ? t : 'hist'); } };
}

function pageAlarms(page) {
  var L = state.lookups, machine = sel(L.machines, null, true), from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }), to = h('input', { type: 'date', value: dateInput(new Date()) });
  var cols = [{ key: 'Machine', label: 'Máy' }, { key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT }, { key: 'EndTime', label: 'Kết thúc', fmt: function (v) { return v ? fmtDT(v) : 'Đang có'; } },
    { key: 'Minutes', label: 'Số phút', num: true }, { key: 'AlarmNo', label: 'Mã' }, { key: 'Message', label: 'Nội dung', wrap: true }];
  var reload = listPage(page, { csvName: 'CanhBaoMay', cols: cols, filters: [].concat(mfield(machine), field('Từ ngày', from), field('Đến ngày', to)),
    barTail: [dateChips(from, to, function () { reload(); })],
    url: function () { return '/api/alarms?' + qs({ machine: machine.value, from: from.value + 'T00:00', to: to.value + 'T23:59:59' }); },
    render: function (rows, out) {
      var by = {}; rows.forEach(function (x) { var k = (x.AlarmNo === null ? '' : x.AlarmNo + ' ') + x.Message, b = by[k] || (by[k] = { name: k, n: 0, min: 0 }); b.n++; b.min += x.Minutes || 0; });
      var sum = Object.keys(by).map(function (k) { return by[k]; }).sort(function (a, b) { return b.n - a.n; });
      var g = grid(rows, cols, { empty: 'Không có cảnh báo nào trong khoảng thời gian này.' });
      out.appendChild(h('div', { class: 'split' }, [h('div', { class: 'grow' }, g), h('div', { class: 'sidecol' }, [h('h4', { text: 'Cảnh báo xuất hiện nhiều nhất' }),
        grid(sum, [{ key: 'name', label: 'Nội dung', wrap: true }, { key: 'n', label: 'Số lần', num: true }, { key: 'min', label: 'Tổng phút', num: true, fmt: function (v) { return num(v, 1); } }])])]));
      return null;
    } });
}

// ------------------------------------------------------------ Hoạt động máy (19/11/2026 – mở từ Quét QR máy / #machine?id=)
function pageMachine(page, params) {
  var L = state.lookups, machine = sel(L.machines, params.id || null), seq = 0,
    hrs = sel([{ id: '8', name: '8 giờ' }, { id: '24', name: '24 giờ' }, { id: '72', name: '3 ngày' }, { id: '168', name: '7 ngày' }], params.hours || '24');
  var out = h('div', { style: 'flex:1;overflow:auto;min-height:0' });
  var backBtn = btn('Quay lại', function () { if (history.length > 1) history.back(); else location.hash = '#overview'; }, '', 'arrow-left');
  page.appendChild(h('div', { class: 'bar' }, [backBtn].concat(mfield(machine), field('Trong', hrs))));
  page.appendChild(out);
  machine.addEventListener('change', load); hrs.addEventListener('change', load);
  function go(hash) { return function () { location.hash = hash; }; }
  function canGo(id) { return PAGES.some(function (p) { return p.id === id && canView(p); }); }
  function load() {
    var id = machine.value, H = Number(hrs.value), my = ++seq, to = new Date(), from = new Date(to.getTime() - H * 3600e3);
    if (!id) return;
    clear(out).appendChild(h('div', { class: 'hint', text: 'Đang tải…' }));
    Promise.all([api('GET', '/api/overview'), api('GET', '/api/machine/activity?' + qs({ machine: id, hours: H })),
      api('GET', '/api/alarms?' + qs({ machine: id, from: localInput(from), to: localInput(to) })).catch(function () { return []; }),
      api('GET', '/api/moldchanges?' + qs({ machine: id })).catch(function () { return []; })])
      .then(function (r) { if (my === seq) render(r[0].filter(function (x) { return String(x.MachineId) === id; })[0], r[1], r[2], r[3].slice(0, 15), from, to); }, fail);
  }
  function render(m, iv, alarms, changes, from, to) {
    clear(out);
    csMachineBanner(out, machine.value);
    var t0 = from.getTime(), t1 = to.getTime(), span = t1 - t0, sum = [0, 0, 0, 0];
    // --- thẻ trạng thái hiện tại
    if (m) {
      var st = STATUS[m.Status] || STATUS[0];
      out.appendChild(h('div', { class: 'mcard' }, [
        h('div', { class: 'mhead' }, [h('b', { text: m.MachineCode + (m.Name && m.Name !== m.MachineCode ? ' – ' + m.Name : '') }),
          h('span', { class: 'badge', style: 'background:' + st.color, text: st.text }),
          h('span', { class: 'hint', text: m.StatusMinutes !== null && m.StatusMinutes !== undefined ? num(m.StatusMinutes, 0) + ' phút' : '' })]),
        h('div', { text: 'Khuôn: ' + (m.MoldModel ? m.MoldModel + ' / ' + (m.MoldItem || '') + (m.MoldNo ? ' #' + m.MoldNo : '') +
          (m.MoldStart ? ' (lắp từ ' + fmtDT(m.MoldStart).slice(0, 16) + ')' : '') : (m.MoldCode || 'không lắp khuôn')) }),
        h('div', { text: 'Ca này: ' + num(m.ShiftShots) + ' shot · ' + num(m.ShiftParts) + ' sp · chu kỳ ' + (m.LastCycleSec !== null ? num(m.LastCycleSec, 1) + ' s' : '–') +
          (m.StdCycleSec ? ' (chuẩn ' + num(m.StdCycleSec, 1) + ' s)' : '') + ' · OEE ' + (pct(m.OEE) || '–') }),
        m.AlarmText ? h('div', { class: 'warn', text: 'Lỗi: ' + m.AlarmText }) : null,
        // 21/11/2026: mọi thao tác cho máy này ngay tại đây (mở từ Tổng quan hoặc Quét QR máy) – trang đích chọn sẵn máy / khuôn đang lắp
        h('div', { class: 'mbtns' }, [
          canGo('molds') && canCreate('molds') ? btn('⇄ Thay khuôn', go('#molds?machine=' + m.MachineId), 'primary') : null,
          canGo('moldshot') && m.MoldCode ? btn('▤ Nhập shot khuôn', go('#moldshot?machine=' + m.MachineId + '&_=' + Date.now()), canCreate('moldshot') ? 'primary' : '') : null,
          canGo('moldshot') && canCreate('moldshot') && m.MoldCode ? btn('Lịch sử nhập shot', go('#moldshot?machine=' + m.MachineId + '&hist=1&_=' + Date.now())) : null,
          canGo('downtime') ? btn('⏸ Lý do dừng', go('#downtime?machine=' + m.MachineId), canCreate('downtime') ? 'primary' : '') : null,
          canGo('rejects') && canCreate('rejects') ? btn('✕ SP lỗi', go('#rejects?machine=' + m.MachineId)) : null,
          btn('Tra cứu thông số', go('#lookup?machine=' + m.MachineId)),
          canGo('molds') && !canCreate('molds') ? btn('Lịch sử thay khuôn', go('#molds?machine=' + m.MachineId)) : null])]));
    }
    // --- dải trạng thái theo thời gian
    var tl = h('div', { class: 'tl' }), stops = [];
    iv.forEach(function (x) {
      var a = Math.max(t0, new Date(x.StartTime).getTime()), b = Math.min(t1, new Date(x.EndTime).getTime());
      if (b <= a) return;
      sum[x.Status] = (sum[x.Status] || 0) + (b - a);
      var s = STATUS[x.Status] || STATUS[0];
      tl.appendChild(h('i', { style: 'left:' + ((a - t0) / span * 100) + '%;width:' + Math.max(0.15, (b - a) / span * 100) + '%;background:' + s.color,
        title: s.name + ' ' + fmtDT(x.StartTime).slice(0, 16) + ' → ' + fmtDT(x.EndTime).slice(0, 16) + (x.AlarmText ? ' · ' + x.AlarmText : '') }));
      if ((x.Status === 2 || x.Status === 3) && b - a >= 60000)
        stops.push({ StartTime: x.StartTime, EndTime: x.EndTime, Minutes: (b - a) / 60000, Status: x.Status, Why: [x.AlarmText, x.ReasonName, x.Note].filter(Boolean).join(' · ') });
    });
    var ticks = h('div', { class: 'tlticks' });
    for (var k = 0; k <= 4; k++) { var d = new Date(t0 + span * k / 4); ticks.appendChild(h('span', { text: pad(d.getDate()) + '/' + pad(d.getMonth() + 1) + ' ' + pad(d.getHours()) + ':' + pad(d.getMinutes()) })); }
    out.appendChild(h('h4', { text: 'Trạng thái theo thời gian' })); out.appendChild(tl); out.appendChild(ticks);
    out.appendChild(h('div', { class: 'tlsum' }, [1, 2, 3, 0].map(function (s) {
      return h('span', null, [h('i', { style: 'background:' + STATUS[s].color }), STATUS[s].name + ' ' + num(sum[s] / 3600e3, 1) + ' h (' + num(sum[s] / span * 100, 0) + '%)']);
    })));
    // --- các lần dừng / lỗi, cảnh báo, thay khuôn
    out.appendChild(h('h4', { text: 'Các lần dừng / lỗi từ 1 phút (' + stops.length + ')' }));
    out.appendChild(grid(stops.reverse(), [{ key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT }, { key: 'EndTime', label: 'Kết thúc', fmt: fmtDT },
      { key: 'Minutes', label: 'Phút', num: true, fmt: function (v) { return num(v, 1); } },
      { key: 'Status', label: 'Trạng thái', fmt: function (v) { return h('span', { class: 'badge', style: 'background:' + STATUS[v].color, text: STATUS[v].name }); } },
      { key: 'Why', label: 'Lỗi máy / lý do', wrap: true }], { empty: 'Không dừng lần nào.' }));
    out.appendChild(h('h4', { text: 'Cảnh báo máy (' + alarms.length + ')' }));
    out.appendChild(grid(alarms.slice(0, 100), [{ key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT }, { key: 'Minutes', label: 'Phút', num: true },
      { key: 'AlarmNo', label: 'Mã' }, { key: 'Message', label: 'Nội dung', wrap: true }], { empty: 'Không có cảnh báo.' }));
    out.appendChild(h('h4', { text: 'Lắp / tháo khuôn gần đây' }));
    out.appendChild(grid(changes, [{ key: 'Action', label: 'Thao tác' }, { key: 'Model', label: 'Model' }, { key: 'Item', label: 'Item' }, { key: 'MoldNo', label: 'Số #' },
      { key: 'StartTime', label: 'Từ lúc', fmt: fmtDT }, { key: 'EndTime', label: 'Đến lúc', fmt: function (v) { return v ? fmtDT(v) : 'đến nay'; } }, { key: 'CreatedBy', label: 'Người nhập' }],
      { empty: 'Chưa có lần thay khuôn nào.' }));
  }
  load();
}

// Màn hình kiểu máy SUMITOMO đã tách sang js/sumi-screen.js

// OEE, Tiến độ ngày & Shot theo giờ đã tách sang js/oee-shothour.js
// Lý do dừng máy & Giao ca (Handover) đã tách sang js/downtime-handover.js
function refreshDtBadge() {
  if (!state.dtOn) return;
  return api('GET', '/api/downtime/pending').then(function (s) {
    setBadge('downtime', s.pending, s.pending + ' lần dừng từ ' + s.minMinutes + ' phút trong ca hiện tại chưa có lý do');
  }, function () { });
}
/** Số khuôn cần nhập / chụp shot + số khuôn có số đếm chờ xác nhận cạnh mục "Shot khuôn" và tab trong trang; tự cập nhật 2 phút/lần (02/12/2026). */
function refreshMsBadge() {
  if (!state.msOn) return;
  return api('GET', '/api/moldcounter/summary').then(function (s) { applyMsBadge((s && s[0]) || {}); }, function () { });
}
function applyMsBadge(r) {
  if (!state.msOn) return;
  {
    if (r.ActionMolds == null) {
      var miss = r.Missing || 0, pend = r.Pending || 0;
      setBadge('moldshot', miss + pend, miss + ' khuôn chờ nhập số shot, ' + pend + ' số đếm chờ xác nhận');
      setBadge('ms:entry', miss, miss + ' khuôn chờ nhập số shot');
      setBadge('ms:hist', pend, pend + ' số đếm chờ xác nhận');
      return;
    }
    var entry = r.EntryMolds || 0, pm = r.PendingMolds || 0;
    setBadge('moldshot', r.ActionMolds || 0, entry + ' khuôn cần nhập / chụp shot, ' + pm + ' khuôn chờ xác nhận');
    setBadge('ms:entry', entry, entry + ' khuôn cần nhập / chụp shot');
    setBadge('ms:hist', pm, pm + ' khuôn có số đếm chờ xác nhận');
  }
}

/** Hoạt động máy: nhắc việc check sheet đang mở / chưa kiểm sau thay khuôn của máy này. */
function csMachineBanner(out, id) {
  if (!PAGES.some(function (p) { return p.id === 'checksheet' && canView(p); })) return;
  var ban = h('div', { class: 'csban' }); out.appendChild(ban);
  api('GET', '/api/checksheet/machine-flags').then(function (r) {
    var m = r.machines.filter(function (x) { return String(x.machineId) === String(id); })[0]; if (!m) return;
    (m.afterMold || []).forEach(function (a) { ban.appendChild(h('div', { class: 'csbanrow warn' }, [h('span', { text: '⏳ Chưa kiểm sau thay khuôn (' + a.mold + ', lắp ' + fmtDT(a.since).slice(0, 16) + ')' }), btn('Điền phiếu', function () { location.hash = '#checksheet?template=' + a.templateId + '&target=' + m.machineId; }, 'primary')])); });
    if (m.actions) ban.appendChild(h('div', { class: 'csbanrow bad' }, [h('span', { text: '🛠 ' + m.actions + ' việc check sheet đang mở' }), btn('Xem', function () { location.hash = '#checksheet?tab=act&machine=' + m.machineId; })]));
  }, function () { });
}
function refreshCsBadge() {
  if (!state.csOn) return;
  return api('GET', '/api/checksheet/summary').then(function (s) {
    var fill = (s.late || 0) + (s.actions !== undefined ? s.mold || 0 : 0), act = s.actions !== undefined ? s.actions || 0 : s.ng || 0;
    // tab trong trang Check sheet: Điền phiếu = quá hạn + chưa kiểm sau thay khuôn; Việc cần xử lý = việc đang mở
    setBadge('cs:fill', fill, (s.late || 0) + ' mẫu quá hạn chưa điền, ' + (s.mold || 0) + ' máy chưa kiểm sau thay khuôn');
    setBadge('cs:act', act, act + ' việc cần xử lý');
    state.csSum = s; if (state.csTodo) state.csTodo(s);              // khung "Cần làm" trong trang Check sheet (nếu đang mở)
    setBadge('checksheet', fill + act, (s.late || 0) + ' mẫu quá hạn chưa điền, ' + (s.mold || 0) + ' máy chưa kiểm sau thay khuôn, ' + act + ' việc cần xử lý' +
      ' – xem ở tab "Điền phiếu" / "Việc cần xử lý"');
  }, function () { });
}

function pageMolds(page, params) {
  var L = state.lookups, machine = sel(L.machines, params && params.machine || null), act = sel([{ id: 'mount', name: 'Lắp khuôn (thay khuôn)' }, { id: 'unmount', name: 'Tháo khuôn (không lắp khuôn mới)' }]),
    mold = sel([]), t = h('input', { type: 'datetime-local', value: localInput(new Date()) }), note = h('input', { type: 'text', placeholder: 'Ghi chú' });   // không chọn sẵn khuôn nào (tránh ghi nhầm khuôn đầu danh sách)
  var cur = h('div', { class: 'hint', style: 'width:100%' }), mounted = [];
  // tìm khuôn nhanh: gõ vài chữ (không cần dấu, nhiều từ = phải có đủ các từ) → danh sách chỉ còn khuôn khớp, tự chọn khuôn đầu tiên
  var moldQ = h('input', { type: 'search', placeholder: MOLD_Q }), moldN = h('span', { class: 'hint mform-cnt' });
  // quét QR (18/11/2026): tem trên máy = mã máy (A-01…), tem trên khuôn = mã tài sản (R2679BD8…). Không có tem: chọn tay như cũ.
  var qrPicked = null;                                              // khuôn vừa chọn bằng QR → khung "Khuôn lắp vào" tự xác nhận
  function pickMachine(id, name) {
    machine.value = String(id); machine.dispatchEvent(new Event('change')); toast('Đã chọn máy ' + name + '.');
  }
  function pickMold(r) {
    if (!r.active) { toast('Khuôn ' + r.name + ' đang ngừng sử dụng (Danh mục → Khuôn).', true); return; }
    if (act.value === 'unmount') { act.value = 'mount'; act.dispatchEvent(new Event('change')); }
    moldQ.value = ''; fillMolds(); mold.value = String(r.id);
    if (mold.value !== String(r.id)) { toast('Khuôn ' + r.name + ' chưa có trong danh sách – tải lại trang (khuôn mới khai báo).', true); return; }
    qrPicked = { id: r.id, text: r.text };
    mold.dispatchEvent(new Event('change'));
    toast('Đã chọn khuôn ' + r.name + (r.mounted ? ' (đang lắp ' + r.mounted + ')' : '') + '.');
  }
  var qrBtn = qrIcon('QR', function () {
    scanQr('mold', 'Quét tem QR trên máy hoặc khuôn').then(function (r) {
      if (r.kind === 'machine') { pickMachine(r.id, r.name); return; }
      if (r.kind === 'mold') {
        if (act.value === 'unmount') {
          var mnt = mounted.filter(function (x) { return String(x.MoldId) === String(r.id); })[0];
          if (mnt) { pickMachine(mnt.MachineId, mnt.Machine); return; }
          if (r.mounted) {
            var mc = (L.machines || []).filter(function (x) { return x.name === r.mounted; })[0];
            if (mc) { pickMachine(mc.id, mc.name); return; }
          }
          toast(!r.active ? 'Khuôn ' + r.name + ' đang ngừng sử dụng (Danh mục → Khuôn).' : 'Khuôn ' + r.name + ' hiện không lắp trên máy nào.', true);
          return;
        }
        pickMold(r); return;
      }
      if (r.installed === false) { toast('Chưa cài Database\\21_MaTaiSan.sql – chưa dùng được QR khuôn.', true); return; }
      if (act.value === 'unmount') { toast('QR "' + r.text + '" không khớp mã máy nào (Danh mục → Máy).', true); return; }
      if (!mold.value) { toast('QR "' + r.text + '" chưa gán cho khuôn nào. Chọn khuôn trong danh sách rồi quét lại để gán mã (hoặc khai báo ở Danh mục → Khuôn).', true); return; }
      var name = mold.options[mold.selectedIndex].text.split('  [')[0];
      return assignQr(r, mold.value, name, null).then(function (okd) { if (okd) { qrPicked = { id: Number(mold.value), text: r.text }; loadExpect(); } });
    }).catch(function (e) { if (e) fail(e); });
  });
  note.className = 'mform-note';
  var changeType = sel([{ id: 'PLANNED', name: 'Theo kế hoạch (KHUONKH)' }, { id: 'UNPLANNED', name: 'Đột xuất (KHUON)' }], 'PLANNED');
  var techSel = sel([{ id: (state.user && state.user.userName) || '', name: (state.user && (state.user.fullName || state.user.userName)) || '' }], (state.user && state.user.userName) || '');
  api('GET', '/api/moldchanges/techs').then(function (list) {
    if (!list || !list.length) return;
    var curU = (state.user && state.user.userName) || '';
    clear(techSel);
    list.forEach(function (u) { techSel.appendChild(h('option', { value: u.UserName, text: u.FullName + (u.FullName !== u.UserName ? ' (' + u.UserName + ')' : '') })); });
    if (Array.prototype.some.call(techSel.options, function (o) { return o.value === curU; })) techSel.value = curU;
  }, function () { });
  var backReason = h('input', { type: 'text', placeholder: 'Lý do ghi lùi giờ (bắt buộc từ 5 ký tự)…' });
  var backWrap = h('div', { class: 'mfld', style: 'display:none;flex:1 1 100%' }, field('Lý do ghi lùi', backReason));
  var typeWrap = h('div', { class: 'mfld' }, field('Loại', changeType));
  var techWrap = h('div', { class: 'mfld' }, field('KTV thực hiện', techSel));
  function checkBackdateUi() {
    var lim = sysv('smedMaxBackdateMin') || 120;
    var dt = t.value ? new Date(t.value) : null;
    var show = dt && !isNaN(dt.getTime()) && (Date.now() - dt.getTime()) / 60000 > lim;
    backWrap.style.display = show ? '' : 'none';
    return show;
  }
  var moldWrap = h('div', { class: 'mfld mfld-k' }, field('Khuôn', mold));
  var moldQRow = h('div', { class: 'mform-q' }, [moldQ, moldN]);
  var formBar = h('div', { class: 'bar mform' }, [
    h('div', { class: 'mform-r1' }, [h('div', { class: 'mfld mfld-m' }, field('Máy', machine)), moldWrap, qrBtn]),
    moldQRow,
    h('div', { class: 'mform-r2' }, [h('div', { class: 'mfld' }, field('Thao tác', act)), h('div', { class: 'mfld' }, field('Từ lúc', t)), typeWrap, techWrap]),
    backWrap, note, cur
  ]);
  function fillMolds() {
    var ws = words(moldQ.value), keep = mold.value, byMold = {}, n = 0, all = L.molds || [];
    mounted.forEach(function (x) { byMold[x.MoldId] = x; });
    clear(mold);
    if (!ws.length) mold.appendChild(h('option', { value: '', text: '– chọn khuôn –' }));
    all.forEach(function (m) {
      var x = byMold[m.id];
      if (!hasWords(moldText(m) + (x ? ' ' + x.Machine : ''), ws)) return;
      n++;
      mold.appendChild(h('option', { value: m.id, text: m.name + (x ? '  [đang lắp ' + x.Machine + ']' : '') }));
    });
    if (!n) mold.appendChild(h('option', { value: '', text: 'Không có khuôn nào khớp "' + moldQ.value.trim() + '"' }));
    if (keep && Array.from(mold.options).some(function (o) { return o.value === keep; })) mold.value = keep;
    moldN.textContent = ws.length ? n + ' / ' + all.length + ' khuôn' : all.length + ' khuôn';
  }
  moldQ.addEventListener('input', function () { mold.value = ''; fillMolds(); });
  moldQ.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); mold.focus(); } });
  fillMolds();
  var saveBtn = btn('Ghi nhận', function () {
    if (!machine.value) { toast('Chọn máy.', true); return; }
    var un = act.value === 'unmount';
    nowT();
    if (!un && !mold.value) { toast('Chọn khuôn (gõ vào ô Tìm khuôn rồi chọn trong danh sách; khuôn mới khai báo ở Danh mục).', true); return; }
    var mc = machine.options[machine.selectedIndex].text;
    var o = exp && exp.old, n = exp && exp['new'], same = o && n && o.moldId === n.moldId;
    var useOld = o && !same && oldBox.visible(), useNew = n && !same && newBox.visible();
    var skOld = useOld ? oldBox.skip() : '', skNew = useNew ? newBox.skip() : '';
    if (useOld && !skOld && !o.noCounter && (oldBox.value() === '' || !oldBox.photo())) { toast('Khuôn tháo ra (' + o.name + '): nhập số đếm shot và chụp ảnh bộ đếm.', true); oldBox.focus(); return; }
    var checks = [], rmsg;
    if (useOld && !skOld && oldBox.value() !== '') {
      if (oldBox.reset()) { if ((rmsg = resetErrMsg('khuôn tháo ra', oldBox.value(), o.lastValue, o.lastReadAt))) { toast(rmsg, true); return; } }
      else {
        var v = cnum(oldBox.value());
        if (o.lastValue !== null && v < o.lastValue) { toast('Số đếm khuôn tháo ra nhỏ hơn lần đọc trước (' + num(o.lastValue) + '). Bộ đếm đã thay / về 0 thì đánh dấu ô đó.', true); return; }
        if (o.expected !== null && o.machineShots > 0 && Math.abs(v - o.expected) > Math.max(50, 0.02 * o.machineShots))
          checks.push({ box: oldBox, text: 'Khuôn tháo ra ' + o.name + ': đọc ' + num(v) + ', dự kiến ≈ ' + num(o.expected) + ' (lệch ' + num(v - o.expected) + ').' });
      }
    }
    if (useNew && !skNew && newBox.value() !== '' && n.lastValue !== null) {
      if (newBox.reset()) { if ((rmsg = resetErrMsg('khuôn lắp vào', newBox.value(), n.lastValue, n.lastReadAt))) { toast(rmsg, true); return; } }
      else {
        var w = cnum(newBox.value());
        if (w < n.lastValue) { toast('Số đếm khuôn lắp vào nhỏ hơn lần đọc trước (' + num(n.lastValue) + '). Bộ đếm đã thay / về 0 thì đánh dấu ô đó.', true); return; }
        if (Math.abs(w - n.lastValue) > 50) checks.push({ box: newBox, text: 'Khuôn lắp vào ' + n.name + ': đọc ' + num(w) + ', lần trước ' + num(n.lastValue) + ' (lệch ' + num(w - n.lastValue) + ').' });
      }
    }
    var doSave = function (forceFlag) {
      if (checkBackdateUi() && backReason.value.trim().length < 5) {
        toast('Ghi lùi quá ' + (sysv('smedMaxBackdateMin') || 120) + ' phút – nhập lý do ghi lùi (từ 5 ký tự).', true);
        backReason.focus(); return;
      }
      askReasons(checks).then(function () {
        var body = {
          machineId: machine.value, action: act.value, moldId: un ? null : mold.value, startTime: t.value, note: note.value,
          changeType: un ? 'PLANNED' : changeType.value, technician: techSel.value, backdateReason: backReason.value.trim(),
          force: !!forceFlag
        };
        if (useOld) { body.oldValue = oldBox.value(); body.oldPhoto = oldBox.photo(); body.oldReset = oldBox.reset(); body.oldReason = oldBox.reason; body.oldQr = oldBox.qr(); body.oldSkip = skOld; if (body.oldPhoto && !skOld) ocrBody(body, oldBox.ocr(), 'old'); }
        if (useNew) { body.newValue = newBox.value(); body.newPhoto = newBox.photo(); body.newReset = newBox.reset(); body.newReason = newBox.reason; body.newQr = newBox.qr(); body.newSkip = skNew; if (body.newPhoto && !skNew) ocrBody(body, newBox.ocr(), 'new'); }
        setBusy(saveBtn, true, 'Đang lưu…');
        return api('POST', '/api/moldchanges', body).then(function (r) {
          var msg = (un ? 'Đã ghi tháo khuôn.' : 'Đã ghi nhận lắp khuôn.') +
            (r && r.pending ? ' Số đếm lệch – chờ trưởng ca xác nhận.' : '') +
            (r && r.autoReasonMsg ? ' ' + r.autoReasonMsg : '');
          toast(msg);
          note.value = ''; backReason.value = ''; oldBox.clear(); newBox.clear(); qrPicked = null; tTouched = false; checkBackdateUi(); refresh(); load(); loadExpect();
          if (!un) {
            api('GET', '/api/runitem?' + qs({ machineId: body.machineId, t: body.startTime })).then(function (x) {
              if (x && x.items && x.items.length >= 2) runItemDialog({ machineId: body.machineId, t: body.startTime });
            }, function () { });
          }
        });
      }).catch(function (e) {
        if (e && e.message && e.message.indexOf('RUNNING_GUARD:') === 0) {
          setBusy(saveBtn, false);
          confirmDlg(e.message.slice('RUNNING_GUARD:'.length), { okText: 'Vẫn ghi nhận', danger: true }).then(function (ok) { if (ok) doSave(true); });
          return;
        }
        if (e) fail(e);
      }).then(function () { setBusy(saveBtn, false); });
    };
    if (un) { confirmDlg('Ghi THÁO KHUÔN trên máy ' + mc + ' lúc ' + t.value.replace('T', ' ') + '?', { okText: 'Tháo khuôn', danger: false }).then(function (ok) { if (ok) doSave(false); }); }
    else doSave(false);
  }, 'primary');
  function showState() {
    var un = act.value === 'unmount';
    nowT();
    formBar.classList.toggle('unmount', un);
    moldWrap.style.display = un ? 'none' : '';
    moldQRow.style.display = un ? 'none' : '';
    typeWrap.style.display = un ? 'none' : '';
    saveBtn.textContent = un ? 'Ghi tháo khuôn' : 'Ghi lắp khuôn';
    fillMolds();                                                    // đánh dấu khuôn đang lắp ở máy nào
    var m = mounted.filter(function (x) { return String(x.MachineId) === machine.value; })[0];
    cur.textContent = machine.value ? (m ? 'Máy ' + m.Machine + ' đang lắp: ' + m.MoldName + ' (từ ' + fmtDT(m.StartTime) + ')' : 'Máy này hiện không lắp khuôn.') : '';
    if (typeof loadExpect === 'function') loadExpect();
  }
  function refresh() { api('GET', '/api/molds/mounted').then(function (r) { mounted = r; showState(); }, fail); }
  machine.addEventListener('change', showState); act.addEventListener('change', showState);
  // "Từ lúc" mặc định = lúc bấm Ghi (không phải lúc mở trang – để trang mở lâu không bị ghi giờ cũ); sửa tay thì giữ giờ đã sửa
  var tTouched = false;
  t.addEventListener('input', function () { tTouched = true; checkBackdateUi(); });
  function nowT() { if (!tTouched) { t.value = localInput(new Date()); checkBackdateUi(); } }
  var et = entryTabs(page, canCreate('molds'), 'Lịch sử thay khuôn');
  et.entry.appendChild(formBar);

  // ---- số đếm shot trên khuôn + ảnh bộ đếm (18/11/2026): khuôn tháo ra (bắt buộc) và khuôn lắp vào (khuyến khích)
  var oldBox = counterBox('Khuôn tháo ra', true), newBox = counterBox('Khuôn lắp vào', false), exp = null, expSeq = 0;
  var counters = h('div', { class: 'counters' }, [oldBox.el, newBox.el]);
  et.entry.appendChild(counters);
  et.entry.appendChild(h('div', { class: 'bar', style: 'margin-top:10px' }, [saveBtn]));   // nút Ghi tháo/lắp khuôn nằm dưới cùng: nhập số shot + chụp ảnh xong mới bấm
  function loadExpect() {
    var un = act.value === 'unmount', seq = ++expSeq;
    if (!machine.value) { exp = null; oldBox.show(false); newBox.show(false); return; }
    api('GET', '/api/moldcounter/expect?' + qs({ machine: machine.value, mold: un ? '' : mold.value, t: t.value })).then(function (r) {
      if (seq !== expSeq) return;
      exp = r;
      var o = r.old, n = r['new'], same = o && n && o.moldId === n.moldId;
      oldBox.show(!!o && !same);
      if (o && !same) oldBox.info(o, o.noCounter ? 'Khuôn không có bộ đếm – không cần số đếm / ảnh (shot tính theo máy). Có tem QR thì quét để xác nhận.'
        : 'Lắp từ ' + fmtDT(o.since) + (o.mountValue !== null ? ' · lúc lắp đếm ' + num(o.mountValue) : ' · chưa có số lúc lắp') +
          ' · máy đếm ' + num(o.machineShots) + ' shot' + (o.expected !== null ? ' → dự kiến ≈ ' + num(o.expected) : ''), !o.noCounter);
      newBox.show(!!n && !same);
      if (n && !same) {
        newBox.info(n, n.noCounter ? 'Khuôn không có bộ đếm – không cần số đếm / ảnh (shot tính theo máy). Có tem QR thì quét để xác nhận.'
          : n.lastValue !== null ? 'Lần đọc trước: ' + num(n.lastValue) + ' (' + fmtDT(n.lastReadAt) + ')' : 'Chưa có lần đọc nào – nên chụp để có mốc ban đầu.', false);
        if (qrPicked) newBox.presetQr(qrPicked.id, qrPicked.text);
      }
      if (same) cur.textContent += ' · Lắp lại đúng khuôn đang lắp: không cần số đếm.';
    }, function (e) { if (seq === expSeq) { exp = null; oldBox.show(false); newBox.show(false); if (e.status !== 503) fail(e); } });
  }
  [machine, act, mold, t].forEach(function (x) { x.addEventListener('change', loadExpect); });
  moldQ.addEventListener('input', function () { setTimeout(loadExpect, 0); });

  // ---- lịch sử: khung navSearchPage giống dtLogTab (chọn khoảng ngày, chip thao tác, nhóm theo máy)
  var days = sel([{ id: '1', name: 'Hôm nay' }, { id: '7', name: '7 ngày' }, { id: '31', name: '31 ngày' }, { id: '92', name: '3 tháng' }, { id: '366', name: '1 năm' }], '7'),
    shown = [], seq = 0;
  function moldMain(r) {
    if (r.Model || r.Item) return [r.Model, r.Item].filter(Boolean).join(' / ') + (r.MoldNo ? ' #' + r.MoldNo : '');
    return r.Mold || (r.MoldNo ? '#' + r.MoldNo : '');
  }
  function moldSub(r) {
    return [
      r.Mold || '',
      r.ProductName || '',
      r.AssetCode || '',
      r.Cavity !== null && r.Cavity !== undefined && r.Cavity !== '' ? r.Cavity + ' cav' : '',
      r.StdCycleSec !== null && r.StdCycleSec !== undefined && r.StdCycleSec !== '' ? num(r.StdCycleSec) + ' s' : ''
    ].filter(Boolean).join(' · ');
  }
  function moldTimeInfo(v, r) {
    var end = !r.EndTime ? (r.Action === 'Tháo khuôn' ? 'đến nay' : 'đang lắp') : (v && r.EndTime.slice(0, 10) === v.slice(0, 10) ? r.EndTime.slice(11, 16) : fmtDT(r.EndTime));
    return {
      main: (v ? fmtDT(v) : '') + ' → ' + end,
      sub: r.Hours !== null && r.Hours !== undefined && r.Hours !== '' ? num(r.Hours, 1) + ' giờ' : ''
    };
  }
  function delMoldBtn(r) {
    return btn('Xóa', function () {
      confirmDlg('Xóa dòng ' + r.Action.toLowerCase() + (r.Mold ? ' ' + r.Mold : '') + ' trên ' + r.Machine + ' lúc ' + fmtDT(r.StartTime) + '?').then(function (ok) {
        if (ok) api('DELETE', '/api/moldchanges/' + r.Id).then(function () { refresh(); load(); }, fail);
      });
    }, 'danger');
  }
  var cols = [
    { key: 'Machine', label: 'Máy' },
    { key: 'Action', label: 'Thao tác', cls: function (v) { return v === 'Tháo khuôn' ? 'warn' : ''; },
      fmt: function (v, r) {
        if (v === 'Tháo khuôn') return v;
        var ct = r.ChangeType === 'UNPLANNED' ? 'Đột xuất' : (r.ChangeType === 'PLANNED' ? 'Theo KH' : '');
        return ct ? h('div', null, [h('div', { text: v }), h('div', { style: 'color:' + (r.ChangeType === 'UNPLANNED' ? 'var(--alarm)' : 'var(--dim)') + ';font-size:12px', text: ct })]) : v;
      },
      csv: function (v, r) { return v + (r.ChangeType === 'UNPLANNED' ? ' (Đột xuất)' : r.ChangeType === 'PLANNED' ? ' (Theo KH)' : ''); } },
    { key: 'Model', label: 'Khuôn', wrap: true,
      fmt: function (v, r) {
        var main = moldMain(r), sub = moldSub(r);
        if (!main && !sub) return '';
        return h('div', null, [main ? h('div', { text: main }) : null, sub ? h('div', { style: 'color:var(--dim);font-size:12px', text: sub }) : null]);
      },
      csv: function (v, r) { var main = moldMain(r), sub = moldSub(r); return sub ? main + ' (' + sub + ')' : main; },
      sortBy: function (v, r) { return moldMain(r); } },
    { key: 'StartTime', label: 'Thời gian', wrap: true,
      fmt: function (v, r) {
        var s = moldTimeInfo(v, r);
        return h('div', null, [h('div', { text: s.main }), s.sub ? h('div', { style: 'color:var(--dim);font-size:12px', text: s.sub }) : null]);
      },
      csv: function (v, r) { var s = moldTimeInfo(v, r); return s.sub ? s.main + ' (' + s.sub + ')' : s.main; } },
    { key: 'Note', label: 'Ghi chú / KTV', wrap: true,
      fmt: function (v, r) {
        var who = [r.TechnicianName ? 'KTV: ' + r.TechnicianName : '', r.CreatedBy && r.CreatedBy !== r.Technician ? 'ghi: ' + r.CreatedBy : (!r.TechnicianName ? r.CreatedBy : '')].filter(Boolean).join(' · ');
        if (!v && !who && !r.BackdateReason) return '';
        return h('div', null, [v ? h('div', { text: v }) : null, r.BackdateReason ? h('div', { style: 'color:var(--idle);font-size:12px', text: 'Lùi giờ: ' + r.BackdateReason }) : null, who ? h('div', { style: 'color:var(--dim);font-size:12px', text: who }) : null]);
      },
      csv: function (v, r) { return [v, r.BackdateReason ? 'Lùi giờ: ' + r.BackdateReason : '', r.TechnicianName || r.CreatedBy].filter(Boolean).join(' · '); } },
    { key: 'Id', label: '', fmt: function (v, r) { return delMoldBtn(r); }, csv: function () { return ''; } }
  ];
  if (!canEdit('molds')) cols = cols.filter(function (c) { return c.key !== 'Id'; });
  var F = navSearchPage(et.hist, {
    noSearch: true,
    q0: '',
    unit: 'lần',
    tools: [days, btn('Tải lại', load), btn('Xuất CSV', function () { exportCsv('LichSuThayKhuon', F.box.querySelector('table.grid') ? shown : [], cols); })],
    chips: ['Lắp khuôn', 'Tháo khuôn', 'Đang lắp'],
    groups: function (rows) {
      var seen = {}, ids = [];
      rows.forEach(function (r) { var k = r.Machine || '_none'; if (!seen[k]) { seen[k] = 1; ids.push(k); } });
      ids.sort(function (a, b) {
        if (a === '_none') return 1;
        if (b === '_none') return -1;
        return a.localeCompare(b, 'vi', { numeric: true, sensitivity: 'base' });
      });
      return ids.map(function (k) { return { id: k, label: k === '_none' ? '(khác)' : k, icon: 'gauge' }; });
    },
    groupOf: function (r) { return r.Machine || '_none'; },
    text: function (r) {
      return [r.Machine, r.Action, !r.EndTime && r.Action !== 'Tháo khuôn' ? 'Đang lắp' : '', r.Model, r.Item, r.MoldNo ? '#' + r.MoldNo : '', r.Mold, r.ProductName, r.AssetCode, r.Note, r.CreatedBy].filter(Boolean).join(' ');
    },
    draw: function (rows, b) {
      shown = rows;
      b.appendChild(grid(rows, cols, {
        sortId: 'mold-hist',
        empty: 'Chưa có lịch sử thay khuôn.',
        mobile: function (r) {
          return mline((r.Machine || '') + ' · ' + (r.Action || ''), [moldMain(r), fmtDT(r.StartTime)].filter(Boolean).join(' · '), canEdit('molds') ? delMoldBtn(r) : null);
        }
      }));
    }
  });
  function load() {
    var my = ++seq;
    api('GET', '/api/moldchanges?' + qs({ from: dateInput(new Date(Date.now() - (Number(days.value) - 1) * 86400000)) + 'T00:00', to: dateInput(new Date()) + 'T23:59:59' })).then(function (rows) {
      if (my !== seq) return;
      F.setRows(rows);
    }, fail);
  }
  days.addEventListener('change', load);
  et.onHist(load);
  refresh();
  return function () { seq++; };
}

// [tach-module] Shot khuôn, Camera QR, OCR bộ đếm & pageMoldShot đã chuyển sang js/moldshot-qr.js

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
  var L = state.lookups, cur = null, stopProg = null;
  var machine = sel(L.machines, params && params.machine || null, true), crew = crewSel(), from = h('input', { type: 'date', value: dateInput(hoursAgo(24 * 6)) }), to = h('input', { type: 'date', value: dateInput(new Date()) });
  var TABS = (canView(pageById('progress')) ? [['prog', 'Tiến độ', 'list-check'], ['planchg', 'Đổi KHSX', 'history']] : []).concat([['def', 'Lỗi đúc', 'circle-x'], ['stop', 'Dừng máy', 'player-pause'], ['mold', 'Theo khuôn', 'tool'], ['co', 'Thay khuôn', 'replace']]);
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
    var done = function (r) { if (t !== tab) return; clear(out); cur = { tab: t, r: r }; ({ def: showDef, stop: showStop, mold: showMold, co: showCo })[t](r); };
    api('GET', '/api/analysis/' + { def: 'defects', stop: 'stops', mold: 'molds', co: 'changeovers' }[t] + '?' + q(t)).then(done, function (e) { clear(out); fail(e); });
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

// [tach-module] Tạo mã QR (QRGEN), tagEditor & pageCatalog đã chuyển sang js/catalog-qrgen.js

// [tach-module] Tổng quan hệ thống, Tải file/OCR/Tag, Người dùng, Phân quyền, Nhật ký & VPN đã chuyển sang js/sys-upload-users.js
// [tach-module] Menu & tiêu đề, Cài đặt hệ thống, Sao lưu & Thông báo đã chuyển sang js/sys-config-backup.js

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
      { name: 'auto', label: 'Tự tạo file mỗi ngày sau giờ chốt', type: 'bool', check: true, value: S.auto }], function (v) {
      return api('POST', '/api/shotreport-admin/settings', { cutoff: v.cutoff, auto: v.auto }).then(function (r) { S = r; toast('Đã lưu cài đặt.'); drawFiles(); });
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
      var tgt = S.tpl && String(S.tpl.id) === tpl.value ? S.target : (t && t.targets && t.targets[0] ? (t.targets[0].id !== undefined ? t.targets[0].id : t.targets[0]) : '');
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
var CS_ACT = { New: ['Mới', 'var(--alarm)'], Doing: ['Đang xử lý', 'var(--idle)'], Done: ['Đã xử lý', 'var(--run)'], Cancel: ['Hủy', 'var(--off)'] };

/** Chụp ảnh bằng camera của app rồi trả data URL (dùng trong hộp thoại xử lý việc). */
function csPickPhoto(thumb, state) {
  return btn('📷 Chụp ảnh', function () {
    camera({ mode: 'photo', title: 'Ảnh sau xử lý', noGuide: true }).then(function (d) { state.photo = d; thumb.src = d; thumb.style.display = ''; }, function (e) { if (e) fail(e); });
  });
}

/** Tab "Việc cần xử lý": danh sách việc tự tạo từ mục NG; nhận việc → đã xử lý (ghi cách xử lý + ảnh sau). */
function csActionsView(box, S, init) {
  var st = sel([{ id: 'open', name: 'Đang mở' }, { id: 'mine', name: 'Của tôi' }, { id: 'done', name: 'Đã đóng' }], init && init.status || 'open'), out = h('div', { class: 'csacts' }), machine = init && init.machine || '';
  box.appendChild(h('div', { class: 'bar csbar' }, [st, btn('Tải lại', function () { load(); })])); box.appendChild(out);
  st.addEventListener('change', function () { load(); });
  function load() {
    var q = { status: st.value === 'mine' ? 'open' : st.value }; if (st.value === 'mine') q.mine = 1; if (machine) q.machine = machine;
    api('GET', '/api/checksheet/actions?' + qs(q)).then(render, fail);
  }
  function post(id, body, msg) { return api('POST', '/api/checksheet/actions/' + id, body).then(function () { toast(msg); load(); refreshCsBadge(); }, fail); }
  function render(r) {
    clear(out);
    if (!r.actions.length) { out.appendChild(h('div', { class: 'empty', text: st.value === 'done' ? 'Chưa có việc nào đã đóng.' : 'Không có việc cần xử lý.' })); return; }
    r.actions.forEach(function (a) {
      var s = CS_ACT[a.Status] || [a.Status, 'var(--off)'], open = a.Status === 'New' || a.Status === 'Doing';
      var card = h('div', { class: 'csact' }, [
        h('div', { class: 'csacthead' }, [h('span', { class: 'badge', style: 'background:' + s[1], text: s[0] }), h('b', { text: a.Title })]),
        h('div', { class: 'hint', text: a.Tpl + ' · phát hiện ' + fmtDT(a.CreatedAt).slice(0, 16) + (a.CreatedBy ? ' bởi ' + a.CreatedBy : '') + (a.AssignedTo ? ' · giao ' + a.AssignedTo : '') }),
        a.Detail ? h('div', { text: a.Detail }) : null,
        h('div', { class: 'csph' }, [a.PhotoBefore ? h('img', { class: 'cthumb big', src: '/api/checksheet/photo/' + a.PhotoBefore + '?w=240', alt: 'ảnh NG', title: 'Ảnh lúc phát hiện', onclick: function () { csViewPhotos([a.PhotoBefore], 0); } }) : null,
          a.PhotoAfter ? h('img', { class: 'cthumb big', src: '/api/checksheet/photo/' + a.PhotoAfter + '?w=240', alt: 'ảnh sau xử lý', title: 'Ảnh sau xử lý', onclick: function () { csViewPhotos([a.PhotoAfter], 0); } }) : null]),
        a.DoneNote ? h('div', { class: 'good', text: 'Xử lý: ' + a.DoneNote + ' – ' + (a.DoneBy || '') + ' ' + fmtDT(a.DoneAt).slice(0, 16) }) : null]);
      var foot = h('div', { class: 'csfoot2' });
      if (a.Status === 'New') foot.appendChild(btn('Nhận việc', function () { post(a.Id, { op: 'take' }, 'Đã nhận việc.'); }, 'primary'));
      if (open) foot.appendChild(btn('Đã xử lý', function () { doneDialog(a); }, a.Status === 'Doing' ? 'primary' : ''));
      if (open && r.canAssign) {
        foot.appendChild(btn('Giao việc', function () {
          dialog('Giao việc', [{ name: 'to', label: 'Giao cho', type: 'select', value: a.AssignedTo || '', options: [{ id: '', name: '(chưa giao)' }].concat((r.users || []).map(function (u) { return { id: u.UserName, name: (u.FullName || u.UserName) + ' (' + u.UserName + ')' }; })) }],
            function (v) { return api('POST', '/api/checksheet/actions/' + a.Id, { op: 'assign', assignedTo: v.to }).then(function () { toast('Đã giao.'); load(); }); }, { okText: 'Giao' }); }));
        foot.appendChild(btn('Hủy việc', function () {
          dialog('Hủy việc', [{ name: 'note', label: 'Lý do hủy' }], function (v) { return api('POST', '/api/checksheet/actions/' + a.Id, { op: 'cancel', note: v.note }).then(function () { toast('Đã hủy.'); load(); refreshCsBadge(); }); }, { okText: 'Hủy việc' }); }, 'danger'));
      }
      if (!open && r.canAssign) foot.appendChild(btn('Mở lại', function () { post(a.Id, { op: 'reopen' }, 'Đã mở lại.'); }));
      card.appendChild(foot); out.appendChild(card);
    });
  }
  function doneDialog(a) {
    var ps = { photo: null }, thumb = h('img', { class: 'cthumb big', style: 'display:none', alt: 'ảnh' });
    var d = dialog('Đã xử lý: ' + a.TargetLabel, [{ name: 'note', label: 'Cách xử lý' }], function (v) {
      var b = { op: 'done', note: v.note }; if (ps.photo) b.photo = ps.photo;
      return api('POST', '/api/checksheet/actions/' + a.Id, b).then(function () { toast('Đã đóng việc.'); load(); refreshCsBadge(); });
    }, { okText: 'Đóng việc' });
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

// Check sheet điện tử & cấu hình mẫu đã tách sang js/checksheet.js

// Hỏi đáp với Trợ lý AI MES đã tách sang js/ai-chat.js

boot();
