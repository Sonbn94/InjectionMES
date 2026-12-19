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
/** Quét nhanh (thanh dưới điện thoại, 19/11/2026): QR khuôn → lịch sử lắp / tháo + shot khuôn (nhập shot luôn); QR máy → phiếu Check sheet Thiết bị (nếu đang mở tab Thiết bị) hoặc hoạt động máy. */
function quickScan() {
  scanQr('mold', 'Quét tem QR trên khuôn hoặc máy').then(function (r) {
    var t = '&_=' + Date.now();
    if (r.kind === 'mold') location.hash = '#moldshot?mold=' + r.id + t;
    else if (r.kind === 'machine') { if (state.csQr && state.csQr(r)) return; location.hash = '#machine?id=' + r.id + t; }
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
// Bộ đếm cơ (PRACTICABLE, PROGRESSIVE…) không có tem QR → người chụp bấm "Khoanh vùng số", chạm 4 góc dãy số.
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
/** Cắt + nắn thẳng tứ giác 4 góc [tl, tr, br, bl] (tọa độ ảnh gốc) về cao H (mặc định 96px), nới 4% ngang / 10% dọc. */
function warpQuad(cv, pts, H) {
  if (!pts || pts.length !== 4) return null;
  function P(u, v) {
    var w0 = (1 - u) * (1 - v), w1 = u * (1 - v), w2 = u * v, w3 = (1 - u) * v;
    return { x: w0 * pts[0].x + w1 * pts[1].x + w2 * pts[2].x + w3 * pts[3].x, y: w0 * pts[0].y + w1 * pts[1].y + w2 * pts[2].y + w3 * pts[3].y };
  }
  var q = [P(-0.04, -0.10), P(1.04, -0.10), P(1.04, 1.10), P(-0.04, 1.10)];
  function dist(a, b) { return Math.hypot(b.x - a.x, b.y - a.y); }
  var avgW = 0.5 * (dist(q[0], q[1]) + dist(q[3], q[2])), avgH = 0.5 * (dist(q[0], q[3]) + dist(q[1], q[2]));
  if (avgW < 8 || avgH < 4) return null;
  var dstH = H || 96, dstW = Math.max(160, Math.min(640, Math.round(dstH * avgW / avgH)));
  var us = [0, dstW, dstW, 0], vs = [0, 0, dstH, dstH], a = [];
  for (var i = 0; i < 4; i++) {
    var u = us[i], v = vs[i], x = q[i].x, y = q[i].y;
    a.push([u, v, 1, 0, 0, 0, -u * x, -v * x, x]);
    a.push([0, 0, 0, u, v, 1, -u * y, -v * y, y]);
  }
  for (var col = 0; col < 8; col++) {
    var piv = col, maxV = Math.abs(a[col][col]);
    for (var r = col + 1; r < 8; r++) { if (Math.abs(a[r][col]) > maxV) { maxV = Math.abs(a[r][col]); piv = r; } }
    if (maxV < 1e-12) return null;
    if (piv !== col) { var tmp = a[col]; a[col] = a[piv]; a[piv] = tmp; }
    var diag = a[col][col];
    for (var c = col; c < 9; c++) a[col][c] /= diag;
    for (r = 0; r < 8; r++) {
      if (r === col) continue;
      var f = a[r][col];
      if (Math.abs(f) < 1e-15) continue;
      for (c = col; c < 9; c++) a[r][c] -= f * a[col][c];
    }
  }
  var h0 = a[0][8], h1 = a[1][8], h2 = a[2][8], h3 = a[3][8], h4 = a[4][8], h5 = a[5][8], h6 = a[6][8], h7 = a[7][8];
  var xs = q.map(function (p) { return p.x; }), ys = q.map(function (p) { return p.y; });
  var bx0 = Math.max(0, Math.floor(Math.min.apply(null, xs)) - 1), by0 = Math.max(0, Math.floor(Math.min.apply(null, ys)) - 1);
  var bx1 = Math.min(cv.width - 1, Math.ceil(Math.max.apply(null, xs)) + 1), by1 = Math.min(cv.height - 1, Math.ceil(Math.max.apply(null, ys)) + 1);
  var out = document.createElement('canvas'); out.width = dstW; out.height = dstH;
  var og = out.getContext('2d'), dstImg = og.createImageData(dstW, dstH), dd = dstImg.data;
  if (bx1 >= bx0 && by1 >= by0) {
    var bw = bx1 - bx0 + 1, bh = by1 - by0 + 1, sd = cv.getContext('2d').getImageData(bx0, by0, bw, bh).data;
    for (var py = 0; py < dstH; py++) {
      var vv = py + 0.5;
      for (var px = 0; px < dstW; px++) {
        var uu = px + 0.5, di = (py * dstW + px) * 4, den = h6 * uu + h7 * vv + 1;
        dd[di + 3] = 255;
        if (Math.abs(den) < 1e-9) continue;
        var sx = (h0 * uu + h1 * vv + h2) / den, sy = (h3 * uu + h4 * vv + h5) / den;
        if (sx < 0 || sy < 0 || sx > cv.width - 1 || sy > cv.height - 1) continue;
        var lx = sx - bx0, ly = sy - by0, x0 = Math.max(0, Math.floor(lx)), y0 = Math.max(0, Math.floor(ly));
        var x1 = Math.min(bw - 1, x0 + 1), y1 = Math.min(bh - 1, y0 + 1), fx = lx - x0, fy = ly - y0;
        var w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
        var i00 = (y0 * bw + x0) * 4, i10 = (y0 * bw + x1) * 4, i01 = (y1 * bw + x0) * 4, i11 = (y1 * bw + x1) * 4;
        dd[di] = Math.round(w00 * sd[i00] + w10 * sd[i10] + w01 * sd[i01] + w11 * sd[i11]);
        dd[di + 1] = Math.round(w00 * sd[i00 + 1] + w10 * sd[i10 + 1] + w01 * sd[i01 + 1] + w11 * sd[i11 + 1]);
        dd[di + 2] = Math.round(w00 * sd[i00 + 2] + w10 * sd[i10 + 2] + w01 * sd[i01 + 2] + w11 * sd[i11 + 2]);
      }
    }
  } else {
    for (var k = 3; k < dd.length; k += 4) dd[k] = 255;
  }
  og.putImageData(dstImg, 0, 0);
  return out;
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
function analyzeCounter(dataUrl, asset, moldId) {
  return dataToCanvas(dataUrl).then(function (cv) {
    return findQRs(cv).then(function (qrs) {
      var r ={ serial: null, serialQr: false, crop: null, glare: null, sharp: null, geo: null, plate: null, msg: '', level: 'ok' };
      qrs.forEach(function (q) { if (isPlateQr(q.text, asset)) r.plate = q.text; });
      var s = pickSensorQr(qrs, asset);
      var geo = { v: 1, w: cv.width, h: cv.height, qrs: qrs.map(function (q) { return { t: q.text.slice(0, 60), p: q.pts.map(function (p) { return [Math.round(p.x * 10) / 10, Math.round(p.y * 10) / 10]; }) }; }) };
      if (!s) {
        r.level = 'warn'; r.msg = 'Không thấy tem QR của bộ đếm (bộ đếm cơ không có tem) – bấm "Khoanh vùng số" rồi chạm 4 góc dãy số trên ảnh. Bộ đếm có tem QR thì chụp lại gần hơn. Vẫn ghi được.';
        r.geo = JSON.stringify(geo).slice(0, 600); return r;
      }
      var k = cropLcd(cv, s), qa = lcdQuality(k.canvas);
      r.serial = s.text.slice(0, 60); r.serialQr = true; r.crop = k.canvas.toDataURL('image/jpeg', 0.92);
      r.glare = Math.round(qa.glare * 10000) / 10000; r.sharp = Math.round(qa.sharp * 10) / 10;
      geo.lcd = k.lcd.map(function (p) { return [Math.round(p.x * 10) / 10, Math.round(p.y * 10) / 10]; }); geo.sensor = r.serial;
      var txt = JSON.stringify(geo); if (txt.length > 600) { delete geo.qrs; txt = JSON.stringify(geo); } r.geo = txt;
      var molds = (state.lookups && state.lookups.molds) || [];
      var serUp = String(r.serial || '').trim().toUpperCase();
      var curMold = moldId ? molds.filter(function (x) { return String(x.id) === String(moldId); })[0] : null;
      var bound = curMold && curMold.CounterSerial ? String(curMold.CounterSerial).trim().toUpperCase() : '';
      var otherMold = !bound && serUp ? molds.filter(function (x) { return String(x.id) !== String(moldId || '') && x.CounterSerial && String(x.CounterSerial).trim().toUpperCase() === serUp; })[0] : null;
      var other = qrs.filter(function (q) { return q !== s && /^[A-Z]\d{4,}/i.test(q.text) && asset && !isPlateQr(q.text, asset); })[0];
      if (bound && serUp && serUp !== bound) {
        r.serialWarn = true; r.level = 'warn';
        r.msg = 'Bộ đếm trong ảnh (' + r.serial + ') KHÁC bộ đếm đã gắn với khuôn này (' + bound + ') – kiểm tra lại khuôn / bộ đếm. Vẫn ghi được, số đọc sẽ bị đánh dấu lệch bộ đếm.';
      } else if (otherMold) {
        r.serialWarn = true; r.level = 'warn';
        r.msg = 'Bộ đếm ' + r.serial + ' đang gắn với khuôn ' + moldLabel(otherMold) + ' – kiểm tra lại khuôn / bộ đếm. Vẫn ghi được, số đọc sẽ bị đánh dấu lệch bộ đếm.';
      } else if (r.glare > GLARE_WARN) { r.level = 'warn'; r.msg = 'Màn số bị LÓA – nên chụp lại, nghiêng máy một chút cho hết vệt sáng (vẫn ghi được).'; }
      else if (other) { r.level = 'warn'; r.msg = 'Ảnh có tem khuôn ' + other.text + ' – khác mã khuôn đang chọn (' + asset + '). Kiểm tra lại khuôn.'; }
      else r.msg = 'Đã cắt vùng số (bộ đếm ' + r.serial + '). Nhìn ảnh cắt để nhập đúng số – ảnh + số này dùng để dạy máy đọc số.';
      return r;
    });
  }).catch(function () { return null; });
}
/** Khoanh vùng số bằng tay: hiện ảnh, chạm lần lượt 4 góc dãy số (trên-trái, trên-phải, dưới-phải, dưới-trái), tự xoay thứ tự góc để cạnh dài nằm trên, đọc trái→phải → Promise<kết quả như analyzeCounter> (hủy → null). */
function manualCrop(dataUrl, prev) {
  return dataToCanvas(dataUrl).then(function (cv) {
    return new Promise(function (ok) {
      var view = document.createElement('canvas'), pts = [], k = 1;
      var prompts = ['Chạm GÓC TRÊN-TRÁI của dãy số', 'Chạm GÓC TRÊN-PHẢI của dãy số', 'Chạm GÓC DƯỚI-PHẢI của dãy số', 'Chạm GÓC DƯỚI-TRÁI của dãy số', 'Đang cắt vùng số…'];
      var msg = h('div', { class: 'cammsg', text: prompts[0] });
      var ov = h('div', { class: 'camera' }, [h('div', { class: 'camview' }, view), msg, h('div', { class: 'cambar' }, [btn('Hủy', function () { ov.remove(); ok(null); }), btn('Chạm lại', function () { pts = []; draw(); })])]);
      document.body.appendChild(ov);
      var area = ov.querySelector('.camview').getBoundingClientRect();
      k = Math.min(area.width / cv.width, area.height / cv.height, 1); view.width = Math.round(cv.width * k); view.height = Math.round(cv.height * k);
      view.style.cssText = 'display:block;margin:auto;max-width:100%;max-height:100%;touch-action:none';
      function draw() {
        var g = view.getContext('2d'); g.drawImage(cv, 0, 0, view.width, view.height); g.strokeStyle = '#22c55e'; g.lineWidth = 3; g.fillStyle = '#22c55e';
        if (pts.length >= 2) {
          g.beginPath(); g.moveTo(pts[0].x * k, pts[0].y * k);
          for (var i = 1; i < pts.length; i++) g.lineTo(pts[i].x * k, pts[i].y * k);
          if (pts.length === 4) g.closePath();
          g.stroke();
        }
        pts.forEach(function (p) { g.beginPath(); g.arc(p.x * k, p.y * k, 6, 0, 7); g.fill(); });
        msg.textContent = prompts[Math.min(pts.length, 4)];
      }
      draw();
      view.addEventListener('pointerdown', function (e) {
        if (pts.length >= 4 || e.isPrimary === false) return;
        var r = view.getBoundingClientRect(), s = view.width / r.width;
        pts.push({ x: (e.clientX - r.left) * s / k, y: (e.clientY - r.top) * s / k });
        if (pts.length < 4) { draw(); return; }
        draw();
        var sign = 0, convex = true;
        for (var i = 0; i < 4; i++) {
          var p0 = pts[i], p1 = pts[(i + 1) % 4], p2 = pts[(i + 2) % 4];
          var cross = (p1.x - p0.x) * (p2.y - p1.y) - (p1.y - p0.y) * (p2.x - p1.x);
          if (Math.abs(cross) < 1e-3) { convex = false; break; }
          var sg = cross > 0 ? 1 : -1;
          if (!sign) sign = sg; else if (sign !== sg) { convex = false; break; }
        }
        if (!convex) { pts = []; draw(); toast('Chạm sai thứ tự – chạm lại 4 góc theo chiều kim đồng hồ.', true); return; }
        var area2 = 0;
        for (var i = 0; i < 4; i++) { var a = pts[i], b = pts[(i + 1) % 4]; area2 += a.x * b.y - b.x * a.y; }
        if (Math.abs(area2) * 0.5 < 200) { pts = []; draw(); toast('Vùng quá nhỏ – chạm lại 4 góc.', true); return; }
        if (area2 < 0) pts = [pts[0], pts[3], pts[2], pts[1]]; // chạm ngược chiều kim đồng hồ -> tự đảo về TL,TR,BR,BL
        var cand = [], ri;
        for (ri = 0; ri < 4; ri++) {
          var a = pts[ri], b = pts[(ri + 1) % 4], c = pts[(ri + 2) % 4], d = pts[(ri + 3) % 4];
          var sx = (b.x - a.x) + (c.x - d.x), sy = (b.y - a.y) + (c.y - d.y), lH = Math.sqrt(sx * sx + sy * sy) || 1;
          var vx = (d.x - a.x) + (c.x - b.x), vy = (d.y - a.y) + (c.y - b.y), lV = Math.sqrt(vx * vx + vy * vy) || 1;
          cand.push({ r: ri, lH: lH, lV: lV, cx: sx / lH });
        }
        var longR = cand.filter(function (o) { return Math.max(o.lH, o.lV) / Math.min(o.lH, o.lV) >= 1.5 && o.lH > o.lV; });
        var pool = longR.length ? longR : cand, best;
        if (longR.length && longR.every(function (o) { return Math.abs(o.cx) < 0.2; })) best = longR[0].r;
        else { best = pool[0].r; for (ri = 1; ri < pool.length; ri++) if (pool[ri].cx > cand[best].cx) best = pool[ri].r; }
        if (best) pts = [pts[best], pts[(best + 1) % 4], pts[(best + 2) % 4], pts[(best + 3) % 4]];
        var out = warpQuad(cv, pts, 96);
        if (!out) { pts = []; draw(); toast('4 góc không hợp lệ – chạm lại theo thứ tự vòng quanh.', true); return; }
        var qa = lcdQuality(out), geo = prev && prev.geo ? JSON.parse(prev.geo) : { v: 1, w: cv.width, h: cv.height };
        var m8 = []; pts.forEach(function (p) { m8.push(Math.round(p.x * 10) / 10, Math.round(p.y * 10) / 10); });
        geo.manual = m8; delete geo.lcd;
        var res = { serial: prev ? prev.serial : null, serialQr: !!(prev && prev.serialQr), serialWarn: !!(prev && prev.serialWarn), serialMsg: prev ? prev.serialMsg : '', plate: prev ? prev.plate : null, crop: out.toDataURL('image/jpeg', 0.92),
                    glare: Math.round(qa.glare * 10000) / 10000, sharp: Math.round(qa.sharp * 10) / 10, geo: JSON.stringify(geo).slice(0, 600), level: 'ok',
                    msg: 'Đã khoanh vùng số bằng tay. Nhìn ảnh cắt để nhập đúng số – ảnh + số này dùng để dạy máy đọc số.' };
        if (res.serialWarn && res.serialMsg) { res.level = 'warn'; res.msg = res.serialMsg; }
        else if (res.glare > GLARE_WARN) { res.level = 'warn'; res.msg = 'Vùng số bị LÓA – nên chụp lại, nghiêng máy một chút cho hết vệt sáng (vẫn ghi được).'; }
        setTimeout(function () { ov.remove(); ok(res); }, 250);
      });
    });
  }).catch(function () { return null; });
}
/** Lỗi BIG_DEV (số lệch xa ước tính) → hỏi xác nhận; Đồng ý thì gọi again(). Trả true nếu đã xử lý. */
function bigDevAsk(e, again) {
  if (!e || !e.message || e.message.indexOf('BIG_DEV:') !== 0) return false;
  confirmDlg(e.message.slice('BIG_DEV:'.length), { okText: 'Số đúng, vẫn ghi', danger: true }).then(function (ok) { if (ok) again(); });
  return true;
}
/** Trường gửi kèm ảnh cho server (pre = '' | 'old' | 'new'). */
function ocrBody(o, r, pre) {
  if (!r) return o;
  function k(n) { return pre ? pre + n : n.charAt(0).toLowerCase() + n.slice(1); }
  o[k('Crop')] = r.crop; o[k('Serial')] = r.serial; o[k('SerialQr')] = r.serialQr ? '1' : null; o[k('Geo')] = r.geo;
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
      var prev = ana || { serial: null, serialQr: false, crop: null, glare: null, sharp: null, geo: null, level: 'ok', msg: '' };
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
      if (prev.serialWarn && prev.serialMsg) { prev.level = 'warn'; prev.msg = prev.serialMsg; }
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
      analyzeCounter(d, assetFn ? assetFn() : null, moldFn ? moldFn() : null).then(function (r) {
        if (my !== seq) return;
        if (r) {
          if (!ana) { ana = r; show(r); }
          else {
            if ((!ana.serial && r.serial) || r.serialQr) { ana.serial = r.serial; ana.serialQr = !!r.serialQr; }
            if (!ana.crop && r.crop) { ana.crop = r.crop; show(ana); }
            if (ana.glare === null && r.glare !== null) ana.glare = r.glare;
            if (ana.sharp === null && r.sharp !== null) ana.sharp = r.sharp;
            if (r.serialWarn) { ana.serialWarn = true; ana.serialMsg = r.msg; ana.level = 'warn'; ana.msg = r.msg; show(ana); }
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
      if (state.lookups && state.lookups.molds) {
        var byId = {}; r.forEach(function (x) { byId[x.MoldId] = x.MoldCounterSerial || null; });
        state.lookups.molds.forEach(function (lm) { if (lm.id in byId) lm.CounterSerial = byId[lm.id]; });
      }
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
    function send(bigOk) {
      var body = ocrBody({ moldId: m.MoldId, kind: kind.value, value: box.value(), readAt: localInput(new Date()), reset: isReset, note: enote.value,
        photo: box.photo(), qr: box.qr(), bigDevOk: bigOk ? 1 : null }, box.photo() ? box.ocr() : null, '');
      api('POST', '/api/moldshot/reading', body).then(function (r) {
        toast((r.status === 'Pending' ? (isReset ? 'Đã ghi bộ đếm về 0, chờ Quản trị xác nhận.' : 'Đã ghi – số đếm lệch ' + num(r.deviation) + ' so với dự kiến, chờ trưởng ca xác nhận.') : 'Đã ghi ' + (kind.value === 'Maint' ? 'PM' : 'số đếm') + ' khuôn ' + moldLabel(m) + '.') +
          (r.closedMissing ? ' Khuôn không còn trong danh sách chờ nhập số shot.' : ''));
        box.clear(); enote.value = ''; refreshMsBadge(); return load().then(function () { fillE(); fillWait(); });
      }, function (e) {
        if (!bigDevAsk(e, function () { esave.disabled = true; send(true); })) fail(e);
      }).then(function () { esave.disabled = false; });
    }
    send(false);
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
    var subBase = h('span'), subStamp = h('span'), lastReadings = [], reloadSeq = 0;
    sub.appendChild(subBase); sub.appendChild(subStamp);
    function close() { ov.remove(); }
    function loadStampSummary(mySeq) {
      api('GET', '/api/moldstamp/' + m.MoldId).then(function (d) {
        if (mySeq !== reloadSeq || !d || !d.stamps) return;
        if (!d.stamps.length) { subStamp.textContent = ''; return; }
        var parts = d.stamps.map(function (s) { return num(s.value); });
        subStamp.textContent = ' · Số đục: ' + (parts.length > 1 ? parts.join(' + ') + ' = ' + num(d.total) : num(d.total));
      }, function () { });
    }
    function reload() {
      var mySeq = ++reloadSeq;
      loadStampSummary(mySeq);
      api('GET', '/api/moldshot/' + m.MoldId + '/history').then(function (d) {
        if (mySeq !== reloadSeq) return;
        lastReadings = d.readings || [];
        clear(body);
        subBase.textContent = (m.ProductName || '') + ' · số đọc gần nhất ' + (m.LastValue === null ? '–' : num(m.LastValue)) +
          ' · ước tính ' + (m.EstValue === null ? '–' : num(m.EstValue)) + ' · shot từ lần PM ' + num(m.ShotsSinceMaint) + ' / ' + num(m.MaintIntervalShots);
        body.appendChild(h('h4', { text: 'Các lần đọc bộ đếm' }));
        body.appendChild(grid(lastReadings, [
          { key: 'ReadAt', label: 'Lúc', fmt: fmtDT }, { key: 'Kind', label: 'Loại', fmt: function (v) { return MS_KIND[v] || v; } }, { key: 'Machine', label: 'Máy' },
          { key: 'CounterValue', label: 'Số đếm', num: true, fmt: function (v, r) { return (v === null ? '–' : num(v)) + (r.IsReset ? ' (đã reset)' : ''); } },
          { key: 'ExpectedValue', label: 'Dự kiến', num: true }, { key: 'Deviation', label: 'Lệch', num: true, cls: function (v, r) { return r.Status === 'Pending' ? 'warn' : ''; } },
          { key: 'MachineShots', label: 'Shot máy', num: true },
          { key: 'Status', label: 'Trạng thái', fmt: function (v) { return MS_STATUS[v] || v; }, cls: function (v, r) { return v === 'Pending' || v === 'Missing' || r.SerialMismatch ? 'warn' : ''; } },
          { key: 'Reason', label: 'Lý do / ghi chú', wrap: true, fmt: function (v, r) {
            var txt = [v, r.Note, r.ConfirmedBy ? 'XN: ' + r.ConfirmedBy + (r.ConfirmNote ? ' – ' + r.ConfirmNote : '') : ''].filter(Boolean).join(' · ');
            if (!r.SerialMismatch) return txt;
            return h('div', null, [h('div', { class: 'warn', text: '⚠ lệch bộ đếm' }), txt ? h('div', { text: txt }) : null]);
          } },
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
            if (state.user && state.user.level >= 3 && r.Reason !== 'Khuôn tháo shot' && r.Reason !== 'Shot hỏng') x.appendChild(btn(r.CounterValue === null ? 'Nhập số' : 'Sửa số', function () { editValue(r); }));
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
          function send(bigOk) {
            return api('POST', '/api/moldshot/reading', ocrBody({ moldId: m.MoldId, kind: kind, value: v.value, readAt: v.readAt, reset: v.reset, note: v.note, photo: pick.get(), qr: qv.get(), bigDevOk: bigOk ? 1 : null }, pick.get() ? pick.ocr() : null, ''))
              .then(function (r) { toast(r.status === 'Pending' ? (v.reset ? 'Đã ghi bộ đếm về 0, chờ Quản trị xác nhận.' : 'Đã ghi – số đếm lệch ' + num(r.deviation) + ' so với dự kiến, chờ xác nhận.') : 'Đã ghi.'); reload(); load(); refreshMsBadge(); });
          }
          return send(false).catch(function (e) {
            if (!e || !e.message || e.message.indexOf('BIG_DEV:') !== 0) throw e;
            return confirmDlg(e.message.slice('BIG_DEV:'.length), { okText: 'Số đúng, vẫn ghi', danger: true }).then(function (ok) {
              if (!ok) throw new Error('Đã hủy – kiểm tra lại số đếm.');
              return send(true);
            });
          });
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
    function setSerial() {
      var d = dialog('Serial bộ đếm – ' + moldLabel(m), [
        { name: 'serial', label: 'Serial bộ đếm (trống = gỡ)', value: m.MoldCounterSerial || '' }
      ], function (v) {
        return api('POST', '/api/moldshot/' + m.MoldId + '/counterserial', { serial: v.serial }).then(function (res) {
          var ns = res && res.serial ? res.serial : null;
          m.MoldCounterSerial = ns;
          if (state.lookups && state.lookups.molds) {
            state.lookups.molds.forEach(function (lm) { if (String(lm.id) === String(m.MoldId)) lm.CounterSerial = ns; });
          }
          title.textContent = titleText();
          toast(ns ? 'Đã gắn bộ đếm ' + ns + '.' : 'Đã gỡ serial bộ đếm.');
          load();
        });
      });
      if (d && d.inputs && d.inputs.serial) {
        var scanB = qrIcon('Quét QR', function () {
          camera({ mode: 'qr', title: 'Quét tem QR trên bộ đếm shot (CSC…)' }).then(function (t) {
            var s = String(t || '').trim().toUpperCase();
            if (!/^CSC[A-Z0-9\-]{1,57}$/.test(s)) { toast('QR "' + s + '" không phải serial bộ đếm (bắt đầu CSC…).', true); return; }
            d.inputs.serial.value = s;
            d.inputs.serial.dispatchEvent(new Event('input', { bubbles: true }));
          }).catch(function (e) { if (e) fail(e); });
        });
        d.inputs.serial.parentNode.appendChild(scanB);
      }
    }
    function titleText() { return 'Shot khuôn – ' + moldLabel(m) + (m.AssetCode ? ' · QR ' + m.AssetCode : ' · chưa có mã QR') + (m.MoldCounterSerial ? ' · Bộ đếm ' + m.MoldCounterSerial : ''); }
    var title = h('h3', { text: titleText() });
    function editValue(r) {
      var isNull = r.CounterValue === null;
      var d = dialog(isNull ? 'Quản trị nhập số đếm' : 'Quản trị sửa số đếm', [
        { name: 'value', label: 'Số đếm đúng', type: 'count', value: isNull ? '' : String(r.CounterValue) },
        { name: 'reason', label: 'Lý do sửa', value: '' }],
        function (v) {
          if (!v.value) throw new Error('Nhập số đếm đúng.');
          if (!String(v.reason || '').trim()) throw new Error('Nhập lý do sửa số.');
          return api('POST', '/api/moldshot/reading/' + r.Id + '/value', { value: v.value, reason: v.reason })
            .then(function () { toast(isNull ? 'Đã nhập số đếm.' : 'Đã sửa số đếm.'); reload(); load(); refreshMsBadge(); });
        },
        { note: (MS_KIND[r.Kind] || r.Kind) + ' lúc ' + fmtDT(r.ReadAt) + (isNull ? ': chưa có số' : ': số đang lưu ' + num(r.CounterValue)), okText: 'Lưu' });
      if (r.HasPhoto) {
        var foot = d.inputs.value.closest('.dialog').querySelector('.foot');
        if (foot) foot.insertBefore(btn('Xem ảnh', function () { viewPhoto(r); }), foot.firstChild);
      }
    }
    function confirmReading(r) {
      var aiStamp = null, aiNote = null;
      var resetReasons = ['Bộ đếm về 0', 'Lần đọc trước ghi nhầm'];
      var fields = [{ name: 'reason', label: 'Lý do', type: 'select',
        options: (r.IsReset ? resetReasons : shotReasons()).map(function (s) { return { id: s, name: s }; }),
        value: r.IsReset ? 'Bộ đếm về 0' : (r.Reason && shotReasons().indexOf(r.Reason.split(':')[0]) >= 0 ? r.Reason.split(':')[0] : shotReasons()[0]) }];
      if (r.CounterValue === null) {
        fields.unshift({ name: 'value', label: 'Số đếm shot', type: 'count', value: '' });
      }
      if (r.IsReset) {
        fields.push({ name: 'stamp', label: 'Số đục (bộ đếm cũ)', type: 'count', value: '' });
      }
      fields.push({ name: 'note', label: 'Ghi chú xác nhận', value: '' });
      var d = dialog(r.IsReset ? 'Quản trị xác nhận bộ đếm về 0' : 'Trưởng ca xác nhận số đếm', fields,
        function (v) {
          var body;
          var valClean = r.CounterValue === null ? String(v.value || '').replace(/[^\d]/g, '') : '';
          if (r.CounterValue === null && r.IsReset && !valClean) throw new Error('Nhập số đếm shot');
          if (r.IsReset) {
            if (v.reason === 'Lần đọc trước ghi nhầm') {
              body = { reason: 'Lần đọc trước ghi nhầm', note: v.note };
            } else {
              body = { reason: v.reason, note: v.note };
              var stVal = Number(v.stamp);
              if (!v.stamp || !(stVal > 0)) throw new Error('Nhập số đục của bộ đếm cũ');
              body.stamp = stVal;
              body.stampSrc = (aiStamp !== null && stVal === aiStamp) ? 'OCR' : 'Manual';
            }
          } else {
            body = { reason: r.Reason ? null : v.reason, note: v.note };
          }
          if (valClean) body.value = Number(valClean);
          return api('POST', '/api/moldshot/confirm/' + r.Id, body).then(function () { toast('Đã xác nhận.'); reload(); load(); refreshMsBadge(); });
        },
        { note: (MS_KIND[r.Kind] || r.Kind) + ' lúc ' + fmtDT(r.ReadAt) + ': số đọc ' + (r.CounterValue === null ? '–' : num(r.CounterValue)) + (r.ExpectedValue !== null ? ', dự kiến ' + num(r.ExpectedValue) : '') + (r.Reason ? ' · lý do: ' + r.Reason : ''), okText: 'Xác nhận' });
      if (r.HasPhoto) {
        var foot = d.inputs.note.closest('.dialog').querySelector('.foot');
        if (foot) foot.insertBefore(btn('Xem ảnh', function () { viewPhoto(r); }), foot.firstChild);
      }
      if (r.IsReset && r.HasPhoto) {
        var stRow = d.inputs.stamp.closest('.row');
        aiNote = h('div', { class: 'note', text: 'Đang đọc số đục…' });
        stRow.parentNode.insertBefore(aiNote, stRow.nextSibling);
        api('POST', '/api/moldstamp/ocr', { moldId: m.MoldId, counterId: r.Id }).then(function (res) {
          if (!d.inputs.stamp.isConnected) return;
          if (res && res.matchTotal) {
            var stTxt = (res.stamps || []).map(function (x) { return num(x); });
            var sumTxt = stTxt.length > 1 ? stTxt.join(' + ') + ' = ' + num(res.total) : num(res.total);
            aiNote.textContent = 'AI đọc: ' + sumTxt + ' – khớp số đã lưu';
            if (!d.inputs.stamp.value && res.stamps && res.stamps.length) {   // số đục đã lưu: điền số mới nhất để gắn với dòng reset này
              aiStamp = Number(res.stamps[res.stamps.length - 1]);
              d.inputs.stamp.value = String(aiStamp);
              d.inputs.stamp.dispatchEvent(new Event('input'));
            }
          } else if (res && res.fresh && res.fresh.length) {
            if (!d.inputs.stamp.value) {
              aiStamp = Number(res.fresh[0]);
              d.inputs.stamp.value = String(aiStamp);
              d.inputs.stamp.dispatchEvent(new Event('input'));
            }
            aiNote.textContent = 'AI đọc: ' + res.fresh.map(function (x) { return num(x); }).join(', ') + (res.warn ? ' · ' + res.warn : '');
          } else if (res && res.warn) {
            aiNote.textContent = res.warn;
          } else {
            aiNote.remove();
          }
        }, function () {
          if (aiNote.isConnected) aiNote.remove();
        });
      }
      if (r.IsReset) {
        var stampRow = d.inputs.stamp.closest('.row');
        function syncResetFields() {
          var isWrong = d.inputs.reason.value === 'Lần đọc trước ghi nhầm';
          stampRow.style.display = isWrong ? 'none' : '';
          if (aiNote && aiNote.isConnected) aiNote.style.display = isWrong ? 'none' : '';
        }
        d.inputs.reason.addEventListener('change', syncResetFields);
        syncResetFields();
      }
    }
    function openStamps() {
      var SRC_LBL = { OCR: 'OCR', Manual: 'Nhập tay', Legacy: 'Nạp cũ', ocr: 'OCR', manual: 'Nhập tay', legacy: 'Nạp cũ' };
      var isAdmin = state.user && state.user.level >= 3;
      var sBody = h('div', { class: 'body' }), ocrBox = h('div'), listBox = h('div'), sOv = null, sSeq = 0;
      var ocrBtn = create ? btn('Đọc từ ảnh', readFromPhoto) : null;
      sBody.appendChild(ocrBox); sBody.appendChild(listBox);
      function closeStamps() { sOv.remove(); document.removeEventListener('keydown', onEscStamps); }
      function onEscStamps(e) {
        if (e.key === 'Escape') {
          var allOv = document.querySelectorAll('.overlay');
          if (!allOv.length || allOv[allOv.length - 1] === sOv) { e.preventDefault(); closeStamps(); }
        }
      }
      function refreshAfter() { loadStamps(); reload(); load(); }
      function loadStamps() {
        var mySeq = ++sSeq;
        api('GET', '/api/moldstamp/' + m.MoldId).then(function (d) {
          if (mySeq !== sSeq) return;
          var rows = (d && d.stamps ? d.stamps : []).slice().sort(function (a, b) {
            return String(a.stampedAt || '').localeCompare(String(b.stampedAt || '')) || (a.id - b.id);
          });
          clear(listBox);
          var stampCols = [
            { key: 'value', label: 'Số đục', num: true, fmt: function (v) { return num(v); } },
            { key: 'stampedAt', label: 'Thời điểm lắp bộ đếm mới', fmt: function (v) { return v ? fmtDT(v) : '–'; } },
            { key: 'source', label: 'Nguồn', wrap: true, fmt: function (v, r) {
              var s = SRC_LBL[v] || v || '–';
              return r.note ? h('div', null, [h('div', { text: s }), h('div', { style: 'color:var(--dim);font-size:12px', text: r.note })]) : s;
            } },
            { key: 'createdBy', label: 'Người nhập', fmt: function (v) { return v || '–'; } }
          ];
          if (isAdmin) {
            stampCols.push({ key: 'id', label: '', sort: false, fmt: function (v, r) {
              return btn('Xóa', function () {
                confirmDlg('Xóa số đục ' + num(r.value) + (r.stampedAt ? ' lúc ' + fmtDT(r.stampedAt) : '') + '?').then(function (ok) {
                  if (ok) api('DELETE', '/api/moldstamp/' + v).then(function () { toast('Đã xóa số đục.'); refreshAfter(); }, fail);
                });
              }, 'danger');
            } });
          }
          listBox.appendChild(grid(rows, stampCols, {
            noSort: true,
            empty: 'Chưa có số đục nào.',
            mobile: function (r) {
              var main = num(r.value) + (r.stampedAt ? ' · ' + fmtDT(r.stampedAt) : '');
              var sub = [SRC_LBL[r.source] || r.source || '', r.createdBy || '', r.note || ''].filter(Boolean).join(' · ');
              var del = isAdmin ? btn('Xóa', function () {
                confirmDlg('Xóa số đục ' + num(r.value) + (r.stampedAt ? ' lúc ' + fmtDT(r.stampedAt) : '') + '?').then(function (ok) {
                  if (ok) api('DELETE', '/api/moldstamp/' + r.id).then(function () { toast('Đã xóa số đục.'); refreshAfter(); }, fail);
                });
              }, 'danger') : null;
              return mline(main, sub, del);
            }
          }));
          listBox.appendChild(h('div', { style: 'margin-top:8px;font-weight:700', text: 'Tổng số đục: ' + num(d ? d.total : 0) }));
        }, fail);
      }
      function openAddStamp() {
        dialog('Thêm số đục – ' + moldLabel(m), [
          { name: 'value', label: 'Số đục', type: 'count', value: '' },
          { name: 'stampedAt', label: 'Thời điểm lắp bộ đếm mới', type: 'datetime-local', value: '' },
          { name: 'note', label: 'Ghi chú', value: '' }
        ], function (v) {
          var val = Number(v.value);
          if (!v.value || !(val > 0)) throw new Error('Nhập số đục lớn hơn 0.');
          var payload = { moldId: m.MoldId, value: val, source: 'Manual' };
          if (v.stampedAt) payload.stampedAt = v.stampedAt;
          if (v.note) payload.note = v.note;
          return api('POST', '/api/moldstamp', payload).then(function () { toast('Đã thêm số đục.'); refreshAfter(); });
        }, { okText: 'Thêm' });
      }
      function readFromPhoto() {
        var withPhoto = lastReadings.filter(function (x) { return x.HasPhoto; }).sort(function (a, b) {
          return String(b.ReadAt || '').localeCompare(String(a.ReadAt || '')) || (b.Id - a.Id);
        });
        var latest = withPhoto[0];
        if (!latest) { toast('Chưa có ảnh bộ đếm', true); return; }
        clear(ocrBox);
        ocrBox.appendChild(h('div', { class: 'note', text: 'Đang đọc số đục từ ảnh…' }));
        if (ocrBtn) setBusy(ocrBtn, true, 'Đang đọc…');
        api('POST', '/api/moldstamp/ocr', { moldId: m.MoldId, counterId: latest.Id }).then(function (res) {
          clear(ocrBox);
          var box = h('div', { class: 'cbox', style: 'margin-bottom:10px' });
          box.appendChild(h('div', { class: 'crow' }, [
            h('b', { text: 'Kết quả đọc ảnh' }),
            btn('Xem ảnh', function () { viewPhoto(latest); })
          ]));
          if (res && res.known && res.known.length) {
            box.appendChild(h('div', { class: 'note', text: 'Đã lưu: ' + res.known.map(function (x) { return num(x); }).join(', ') }));
          }
          if (res && res.warn) {
            box.appendChild(h('div', { class: 'cnote warn', text: res.warn }));
          }
          if (res && res.matchTotal) {
            var stTxt = (res.stamps || []).map(function (x) { return num(x); });
            var sumTxt = stTxt.length > 1 ? stTxt.join(' + ') + ' = ' + num(res.total) : num(res.total);
            box.appendChild(h('div', { class: 'note', text: 'AI đọc: ' + sumTxt + ' – khớp số đã lưu' }));
          } else if (res && res.fresh && res.fresh.length) {
            res.fresh.forEach(function (n) {
              var inp = numInput('count', { value: String(n), style: 'width:140px' });
              var addB = btn('Thêm ' + num(n), function () {
                var val = Number(numVal(inp.value, 'count'));
                if (!(val > 0)) { toast('Nhập số đục lớn hơn 0.', true); inp.focus(); return; }
                setBusy(addB, true, 'Đang lưu…');
                api('POST', '/api/moldstamp', { moldId: m.MoldId, value: val, counterId: latest.Id, source: 'OCR' }).then(function () {
                  toast('Đã thêm số đục ' + num(val) + '.');
                  row.remove();
                  refreshAfter();
                }, function (e) { setBusy(addB, false); fail(e); });
              }, 'primary');
              inp.addEventListener('input', function () {
                var cur = numVal(inp.value, 'count');
                addB.textContent = 'Thêm ' + (cur ? num(Number(cur)) : '0');
              });
              var row = h('div', { class: 'crow', style: 'margin-top:6px' }, [inp, addB]);
              box.appendChild(row);
            });
          } else if (!res || !res.warn) {
            box.appendChild(h('div', { class: 'note', text: 'Không có số đục mới' }));
          }
          ocrBox.appendChild(box);
        }, function (e) {
          clear(ocrBox);
          fail(e);
        }).then(function () { if (ocrBtn) setBusy(ocrBtn, false); });
      }
      var sDlg = h('div', { class: 'dialog wide', role: 'dialog', 'aria-modal': 'true' }, [
        h('div', { class: 'dlghead' }, [
          h('h3', { text: 'Số đục – ' + moldLabel(m) }),
          h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', title: 'Đóng (Esc)', onclick: closeStamps }, '✕')
        ]),
        sBody,
        h('div', { class: 'foot' }, [
          create ? btn('Thêm số đục', openAddStamp) : null,
          ocrBtn,
          btn('Đóng', closeStamps, 'primary')
        ])
      ]);
      sOv = h('div', { class: 'overlay' }, sDlg);
      document.addEventListener('keydown', onEscStamps);
      document.body.appendChild(sOv);
      loadStamps();
    }
    var dlg = h('div', { class: 'dialog wide xwide' }, [title, sub, body,
      h('div', { class: 'foot' }, [canEdit('catalog') ? qrIcon(m.AssetCode ? 'Đổi mã QR' : 'Gán mã QR', setQr) : null,
        state.user && state.user.level >= 3 ? qrIcon(m.MoldCounterSerial ? 'Đổi bộ đếm' : 'Gắn bộ đếm', setSerial) : null,
        btn('Số đục', openStamps),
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
        (r.CounterSerial ? ' · bộ đếm ' + r.CounterSerial : '') + (r.SerialMismatch ? ' · ⚠ lệch bộ đếm' : '') + (r.Glare > GLARE_WARN ? ' · vùng số bị lóa' : '') + ' · bấm để đóng' })]));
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
      return [r.SerialMismatch ? '⚠ lệch bộ đếm' : '', r.Reason, r.Note, r.ConfirmedBy ? 'XN: ' + r.ConfirmedBy : ''].filter(Boolean).join(' · ');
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
        cls: function (v, r) { return v === 'Pending' || v === 'Missing' || r.SerialMismatch ? 'warn' : ''; },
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
