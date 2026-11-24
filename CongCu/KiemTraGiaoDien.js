// KIỂM TRA GIAO DIỆN tự động (19/11/2026). Chỉ chép vào wwwroot của bản thử (binThuWeb), KHÔNG đưa vào gói cập nhật.
// Dùng: đăng nhập bản thử → trong console trang: s=document.createElement("script"); s.src="KiemTraGiaoDien.js"; document.head.appendChild(s); rồi __runAudit() → xem window.__res ({} = không lỗi).
// Chạy ở nhiều cỡ: 1024×768, 1366×650, 1920×1080, 768×1024 (tablet – menu nằm trên), 375×812 (điện thoại). Kiểm: thanh cuộn ngang bị khuất, tràn ngang, nút/ô tràn khỏi màn hình.
window.__audit = function () {
  var vw = innerWidth, vh = innerHeight, issues = [];
  function name(e) { return (e.className && typeof e.className === 'string' ? '.' + e.className.trim().split(/\s+/).join('.') : e.tagName.toLowerCase()); }
  function path(e) { var p = []; for (var x = e; x && x !== document.body && p.length < 4; x = x.parentElement) p.unshift(name(x)); return p.join(' > '); }
  var root = document.querySelector('.overlay .dialog') || document.querySelector('#app');
  var all = Array.from(root.querySelectorAll('*')).filter(function (e) { return e.offsetParent !== null; });
  all.forEach(function (e) {
    var cs = getComputedStyle(e);
    if ((cs.overflowX === 'auto' || cs.overflowX === 'scroll') && e.scrollWidth > e.clientWidth + 2) {
      var r = e.getBoundingClientRect(), lim = vh, top = 0;
      for (var a = e.parentElement; a; a = a.parentElement) { var ac = getComputedStyle(a); if ((ac.overflowY === 'auto' || ac.overflowY === 'scroll') && a.scrollHeight > a.clientHeight + 2) { lim = Math.min(lim, a.getBoundingClientRect().bottom); top = Math.max(0, a.getBoundingClientRect().top); break; } }
      if (r.height > lim - top + 2) issues.push('HSCROLL khuất (đáy ' + Math.round(r.bottom) + ' > ' + Math.round(lim) + '): ' + path(e));
    }
    if (cs.overflowY === 'visible' && cs.maxHeight !== 'none' && e.scrollHeight > e.clientHeight + 2)   // nội dung tràn khỏi khung giới hạn cao mà không cuộn → đè lên phần dưới (19/11)
      issues.push('Tràn dọc đè phần dưới (' + e.scrollHeight + ' > ' + e.clientHeight + '): ' + path(e));
    if ((e.tagName === 'BUTTON' || e.tagName === 'INPUT' || e.tagName === 'SELECT') && e.type !== 'checkbox' && e.type !== 'file') {
      var b = e.getBoundingClientRect(), clip = false;
      for (var p = e.parentElement; p && p !== document.body; p = p.parentElement) { var pc = getComputedStyle(p); if (pc.overflowX !== 'visible') { clip = true; break; } }
      if (!clip && b.right > vw + 2) issues.push('Tràn phải màn hình (' + Math.round(b.right) + ' > ' + vw + '): ' + path(e));
    }
  });
  if (document.documentElement.scrollWidth > vw + 1) issues.push('Cả trang tràn ngang: ' + document.documentElement.scrollWidth + ' > ' + vw);
  var pg = document.querySelector('.page');
  if (pg && pg.scrollWidth > pg.clientWidth + 1) {
    var pr = pg.getBoundingClientRect();
    var bad = all.filter(function (e) { if (!pg.contains(e)) return false; var r = e.getBoundingClientRect(); if (r.right <= pr.right + 1) return false;
      for (var a = e.parentElement; a && a !== pg; a = a.parentElement) { if (getComputedStyle(a).overflowX !== 'visible') return false; } return true; });
    issues.push('Khung trang tràn ngang ' + pg.scrollWidth + ' > ' + pg.clientWidth + ': ' + bad.slice(0, 3).map(path).join(' | '));
  }
  return issues.filter(function (x, i, a) { return a.indexOf(x) === i; }).slice(0, 6);
};
window.__runAudit = async function (only) {   // only: mảng mã trang cần kiểm (bỏ trống = mọi trang)
  var ids = only || ['overview', 'lookup', 'changes', 'cond', 'alarms', 'oee', 'analysis', 'comm', 'moldshot', 'checksheet', 'checksheetcfg', 'shotreport', 'downtime', 'molds', 'rejects', 'catalog', 'users', 'access', 'audit', 'notify', 'install', 'guide'], res = {};
  window.__res = null;
  for (var id of ids) {
    location.hash = '#' + id; await new Promise(function (r) { setTimeout(r, 2500); });
    var tabs = Array.from(document.querySelectorAll('.page .tabs button'));
    var list = tabs.length ? tabs : [null];
    for (var i = 0; i < list.length; i++) {
      if (list[i]) { list[i].click(); await new Promise(function (r) { setTimeout(r, 1800); }); }
      var k = id + (list[i] ? '/' + list[i].textContent.trim() : '');
      var is = window.__audit(); if (is.length) res[k] = is;
    }
  }
  window.__res = res; return res;
};
