// KIỂM TRA GIAO DIỆN tự động (19/11/2026, mở rộng 27/11/2026). Chỉ dùng trên bản thử, KHÔNG đưa vào gói cập nhật.
// Trang web chặn eval (CSP) → dán TOÀN BỘ file này vào công cụ chạy JavaScript của trình duyệt (DevTools Console / công cụ của Claude) khi đã đăng nhập Quản trị.
// Dùng: __start(__ids) rồi chờ __done === true, xem __out ({} = không lỗi). __start(['backup']) để kiểm vài trang. __css() tải lại app.css không tải lại trang.
// Chạy ở 3 cỡ: 1366×768 (máy tính), 768×1024 (máy tính bảng – menu nằm trên), 375×812 (điện thoại).
// Kiểm: thanh cuộn ngang bị khuất dưới màn hình, nội dung tràn đè phần dưới, nút / ô tràn khỏi màn hình, chữ nút bị cắt, cả trang tràn ngang,
//       lỗi JavaScript và thông báo lỗi đỏ (toast) xuất hiện khi mở trang / bấm thẻ.
window.__jsErr = []; window.addEventListener('error', function (e) { window.__jsErr.push((e.message || '') + ' @' + (e.lineno || '')); });
new MutationObserver(function (ms) { ms.forEach(function (m) { m.addedNodes.forEach(function (n) { if (n.classList && n.classList.contains('err')) window.__jsErr.push('TOAST: ' + n.textContent); }); }); })
  .observe(document.getElementById('toast'), { childList: true });
window.__audit = function () {
  var vw = innerWidth, vh = innerHeight, issues = [];
  function name(e) { return (e.className && typeof e.className === 'string' ? '.' + e.className.trim().split(/\s+/).slice(0, 2).join('.') : e.tagName.toLowerCase()); }
  function path(e) { var p = []; for (var x = e; x && x !== document.body && p.length < 4; x = x.parentElement) p.unshift(name(x)); return p.join('>') + (e.textContent ? ' «' + e.textContent.trim().slice(0, 25) + '»' : ''); }
  var root = document.querySelector('.overlay .dialog') || document.querySelector('#app') || document.body;
  var all = Array.from(root.querySelectorAll('*')).filter(function (e) { return e.offsetParent !== null; });
  all.forEach(function (e) {
    var cs = getComputedStyle(e);
    if ((cs.overflowX === 'auto' || cs.overflowX === 'scroll') && e.scrollWidth > e.clientWidth + 2) {
      var r = e.getBoundingClientRect(), lim = vh, top = 0;
      for (var a = e.parentElement; a; a = a.parentElement) { var ac = getComputedStyle(a); if ((ac.overflowY === 'auto' || ac.overflowY === 'scroll') && a.scrollHeight > a.clientHeight + 2) { lim = Math.min(lim, a.getBoundingClientRect().bottom); top = Math.max(0, a.getBoundingClientRect().top); break; } }
      if (r.height > lim - top + 2) issues.push('HSCROLL khuất: ' + path(e));
    }
    if (cs.overflowY === 'visible' && cs.maxHeight !== 'none' && e.scrollHeight > e.clientHeight + 2) issues.push('Tràn dọc: ' + path(e));
    if (['BUTTON', 'INPUT', 'SELECT', 'A'].indexOf(e.tagName) >= 0 && e.type !== 'checkbox' && e.type !== 'file') {
      var b = e.getBoundingClientRect(), clip = false;
      for (var p = e.parentElement; p && p !== document.body; p = p.parentElement) { var pc = getComputedStyle(p); if (pc.overflowX !== 'visible') { clip = true; break; } }
      if (!clip && b.right > vw + 2) issues.push('Tràn phải: ' + path(e));
    }
    if (e.tagName === 'BUTTON' && e.scrollWidth > e.clientWidth + 3 && cs.overflow === 'hidden') issues.push('Chữ nút bị cắt: ' + path(e));
  });
  if (document.documentElement.scrollWidth > vw + 1) issues.push('Cả trang tràn ngang: ' + document.documentElement.scrollWidth + ' > ' + vw);
  return issues.filter(function (x, i, a) { return a.indexOf(x) === i; }).slice(0, 6);
};
window.__runAudit = async function (ids) {
  var res = {};
  for (var id of ids) {
    window.__jsErr.length = 0; location.hash = '#' + id; await new Promise(function (r) { setTimeout(r, 2500); });
    var tabs = Array.from(document.querySelectorAll('.page .tabs button')).filter(function (b) { return b.offsetParent !== null; });
    var list = tabs.length ? tabs : [null];
    for (var i = 0; i < list.length && i < 12; i++) {
      if (list[i]) { list[i].click(); await new Promise(function (r) { setTimeout(r, 1600); }); }
      var is = window.__audit().concat(window.__jsErr.splice(0)); if (is.length) res[id + (list[i] ? '/' + list[i].textContent.trim().slice(0, 20) : '')] = is;
    }
  }
  return res;
};
window.__ids = PAGES.filter(function (p) { return !p.hidden && canView(p); }).map(function (p) { return p.id; });   // mọi trang người đang đăng nhập được xem
window.__start = function (ids) { window.__done = false; window.__out = null; (async function () { window.__out = await __runAudit(ids || __ids); window.__done = true; })(); };
window.__css = function () { document.querySelectorAll('link[rel=stylesheet]').forEach(function (l) { l.href = l.href.replace(/\?.*$/, '') + '?v=' + Date.now(); }); };
