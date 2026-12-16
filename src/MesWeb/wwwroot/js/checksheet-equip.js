'use strict';
// ============================================================ Check sheet Thiết bị (tab "Thiết bị": lưới máy, KPI, lỗi đang mở, lịch sử, máy mẫu)
function csEquipView(box, S, nav) {
  var wrap = h('div', { class: 'eq-wrap' });
  box.appendChild(wrap);

  var curDate = S.equipDate || '';
  var curSlot = S.equipSlot || '';
  var histMachine = S.equipHistMachine || '';
  var histMonths = S.equipHistMonths || '3';
  var D = null;
  var qPending = {};
  var seq = 0;

  var dateEl = h('input', { type: 'date', class: 'eq-date' });
  var s1Btn = btn('Ca ngày', function () { setShift('s1'); });
  var s2Btn = btn('Ca đêm', function () { setShift('s2'); });
  var xlBtn = btn('Xuất Excel', exportExcel, 'eq-xl-btn', 'file-spreadsheet');
  var stdBtn = btn('Máy mẫu', openHandoverDlg, 'eq-std-btn', 'star');
  stdBtn.style.marginLeft = 'auto';
  stdBtn.style.display = 'none';

  var bar = h('div', { class: 'bar csbar eq-bar' }, [dateEl, s1Btn, s2Btn, xlBtn, stdBtn]);
  var content = h('div', { class: 'eq-content' });
  var fab = h('button', { type: 'button', class: 'eq-fab', 'aria-label': 'Quét QR máy', title: 'Quét tem QR trên máy đúc', onclick: scanMachineQr }, [tiIcon('qrcode'), h('span', { text: 'QR' })]);
  fab.style.display = 'none';

  wrap.appendChild(bar);
  wrap.appendChild(content);
  wrap.appendChild(fab);

  dateEl.addEventListener('change', function () {
    curDate = dateEl.value; S.equipPicked = true;
    S.equipDate = curDate;
    load();
  });

  function setShift(sk) {
    if (curSlot === sk && D && D.slot === sk) return;
    curSlot = sk; S.equipPicked = true;
    S.equipSlot = sk;
    load();
  }

  function refreshPendingMap() {
    return csQAll().then(function (list) {
      var m = {};
      (list || []).forEach(function (e) {
        if (!e || !e.body) return;
        var b = e.body;
        m[b.template + '|' + b.target + '|' + b.date + '|' + b.slot] = true;
      });
      qPending = m;
    }, function () { qPending = {}; });
  }

  function isPendingPoint(tplId, target, date, slot) {
    return !!qPending[tplId + '|' + target + '|' + date + '|' + slot];
  }

  function isTechOrAdmin() {
    return !!(state.user && state.user.level >= 2) || !!(D && D.isAdmin);
  }

  function isLateNow() {
    if (!D) return false;
    var nowMs = Date.now();
    var dueMs = D.due ? new Date(D.due).getTime() : 0;
    var due2Ms = D.due2 ? new Date(D.due2).getTime() : 0;
    var hasUrgent = (D.points || []).some(function (p) {
      return p.state === 'none' && !isPendingPoint(p.templateId, p.target, D.date, D.slot) && (p.area === 'OUT' || p.running);
    });
    if (dueMs && nowMs > dueMs && hasUrgent) return true;
    if (due2Ms && nowMs > due2Ms && D.done < D.total) return true;
    return false;
  }

  function load(silent) {
    var my = ++seq;
    var q = {};
    // chưa tự chọn ngày / ca → máy chủ trả ca hiện tại (điện thoại mở qua giờ đổi ca không bị giữ ca cũ)
    if (curDate && S.equipPicked) q.date = curDate;
    if (curSlot && S.equipPicked) q.slot = curSlot;
    return Promise.all([
      S.ctx.api('GET', '/api/checksheet/equip' + (Object.keys(q).length ? '?' + qs(q) : ''), undefined, 'equipDash'),
      refreshPendingMap()
    ]).then(function (res) {
      if (my !== seq || !wrap.isConnected) return;
      D = res[0]; S.equipLast = D;
      curDate = D.date;
      curSlot = D.slot;
      S.equipDate = curDate;
      S.equipSlot = curSlot;
      render();
    }, function (e) {
      if (e && e.aborted) return;
      if (!D && S.equipLast && wrap.isConnected) { D = S.equipLast; refreshPendingMap().then(render); }   // mất mạng: vẫn hiện lưới gần nhất + phiếu chờ gửi
      if (!silent) fail(e);
    });
  }

  function scanMachineQr() {
    if (!D) return;
    scanQr('machine', 'Quét tem QR trên máy đúc').then(function (r) {
      if (r.kind !== 'machine') {
        toast(r.kind === 'mold' ? 'Đây là QR khuôn ' + r.name + ' – quét tem QR trên máy đúc.' : 'QR "' + r.text + '" không khớp mã máy nào (Danh mục → Máy).', true);
        return;
      }
      var pt = (D.points || []).filter(function (p) { return String(p.target) === String(r.id); })[0];
      if (!pt) {
        toast('Máy ' + r.name + ' không có trong danh sách check sheet thiết bị.', true);
        return;
      }
      nav.open(pt.templateId, pt.target, D.date, D.slot, true);
    }).catch(function (e) { if (e) fail(e); });
  }

  function makeTile(p, slotKey) {
    var pend = isPendingPoint(p.templateId, p.target, D.date, slotKey);
    var st = pend ? 'pend' : p.state;
    var cls = 'eqc' + (st === 'ok' ? ' ok' : st === 'ng' ? ' ng' : st === 'pend' ? ' pend' : '');
    if (st === 'none' && p.running) cls += ' run';
    var off = st === 'none' && p.required === false;                              // máy dừng: không bắt buộc kiểm (16/12/2026)
    if (off) cls += ' off';

    var subTxt = pend ? 'Chờ gửi' : st === 'ok' ? 'OK' : st === 'ng' ? ((p.ng || 1) + ' NG') : off ? 'Máy dừng' : 'Chưa kiểm';
    var kids = [h('b', { text: p.label }), h('span', { text: subTxt })];
    if (p.isStd) kids.push(h('i', { text: '★', title: 'Máy mẫu' }));

    var showAudit = isTechOrAdmin() && p.state !== 'none';
    if (showAudit && (p.viaQr === false || p.fast)) {
      var fl = [];
      if (p.viaQr === false) fl.push(h('span', { class: 'eqm', text: 'DS', title: 'Điền từ danh sách (không quét QR)' }));
      if (p.fast) fl.push(h('span', { class: 'eqf', text: '!', title: 'Điền quá nhanh so với phiếu liền trước' }));
      kids.push(h('span', { class: 'eq-flags' }, fl));
    }

    var tip = [p.label, subTxt];
    if (p.filledBy) tip.push(p.filledBy + (p.filledAt ? ' · ' + fmtDT(p.filledAt).slice(11, 16) : ''));
    if (showAudit && p.viaQr === false) tip.push('Không quét QR');
    if (showAudit && p.fast) tip.push('Quá nhanh');

    return h('button', {
      type: 'button',
      class: cls,
      title: tip.join(' · '),
      onclick: function () {
        if (pend) { toast('Phiếu đang chờ gửi.'); return; }
        nav.open(p.templateId, p.target, D.date, slotKey, false);
      }
    }, kids);
  }

  function buildGridBlock() {
    var pts = D.points || [];
    var outPts = pts.filter(function (p) { return p.area === 'OUT'; });
    var aPts = pts.filter(function (p) { return p.area === 'A'; });
    var bPts = pts.filter(function (p) { return p.area === 'B'; });
    var wkPts = D.weekly || [];

    var boxEl = h('div', { class: 'eq-bx' });
    function addArea(title, list, twoCol) {
      if (!list.length) return;
      boxEl.appendChild(h('div', { class: 'eqz', text: title }));
      var g = h('div', { class: 'eqg' + (twoCol ? ' two' : '') });
      list.forEach(function (p) { g.appendChild(makeTile(p, title === 'Kiểm tuần' ? 's1' : D.slot)); });
      boxEl.appendChild(g);
    }

    addArea('Ngoài xưởng', outPts, true);
    addArea('Khu A', aPts, false);
    addArea('Khu B', bPts, false);
    if (wkPts.length) addArea('Kiểm tuần', wkPts, false);

    if (isTechOrAdmin()) {
      var noQr = 0, fastN = 0;
      pts.forEach(function (p) {
        if (p.state === 'none') return;
        if (p.viaQr === false) noQr++;
        if (p.fast) fastN++;
      });
      if (noQr > 0 || fastN > 0) {
        boxEl.appendChild(h('div', { class: 'eq-audit', text: 'Không quét QR: ' + noQr + ' · Quá nhanh: ' + fastN }));
      }
    }
    return boxEl;
  }

  function completeFoot() {
    if (!D.canFill) return null;
    var ft = h('div', { class: 'eq-ft' });
    if (D.completedAt) {
      ft.appendChild(h('span', { class: 'good eq-done-txt', text: 'Đã hoàn tất ' + fmtDT(D.completedAt).slice(11, 16) + ' · ' + (D.completedBy || '') }));
      return ft;
    }
    var rem = Math.max(0, (D.total || 0) - (D.done || 0));
    var b = btn(rem > 0 ? ('Hoàn tất ca (còn ' + rem + ')') : 'Hoàn tất ca', function () {
      b.disabled = true;
      api('POST', '/api/checksheet/equip/complete', { date: D.date, slot: D.slot }).then(function () {
        toast('Đã hoàn tất ca.');
        refreshCsBadge();
        load();
      }, function (e) { b.disabled = false; fail(e); });
    }, 'primary', 'check');
    b.disabled = rem > 0 || !D.total;
    ft.appendChild(b);
    return ft;
  }

  function buildKpiRow(late) {
    var k = D.kpi || {};
    var dueTxt = D.due ? fmtDT(D.due).slice(11, 16) : '';
    var cards = [
      { label: 'Tiến độ' + (dueTxt ? ' · hạn ' + dueTxt : ''), val: (D.done || 0) + '/' + (D.total || 0), cls: late ? 'r' : (D.done < D.total ? 'w' : '') },
      { label: 'Lỗi thiết bị đang mở', val: k.openEquip || 0, cls: (k.openEquip || 0) > 0 ? 'r' : '', onclick: function () { nav.openAct({ group: 'EQUIP', status: 'open' }); } },
      { label: 'Lỗi 5S đang mở', val: k.open5s || 0, cls: (k.open5s || 0) > 0 ? 'r' : '', onclick: function () { nav.openAct({ group: 'EQUIP', status: 'open' }); } },
      { label: 'Chờ duyệt đóng', val: k.review || 0, cls: (k.review || 0) > 0 ? 'w' : '', onclick: function () { nav.openAct({ group: 'EQUIP', status: 'review' }); } },
      { label: 'Quá hạn khắc phục', val: k.overdue || 0, cls: (k.overdue || 0) > 0 ? 'r' : '', onclick: function () { nav.openAct({ group: 'EQUIP', status: 'open' }); } }
    ];
    return h('div', { class: 'eq-kp' }, cards.map(function (c) {
      return h('div', {
        class: 'eq-kpc ' + c.cls + (c.onclick ? ' click' : ''),
        onclick: c.onclick || null
      }, [h('span', { text: c.label }), h('b', { text: String(c.val) })]);
    }));
  }

  function shortTitle(a) {
    var t = String(a.Title || '');
    var pfx = String(a.TargetLabel || '') + ': ';
    if (pfx.length > 2 && t.indexOf(pfx) === 0) t = t.slice(pfx.length);
    return t.replace(/\s+–\s+.*$/, '');
  }

  function fmtFound(ts) {
    if (!ts) return '';
    return ts.slice(0, 10) === D.date ? ts.slice(11, 16) : (ts.slice(8, 10) + '/' + ts.slice(5, 7) + ' ' + ts.slice(11, 16));
  }

  function buildActionsBox() {
    var boxEl = h('div', { class: 'eq-bx' });
    boxEl.appendChild(h('h4', { text: 'Lỗi đang mở' }));
    var list = D.openActions || [];
    if (!list.length) {
      boxEl.appendChild(h('div', { class: 'empty', style: 'padding:16px 8px', text: 'Không có lỗi thiết bị đang mở.' }));
      return boxEl;
    }
    var stMap = { New: ['Mới', 'bo'], Doing: ['Đang xử lý', 'bi'], Review: ['Chờ duyệt', 'bw'], Done: ['Đã đóng', 'bk'] };
    var tb = h('table', { class: 'eq-tbl' }, [
      h('thead', null, h('tr', null, [
        h('th', { text: 'Máy' }), h('th', { text: 'Hạng mục' }), h('th', { text: 'Nhóm' }),
        h('th', { text: 'Mô tả' }), h('th', { text: 'Phát hiện' }), h('th', { text: 'Trạng thái' })
      ])),
      h('tbody', null, list.map(function (a) {
        var st = stMap[a.Status] || [a.Status, 'bo'];
        var grpTxt = a.IssueType === '5S_TECH' ? '5S / KT' : (a.IssueType === 'EQUIPMENT' ? 'Thiết bị' : '');
        return h('tr', {
          class: 'click',
          onclick: function () { nav.openAct({ group: 'EQUIP', status: a.Status === 'Review' ? 'review' : 'open', machine: a.MachineId || '' }); }
        }, [
          h('td', null, h('b', { text: a.TargetLabel || '' })),
          h('td', { text: shortTitle(a) }),
          h('td', { text: grpTxt }),
          h('td', { class: 'eq-desc', text: a.Detail || '' }),
          h('td', { text: fmtFound(a.CreatedAt) }),
          h('td', null, [
            h('span', { class: 'eq-bd ' + st[1], text: st[0] }),
            a.overdue ? h('span', { class: 'eq-bd bo', style: 'margin-left:4px', text: 'Quá hạn' }) : null
          ])
        ]);
      }))
    ]);
    boxEl.appendChild(h('div', { class: 'eq-tblwrap' }, tb));
    return boxEl;
  }

  function buildHistoryBox() {
    var boxEl = h('div', { class: 'eq-bx' });
    var machines = [];
    var seen = {};
    (D.points || []).forEach(function (p) {
      if (p.area === 'OUT' || seen[p.target]) return;
      seen[p.target] = true;
      machines.push({ id: p.target, name: p.label });
    });
    if (!histMachine || !seen[histMachine]) histMachine = machines[0] ? machines[0].id : '';
    S.equipHistMachine = histMachine;

    var mSel = sel(machines, histMachine);
    var pSel = sel([{ id: '1', name: '1 tháng' }, { id: '3', name: '3 tháng' }, { id: '6', name: '6 tháng' }], histMonths);
    var listEl = h('div', { class: 'eq-histlist' });

    boxEl.appendChild(h('h4', { class: 'eq-histhead' }, [
      h('span', { text: 'Lịch sử máy' }),
      h('span', { class: 'eq-histctl' }, [mSel, pSel])
    ]));
    boxEl.appendChild(listEl);

    function loadHist() {
      if (!mSel.value) { clear(listEl).appendChild(h('div', { class: 'hint', text: 'Chưa có máy.' })); return; }
      histMachine = mSel.value;
      histMonths = pSel.value;
      S.equipHistMachine = histMachine;
      S.equipHistMonths = histMonths;
      var toD = new Date();
      var fromD = new Date(toD.getFullYear(), toD.getMonth() - Number(histMonths || 3), toD.getDate());
      clear(listEl).appendChild(h('div', { class: 'hint', text: 'Đang tải…' }));
      S.ctx.api('GET', '/api/checksheet/equip/history?' + qs({ machine: histMachine, from: dateInput(fromD), to: dateInput(toD) }), undefined, 'equipHist').then(function (r) {
        if (!listEl.isConnected) return;
        clear(listEl);
        var items = r.items || [];
        if (!items.length) {
          listEl.appendChild(h('div', { class: 'hint', style: 'padding:8px 0', text: 'Không có mục NG trong khoảng thời gian này.' }));
          return;
        }
        var maxC = items[0].count || 1;
        items.forEach(function (it) {
          var w = Math.max(8, Math.round((it.count || 0) * 100 / maxC));
          listEl.appendChild(h('div', { class: 'eq-hist' }, [
            h('span', { title: it.text, text: it.text }),
            h('i', { style: 'width:' + w + '%' }),
            h('b', { text: String(it.count || 0) })
          ]));
        });
      }, function (e) { if (e && !e.aborted) clear(listEl).appendChild(h('div', { class: 'bad', text: e.message || String(e) })); });
    }

    mSel.addEventListener('change', loadHist);
    pSel.addEventListener('change', loadHist);
    loadHist();
    return boxEl;
  }

  function render() {
    if (!D) return;
    dateEl.value = D.date;
    s1Btn.classList.toggle('primary', D.slot === 's1');
    s2Btn.classList.toggle('primary', D.slot === 's2');

    var canSeeStd = D.canHandover || D.isAdmin || (state.user && state.user.level >= 2);
    stdBtn.style.display = canSeeStd ? '' : 'none';
    if (canSeeStd) {
      var pendHo = (D.handovers || []).length;
      setBtn(stdBtn, pendHo ? 'Máy mẫu (' + pendHo + ')' : 'Máy mẫu', 'star');
    }

    var desk = window.innerWidth > 820;
    fab.style.display = !desk && D.canFill ? '' : 'none';

    var late = isLateNow();
    clear(content);

    var gridBox = buildGridBlock();
    var ft = completeFoot();
    if (ft) gridBox.appendChild(ft);

    var kpiRow = buildKpiRow(late);
    var actBox = buildActionsBox();
    var histBox = buildHistoryBox();

    if (desk) {
      content.appendChild(kpiRow);
      var rightCol = h('div', { class: 'eq-side' }, [actBox, histBox]);
      content.appendChild(h('div', { class: 'eq-two' }, [gridBox, rightCol]));
    } else {
      var dueTxt = D.due ? fmtDT(D.due).slice(11, 16) : '';
      var pct = D.total ? Math.round((D.done || 0) * 100 / D.total) : 0;
      content.appendChild(h('div', { class: 'eqp' + (late ? ' late' : '') }, [
        h('span', { text: (D.slotLabel || '') + ' ' + fmtD(D.date).slice(0, 5) + (dueTxt ? ' · hạn ' + dueTxt : '') }),
        h('b', { text: (D.done || 0) + '/' + (D.total || 0) })
      ]));
      content.appendChild(h('div', { class: 'eqbar' + (late ? ' late' : '') }, h('div', { style: 'width:' + pct + '%' })));
      content.appendChild(gridBox);
      content.appendChild(h('div', { class: 'eq-mob-extra' }, [kpiRow, actBox, histBox]));
    }
  }

  function exportExcel() {
    if (!D) return;
    xlBtn.disabled = true;
    toast('Đang tạo file Excel…');
    api('GET', '/api/checksheet/actions?' + qs({ group: 'EQUIP', status: 'all' })).then(function (r) {
      return r.actions || [];
    }, function () {
      return D.openActions || [];
    }).then(function (acts) {
      var H = function (a) { return a.map(function (x) { return { v: x, s: 4 }; }); };
      var C = function (a) { return a.map(function (x) { return { v: x === null || x === undefined ? '' : x, s: 6 }; }); };
      var areaName = { OUT: 'Ngoài xưởng', A: 'Khu A', B: 'Khu B' };
      var rows1 = [H(['Khu', 'Điểm kiểm tra', 'Máy mẫu', 'Trạng thái', 'Số NG', 'Người điền', 'Giờ điền', 'Quét QR', 'Quá nhanh'])];
      (D.points || []).forEach(function (p) {
        var st = p.state === 'ok' ? 'OK' : p.state === 'ng' ? 'NG' : 'Chưa kiểm';
        rows1.push(C([
          areaName[p.area] || p.area || '',
          p.label,
          p.isStd ? 'Có' : '',
          st,
          p.state === 'none' ? '' : (p.ng || 0),
          p.filledBy || '',
          p.filledAt ? fmtDT(p.filledAt).slice(0, 16) : '',
          p.state === 'none' ? '' : (p.viaQr ? 'Có' : 'Không'),
          p.state === 'none' ? '' : (p.fast ? 'Có' : '')
        ]));
      });
      (D.weekly || []).forEach(function (w) {
        var st = w.state === 'ok' ? 'OK' : w.state === 'ng' ? 'NG' : 'Chưa kiểm';
        rows1.push(C(['Kiểm tuần', w.label, '', st, '', '', '', '', '']));
      });

      var stLabel = { New: 'Mới', Doing: 'Đang xử lý', Review: 'Chờ duyệt', Done: 'Đã xử lý', Cancel: 'Hủy' };
      var rows2 = [H(['Mã', 'Điểm', 'Tiêu đề', 'Nhóm lỗi', 'Mô tả', 'Trạng thái', 'Phát hiện', 'Người tạo', 'Hạn', 'Người xử lý', 'Cách xử lý', 'Người duyệt', 'Lý do trả lại'])];
      (acts || []).forEach(function (a) {
        var grp = a.IssueType === '5S_TECH' ? 'Lỗi 5S / Kỹ thuật' : (a.IssueType === 'EQUIPMENT' ? 'Lỗi thiết bị' : '');
        rows2.push(C([
          a.Id, a.TargetLabel || '', a.Title || '', grp, a.Detail || '',
          stLabel[a.Status] || a.Status || '', fmtDT(a.CreatedAt).slice(0, 16), a.CreatedBy || '',
          a.DueAt ? fmtDT(a.DueAt).slice(0, 16) : '', a.DoneBy || '', a.DoneNote || '',
          a.ClosedBy || '', a.RejectNote || ''
        ]));
      });

      var blob = makeXlsx('Check sheet', rows1, [14, 24, 10, 14, 10, 18, 18, 10, 10], {
        plain: true,
        stylesXml: CS_XLS_STYLES,
        extraSheets: [{ name: 'Lỗi', rows: rows2, widths: [8, 14, 34, 18, 30, 14, 18, 16, 18, 16, 28, 16, 24], opts: { plain: true } }]
      });
      download(blob, 'CheckSheet_ThietBi_' + D.date + '_' + D.slot + '.xlsx');
    }).then(function () { xlBtn.disabled = false; }, function (e) { xlBtn.disabled = false; fail(e); });
  }

  function openHandoverDlg() {
    if (!D) return;
    var ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) ov.remove(); } });
    var bodyEl = h('div', { class: 'body eq-hodlg' });
    var dlg = h('div', { class: 'dialog wide' }, [
      h('div', { class: 'dlghead' }, [
        h('h3', { text: 'Máy mẫu & Bàn giao' }),
        h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', onclick: function () { ov.remove(); } }, '✕')
      ]),
      bodyEl,
      h('div', { class: 'foot' }, [btn('Đóng', function () { ov.remove(); }, 'primary')])
    ]);
    ov.appendChild(dlg);
    document.body.appendChild(ov);

    function drawHo() {
      clear(bodyEl);
      var stds = [];
      var seenS = {};
      (D.points || []).forEach(function (p) {
        if (p.isStd && !seenS[p.target]) { seenS[p.target] = true; stds.push(p); }
      });

      bodyEl.appendChild(h('h4', { class: 'eq-hoh', text: 'Danh sách máy mẫu (' + stds.length + ')' }));
      if (!stds.length) {
        bodyEl.appendChild(h('div', { class: 'hint', text: 'Chưa có máy mẫu nào.' }));
      } else {
        var stdWrap = h('div', { class: 'eq-stdlist' });
        stds.forEach(function (p) {
          var row = h('div', { class: 'eq-stdchip' }, [h('span', { text: '★ ' + p.label })]);
          if (D.isAdmin) {
            row.appendChild(btn('Bỏ máy mẫu', function () {
              confirmDlg('Bỏ cờ máy mẫu của ' + p.label + '?', { okText: 'Bỏ máy mẫu' }).then(function (ok) {
                if (!ok) return;
                api('POST', '/api/checksheet/equip/std/' + p.target, { on: false }).then(function () {
                  toast('Đã bỏ máy mẫu ' + p.label + '.');
                  load().then(function () { if (ov.isConnected) drawHo(); });
                }, fail);
              });
            }, 'danger sm'));
          }
          stdWrap.appendChild(row);
        });
        bodyEl.appendChild(stdWrap);
      }

      var hos = D.handovers || [];
      bodyEl.appendChild(h('h4', { class: 'eq-hoh', text: 'Phiếu bàn giao chờ xác nhận (' + hos.length + ')' }));
      if (!hos.length) {
        bodyEl.appendChild(h('div', { class: 'hint', text: 'Không có phiếu bàn giao đang chờ.' }));
      } else {
        hos.forEach(function (hr) {
          var me = state.user ? String(state.user.userName || '').toLowerCase() : '';
          var canCancel = D.isAdmin || D.canHandover || (state.user && state.user.level >= 2) || String(hr.CreatedBy || '').toLowerCase() === me;
          var btns = h('div', { class: 'eq-hobts' });
          if (hr.HasPhoto) {
            btns.appendChild(btn('Xem ảnh', function () {
              var z = h('div', { class: 'overlay', onclick: function () { z.remove(); } }, h('div', { class: 'photoview' }, [
                h('img', { src: '/api/checksheet/equip/handover/' + hr.Id + '/photo', alt: 'Ảnh bàn giao' }),
                h('div', { class: 'hint', text: hr.MachineCode + ' · ' + (hr.CreatedBy || '') + ' · ' + fmtDT(hr.CreatedAt).slice(0, 16) })
              ]));
              document.body.appendChild(z);
            }, 'sm'));
          }
          if (hr.canConfirm) {
            btns.appendChild(btn('Nhận bàn giao', function () {
              api('POST', '/api/checksheet/equip/handover/' + hr.Id, { op: 'accept' }).then(function () {
                toast('Đã xác nhận nhận máy mẫu ' + hr.MachineCode + '.');
                load().then(function () { if (ov.isConnected) drawHo(); });
              }, fail);
            }, 'primary sm'));
          }
          if (canCancel) {
            btns.appendChild(btn('Hủy', function () {
              confirmDlg('Hủy phiếu bàn giao máy ' + hr.MachineCode + '?', { okText: 'Hủy phiếu' }).then(function (ok) {
                if (!ok) return;
                api('POST', '/api/checksheet/equip/handover/' + hr.Id, { op: 'cancel' }).then(function () {
                  toast('Đã hủy phiếu bàn giao.');
                  load().then(function () { if (ov.isConnected) drawHo(); });
                }, fail);
              });
            }, 'danger sm'));
          }
          bodyEl.appendChild(h('div', { class: 'eq-horow' }, [
            h('div', { class: 'eq-hoinfo' }, [
              h('b', { text: hr.MachineCode }),
              h('span', { class: 'hint', text: (hr.CreatedBy || '') + ' · ' + fmtDT(hr.CreatedAt).slice(0, 16) }),
              hr.Note ? h('div', { text: hr.Note }) : null
            ]),
            btns
          ]));
        });
      }

      if (D.canHandover) {
        bodyEl.appendChild(h('h4', { class: 'eq-hoh', text: 'Tạo bàn giao máy mẫu' }));
        var avail = [], seenA = {};
        (D.points || []).forEach(function (p) {
          if (p.area === 'OUT' || p.isStd || seenA[p.target]) return;
          seenA[p.target] = true;
          avail.push({ id: p.target, name: p.label });
        });
        if (!avail.length) {
          bodyEl.appendChild(h('div', { class: 'hint', text: 'Tất cả máy đã là máy mẫu.' }));
        } else {
          var mSel = sel(avail, avail[0].id);
          var noteIn = h('input', { type: 'text', maxlength: 500, placeholder: 'Ghi chú bàn giao (không bắt buộc)', style: 'flex:1;min-width:160px' });
          var ps = { photo: null };
          var thumb = h('img', { class: 'cthumb big', style: 'display:none', alt: 'Ảnh bàn giao' });
          var pickBtn = csPickPhoto(thumb, ps);
          var createBtn = btn('Tạo bàn giao', function () {
            if (!mSel.value) { toast('Chọn máy.', true); return; }
            if (!ps.photo) { toast('Cần chụp ảnh bàn giao máy mẫu.', true); return; }
            createBtn.disabled = true;
            api('POST', '/api/checksheet/equip/handover', { machineId: Number(mSel.value), note: noteIn.value.trim(), photo: ps.photo }).then(function () {
              toast('Đã tạo phiếu bàn giao máy mẫu.');
              load().then(function () { if (ov.isConnected) drawHo(); });
            }, function (e) { createBtn.disabled = false; fail(e); });
          }, 'primary');
          bodyEl.appendChild(h('div', { class: 'eq-hoform' }, [
            h('div', { class: 'eq-hofrow' }, [mSel, noteIn]),
            h('div', { class: 'eq-hofrow' }, [pickBtn, thumb, createBtn])
          ]));
        }
      }
    }
    drawHo();
  }

  S.reloadEquip = function () {
    if (wrap.isConnected && S.tab === 'equip' && !S.fromEquip) load(true);
  };

  var onQueue = function (ev) {
    if (!wrap.isConnected) { window.removeEventListener('mes-csq', onQueue); return; }
    if (ev.detail && ev.detail.sent > 0) load(true);
    else refreshPendingMap().then(function () { if (D && wrap.isConnected) render(); });
  };
  window.addEventListener('mes-csq', onQueue);

  var tmr = setInterval(function () {
    if (!wrap.isConnected || (S.ctx && !S.ctx.alive())) { clearInterval(tmr); return; }
    if (!document.hidden && S.tab === 'equip' && !S.fromEquip) load(true);
  }, 60000);

  load();
}
