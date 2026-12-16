'use strict';
function dtShiftTab(box) {
  var L = state.lookups, machine = sel(L.machines, null, true), crew = crewSel(),
    from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }),
    to = h('input', { type: 'date', value: dateInput(new Date()) }),
    shiftStop = [], mode = 'shift', curView = null, lastRows = [], lastOut = null, detSeq = 0, printing = false;
  function fmtHM(s) { return s ? String(s).slice(11, 16) : ''; }
  function fmtHMS(s) { return s ? String(s).slice(11, 19) : ''; }
  function fmtDMHM(s) { return s ? String(s).slice(8, 10) + '/' + String(s).slice(5, 7) + ' ' + String(s).slice(11, 16) : ''; }
  function localIsoSec(d) {
    return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + 'T' + pad(d.getHours()) + ':' + pad(d.getMinutes()) + ':' + pad(d.getSeconds());
  }
  function withSub(main, sub) { return h('span', null, [main, h('small', { class: 'dtu-sub', text: sub })]); }
  function pcBadge(v) {
    return v === null || v === undefined ? '–' : h('span', { class: 'dtu-pc ' + (v >= 50 ? 'hi' : v >= 25 ? 'mid' : 'lo'), text: v + '%' });
  }
  function lateCell(r) {
    var sub = [r.ReasonName || r.ReasonCode || '', r.AssignedBy || '', r.AssignedAt ? fmtDMHM(r.AssignedAt) : ''].filter(Boolean).join(' · ');
    return h('span', null, [h('span', { class: 'dtu-late', text: 'Gán muộn' }), sub ? h('span', { class: 'dtu-lated', text: sub }) : null]);
  }
  function reasonBtn(r) {
    return canCreate('downtime')
      ? btn('Chọn lý do', function () { dtQuick([r], true, function () { reload(); refreshDtBadge(); }); }, 'rbtn need', 'hand-click')
      : null;
  }
  function errText(v, r) {
    var p = [];
    if (r.ErrMinutes > 0) p.push((v || 'Lỗi') + ' · ' + num(r.ErrMinutes, 1) + ' phút');
    if (r.OffMinutes > 0) p.push('Tắt máy / Mất KN · ' + num(r.OffMinutes, 1) + ' phút');
    return p.join(' · ');
  }
  function timeCell(val, orig, isEdge, edgeTxt, showDate) {
    var m = showDate ? fmtDMHM(val) : fmtHM(val);
    if (!isEdge || !orig) return m;
    var o = String(orig).slice(0, 10) === String(val).slice(0, 10) ? fmtHM(orig) : fmtDMHM(orig);
    return withSub(m, edgeTxt + ' · ' + o);
  }
  function detailUrl(r) {
    var f = String(r.PartStart || r.StartTime || '').slice(0, 19);
    var pe = String(r.PartEnd || r.EndTime || '').slice(0, 19);
    var t = r.Ongoing ? localIsoSec(new Date()) : pe;
    if (r.Ongoing && pe && pe > t) t = pe;
    if (!t || t <= f) t = localIsoSec(new Date());
    return '/api/downtime/unassigned/detail?' + qs({
      machine: r.MachineId,
      from: f,
      to: t,
      shiftDate: String(r.ShiftDate || '').slice(0, 10),
      shiftId: r.ShiftId
    });
  }
  function makeDetCols(withShift) {
    var cols = [{ key: 'Machine', label: 'Máy' }];
    if (withShift) {
      cols.push({
        key: 'ShiftName', label: 'Ca',
        fmt: function (v, r) { return fmtD(r.ShiftDate).slice(0, 5) + ' · ' + (v || '') + (r.CurrentShift ? ' (ca hiện tại)' : ''); },
        csv: function (v, r) { return fmtD(r.ShiftDate) + ' ' + (v || ''); }
      });
    }
    return cols.concat([
      { key: 'PartStart', label: 'Bắt đầu', fmt: function (v, r) { return timeCell(v, r.StartTime, r.FromPrev, 'từ ca trước', withShift); }, csv: fmtDT },
      { key: 'PartEnd', label: 'Kết thúc', fmt: function (v, r) { return r.Ongoing ? 'đang dừng' : timeCell(v, r.EndTime, r.ToNext, 'sang ca sau', withShift); }, csv: function (v, r) { return r.Ongoing ? 'đang dừng' : fmtDT(v); } },
      { key: 'Minutes', label: 'Phút (trong ca)', num: true, fmt: function (v) { return num(v, 1); } },
      { key: 'TotalMinutes', label: 'Tổng phút', num: true, fmt: function (v) { return num(v, 1); } },
      { key: 'AlarmText', label: 'Lỗi / Mất KN', wrap: true, fmt: errText, csv: errText },
      {
        key: 'Status', label: 'Trạng thái', wrap: true,
        fmt: function (v, r) {
          if (r.Status === 'MUON') return lateCell(r);
          var rb = reasonBtn(r);
          var bd = h('span', { class: 'badge', style: 'background:var(--alarm)', text: 'Chưa gán' });
          return rb ? h('span', { class: 'dtu-nowrap' }, [bd, ' ', rb]) : bd;
        },
        csv: function (v, r) {
          if (r.Status === 'MUON') return ['Gán muộn', r.ReasonName || r.ReasonCode || '', r.AssignedBy || '', r.AssignedAt ? fmtDT(r.AssignedAt) : ''].filter(Boolean).join(' · ');
          return 'Chưa gán';
        }
      }
    ]);
  }
  var csvCols = [
    { key: 'ShiftDate', label: 'Ngày', fmt: fmtD },
    { key: 'ShiftName', label: 'Ca' },
    { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt }
  ].concat(makeDetCols(false), [
    { key: 'ReasonName', label: 'Lý do' },
    { key: 'AssignedBy', label: 'Người gán' },
    { key: 'AssignedAt', label: 'Lúc gán', fmt: fmtDT }
  ]);
  var sumCols = [
    { key: 'ShiftDate', label: 'Ngày', fmt: fmtD },
    { key: 'ShiftName', label: 'Ca', fmt: function (v, r) { return (v || '') + (r.CurrentShift ? ' (ca hiện tại)' : ''); } },
    { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt },
    { key: 'Stops', label: 'Số lần', num: true },
    { key: 'Minutes', label: 'Phút chưa gán', num: true, fmt: function (v) { return num(v, 0); } },
    { key: 'Pct', label: '% chưa gán', num: true, fmt: pcBadge, csv: function (v) { return v === null ? '' : v + '%'; } },
    { key: 'Late', label: 'Gán muộn', num: true, fmt: function (v) { return v > 0 ? h('span', { class: 'dtu-late', text: String(v) }) : '0'; } },
    { key: 'Machines', label: 'Số máy', num: true },
    { key: 'MachineList', label: 'Máy', wrap: true }
  ];
  var machCols = [
    { key: 'Machine', label: 'Máy' },
    { key: 'Stops', label: 'Số lần', num: true },
    { key: 'Minutes', label: 'Phút chưa gán', num: true, fmt: function (v) { return num(v, 0); } },
    { key: 'Late', label: 'Gán muộn', num: true, fmt: function (v) { return v > 0 ? h('span', { class: 'dtu-late', text: String(v) }) : '0'; } },
    { key: 'Shifts', label: 'Số ca', num: true },
    { key: 'LatestShift', label: 'Ca gần nhất', sortBy: function (v, r) { return r._latestKey || ''; } }
  ];
  function buildGroups(rows) {
    var stopMap = Object.create(null);
    (shiftStop || []).forEach(function (s) {
      var k = (s.ShiftDate ? String(s.ShiftDate).slice(0, 10) : '') + '|' + s.ShiftId;
      stopMap[k] = Number(s.StopMinutes) || 0;
    });
    var sMap = Object.create(null), sumRows = [];
    var mMap = Object.create(null), machRows = [];
    (rows || []).forEach(function (r) {
      var d = r.ShiftDate ? String(r.ShiftDate).slice(0, 10) : '', sk = d + '|' + r.ShiftId, g = sMap[sk];
      if (!g) {
        g = {
          _key: sk, ShiftDate: r.ShiftDate, ShiftId: r.ShiftId, ShiftName: r.ShiftName,
          CrewCode: r.CrewCode, CrewName: r.CrewName, CurrentShift: r.CurrentShift,
          Stops: 0, Minutes: 0, Late: 0, Pct: null, Machines: 0, MachineList: '',
          _mach: Object.create(null), _machOrder: [], _rows: []
        };
        sMap[sk] = g; sumRows.push(g);
      }
      if (r.Status === 'MUON') g.Late += 1;
      else { g.Stops += 1; g.Minutes += r.Minutes || 0; }
      if (r.CurrentShift) g.CurrentShift = 1;
      if (r.Machine && !g._mach[r.Machine]) { g._mach[r.Machine] = 1; g._machOrder.push(r.Machine); }
      g._rows.push(r);

      var mk = r.Machine || String(r.MachineId || ''), m = mMap[mk];
      if (!m) {
        m = {
          Machine: r.Machine, MachineId: r.MachineId, Stops: 0, Minutes: 0, Late: 0,
          Shifts: 0, LatestShift: '', _latestKey: '', _shifts: Object.create(null), _rows: []
        };
        mMap[mk] = m; machRows.push(m);
      }
      if (r.Status === 'MUON') m.Late += 1;
      else { m.Stops += 1; m.Minutes += r.Minutes || 0; }
      if (!m._shifts[sk]) { m._shifts[sk] = 1; m.Shifts += 1; }
      var lk = d + '|' + ('0000' + (r.ShiftId || 0)).slice(-4);
      if (lk > m._latestKey) {
        m._latestKey = lk;
        m.LatestShift = fmtD(r.ShiftDate).slice(0, 5) + ' · ' + (r.ShiftName || '');
      }
      m._rows.push(r);
    });
    sumRows.forEach(function (g) {
      g.Minutes = Math.round(g.Minutes * 10) / 10;
      var sm = stopMap[g._key] || 0;
      g.Pct = sm > 0 ? Math.round((g.Minutes / sm) * 100) : null;
      g.Machines = g._machOrder.length;
      g.MachineList = g._machOrder.join(', ');
      delete g._mach; delete g._machOrder;
    });
    sumRows.sort(function (a, b) {
      var da = (a.ShiftDate || '').slice(0, 10), db = (b.ShiftDate || '').slice(0, 10);
      if (da !== db) return db < da ? -1 : 1;
      return (b.ShiftId || 0) - (a.ShiftId || 0);
    });
    machRows.forEach(function (m) {
      m.Minutes = Math.round(m.Minutes * 10) / 10;
      delete m._shifts;
    });
    machRows.sort(function (a, b) {
      return (b.Minutes - a.Minutes) || (b.Late - a.Late) || String(a.Machine || '').localeCompare(String(b.Machine || ''), 'vi', { numeric: true });
    });
    return { sumRows: sumRows, sMap: sMap, machRows: machRows, mMap: mMap };
  }
  function activePrintScope() {
    var gr = buildGroups(lastRows);
    if (curView && curView.type === 'detail' && curView.row) {
      var r = curView.row;
      return { rows: [r], title: (r.Machine || '') + ' · ' + fmtDMHM(r.PartStart) };
    }
    if (curView && curView.type === 'shift' && gr.sMap[curView.key]) {
      var g = gr.sMap[curView.key];
      return { rows: g._rows, title: fmtD(g.ShiftDate) + ' · ' + (g.ShiftName || '') + (crewFmt(null, g) ? ' · ' + crewFmt(null, g) : '') };
    }
    if (curView && curView.type === 'machine' && gr.mMap[curView.machine]) {
      var m = gr.mMap[curView.machine];
      return { rows: m._rows, title: 'Máy ' + m.Machine + ' (' + fmtD(from.value) + ' – ' + fmtD(to.value) + ')' };
    }
    return { rows: lastRows || [], title: 'Tất cả ca (' + fmtD(from.value) + ' – ' + fmtD(to.value) + ')' };
  }
  function printMeeting(targetRows, title, triggerBtn) {
    if (printing) return;
    if (!targetRows || !targetRows.length) { toast('Không có dòng nào để in.', true); return; }
    printing = true;
    var activeBtn = triggerBtn || printBtn;
    setBusy(activeBtn, true, 'Đang tải…');
    var total = targetRows.length, list = targetRows.slice(0, 40), remain = total - list.length, details = [];
    var chain = Promise.resolve();
    list.forEach(function (r) {
      chain = chain.then(function () {
        return api('GET', detailUrl(r)).catch(function () { return null; }).then(function (d) { details.push(d); });
      });
    });
    chain.then(function () {
      printing = false; setBusy(activeBtn, false);
      var old = document.getElementById('dtuprint'); if (old) old.remove();
      var boxP = h('div', { id: 'dtuprint' });
      boxP.appendChild(h('div', { class: 'dtup-head' }, [
        h('b', { text: 'DANH SÁCH HỌP DỪNG MÁY CHƯA GÁN LÝ DO' }),
        h('span', { text: title + ' · ' + total + ' lần · In lúc ' + fmtDT(localIsoSec(new Date())).slice(0, 16) })
      ]));
      list.forEach(function (r, idx) {
        var d = details[idx] || {};
        var stTxt = r.Status === 'MUON'
          ? 'Gán muộn: ' + (r.ReasonName || r.ReasonCode || '') + (r.AssignedBy ? ' (' + r.AssignedBy + ')' : '')
          : 'CHƯA GÁN';
        var headTxt = (idx + 1) + '. ' + (r.Machine || '') + ' · ' + fmtD(r.ShiftDate).slice(0, 5) + ' ' + (r.ShiftName || '') +
          ' · ' + fmtDMHM(r.PartStart) + ' → ' + (r.Ongoing ? 'đang dừng' : fmtDMHM(r.PartEnd)) +
          ' · ' + num(r.Minutes, 1) + ' phút' + (r.TotalMinutes !== r.Minutes ? ' (tổng ' + num(r.TotalMinutes, 1) + 'p)' : '') +
          ' · ' + stTxt;
        var moldTxt = d.mold
          ? (d.mold.Code || '') + (d.mold.ProductName ? ' (' + d.mold.ProductName + ')' : '') + (d.mold.StdCycleSec ? ' · chuẩn ' + num(d.mold.StdCycleSec, 1) + 's' : '')
          : '–';
        var planTxt = (d.plan && d.plan.length)
          ? d.plan.map(function (p) { return (p.ItemCode || p.Item || '') + ': ' + num(p.PlanQty, 0) + ' sp'; }).join(', ')
          : '–';
        var alTxt = (d.alarms && d.alarms.length)
          ? d.alarms.slice(0, 5).map(function (a) { return fmtHMS(a.StartTime) + ' ' + (a.AlarmNo || '') + ' ' + (a.Message || ''); }).join('; ') + (d.alarms.length > 5 ? ' (+' + (d.alarms.length - 5) + ')' : '')
          : '–';
        var shTxt = (d.shots && d.shots.length)
          ? d.shots.map(function (s) { return fmtHMS(s.Ts) + ': ' + (s.CycleTimeSec != null ? num(s.CycleTimeSec, 1) + 's' : '–'); }).join(' | ')
          : '–';
        var mcTxt = (d.moldChanges && d.moldChanges.length)
          ? d.moldChanges.map(function (mc) { return fmtHM(mc.StartTime) + ' ' + (mc.MoldCode || '') + (mc.Note ? ' (' + mc.Note + ')' : ''); }).join('; ')
          : '–';
        var ntTxt = (d.notes && d.notes.length)
          ? d.notes.map(function (n) { return (n.ActorName ? n.ActorName + ': ' : '') + (n.Note || ''); }).join('; ')
          : '–';
        var pRow = function (lbl, val) { return h('div', { class: 'dtup-row' }, [h('b', { text: lbl + ': ' }), val]); };
        boxP.appendChild(h('div', { class: 'dtup-item' }, [
          h('div', { class: 'dtup-itop', text: headTxt }),
          pRow('Khuôn / KHSX', moldTxt + ' | KHSX: ' + planTxt),
          pRow('Alarm', alTxt),
          pRow('5 shot cuối', shTxt),
          pRow('Lắp/tháo khuôn', mcTxt),
          pRow('Ghi chú ca', ntTxt),
          h('div', { class: 'dtup-reason', text: 'Lý do sau họp: ________________________________________________________________' })
        ]));
      });
      if (remain > 0) boxP.appendChild(h('div', { class: 'dtup-more', text: '… còn ' + remain + ' dòng' }));
      boxP.appendChild(h('div', { class: 'dtup-sign' }, [h('span', { text: 'Trưởng ca / Kỹ thuật' })]));
      document.body.appendChild(boxP);
      document.body.classList.add('dtuprinting');
      var done = function () { document.body.classList.remove('dtuprinting'); boxP.remove(); window.removeEventListener('afterprint', done); };
      window.addEventListener('afterprint', done);
      setTimeout(function () { window.print(); }, 150);
    }, function () {
      printing = false; setBusy(activeBtn, false);
    });
  }
  function showStopDetail(r, parentView) {
    curView = { type: 'detail', machineId: r.MachineId, partStart: r.PartStart, row: r, parent: parentView };
    var my = ++detSeq;
    clear(lastOut);
    var endTxt = r.Ongoing ? 'đang dừng' : fmtDMHM(r.PartEnd);
    var rb = r.Status !== 'MUON' ? reasonBtn(r) : null;
    lastOut.appendChild(h('div', { class: 'bar' }, [
      btn('Quay lại', function () {
        if (parentView && parentView.type === 'shift') showShift(parentView.key);
        else if (parentView && parentView.type === 'machine') showMachine(parentView.machine);
        else showSummary();
      }, '', 'arrow-left'),
      h('b', { class: 'dtu-titl', text: (r.Machine || '') + ' · ' + fmtDMHM(r.PartStart) + ' – ' + endTxt }),
      rb
    ]));
    var kp = function (v, l) { return h('div', { class: 'anabox' }, [h('div', { class: 'anav', text: v }), h('div', { class: 'anal', text: l })]); };
    var alVal = h('div', { class: 'anav', text: '…' }), mcVal = h('div', { class: 'anav', text: '…' });
    var kpi = h('div', { class: 'anakpi' }, [
      kp(num(r.Minutes, 1), 'Phút trong ca'),
      kp(num(r.TotalMinutes, 1), 'Tổng phút'),
      h('div', { class: 'anabox' }, [alVal, h('div', { class: 'anal', text: 'Số alarm' })]),
      h('div', { class: 'anabox' }, [mcVal, h('div', { class: 'anal', text: 'Lắp/tháo khuôn' })])
    ]);
    var dgrid = h('div', { class: 'dtu-dgrid' });
    var wrap = h('div', { class: 'dtu-detwrap' }, [kpi, dgrid]);
    lastOut.appendChild(wrap);
    var box = function (t, c) { return h('div', { class: 'anabox' }, [h('h4', { text: t }), c]); };
    var kv = function (a, b) { return h('div', { class: 'dtu-logl' }, [h('span', { text: a + ': ' }), b]); };
    var emptyLine = function () { return h('div', { class: 'dtu-logl', text: '–' }); };
    api('GET', detailUrl(r)).then(function (d) {
      if (my !== detSeq) return;
      d = d || {};
      var alarms = d.alarms || [], shots = d.shots || [], mcs = d.moldChanges || [],
        plan = d.plan || [], notes = d.notes || [], rlog = d.reasonLog || [];
      alVal.textContent = String(alarms.length);
      mcVal.textContent = mcs.length ? 'Có' : 'Không';

      var moldEl;
      if (!d.mold && !plan.length) {
        moldEl = emptyLine();
      } else {
        var mkids = [];
        if (d.mold) {
          mkids.push(kv('Mã khuôn', (d.mold.Code || '–') + (d.mold.Cavity ? ' · ' + d.mold.Cavity + ' cav' : '') + (d.mold.StdCycleSec ? ' · chuẩn ' + num(d.mold.StdCycleSec, 1) + 's' : '')));
          mkids.push(kv('Sản phẩm', [d.mold.ProductName, d.mold.Model, d.mold.Item].filter(Boolean).join(' · ') || '–'));
        }
        mkids.push(kv('KHSX ca', plan.length ? plan.map(function (p) { return [p.ItemCode, p.Model, p.Item].filter(Boolean).join(' / ') + ': ' + num(p.PlanQty, 0) + ' sp'; }).join(' · ') : '–'));
        moldEl = h('div', null, mkids);
      }

      var alEl = alarms.length ? grid(alarms, [
        { key: 'StartTime', label: 'Giờ', fmt: fmtHMS },
        { key: 'AlarmNo', label: 'Mã' },
        { key: 'Message', label: 'Nội dung', wrap: true }
      ], {
        noSort: true,
        mobile: function (a) {
          return mline((a.AlarmNo ? a.AlarmNo + ' · ' : '') + (a.Message || ''), fmtHMS(a.StartTime) + (a.EndTime ? ' → ' + fmtHMS(a.EndTime) : ''));
        }
      }) : emptyLine();

      var std = d.stdCycleSec != null ? Number(d.stdCycleSec) : null;
      var shEl = shots.length ? grid(shots, [
        { key: 'Ts', label: 'Giờ', fmt: fmtHMS },
        {
          key: 'CycleTimeSec', label: 'Chu kỳ (s)', num: true,
          fmt: function (v) { return v != null ? num(v, 1) : '–'; },
          cls: function (v, sh) { var st = sh.StdCycleSec != null ? Number(sh.StdCycleSec) : std; return (st > 0 && v != null && Number(v) > st * 1.1) ? 'bad' : ''; }
        },
        {
          key: 'StdCycleSec', label: 'So chuẩn', num: true,
          fmt: function (v, sh) {
            var st = v != null ? Number(v) : std;
            if (!(st > 0) || sh.CycleTimeSec == null) return '–';
            var diff = Number(sh.CycleTimeSec) - st;
            return (diff >= 0 ? '+' : '') + num(diff, 1);
          },
          cls: function (v, sh) { var st = v != null ? Number(v) : std; return (st > 0 && sh.CycleTimeSec != null && Number(sh.CycleTimeSec) > st * 1.1) ? 'bad' : ''; }
        }
      ], {
        noSort: true,
        mobile: function (sh) {
          var st = sh.StdCycleSec != null ? Number(sh.StdCycleSec) : std;
          var cyc = sh.CycleTimeSec != null ? num(sh.CycleTimeSec, 1) + 's' : '–';
          var diffTxt = (st > 0 && sh.CycleTimeSec != null) ? ((Number(sh.CycleTimeSec) - st >= 0 ? '+' : '') + num(Number(sh.CycleTimeSec) - st, 1) + 's (chuẩn ' + num(st, 1) + 's)') : '';
          var isBad = st > 0 && sh.CycleTimeSec != null && Number(sh.CycleTimeSec) > st * 1.1;
          return mline(fmtHMS(sh.Ts) + ' · ' + cyc, diffTxt, isBad ? h('span', { class: 'badge', style: 'background:var(--alarm)', text: 'Chậm' }) : null);
        }
      }) : emptyLine();

      var mcEl = mcs.length ? grid(mcs, [
        { key: 'StartTime', label: 'Giờ', fmt: fmtHM },
        { key: 'ChangeType', label: 'Loại', fmt: function (v, mc) { return v === 'UNPLANNED' ? 'Đột xuất' : v === 'PLANNED' ? 'Theo KH' : (mc.Note || 'Lắp/tháo'); } },
        { key: 'MoldCode', label: 'Mã khuôn', fmt: function (v) { return v || '–'; } }
      ], {
        noSort: true,
        mobile: function (mc) {
          return mline(fmtHM(mc.StartTime) + ' · ' + (mc.MoldCode || '–'), [mc.ChangeType === 'UNPLANNED' ? 'Đột xuất' : mc.ChangeType === 'PLANNED' ? 'Theo KH' : '', mc.Technician, mc.Note].filter(Boolean).join(' · '));
        }
      }) : emptyLine();

      var noteEl = notes.length ? h('div', null, notes.map(function (n) {
        return h('div', { class: 'dtu-logl' }, [h('span', { text: fmtDMHM(n.CreatedAt) + (n.ActorName ? ' · ' + n.ActorName : '') + ': ' }), n.Note || '–']);
      })) : emptyLine();

      var logEl = rlog.length ? h('div', null, rlog.map(function (lg) {
        return h('div', { class: 'dtu-logl' }, [
          h('span', { text: fmtDMHM(lg.Ts) + ' · ' }),
          (lg.UserName || 'Hệ thống') + ': ' + (lg.OldReason ? lg.OldReason + ' → ' : '') + (lg.NewReason || '–') + (lg.Note ? ' (' + lg.Note + ')' : '')
        ]);
      })) : emptyLine();

      clear(dgrid);
      dgrid.appendChild(box('Khuôn & KHSX', moldEl));
      dgrid.appendChild(box('Alarm trong lúc dừng', alEl));
      dgrid.appendChild(box('5 shot cuối trước dừng', shEl));
      dgrid.appendChild(box('Lắp/tháo khuôn ±10 phút', mcEl));
      dgrid.appendChild(box('Ghi chú ca', noteEl));
      dgrid.appendChild(box('Nhật ký gán lý do', logEl));
    }, function (e) {
      if (my !== detSeq) return;
      alVal.textContent = '–'; mcVal.textContent = '–';
      fail(e);
    });
  }
  function showDetList(rows, title, backLabel, parentView, withShift) {
    clear(lastOut);
    var pBtn = btn('In', function () { printMeeting(rows, title, pBtn); }, '', 'printer');
    lastOut.appendChild(h('div', { class: 'bar' }, [
      btn(backLabel, showSummary, '', 'arrow-left'),
      h('b', { text: title }),
      pBtn
    ]));
    lastOut.appendChild(h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' }, grid(rows, makeDetCols(withShift), {
      sortId: withShift ? 'dtshift-machdet' : 'dtshift-det',
      onRow: function (r) { showStopDetail(r, parentView); },
      mobile: function (r) {
        var bt = fmtHM(r.PartStart), kt = r.Ongoing ? 'đang dừng' : fmtHM(r.PartEnd);
        var sub = (withShift ? fmtD(r.ShiftDate).slice(0, 5) + ' · ' + (r.ShiftName || '') + ' · ' : '') +
          bt + (r.FromPrev ? ' (từ ca trước)' : '') + ' → ' + kt + (r.ToNext ? ' (sang ca sau)' : '') + ' · tổng ' + num(r.TotalMinutes, 1) + ' phút';
        var rt = r.Status === 'MUON' ? h('span', { class: 'dtu-late', text: 'Gán muộn' }) : reasonBtn(r);
        var wrap = h('div', null, [mline(r.Machine + ' · ' + num(r.Minutes, 1) + ' phút', sub, rt)]);
        if (r.Status === 'MUON') {
          var subL = [r.ReasonName || r.ReasonCode || '', r.AssignedBy || '', r.AssignedAt ? fmtDMHM(r.AssignedAt) : ''].filter(Boolean).join(' · ');
          if (subL) wrap.appendChild(h('small', { class: 'dtu-lated', text: subL }));
        }
        return wrap;
      }
    })));
  }
  function showShift(key) {
    var gr = buildGroups(lastRows), g = gr.sMap[key];
    if (!g) { showSummary(); return; }
    curView = { type: 'shift', key: key };
    var tit = fmtD(g.ShiftDate) + ' · ' + (g.ShiftName || '') + (crewFmt(null, g) ? ' · ' + crewFmt(null, g) : '') +
      ' · ' + g.Stops + ' chưa gán · ' + g.Late + ' gán muộn';
    showDetList(g._rows, tit, 'Tất cả ca', curView, false);
  }
  function showMachine(machName) {
    var gr = buildGroups(lastRows), m = gr.mMap[machName];
    if (!m) { showSummary(); return; }
    curView = { type: 'machine', machine: machName };
    var tit = m.Machine + ' · ' + m.Stops + ' chưa gán · ' + m.Late + ' gán muộn';
    showDetList(m._rows, tit, 'Tất cả máy', curView, true);
  }
  function showSummary() {
    curView = null;
    if (!lastOut) return;
    clear(lastOut);
    var gr = buildGroups(lastRows);
    if (mode === 'machine') {
      lastOut.appendChild(grid(gr.machRows, machCols, {
        onRow: function (m) { showMachine(m.Machine); },
        sortId: 'dtshift-mach',
        empty: 'Không có lần dừng nào chưa gán lý do.',
        mobile: function (r) {
          return mline(r.Machine + ' · ' + num(r.Minutes, 0) + ' phút chưa gán',
            r.Stops + ' lần · ' + r.Shifts + ' ca · gần nhất ' + r.LatestShift + (r.Late ? ' · ' + r.Late + ' gán muộn' : ''));
        }
      }));
    } else {
      lastOut.appendChild(grid(gr.sumRows, sumCols, {
        onRow: function (g) { showShift(g._key); },
        sortId: 'dtshift-sum',
        empty: 'Không có lần dừng nào chưa gán lý do.',
        mobile: function (r) {
          return mline(
            fmtD(r.ShiftDate).slice(0, 5) + ' · ' + (r.ShiftName || '') + (r.CurrentShift ? ' (ca hiện tại)' : '') + (crewFmt(null, r) ? ' · ' + crewFmt(null, r) : ''),
            r.Stops + ' lần · ' + num(r.Minutes, 0) + ' phút · ' + r.Machines + ' máy' + (r.Late ? ' · ' + r.Late + ' gán muộn' : ''),
            r.Pct === null ? null : pcBadge(r.Pct)
          );
        }
      }));
    }
  }
  var chipShift = h('button', { type: 'button', class: 'dchip on', text: 'Theo ca', onclick: function () { setMode('shift'); } });
  var chipMach = h('button', { type: 'button', class: 'dchip', text: 'Theo máy', onclick: function () { setMode('machine'); } });
  function setMode(m) {
    mode = m;
    chipShift.classList.toggle('on', m === 'shift');
    chipMach.classList.toggle('on', m === 'machine');
    showSummary();
  }
  var printBtn = btn('In', function () {
    var sc = activePrintScope();
    printMeeting(sc.rows, sc.title, printBtn);
  }, '', 'printer');
  var reload = listPage(box, {
    csvName: 'ChuaGanLyDo',
    cols: csvCols,
    barClass: 'anabar',
    filters: [h('div', { class: 'af afm' }, mfield(machine)), crew ? h('div', { class: 'af' }, field('Tổ', crew)) : null, h('div', { class: 'af' }, field('Từ ngày', from)), h('div', { class: 'af' }, field('Đến ngày', to))],
    barTail: [dateChips(from, to, function () { curView = null; reload(); }), h('div', { class: 'dtu-chips' }, [chipShift, chipMach]), printBtn],
    pick: function (r) { shiftStop = (r && r.shifts) || []; return (r && r.rows) || []; },
    url: function () { return '/api/downtime/unassigned?' + qs({ machine: machine.value, crew: crew ? crew.value : '', from: from.value, to: to.value }); },
    render: function (rows, out) {
      lastRows = rows || [];
      lastOut = out;
      if (curView && curView.type === 'detail') {
        var hit = lastRows.filter(function (x) { return x.MachineId === curView.machineId && x.PartStart === curView.partStart; })[0];
        if (hit) { showStopDetail(hit, curView.parent); return null; }
        curView = curView.parent || null;
      }
      if (curView && curView.type === 'shift') { showShift(curView.key); return null; }
      if (curView && curView.type === 'machine') { showMachine(curView.machine); return null; }
      showSummary();
      return null;
    }
  });
  machine.addEventListener('change', function () { curView = null; reload(); });
  if (crew) crew.addEventListener('change', function () { curView = null; reload(); });
  return function () { detSeq++; };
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
function hoCleanKeep(s) {
  return String(s || '').split(/<\s*\/?\s*parameter\b/i)[0]
    .replace(/\\r\\n|\\n/g, '\n')
    .replace(/\[([^\]]+)\]\([^)]+\)/g, '$1').replace(/\n{3,}/g, '\n\n').trim().replace(/[",]+$/, '');
}
function hoClean(s) {
  return hoCleanKeep(s).replace(/\*\*([^*]+)\*\*/g, '$1');
}
function hoRich(s) {
  var parts = hoCleanKeep(s).split(/\*\*([^*]+)\*\*/);
  var box = h('div', { class: 'ho-ibody' });
  for (var i = 0; i < parts.length; i++) {
    var p = parts[i];
    if (!p) continue;
    if (i % 2 === 1) box.appendChild(h('strong', { text: p }));
    else box.appendChild(document.createTextNode(p.replace(/\*\*/g, '')));
  }
  return box;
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
          hoRich(a.BodyMd), acts));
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
          hoRich(t.BodyMd), tActs));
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
