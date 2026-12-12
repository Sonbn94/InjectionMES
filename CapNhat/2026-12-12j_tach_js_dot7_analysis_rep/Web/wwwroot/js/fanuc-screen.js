'use strict';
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
