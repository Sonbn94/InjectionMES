/* InjectionMES – service worker (chỉ chạy khi trang mở bằng HTTPS).
   Giao diện: lấy mới từ server trước, mất mạng thì dùng bản đã lưu. API: luôn hỏi server, không lưu. */
var CACHE = 'mes-shell-1dda1ab5';
/* DongGoi.ps1 thay 1dda1ab5 bằng mã băm app.js+app.css trong BẢN COPY vào gói; chạy trực tiếp từ nguồn thì chuỗi này vô hại. */
var SHELL = ['/', '/index.html', '/js/ai-chat.js?v=1dda1ab5', '/js/fanuc-screen.js?v=1dda1ab5', '/js/sumi-screen.js?v=1dda1ab5', '/js/xlsx-io.js?v=1dda1ab5', '/js/checksheet-equip.js?v=1dda1ab5', '/js/checksheet.js?v=1dda1ab5', '/js/oee-shothour.js?v=1dda1ab5', '/js/kpi-equip.js?v=1dda1ab5', '/js/downtime-handover.js?v=1dda1ab5', '/js/moldshot-qr.js?v=1dda1ab5', '/js/catalog-qrgen.js?v=1dda1ab5', '/js/sys-upload-users.js?v=1dda1ab5', '/js/sys-config-backup.js?v=1dda1ab5', '/js/analysis-rejects.js?v=1dda1ab5', '/js/reports-comm.js?v=1dda1ab5', '/app.js?v=1dda1ab5', '/app.css?v=1dda1ab5', '/manifest.webmanifest', '/favicon.ico', '/icon-192.png', '/icon-512.png', '/apple-touch-icon.png', '/tabler-icons.json', '/jsQR.js'];
var NET_WAIT_MS = 4000;
self.addEventListener('install', function (e) {
  e.waitUntil(caches.open(CACHE).then(function (c) { return c.addAll(SHELL); }).then(function () { return self.skipWaiting(); }));
});
self.addEventListener('activate', function (e) {
  e.waitUntil(caches.keys().then(function (ks) { return Promise.all(ks.filter(function (k) { return k !== CACHE; }).map(function (k) { return caches.delete(k); })); })
    .then(function () { return self.clients.claim(); }));
});
self.addEventListener('fetch', function (e) {
  var req = e.request, u = new URL(req.url);
  if (req.method !== 'GET' || u.origin !== location.origin || u.pathname.indexOf('/api/') === 0) return;
  var inShell = SHELL.indexOf(u.pathname + u.search) >= 0;   // đúng url trong SHELL (kể cả ?v=…); '/?r=1' không được lưu
  var isNav = req.mode === 'navigate';
  var net = fetch(req).then(function (r) {
    if (r.ok && inShell) { var cp = r.clone(); caches.open(CACHE).then(function (c) { c.put(req, cp); }); }   // chỉ lưu file trong SHELL
    return r;
  });
  e.waitUntil(net.catch(function () { }));   // mạng về muộn vẫn cập nhật cache nền
  e.respondWith(new Promise(function (resolve) {
    var done = false;
    function give(r) { if (!done) { done = true; resolve(r); } }
    function fromCache() {
      return caches.match(req).then(function (m) {
        if (m) return m;
        if (isNav && (u.pathname === '/' || u.pathname === '/index.html')) return caches.match('/index.html');   // chỉ điều hướng vào app mới trả index.html
        return null;
      });
    }
    var t = setTimeout(function () { fromCache().then(function (m) { if (m) give(m); }); }, NET_WAIT_MS);   // Wi-Fi yếu: quá 4 s dùng bản đã lưu
    net.then(function (r) { clearTimeout(t); give(r); }, function () {
      clearTimeout(t);
      fromCache().then(function (m) { give(m || Response.error()); });
    });
  }));
});

/* Thông báo đẩy (19/11/2026): máy chủ MesWeb gửi qua Web Push → hiện thông báo; bấm vào → mở / chuyển app tới đúng trang. */
self.addEventListener('push', function (e) {
  var d = {};
  try { d = e.data ? e.data.json() : {}; } catch (x) { d = { title: 'InjectionMES', body: e.data ? e.data.text() : '' }; }
  e.waitUntil(self.registration.showNotification(d.title || 'InjectionMES', {
    body: d.body || '', tag: d.tag || undefined, renotify: !!d.tag, icon: '/icon-192.png', badge: '/icon-192.png',
    data: { url: d.url || '#overview' }, requireInteraction: !!d.urgent, vibrate: d.urgent ? [300, 100, 300, 100, 300] : [200]
  }));
});
self.addEventListener('notificationclick', function (e) {
  e.notification.close();
  var go = (e.notification.data && e.notification.data.url) || '#overview';
  e.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(function (cs) {
    for (var i = 0; i < cs.length; i++) {
      if (new URL(cs[i].url).origin === location.origin && 'focus' in cs[i]) { cs[i].postMessage({ go: go }); return cs[i].focus(); }
    }
    var target = '/#overview';
    try {
      if (typeof go === 'string' && go.charAt(0) === '#') target = '/' + go;
      else if (typeof go === 'string' && go.charAt(0) === '/') { var gu = new URL(go, location.origin); if (gu.origin === location.origin) target = gu.pathname + gu.search + gu.hash; }
    } catch (x) { }
    return self.clients.openWindow(target);
  }));
});
