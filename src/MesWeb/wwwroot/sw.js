/* InjectionMES – service worker (chỉ chạy khi trang mở bằng HTTPS).
   Giao diện: lấy mới từ server trước, mất mạng thì dùng bản đã lưu. API: luôn hỏi server, không lưu. */
var CACHE = 'mes-shell-v3';
var SHELL = ['/', '/index.html', '/app.js', '/app.css', '/manifest.webmanifest', '/icon-192.png', '/icon-512.png', '/apple-touch-icon.png', '/tabler-icons.json', '/jsQR.js'];
self.addEventListener('install', function (e) {
  e.waitUntil(caches.open(CACHE).then(function (c) { return c.addAll(SHELL); }).then(function () { return self.skipWaiting(); }));
});
self.addEventListener('activate', function (e) {
  e.waitUntil(caches.keys().then(function (ks) { return Promise.all(ks.filter(function (k) { return k !== CACHE; }).map(function (k) { return caches.delete(k); })); })
    .then(function () { return self.clients.claim(); }));
});
self.addEventListener('fetch', function (e) {
  var u = new URL(e.request.url);
  if (e.request.method !== 'GET' || u.origin !== location.origin || u.pathname.indexOf('/api/') === 0) return;
  e.respondWith(fetch(e.request).then(function (r) {
    if (r.ok) { var cp = r.clone(); caches.open(CACHE).then(function (c) { c.put(e.request, cp); }); }
    return r;
  }).catch(function () {
    return caches.match(e.request).then(function (m) { return m || caches.match('/index.html'); });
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
    return self.clients.openWindow('/' + go);
  }));
});
