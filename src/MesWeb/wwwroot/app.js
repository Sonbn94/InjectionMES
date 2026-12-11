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

// ============================================================ Màn hình kiểu FANUC ROBOSHOT (giá trị hiện tại)
/** Máy có bộ tag ROBOSHOT (03_SeedData) → hiển thị như màn hình máy. */
function isFanucSet(rows) { var n = {}; rows.forEach(function (r) { n[r.name] = 1; }); return !!(n.InjSpeed1 && n.HoldPress1 && n.TempN1 && !n.TempH301); }   // TempH301: máy Sumitomo (tên cài đặt chung FANUC từ 27/11/2026)

/**
 * d = { cur: [{name, kind, value, updatedAt}], live: dòng /api/overview, shots: [...], changes: [...], tab }
 * Ô xám "—" = máy chưa gửi giá trị (FOCAS / MOLD 24i); nhiệt thực + khối 1 CHU KÌ + cột shot lấy từ MOLD 24i (ParamCurrent / Shot.Params).
 */
function fanucScreen(d, onTab) {
  var V = {}, U = {}, CH = {};
  d.cur.forEach(function (r) { if (r.value !== null) V[r.name] = r.value; U[r.name] = r.updatedAt; });   // null = máy chưa gửi → ô '—'
  (d.changes || []).forEach(function (c) { if (!CH[c.ParamName]) CH[c.ParamName] = c; });     // lần đổi gần nhất (danh sách mới → cũ)
  function f(v, dec) { return v === null || v === undefined || isNaN(v) ? '' : Number(v).toLocaleString('en-US', { minimumFractionDigits: dec, maximumFractionDigits: dec, useGrouping: false }); }
  function box(tag, dec, cls) {
    var has = V[tag] !== undefined, c = CH[tag];
    var e = h('span', { class: 'fv' + (has ? '' : ' na') + (c ? ' chg' : '') + (cls ? ' ' + cls : ''), text: has ? f(V[tag], dec) : '—' });
    e.title = tag + (has ? ' = ' + V[tag] + (U[tag] ? ' · đọc lúc ' + fmtDT(U[tag]) : '') : ' – chưa có giá trị') +
      (c ? '\nĐổi lúc ' + fmtDT(c.Ts) + ': ' + f(c.OldValue, dec) + ' → ' + f(c.NewValue, dec) : '');
    return e;
  }
  function na(t) { return h('span', { class: 'fv na', text: '—', title: (t || 'Giá trị này') + ' – máy chưa gửi (FOCAS / MOLD 24i)' }); }
  function raw(tag, map) { var v = V[tag]; return h('span', { class: 'fv txt', text: v === undefined ? '—' : (map && map[v] !== undefined ? map[v] : 'mã ' + v), title: tag + ' = ' + v }); }
  function lab(t, cls) { return h('span', { class: 'fl' + (cls ? ' ' + cls : ''), text: t }); }
  function unit(t) { return h('span', { class: 'fu', text: t }); }
  function cnt(tag, max) { var n = Math.round(V[tag] || 0); return n >= 1 && n <= max ? n : max; }
  function row(kids) { return h('div', { class: 'fr' }, kids); }
  function panel(title, kids, cls) { return h('div', { class: 'fp' + (cls ? ' ' + cls : '') }, [title ? h('div', { class: 'ft' }, title) : null].concat(kids)); }
  function steps(tag, max) { return [h('span', { class: 'fv sm', text: V[tag] === undefined ? '—' : String(cnt(tag, max)), title: tag }), lab('bước')]; }

  var L = d.live || {};
  var head = h('div', { class: 'fhead' }, [
    h('div', null, [h('span', { class: 'flogo', text: 'FANUC ' + (L.Model || 'ROBOSHOT') }), h('div', { class: 'fmold', text: 'Khuôn: ' + (L.MoldCode ? (L.MoldModel || L.MoldItem ? (L.MoldModel || '') + ' / ' + (L.MoldItem || '') + (L.MoldNo ? ' #' + L.MoldNo : '') : L.MoldCode) : 'chưa khai báo') })]),
    h('div', { class: 'fmach', text: 'Máy ' + (L.MachineCode || '') }),
    h('div', { class: 'fdate', text: (function () { var n = new Date(); return n.getFullYear() + '/' + pad(n.getMonth() + 1) + '/' + pad(n.getDate()) + ' ' + pad(n.getHours()) + ':' + pad(n.getMinutes()); })() })]);

  // ---------------- trang PHUN / LẤY NHỰA
  function pageInject() {
    var ni = cnt('InjSteps', 10), cols = [], i;
    for (i = ni; i >= 1; i--) cols.push(i);
    var g = h('div', { class: 'fgrid', style: 'grid-template-columns:150px repeat(' + cols.length + ',72px) 50px' });
    g.appendChild(lab('')); cols.forEach(function (k) { g.appendChild(h('span', { class: 'fh', text: k })); }); g.appendChild(lab(''));
    g.appendChild(lab('Tốc độ phun')); cols.forEach(function (k) { g.appendChild(box('InjSpeed' + k, 1)); }); g.appendChild(unit('mm/s'));
    g.appendChild(lab('Điểm đổi phun')); cols.forEach(function (k) { g.appendChild(k > 1 ? box('InjPos' + (k - 1), 2) : lab('')); }); g.appendChild(unit('mm'));
    var phun = panel([lab('PHUN', 'fname')].concat(steps('InjSteps', 10), [lab('Gia tốc', 'gap'), raw('InjAccelMode'), box('InjAccel', 0, 'sm'), unit('mm/s²'),
      lab('Áp phun MAX', 'gap'), box('InjPressMax', 0), unit('kgf/cm2')]), [g,
      row([lab('Kiểu chuyển đổi'), raw('SwitchMode', { 0: 'Ch.đổi vị trí' }), box('VPPos', 2), unit('mm')])]);

    var nh = cnt('HoldSteps', 6), hg = h('div', { class: 'fgrid', style: 'grid-template-columns:90px 80px 70px' });
    hg.appendChild(lab('')); hg.appendChild(h('span', { class: 'fh', text: 'kgf/cm2' })); hg.appendChild(h('span', { class: 'fh', text: 'giây' }));
    for (i = 1; i <= nh; i++) { hg.appendChild(lab('Bước ' + i)); hg.appendChild(box('HoldPress' + i, 0)); hg.appendChild(box('HoldTime' + i, 3)); }
    hg.appendChild(lab('Trước đùn')); hg.appendChild(box('PreRecPress', 0)); hg.appendChild(box('PreRecTime', 3));
    var ep = panel([lab('ÉP', 'fname')].concat(steps('HoldSteps', 6)), [hg], 'half');

    var mid = panel(null, [
      row([lab('TG phun MAX'), box('InjTimeMax', 3), unit('giây'), lab('Lỗi áp phun', 'gap'), raw('InjPAlarmMode', { 0: 'TẮT', 2: 'BẬT' }), box('InjPressAlarm', 0), unit('kgf/cm2')]),
      row([lab('T.độ ép MAX'), box('HoldSpeedMax', 1), unit('mm/s')]),
      row([lab('Dừng trc phun'), V.InjDelay === undefined ? na('Dừng trước phun') : box('InjDelay', 2), unit('giây')]),
      h('div', { class: 'fsep' }),
      row([lab('Đùn tay'), box('ManRecPos', 2), unit('mm')]),
      row([lab('Áp hồi'), box('ManBackPress', 0), unit('kgf/cm2')]),
      row([lab('T.độ quay'), box('ManScrewRpm', 0), unit('RPM')])], 'half');

    var nr = cnt('RecSteps', 6), rc = [];
    for (i = 1; i <= nr; i++) rc.push(i);
    var rg = h('div', { class: 'fgrid', style: 'grid-template-columns:130px repeat(' + rc.length + ',72px) 60px' });
    rg.appendChild(lab('')); rc.forEach(function (k) { rg.appendChild(h('span', { class: 'fh', text: k })); }); rg.appendChild(lab(''));
    rg.appendChild(lab('Áp hồi')); rc.forEach(function (k) { rg.appendChild(box('BackPress' + k, 0)); }); rg.appendChild(unit('kgf/cm2'));
    rg.appendChild(lab('T.độ quay')); rc.forEach(function (k) { rg.appendChild(box('ScrewRpm' + k, 0)); }); rg.appendChild(unit('RPM'));
    rg.appendChild(lab('Vt ch.đổi')); rc.forEach(function (k) { rg.appendChild(k < nr ? box('RecPos' + k, 2) : lab('')); }); rg.appendChild(unit('mm'));
    var dun = panel([lab('ĐÙN', 'fname')].concat(steps('RecSteps', 6), [raw('RecOnOff', { 0: 'TẮT', 1: 'BẬT' })]), [
      h('div', { class: 'fsplit' }, [rg, h('div', null, [
        row([lab('Lượng đùn'), box('RecStroke', 2), unit('mm +'), lab('Xả áp'), box('Decompress', 2), unit('mm')]),
        row([lab('Tốc độ xả áp'), box('DecompSpeed', 1), unit('mm/s')]),
        row([lab('Vt chuyển đùn'), box('RecSwitchPos', 2), unit('mm')])])]),
      row([lab('Làm lạnh'), box('CoolTime', 2), unit('giây')])]);
    return [phun, h('div', { class: 'fsplit' }, [ep, mid]), dun];
  }

  // ---------------- trang NHIỆT ĐỘ
  function pageTemp() {
    var Z = [['VP', 'TempNozzle', 'TempNozzleAct'], ['N1', 'TempN1', 'TempN1Act'], ['N2', 'TempN2', 'TempN2Act'], ['N3', 'TempN3', 'TempN3Act'], ['KD', 'TempHopper', 'TempHopperAct']];
    var g = h('div', { class: 'fgrid', style: 'grid-template-columns:90px repeat(5,80px) 30px' });
    g.appendChild(lab('')); Z.forEach(function (z) { g.appendChild(h('span', { class: 'fh', text: z[0] })); }); g.appendChild(lab(''));
    g.appendChild(lab('H.tại')); Z.forEach(function (z) { g.appendChild(V[z[2]] === undefined ? na('Nhiệt độ thực ' + z[0]) : box(z[2], 1)); }); g.appendChild(unit('°C'));
    g.appendChild(lab('Cài đặt')); Z.forEach(function (z) { g.appendChild(box(z[1], 1)); }); g.appendChild(unit('°C'));
    g.appendChild(lab('Gi.hạn')); Z.forEach(function (z) { g.appendChild(na('Giới hạn ' + z[0])); }); g.appendChild(unit('°C'));
    var OF = { 2: 'TẮT', 3: 'BẬT' }, ON = { VP: ['HeatNozzleOn', OF], N1: ['HeatN1On', OF], N2: ['HeatN2On', OF], N3: ['HeatN3On', OF], KD: ['HeatHopperOn', OF] };
    g.appendChild(lab('Bật/tắt')); Z.forEach(function (z) { g.appendChild(raw(ON[z[0]][0], ON[z[0]][1])); }); g.appendChild(lab(''));
    var barrel = h('div', { class: 'fbarrel' }, Z.map(function (z) { return h('div', { class: 'z' + (z[0] === 'KD' ? ' kd' : '') }, [h('b', { text: z[0] }), h('span', { text: (V[z[2]] !== undefined ? V[z[2]] === null : V[z[1]] === undefined) ? '—' : f(V[z[2]] !== undefined ? V[z[2]] : V[z[1]], 1) + '°' })]); }));
    var p = panel([lab('NHIỆT ĐỘ – Vòi / nòng', 'fname'), lab('Nhiệt trục vít', 'gap'), raw('HeatScrewOn', { 0: 'TẮT', 1: 'BẬT' }),
      lab('Đồng bộ', 'gap'), raw('HeatSyncMode', { 0: 'TẮT', 1: 'BẬT', 11: 'Tăng điện thấp 70%', 21: 'Tăng điện thấp 50%' })], [barrel, g]);
    p.style.flex = '1';
    return [p];
	
	//return [panel([lab('NHIỆT ĐỘ – Vòi / nòng', 'fname'), lab('Nhiệt trục vít', 'gap'), raw('HeatScrewOn', { 0: 'TẮT', 1: 'BẬT' }),
    //lab('Đồng bộ', 'gap'), raw('HeatSyncMode', { 0: 'TẮT', 1: 'BẬT', 11: 'Tăng điện thấp 70%', 21: 'Tăng điện thấp 50%' })], [barrel, g])];
  }

  // ---------------- trang KHUÔN / PIN ĐẨY
  function pageMold() {
    var cg = h('div', { class: 'fgrid', style: 'grid-template-columns:90px 80px 80px 26px 80px 80px 40px' });
    ['', 'Mở hết', '1', '', 'Bảo vệ', 'Chạm K', ''].forEach(function (t) { cg.appendChild(h('span', { class: 'fh', text: t })); });
    cg.appendChild(lab('V.trí')); cg.appendChild(box('MoldOpenFull', 2)); cg.appendChild(box('MoldClosePos1', 2)); cg.appendChild(lab('')); cg.appendChild(box('MoldProtectPos', 2)); cg.appendChild(box('MoldTouchPos', 2)); cg.appendChild(unit('mm'));
    cg.appendChild(lab('T.độ')); cg.appendChild(lab('')); cg.appendChild(na('Tốc độ đóng')); cg.appendChild(lab('')); cg.appendChild(na('Tốc độ bảo vệ')); cg.appendChild(na('Tốc độ chạm K')); cg.appendChild(unit('mm/s'));
    var dong = panel([lab('ĐÓNG', 'fname'), box('MoldCloseSteps', 0, 'sm'), lab('bước')], [cg,
      row([lab('Bảo vệ – thời gian'), box('MoldProtectTime', 2), unit('giây')]),
      row([lab('TG mở (K)'), box('MoldOpenDelay', 2), unit('giây'), lab('Lực / moment kẹp', 'gap'), box('ClampForce', 1), unit('Ton')])]);
    var og = h('div', { class: 'fgrid', style: 'grid-template-columns:90px 80px 26px 80px 80px 80px 40px' });
    ['', 'Mở hết', '', '3', '2', '1', ''].forEach(function (t) { og.appendChild(h('span', { class: 'fh', text: t })); });
    og.appendChild(lab('V.trí')); og.appendChild(box('MoldOpenFull', 2)); og.appendChild(lab('')); og.appendChild(box('MoldOpenPos3', 2)); og.appendChild(box('MoldOpenPos2', 2)); og.appendChild(box('MoldOpenPos1', 2)); og.appendChild(unit('mm'));
    og.appendChild(lab('T.độ')); og.appendChild(na('Tốc độ mở hết')); og.appendChild(lab('')); og.appendChild(na('Tốc độ mở 3')); og.appendChild(na('Tốc độ mở 2')); og.appendChild(na('Tốc độ mở 1')); og.appendChild(unit('mm/s'));
    var mo = panel([lab('MỞ', 'fname'), box('MoldOpenSteps', 0, 'sm'), lab('bước')], [og]);
    var pg = h('div', { class: 'fgrid', style: 'grid-template-columns:70px 90px 40px 70px 90px 40px' });
    ['', 'Lùi lại', '', '', 'Tiến', ''].forEach(function (t) { pg.appendChild(h('span', { class: 'fh', text: t })); });
    pg.appendChild(lab('V.trí')); pg.appendChild(na('Vị trí lùi pin')); pg.appendChild(unit('mm')); pg.appendChild(lab('V.trí')); pg.appendChild(na('Vị trí tiến pin')); pg.appendChild(unit('mm'));
    pg.appendChild(lab('T.độ')); pg.appendChild(na('Tốc độ lùi pin')); pg.appendChild(unit('mm/s')); pg.appendChild(lab('T.độ')); pg.appendChild(na('Tốc độ tiến pin')); pg.appendChild(unit('mm/s'));
    pg.appendChild(lab('Đợi')); pg.appendChild(box('EjectRetWait', 2)); pg.appendChild(unit('giây')); pg.appendChild(lab('Đợi')); pg.appendChild(box('EjectFwdTime', 2)); pg.appendChild(unit('giây'));
    var pin = panel([lab('PIN ĐẨY', 'fname'), raw('EjectMode', { 0: 'TẮT', 1: '1 bước', 2: '2 bước A', 3: '2 bước B', 4: '2 bước C', 98: '2 bước D' }),
      lab('Độ trễ', 'gap'), box('EjectDelay', 2), unit('giây')], [pg,
      row([lab('Bắt đầu đẩy'), raw('EjectStartMode', { 6: 'Mở hết', 4: 'Cài đặt' }), box('EjectStartPos', 2), unit('mm'),
        lab('Lực đẩy MAX', 'gap'), box('EjectForceMax', 0), unit('%'), box('EjectForceMax2', 0, 'sm'), unit('%')])]);
    return [dong, mo, pin];
  }

  // ---------------- cột HIỆN TẠI + bảng shot
  var st = STATUS[L.Status || 0] || STATUS[0];
  var side = h('div', { class: 'fside' }, [
    h('div', { class: 'fst', text: 'HIỆN TẠI' }),
    h('div', { class: 'fkv' }, [lab('Trạng thái'), h('b', { text: st.text, style: 'color:' + st.color })]),
    h('div', { class: 'fkv' }, [lab('Bộ đếm shot'), h('b', { text: L.ShotCount === null || L.ShotCount === undefined ? '–' : String(L.ShotCount) })]),
    h('div', { class: 'fkv' }, [lab('TG chu kì'), h('b', { text: L.LastCycleSec ? f(L.LastCycleSec, 2) : '–' })]),
    h('div', { class: 'fkv' }, [lab('Chu kì chuẩn'), h('b', { text: L.StdCycleSec ? f(L.StdCycleSec, 2) : '–' })]),
    h('div', { class: 'fst', text: '1 CHU KÌ' }),
    h('div', { class: 'fkv', title: 'InjPressPeak' + (U['InjPressPeak'] ? ' · đọc lúc ' + fmtDT(U['InjPressPeak']) : '') }, [lab('Áp đỉnh'), h('b', { text: V['InjPressPeak'] === undefined ? '–' : f(V['InjPressPeak'], 0) })]),
    h('div', { class: 'fkv', title: 'Cushion_mm' + (U['Cushion_mm'] ? ' · đọc lúc ' + fmtDT(U['Cushion_mm']) : '') }, [lab('Đệm MIN'), h('b', { text: V['Cushion_mm'] === undefined ? '–' : f(V['Cushion_mm'], 2) })]),
    h('div', { class: 'fkv', title: 'ChargeEnd_mm' + (U['ChargeEnd_mm'] ? ' · đọc lúc ' + fmtDT(U['ChargeEnd_mm']) : '') }, [lab('Vị trí V-P'), h('b', { text: V['ChargeEnd_mm'] === undefined ? '–' : f(V['ChargeEnd_mm'], 2) })]),
    h('div', { class: 'fkv', title: 'VPPressAct' + (U['VPPressAct'] ? ' · đọc lúc ' + fmtDT(U['VPPressAct']) : '') }, [lab('Áp V-P'), h('b', { text: V['VPPressAct'] === undefined ? '–' : f(V['VPPressAct'], 0) })]),
    h('div', { class: 'fkv', title: 'PlastStartPos_mm' + (U['PlastStartPos_mm'] ? ' · đọc lúc ' + fmtDT(U['PlastStartPos_mm']) : '') }, [lab('B.đầu đùn'), h('b', { text: V['PlastStartPos_mm'] === undefined ? '–' : f(V['PlastStartPos_mm'], 2) })]),
    h('div', { class: 'fkv', title: 'InjTime_s' + (U['InjTime_s'] ? ' · đọc lúc ' + fmtDT(U['InjTime_s']) : '') }, [lab('TG phun'), h('b', { text: V['InjTime_s'] === undefined ? '–' : f(V['InjTime_s'], 3) })]),
    h('div', { class: 'fkv', title: 'ChargeTime_s' + (U['ChargeTime_s'] ? ' · đọc lúc ' + fmtDT(U['ChargeTime_s']) : '') }, [lab('TG đùn'), h('b', { text: V['ChargeTime_s'] === undefined ? '–' : f(V['ChargeTime_s'], 2) })]),
    h('div', { class: 'fkv', title: 'PlastEndPos_mm' + (U['PlastEndPos_mm'] ? ' · đọc lúc ' + fmtDT(U['PlastEndPos_mm']) : '') }, [lab('Cuối đùn'), h('b', { text: V['PlastEndPos_mm'] === undefined ? '–' : f(V['PlastEndPos_mm'], 2) })]),
    h('div', { class: 'fkv', title: 'Backflow_mm' + (U['Backflow_mm'] ? ' · đọc lúc ' + fmtDT(U['Backflow_mm']) : '') }, [lab('Dòng ngược'), h('b', { text: V['Backflow_mm'] === undefined ? '–' : f(V['Backflow_mm'], 2) })]),
    h('div', { class: 'fst', text: 'CA / ITEM' }),
    h('div', { class: 'fkv' }, [lab('Shot ca'), h('b', { text: L.ShiftShots === null || L.ShiftShots === undefined ? '–' : String(L.ShiftShots) })]),
    h('div', { class: 'fkv' }, [lab('Shot item'), h('b', { text: L.ItemShots === null || L.ItemShots === undefined ? '–' : String(L.ItemShots) })]),
    h('div', { class: 'fkv' }, [lab('OEE'), h('b', { text: L.OEE === null || L.OEE === undefined ? '–' : f(L.OEE * 100, 0) + '%' })])]);
  var sh = d.shots || [];
  var SC = [['InjTime_s', 3], ['ChargeTime_s', 2], ['ChargeEnd_mm', 2], ['VPPressAct', 0], ['Cushion_mm', 2], ['PlastStartPos_mm', 2], ['InjPressPeak', 0]];
  function shotP(r) { try { return r.Params ? JSON.parse(r.Params) || {} : {}; } catch (e) { return {}; } }
  function pv(p, tag, dec) { var v = p[tag]; return v === null || v === undefined || isNaN(v) ? '–' : f(v, dec); }
  var tb = h('table', { class: 'fshots' }, [h('thead', null, h('tr', null, ['Số SHOT', 'Thời điểm', 'TG phun', 'TG đùn', 'Vị trí V-P', 'Áp V-P', 'Đệm MIN', 'B.đầu đùn', 'Áp đỉnh', 'TG chu kỳ (s)', 'Số shot ghi'].map(function (t) { return h('th', { text: t }); }))),
    h('tbody', null, sh.length ? sh.map(function (r) {
      var p = shotP(r);
      return h('tr', null, [h('td', { text: r.ShotCount === null ? '' : String(r.ShotCount) }), h('td', { text: fmtDT(r.Ts) })].concat(
        SC.map(function (c) { return h('td', { text: pv(p, c[0], c[1]) }); }),
        [h('td', { text: r.CycleTimeSec ? f(r.CycleTimeSec, 2) : '–' }), h('td', { text: String(r.ShotDelta) })]));
    }) : [h('tr', null, h('td', { colspan: 11, text: 'Chưa có shot nào.' }))])]);

  var TABS = [['inject', 'PHUN\nLẤY NHỰA'], ['temp', 'NHIỆT ĐỘ'], ['mold', 'KHUÔN\nPIN ĐẨY'], ['all', 'TẤT CẢ\nTHÔNG SỐ']];
  var tabs = h('div', { class: 'ftabs' }, TABS.map(function (t) { return h('button', { class: t[0] === d.tab ? 'on' : '', text: t[1], onclick: function () { onTab(t[0]); } }); }));
  function wrapPage(kids, active) {
    return h('div', {
      class: 'fpage',
      style: 'grid-area:1/1;display:flex;flex-direction:column;gap:inherit;min-width:0;' +
        (active ? '' : 'visibility:hidden;pointer-events:none;')
    }, kids);
  }
  var pages = d.tab === 'temp'
    ? [wrapPage(pageInject(), false), wrapPage(pageTemp(), true)]
    : d.tab === 'mold'
      ? [wrapPage(pageInject(), false), wrapPage(pageMold(), true)]
      : [wrapPage(pageInject(), true)];
  var main = h('div', { class: 'fmain', style: 'display:grid;flex:1' }, pages);
  var legend = h('div', { class: 'flegend' }, [h('span', { class: 'fv chg', text: '0.00' }), ' đổi trong 24 giờ qua (rê chuột xem giá trị cũ) · ', h('span', { class: 'fv na', text: '—' }), ' máy chưa gửi giá trị (FOCAS / MOLD24) · rê chuột trên ô để xem tên tag']);
  return h('div', { class: 'fanuc' }, [head, h('div', { class: 'fbody', style: 'align-items:stretch' }, [h('div', { class: 'fleft', style: 'display:flex;flex-direction:column' }, [main, tabs]), side]), legend, h('div', { class: 'fbottom' }, tb)]);
  
  //var main = h('div', { class: 'fmain' }, d.tab === 'temp' ? pageTemp() : d.tab === 'mold' ? pageMold() : pageInject());
  //var legend = h('div', { class: 'flegend' }, [h('span', { class: 'fv chg', text: '0.00' }), ' đổi trong 24 giờ qua (rê chuột xem giá trị cũ) · ', h('span', { class: 'fv na', text: '—' }), ' máy chưa gửi giá trị (FOCAS / MOLD24) · rê chuột trên ô để xem tên tag']);
  //return h('div', { class: 'fanuc' }, [head, h('div', { class: 'fbody' }, [h('div', { class: 'fleft' }, [main, tabs]), side]), legend, h('div', { class: 'fbottom' }, tb)]);
}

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

/* Màn hình kiểu máy SUMITOMO (27/11/2026 – anh Sơn): Tra cứu thông số → "Giá trị hiện tại (mọi thông số)", cùng chỗ màn hình FANUC.
   Bố trí như màn hình Z-INJ / TEMP / CLAMP dưới máy. Giá trị cài đặt dùng tên chung với FANUC (HoldPress1, InjSpeed1… – SQL 48);
   máy gửi -0.01 cho ô OFF. d = { cur: [{name, kind, value, updatedAt}], live: dòng /api/overview, shots: [...], changes: [...], tab } */
function isSumiSet(rows) { return rows.some(function (r) { return r.name === 'TempH301'; }); }
function sumiScreen(d, onTab) {
  var V = {}, U = {}, CH = {}, tab = ['zinj', 'temp', 'clamp'].indexOf(d.tab) >= 0 ? d.tab : 'zinj';
  d.cur.forEach(function (r) { V[r.name] = r.value === null ? null : Number(r.value); U[r.name] = r.updatedAt; });
  (d.changes || []).forEach(function (c) { if (!CH[c.ParamName]) CH[c.ParamName] = c; });     // lần đổi gần nhất (danh sách mới → cũ)
  function has(n) { return V[n] !== undefined && V[n] !== null; }
  function f(n, dec) {
    if (!has(n)) return '–';
    var x = V[n];
    if (x < 0 && x > -0.02) return 'OFF';
    return dec === undefined ? pnum(n, x) : num(x, dec);
  }
  function tip(n, dec) {
    var c = CH[n];
    return n + (has(n) ? ' = ' + V[n] + (U[n] ? ' · đọc lúc ' + fmtDT(U[n]) : '') : ' – máy chưa gửi') +
      (c ? '\nĐổi lúc ' + fmtDT(c.Ts) + ': ' + num(c.OldValue, dec) + ' → ' + num(c.NewValue, dec) : '');
  }
  function act(label, n, dec, u) { return h('tr', { title: tip(n, dec) }, [h('td', { class: 'sl', text: label }), h('td', { class: 'sa', text: f(n, dec) }), h('td', { class: 'su', text: u || '' })]); }
  function cell(n, dec) { return h('td', { class: 'ss' }, h('span', { class: CH[n] ? 'chg' : '', text: f(n, dec), title: tip(n, dec) })); }
  function table(title, heads, rows, cls) {
    return h('div', { class: 'sblk ' + (cls || '') }, [title ? h('div', { class: 'sbt', text: title }) : null,
      h('div', { class: 'sscroll' }, h('table', null, [heads ? h('tr', null, [h('td')].concat(heads.map(function (x) { return h('td', { class: 'sh', text: x }); }))) : null]
        .concat(rows.map(function (r) { return h('tr', null, [h('td', { class: 'sl', text: r[0] })].concat(r[1].map(function (n) { return cell(n, r[2]); })).concat([h('td', { class: 'su', text: r[3] || '' })])); }))))]);
  }
  function actBlk(title, rows) { return h('div', { class: 'sblk sact' }, [h('div', { class: 'sbt', text: title }), h('table', null, rows)]); }
  function zinj() {
    return [h('div', { class: 'sgrid4' }, [
      actBlk('Position actual', [act('Fill start', 'S301_mm', 2, 'mm'), act('V-P switch', 'ChargeEnd_mm', 2, 'mm'), act('Cushion', 'Cushion_mm', 2, 'mm'),
        act('Hold end', 'CushionEnd_mm', 2, 'mm'), act('Plast start', 'PlastStartPos_mm', 2, 'mm')]),
      actBlk('Pres force actual', [act('Fill peak pres', 'InjPressPeak', 0, 'kgf/cm²'), act('All peak pres', 'CyclePeakPress', 0, 'kgf/cm²'),
        act('Pack pres', 'HoldPressPeak', 0, 'kgf/cm²'), act('Plast start pres', 'PlastStartPress', 0, 'kgf/cm²'), act('Clamp force', 'ClampForceAct', 0, 'tf')]),
      actBlk('Time actual', [act('Cycle time', 'CycleTime_s', 1, 's'), act('Fill time', 'InjTime_s', 3, 's'), act('Plast time', 'ChargeTime_s', 2, 's'),
        act('Fill + hold', 'FillHoldTime_s', 2, 's'), act('Plast torq', 'ScrewTorqueAct', 1, '%')])]),
      h('div', { class: 'sgrid2' }, [
        table('Hold Pres. (tốc độ ' + f('HoldSpeedMax', 1) + ' mm/s)', ['4th', '3rd', '2nd', '1st'],
          [['Time', ['HoldTime4', 'HoldTime3', 'HoldTime2', 'HoldTime1'], 2, 's'], ['Pres.', ['HoldPress4', 'HoldPress3', 'HoldPress2', 'HoldPress1'], 0, 'kgf/cm²']]),
        table('Filling (Pres. ' + f('InjPressMax', 0) + ' kgf/cm², áp V-P ' + f('VPPress', 0) + ')', ['V-P', '4th', '3rd', '2nd', '1st sts'],
          [['Pos.', ['VPPos', 'InjPos4', 'InjPos3', 'InjPos2', 'InjPos1'], 2, 'mm'], ['Vel.', ['InjSpeed5', 'InjSpeed4', 'InjSpeed3', 'InjSpeed2', 'InjSpeed1'], 1, 'mm/s']])]),
      h('div', { class: 'sgrid2' }, [
        table(null, null, [['Cooling', ['CoolTime'], 1, 's'], ['Interval', ['IntervalTime'], 1, 's'], ['Fill delay', ['InjDelay'], 2, 's'], ['Plast delay', ['RecDelay'], 2, 's']], 'snarrow'),
        table('Plast. (Pull back ' + f('Decompress', 2) + ' mm, sau định lượng ' + f('DecompAfterRec', 2) + ' mm)', ['1st', '2nd', 'Plast.'],
          [['Pos.', ['RecPos2', 'RecPos3', 'RecStroke'], 2, 'mm'], ['Back pres.', ['BackPress2', 'BackPress3', 'BackPress4'], 0, 'kgf/cm²'],
            ['Rev.', ['ScrewRpm2', 'ScrewRpm3', 'ScrewRpm4'], 0, 'rpm']])])];
  }
  function temp() {
    var zones = [['15', 'TempH306', 'TempNozzle'], ['5', 'TempH305', 'TempN1'], ['4', 'TempH304', 'TempN2'], ['3', 'TempH303', 'TempN3'],
      ['2', 'TempH302', 'TempN4'], ['1', 'TempH301', 'TempN5'], ['Water', 'TempH307', 'TempHopper']]
      .filter(function (z) { return V[z[2]] > 0 || V[z[1]] > 0; });       // vùng không dùng (cài 0, thực 0) – bỏ như màn hình máy
    var dev = zones.map(function (z) {
      var a = V[z[1]], s = V[z[2]];
      if (!has(z[1]) || !(s > 0)) return h('td', { class: 'ss' });
      var dd = a - s;
      return h('td', { class: 'ss' }, h('span', { class: Math.abs(dd) > 10 ? 'sbad' : 'sok', text: (dd >= 0 ? '+' : '') + num(dd, 1) }));
    });
    var rows = [h('tr', null, [h('td')].concat(zones.map(function (z) { return h('td', { class: 'sh', text: z[0] }); })).concat([h('td')])),
      h('tr', null, [h('td', { class: 'sl', text: 'Actual value' })].concat(zones.map(function (z) { return h('td', { class: 'sa', text: f(z[1], 1), title: tip(z[1], 1) }); })).concat([h('td', { class: 'su', text: '°C' })])),
      h('tr', null, [h('td', { class: 'sl', text: 'Process (set)' })].concat(zones.map(function (z) { return cell(z[2], 1); })).concat([h('td', { class: 'su', text: '°C' })])),
      h('tr', null, [h('td', { class: 'sl', text: 'Lệch' })].concat(dev).concat([h('td', { class: 'su', text: '°C' })]))];
    var extra = [['Khuôn 1', 'TempMold1', 'TempMoldSet1'], ['Khuôn 2', 'TempMold2', 'TempMoldSet2'], ['Nhựa', 'TempResin'], ['Dầu', 'TempOil']]
      .filter(function (x) { return V[x[1]] || (x[2] && V[x[2]] > 0); });
    return [h('div', { class: 'sblk' }, [h('div', { class: 'sbt', text: 'ZONE' }), h('div', { class: 'sscroll' }, h('table', { class: 'stemp' }, rows))]),
      extra.length ? actBlk('Nhiệt khác', extra.map(function (x) { return act(x[0] + (x[2] ? ' (cài ' + f(x[2], 1) + ')' : ''), x[1], 1, '°C'); })) : null];
  }
  function clamp() {
    return [h('div', { class: 'sgrid4' }, [
      actBlk('Real time', [act('Clamp force', 'ClampForceAct', 0, 'tf'), act('Mold space', 'MoldSpacePos_mm', 1, 'mm'), act('Screw rev.', 'ScrewRpmAct', 0, 'rpm'),
        act('Plast torq', 'ScrewTorqueAct', 1, '%')]),
      actBlk('Time actual', [act('Mold open time', 'MoldOpenTime_s', 2, 's'), act('Mold close time', 'MoldCloseTime_s', 2, 's'), act('Total ej. time', 'EjectTotalTime_s', 2, 's'),
        act('Cycle time', 'CycleTime_s', 1, 's')]),
      actBlk('Khác', [act('Nozzle touch', 'NozzleTouchTime_s', 2, 's'), act('Interval thực tế', 'IntervalAct_s', 2, 's'), act('Xả áp', 'DecompTime_s', 2, 's'),
        act('Shot counter', 'ShotCount', 0, '')])])];
  }
  var L = d.live || {}, last = null;
  d.cur.forEach(function (r) { if (r.updatedAt && (!last || r.updatedAt > last)) last = r.updatedAt; });
  var head = h('div', { class: 'shead' }, [
    h('div', null, [h('span', { class: 'slogo', text: 'SUMITOMO ' + (L.Model || 'iii') }), h('div', { class: 'smold', text: 'Khuôn: ' + (L.MoldCode ? (L.MoldModel || L.MoldItem ? (L.MoldModel || '') + ' / ' + (L.MoldItem || '') + (L.MoldNo ? ' #' + L.MoldNo : '') : L.MoldCode) : 'chưa khai báo') })]),
    h('b', { class: 'smach', text: 'Máy ' + (L.MachineCode || '') }),
    h('span', { class: 'hint', text: last ? 'cập nhật ' + fmtDT(last).slice(0, 19) : '' })]);
  //var body = h('div', { class: 'sbody' }, tab === 'temp' ? temp() : tab === 'clamp' ? clamp() : zinj());
  // sua giao dien
  function wrapPage(kids, active) {
    return h('div', {
      class: 'spage',
      style: 'grid-area:1/1;display:flex;flex-direction:column;gap:inherit;min-width:0;' +
        (active ? '' : 'visibility:hidden;pointer-events:none;')
    }, kids);
  }
  var pages = tab === 'temp'
    ? [wrapPage(zinj(), false), wrapPage(temp(), true)]
    : tab === 'clamp'
      ? [wrapPage(zinj(), false), wrapPage(clamp(), true)]
      : [wrapPage(zinj(), true)];
  var body = h('div', { class: 'sbody', style: 'display:grid' }, pages);
  
  var tabs = h('div', { class: 'stabs' }, [['zinj', 'Z-INJ.'], ['temp', 'TEMP.'], ['clamp', 'CLAMP'], ['all', 'TẤT CẢ THÔNG SỐ']].map(function (t) {
    return h('button', { type: 'button', class: t[0] === tab ? 'on' : '', text: t[1], onclick: function () { onTab(t[0]); } });
  }));
  var legend = h('div', { class: 'slegend' }, [h('span', { class: 'chg', text: '0.00' }), ' đổi trong 24 giờ qua (rê chuột xem giá trị cũ) · OFF = tắt trên máy · – = máy chưa gửi · rê chuột trên ô để xem tên thông số']);
  var sh = d.shots || [];
  var tb = h('table', { class: 'fshots' }, [h('thead', null, h('tr', null, ['Số SHOT', 'Thời điểm', 'TG chu kỳ (s)', 'Số shot ghi'].map(function (t) { return h('th', { text: t }); }))),
    h('tbody', null, sh.length ? sh.map(function (r) { return h('tr', null, [h('td', { text: r.ShotCount === null ? '' : String(r.ShotCount) }), h('td', { text: fmtDT(r.Ts) }),
      h('td', { text: r.CycleTimeSec ? num(r.CycleTimeSec, 2) : '–' }), h('td', { text: String(r.ShotDelta) })]); }) : [h('tr', null, h('td', { colspan: 4, text: 'Chưa có shot nào.' }))])]);
  return h('div', { class: 'sumi' }, [head, body, tabs, legend, h('div', { class: 'sbottom' }, tb)]);
}

function groupOeeByShift(rows) {
  var groups = [], map = Object.create(null);
  (rows || []).forEach(function (r) {
    var k = r.ShiftDate + '|' + r.ShiftName, g = map[k];
    if (!g) {
      g = { ShiftDate: r.ShiftDate, ShiftId: r.ShiftId, ShiftStart: r.ShiftStart, ShiftEnd: r.ShiftEnd, ShiftName: r.ShiftName, CrewCode: r.CrewCode, CrewName: r.CrewName, Machines: 0, Shots: 0, TotalParts: 0, RejectParts: 0,
        PlannedSec: 0, PlannedStopSec: 0, RunSec: 0, IdleSec: 0, AlarmSec: 0, OfflineSec: 0, _pNum: 0, _pDen: 0, _rows: [] };
      map[k] = g; groups.push(g);
    }
    r.StopTotSec = Math.max(0, (r.PlannedSec || 0) - (r.RunSec || 0));          // Tổng dừng = Kế hoạch − Chạy (gồm dừng, lỗi, mất kết nối) = (1 − HS thời gian) × Kế hoạch
    r.StopPct = (r.PlannedSec || 0) > 0 ? r.StopTotSec / r.PlannedSec : null;
    g.Machines += 1;
    g.Shots += r.Shots || 0;
    g.TotalParts += r.TotalParts || 0;
    g.RejectParts += r.RejectParts || 0;
    g.PlannedSec += r.PlannedSec || 0;
    g.PlannedStopSec += r.PlannedStopSec || 0;
    g.RunSec += r.RunSec || 0;
    g.IdleSec += r.IdleSec || 0;
    g.AlarmSec += r.AlarmSec || 0;
    g.OfflineSec += r.OfflineSec || 0;
    if (r.Performance !== null && r.Performance !== undefined && (r.RunSec || 0) > 0) {
      g._pNum += r.Performance * r.RunSec;
      g._pDen += r.RunSec;
    }
    g._rows.push(r);
  });
  groups.forEach(function (g) {
    g.Availability = g.PlannedSec > 0 ? Math.min(1, g.RunSec / g.PlannedSec) : null;
    g.StopTotSec = Math.max(0, g.PlannedSec - g.RunSec);                         // cộng từ tổng, không lấy trung bình %
    g.StopPct = g.PlannedSec > 0 ? g.StopTotSec / g.PlannedSec : null;
    g.Performance = g._pDen > 0 ? g._pNum / g._pDen : (g.Availability !== null ? 1 : null);
    g.Quality = g.TotalParts > 0 ? Math.min(1, (g.TotalParts - Math.min(g.RejectParts, g.TotalParts)) / g.TotalParts) : (g.Availability !== null ? 1 : null);
    g.OEE = g.Availability === null ? null : (g.RunSec === 0 ? 0 : g.Availability * g.Performance * g.Quality);
    delete g._pNum; delete g._pDen;
  });
  return groups;
}

function pageOee(page) {
  var L = state.lookups, machine = sel(L.machines, null, true), crew = crewSel(), from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }), to = h('input', { type: 'date', value: dateInput(new Date()) });
  var hrs = function (v) { return num(v / 3600, 2); };
  var effFmt = function (v) {
    if (v === null || v === undefined) return '';
    return h('span', { style: 'font-weight:600;color:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) });
  };
  var r6 = function (v) { return Math.round(v * 1e6) / 1e6; };
  var stopFmt = function (v) {                                   // Tỉ lệ dừng = 1 − A: tô màu theo ngưỡng HS thời gian (ít dừng = xanh)
    if (v === null || v === undefined) return '';
    return h('span', { style: 'font-weight:600;color:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(r6(1 - v))]), text: pct(v) });
  };
  var stopTxt = function (r) { return r.StopPct === null || r.StopPct === undefined ? '' : ' · Dừng ' + p0(r.StopPct) + '% (' + num(r.StopTotSec / 3600, 1) + 'h)'; };
  var oeeColFmt = function (v) {
    return v === null || v === undefined ? '' : h('span', { class: 'badge', style: 'background:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) });
  };
  var cols = [{ key: 'ShiftDate', label: 'Ngày', fmt: fmtD }, { key: 'ShiftName', label: 'Ca' }, { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt }, { key: 'MachineCode', label: 'Máy' }, { key: 'Shots', label: 'Shot', num: true },
    { key: 'TotalParts', label: 'Sản phẩm', num: true }, { key: 'RejectParts', label: 'Lỗi', num: true }, { key: 'PlannedSec', label: 'Kế hoạch (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'PlannedStopSec', label: 'Dừng có KH (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'RunSec', label: 'Chạy (h)', num: true, fmt: hrs, csv: hrs }, { key: 'IdleSec', label: 'Dừng (h)', num: true, fmt: hrs, csv: hrs }, { key: 'AlarmSec', label: 'Lỗi (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'OfflineSec', label: 'Mất KN (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'StopTotSec', label: 'Tổng dừng (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'StopPct', label: 'Tỉ lệ dừng', num: true, fmt: stopFmt, csv: pct },
    { key: 'Availability', label: 'HS thời gian', num: true, fmt: effFmt, csv: pct },
    { key: 'Performance', label: 'HS tính năng', num: true, fmt: effFmt, csv: pct },
    { key: 'OEE', label: 'HS tổng hợp', num: true, fmt: oeeColFmt, csv: function (v) { return v === null ? '' : v; } }];
  var p0 = function (v) { return v === null || v === undefined ? '–' : num(v * 100, 0); };
  var sumCols = cols.slice(0, 3).concat([{ key: 'Machines', label: 'Số máy', num: true }], cols.slice(4), [
    { key: 'PlanQty', label: 'KH ca (sp)', num: true },
    { key: 'PlanProd', label: 'TT theo KH (sp)', num: true },
    { key: 'PlanPct', label: 'Đạt KH', num: true, csv: pct, fmt: function (v, r) {
      var t = v === null || v === undefined ? '' : pct(v);
      if (!r || !r.PlanChanges) return t;
      var dStr = (r.PlanDelta > 0 ? '+' : '') + num(r.PlanDelta || 0, 0);
      var oldPctTxt = r.OrigPlanQty > 0 ? pct((r.PlanProd || 0) / r.OrigPlanQty) : '–';
      var tip = 'KHSX đổi ' + r.PlanChanges + ' lần · KH ban đầu: ' + num(r.OrigPlanQty || 0, 0) + ' (' + oldPctTxt + ') → KH mới: ' + num(r.PlanQty || 0, 0) + ' (' + (t || '–') + '). Bấm xem lịch sử đổi KHSX.';
      var dIso = String(r.ShiftDate || '').slice(0, 10);
      var b = h('button', { type: 'button', class: 'oee-pchg' + (r.PlanDelta < 0 ? ' dec' : ''), title: tip, text: 'KH đổi ' + dStr, onclick: function (e) {
        e.stopPropagation();
        location.hash = '#analysis?tab=planchg&from=' + encodeURIComponent(dIso) + '&to=' + encodeURIComponent(dIso);
      } });
      return h('span', { class: 'oee-pwrap' }, [h('span', { text: t }), b]);
    } }
  ]);
  function calcPeriodOee(rows) {
    var pl = 0, run = 0, pNum = 0, pDen = 0, parts = 0, rej = 0;
    (rows || []).forEach(function (r) {
      pl += r.PlannedSec || 0; run += r.RunSec || 0;
      parts += r.TotalParts || 0; rej += r.RejectParts || 0;
      if (r.Performance !== null && r.Performance !== undefined && (r.RunSec || 0) > 0) {
        pNum += r.Performance * r.RunSec; pDen += r.RunSec;
      }
    });
    var A = pl > 0 ? Math.min(1, run / pl) : null;
    var P = pDen > 0 ? pNum / pDen : (A !== null ? 1 : null);
    var Q = parts > 0 ? Math.min(1, (parts - Math.min(rej, parts)) / parts) : (A !== null ? 1 : null);
    var O = A === null ? null : (run === 0 ? 0 : A * P * Q);
    var stopSec = Math.max(0, pl - run);
    return { A: A, P: P, Q: Q, O: O, S: pl > 0 ? stopSec / pl : null, stopSec: stopSec, planSec: pl };
  }
  function oeeKpiBox(label, val, tip) {
    var col = val === null || val === undefined ? 'var(--dim)' : ['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(val)];
    return h('div', { class: 'anabox', title: tip || '' }, [
      h('div', { class: 'anal', text: label }),
      h('div', { class: 'anav', style: 'color:' + col, text: val === null || val === undefined ? '–' : pct(val) })
    ]);
  }
  function stopKpiBox(S, stopSec, planSec) {
    var col = S === null || S === undefined ? 'var(--dim)' : ['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(r6(1 - S))], none = S === null || S === undefined;
    return h('div', { class: 'anabox', title: 'Tổng dừng ÷ Giờ kế hoạch = 1 − HS thời gian (gồm dừng, lỗi, mất kết nối)' }, [
      h('div', { class: 'anal', text: 'Tỉ lệ dừng' }),
      h('div', { class: 'anav', style: 'color:' + col }, [h('span', { text: none ? '–' : pct(S) }), none ? null : h('span', { class: 'anasub', text: ' (' + num(stopSec / 3600, 2) + ' / ' + num(planSec / 3600, 2) + ' h)' })])
    ]);
  }
  var detailOpts = { mobile: function (r) {                          // điện thoại: 1 dòng / ca – chạm để xem đủ
    return mline(r.MachineCode + ' · ' + r.ShiftName, fmtD(r.ShiftDate).slice(0, 5) + ' · ' + num(r.TotalParts) + ' sp' + (r.RejectParts ? ' (' + num(r.RejectParts) + ' lỗi)' : '') +
      (r.PlannedStopSec > 0 ? ' · KH dừng ' + num(r.PlannedStopSec / 3600, 1) + 'h' : '') + stopTxt(r) +
      ' · TG ' + p0(r.Availability) + '% · TN ' + p0(r.Performance) + '% · CL ' + p0(r.Quality) + '%', oeeBadge(r.OEE));
  } };
  var oeeRows = [], oeeXlBtn;
  var reload = listPage(page, { csvName: 'OEE', cols: cols, noCsv: true, barClass: 'anabar',
    filters: [h('div', { class: 'af afm' }, mfield(machine)), crew ? h('div', { class: 'af' }, field('Tổ', crew)) : null, h('div', { class: 'af' }, field('Từ ngày', from)), h('div', { class: 'af' }, field('Đến ngày', to))],
    barTail: [oeeXlBtn = btn('Xuất Excel', function () {
      var dm = function (v) { return String(v).split('-').reverse().join('-'); }, lab = function (s, all) { return s && s.value !== '' ? s.options[s.selectedIndex].text : all; };
      oeeExportExcel({ rows: oeeRows, from: from.value, to: to.value, machineLabel: lab(machine, 'Tất cả'), crewLabel: lab(crew, 'Tất cả'), button: oeeXlBtn,
        machine: machine.value, crew: crew ? crew.value : '', file: 'OEE_' + dm(from.value) + '_' + dm(to.value) + '.xlsx' });
    }, '', 'file-spreadsheet'), dateChips(from, to, function () { reload(); })],
    url: function () { return '/api/oee?' + qs({ machine: machine.value, crew: crew ? crew.value : '', from: from.value + 'T00:00', to: to.value + 'T23:59:59' }); },
    render: function (rows, out) {
      oeeRows = rows;
      var sumRows = groupOeeByShift(rows), inSum = true, curEl;
      var period = calcPeriodOee(rows);
      function sumView() {
        var wrap = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0;gap:8px' });
        if (sumRows.length) {
          wrap.appendChild(h('div', { class: 'anakpi' }, [
            oeeKpiBox('Hiệu suất thời gian (A)', period.A, 'Giờ chạy ÷ Giờ kế hoạch (đo mức độ dừng máy)'),
            stopKpiBox(period.S, period.stopSec, period.planSec),
            oeeKpiBox('Hiệu suất tính năng (P)', period.P, 'Giờ chạy chuẩn ÷ Giờ chạy thực (đo tốc độ chu kỳ)'),
            oeeKpiBox('Chất lượng (Q)', period.Q, 'Sản phẩm đạt ÷ Tổng sản phẩm'),
            oeeKpiBox('Hiệu suất tổng hợp (OEE)', period.O, 'Hiệu suất thời gian × Hiệu suất tính năng × Chất lượng')
          ]));
        }
        wrap.appendChild(grid(sumRows, sumCols, { onRow: showDetail, sortId: 'oee-shift', mobile: function (r) {
          return mline(fmtD(r.ShiftDate).slice(0, 5) + ' · ' + r.ShiftName, r.Machines + ' máy · ' + num(r.TotalParts) + ' sp' + (r.RejectParts ? ' (' + num(r.RejectParts) + ' lỗi)' : '') + (r.PlanPct !== null && r.PlanPct !== undefined ? ' · Đạt KH ' + p0(r.PlanPct) + '%' : '') + stopTxt(r) + ' · TG ' + p0(r.Availability) + '% · TN ' + p0(r.Performance) + '% · CL ' + p0(r.Quality) + '%', oeeBadge(r.OEE));
        } }));
        return wrap;
      }
      function back() { inSum = true; clear(out); curEl = sumView(); out.appendChild(curEl); }
      function showDetail(g) {
        inSum = false;
        clear(out);
        var detCols = [
          { key: 'MachineCode', label: 'Máy' },
          { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt },
          { key: 'MoldName', label: 'Khuôn / Sản phẩm', wrap: true },
          { key: 'Cavity', label: 'Cav', num: true },
          { key: 'PlanQty', label: 'KH ca', num: true },
          { key: 'Shots', label: 'Shot', num: true },
          { key: 'TotalParts', label: 'Sản phẩm', num: true },
          { key: 'RejectParts', label: 'Lỗi', num: true },
          { key: 'PlanPct', label: 'Đạt KH', num: true, fmt: pct },
          { key: 'RunSec', label: 'Chạy (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'IdleSec', label: 'Dừng (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'AlarmSec', label: 'Lỗi (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'OfflineSec', label: 'Mất KN (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'StopTotSec', label: 'Tổng dừng (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'StopPct', label: 'Tỉ lệ dừng', num: true, fmt: stopFmt, csv: pct },
          { key: 'Availability', label: 'HS thời gian', num: true, fmt: effFmt, csv: pct },
          { key: 'Performance', label: 'HS tính năng', num: true, fmt: effFmt, csv: pct },
          { key: 'OEE', label: 'HS tổng hợp', num: true, fmt: oeeColFmt, csv: function (v) { return v === null ? '' : v; } }
        ];
        var xlBtn, detData = null, sumWrap = h('div', { class: 'oeesum' }), tblWrap = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
        var shDateStr = String(g.ShiftDate).slice(0, 10);
        out.appendChild(h('div', { class: 'bar' }, [
          btn('Tất cả ca', back, '', 'arrow-left'),
          h('b', { text: fmtD(g.ShiftDate) + ' · ' + g.ShiftName + ' · HS tổng hợp ' + (pct(g.OEE) || '–') }),
          xlBtn = btn('Excel ca', function () {
            oeeExportExcel({ rows: g._rows, from: shDateStr, to: shDateStr, machineLabel: 'Tất cả', crewLabel: g.CrewName || 'Tất cả', shiftLabel: g.ShiftName, button: xlBtn,
              file: 'OEE_ca_' + shDateStr.split('-').reverse().join('-') + '_' + String(g.ShiftName || '').replace(/\s+/g, '') + '.xlsx' });
          }, 'primary', 'file-spreadsheet'),
          canView(pageById('handover')) ? btn('Giao ca AI', function () { location.hash = '#handover'; }, '', 'clipboard-list') : null
        ]));
        out.appendChild(sumWrap);
        out.appendChild(tblWrap);
        function drawDet() {
          clear(sumWrap); clear(tblWrap);
          var planTot = g.PlanQty || g._rows.reduce(function (s, x) { return s + (x.PlanQty || 0); }, 0);
          var planPct = planTot > 0 ? g.TotalParts / planTot : null;
          var sum = (detData && detData.summary) || {};
          var kpi = h('div', { class: 'anakpi' }, [
            oeeKpiBox('Hiệu suất thời gian (A)', g.Availability, 'Giờ chạy ÷ Giờ kế hoạch'),
            stopKpiBox(g.StopPct, g.StopTotSec, g.PlannedSec),
            oeeKpiBox('Hiệu suất tính năng (P)', g.Performance, 'Giờ chạy chuẩn ÷ Giờ chạy thực'),
            oeeKpiBox('Hiệu suất tổng hợp (OEE)', g.OEE, 'HS thời gian × HS tính năng × Chất lượng (' + p0(g.Quality) + '%)'),
            h('div', { class: 'anabox' }, [h('div', { class: 'anal', text: 'Sản lượng / KH ca' }), h('div', { class: 'anav', text: num(g.TotalParts) + (planTot > 0 ? ' / ' + num(planTot) : ' sp') })]),
            h('div', { class: 'anabox' }, [h('div', { class: 'anal', text: 'Tổng shot · Lỗi (CL ' + p0(g.Quality) + '%)' }), h('div', { class: 'anav', text: num(g.Shots) + ' · ' + num(g.RejectParts) })]),
            h('div', { class: 'anabox' }, [h('div', { class: 'anal', text: 'Thay khuôn · Dừng chưa lý do' }), h('div', { class: 'anav', text: (detData ? (sum.moldChanges || 0) + ' · ' + (sum.unassignedStops || 0) : '…') })])
          ]);
          sumWrap.appendChild(kpi);
          if (sum.topStops && sum.topStops.length) {
            sumWrap.appendChild(h('div', { class: 'oeestops' }, [h('b', { text: 'Top dừng ca:' })].concat(sum.topStops.map(function (x) {
              return h('span', { class: 'oeestop-chip', text: x.Reason + ' · ' + num(x.Minutes, 0) + ' ph (' + x.Cnt + ')' });
            }))));
          }
          var foot = {
            MachineCode: 'Tổng (' + g._rows.length + ' máy)', MoldName: '', Cavity: null,
            PlanQty: planTot > 0 ? planTot : null, Shots: g.Shots, TotalParts: g.TotalParts, RejectParts: g.RejectParts,
            PlanPct: planPct, RunSec: g.RunSec, IdleSec: g.IdleSec, AlarmSec: g.AlarmSec, OfflineSec: g.OfflineSec, StopTotSec: g.StopTotSec, StopPct: g.StopPct,
            Availability: g.Availability, Performance: g.Performance, Quality: g.Quality, OEE: g.OEE
          };
          tblWrap.appendChild(grid(g._rows, detCols, { sortId: 'oee-det', foot: foot, mobile: function (r) {
            return mline(r.MachineCode + (r.MoldName ? ' · ' + r.MoldName : ''), num(r.TotalParts) + ' sp' + (r.PlanQty ? ' / KH ' + num(r.PlanQty) : '') + (r.RejectParts ? ' (' + num(r.RejectParts) + ' lỗi)' : '') + stopTxt(r) +
              ' · TG ' + p0(r.Availability) + '% · TN ' + p0(r.Performance) + '% · CL ' + p0(r.Quality) + '%', oeeBadge(r.OEE));
          } }));
        }
        drawDet();
        if (g.ShiftId) {
          api('GET', '/api/oee/shift-detail?' + qs({ date: shDateStr, shiftId: g.ShiftId })).then(function (d) {
            if (inSum || !tblWrap.isConnected) return;
            detData = d;
            var mm = {};
            (d.machines || []).forEach(function (x) { mm[x.MachineId] = x; });
            g._rows.forEach(function (r) {
              var x = mm[r.MachineId];
              r.MoldName = x ? (x.MoldName || x.MoldCode || '') : '';
              r.Cavity = x && x.Cavity ? x.Cavity : null;
              r.PlanQty = x && x.PlanQty ? x.PlanQty : null;
              r.PlanPct = r.PlanQty > 0 ? (r.TotalParts || 0) / r.PlanQty : null;
            });
            drawDet();
          }, function () { });
        }
      }
      curEl = sumView();
      if (sumRows.length) {
        api('GET', '/api/oee/plan?' + qs({ from: from.value, to: to.value })).then(function (plans) {
          var map = {};
          (plans || []).forEach(function (x) {
            map[String(x.ShiftDate).slice(0, 10) + '|' + x.ShiftName] = x;
          });
          sumRows.forEach(function (g) {
            var p = map[String(g.ShiftDate).slice(0, 10) + '|' + g.ShiftName];
            if (p) {
              g.PlanQty = p.PlanQty;
              g.PlanProd = p.Produced;
              g.PlanPct = p.PlanQty > 0 ? p.Produced / p.PlanQty : null;
              g.PlanChanges = p.ChangeCount || 0;
              g.PlanDelta = p.NetDeltaQty || 0;
              g.OrigPlanQty = p.OrigPlanQty || 0;
            }
          });
          if (inSum && curEl && curEl.isConnected) back();
        }, function () { });
      }
      return curEl;
    } });
}

/** Tiến độ sản xuất so với KHSX: KHSX đọc định kỳ từ file Excel; đã chạy = shot × cavity khi lắp khuôn khớp mã hàng. */
function progressDay(box, go) {
  var day = h('input', { type: 'date', value: dateInput(new Date()) }), info = h('span', { class: 'hint' }), timer, shifts = [], curPlan = null;
  var GRP = [['under', 'Chưa đạt', 'alert-triangle'], ['ok', 'Đạt ≥ 90%', 'check'], ['nomap', 'Chưa ghép khuôn', 'arrows-diff'], ['nomold', 'Không phải hàng đúc', 'circle-x']];
  var GRP_LABEL = { under: 'Chưa đạt', ok: 'Đạt ≥ 90%', nomap: 'Chưa ghép khuôn', nomold: 'Không phải hàng đúc' };
  function groupOf(r) {
    if (r.NoMold && !r.MoldCount) return 'nomold';
    if (!r.MoldCount) return 'nomap';
    return r._pct >= 0.9 ? 'ok' : 'under';
  }
  function buildCols() {
    var cols = [
      { key: 'ItemCode', label: 'Code' },
      {
        key: 'Item', label: 'Sản phẩm', wrap: true,
        fmt: function (v, r) {
          var sub = [r.Model, r.Color].filter(Boolean).join(' · ');
          return h('div', { class: 'pgday-item' }, [
            h('div', { text: v || '–' }),
            sub ? h('div', { class: 'pgday-sub', text: sub }) : null
          ]);
        },
        csv: function (v, r) { return [v, r.Model, r.Color].filter(Boolean).join(' · '); }
      }
    ];
    shifts.forEach(function (s) {
      cols.push({
        key: '_tt_' + s.id, label: s.name, num: true,
        fmt: function (v, r) {
          var sc = r.S[s.id];
          if (!sc) return '–';
          var ttTxt = (sc.est ? '≈ ' : '') + num(sc.prod);
          var khTxt = (sc.poOnly ? '≈ ' : '') + num(sc.plan);
          var tips = [];
          if (sc.est) tips.push('TT: chia ước tính theo KH (chưa khai báo mã đang chạy)');
          if (sc.poOnly) tips.push('KH: tự chia từ PO tuần (chưa xếp máy)');
          else if (sc.machines) tips.push(sc.machines + ' máy');
          return h('span', { class: 'pgday-sh', title: tips.join(' · ') || null, text: ttTxt + ' / ' + khTxt });
        },
        csv: function (v, r) { var sc = r.S[s.id]; return sc ? (sc.prod + ' / ' + sc.plan) : ''; }
      });
    });
    if (curPlan) {
      var cSid = String(curPlan.shiftId), cElap = curPlan.elapsed || 0;
      cols.push({
        key: '_curPct', label: 'Tiến độ ca', num: true,
        fmt: function (v, r) {
          var sc = r.S[cSid];
          if (!sc || !(sc.plan > 0)) return '–';
          var p = sc.prod / sc.plan;
          var col = p >= cElap * 0.9 ? 'var(--run)' : 'var(--idle)';
          return h('div', { class: 'pgbar', title: (curPlan.shiftName || ('Ca ' + cSid)) + ': ' + num(sc.prod) + ' / ' + num(sc.plan) }, [
            h('i', { style: 'width:' + Math.min(100, Math.round(p * 100)) + '%;background:' + col }),
            h('span', { text: num(p * 100, 1) + '%' })
          ]);
        },
        csv: function (v) { return v === null || v === undefined ? '' : Math.round(v * 1000) / 10; }
      });
    }
    cols.push(
      {
        key: '_pct', label: 'Tiến độ ngày', num: true,
        fmt: function (v, r) {
          return h('div', { class: 'pgbar', title: num(r.Prod) + ' / ' + (r.PoOnly ? '≈ ' : '') + num(r.Plan) }, [
            h('i', { style: 'width:' + Math.min(100, Math.round(r._pct * 100)) + '%;background:' + (r._pct >= 0.9 ? 'var(--run)' : 'var(--idle)') }),
            h('span', { text: num(r._pct * 100, 1) + '%' })
          ]);
        },
        csv: function (v, r) { return r.Prod + ' / ' + r.Plan + ' (' + (Math.round(v * 1000) / 10) + '%)'; }
      },
      {
        key: 'PoShort', label: 'PO tuần', num: true,
        fmt: function (v, r) {
          if (r.PoWeek === null || r.PoWeek === undefined) return '–';
          var wp = r.WeekProd === null || r.WeekProd === undefined ? 0 : r.WeekProd;
          return h('div', { class: 'pgday-po' }, [
            h('div', { text: num(wp) + ' / ' + num(r.PoWeek) }),
            (r.PoShort !== null && r.PoShort !== undefined && r.PoShort > 0)
              ? h('div', { class: 'pgday-sub', style: 'color:var(--alarm);white-space:nowrap', title: 'Còn thiếu', text: num(r.PoShort) })
              : null
          ]);
        },
        csv: function (v, r) {
          if (r.PoWeek === null || r.PoWeek === undefined) return '';
          var wp = r.WeekProd === null || r.WeekProd === undefined ? 0 : r.WeekProd;
          return wp + ' / ' + r.PoWeek + (r.PoShort > 0 ? ' (thiếu ' + r.PoShort + ')' : '');
        }
      },
      { key: 'Run', label: 'Máy chạy', wrap: true },
      {
        key: 'MoldCount', label: 'Ghép khuôn', wrap: true,
        fmt: function (v, r) {
          if (r.MoldCount > 0 && r.Shared && canCreate('progress')) {
            return h('span', null, [
              r.MoldCount + ' khuôn ',
              btn('Mã chạy', function (e) { if (e) e.stopPropagation(); runItemDialog({ itemCode: r.ItemCode, onDone: load }); }, 'rbtn', 'list-check')
            ]);
          }
          return r.MoldCount ? r.MoldCount + ' khuôn' : (r.NoMold ? 'Không đúc' : btn('Ghép', function (e) { if (e) e.stopPropagation(); go('match', r.ItemCode); }, 'rbtn need', 'arrows-diff'));
        }
      }
    );
    return cols;
  }
  var F = navSearchPage(box, {
    placeholder: 'Tìm mã hàng, model, item, màu, máy…',
    unit: 'mã',
    tools: [].concat(field('Ngày', day), [
      btn('Hôm trước', function () { shift(-1); }, '', 'arrow-left'),
      btn('Hôm sau', function () { shift(1); }, '', 'chevron-right'),
      btn('Tải', load, 'primary', 'refresh'),
      info
    ]),
    chips: ['Chưa đạt', 'Chưa ghép khuôn'],
    groups: function () { return GRP.map(function (g) { return { id: g[0], label: g[1], icon: g[2] }; }); },
    groupOf: groupOf,
    text: function (r) { return [r.ItemCode, r.Vendor, r.Model, r.Item, r.Color, r.Run, GRP_LABEL[groupOf(r)]].join(' '); },
    draw: function (rows, b) {
      var g = grid(rows, buildCols(), {
        sortId: 'progress-day',
        mobile: function (r) {
          return mline(r.ItemCode + ' · ' + (r.Item || ''), num(r.Prod) + ' / ' + (r.PoOnly ? '≈ ' : '') + num(r.Plan) + ' · ' + num(r._pct * 100, 0) + '%' + (curPlan && r._curPct !== null && r._curPct !== undefined ? ' · ca ' + num(r._curPct * 100, 0) + '%' : '') + (r.PoWeek !== null && r.PoWeek !== undefined ? ' · PO ' + num(r.WeekProd) + '/' + num(r.PoWeek) + ' (thiếu ' + num(r.PoShort) + ')' : '') + (r.Run ? ' · ' + r.Run : ''),
            r.MoldCount > 0 && r.Shared && canCreate('progress') ? btn('Mã chạy', function (e) { if (e) e.stopPropagation(); runItemDialog({ itemCode: r.ItemCode, onDone: load }); }, 'rbtn', 'list-check') : null);
        }
      });
      g.classList.add('pgday');
      b.appendChild(g);
    }
  });
  function showInfo(s) {
    info.textContent = s && s.file ? (s.message || '') + (s.errors && s.errors.length ? ' · ' + s.errors.length + ' lỗi' : '') : '';
    info.title = s && s.errors ? s.errors.join('\n') : '';
  }
  function shift(n) {
    var d = day.value ? new Date(day.value + 'T00:00') : new Date();
    if (isNaN(d)) d = new Date();
    d.setDate(d.getDate() + n);
    day.value = dateInput(d);
    load();
  }
  function load() {
    var reqDate = day.value;
    Promise.all([
      api('GET', '/api/plan/shift?' + qs({ date: reqDate })),
      api('GET', '/api/overview/plan').then(function (p) { return p; }, function () { return null; })
    ]).then(function (res) {
      if (reqDate !== day.value) return;
      var rows = res[0], op = res[1];
      curPlan = (op && op.shiftDate === reqDate) ? op : null;
      var curSid = curPlan ? String(curPlan.shiftId) : '';
      var byCode = {}, list = [], shiftMap = {};
      (rows || []).forEach(function (x) {
        var sid = String(x.ShiftId);
        if (!(sid in shiftMap)) shiftMap[sid] = x.ShiftName || sid;
        var r = byCode[x.ItemCode];
        if (!r) {
          r = {
            ItemCode: x.ItemCode, Vendor: x.Vendor || '', Model: x.Model || '',
            Item: x.Item || '', Color: x.Color || '', DayCapacity: x.DayCapacity,
            MoldCount: x.MoldCount || 0, NoMold: !!x.NoMold, Shared: !!x.SharedMold,
            PoOnly: true, PoWeek: null, WeekProd: null, PoShort: null,
            S: {}, Plan: 0, Prod: 0, _runs: {}, Run: '', _pct: 0, _curPct: null
          };
          byCode[x.ItemCode] = r;
          list.push(r);
        }
        if ((x.MoldCount || 0) > r.MoldCount) r.MoldCount = x.MoldCount;
        if (x.NoMold) r.NoMold = true;
        if (x.SharedMold) r.Shared = true;
        if (!x.PoOnly) r.PoOnly = false;
        if (x.PoWeek !== null && x.PoWeek !== undefined) r.PoWeek = x.PoWeek;
        if (x.WeekProduced !== null && x.WeekProduced !== undefined && (r.WeekProd === null || x.WeekProduced > r.WeekProd)) r.WeekProd = x.WeekProduced;
        if (x.PoShort !== null && x.PoShort !== undefined && (r.PoShort === null || x.PoShort < r.PoShort)) r.PoShort = x.PoShort;
        var sc = r.S[sid] || (r.S[sid] = { name: x.ShiftName, plan: 0, machines: 0, prod: 0, est: false, poOnly: true });
        if (!x.PoOnly) sc.poOnly = false;
        sc.plan += (x.PlanQty || 0);
        sc.machines += (x.Machines || 0);
        sc.prod += (x.Produced || 0);
        sc.est = sc.est || !!x.Estimated;
        r['_kh_' + sid] = sc.plan;
        r['_tt_' + sid] = sc.prod;
        r.Plan += (x.PlanQty || 0);
        r.Prod += (x.Produced || 0);
        if (x.MachinesRun) {
          String(x.MachinesRun).split(',').forEach(function (m) {
            m = m.trim();
            if (m) r._runs[m] = 1;
          });
        }
      });
      list.forEach(function (r) {
        r.Run = Object.keys(r._runs).join(', ');
        delete r._runs;
        r._pct = r.Plan > 0 ? r.Prod / r.Plan : 0;
        var scCur = curSid ? r.S[curSid] : null;
        r._curPct = (scCur && scCur.plan > 0) ? (scCur.prod / scCur.plan) : null;
      });
      shifts = Object.keys(shiftMap).map(function (id) {
        return { id: id, numId: Number(id), name: shiftMap[id] };
      }).sort(function (a, b) {
        return (!isNaN(a.numId) && !isNaN(b.numId)) ? (a.numId - b.numId) : a.id.localeCompare(b.id);
      });
      F.setRows(list);
    }, fail);
    api('GET', '/api/plan/import').then(showInfo, function () { });
  }
  day.addEventListener('change', load);
  load();
  timer = pollLoop(function () { if (!document.body.contains(box)) { timer.stop(); return; } load(); }, 60000);   // nghỉ khi khóa màn hình, gọi bù khi hiện lại
  return function () { timer.stop(); };
}
function runItemDialog(o) {
  o = o || {};
  function openFor(machineId) {
    api('GET', '/api/runitem?' + qs({ machineId: machineId, t: o.t })).then(function (r) {
      var m = r && r.machines && r.machines[0];
      if (!m) { toast('Không tìm thấy máy hoặc máy chưa lắp khuôn.', true); return; }
      var items = (r && r.items) || [], cur = r.current || null, hist = (r && r.history) || [];
      var planned = items.filter(function (x) { return x.Planned; })[0];
      var defCode = (cur && cur.ItemCode) || o.itemCode || (planned && planned.ItemCode) || (items[0] && items[0].ItemCode) || '';
      var opts = items.map(function (it) {
        return {
          id: it.ItemCode,
          name: it.ItemCode + ' · ' + (it.Item || '') + ' · ' + (it.Color || '') + (it.Planned ? ' · có KH ca này' : '')
        };
      });
      var note = 'Khuôn ' + (m.MoldName || '') + (cur ? ' · đang khai: ' + cur.ItemCode + ' từ ' + fmtDT(cur.StartTime) : ' · chưa khai báo – đang chia ước tính theo KH');
      var fields = [
        { name: 'itemCode', label: 'Mã hàng', type: 'select', options: opts, value: defCode },
        { name: 'startTime', label: 'Từ lúc', type: 'datetime-local', value: o.t ? String(o.t).slice(0, 16) : localInput(new Date()) }
      ];
      var ret = dialog('Mã đang chạy · ' + m.Machine, fields, function (v) {
        if (!v.itemCode) throw new Error('Chọn mã hàng.');
        if (!v.startTime) throw new Error('Chọn thời gian bắt đầu.');
        return api('POST', '/api/runitem', { machineId: m.MachineId, itemCode: v.itemCode, startTime: v.startTime }).then(function () {
          toast('Đã ghi mã đang chạy.');
          if (o.onDone) o.onDone();
        });
      }, { note: note });
      if (hist.length) {
        var bodyEl = ret.inputs.itemCode.closest('.body');
        if (bodyEl) {
          var list = h('div', { style: 'margin-top:10px;border-top:1px solid var(--line);padding-top:8px;display:flex;flex-direction:column;gap:4px' });
          hist.forEach(function (x) {
            var row = h('div', { style: 'display:flex;align-items:center;justify-content:space-between;gap:8px;font-size:12px' }, [
              h('span', { text: fmtDT(x.StartTime) + ' → ' + x.ItemCode + ' (' + (x.CreatedBy || '') + ')' }),
              btn('Xóa', function () {
                if (!confirmBox('Xóa khai báo mã đang chạy ' + x.ItemCode + ' lúc ' + fmtDT(x.StartTime) + '?')) return;
                api('DELETE', '/api/runitem/' + encodeURIComponent(x.Id)).then(function () {
                  row.remove();
                  toast('Đã xóa.');
                  if (o.onDone) o.onDone();
                }, fail);
              }, 'danger', 'trash')
            ]);
            list.appendChild(row);
          });
          bodyEl.appendChild(list);
        }
      }
    }, fail);
  }
  if (o.machineId) { openFor(o.machineId); return; }
  api('GET', '/api/runitem?' + qs({ itemCode: o.itemCode, t: o.t })).then(function (r) {
    var ms = (r && r.machines) || [];
    if (!ms.length) { toast('Không máy nào đang lắp khuôn của mã ' + o.itemCode + '.', true); return; }
    if (ms.length === 1) { openFor(ms[0].MachineId); return; }
    dialog('Chọn máy', [{
      name: 'm', label: 'Máy', type: 'select',
      options: ms.map(function (m) { return { id: m.MachineId, name: m.Machine + ' · ' + m.MoldName }; }),
      value: ms[0].MachineId
    }], function (v) { openFor(v.m); });
  }, fail);
}
function progressMatch(box, q0) {
  var ST = {
    todo: ['Chưa ghép', 'var(--alarm)'],
    auto: ['Tự ghép', 'var(--idle)'],
    manual: ['Đã xác nhận', 'var(--run)'],
    none: ['Không phải hàng đúc', 'var(--faint)']
  };
  var cols = [
    { key: 'ItemCode', label: 'Code' },
    { key: 'Vendor', label: 'Vendor' },
    { key: 'Model', label: 'Model' },
    { key: 'Item', label: 'Item' },
    { key: 'Color', label: 'Màu' },
    {
      key: 'State', label: 'Trạng thái',
      fmt: function (v) {
        var s = ST[v] || [v || '', 'var(--faint)'];
        return h('span', { class: 'badge', style: 'background:' + s[1], text: s[0] });
      },
      csv: function (v) { return (ST[v] || [v])[0]; }
    },
    { key: 'Molds', label: 'Khuôn', wrap: true },
    {
      key: 'Suggest', label: 'Gợi ý',
      fmt: function (v, r) {
        return r.Suggest && r.Suggest.length ? r.Suggest[0].Code + ' (' + Math.round(r.Suggest[0].Score * 100) + '%)' : '';
      }
    }
  ];
  function openDlg(r) {
    var sel = (r.MoldIds || []).slice();
    var molds = (state.lookups && state.lookups.molds) || [], byId = {}, sugPct = {};
    molds.forEach(function (m) { byId[m.id] = m; });
    (r.Suggest || []).forEach(function (s) { sugPct[s.MoldId] = Math.round(s.Score * 100); });
    var mq = h('input', { type: 'search', placeholder: 'Tìm khuôn theo mã, model, item…', style: 'width:100%;box-sizing:border-box;margin-bottom:8px' });
    var listEl = h('div', { class: 'acc-ulist', style: 'display:flex;flex-direction:column;gap:4px' });
    var noneChk = h('input', {
      type: 'checkbox', checked: r.State === 'none',
      onchange: function () { if (noneChk.checked) sel.length = 0; renderList(); }
    });
    function renderList() {
      clear(listEl);
      var ws = words(mq.value), items = [], seen = {};
      if (!ws.length) {
        (r.Suggest || []).forEach(function (s) {
          seen[s.MoldId] = 1;
          items.push({ id: s.MoldId, Code: s.Code || '', Model: s.Model || '', Item: s.Item || '', pct: Math.round(s.Score * 100) });
        });
        sel.forEach(function (id) {
          if (seen[id]) return;
          seen[id] = 1;
          var m = byId[id];
          items.push({ id: id, Code: m ? (m.Code || m.name || '') : String(id), Model: m ? (m.Model || '') : '', Item: m ? (m.Item || '') : '', pct: sugPct[id] });
        });
      } else {
        molds.filter(function (m) {
          return hasWords((m.Code || '') + ' ' + (m.Model || '') + ' ' + (m.Item || ''), ws);
        }).slice(0, 50).forEach(function (m) {
          items.push({ id: m.id, Code: m.Code || m.name || '', Model: m.Model || '', Item: m.Item || '', pct: sugPct[m.id] });
        });
      }
      if (!items.length) {
        listEl.appendChild(h('div', { class: 'empty', text: ws.length ? 'Không có khuôn phù hợp.' : 'Chưa có gợi ý.' }));
        return;
      }
      items.forEach(function (it) {
        var cb = h('input', {
          type: 'checkbox',
          checked: sel.indexOf(it.id) >= 0,
          disabled: noneChk.checked,
          onchange: function () {
            var idx = sel.indexOf(it.id);
            if (cb.checked && idx < 0) sel.push(it.id);
            else if (!cb.checked && idx >= 0) sel.splice(idx, 1);
          }
        });
        var txt = it.Code + ' · ' + it.Model + ' / ' + it.Item + (it.pct !== undefined ? ' · ' + it.pct + '%' : '');
        listEl.appendChild(h('label', { class: 'chk', style: 'display:flex;align-items:center;gap:6px' }, [cb, h('span', { text: txt })]));
      });
    }
    mq.addEventListener('input', renderList);
    renderList();
    var ov;
    function close() { ov.remove(); document.removeEventListener('keydown', onKey); }
    function onKey(e) { if (e.key === 'Escape') close(); }
    var sub = [r.Vendor, r.Model, r.Item, r.Color].filter(Boolean).join(' · ');
    ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) close(); } },
      h('div', { class: 'dialog ocrdlg' }, [
        h('h3', { text: 'Ghép khuôn – ' + r.ItemCode }),
        h('div', { class: 'body' }, [
          sub ? h('div', { class: 'hint', style: 'margin-bottom:8px', text: sub }) : null,
          mq,
          listEl,
          h('label', { class: 'chk', style: 'display:flex;align-items:center;gap:6px;margin-top:8px' }, [noneChk, h('span', { text: 'Không phải hàng đúc (không có khuôn)' })])
        ]),
        h('div', { class: 'foot' }, [
          btn('Hủy', close),
          btn('Bỏ ghép', function () {
            api('POST', '/api/plan/match', { itemCode: r.ItemCode, moldIds: [], none: false }).then(function () {
              close(); toast('Đã bỏ ghép khuôn.'); load();
            }, fail);
          }),
          btn('Lưu', function () {
            api('POST', '/api/plan/match', { itemCode: r.ItemCode, moldIds: sel, none: noneChk.checked }).then(function () {
              close(); toast('Đã lưu ghép khuôn.'); load();
            }, fail);
          }, 'primary')
        ])
      ]));
    document.addEventListener('keydown', onKey);
    document.body.appendChild(ov);
  }
  var F = navSearchPage(box, {
    placeholder: 'Tìm mã hàng, model, item, khuôn…',
    q0: q0 || '',
    unit: 'mã',
    tools: [btn('Tải', load, 'primary', 'refresh')],
    chips: ['Chưa ghép'],
    groups: function () {
      return [['todo', 'Chưa ghép', 'alert-circle'], ['auto', 'Tự ghép', 'circle-dot'], ['manual', 'Đã xác nhận', 'check'], ['none', 'Không phải hàng đúc', 'circle-x']]
        .map(function (g) { return { id: g[0], label: g[1], icon: g[2] }; });
    },
    groupOf: function (r) { return r.State; },
    text: function (r) {
      var s = ST[r.State];
      return [r.ItemCode, r.Vendor, r.Model, r.Item, r.Color, r.Molds, s ? s[0] : ''].join(' ');
    },
    draw: function (rows, b) {
      b.appendChild(grid(rows, cols, {
        sortId: 'progress-match',
        onRow: canEdit('progress') ? openDlg : null,
        mobile: function (r) {
          var s = ST[r.State];
          return mline(r.ItemCode + ' · ' + (r.Item || ''), (r.Model || '') + ' · ' + (r.Molds || (s ? s[0] : '')), null);
        }
      }));
    }
  });
  function load() { api('GET', '/api/plan/match').then(function (rows) { F.setRows(rows); }, fail); }
  load();
}

/* Shot theo giờ (25/11/2026): bảng máy × giờ trong 1 ngày sản xuất (từ giờ vào ca đầu), mỗi ô = số shot, màu theo A×P của giờ đó;
   bấm 1 máy → bảng chi tiết từng giờ (khuôn, chu kỳ TB / chuẩn, phút chạy / dừng / lỗi / mất kết nối, A, P). Dữ liệu: dbo.ShotHour (SQL 34). */
function pageShotHour(page, params, ctx) {
  var L = state.lookups, machine = sel(L.machines, null, true), day = h('input', { type: 'date' }), last = null;
  var curSh = '', mode = 'shots', curDetCode = null;   // curSh: '' = cả ngày hoặc ShiftId; mode: 'shots' | 'parts'
  var info = h('div', { class: 'hint' }), mat = h('div', { class: 'shmat' }), det = h('div', { class: 'shmat' });
  var mins = function (v) { return v ? num(v / 60, 0) : ''; };
  var ap = function (r) { return r.Availability === null || r.Performance === null ? null : r.Availability * r.Performance; };
  var apBadge = function (v) { return v === null || v === undefined ? '' : h('span', { class: 'badge', style: 'background:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) }); };
  function mi(s) { var p = String(s || '').split(':'); return Number(p[0]) * 60 + Number(p[1] || 0); }
  function shiftObj() { return curSh ? (L.shifts || []).filter(function (x) { return String(x.id) === curSh; })[0] || null : null; }
  function hourInShift(hh) {
    var sh = shiftObj(); if (!sh || !sh.s || !sh.e) return true;
    var m = Number(hh) * 60, a = mi(sh.s), b = mi(sh.e);
    return a < b ? (m >= a && m < b) : (m >= a || m < b);
  }
  function filteredRows() {
    if (!last) return [];
    return curSh ? last.rows.filter(function (r) { return hourInShift(r.HourStart.slice(11, 13)); }) : last.rows;
  }
  var cols = [{ key: 'HourStart', label: 'Giờ', fmt: function (v, r) { return r && r._foot ? (curSh ? 'Tổng ca' : 'Tổng ngày') : v.slice(11, 13) + ':00 ' + v.slice(8, 10) + '/' + v.slice(5, 7); } },
    { key: 'MachineCode', label: 'Máy' }, { key: 'Mold', label: 'Khuôn' }, { key: 'Customer', label: 'Khách hàng' },
    { key: 'Shots', label: 'Shot', num: true }, { key: 'Parts', label: 'Sản phẩm', num: true },
    { key: 'AvgCycleSec', label: 'Chu kỳ TB (giây)', num: true, fmt: function (v) { return v === null ? '' : num(v, 1); } },
    { key: 'StdCycleSec', label: 'Chu kỳ chuẩn (giây)', num: true },
    { key: 'RunSec', label: 'Chạy (phút)', num: true, fmt: mins, csv: mins }, { key: 'IdleSec', label: 'Dừng (phút)', num: true, fmt: mins, csv: mins },
    { key: 'AlarmSec', label: 'Lỗi (phút)', num: true, fmt: mins, csv: mins }, { key: 'OfflineSec', label: 'Mất KN (phút)', num: true, fmt: mins, csv: mins },
    { key: 'Availability', label: 'HS thời gian', num: true, fmt: pct, hint: 'Thời gian chạy / thời gian kế hoạch (trừ giờ nghỉ và dừng có kế hoạch)' },
    { key: 'Performance', label: 'HS tính năng', num: true, fmt: pct, hint: 'Shot × chu kỳ chuẩn / thời gian chạy' },
    { key: 'AP', label: 'HS tổng hợp', num: true, fmt: apBadge, csv: function (v) { return v === null ? '' : v; }, hint: 'Hiệu suất tổng hợp của giờ (HS thời gian × HS tính năng, chưa trừ phế phẩm)' }];
  page.appendChild(h('div', { class: 'bar anabar' }, [h('div', { class: 'af afm' }, mfield(machine)), h('div', { class: 'af afd' }, field('Ngày sản xuất', day)),
    btn('Xem', load, 'primary', 'refresh'), btn('CSV', function () {
      if (!last) return;
      var sh = shiftObj();
      exportCsv('ShotTheoGio_' + last.date + (sh ? '_' + sh.name.replace(/\s+/g, '') : ''), filteredRows(), cols);
    }, '', 'file-spreadsheet'), dateChips(day, null, load)]));
  // 04/12/2026: bộ lọc nhanh Cả ngày / Ca 1 / Ca 2 + nút gạt xem Shot / Sản phẩm
  var shSeg = h('div', { class: 'csseg' }), shBtns = [];
  [{ id: '', name: 'Cả ngày' }].concat(L.shifts || []).forEach(function (s) {
    var sid = String(s.id);
    var b = h('button', { type: 'button', class: sid === curSh ? 'on' : '', text: s.name, onclick: function () {
      curSh = sid; shBtns.forEach(function (x) { x.el.classList.toggle('on', x.id === curSh); }); draw();
    } });
    shBtns.push({ id: sid, el: b }); shSeg.appendChild(b);
  });
  var mdSeg = h('div', { class: 'csseg' }), mdBtns = [];
  [['shots', 'Shot'], ['parts', 'Sản phẩm']].forEach(function (m) {
    var b = h('button', { type: 'button', class: m[0] === mode ? 'on' : '', text: m[1], onclick: function () {
      mode = m[0]; mdBtns.forEach(function (x) { x.el.classList.toggle('on', x.id === mode); }); draw();
    } });
    mdBtns.push({ id: m[0], el: b }); mdSeg.appendChild(b);
  });
  page.appendChild(h('div', { class: 'shctrl' }, [shSeg, mdSeg]));
  // chú giải màu (gọn hơn dòng chữ dài, 26/11/2026)
  var legend = h('div', { class: 'shleg' }, [['var(--ok-mid)', 'HS tổng hợp ≥ 85%'], ['var(--warn-line)', '≥ 60%'], ['var(--err-line)', '< 60%'], ['var(--head)', 'mất KN / không KH']].map(function (x) {
    return h('span', null, [h('i', { style: 'background:' + x[0] }), x[1]]); }).concat([h('span', { class: 'shtip', text: 'Bấm tên máy để xem từng giờ.' })]));
  page.appendChild(info); page.appendChild(legend); page.appendChild(mat); page.appendChild(det);
  function cellColor(r) {
    if (r.PlannedSec <= 0) return 'var(--bg)';
    if (r.OfflineSec >= r.ElapsedSec * 0.9) return 'var(--head)';
    var v = ap(r); if (v === null) v = r.Availability;
    return v === null ? 'var(--bg)' : ['var(--err-line)', 'var(--warn-line)', 'var(--ok-mid)'][oeeLvl(v)];
  }
  function tip(r) {
    return r.MachineCode + ' · ' + r.HourStart.slice(11, 13) + ':00–' + pad((+r.HourStart.slice(11, 13) + 1) % 24) + ':00' + (r.Mold ? '\nKhuôn: ' + r.Mold : '') +
      '\nShot: ' + num(r.Shots) + ' · SP: ' + num(r.Parts || 0) + (r.AvgCycleSec !== null ? ' · chu kỳ TB ' + num(r.AvgCycleSec, 1) + ' s' : '') + (r.StdCycleSec ? ' (chuẩn ' + num(r.StdCycleSec) + ' s)' : '') +
      '\nChạy ' + mins(r.RunSec || 0) + ' · Dừng ' + mins(r.IdleSec || 0) + ' · Lỗi ' + mins(r.AlarmSec || 0) + ' · Mất KN ' + mins(r.OfflineSec || 0) + ' phút' +
      '\nHS thời gian ' + (pct(r.Availability) || '–') + ' · HS tính năng ' + (pct(r.Performance) || '–') + ' · HS tổng hợp ' + (pct(ap(r)) || '–');
  }
  function draw() {
    if (!last) return;
    var d = last, rows = filteredRows(), sh = shiftObj();
    var hours = [], t = new Date(d.from.slice(0, 19)), end = new Date(d.to.slice(0, 19));
    for (; t < end; t = new Date(t.getTime() + 3600000)) { var hh = pad(t.getHours()); if (hourInShift(hh)) hours.push(hh); }
    var by = {}, order = [];
    rows.forEach(function (r) { if (!by[r.MachineCode]) { by[r.MachineCode] = {}; order.push(r.MachineCode); } by[r.MachineCode][r.HourStart.slice(11, 13)] = r; });
    clear(mat); clear(det);
    if (!order.length) { info.textContent = 'Không có dữ liệu ngày ' + d.date.split('-').reverse().join('/') + (sh ? ' (' + sh.name + ')' : '') + '.'; return; }
    var tb = h('table', { class: 'grid shgrid keept' }), hr = h('tr', null, [h('th', { text: 'Máy' })]);   // keept: điện thoại vẫn là bảng (cuộn ngang)
    hours.forEach(function (x) { hr.appendChild(h('th', { class: 'num', text: x })); });
    ['Tổng shot', 'Tổng SP', 'HS thời gian', 'HS tính năng', 'HS tổng hợp'].forEach(function (x) { hr.appendChild(h('th', { class: 'num', text: x })); });
    tb.appendChild(h('thead', null, hr));
    var body = h('tbody'), tot = 0, totParts = 0, sumRun = 0, sumPl = 0, sumStd = 0, sumRunP = 0, hourTot = {};
    order.forEach(function (code) {
      var m = by[code], s = 0, pt = 0, run = 0, pl = 0, std = 0, runP = 0;
      var tr = h('tr', { class: 'click', title: 'Bấm để xem chi tiết từng giờ của ' + code, onclick: function () { showDetail(code); } }, [h('td', null, h('b', { text: code }))]);
      hours.forEach(function (x) {
        var r = m[x];
        if (!r) { tr.appendChild(h('td')); return; }
        s += r.Shots || 0; pt += r.Parts || 0; run += r.RunSec || 0; pl += r.PlannedSec || 0;
        if (r.Performance !== null) { std += r.Performance * (r.RunSec || 0); runP += r.RunSec || 0; }
        var cellVal = mode === 'parts' ? (r.Parts || 0) : (r.Shots || 0);
        hourTot[x] = (hourTot[x] || 0) + cellVal;
        tr.appendChild(h('td', { class: 'num shcell', style: 'background:' + cellColor(r), title: tip(r), text: cellVal ? num(cellVal) : '' }));
      });
      var A = pl ? Math.min(1, run / pl) : null, P = runP ? std / runP : null;
      tot += s; totParts += pt; sumRun += run; sumPl += pl; sumStd += std; sumRunP += runP;
      tr.appendChild(h('td', { class: 'num', text: num(s) }));
      tr.appendChild(h('td', { class: 'num', text: num(pt) }));
      tr.appendChild(h('td', { class: 'num', text: pct(A) }));
      tr.appendChild(h('td', { class: 'num', text: pct(P) }));
      tr.appendChild(h('td', { class: 'num' }, apBadge(A !== null && P !== null ? A * P : null)));
      body.appendChild(tr);
    });
    tb.appendChild(body);
    var A = sumPl ? Math.min(1, sumRun / sumPl) : null, P = sumRunP ? sumStd / sumRunP : null;
    var ftr = h('tr', { class: 'gridfoot' }, [h('td', { text: 'Tổng', title: 'Tổng ' + order.length + ' máy' })]);
    hours.forEach(function (x) { ftr.appendChild(h('td', { class: 'num shcell', text: hourTot[x] ? num(hourTot[x]) : '' })); });
    ftr.appendChild(h('td', { class: 'num', text: num(tot) }));
    ftr.appendChild(h('td', { class: 'num', text: num(totParts) }));
    ftr.appendChild(h('td', { class: 'num', text: pct(A) }));
    ftr.appendChild(h('td', { class: 'num', text: pct(P) }));
    ftr.appendChild(h('td', { class: 'num' }, apBadge(A !== null && P !== null ? A * P : null)));
    tb.appendChild(h('tfoot', null, ftr));
    mat.appendChild(h('div', { class: 'tablewrap' }, tb));
    info.textContent = 'Ngày ' + d.date.split('-').reverse().join('/') + (sh ? ' · ' + sh.name + ' (' + sh.s + '–' + sh.e + ')' : ' (' + fmtDT(d.from).slice(11, 16) + ' → ' + fmtDT(d.to).slice(11, 16) + ' hôm sau)') +
      ' · ' + num(tot) + ' shot · ' + num(totParts) + ' sp · HS thời gian ' + (pct(A) || '–') + ' · HS tính năng ' + (pct(P) || '–') + ' · HS tổng hợp ' + (A !== null && P !== null ? pct(A * P) : '–') + '.';
    if (order.length === 1) showDetail(order[0], true);
    else if (curDetCode && by[curDetCode]) showDetail(curDetCode, true);
  }
  function load() {
    info.textContent = 'Đang tải…';
    ctx.api('GET', '/api/shothour?' + qs({ date: day.value, machine: machine.value }), undefined, 'sh').then(function (d) {
      d.rows.forEach(function (r) { r.AP = ap(r); });
      last = d; if (!day.value) { day.value = d.date; day.dispatchEvent(new Event('input')); }
      draw();
    }, function (e) { info.textContent = 'Không tải được: ' + e.message; });
  }
  function showDetail(code, noScroll) {
    curDetCode = code;
    clear(det);
    var rows = filteredRows().filter(function (r) { return r.MachineCode === code; }), sh = shiftObj();
    var shots = 0, parts = 0, run = 0, idle = 0, alarm = 0, off = 0, pl = 0, stdP = 0, runP = 0, cycW = 0, cycS = 0;
    var molds = [], stdVal, stdDiff = false;
    rows.forEach(function (r) {
      shots += r.Shots || 0; parts += r.Parts || 0;
      run += r.RunSec || 0; idle += r.IdleSec || 0; alarm += r.AlarmSec || 0; off += r.OfflineSec || 0;
      pl += r.PlannedSec || 0;
      if (r.Performance !== null && r.Performance !== undefined) { stdP += r.Performance * (r.RunSec || 0); runP += r.RunSec || 0; }
      if (r.AvgCycleSec !== null && r.AvgCycleSec !== undefined && (r.Shots || 0) > 0) { cycW += r.AvgCycleSec * r.Shots; cycS += r.Shots; }
      if (r.Mold && molds.indexOf(r.Mold) < 0) molds.push(r.Mold);
      if (r.StdCycleSec !== null && r.StdCycleSec !== undefined && r.StdCycleSec !== '') {
        if (stdVal === undefined) stdVal = r.StdCycleSec;
        else if (stdVal !== r.StdCycleSec) stdDiff = true;
      }
    });
    var A = pl > 0 ? Math.min(1, run / pl) : null, P = runP > 0 ? stdP / runP : null;
    var foot = {
      _foot: true, HourStart: curSh ? 'Tổng ca' : 'Tổng ngày', MachineCode: code,
      Mold: molds.length > 1 ? molds.length + ' khuôn' : '', Customer: '',
      Shots: shots, Parts: parts,
      AvgCycleSec: cycS > 0 ? cycW / cycS : null,
      StdCycleSec: stdDiff || stdVal === undefined ? null : stdVal,
      RunSec: run, IdleSec: idle, AlarmSec: alarm, OfflineSec: off,
      Availability: A, Performance: P, AP: A !== null && P !== null ? A * P : null
    };
    det.appendChild(h('h3', { class: 'subhead', text: 'Chi tiết từng giờ – ' + code + (sh ? ' (' + sh.name + ')' : '') }));
    det.appendChild(grid(rows, cols, { sortId: 'shothour', foot: foot, mobile: function (r) {
      return mline((r._foot ? (curSh ? 'Tổng ca' : 'Tổng ngày') : r.HourStart.slice(11, 13) + ':00') + ' · ' + num(r.Shots) + ' shot · ' + num(r.Parts || 0) + ' sp', (r.AvgCycleSec !== null ? 'chu kỳ ' + num(r.AvgCycleSec, 1) + (r.StdCycleSec ? '/' + num(r.StdCycleSec) : '') + ' s · ' : '') +
        'chạy ' + (mins(r.RunSec) || 0) + ' · dừng ' + (mins(r.IdleSec) || 0) + ' · lỗi ' + (mins(r.AlarmSec) || 0) + ' ph', apBadge(r.AP) || null);
    } }));
    if (!noScroll) det.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
  machine.addEventListener('change', load); day.addEventListener('change', load);
  load();
}

function dtShiftTab(box) {
  var L = state.lookups, machine = sel(L.machines, null, true), crew = crewSel(),
    from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }),
    to = h('input', { type: 'date', value: dateInput(new Date()) });
  function reasonBtn(r) {
    return canCreate('downtime')
      ? btn('Chọn lý do', function () { dtQuick([r], true, function () { reload(); refreshDtBadge(); }); }, 'rbtn need', 'hand-click')
      : null;
  }
  var detCols = [
    { key: 'Machine', label: 'Máy' },
    { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt },
    { key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT },
    { key: 'EndTime', label: 'Kết thúc', fmt: function (v, r) { return r.Ongoing ? 'đang dừng' : fmtDT(v); } },
    { key: 'Minutes', label: 'Phút dừng', num: true, fmt: function (v) { return num(v, 1); } },
    { key: 'AlarmText', label: 'Lỗi / Mất KN', wrap: true, fmt: function (v, r) {
      var p = [];
      if (r.ErrMinutes > 0) p.push((v || 'Lỗi') + ' · ' + num(r.ErrMinutes, 1) + ' phút');
      if (r.OffMinutes > 0) p.push('Tắt máy / Mất KN · ' + num(r.OffMinutes, 1) + ' phút');
      return p.join(' · ');
    } },
    { key: 'SuggestName', label: 'Gợi ý' },
    { key: 'ReasonName', label: 'Lý do', fmt: function (v, r) { return reasonBtn(r) || ''; } }
  ];
  var sumCols = [
    { key: 'ShiftDate', label: 'Ngày', fmt: fmtD },
    { key: 'ShiftName', label: 'Ca', fmt: function (v, r) { return (v || '') + (r.CurrentShift ? ' (ca hiện tại)' : ''); } },
    { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt },
    { key: 'Stops', label: 'Số lần', num: true },
    { key: 'Minutes', label: 'Phút dừng', num: true, fmt: function (v) { return num(v, 0); } },
    { key: 'Machines', label: 'Số máy', num: true },
    { key: 'MachineList', label: 'Máy', wrap: true }
  ];
  var reload = listPage(box, {
    csvName: 'ChuaGanLyDo',
    cols: detCols,
    barClass: 'anabar',
    filters: [h('div', { class: 'af afm' }, mfield(machine)), crew ? h('div', { class: 'af' }, field('Tổ', crew)) : null, h('div', { class: 'af' }, field('Từ ngày', from)), h('div', { class: 'af' }, field('Đến ngày', to))],
    barTail: [dateChips(from, to, function () { reload(); })],
    url: function () { return '/api/downtime/unassigned?' + qs({ machine: machine.value, crew: crew ? crew.value : '', from: from.value, to: to.value }); },
    render: function (rows, out) {
      var map = Object.create(null), sumRows = [];
      (rows || []).forEach(function (r) {
        var d = r.ShiftDate ? String(r.ShiftDate).slice(0, 10) : '', k = d + '|' + r.ShiftId, g = map[k];
        if (!g) {
          g = { ShiftDate: r.ShiftDate, ShiftId: r.ShiftId, ShiftName: r.ShiftName, CrewCode: r.CrewCode, CrewName: r.CrewName, CurrentShift: r.CurrentShift, Stops: 0, Minutes: 0, Machines: 0, MachineList: '', _mach: Object.create(null), _machOrder: [], _rows: [] };
          map[k] = g; sumRows.push(g);
        }
        g.Stops += 1;
        g.Minutes += r.Minutes || 0;
        if (r.CurrentShift) g.CurrentShift = 1;
        if (r.Machine && !g._mach[r.Machine]) { g._mach[r.Machine] = 1; g._machOrder.push(r.Machine); }
        g._rows.push(r);
      });
      sumRows.forEach(function (g) {
        g.Minutes = Math.round(g.Minutes * 10) / 10;
        g.Machines = g._machOrder.length;
        g.MachineList = g._machOrder.join(', ');
        delete g._mach; delete g._machOrder;
      });
      sumRows.sort(function (a, b) {
        var da = (a.ShiftDate || '').slice(0, 10), db = (b.ShiftDate || '').slice(0, 10);
        if (da !== db) return db < da ? -1 : 1;
        return (b.ShiftId || 0) - (a.ShiftId || 0);
      });
      function sumGrid() {
        return grid(sumRows, sumCols, {
          onRow: showDetail,
          sortId: 'dtshift-sum',
          empty: 'Không có lần dừng nào chưa gán lý do.',
          mobile: function (r) {
            return mline(fmtD(r.ShiftDate).slice(0, 5) + ' · ' + r.ShiftName + (r.CurrentShift ? ' (ca hiện tại)' : ''), r.Stops + ' lần · ' + num(r.Minutes, 0) + ' phút · ' + r.MachineList);
          }
        });
      }
      function back() { clear(out); out.appendChild(sumGrid()); }
      function showDetail(g) {
        clear(out);
        out.appendChild(h('div', { class: 'bar' }, [
          btn('Tất cả ca', back, '', 'arrow-left'),
          h('b', { text: fmtD(g.ShiftDate) + ' · ' + g.ShiftName + ' · ' + g.Stops + ' lần chưa gán' })
        ]));
        out.appendChild(h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }, grid(g._rows, detCols, {
          sortId: 'dtshift-det',
          mobile: function (r) {
            return mline(
              r.Machine + ' · ' + num(r.Minutes, 1) + ' phút',
              fmtDT(r.StartTime).slice(11, 16) + ' → ' + (r.Ongoing ? 'đang dừng' : fmtDT(r.EndTime).slice(11, 16)) + (r.AlarmText ? ' · ' + r.AlarmText : ''),
              reasonBtn(r)
            );
          }
        })));
      }
      return sumGrid();
    }
  });
  machine.addEventListener('change', function () { reload(); });
  if (crew) crew.addEventListener('change', function () { reload(); });
}

/* Lý do dừng (19/11/2026 – PHUONG_AN_LY_DO_DUNG.md): mặc định hiện LẦN DỪNG ĐÃ GỘP (dừng/lỗi liền nhau, chạy lại ngắn không tách),
   chỉ lần dừng từ N phút (ngưỡng do Quản trị đặt, mặc định 5) mới cần lý do; dừng ngắn hơn chỉ thống kê. Gợi ý lý do khi có lắp/tháo khuôn
   hoặc dừng >= 4 giờ không lỗi – tự điền ô Lý do khi đánh dấu, người dùng vẫn phải bấm Gán. "Từng sự kiện" = bảng cũ, không gộp. */
var DT_CFG = { minMinutes: 5, runSec: 120 };
function pageDowntime(page, params) {
  var canShift = canView(pageById('dtshift'));
  var tabs = h('div', { class: 'tabs' }), box = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }), stop = null;
  var defs = [['entry', 'Nhập lý do dừng']];
  if (canShift) defs.push(['shift', 'Chưa gán theo ca']);
  defs.push(['log', 'Lịch sử nhập']);
  function show(id) {
    if (stop) stop();
    stop = null;
    clear(box);
    Array.prototype.forEach.call(tabs.children, function (b) {
      b.classList.toggle('on', b.getAttribute('data-id') === id);
    });
    if (id === 'shift' && canShift) stop = dtShiftTab(box);
    else if (id === 'log') stop = dtLogTab(box);
    else stop = dtEntryTab(box, params);
  }
  defs.forEach(function (t) {
    tabs.appendChild(h('button', { text: t[1], 'data-id': t[0], onclick: function () { show(t[0]); } }));
  });
  page.appendChild(tabs);
  page.appendChild(box);
  var initTab = params && params.tab;
  if (initTab !== 'shift' && initTab !== 'log') initTab = 'entry';
  if (initTab === 'shift' && !canShift) initTab = 'entry';
  show(initTab);
  return function () { if (stop) stop(); };
}
function dtLogTab(box) {
  var days = sel([{ id: '1', name: 'Hôm nay' }, { id: '7', name: '7 ngày' }, { id: '31', name: '31 ngày' }, { id: '92', name: '3 tháng' }, { id: '366', name: '1 năm' }], '7'),
    crew = crewSel(), edit = canEdit('downtime'), shown = [], seq = 0;
  function dtStopInfo(v, r) {
    var end = !r.EndTime ? 'đang dừng' : (v && r.EndTime.slice(0, 10) === v.slice(0, 10) ? r.EndTime.slice(11, 16) : fmtDT(r.EndTime));
    return {
      main: (v ? fmtDT(v) : '') + ' → ' + end,
      sub: num(r.StopMinutes, 1) + ' phút · ' + (r.Events || 0) + ' lần'
    };
  }
  function dtReasonText(v, r) {
    var oldR = r.OldReasonName || r.OldReason, newR = v ? (r.NewReasonName || v) : '(Đã xóa)';
    return (oldR || r.OldMixed) ? (oldR || '–') + (r.OldMixed ? ' (nhiều)' : '') + ' → ' + newR : newR;
  }
  function logRowForQuick(r) {
    return {
      logId: r.Id, Machine: r.MachineCode, StartTime: r.StartTime, EndTime: r.EndTime, Ongoing: !r.EndTime,
      Minutes: r.StopMinutes, ReasonCode: r.NewReason || '', ReasonName: r.NewReason ? (r.NewReasonName || r.NewReason) : '',
      Note: r.Note || '', ReasonL2Json: r.ReasonL2Json || '', WorkflowStatus: r.WorkflowStatus || ''
    };
  }
  function logActions(r) {
    if (!edit) return null;
    var acts = [btn('Sửa', function () {
      dtQuick([logRowForQuick(r)], true, function () { load(); refreshDtBadge(); });
    }, 'rbtn', 'pencil')];
    if (r.NewReason) {
      acts.push(btn('Xóa', function () {
        if (!confirmBox('Xóa lý do dừng "' + (r.NewReasonName || r.NewReason) + '" của máy ' + (r.MachineCode || '') + '?')) return;
        api('POST', '/api/downtime/clear', { logId: r.Id }).then(function () {
          toast('Đã xóa lý do dừng.'); load(); refreshDtBadge();
        }, fail);
      }, 'danger', 'trash'));
    }
    return h('div', { style: 'display:flex;gap:4px;flex-wrap:wrap;justify-content:flex-end' }, acts);
  }
  var cols = [
    { key: 'Ts', label: 'Lúc nhập', fmt: fmtDT },
    { key: 'UserName', label: 'Người nhập' },
    { key: 'MachineCode', label: 'Máy' },
    { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt },
    { key: 'StartTime', label: 'Thời gian dừng', wrap: true,
      fmt: function (v, r) { var s = dtStopInfo(v, r); return h('div', null, [h('div', { text: s.main }), h('div', { style: 'color:var(--dim);font-size:12px', text: s.sub })]); },
      csv: function (v, r) { var s = dtStopInfo(v, r); return s.main + ' (' + s.sub + ')'; } },
    { key: 'NewReason', label: 'Lý do', wrap: true, fmt: dtReasonText, csv: dtReasonText },
    { key: 'Note', label: 'Ghi chú', wrap: true }
  ];
  if (edit) cols.push({ key: '_act', label: '', fmt: function (v, r) { return logActions(r); }, csv: function () { return ''; } });
  var F = navSearchPage(box, {
    noSearch: true,
    q0: 'Nhập tay',
    unit: 'lần nhập',
    tools: [days, crew, btn('Tải lại', load), btn('Xuất CSV', function () { exportCsv('LichSuLyDoDung', F.box.querySelector('table.grid') ? shown : [], cols); })],
    chips: ['Nhập tay', 'Tự động'],
    groups: function (rows) {
      var c = {}, lb = {}, ids = [];
      rows.forEach(function (r) {
        var k = r.NewReason || '_cleared';
        if (!(k in c)) { c[k] = 0; lb[k] = r.NewReason ? (r.NewReasonName || r.NewReason) : 'Đã xóa lý do'; ids.push(k); }
        c[k]++;
      });
      ids.sort(function (a, b) { return c[b] - c[a]; });
      return ids.map(function (k) { return { id: k, label: lb[k], icon: k === '_cleared' ? 'trash' : 'player-pause' }; });
    },
    groupOf: function (r) { return r.NewReason || '_cleared'; },
    text: function (r) {
      return [r.MachineCode, r.UserName, r.OldReasonName, r.OldReason, r.NewReasonName, r.NewReason || 'Đã xóa', r.Note, r.Source === 'auto' ? 'Tự động' : 'Nhập tay'].join(' ');
    },
    draw: function (rows, b) {
      shown = rows;
      b.appendChild(grid(rows, cols, {
        sortId: 'dt-log',
        empty: 'Chưa có lịch sử nhập lý do dừng.',
        mobile: function (r) {
          return mline(r.MachineCode + ' · ' + (r.NewReason ? (r.NewReasonName || r.NewReason) : '(Đã xóa)'),
            fmtDT(r.Ts) + ' · ' + (r.UserName || '') + ' · ' + num(r.StopMinutes, 1) + ' phút', logActions(r));
        }
      }));
    }
  });
  function load() {
    var my = ++seq;
    api('GET', '/api/downtime/log?' + qs({ from: dateInput(new Date(Date.now() - (Number(days.value) - 1) * 86400000)), to: dateInput(new Date()), source: '', crew: crew ? crew.value : '' })).then(function (rows) {
      if (my !== seq) return;
      F.setRows(rows);
    }, fail);
  }
  days.addEventListener('change', load);
  if (crew) crew.addEventListener('change', load);
  load();
  return function () { seq++; };
}
function dtEntryTab(box, params) {
  var L = state.lookups, machine = sel(L.machines, params && params.machine || null, true), crew = crewSel(), from = h('input', { type: 'date', value: dateInput(hoursAgo(24)) }),
    minM = numInput('int', { value: DT_CFG.minMinutes, style: 'width:70px' }), only = h('input', { type: 'checkbox', checked: true }), raw = h('input', { type: 'checkbox' }),
    reason = reasonPad(null), note = dtNoteBox(), g = null, touched = false, create = canCreate('downtime'), edit = canEdit('downtime'),
    sum = h('div', { class: 'hint dtsum' }), lastRows = [], first = true;
  var badge = function (v) { return h('span', { class: 'badge', style: 'background:' + STATUS[v].color, text: STATUS[v].name }); };
  function dtNoteFmt(v, r) {
    var parts = [], l2 = dtParseL2(r.ReasonL2Json), wf = r.WorkflowStatus ? DT_WF_MAP[r.WorkflowStatus] : null;
    if (wf) parts.push(h('span', { class: 'wftag wf-' + r.WorkflowStatus.toLowerCase(), text: wf.short }));
    if (l2.length) parts.push(h('span', { class: 'l2tag', text: l2.join(', ') }));
    if (v) parts.push(h('span', { text: v }));
    return parts.length ? h('span', { class: 'dtnotecell' }, parts) : '';
  }
  var rawCols = [{ key: 'Machine', label: 'Máy' }, { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt }, { key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT }, { key: 'EndTime', label: 'Kết thúc', fmt: fmtDT }, { key: 'Minutes', label: 'Số phút', num: true },
    { key: 'Status', label: 'Trạng thái', fmt: badge, csv: function (v) { return STATUS[v].name; } },
    { key: 'AlarmText', label: 'Lỗi máy' }, { key: 'ReasonName', label: 'Lý do', fmt: function (v, r) { return reasonCell(v, r); } }, { key: 'Note', label: 'Ghi chú', wrap: true, fmt: dtNoteFmt }];
  var grpCols = [{ key: 'Machine', label: 'Máy' }, { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt }, { key: 'StartTime', label: 'Bắt đầu', fmt: fmtDT },
    { key: 'EndTime', label: 'Kết thúc', fmt: function (v, r) { return r.Ongoing ? 'đang dừng' : fmtDT(v); }, cls: function (v, r) { return r.Ongoing ? 'warn' : ''; } },
    { key: 'Minutes', label: 'Phút dừng', num: true, fmt: function (v, r) { return num(v, 1) + (r.SpanMinutes - v >= 1 ? ' / ' + num(r.SpanMinutes, 1) : ''); },
      csv: function (v) { return v; } },
    { key: 'ReasonName', label: 'Lý do', fmt: function (v, r) { return reasonCell((v || '') + (v && r.NoReason ? ' (còn ' + r.NoReason + ' lần chưa có)' : ''), r); },
      cls: function (v, r) { return r.NoReason ? 'warn' : ''; } },
    { key: 'Events', label: 'Số lần', num: true, fmt: function (v) { return v > 1 ? v + ' lần gộp' : '1'; }, csv: function (v) { return v; } },
    { key: 'AlarmText', label: 'Lỗi / Mất KN', wrap: true, fmt: function (v, r) {
      var p = [];
      if (r.ErrMinutes > 0) p.push((v || 'Lỗi') + ' · ' + num(r.ErrMinutes, 1) + ' phút');
      if (r.OffMinutes > 0) p.push('Tắt máy / Mất KN · ' + num(r.OffMinutes, 1) + ' phút');
      return p.join(' · ');
    } },
    { key: 'SuggestName', label: 'Gợi ý', fmt: function (v, r) { return v && r.NoReason ? v + (r.MoldChanges ? ' (có lắp/tháo khuôn)' : '') : ''; } },
    { key: 'Note', label: 'Ghi chú', wrap: true, fmt: dtNoteFmt }];
  function grouped() { return !raw.checked; }
  /** Ô Lý do: được sửa → nút mở bảng chọn nhanh cho riêng lần dừng này (26/11/2026). */
  function reasonCell(v, r) {
    var need = !v || r.NoReason;
    if (need) return create ? btn(v || 'Chọn lý do', function () { dtQuick([r], grouped(), done); }, 'rbtn need', 'hand-click') : (v || '');
    if (r.NeedDetail) {
      var lbl = r.ReasonCode === 'DUNGNGAN' ? 'Dừng ngắn · Đổi lý do' : (v || 'Lý do') + ' · Bổ sung';
      return create ? btn(lbl, function () { dtQuick([r], grouped(), done); }, 'rbtn need-det', 'alert-triangle') : (v || '');
    }
    return edit ? btn(v, function () { dtQuick([r], grouped(), done); }, 'rbtn', 'pencil') : (v || '');
  }
  function done() { reload(); refreshDtBadge(); }
  function loadSum() {
    var f0 = first; first = false;
    api('GET', '/api/downtime/pending?' + qs({ machine: machine.value, from: from.value + 'T00:00' })).then(function (s) {
      DT_CFG.minMinutes = s.minMinutes; DT_CFG.runSec = s.runSec;
      if (f0 && !raw.checked && !minM.dataset.touched) minM.value = s.minMinutes;
      var noR = Math.max(0, (s.pending || 0) - (s.needDetail || 0));
      var detTxt = s.needDetail > 0 ? ' · cần bổ sung ' + s.needDetail + ' lần' : '';
      sum.textContent = 'Hỏi lý do khi dừng từ ' + s.minMinutes + ' phút (gộp các lần dừng cách nhau dưới ' + Math.round(s.runSec / 60 * 10) / 10 + ' phút chạy). Từ ' +
        from.value.split('-').reverse().join('/') + ': ' + s.longCount + ' lần dừng dài, ' + num(s.longMinutes, 0) + ' phút – chưa có lý do ' + noR + ' lần' + detTxt + ' (' + num(s.pendingMinutes, 0) +
        ' phút) · dừng ngắn ' + num(s.shortCount) + ' lần, ' + num(s.shortMinutes, 0) + ' phút (không cần lý do).';
    }, function () { sum.textContent = ''; });
  }
  var reload = listPage(box, { csvName: 'LyDoDung', lazy: true,
    barClass: 'anabar',                                                         // bộ lọc gọn trên điện thoại (26/11/2026)
    filters: [].concat([h('div', { class: 'af afm' }, field('Máy', machine).concat([machineQrBtn(machine)])), crew ? h('div', { class: 'af' }, field('Tổ', crew)) : null, h('div', { class: 'af' }, field('Từ ngày', from)),
      h('div', { class: 'af' }, field('Dừng từ (phút)', minM)),
      h('div', { class: 'afc' }, [h('label', null, [only, ' Chỉ lần chưa có lý do']), h('label', { title: 'Bảng cũ: mỗi lần chuyển trạng thái 1 dòng, không gộp' }, [raw, ' Từng sự kiện'])])],
      [btn('Xuất CSV', function () { exportCsv(grouped() ? 'LanDung' : 'LyDoDung', lastRows, grouped() ? grpCols : rawCols); })],
      state.user.level >= 3 ? [btn('⚙ Ngưỡng', settings)] : []),
    url: function () {                                                          // 27/11/2026 (gói 27f): lần đầu không đợi /pending – tải bảng + tóm tắt song song,
      var f0 = first; loadSum();                                                //   lần đầu không gửi minMinutes → server dùng ngưỡng Quản trị đặt
      return (grouped() ? '/api/downtime/groups?' : '/api/downtime?') + qs({ machine: machine.value, crew: crew ? crew.value : '', from: from.value + 'T00:00',
        minMinutes: f0 && grouped() && !minM.dataset.touched ? '' : minM.value, onlyNoReason: only.checked ? 1 : 0 }); },
    render: function (rows) {
      touched = false; lastRows = rows; if (create) bulkShow(0);
      return g = grid(rows, grouped() ? grpCols : rawCols, { select: create,
        mobile: function (r) {                                                 // điện thoại: 1 dòng / lần dừng (26/11/2026)
          var t0 = fmtDT(r.StartTime), t1 = r.Ongoing ? 'đang dừng' : fmtDT(r.EndTime).slice(11, 16);
          var wf = r.WorkflowStatus && DT_WF_MAP[r.WorkflowStatus] ? ' · [' + DT_WF_MAP[r.WorkflowStatus].short + ']' : '';
          var l2 = dtParseL2(r.ReasonL2Json);
          return mline(r.Machine + ' · ' + num(r.Minutes, 1) + ' phút', t0.slice(0, 5) + ' ' + t0.slice(11, 16) + ' → ' + t1 +
            (r.AlarmText ? ' · ' + r.AlarmText : '') + (r.OffMinutes > 0 ? ' · Mất KN ' + num(r.OffMinutes, 1) + 'p' : '') + (r.SuggestName && r.NoReason ? ' · gợi ý: ' + r.SuggestName : '') +
            wf + (l2.length ? ' · ' + l2.join(', ') : '') + (r.Note ? ' · ' + r.Note : ''),
            grouped() ? reasonCell((r.ReasonName || '') + (r.ReasonName && r.NoReason ? ' (còn ' + r.NoReason + ')' : ''), r) : reasonCell(r.ReasonName, r));
        }, sortId: grouped() ? 'dt-grp' : 'dt-raw', empty: 'Không có lần dừng nào cần gán lý do.',
        onSelect: function (s) {                                                 // đánh dấu các lần cùng gợi ý → tự điền ô Lý do (nếu chưa tự chọn tay)
          bulkShow(s.length);
          if (touched || !s.length) return;
          var sg = s[0].Suggest; if (sg && s.every(function (r) { return r.Suggest === sg; })) reason.value = sg;
        } });
    } });
  box.lastChild.previousSibling.before(sum);
  reason.onPick = function () { touched = true; };
  machine.addEventListener('change', function () { reload(); });                     // chọn máy (hoặc quét QR máy) là tải luôn
  if (crew) crew.addEventListener('change', function () { reload(); });
  raw.addEventListener('change', function () { minM.value = raw.checked ? 3 : DT_CFG.minMinutes; reload(); });
  only.addEventListener('change', function () { reload(); });
  // Gán nhiều lần cùng lúc: chỉ hiện khi đã đánh dấu dòng. Bấm nút lý do = chọn, rồi bấm Gán.
  var bulkBtn = btn('Gán lý do', function () {
    var sel_ = g ? g.selected() : [];
    if (!sel_.length) { toast('Đánh dấu ít nhất một lần dừng.', true); return; }
    if (!reason.value) { toast('Bấm chọn một lý do.', true); return; }
    dtAssign(sel_, grouped(), reason.value, note.value, [], note.workflow).then(function () { note.value = ''; note.workflow = ''; reason.value = ''; touched = false; done(); }, fail);
  }, 'primary', 'check');
  var bulk = h('div', { class: 'dtbulk', style: 'display:none' }, [h('div', { class: 'dtbulkh' }, [h('b', { text: 'Gán cùng lý do cho các lần đã đánh dấu' }),
    btn('Bỏ đánh dấu', function () { if (g) g.clearSel(); }, '', 'x')]), reason.el, h('div', { class: 'dtbulkf' }, [note.el, bulkBtn])]);
  function bulkShow(n) { bulk.style.display = n ? '' : 'none'; setBtn(bulkBtn, 'Gán lý do cho ' + n + ' lần', 'check'); }
  if (edit) box.insertBefore(bulk, box.children[1]);
  function settings() {
    dialog('Ngưỡng hỏi lý do dừng', [
      { name: 'minMinutes', label: 'Hỏi lý do khi dừng từ (phút)', type: 'int', value: DT_CFG.minMinutes },
      { name: 'runSec', label: 'Gộp nếu chạy lại dưới (giây)', type: 'int', value: DT_CFG.runSec }],
      function (v) { return api('POST', '/api/downtime/settings', { minMinutes: String(v.minMinutes), runSec: String(v.runSec) }).then(function () {
        toast('Đã lưu ngưỡng.'); DT_CFG.minMinutes = v.minMinutes; minM.value = v.minMinutes; reload(); refreshDtBadge(); }); },
      {});
  }
  minM.addEventListener('input', function () { minM.dataset.touched = '1'; });
  reload();
}
/* ---- Chọn lý do dừng nhanh (26/11/2026): nút lớn có icon, lý do hay dùng (trên máy này) xếp trước, ghi chú gần đây bấm 1 lần. */
var DT_ICON = { MAYHONG: 'alert-octagon', BAOTRI: 'tools', KHUON: 'tool', KHUONKH: 'calendar-event', THUKHUON: 'flask', VATLIEU: 'package', NHANSU: 'user-off',
  CHATLUONG: 'shield-check', KHONGKH: 'calendar-off', KHAC: 'dots' };
function reasonIcon(r) {
  if (r.icon) return r.icon;                                         // icon chọn ở Danh mục → Lý do dừng (SQL 36)
  if (DT_ICON[r.id]) return DT_ICON[r.id];
  var n = (r.name || '').toLowerCase();
  return /hỏng|sửa máy|lỗi máy/.test(n) ? 'alert-octagon' : /bảo trì|bảo dưỡng/.test(n) ? 'tools' : /khuôn/.test(n) ? 'tool' : /liệu/.test(n) ? 'package' :
    /người|nhân sự|công nhân/.test(n) ? 'user-off' : /chất lượng|lỗi sp|sản phẩm lỗi/.test(n) ? 'shield-check' : /kế hoạch/.test(n) ? 'calendar-off' : 'circle-dot';
}
function lsJson(k, d) { try { var v = JSON.parse(localStorage.getItem(k)); return v === null ? d : v; } catch (e) { return d; } }
function lsJsonSet(k, v) { lsSet(k, JSON.stringify(v)); }
function dtReasons() {
  var u = lsJson('mes.dtUse', {}), list = (state.lookups.reasons || []).map(function (r, i) { return { r: r, i: i }; });
  list.sort(function (a, b) { return (u[b.r.id] || 0) - (u[a.r.id] || 0) || a.i - b.i; });
  return list.map(function (x) { return x.r; });
}
/** Bảng nút lý do gom 3 cụm theo tác động OEE. pad.value = mã đang chọn; pad.onPick(mã) gọi khi bấm. */
function reasonPad(onPick, value, suggest) {
  var el = h('div', { class: 'rpad-wrap' }), pad = { el: el, onPick: onPick }, cur = '';
  var list = dtReasons(); if (suggest) list.sort(function (a, b) { return (b.id === suggest) - (a.id === suggest); });
  var TECH = { MAYHONG: 1, KHUON: 1, KHUONKH: 1, CHATLUONG: 1 };
  var grps = [
    { cls: 'plan', title: 'Có kế hoạch · Không trừ OEE', rows: [] },
    { cls: 'tech', title: 'Kỹ thuật & Khuôn · Trừ HS thời gian', rows: [] },
    { cls: 'ops', title: 'Vận hành & Khác · Trừ HS thời gian', rows: [] }
  ];
  list.forEach(function (r) {
    var planned = / \(có kế hoạch\)$/.test(r.name);
    if (planned) grps[0].rows.push(r);
    else if (r.area ? r.area === 'Kỹ thuật' : TECH[r.id]) grps[1].rows.push(r);   // Area sửa ở Danh mục → Lý do dừng (SQL 100); chưa gán thì theo mã mặc định
    else grps[2].rows.push(r);
  });
  grps.forEach(function (g) {
    if (!g.rows.length) return;
    var gridEl = h('div', { class: 'rpad' });
    g.rows.forEach(function (r) {
      var planned = g.cls === 'plan', name = r.name.replace(/ \(có kế hoạch\)$/, '');
      gridEl.appendChild(h('button', { type: 'button', class: 'rchip ' + g.cls + (r.id === suggest ? ' sug' : ''), 'data-id': r.id, title: r.name,
        onclick: function () { set(r.id); if (pad.onPick) pad.onPick(r.id); } },
        [tiIcon(reasonIcon(r)), h('span', null, [name, r.id === suggest ? h('small', { text: 'gợi ý' }) : planned ? h('small', { text: 'không trừ OEE' }) : null])]));
    });
    el.appendChild(h('div', { class: 'rpad-grp' }, [h('div', { class: 'rpad-head ' + g.cls, text: g.title }), gridEl]));
  });
  function set(v) { cur = v || ''; el.querySelectorAll('.rchip').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-id') === cur); }); }
  Object.defineProperty(pad, 'value', { get: function () { return cur; }, set: set });
  set(value); return pad;
}
/* ---- Chi tiết cấp 2, trạng thái xử lý & giọng nói cho Lý do dừng + MES Agent (06-07/12/2026) */
var DT_L2 = {
  MAYHONG: ['Thủy lực / Áp suất', 'Gia nhiệt / Đầu phun', 'Kẹt khuôn / Đẩy SP', 'Robot lấy SP', 'Jig khoan gate / Phụ trợ', 'Tủ điện / Cảm biến', 'Mất tín hiệu MES / I-O'],
  KHUON: ['Vệ sinh khuôn', 'Đứt gate / Tắc nhựa', 'Chỉnh thông số ép', 'Kẹt pin / Chốt đẩy / Slide', 'Rò nước / Dầu khuôn', 'Thay khuôn đột xuất', 'Đổi màu / Vệ sinh nòng'],
  KHUONKH: ['Lắp / tháo khuôn', 'Lên nhiệt / Sấy liệu', 'Chỉnh thông số đầu lô', 'Chờ QC mẫu đầu'],
  CHATLUONG: ['Bavia', 'Thiếu liệu', 'Cháy khí / Vết bạc', 'Cong vênh / Co rút', 'Lẫn màu / Dị vật', 'Chờ QC duyệt mẫu'],
  VATLIEU: ['Hết nhựa', 'Chờ sấy nhựa', 'Hết SUS / Insert', 'Đổi mẻ / Lọc tạp chất'],
  NHANSU: ['Không có người thay máy', 'Dừng giải lao', 'Thiếu công nhân đứng máy', 'Họp ca / Đào tạo'],
  THUKHUON: ['Thử khuôn mới (T0/T1)', 'Test mẫu R&D', 'Test máy / Hiệu chuẩn', 'Thử vật liệu mới']
};
var DT_WF = [
  { code: 'REPORTED_TECH', label: 'Đã báo kỹ thuật', short: 'Đã báo KT' },
  { code: 'WAITING_REPAIR', label: 'Đang chờ sửa', short: 'Chờ sửa' },
  { code: 'WAITING_QC', label: 'Chờ QC duyệt mẫu', short: 'Chờ QC' },
  { code: 'WAITING_PARTS', label: 'Chờ vật tư / phụ tùng', short: 'Chờ VT' },
  { code: 'RESOLVED', label: 'Đã xử lý xong', short: 'Đã xong' }
];
var DT_WF_MAP = {}; DT_WF.forEach(function (w) { DT_WF_MAP[w.code] = w; });
function dtL2List(code) {
  if (!code) return null;
  var dbList = state.lookups && state.lookups.stopReasonL2;
  if (Array.isArray(dbList)) {
    var arr = dbList.filter(function (x) { return String(x.reason || '').toUpperCase() === String(code).toUpperCase(); }).map(function (x) { return x.name; });
    return arr.length ? arr : null;
  }
  return DT_L2[code] || null;
}
function dtParseL2(raw) {
  if (!raw) return [];
  if (Array.isArray(raw)) return raw;
  try { var a = JSON.parse(raw); return Array.isArray(a) ? a : []; } catch (e) { return []; }
}
/** Nút Micro Web Speech API (vi-VN): chỉ hiện khi trình duyệt hỗ trợ trên HTTPS/localhost; tự dừng sạch khi đóng. */
function voiceInputWrap(inp) {
  var SR = (window.isSecureContext && (window.SpeechRecognition || window.webkitSpeechRecognition)) || null;
  var wrap = h('div', { class: 'vwrap' }, [inp]), rec = null, listening = false;
  function stop() {
    if (rec) { try { rec.stop(); } catch (e) { } rec = null; }
    listening = false;
    if (mbtn) mbtn.classList.remove('on');
  }
  var mbtn = null;
  if (SR) {
    mbtn = h('button', { type: 'button', class: 'vbtn', title: 'Nhập bằng giọng nói (Tiếng Việt)', 'aria-label': 'Nhập giọng nói',
      onclick: function () {
        if (listening) { stop(); return; }
        try {
          rec = new SR(); rec.lang = 'vi-VN'; rec.continuous = false; rec.interimResults = false;
          rec.onstart = function () { listening = true; mbtn.classList.add('on'); };
          rec.onresult = function (ev) {
            var t = ev.results && ev.results[0] && ev.results[0][0] ? ev.results[0][0].transcript.trim() : '';
            if (t) { inp.value = (inp.value.trim() ? inp.value.trim() + ' ' : '') + t; inp.dispatchEvent(new Event('input')); }
          };
          rec.onerror = function () { stop(); };
          rec.onend = function () { stop(); };
          rec.start();
        } catch (e) { stop(); }
      } }, tiIcon('microphone'));
    wrap.appendChild(mbtn);
  }
  return { el: wrap, stop: stop };
}
/** Ô ghi chú + 5 chip trạng thái xử lý (WorkflowStatus) + ghi chú gần đây + Micro. */
function dtNoteBox() {
  var inp = h('input', { type: 'text', placeholder: 'Ghi chú (không bắt buộc)', maxlength: 200, enterkeyhint: 'done' });
  var vw = voiceInputWrap(inp), wfWrap = h('div', { class: 'wfchips' }), recent = h('div', { class: 'rnotes' }), wfVal = '';
  function setWf(code) {
    wfVal = (wfVal === code) ? '' : (code || '');
    wfWrap.querySelectorAll('button').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-wf') === wfVal); });
  }
  DT_WF.forEach(function (w) {
    wfWrap.appendChild(h('button', { type: 'button', class: 'wfchip wf-' + w.code.toLowerCase(), 'data-wf': w.code, text: w.label, onclick: function () { setWf(w.code); } }));
  });
  var wfLabels = DT_WF.map(function (w) { return w.label; });
  var preset = (state.lookups.dtNotes || []).map(function (x) { return x.name; }).filter(function (t) { return wfLabels.indexOf(t) < 0; });
  preset.forEach(function (t) { recent.appendChild(h('button', { type: 'button', class: 'preset', text: t, onclick: function () { inp.value = t; } })); });
  lsJson('mes.dtNotes', []).filter(function (t) { return preset.indexOf(t) < 0 && wfLabels.indexOf(t) < 0; }).slice(0, 6)
    .forEach(function (t) { recent.appendChild(h('button', { type: 'button', text: t, onclick: function () { inp.value = t; } })); });
  var box = { el: h('div', { class: 'rnote' }, [wfWrap, vw.el, recent]), input: inp, stopVoice: vw.stop };
  Object.defineProperty(box, 'value', { get: function () { return inp.value.trim(); }, set: function (v) { inp.value = v || ''; } });
  Object.defineProperty(box, 'workflow', { get: function () { return wfVal; }, set: function (v) { wfVal = ''; if (v) setWf(v); else setWf(''); } });
  return box;
}
function dtNorm(s) {
  var x = String(s || '').toLowerCase().replace(/đ/g, 'd');
  return (x.normalize ? x.normalize('NFD') : x).replace(/[\u0300-\u036f]/g, '').replace(/[^a-z0-9&]+/g, ' ').trim();
}
function dtGuessReasons(noteText, withStatic) {
  var reasons = dtReasons(), rName = {}, activeL2 = {};
  reasons.forEach(function (x) {
    if (!x || !x.id || x.id === 'KHAC') return;
    var id = String(x.id).toUpperCase();
    if (!rName[id]) rName[id] = String(x.name || id).replace(/ \(có kế hoạch\)$/, '');
    if (!activeL2[id]) activeL2[id] = dtL2List(id);
  });
  var out = [], seen = {};
  function addItem(code, l2) {
    var k = code + '|' + l2;
    if (seen[k] || out.length >= 8) return;
    seen[k] = 1;
    out.push({ code: code, reasonName: rName[code] || code, l2: l2 });
  }
  var q = dtNorm(noteText), padded = q ? ' ' + q + ' ' : '';
  if (padded) {
    String(sysv('dtOtherKeywords') || '').split(';').forEach(function (rule) {
      if (out.length >= 8) return;
      var eq = rule.indexOf('=');
      if (eq <= 0) return;
      var left = rule.slice(0, eq).trim(), kws = rule.slice(eq + 1);
      var col = left.indexOf(':');
      var code = (col >= 0 ? left.slice(0, col) : left).trim().toUpperCase();
      var want = col >= 0 ? left.slice(col + 1).trim() : '';
      if (!code || code === 'KHAC' || !rName[code]) return;
      var hit = kws.split('|').some(function (kw) {
        var k = dtNorm(kw);
        return k && padded.indexOf(' ' + k + ' ') >= 0;
      });
      if (!hit) return;
      var l2 = '', list = activeL2[code];
      if (want && list && list.length) {
        var wn = dtNorm(want);
        l2 = list.filter(function (lbl) { return dtNorm(lbl) === wn; })[0]
          || list.filter(function (lbl) { return dtNorm(lbl).indexOf(wn) >= 0; })[0] || '';
      }
      addItem(code, l2);
    });
  }
  if (q.length >= 3) {
    var qWords = q.split(' ').filter(function (w) { return w.length >= 3; });
    reasons.forEach(function (x) {
      var code = String(x.id || '').toUpperCase();
      if (!code || code === 'KHAC' || !activeL2[code]) return;
      activeL2[code].forEach(function (lbl) {
        var nm = dtNorm(lbl);
        if (nm.indexOf(q) >= 0) { addItem(code, lbl); return; }
        var nWords = nm.split(' ').filter(Boolean), hits = 0, used = {};
        qWords.forEach(function (w) { if (!used[w] && nWords.indexOf(w) >= 0) { used[w] = 1; hits++; } });
        if (hits >= (nWords.length <= 2 ? 1 : 2)) addItem(code, lbl);
      });
    });
  }
  if (withStatic) {
    String(sysv('dtOtherSuggest') || '').split(',').forEach(function (raw) {
      var p = raw.trim(), ix = p.indexOf(':');
      if (ix <= 0) return;
      var code = p.slice(0, ix).trim().toUpperCase(), want = p.slice(ix + 1).trim();
      if (!code || code === 'KHAC' || !want || !activeL2[code]) return;
      var match = activeL2[code].filter(function (lbl) { return lbl === want || dtNorm(lbl) === dtNorm(want); })[0];
      if (match) addItem(code, match);
    });
  }
  return out;
}
/** Gán lý do cho các dòng (lần dừng gộp hoặc từng sự kiện); kèm chi tiết cấp 2 và trạng thái xử lý. */
function dtAssign(rows, grouped, code, note, reasonL2, workflowStatus) {
  var noteTrim = String(note || '').trim(), l2 = Array.isArray(reasonL2) ? reasonL2 : [];
  var guess = (code === 'KHAC' && noteTrim && !l2.length) ? dtGuessReasons(noteTrim, false)[0] : null;
  var ask = guess ? confirmDlg('Ghi chú "' + noteTrim + '" giống lý do: ' + guess.reasonName + (guess.l2 ? ' · ' + guess.l2 : '') + '. Chuyển sang lý do này?',
    { title: 'Kiểm tra Lý do khác', okText: 'Chuyển', cancelText: 'Giữ Khác', danger: false }).then(function (ok) {
      if (ok) { code = guess.code; l2 = guess.l2 ? [guess.l2] : []; }
    }) : Promise.resolve();
  return ask.then(function () {
    if (code === 'KHAC' && noteTrim.length < 5 && !l2.length) {
      var m0 = 'Lý do Khác: bắt buộc nhập ghi chú (từ 5 ký tự).';
      toast(m0, true); return Promise.reject(new Error(m0));
    }
    var rObj = (state.lookups.reasons || []).filter(function (x) { return x.id === code; })[0];
    var planned = rObj && / \(có kế hoạch\)$/.test(rObj.name);
    var detailMin = Number(sysv('dtDetailMinMinutes')) || 30;
    var maxMin = rows.reduce(function (mx, x) { return Math.max(mx, Number(x.Minutes) || 0); }, 0);
    if (!planned && code !== 'DUNGNGAN' && detailMin > 0 && maxMin >= detailMin && !l2.length && noteTrim.length < 5) {
      var m1 = 'Dừng sự cố từ ' + detailMin + ' phút: chọn ít nhất 1 chi tiết cấp 2 hoặc nhập ghi chú (từ 5 ký tự).';
      toast(m1, true); return Promise.reject(new Error(m1));
    }
    var body;
    if (rows.length === 1 && rows[0].logId) {
      body = { logId: rows[0].logId, reason: code, note: noteTrim, reasonL2: l2, workflowStatus: workflowStatus || '' };
    } else {
      var ids = [];
      rows.forEach(function (r) { if (r.Ids) String(r.Ids).split(',').forEach(function (x) { ids.push(+x); }); else ids.push(r.Id); });
      body = { ids: ids, reason: code, note: noteTrim, reasonL2: l2, workflowStatus: workflowStatus || '', groups: grouped ? rows.length : '' };
    }
    return api('POST', '/api/downtime/reason', body).then(function () {
      var u = lsJson('mes.dtUse', {}); u[code] = (u[code] || 0) + 1; lsJsonSet('mes.dtUse', u);
      if (noteTrim) { var ns = lsJson('mes.dtNotes', []).filter(function (t) { return t !== noteTrim; }); ns.unshift(noteTrim); lsJsonSet('mes.dtNotes', ns.slice(0, 10)); }
      toast('Đã gán "' + (rObj ? rObj.name : code) + '" cho ' + rows.length + (grouped ? ' lần dừng.' : ' dòng.'));
    });
  });
}
/** Bảng chọn nhanh cho 1 lần dừng: 1 chạm lưu ngay cho lý do đơn giản (< 30p); mở chip cấp 2 + nút Lưu cho nhóm kỹ thuật / >= 30p / Khác. */
function dtQuick(rows, grouped, after) {
  var r = rows[0], err = h('div', { class: 'err' }), note = dtNoteBox(), busy = false;
  var curCode = r.ReasonCode || '', selL2 = dtParseL2(r.ReasonL2Json), sugBox = h('div', { class: 'dtq-sug', style: 'display:none' }), l2Box = h('div', { class: 'l2box' });
  if (r.Note) note.value = r.Note;
  if (r.WorkflowStatus) note.workflow = r.WorkflowStatus;
  var stopMin = Number(r.Minutes) || 0, detailMin = Number(sysv('dtDetailMinMinutes')) || 30;
  var info = r.Machine + ' · ' + fmtDT(r.StartTime) + ' → ' + (r.Ongoing ? 'đang dừng' : fmtDT(r.EndTime)) + ' · ' + num(r.Minutes, 1) + ' phút' +
    (r.AlarmText ? ' · lỗi: ' + r.AlarmText : '') + (r.OffMinutes > 0 ? ' · tắt máy / mất KN: ' + num(r.OffMinutes, 1) + ' phút' : '') + (r.MoldChanges ? ' · có lắp/tháo khuôn' : '');

  function buildSug() { return dtGuessReasons(note.value, true); }
  function drawSug(code) {
    clear(sugBox);
    if (code !== 'KHAC' && (code || note.value.length < 3)) { sugBox.style.display = 'none'; return; }
    var items = code === 'KHAC' ? buildSug() : dtGuessReasons(note.value, false);
    if (!items.length) { sugBox.style.display = 'none'; return; }
    sugBox.style.display = '';
    items.forEach(function (it) {
      var kids = [it.l2 || it.reasonName];
      if (it.l2) kids.push(h('small', { text: ' · ' + it.reasonName }));
      sugBox.appendChild(h('button', { type: 'button', class: 'dtq-sugchip', onclick: function () {
        selL2 = it.l2 ? [it.l2] : [];
        pad.value = it.code;
        pad.onPick(it.code);
      } }, kids));
    });
  }
  function needsDetail(code) {
    if (!code) return false;
    if (dtL2List(code) || code === 'KHAC') return true;
    var rObj = (state.lookups.reasons || []).filter(function (x) { return x.id === code; })[0];
    var planned = rObj && / \(có kế hoạch\)$/.test(rObj.name);
    return !planned && code !== 'DUNGNGAN' && detailMin > 0 && stopMin >= detailMin;
  }
  function drawL2(code) {
    clear(l2Box);
    var opts = dtL2List(code);
    if (!opts) { l2Box.style.display = 'none'; return; }
    l2Box.style.display = '';
    selL2 = selL2.filter(function (x) { return opts.indexOf(x) >= 0; });
    var wrap = h('div', { class: 'l2chips' });
    opts.forEach(function (lbl) {
      var b = h('button', { type: 'button', class: 'l2chip' + (selL2.indexOf(lbl) >= 0 ? ' on' : ''), text: lbl, onclick: function () {
        var i = selL2.indexOf(lbl);
        if (i >= 0) selL2.splice(i, 1); else selL2.push(lbl);
        b.classList.toggle('on', selL2.indexOf(lbl) >= 0);
        err.textContent = '';
      } });
      wrap.appendChild(b);
    });
    l2Box.appendChild(h('div', { class: 'l2head', text: 'Chi tiết cấp 2' }));
    l2Box.appendChild(wrap);
  }
  function submit(code) {
    if (busy) return;
    if (!code) { err.textContent = 'Chọn một lý do dừng.'; return; }
    busy = true; err.textContent = '';
    setBusy(saveBtn, true, 'Đang lưu…');
    dtAssign(rows, grouped, code, note.value, dtL2List(code) ? selL2 : [], note.workflow).then(function () {
      close(); if (after) after();
    }, function (e) {
      busy = false; setBusy(saveBtn, false); err.textContent = e.message;
    });
  }
  var saveBtn = btn('Lưu lý do', function () { submit(pad.value); }, 'primary', 'check');
  saveBtn.style.display = curCode ? '' : 'none';
  var pad = reasonPad(function (code) {
    err.textContent = '';
    drawSug(code);
    if (needsDetail(code)) {
      drawL2(code);
      saveBtn.style.display = '';
      note.input.placeholder = (code === 'KHAC' || stopMin >= detailMin) ? 'Ghi chú chi tiết (từ 5 ký tự nếu không chọn cấp 2)' : 'Ghi chú (không bắt buộc)';
    } else {
      l2Box.style.display = 'none';
      submit(code);
    }
  }, curCode, r.Suggest);
  note.input.addEventListener('input', function () { if (pad.value === 'KHAC' || !pad.value) drawSug(pad.value); });
  drawSug(curCode);
  drawL2(curCode);
  if (curCode && (curCode === 'KHAC' || stopMin >= detailMin))
    note.input.placeholder = 'Ghi chú chi tiết (từ 5 ký tự nếu không chọn cấp 2)';

  var clearBtn = (curCode && canEdit('downtime')) ? btn('Xóa lý do', function () {
    if (busy) return;
    if (!confirmBox('Xóa lý do dừng "' + (r.ReasonName || curCode) + '" của máy ' + (r.Machine || '') + '?')) return;
    busy = true; err.textContent = '';
    setBusy(clearBtn, true, 'Đang xóa…');
    var payload;
    if (r.logId) payload = { logId: r.logId };
    else {
      var ids = [];
      rows.forEach(function (x) { if (x.Ids) String(x.Ids).split(',').forEach(function (id) { ids.push(+id); }); else ids.push(x.Id); });
      payload = { ids: ids };
    }
    api('POST', '/api/downtime/clear', payload).then(function () {
      toast('Đã xóa lý do dừng.'); close(); if (after) after();
    }, function (e) { busy = false; setBusy(clearBtn, false); err.textContent = e.message; });
  }, 'danger', 'trash') : null;
  function close() { note.stopVoice(); ov.remove(); document.removeEventListener('keydown', key); }
  function key(e) { if (e.key === 'Escape') close(); }
  var ov = h('div', { class: 'overlay dtq', role: 'dialog', 'aria-modal': 'true', onclick: function (e) { if (e.target === ov) close(); } }, h('div', { class: 'dialog' }, [
    h('div', { class: 'dlgh' }, [h('h3', { text: 'Chọn lý do dừng' }), h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', text: '✕', onclick: close })]),
    h('div', { class: 'body' }, [h('div', { class: 'note', text: info }),
      r.ReasonName ? h('div', { class: 'note', text: 'Lý do hiện tại: ' + r.ReasonName }) : null,
      pad.el, sugBox, l2Box, note.el]), err,
    h('div', { class: 'foot' }, [clearBtn, btn('Đóng', close, '', 'x'), saveBtn])]));
  document.addEventListener('keydown', key);
  document.body.appendChild(ov);
}
function refreshAgentBadge() {
  if (!state.agentOn) return;
  return api('GET', '/api/agent/badge').then(function (s) {
    if (!s || !s.installed) { setBadge('handover', 0); return; }
    setBadge('handover', s.count, (s.handovers ? s.handovers + ' bản nháp giao ca mới' : '') + (s.handovers && s.alerts ? ' · ' : '') + (s.alerts ? s.alerts + ' cảnh báo AI' : ''));
  }, function () { });
}
function copyTextSafe(txt) {
  if (navigator.clipboard && navigator.clipboard.writeText) {
    return navigator.clipboard.writeText(txt).catch(function () { return copyFallback(txt); });
  }
  return copyFallback(txt);
}
function copyFallback(txt) {
  return new Promise(function (res, rej) {
    try {
      var ta = h('textarea', { style: 'position:fixed;left:-9999px;top:0' });
      ta.value = txt; document.body.appendChild(ta); ta.select();
      var ok = document.execCommand('copy'); document.body.removeChild(ta);
      if (ok) res(); else rej(new Error('Trình duyệt không cho phép sao chép tự động.'));
    } catch (e) { rej(e); }
  });
}
function hoClean(s) {
  return String(s || '').split(/<\s*\/?\s*parameter\b/i)[0]
    .replace(/\\r\\n|\\n/g, '\n').replace(/\*\*([^*]+)\*\*/g, '$1')
    .replace(/\[([^\]]+)\]\([^)]+\)/g, '$1').replace(/\n{3,}/g, '\n\n').trim().replace(/[",]+$/, '');
}
function hoTitle(code, title) {
  var t = hoClean(title);
  if (!code) return t;
  return t.toUpperCase().indexOf(String(code).toUpperCase()) === 0 || t.indexOf('[' + code + ']') >= 0 ? t : '[' + code + '] ' + t;
}
/** Trang Bàn giao ca & Trợ lý AI (#handover – 06/12/2026, bản gọn 3 tab trên mobile). */
function pageHandover(page, params, ctx) {
  var create = canCreate('handover'), edit = canEdit('handover'), isAdm = state.user && state.user.role === 'Admin';
  var data = null, logData = null, curHoId = null, mTab = 'ho', vTab = (params && params.tab === 'logs') ? 'logs' : 'main';
  var logState = { kind: 'worker', date: '', level: 'ALL' };
  var vTabs = h('div', { class: 'ho-vbar' });
  var mTabs = h('div', { class: 'tabs hotabs' });
  var statusTxt = h('div', { class: 'ho-stat' });
  var hoCard = h('div', { class: 'card ho-main' }), sideCol = h('div', { class: 'ho-side' });
  var noteCard = h('div', { class: 'card ho-note' }), alertCard = h('div', { class: 'card ho-alerts' }), taskCard = h('div', { class: 'card ho-tasks' });
  var layout = h('div', { class: 'ho-grid', 'data-mtab': 'ho' }, [hoCard, sideCol]);
  var logPanel = h('div', { class: 'ag-logpanel', style: 'display:none' });
  if (create) sideCol.appendChild(noteCard);
  sideCol.appendChild(alertCard);
  sideCol.appendChild(taskCard);
  page.appendChild(vTabs);
  page.appendChild(mTabs);
  page.appendChild(layout);
  page.appendChild(logPanel);
  page.appendChild(statusTxt);

  function setView(v) {
    vTab = v;
    layout.style.display = v === 'main' ? '' : 'none';
    logPanel.style.display = v === 'logs' ? '' : 'none';
    drawTopTabs();
    drawTabs();
    if (v === 'logs') loadLogs();
  }
  function drawTopTabs() {
    clear(vTabs);
    var tWrap = h('div', { class: 'tabs' }, [
      h('button', { type: 'button', class: vTab === 'main' ? 'on' : '', text: 'Bàn giao & Cảnh báo', onclick: function () { setView('main'); } }),
      h('button', { type: 'button', class: vTab === 'logs' ? 'on' : '', text: 'Thống kê & Log', onclick: function () { setView('logs'); } })
    ]);
    vTabs.appendChild(tWrap);
    if (isAdm) {
      vTabs.appendChild(btn('Cài đặt Agent', function () {
        location.hash = '#syscfg?grp=' + encodeURIComponent('Trợ lý AI (MES Agent)');
      }, 'sm', 'settings'));
    }
  }
  function setTab(k) {
    if (k === 'logs') { setView('logs'); return; }
    vTab = 'main';
    layout.style.display = '';
    logPanel.style.display = 'none';
    mTab = k;
    layout.setAttribute('data-mtab', k);
    drawTopTabs();
    drawTabs();
  }
  function drawTabs() {
    clear(mTabs);
    var ac = ((data && data.alerts) || []).length + ((data && data.tasks) || []).length;
    var defs = [['ho', 'Giao ca'], ['al', 'Cảnh báo' + (ac ? ' (' + ac + ')' : '')]];
    if (create) defs.push(['nt', 'Ghi chú']);
    defs.push(['logs', 'Thống kê & Log']);
    defs.forEach(function (d) {
      var active = d[0] === 'logs' ? (vTab === 'logs') : (vTab === 'main' && mTab === d[0]);
      mTabs.appendChild(h('button', { type: 'button', 'data-k': d[0], class: active ? 'on' : '', text: d[1], onclick: function () { setTab(d[0]); } }));
    });
  }
  drawTopTabs();
  drawTabs();

  var stopVoice = null, noteOpen = false, openCards = {};
  var noteForm = null, noteListBox = h('div', { class: 'ho-nlist' });
  if (create) {
    var mSel = sel(state.lookups.machines || [], null, true);
    var priSel = h('select', null, [h('option', { value: 'NORMAL', text: 'Ghi chú thường' }), h('option', { value: 'HIGH', text: 'Chỉ thị ưu tiên' })]);
    var nInp = h('textarea', { rows: 2, maxlength: 1000, placeholder: 'Ghi chú bàn giao ca hoặc chỉ thị ưu tiên…' });
    var vw = voiceInputWrap(nInp); stopVoice = vw.stop;
    var sendBtn = btn('Gửi ghi chú', function () {
      var txt = nInp.value.trim();
      if (!txt) { toast('Nhập nội dung ghi chú ca.', true); return; }
      var mObj = (state.lookups.machines || []).filter(function (x) { return String(x.id) === String(mSel.value); })[0];
      setBusy(sendBtn, true, 'Đang gửi…');
      api('POST', '/api/agent/shift-note', { note: txt, priority: priSel.value, machineCode: mObj ? mObj.name.split(' ')[0] : '' }).then(function () {
        nInp.value = ''; mSel.value = ''; priSel.value = 'NORMAL'; noteOpen = false; syncNoteForm(); toast('Đã ghi nhận ghi chú ca.'); setBusy(sendBtn, false); load();
      }, function (e) { setBusy(sendBtn, false); fail(e); });
    }, 'primary', 'check');
    noteForm = h('div', { class: 'ho-nform', style: 'display:none' }, [
      h('div', { class: 'ho-nrow' }, [mSel, priSel]),
      vw.el,
      h('div', { class: 'ho-nact' }, [sendBtn])
    ]);
    var noteToggleBtn = btn('+ Viết ghi chú', function () {
      noteOpen = !noteOpen; syncNoteForm();
      if (noteOpen) setTimeout(function () { nInp.focus(); }, 0);
    }, 'sm');
    function syncNoteForm() {
      noteForm.style.display = noteOpen ? '' : 'none';
      noteToggleBtn.textContent = noteOpen ? 'Thu gọn' : '+ Viết ghi chú';
    }
    var noteHead = h('div', { class: 'ho-top' }, [
      h('h4', { class: 'ho-h', text: 'Ghi chú ca / Chỉ thị ưu tiên' }),
      noteToggleBtn
    ]);
    noteCard.appendChild(noteHead);
    noteCard.appendChild(noteForm);
    noteCard.appendChild(noteListBox);
  } else {
    noteCard.appendChild(h('h4', { class: 'ho-h', text: 'Ghi chú ca gần đây' }));
    noteCard.appendChild(noteListBox);
    sideCol.insertBefore(noteCard, alertCard);
  }

  var hoWaiting = false, hoWaitTimer = null, hoPrevTopId = null, hoWaitLeft = 0;
  function stopHoWait() {
    hoWaiting = false; hoWaitLeft = 0;
    if (hoWaitTimer) { clearTimeout(hoWaitTimer); hoWaitTimer = null; }
  }
  function removeAlertLocal(outboxId) {
    if (!data || !data.alerts) return;
    data.alerts = data.alerts.filter(function (x) { return x.OutboxId !== outboxId; });
    delete openCards['a:' + outboxId];
    drawTabs();
    renderSide();
  }
  function removeTaskLocal(outboxId) {
    if (!data || !data.tasks) return;
    data.tasks = data.tasks.filter(function (x) { return x.OutboxId !== outboxId; });
    delete openCards['t:' + outboxId];
    drawTabs();
    renderSide();
  }
  function openResolveAlert(a) {
    dialog('Xác nhận đã xử lý cảnh báo', [
      { name: 'note', label: 'Ghi chú xử lý (tùy chọn)', type: 'text', placeholder: 'VD: Đã thay pin / siết lại giắc cảm biến' }
    ], function (v) {
      var note = String(v.note || '').trim().slice(0, 300);
      return api('POST', '/api/agent/outbox/ack', { outboxId: a.OutboxId, status: 'RESOLVED', note: note }).then(function () {
        removeAlertLocal(a.OutboxId);
        refreshAgentBadge();
        toast('Đã đánh dấu xử lý xong cảnh báo.');
        load();
      });
    }, { note: hoTitle(a.MachineCode, a.Title), okText: 'Đã xử lý' });
  }
  function openCloseTask(t) {
    dialog('Đóng task theo dõi', [
      { name: 'note', label: 'Ghi chú đóng task (tùy chọn)', type: 'text', placeholder: 'VD: Máy đã chạy ổn định sau xử lý' }
    ], function (v) {
      var note = String(v.note || '').trim().slice(0, 300);
      return api('POST', '/api/agent/task/close', { outboxId: t.OutboxId, note: note }).then(function () {
        removeTaskLocal(t.OutboxId);
        toast('Đã đóng task theo dõi.');
        load();
      });
    }, { note: hoTitle(t.MachineCode, t.Title), okText: 'Đóng task' });
  }
  function setRowBtnsDisabled(wrap, dis) {
    Array.prototype.forEach.call(wrap.querySelectorAll('button'), function (el) { el.disabled = dis; });
  }
  function openFeedback(item, isAlert) {
    var noteTxt = item && item.Title ? hoTitle(item.MachineCode, item.Title) : '';
    dialog('Góp ý sửa sai cho Trợ lý AI', [
      { name: 'text', label: 'Nội dung đính chính', type: 'text', required: true, placeholder: 'VD: Máy A-11 lỏng giắc cảm biến tay gắp' }
    ], function (v) {
      var txt = String(v.text || '').trim();
      if (txt.length < 3) return Promise.reject(new Error('Nhập nội dung đính chính tối thiểu 3 ký tự.'));
      return api('POST', '/api/agent/feedback', {
        outboxId: item ? item.OutboxId : '', machineCode: item ? (item.MachineCode || '') : '', refTaskId: item ? (item.RefTaskId || '') : '', text: txt
      }).then(function (res) {
        if (item && (isAlert || (res && res.dismissed))) {
          removeAlertLocal(item.OutboxId);
          refreshAgentBadge();
          toast('Đã lưu đính chính và đóng cảnh báo.');
          load();
        } else {
          toast('Đã gửi đính chính cho Trợ lý AI.');
        }
      });
    }, { note: noteTxt, okText: 'Lưu đính chính' });
  }
  function sevCls(s) { return s === 'HIGH' ? 'sev-high' : s === 'WARN' ? 'sev-warn' : 'sev-info'; }
  function stLabel(s) { return { NEW: 'Mới', ACK: 'Đã xem', COPIED: 'Đã copy', DISMISSED: 'Đã ẩn', RESOLVED: 'Đã đóng' }[s] || s; }

  function scheduleHoCheck() {
    if (!hoWaiting) return;
    if (hoWaitLeft <= 0) { stopHoWait(); renderHo(); return; }
    hoWaitLeft--;
    hoWaitTimer = setTimeout(function () {
      hoWaitTimer = null;
      load().then(function () { if (hoWaiting) scheduleHoCheck(); }, function () { if (hoWaiting) scheduleHoCheck(); });
    }, 4000);
  }
  function triggerHo(b) {
    if (hoWaiting) return;
    var curList = (data && data.handovers) || [];
    hoPrevTopId = curList.length ? curList[0].OutboxId : null;
    setBusy(b, true, 'Đang tạo…');
    api('POST', '/api/agent/handover/trigger', {}).then(function () {
      hoWaiting = true; hoWaitLeft = 12;
      toast('Đang tạo bản nháp mới (~15 giây)…');
      renderHo();
      scheduleHoCheck();
    }, function (e) { setBusy(b, false); fail(e); });
  }

  function renderHo() {
    clear(hoCard);
    var list = (data && data.handovers) || [];
    var topActs = h('div', { class: 'ho-topa' });
    if (create) {
      var tBtn = btn(hoWaiting ? 'Đang tạo…' : 'Tạo lại', function () { triggerHo(tBtn); }, 'sm', 'refresh');
      if (hoWaiting) { tBtn.disabled = true; tBtn.classList.add('busy'); }
      topActs.appendChild(tBtn);
    }
    var rfBtn = btn('', function () {
      setBusy(rfBtn, true, '…');
      load().then(function () { setBusy(rfBtn, false); }, function () { setBusy(rfBtn, false); });
    }, 'sm icononly', 'refresh');
    topActs.appendChild(rfBtn);
    hoCard.appendChild(h('div', { class: 'ho-top' }, [h('h4', { class: 'ho-h', text: 'Biên bản bàn giao ca' }), topActs]));
    if (!data || !data.installed) {
      hoCard.appendChild(h('div', { class: 'empty', text: 'Chưa cài hạ tầng SQL Agent (72_AgentMes.sql).' }));
      return;
    }
    if (!list.length) {
      hoCard.appendChild(h('div', { class: 'empty', text: 'Chưa có bản nháp (tự tạo 07:45 & 19:45).' }));
      return;
    }
    var cur = list.filter(function (x) { return x.OutboxId === curHoId; })[0] || list[0];
    curHoId = cur.OutboxId;
    if (list.length > 1) {
      var pick = h('select', { class: 'ho-sel', onchange: function () { curHoId = +pick.value; renderHo(); } }, list.map(function (x) {
        return h('option', { value: x.OutboxId, text: fmtDT(x.CreatedAt).slice(0, 16) + ' · ' + x.Title });
      }));
      pick.value = String(cur.OutboxId);
      hoCard.appendChild(pick);
    }
    var kakao = hoClean(cur.KakaoText || cur.BodyMd || '');
    var copyBtn = btn('Copy KakaoTalk', function () {
      copyTextSafe(kakao).then(function () {
        toast('Đã copy — dán thẳng vào KakaoTalk.');
        if (edit && cur.Status !== 'COPIED') {
          api('POST', '/api/agent/outbox/ack', { outboxId: cur.OutboxId, status: 'COPIED' }).then(function () { cur.Status = 'COPIED'; renderHo(); refreshAgentBadge(); }, function () { });
        }
      }, fail);
    }, 'primary', 'copy');
    var fbBtn = create ? btn('Sửa sai', function () { openFeedback(cur, false); }, 'sm', 'pencil') : null;
    hoCard.appendChild(h('div', { class: 'ho-ctl' }, [copyBtn, fbBtn]));
    hoCard.appendChild(h('div', { class: 'ho-meta' }, [
      h('span', { class: 'ho-st st-' + String(cur.Status || 'NEW').toLowerCase(), text: stLabel(cur.Status) }),
      h('span', { text: fmtDT(cur.CreatedAt).slice(0, 16) + (cur.AckBy ? ' · ' + cur.AckBy : '') })
    ]));
    hoCard.appendChild(h('pre', { class: 'ho-text', text: kakao }));
  }

  function makeFoldCard(key, cls, titleTxt, timeTxt, badgeTxt, bodyEl, actsEl) {
    var isOpen = !!openCards[key];
    var chev = h('span', { class: 'ho-chev', text: isOpen ? '▾' : '▸' });
    var det = h('div', { class: 'ho-idet', style: isOpen ? '' : 'display:none' }, [bodyEl, actsEl].filter(Boolean));
    var head = h('div', { class: 'ho-itop ho-iclick', onclick: function () {
      isOpen = !isOpen;
      if (isOpen) openCards[key] = true; else delete openCards[key];
      det.style.display = isOpen ? '' : 'none';
      chev.textContent = isOpen ? '▾' : '▸';
      card.classList.toggle('open', isOpen);
    } }, [
      chev,
      badgeTxt ? h('span', { class: 'ho-ibadge', text: badgeTxt }) : null,
      h('b', { class: 'ho-ititle', text: titleTxt }),
      h('small', { text: timeTxt })
    ]);
    var card = h('div', { class: 'ho-item ho-fold ' + cls + (isOpen ? ' open' : '') }, [head, det]);
    return card;
  }

  function renderSide() {
    clear(noteListBox); clear(alertCard); clear(taskCard);
    var notes = (data && data.notes) || [], alerts = (data && data.alerts) || [], tasks = (data && data.tasks) || [];

    if (notes.length) {
      notes.forEach(function (n) {
        var pl = {};
        try { pl = JSON.parse(n.PayloadJson || '{}'); } catch (e) { }
        var txt = String(pl.note || '').trim();
        var pri = String(pl.priority || 'NORMAL').toUpperCase() === 'HIGH';
        var mc = pl.machineCode ? (pl.machineCode + ' · ') : '';
        var brief = mc + (txt.length > 56 ? txt.slice(0, 56) + '…' : txt);
        var detBody = h('div', null, [
          h('div', { class: 'ho-ibody', text: txt }),
          h('div', { class: 'ho-nmeta', text: (n.ActorName || '') + ' · ' + fmtDT(n.CreatedAt).slice(0, 16) + ' · ' + (n.Status || '') })
        ]);
        noteListBox.appendChild(makeFoldCard('n:' + n.EventId, pri ? 'sev-high' : 'sev-info', brief, fmtDT(n.CreatedAt).slice(11, 16), pri ? 'Ưu tiên' : '', detBody, null));
      });
    } else if (!create) {
      noteListBox.appendChild(h('div', { class: 'empty', text: 'Chưa có ghi chú ca nào trong 3 ngày qua.' }));
    }

    alertCard.appendChild(h('h4', { class: 'ho-h', text: 'Cảnh báo (' + alerts.length + ')' }));
    if (!alerts.length) {
      alertCard.appendChild(h('div', { class: 'empty', text: 'Không có cảnh báo đang mở.' }));
    } else {
      alerts.forEach(function (a) {
        var acts = h('div', { class: 'ho-iact' });
        if (edit && a.Status === 'NEW') {
          var ackBtn = btn('Đã xem', function () {
            setRowBtnsDisabled(acts, true);
            setBusy(ackBtn, true, 'Đang lưu…');
            api('POST', '/api/agent/outbox/ack', { outboxId: a.OutboxId, status: 'ACK' }).then(function () {
              a.Status = 'ACK';
              drawTabs(); renderSide(); refreshAgentBadge();
              toast('Đã đánh dấu đã xem.');
              load();
            }, function (e) { setBusy(ackBtn, false); setRowBtnsDisabled(acts, false); fail(e); });
          }, 'sm', 'check');
          acts.appendChild(ackBtn);
        }
        if (edit) {
          acts.appendChild(btn('Đã xử lý', function () { openResolveAlert(a); }, 'primary sm', 'shield-check'));
          acts.appendChild(btn('Sửa sai', function () { openFeedback(a, true); }, 'sm', 'pencil'));
        }
        alertCard.appendChild(makeFoldCard(
          'a:' + a.OutboxId, sevCls(a.Severity), hoTitle(a.MachineCode, a.Title),
          fmtDT(a.CreatedAt).slice(0, 16), a.Status === 'NEW' ? 'Mới' : '',
          h('div', { class: 'ho-ibody', text: hoClean(a.BodyMd) }), acts));
      });
    }

    taskCard.appendChild(h('h4', { class: 'ho-h', text: 'Task theo dõi (' + tasks.length + ')' }));
    if (!tasks.length) {
      taskCard.appendChild(h('div', { class: 'empty', text: 'Không có Task tồn đọng.' }));
    } else {
      tasks.forEach(function (t) {
        var tActs = edit ? h('div', { class: 'ho-iact' }, [
          btn('Đóng task', function () { openCloseTask(t); }, 'sm', 'x')
        ]) : null;
        taskCard.appendChild(makeFoldCard(
          't:' + t.OutboxId, sevCls(t.Severity), hoTitle(t.MachineCode, t.Title),
          fmtDT(t.UpdatedAt || t.CreatedAt).slice(0, 16), '',
          h('div', { class: 'ho-ibody', text: hoClean(t.BodyMd) }), tActs));
      });
    }
  }

  function renderLogs() {
    clear(logPanel);
    if (!logData) {
      logPanel.appendChild(h('div', { class: 'card' }, [h('div', { class: 'empty', text: 'Đang tải thống kê & nhật ký Agent…' })]));
      return;
    }
    var rt = logData.runtime || {}, td = rt.today || {}, lg = logData.log || {};
    var sumRows = logData.eventSummary || [], evMap = {};
    sumRows.forEach(function (x) { evMap[x.Status] = x.Cnt || 0; });
    var pendCnt = evMap.PENDING || 0, errCnt = evMap.ERROR || 0, doneCnt = evMap.DONE || 0;
    var bud = rt.dailyBudget || 0, tot = td.totalTokens || 0, pct = bud > 0 ? Math.round(tot * 1000 / bud) / 10 : 0;
    var tokCls = bud > 0 ? (pct >= 100 ? 'bad' : pct >= 80 ? 'warn' : 'good') : '';

    var cards = h('div', { class: 'commcards' });
    cards.appendChild(commStat('Worker Agent', rt.workerRunning ? 'Đang chạy' : 'Đang dừng', rt.workerRunning ? 'good' : 'bad', (rt.provider || '') + ' · ' + (rt.modelLive || '')));
    cards.appendChild(commStat('Token hôm nay', num(tot, 0) + (bud > 0 ? ' / ' + num(bud, 0) + ' (' + pct + '%)' : ' (không giới hạn)'), tokCls, 'In ' + num(td.inputTokens || 0, 0) + ' · Out ' + num(td.outputTokens || 0, 0) + ' · ' + (td.calls || 0) + ' lượt'));
    cards.appendChild(commStat('Hàng đợi sự kiện', pendCnt + ' chờ · ' + errCnt + ' lỗi', errCnt > 0 ? 'bad' : pendCnt > 0 ? 'warn' : 'good', 'Đã xong: ' + doneCnt));
    cards.appendChild(commStat('Dreaming gần nhất', rt.lastDreamingAt ? fmtDT(rt.lastDreamingAt).slice(0, 16) : 'Chưa có', rt.lastDreamingAt ? 'good' : 'warn', rt.modelDreaming || ''));
    logPanel.appendChild(cards);

    // 1. Bảng tiêu thụ token theo ngày
    var uCard = h('div', { class: 'card ag-card' });
    uCard.appendChild(h('h4', { class: 'ho-h', text: 'Tiêu thụ token theo ngày' }));
    var uWrap = h('div', { class: 'ag-tbl' });
    var uRows = logData.usage || [];
    if (!uRows.length) uWrap.appendChild(h('div', { class: 'empty', text: 'Chưa có dữ liệu tiêu thụ token.' }));
    else uWrap.appendChild(grid(uRows, [
      { key: 'date', label: 'Ngày', fmt: function (v) { return v ? v.slice(8, 10) + '/' + v.slice(5, 7) + '/' + v.slice(0, 4) : ''; } },
      { key: 'calls', label: 'Lượt gọi', num: true, fmt: function (v) { return num(v || 0, 0); } },
      { key: 'inputTokens', label: 'Input', num: true, fmt: function (v) { return num(v || 0, 0); } },
      { key: 'outputTokens', label: 'Output', num: true, fmt: function (v) { return num(v || 0, 0); } },
      { key: 'totalTokens', label: 'Tổng token', num: true, fmt: function (v) { return num(v || 0, 0); } },
      { key: 'budget', label: 'Trần ngày', num: true, fmt: function (v) { return v > 0 ? num(v, 0) : '∞'; } },
      { key: 'pct', label: 'Mức dùng', num: true, fmt: function (v, r) {
        if (!r.budget) return '—';
        var cl = v >= 100 ? 'bad' : v >= 80 ? 'warn' : 'good';
        return h('span', { class: 'ag-pct ' + cl, text: num(v, 1) + '%' });
      } }
    ]));
    uCard.appendChild(uWrap);
    logPanel.appendChild(uCard);

    // 2. Nhật ký Worker / Dreaming
    var lCard = h('div', { class: 'card ag-card' });
    var lBar = h('div', { class: 'ag-bar' });
    var kindSel = h('select', { onchange: function () { logState.kind = kindSel.value; logState.date = ''; loadLogs(); } }, [
      h('option', { value: 'worker', text: 'Worker (24/7)', selected: logState.kind === 'worker' }),
      h('option', { value: 'dreaming', text: 'Dreaming (02:30)', selected: logState.kind === 'dreaming' })
    ]);
    var dates = lg.availableDates || [];
    var dateSel = h('select', { onchange: function () { logState.date = dateSel.value; loadLogs(); } },
      dates.length ? dates.map(function (d) {
        var lbl = d.slice(6, 8) + '/' + d.slice(4, 6) + '/' + d.slice(0, 4);
        return h('option', { value: d, text: lbl, selected: d === lg.date });
      }) : [h('option', { value: '', text: '(Chưa có log)' })]);
    var lvlSel = h('select', { onchange: function () { logState.level = lvlSel.value; loadLogs(); } }, [
      h('option', { value: 'ALL', text: 'Tất cả mức', selected: logState.level === 'ALL' }),
      h('option', { value: 'WARN', text: 'Cảnh báo & Lỗi', selected: logState.level === 'WARN' }),
      h('option', { value: 'ERROR', text: 'Chỉ Lỗi', selected: logState.level === 'ERROR' })
    ]);
    lBar.appendChild(h('h4', { class: 'ho-h', style: 'margin:0;margin-right:auto', text: 'Nhật ký Agent' }));
    lBar.appendChild(kindSel); lBar.appendChild(dateSel); lBar.appendChild(lvlSel);
    var lgRfBtn = btn('', function () {
      setBusy(lgRfBtn, true, '…');
      loadLogs().then(function () { setBusy(lgRfBtn, false); }, function () { setBusy(lgRfBtn, false); });
    }, 'sm icononly', 'refresh');
    lBar.appendChild(lgRfBtn);
    lCard.appendChild(lBar);

    var lMeta = h('div', { class: 'ag-lmeta' }, [
      h('span', { text: lg.fileName || '' }),
      h('span', { class: 'ag-pill err', text: 'Lỗi: ' + (lg.errorCount || 0) }),
      h('span', { class: 'ag-pill warn', text: 'Cảnh báo: ' + (lg.warnCount || 0) }),
      h('span', { class: 'ag-pill info', text: 'Tổng dòng: ' + (lg.totalLines || 0) }),
      lg.lastWrite ? h('span', { text: 'Ghi cuối: ' + fmtDT(lg.lastWrite).slice(0, 16) }) : null
    ]);
    lCard.appendChild(lMeta);

    var lines = lg.lines || [];
    if (!lines.length) {
      lCard.appendChild(h('div', { class: 'empty', text: logData.logDirOk ? 'Không có dòng nhật ký phù hợp bộ lọc.' : 'Không tìm thấy thư mục log Agent trên server.' }));
    } else {
      var pre = h('div', { class: 'ag-logpre' });
      lines.forEach(function (ln) {
        var cls = 'ag-ln';
        if (/\[ERROR\]|Traceback|Error:/i.test(ln)) cls += ' ag-lerr';
        else if (/\[WARNING\]/i.test(ln)) cls += ' ag-lwarn';
        pre.appendChild(h('div', { class: cls, text: ln }));
      });
      lCard.appendChild(pre);
      setTimeout(function () { pre.scrollTop = pre.scrollHeight; }, 0);
    }
    logPanel.appendChild(lCard);

    // 3. Hàng đợi sự kiện gần đây
    var eCard = h('div', { class: 'card ag-card' });
    eCard.appendChild(h('h4', { class: 'ho-h', text: 'Hàng đợi sự kiện gần đây (30 dòng)' }));
    var eWrap = h('div', { class: 'ag-tbl' });
    var eRows = logData.recentEvents || [];
    if (!eRows.length) eWrap.appendChild(h('div', { class: 'empty', text: 'Chưa có sự kiện nào.' }));
    else eWrap.appendChild(grid(eRows, [
      { key: 'EventId', label: 'ID', num: true },
      { key: 'CreatedAt', label: 'Tạo lúc', fmt: function (v) { return fmtDT(v).slice(0, 16); } },
      { key: 'EventType', label: 'Loại sự kiện' },
      { key: 'MachineCode', label: 'Máy', fmt: function (v) { return v || '—'; } },
      { key: 'Status', label: 'Trạng thái', fmt: function (v) {
        var cl = v === 'ERROR' ? 'bad' : v === 'PENDING' || v === 'PROCESSING' ? 'warn' : 'good';
        return h('span', { class: 'ag-pct ' + cl, text: v });
      } },
      { key: 'RetryCount', label: 'Thử lại', num: true },
      { key: 'ErrorText', label: 'Ghi chú / Lỗi', fmt: function (v) { return v || ''; } }
    ]));
    eCard.appendChild(eWrap);
    logPanel.appendChild(eCard);
  }

  function loadLogs() {
    var qs = '?days=14&log=' + encodeURIComponent(logState.kind) + '&level=' + encodeURIComponent(logState.level) + (logState.date ? '&date=' + encodeURIComponent(logState.date) : '');
    return ctx.api('GET', '/api/agent/logs' + qs, undefined, 'aglog').then(function (d) {
      logData = d;
      if (d && d.log && d.log.date) logState.date = d.log.date;
      renderLogs();
    }, fail);
  }

  function load() {
    return ctx.api('GET', '/api/agent/dashboard', undefined, 'ho').then(function (d) {
      data = d;
      if (hoWaiting) {
        var topHo = d && d.handovers && d.handovers[0];
        if (topHo && topHo.OutboxId !== hoPrevTopId) {
          stopHoWait();
          curHoId = topHo.OutboxId;
          refreshAgentBadge();
          toast('Đã có bản nháp bàn giao ca mới.');
        }
      }
      var hl = d && d.health, ut = d && d.usageToday;
      var tokTxt = ut ? (' · Token hôm nay: ' + num(ut.totalTokens || 0, 0) + (ut.budget > 0 ? '/' + num(ut.budget, 0) + ' (' + num(ut.pct || 0, 1) + '%)' : '')) : '';
      var wkTxt = hl ? (hl.workerRunning ? 'Worker: Đang chạy' : 'Worker: ĐANG DỪNG') : '';
      statusTxt.textContent = d && d.installed
        ? (wkTxt + tokTxt + ' · Hàng đợi: ' + (hl.pending || 0) + ' chờ' + (hl.errors24h ? ' · ' + hl.errors24h + ' lỗi' : '') + (hl.lastProcessed ? ' · cập nhật ' + fmtDT(hl.lastProcessed).slice(11, 16) : ''))
        : '';
      drawTabs(); renderHo(); renderSide();
      if (vTab === 'logs') loadLogs();
    }, fail);
  }
  if (vTab === 'logs') { layout.style.display = 'none'; logPanel.style.display = ''; }
  ctx.poll(load, 60000, true);
  return function () { stopHoWait(); if (stopVoice) stopVoice(); };
}
/** Số lần dừng chưa có lý do (24 giờ qua) cạnh mục "Lý do dừng" trên menu và thanh dưới điện thoại; tự cập nhật 2 phút/lần. */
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

// ============================================================ Shot khuôn: số đếm bộ đếm khuôn + ảnh (18/11/2026)
/** Lý do lệch số đếm: Danh mục → Lý do lệch số đếm (SQL 36); chưa cài thì dùng danh sách mặc định dưới. */
function shotReasons() { var l = state.lookups && state.lookups.shotReasons; return l && l.length ? l.map(function (x) { return x.name; }) : SHOT_REASONS; }
var SHOT_REASONS = ['Giai đoạn đầu MP – tháo bộ đếm', 'Bộ đếm hỏng / kẹt', 'Lần đọc trước ghi nhầm', 'Máy chưa kết nối / mất dữ liệu shot', 'Khác'];
function cnum(s) { return Number(String(s).replace(/[^\d]/g, '')); }

// ============================================================ Camera có khung ngắm + quét QR (18/11/2026)
// Trang mở bằng HTTPS (https://<server>:8443, app đã cài) → camera trực tiếp trong trang, có khung vuông (QR) / chữ nhật (bộ đếm),
// tự nhận QR, bật đèn flash nếu máy hỗ trợ. Mở bằng HTTP → trình duyệt không cho dùng camera trực tiếp: dùng app camera của điện thoại
// (không có khung), QR đọc từ ảnh vừa chụp. Giải mã QR: BarcodeDetector có sẵn (Chrome Android), không có thì jsQR.js (iPhone, máy khác).
var _jsqr = null, _bdet;
function loadJsQR() {
  if (window.jsQR) return Promise.resolve(window.jsQR);
  if (!_jsqr) _jsqr = new Promise(function (ok, no) {
    var s = h('script', { src: 'jsQR.js' });
    s.onload = function () { window.jsQR ? ok(window.jsQR) : no(new Error('Không tải được bộ đọc QR.')); };
    s.onerror = function () { _jsqr = null; no(new Error('Không tải được bộ đọc QR (jsQR.js).')); };
    document.head.appendChild(s);
  });
  return _jsqr;
}
function qrDetector() {
  if (_bdet === undefined) { _bdet = null; try { if ('BarcodeDetector' in window) _bdet = new window.BarcodeDetector({ formats: ['qr_code'] }); } catch (e) { _bdet = null; } }
  return _bdet;
}
/** Đọc QR trong canvas → Promise<chuỗi | null>. thorough = thử cả QR đảo màu (ảnh tĩnh). */
function decodeQR(cv, thorough) {
  var d = qrDetector();
  var first = d ? d.detect(cv).then(function (r) { return r && r.length ? r[0].rawValue : null; }, function () { _bdet = null; return undefined; }) : Promise.resolve(undefined);
  return first.then(function (v) {
    if (v) return v;
    if (v === null && !thorough) return null;                      // BarcodeDetector chạy được, chưa thấy QR: khung sau thử tiếp
    return loadJsQR().then(function (jsQR) {
      var x = cv.getContext('2d').getImageData(0, 0, cv.width, cv.height);
      var r = jsQR(x.data, cv.width, cv.height, { inversionAttempts: thorough ? 'attemptBoth' : 'dontInvert' });
      return r && r.data ? r.data : null;
    });
  });
}
/** Ảnh (File) → canvas đã thu nhỏ cạnh dài maxSide. Đọc bằng FileReader (data:) – CSP chỉ cho ảnh 'self' và data:, không cho blob:. */
function fileToCanvas(f, maxSide) {
  return new Promise(function (ok, no) {
    var im = new Image(), fr = new FileReader();
    function bad() { no(new Error('Không đọc được ảnh.')); }
    im.onload = function () {
      var k = Math.min(1, maxSide / Math.max(im.naturalWidth, im.naturalHeight)), c = document.createElement('canvas');
      c.width = Math.round(im.naturalWidth * k); c.height = Math.round(im.naturalHeight * k);
      c.getContext('2d').drawImage(im, 0, 0, c.width, c.height);
      ok(c);
    };
    im.onerror = bad; fr.onerror = bad;
    fr.onload = function () { im.src = fr.result; };
    fr.readAsDataURL(f);
  });
}
function liveCameraOk() { return !!(window.isSecureContext && navigator.mediaDevices && navigator.mediaDevices.getUserMedia); }

/**
 * Mở camera. opts.mode: 'qr' (trả Promise<chuỗi QR>) | 'photo' (trả Promise<data URL JPEG cạnh dài 1600 px, 0.85>). opts.title: dòng hướng dẫn.
 * Hủy → reject(null). Gọi ngay trong sự kiện bấm nút (để mở được app camera khi trang chạy HTTP).
 */
function camera(opts) {
  if (liveCameraOk()) return cameraLive(opts);
  // HTTP: trình duyệt (nhất là iPhone/Safari) không cho camera trực tiếp → mở app camera, KHÔNG có khung quét. Nhắc mở bằng HTTPS (1 lần / phiên).
  var seen = null; try { seen = sessionStorage.getItem('mes.camHint'); } catch (e) { }
  if (!seen) {
    try { sessionStorage.setItem('mes.camHint', '1'); } catch (e) { }
    toast('Đang mở bằng HTTP nên dùng app camera (không có khung quét): đưa tem vào giữa ảnh rồi chụp. Muốn có khung quét tự nhận: mở https://' +
      (location.hostname === 'localhost' ? sysv('serverIp') : location.hostname) + ':8443 (Menu → Cài app lên điện thoại).', true);
  }
  return cameraFile(opts, false);
}
/** Không có camera trực tiếp: app camera của điện thoại (input file). needTap = phải bấm thêm 1 nút (khi không còn trong sự kiện bấm của người dùng). */
function cameraFile(opts, needTap) {
  var qr = opts.mode === 'qr';
  return new Promise(function (ok, no) {
    var file = h('input', { type: 'file', accept: 'image/*', capture: 'environment', style: 'display:none' }), ov = null;
    document.body.appendChild(file);
    function done() { file.remove(); if (ov) ov.remove(); }
    file.addEventListener('change', function () {
      var f = file.files && file.files[0]; done();
      if (!f) { no(null); return; }
      fileToCanvas(f, qr ? 1400 : 1600).then(function (c) {
        if (!qr) { ok(c.toDataURL('image/jpeg', 0.85)); return; }
        return decodeQR(c, true).then(function (t) {
          if (t) return t;
          // thử lại phần giữa ảnh, phóng to (tem QR nhỏ trong ảnh)
          var z = document.createElement('canvas'), w = Math.round(c.width * 0.6), hh = Math.round(c.height * 0.6);
          z.width = w; z.height = hh; z.getContext('2d').drawImage(c, (c.width - w) / 2, (c.height - hh) / 2, w, hh, 0, 0, w, hh);
          return decodeQR(z, true);
        }).then(function (t) {
          if (t) ok(t); else { toast('Không thấy mã QR trong ảnh – chụp gần hơn, tem nằm giữa ảnh, đủ sáng.', true); no(null); }
        });
      }).catch(function (e) { toast(e.message, true); no(null); });
    });
    if (!needTap) { file.click(); return; }
    ov = h('div', { class: 'overlay' }, h('div', { class: 'dialog' }, [h('h3', { text: qr ? 'Quét mã QR' : 'Chụp ảnh' }),
      h('div', { class: 'body' }, h('div', { class: 'note', text: 'Không mở được camera trong trang – dùng camera của điện thoại.' })),
      h('div', { class: 'foot' }, [btn('Hủy', function () { done(); no(null); }), btn('📷 Mở camera', function () { file.click(); }, 'primary')])]));
    document.body.appendChild(ov);
  });
}
function cameraLive(opts) {
  var qr = opts.mode === 'qr';
  return new Promise(function (ok, no) {
    var stream = null, track = null, closed = false, timer = null, torch = false;
    var video = h('video', { autoplay: '', playsinline: '', 'webkit-playsinline': '' }); video.muted = true; video.setAttribute('muted', ''); video.playsInline = true;
    // opts.noGuide: ảnh thường (check sheet…) không vẽ khung ngắm (26/11/2026)
    var guide = h('div', { class: 'camguide ' + (qr ? 'sq' : 'rect') }, h('i'));
    if (opts.noGuide && !qr) guide.style.display = 'none';
    var msg = h('div', { class: 'cammsg', text: (opts.title ? opts.title + (qr ? '' : ' – chạm màn hình để chụp') : '') ||
      (qr ? 'Đưa tem QR vào giữa khung vuông – tự nhận, không cần bấm' : 'Đưa dãy số bộ đếm vào trong khung, giữ yên rồi chạm màn hình để chụp') });
    var torchBtn = btn('💡 Đèn', function () {
      torch = !torch;
      track.applyConstraints({ advanced: [{ torch: torch }] }).then(function () { torchBtn.classList.toggle('primary', torch); }, function () { torch = false; });
    });
    torchBtn.style.display = 'none';
    var shotBtn = qr ? null : btn('📷 Chụp', capture, 'primary camshot');
    var fileBtn = btn(qr ? 'Chụp bằng app camera' : 'App camera', function () { stop(); cameraFile(opts, false).then(ok, no); });
    var view = h('div', { class: 'camview' }, [video, guide]);
    var ov = h('div', { class: 'camera' }, [view, msg,
      h('div', { class: 'cambar' }, [btn('Hủy', cancel), torchBtn, fileBtn, shotBtn])]);
    // Chạm vào khung hình là chụp luôn (nút Chụp ở dưới xa tay) – 26/11/2026
    if (!qr) { view.style.cursor = 'pointer'; view.addEventListener('click', capture); }
    document.body.appendChild(ov); ov.__cancel = function () { cancel(); };   // stopPage đóng camera + dừng track khi đổi trang
    function onKey(e) { if (e.key === 'Escape') cancel(); }
    document.addEventListener('keydown', onKey);
    function stop() {
      closed = true; clearTimeout(timer); document.removeEventListener('keydown', onKey);
      if (stream) stream.getTracks().forEach(function (t) { t.stop(); });
      ov.remove();
    }
    function cancel() { stop(); no(null); }
    /** Vùng khung ngắm tính theo điểm ảnh của video (video hiển thị kiểu object-fit: cover). */
    function guideRect(margin) {
      var vw = video.videoWidth, vh = video.videoHeight, r = video.getBoundingClientRect(), g = guide.getBoundingClientRect();
      var s = Math.max(r.width / vw, r.height / vh), ox = (r.width - vw * s) / 2, oy = (r.height - vh * s) / 2;
      var x = (g.left - r.left - ox) / s, y = (g.top - r.top - oy) / s, w = g.width / s, hh = g.height / s, m = margin || 0;
      x -= w * m; y -= hh * m; w *= 1 + 2 * m; hh *= 1 + 2 * m;
      x = Math.max(0, x); y = Math.max(0, y); w = Math.min(vw - x, w); hh = Math.min(vh - y, hh);
      return { x: x, y: y, w: w, h: hh };
    }
    function scan() {
      if (closed) return;
      if (!video.videoWidth) { timer = setTimeout(scan, 200); return; }
      var g = guideRect(0.15), k = Math.min(1, 640 / Math.max(g.w, g.h)), c = document.createElement('canvas');
      c.width = Math.max(1, Math.round(g.w * k)); c.height = Math.max(1, Math.round(g.h * k));
      c.getContext('2d').drawImage(video, g.x, g.y, g.w, g.h, 0, 0, c.width, c.height);
      decodeQR(c, false).then(function (t) {
        if (closed) return;
        if (t) { if (navigator.vibrate) try { navigator.vibrate(80); } catch (e) { } stop(); ok(t); }
        else timer = setTimeout(scan, 150);
      }, function (e) { if (!closed) { msg.textContent = e.message; timer = setTimeout(scan, 1000); } });
    }
    function capture() {
      if (closed || !video.videoWidth) return;
      var vw = video.videoWidth, vh = video.videoHeight, k = Math.min(1, 1600 / Math.max(vw, vh)), c = document.createElement('canvas');
      c.width = Math.round(vw * k); c.height = Math.round(vh * k);
      c.getContext('2d').drawImage(video, 0, 0, c.width, c.height);
      var data = c.toDataURL('image/jpeg', 0.85);
      stop(); ok(data);
    }
    navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: 'environment' }, width: { ideal: 1920 }, height: { ideal: 1080 } } }).then(function (s) {
      if (closed) { s.getTracks().forEach(function (t) { t.stop(); }); return; }
      stream = s; track = s.getVideoTracks()[0];
      video.srcObject = s;
      var p = video.play(); if (p && p.catch) p.catch(function () { });
      try { var caps = track.getCapabilities ? track.getCapabilities() : {}; if (caps.torch) torchBtn.style.display = ''; } catch (e) { }
      if (qr) scan();
    }, function (e) {
      if (closed) return;
      stop();
      toast('Không mở được camera trong trang' + (e && e.name === 'NotAllowedError' ? ' (chưa cho phép dùng camera)' : '') + ' – dùng camera của điện thoại.', true);
      cameraFile(opts, true).then(ok, no);
    });
  });
}

/** Quét QR rồi tra trên server. want: 'mold' | 'machine'. Trả Promise<{kind, id, name, code, active, mounted, text}>; hủy → reject(null). */
function scanQr(want, title) {
  return camera({ mode: 'qr', title: title }).then(function (text) {
    return api('GET', '/api/qr/resolve?' + qs({ text: text, want: want }));
  });
}
/** Nút quét tem QR trên máy đúc → chọn máy đó trong ô chọn máy selEl (phát sự kiện change). */
function machineQrBtn(selEl) {
  var b = qrIcon('QR máy', function () {
    scanQr('machine', 'Quét tem QR trên máy đúc').then(function (r) {
      if (r.kind !== 'machine') { toast(r.kind === 'mold' ? 'Đây là QR khuôn ' + r.name + ' – quét tem QR trên máy đúc.' : 'QR "' + r.text + '" không khớp mã máy nào (Danh mục → Máy).', true); return; }
      selEl.value = String(r.id);
      if (selEl.value !== String(r.id)) { toast('Máy ' + r.name + ' không có trong danh sách.', true); return; }
      selEl.dispatchEvent(new Event('change')); toast('Đã chọn máy ' + r.name + '.');
      b.dispatchEvent(new CustomEvent('qrpick', { bubbles: true }));     // trang danh sách (listPage) tự tải lại
    }).catch(function (e) { if (e) fail(e); });
  });
  return b;
}
/** Ô "Máy" + nút quét QR máy ngay bên cạnh (19/11/2026). */
function mfield(selEl, label) { return field(label || 'Máy', selEl).concat([machineQrBtn(selEl)]); }
/** Nút quét QR cho ô tìm kiếm khuôn / máy: quét → điền mã (mã tài sản / mã máy) vào ô và lọc ngay, rồi after(r). */
function qrFindBtn(input, want, after) {
  var b = qrIcon(want === 'machine' ? 'QR máy' : 'QR khuôn', function () {
    scanQr(want, want === 'machine' ? 'Quét tem QR trên máy đúc' : 'Quét tem QR trên khuôn').then(function (r) {
      if (r.kind !== want) {
        toast(r.kind ? 'Đây là QR ' + (r.kind === 'mold' ? 'khuôn ' : 'máy ') + r.name + ' – quét tem trên ' + (want === 'mold' ? 'khuôn.' : 'máy.') :
          'QR "' + r.text + '" chưa gán cho ' + (want === 'mold' ? 'khuôn' : 'máy') + ' nào.', true);
        return;
      }
      input.value = want === 'mold' ? (r.code || r.name) : r.name;
      input.dispatchEvent(new Event('input', { bubbles: true }));
      if (after) after(r);
    }).catch(function (e) { if (e) fail(e); });
  });
  return b;
}
/** Quét nhanh (thanh dưới điện thoại, 19/11/2026): QR khuôn → lịch sử lắp / tháo + shot khuôn (nhập shot luôn); QR máy → hoạt động máy. */
function quickScan() {
  scanQr('mold', 'Quét tem QR trên khuôn hoặc máy').then(function (r) {
    var t = '&_=' + Date.now();
    if (r.kind === 'mold') location.hash = '#moldshot?mold=' + r.id + t;
    else if (r.kind === 'machine') location.hash = '#machine?id=' + r.id + t;
    else toast('QR "' + r.text + '" không khớp khuôn / máy nào (Danh mục → Khuôn: mã tài sản; Danh mục → Máy: mã máy).', true);
  }).catch(function (e) { if (e) fail(e); });
}
/** Nút QR: biểu tượng Tabler "qrcode" (CSS .qri) + chữ (bỏ ký tự ▦ cũ ở đầu) – 26/11/2026. */
function qrIcon(text, onclick, cls) {
  var b = btn((text || 'QR').replace(/^▦\s*/, ''), onclick, 'qr ' + (cls || ''), 'qrcode');
  b.title = 'Quét mã QR bằng camera'; return b;
}

/** Hỏi gán mã QR vừa quét (chưa gán cho khuôn nào) cho khuôn moldId. Chỉ người có quyền sửa Danh mục mới được gán (30/11/2026). */
function assignQr(r, moldId, moldName, oldAsset) {
  if (!canEdit('catalog')) {
    toast('Mã QR ' + (r.code || r.text) + ' chưa khớp khuôn nào – tài khoản của bạn không có quyền sửa Danh mục để gán mã tài sản khuôn.', true);
    return Promise.resolve(false);
  }
  if (!r.code) { toast('QR "' + r.text + '" không phải mã tài sản hợp lệ.', true); return Promise.resolve(false); }
  var replace = !!oldAsset && oldAsset !== r.code;
  if (!confirmBox('Mã QR ' + r.code + ' chưa gán cho khuôn nào.\n' + (replace ? 'Khuôn ' + moldName + ' đang có mã ' + oldAsset + ' – THAY bằng ' + r.code + '?' : 'Gán mã này cho khuôn ' + moldName + '?'))) return Promise.resolve(false);
  return api('POST', '/api/qr/assign', { moldId: moldId, code: r.code, replace: replace }).then(function () { toast('Đã gán mã ' + r.code + ' cho ' + moldName + '.'); return true; });
}

// ============================================================ Dữ liệu huấn luyện đọc số bộ đếm (19/11/2026)
// Bộ đếm ShotLine "Mold Sensor": màn số LCD + tem QR (số serial) ngay bên phải. Sau khi chụp: tìm tem QR bộ đếm trong ảnh →
// tính vùng màn số theo vị trí / kích thước / độ nghiêng của tem → cắt + nắn thẳng → đo lóa, độ nét. Ảnh cắt + số người nhập
// = 1 mẫu huấn luyện (server lưu đuôi _so.jpg, giữ mãi). Không tìm được thì vẫn ghi bình thường, chỉ nhắc chụp lại.
// Vùng màn số tính theo đơn vị cạnh tem QR, đo trên ảnh thật 18–19/11, bao cả 2 loại có tem QR: ShotLine "Mold Sensor" (màn số ngang tem)
// và Samsung "Digital Shot Counter" (màn số cao hơn tem): ngang từ -3.2 đến -0.1, dọc từ -0.8 đến 1.1.
// Bộ đếm cơ (PRACTICABLE, PROGRESSIVE…) không có tem QR → người chụp bấm "Khoanh vùng số", chạm 2 góc dãy số.
var LCD_A = [-3.2, -0.1], LCD_B = [-0.8, 1.1], LCD_W = 384, GLARE_WARN = 0.02;
/** Đọc data URL → canvas. */
function dataToCanvas(d) {
  return new Promise(function (ok, no) {
    var im = new Image();
    im.onload = function () { var c = document.createElement('canvas'); c.width = im.naturalWidth; c.height = im.naturalHeight; c.getContext('2d').drawImage(im, 0, 0); ok(c); };
    im.onerror = function () { no(new Error('Không đọc được ảnh.')); };
    im.src = d;
  });
}
/** Mọi tem QR trong ảnh → Promise<[{text, pts: [tl, tr, br, bl]}]> (tọa độ ảnh gốc). Che tem đã thấy rồi tìm tiếp; tem nhỏ: phóng ×2 từng phần ảnh. */
function findQRs(cv) {
  var out = [], det = qrDetector();
  var first = det ? det.detect(cv).then(function (r) {
    (r || []).forEach(function (x) { if (x.rawValue && x.cornerPoints && x.cornerPoints.length === 4) out.push({ text: x.rawValue, pts: x.cornerPoints.map(function (p) { return { x: p.x, y: p.y }; }) }); });
  }, function () { }) : Promise.resolve();
  return first.then(function () { return loadJsQR(); }).then(function (jsQR) {
    function same(a, b) { return a.text === b.text && Math.abs(a.pts[0].x - b.pts[0].x) < 20 && Math.abs(a.pts[0].y - b.pts[0].y) < 20; }
    function region(sx, sy, sw, sh, k) {
      var c = document.createElement('canvas'); c.width = Math.round(sw * k); c.height = Math.round(sh * k);
      var g = c.getContext('2d'); g.drawImage(cv, sx, sy, sw, sh, 0, 0, c.width, c.height);
      function mask(pts) {
        var xs = pts.map(function (p) { return (p.x - sx) * k; }), ys = pts.map(function (p) { return (p.y - sy) * k; });
        var x0 = Math.min.apply(null, xs), x1 = Math.max.apply(null, xs), y0 = Math.min.apply(null, ys), y1 = Math.max.apply(null, ys), m = (x1 - x0) * 0.2;
        g.fillStyle = '#808080'; g.fillRect(x0 - m, y0 - m, x1 - x0 + 2 * m, y1 - y0 + 2 * m);
      }
      out.forEach(function (q) { mask(q.pts); });
      for (var n = 0; n < 4; n++) {
        var r = jsQR(g.getImageData(0, 0, c.width, c.height).data, c.width, c.height, { inversionAttempts: 'dontInvert' });
        if (!r || !r.data) break;
        var L = r.location, q = { text: r.data, pts: [L.topLeftCorner, L.topRightCorner, L.bottomRightCorner, L.bottomLeftCorner].map(function (p) { return { x: sx + p.x / k, y: sy + p.y / k }; }) };
        if (!out.some(function (o) { return same(o, q); })) out.push(q);
        mask(q.pts);
      }
    }
    if (!out.length) region(0, 0, cv.width, cv.height, 1);
    return out;
  }).then(function () {
    if (out.some(function (q) { return /^CSC/i.test(q.text); }) || out.length >= 2) return out;
    // tem bộ đếm nhỏ (~5 % chiều rộng ảnh): phóng ×2 từng phần (3×2 ô chồng nhau) rồi tìm lại
    return loadJsQR().then(function (jsQR) {
      var W = cv.width, H = cv.height, tw = W * 0.45, th = H * 0.6;
      [[0, 0], [0.275, 0], [0.55, 0], [0, 0.4], [0.275, 0.4], [0.55, 0.4]].forEach(function (t) {
        if (out.some(function (q) { return /^CSC/i.test(q.text); })) return;
        var sx = W * t[0], sy = H * t[1], c = document.createElement('canvas'); c.width = Math.round(tw * 2); c.height = Math.round(th * 2);
        var g = c.getContext('2d'); g.drawImage(cv, sx, sy, tw, th, 0, 0, c.width, c.height);
        out.forEach(function (q) {
          var xs = q.pts.map(function (p) { return (p.x - sx) * 2; }), ys = q.pts.map(function (p) { return (p.y - sy) * 2; });
          var x0 = Math.min.apply(null, xs), x1 = Math.max.apply(null, xs), y0 = Math.min.apply(null, ys), y1 = Math.max.apply(null, ys), m = (x1 - x0) * 0.2;
          g.fillStyle = '#808080'; g.fillRect(x0 - m, y0 - m, x1 - x0 + 2 * m, y1 - y0 + 2 * m);
        });
        var r = jsQR(g.getImageData(0, 0, c.width, c.height).data, c.width, c.height, { inversionAttempts: 'dontInvert' });
        if (r && r.data) {
          var L = r.location, q = { text: r.data, pts: [L.topLeftCorner, L.topRightCorner, L.bottomRightCorner, L.bottomLeftCorner].map(function (p) { return { x: sx + p.x / 2, y: sy + p.y / 2 }; }) };
          if (!out.some(function (o) { return o.text === q.text; })) out.push(q);
        }
      });
      return out;
    });
  });
}
function isPlateQr(text, asset) {
  var t = String(text || '').trim().toUpperCase(), a = String(asset || '').trim().toUpperCase();
  return !!a && (t === a || t === a + '01');
}
/** Tem QR của bộ đếm: chữ bắt đầu CSC (ShotLine, Samsung Digital Shot Counter). Tem khác (bảng tên khuôn, tem máy…) không dùng để cắt vùng số. */
function pickSensorQr(qrs) {
  var c = qrs.filter(function (q) { return /^CSC/i.test(q.text); });
  if (!c.length) return null;
  function size(q) { return Math.hypot(q.pts[1].x - q.pts[0].x, q.pts[1].y - q.pts[0].y); }
  return c.sort(function (a, b) { return size(a) - size(b); })[0];
}
/** Cắt + nắn thẳng vùng màn số từ tem QR bộ đếm → { canvas, lcd: 4 góc trong ảnh gốc }. */
function cropLcd(cv, q) {
  var tl = q.pts[0], tr = q.pts[1], bl = q.pts[3];
  var u = { x: tr.x - tl.x, y: tr.y - tl.y }, v = { x: bl.x - tl.x, y: bl.y - tl.y };
  function P(a, b) { return { x: tl.x + a * u.x + b * v.x, y: tl.y + a * u.y + b * v.y }; }
  var A = LCD_A[1] - LCD_A[0], B = LCD_B[1] - LCD_B[0], P0 = P(LCD_A[0], LCD_B[0]);
  var W = LCD_W, H = Math.max(40, Math.round(W * (B * Math.hypot(v.x, v.y)) / (A * Math.hypot(u.x, u.y))));
  var a = A * u.x / W, b = A * u.y / W, c = B * v.x / H, d = B * v.y / H, det = a * d - b * c;
  var out = document.createElement('canvas'); out.width = W; out.height = H;
  var g = out.getContext('2d'); g.fillStyle = '#000'; g.fillRect(0, 0, W, H);
  var m11 = d / det, m21 = -c / det, m12 = -b / det, m22 = a / det;
  g.setTransform(m11, m12, m21, m22, -(m11 * P0.x + m21 * P0.y), -(m12 * P0.x + m22 * P0.y));
  g.imageSmoothingQuality = 'high';
  g.drawImage(cv, 0, 0);
  g.setTransform(1, 0, 0, 1, 0, 0);
  return { canvas: out, lcd: [P(LCD_A[0], LCD_B[0]), P(LCD_A[1], LCD_B[0]), P(LCD_A[1], LCD_B[1]), P(LCD_A[0], LCD_B[1])] };
}
/** Lóa (tỉ lệ điểm gần trắng ở phần giữa vùng số) + độ nét (phương sai Laplace trên ảnh xám). */
function lcdQuality(c) {
  var W = c.width, H = c.height, d = c.getContext('2d').getImageData(0, 0, W, H).data, gray = new Float32Array(W * H);
  for (var i = 0; i < W * H; i++) gray[i] = 0.299 * d[i * 4] + 0.587 * d[i * 4 + 1] + 0.114 * d[i * 4 + 2];
  var hot = 0, n = 0, s = 0, s2 = 0, m = 0;
  for (var y = Math.round(H * 0.25); y < Math.round(H * 0.85); y++) for (var x = Math.round(W * 0.08); x < Math.round(W * 0.92); x++) { n++; if (gray[y * W + x] > 240) hot++; }
  for (y = 1; y < H - 1; y++) for (x = 1; x < W - 1; x++) {
    var L = 4 * gray[y * W + x] - gray[y * W + x - 1] - gray[y * W + x + 1] - gray[(y - 1) * W + x] - gray[(y + 1) * W + x];
    s += L; s2 += L * L; m++;
  }
  return { glare: n ? hot / n : 0, sharp: m ? s2 / m - (s / m) * (s / m) : 0 };
}
/** Phân tích ảnh bộ đếm vừa chụp. asset = mã tài sản khuôn đang chọn (để nhận tem khuôn). → Promise<kết quả | null> (không bao giờ reject). */
function analyzeCounter(dataUrl, asset) {
  return dataToCanvas(dataUrl).then(function (cv) {
    return findQRs(cv).then(function (qrs) {
      var r ={ serial: null, crop: null, glare: null, sharp: null, geo: null, plate: null, msg: '', level: 'ok' };
      qrs.forEach(function (q) { if (isPlateQr(q.text, asset)) r.plate = q.text; });
      var s = pickSensorQr(qrs, asset);
      var geo = { v: 1, w: cv.width, h: cv.height, qrs: qrs.map(function (q) { return { t: q.text.slice(0, 60), p: q.pts.map(function (p) { return [Math.round(p.x * 10) / 10, Math.round(p.y * 10) / 10]; }) }; }) };
      if (!s) {
        r.level = 'warn'; r.msg = 'Không thấy tem QR của bộ đếm (bộ đếm cơ không có tem) – bấm "Khoanh vùng số" rồi chạm 2 góc dãy số trên ảnh. Bộ đếm có tem QR thì chụp lại gần hơn. Vẫn ghi được.';
        r.geo = JSON.stringify(geo).slice(0, 600); return r;
      }
      var k = cropLcd(cv, s), qa = lcdQuality(k.canvas);
      r.serial = s.text.slice(0, 60); r.crop = k.canvas.toDataURL('image/jpeg', 0.92);
      r.glare = Math.round(qa.glare * 10000) / 10000; r.sharp = Math.round(qa.sharp * 10) / 10;
      geo.lcd = k.lcd.map(function (p) { return [Math.round(p.x * 10) / 10, Math.round(p.y * 10) / 10]; }); geo.sensor = r.serial;
      var txt = JSON.stringify(geo); if (txt.length > 600) { delete geo.qrs; txt = JSON.stringify(geo); } r.geo = txt;
      var other = qrs.filter(function (q) { return q !== s && /^[A-Z]\d{4,}/i.test(q.text) && asset && !isPlateQr(q.text, asset); })[0];
      if (r.glare > GLARE_WARN) { r.level = 'warn'; r.msg = 'Màn số bị LÓA – nên chụp lại, nghiêng máy một chút cho hết vệt sáng (vẫn ghi được).'; }
      else if (other) { r.level = 'warn'; r.msg = 'Ảnh có tem khuôn ' + other.text + ' – khác mã khuôn đang chọn (' + asset + '). Kiểm tra lại khuôn.'; }
      else r.msg = 'Đã cắt vùng số (bộ đếm ' + r.serial + '). Nhìn ảnh cắt để nhập đúng số – ảnh + số này dùng để dạy máy đọc số.';
      return r;
    });
  }).catch(function () { return null; });
}
/** Khoanh vùng số bằng tay: hiện ảnh, chạm góc trên-trái rồi góc dưới-phải dãy số → Promise<kết quả như analyzeCounter> (hủy → null). */
function manualCrop(dataUrl, prev) {
  return dataToCanvas(dataUrl).then(function (cv) {
    return new Promise(function (ok) {
      var view = document.createElement('canvas'), pts = [], k = 1;
      var msg = h('div', { class: 'cammsg', text: 'Chạm GÓC TRÊN-TRÁI của dãy số' });
      var ov = h('div', { class: 'camera' }, [h('div', { class: 'camview' }, view), msg, h('div', { class: 'cambar' }, [btn('Hủy', function () { ov.remove(); ok(null); }), btn('Chạm lại', function () { pts = []; draw(); })])]);
      document.body.appendChild(ov);
      var area = ov.querySelector('.camview').getBoundingClientRect();
      k = Math.min(area.width / cv.width, area.height / cv.height, 1); view.width = Math.round(cv.width * k); view.height = Math.round(cv.height * k);
      view.style.cssText = 'display:block;margin:auto;max-width:100%;max-height:100%;touch-action:none';
      function draw() {
        var g = view.getContext('2d'); g.drawImage(cv, 0, 0, view.width, view.height); g.strokeStyle = '#22c55e'; g.lineWidth = 3; g.fillStyle = '#22c55e';
        pts.forEach(function (p) { g.beginPath(); g.arc(p.x * k, p.y * k, 6, 0, 7); g.fill(); });
        if (pts.length === 2) g.strokeRect(pts[0].x * k, pts[0].y * k, (pts[1].x - pts[0].x) * k, (pts[1].y - pts[0].y) * k);
        msg.textContent = pts.length === 2 ? 'Đang cắt vùng số…' : pts.length ? 'Chạm GÓC DƯỚI-PHẢI của dãy số' : 'Chạm GÓC TRÊN-TRÁI của dãy số';
      }
      draw();
      view.addEventListener('pointerdown', function (e) {
        var r = view.getBoundingClientRect(), s = view.width / r.width;
        pts.push({ x: (e.clientX - r.left) * s / k, y: (e.clientY - r.top) * s / k });
        if (pts.length < 2) { draw(); return; }
        draw();
        var x0 = Math.min(pts[0].x, pts[1].x), y0 = Math.min(pts[0].y, pts[1].y), w = Math.abs(pts[1].x - pts[0].x), hh = Math.abs(pts[1].y - pts[0].y);
        if (w < 10 || hh < 5) { pts = []; draw(); toast('Vùng quá nhỏ – chạm lại 2 góc.', true); return; }
        // nới 8 % mỗi bên cho chắc lấy đủ số
        x0 = Math.max(0, x0 - w * 0.08); y0 = Math.max(0, y0 - hh * 0.15); w = Math.min(cv.width - x0, w * 1.16); hh = Math.min(cv.height - y0, hh * 1.3);
        var out = document.createElement('canvas'); out.width = LCD_W; out.height = Math.max(40, Math.min(400, Math.round(LCD_W * hh / w)));
        var g = out.getContext('2d'); g.imageSmoothingQuality = 'high'; g.drawImage(cv, x0, y0, w, hh, 0, 0, out.width, out.height);
        var qa = lcdQuality(out), geo = prev && prev.geo ? JSON.parse(prev.geo) : { v: 1, w: cv.width, h: cv.height };
        geo.manual = [x0, y0, x0 + w, y0 + hh].map(function (v) { return Math.round(v * 10) / 10; }); delete geo.lcd;
        var res = { serial: prev ? prev.serial : null, plate: prev ? prev.plate : null, crop: out.toDataURL('image/jpeg', 0.92),
                    glare: Math.round(qa.glare * 10000) / 10000, sharp: Math.round(qa.sharp * 10) / 10, geo: JSON.stringify(geo).slice(0, 600), level: 'ok',
                    msg: 'Đã khoanh vùng số bằng tay. Nhìn ảnh cắt để nhập đúng số – ảnh + số này dùng để dạy máy đọc số.' };
        if (res.glare > GLARE_WARN) { res.level = 'warn'; res.msg = 'Vùng số bị LÓA – nên chụp lại, nghiêng máy một chút cho hết vệt sáng (vẫn ghi được).'; }
        setTimeout(function () { ov.remove(); ok(res); }, 250);
      });
    });
  }).catch(function () { return null; });
}
/** Trường gửi kèm ảnh cho server (pre = '' | 'old' | 'new'). */
function ocrBody(o, r, pre) {
  if (!r) return o;
  function k(n) { return pre ? pre + n : n.charAt(0).toLowerCase() + n.slice(1); }
  o[k('Crop')] = r.crop; o[k('Serial')] = r.serial; o[k('Geo')] = r.geo;
  o[k('Glare')] = r.glare === null ? null : String(r.glare); o[k('Sharp')] = r.sharp === null ? null : String(r.sharp);
  return o;
}

/**
 * Chụp ảnh bộ đếm (camera sau, khung chữ nhật) → JPEG cạnh dài 1600 px, 0.85. Sau khi chụp: tự tìm tem QR bộ đếm, cắt vùng màn số (phóng to cho dễ đọc),
 * nhắc chụp lại nếu lóa / không thấy tem. assetFn() = mã tài sản khuôn đang chọn. ocr() = kết quả phân tích (gửi kèm, xem ocrBody).
 */
function photoPicker(onChange, assetFn, onValue, moldFn) {
  var data = null, ana = null, seq = 0, img = h('img', { class: 'cphoto', alt: '', style: 'display:none' });
  var crop = h('img', { class: 'ccrop', alt: 'Vùng số', style: 'display:none' }), note = h('div', { class: 'cnote' });
  var mbtn = btn('✎ Khoanh vùng số', function () {
    if (!data) return;
    var my = seq;
    manualCrop(data, ana).then(function (r) { if (!r || my !== seq) return; ana = r; show(r); });
  });
  mbtn.title = 'Chạm 2 góc dãy số trên ảnh – dùng khi vùng tự cắt bị lệch';
  var rbtn = btn('↻ Đọc lại OCR', function () { if (data) runApiOcr(data, seq); });
  var box = h('div', { class: 'cana', style: 'display:none' }, [crop, h('div', { class: 'cnote-wrap' }, [note, h('div', { style: 'display:flex;flex-wrap:wrap;gap:6px;margin-top:4px' }, [mbtn, rbtn])])]);
  function show(r) {
    if (r && r.crop) { crop.src = r.crop; crop.style.display = ''; } else crop.style.display = 'none';
    note.className = 'cnote ' + (r && r.level === 'warn' ? 'warn' : 'ok');
    note.textContent = (r && r.msg) || '';
  }
  function runApiOcr(d, my) {
    rbtn.disabled = true;
    note.className = 'cnote';
    note.textContent = 'Đang đọc số & cắt vùng số bằng OCR…';
    api('POST', '/api/moldcounter/ocr', { photo: d, moldId: moldFn ? moldFn() : null }).then(function (res) {
      rbtn.disabled = false;
      if (my !== seq) return;
      var prev = ana || { serial: null, crop: null, glare: null, sharp: null, geo: null, level: 'ok', msg: '' };
      if (res.crop) prev.crop = res.crop;
      if (res.geo) prev.geo = res.geo;
      if (res.serial && !prev.serial) prev.serial = res.serial;
      var tsec = res.ms ? ' · ' + (res.ms / 1000).toFixed(1) + ' giây' : '';
      if (res.value !== null && res.value !== undefined && res.warn) {
        prev.level = 'warn';
        prev.msg = 'AI đọc ' + num(res.value) + ' – nghi sai: ' + res.warn + '. Hãy nhìn ảnh và tự nhập số' + tsec;
      } else if (res.value !== null && res.value !== undefined) {
        prev.level = 'ok';
        prev.msg = 'OCR (' + (res.model || res.engine) + ') đọc: ' + num(res.value) + (res.crop ? ' · đã tự cắt vùng số' : '') + tsec + ' (hãy đối chiếu lại)';
        if (onValue) onValue(res.value);
      } else {
        prev.level = 'warn';
        prev.msg = (res.crop ? 'Đã cắt vùng số nhưng chưa đọc rõ số' : 'Chưa đọc được số bộ đếm') + ' – hãy nhập tay hoặc bấm "Khoanh vùng số".';
      }
      ana = prev;
      show(ana);
    }, function (e) {
      rbtn.disabled = false;
      if (my !== seq) return;
      if (!ana) ana = { serial: null, crop: null, glare: null, sharp: null, geo: null, level: 'warn', msg: '' };
      ana.level = 'warn';
      ana.msg = 'OCR chưa chạy được (' + (e && e.message || e) + ') – hãy nhập tay số bộ đếm.';
      show(ana);
    });
  }
  var b = btn('📷 Chụp bộ đếm', function () {
    camera({ mode: 'photo' }).then(function (d) {
      data = d; ana = null; img.src = d; img.style.display = ''; setBtn(b, 'Chụp lại', 'camera');
      box.style.display = ''; crop.style.display = 'none'; note.className = 'cnote'; note.textContent = 'Đang phân tích & đọc số bộ đếm…';
      var my = ++seq;
      analyzeCounter(d, assetFn ? assetFn() : null).then(function (r) {
        if (my !== seq) return;
        if (r) {
          if (!ana) { ana = r; show(r); }
          else {
            if (!ana.serial && r.serial) ana.serial = r.serial;
            if (!ana.crop && r.crop) { ana.crop = r.crop; show(ana); }
            if (ana.glare === null && r.glare !== null) ana.glare = r.glare;
            if (ana.sharp === null && r.sharp !== null) ana.sharp = r.sharp;
          }
        }
      });
      runApiOcr(d, my);
      if (onChange) onChange(d);
    }, function (e) { if (e) fail(e); });
  });
  return { el: h('span', { class: 'cpick' }, [b, img]), anaEl: box, get: function () { return data; }, ocr: function () { return ana; },
           clear: function () { seq++; data = null; ana = null; img.removeAttribute('src'); img.style.display = 'none'; box.style.display = 'none'; setBtn(b, 'Chụp bộ đếm', 'camera'); } };
}

/**
 * Nút "Quét QR xác nhận khuôn" (không bắt buộc): khuôn có mã tài sản → quét để chứng minh đúng khuôn; khuôn chưa có mã → quét tem để gán.
 * Khuôn không có tem QR: bỏ qua, vẫn ghi bình thường.
 */
function qrVerifier() {
  var mold = null, text = null, mark = h('span', { class: 'qrmark' });
  var b = qrIcon('Quét QR khuôn', function () {
    if (!mold) return;
    scanQr('mold', 'Quét tem QR trên khuôn ' + mold.name).then(function (r) {
      if (r.kind === 'mold' && String(r.id) === String(mold.id)) { set(r.text); mold.asset = r.code; toast('Đúng khuôn ' + mold.name + '.'); return; }
      if (r.kind === 'mold') { set(null); mark.textContent = '✗ QR là khuôn ' + r.name + ' – KHÔNG phải ' + mold.name; mark.className = 'qrmark bad'; toast('Sai khuôn: QR là ' + r.name + '.', true); return; }
      if (r.kind === 'machine') { toast('Đây là QR máy ' + r.name + ' – quét tem QR dán trên khuôn.', true); return; }
      if (!canEdit('catalog')) { toast('QR "' + r.text + '" chưa gán cho khuôn nào – nhờ Kỹ thuật / Quản trị gán.', true); return; }
      return assignQr(r, mold.id, mold.name, mold.asset).then(function (okd) { if (okd) { mold.asset = r.code; set(r.text); } });
    }).catch(function (e) { if (e) fail(e); });
  });
  function set(t) {
    text = t;
    mark.className = 'qrmark' + (t ? ' ok' : '');
    mark.textContent = t ? '✓ Đã quét QR – đúng khuôn' : mold && !mold.asset ? 'Khuôn chưa có mã QR (không bắt buộc – có tem thì quét để gán)' : '';
  }
  return {
    el: h('span', { class: 'qrver' }, [b, mark]),
    /** m = {id, name, asset}; giữ kết quả quét nếu vẫn là khuôn đó. */
    setMold: function (m) { var same = mold && m && String(mold.id) === String(m.id); mold = m; if (!same) set(null); else set(text); },
    preset: function (moldId, t) { if (mold && String(mold.id) === String(moldId)) set(t); },
    get: function () { return text; }, clear: function () { set(null); }
  };
}

/** Khung nhập số đếm khuôn: tên khuôn, số dự kiến, ô số, chụp ảnh, "bộ đếm đã thay / về 0", quét QR xác nhận khuôn. */
function counterBox(title, required) {
  var head = h('b'), info = h('div', { class: 'hint' }), val = numInput('count', { placeholder: 'Số đếm shot trên khuôn', style: 'width:170px' });
  var asset = null, rs = h('input', { type: 'checkbox' }), pick = photoPicker(
    function () { if (val.style.display !== 'none' && !val.value) setTimeout(function () { val.focus(); }, 300); },
    function () { return asset; },
    function (v) { if (val.style.display !== 'none') { val.value = String(v); val.dispatchEvent(new Event('input')); } },
    function () { return o.moldId; }
  ), req = h('span', { class: 'req' }), qv = qrVerifier();
  var rsLab = h('label', { class: 'hint' }, [rs, ' Bộ đếm đã thay / về 0']);
  // 28/11/2026: Khuôn tháo shot / Shot hỏng → không cần số + ảnh
  var sk = h('select', null, [h('option', { value: '', text: 'Bình thường' }), h('option', { value: 'tháo', text: 'Khuôn tháo shot' }), h('option', { value: 'hỏng', text: 'Shot hỏng' })]);
  var skRow = h('div', { class: 'crow' }, [h('span', { class: 'hint', text: 'Tình trạng bộ đếm: ' }), sk]);
  var body = h('div', null, [pick.anaEl, h('div', { class: 'crow' }, [val, pick.el, rsLab]), h('div', { class: 'crow' }, qv.el)]);   // ảnh vùng số OCR trên ô nhập (01/12/2026)
  sk.addEventListener('change', function () { body.style.display = sk.value ? 'none' : ''; });
  val.addEventListener('focus', function () { setTimeout(function () { if (pick.anaEl.style.display !== 'none') pick.anaEl.scrollIntoView({ block: 'start' }); }, 350); });
  var el = h('div', { class: 'cbox', style: 'display:none' }, [h('div', null, [title + ': ', head, req]), info, skRow, body]);
  var o = {
    el: el, reason: null,
    show: function (on) { el.style.display = on ? '' : 'none'; },
    visible: function () { return el.style.display !== 'none'; },
    /** m = {moldId, name, asset, noCounter}: khuôn không có bộ đếm → ẩn ô số / reset, ảnh tùy chọn. */
    info: function (m, text, isReq) {
      if (o.moldId !== undefined && String(o.moldId) !== String(m.moldId)) { sk.value = ''; body.style.display = ''; val.value = ''; rs.checked = false; pick.clear(); o.reason = null; }   // đổi khuôn: bỏ số / ảnh của khuôn trước
      o.moldId = m.moldId; asset = m.asset || null;
      head.textContent = m.name; info.textContent = text;
      req.textContent = isReq ? ' (bắt buộc số + ảnh)' : m.noCounter ? '' : required ? '' : ' (nên chụp)';
      val.style.display = rsLab.style.display = skRow.style.display = m.noCounter ? 'none' : '';
      if (m.noCounter) { val.value = ''; rs.checked = false; }
      qv.setMold({ id: m.moldId, name: m.name, asset: m.asset });
    },
    value: function () { return val.value.replace(/[^\d]/g, ''); }, photo: pick.get, ocr: pick.ocr, reset: function () { return rs.checked; },
    qr: qv.get, presetQr: qv.preset, skip: function () { return skRow.style.display === 'none' ? '' : sk.value; },
    focus: function () { val.focus(); },
    clear: function () { sk.value = ''; body.style.display = ''; val.value = ''; rs.checked = false; pick.clear(); qv.clear(); o.reason = null; }
  };
  return o;
}

// 03/12/2026: chặn đánh dấu về 0 khi số mới >= lần đọc trước (nếu màn hình có sẵn số trước)
function resetErrMsg(what, val, lastVal, lastAt) {
  if (val === '' || lastVal === null || lastVal === undefined) return '';
  var v = cnum(val);
  if (!(v >= lastVal)) return '';
  return 'Số đếm ' + (what ? what + ' ' : '') + '(' + num(v) + ') không nhỏ hơn lần đọc trước (' + num(lastVal) + (lastAt ? ' lúc ' + fmtDT(lastAt).slice(0, 16) : '') + ') – bộ đếm không về 0, bỏ đánh dấu "Bộ đếm đã thay / về 0".';
}

/** Số đếm lệch: hỏi lý do lần lượt (Promise). Hủy → reject(null). */
function askReasons(list) {
  return list.reduce(function (p, x) {
    return p.then(function () {
      return new Promise(function (ok, no) {
        dialog('Số đếm khuôn bị lệch', [{ name: 'r', label: 'Lý do', type: 'select', options: shotReasons().map(function (s) { return { id: s, name: s }; }), value: shotReasons()[0] },
          { name: 'n', label: 'Ghi chú thêm', value: '' }], function (v) { x.box.reason = v.r + (v.n ? ': ' + v.n : ''); ok(); },
          { note: x.text + ' Vẫn ghi được – trưởng ca xác nhận sau ở trang Shot khuôn.', okText: 'Ghi tiếp', onCancel: function () { no(null); } });
      });
    });
  }, Promise.resolve());
}

var MS_LEVEL = [['Bình thường', ''], ['Sắp đến hạn', 'warn'], ['Quá hạn', 'bad']];
var MS_KIND = { Mount: 'Lắp khuôn', Unmount: 'Tháo khuôn', Check: 'Đọc kiểm tra', Maint: 'PM khuôn' };
var MS_STATUS = { OK: 'OK', Pending: 'Chờ xác nhận', Confirmed: 'Đã xác nhận', Missing: 'Thiếu số' };
function moldLabel(r) { return r.Model || r.Item ? (r.Model || '') + ' / ' + (r.Item || '') + (r.MoldNo ? ' #' + r.MoldNo : '') : r.Code; }

function pageMoldShot(page, params) {
  var all = [], shown = [], seq = 0, create = canCreate('moldshot'), edit = canEdit('moldshot');
  var ONLY_Q0 = { warn: 'Cần PM', miss: 'Chờ nhập số', pend: 'Chờ xác nhận', wait: 'Chờ xử lý', mounted: 'Đang lắp', noqr: 'Chưa có QR' };
  var initQ0 = params && params.only ? (ONLY_Q0[params.only] || '') : '';
  var cols = [
    { key: 'Model', label: 'Khuôn', wrap: true, sortBy: function (v, r) { return moldLabel(r); },
      fmt: function (v, r) {
        var main = moldLabel(r), sub = [r.ProductName, r.AssetCode ? 'QR ' + r.AssetCode : ''].filter(Boolean).join(' · ');
        return sub ? h('div', null, [h('div', { text: main }), h('div', { style: 'color:var(--dim);font-size:12px', text: sub })]) : main;
      },
      csv: function (v, r) {
        var main = moldLabel(r), sub = [r.ProductName, r.AssetCode ? 'QR ' + r.AssetCode : ''].filter(Boolean).join(' · ');
        return sub ? main + ' (' + sub + ')' : main;
      } },
    { key: 'Machine', label: 'Đang lắp', wrap: true,
      fmt: function (v, r) {
        if (!v) return '';
        return r.MountedSince ? h('div', null, [h('div', { text: v }), h('div', { style: 'color:var(--dim);font-size:12px', text: 'từ ' + fmtD(r.MountedSince) })]) : v;
      },
      csv: function (v, r) { return v ? v + (r.MountedSince ? ' (từ ' + fmtD(r.MountedSince) + ')' : '') : ''; } },
    { key: 'LastValue', label: 'Số shot', num: true, wrap: true,
      fmt: function (v, r) {
        var main = r.NoCounter ? 'không có bộ đếm' : (v === null || v === undefined ? '–' : num(v));
        var sub = [!r.NoCounter && r.LastReadAt ? fmtD(r.LastReadAt) : '', r.EstValue !== null && r.EstValue !== undefined ? 'ước tính ' + num(r.EstValue) : ''].filter(Boolean).join(' · ');
        return sub ? h('div', null, [h('div', { text: main }), h('div', { style: 'color:var(--dim);font-size:12px', text: sub })]) : main;
      },
      csv: function (v, r) {
        var main = r.NoCounter ? 'không có bộ đếm' : (v === null || v === undefined ? '–' : num(v));
        var sub = [!r.NoCounter && r.LastReadAt ? fmtD(r.LastReadAt) : '', r.EstValue !== null && r.EstValue !== undefined ? 'ước tính ' + num(r.EstValue) : ''].filter(Boolean).join(' · ');
        return sub ? main + ' (' + sub + ')' : main;
      } },
    { key: 'MaintPct', label: 'PM', num: true, wrap: true,
      fmt: function (v, r) {
        var pctVal = v || 0, p = Math.min(100, pctVal * 100), c = r.MaintLevel === 2 ? 'var(--alarm)' : r.MaintLevel === 1 ? 'var(--idle)' : 'var(--run)';
        var bar = h('span', { class: 'pbar', title: num(pctVal * 100, 1) + '%' }, [h('i', { style: 'width:' + p + '%;background:' + c }), h('em', { text: num(pctVal * 100, 0) + '%' })]);
        var sub = num(r.ShotsSinceMaint) + (r.NoMaintBase ? ' *' : '') + ' / ' + num(r.MaintIntervalShots) + (r.MaintAt ? ' · PM ' + fmtD(r.MaintAt) : '');
        return h('div', null, [bar, h('div', { style: 'color:var(--dim);font-size:12px', text: sub })]);
      },
      csv: function (v, r) {
        var sub = num(r.ShotsSinceMaint) + (r.NoMaintBase ? ' *' : '') + ' / ' + num(r.MaintIntervalShots) + (r.MaintAt ? ' · PM ' + fmtD(r.MaintAt) : '');
        return num((v || 0) * 100, 1) + '% (' + sub + ')';
      } },
    { key: 'MaintLevel', label: 'Trạng thái', wrap: true,
      cls: function (v, r) { return (MS_LEVEL[v] && MS_LEVEL[v][1]) || (r.PendingCount + r.MissingCount ? 'warn' : ''); },
      fmt: function (v, r) {
        var main = (MS_LEVEL[v] && MS_LEVEL[v][0]) || '';
        var sub = [r.PendingCount ? 'Chờ xác nhận ' + r.PendingCount : '', r.MissingCount ? 'Chờ nhập số' : ''].filter(Boolean).join(' · ');
        return sub ? h('div', null, [h('div', { text: main }), h('div', { style: 'color:var(--dim);font-size:12px', text: sub })]) : main;
      },
      csv: function (v, r) {
        var main = (MS_LEVEL[v] && MS_LEVEL[v][0]) || '';
        var sub = [r.PendingCount ? 'Chờ xác nhận ' + r.PendingCount : '', r.MissingCount ? 'Chờ nhập số' : ''].filter(Boolean).join(' · ');
        return sub ? main + ' (' + sub + ')' : main;
      } }
  ];
  var F = null;
  function load() {
    var my = ++seq;
    return api('GET', '/api/moldshot').then(function (r) {
      if (my !== seq) return;
      all = r;
      if (F) F.setRows(all);
      fillE();
      fillWait();
    }, fail);
  }
  // 21/11/2026: chọn khuôn ở tab Nhập liệu (từ danh sách "chờ nhập số shot", Hoạt động máy, Tổng quan)
  function enterFor(r) {
    et.show('in'); eq.value = ''; fillE(); emold.value = String(r.MoldId); pickE();
    try { page.scrollTop = 0; } catch (e) { }
    fillWait();
    if (r.MissingCount) toast('Khuôn ' + moldLabel(r) + ': nhập số đếm shot hiện tại + chụp ảnh bộ đếm rồi bấm Ghi.');
  }
  // dải "Khuôn chờ nhập số shot" ở tab Nhập liệu: lần lắp / tháo khuôn chưa có số đếm → bấm để chọn khuôn đó
  var wait = h('div', { class: 'waitbar', style: 'display:none' });
  function fillWait() {
    var ws = all.filter(function (r) { return r.MissingCount > 0; });
    clear(wait); wait.style.display = ws.length && create ? '' : 'none';
    if (!ws.length) return;
    wait.appendChild(h('b', { text: 'Khuôn chờ nhập số shot (' + ws.length + '):' }));
    ws.forEach(function (r) {
      wait.appendChild(h('button', { class: 'waitchip' + (em && em.MoldId === r.MoldId ? ' on' : ''), title: 'Lần lắp / tháo khuôn chưa có số đếm – bấm để nhập',
        onclick: function () { enterFor(r); }, text: moldLabel(r) + (r.Machine ? ' · ' + r.Machine : '') }));
    });
  }
  // quét tem QR trên khuôn → lọc danh sách theo khuôn đó
  var qrFind = qrIcon('QR khuôn', function () {
    scanQr('mold', 'Quét tem QR trên khuôn').then(function (r) {
      if (r.kind !== 'mold') { toast(r.kind === 'machine' ? 'Đây là QR máy ' + r.name + ' – quét tem trên khuôn.' : 'QR "' + r.text + '" chưa gán cho khuôn nào. Mở khuôn trong bảng → "Gán mã QR".', true); return; }
      var row = all.filter(function (x) { return String(x.MoldId) === String(r.id); })[0];
      if (!row) { toast('Khuôn ' + r.name + ' không có trong bảng (ngừng sử dụng, chưa có dữ liệu).', true); return; }
      F.q.value = r.code || r.name || '';
      F.q.dispatchEvent(new Event('input', { bubbles: true }));
    }).catch(function (e) { if (e) fail(e); });
  });
  // 19/11/2026: 2 tab – "Nhập liệu" (chọn khuôn → ghi số đếm + ảnh) và "Danh sách" (bảng khuôn, bấm 1 khuôn xem lịch sử)
  var et = entryTabs(page, create, 'Danh sách', [{ id: 'log', title: '🕘 Lịch sử nhập' }, { id: 'pm', title: '🔧 Lịch sử PM' }], { 'in': 'ms:entry', 'hist': 'ms:hist' });
  var eq = h('input', { type: 'search', placeholder: MOLD_Q, style: 'width:260px' }), emold = h('select', { style: 'min-width:240px;max-width:420px' }), en = h('span', { class: 'hint' });
  var kind = sel([{ id: 'Check', name: 'Đọc kiểm tra bộ đếm' }, { id: 'Maint', name: 'Ghi PM khuôn (shot PM tính lại từ 0)' }]);
  var minfo = h('div', { class: 'note', style: 'display:none' }), box = counterBox('Khuôn', true), enote = h('input', { type: 'text', placeholder: 'Ghi chú (không bắt buộc)' }), em = null;
  var histBtn = btn('☰ Lịch sử khuôn này', function () { if (em) history(em); });
  function fillE() {
    var ws = words(eq.value), keep = emold.value, n = 0;
    clear(emold); if (!ws.length) emold.appendChild(h('option', { value: '', text: '– chọn khuôn –' }));
    all.forEach(function (r) {
      if (!hasWords(moldLabel(r) + ' ' + moldText(r) + ' ' + (r.Machine || ''), ws)) return;
      n++; emold.appendChild(h('option', { value: r.MoldId, text: moldLabel(r) + (r.Machine ? '  [đang lắp ' + r.Machine + ']' : '') }));
    });
    if (!n) emold.appendChild(h('option', { value: '', text: 'Không có khuôn nào khớp "' + eq.value.trim() + '"' }));
    if (keep && Array.prototype.some.call(emold.options, function (o) { return o.value === keep; })) emold.value = keep;
    en.textContent = ws.length ? n + ' / ' + all.length + ' khuôn' : all.length + ' khuôn';
    pickE();
  }
  function pickE() {
    var id = emold.value, m = id ? all.filter(function (x) { return String(x.MoldId) === id; })[0] : null;
    if (!m) box.clear();
    em = m || null; box.show(!!m); minfo.style.display = histBtn.style.display = m ? '' : 'none';
    if (!m) return;
    kind.options[0].disabled = !!m.NoCounter; if (m.NoCounter) kind.value = 'Maint';
    minfo.textContent = (m.ProductName || '') + (m.Machine ? ' · đang lắp ' + m.Machine : ' · không lắp trên máy nào') +
      ' · số đọc gần nhất ' + (m.LastValue === null ? '–' : num(m.LastValue) + ' (' + fmtD(m.LastReadAt) + ')') + ' · ước tính ' + (m.EstValue === null ? '–' : num(m.EstValue)) +
      ' · shot từ lần PM ' + num(m.ShotsSinceMaint) + ' / ' + num(m.MaintIntervalShots);
    box.info({ moldId: m.MoldId, name: moldLabel(m), asset: m.AssetCode, noCounter: m.NoCounter },
      m.NoCounter ? 'Khuôn không có bộ đếm – không cần số / ảnh.' : '', !m.NoCounter);
  }
  eq.addEventListener('input', function () { emold.value = ''; fillE(); if (!emold.value && emold.options.length && words(eq.value).length) { emold.selectedIndex = 0; pickE(); } });
  emold.addEventListener('change', function () { pickE(); fillWait(); }); kind.addEventListener('change', pickE);
  var esave = btn('Ghi', function () {
    var m = em; if (!m) { toast('Chọn khuôn (gõ tìm hoặc quét QR khuôn).', true); return; }
    if (box.skip()) {
      var sv = box.skip();
      esave.disabled = true;
      api('POST', '/api/moldshot/reading', { moldId: m.MoldId, kind: 'Check', skip: sv, readAt: localInput(new Date()), note: enote.value }).then(function (r) {
        toast('Đã ghi "' + (sv === 'tháo' ? 'Khuôn tháo shot' : 'Shot hỏng') + '" cho khuôn ' + moldLabel(m) + '.' + (r.closedMissing ? ' Khuôn không còn trong danh sách chờ nhập số shot.' : ''));
        box.clear(); enote.value = ''; refreshMsBadge(); return load().then(function () { fillE(); fillWait(); });
      }, fail).then(function () { esave.disabled = false; });
      return;
    }
    if (!m.NoCounter && (box.value() === '' || !box.photo())) { toast('Nhập số đếm shot và chụp ảnh bộ đếm.', true); box.focus(); return; }
    var rmsg = box.reset() ? resetErrMsg('', box.value(), m.LastValue, m.LastReadAt) : '';
    if (rmsg) { toast(rmsg, true); box.focus(); return; }
    var isReset = box.reset();
    esave.disabled = true;
    api('POST', '/api/moldshot/reading', ocrBody({ moldId: m.MoldId, kind: kind.value, value: box.value(), readAt: localInput(new Date()), reset: isReset, note: enote.value,
      photo: box.photo(), qr: box.qr() }, box.photo() ? box.ocr() : null, '')).then(function (r) {
      toast((r.status === 'Pending' ? (isReset ? 'Đã ghi bộ đếm về 0, chờ Quản trị xác nhận.' : 'Đã ghi – số đếm lệch ' + num(r.deviation) + ' so với dự kiến, chờ trưởng ca xác nhận.') : 'Đã ghi ' + (kind.value === 'Maint' ? 'PM' : 'số đếm') + ' khuôn ' + moldLabel(m) + '.') +
        (r.closedMissing ? ' Khuôn không còn trong danh sách chờ nhập số shot.' : ''));
      box.clear(); enote.value = ''; refreshMsBadge(); return load().then(function () { fillE(); fillWait(); });
    }, fail).then(function () { esave.disabled = false; });
  }, 'primary');
  et.entry.appendChild(wait);
  et.entry.appendChild(h('div', { class: 'bar' }, [].concat(field('Khuôn', eq), [qrFindBtn(eq, 'mold', function (r) { emold.value = String(r.id); pickE(); box.presetQr(r.id, r.text); }), emold, en],
    field('Loại', kind), [minfo, histBtn])));
  et.entry.appendChild(h('div', { class: 'counters' }, box.el));
  et.entry.appendChild(h('div', { class: 'bar' }, [enote, esave]));
  F = navSearchPage(et.hist, {
    placeholder: 'Tìm khuôn: model, item, số #, khách hàng, mã QR…',
    q0: initQ0,
    unit: 'khuôn',
    tools: [
      btn('Tải lại', load),
      btn('Xuất CSV', function () { exportCsv('ShotKhuon', F.box.querySelector('table.grid') ? shown : [], cols); }),
      state.user && state.user.level >= 3 ? btn('Dataset OCR (CSV)', function () {
        var a = h('a', { href: '/api/moldcounter/dataset', download: 'Dataset_ShotCounter.csv' });
        document.body.appendChild(a); a.click(); a.remove();
      }) : null
    ],
    afterQ: [qrFind],
    chips: ['Quá hạn PM', 'Sắp đến hạn', 'Chờ nhập số', 'Chờ xác nhận', 'Đang lắp', 'Chưa có QR'],
    chipCounts: true,
    groups: function () {
      return [
        { id: '2', label: 'Quá hạn PM', icon: 'alert-octagon' },
        { id: '1', label: 'Sắp đến hạn', icon: 'alert-triangle' },
        { id: '0', label: MS_LEVEL[0][0], icon: 'check' }
      ];
    },
    groupOf: function (r) { return String(r.MaintLevel || 0); },
    text: function (r) {
      return [
        moldLabel(r),
        r.Code, r.Model, r.Item, r.MoldNo ? '#' + r.MoldNo : '',
        r.AssetCode, r.ProductName, r.Machine,
        r.MaintLevel === 2 ? 'Quá hạn PM' : r.MaintLevel === 1 ? 'Sắp đến hạn' : '',
        r.MaintLevel > 0 ? 'Cần PM' : '',
        r.MissingCount > 0 ? 'Chờ nhập số' : '',
        r.PendingCount > 0 ? 'Chờ xác nhận' : '',
        (r.PendingCount + r.MissingCount > 0) ? 'Chờ xử lý' : '',
        r.Machine ? 'Đang lắp' : '',
        !r.AssetCode ? 'Chưa có QR' : ''
      ].filter(Boolean).join(' ');
    },
    draw: function (rows, b) {
      shown = rows;
      var qf = fold((F ? F.q.value : '').trim());
      b.appendChild(grid(rows, cols, {
        sortId: 'moldshot-list',
        rowClass: function (r) { return r.MaintLevel === 2 ? 'rowbad' : ''; },
        onRow: function (r) {
          if (create && ((qf === 'cho nhap so' && r.MissingCount > 0) || (qf === 'cho xu ly' && r.MissingCount > 0 && !r.PendingCount))) enterFor(r);
          else history(r);
        },
        mobile: function (r) {
          var shotVal = r.EstValue !== null && r.EstValue !== undefined ? r.EstValue : r.LastValue;
          var shotTxt = r.NoCounter ? 'không có bộ đếm' : (shotVal !== null && shotVal !== undefined ? num(shotVal) + ' shot' : '–');
          var stTxt = (MS_LEVEL[r.MaintLevel] && MS_LEVEL[r.MaintLevel][0]) || '';
          var pendTxt = [r.PendingCount ? 'chờ XN ' + r.PendingCount : '', r.MissingCount ? 'chờ nhập số' : ''].filter(Boolean).join(', ');
          var lvCol = r.MaintLevel === 2 ? 'var(--alarm)' : r.MaintLevel === 1 ? 'var(--idle)' : 'var(--run)';
          var bdg = h('span', { class: 'badge', style: 'background:' + lvCol, text: stTxt });
          return mline(moldLabel(r), [r.Machine ? 'Lắp ' + r.Machine : 'Chưa lắp', shotTxt, num((r.MaintPct || 0) * 100, 0) + '% PM', bdg ? '' : stTxt, pendTxt].filter(Boolean).join(' · '), bdg);
        }
      }));
    }
  });
  et.onHist(function () { });
  et.onTab('log', logTab);
  et.onTab('pm', pmTab);
  if (params && params.only) et.show('hist');                      // từ Tổng quan: #moldshot?only=miss|pend|warn → tab danh sách, lọc sẵn
  else if (params && params.tab === 'log') et.show('log');
  else if (params && params.tab === 'pm') et.show('pm');
  load().then(function () {                                        // mở từ Quét QR: #moldshot?mold=<id> → chọn sẵn khuôn ở tab Nhập liệu + mở lịch sử khuôn
    fillE();
    var id = params && params.mold, row = id && all.filter(function (x) { return String(x.MoldId) === String(id); })[0];
    if (row) { if (create) { eq.value = ''; fillE(); emold.value = String(row.MoldId); pickE(); } history(row); }
    else if (id) toast('Khuôn này không có trong bảng Shot khuôn (ngừng sử dụng / chưa có dữ liệu).', true);
    var mc = params && params.machine;                             // từ Hoạt động máy: #moldshot?machine=<id> → chọn sẵn khuôn đang lắp trên máy đó
    if (mc && !id) {
      var mr = all.filter(function (x) { return String(x.MountedMachineId) === String(mc); })[0];
      if (mr && create && !params.hist) enterFor(mr); else if (mr) history(mr); else toast('Máy này đang không lắp khuôn nào – chọn khuôn để nhập shot.', true);
    }
    fillWait();
  });

  function history(m) {
    var body = h('div', { class: 'body' }), sub = h('div', { class: 'note' }), ov;   // sub: thông tin khuôn đứng yên dưới tiêu đề, chỉ phần bảng cuộn (19/11)
    function close() { ov.remove(); }
    function reload() {
      api('GET', '/api/moldshot/' + m.MoldId + '/history').then(function (d) {
        clear(body);
        sub.textContent = (m.ProductName || '') + ' · số đọc gần nhất ' + (m.LastValue === null ? '–' : num(m.LastValue)) +
          ' · ước tính ' + (m.EstValue === null ? '–' : num(m.EstValue)) + ' · shot từ lần PM ' + num(m.ShotsSinceMaint) + ' / ' + num(m.MaintIntervalShots);
        body.appendChild(h('h4', { text: 'Các lần đọc bộ đếm' }));
        body.appendChild(grid(d.readings, [
          { key: 'ReadAt', label: 'Lúc', fmt: fmtDT }, { key: 'Kind', label: 'Loại', fmt: function (v) { return MS_KIND[v] || v; } }, { key: 'Machine', label: 'Máy' },
          { key: 'CounterValue', label: 'Số đếm', num: true, fmt: function (v, r) { return (v === null ? '–' : num(v)) + (r.IsReset ? ' (đã reset)' : ''); } },
          { key: 'ExpectedValue', label: 'Dự kiến', num: true }, { key: 'Deviation', label: 'Lệch', num: true, cls: function (v, r) { return r.Status === 'Pending' ? 'warn' : ''; } },
          { key: 'MachineShots', label: 'Shot máy', num: true },
          { key: 'Status', label: 'Trạng thái', fmt: function (v) { return MS_STATUS[v] || v; }, cls: function (v) { return v === 'Pending' || v === 'Missing' ? 'warn' : ''; } },
          { key: 'Reason', label: 'Lý do / ghi chú', wrap: true, fmt: function (v, r) { return [v, r.Note, r.ConfirmedBy ? 'XN: ' + r.ConfirmedBy + (r.ConfirmNote ? ' – ' + r.ConfirmNote : '') : ''].filter(Boolean).join(' · '); } },
          { key: 'CreatedBy', label: 'Người ghi' },
          { key: 'QrVerified', label: 'QR', fmt: function (v) { return v ? '✓' : ''; }, cls: function (v) { return v ? 'good' : ''; } },
          { key: 'HasPhoto', label: 'Ảnh', sort: false, fmt: function (v, r) { return v ? h('img', { class: 'cthumb', src: '/api/moldcounter/photo/' + r.Id, alt: 'ảnh', loading: 'lazy',
              onclick: function () { viewPhoto(r); } }) : ''; } },
          { key: 'Id', label: '', sort: false, fmt: function (v, r) {
            if (!edit) return '';
            var x = h('span');
            // 03/12/2026: dòng bộ đếm về 0 chỉ Quản trị (level >= 3) được bấm Xác nhận
            if (r.Status === 'Pending' || r.Status === 'Missing') {
              if (!r.IsReset || (state.user && state.user.level >= 3)) x.appendChild(btn('Xác nhận', function () { confirmReading(r); }, 'primary'));
              else x.appendChild(h('span', { class: 'hint', style: 'margin-right:6px', text: 'chờ Quản trị' }));
            }
            x.appendChild(btn('Xóa', function () { confirmDlg('Xóa lần đọc ' + (MS_KIND[r.Kind] || r.Kind) + ' lúc ' + fmtDT(r.ReadAt) + '?').then(function (ok) { if (ok) api('DELETE', '/api/moldshot/reading/' + v).then(function () { reload(); load(); refreshMsBadge(); }, fail); }); }, 'danger'));
            return x; } }], { sortId: 'moldshot-hist', empty: 'Chưa có lần đọc nào.' }));
        body.appendChild(h('h4', { text: 'Các lần lắp khuôn' }));
        body.appendChild(grid(d.intervals, [{ key: 'Machine', label: 'Máy' }, { key: 'StartTime', label: 'Từ', fmt: fmtDT }, { key: 'EndTime', label: 'Đến', fmt: function (v) { return v ? fmtDT(v) : 'đang lắp'; } },
          { key: 'MountValue', label: 'Đếm lúc lắp', num: true }, { key: 'UnmountValue', label: 'Đếm lúc tháo', num: true }, { key: 'CounterShots', label: 'Chênh số đếm', num: true },
          { key: 'MachineShots', label: 'Shot máy', num: true }, { key: 'UsedShots', label: 'Tính PM', num: true }], { sortId: 'moldshot-int', empty: 'Chưa lắp lần nào.' }));
      }, fail);
    }
    function addReading(kind) {
      var pick = photoPicker(
        function () { if (d && !m.NoCounter && !d.inputs.value.value) setTimeout(function () { if (d && d.inputs && d.inputs.value && !d.inputs.value.value) d.inputs.value.focus(); }, 300); },
        function () { return m.AssetCode; },
        function (v) { if (d && !m.NoCounter && d.inputs && d.inputs.value) { d.inputs.value.value = String(v); d.inputs.value.dispatchEvent(new Event('input')); } },
        function () { return m.MoldId; }
      ), qv = qrVerifier(), d = dialog((kind === 'Maint' ? 'Ghi PM khuôn – ' : 'Đọc kiểm tra bộ đếm – ') + moldLabel(m), [
        { name: 'value', label: 'Số đếm shot', type: 'count', value: '' }, { name: 'readAt', label: 'Lúc', type: 'datetime-local', value: localInput(new Date()) },
        { name: 'reset', label: 'Bộ đếm đã thay / về 0', type: 'bool' }, { name: 'note', label: 'Ghi chú', value: '' }],
        function (v) {
          if (!m.NoCounter && !pick.get()) throw new Error('Chụp ảnh bộ đếm.');
          if (!m.NoCounter && v.reset && (!m.LastReadAt || !v.readAt || new Date(v.readAt) >= new Date(m.LastReadAt.slice(0, 16)))) {
            var rmsg = resetErrMsg('', v.value, m.LastValue, m.LastReadAt);
            if (rmsg) throw new Error(rmsg);
          }
          return api('POST', '/api/moldshot/reading', ocrBody({ moldId: m.MoldId, kind: kind, value: v.value, readAt: v.readAt, reset: v.reset, note: v.note, photo: pick.get(), qr: qv.get() }, pick.get() ? pick.ocr() : null, ''))
            .then(function (r) { toast(r.status === 'Pending' ? (v.reset ? 'Đã ghi bộ đếm về 0, chờ Quản trị xác nhận.' : 'Đã ghi – số đếm lệch ' + num(r.deviation) + ' so với dự kiến, chờ xác nhận.') : 'Đã ghi.'); reload(); load(); refreshMsBadge(); });
        }, { note: m.NoCounter ? 'Khuôn không có bộ đếm: không cần số / ảnh.' : null, noFocus: true });
      var bd = d.inputs.value.closest('.body'), vRow = d.inputs.value.closest('.row');
      var qrRow = h('div', { class: 'row' }, [h('label', { text: 'Xác nhận khuôn' }), qv.el]);
      if (m.NoCounter) {
        [d.inputs.value, d.inputs.reset].forEach(function (x) { x.closest('.row').style.display = 'none'; });
        bd.appendChild(h('div', { class: 'row' }, [h('label', { text: 'Ảnh bộ đếm' }), pick.el]));
        vRow.parentNode.insertBefore(pick.anaEl, vRow);
        bd.appendChild(qrRow);
      } else {
        var pb = pick.el.querySelector('button'); if (pb) pb.classList.add('primary');
        bd.insertBefore(h('div', { class: 'cpick-hero' }, pick.el), vRow);
        bd.insertBefore(pick.anaEl, vRow);
        bd.insertBefore(qrRow, vRow.nextSibling);
      }
      d.inputs.value.addEventListener('focus', function () { setTimeout(function () { if (pick.anaEl.style.display !== 'none') pick.anaEl.scrollIntoView({ block: 'start' }); }, 350); });
      qv.setMold({ id: m.MoldId, name: moldLabel(m), asset: m.AssetCode });
    }
    function setQr() {
      scanQr('mold', 'Quét tem QR dán trên khuôn ' + moldLabel(m)).then(function (r) {
        if (r.kind === 'mold' && String(r.id) === String(m.MoldId)) { toast('Khuôn này đã có mã ' + r.code + '.'); return; }
        if (r.kind === 'mold') { toast('Mã này đang gán cho khuôn ' + r.name + '. Sửa ở Danh mục → Khuôn nếu gán nhầm.', true); return; }
        if (r.kind === 'machine') { toast('Đây là QR máy ' + r.name + '.', true); return; }
        return assignQr(r, m.MoldId, moldLabel(m), m.AssetCode).then(function (okd) { if (okd) { m.AssetCode = r.code; title.textContent = titleText(); load(); } });
      }).catch(function (e) { if (e) fail(e); });
    }
    function titleText() { return 'Shot khuôn – ' + moldLabel(m) + (m.AssetCode ? ' · QR ' + m.AssetCode : ' · chưa có mã QR'); }
    var title = h('h3', { text: titleText() });
    function confirmReading(r) {
      dialog(r.IsReset ? 'Quản trị xác nhận bộ đếm về 0' : 'Trưởng ca xác nhận số đếm', [{ name: 'reason', label: 'Lý do', type: 'select', options: shotReasons().map(function (s) { return { id: s, name: s }; }), value: r.Reason && shotReasons().indexOf(r.Reason.split(':')[0]) >= 0 ? r.Reason.split(':')[0] : shotReasons()[0] },
        { name: 'note', label: 'Ghi chú xác nhận', value: '' }],
        function (v) { return api('POST', '/api/moldshot/confirm/' + r.Id, { reason: r.Reason ? null : v.reason, note: v.note }).then(function () { toast('Đã xác nhận.'); reload(); load(); refreshMsBadge(); }); },
        { note: (MS_KIND[r.Kind] || r.Kind) + ' lúc ' + fmtDT(r.ReadAt) + ': số đọc ' + (r.CounterValue === null ? '–' : num(r.CounterValue)) + (r.ExpectedValue !== null ? ', dự kiến ' + num(r.ExpectedValue) : '') + (r.Reason ? ' · lý do: ' + r.Reason : ''), okText: 'Xác nhận' });
    }
    var dlg = h('div', { class: 'dialog wide xwide' }, [title, sub, body,
      h('div', { class: 'foot' }, [canEdit('catalog') ? qrIcon(m.AssetCode ? 'Đổi mã QR' : 'Gán mã QR', setQr) : null,
        create && !m.NoCounter ? btn('Đọc kiểm tra', function () { addReading('Check'); }) : null, create ? btn('Ghi PM', function () { addReading('Maint'); }) : null, btn('Đóng', close, 'primary')])]);
    ov = h('div', { class: 'overlay' }, dlg);
    document.body.appendChild(ov);
    reload();
  }
  function viewPhoto(r) {
    var ov = h('div', { class: 'overlay', onclick: function () { ov.remove(); } }, h('div', { class: 'photoview' }, [
      r.HasCrop ? h('img', { class: 'pvcrop', src: '/api/moldcounter/photo/' + r.Id + '?crop=1', alt: 'Vùng số' }) : null,
      h('img', { src: '/api/moldcounter/photo/' + r.Id, alt: 'Ảnh bộ đếm' }),
      h('div', { class: 'hint', text: (MS_KIND[r.Kind] || r.Kind) + ' · ' + fmtDT(r.ReadAt) + ' · số ghi ' + (r.CounterValue === null ? '–' : num(r.CounterValue)) +
        (r.CounterSerial ? ' · bộ đếm ' + r.CounterSerial : '') + (r.Glare > GLARE_WARN ? ' · vùng số bị lóa' : '') + ' · bấm để đóng' })]));
    document.body.appendChild(ov);
  }
  function logTab() {
    var SRC = { ai: 'AI OCR', ai_edit: 'AI đọc – người sửa', manual: 'Nhập tay', none: 'Không có số' }, shown = [];
    var days = sel([{ id: '1', name: 'Hôm nay' }, { id: '7', name: '7 ngày' }, { id: '31', name: '31 ngày' }, { id: '92', name: '3 tháng' }, { id: '366', name: '1 năm' }], '7');
    var cap = h('span', { class: 'hint' });
    days.addEventListener('change', reload);
    function srcText(r) {
      if (r.Source === 'ai_edit') return 'AI đọc ' + (r.OcrValue === null ? '–' : num(r.OcrValue)) + ' → sửa ' + (r.CounterValue === null ? '–' : num(r.CounterValue));
      return SRC[r.Source] || r.Source || '';
    }
    function thumb(r) {
      if (!r.HasPhoto) return '';
      return h('img', { class: 'cthumb', src: '/api/moldcounter/photo/' + r.Id + (r.HasCrop ? '?crop=1' : ''), alt: 'ảnh', loading: 'lazy',
        onclick: function (e) { e.stopPropagation(); viewPhoto(r); } });
    }
    function timeSub(v, r) {
      var s = [MS_KIND[r.Kind] || r.Kind || '', r.CreatedBy || ''].filter(Boolean).join(' · ');
      if (r.CreatedAt && v && Math.abs(new Date(r.CreatedAt) - new Date(v)) > 300000) s += (s ? ' · ' : '') + 'ghi ' + fmtDT(r.CreatedAt);
      return s;
    }
    function statusNote(r) {
      return [r.Reason, r.Note, r.ConfirmedBy ? 'XN: ' + r.ConfirmedBy : ''].filter(Boolean).join(' · ');
    }
    var cols = [
      { key: 'HasPhoto', label: 'Ảnh', sort: false, fmt: function (v, r) { return thumb(r); }, csv: function (v) { return v ? 'có' : ''; } },
      { key: 'MoldName', label: 'Khuôn / Máy', wrap: true,
        fmt: function (v, r) {
          var main = (v || '') + (r.AssetCode ? ' · ' + r.AssetCode : '');
          return h('div', null, [h('div', { text: main }), r.Machine ? h('div', { style: 'color:var(--dim);font-size:12px', text: r.Machine }) : null]);
        },
        csv: function (v, r) { return [(v || '') + (r.AssetCode ? ' · ' + r.AssetCode : ''), r.Machine].filter(Boolean).join(' – '); } },
      { key: 'ReadAt', label: 'Thời gian', wrap: true,
        fmt: function (v, r) {
          var sub = timeSub(v, r);
          return h('div', null, [h('div', { text: fmtDT(v) }), sub ? h('div', { style: 'color:var(--dim);font-size:12px', text: sub }) : null]);
        },
        csv: function (v, r) { var sub = timeSub(v, r); return fmtDT(v) + (sub ? ' (' + sub + ')' : ''); } },
      { key: 'CounterValue', label: 'Số shot', num: true,
        fmt: function (v, r) {
          var main = (v === null ? '–' : num(v)) + (r.IsReset ? ' (reset)' : '');
          return h('div', { class: 'mslog-cell' }, [h('div', { class: 'mslog-cval', text: main }), h('div', { style: 'color:var(--dim);font-size:12px', text: srcText(r) })]);
        },
        csv: function (v, r) { return ((v === null ? '–' : num(v)) + (r.IsReset ? ' (reset)' : '')) + ' · ' + srcText(r); } },
      { key: 'Status', label: 'Trạng thái', wrap: true,
        cls: function (v) { return v === 'Pending' || v === 'Missing' ? 'warn' : ''; },
        fmt: function (v, r) {
          var main = MS_STATUS[v] || v || '', sub = statusNote(r);
          return h('div', null, [h('div', { text: main }), sub ? h('div', { style: 'color:var(--dim);font-size:12px', text: sub }) : null]);
        },
        csv: function (v, r) { var main = MS_STATUS[v] || v || '', sub = statusNote(r); return sub ? main + ' – ' + sub : main; } },
      { key: 'Id', label: '', sort: false, csv: function () { return ''; }, fmt: function (v, r) {
        if (!edit) return '';
        return btn('Xóa', function (e) {
          if (e && e.stopPropagation) e.stopPropagation();
          confirmDlg('Xóa lần đọc ' + (MS_KIND[r.Kind] || r.Kind) + ' khuôn ' + r.MoldName + ' lúc ' + fmtDT(r.ReadAt) + '?').then(function (ok) {
            if (ok) api('DELETE', '/api/moldshot/reading/' + r.Id).then(function () { toast('Đã xóa.'); reload(); load(); refreshMsBadge(); }, fail);
          });
        }, 'danger');
      } }
    ];
    var F = navSearchPage(et.x.log, {
      noSearch: true, unit: 'lần',
      tools: [days, btn('Tải lại', reload), btn('Xuất Excel', function () {
        if (!F.box.querySelector('table.grid')) { toast('Chưa có dữ liệu.'); return; }
        var a = h('a', { href: '/api/moldshot/logxlsx?' + qs({ days: days.value }), download: 'LichSuNhapShot.xlsx' });
        document.body.appendChild(a); a.click(); a.remove();
      }), cap],
      chips: ['AI OCR', 'Nhập tay', 'Có ảnh', 'Chờ xác nhận'],
      groups: function (rows) {
        var has = {}, icons = { ai: 'robot', ai_edit: 'pencil', manual: 'hand-finger', none: 'circle-off' };
        rows.forEach(function (r) { if (r.Source) has[r.Source] = true; });
        return ['ai', 'ai_edit', 'manual', 'none'].filter(function (id) { return has[id]; }).map(function (id) {
          return { id: id, label: SRC[id], icon: icons[id] };
        });
      },
      groupOf: function (r) { return r.Source; },
      text: function (r) {
        return [r.MoldName, r.MoldCode, r.AssetCode, r.ProductName, r.Machine, r.CreatedBy, MS_KIND[r.Kind], SRC[r.Source], srcText(r),
          r.CounterValue === null ? '' : String(r.CounterValue), fmtDT(r.ReadAt), r.Reason, r.Note, MS_STATUS[r.Status],
          r.HasPhoto ? 'có ảnh' : 'chưa chụp', (r.Status === 'Pending' || r.Status === 'Missing') ? 'chờ xác nhận' : ''
        ].filter(function (x) { return x !== null && x !== undefined && x !== ''; }).join(' ');
      },
      draw: function (rows, b) {
        shown = rows;
        b.appendChild(grid(rows, cols, {
          sortId: 'moldshot-log', empty: 'Chưa có lần nhập nào trong khoảng này.',
          mobile: function (r) {
            var shotTxt = (r.CounterValue === null || r.CounterValue === undefined ? '–' : num(r.CounterValue)) + (r.IsReset ? ' (reset)' : '');
            var ocrDiff = r.OcrValue !== null && r.OcrValue !== undefined && (r.CounterValue === null || Number(r.OcrValue) !== Number(r.CounterValue));
            var subTxt = [fmtDT(r.ReadAt).slice(0, 16), srcText(r), r.CreatedBy].filter(Boolean).join(' · ');
            var th = thumb(r);
            return h('div', { class: 'mline mslog' }, [
              h('div', { class: 'mmain' }, [
                h('div', { class: 'mslog-top' }, [
                  h('span', { class: 'mslog-shot', text: shotTxt }),
                  ocrDiff ? h('span', { class: 'mslog-ocr', text: 'OCR ' + num(r.OcrValue) }) : null
                ]),
                h('b', { class: 'mslog-mold', text: r.MoldName || '' }),
                subTxt ? h('small', { class: 'mslog-sub', text: subTxt }) : null
              ]),
              th ? h('div', { class: 'mright' }, th) : null
            ]);
          }
        }));
      }
    });
    function reload() {
      api('GET', '/api/moldshot/log?' + qs({ days: days.value })).then(function (d) {
        cap.textContent = d.rows.length >= 3000 ? 'hiển thị 3000 lần mới nhất' : '';
        F.setRows(d.rows);
      }, fail);
    }
    reload();
  }
  function pmTab() {
    var pmSeq = 0, pmTotal = 0;
    var saved = lsGet('mes.pmLogDays');
    if (['30', '90', '365', '1500'].indexOf(saved) < 0) saved = '365';
    var days = sel([{ id: '30', name: '30 ngày' }, { id: '90', name: '3 tháng' }, { id: '365', name: '1 năm' }, { id: '1500', name: '1500 ngày' }], saved);
    var cap = h('span', { class: 'hint' });
    var xlBtn = h('a', {
      class: 'btn',
      href: '/api/moldshot/pmlogxlsx?' + qs({ days: days.value }),
      download: 'LichSuPMKhuon.xlsx',
      text: 'Xuất Excel',
      onclick: function (e) {
        if (!pmTotal) { e.preventDefault(); toast('Chưa có dữ liệu.'); }
      }
    });
    days.addEventListener('change', function () {
      lsSet('mes.pmLogDays', days.value);
      xlBtn.href = '/api/moldshot/pmlogxlsx?' + qs({ days: days.value });
      reload();
    });
    function thumb(r) {
      if (!r.HasPhoto) return '';
      return h('img', { class: 'cthumb', src: '/api/moldcounter/photo/' + r.Id + (r.HasCrop ? '?crop=1' : ''), alt: 'ảnh', loading: 'lazy',
        onclick: function (e) { e.stopPropagation(); viewPhoto({ Id: r.Id, HasCrop: r.HasCrop, Kind: 'Maint', ReadAt: r.ReadAt, CounterValue: r.CounterValue }); } });
    }
    function moldDisp(r) { return r.MoldName || moldLabel({ Code: r.MoldCode }) || ''; }
    function pmGroup(r) {
      if (r.Pct === null || r.Pct === undefined) return 'nocyc';
      var p = Number(r.Pct);
      return p >= 1 ? 'over' : p >= 0.9 ? 'due' : 'ok';
    }
    var cols = [
      { key: 'ReadAt', label: 'Ngày PM', fmt: fmtDT, csv: function (v) { return fmtDT(v); } },
      { key: 'MoldName', label: 'Khuôn', wrap: true,
        fmt: function (v, r) {
          var main = moldDisp(r) + (r.AssetCode ? ' · ' + r.AssetCode : '');
          return h('div', null, [h('div', { text: main }), r.ProductName ? h('div', { style: 'color:var(--dim);font-size:12px', text: r.ProductName }) : null]);
        },
        csv: function (v, r) { return [moldDisp(r) + (r.AssetCode ? ' · ' + r.AssetCode : ''), r.ProductName].filter(Boolean).join(' – '); } },
      { key: 'Machine', label: 'Máy', csv: function (v) { return v || ''; } },
      { key: 'CounterValue', label: 'Số bộ đếm', num: true,
        fmt: function (v, r) { return (v === null || v === undefined ? '–' : num(v)) + (r.IsReset ? ' (reset)' : ''); },
        csv: function (v, r) { return (v === null || v === undefined ? '–' : num(v)) + (r.IsReset ? ' (reset)' : ''); } },
      { key: 'ShotsBetween', label: 'Shot giữa 2 lần PM', num: true, wrap: true,
        fmt: function (v, r) {
          var main = v === null || v === undefined ? '–' : num(v);
          var sub = r.NoPrev ? 'từ lần đầu có dữ liệu' : (r.PrevAt ? 'từ ' + fmtD(r.PrevAt) : '');
          return sub ? h('div', null, [h('div', { text: main }), h('div', { style: 'color:var(--dim);font-size:12px', text: sub })]) : main;
        },
        csv: function (v, r) {
          var main = v === null || v === undefined ? '–' : num(v);
          var sub = r.NoPrev ? 'từ lần đầu có dữ liệu' : (r.PrevAt ? 'từ ' + fmtD(r.PrevAt) : '');
          return sub ? main + ' (' + sub + ')' : main;
        } },
      { key: 'Pct', label: '% chu kỳ', num: true,
        cls: function (v) { return v !== null && v !== undefined && Number(v) >= 1 ? 'bad' : (v !== null && v !== undefined && Number(v) >= 0.9 ? 'warn' : ''); },
        fmt: function (v, r) {
          if (v === null || v === undefined) return '–';
          var p = Number(v), col = p >= 1 ? 'var(--alarm)' : p >= 0.9 ? 'var(--idle)' : '';
          var cyc = r.MaintIntervalShots !== null && r.MaintIntervalShots !== undefined ? ' / ' + num(r.MaintIntervalShots) : '';
          return h('span', { style: col ? 'color:' + col + ';font-weight:600' : null, text: num(p * 100, 0) + '%' + cyc });
        },
        csv: function (v, r) {
          if (v === null || v === undefined) return '–';
          var cyc = r.MaintIntervalShots !== null && r.MaintIntervalShots !== undefined ? ' / ' + num(r.MaintIntervalShots) : '';
          return num(Number(v) * 100, 0) + '%' + cyc;
        } },
      { key: 'CreatedBy', label: 'Người ghi', csv: function (v) { return v || ''; } },
      { key: 'Note', label: 'Ghi chú', wrap: true, csv: function (v) { return v || ''; } },
      { key: 'HasPhoto', label: 'Ảnh', sort: false, fmt: function (v, r) { return thumb(r); }, csv: function (v) { return v ? 'có' : ''; } }
    ];
    var GRP = { over: ['PM trễ hạn', 'alert-octagon'], due: ['Sắp đến hạn', 'alert-triangle'], ok: ['Trong hạn', 'check'], nocyc: ['Chưa đặt chu kỳ', 'minus'] };
    var F = navSearchPage(et.x.pm, {
      placeholder: 'Tìm mã khuôn, tên, sản phẩm, mã tài sản, máy…',
      unit: 'lần',
      tools: [days, btn('Tải lại', reload), xlBtn, cap],
      chips: ['Trễ hạn', 'Có ảnh'],
      groups: function (rows) {
        var has = {};
        rows.forEach(function (r) { has[pmGroup(r)] = true; });
        return ['over', 'due', 'ok', 'nocyc'].filter(function (id) { return has[id]; }).map(function (id) {
          return { id: id, label: GRP[id][0], icon: GRP[id][1] };
        });
      },
      groupOf: pmGroup,
      text: function (r) {
        return [r.MoldCode, r.MoldName, r.ProductName, r.AssetCode, r.Machine, r.CreatedBy, r.Note,
          fmtDT(r.ReadAt), r.HasPhoto ? 'có ảnh' : '', r.IsReset ? 'reset' : '',
          (r.Pct !== null && r.Pct !== undefined && Number(r.Pct) >= 1) ? 'trễ hạn' : ''
        ].filter(function (x) { return x !== null && x !== undefined && x !== ''; }).join(' ');
      },
      draw: function (rows, b) {
        b.appendChild(grid(rows, cols, {
          sortId: 'moldshot-pm', empty: 'Chưa có lần ghi PM nào.',
          mobile: function (r) {
            var shotTxt = (r.CounterValue === null || r.CounterValue === undefined ? '–' : num(r.CounterValue)) + (r.IsReset ? ' (reset)' : '');
            var pctTxt = r.Pct === null || r.Pct === undefined ? '–' : num(Number(r.Pct) * 100, 0) + '%';
            var subTxt = [fmtDT(r.ReadAt).slice(0, 16), r.Machine || '', num(r.ShotsBetween) + ' shot (' + pctTxt + ')', r.CreatedBy || ''].filter(Boolean).join(' · ');
            var th = thumb(r);
            return h('div', { class: 'mline mslog' }, [
              h('div', { class: 'mmain' }, [
                h('div', { class: 'mslog-top' }, [
                  h('span', { class: 'mslog-shot', text: shotTxt }),
                  r.Pct !== null && r.Pct !== undefined && Number(r.Pct) >= 1 ? h('span', { class: 'mslog-ocr', style: 'color:var(--alarm)', text: 'Trễ ' + pctTxt }) : null
                ]),
                h('b', { class: 'mslog-mold', text: moldDisp(r) }),
                subTxt ? h('small', { class: 'mslog-sub', text: subTxt }) : null
              ]),
              th ? h('div', { class: 'mright' }, th) : null
            ]);
          }
        }));
      }
    });
    function reload() {
      var my = ++pmSeq;
      api('GET', '/api/moldshot/pmlog?' + qs({ days: days.value })).then(function (d) {
        if (my !== pmSeq) return;
        var rows = d.rows || []; pmTotal = rows.length;
        cap.textContent = rows.length >= 3000 ? 'hiển thị 3000 lần mới nhất' : '';
        F.setRows(rows);
      }, fail);
    }
    reload();
  }
}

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
      var ref = colName(ci) + (ri + 1), st = ri === ((opts && opts.hdr) || 0) && !(opts && opts.plain) ? ' s="1"' : '';
      if (v !== null && typeof v === 'object') { st = ' s="' + v.s + '"'; v = v.v; }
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
function makeXlsx(sheetName, rows, widths, opts) {
  var imgs = (opts && opts.images) || [], extra = (opts && opts.extraSheets) || [];
  var sd = xlsxRowsXml(rows, opts);
  var cols = xlsxColsXml(widths);
  var EMU = 9525, NS_R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
  var drawing = imgs.length ? '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="' + NS_R + '">' +
    imgs.map(function (m, i) {
      var cx = Math.round(m.w * EMU), cy = Math.round(m.h * EMU);
      return '<xdr:oneCellAnchor><xdr:from><xdr:col>' + m.col + '</xdr:col><xdr:colOff>' + 4 * EMU + '</xdr:colOff><xdr:row>' + m.row + '</xdr:row><xdr:rowOff>' + 4 * EMU + '</xdr:rowOff></xdr:from>' +
        '<xdr:ext cx="' + cx + '" cy="' + cy + '"/><xdr:pic><xdr:nvPicPr><xdr:cNvPr id="' + (i + 2) + '" name="QR ' + (i + 1) + '"/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr>' +
        '<xdr:blipFill><a:blip r:embed="rId' + (i + 1) + '"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="' + cx + '" cy="' + cy + '"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic><xdr:clientData/></xdr:oneCellAnchor>';
    }).join('') + '</xdr:wsDr>' : null;
  var files = [
    ['[Content_Types].xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>' + (imgs.length ? '<Default Extension="png" ContentType="image/png"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>' : '') + '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>' + extra.map(function (x, i) { return '<Override PartName="/xl/worksheets/sheet' + (i + 2) + '.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>'; }).join('') + '<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>'],
    ['_rels/.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'],
    ['xl/workbook.xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="' + xmlEsc(sheetName.slice(0, 31)) + '" sheetId="1" r:id="rId1"/>' + extra.map(function (x, i) { return '<sheet name="' + xmlEsc(x.name.slice(0, 31)) + '" sheetId="' + (i + 2) + '" r:id="rId' + (i + 3) + '"/>'; }).join('') + '</sheets></workbook>'],
    ['xl/_rels/workbook.xml.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>' + extra.map(function (x, i) { return '<Relationship Id="rId' + (i + 3) + '" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet' + (i + 2) + '.xml"/>'; }).join('') + '</Relationships>'],
    ['xl/styles.xml', (opts && opts.stylesXml) || '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFDDEBF7"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/></cellXfs></styleSheet>'],
    ['xl/worksheets/sheet1.xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="' + NS_R + '">' + (opts && opts.landscape ? '<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>' : '') + (opts && opts.freeze ? '<sheetViews><sheetView workbookViewId="0"><pane xSplit="' + opts.freeze.x + '" ySplit="' + opts.freeze.y + '" topLeftCell="' + colName(opts.freeze.x) + (opts.freeze.y + 1) + '" activePane="bottomRight" state="frozen"/></sheetView></sheetViews>' : opts && opts.noFreeze ? '<sheetViews><sheetView showGridLines="0" workbookViewId="0"/></sheetViews>' : '<sheetViews><sheetView workbookViewId="0"><pane ySplit="' + (((opts && opts.hdr) || 0) + 1) + '" topLeftCell="A' + (((opts && opts.hdr) || 0) + 2) + '" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>') + (cols ? '<cols>' + cols + '</cols>' : '') + '<sheetData>' + sd + '</sheetData>' + (opts && opts.merges && opts.merges.length ? '<mergeCells count="' + opts.merges.length + '">' + opts.merges.map(function (r) { return '<mergeCell ref="' + r + '"/>'; }).join('') + '</mergeCells>' : '') + xlsxValidXml(opts && opts.validations) + (opts && opts.landscape ? '<pageMargins left="0.4" right="0.4" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape" fitToWidth="1" fitToHeight="0"/>' : '') + (imgs.length ? '<drawing r:id="rId1"/>' : '') + '</worksheet>']
  ];
  extra.forEach(function (x, i) { files.push(['xl/worksheets/sheet' + (i + 2) + '.xml', xlsxExtraSheetXml(x)]); });
  if (imgs.length) {
    files.push(['xl/worksheets/_rels/sheet1.xml.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="' + NS_R + '/drawing" Target="../drawings/drawing1.xml"/></Relationships>']);
    files.push(['xl/drawings/drawing1.xml', drawing]);
    files.push(['xl/drawings/_rels/drawing1.xml.rels', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
      imgs.map(function (m, i) { return '<Relationship Id="rId' + (i + 1) + '" Type="' + NS_R + '/image" Target="../media/image' + (i + 1) + '.png"/>'; }).join('') + '</Relationships>']);
    imgs.forEach(function (m, i) { files.push(['xl/media/image' + (i + 1) + '.png', m.png]); });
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
/** Bộ style cho file Excel OEE: S({ f: font, fill: 1..4, b: viền, nf: 0 chung | 1 #,##0 | 2 0.00 | 3 0.0%, h: 'left|center|right', wrap }) → chỉ số xf (loại trùng); xml() sinh styles.xml. */
function xlStyleBook() {
  var FONTS = [['', 10, '000000'], ['b', 10, '000000'], ['b', 16, '1F3864'], ['i', 9, '6B7280'], ['b', 9, 'FFFFFF'], ['b', 14, '1F3864'], ['b', 10, '15803D'], ['b', 10, 'C2410C'], ['b', 10, 'B91C1C'],
    ['b', 11, '1F3864'], ['', 9, '6B7280'], ['b', 14, 'B91C1C'], ['b', 14, 'C2410C'], ['b', 14, '15803D']];
  var FILLS = ['1F3864', 'F3F4F6', 'E5E7EB', '2F5597'];               // fill 1 xanh đậm, 2 xám nhạt, 3 xám tổng, 4 xanh dải nhóm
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
        row.push({ v: c.v === undefined ? null : c.v, s: c.s || 0 });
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
  // 3. style
  var sTitle = S({ f: 2 }), sSub = S({ f: 3 }), sSec = S({ f: 9 }), sHdr = S({ f: 4, fill: 1, b: 1, h: 'center', wrap: 1 }), sBand = S({ f: 4, fill: 4, b: 1, h: 'center' });
  var cell = function (nf, h, tt, f) { return S({ f: f === undefined ? (tt ? 1 : 0) : f, fill: tt ? 3 : 0, b: 1, nf: nf, h: h || (nf ? 'right' : 'left') }); };
  var lvlF = [8, 7, 6], lvlBig = [11, 12, 13];                         // 0 đỏ · 1 cam · 2 xanh (theo ngưỡng oeeLvl)
  var pctC = function (v, inv, tt) { return v === null || v === undefined ? cell(3, 'right', tt) : cell(3, 'right', tt, lvlF[oeeLvl(r6(inv ? 1 - v : v))]); };
  var hd = function (t, span) { return { v: t, s: sHdr, span: span }; };
  var stat = function (a, tt) {                                        // Shot … OEE (12 cột), dùng chung cho dòng ca và dòng tổng
    return [{ v: a.shots, s: cell(1, 'right', tt) }, { v: a.parts, s: cell(1, 'right', tt) }, { v: a.rej, s: cell(1, 'right', tt) }, { v: a.planQty || null, s: cell(1, 'right', tt) }, { v: a.planPct, s: cell(3, 'right', tt) },
      { v: hrs(a.plSec), s: cell(2, 'right', tt) }, { v: hrs(a.run), s: cell(2, 'right', tt) }, { v: hrs(a.stopSec), s: cell(2, 'right', tt) },
      { v: a.S, s: pctC(a.S, true, tt) }, { v: a.A, s: pctC(a.A, false, tt) }, { v: a.P, s: pctC(a.P, false, tt) }, { v: a.O, s: pctC(a.O, false, tt) }];
  };
  var A = oeeAggRows(rows), now = new Date();
  // ===== Sheet 1: Tổng hợp =====
  var d1 = xlSheet();
  d1.put([{ v: 'BÁO CÁO HIỆU SUẤT THIẾT BỊ (OEE) – KB TECH', s: sTitle }], 26);
  d1.put([{ v: 'Kỳ: ' + fmtD(o.from) + ' – ' + fmtD(o.to) + ' · Máy: ' + (o.machineLabel || 'Tất cả') + ' · Tổ: ' + (o.crewLabel || 'Tất cả') + (o.shiftLabel ? ' · Ca: ' + o.shiftLabel : '') +
    ' · Xuất lúc: ' + pad(now.getDate()) + '/' + pad(now.getMonth() + 1) + '/' + now.getFullYear() + ' ' + pad(now.getHours()) + ':' + pad(now.getMinutes()), s: sSub }]);
  d1.blank();
  var kl = S({ f: 10, fill: 2, b: 1, h: 'center' }), kn = S({ f: 5, b: 1, nf: 2, h: 'center' });
  var kbig = function (v, inv) { return v === null || v === undefined ? kn : S({ f: lvlBig[oeeLvl(r6(inv ? 1 - v : v))], b: 1, nf: 3, h: 'center' }); };
  var spans = [3, 2, 2, 2, 2, 2, 3];
  var kpi = [['Giờ kế hoạch', hrs(A.plSec), kn], ['Giờ chạy', hrs(A.run), kn], ['Tổng dừng', hrs(A.stopSec), kn], ['Tỉ lệ dừng', A.S, kbig(A.S, true)],
    ['HS thời gian (A)', A.A, kbig(A.A)], ['HS tính năng (P)', A.P, kbig(A.P)], ['OEE', A.O, kbig(A.O)]];
  d1.put(kpi.map(function (k, i) { return { v: k[0], s: kl, span: spans[i] }; }), 18);
  d1.put(kpi.map(function (k, i) { return { v: k[1], s: k[2], span: spans[i] }; }), 30);
  d1.blank();
  d1.put([{ v: 'TỔNG HỢP THEO CA', s: sSec }]);
  d1.put(['Ngày', 'Ca', 'Tổ', 'Số máy', 'Shot', 'Sản phẩm', 'SP lỗi', 'KH ca (sp)', 'Đạt KH', 'Kế hoạch (h)', 'Chạy (h)', 'Tổng dừng (h)', 'Tỉ lệ dừng', 'HS thời gian', 'HS tính năng', 'OEE'].map(function (t) { return hd(t); }), 30);
  groupOeeByShift(rows).sort(function (a, b) { return String(a.ShiftStart) < String(b.ShiftStart) ? -1 : String(a.ShiftStart) > String(b.ShiftStart) ? 1 : 0; }).forEach(function (g) {
    d1.put([{ v: fmtD(g.ShiftDate), s: cell(0, 'center') }, { v: g.ShiftName, s: cell(0, 'center') }, { v: g.CrewName || '', s: cell(0, 'center') }, { v: g._rows.length, s: cell(1) }].concat(stat(oeeAggRows(g._rows), false)));
  });
  var mcodes = Object.keys(byM);
  d1.put([{ v: 'TỔNG KỲ', s: cell(0, 'center', true), span: 3 }, { v: mcodes.length, s: cell(1, 'right', true) }].concat(stat(A, true)));
  d1.blank();
  d1.put([{ v: 'TOP 10 LÝ DO DỪNG (cả kỳ)', s: sSec }]);
  d1.put([hd('STT'), hd('Lý do', 3), hd('Nhóm', 2), hd('Số lần'), hd('Phút'), hd('Giờ'), hd('% tổng dừng'), hd('Lũy kế %')], 30);
  var topAll = Object.keys(tot).map(function (k) { return tot[k]; }).sort(function (a, b) { return b.min - a.min; });
  var allMin = topAll.reduce(function (s, x) { return s + x.min; }, 0), cum = 0, tn = 0, tm = 0;
  topAll.slice(0, 10).forEach(function (x, i) {
    cum += x.min; tn += x.n; tm += x.min;
    d1.put([{ v: i + 1, s: cell(0, 'center') }, { v: x.name, s: cell(0), span: 3 }, { v: x.grp, s: cell(0), span: 2 }, { v: x.n, s: cell(1) }, { v: Math.round(x.min), s: cell(1) },
      { v: x.min / 60, s: cell(2) }, { v: allMin > 0 ? x.min / allMin : null, s: cell(3) }, { v: allMin > 0 ? cum / allMin : null, s: cell(3) }]);
  });
  if (topAll.length) d1.put([{ v: 'TỔNG', s: cell(0, 'center', true), span: 6 }, { v: tn, s: cell(1, 'right', true) }, { v: Math.round(tm), s: cell(1, 'right', true) }, { v: tm / 60, s: cell(2, 'right', true) },
    { v: allMin > 0 ? tm / allMin : null, s: cell(3, 'right', true) }, { v: null, s: cell(3, 'right', true) }]);
  d1.blank();
  d1.put([{ v: 'TỔNG HỢP THEO MÁY', s: sSec }]);
  d1.put([hd('Máy'), hd('Kế hoạch (h)'), hd('Chạy (h)'), hd('Tổng dừng (h)'), hd('Tỉ lệ dừng'), hd('HS thời gian'), hd('HS tính năng'), hd('OEE'), hd('Lý do dừng nhiều nhất', 4)], 30);
  mcodes.map(function (c) { return { code: c, a: oeeAggRows(byM[c]) }; }).sort(function (x, y) { return y.a.stopSec - x.a.stopSec; }).forEach(function (m) {
    var mm = mach[m.code] || {}, best = null, a = m.a;
    Object.keys(mm).forEach(function (n) { if (best === null || mm[n] > mm[best]) best = n; });
    d1.put([{ v: m.code, s: cell(0, 'center') }, { v: hrs(a.plSec), s: cell(2) }, { v: hrs(a.run), s: cell(2) }, { v: hrs(a.stopSec), s: cell(2) }, { v: a.S, s: pctC(a.S, true) }, { v: a.A, s: pctC(a.A) },
      { v: a.P, s: pctC(a.P) }, { v: a.O, s: pctC(a.O) }, { v: best === null ? '' : best + ' (' + (Math.round(mm[best] / 6) / 10) + ' h)', s: cell(0), span: 4 }]);
  });
  // ===== Sheet 2: Chi tiết ca - máy =====
  var d2 = xlSheet(), band = [['THÔNG TIN', 6], ['SẢN LƯỢNG', 5], ['THỜI GIAN (giờ)', 7], ['HIỆU SUẤT', 4]];
  if (rcols.length) band.push(['DỪNG THEO LÝ DO (phút)', rcols.length]);
  d2.put(band.map(function (g) { return { v: g[0], s: sBand, span: g[1] }; }), 20);
  d2.put(['Ngày', 'Ca', 'Tổ', 'Máy', 'Khuôn / Sản phẩm', 'Cav', 'Shot', 'Sản phẩm', 'SP lỗi', 'KH ca (sp)', 'Đạt KH', 'Kế hoạch (h)', 'Dừng có KH (h)', 'Chạy (h)', 'Dừng (h)', 'Lỗi (h)', 'Mất KN (h)',
    'Tổng dừng (h)', 'Tỉ lệ dừng', 'HS thời gian', 'HS tính năng', 'OEE'].concat(rcols).map(function (t) { return hd(t); }), 32);
  rows.forEach(function (r) {
    var a = oeeAggRows([r]);
    d2.put([{ v: fmtD(r.ShiftDate), s: cell(0, 'center') }, { v: r.ShiftName, s: cell(0, 'center') }, { v: r.CrewName || '', s: cell(0, 'center') }, { v: r.MachineCode, s: cell(0, 'center') }, { v: r.MoldName || '', s: cell(0) },
      { v: r.Cavity, s: cell(1, 'center') }, { v: a.shots, s: cell(1) }, { v: a.parts, s: cell(1) }, { v: a.rej, s: cell(1) }, { v: a.planQty || null, s: cell(1) }, { v: a.planPct, s: cell(3) },
      { v: hrs(a.plSec), s: cell(2) }, { v: hrs(a.pstop), s: cell(2) }, { v: hrs(a.run), s: cell(2) }, { v: hrs(a.idle), s: cell(2) }, { v: hrs(a.alarm), s: cell(2) }, { v: hrs(a.off), s: cell(2) }, { v: hrs(a.stopSec), s: cell(2) },
      { v: a.S, s: pctC(a.S, true) }, { v: a.A, s: pctC(a.A) }, { v: a.P, s: pctC(a.P) }, { v: a.O, s: pctC(a.O) }]
      .concat(rcols.map(function (n) { return { v: r._rs[n] ? Math.round(r._rs[n]) : null, s: cell(1) }; })));
  });
  d2.put([{ v: 'TỔNG', s: cell(0, 'center', true), span: 6 }, { v: A.shots, s: cell(1, 'right', true) }, { v: A.parts, s: cell(1, 'right', true) }, { v: A.rej, s: cell(1, 'right', true) }, { v: A.planQty || null, s: cell(1, 'right', true) }, { v: A.planPct, s: cell(3, 'right', true) },
    { v: hrs(A.plSec), s: cell(2, 'right', true) }, { v: hrs(A.pstop), s: cell(2, 'right', true) }, { v: hrs(A.run), s: cell(2, 'right', true) }, { v: hrs(A.idle), s: cell(2, 'right', true) }, { v: hrs(A.alarm), s: cell(2, 'right', true) },
    { v: hrs(A.off), s: cell(2, 'right', true) }, { v: hrs(A.stopSec), s: cell(2, 'right', true) }, { v: A.S, s: pctC(A.S, true, true) }, { v: A.A, s: pctC(A.A, false, true) }, { v: A.P, s: pctC(A.P, false, true) }, { v: A.O, s: pctC(A.O, false, true) }]
    .concat(rcols.map(function (n) { return { v: Math.round(tot[n].min), s: cell(1, 'right', true) }; })));
  // ===== Sheet 3: Danh sách dừng =====
  var d3 = xlSheet();
  d3.put(['Ngày ca', 'Ca', 'Máy', 'Khuôn', 'Bắt đầu', 'Kết thúc', 'Thời lượng (phút)', 'Loại', 'Lý do', 'Nhóm lý do', 'Có kế hoạch', 'Người nhập', 'Ghi chú'].map(function (t) { return hd(t); }), 30);
  list.sort(function (a, b) { var x = String(a.e.StartTime), y = String(b.e.StartTime); return x < y ? -1 : x > y ? 1 : 0; }).forEach(function (x) {
    var e = x.e, r = x.row;
    d3.put([{ v: fmtD(r.ShiftDate), s: cell(0, 'center') }, { v: r.ShiftName, s: cell(0, 'center') }, { v: r.MachineCode, s: cell(0, 'center') }, { v: r.MoldName || '', s: cell(0) },
      { v: dt(e.StartTime), s: cell(0, 'center') }, { v: dt(e.EndTime), s: cell(0, 'center') }, { v: Math.round(x.min), s: cell(1) }, { v: x.type, s: cell(0, 'center') }, { v: x.name, s: cell(0) }, { v: x.grp, s: cell(0) },
      { v: x.planned ? 'x' : '', s: cell(0, 'center') }, { v: e.UpdatedBy || '', s: cell(0) }, { v: e.Note || '', s: cell(0) }]);
  });
  var w2 = [12, 10, 8, 8, 22, 6, 9, 10, 8, 11, 9, 11, 11, 10, 10, 9, 10, 11, 10, 11, 11, 9].concat(rcols.map(function () { return 11; }));
  download(makeXlsx('Tổng hợp', d1.rows, [12, 10, 9, 9, 9, 11, 9, 12, 10, 12, 11, 12, 10, 11, 11, 10],
    { plain: true, stylesXml: X.xml(), merges: d1.merges, rowHeights: d1.heights, noFreeze: true, landscape: true,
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

// ------------------------------------------------------------ Tổng quan hệ thống (30/11/2026 – Quản trị)
var SYS_HUB_CARDS = {
  users: { sec: 'Quản lý truy cập & bảo mật', desc: 'Tạo tài khoản, phân vai trò (Quản trị, Kỹ sư, Tổ trưởng, Chỉ xem), khóa tài khoản, cấp quyền dùng VPN và đặt lại mật khẩu.', kw: 'tài khoản nhân viên mật khẩu password role vpn active' },
  access: { sec: 'Quản lý truy cập & bảo mật', desc: 'Bật hoặc tắt từng chức năng trên toàn hệ thống, quy định vai trò nào được xem và được nhập/sửa.', kw: 'quyền xem sửa bật tắt chức năng role' },
  vpn: { sec: 'Quản lý truy cập & bảo mật', desc: 'Cấu hình kết nối VPN (Tailscale) để truy cập MES an toàn từ ngoài công ty qua 4G/Internet và kiểm tra trạng thái kết nối.', kw: 'tailscale 4g từ xa ngoài mạng ip' },
  syscfg: { sec: 'Cấu hình vận hành & giao diện', desc: 'Chỉnh 80 thông số vận hành theo 10 chuyên mục: OEE, lịch nghỉ Chủ nhật, lý do dừng, khuôn, thu thập máy, lưu trữ, ngưỡng màu và bảo mật.', kw: 'cấu hình ngưỡng oee chủ nhật ngày nghỉ collector lưu trữ mật khẩu ip',
    links: [['OEE & hiệu suất', 'OEE & hiệu suất'], ['Lịch nghỉ Chủ nhật', 'Lịch sản xuất & ngày nghỉ'], ['Thu thập máy', 'Thu thập dữ liệu máy'], ['Lưu trữ', 'Lưu trữ dữ liệu'], ['Bảo mật', 'Đăng nhập & bảo mật']] },
  menucfg: { sec: 'Cấu hình vận hành & giao diện', desc: 'Đổi tên, biểu tượng, thứ tự các trang và sắp xếp lại các nhóm menu theo thói quen sử dụng của xưởng.', kw: 'menu tiêu đề icon nhóm giao diện sắp xếp' },
  checksheetcfg: { sec: 'Cấu hình vận hành & giao diện', desc: 'Tạo và chỉnh sửa mẫu check sheet điện tử (theo máy, khuôn, line), nhập/xuất form Excel và xem trước bản in A4/điện thoại.', kw: 'check sheet mẫu phiên bản form excel a4' },
  notify: { sec: 'Giám sát, cảnh báo & dữ liệu', desc: 'Bật/tắt thông báo đẩy, cài đặt ngưỡng cảnh báo dừng lâu, mất kết nối, lỗi máy, khuôn đến hạn PM và giờ yên lặng.', kw: 'push thông báo chuông cảnh báo dừng lâu offline bảo dưỡng khuôn PM giờ yên lặng' },
  comm: { sec: 'Giám sát, cảnh báo & dữ liệu', desc: 'Theo dõi tình trạng kết nối PLC/ping từng máy đúc 24h/7 ngày và sức khỏe máy chủ (CPU, RAM, ổ đĩa, SQL, Web, Collector).', kw: 'truyền thông ping cpu ram ổ đĩa sql collector máy chủ sức khỏe' },
  backup: { sec: 'Giám sát, cảnh báo & dữ liệu', desc: 'Đặt lịch sao lưu DB và ảnh tự động, mã hóa 7z AES-256, đẩy lên NAS / Drive iNET / Email, xem lịch sử và khôi phục thử.', kw: 'sao lưu backup restore khôi phục 7z drive nas email' },
  audit: { sec: 'Giám sát, cảnh báo & dữ liệu', desc: 'Tra cứu toàn bộ lịch sử thao tác người dùng: ai đăng nhập, sửa danh mục, gán lý do dừng, đổi cài đặt lúc nào, từ máy nào.', kw: 'nhật ký log lịch sử thao tác ai làm gì máy tính' },
  upload: { sec: 'Giám sát, cảnh báo & dữ liệu', desc: 'Tải ảnh, file nén (.zip, .7z) và tài liệu từ điện thoại hoặc máy tính lên thư mục trên máy chủ; xem trước ảnh, tải về hoặc xóa.', kw: 'tải file upload nhận file điện thoại ảnh zip tài liệu thư mục' }
};

function pageSysHome(page) {
  var q = h('input', { type: 'search', placeholder: 'Tìm mọi thông tin Hệ thống: chức năng, cài đặt, giá trị, tài khoản, từ khóa… (vd: chủ nhật, vpn, 85%, sao lưu)', style: 'flex:1;min-width:240px' });
  var cnt = h('span', { class: 'hint' });
  var clearBtn = btn('Xóa lọc', function () { q.value = ''; draw(); q.focus(); });
  clearBtn.style.display = 'none';
  var top = h('div', { class: 'bar sysbar' }, [q, cnt, clearBtn]);
  var body = h('div', { class: 'bkbox syshome' });
  page.appendChild(top); page.appendChild(body);

  var sysData = null, userRows = null;
  var alive = true;
  api('GET', '/api/system/settings').then(function (r) { if (alive) { sysData = r; if (q.value.trim()) draw(); } }, function () { });
  api('GET', '/api/users').then(function (r) { if (alive) { userRows = r; if (q.value.trim()) draw(); } }, function () { });

  var sysHub = hubOf('syshome') || HUBS.filter(function (x) { return x.id === 'h_sys'; })[0];
  var sysPages = (sysHub ? hubPages(sysHub) : []).filter(function (p) { return p.id !== 'syshome'; });

  function draw() {
    clear(body);
    var ws = words(q.value);
    clearBtn.style.display = ws.length ? '' : 'none';

    if (!ws.length) {
      cnt.textContent = sysPages.length + ' chức năng quản trị · gõ từ khóa để tìm nhanh trên toàn bộ phân hệ thống';
      var secOrder = ['Quản lý truy cập & bảo mật', 'Cấu hình vận hành & giao diện', 'Giám sát, cảnh báo & dữ liệu', 'Khác'];
      secOrder.forEach(function (secName) {
        var list = sysPages.filter(function (p) {
          var m = SYS_HUB_CARDS[p.id];
          return (m ? m.sec : 'Khác') === secName;
        });
        if (!list.length) return;
        body.appendChild(h('h3', { class: 'syshsec', text: secName }));
        var gridEl = h('div', { class: 'syshgrid' });
        list.forEach(function (p) {
          var m = SYS_HUB_CARDS[p.id] || {};
          var b = badgeEl(p.id);
          var card = h('div', { class: 'syshcard', onclick: function () { location.hash = '#' + p.id; } }, [
            h('div', { class: 'syshcardh' }, [
              h('span', { class: 'syshico' }, tiIcon(p.icon || 'settings')),
              h('div', { class: 'syshcardt' }, [h('b', { text: p.title }), b]),
              tiIcon('chevron-right')
            ]),
            m.desc ? h('div', { class: 'syshdesc', text: m.desc }) : null,
            m.links ? h('div', { class: 'syshlinks' }, m.links.map(function (lk) {
              return h('button', { type: 'button', class: 'syshchip', text: lk[0], onclick: function (e) {
                e.stopPropagation();
                location.hash = '#syscfg?grp=' + encodeURIComponent(lk[1]);
              } });
            })) : null
          ]);
          gridEl.appendChild(card);
        });
        body.appendChild(gridEl);
      });
      return;
    }

    // Chế độ tìm kiếm hợp nhất: Chức năng + Cài đặt hệ thống + Tài khoản người dùng
    var hitPages = sysPages.filter(function (p) {
      var m = SYS_HUB_CARDS[p.id] || {};
      var txt = [p.title, p.short || '', p.id, m.sec || '', m.desc || '', m.kw || ''].join(' ');
      return hasWords(txt, ws);
    });

    var hitSettings = [];
    if (sysData && sysData.defs) {
      sysData.defs.forEach(function (d) {
        var gm = SYS_GRP_META[d.group] || {};
        var cur = sysData.values ? sysData.values[d.key] : d.def;
        var curTxt = d.type === 'bool' ? (cur ? 'đang bật' : 'đang tắt') : (cur === null || cur === undefined ? '' : String(cur));
        var defTxt = d.type === 'bool' ? (d.def ? 'mặc định bật' : 'mặc định tắt') : (d.def === null || d.def === undefined ? '' : String(d.def));
        var u = d.unit || '';
        var txt = [d.label, d.hint || '', d.group, gm.desc || '', d.key, u, d.applies || '', curTxt, curTxt && u ? curTxt + u : '', defTxt, defTxt && u ? defTxt + u : '', SYS_KEY_ALIAS[d.key] || ''].join(' ');
        if (hasWords(txt, ws)) hitSettings.push({ d: d, cur: cur });
      });
    }

    var hitUsers = [];
    if (userRows) {
      userRows.forEach(function (u) {
        var txt = [u.UserName, u.FullName, u.Role, ROLES[u.Role] || '', u.Active ? 'hoạt động' : 'đã khóa', u.VpnAccess ? 'vpn được dùng' : 'không vpn', u.MustChangePassword ? 'chờ đổi mật khẩu' : ''].join(' ');
        if (hasWords(txt, ws)) hitUsers.push(u);
      });
    }

    var total = hitPages.length + hitSettings.length + hitUsers.length;
    cnt.textContent = 'Tìm thấy ' + total + ' kết quả (' + hitPages.length + ' chức năng · ' + hitSettings.length + ' cài đặt · ' + hitUsers.length + ' người dùng)';

    if (!total) {
      body.appendChild(h('div', { class: 'empty' }, [
        h('div', { text: 'Không thấy chức năng, cài đặt hay tài khoản nào khớp "' + q.value.trim() + '".' }),
        btn('Xóa từ khóa tìm kiếm', function () { q.value = ''; draw(); }, 'primary')
      ]));
      return;
    }

    if (hitPages.length) {
      body.appendChild(h('h3', { class: 'syshsec', text: 'Chức năng hệ thống (' + hitPages.length + ')' }));
      var g1 = h('div', { class: 'syshgrid' });
      hitPages.forEach(function (p) {
        var m = SYS_HUB_CARDS[p.id] || {};
        g1.appendChild(h('div', { class: 'syshcard', onclick: function () { location.hash = '#' + p.id; } }, [
          h('div', { class: 'syshcardh' }, [h('span', { class: 'syshico' }, tiIcon(p.icon || 'settings')), h('div', { class: 'syshcardt' }, [h('b', { text: p.title })]), tiIcon('chevron-right')]),
          m.desc ? h('div', { class: 'syshdesc', text: m.desc }) : null
        ]));
      });
      body.appendChild(g1);
    }

    if (hitSettings.length) {
      body.appendChild(h('h3', { class: 'syshsec', text: 'Cài đặt hệ thống (' + hitSettings.length + ')' }));
      var listEl = h('div', { class: 'sysgrp' });
      hitSettings.slice(0, 30).forEach(function (x) {
        var d = x.d;
        var valStr = d.type === 'bool' ? (x.cur ? 'Đang bật' : 'Đang tắt') : (x.cur === null || x.cur === undefined ? '(trống)' : String(x.cur) + (d.unit ? ' ' + d.unit : ''));
        listEl.appendChild(h('div', { class: 'syshres', onclick: function () { location.hash = '#syscfg?q=' + encodeURIComponent(q.value.trim()); } }, [
          h('div', { class: 'sysinfo' }, [
            h('div', { class: 'systitle' }, [
              h('span', { class: 'sysname', text: d.label }),
              h('span', { class: 'sysscope', text: d.group }),
              h('code', { class: 'syskey', text: d.key })
            ]),
            d.hint ? h('div', { class: 'syshint', text: d.hint }) : null
          ]),
          h('div', { class: 'syshval' }, [
            h('b', { text: valStr }),
            d.changed ? h('span', { class: 'syschg', text: '● đã đổi' }) : null,
            tiIcon('chevron-right')
          ])
        ]));
      });
      if (hitSettings.length > 30)
        listEl.appendChild(h('div', { class: 'info' }, [btn('Xem đủ ' + hitSettings.length + ' cài đặt ở trang Cài đặt hệ thống', function () { location.hash = '#syscfg?q=' + encodeURIComponent(q.value.trim()); }, 'primary')]));
      body.appendChild(listEl);
    }

    if (hitUsers.length) {
      body.appendChild(h('h3', { class: 'syshsec', text: 'Tài khoản người dùng (' + hitUsers.length + ')' }));
      var ubox = h('div', { class: 'sysgrp' });
      hitUsers.slice(0, 20).forEach(function (u) {
        ubox.appendChild(h('div', { class: 'syshres', onclick: function () { location.hash = '#users?q=' + encodeURIComponent(u.UserName); } }, [
          h('div', { class: 'sysinfo' }, [
            h('div', { class: 'systitle' }, [
              h('span', { class: 'sysname', text: (u.FullName || u.UserName) + ' (' + u.UserName + ')' }),
              h('span', { class: 'sysscope', text: ROLES[u.Role] || u.Role }),
              u.VpnAccess ? h('span', { class: 'sysscope s-web', text: 'VPN' }) : null,
              !u.Active ? h('span', { class: 'sysscope s-sql', text: 'Đã khóa' }) : null
            ])
          ]),
          tiIcon('chevron-right')
        ]));
      });
      body.appendChild(ubox);
    }
  }

  q.addEventListener('input', draw);
  draw();
  return function () { alive = false; };
}

// ------------------------------------------------------------ Tải file từ điện thoại lên server & OCR tag khuôn (30/11/2026)
function resizeTagImageSrc(src, maxSide, quality) {
  return new Promise(function (resolve, reject) {
    var img = new Image();
    img.onerror = function () { reject(new Error('Không đọc được ảnh hợp lệ.')); };
    img.onload = function () {
      var w = img.naturalWidth || img.width, hh = img.naturalHeight || img.height;
      var scale = Math.min(1, maxSide / Math.max(w, hh));
      var cw = Math.max(1, Math.round(w * scale)), ch = Math.max(1, Math.round(hh * scale));
      var cv = document.createElement('canvas'); cv.width = cw; cv.height = ch;
      var ctx = cv.getContext('2d');
      ctx.fillStyle = '#fff'; ctx.fillRect(0, 0, cw, ch);
      ctx.drawImage(img, 0, 0, cw, ch);
      resolve(cv.toDataURL('image/jpeg', quality || 0.88));
    };
    img.src = src;
  });
}

function resizeTagJpegFile(file, maxSide, quality) {
  return new Promise(function (resolve, reject) {
    var fr = new FileReader();
    fr.onerror = function () { reject(new Error('Không đọc được file ảnh.')); };
    fr.onload = function () { resizeTagImageSrc(fr.result, maxSide, quality).then(resolve, reject); };
    fr.readAsDataURL(file);
  });
}

var SYS_OCR_ENGINES = [
  ['gemini', 'Gemini Vision API (mặc định)'],
  ['claude', 'Claude Vision API (Anthropic)'],
  ['openai_compat', 'AI Vision nội bộ / Ollama / vLLM (offline)'],
  ['local_cmd', 'Script OCR nội bộ trên server (offline)'],
  ['winocr', 'Windows OCR tích hợp sẵn (offline)']
];
var SYS_OCR_MODELS = [
  ['gemini-3.1-flash-lite-preview', 'Gemini 3.1 Flash Lite (nhanh, miễn phí)'],
  ['gemini-3-flash-preview', 'Gemini 3 Flash (chính xác, miễn phí)'],
  ['gemini-3.8-flash', 'Gemini 3.8 Flash'],
  ['claude-sonnet-5-5', 'Claude Sonnet 5.5 (khuyến nghị)'],
  ['claude-haiku-5-5', 'Claude Haiku 5.5 (nhanh)'],
  ['claude-opus-5-5', 'Claude Opus 5.5'],
  ['qwen2.5vl:7b', 'Qwen 2.5 VL 7B (Ollama offline)']
];
var SYS_OCR_MEDIA_RES = [
  ['', 'Mặc định của model'],
  ['low', 'Thấp (low ≈ 280 token/ảnh)'],
  ['medium', 'Trung bình (medium ≈ 560 token/ảnh)'],
  ['high', 'Cao (high ≈ 1120 token/ảnh)']
];
/** Select box có kèm mục "Khác (nhập tay)…" cho các cài đặt như Model OCR. */
function makeComboSelect(options, initVal, placeholder, onChange) {
  var wrap = h('div', { style: 'display:flex;flex-direction:column;gap:4px;width:230px;max-width:100%' });
  var selEl = h('select', { style: 'width:100%' });
  var known = {};
  options.forEach(function (o) {
    known[o[0]] = true;
    selEl.appendChild(h('option', { value: o[0], text: o[1] }));
  });
  selEl.appendChild(h('option', { value: '__other__', text: 'Khác (nhập tay)…' }));
  var customInp = h('input', { type: 'text', placeholder: placeholder || 'Nhập tên khác…', maxlength: 200, style: 'width:100%;display:none' });
  wrap.appendChild(selEl); wrap.appendChild(customInp);
  function setVal(v) {
    var s = v === null || v === undefined ? '' : String(v).trim();
    if (known[s]) { selEl.value = s; customInp.value = ''; customInp.style.display = 'none'; }
    else { selEl.value = '__other__'; customInp.value = s; customInp.style.display = ''; }
  }
  function getVal() { return selEl.value === '__other__' ? customInp.value.trim() : selEl.value; }
  selEl.addEventListener('change', function () {
    customInp.style.display = selEl.value === '__other__' ? '' : 'none';
    if (selEl.value === '__other__') customInp.focus();
    if (onChange) onChange();
  });
  customInp.addEventListener('input', function () { if (onChange) onChange(); });
  setVal(initVal);
  return {
    el: wrap,
    get value() { return getVal(); },
    set value(v) { setVal(v); }
  };
}
var SYS_AGENT_PROVIDERS = [
  ['anthropic', 'Anthropic Claude API (mặc định)'],
  ['gemini', 'Google Gemini API'],
  ['mock', 'Mock (giả lập – không tốn token)']
];
var SYS_AGENT_MODELS = [
  ['claude-haiku-5-5', 'Claude Haiku 5.5 (nhanh, tiết kiệm – Live / Giao ca)'],
  ['claude-sonnet-5-5', 'Claude Sonnet 5.5 (cân bằng)'],
  ['claude-opus-5-5', 'Claude Opus 5.5 (phân tích sâu – Dreaming 02:30)'],
  ['gemini-2.5-flash', 'Gemini 2.5 Flash (nhanh)'],
  ['gemini-2.5-pro', 'Gemini 2.5 Pro (phân tích sâu)'],
  ['gemini-3-flash-preview', 'Gemini 3 Flash Preview']
];
function sysSelectSpec(key) {
  if (key === 'moldOcrEngine') return { kind: 'select', options: SYS_OCR_ENGINES };
  if (key === 'moldOcrMediaRes') return { kind: 'select', options: SYS_OCR_MEDIA_RES };
  if (key === 'moldOcrModel') return { kind: 'combo', options: SYS_OCR_MODELS, placeholder: 'VD: gemini-3.1-flash-lite-preview / claude-sonnet-5-5' };
  if (key === 'agentProvider') return { kind: 'select', options: SYS_AGENT_PROVIDERS };
  if (key === 'agentModelLive' || key === 'agentModelHandover' || key === 'agentModelDreaming') {
    return { kind: 'combo', options: SYS_AGENT_MODELS, placeholder: 'VD: claude-haiku-5-5 / claude-opus-5-5' };
  }
  if (key === 'dtShortReason') {
    var rs = [['', '(Không tự gán)']].concat((state.lookups.reasons || []).map(function (r) {
      return [r.id, r.name + ' (' + r.id + ')'];
    }));
    return { kind: 'select', options: rs };
  }
  if (key === 'dtStickyReasons') {
    return { kind: 'multi', options: (state.lookups.reasons || []).map(function (r) { return [r.id, r.name.replace(/ \(có kế hoạch\)$/, '')]; }) };
  }
  return null;
}

function openMoldOcrCfgDialog(onSaved) {
  api('GET', '/api/molds/ocr-config').then(function (cfg) {
    var ov, engSel = h('select', null, (cfg.engines || []).map(function (e) {
      return h('option', { value: e.id, text: e.name, selected: e.id === cfg.engine });
    }));
    var modelCombo = makeComboSelect(SYS_OCR_MODELS, cfg.model || '', 'VD: claude-sonnet-5-5 / qwen2.5vl:7b');
    var epInp = h('input', { type: 'text', value: cfg.endpoint || '', placeholder: 'Để trống = mặc định Gemini / Claude; hoặc URL Ollama / lệnh local_cmd' });
    engSel.addEventListener('change', function () {
      var eng = engSel.value, m = modelCombo.value.trim();
      if (eng === 'claude' && (!m || /^gemini-/i.test(m))) modelCombo.value = 'claude-sonnet-5-5';
      else if (eng === 'gemini' && (!m || /^claude-/i.test(m))) modelCombo.value = 'gemini-3.1-flash-lite-preview';
    });
    var errBox = h('div', { class: 'err' }); errBox.style.display = 'none';
    function showErr(e) { errBox.textContent = e.message || String(e); errBox.style.display = 'block'; }
    var keys = (cfg.keys || []).map(function (k, i) { return { k: k, i: i }; }).sort(function (a, b) {
      return (b.k.paid ? 1 : 0) - (a.k.paid ? 1 : 0) || a.i - b.i;
    }).map(function (x) { return x.k; }), usage = cfg.usage || null, uRows = (usage && usage.rows) || [];
    var keyItems = keys.length ? keys.map(function (k) {
      var kRows = uRows.filter(function (r) { return r.keyId === k.id; });
      var sum = kRows.map(function (r) {
        return r.model + ' ' + r.used + (k.paid ? ' lượt' : '/' + usage.limit) + (r.out ? ' hết' : '') + (r.cool ? ' nghỉ' : '');
      }).join(' · ');
      if (k.paid && sum) sum += ' · ≈ $' + Number(kRows[0].spend || 0).toFixed(3);
      var cb = cfg.isAdmin ? h('input', { type: 'checkbox', checked: !!k.paid, onchange: function () {
        var next = cb.checked;
        cb.disabled = true; errBox.style.display = 'none';
        api('POST', '/api/molds/ocr-key', { paidKeyId: k.id, paid: next }).then(function () {
          toast(next ? 'Đã đánh dấu key trả phí.' : 'Đã chuyển key về miễn phí.');
          ov.remove(); openMoldOcrCfgDialog(onSaved);
        }, function (e) { cb.disabled = false; cb.checked = !next; showErr(e); });
      } }) : null;
      var prov = k.provider === 'claude' ? 'Claude' : 'Gemini';
      return h('div', { style: 'display:flex;flex-wrap:wrap;gap:6px;align-items:center' }, [
        h('b', { text: k.label || '' }),
        h('span', { class: 'hint', text: k.tail || '' }),
        h('span', { class: 'badge', style: k.provider === 'claude' ? 'background:#7c3aed' : 'background:#2563eb', text: prov }),
        h('span', { class: 'badge', style: k.paid ? 'background:var(--run)' : 'background:var(--off)', text: k.paid ? 'Trả phí' : 'Miễn phí' }),
        sum ? h('span', { class: 'hint', text: sum }) : null,
        cfg.isAdmin ? h('label', { class: 'hint' }, [cb, ' Đã bật thanh toán']) : null,
        cfg.isAdmin ? btn('Xóa', function () {
          if (!confirmBox('Xóa API key ' + (k.label || '') + ' ' + (k.tail || '') + '?')) return;
          errBox.style.display = 'none';
          api('POST', '/api/molds/ocr-key', { removeKeyId: k.id }).then(function () {
            toast('Đã xóa API key.'); ov.remove(); openMoldOcrCfgDialog(onSaved);
          }, showErr);
        }, 'danger') : null
      ]);
    }) : [h('div', { class: 'hint', text: 'Chưa có API key lưu trên web.' })];
    if (cfg.hasEnvClaudeKey) {
      var hasDbClaude = keys.some(function (k) { return k.provider === 'claude'; });
      var envRows = uRows.filter(function (r) { return r.keyId === 'env_claude'; });
      var envSum = envRows.map(function (r) { return r.model + ' ' + r.used + ' lượt'; }).join(' · ');
      if (envRows.length && envRows[0].spend) envSum += ' · ≈ $' + Number(envRows[0].spend).toFixed(3);
      keyItems.push(h('div', { style: 'display:flex;flex-wrap:wrap;gap:6px;align-items:center' }, [
        h('b', { text: 'Key server (MES_AGENT)' }),
        h('span', { class: 'hint', text: cfg.envClaudeTail || '' }),
        h('span', { class: 'badge', style: 'background:#7c3aed', text: 'Claude' }),
        h('span', { class: 'hint', text: (hasDbClaude ? 'Dự phòng từ biến môi trường' : 'Tự dùng khi chọn Claude') + (envSum ? ' · ' + envSum : '') })
      ]));
    }
    if (cfg.isAdmin) {
      var labelInp = h('input', { type: 'text', placeholder: 'Tên key (VD: Claude 1)', maxlength: 40, style: 'width:150px' });
      var newKeyInp = h('input', { type: 'password', placeholder: 'Dán API key Gemini hoặc Claude (sk-ant-...)', autocomplete: 'off', style: 'flex:1;min-width:140px' });
      var addBtn = btn('Thêm key', function () {
        var kv = newKeyInp.value.trim();
        if (!kv) return;
        addBtn.disabled = true; errBox.style.display = 'none';
        api('POST', '/api/molds/ocr-key', { addKey: kv, keyLabel: labelInp.value.trim() }).then(function () {
          toast('Đã thêm API key.'); ov.remove(); openMoldOcrCfgDialog(onSaved);
        }, function (e) { addBtn.disabled = false; showErr(e); });
      }, 'primary');
      keyItems.push(h('div', { style: 'display:flex;flex-wrap:wrap;gap:6px;align-items:center' }, [labelInp, newKeyInp, addBtn]));
    }
    if (usage) keyItems.push(h('div', { class: 'hint', text: 'Hạn mức: ' + usage.limit + ' lượt/ngày mỗi key × model · chuyển khi còn ' + usage.reserve + ' · tính lại lúc ' + usage.resetAt }));
    if (usage && usage.spendMonth !== undefined) {
      var spendTxt = 'Chi phí key trả phí tháng ' + (usage.month || '') + ': ≈ $' + Number(usage.spendMonth).toFixed(3) +
        (usage.budget > 0 ? ' / trần $' + usage.budget : '') +
        ' · hôm nay ≈ $' + Number(usage.spendDay || 0).toFixed(3) +
        ' · ' + num(usage.tokIn || 0) + ' + ' + num(usage.tokOut || 0) + ' token' +
        (usage.overBudget ? ' · ĐÃ CHẠM TRẦN – đang dùng key miễn phí' : '');
      keyItems.push(h('div', { class: 'hint', style: usage.overBudget ? 'color:var(--alarm);font-weight:600' : '', text: spendTxt }));
    }
    var saveBtn = btn('Lưu cài đặt OCR', function () {
      saveBtn.disabled = true; errBox.style.display = 'none';
      api('POST', '/api/molds/ocr-key', { engine: engSel.value, model: modelCombo.value.trim(), endpoint: epInp.value.trim() }).then(function (res) {
        toast('Đã lưu cài đặt OCR tag khuôn.');
        ov.remove();
        if (onSaved) onSaved(res);
      }, function (e) { saveBtn.disabled = false; showErr(e); });
    }, 'primary');
    ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) ov.remove(); } },
      h('div', { class: 'dialog ocrdlg' }, [
        h('h3', { text: 'Cài đặt bộ đọc ảnh tag khuôn (OCR)' }),
        h('div', { class: 'body' }, [
          h('div', { class: 'row' }, [h('label', { text: 'Bộ OCR' }), engSel]),
          h('div', { class: 'row' }, [h('label', { text: 'Model' }), modelCombo.el]),
          h('div', { class: 'row' }, [h('label', { text: 'Địa chỉ API / lệnh nội bộ' }), epInp]),
          h('div', { class: 'row' }, [h('label', { text: 'API key' }), h('div', { style: 'display:flex;flex-direction:column;gap:6px' }, keyItems)]),
          errBox
        ]),
        h('div', { class: 'foot' }, [btn('Đóng', function () { ov.remove(); }), saveBtn])
      ]));
    document.body.appendChild(ov);
  }, fail);
}

function openMoldTagDialog(opts) {
  opts = opts || {};
  var ov, photoData = '', scanning = false, moldRows = opts.rows || [];
  var camInp = h('input', { type: 'file', accept: 'image/*', capture: 'environment', style: 'display:none' });
  var fileInp = h('input', { type: 'file', accept: 'image/*', style: 'display:none' });
  var engSel = h('select', { class: 'tageng' });
  var scanSt = h('span', { class: 'hint' });
  var modeBadge = h('div', { class: 'tagmode new', text: 'Thêm khuôn mới' });
  var targetSel = h('select', { class: 'tagtarget' });
  var imgPrev = h('img', { class: 'tagprev', alt: 'Ảnh tag khuôn', onclick: function () {
    if (!photoData) return;
    var z = h('div', { class: 'overlay', onclick: function () { z.remove(); } }, h('div', { class: 'photoview' }, [h('img', { src: photoData }), h('div', { class: 'hint', text: 'Bấm để đóng' })]));
    document.body.appendChild(z);
  } });
  imgPrev.style.display = 'none';

  function rebuildTargets(selId) {
    clear(targetSel);
    targetSel.appendChild(h('option', { value: '', text: '(Thêm khuôn mới)' }));
    moldRows.forEach(function (r) {
      var lb = (r.Code || '') + (r.AssetCode ? ' · ' + r.AssetCode : '') + (r.ProductName ? ' · ' + r.ProductName : '');
      targetSel.appendChild(h('option', { value: String(r.MoldId), text: lb, selected: selId && String(r.MoldId) === String(selId) }));
    });
  }
  rebuildTargets(null);
  if (!opts.rows) {
    api('GET', '/api/catalog/mold').then(function (m) {
      moldRows = (m && m.rows) || [];
      rebuildTargets(targetSel.value || null);
    }, function () { });
  }

  var F = {
    Model: h('input', { type: 'text', placeholder: 'VD: SM-A186B' }),
    Item: h('input', { type: 'text', placeholder: 'VD: CASE REAR' }),
    MoldNo: h('input', { type: 'text', placeholder: 'VD: 16' }),
    Code: h('input', { type: 'text', placeholder: 'Trống = tự tạo Model-Item#Số' }),
    AssetCode: h('input', { type: 'text', placeholder: 'VD: J47419' }),
    ProductName: h('input', { type: 'text', placeholder: 'VD: SAMKWANG' }),
    Cavity: numInput('int', { value: '1' }),
    StdCycleSec: numInput('num', { value: '20' }),
    MadeDate: h('input', { type: 'text', placeholder: 'VD: 2026/11' }),
    WeightKg: numInput('num', { placeholder: 'VD: 936.0' }),
    SizeMm: h('input', { type: 'text', placeholder: 'VD: 400.0 x 550.0 x 575.2' }),
    PartCode: h('input', { type: 'text', placeholder: 'VD: GH61-22733A016' }),
    MaintIntervalShots: numInput('int', { placeholder: 'Trống = mặc định' }),
    Active: h('input', { type: 'checkbox', checked: true }),
    NoCounter: h('input', { type: 'checkbox' })
  };

  function fillFromRow(r, parsed) {
    var p = parsed || {};
    function pick(k, def) {
      if (p[k] !== undefined && p[k] !== null && p[k] !== '') return String(p[k]);
      if (r && r[k] !== undefined && r[k] !== null && r[k] !== '') return String(r[k]);
      return def !== undefined ? String(def) : '';
    }
    F.Model.value = pick('Model', '');
    F.Item.value = pick('Item', '');
    F.MoldNo.value = pick('MoldNo', '');
    F.Code.value = r && r.Code ? String(r.Code) : (p.Code || '');
    F.AssetCode.value = pick('AssetCode', '');
    F.ProductName.value = (r && r.ProductName) ? String(r.ProductName) : F.ProductName.value;
    F.Cavity.value = pick('Cavity', '1');
    F.StdCycleSec.value = (r && r.StdCycleSec) ? String(r.StdCycleSec) : (F.StdCycleSec.value || '20');
    F.MadeDate.value = pick('MadeDate', '');
    F.WeightKg.value = pick('WeightKg', '');
    F.SizeMm.value = pick('SizeMm', '');
    F.PartCode.value = pick('PartCode', '');
    F.MaintIntervalShots.value = (r && r.MaintIntervalShots) ? String(r.MaintIntervalShots) : '';
    F.Active.checked = r ? !!r.Active : true;
    F.NoCounter.checked = r ? !!r.NoCounter : false;
  }

  function updMode(matchedBy) {
    var id = targetSel.value;
    if (id) {
      var r = moldRows.filter(function (x) { return String(x.MoldId) === id; })[0];
      modeBadge.className = 'tagmode upd';
      modeBadge.textContent = 'Cập nhật khuôn sẵn có: ' + (r ? r.Code : ('#' + id)) + (matchedBy ? ' (khớp ' + matchedBy + ')' : '');
      saveBtn.textContent = 'Cập nhật khuôn';
    } else {
      modeBadge.className = 'tagmode new';
      modeBadge.textContent = 'Thêm khuôn mới';
      saveBtn.textContent = 'Thêm khuôn mới';
    }
  }

  var lastParsed = null;
  targetSel.onchange = function () {
    var id = targetSel.value;
    var r = id ? moldRows.filter(function (x) { return String(x.MoldId) === id; })[0] : null;
    fillFromRow(r, lastParsed);
    updMode(null);
  };

  var rescanBtn = btn('Đọc lại', function () { if (photoData) runScan(); });
  rescanBtn.disabled = true;
  var errBox = h('div', { class: 'err' }); errBox.style.display = 'none';

  function runScan() {
    if (!photoData || scanning) return;
    scanning = true; rescanBtn.disabled = true; errBox.style.display = 'none';
    scanSt.textContent = 'Đang đọc ảnh tag khuôn…';
    api('POST', '/api/molds/tag-scan', { photo: photoData, engine: engSel.value || null }).then(function (res) {
      scanning = false; rescanBtn.disabled = false;
      lastParsed = res.parsed || {};
      if (res.matched && res.matched.MoldId) {
        if (!moldRows.some(function (x) { return x.MoldId === res.matched.MoldId; })) moldRows.unshift(res.matched);
        rebuildTargets(res.matched.MoldId);
        fillFromRow(res.matched, lastParsed);
        updMode(res.matchedBy);
      } else {
        rebuildTargets(null);
        fillFromRow(null, lastParsed);
        updMode(null);
      }
      scanSt.textContent = 'Đã đọc xong (' + res.engine + ')';
    }, function (e) {
      scanning = false; rescanBtn.disabled = false;
      scanSt.textContent = '';
      errBox.textContent = e.message || String(e); errBox.style.display = 'block';
    });
  }

  function handlePickFile(inp) {
    var f = inp.files && inp.files[0]; inp.value = '';
    if (!f) return;
    scanSt.textContent = 'Đang xử lý ảnh…'; errBox.style.display = 'none';
    resizeTagJpegFile(f, 1400, 0.88).then(function (dataUrl) {
      photoData = dataUrl;
      imgPrev.src = dataUrl; imgPrev.style.display = 'block';
      rescanBtn.disabled = false;
      runScan();
    }, function (e) {
      scanSt.textContent = '';
      errBox.textContent = e.message || String(e); errBox.style.display = 'block';
    });
  }
  camInp.onchange = function () { handlePickFile(camInp); };
  fileInp.onchange = function () { handlePickFile(fileInp); };

  var saveBtn = btn('Thêm khuôn mới', function () {
    saveBtn.disabled = true; errBox.style.display = 'none';
    var vals = {
      Model: F.Model.value.trim(), Item: F.Item.value.trim(), MoldNo: F.MoldNo.value.trim(),
      Code: F.Code.value.trim(), AssetCode: F.AssetCode.value.trim(), ProductName: F.ProductName.value.trim(),
      Cavity: F.Cavity.value.trim(), StdCycleSec: F.StdCycleSec.value.trim(),
      MadeDate: F.MadeDate.value.trim(), WeightKg: F.WeightKg.value.trim(),
      SizeMm: F.SizeMm.value.trim(), PartCode: F.PartCode.value.trim(),
      MaintIntervalShots: F.MaintIntervalShots.value.trim(),
      Active: F.Active.checked, NoCounter: F.NoCounter.checked
    };
    api('POST', '/api/molds/tag-save', {
      moldId: targetSel.value ? parseInt(targetSel.value, 10) : null,
      values: vals,
      photo: photoData
    }).then(function (r) {
      toast(r.mode === 'update' ? ('Đã cập nhật khuôn ' + r.code) : ('Đã thêm khuôn ' + r.code));
      ov.remove();
      if (opts.onSaved) opts.onSaved(r);
      else api('GET', '/api/lookups').then(function (l) { state.lookups = l; }, function () { });
    }, function (e) {
      saveBtn.disabled = false;
      errBox.textContent = e.message || String(e); errBox.style.display = 'block';
    });
  }, 'primary');

  function fCell(lbl, el) { return h('div', { class: 'tagf' }, [h('label', { text: lbl }), el]); }

  ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) ov.remove(); } },
    h('div', { class: 'dialog wide moldtagdlg' }, [
      h('h3', { text: 'Thêm / cập nhật khuôn từ ảnh tag' }),
      h('div', { class: 'body tagbody' }, [
        h('div', { class: 'bar tagbar' }, [
          btn('Chụp ảnh (Camera)', function () { camInp.click(); }, 'primary'),
          btn('Chọn ảnh có sẵn', function () { fileInp.click(); }),
          camInp, fileInp, engSel, rescanBtn, scanSt
        ]),
        h('div', { class: 'tagtop' }, [
          imgPrev,
          h('div', { class: 'tagmeta' }, [
            modeBadge,
            h('div', { class: 'tagf' }, [h('label', { text: 'Đối tượng lưu' }), targetSel])
          ])
        ]),
        errBox,
        h('div', { class: 'taggrid' }, [
          fCell('Model *', F.Model),
          fCell('Item (Part Name) *', F.Item),
          fCell('Số # khuôn *', F.MoldNo),
          fCell('Mã khuôn', F.Code),
          fCell('Mã tài sản (Asset No.)', F.AssetCode),
          fCell('Khách hàng', F.ProductName),
          fCell('Số cavity *', F.Cavity),
          fCell('Chu kỳ chuẩn (s) *', F.StdCycleSec),
          fCell('Ngày chế tạo (Y/M)', F.MadeDate),
          fCell('Trọng lượng (kg)', F.WeightKg),
          fCell('Kích thước (mm)', F.SizeMm),
          fCell('Code No.', F.PartCode),
          fCell('Chu kỳ PM (shot)', F.MaintIntervalShots),
          h('div', { class: 'tagchks' }, [
            h('label', { class: 'chk' }, [F.Active, h('span', { text: 'Đang dùng' })]),
            h('label', { class: 'chk' }, [F.NoCounter, h('span', { text: 'Không có bộ đếm shot' })])
          ])
        ])
      ]),
      h('div', { class: 'foot' }, [btn('Đóng', function () { ov.remove(); }), saveBtn])
    ]));
  document.body.appendChild(ov);

  api('GET', '/api/molds/ocr-config').then(function (cfg) {
    clear(engSel);
    (cfg.engines || []).forEach(function (e) {
      engSel.appendChild(h('option', { value: e.id, text: e.name, selected: e.id === cfg.engine }));
    });
    if (opts.photoUrl) {
      scanSt.textContent = 'Đang nạp ảnh từ server…';
      resizeTagImageSrc(opts.photoUrl, 1400, 0.88).then(function (dataUrl) {
        photoData = dataUrl;
        imgPrev.src = dataUrl; imgPrev.style.display = 'block';
        rescanBtn.disabled = false;
        runScan();
      }, function (e) {
        scanSt.textContent = '';
        errBox.textContent = e.message || String(e); errBox.style.display = 'block';
      });
    }
  }, function () { });
}

function pageUpload(page) {
  var out = h('div', { class: 'upbox' });
  var fileInp = h('input', { type: 'file', multiple: true, style: 'display:none' });
  var pickBtn = h('button', { type: 'button', class: 'btn primary', onclick: function () { fileInp.click(); } }, [
    tiIcon('cloud-upload'), h('span', { text: 'Chọn file tải lên' })
  ]);
  var info = h('span', { class: 'hint upinfo' });
  var refBtn = btn('Làm mới', load);
  var drop = h('div', {
    class: 'updrop', tabindex: 0,
    onclick: function () { fileInp.click(); },
    onkeydown: function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); fileInp.click(); } }
  }, [tiIcon('cloud-upload'), h('span', { text: 'Kéo thả hoặc bấm để chọn nhiều file (ảnh, .zip, .7z, .pdf…)' })]);
  var qBox = h('div', { class: 'upqueue' }); qBox.style.display = 'none';
  page.appendChild(out);
  var F = navSearchPage(out, {
    placeholder: 'Tìm tên file, đuôi file…', unit: 'file',
    tools: [pickBtn, fileInp, refBtn, info],
    chips: ['jpg', 'zip', 'pdf', 'xlsx'],
    before: [drop, qBox],
    groups: function () { return [{ id: 'img', label: 'Ảnh', icon: 'photo' }, { id: 'zip', label: 'File nén', icon: 'file-zip' }, { id: 'doc', label: 'Tài liệu', icon: 'file-text' }, { id: 'other', label: 'Khác', icon: 'file' }]; },
    groupOf: upKind,
    text: function (f) { return f.name + ' ' + f.ext + ' ' + fmtDT(f.at); },
    draw: function (rows, box) { drawTable(rows, box); }
  });

  var alive = true, data = null, queue = [], busy = false, activeXhr = null;

  function fmtBytes(b) {
    if (b < 1024) return b + ' B';
    if (b < 1048576) return (b / 1024).toFixed(1) + ' KB';
    if (b < 1073741824) return (b / 1048576).toFixed(1) + ' MB';
    return (b / 1073741824).toFixed(2) + ' GB';
  }
  function fileUrl(name, view) {
    return '/api/upload/file?name=' + encodeURIComponent(name) + (view ? '&view=1' : '');
  }
  function showImg(name) {
    var ov = h('div', { class: 'overlay', onclick: function () { ov.remove(); } },
      h('div', { class: 'photoview' }, [
        h('img', { src: fileUrl(name, true), alt: name }),
        h('div', { class: 'hint', text: name + ' · Bấm để đóng' })
      ]));
    document.body.appendChild(ov);
  }
  function renderQueue() {
    clear(qBox);
    if (!queue.length) { qBox.style.display = 'none'; return; }
    qBox.style.display = 'flex';
    if (!busy) {
      qBox.appendChild(h('div', { class: 'upqhead' }, [
        h('span', { class: 'hint', text: 'Kết quả tải lên (' + queue.filter(function (x) { return x.state === 'ok'; }).length + '/' + queue.length + ')' }),
        btn('Ẩn', function () { queue = []; renderQueue(); })
      ]));
    }
    queue.forEach(function (it) {
      var stText = it.state === 'ok'
        ? ('Đã lưu: ' + it.savedName)
        : it.state === 'err' ? it.err
        : it.state === 'run' ? (it.pct + '% (' + fmtBytes(it.loaded) + ' / ' + fmtBytes(it.file.size) + ')')
        : ('Đang chờ (' + fmtBytes(it.file.size) + ')');
      qBox.appendChild(h('div', { class: 'upitem ' + it.state }, [
        h('div', { class: 'upitop' }, [
          h('b', { text: it.file.name }),
          h('span', { class: 'upst', text: stText })
        ]),
        h('div', { class: 'upbar' }, h('i', { style: 'width:' + (it.state === 'ok' ? 100 : it.pct) + '%' }))
      ]));
    });
  }
  function uploadOne(it) {
    return new Promise(function (resolve) {
      if (data && data.maxMB && it.file.size > data.maxMB * 1048576) {
        it.state = 'err'; it.err = 'Vượt quá giới hạn ' + data.maxMB + ' MB/file.'; renderQueue(); resolve(); return;
      }
      it.state = 'run'; it.pct = 0; renderQueue();
      var xhr = new XMLHttpRequest();
      activeXhr = xhr;
      xhr.open('POST', '/api/upload/file?name=' + encodeURIComponent(it.file.name), true);
      xhr.withCredentials = true;
      xhr.setRequestHeader('X-MES', '1');
      xhr.setRequestHeader('Content-Type', 'application/octet-stream');
      xhr.upload.onprogress = function (e) {
        if (!alive || !e.lengthComputable) return;
        it.pct = Math.min(99, Math.round(e.loaded * 100 / e.total));
        it.loaded = e.loaded;
        renderQueue();
      };
      xhr.onload = function () {
        activeXhr = null;
        var res = {};
        try { res = JSON.parse(xhr.responseText || '{}'); } catch (ex) { res = {}; }
        if (xhr.status >= 200 && xhr.status < 300) {
          it.state = 'ok'; it.pct = 100; it.savedName = res.name || it.file.name;
        } else {
          it.state = 'err'; it.err = res.err || res.error || ('Lỗi HTTP ' + xhr.status);
        }
        if (alive) renderQueue();
        resolve();
      };
      xhr.onerror = function () {
        activeXhr = null; it.state = 'err'; it.err = 'Mất kết nối mạng khi đang tải.';
        if (alive) renderQueue(); resolve();
      };
      xhr.onabort = function () {
        activeXhr = null; it.state = 'err'; it.err = 'Đã hủy tải.';
        if (alive) renderQueue(); resolve();
      };
      xhr.send(it.file);
    });
  }
  function enqueue(fileList) {
    if (!fileList || !fileList.length) return;
    if (!busy) queue = [];
    for (var i = 0; i < fileList.length; i++) {
      queue.push({ file: fileList[i], state: 'wait', pct: 0, loaded: 0, err: '', savedName: '' });
    }
    renderQueue();
    if (!busy) pump();
  }
  function pump() {
    busy = true;
    var ok = 0, err = 0;
    (function next() {
      if (!alive) { busy = false; return; }
      var item = null;
      for (var i = 0; i < queue.length; i++) {
        if (queue[i].state === 'wait') { item = queue[i]; break; }
      }
      if (!item) {
        busy = false;
        queue.forEach(function (x) { if (x.state === 'ok') ok++; else if (x.state === 'err') err++; });
        if (ok) { toast('Đã tải lên ' + ok + ' file' + (err ? ' (' + err + ' file lỗi)' : ''), !!err); load(); }
        else if (err) { toast('Tải file thất bại (' + err + ' file)', true); }
        renderQueue();
        return;
      }
      uploadOne(item).then(next);
    })();
  }
  function delFile(name) {
    if (!confirmBox('Xóa file "' + name + '" khỏi thư mục trên server?')) return;
    api('DELETE', '/api/upload/file?name=' + encodeURIComponent(name)).then(function () {
      if (!alive) return;
      toast('Đã xóa ' + name);
      load();
    }, fail);
  }
  function upKind(f) {
    var e = (f.ext || '').toLowerCase();
    if (f.isImg) return 'img';
    if (['.zip', '.7z', '.rar'].indexOf(e) >= 0) return 'zip';
    if (['.pdf', '.xlsx', '.xls', '.xlsm', '.docx', '.doc', '.csv', '.txt'].indexOf(e) >= 0) return 'doc';
    return 'other';
  }
  function drawTable(rows, box) {
    if (!rows.length) { box.appendChild(h('div', { class: 'empty', text: 'Chưa có file nào trong thư mục' })); return; }
    var wrap = h('div', { class: 'tablewrap upwrap' });
    var tb = h('tbody');
    rows.forEach(function (f) {
      var preview = f.isImg
        ? h('img', { class: 'upthumb', src: fileUrl(f.name, true), alt: f.name, loading: 'lazy', onclick: function () { showImg(f.name); } })
        : h('span', { class: 'upext', text: (f.ext ? f.ext.slice(1) : 'FILE').toUpperCase() });
      var nameEl = f.isImg
        ? h('button', { type: 'button', class: 'upnamelink', text: f.name, onclick: function () { showImg(f.name); } })
        : h('a', { class: 'upnamelink', href: fileUrl(f.name, false), download: f.name, text: f.name });
      var acts = h('div', { class: 'upacts' }, [
        f.isImg ? btn('Xem', function () { showImg(f.name); }) : null,
        h('a', { class: 'btn', href: fileUrl(f.name, false), download: f.name, text: 'Tải về' }),
        btn('Xóa', function () { delFile(f.name); }, 'danger')
      ]);
      tb.appendChild(h('tr', null, [
        h('td', { class: 'upthumbcell' }, preview),
        h('td', { class: 'upnamecell' }, [nameEl, h('div', { class: 'upmobmeta', text: fmtBytes(f.size) + ' · ' + fmtDT(f.at) })]),
        h('td', { class: 'num upcol-hide' }, fmtBytes(f.size)),
        h('td', { class: 'num upcol-hide' }, fmtDT(f.at)),
        h('td', { class: 'upactscell' }, acts)
      ]));
    });
    wrap.appendChild(h('table', null, [
      h('thead', null, h('tr', null, [
        h('th', { text: 'Xem' }),
        h('th', { text: 'Tên file' }),
        h('th', { class: 'num', text: 'Dung lượng' }),
        h('th', { class: 'num', text: 'Thời gian' }),
        h('th', { text: 'Thao tác' })
      ])),
      tb
    ]));
    var ths = wrap.querySelectorAll('thead th');
    if (ths.length >= 4) { ths[2].classList.add('upcol-hide'); ths[3].classList.add('upcol-hide'); }
    box.appendChild(wrap);
  }
  function load() {
    api('GET', '/api/upload/files').then(function (r) {
      if (!alive) return;
      data = r;
      var files = data.files || [];
      info.textContent = data.dir + ' · ' + files.length + ' file (' + fmtBytes(data.totalBytes || 0) + ') · Tối đa ' + data.maxMB + ' MB/file';
      F.setRows(files);
    }, function (e) {
      if (!alive) return;
      fail(e);
    });
  }

  drop.addEventListener('dragover', function (e) { e.preventDefault(); drop.classList.add('over'); });
  drop.addEventListener('dragleave', function () { drop.classList.remove('over'); });
  drop.addEventListener('drop', function (e) {
    e.preventDefault();
    drop.classList.remove('over');
    if (e.dataTransfer && e.dataTransfer.files) enqueue(e.dataTransfer.files);
  });
  fileInp.addEventListener('change', function () {
    enqueue(fileInp.files);
    fileInp.value = '';
  });
  load();
  return function () {
    alive = false;
    if (activeXhr) try { activeXhr.abort(); } catch (e) { }
  };
}

// ------------------------------------------------------------ Người dùng, Nhật ký
/** Khung trang kiểu Cài đặt hệ thống (30/11/2026): tìm kiếm + chip nhanh + cột mục trái có số đếm + khung phải. */
function navSearchPage(page, o) {
  var rows = [], grps = [], activeGrp = '', navBtns = {};
  var q = h('input', { type: 'search', value: o.q0 || '', placeholder: o.placeholder || '', style: 'width:300px;max-width:100%' });
  if (o.noSearch) q.style.display = 'none';
  var afterQ = (o.afterQ || []).filter(Boolean);
  var qEl = afterQ.length ? h('div', { class: 'sysqwrap' }, [q].concat(afterQ)) : q;
  var cnt = h('span', { class: 'hint' });
  var top = h('div', { class: 'bar sysbar' }, (o.tools || []).filter(Boolean).concat([qEl, cnt]));
  var chipsBar = h('div', { class: 'sysqchips' });
  var nav = h('div', { class: 'sysnav' }), box = h('div', { class: 'bkbox syscfg', style: 'display:flex;flex-direction:column;min-height:0' });
  page.appendChild(top); if ((o.chips || []).length) page.appendChild(chipsBar); (o.before || []).forEach(function (e) { if (e) page.appendChild(e); }); page.appendChild(h('div', { class: 'syslayout' }, [nav, box]));
  (o.chips || []).forEach(function (lbl) {
    var kids = o.chipCounts ? [h('span', { text: lbl }), h('span', { class: 'navcount syshcnt' })] : lbl;
    chipsBar.appendChild(h('button', { type: 'button', class: 'syshchip', 'data-lbl': lbl, onclick: function () {
      q.value = fold(q.value.trim()) === fold(lbl) ? '' : lbl;
      if (q.value) activeGrp = '';
      redraw();
    } }, kids));
  });
  q.addEventListener('input', function () {
    if (activeGrp && q.value.trim()) {
      var ws = words(q.value);
      if (!rows.some(function (r) { return o.groupOf(r) === activeGrp && hasWords(o.text(r), ws); })) activeGrp = '';
    }
    redraw();
  });
  function navBtn(id, label, icon) {
    var nEl = h('span', { class: 'sysnavn' });
    var b = h('button', { type: 'button', onclick: function () { activeGrp = id; redraw(); box.scrollTop = 0; } }, [tiIcon(icon), h('span', { class: 'sysnavt', text: label }), nEl]);
    nav.appendChild(b); navBtns[id] = { btn: b, nEl: nEl };
  }
  function buildNav() {
    clear(nav); navBtns = {}; grps = o.groups(rows) || [];
    if (activeGrp && !grps.some(function (g) { return g.id === activeGrp; })) activeGrp = '';
    navBtn('', 'Tất cả mục', 'layout-list');
    grps.forEach(function (g) { navBtn(g.id, g.label, g.icon || 'folder'); });
  }
  function redraw() {
    var ws = words(q.value), match = {}, total = {}, vis = [], nMatch = 0;
    rows.forEach(function (r) {
      var g = o.groupOf(r), ok = !ws.length || hasWords(o.text(r), ws);
      total[g] = (total[g] || 0) + 1;
      if (ok) { match[g] = (match[g] || 0) + 1; nMatch++; if (!activeGrp || g === activeGrp) vis.push(r); }
    });
    Object.keys(navBtns).forEach(function (id) {
      var nb = navBtns[id], t = id ? (total[id] || 0) : rows.length, m = id ? (match[id] || 0) : nMatch;
      nb.nEl.textContent = ws.length ? m + '/' + t : String(t);
      nb.btn.classList.toggle('on', activeGrp === id);
      nb.btn.classList.toggle('dim', ws.length > 0 && m === 0);
    });
    var rowTexts = o.chipCounts && chipsBar.children.length ? rows.map(function (r) { return fold(o.text(r)); }) : null;
    [].forEach.call(chipsBar.children, function (c) {
      var lbl = c.getAttribute('data-lbl') || '';
      c.classList.toggle('on', fold(q.value.trim()) === fold(lbl));
      if (rowTexts) {
        var fl = fold(lbl), n = 0, i;
        for (i = 0; i < rowTexts.length; i++) if (rowTexts[i].indexOf(fl) >= 0) n++;
        var sp = c.querySelector('.syshcnt');
        if (sp) { sp.textContent = n > 99 ? '99+' : String(n); sp.style.display = n ? '' : 'none'; }
      }
    });
    cnt.textContent = (ws.length || activeGrp) ? vis.length + ' / ' + rows.length + ' ' + (o.unit || '') : rows.length + ' ' + (o.unit || '');
    clear(box);
    if (!vis.length && rows.length) box.appendChild(h('div', { class: 'empty' }, [h('div', { text: 'Không có mục nào khớp bộ lọc hiện tại.' }), btn('Hiện tất cả', function () { q.value = ''; activeGrp = ''; redraw(); }, 'primary')]));
    else o.draw(vis, box);
  }
  return { q: q, box: box, setRows: function (r) { rows = r || []; buildNav(); redraw(); }, redraw: redraw };
}
/** Khung trang biểu mẫu kiểu Cài đặt hệ thống (30/11/2026): cột trái = các phần, tìm kiếm lọc từng dòng. sec = {id, label, icon, el, items:[{els:[…], text()}]}. */
function sectionNav(page, o) {
  var st = o.st || { q: '', grp: '' }, secs = [], navBtns = {};
  var q = h('input', { type: 'search', value: st.q || '', placeholder: o.placeholder || 'Tìm mọi thông tin trên trang…', style: 'width:300px;max-width:100%' });
  var cnt = h('span', { class: 'hint' });
  var top = h('div', { class: 'bar sysbar' }, (o.tools || []).filter(Boolean).concat([q, cnt]));
  var chipsBar = h('div', { class: 'sysqchips' });
  var nav = h('div', { class: 'sysnav' }), box = h('div', { class: 'bkbox syscfg', style: 'display:flex;flex-direction:column;min-height:0' });
  page.appendChild(top); if ((o.chips || []).length) page.appendChild(chipsBar); (o.before || []).forEach(function (e) { if (e) page.appendChild(e); }); page.appendChild(h('div', { class: 'syslayout' }, [nav, box]));
  (o.chips || []).forEach(function (lbl) { chipsBar.appendChild(h('button', { type: 'button', class: 'syshchip', text: lbl, onclick: function () { q.value = fold(q.value.trim()) === fold(lbl) ? '' : lbl; if (q.value) st.grp = ''; redraw(); } })); });
  q.addEventListener('input', function () { redraw(); });
  function navBtn(id, label, icon) { var nEl = h('span', { class: 'sysnavn' }); var b = h('button', { type: 'button', onclick: function () { st.grp = id; redraw(); box.scrollTop = 0; } }, [tiIcon(icon), h('span', { class: 'sysnavt', text: label }), nEl]); nav.appendChild(b); navBtns[id] = { btn: b, nEl: nEl }; }
  var emptyEl = h('div', { class: 'empty', style: 'display:none' }, [h('div', { text: 'Không có mục nào khớp bộ lọc hiện tại.' }), btn('Hiện tất cả', function () { q.value = ''; st.grp = ''; redraw(); }, 'primary')]);
  function setSections(list) {
    secs = list || []; clear(nav); clear(box); navBtns = {};
    if (st.grp && !secs.some(function (s) { return s.id === st.grp; })) st.grp = '';
    navBtn('', 'Tất cả mục', 'layout-list');
    secs.forEach(function (s) { navBtn(s.id, s.label, s.icon || 'settings'); box.appendChild(s.el); });
    box.appendChild(emptyEl); redraw();
  }
  function redraw() {
    st.q = q.value; var ws = words(q.value), tot = 0, mat = 0, vis = 0;
    secs.forEach(function (s) {
      var m = 0, t = s.items.length;
      s.items.forEach(function (it) { var ok = !ws.length || hasWords(it.text(), ws); if (ok) m++; (it.els || []).forEach(function (e) { e.style.display = ok ? '' : 'none'; }); });
      var show = (!st.grp || st.grp === s.id) && (m > 0 || (!ws.length && t === 0));
      s.el.style.display = show ? '' : 'none';
      if (show) vis += m;
      tot += t; mat += m;
      var nb = navBtns[s.id]; nb.nEl.textContent = ws.length ? m + '/' + t : String(t); nb.btn.classList.toggle('on', st.grp === s.id); nb.btn.classList.toggle('dim', ws.length > 0 && m === 0);
    });
    var all = navBtns['']; if (all) { all.nEl.textContent = ws.length ? mat + '/' + tot : String(tot); all.btn.classList.toggle('on', !st.grp); }
    [].forEach.call(chipsBar.children, function (c) { c.classList.toggle('on', fold(q.value.trim()) === fold(c.textContent)); });
    cnt.textContent = (ws.length || st.grp) ? vis + ' / ' + tot + ' ' + (o.unit || 'mục') : tot + ' ' + (o.unit || 'mục');
    emptyEl.style.display = vis || !tot ? 'none' : '';
  }
  return { q: q, box: box, setSections: setSections, redraw: redraw };
}
/** Tách 1 biểu mẫu .bkform (h3.bksec + cặp label / .bkrow) thành các phần cho sectionNav. icons: {tên phần: icon}. */
function bkFormSections(form, icons) {
  var out = [], cur = null, kids = [].slice.call(form.children), pend = null;
  function inputsText(el) {
    return [].map.call(el.querySelectorAll('input,select,textarea'), function (i) {
      if (i.type === 'password') return '';
      var v = i.type === 'checkbox' ? (i.checked ? 'bật' : 'tắt') : (i.value || '');
      var opt = i.tagName === 'SELECT' && i.selectedOptions && i.selectedOptions[0] ? ' ' + i.selectedOptions[0].text : '';
      return (i.placeholder || '') + ' ' + v + opt;
    }).join(' ');
  }
  function newSec(label) {
    cur = { id: 's' + out.length, label: label, icon: (icons || {})[label] || 'settings', el: h('div', { class: 'bkform sysgrp' }), items: [] };
    out.push(cur);
  }
  function addItem(els) {
    var e2 = els.slice(), lbl = cur.label;
    cur.items.push({ els: e2, text: function () { return lbl + ' ' + e2.map(function (e) { return e.textContent + ' ' + inputsText(e); }).join(' '); } });
  }
  kids.forEach(function (k) {
    if (k.tagName === 'H3' && k.classList.contains('bksec')) { newSec(k.textContent); cur.el.appendChild(k); return; }
    if (!cur) newSec('Chung');
    cur.el.appendChild(k);
    if (k.tagName === 'LABEL' && !k.classList.contains('chk')) { pend = k; return; }
    if (pend) { addItem([pend, k]); pend = null; } else addItem([k]);
  });
  if (pend) addItem([pend]);
  return out;
}
function pageUsers(page, params) {
  var roleOpts = Object.keys(ROLES).map(function (k) { return { id: k, name: ROLES[k] + ' (' + k + ')' }; });
  function isSelf(r) { return !!(state.user && r && String(r.UserName || '').toLowerCase() === String(state.user.userName || '').toLowerCase()); }
  function edit(u) {
    dialog(u ? 'Sửa người dùng' : 'Thêm người dùng', [
      { name: 'userName', label: 'Tên đăng nhập', value: u ? u.UserName : '' }, { name: 'fullName', label: 'Họ tên', value: u ? u.FullName : '' },
      { name: 'role', label: 'Vai trò', type: 'select', options: roleOpts, value: u ? u.Role : 'Viewer' }, { name: 'active', label: 'Đang hoạt động', type: 'bool', value: u ? u.Active : true },
      { name: 'vpn', label: 'Cho dùng VPN (truy cập từ ngoài mạng công ty, 4G)', type: 'bool', value: u ? !!u.VpnAccess : false,
        note: 'Cần cài Tailscale trên điện thoại. Không tick = chỉ vào được khi ở trong mạng công ty. Quản trị (Hệ thống → Cài đặt hệ thống → Đăng nhập & bảo mật) có thể tắt giới hạn này.' },
      { name: 'password', label: u ? 'Đặt lại mật khẩu' : 'Mật khẩu tạm', type: 'text',
        note: u ? 'Để trống nếu không đặt lại. Nếu đặt lại, người dùng phải đổi mật khẩu khi đăng nhập.' : 'Người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.' }],
      function (v) {
        v.userName = String(v.userName || '').trim();
        if (!v.userName) return Promise.reject(new Error('Nhập tên đăng nhập.'));
        v.userId = u ? u.UserId : null;
        return api('POST', '/api/users', v).then(function (res) {
          if (res && res.selfRenamed && state.user) state.user.userName = res.userName;
          toast('Đã lưu.'); load();
        });
      });
  }
  function delUser(r, b) {
    confirmDlg('Xóa tài khoản "' + r.UserName + '"' + (r.FullName ? ' (' + r.FullName + ')' : '') + '? Lịch sử thao tác cũ vẫn được giữ lại.', { title: 'Xóa người dùng', okText: 'Xóa' })
      .then(function (ok) {
        if (!ok) return;
        setBusy(b, true, 'Đang xóa…');
        api('DELETE', '/api/users/' + r.UserId).then(function () {
          toast('Đã xóa tài khoản ' + r.UserName + '.');
          load();
        }, function (e) { setBusy(b, false); fail(e); });
      });
  }
  function delBtn(r) {
    if (isSelf(r)) return null;
    var b = btn('Xóa', function (e) { if (e && e.stopPropagation) e.stopPropagation(); delUser(r, b); }, 'danger sm', 'trash');
    return b;
  }
  var cols = [{ key: 'UserName', label: 'Tên đăng nhập' }, { key: 'FullName', label: 'Họ tên' }, { key: 'Role', label: 'Vai trò', fmt: function (v) { return ROLES[v] || v; } },
    { key: 'Active', label: 'Trạng thái', fmt: function (v, r) { return v ? (r.MustChangePassword ? 'Hoạt động (chờ đổi mật khẩu)' : 'Hoạt động') : 'Đã khóa'; } },
    { key: 'VpnAccess', label: 'VPN', fmt: function (v) { return v ? 'Được dùng' : '–'; } },
    { key: 'CreatedAt', label: 'Tạo lúc', fmt: fmtDT }, { key: 'LastLogin', label: 'Đăng nhập gần nhất', fmt: fmtDT }];
  var F = navSearchPage(page, { placeholder: 'Tìm tên đăng nhập, họ tên, vai trò, VPN, trạng thái…', q0: params && params.q, unit: 'tài khoản',
    tools: [btn('Thêm người dùng', function () { edit(null); }, 'primary', 'user-plus')],
    chips: ['Đã khóa', 'Chờ đổi mật khẩu', 'VPN', 'Chưa đăng nhập'],
    groups: function () { return [{ id: 'Admin', label: 'Quản trị', icon: 'shield-lock' }, { id: 'Engineer', label: 'Kỹ thuật', icon: 'tool' }, { id: 'Supervisor', label: 'Tổ trưởng', icon: 'user-check' }, { id: 'Office', label: 'Văn phòng', icon: 'clipboard-list' }, { id: 'Viewer', label: 'Chỉ xem', icon: 'eye' }]; },
    groupOf: function (r) { return r.Role; },
    text: function (r) { return [r.UserName, r.FullName, r.Role, ROLES[r.Role] || '', r.Active ? 'hoạt động' : 'đã khóa', r.MustChangePassword ? 'chờ đổi mật khẩu' : '', r.VpnAccess ? 'vpn được dùng' : ''].join(' ') + (r.LastLogin ? '' : ' chưa đăng nhập'); },
    draw: function (rows, box) {
      var mob = window.matchMedia && matchMedia('(max-width: 760px)').matches;
      if (!mob) {
        var dcols = cols.concat([{ key: 'UserId', label: '', fmt: function (v, r) { return delBtn(r) || ''; } }]);
        box.appendChild(grid(rows, dcols, { onRow: edit, sortId: 'users' }));
        return;
      }
      var mcols = cols.concat([{ key: 'UserId', label: '', fmt: function (v, r) {
        return h('div', { style: 'display:flex;gap:6px;flex-wrap:wrap' }, [btn('Sửa', function () { edit(r); }, 'sm', 'pencil'), delBtn(r)]);
      } }]);
      box.appendChild(grid(rows, mcols, {
        sortId: 'users',
        mobile: function (r) {
          var sub = [r.UserName, ROLES[r.Role] || r.Role, r.VpnAccess ? 'VPN' : '', r.LastLogin ? fmtDT(r.LastLogin).slice(0, 16) : 'chưa đăng nhập'].filter(Boolean).join(' · ');
          var bdg = !r.Active ? h('span', { class: 'badge', style: 'background:var(--alarm)', text: 'Đã khóa' })
            : r.MustChangePassword ? h('span', { class: 'badge', style: 'background:var(--idle)', text: 'Chờ đổi MK' }) : null;
          return mline(r.FullName || r.UserName, sub, bdg);
        }
      }));
    } });
  function load() { api('GET', '/api/users').then(function (rows) { F.setRows(rows); }, fail); }
  load();
}

// ------------------------------------------------------------ Phân quyền & bật/tắt chức năng (Quản trị)
function pageAccess(page) {
  var RO = ['Viewer', 'Office', 'Supervisor', 'Engineer'], rows = [], allUsers = [], dirty = false;
  function has(a, r) { return (a || []).indexOf(r) >= 0; }
  function setRole(a, r, on) { var i = a.indexOf(r); if (on && i < 0) a.push(r); if (!on && i >= 0) a.splice(i, 1); }
  function uLabel(uName) {
    var f = allUsers.filter(function (x) { return x.UserName.toLowerCase() === String(uName).toLowerCase(); })[0];
    return f && f.FullName ? (f.FullName + ' (' + f.UserName + ')') : uName;
  }
  function cb(on, fn, dis) { return h('input', { type: 'checkbox', checked: on, disabled: dis, onchange: function (e) { dirty = true; fn(e.target.checked); F.redraw(); } }); }
  function pickUsersDlg(p) {
    var ov, uq = h('input', { type: 'search', placeholder: 'Tìm tên đăng nhập hoặc họ tên…', style: 'width:100%;box-sizing:border-box;margin-bottom:8px' });
    var listEl = h('div', { class: 'acc-ulist' });
    var vSet = (p.viewUsers || []).slice(), cSet = (p.createUsers || p.editUsers || []).slice(), eSet = (p.editUsers || []).slice();
    function renderList() {
      clear(listEl);
      var ws = words(uq.value);
      var us = ws.length ? allUsers.filter(function (u) { return hasWords(u.UserName + ' ' + (u.FullName || '') + ' ' + (ROLES[u.Role] || u.Role), ws); }) : allUsers;
      if (!us.length) { listEl.appendChild(h('div', { class: 'empty', text: 'Không tìm thấy người dùng phù hợp' })); return; }
      us.forEach(function (u) {
        var inV = has(vSet, u.UserName), inC = has(cSet, u.UserName), inE = has(eSet, u.UserName);
        var cV, cC, cE;
        cV = h('input', { type: 'checkbox', checked: inV, onchange: function () {
          setRole(vSet, u.UserName, cV.checked);
          if (!cV.checked) { setRole(cSet, u.UserName, false); setRole(eSet, u.UserName, false); if (cC) cC.checked = false; if (cE) cE.checked = false; }
        } });
        cC = p.hasEdit ? h('input', { type: 'checkbox', checked: inC, onchange: function () {
          setRole(cSet, u.UserName, cC.checked);
          if (cC.checked) { setRole(vSet, u.UserName, true); cV.checked = true; }
          else { setRole(eSet, u.UserName, false); if (cE) cE.checked = false; }
        } }) : null;
        cE = p.hasEdit ? h('input', { type: 'checkbox', checked: inE, onchange: function () {
          setRole(eSet, u.UserName, cE.checked);
          if (cE.checked) { setRole(cSet, u.UserName, true); setRole(vSet, u.UserName, true); cC.checked = true; cV.checked = true; }
        } }) : null;
        listEl.appendChild(h('div', { class: 'acc-urow' }, [
          h('div', { class: 'acc-uinfo' }, [h('b', { text: u.FullName || u.UserName }), h('span', { class: 'hint', text: u.UserName + ' · ' + (ROLES[u.Role] || u.Role) })]),
          h('div', { class: 'acc-uchks' }, [
            h('label', { class: 'chk' }, [cV, h('span', { text: 'Xem' })]),
            p.hasEdit ? h('label', { class: 'chk' }, [cC, h('span', { text: 'Nhập' })]) : null,
            p.hasEdit ? h('label', { class: 'chk' }, [cE, h('span', { text: 'Sửa / xóa' })]) : null
          ])
        ]));
      });
    }
    uq.addEventListener('input', renderList);
    renderList();
    ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) ov.remove(); } },
      h('div', { class: 'dialog ocrdlg' }, [
        h('h3', { text: 'Cấp quyền theo người dùng – ' + p.title }),
        h('div', { class: 'body' }, [uq, listEl]),
        h('div', { class: 'foot' }, [
          btn('Hủy', function () { ov.remove(); }),
          btn('Áp dụng', function () {
            p.viewUsers = vSet; p.createUsers = cSet; p.editUsers = eSet; dirty = true; ov.remove(); F.redraw();
          }, 'primary')
        ])
      ]));
    document.body.appendChild(ov);
  }
  function drawTable(vis, box) {
    var t = h('table', { class: 'grid access' }), r1 = h('tr'), r2 = h('tr'), body = h('tbody');
    r1.appendChild(h('th', { rowspan: 2, text: 'Chức năng' })); r1.appendChild(h('th', { rowspan: 2, text: 'Bật' }));
    r1.appendChild(h('th', { colspan: RO.length, text: 'Được xem' }));
    r1.appendChild(h('th', { colspan: RO.length, text: 'Được nhập' }));
    r1.appendChild(h('th', { colspan: RO.length, text: 'Được sửa / xóa' }));
    r1.appendChild(h('th', { rowspan: 2, text: 'Cấp riêng theo người dùng' }));
    r1.appendChild(h('th', { rowspan: 2, text: 'Nhập / sửa gồm' }));
    [0, 1, 2].forEach(function () { RO.forEach(function (r) { r2.appendChild(h('th', { text: ROLES[r] })); }); });
    vis.forEach(function (p) {
      p.create = p.create || (p.edit ? p.edit.slice() : []);
      p.viewUsers = p.viewUsers || []; p.createUsers = p.createUsers || (p.editUsers ? p.editUsers.slice() : []); p.editUsers = p.editUsers || [];
      var tr = h('tr', { class: p.on ? '' : 'off' });
      tr.appendChild(h('td', { text: p.title })); tr.appendChild(h('td', null, cb(p.on, function (v) { p.on = v; })));
      RO.forEach(function (r) {
        tr.appendChild(h('td', null, cb(has(p.view, r), function (v) {
          setRole(p.view, r, v);
          if (!v) { setRole(p.create, r, false); setRole(p.edit, r, false); }
        }, !p.on)));
      });
      RO.forEach(function (r) {
        tr.appendChild(h('td', null, p.hasEdit ? cb(has(p.create, r), function (v) {
          setRole(p.create, r, v);
          if (v) setRole(p.view, r, true); else setRole(p.edit, r, false);
        }, !p.on) : h('span', { class: 'hint', text: '–' })));
      });
      RO.forEach(function (r) {
        tr.appendChild(h('td', null, p.hasEdit ? cb(has(p.edit, r), function (v) {
          setRole(p.edit, r, v);
          if (v) { setRole(p.create, r, true); setRole(p.view, r, true); }
        }, !p.on) : h('span', { class: 'hint', text: '–' })));
      });
      var chips = [];
      p.viewUsers.forEach(function (u) {
        var isE = has(p.editUsers, u), isC = has(p.createUsers, u);
        var lbl = isE ? ' (Xem + Nhập + Sửa/Xóa)' : isC ? ' (Xem + Nhập)' : ' (Chỉ xem)';
        var ic = isE ? '✎ ' : isC ? '+ ' : '👁 ';
        chips.push(h('span', { class: 'acc-chip' + (isE || isC ? ' edit' : ''), title: uLabel(u) + lbl, text: ic + u }));
      });
      var bPick = btn('+ Người', function () { pickUsersDlg(p); }); bPick.disabled = !p.on;
      tr.appendChild(h('td', { class: 'wrap' }, h('div', { class: 'acc-ucell' }, chips.concat([bPick]))));
      tr.appendChild(h('td', { class: 'wrap hint', text: p.hasEdit ? p.editNote || '' : 'chỉ xem' }));
      body.appendChild(tr);
    });
    t.appendChild(h('thead', null, [r1, r2])); t.appendChild(body);
    box.appendChild(h('div', { class: 'tablewrap acc-t' }, t));
    box.appendChild(drawCards(vis));
  }
  /** Điện thoại (≤ 760px, 30/11/2026): mỗi chức năng 1 thẻ – ô tích có ghi tên vai trò (bảng nhiều cột không đọc được trên màn hẹp). */
  function drawCards(vis) {
    var wrap = h('div', { class: 'acc-m' });
    function roleChecks(label, mode, p) {
      if (mode !== 'view' && !p.hasEdit) return h('div', { class: 'acc-mrow' }, [h('span', { class: 'acc-ml', text: label }), h('span', { class: 'hint', text: 'Không áp dụng (chức năng chỉ để xem)' })]);
      var arr = mode === 'edit' ? p.edit : mode === 'create' ? p.create : p.view;
      return h('div', { class: 'acc-mrow' }, [h('span', { class: 'acc-ml', text: label })].concat(RO.map(function (r) {
        var on = has(arr, r);
        return h('label', { class: 'chk acc-mchk' }, [cb(on, function (v) {
          if (mode === 'edit') { setRole(p.edit, r, v); if (v) { setRole(p.create, r, true); setRole(p.view, r, true); } }
          else if (mode === 'create') { setRole(p.create, r, v); if (v) setRole(p.view, r, true); else setRole(p.edit, r, false); }
          else { setRole(p.view, r, v); if (!v) { setRole(p.create, r, false); setRole(p.edit, r, false); } }
        }, !p.on), h('span', { text: ROLES[r] })]);
      })));
    }
    vis.forEach(function (p) {
      p.create = p.create || (p.edit ? p.edit.slice() : []);
      p.viewUsers = p.viewUsers || []; p.createUsers = p.createUsers || (p.editUsers ? p.editUsers.slice() : []); p.editUsers = p.editUsers || [];
      var chips = p.viewUsers.map(function (u) {
        var isE = has(p.editUsers, u), isC = has(p.createUsers, u);
        return h('span', { class: 'acc-chip' + (isE || isC ? ' edit' : ''), title: uLabel(u), text: (isE ? '✎ ' : isC ? '+ ' : '👁 ') + u });
      });
      var bPick = btn('+ Người', function () { pickUsersDlg(p); }); bPick.disabled = !p.on;
      wrap.appendChild(h('div', { class: 'mcard acc-card' + (p.on ? '' : ' off') }, [
        h('div', { class: 'acc-mhead' }, [h('b', { text: p.title }), h('label', { class: 'chk' }, [cb(p.on, function (v) { p.on = v; }), h('span', { text: p.on ? 'Bật' : 'Tắt' })])]),
        roleChecks('Xem', 'view', p), roleChecks('Nhập', 'create', p), roleChecks('Sửa / xóa', 'edit', p),
        p.hasEdit && p.editNote ? h('div', { class: 'hint', text: 'Nhập / sửa gồm: ' + p.editNote }) : null,
        h('div', { class: 'acc-mrow' }, [h('span', { class: 'acc-ml', text: 'Cấp riêng' }), h('div', { class: 'acc-ucell' }, chips.concat([bPick]))])
      ]));
    });
    return wrap;
  }
  function hubOf(p) { for (var i = 0; i < HUBS.length; i++) if (HUBS[i].pages.indexOf(p.id) >= 0) return HUBS[i].id; return '_khac'; }
  function accText(p) { var vu = p.viewUsers || [], eu = p.editUsers || []; return [p.title, p.id, p.on ? 'bật đang dùng' : 'tắt đang ẩn đang tắt', p.editNote || 'chỉ xem', vu.concat(eu).map(uLabel).join(' '), vu.length ? 'cấp riêng' : '', p.view.map(function (r) { return ROLES[r] || r; }).join(' '), (p.create || []).map(function (r) { return ROLES[r] || r; }).join(' '), p.edit.map(function (r) { return ROLES[r] || r; }).join(' ')].join(' '); }
  var F = navSearchPage(page, { placeholder: 'Tìm chức năng, vai trò, tên người dùng, mô tả…', unit: 'chức năng',
    tools: [
      btn('Lưu phân quyền', function () { save({ pages: rows.map(function (p) { return { id: p.id, on: p.on, view: p.view, create: p.create || p.edit, edit: p.edit, viewUsers: p.viewUsers || [], createUsers: p.createUsers || p.editUsers || [], editUsers: p.editUsers || [] }; }) }, 'Đã lưu.'); }, 'primary'),
      btn('Hủy thay đổi', function () { if (!dirty || confirmBox('Bỏ các thay đổi chưa lưu?')) load(); }),
      btn('Trả về mặc định', function () { if (confirmBox('Trả mọi chức năng về quyền mặc định và bật lại tất cả?')) save({ reset: true }, 'Đã trả về mặc định.'); })
    ],
    chips: ['Đang tắt', 'Cấp riêng'],
    groups: function (rs) { var used = {}; rs.forEach(function (p) { used[hubOf(p)] = 1; }); var g = HUBS.filter(function (x) { return used[x.id]; }).map(function (x) { return { id: x.id, label: x.title, icon: x.icon }; }); if (used._khac) g.push({ id: '_khac', label: 'Khác', icon: 'dots' }); return g; },
    groupOf: hubOf, text: accText, draw: drawTable });
  function load() { api('GET', '/api/access').then(function (r) { rows = r.pages; allUsers = r.users || []; dirty = false; F.setRows(rows); }, fail); }
  function save(body, msg) {
    api('POST', '/api/access', body).then(function () { toast(msg + ' Đang tải lại menu…'); setTimeout(function () { location.reload(); }, 800); }, fail);
  }
  load();
  return function () { };
}

function pageAudit(page) {
  var from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }), lastVisible = [];
  var cols = [{ key: 'Ts', label: 'Thời gian', fmt: fmtDT }, { key: 'UserName', label: 'Người dùng' }, { key: 'Computer', label: 'Máy tính' }, { key: 'Action', label: 'Thao tác' }, { key: 'Detail', label: 'Chi tiết', wrap: true }];
  var F = navSearchPage(page, { placeholder: 'Tìm người dùng, máy tính, thao tác, chi tiết…', unit: 'dòng',
    tools: [].concat(field('Từ ngày', from), [btn('Tải', load, 'primary', 'refresh'), btn('CSV', function () { exportCsv('NhatKyThaoTac', lastVisible, cols); }, '', 'file-spreadsheet')]),
    chips: ['Đăng nhập', 'Thất bại', 'Phân quyền', 'Cài đặt', 'Xóa'],
    groups: function (rows) { var c = {}, ids = []; rows.forEach(function (r) { var a = r.Action || '(trống)'; if (!c[a]) { c[a] = 0; ids.push(a); } c[a]++; }); ids.sort(function (x, y) { return c[y] - c[x]; }); return ids.map(function (a) { return { id: a, label: a, icon: 'history' }; }); },
    groupOf: function (r) { return r.Action || '(trống)'; },
    text: function (r) { return [fmtDT(r.Ts), r.UserName, r.Computer, r.Action, r.Detail].join(' '); },
    draw: function (rows, box) { lastVisible = rows; box.appendChild(grid(rows, cols, { sortId: 'audit' })); } });
  function load() { api('GET', '/api/audit?' + qs({ from: from.value + 'T00:00' })).then(function (rows) { F.setRows(rows); }, fail); }
  load();
}

// ------------------------------------------------------------ VPN truy cập từ ngoài (27/11/2026 – Quản trị)
function pageVpn(page) {
  var head = h('div', { class: 'commcards' }), box = h('div', { class: 'bkbox', style: 'display:flex;flex-direction:column' }), S = null, busy = false, result = null, vst = { q: '', grp: '' };
  page.appendChild(head); page.appendChild(box);
  function load() { return api('GET', '/api/vpn').then(function (r) { S = r; draw(); }, fail); }
  function stateInfo(st) {
    if (!st.installed) return ['Chưa cài', 'bad'];
    if (!st.ok) return ['Dịch vụ không chạy', 'bad'];
    return { Running: ['Đã kết nối', 'good'], NeedsLogin: ['Chưa đăng nhập', 'warn'], Stopped: ['Đã ngắt', 'warn'], Starting: ['Đang khởi động', 'warn'] }[st.state] || [st.state || '?', 'warn'];
  }
  function drawHead() {
    clear(head); var st = S.status, si = stateInfo(st);
    head.appendChild(commStat('Trạng thái VPN', si[0], si[1], st.error || ''));
    head.appendChild(commStat('Địa chỉ VPN của server', st.ip || '–', st.ip ? 'good' : '', st.dns || ''));
    head.appendChild(commStat('Mạng VPN', st.tailnet || '–', ''));
    head.appendChild(commStat('Thiết bị khác trực tuyến', st.ok ? st.peersOnline + ' / ' + st.peers.length : '–', st.ok && st.peersOnline > 0 ? 'good' : 'warn'));
    head.appendChild(commStat('Tài khoản MES được dùng VPN', S.restrict ? String(S.vpnUsers) : 'không giới hạn', S.restrict && !S.vpnUsers ? 'bad' : '', S.restrict ? 'Người dùng → ô "Cho dùng VPN"' : 'Giới hạn đang tắt (Cài đặt hệ thống)'));
  }
  function run(label, path, body, ok) {
    if (busy) return; busy = true; toast(label + '…');
    api('POST', path, body || {}).then(function (r) { busy = false; if (r && r.cfg) S = r.status ? { cfg: r.cfg, status: r.status, types: S.types, restrict: S.restrict, vpnUsers: S.vpnUsers } : S; ok && ok(r); draw(); }, function (e) { busy = false; fail(e); draw(); });
  }
  function draw() {
    if (!S) return; drawHead(); clear(box);
    var c = S.cfg, st = S.status, f = h('div', { class: 'bkform' });
    function row(label, el, hint) { f.appendChild(h('label', { text: label })); f.appendChild(h('div', { class: 'bkrow' }, [el].concat(hint ? [h('small', { class: 'hint', text: hint })] : []))); }
    function sec(t) { f.appendChild(h('h3', { class: 'bksec', text: t })); }
    sec('Loại VPN và tài khoản');
    var type = sel(S.types, c.type); row('Loại VPN', type, 'Hiện hỗ trợ Tailscale: server và điện thoại cùng đăng nhập 1 tài khoản, không phải mở cổng router.');
    var acc = h('input', { type: 'text', value: c.account || '', placeholder: 'vd. mes@kbtech.biz', style: 'width:300px;max-width:100%' }); row('Tài khoản', acc, 'Email đăng nhập Tailscale (ghi để nhớ, không dùng để đăng nhập).');
    var key = h('input', { type: 'password', value: '', placeholder: c.hasKey ? 'đã lưu ●●●● – nhập để đổi' : 'tskey-auth-…', autocomplete: 'new-password', style: 'width:300px;max-width:100%' });
    row('Khoá xác thực', key, 'Tạo ở trang Tailscale → Settings → Keys → Generate auth key (nên chọn Reusable, không hết hạn sớm). Lưu mã hoá trên server. Để trống = đăng nhập bằng link (không cần mật khẩu).');
    var clr = h('input', { type: 'checkbox' }); if (c.hasKey) row('', h('label', { class: 'chk' }, [clr, ' Xoá khoá đã lưu']));
    var note = h('input', { type: 'text', value: c.note || '', placeholder: 'ghi chú', style: 'width:300px;max-width:100%' }); row('Ghi chú', note);
    var tools = [];
    tools.push(btn('Lưu cài đặt', function () {
      run('Đang lưu', '/api/vpn/settings', { type: type.value, account: acc.value.trim(), authKey: key.value.trim(), clearKey: clr.checked ? 'true' : 'false', note: note.value.trim() }, function () { toast('Đã lưu.'); load(); });
    }, 'primary'));
    tools.push(btn(st.state === 'Running' ? 'Kết nối lại' : 'Kết nối', function () {
      run('Đang kết nối VPN (tối đa ~30 giây)', '/api/vpn/connect', {}, function (r) {
        result = null;
        if (r.loginUrl) { result = { url: r.loginUrl }; toast('Cần đăng nhập: mở link bên dưới.'); } else toast('Đã kết nối VPN.');
        load();
      });
    }));
    tools.push(btn('Thử kết nối', function () { run('Đang kiểm tra', '/api/vpn/test', {}, function (r) { result = { checks: r.checks, ok: r.ok }; toast(r.ok ? 'Mọi mục đạt.' : 'Có mục chưa đạt – xem bảng bên dưới.', !r.ok); }); }));
    tools.push(btn('Ngắt VPN', function () { if (confirmBox('Ngắt VPN? Điện thoại đang vào bằng 4G sẽ mất kết nối tới MES.')) run('Đang ngắt', '/api/vpn/disconnect', {}, function () { result = null; toast('Đã ngắt VPN.'); }); }));
    tools.push(btn('Đăng xuất tài khoản VPN', function () { if (confirmBox('Đăng xuất tài khoản VPN khỏi server? Muốn dùng lại phải đăng nhập (khoá xác thực hoặc link).')) run('Đang đăng xuất', '/api/vpn/logout', {}, function () { result = null; toast('Đã đăng xuất.'); }); }));
    var chk = h('div', { class: 'sysgrp' }, [h('h3', { class: 'bksec', text: 'Kết quả kiểm tra' })]);
    var loginUrl = result && result.url || (st.state === 'NeedsLogin' && st.authUrl ? st.authUrl : null);
    if (loginUrl) chk.appendChild(h('div', { class: 'note' }, [h('b', { text: 'Mở link này, đăng nhập Tailscale rồi bấm Thử kết nối: ' }), h('a', { href: loginUrl, target: '_blank', rel: 'noopener', text: loginUrl })]));
    if (result && result.checks) {
      var t = h('table', { class: 'grid' }, [h('thead', null, h('tr', null, [h('th', { text: 'Kiểm tra' }), h('th', { text: 'Kết quả' }), h('th', { text: 'Chi tiết' })]))]), tb = h('tbody');
      result.checks.forEach(function (k) { tb.appendChild(h('tr', null, [h('td', { text: k.name }), h('td', { text: k.ok ? '✔ Đạt' : '✘ Chưa đạt', style: 'font-weight:600;color:var(' + (k.ok ? '--ok-ink' : '--err-ink') + ')' }), h('td', { class: 'wrap', text: k.msg })])); });
      t.appendChild(tb); chk.appendChild(h('div', { class: 'tablewrap' }, t));
    }
    var peers = h('div', { class: 'sysgrp' }, [h('h3', { class: 'bksec', text: 'Thiết bị trong mạng VPN' })]);
    if (st.peers && st.peers.length) {
      var t2 = h('table', { class: 'grid' }, [h('thead', null, h('tr', null, [h('th', { text: 'Thiết bị trong mạng VPN' }), h('th', { text: 'Địa chỉ' }), h('th', { text: 'Hệ điều hành' }), h('th', { text: 'Trạng thái' })]))]), tb2 = h('tbody');
      st.peers.forEach(function (p) { tb2.appendChild(h('tr', null, [h('td', { text: p.name }), h('td', { text: p.ip }), h('td', { text: p.os }), h('td', { text: p.online ? 'Trực tuyến' : 'Ngoại tuyến' })])); });
      t2.appendChild(tb2); peers.appendChild(h('div', { class: 'tablewrap' }, t2));
    } else peers.appendChild(h('div', { class: 'hint', text: 'Chưa có thiết bị nào.' }));
    var secs = bkFormSections(f, { 'Loại VPN và tài khoản': 'key' });
    if (chk.children.length > 1) secs.push({ id: 'chk', label: 'Kết quả kiểm tra', icon: 'list-check', el: chk, items: [{ els: [], text: function () { return chk.textContent; } }] });
    secs.push({ id: 'peers', label: 'Thiết bị trong mạng', icon: 'devices', el: peers, items: (st.peers || []).length ? [{ els: [], text: function () { return peers.textContent; } }] : [] });
    var N = sectionNav(box, { st: vst, placeholder: 'Tìm cài đặt VPN, thiết bị, kết quả kiểm tra…', unit: 'mục', tools: tools, chips: ['Tài khoản', 'Khoá', 'Trực tuyến', 'Chưa đạt'] });
    N.setSections(secs);
  }
  load();
}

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

function pageCheckSheet(page, params, ctx) {
  params = params || {};
  var S = { tpls: [], molds: [], tpl: null, target: '', date: '', ym: '', tab: 'fill', data: null, slot: null, vals: {}, month: null, inflight: {}, ctx: ctx }, gone = false;
  var tplSel = h('select', { class: 'cstpl' }), tgtBox = h('span', { class: 'cstgt' }), dateIn = h('input', { type: 'date', class: 'csdate' });
  var bar = h('div', { class: 'bar csbar' }, [tplSel, tgtBox, dateIn]), tabs = h('div', { class: 'tabs' }), body = h('div', { class: 'csbody' });
  [['fill', 'Điền phiếu'], ['act', 'Việc cần xử lý'], ['month', 'Bảng tháng'], ['report', 'Báo cáo'], ['photos', 'Ảnh']].forEach(function (t) {
    tabs.appendChild(h('button', { 'data-id': t[0], class: t[0] === 'fill' ? 'on' : '', onclick: function () { S.tab = t[0]; markTabs(); draw(); } },
      [h('span', { text: t[1] }), t[0] === 'fill' || t[0] === 'act' ? badgeEl('cs:' + t[0]) : null]));   // số đỏ đúng tab (26/11/2026)
  });
  function markTabs() { [].forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === S.tab); }); }
  var qbar = h('div', { class: 'csqbar', style: 'display:none' });
  // "Cần làm" (26/11/2026): số đỏ trên menu là gì – liệt kê mẫu quá hạn / máy chưa kiểm sau thay khuôn / việc đang mở, bấm là mở đúng phiếu
  var todo = h('div', { class: 'cstodo', style: 'display:none' });
  function drawTodo(sm) {
    if (!todo.isConnected && todo.parentNode) return;
    clear(todo); var groups = {}, order = [], n = 0;
    function grp(key, icon, cls, title, sub) { if (!groups[key]) { groups[key] = { icon: icon, cls: cls, title: title, sub: sub, chips: [] }; order.push(key); } return groups[key]; }
    // gom theo mẫu: 1 dòng tên mẫu + nút từng máy / đối tượng (bấm là mở đúng phiếu)
    (sm.lateList || []).forEach(function (x) {
      n++;
      grp('L' + x.templateId + x.date, 'alarm', 'late', x.template, 'Quá hạn chưa điền · ngày ' + x.date.slice(8, 10) + '/' + x.date.slice(5, 7)).chips.push(h('a', {
        href: '#checksheet?template=' + x.templateId + '&target=' + encodeURIComponent(x.targetId) + '&date=' + x.date + '&_=' + Date.now(),
        title: x.count + ' cột quá hạn: ' + x.cols + ' (hạn ' + x.due + ')', text: x.target + (x.count > 1 ? ' (' + x.count + ')' : '') }));
    });
    (sm.moldList || []).forEach(function (x) {
      n++;
      grp('M' + x.templateId, 'replace', 'mold', x.template, 'Chưa kiểm sau thay khuôn').chips.push(h('a', {
        href: '#checksheet?template=' + x.templateId + '&target=' + x.machineId + '&_=' + Date.now(),
        title: 'Khuôn ' + x.mold + ' – lắp ' + fmtDT(x.since).slice(0, 16), text: x.machine }));
    });
    if (sm.actions) { n += sm.actions; grp('A', 'tool', 'act', sm.actions + ' việc cần xử lý', 'Mục NG chưa xử lý xong').chips.push(h('a', { href: '#checksheet?tab=act&_=' + Date.now(), text: 'Mở' })); }
    todo.style.display = n ? '' : 'none';
    if (!n) return;
    // thu gọn / mở (nhớ trên máy); mặc định gọn khi nhiều việc để không che chỗ điền
    var pref = lsGet('mes.cs.todoOpen'), open = pref === null ? n <= 12 : pref === '1';
    todo.classList.toggle('closed', !open);
    todo.appendChild(h('button', { type: 'button', class: 'cstodoh', onclick: function () { lsSet('mes.cs.todoOpen', open ? '0' : '1'); drawTodo(sm); } },
      [tiIcon(open ? 'chevron-down' : 'chevron-right'), h('span', { text: 'Cần làm (' + n + ')' }),
       h('small', { text: open ? 'bấm máy để mở đúng phiếu' : order.map(function (k) { return groups[k].title + ' (' + groups[k].chips.length + ')'; }).join(' · ') })]));
    if (!open) return;
    order.forEach(function (k) {
      var g = groups[k];
      todo.appendChild(h('div', { class: 'cstodog ' + g.cls }, [tiIcon(g.icon), h('div', { class: 'cstodot' }, [h('b', { text: g.title }), h('small', { text: g.sub })]),
        h('div', { class: 'cstodoc' }, g.chips)]));
    });
  }
  state.csTodo = drawTodo;
  if (state.csSum) drawTodo(state.csSum);
  refreshCsBadge();
page.appendChild(bar); page.appendChild(qbar); page.appendChild(todo); page.appendChild(tabs); page.appendChild(body);

  function tplOf(id) { return S.tpls.filter(function (t) { return String(t.id) === String(id); })[0]; }
  function load() {
    return api('GET', '/api/checksheet/templates').then(function (r) {
      S.tpls = r.templates || []; S.molds = r.molds || [];
      if (['act', 'photos', 'report', 'month'].indexOf(params.tab) >= 0) { S.tab = params.tab; markTabs(); }
      clear(tplSel); S.tpls.forEach(function (t) { tplSel.appendChild(h('option', { value: t.id, text: t.name + (t.docCode ? ' – ' + t.docCode : '') })); });
      if (!S.tpls.length) { bar.style.display = 'none'; clear(body).appendChild(h('div', { class: 'empty', text: 'Chưa có mẫu check sheet nào đang bật.' })); return; }
      bar.style.display = '';
      if (params.sheet) return api('GET', '/api/checksheet/sheet?sheet=' + encodeURIComponent(params.sheet)).then(function (d) {
        tplSel.value = d.template.id; S.date = d.sheet.workDate; pickTemplate(d.template.id, d.sheet.target);
      }, function (e) { fail(e); pickTemplate(S.tpls[0].id); });
      if (params.date) S.date = params.date;                                    // mở từ "Cần làm" (ngày quá hạn)
      var want = params.template || lsGet('mes.cs.tpl'); if (!tplOf(want)) want = S.tpls[0].id;
      tplSel.value = want; pickTemplate(want, params.target);
    }, fail);
  }
  function pickTemplate(id, target) {
    S.tpl = tplOf(id); lsSet('mes.cs.tpl', id); S.data = null; S.slot = null;
    S.date = S.date || S.tpl.defaultDate; dateIn.value = S.date;
    clear(tgtBox);
    var t = S.tpl, saved = target || lsGet('mes.cs.tg.' + t.id), s;
    if (t.kind === 'Machine') {
      s = sel((t.targets || []).map(function (x) { return { id: x.id, name: x.label }; }), null);
      tgtBox.appendChild(s); tgtBox.appendChild(machineQrBtn(s));
    } else if (t.kind === 'Mold') {
      var q = h('input', { type: 'search', placeholder: 'Tìm khuôn', style: 'width:150px' });
      s = h('select', { class: 'csmold' });
      var fill = function () { var k = q.value.trim().toLowerCase(), cur = s.value; clear(s);
        S.molds.filter(function (m) { return !k || m.label.toLowerCase().indexOf(k) >= 0; }).slice(0, 300).forEach(function (m) { s.appendChild(h('option', { value: m.id, text: m.label })); });
        if (cur) s.value = cur; };
      q.addEventListener('input', function () { fill(); s.dispatchEvent(new Event('change')); });
      fill(); tgtBox.appendChild(q); tgtBox.appendChild(s); tgtBox.appendChild(qrFindBtn(q, 'mold', function (r) { q.value = ''; fill(); s.value = String(r.id); s.dispatchEvent(new Event('change')); }));
    } else {
      s = sel((t.targets || []).map(function (x) { return { id: x, name: x }; }), null); tgtBox.appendChild(s);
    }
    if (saved && [].some.call(s.options, function (o) { return o.value === String(saved); })) s.value = String(saved);
    S.target = s.value;
    s.addEventListener('change', function () { S.target = s.value; lsSet('mes.cs.tg.' + t.id, S.target); S.slot = null; refresh(); });
    refresh();
  }
  function refresh() {
    if (S.tab === 'act') return drawAct();
    if (S.tab === 'photos') return drawPhotos();
    if (!S.tpl || !S.target) { clear(body).appendChild(h('div', { class: 'empty', text: 'Chọn đối tượng.' })); return Promise.resolve(); }
    if (S.tab === 'month') return drawMonth();
    if (S.tab === 'report') return drawReport();
    var want = S.tpl.id + '|' + S.target + '|' + S.date;
    return api('GET', '/api/checksheet/sheet?' + qs({ template: S.tpl.id, target: S.target, date: S.date })).then(function (d) {
      if (!S.tpl || want !== S.tpl.id + '|' + S.target + '|' + S.date) return;   // đã đổi mẫu / đối tượng / ngày: bỏ kết quả cũ (không lưu nhầm sang máy khác) – 24/11/2026
      S.data = d;
      if (!S.slot || !d.def.slots.some(function (x) { return x.key === S.slot; })) S.slot = defaultSlot(d);
      initVals(); draw();
    }, function (e) { fail(e); clear(body); });
  }
  function slotState(d, k) {
    var s = d.slots[k]; if (s) return s.confirmedAt ? 'conf' : s.na ? 'na' : s.late ? 'bu' : 'done';
    return d.info[k].state;
  }
  function defaultSlot(d) {
    var order = d.def.slots.slice();
    var opens = order.filter(function (s) { return slotState(d, s.key) === 'open'; }), lates = order.filter(function (s) { return slotState(d, s.key) === 'late'; });
    if (opens.length) return opens[0].key;
    if (lates.length) return lates[lates.length - 1].key;
    var un = order.filter(function (s) { return !d.slots[s.key]; });
    return (un[0] || order[0]).key;
  }
  function initVals() {
    S.vals = {};
    S.data.def.items.forEach(function (it) {
      var r = S.data.results[S.slot + '|' + it.key] || {};
      S.vals[it.key] = { symbol: r.symbol || '', num: r.num === null || r.num === undefined ? '' : csFmtNum(r.num), text: r.text || '', note: r.note || '',
        photos: (r.photos || []).map(function (p) { return p.id; }), local: [] };
    });
    draftApply();
  }
  // nháp tự lưu trên máy (24 giờ): mất mạng / đóng nhầm trang vẫn còn
  var DRAFT_KEY = 'mes.cs.drafts', draftTimer = null, draftDue = false;
  function draftId() { return [S.tpl && S.tpl.id, S.target, S.date, S.slot].join('|'); }
  function draftAll() { try { return JSON.parse(lsGet(DRAFT_KEY) || '{}'); } catch (e) { return {}; } }
  function draftWrite() {
    draftDue = false;
    if (!S.data || !S.slot || !S.tpl) return; var all = draftAll(), o = {}, loc = {}, anyLoc = false, any = false, now = Date.now(), did = draftId();
    S.data.def.items.forEach(function (it) {
      var v = S.vals[it.key]; if (!v) return;
      if (v.local.length) { loc[it.key] = v.local.slice(); anyLoc = true; }      // ảnh chụp lúc mất mạng (E2.1): localStorage không đủ chỗ → IndexedDB
      if (csHas(it, v) || v.note || v.photos.length || v.local.length) { any = true; o[it.key] = { symbol: v.symbol, num: v.num, text: v.text, note: v.note, photos: v.photos }; }
    });
    if (any) all[did] = { at: now, v: o }; else delete all[did];
    Object.keys(all).forEach(function (k) { if (now - all[k].at > 864e5) delete all[k]; });
    lsSet(DRAFT_KEY, JSON.stringify(all));
    csQ('readwrite', function (st) {
      st.getAll().onsuccess = function (ev) { (ev.target.result || []).forEach(function (r) { if (now - r.at > 864e5) st.delete(r.id); }); };   // ảnh nháp quá 24 giờ thì bỏ
      return anyLoc ? st.put({ id: did, at: now, local: loc }) : st.delete(did);
    }, 'drafts').catch(function () { });
  }
  function draftSave() { clearTimeout(draftTimer); draftDue = true; draftTimer = setTimeout(draftWrite, 500); }
  function draftClear(id) {
    id = id || draftId(); clearTimeout(draftTimer); draftDue = false;
    var all = draftAll(); delete all[id]; lsSet(DRAFT_KEY, JSON.stringify(all));
    csQ('readwrite', function (st) { return st.delete(id); }, 'drafts').catch(function () { });
  }
  function draftApply() {
    if (S.data.slots[S.slot]) return; var d = draftAll()[draftId()], any = false;
    if (d && Date.now() - d.at <= 864e5) {
      Object.keys(d.v).forEach(function (k) { var v = S.vals[k]; if (!v) return; var x = d.v[k]; v.symbol = x.symbol || ''; v.num = x.num || ''; v.text = x.text || ''; v.note = x.note || ''; v.photos = x.photos || []; any = true; });
      if (any) toast('Đã khôi phục bản nháp chưa lưu.');
    }
    var did = draftId();                                          // ảnh chưa gửi lưu ở IndexedDB: nạp bất đồng bộ rồi vẽ lại
    csQ('readonly', function (st) { return st.get(did); }, 'drafts').then(function (rec) {
      if (!rec || Date.now() - rec.at > 864e5 || did !== draftId() || !S.data || S.data.slots[S.slot]) return;
      var n = 0;
      Object.keys(rec.local || {}).forEach(function (k) { var v = S.vals[k]; if (!v) return; rec.local[k].forEach(function (u) { if (v.local.indexOf(u) < 0) { v.local.push(u); n++; } }); });
      if (n) { toast('Đã khôi phục ' + n + ' ảnh chưa gửi.'); if (S.tab === 'fill' && !gone) keepScroll(body, drawFill); }
    }, function () { });
  }
  function draw() { markTabs(); if (S.tab === 'month') { drawMonth(); return; } if (S.tab === 'report') { drawReport(); return; } if (S.tab === 'act') { drawAct(); return; } if (S.tab === 'photos') { drawPhotos(); return; } drawFill(); }
  function drawAct() { clear(body); csActionsView(body, S, { machine: params.machine }); }
  function drawPhotos() { clear(body); if (S.tpls.length) csPhotosView(body, S); }
  function drawReport() { clear(body); if (S.tpl) csReport(body, S); }

  // ------------------------------------------------------------ điền phiếu
  function drawFill() {
    clear(body); var d = S.data; if (!d) return;
    var chips = h('div', { class: 'cschips' });
    d.def.slots.forEach(function (s) {
      var st = slotState(d, s.key), lbl = { conf: '✔', na: '–', bu: 'bù', done: '✓', late: '!', open: '', future: '', closed: '✗' }[st] || '';
      chips.appendChild(h('button', { type: 'button', class: 'cschip ' + st + (S.slot === s.key ? ' on' : ''), onclick: function () { S.slot = s.key; initVals(); keepScroll(body, drawFill); } },
        [h('span', { text: s.label }), lbl ? h('b', { text: lbl }) : null]));
    });
    body.appendChild(chips);
    var key = S.slot, info = d.info[key], sl = d.slots[key] || null, locked = !!(sl && sl.confirmedAt), na = !!(sl && sl.na);
    var canFill = d.template.canFill && d.template.active !== false, future = info.state === 'future';
    var editable = canFill && !locked && !na && !future;
    var status = h('div', { class: 'csstat' });
    if (sl && !na) status.appendChild(h('span', { text: 'Điền: ' + (sl.filledBy || '') + ' ' + fmtDT(sl.filledAt) + (sl.late ? ' (bù' + (sl.lateReason ? ': ' + sl.lateReason : '') + ')' : '') }));
    if (locked) status.appendChild(h('span', { class: 'good', text: 'Xác nhận: ' + sl.confirmedBy + ' ' + fmtDT(sl.confirmedAt) }));
    if (na) status.appendChild(h('span', { class: 'warn', text: 'Không áp dụng: ' + (sl.naReason || '') + ' (' + (sl.filledBy || '') + ')' }));
    if (!sl && !d.def.trigger) status.appendChild(h('span', { class: info.state === 'late' || info.state === 'closed' ? 'bad' : '', text: (future ? 'Mở từ ' : 'Hạn ') + fmtDT(future ? info.openFrom : info.due).slice(0, 16) }));
    body.appendChild(status);
    // tiến độ (26/11/2026): đã điền x/y mục bắt buộc + nút tới mục còn thiếu
    var progBar = h('div', { class: 'csprog' }), progFill = h('i'), progTxt = h('span');
    progBar.appendChild(h('div', { class: 'csprogtrack' }, progFill)); progBar.appendChild(progTxt);
    if (editable) progBar.appendChild(btn('Mục còn thiếu', function () { gotoMissing(true); }, 'csgomiss', 'arrow-down'));
    S.prog = function () {
      var req = d.def.items.filter(function (it) { return !it.optional; }), done = req.filter(function (it) { return csHas(it, S.vals[it.key]); }).length;
      progFill.style.width = (req.length ? Math.round(done * 100 / req.length) : 100) + '%';
      progTxt.textContent = 'Đã điền ' + done + ' / ' + req.length + ' mục' + (done < req.length ? ' – còn ' + (req.length - done) : ' ✓');
      progBar.classList.toggle('done', done >= req.length);
      var gm = progBar.querySelector('.csgomiss'); if (gm) gm.style.display = done < req.length ? '' : 'none';
    };
    if (editable) body.appendChild(progBar);
    var form = h('div', { class: 'csform' }), group = null;
    d.def.items.forEach(function (it) {
      if (it.group && it.group !== group) { group = it.group; form.appendChild(h('div', { class: 'csgroup', text: group })); }
      form.appendChild(itemCard(it, editable));
    });
    body.appendChild(form);
    var foot = h('div', { class: 'csfoot' });
    if (editable) {
      foot.appendChild(btn('Tất cả OK', function () {
        d.def.items.forEach(function (it) { var v = S.vals[it.key]; if (it.type === 'sym' && !v.symbol) { var ok = (it.symbols || []).filter(function (x) { return !x.abnormal; })[0]; if (ok) v.symbol = ok.code; } });
        keepScroll(body, drawFill); draftSave();
      }, '', 'check'));
      foot.appendChild(btn(sl && !na ? 'Lưu thay đổi' : 'Lưu cột', function () { if (gotoMissing(false)) saveSlot(); }, 'primary', 'device-floppy'));
      if (!sl && canEdit('checksheet')) foot.appendChild(btn('Không áp dụng', function () { naDialog(); }));
    }
    if (canFill && canEdit('checksheet') && na && !locked) foot.appendChild(btn('Bỏ không áp dụng', function () { api('POST', '/api/checksheet/slot/na', slotBody({ undo: 'true' })).then(function () { toast('Đã bỏ đánh dấu.'); refresh(); }, fail); }));
    if (sl && !na && !locked && d.template.canConfirm) foot.appendChild(btn('Xác nhận cột', function () {
      api('POST', '/api/checksheet/slot/confirm', { sheetId: d.sheet.id, slot: key }).then(function () { toast('Đã xác nhận.'); refresh(); }, fail); }, 'good'));
    if (locked && state.user.role === 'Admin') foot.appendChild(btn('Mở khóa', function () {
      dialog('Mở khóa cột', [{ name: 'reason', label: 'Lý do' }], function (v) {
        return api('POST', '/api/checksheet-admin/slot/unlock', { sheetId: d.sheet.id, slot: key, reason: v.reason }).then(function () { toast('Đã mở khóa.'); refresh(); }); }, { okText: 'Mở khóa' }); }));
    body.appendChild(foot);
    if (S.prog) S.prog();
  }
  /** Kiểm tra trước khi lưu (giống máy chủ): thiếu giá trị bắt buộc / ảnh / ghi chú khi bất thường → tô đỏ, cuộn tới mục đầu.
      onlyScroll = true: chỉ cuộn tới mục chưa điền (nút "Mục còn thiếu"). Trả true nếu đủ. */
  function gotoMissing(onlyScroll) {
    var d = S.data, first = null, n = 0;
    d.def.items.forEach(function (it) {
      var v = S.vals[it.key], card = body.querySelector('.csitem[data-k="' + it.key + '"]'), why = '';
      if (!csHas(it, v)) { if (!it.optional) why = 'Chưa điền'; }
      else if (!onlyScroll && csNeedPhoto(it, v) && !(v.photos.length + v.local.length)) why = 'Cần chụp ảnh';
      else if (!onlyScroll && it.note === 'abnormal' && csIsNg(it, v) && !String(v.note || '').trim()) why = 'Cần ghi chú bất thường';
      if (card) { card.classList.toggle('miss', !!why); var m = card.querySelector('.csmiss'); if (m) m.textContent = why; }
      if (why) { n++; if (!first) first = card; }
    });
    if (first) { first.scrollIntoView({ block: 'center', behavior: 'smooth' }); if (!onlyScroll) toast('Còn ' + n + ' mục chưa đủ – đã tô đỏ.', true); }
    return !first;
  }
  function slotBody(extra) {
    var o = { template: S.tpl.id, target: S.target, date: S.date, slot: S.slot };
    Object.keys(extra || {}).forEach(function (k) { o[k] = extra[k]; }); return o;
  }
  function naDialog() {
    dialog('Không áp dụng cột này', [{ name: 'reason', label: 'Lý do', value: 'Máy nghỉ' }], function (v) {
      return api('POST', '/api/checksheet/slot/na', slotBody({ reason: v.reason })).then(function () { toast('Đã đánh dấu không áp dụng.'); refresh(); }); }, { okText: 'Đánh dấu' });
  }
  function itemCard(it, editable) {
    var v = S.vals[it.key], ng = csIsNg(it, v), card = h('div', { class: 'csitem' + (ng ? ' ng' : '') + (csHas(it, v) ? ' has' : ''), 'data-k': it.key });
    card.appendChild(h('div', { class: 'cstext' }, [h('span', { text: it.text + (it.optional ? '' : '') }), it.std || it.method ? h('small', { text: [it.std, it.method].filter(Boolean).join(' · ') }) : null,
      h('b', { class: 'csmiss' })]));
    function changed() { card.classList.remove('miss'); if (S.prog) S.prog(); }
    var ctl = h('div', { class: 'csctl' });
    if (it.type === 'sym') {
      var symBtns = [];
      (it.symbols || []).forEach(function (s) {
        var b = h('button', { type: 'button', disabled: !editable, class: 'cssym' + (v.symbol === s.code ? ' on' : '') + (s.abnormal ? ' abn' : ''), title: s.label, onclick: function () {
          v.symbol = v.symbol === s.code ? '' : s.code;
          symBtns.forEach(function (x) { x.b.classList.toggle('on', v.symbol === x.code); });
          card.classList.toggle('ng', csIsNg(it, v)); card.classList.toggle('has', csHas(it, v)); photoRow(); draftSave(); changed(); } },
          [h('b', { text: s.code }), s.label && s.label !== s.code ? h('small', { text: s.label }) : null]);   // chữ giải thích dưới ký hiệu (26/11/2026)
        symBtns.push({ b: b, code: s.code }); ctl.appendChild(b);
      });
    } else if (it.type === 'num') {
      var inp = numInput('num', { value: v.num, disabled: !editable, style: 'width:110px' });
      inp.addEventListener('input', function () { v.num = inp.value; draftSave(); var n = csIsNg(it, v); card.classList.toggle('ng', n); card.classList.toggle('has', csHas(it, v)); badge.textContent = n ? 'NG' : (csHas(it, v) ? 'OK' : ''); badge.className = 'csbadge ' + (n ? 'bad' : 'good'); photoRow(); changed(); });
      var badge = h('span', { class: 'csbadge ' + (ng ? 'bad' : 'good'), text: ng ? 'NG' : (csHas(it, v) ? 'OK' : '') });
      ctl.appendChild(inp); ctl.appendChild(h('span', { class: 'csunit', text: it.unit || '' })); ctl.appendChild(badge);
    } else {
      var tx = h('input', { type: 'text', value: v.text, disabled: !editable, maxlength: 300, style: 'min-width:200px;flex:1' }); tx.addEventListener('input', function () { v.text = tx.value; draftSave(); card.classList.toggle('has', csHas(it, v)); changed(); });
      ctl.appendChild(tx);
    }
    var camSlot = h('span', { class: 'cscam' }); ctl.appendChild(camSlot);          // nút chụp cùng hàng khi chưa có ảnh (26/11/2026)
    card.appendChild(ctl);
    var extra = h('div', { class: 'csextra' }); card.appendChild(extra);
    function photoRow() {
      clear(extra); clear(camSlot); var need = csNeedPhoto(it, v);
      var nPh = v.photos.length + v.local.length;
      if (!nPh && it.photo !== 'none') { if (editable) camSlot.appendChild(btn(need ? '*' : '', function () { takePhoto(it, v, photoRow); }, need ? 'danger' : '', 'camera')); }
      else if (it.photo !== 'none' || nPh) {
        var row = h('span', { class: 'csph' });
        v.photos.forEach(function (id, i) {
          var t = h('img', { class: 'cthumb', src: '/api/checksheet/photo/' + id, alt: 'ảnh', onclick: function () { csViewPhotos(v.photos, i); } });
          row.appendChild(t); if (editable) row.appendChild(h('button', { type: 'button', class: 'csx', text: '✕', onclick: function () { v.photos.splice(i, 1); photoRow(); } }));
        });
        v.local.forEach(function (dataUrl, i) {
          row.appendChild(h('img', { class: 'cthumb', src: dataUrl, alt: 'ảnh chờ gửi', title: 'Ảnh chờ gửi (chưa có mạng)', style: 'outline:2px dashed var(--idle)' }));
          if (editable) row.appendChild(h('button', { type: 'button', class: 'csx', text: '✕', onclick: function () { v.local.splice(i, 1); photoRow(); draftSave(); } }));
        });
        if (editable && nPh < 3) row.appendChild(btn('📷' + (need && !nPh ? ' *' : ''), function () { takePhoto(it, v, photoRow); }, need && !nPh ? 'danger' : ''));
        extra.appendChild(row);
      }
      if (it.note === 'abnormal' && csIsNg(it, v) || v.note) {
        var nt = h('input', { type: 'text', value: v.note, disabled: !editable, maxlength: 300, placeholder: 'Ghi chú' + (it.note === 'abnormal' && csIsNg(it, v) ? ' *' : ''), style: 'flex:1;min-width:160px' });
        nt.addEventListener('input', function () { v.note = nt.value; draftSave(); card.classList.remove('miss'); }); extra.appendChild(nt);
      }
    }
    photoRow();
    return card;
  }
  function takePhoto(it, v, redraw) {
    camera({ mode: 'photo', title: it.text, noGuide: true }).then(function (dataUrl) {
      toast('Đang tải ảnh…');
      return api('POST', '/api/checksheet/photo', slotBody({ item: it.key, photo: dataUrl })).then(function (r) { v.photos.push(r.id); redraw(); toast('Đã tải ảnh.'); draftSave(); var cd = body.querySelector('.csitem[data-k="' + it.key + '"]'); if (cd) cd.classList.remove('miss'); }, function (e) {
        if (/Không kết nối/.test(e.message)) { v.local.push(dataUrl); redraw(); toast('Không có mạng – ảnh giữ trên máy, sẽ gửi khi có mạng.', true); draftSave(); } else throw e;
      });
    }).catch(function (e) { if (e) fail(e); });
  }
  function saveSlot(force, lateReason) {
    var did = draftId();
    if (S.saving) return;                                       // bấm Lưu 2 lần: không gửi 2 lần (ảnh trùng, báo xung đột với chính mình) – 24/11/2026
    if (S.inflight[did]) { toast('Cột này đang chờ gửi – đợi gửi xong rồi lưu tiếp.', true); return; }
    var d = S.data, items = d.def.items.map(function (it) { var v = S.vals[it.key]; return { key: it.key, symbol: v.symbol, num: v.num, text: v.text, note: v.note, photos: v.photos }; });
    var info = d.info[S.slot], sl = d.slots[S.slot];
    if (info.state === 'closed' && !lateReason && !(sl && sl.late)) {
      dialog('Điền bù quá hạn', [{ name: 'reason', label: 'Lý do điền bù' }], function (v) { saveSlot(force, v.reason); }, { okText: 'Tiếp tục' }); return;
    }
    var b = slotBody({ items: items, since: sl ? sl.filledAt : '', force: force ? 'true' : 'false' }); if (lateReason) b.lateReason = lateReason;
    var uploads = []; d.def.items.forEach(function (it) { S.vals[it.key].local.forEach(function (u) { uploads.push({ item: it.key, data: u }); }); });
    var slotLabel = (d.def.slots.filter(function (x) { return x.key === S.slot; })[0] || {}).label || S.slot;
    // 02/12/2026 (E2.3): ghi hàng đợi IndexedDB TRƯỚC (mỗi mục có id duy nhất), báo "đã lưu trên máy" ngay, rồi mới gửi; gửi 2xx thì xóa khỏi hàng đợi
    var entry = { id: Date.now() + '_' + Math.random().toString(36).slice(2, 7), label: S.tpl.name + ' · ' + d.sheet.targetLabel + ' · ' + S.date + ' · ' + slotLabel, body: b, uploads: uploads, forceOk: !!force, at: Date.now() };
    S.saving = true; S.inflight[did] = true;
    csQPut(entry).then(function () {
      S.saving = false; draftClear(did); csQueuePaint(); refreshQueue();
      toast('Đã lưu trên máy – đang gửi…');
      return flushEntry(entry, did);
    }, function (x) { S.saving = false; delete S.inflight[did]; fail(x); });
  }
  function flushEntry(entry, did) {
    return csSyncWait().then(function () { return csQAll(); }).then(function (list) {
      var left = list.filter(function (x) { return x.id === entry.id; })[0], same = draftId() === did && !gone;
      if (!left) {                                                // đã gửi xong
        delete S.inflight[did];
        var r = csSent[entry.id] || {}; delete csSent[entry.id];
        toast(r.ng ? 'Đã lưu – ' + r.ng + ' mục bất thường.' : 'Đã lưu.'); refreshCsBadge(); csQueuePaint(); refreshQueue();   // 07/12: vẽ lại khung "phiếu chờ gửi" sau khi gửi xong
        if (!gone) refresh();
        return;
      }
      if (left.conflict) {                                        // người khác vừa sửa cột này: hỏi có đè không
        if (gone) { delete S.inflight[did]; return; }
        if (confirmBox(left.error + '\nLưu đè giá trị của bạn?')) { left.forceOk = true; left.error = ''; left.conflict = false; return csQPut(left).then(function () { return flushEntry(left, did); }); }
        return csQDel(left.id).then(function () { delete S.inflight[did]; csQueuePaint(); refreshQueue(); refresh(); });
      }
      if (left.error) {                                           // lỗi nghiệp vụ: gỡ khỏi hàng đợi, trả lại biểu mẫu để sửa (ảnh đã tải thì giữ id)
        delete S.inflight[did];
        if (!same) return;
        return csQDel(left.id).then(function () {
          (left.uploads || []).forEach(function (u) {
            if (!u.id) return; var v = S.vals[u.item]; if (!v) return;
            v.photos.push(u.id); var i = v.local.indexOf(u.data); if (i >= 0) v.local.splice(i, 1);
          });
          csQueuePaint(); refreshQueue(); draftSave(); fail(new Error(left.error));
        });
      }
      delete S.inflight[did];                                     // còn mất mạng: phiếu nằm lại hàng đợi, tự gửi khi có mạng
      toast('Không có mạng – phiếu được giữ trên máy, sẽ tự gửi khi có mạng.', true);
      csQueuePaint(); refreshQueue(); if (same) S.slot = null;
    });
  }

  // ------------------------------------------------------------ bảng tháng
  function drawMonth() {
    clear(body); if (!S.tpl || !S.target) return;
    var ym = S.ym || S.date.slice(0, 7), mi = h('input', { type: 'month', value: ym, onchange: function (e) { S.ym = e.target.value; drawMonth(); } });
    body.appendChild(h('div', { class: 'bar' }, [h('label', { text: 'Tháng' }), mi,
      btn('Xuất Excel', function () { if (S.month) download(csMonthXlsx(S.month), 'CheckSheet_' + String(S.month.template.name).replace(/[^\w]+/g, '_') + '_' + String(S.month.target.label).replace(/[^\w]+/g, '_') + '_' + S.month.ym + '.xlsx'); }),
      btn('In A4', function () { if (S.month) csPrintMonth(S.month); })]));
    var box = h('div', { class: 'csmonth' }); body.appendChild(box);
    ctx.api('GET', '/api/checksheet/month?' + qs({ template: S.tpl.id, target: S.target, ym: ym }), undefined, 'month').then(function (m) {
      S.month = m;
      var days = {}; m.days.forEach(function (x) { days[x.date] = x; });
      var y = Number(ym.slice(0, 4)), mo = Number(ym.slice(5, 7)), nd = new Date(y, mo, 0).getDate(), tb = h('table', { class: 'csgrid' }), hd = h('tr'), hd2 = h('tr');
      hd.appendChild(h('th', { rowspan: 2, class: 'csfirst', text: 'Hạng mục' }));
      for (var i = 1; i <= nd; i++) hd.appendChild(h('th', { colspan: m.slots.length, class: 'csday' + (ym + '-' + (i < 10 ? '0' : '') + i === String(m.today).slice(0, 10) ? ' today' : ''), text: i }));
      m.slots.forEach(function () { }); for (var j = 1; j <= nd; j++) m.slots.forEach(function (s) { hd2.appendChild(h('th', { class: 'csslot', text: s.label.slice(0, 7), title: s.label })); });
      tb.appendChild(h('thead', null, [hd, hd2]));
      var tbody = h('tbody'), group = null, todayS = String(m.today).slice(0, 10);
      m.items.forEach(function (it) {
        if (it.group && it.group !== group) { group = it.group; tbody.appendChild(h('tr', { class: 'csgrp' }, [h('td', { class: 'csfirst', text: group }), h('td', { colspan: nd * m.slots.length })])); }
        var tr = h('tr', { class: it.removed ? 'csgone' : '' }); tr.appendChild(h('td', { class: 'csfirst', text: it.text, title: it.std || '' }));
        for (var dd = 1; dd <= nd; dd++) {
          var ds = ym + '-' + (dd < 10 ? '0' : '') + dd, day = days[ds];
          m.slots.forEach(function (s) {
            var td = h('td', { class: 'cscell' }), sl = day && day.slots[s.key], r = day && day.results[s.key + '|' + it.key];
            if (sl && sl.na) { td.textContent = '–'; td.className += ' na'; }
            else if (r) {
              td.textContent = it.type === 'sym' ? r.symbol : it.type === 'num' ? csFmtNum(r.num) : '✎';
              td.className += (r.status === 'NG' ? ' ng' : ' ok') + (sl && sl.late ? ' bu' : '') + (r.photos && r.photos.length ? ' ph' : '');
              td.onclick = function () { cellInfo(ds, s, it, r, sl); };
            } else if (ds < todayS) { td.className += ' miss'; td.textContent = day || !it.removed ? '·' : ''; }
            tr.appendChild(td);
          });
        }
        tbody.appendChild(tr);
      });
      var cf = h('tr', { class: 'csconf' }); cf.appendChild(h('td', { class: 'csfirst', text: 'Xác nhận' }));
      for (var d2 = 1; d2 <= nd; d2++) { var ds2 = ym + '-' + (d2 < 10 ? '0' : '') + d2, day2 = days[ds2];
        m.slots.forEach(function (s) { var sl = day2 && day2.slots[s.key]; var td = h('td', { class: 'cscell', text: sl && sl.confirmedBy ? '✔' : '', title: sl && sl.confirmedBy ? sl.confirmedBy + ' ' + fmtDT(sl.confirmedAt) : '' });
          if (day2) td.onclick = function () { S.date = ds2; S.tab = 'fill'; dateIn.value = ds2; S.slot = s.key; refresh(); }; cf.appendChild(td); }); }
      tbody.appendChild(cf); tb.appendChild(tbody); clear(box).appendChild(tb);
      var td0 = tb.querySelector('.csday.today'); if (td0) box.scrollLeft = Math.max(0, td0.offsetLeft + td0.offsetWidth - box.clientWidth + 30);
    }, fail);
  }
  function cellInfo(ds, slot, it, r, sl) {
    var ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) ov.remove(); } }, h('div', { class: 'dialog' }, [
      h('h3', { text: it.text }),
      h('div', { class: 'body' }, [
        h('div', { text: ds.slice(8, 10) + '/' + ds.slice(5, 7) + ' · ' + slot.label + (sl && sl.late ? ' · điền bù' : '') }),
        h('div', { class: r.status === 'NG' ? 'bad' : 'good', text: (it.type === 'sym' ? r.symbol : it.type === 'num' ? csFmtNum(r.num) + ' ' + (it.unit || '') : r.text || '') + ' · ' + (r.status === 'NG' ? 'Bất thường' : 'OK') }),
        h('div', { text: (r.by || '') + ' · ' + fmtDT(r.at) }),
        h('div', { class: 'csph' }, (r.photos || []).map(function (id, i) { return h('img', { class: 'cthumb big', src: '/api/checksheet/photo/' + id, alt: 'ảnh', onclick: function () { csViewPhotos(r.photos, i); } }); }))]),
      h('div', { class: 'foot' }, [btn('Mở phiếu ngày này', function () { ov.remove(); S.date = ds; dateIn.value = ds; S.tab = 'fill'; S.slot = slot.key; refresh(); }), btn('Đóng', function () { ov.remove(); }, 'primary')])]));
    document.body.appendChild(ov);
  }

  tplSel.addEventListener('change', function () { S.date = ''; S.slot = null; pickTemplate(tplSel.value); });
  dateIn.addEventListener('change', function () { S.date = dateIn.value; S.slot = null; refresh(); });
  function refreshQueue() {
    csQAll().then(function (list) {
      clear(qbar); if (!list.length) { qbar.style.display = 'none'; return; }
      qbar.style.display = '';
      qbar.appendChild(h('b', { text: '⏳ ' + list.length + ' phiếu chờ gửi' }));
      qbar.appendChild(btn('Gửi ngay', function () { syncNow(true); }, 'primary'));
      list.forEach(function (e) {
        qbar.appendChild(h('div', { class: 'csqrow' }, [h('span', { text: e.label }), e.error ? h('span', { class: 'bad', text: ' – ' + e.error }) : null,
          e.conflict ? btn('Gửi đè', function () { if (confirmBox('Lưu đè giá trị người khác vừa nhập cho cột này?')) { e.forceOk = true; e.error = ''; e.conflict = false; csQPut(e).then(function () { syncNow(true); }); } }) : null,
          btn('✕', function () { if (confirmBox('Bỏ phiếu chờ này (chưa gửi)?')) csQDel(e.id).then(refreshQueue); })]));
      });
    }, function () { });
  }
  function syncNow(manual) { csQueueSync(manual); }               // vòng gửi bù tự động chạy ở khung (csQueueStart); nút "Gửi ngay" dùng chung hàm đó
  ctx.on(window, 'mes-csq', function (ev) {
    refreshQueue();
    if (ev.detail && ev.detail.sent > 0 && S.tab === 'fill' && !S.saving && !Object.keys(S.inflight).length) refresh();
  });
  load(); refreshQueue();
  return function () {
    gone = true; state.csTodo = null;
    if (draftDue) { clearTimeout(draftTimer); draftWrite(); }      // lưu nháp còn chờ trước khi rời trang (không mất chữ vừa gõ)
  };
}

// ------------------------------------------------------------ Form Excel chung của mẫu check sheet (24/11/2026)
// File .xlsx 4 sheet: "Thông tin" (mục – giá trị), "Cột" (ngày / ca / khung giờ), "Hạng mục", "Hướng dẫn" (không đọc khi nạp).
// Nạp lên → đổ vào trình soạn để xem lại (không lưu thẳng); máy chủ kiểm tra lần cuối khi bấm Lưu.
var CSX = {
  KIND: [['Machine', 'Máy'], ['Mold', 'Khuôn'], ['Line', 'Line'], ['Other', 'Khác']],
  ROLE: [['Supervisor', 'Tổ trưởng'], ['Engineer', 'Kỹ thuật'], ['Admin', 'Quản trị']],
  TRIG: [['', 'Theo cột giờ / ca'], ['moldchange', 'Bắt buộc sau thay khuôn']],
  TYPE: [['sym', 'Ký hiệu'], ['num', 'Số đo'], ['text', 'Văn bản']],
  PHOTO: [['none', 'Không'], ['always', 'Luôn cần'], ['abnormal', 'Khi bất thường']],
  NOTE: [['none', 'Không'], ['abnormal', 'Khi bất thường']],
  INFO: ['Tên mẫu *', 'Mã tài liệu', 'Đối tượng *', 'Áp dụng cho', 'Kiểu điền', 'Vai trò điền', 'Vai trò xác nhận', 'Thứ tự', 'Báo khi bất thường', 'Báo khi quá hạn'],
  SLOT: ['Tên cột *', 'Giờ hạn *', 'Sang ngày sau', 'Cho trễ (phút)', 'Mở trước (phút)', 'Mã'],
  ITEM: ['STT', 'Nhóm', 'Nội dung kiểm tra *', 'Tiêu chuẩn', 'Phương pháp', 'Kiểu kết quả', 'Ký hiệu', 'Từ', 'Đến', 'Đơn vị', 'Ảnh', 'Ghi chú', 'Bắt buộc', 'Mã']
};
function csxNorm(s) { return String(s === null || s === undefined ? '' : s).normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').replace(/\*/g, '').replace(/\s+/g, ' ').trim().toLowerCase(); }
function csxLabel(map, id) { var x = map.filter(function (m) { return m[0] === id; })[0]; return x ? x[1] : ''; }
function csxPick(map, v, def) {
  var n = csxNorm(v); if (!n) return { v: def };
  var x = map.filter(function (m) { return csxNorm(m[1]) === n || m[0].toLowerCase() === n; })[0];
  return x ? { v: x[0] } : { v: def, bad: true };
}
function csxYes(v, def) {
  var n = csxNorm(v); if (!n) return { v: def };
  if (['co', 'x', '1', 'yes', 'true', 'v', 'ok'].indexOf(n) >= 0) return { v: true };
  if (['khong', '0', 'no', 'false', '-'].indexOf(n) >= 0) return { v: false };
  return { v: def, bad: true };
}
function csxTime(v) {
  if (typeof v === 'number' && isFinite(v)) { var m = Math.round((v % 1) * 1440); return ('0' + Math.floor(m / 60) % 24).slice(-2) + ':' + ('0' + m % 60).slice(-2); }
  var r = /^(\d{1,2})\s*[:hg.]\s*(\d{0,2})/i.exec(String(v || '').trim());
  if (!r || +r[1] > 23 || (r[2] && +r[2] > 59)) return null;
  return ('0' + r[1]).slice(-2) + ':' + ('0' + (r[2] || '0')).slice(-2);
}
function csxSyms(list) { return (list || []).map(function (s) { return s.code + (s.label && s.label !== s.code ? '=' + s.label : '') + (s.abnormal ? '!' : ''); }).join('; '); }
function csxParseSyms(v) {
  return String(v || '').split(/[;\n]+/).map(function (x) { return x.trim(); }).filter(Boolean).map(function (x) {
    var ab = /!\s*$/.test(x); x = x.replace(/!\s*$/, '').trim();
    var i = x.indexOf('='), code = (i >= 0 ? x.slice(0, i) : x).trim(), label = (i >= 0 ? x.slice(i + 1) : '').trim();
    return { code: code, label: label || code, abnormal: ab };
  });
}

/** Mẫu (dạng trong trình soạn) → file .xlsx form chung. T = null → form trống có ví dụ. */
function csxBook(T, machines) {
  var blank = !T;
  if (blank) T = { name: '', docCode: '', kind: 'Machine', targetList: [], fillRole: 'Supervisor', confirmRole: 'Engineer', sort: 100,
    def: { slots: [{ key: '', label: 'Ngày', due: '17:00', nextDay: false, grace: 60, openBefore: 120 }],
      items: [{ key: '', group: 'Máy', text: 'Vệ sinh máy, không rò dầu', std: 'Sạch, không rò', method: 'Mắt', type: 'sym', symbols: [{ code: 'O', label: 'OK' }, { code: 'X', label: 'NG', abnormal: true }], photo: 'abnormal', note: 'abnormal' },
              { key: '', group: 'Máy', text: 'Nhiệt độ dầu thủy lực', std: '30–55 °C', method: 'Đồng hồ', type: 'num', unit: '°C', min: 30, max: 55, photo: 'none', note: 'abnormal' },
              { key: '', group: 'Khác', text: 'Ghi chú ca', type: 'text', photo: 'none', note: 'none', optional: true }],
      notify: { onAbnormal: true, onLate: true } } };
  var D = T.def, nt = D.notify || {}, YN = function (b) { return b ? 'Có' : 'Không'; };
  var tgt = T.kind === 'Machine' ? (T.targetList || []).map(function (id) { var m = machines.filter(function (x) { return x.id === id; })[0]; return m ? m.label : ''; }).filter(Boolean).join(', ')
    : T.kind === 'Mold' ? '' : (T.targetList || []).join(', ');
  var info = [['Mục', 'Giá trị'], [CSX.INFO[0], T.name || ''], [CSX.INFO[1], T.docCode || ''], [CSX.INFO[2], csxLabel(CSX.KIND, T.kind)], [CSX.INFO[3], tgt],
    [CSX.INFO[4], csxLabel(CSX.TRIG, D.trigger || '')], [CSX.INFO[5], csxLabel(CSX.ROLE, T.fillRole)], [CSX.INFO[6], csxLabel(CSX.ROLE, T.confirmRole)],
    [CSX.INFO[7], Number(T.sort) || 100], [CSX.INFO[8], YN(nt.onAbnormal !== false)], [CSX.INFO[9], YN(nt.onLate !== false)]];
  var slots = [CSX.SLOT].concat(D.slots.map(function (s) { return [s.label || '', s.due || '', YN(s.nextDay), s.grace, s.openBefore, s.key || '']; }));
  var items = [CSX.ITEM].concat(D.items.map(function (it, i) {
    return [i + 1, it.group || '', it.text || '', it.std || '', it.method || '', csxLabel(CSX.TYPE, it.type), it.type === 'sym' ? csxSyms(it.symbols) : '',
      it.type === 'num' && it.min !== null && it.min !== undefined ? it.min : '', it.type === 'num' && it.max !== null && it.max !== undefined ? it.max : '', it.type === 'num' ? it.unit || '' : '',
      csxLabel(CSX.PHOTO, it.photo || 'none'), csxLabel(CSX.NOTE, it.note || 'none'), YN(!it.optional), it.key || ''];
  }));
  var lst = function (m) { return m.map(function (x) { return x[1]; }); }, yn = ['Có', 'Không'];
  var guide = [['Cách điền form check sheet'],
    ['Sheet "Thông tin": điền cột Giá trị. Dòng có * là bắt buộc.'],
    ['Đối tượng: Máy / Khuôn / Line / Khác. Áp dụng cho: Máy → mã máy cách nhau dấu phẩy (để trống = tất cả máy); Line / Khác → tên, cách nhau dấu phẩy; Khuôn → để trống.'],
    ['Kiểu điền "Bắt buộc sau thay khuôn" chỉ dùng cho Đối tượng = Máy.'],
    ['Sheet "Cột": mỗi dòng là một cột của phiếu (ngày / ca / khung giờ). Giờ hạn dạng HH:mm, ví dụ 08:00. Cho trễ / Mở trước tính bằng phút.'],
    ['Sheet "Hạng mục": mỗi dòng một hạng mục; Nhóm giống nhau liền nhau sẽ gom thành một nhóm.'],
    ['Kiểu kết quả: Ký hiệu (chọn O / X …), Số đo (ghi Từ – Đến, Đơn vị), Văn bản (ghi chữ).'],
    ['Ký hiệu: dạng Mã=Tên, cách nhau dấu chấm phẩy; thêm ! ở cuối để đánh dấu là bất thường. Ví dụ: O=OK; Δ=Chú ý; X=Hỏng!; I=Máy dừng. Để trống = O=OK; X=NG!'],
    ['Ảnh: Không / Luôn cần / Khi bất thường. Ghi chú: Không / Khi bất thường. Bắt buộc: Có / Không.'],
    ['Cột Mã (sheet Cột và Hạng mục): giữ nguyên khi sửa mẫu đang dùng để báo cáo nối liền giữa các phiên bản; dòng mới để trống.'],
    ['Lưu file rồi vào MES → Quản trị → Mẫu check sheet → Tạo từ Excel (mẫu mới) hoặc mở mẫu → Nạp từ Excel (phiên bản mới). Xem lại khung Xem trước rồi bấm Lưu.']];
  return makeXlsx('Thông tin', info, [24, 60], {
    validations: [{ sqref: 'B4', list: lst(CSX.KIND) }, { sqref: 'B6', list: lst(CSX.TRIG) }, { sqref: 'B7:B8', list: lst(CSX.ROLE) }, { sqref: 'B10:B11', list: yn }],
    extraSheets: [
      { name: 'Cột', rows: slots, widths: [18, 12, 14, 14, 15, 8], opts: { validations: [{ sqref: 'C2:C50', list: yn }] } },
      { name: 'Hạng mục', rows: items, widths: [5, 16, 44, 22, 14, 13, 26, 8, 8, 8, 15, 15, 10, 8],
        opts: { validations: [{ sqref: 'F2:F300', list: lst(CSX.TYPE) }, { sqref: 'K2:K300', list: lst(CSX.PHOTO) }, { sqref: 'L2:L300', list: lst(CSX.NOTE) }, { sqref: 'M2:M300', list: yn }] } },
      { name: 'Hướng dẫn', rows: guide, widths: [130] }]
  });
}

/** Các sheet đọc từ file → { tpl: {name, docCode, kind, targetList, fillRole, confirmRole, sort, def}, errors: [] }. */
function csxParse(book, machines) {
  var errs = [], find = function (names, idx) {
    var s = book.filter(function (b) { return names.indexOf(csxNorm(b.name)) >= 0; })[0];
    return s || (book.length >= 3 ? book[idx] : null);
  };
  var shInfo = find(['thong tin'], 0), shSlot = find(['cot'], 1), shItem = find(['hang muc'], 2);
  if (!shInfo || !shSlot || !shItem) return { errors: ['File không đúng form check sheet: cần 3 sheet "Thông tin", "Cột", "Hạng mục". Hãy bấm "Tải form Excel" để lấy form chung.'] };
  var empty = function (r) { return !r || !r.some(function (x) { return String(x).trim() !== ''; }); };
  function cols(rows, heads) {   // vị trí cột theo tiêu đề (dòng 1); không thấy thì theo thứ tự form
    var hd = (rows[0] || []).map(csxNorm), idx = {};
    heads.forEach(function (h0, i) { var j = hd.indexOf(csxNorm(h0)); idx[i] = j >= 0 ? j : i; });
    return function (r, i) { var v = r[idx[i]]; return v === undefined || v === null ? '' : v; };
  }
  // ---- Thông tin
  var kv = {};
  shInfo.rows.forEach(function (r) { if (r && r[0] !== undefined) kv[csxNorm(r[0])] = r[1] === undefined ? '' : r[1]; });
  var g = function (i) { return kv[csxNorm(CSX.INFO[i])] === undefined ? '' : kv[csxNorm(CSX.INFO[i])]; };
  var bad = function (what, v) { errs.push('Thông tin: "' + what + '" không hợp lệ: ' + v); };
  var name = String(g(0)).trim(); if (!name) errs.push('Thông tin: thiếu Tên mẫu.');
  var kind = csxPick(CSX.KIND, g(2), 'Machine'); if (kind.bad) bad('Đối tượng', g(2));
  var trig = csxPick(CSX.TRIG, g(4), ''); if (trig.bad) bad('Kiểu điền', g(4));
  if (trig.v && kind.v !== 'Machine') { errs.push('Thông tin: "Bắt buộc sau thay khuôn" chỉ dùng cho Đối tượng = Máy.'); trig.v = ''; }
  var fr = csxPick(CSX.ROLE, g(5), 'Supervisor'), cr = csxPick(CSX.ROLE, g(6), 'Engineer'); if (fr.bad) bad('Vai trò điền', g(5)); if (cr.bad) bad('Vai trò xác nhận', g(6));
  var na = csxYes(g(8), true), nl = csxYes(g(9), true); if (na.bad) bad('Báo khi bất thường', g(8)); if (nl.bad) bad('Báo khi quá hạn', g(9));
  var sort = Number(g(7)); if (g(7) !== '' && !isFinite(sort)) bad('Thứ tự', g(7));
  var toks = String(g(3)).split(/[,;\n]+/).map(function (x) { return x.trim(); }).filter(Boolean), targetList = [];
  if (kind.v === 'Machine') {
    var unk = [];
    toks.forEach(function (t) { var m = machines.filter(function (x) { return csxNorm(x.label) === csxNorm(t); })[0]; if (m) { if (targetList.indexOf(m.id) < 0) targetList.push(m.id); } else unk.push(t); });
    if (unk.length) errs.push('Thông tin: không có máy ' + unk.join(', ') + ' (ghi đúng mã máy như trong Danh mục).');
  } else if (kind.v !== 'Mold') targetList = toks;
  // ---- Cột
  var sc = cols(shSlot.rows, CSX.SLOT), slots = [];
  shSlot.rows.slice(1).forEach(function (r, k) {
    if (empty(r)) return; var at = 'Cột dòng ' + (k + 2) + ': ';
    var label = String(sc(r, 0)).trim(), due = csxTime(sc(r, 1)), nx = csxYes(sc(r, 2), false), gr = sc(r, 3), ob = sc(r, 4);
    if (!label) errs.push(at + 'thiếu Tên cột.');
    if (!due) errs.push(at + 'Giờ hạn "' + sc(r, 1) + '" phải dạng HH:mm.');
    if (nx.bad) errs.push(at + 'Sang ngày sau ghi Có / Không.');
    gr = gr === '' ? 60 : Number(gr); ob = ob === '' ? 120 : Number(ob);
    if (!isFinite(gr) || gr < 0) { errs.push(at + 'Cho trễ phải là số phút.'); gr = 60; }
    if (!isFinite(ob) || ob < 0) { errs.push(at + 'Mở trước phải là số phút.'); ob = 120; }
    slots.push({ key: String(sc(r, 5)).trim(), label: label, due: due || '08:00', nextDay: nx.v, grace: Math.round(gr), openBefore: Math.round(ob) });
  });
  if (!slots.length) errs.push('Cột: cần ít nhất 1 dòng (ví dụ Ngày – 17:00).');
  // ---- Hạng mục
  var ic = cols(shItem.rows, CSX.ITEM), items = [];
  shItem.rows.slice(1).forEach(function (r, k) {
    if (empty(r)) return; var at = 'Hạng mục dòng ' + (k + 2) + ': ';
    var text = String(ic(r, 2)).trim(); if (!text) { errs.push(at + 'thiếu Nội dung kiểm tra.'); return; }
    var type = csxPick(CSX.TYPE, ic(r, 5), 'sym'); if (type.bad) errs.push(at + 'Kiểu kết quả "' + ic(r, 5) + '" – chọn Ký hiệu / Số đo / Văn bản.');
    var ph = csxPick(CSX.PHOTO, ic(r, 10), 'none'), no = csxPick(CSX.NOTE, ic(r, 11), 'none'), req = csxYes(ic(r, 12), true);
    if (ph.bad) errs.push(at + 'Ảnh "' + ic(r, 10) + '" – chọn Không / Luôn cần / Khi bất thường.');
    if (no.bad) errs.push(at + 'Ghi chú "' + ic(r, 11) + '" – chọn Không / Khi bất thường.');
    if (req.bad) errs.push(at + 'Bắt buộc ghi Có / Không.');
    var it = { key: String(ic(r, 13)).trim(), group: String(ic(r, 1)).trim(), text: text, std: String(ic(r, 3)).trim(), method: String(ic(r, 4)).trim(), type: type.v,
      symbols: [], unit: '', min: null, max: null, photo: ph.v, note: no.v, optional: !req.v };
    if (it.type === 'sym') {
      it.symbols = csxParseSyms(ic(r, 6)); if (!it.symbols.length) it.symbols = [{ code: 'O', label: 'OK', abnormal: false }, { code: 'X', label: 'NG', abnormal: true }];
      var seen = {}; it.symbols.forEach(function (s) { if (!s.code || s.code.length > 4) errs.push(at + 'ký hiệu "' + s.code + '" phải dài 1–4 ký tự.'); if (seen[s.code]) errs.push(at + 'ký hiệu "' + s.code + '" bị trùng.'); seen[s.code] = 1; });
    }
    if (it.type === 'num') {
      var num = function (v, w) { if (v === '' || v === null) return null; var n = typeof v === 'number' ? v : Number(String(v).replace(',', '.')); if (!isFinite(n)) { errs.push(at + w + ' "' + v + '" không phải số.'); return null; } return n; };
      it.min = num(ic(r, 7), 'Từ'); it.max = num(ic(r, 8), 'Đến'); it.unit = String(ic(r, 9)).trim();
      if (it.min !== null && it.max !== null && it.min > it.max) errs.push(at + 'Từ lớn hơn Đến.');
    }
    items.push(it);
  });
  if (!items.length) errs.push('Hạng mục: cần ít nhất 1 dòng.');
  return { errors: errs, tpl: { name: name, docCode: String(g(1)).trim(), kind: kind.v, targetList: targetList, fillRole: fr.v, confirmRole: cr.v, sort: isFinite(sort) && g(7) !== '' ? sort : 100,
    def: { slots: slots, items: items, trigger: trig.v, notify: { onAbnormal: na.v, onLate: nl.v } } } };
}
/** Chọn file .xlsx → csxParse. */
function csxPickFile(machines, done) {
  var f = h('input', { type: 'file', accept: '.xlsx', style: 'display:none' });
  f.onchange = function () {
    var file = f.files[0]; f.remove(); if (!file) return;
    file.arrayBuffer().then(function (b) { return readXlsx(b, true); }).then(function (book) { done(csxParse(book, machines)); }, function (e) { toast(e.message, true); });
  };
  document.body.appendChild(f); f.click();
}

/** Xem trước mẫu: 'paper' = tờ giấy (hạng mục × ngày × cột), 'phone' = màn điền trên điện thoại. */
function csxPreview(box, T, mode) {
  clear(box);
  var D = T.def, items = D.items.filter(function (it) { return String(it.text || '').trim(); }), slots = D.slots;
  var KIND = { Machine: 'Máy', Mold: 'Khuôn', Line: 'Line', Other: 'Khác' };
  if (mode === 'phone') {
    var ph = h('div', { class: 'csxphone' });
    ph.appendChild(h('div', { class: 'csxphead' }, [h('b', { text: T.name || '(chưa đặt tên)' }), h('small', { text: (KIND[T.kind] || '') + (T.docCode ? ' · ' + T.docCode : '') })]));
    var chips = h('div', { class: 'cschips' });
    if (D.trigger === 'moldchange') chips.appendChild(h('span', { class: 'cschip on open', text: 'Sau thay khuôn' }));
    else slots.forEach(function (s, i) { chips.appendChild(h('span', { class: 'cschip' + (i === 0 ? ' on open' : ''), text: (s.label || '…') + ' · ' + (s.due || '') })); });
    ph.appendChild(chips);
    var form = h('div', { class: 'csform' }), group = null;
    items.forEach(function (it) {
      if (it.group && it.group !== group) { group = it.group; form.appendChild(h('div', { class: 'csgroup', text: group })); }
      var card = h('div', { class: 'csitem' }), ctl = h('div', { class: 'csctl' });
      card.appendChild(h('div', { class: 'cstext' }, [h('span', { text: it.text }), it.std || it.method ? h('small', { text: [it.std, it.method].filter(Boolean).join(' · ') }) : null]));
      if (it.type === 'sym') (it.symbols || []).forEach(function (s) { ctl.appendChild(h('button', { type: 'button', class: 'cssym' + (s.abnormal ? ' abn' : ''), title: s.label, tabindex: -1 }, [h('b', { text: s.code || '?' })])); });
      else if (it.type === 'num') { ctl.appendChild(h('input', { type: 'text', readonly: true, tabindex: -1, style: 'width:110px', placeholder: it.min !== null && it.min !== undefined || it.max !== null && it.max !== undefined ? csFmtNum(it.min) + ' – ' + csFmtNum(it.max) : '' })); ctl.appendChild(h('span', { class: 'csunit', text: it.unit || '' })); }
      else ctl.appendChild(h('input', { type: 'text', readonly: true, tabindex: -1, style: 'min-width:160px;flex:1' }));
      card.appendChild(ctl);
      if (it.photo === 'always') card.appendChild(h('div', { class: 'csextra' }, [h('span', { class: 'btn danger', text: '📷 *' })]));
      form.appendChild(card);
    });
    if (!items.length) form.appendChild(h('div', { class: 'muted', text: 'Chưa có hạng mục.' }));
    ph.appendChild(form);
    ph.appendChild(h('div', { class: 'csxpfoot' }, [h('span', { class: 'btn', text: 'Tất cả OK' }), h('span', { class: 'btn primary', text: 'Lưu cột' })]));
    box.appendChild(ph);
    return;
  }
  var ND = 3, ns = Math.max(1, slots.length), t = h('table', { class: 'csgrid csxpaper' }), th1 = h('tr'), th2 = h('tr');
  th1.appendChild(h('th', { rowspan: 2, class: 'csfirst', text: 'Hạng mục' })); th1.appendChild(h('th', { rowspan: 2, text: 'Tiêu chuẩn' }));
  for (var d = 1; d <= ND; d++) th1.appendChild(h('th', { colspan: ns, class: 'csday', text: d }));
  th1.appendChild(h('th', { rowspan: 2, text: '…' }));
  for (var d2 = 1; d2 <= ND; d2++) (slots.length ? slots : [{ label: '' }]).forEach(function (s) { th2.appendChild(h('th', { class: 'csslot', text: s.label || '…' })); });
  t.appendChild(h('thead', null, [th1, th2]));
  var tb = h('tbody'), group = null, nc = ND * ns, legend = {};
  var cells = function (tr, txt) { for (var i = 0; i < nc; i++) tr.appendChild(h('td', { class: 'cscell', text: txt || '' })); tr.appendChild(h('td')); };
  items.forEach(function (it) {
    if (it.group && it.group !== group) { group = it.group; tb.appendChild(h('tr', { class: 'csgrp' }, h('td', { colspan: 3 + nc, text: group }))); }
    var std = it.std || (it.type === 'num' && (it.min !== null && it.min !== undefined || it.max !== null && it.max !== undefined) ? csFmtNum(it.min) + '–' + csFmtNum(it.max) + ' ' + (it.unit || '') : '');
    var tr = h('tr'); tr.appendChild(h('td', { class: 'csfirst', text: it.text })); tr.appendChild(h('td', { class: 'csxstd', text: std || '' })); cells(tr); tb.appendChild(tr);
    if (it.type === 'sym') (it.symbols || []).forEach(function (s) { if (s.code) legend[s.code] = s.label || s.code; });
  });
  [['Người điền'], ['Xác nhận']].forEach(function (x) { var tr = h('tr', { class: 'csxsig' }); tr.appendChild(h('td', { class: 'csfirst', text: x[0] })); tr.appendChild(h('td')); cells(tr); tb.appendChild(tr); });
  t.appendChild(tb);
  var tgt = T.kind === 'Mold' ? 'Khuôn đang lắp' : (T.targetList || []).length ? (T.kind === 'Machine' ? (T.targetList.length + ' máy') : T.targetList.join(', ')) : (T.kind === 'Machine' ? 'Tất cả máy' : KIND[T.kind]);
  var paper = h('div', { class: 'csxsheet' }, [
    h('div', { class: 'csxshead' }, [h('b', { text: T.name || '(chưa đặt tên)' }), h('span', { text: 'Mã tài liệu: ' + (T.docCode || '–') + ' · Đối tượng: ' + tgt + ' · Tháng …' })]),
    h('div', { class: 'csxscroll' }, t),
    h('div', { class: 'csxleg', text: Object.keys(legend).map(function (k) { return k + ' = ' + legend[k]; }).join('   ·   ') }),
    h('div', { class: 'csxsign' }, [h('span', { text: 'Người lập' }), h('span', { text: 'Kiểm tra' }), h('span', { text: 'Phê duyệt' })])]);
  box.appendChild(paper);
}

// ------------------------------------------------------------ Quản trị → Mẫu check sheet
function pageCheckSheetCfg(page) {
  var S = { list: [], machines: [] }, F = null;
  var KIND = { Machine: 'Máy', Mold: 'Khuôn', Line: 'Line', Other: 'Khác' }, ROLES = [['Supervisor', 'Tổ trưởng'], ['Engineer', 'Kỹ thuật'], ['Admin', 'Quản trị']];
  var cols = [
    { key: 'name', label: 'Tên mẫu' }, { key: 'docCode', label: 'Mã tài liệu' },
    { key: 'kind', label: 'Đối tượng', fmt: function (v, x) { return KIND[x.kind] + (x.targetList && x.targetList.length ? ' (' + x.targetList.length + ')' : ''); } },
    { key: 'slots', label: 'Cột', num: true, fmt: function (v, x) { return x.def ? x.def.slots.length : 0; } },
    { key: 'items', label: 'Hạng mục', num: true, fmt: function (v, x) { return x.def ? x.def.items.length : 0; } },
    { key: 'ver', label: 'Phiên bản', num: true }, { key: 'sheets', label: 'Phiếu', num: true },
    { key: 'active', label: 'Bật', fmt: function (v) { return v ? '✓' : '–'; }, cls: function (v) { return v ? 'good' : ''; } },
    { key: 'x', label: '', sort: false, fmt: function (v, x) { return h('span', { class: 'csrowbtns' }, [
      btn('Sửa', function () { edit(x); }), btn('Excel', function () { download(csxBook(x, S.machines), 'CheckSheet_' + csAscii(x.name || x.code || 'Mau') + '.xlsx'); }), btn('Sao chép', function () { api('POST', '/api/checksheet-admin/templates/' + x.id + '/copy').then(function () { toast('Đã sao chép (đang tắt).'); load(); }, fail); }),
      btn(x.active ? 'Tắt' : 'Bật', function () { api('POST', '/api/checksheet-admin/templates/' + x.id + '/active', { active: !x.active }).then(load, fail); }),
      x.sheets ? null : btn('Xóa', function () { if (confirmBox('Xóa mẫu "' + x.name + '"?')) api('DELETE', '/api/checksheet-admin/templates/' + x.id).then(load, fail); }, 'danger')]); } }];
  F = navSearchPage(page, { placeholder: 'Tìm tên mẫu, mã tài liệu, đối tượng…', unit: 'mẫu',
    tools: [btn('+ Thêm mẫu', function () { edit(null); }, 'primary'),
      btn('Tải form Excel', function () { download(csxBook(null, S.machines), 'Form_CheckSheet.xlsx'); }),
      btn('Tạo từ Excel', function () { csxPickFile(S.machines, function (r) { edit(null, r); }); }), btn('Tải lại', function () { load(); })],
    chips: ['Đang bật', 'Đang tắt', 'Có phiếu'],
    groups: function () { return [{ id: 'Machine', label: KIND.Machine, icon: 'building-factory-2' }, { id: 'Mold', label: KIND.Mold, icon: 'box' }, { id: 'Line', label: KIND.Line, icon: 'route' }, { id: 'Other', label: KIND.Other, icon: 'dots' }]; },
    groupOf: function (x) { return x.kind; },
    text: function (x) { return [x.name, x.docCode, x.code, KIND[x.kind], x.active ? 'đang bật' : 'đang tắt', x.sheets ? 'có phiếu' : ''].join(' '); },
    draw: function (rows, b) { b.appendChild(grid(rows, cols, { noSort: true, onRow: function (x) { edit(x); } })); } });
  function load() {
    api('GET', '/api/checksheet-admin/templates').then(function (r) { S.list = r.templates; S.machines = r.machines; draw(); }, fail);
  }
  function draw() { F.setRows(S.list); }

  function edit(t, imp) {
    if (imp && !imp.tpl) { toast(imp.errors.join(' '), true); return; }
    var T = t ? JSON.parse(JSON.stringify(t)) : { id: 0, name: '', docCode: '', kind: 'Machine', targetList: [], fillRole: 'Supervisor', confirmRole: 'Engineer', sort: 100, sheets: 0,
      def: { slots: [{ key: '', label: 'Ngày', due: '17:00', nextDay: false, grace: 60, openBefore: 120 }], items: [], notify: { onAbnormal: true, onLate: true } } };
    var ov, err = h('div', { class: 'err' }), body = h('div', { class: 'cseditor' }), pv = h('div', { class: 'csxpv' }), pvMode = 'paper', pvTimer = 0;
    var D = T.def; D.notify = D.notify || { onAbnormal: true, onLate: true };
    function close(force) {
      if (!force && dirty && !confirmBox('Đóng mà không lưu? Các thay đổi trên mẫu sẽ mất.')) return;
      ov.remove(); document.removeEventListener('keydown', onKey);
    }
    function onKey(e) { if (e.key !== 'Escape') return; var all = document.querySelectorAll('.overlay'); if (all[all.length - 1] === ov) close(); }   // Esc của hộp thoại con không đóng trình soạn
    document.addEventListener('keydown', onKey);
    function applyImport(r) {   // nạp file Excel vào trình soạn (chưa lưu)
      if (!r.tpl) { err.textContent = r.errors.join('\n'); return; }
      var x = r.tpl, errs = r.errors.slice();
      if (T.sheets && x.kind !== T.kind) { errs.push('Mẫu đã có phiếu nên giữ nguyên Đối tượng "' + csxLabel(CSX.KIND, T.kind) + '" (file ghi "' + csxLabel(CSX.KIND, x.kind) + '").'); x.targetList = T.targetList; x.kind = T.kind; }
      ['name', 'docCode', 'kind', 'targetList', 'fillRole', 'confirmRole', 'sort'].forEach(function (k) { T[k] = x[k]; });
      T.def = D = x.def;
      err.textContent = errs.length ? 'Đã nạp file, cần sửa ' + errs.length + ' chỗ:\n• ' + errs.join('\n• ') : '';
      if (!errs.length) toast('Đã nạp file Excel – xem lại rồi bấm Lưu.');
      dirty = true; drawBody();
    }
    function schedPreview() { clearTimeout(pvTimer); pvTimer = setTimeout(function () { csxPreview(pv, T, pvMode); }, 120); }
    body.addEventListener('input', schedPreview); body.addEventListener('change', schedPreview);
    var dirty = !!imp, OPEN = new WeakSet(), BAD = new WeakMap(), badHead = {};
    body.addEventListener('input', function () { dirty = true; }); body.addEventListener('change', function () { dirty = true; });
    function fld(label, el, cls) { return h('label', { class: 'csfld' + (cls ? ' ' + cls : '') }, [h('span', { text: label }), el]); }
    function ibtn(icon, title, fn, cls) { var b = btn('', fn, 'ib ' + (cls || ''), icon); b.title = title; b.setAttribute('aria-label', title); return b; }
    /** dựng lại khung soạn, giữ vị trí cuộn; focusItem = hạng mục cần cuộn tới + đặt con trỏ */
    function redraw(focusItem, typeIn) {
      dirty = true;
      keepScroll(body, drawBody);
      if (focusItem) setTimeout(function () {
        var c = body.querySelector('.csie[data-i="' + D.items.indexOf(focusItem) + '"]'); if (!c) return;
        c.scrollIntoView({ block: typeIn ? 'center' : 'nearest', behavior: 'smooth' });
        if (typeIn) { var t = c.querySelector('.csietext'); if (t) t.focus({ preventScroll: true }); }    // chỉ khi thêm mới (↑↓ không bật bàn phím)
      }, 80);
    }
    function drawBody() {
      clear(body);
      // ---- thông tin chung (2 cột)
      var name = h('input', { type: 'text', value: T.name, maxlength: 120, placeholder: 'Ví dụ: Kiểm tra thiết bị hằng ngày', oninput: function (e) { T.name = e.target.value; } });
      var doc = h('input', { type: 'text', value: T.docCode || '', maxlength: 60, placeholder: 'Không bắt buộc', oninput: function (e) { T.docCode = e.target.value; } });
      var kind = sel([{ id: 'Machine', name: 'Máy' }, { id: 'Mold', name: 'Khuôn' }, { id: 'Line', name: 'Line' }, { id: 'Other', name: 'Khác' }], T.kind);
      kind.disabled = !!T.sheets; kind.title = T.sheets ? 'Mẫu đã có phiếu – không đổi được đối tượng' : '';
      kind.onchange = function () { T.kind = kind.value; T.targetList = []; if (T.kind !== 'Machine') D.trigger = ''; redraw(); };
      var rr = ROLES.map(function (x) { return { id: x[0], name: x[1] }; }), fr = sel(rr, T.fillRole), cr = sel(rr, T.confirmRole);
      fr.onchange = function () { T.fillRole = fr.value; }; cr.onchange = function () { T.confirmRole = cr.value; };
      var so = numInput('int', { value: T.sort }); so.oninput = function () { T.sort = so.value; };
      if (badHead.name) name.classList.add('bad');
      body.appendChild(h('h4', { class: 'cssec', text: '1. Thông tin chung' }));
      var hd = h('div', { class: 'cshdr' }, [fld('Tên mẫu *', name, 'wide'), fld('Mã tài liệu', doc), fld('Đối tượng', kind)]);
      if (T.kind === 'Machine') { var trg = sel([{ id: '', name: 'Theo cột giờ / ca' }, { id: 'moldchange', name: 'Bắt buộc sau thay khuôn' }], D.trigger || ''); trg.onchange = function () { D.trigger = trg.value; redraw(); }; hd.appendChild(fld('Kiểu điền', trg)); }
      hd.appendChild(fld('Vai trò điền', fr)); hd.appendChild(fld('Vai trò xác nhận', cr)); hd.appendChild(fld('Thứ tự trên danh sách', so));
      hd.appendChild(h('div', { class: 'csfld wide' }, [h('span', { text: 'Thông báo' }), h('div', { class: 'cschkrow' }, [
        h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: D.notify.onAbnormal, onchange: function (e) { D.notify.onAbnormal = e.target.checked; } }), ' Khi bất thường']),
        h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: D.notify.onLate, onchange: function (e) { D.notify.onLate = e.target.checked; } }), ' Khi quá hạn'])])]));
      body.appendChild(hd);
      if (T.kind === 'Machine') {
        var allM = !T.targetList.length;
        body.appendChild(h('div', { class: 'csfld wide' }, [h('span', { text: 'Máy áp dụng ' + (allM ? '(không tích = tất cả máy)' : '(' + T.targetList.length + ' máy)') }),
          h('div', { class: 'chks scroll' }, S.machines.map(function (m) {
            return h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: T.targetList.indexOf(m.id) >= 0, onchange: function (e) {
              var i = T.targetList.indexOf(m.id); if (e.target.checked && i < 0) T.targetList.push(m.id); if (!e.target.checked && i >= 0) T.targetList.splice(i, 1); } }), ' ' + m.label]); }))]));
      } else if (T.kind !== 'Mold') {
        var ta = h('textarea', { rows: 3, style: 'width:100%;font:inherit', placeholder: 'Mỗi dòng một đối tượng (ví dụ Line 1, Line 2)', oninput: function (e) { T.targetList = e.target.value.split(/\r?\n/).map(function (x) { return x.trim(); }).filter(Boolean); } });
        ta.value = (T.targetList || []).join('\n'); body.appendChild(h('div', { class: 'csfld wide' }, [h('span', { text: 'Danh sách đối tượng' }), ta]));
      }
      // ---- cột
      if (D.trigger === 'moldchange') {
        body.appendChild(h('h4', { class: 'cssec', text: '2. Cột' }));
        body.appendChild(h('div', { class: 'hint', text: 'Kiểu "Bắt buộc sau thay khuôn": phiếu mở khi lắp khuôn, không theo giờ – giữ 1 cột.' }));
      } else body.appendChild(h('h4', { class: 'cssec', text: '2. Cột (ngày / ca / khung giờ) – ' + D.slots.length + ' cột' }));
      var sb = h('div', { class: 'csslots' });
      D.slots.forEach(function (s, i) {
        var lb = h('input', { type: 'text', value: s.label, maxlength: 40, placeholder: 'Ngày / Ca 1 / 9h', oninput: function (e) { s.label = e.target.value; } });
        var du = h('input', { type: 'time', value: s.due, onchange: function (e) { s.due = e.target.value; } });
        var nx = h('input', { type: 'checkbox', checked: s.nextDay, onchange: function (e) { s.nextDay = e.target.checked; } });
        var gr = numInput('int', { value: s.grace }); gr.oninput = function () { s.grace = Number(gr.value || 0); };
        var ob = numInput('int', { value: s.openBefore }); ob.oninput = function () { s.openBefore = Number(ob.value || 0); };
        var e = BAD.get(s); if (e) (e.f === 'due' ? du : lb).classList.add('bad');
        sb.appendChild(h('div', { class: 'csslotrow' + (e ? ' bad' : ''), 'data-s': i }, [h('b', { class: 'csno', text: (i + 1) + '.' }), fld('Tên cột *', lb), fld('Giờ hạn *', du),
          fld('Cho trễ (phút)', gr, 'sm'), fld('Mở trước (phút)', ob, 'sm'), h('label', { class: 'chk csnext' }, [nx, ' Sang ngày sau']),
          h('span', { class: 'csiebtns' }, [ibtn('arrow-up', 'Lên', function () { move(D.slots, i, -1); }), ibtn('arrow-down', 'Xuống', function () { move(D.slots, i, 1); }),
            ibtn('trash', 'Xóa cột', function () { if (D.slots.length < 2) { toast('Mẫu cần ít nhất 1 cột.', true); return; } D.slots.splice(i, 1); redraw(); }, 'danger')])]));
      });
      body.appendChild(sb);
      if (D.trigger !== 'moldchange') body.appendChild(h('div', { class: 'csbtnrow' }, [btn('Thêm cột', function () { D.slots.push({ key: '', label: '', due: '12:00', nextDay: false, grace: 60, openBefore: 120 }); redraw(); }, '', 'plus'),
        btn('Mẫu nhanh: 1 lần / ngày', function () { slotPreset('day'); }), btn('Mẫu nhanh: theo ca', function () { slotPreset('shift'); })]));
      // ---- hạng mục
      body.appendChild(h('h4', { class: 'cssec', text: '3. Hạng mục kiểm tra – ' + D.items.length + ' mục' }));
      var il = h('div', { class: 'csitems' });
      D.items.forEach(function (it, i) { il.appendChild(itemEditor(it, i)); });
      if (!D.items.length) il.appendChild(h('div', { class: 'empty', text: 'Chưa có hạng mục – bấm "Thêm hạng mục" hoặc "Dán nhiều dòng".' }));
      body.appendChild(il);
      body.appendChild(h('div', { class: 'csbtnrow' }, [btn('Thêm hạng mục', function () { var x = newItem(''); D.items.push(x); redraw(x, true); }, 'primary', 'plus'),
        btn('Dán nhiều dòng', pasteMany, '', 'list-check')]));
      schedPreview();
    }
    /** Cột mẫu nhanh: 'day' = 1 cột 17:00; 'shift' = mỗi ca trong Danh mục → Ca (hạn = giờ hết ca, mở từ đầu ca). */
    function slotPreset(k) {
      if (D.slots.some(function (x) { return x.key; }) && T.sheets && !confirmBox('Mẫu đã có phiếu – thay toàn bộ cột? (phiếu cũ vẫn giữ theo phiên bản cũ)')) return;
      if (k === 'day') D.slots = [{ key: '', label: 'Ngày', due: '17:00', nextDay: false, grace: 60, openBefore: 600 }];
      else {
        var sh = (state.lookups.shifts || []); if (!sh.length) { toast('Chưa có ca trong Danh mục → Ca.', true); return; }
        var m = function (t) { return +t.slice(0, 2) * 60 + +t.slice(3, 5); };
        D.slots = sh.map(function (x) { var len = (m(x.e) - m(x.s) + 1440) % 1440 || 1440; return { key: '', label: x.name, due: x.e, nextDay: m(x.e) <= m(x.s), grace: 60, openBefore: Math.min(1440, len) }; });
      }
      redraw();
    }
    function newItem(text) { var last = D.items[D.items.length - 1]; return { key: '', group: last ? last.group : '', text: text, std: '', method: '', type: 'sym', symbols: last && last.type === 'sym' ? JSON.parse(JSON.stringify(last.symbols)) : presetOkNg(), unit: '', min: null, max: null, photo: 'none', note: 'abnormal', optional: false }; }
    function presetOkNg() { return [{ code: 'O', label: 'OK', abnormal: false }, { code: 'X', label: 'NG', abnormal: true }]; }
    function presetOxdi() { return [{ code: 'O', label: 'OK', abnormal: false }, { code: 'Δ', label: 'Chú ý', abnormal: false }, { code: 'X', label: 'Hỏng', abnormal: true }, { code: 'I', label: 'Máy dừng', abnormal: false }]; }
    function symKind(it) { var c = (it.symbols || []).map(function (x) { return x.code + (x.abnormal ? '!' : ''); }).join(' '); return c === 'O X!' ? 'ox' : c === 'O Δ X! I' ? 'oxdi' : 'custom'; }
    function move(arr, i, d) { var j = i + d; if (j < 0 || j >= arr.length) return; var t = arr[i]; arr[i] = arr[j]; arr[j] = t; redraw(arr === D.items ? arr[j] : null); }
    function pasteMany() {
      dialog('Dán nhiều hạng mục', [{ name: 'txt', label: 'Mỗi dòng một hạng mục (chép từ Excel / Word). Số thứ tự đầu dòng tự bỏ.', type: 'json' }], function (v) {
        var add = v.txt.split(/\r?\n/).map(function (x) { return x.trim(); }).filter(Boolean), first = null;
        add.forEach(function (x) { var it = newItem(x.replace(/^\d+[\.\)]\s*/, '')); if (!first) first = it; D.items.push(it); });
        redraw(first); if (add.length) toast('Đã thêm ' + add.length + ' hạng mục.'); }, { okText: 'Thêm' });
    }
    function itemEditor(it, i) {
      var e = BAD.get(it), c = h('div', { class: 'csie' + (e ? ' bad' : ''), 'data-i': i });
      function inp(v, ph, fn, ml, cls) { return h('input', { type: 'text', value: v || '', placeholder: ph, class: cls || '', maxlength: ml || 300, oninput: function (ev) { fn(ev.target.value); } }); }
      var txt = inp(it.text, 'Nội dung kiểm tra *', function (v) { it.text = v; }, 300, 'csietext' + (e && e.f === 'text' ? ' bad' : ''));
      c.appendChild(h('div', { class: 'csiehead' }, [h('b', { class: 'csno', text: (i + 1) + '.' }), txt, h('span', { class: 'csiebtns' }, [
        ibtn('arrow-up', 'Lên', function () { move(D.items, i, -1); }), ibtn('arrow-down', 'Xuống', function () { move(D.items, i, 1); }),
        ibtn('copy', 'Nhân bản', function () { var x = JSON.parse(JSON.stringify(it)); x.key = ''; D.items.splice(i + 1, 0, x); redraw(x, true); }),
        ibtn('trash', 'Xóa hạng mục', function () { if (it.text && !confirmBox('Xóa hạng mục "' + it.text + '"?')) return; D.items.splice(i, 1); redraw(); }, 'danger')])]));
      if (e) c.appendChild(h('div', { class: 'csieerr', text: e.m }));
      // kết quả: 3 nút chọn kiểu + cấu hình ngay bên cạnh
      var res = h('div', { class: 'csieline' });
      var seg = h('span', { class: 'csseg' }, [['sym', 'Ký hiệu'], ['num', 'Số đo'], ['text', 'Văn bản']].map(function (x) {
        return h('button', { type: 'button', class: it.type === x[0] ? 'on' : '', text: x[1], onclick: function () {
          if (it.type === x[0]) return; it.type = x[0]; if (it.type === 'sym' && !(it.symbols && it.symbols.length)) it.symbols = presetOkNg(); redraw(); } }); }));
      res.appendChild(seg);
      if (it.type === 'sym') {
        var sk = symKind(it), ps = sel([{ id: 'ox', name: 'O / X (OK / NG)' }, { id: 'oxdi', name: 'O Δ X I (OK / Chú ý / Hỏng / Máy dừng)' }, { id: 'custom', name: 'Tùy chỉnh…' }], sk);
        ps.onchange = function () { if (ps.value === 'ox') it.symbols = presetOkNg(); else if (ps.value === 'oxdi') it.symbols = presetOxdi(); else OPEN.add(it.symbols || (it.symbols = [])); redraw(); };
        res.appendChild(ps);
      } else if (it.type === 'num') {
        var mn = numInput('num', { value: it.min === null || it.min === undefined ? '' : it.min, placeholder: 'Từ', class: e && e.f === 'min' ? 'bad' : '' }),
          mx = numInput('num', { value: it.max === null || it.max === undefined ? '' : it.max, placeholder: 'Đến', class: e && e.f === 'min' ? 'bad' : '' });
        mn.oninput = function () { it.min = mn.value === '' ? null : Number(mn.value.replace(',', '.')); }; mx.oninput = function () { it.max = mx.value === '' ? null : Number(mx.value.replace(',', '.')); };
        res.appendChild(h('span', { class: 'csrange' }, [mn, h('span', { text: '–' }), mx, inp(it.unit, 'Đơn vị', function (v) { it.unit = v; }, 12, 'csunitin')]));
      } else res.appendChild(h('span', { class: 'hint', text: 'Người điền ghi chữ tự do' }));
      c.appendChild(res);
      if (it.type === 'sym' && (symKind(it) === 'custom' || OPEN.has(it.symbols))) {
        var sl = h('div', { class: 'cssyms' });
        (it.symbols || []).forEach(function (s, k) {
          sl.appendChild(h('span', { class: 'cssymed' }, [inp(s.code, 'Mã', function (v) { s.code = v; }, 4, 'cssymcode'), inp(s.label, 'Tên (OK, NG…)', function (v) { s.label = v; }, 30),
            h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: s.abnormal, onchange: function (ev) { s.abnormal = ev.target.checked; } }), ' Bất thường']),
            ibtn('x', 'Bỏ ký hiệu', function () { it.symbols.splice(k, 1); redraw(); })]));
        });
        if ((it.symbols || []).length < 8) sl.appendChild(btn('Ký hiệu', function () { it.symbols.push({ code: '', label: '', abnormal: false }); redraw(); }, '', 'plus'));
        c.appendChild(sl);
      }
      // chi tiết (gập): nhóm, tiêu chuẩn, phương pháp, ảnh, ghi chú, bắt buộc
      var PH = { none: '', always: 'ảnh luôn cần', abnormal: 'ảnh khi bất thường' }, NO = { none: '', abnormal: 'ghi chú khi bất thường' };
      var sum = [it.group && 'Nhóm: ' + it.group, it.std && 'TC: ' + it.std, PH[it.photo], NO[it.note], it.optional && 'không bắt buộc'].filter(Boolean).join(' · ');
      var open = OPEN.has(it);
      c.appendChild(h('button', { type: 'button', class: 'csmore', onclick: function () { if (open) OPEN.delete(it); else OPEN.add(it); redraw(); } },
        [tiIcon(open ? 'chevron-down' : 'chevron-right'), h('span', { text: 'Chi tiết' }), h('small', { text: sum || 'nhóm, tiêu chuẩn, ảnh, ghi chú…' })]));
      if (open) {
        var photo = sel([{ id: 'none', name: 'Không cần' }, { id: 'always', name: 'Luôn cần' }, { id: 'abnormal', name: 'Khi bất thường' }], it.photo); photo.onchange = function () { it.photo = photo.value; };
        var note = sel([{ id: 'none', name: 'Không cần' }, { id: 'abnormal', name: 'Bắt buộc khi bất thường' }], it.note); note.onchange = function () { it.note = note.value; };
        c.appendChild(h('div', { class: 'csiedet' }, [fld('Nhóm', inp(it.group, 'Ví dụ: An toàn', function (v) { it.group = v; }, 60)),
          fld('Tiêu chuẩn', inp(it.std, 'Ví dụ: Không rò rỉ', function (v) { it.std = v; })), fld('Phương pháp', inp(it.method, 'Ví dụ: Nhìn, bấm thử', function (v) { it.method = v; }, 100)),
          fld('Ảnh', photo), fld('Ghi chú', note),
          h('label', { class: 'chk csopt' }, [h('input', { type: 'checkbox', checked: it.optional, onchange: function (ev) { it.optional = ev.target.checked; } }), ' Không bắt buộc điền'])]));
      }
      return c;
    }
    /** Kiểm tra trước khi lưu – giống máy chủ; trả danh sách lỗi và đánh dấu ô / hạng mục / cột sai. */
    function validate() {
      var errs = []; BAD = new WeakMap(); badHead = {};
      if (!String(T.name || '').trim()) { badHead.name = 1; errs.push({ m: 'Chưa nhập tên mẫu.', go: '.cshdr' }); }
      if (T.kind !== 'Machine' && T.kind !== 'Mold' && !(T.targetList || []).length) errs.push({ m: 'Chưa nhập danh sách đối tượng.', go: '.cshdr' });
      var labels = {};
      D.slots.forEach(function (sl, i) {
        var m = !String(sl.label || '').trim() ? 'Cột ' + (i + 1) + ' chưa có tên.' : labels[sl.label.trim().toLowerCase()] ? 'Tên cột "' + sl.label + '" bị trùng.' : !/^\d\d:\d\d$/.test(sl.due || '') ? 'Cột "' + sl.label + '" chưa có giờ hạn.' : null;
        if (m) { BAD.set(sl, { m: m, f: /giờ/.test(m) ? 'due' : 'label' }); errs.push({ m: m, go: '.csslotrow[data-s="' + i + '"]' }); }
        if (sl.label) labels[sl.label.trim().toLowerCase()] = 1;
      });
      if (!D.items.length) errs.push({ m: 'Mẫu cần ít nhất 1 hạng mục.', go: '.csitems' });
      D.items.forEach(function (it, i) {
        var n = 'Hạng mục ' + (i + 1), m = null, f = '';
        if (!String(it.text || '').trim()) { m = n + ': chưa nhập nội dung kiểm tra.'; f = 'text'; }
        else if (it.type === 'sym') {
          var codes = {}, bad = (it.symbols || []).length < 1 ? 'chưa có ký hiệu' : null;
          (it.symbols || []).forEach(function (x) { var c2 = String(x.code || '').trim(); if (!c2) bad = 'có ký hiệu để trống mã'; else if (codes[c2]) bad = 'ký hiệu "' + c2 + '" bị trùng'; codes[c2] = 1; });
          if (bad) { m = n + ' "' + it.text + '": ' + bad + '.'; f = 'sym'; OPEN.add(it.symbols); }
        } else if (it.type === 'num' && it.min !== null && it.max !== null && it.min !== undefined && it.max !== undefined && (isNaN(it.min) || isNaN(it.max) || it.min > it.max)) {
          m = n + ' "' + it.text + '": giới hạn "Từ" phải nhỏ hơn hoặc bằng "Đến".'; f = 'min'; }
        if (m) { BAD.set(it, { m: m, f: f }); errs.push({ m: m, go: '.csie[data-i="' + i + '"]' }); }
      });
      return errs;
    }
    function showErrs(errs) {
      clear(err); if (!errs.length) return;
      err.appendChild(h('b', { text: 'Cần sửa ' + errs.length + ' chỗ (bấm để tới):' }));
      errs.slice(0, 12).forEach(function (x) { err.appendChild(h('a', { href: '#', class: 'cserrlink', text: '• ' + x.m, onclick: function (ev) { ev.preventDefault(); setMode('ed'); var t = body.querySelector(x.go); if (t) t.scrollIntoView({ block: 'center', behavior: 'smooth' }); } })); });
      setMode('ed'); setTimeout(function () { var t0 = body.querySelector(errs[0].go); if (t0) t0.scrollIntoView({ block: 'center', behavior: 'smooth' }); }, 120);   // sau khi keepScroll trả vị trí
    }
    var wrap = h('div', { class: 'body csedwrap mode-ed' });
    var tabs = h('div', { class: 'csxtabs' }), modes = h('div', { class: 'csxmodes' });
    function tabBtns(el, list, cur, fn) {
      clear(el); list.forEach(function (x) { el.appendChild(h('button', { type: 'button', class: 'btn' + (x[0] === cur ? ' primary' : ''), text: x[1], onclick: function () { fn(x[0]); } })); });
    }
    function setPv(m) { pvMode = m; tabBtns(tabs, [['paper', 'Tờ giấy'], ['phone', 'Điện thoại']], m, setPv); csxPreview(pv, T, m); }
    function setMode(m) { wrap.className = 'body csedwrap mode-' + m; tabBtns(modes, [['ed', 'Soạn'], ['pv', 'Xem trước']], m, setMode); }
    wrap.appendChild(body); wrap.appendChild(h('div', { class: 'csprev' }, [tabs, pv]));
    setPv('paper'); setMode('ed');
    drawBody();
    if (imp) applyImport(imp);
    var xbar = h('div', { class: 'csxbar' }, [
      btn('Tải Excel', function () { download(csxBook(T, S.machines), 'CheckSheet_' + csAscii(T.name || 'Mau') + '.xlsx'); }),
      btn('Nạp từ Excel', function () { csxPickFile(S.machines, applyImport); }), modes]);
    var okBtn = btn('Lưu (phiên bản mới)', function () {
      if (okBtn.disabled) return;
      var errs = validate(); keepScroll(body, drawBody);          // kiểm tra trước khi gửi, đánh dấu chỗ sai (26/11/2026)
      if (errs.length) { showErrs(errs); return; }
      err.textContent = ''; okBtn.disabled = true;                // bấm 2 lần: không tạo 2 mẫu / 2 phiên bản (24/11/2026)
      var b = { id: T.id, name: T.name, docCode: T.docCode, kind: T.kind, targetList: T.targetList, fillRole: T.fillRole, confirmRole: T.confirmRole, sort: T.sort, def: D };
      api('POST', '/api/checksheet-admin/templates', b).then(function (r) { toast(r.newVersion === false ? 'Không có thay đổi nội dung mẫu.' : 'Đã lưu.'); close(true); load(); }, function (e) { okBtn.disabled = false; err.textContent = e.message; });
    }, 'primary');
    var dlg = h('div', { class: 'dialog wide csdlg' }, [h('h3', { text: T.id ? 'Sửa mẫu: ' + T.name : 'Thêm mẫu check sheet' }), xbar, wrap, err, h('div', { class: 'foot' }, [btn('Hủy', function () { close(); }), okBtn])]);
    ov = h('div', { class: 'overlay' }, dlg); document.body.appendChild(ov);
  }
  load();
}

// ============================================================ Hỏi đáp với Trợ lý AI MES
var AI_ROLE_RANK = { viewer: 0, office: 1, supervisor: 2, engineer: 3, admin: 4 };
var _aiChat = null;

function aiChatCanUse() {
  var u = state.user;
  if (!u || Number(sysv('agentChatDailyTokens')) <= 0) return false;
  var minStr = String(sysv('agentChatMinRole') || 'Supervisor').trim().toLowerCase();
  var minRank = AI_ROLE_RANK[minStr] !== undefined ? AI_ROLE_RANK[minStr] : 2;
  var uRank = AI_ROLE_RANK[String(u.role).toLowerCase()] !== undefined ? AI_ROLE_RANK[String(u.role).toLowerCase()] : -1;
  return uRank >= minRank;
}

function aiChatPageCtx() {
  var h0 = String(location.hash || '#overview');
  var parts = h0.replace(/^#/, '').split('?'), id = parts[0] || '', params = {};
  (parts[1] || '').split('&').forEach(function (kv) {
    var a = kv.split('=');
    if (a[0]) params[decodeURIComponent(a[0])] = decodeURIComponent(a[1] || '');
  });
  var mVal = id === 'machine' ? params.id : params.machine;
  var ctx = h0;
  if (mVal) {
    var ms = (state.lookups && state.lookups.machines) || [];
    var m = ms.filter(function (x) { return String(x.id) === String(mVal); })[0];
    if (m && m.name && ctx.indexOf(m.name) < 0) ctx += ' (' + m.name + ')';
  }
  return ctx.slice(0, 200);
}

function aiChatInline(parent, text) {
  var s = String(text || ''), pos = 0;
  while (pos < s.length) {
    var a = s.indexOf('**', pos);
    if (a < 0) { parent.appendChild(document.createTextNode(s.slice(pos))); break; }
    var b = s.indexOf('**', a + 2);
    if (b < 0) { parent.appendChild(document.createTextNode(s.slice(pos))); break; }
    if (a > pos) parent.appendChild(document.createTextNode(s.slice(pos, a)));
    parent.appendChild(h('strong', { text: s.slice(a + 2, b) }));
    pos = b + 2;
  }
}

function aiChatRenderAnswer(box, text) {
  clear(box);
  var lines = String(text || '').replace(/\r\n?/g, '\n').split('\n'), ul = null;
  lines.forEach(function (line) {
    var m = /^\s*[-*•]\s+(.*)$/.exec(line);
    if (m) {
      if (!ul) { ul = h('ul', { class: 'aichat-ul' }); box.appendChild(ul); }
      var li = h('li');
      aiChatInline(li, m[1]);
      ul.appendChild(li);
      return;
    }
    ul = null;
    if (!line.trim()) { box.appendChild(h('div', { class: 'aichat-gap' })); return; }
    var row = h('div', { class: 'aichat-line' });
    aiChatInline(row, line);
    box.appendChild(row);
  });
}

function aiChatStop() {
  if (!_aiChat) return;
  _aiChat.stop();
  _aiChat = null;
}

function aiChatInit(shellEl) {
  aiChatStop();
  if (!shellEl || !aiChatCanUse()) return;

  var storeKey = 'mes.aichat.tid.' + ((state.user && state.user.userName) || '');
  function loadTid() { try { return sessionStorage.getItem(storeKey) || ''; } catch (e) { return ''; } }
  function saveTid(v) {
    try { if (v) sessionStorage.setItem(storeKey, v); else sessionStorage.removeItem(storeKey); } catch (e) { }
  }

  var S = {
    open: false,
    threadsOpen: false,
    tid: loadTid(),
    items: [],
    threads: null,
    workerRunning: true,
    installed: true,
    enabled: true,
    usedToday: null,
    limitToday: null,
    sending: false,
    timer: null,
    seq: 0
  };

  var quotaEl = h('span', { class: 'aichat-quota' });
  var histBtn = h('button', { type: 'button', class: 'aichat-hbtn', title: 'Các cuộc hỏi trước', 'aria-label': 'Các cuộc hỏi trước', onclick: function () { toggleThreads(); } }, tiIcon('history'));
  var newBtn = h('button', { type: 'button', class: 'aichat-hbtn aichat-new', title: 'Cuộc mới', 'aria-label': 'Cuộc mới', onclick: function () { newThread(); } }, [tiIcon('plus'), h('span', { text: 'Cuộc mới' })]);
  var closeBtn = h('button', { type: 'button', class: 'aichat-hbtn', title: 'Đóng', 'aria-label': 'Đóng', onclick: function () { setOpen(false); } }, tiIcon('x'));
  var headEl = h('div', { class: 'aichat-head' }, [
    h('span', { class: 'aichat-title' }, [tiIcon('message-chatbot'), h('span', { text: 'Trợ lý AI' })]),
    quotaEl,
    h('div', { class: 'aichat-acts' }, [histBtn, newBtn, closeBtn])
  ]);

  var warnEl = h('div', { class: 'aichat-warn', style: 'display:none' });
  var threadsEl = h('div', { class: 'aichat-threads', style: 'display:none' });
  var msgsEl = h('div', { class: 'aichat-msgs' });
  var inputEl = h('textarea', { class: 'aichat-in', rows: 2, maxlength: 2000, placeholder: 'Hỏi về máy, OEE, dừng máy…' });
  var sendBtn = h('button', { type: 'button', class: 'btn primary aichat-send', title: 'Gửi câu hỏi', onclick: function () { sendQuestion(); } }, [tiIcon('send'), h('span', { text: 'Gửi' })]);
  var footEl = h('div', { class: 'aichat-foot' }, [inputEl, sendBtn]);

  var panel = h('div', { class: 'aichat-panel', role: 'dialog', 'aria-label': 'Hỏi đáp Trợ lý AI' }, [headEl, warnEl, threadsEl, msgsEl, footEl]);
  var fab = h('button', { type: 'button', class: 'aichat-fab', title: 'Hỏi Trợ lý AI', 'aria-label': 'Hỏi Trợ lý AI', onclick: function () { setOpen(!S.open); } }, tiIcon('message-chatbot'));

  shellEl.appendChild(fab);
  shellEl.appendChild(panel);

  function hasWaiting() {
    return S.items.some(function (it) { return it.Status === 'PENDING' || it.Status === 'RUNNING'; });
  }

  function stopPoll() {
    if (S.timer && S.timer.stop) S.timer.stop();
    S.timer = null;
  }

  function syncPoll() {
    if (S.open && state.user && hasWaiting()) {
      if (!S.timer) S.timer = pollLoop(function () { return refresh(false); }, 2500);
    } else {
      stopPoll();
    }
  }

  function renderHeaderStatus() {
    quotaEl.textContent = S.limitToday > 0 ? (S.usedToday || 0) + '/' + S.limitToday : '';
    var msg = !S.installed ? 'Chưa cài đặt bảng dữ liệu hỏi đáp trên máy chủ.'
      : !S.enabled ? 'Trợ lý hỏi đáp đang tắt.'
      : !S.workerRunning ? 'Trợ lý đang ngoại tuyến – câu hỏi sẽ chờ xử lý.' : '';
    clear(warnEl);
    if (msg) {
      warnEl.appendChild(tiIcon('alert-triangle'));
      warnEl.appendChild(h('span', { text: msg }));
      warnEl.style.display = '';
    } else {
      warnEl.style.display = 'none';
    }
    var dis = !S.installed || !S.enabled;
    inputEl.disabled = dis;
    sendBtn.disabled = S.sending || dis;
  }

  function renderMsgs(scrollBottom) {
    var nearBot = scrollBottom || (msgsEl.scrollHeight - msgsEl.scrollTop - msgsEl.clientHeight < 48);
    clear(msgsEl);
    if (!S.items.length) {
      msgsEl.appendChild(h('div', { class: 'aichat-empty', text: 'Chưa có câu hỏi trong cuộc hội thoại này.' }));
    } else {
      S.items.forEach(function (it) {
        msgsEl.appendChild(h('div', { class: 'aichat-msg user' }, [
          h('div', { class: 'aichat-bubble', text: it.Question || '' }),
          it.CreatedAt ? h('div', { class: 'aichat-time', text: fmtDT(it.CreatedAt) }) : null
        ]));
        if (it.Status === 'PENDING' || it.Status === 'RUNNING') {
          msgsEl.appendChild(h('div', { class: 'aichat-msg bot' }, [
            h('div', { class: 'aichat-bubble wait' }, [h('span', { class: 'aichat-dot' }), h('span', { text: 'Đang trả lời…' })])
          ]));
        } else if (it.Status === 'ERROR') {
          msgsEl.appendChild(h('div', { class: 'aichat-msg bot' }, [
            h('div', { class: 'aichat-bubble err', text: it.ErrorText || 'Không trả lời được câu hỏi.' }),
            it.AnsweredAt ? h('div', { class: 'aichat-time', text: fmtDT(it.AnsweredAt) }) : null
          ]));
        } else {
          var ansBox = h('div', { class: 'aichat-bubble' });
          aiChatRenderAnswer(ansBox, it.Answer || '');
          msgsEl.appendChild(h('div', { class: 'aichat-msg bot' }, [
            ansBox,
            it.AnsweredAt ? h('div', { class: 'aichat-time', text: fmtDT(it.AnsweredAt) }) : null
          ]));
        }
      });
    }
    if (nearBot) setTimeout(function () { msgsEl.scrollTop = msgsEl.scrollHeight; }, 0);
  }

  function renderThreads() {
    clear(threadsEl);
    threadsEl.style.display = S.threadsOpen ? '' : 'none';
    if (!S.threadsOpen) return;
    if (!S.threads) {
      threadsEl.appendChild(h('div', { class: 'aichat-thrempty', text: 'Đang tải…' }));
      return;
    }
    if (!S.threads.length) {
      threadsEl.appendChild(h('div', { class: 'aichat-thrempty', text: 'Chưa có cuộc hỏi đáp nào.' }));
      return;
    }
    S.threads.forEach(function (t) {
      var id = String(t.ThreadId || '');
      threadsEl.appendChild(h('button', {
        type: 'button',
        class: 'aichat-thritem' + (id === S.tid ? ' on' : ''),
        onclick: function () {
          S.tid = id;
          saveTid(id);
          S.threadsOpen = false;
          renderThreads();
          refresh(true);
        }
      }, [
        h('span', { class: 'aichat-thrq', text: t.FirstQuestion || '(Cuộc hỏi đáp)' }),
        h('small', { class: 'aichat-thrmeta', text: (t.MessageCount || 0) + ' câu · ' + fmtDT(t.LastAt || t.CreatedAt) })
      ]));
    });
  }

  function refresh(scrollBottom) {
    if (!state.user || !S.open) return Promise.resolve();
    var mySeq = ++S.seq, tidAtCall = S.tid;
    var url = '/api/agent/chat' + (tidAtCall ? '?' + qs({ threadId: tidAtCall }) : '');
    return api('GET', url).then(function (d) {
      if (!state.user || !_aiChat || S.seq !== mySeq || S.tid !== tidAtCall) return;
      S.installed = d.installed !== false;
      S.enabled = d.enabled !== false;
      S.workerRunning = !!d.workerRunning;
      S.usedToday = d.usedToday;
      S.limitToday = d.limitToday;
      if (tidAtCall) S.items = d.items || [];
      renderHeaderStatus();
      renderMsgs(scrollBottom);
      syncPoll();
    }, function (e) {
      if (e && e.status === 400 && S.tid) {
        S.tid = ''; saveTid(''); S.items = [];
        renderMsgs(false);
        stopPoll();
      }
    });
  }

  function toggleThreads() {
    S.threadsOpen = !S.threadsOpen;
    if (!S.threadsOpen) { renderThreads(); return; }
    S.threads = null;
    renderThreads();
    api('GET', '/api/agent/chat/threads').then(function (d) {
      if (!_aiChat) return;
      S.threads = d.threads || [];
      renderThreads();
    }, function (e) {
      S.threads = [];
      renderThreads();
      fail(e);
    });
  }

  function newThread() {
    S.seq++;
    S.tid = '';
    saveTid('');
    S.items = [];
    S.threadsOpen = false;
    stopPoll();
    renderThreads();
    renderMsgs(true);
    inputEl.focus();
  }

  function sendQuestion() {
    if (S.sending || !S.installed || !S.enabled) return;
    var q = inputEl.value.trim();
    if (!q) return;
    S.sending = true;
    renderHeaderStatus();
    api('POST', '/api/agent/ask', { threadId: S.tid || '', question: q, pageCtx: aiChatPageCtx() }).then(function (r) {
      S.sending = false;
      if (!_aiChat) return;
      inputEl.value = '';
      if (r.threadId) { S.tid = String(r.threadId); saveTid(S.tid); }
      S.usedToday = r.usedToday;
      S.limitToday = r.limitToday;
      S.threadsOpen = false;
      renderThreads();
      if (!S.items.some(function (x) { return x.Id === r.id; })) {
        S.items.push({ Id: r.id, ThreadId: S.tid, Question: q, Status: 'PENDING', Answer: null, ErrorText: null, CreatedAt: localInput(new Date()) + ':00' });
      }
      renderHeaderStatus();
      renderMsgs(true);
      syncPoll();
      refresh(false);
    }, function (e) {
      S.sending = false;
      if (_aiChat) renderHeaderStatus();
      fail(e);
    });
  }

  function setOpen(on) {
    S.open = !!on;
    panel.classList.toggle('open', S.open);
    fab.classList.toggle('on', S.open);
    if (S.open) {
      renderHeaderStatus();
      renderMsgs(true);
      refresh(true);
      setTimeout(function () { if (S.open) inputEl.focus(); }, 0);
    } else {
      S.threadsOpen = false;
      renderThreads();
      stopPoll();
    }
  }

  inputEl.addEventListener('keydown', function (e) {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      sendQuestion();
    }
  });

  function onKey(e) {
    if (e.key === 'Escape' && S.open && !document.querySelector('.overlay')) setOpen(false);
  }
  document.addEventListener('keydown', onKey);

  _aiChat = {
    stop: function () {
      stopPoll();
      document.removeEventListener('keydown', onKey);
      if (fab.parentNode) fab.parentNode.removeChild(fab);
      if (panel.parentNode) panel.parentNode.removeChild(panel);
    }
  };
}


boot();
