'use strict';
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
