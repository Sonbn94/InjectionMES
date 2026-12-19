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
  var rows = [], grps = [], activeGrp = o.grp0 || '', navBtns = {};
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
  var DEPTS = { '': '–', TB: 'Thiết bị (TB)', KT: 'Kỹ thuật (KT)', SX: 'Sản xuất (SX)', QC: 'QC', VP: 'Văn phòng (VP)' };
  var deptOpts = [{ id: '', name: '(Trống)' }, { id: 'TB', name: 'Thiết bị (TB)' }, { id: 'KT', name: 'Kỹ thuật (KT)' }, { id: 'SX', name: 'Sản xuất (SX)' }, { id: 'QC', name: 'QC' }, { id: 'VP', name: 'Văn phòng (VP)' }];
  function isSelf(r) { return !!(state.user && r && String(r.UserName || '').toLowerCase() === String(state.user.userName || '').toLowerCase()); }
  function edit(u) {
    dialog(u ? 'Sửa người dùng' : 'Thêm người dùng', [
      { name: 'userName', label: 'Tên đăng nhập', value: u ? u.UserName : '' }, { name: 'fullName', label: 'Họ tên', value: u ? u.FullName : '' },
      { name: 'role', label: 'Vai trò', type: 'select', options: roleOpts, value: u ? u.Role : 'Viewer' },
      { name: 'dept', label: 'Bộ phận', type: 'select', options: deptOpts, value: u && u.Dept ? u.Dept : '' },
      { name: 'active', label: 'Đang hoạt động', type: 'bool', value: u ? u.Active : true },
      { name: 'vpn', label: 'Cho dùng VPN (truy cập từ ngoài mạng công ty, 4G)', type: 'bool', value: u ? !!u.VpnAccess : false,
        note: 'Cần cài Tailscale trên điện thoại. Không tick = chỉ vào được khi ở trong mạng công ty. Quản trị (Hệ thống → Cài đặt hệ thống → Đăng nhập & bảo mật) có thể tắt giới hạn này.' },
      { name: 'password', label: u ? 'Đặt lại mật khẩu' : 'Mật khẩu tạm', type: 'text',
        note: u ? 'Để trống nếu không đặt lại. Nếu đặt lại, người dùng phải đổi mật khẩu khi đăng nhập.' : 'Người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.' }],
      function (v) {
        v.userName = String(v.userName || '').trim();
        if (!v.userName) return Promise.reject(new Error('Nhập tên đăng nhập.'));
        v.userId = u ? u.UserId : null;
        return api('POST', '/api/users', v).then(function (res) {
          if (state.user && (isSelf(u) || (res && res.selfRenamed))) {
            if (res && res.selfRenamed) state.user.userName = res.userName;
            if (isSelf(u)) state.user.dept = v.dept || '';
          }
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
    { key: 'Dept', label: 'Bộ phận', fmt: function (v) { return DEPTS[v || ''] || v || '–'; } },
    { key: 'Active', label: 'Trạng thái', fmt: function (v, r) { return v ? (r.MustChangePassword ? 'Hoạt động (chờ đổi mật khẩu)' : 'Hoạt động') : 'Đã khóa'; } },
    { key: 'VpnAccess', label: 'VPN', fmt: function (v) { return v ? 'Được dùng' : '–'; } },
    { key: 'CreatedAt', label: 'Tạo lúc', fmt: fmtDT }, { key: 'LastLogin', label: 'Đăng nhập gần nhất', fmt: fmtDT }];
  var F = navSearchPage(page, { placeholder: 'Tìm tên đăng nhập, họ tên, vai trò, bộ phận, VPN, trạng thái…', q0: params && params.q, unit: 'tài khoản',
    tools: [btn('Thêm người dùng', function () { edit(null); }, 'primary', 'user-plus')],
    chips: ['Đã khóa', 'Chờ đổi mật khẩu', 'VPN', 'Chưa đăng nhập'],
    groups: function () { return [{ id: 'Admin', label: 'Quản trị', icon: 'shield-lock' }, { id: 'Engineer', label: 'Kỹ thuật', icon: 'tool' }, { id: 'Supervisor', label: 'Tổ trưởng', icon: 'user-check' }, { id: 'Office', label: 'Văn phòng', icon: 'clipboard-list' }, { id: 'Viewer', label: 'Chỉ xem', icon: 'eye' }]; },
    groupOf: function (r) { return r.Role; },
    text: function (r) { return [r.UserName, r.FullName, r.Role, ROLES[r.Role] || '', r.Dept || '', DEPTS[r.Dept || ''] || '', r.Active ? 'hoạt động' : 'đã khóa', r.MustChangePassword ? 'chờ đổi mật khẩu' : '', r.VpnAccess ? 'vpn được dùng' : ''].join(' ') + (r.LastLogin ? '' : ' chưa đăng nhập'); },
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
          var sub = [r.UserName, ROLES[r.Role] || r.Role, r.Dept ? (DEPTS[r.Dept] || r.Dept) : '', r.VpnAccess ? 'VPN' : '', r.LastLogin ? fmtDT(r.LastLogin).slice(0, 16) : 'chưa đăng nhập'].filter(Boolean).join(' · ');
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
