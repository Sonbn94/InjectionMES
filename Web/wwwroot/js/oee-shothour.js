'use strict';
function groupOeeByShift(rows) {
  var groups = [], map = Object.create(null);
  (rows || []).forEach(function (r) {
    var k = r.ShiftDate + '|' + r.ShiftName, g = map[k];
    if (!g) {
      g = { ShiftDate: r.ShiftDate, ShiftId: r.ShiftId, ShiftStart: r.ShiftStart, ShiftEnd: r.ShiftEnd, ShiftName: r.ShiftName, CrewCode: r.CrewCode, CrewName: r.CrewName, Machines: 0, Shots: 0, TotalParts: 0, RejectParts: 0,
        PlannedSec: 0, PlannedStopSec: 0, RunSec: 0, IdleSec: 0, AlarmSec: 0, OfflineSec: 0, _pNum: 0, _pDen: 0, _rows: [] };
      map[k] = g; groups.push(g);
    }
    var pl = r.PlannedSec || 0, run = r.RunSec || 0;
    var noOee = pl <= 0 || (run <= 0 && pl < 60);                               // máy không có KHSX / nghỉ cả ca (hoặc chỉ sót < 60s lẻ ở mép giao ca) → không tính hiệu suất
    r._noOee = noOee;
    r.StopTotSec = noOee ? 0 : Math.max(0, pl - run);                           // Tổng dừng = Kế hoạch − Chạy (gồm dừng, lỗi, mất kết nối) = (1 − HS thời gian) × Kế hoạch
    r.StopPct = noOee ? null : r.StopTotSec / pl;
    if (noOee) {
      r.Availability = null;
      r.Performance = null;
      r.Quality = null;
      r.OEE = null;
    }
    g.Machines += 1;
    g.Shots += r.Shots || 0;
    g.TotalParts += r.TotalParts || 0;
    g.RejectParts += r.RejectParts || 0;
    if (!noOee) g.PlannedSec += pl;
    g.PlannedStopSec += r.PlannedStopSec || 0;
    g.RunSec += r.RunSec || 0;
    g.IdleSec += r.IdleSec || 0;
    g.AlarmSec += r.AlarmSec || 0;
    g.OfflineSec += r.OfflineSec || 0;
    if (r.Performance !== null && r.Performance !== undefined && (r.RunSec || 0) > 0) {
      g._pNum += r.Performance * r.RunSec;
      g._pDen += r.RunSec;
    }
    g._rows.push(r);
  });
  groups.forEach(function (g) {
    g.Availability = g.PlannedSec > 0 ? Math.min(1, g.RunSec / g.PlannedSec) : null;
    g.StopTotSec = Math.max(0, g.PlannedSec - g.RunSec);                         // cộng từ tổng, không lấy trung bình %
    g.StopPct = g.PlannedSec > 0 ? g.StopTotSec / g.PlannedSec : null;
    g.Performance = g._pDen > 0 ? g._pNum / g._pDen : (g.Availability !== null ? 1 : null);
    g.Quality = g.TotalParts > 0 ? Math.min(1, (g.TotalParts - Math.min(g.RejectParts, g.TotalParts)) / g.TotalParts) : (g.Availability !== null ? 1 : null);
    g.OEE = g.Availability === null ? null : (g.RunSec === 0 ? 0 : g.Availability * g.Performance * g.Quality);
    delete g._pNum; delete g._pDen;
  });
  return groups;
}

function pageOee(page) {
  var L = state.lookups, machine = sel(L.machines, null, true), crew = crewSel(), from = h('input', { type: 'date', value: dateInput(hoursAgo(168)) }), to = h('input', { type: 'date', value: dateInput(new Date()) });
  var hrs = function (v) { return num(v / 3600, 2); };
  var effFmt = function (v) {
    if (v === null || v === undefined) return '';
    return h('span', { style: 'font-weight:600;color:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) });
  };
  var r6 = function (v) { return Math.round(v * 1e6) / 1e6; };
  var stopFmt = function (v) {                                   // Tỉ lệ dừng = 1 − A: tô màu theo ngưỡng HS thời gian (ít dừng = xanh)
    if (v === null || v === undefined) return '';
    return h('span', { style: 'font-weight:600;color:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(r6(1 - v))]), text: pct(v) });
  };
  var stopTxt = function (r) { return r.StopPct === null || r.StopPct === undefined ? '' : ' · Dừng ' + p0(r.StopPct) + '% (' + num(r.StopTotSec / 3600, 1) + 'h)'; };
  var oeeColFmt = function (v) {
    return v === null || v === undefined ? '' : h('span', { class: 'badge', style: 'background:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) });
  };
  var cols = [{ key: 'ShiftDate', label: 'Ngày', fmt: fmtD }, { key: 'ShiftName', label: 'Ca' }, { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt }, { key: 'MachineCode', label: 'Máy' }, { key: 'Shots', label: 'Shot', num: true },
    { key: 'TotalParts', label: 'Sản phẩm', num: true }, { key: 'RejectParts', label: 'Lỗi', num: true }, { key: 'PlannedSec', label: 'Kế hoạch (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'PlannedStopSec', label: 'Dừng có KH (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'RunSec', label: 'Chạy (h)', num: true, fmt: hrs, csv: hrs }, { key: 'IdleSec', label: 'Dừng (h)', num: true, fmt: hrs, csv: hrs }, { key: 'AlarmSec', label: 'Lỗi (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'OfflineSec', label: 'Mất KN (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'StopTotSec', label: 'Tổng dừng (h)', num: true, fmt: hrs, csv: hrs },
    { key: 'StopPct', label: 'Tỉ lệ dừng', num: true, fmt: stopFmt, csv: pct },
    { key: 'Availability', label: 'HS thời gian', num: true, fmt: effFmt, csv: pct },
    { key: 'Performance', label: 'HS tính năng', num: true, fmt: effFmt, csv: pct },
    { key: 'OEE', label: 'HS tổng hợp', num: true, fmt: oeeColFmt, csv: function (v) { return v === null ? '' : v; } }];
  var p0 = function (v) { return v === null || v === undefined ? '–' : num(v * 100, 0); };
  var sumCols = cols.slice(0, 3).concat([{ key: 'Machines', label: 'Số máy', num: true }], cols.slice(4), [
    { key: 'PlanQty', label: 'KH ca (sp)', num: true },
    { key: 'PlanProd', label: 'TT theo KH (sp)', num: true },
    { key: 'PlanPct', label: 'Đạt KH', num: true, csv: pct, fmt: function (v, r) {
      var t = v === null || v === undefined ? '' : pct(v);
      if (!r || !r.PlanChanges) return t;
      var dStr = (r.PlanDelta > 0 ? '+' : '') + num(r.PlanDelta || 0, 0);
      var oldPctTxt = r.OrigPlanQty > 0 ? pct((r.PlanProd || 0) / r.OrigPlanQty) : '–';
      var tip = 'KHSX đổi ' + r.PlanChanges + ' lần · KH ban đầu: ' + num(r.OrigPlanQty || 0, 0) + ' (' + oldPctTxt + ') → KH mới: ' + num(r.PlanQty || 0, 0) + ' (' + (t || '–') + '). Bấm xem lịch sử đổi KHSX.';
      var dIso = String(r.ShiftDate || '').slice(0, 10);
      var b = h('button', { type: 'button', class: 'oee-pchg' + (r.PlanDelta < 0 ? ' dec' : ''), title: tip, text: 'KH đổi ' + dStr, onclick: function (e) {
        e.stopPropagation();
        location.hash = '#analysis?tab=planchg&from=' + encodeURIComponent(dIso) + '&to=' + encodeURIComponent(dIso);
      } });
      return h('span', { class: 'oee-pwrap' }, [h('span', { text: t }), b]);
    } }
  ]);
  function calcPeriodOee(rows) {
    var pl = 0, run = 0, pNum = 0, pDen = 0, parts = 0, rej = 0;
    (rows || []).forEach(function (r) {
      if (!r._noOee) pl += r.PlannedSec || 0;
      run += r.RunSec || 0;
      parts += r.TotalParts || 0; rej += r.RejectParts || 0;
      if (r.Performance !== null && r.Performance !== undefined && (r.RunSec || 0) > 0) {
        pNum += r.Performance * r.RunSec; pDen += r.RunSec;
      }
    });
    var A = pl > 0 ? Math.min(1, run / pl) : null;
    var P = pDen > 0 ? pNum / pDen : (A !== null ? 1 : null);
    var Q = parts > 0 ? Math.min(1, (parts - Math.min(rej, parts)) / parts) : (A !== null ? 1 : null);
    var O = A === null ? null : (run === 0 ? 0 : A * P * Q);
    var stopSec = Math.max(0, pl - run);
    return { A: A, P: P, Q: Q, O: O, S: pl > 0 ? stopSec / pl : null, stopSec: stopSec, planSec: pl };
  }
  function oeeKpiBox(label, val, tip) {
    var col = val === null || val === undefined ? 'var(--dim)' : ['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(val)];
    return h('div', { class: 'anabox', title: tip || '' }, [
      h('div', { class: 'anal', text: label }),
      h('div', { class: 'anav', style: 'color:' + col, text: val === null || val === undefined ? '–' : pct(val) })
    ]);
  }
  function stopKpiBox(S, stopSec, planSec) {
    var col = S === null || S === undefined ? 'var(--dim)' : ['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(r6(1 - S))], none = S === null || S === undefined;
    return h('div', { class: 'anabox', title: 'Tổng dừng ÷ Giờ kế hoạch = 1 − HS thời gian (gồm dừng, lỗi, mất kết nối)' }, [
      h('div', { class: 'anal', text: 'Tỉ lệ dừng' }),
      h('div', { class: 'anav', style: 'color:' + col }, [h('span', { text: none ? '–' : pct(S) }), none ? null : h('span', { class: 'anasub', text: ' (' + num(stopSec / 3600, 2) + ' / ' + num(planSec / 3600, 2) + ' h)' })])
    ]);
  }
  var detailOpts = { mobile: function (r) {                          // điện thoại: 1 dòng / ca – chạm để xem đủ
    return mline(r.MachineCode + ' · ' + r.ShiftName, fmtD(r.ShiftDate).slice(0, 5) + ' · ' + num(r.TotalParts) + ' sp' + (r.RejectParts ? ' (' + num(r.RejectParts) + ' lỗi)' : '') +
      (r.PlannedStopSec > 0 ? ' · KH dừng ' + num(r.PlannedStopSec / 3600, 1) + 'h' : '') + stopTxt(r) +
      ' · TG ' + p0(r.Availability) + '% · TN ' + p0(r.Performance) + '% · CL ' + p0(r.Quality) + '%', oeeBadge(r.OEE));
  } };
  var oeeRows = [], oeeXlBtn;
  var reload = listPage(page, { csvName: 'OEE', cols: cols, noCsv: true, barClass: 'anabar',
    filters: [h('div', { class: 'af afm' }, mfield(machine)), crew ? h('div', { class: 'af' }, field('Tổ', crew)) : null, h('div', { class: 'af' }, field('Từ ngày', from)), h('div', { class: 'af' }, field('Đến ngày', to))],
    barTail: [oeeXlBtn = btn('Xuất Excel', function () {
      var dm = function (v) { return String(v).split('-').reverse().join('-'); }, lab = function (s, all) { return s && s.value !== '' ? s.options[s.selectedIndex].text : all; };
      oeeExportExcel({ rows: oeeRows, from: from.value, to: to.value, machineLabel: lab(machine, 'Tất cả'), crewLabel: lab(crew, 'Tất cả'), button: oeeXlBtn,
        machine: machine.value, crew: crew ? crew.value : '', file: 'OEE_' + dm(from.value) + '_' + dm(to.value) + '.xlsx' });
    }, '', 'file-spreadsheet'), dateChips(from, to, function () { reload(); })],
    url: function () { return '/api/oee?' + qs({ machine: machine.value, crew: crew ? crew.value : '', from: from.value + 'T00:00', to: to.value + 'T23:59:59' }); },
    render: function (rows, out) {
      oeeRows = rows;
      var sumRows = groupOeeByShift(rows), inSum = true, curEl;
      var period = calcPeriodOee(rows);
      function sumView() {
        var wrap = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0;gap:8px' });
        if (sumRows.length) {
          wrap.appendChild(h('div', { class: 'anakpi' }, [
            oeeKpiBox('Hiệu suất thời gian (A)', period.A, 'Giờ chạy ÷ Giờ kế hoạch (đo mức độ dừng máy)'),
            stopKpiBox(period.S, period.stopSec, period.planSec),
            oeeKpiBox('Hiệu suất tính năng (P)', period.P, 'Giờ chạy chuẩn ÷ Giờ chạy thực (đo tốc độ chu kỳ)'),
            oeeKpiBox('Chất lượng (Q)', period.Q, 'Sản phẩm đạt ÷ Tổng sản phẩm'),
            oeeKpiBox('Hiệu suất tổng hợp (OEE)', period.O, 'Hiệu suất thời gian × Hiệu suất tính năng × Chất lượng')
          ]));
        }
        wrap.appendChild(grid(sumRows, sumCols, { onRow: showDetail, sortId: 'oee-shift', mobile: function (r) {
          return mline(fmtD(r.ShiftDate).slice(0, 5) + ' · ' + r.ShiftName, r.Machines + ' máy · ' + num(r.TotalParts) + ' sp' + (r.RejectParts ? ' (' + num(r.RejectParts) + ' lỗi)' : '') + (r.PlanPct !== null && r.PlanPct !== undefined ? ' · Đạt KH ' + p0(r.PlanPct) + '%' : '') + stopTxt(r) + ' · TG ' + p0(r.Availability) + '% · TN ' + p0(r.Performance) + '% · CL ' + p0(r.Quality) + '%', oeeBadge(r.OEE));
        } }));
        return wrap;
      }
      function back() { inSum = true; clear(out); curEl = sumView(); out.appendChild(curEl); }
      function showDetail(g) {
        inSum = false;
        clear(out);
        var detCols = [
          { key: 'MachineCode', label: 'Máy' },
          { key: 'CrewName', label: 'Tổ', fmt: crewFmt, csv: crewFmt },
          { key: 'MoldName', label: 'Khuôn / Sản phẩm', wrap: true },
          { key: 'Cavity', label: 'Cav', num: true },
          { key: 'PlanQty', label: 'KH ca', num: true },
          { key: 'Shots', label: 'Shot', num: true },
          { key: 'TotalParts', label: 'Sản phẩm', num: true },
          { key: 'RejectParts', label: 'Lỗi', num: true },
          { key: 'PlanPct', label: 'Đạt KH', num: true, fmt: pct },
          { key: 'RunSec', label: 'Chạy (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'IdleSec', label: 'Dừng (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'AlarmSec', label: 'Lỗi (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'OfflineSec', label: 'Mất KN (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'StopTotSec', label: 'Tổng dừng (h)', num: true, fmt: hrs, csv: hrs },
          { key: 'StopPct', label: 'Tỉ lệ dừng', num: true, fmt: stopFmt, csv: pct },
          { key: 'Availability', label: 'HS thời gian', num: true, fmt: effFmt, csv: pct },
          { key: 'Performance', label: 'HS tính năng', num: true, fmt: effFmt, csv: pct },
          { key: 'OEE', label: 'HS tổng hợp', num: true, fmt: oeeColFmt, csv: function (v) { return v === null ? '' : v; } }
        ];
        var xlBtn, detData = null, sumWrap = h('div', { class: 'oeesum' }), tblWrap = h('div', { style: 'flex:1;display:flex;flex-direction:column;min-height:0' });
        var shDateStr = String(g.ShiftDate).slice(0, 10);
        out.appendChild(h('div', { class: 'bar' }, [
          btn('Tất cả ca', back, '', 'arrow-left'),
          h('b', { text: fmtD(g.ShiftDate) + ' · ' + g.ShiftName + ' · HS tổng hợp ' + (pct(g.OEE) || '–') }),
          xlBtn = btn('Excel ca', function () {
            oeeExportExcel({ rows: g._rows, from: shDateStr, to: shDateStr, machineLabel: 'Tất cả', crewLabel: g.CrewName || 'Tất cả', shiftLabel: g.ShiftName, button: xlBtn,
              file: 'OEE_ca_' + shDateStr.split('-').reverse().join('-') + '_' + String(g.ShiftName || '').replace(/\s+/g, '') + '.xlsx' });
          }, 'primary', 'file-spreadsheet'),
          canView(pageById('handover')) ? btn('Giao ca AI', function () { location.hash = '#handover'; }, '', 'clipboard-list') : null
        ]));
        out.appendChild(sumWrap);
        out.appendChild(tblWrap);
        function drawDet() {
          clear(sumWrap); clear(tblWrap);
          var planTot = g.PlanQty || g._rows.reduce(function (s, x) { return s + (x.PlanQty || 0); }, 0);
          var planPct = planTot > 0 ? g.TotalParts / planTot : null;
          var sum = (detData && detData.summary) || {};
          var kpi = h('div', { class: 'anakpi' }, [
            oeeKpiBox('Hiệu suất thời gian (A)', g.Availability, 'Giờ chạy ÷ Giờ kế hoạch'),
            stopKpiBox(g.StopPct, g.StopTotSec, g.PlannedSec),
            oeeKpiBox('Hiệu suất tính năng (P)', g.Performance, 'Giờ chạy chuẩn ÷ Giờ chạy thực'),
            oeeKpiBox('Hiệu suất tổng hợp (OEE)', g.OEE, 'HS thời gian × HS tính năng × Chất lượng (' + p0(g.Quality) + '%)'),
            h('div', { class: 'anabox' }, [h('div', { class: 'anal', text: 'Sản lượng / KH ca' }), h('div', { class: 'anav', text: num(g.TotalParts) + (planTot > 0 ? ' / ' + num(planTot) : ' sp') })]),
            h('div', { class: 'anabox' }, [h('div', { class: 'anal', text: 'Tổng shot · Lỗi (CL ' + p0(g.Quality) + '%)' }), h('div', { class: 'anav', text: num(g.Shots) + ' · ' + num(g.RejectParts) })]),
            h('div', { class: 'anabox' }, [h('div', { class: 'anal', text: 'Thay khuôn · Dừng chưa lý do' }), h('div', { class: 'anav', text: (detData ? (sum.moldChanges || 0) + ' · ' + (sum.unassignedStops || 0) : '…') })])
          ]);
          sumWrap.appendChild(kpi);
          if (sum.topStops && sum.topStops.length) {
            sumWrap.appendChild(h('div', { class: 'oeestops' }, [h('b', { text: 'Top dừng ca:' })].concat(sum.topStops.map(function (x) {
              return h('span', { class: 'oeestop-chip', text: x.Reason + ' · ' + num(x.Minutes, 0) + ' ph (' + x.Cnt + ')' });
            }))));
          }
          var foot = {
            MachineCode: 'Tổng (' + g._rows.length + ' máy)', MoldName: '', Cavity: null,
            PlanQty: planTot > 0 ? planTot : null, Shots: g.Shots, TotalParts: g.TotalParts, RejectParts: g.RejectParts,
            PlanPct: planPct, RunSec: g.RunSec, IdleSec: g.IdleSec, AlarmSec: g.AlarmSec, OfflineSec: g.OfflineSec, StopTotSec: g.StopTotSec, StopPct: g.StopPct,
            Availability: g.Availability, Performance: g.Performance, Quality: g.Quality, OEE: g.OEE
          };
          tblWrap.appendChild(grid(g._rows, detCols, { sortId: 'oee-det', foot: foot, mobile: function (r) {
            return mline(r.MachineCode + (r.MoldName ? ' · ' + r.MoldName : ''), num(r.TotalParts) + ' sp' + (r.PlanQty ? ' / KH ' + num(r.PlanQty) : '') + (r.RejectParts ? ' (' + num(r.RejectParts) + ' lỗi)' : '') + stopTxt(r) +
              (r._noOee ? '' : ' · TG ' + p0(r.Availability) + '% · TN ' + p0(r.Performance) + '% · CL ' + p0(r.Quality) + '%'), r._noOee ? null : oeeBadge(r.OEE));
          } }));
        }
        drawDet();
        if (g.ShiftId) {
          api('GET', '/api/oee/shift-detail?' + qs({ date: shDateStr, shiftId: g.ShiftId })).then(function (d) {
            if (inSum || !tblWrap.isConnected) return;
            detData = d;
            var mm = {};
            (d.machines || []).forEach(function (x) { mm[x.MachineId] = x; });
            g._rows.forEach(function (r) {
              var x = mm[r.MachineId];
              r.MoldName = x ? (x.MoldName || x.MoldCode || '') : '';
              r.Cavity = x && x.Cavity ? x.Cavity : null;
              r.PlanQty = x && x.PlanQty ? x.PlanQty : null;
              r.PlanPct = r.PlanQty > 0 ? (r.TotalParts || 0) / r.PlanQty : null;
            });
            drawDet();
          }, function () { });
        }
      }
      curEl = sumView();
      if (sumRows.length) {
        api('GET', '/api/oee/plan?' + qs({ from: from.value, to: to.value })).then(function (plans) {
          var map = {};
          (plans || []).forEach(function (x) {
            map[String(x.ShiftDate).slice(0, 10) + '|' + x.ShiftName] = x;
          });
          sumRows.forEach(function (g) {
            var p = map[String(g.ShiftDate).slice(0, 10) + '|' + g.ShiftName];
            if (p) {
              g.PlanQty = p.PlanQty;
              g.PlanProd = p.Produced;
              g.PlanPct = p.PlanQty > 0 ? p.Produced / p.PlanQty : null;
              g.PlanChanges = p.ChangeCount || 0;
              g.PlanDelta = p.NetDeltaQty || 0;
              g.OrigPlanQty = p.OrigPlanQty || 0;
            }
          });
          if (inSum && curEl && curEl.isConnected) back();
        }, function () { });
      }
      return curEl;
    } });
}

/** Tiến độ sản xuất so với KHSX: KHSX đọc định kỳ từ file Excel; đã chạy = shot × cavity khi lắp khuôn khớp mã hàng. */
function progressDay(box, go) {
  var day = h('input', { type: 'date', value: dateInput(new Date()) }), info = h('span', { class: 'hint' }), timer, shifts = [], curPlan = null;
  var GRP = [['under', 'Chưa đạt', 'alert-triangle'], ['ok', 'Đạt ≥ 90%', 'check'], ['nomap', 'Chưa ghép khuôn', 'arrows-diff'], ['nomold', 'Không phải hàng đúc', 'circle-x']];
  var GRP_LABEL = { under: 'Chưa đạt', ok: 'Đạt ≥ 90%', nomap: 'Chưa ghép khuôn', nomold: 'Không phải hàng đúc' };
  function groupOf(r) {
    if (r.NoMold && !r.MoldCount) return 'nomold';
    if (!r.MoldCount) return 'nomap';
    return r._pct >= 0.9 ? 'ok' : 'under';
  }
  function poSmallBadge() {
    return h('span', { class: 'badge', style: 'background:var(--orange);white-space:nowrap', title: 'PO SX nhỏ hơn mức tối thiểu của 1 ca, KHSX vẫn xếp máy', text: 'PO < ½ ca' });
  }
  function buildCols() {
    var cols = [
      {
        key: 'ItemCode', label: 'Code',
        fmt: function (v, r) {
          return r.PoSmall ? h('div', null, [h('div', { text: v }), h('div', null, [poSmallBadge()])]) : v;
        },
        csv: function (v, r) { return v + (r.PoSmall ? ' (PO < ½ ca)' : ''); }
      },
      {
        key: 'Item', label: 'Sản phẩm', wrap: true,
        fmt: function (v, r) {
          var sub = [r.Model, r.Color].filter(Boolean).join(' · ');
          return h('div', { class: 'pgday-item' }, [
            h('div', { text: v || '–' }),
            sub ? h('div', { class: 'pgday-sub', text: sub }) : null
          ]);
        },
        csv: function (v, r) { return [v, r.Model, r.Color].filter(Boolean).join(' · '); }
      }
    ];
    shifts.forEach(function (s) {
      cols.push({
        key: '_tt_' + s.id, label: s.name, num: true,
        fmt: function (v, r) {
          var sc = r.S[s.id];
          if (!sc) return '–';
          var ttTxt = (sc.est ? '≈ ' : '') + num(sc.prod);
          var khTxt = (sc.poOnly ? '≈ ' : '') + num(sc.plan);
          var tips = [];
          if (sc.est) tips.push('TT: chia ước tính theo KH (chưa khai báo mã đang chạy)');
          if (sc.poOnly) tips.push('KH: tự chia từ PO SX (chưa xếp máy)');
          else if (sc.machines) tips.push(sc.machines + ' máy');
          return h('span', { class: 'pgday-sh', title: tips.join(' · ') || null, text: ttTxt + ' / ' + khTxt });
        },
        csv: function (v, r) { var sc = r.S[s.id]; return sc ? (sc.prod + ' / ' + sc.plan) : ''; }
      });
    });
    if (curPlan) {
      var cSid = String(curPlan.shiftId), cElap = curPlan.elapsed || 0;
      cols.push({
        key: '_curPct', label: 'Tiến độ ca', num: true,
        fmt: function (v, r) {
          var sc = r.S[cSid];
          if (!sc || !(sc.plan > 0)) return '–';
          var p = sc.prod / sc.plan;
          var col = p >= cElap * 0.9 ? 'var(--run)' : 'var(--idle)';
          return h('div', { class: 'pgbar', title: (curPlan.shiftName || ('Ca ' + cSid)) + ': ' + num(sc.prod) + ' / ' + num(sc.plan) }, [
            h('i', { style: 'width:' + Math.min(100, Math.round(p * 100)) + '%;background:' + col }),
            h('span', { text: num(p * 100, 1) + '%' })
          ]);
        },
        csv: function (v) { return v === null || v === undefined ? '' : Math.round(v * 1000) / 10; }
      });
    }
    cols.push(
      {
        key: '_pct', label: 'Tiến độ ngày', num: true,
        fmt: function (v, r) {
          return h('div', { class: 'pgbar', title: num(r.Prod) + ' / ' + (r.PoOnly ? '≈ ' : '') + num(r.Plan) }, [
            h('i', { style: 'width:' + Math.min(100, Math.round(r._pct * 100)) + '%;background:' + (r._pct >= 0.9 ? 'var(--run)' : 'var(--idle)') }),
            h('span', { text: num(r._pct * 100, 1) + '%' })
          ]);
        },
        csv: function (v, r) { return r.Prod + ' / ' + r.Plan + ' (' + (Math.round(v * 1000) / 10) + '%)'; }
      },
      {
        key: 'PoShort', label: 'PO SX', num: true,
        fmt: function (v, r) {
          if (r.PoWeek === null || r.PoWeek === undefined) return '–';
          var wp = r.WeekProd === null || r.WeekProd === undefined ? 0 : r.WeekProd;
          return h('div', { class: 'pgday-po' }, [
            h('div', { text: num(wp) + ' / ' + num(r.PoWeek) }),
            (r.PoShort !== null && r.PoShort !== undefined && r.PoShort > 0)
              ? h('div', { class: 'pgday-sub', style: 'color:var(--alarm);white-space:nowrap', title: 'Còn thiếu', text: num(r.PoShort) })
              : null
          ]);
        },
        csv: function (v, r) {
          if (r.PoWeek === null || r.PoWeek === undefined) return '';
          var wp = r.WeekProd === null || r.WeekProd === undefined ? 0 : r.WeekProd;
          return wp + ' / ' + r.PoWeek + (r.PoShort > 0 ? ' (thiếu ' + r.PoShort + ')' : '');
        }
      },
      { key: 'Run', label: 'Máy chạy', wrap: true },
      {
        key: 'MoldCount', label: 'Ghép khuôn', wrap: true,
        fmt: function (v, r) {
          if (r.MoldCount > 0 && r.Shared && canCreate('progress')) {
            return h('span', null, [
              r.MoldCount + ' khuôn ',
              btn('Mã chạy', function (e) { if (e) e.stopPropagation(); runItemDialog({ itemCode: r.ItemCode, onDone: load }); }, 'rbtn', 'list-check')
            ]);
          }
          return r.MoldCount ? r.MoldCount + ' khuôn' : (r.NoMold ? 'Không đúc' : btn('Ghép', function (e) { if (e) e.stopPropagation(); go('match', r.ItemCode); }, 'rbtn need', 'arrows-diff'));
        }
      }
    );
    return cols;
  }
  var F = navSearchPage(box, {
    placeholder: 'Tìm mã hàng, model, item, màu, máy…',
    unit: 'mã',
    tools: [].concat(field('Ngày', day), [
      btn('Hôm trước', function () { shift(-1); }, '', 'arrow-left'),
      btn('Hôm sau', function () { shift(1); }, '', 'chevron-right'),
      btn('Tải', load, 'primary', 'refresh'),
      info
    ]),
    chips: ['Chưa đạt', 'Chưa ghép khuôn'],
    groups: function () { return GRP.map(function (g) { return { id: g[0], label: g[1], icon: g[2] }; }); },
    groupOf: groupOf,
    text: function (r) { return [r.ItemCode, r.Vendor, r.Model, r.Item, r.Color, r.Run, GRP_LABEL[groupOf(r)], r.PoSmall ? 'PO < ½ ca' : ''].join(' '); },
    draw: function (rows, b) {
      var g = grid(rows, buildCols(), {
        sortId: 'progress-day',
        mobile: function (r) {
          var right = [];
          if (r.PoSmall) right.push(poSmallBadge());
          if (r.MoldCount > 0 && r.Shared && canCreate('progress')) {
            right.push(btn('Mã chạy', function (e) { if (e) e.stopPropagation(); runItemDialog({ itemCode: r.ItemCode, onDone: load }); }, 'rbtn', 'list-check'));
          }
          return mline(r.ItemCode + ' · ' + (r.Item || ''), num(r.Prod) + ' / ' + (r.PoOnly ? '≈ ' : '') + num(r.Plan) + ' · ' + num(r._pct * 100, 0) + '%' + (curPlan && r._curPct !== null && r._curPct !== undefined ? ' · ca ' + num(r._curPct * 100, 0) + '%' : '') + (r.PoWeek !== null && r.PoWeek !== undefined ? ' · PO ' + num(r.WeekProd) + '/' + num(r.PoWeek) + ' (thiếu ' + num(r.PoShort) + ')' : '') + (r.Run ? ' · ' + r.Run : ''),
            right.length ? right : null);
        }
      });
      g.classList.add('pgday');
      b.appendChild(g);
    }
  });
  function showInfo(s) {
    info.textContent = s && s.file ? (s.message || '') + (s.errors && s.errors.length ? ' · ' + s.errors.length + ' lỗi' : '') : '';
    info.title = s && s.errors ? s.errors.join('\n') : '';
  }
  function shift(n) {
    var d = day.value ? new Date(day.value + 'T00:00') : new Date();
    if (isNaN(d)) d = new Date();
    d.setDate(d.getDate() + n);
    day.value = dateInput(d);
    load();
  }
  function load() {
    var reqDate = day.value;
    Promise.all([
      api('GET', '/api/plan/shift?' + qs({ date: reqDate })),
      api('GET', '/api/overview/plan').then(function (p) { return p; }, function () { return null; })
    ]).then(function (res) {
      if (reqDate !== day.value) return;
      var rows = res[0], op = res[1];
      curPlan = (op && op.shiftDate === reqDate) ? op : null;
      var curSid = curPlan ? String(curPlan.shiftId) : '';
      var byCode = {}, list = [], shiftMap = {};
      (rows || []).forEach(function (x) {
        var sid = String(x.ShiftId);
        if (!(sid in shiftMap)) shiftMap[sid] = x.ShiftName || sid;
        var r = byCode[x.ItemCode];
        if (!r) {
          r = {
            ItemCode: x.ItemCode, Vendor: x.Vendor || '', Model: x.Model || '',
            Item: x.Item || '', Color: x.Color || '', DayCapacity: x.DayCapacity,
            MoldCount: x.MoldCount || 0, NoMold: !!x.NoMold, Shared: !!x.SharedMold,
            PoOnly: true, PoWeek: null, WeekProd: null, PoShort: null, PoSmall: false,
            S: {}, Plan: 0, Prod: 0, _runs: {}, Run: '', _pct: 0, _curPct: null
          };
          byCode[x.ItemCode] = r;
          list.push(r);
        }
        if ((x.MoldCount || 0) > r.MoldCount) r.MoldCount = x.MoldCount;
        if (x.NoMold) r.NoMold = true;
        if (x.SharedMold) r.Shared = true;
        if (!x.PoOnly) r.PoOnly = false;
        if (x.PoSmall) r.PoSmall = true;
        if (x.PoWeek !== null && x.PoWeek !== undefined) r.PoWeek = x.PoWeek;
        if (x.WeekProduced !== null && x.WeekProduced !== undefined && (r.WeekProd === null || x.WeekProduced > r.WeekProd)) r.WeekProd = x.WeekProduced;
        if (x.PoShort !== null && x.PoShort !== undefined && (r.PoShort === null || x.PoShort < r.PoShort)) r.PoShort = x.PoShort;
        var sc = r.S[sid] || (r.S[sid] = { name: x.ShiftName, plan: 0, machines: 0, prod: 0, est: false, poOnly: true });
        if (!x.PoOnly) sc.poOnly = false;
        sc.plan += (x.PlanQty || 0);
        sc.machines += (x.Machines || 0);
        sc.prod += (x.Produced || 0);
        sc.est = sc.est || !!x.Estimated;
        r['_kh_' + sid] = sc.plan;
        r['_tt_' + sid] = sc.prod;
        r.Plan += (x.PlanQty || 0);
        r.Prod += (x.Produced || 0);
        if (x.MachinesRun) {
          String(x.MachinesRun).split(',').forEach(function (m) {
            m = m.trim();
            if (m) r._runs[m] = 1;
          });
        }
      });
      list.forEach(function (r) {
        r.Run = Object.keys(r._runs).join(', ');
        delete r._runs;
        r._pct = r.Plan > 0 ? r.Prod / r.Plan : 0;
        var scCur = curSid ? r.S[curSid] : null;
        r._curPct = (scCur && scCur.plan > 0) ? (scCur.prod / scCur.plan) : null;
      });
      shifts = Object.keys(shiftMap).map(function (id) {
        return { id: id, numId: Number(id), name: shiftMap[id] };
      }).sort(function (a, b) {
        return (!isNaN(a.numId) && !isNaN(b.numId)) ? (a.numId - b.numId) : a.id.localeCompare(b.id);
      });
      F.setRows(list);
    }, fail);
    api('GET', '/api/plan/import').then(showInfo, function () { });
  }
  day.addEventListener('change', load);
  load();
  timer = pollLoop(function () { if (!document.body.contains(box)) { timer.stop(); return; } load(); }, 60000);   // nghỉ khi khóa màn hình, gọi bù khi hiện lại
  return function () { timer.stop(); };
}
function runItemDialog(o) {
  o = o || {};
  function openFor(machineId) {
    api('GET', '/api/runitem?' + qs({ machineId: machineId, t: o.t })).then(function (r) {
      var m = r && r.machines && r.machines[0];
      if (!m) { toast('Không tìm thấy máy hoặc máy chưa lắp khuôn.', true); return; }
      var items = (r && r.items) || [], cur = r.current || null, hist = (r && r.history) || [];
      var planned = items.filter(function (x) { return x.Planned; })[0];
      var defCode = (cur && cur.ItemCode) || o.itemCode || (planned && planned.ItemCode) || (items[0] && items[0].ItemCode) || '';
      var opts = items.map(function (it) {
        return {
          id: it.ItemCode,
          name: it.ItemCode + ' · ' + (it.Item || '') + ' · ' + (it.Color || '') + (it.Planned ? ' · có KH ca này' : '')
        };
      });
      var note = 'Khuôn ' + (m.MoldName || '') + (cur ? ' · đang khai: ' + cur.ItemCode + ' từ ' + fmtDT(cur.StartTime) : ' · chưa khai báo – đang chia ước tính theo KH');
      var fields = [
        { name: 'itemCode', label: 'Mã hàng', type: 'select', options: opts, value: defCode },
        { name: 'startTime', label: 'Từ lúc', type: 'datetime-local', value: o.t ? String(o.t).slice(0, 16) : localInput(new Date()) }
      ];
      var ret = dialog('Mã đang chạy · ' + m.Machine, fields, function (v) {
        if (!v.itemCode) throw new Error('Chọn mã hàng.');
        if (!v.startTime) throw new Error('Chọn thời gian bắt đầu.');
        return api('POST', '/api/runitem', { machineId: m.MachineId, itemCode: v.itemCode, startTime: v.startTime }).then(function () {
          toast('Đã ghi mã đang chạy.');
          if (o.onDone) o.onDone();
        });
      }, { note: note });
      if (hist.length) {
        var bodyEl = ret.inputs.itemCode.closest('.body');
        if (bodyEl) {
          var list = h('div', { style: 'margin-top:10px;border-top:1px solid var(--line);padding-top:8px;display:flex;flex-direction:column;gap:4px' });
          hist.forEach(function (x) {
            var row = h('div', { style: 'display:flex;align-items:center;justify-content:space-between;gap:8px;font-size:12px' }, [
              h('span', { text: fmtDT(x.StartTime) + ' → ' + x.ItemCode + ' (' + (x.CreatedBy || '') + ')' }),
              btn('Xóa', function () {
                if (!confirmBox('Xóa khai báo mã đang chạy ' + x.ItemCode + ' lúc ' + fmtDT(x.StartTime) + '?')) return;
                api('DELETE', '/api/runitem/' + encodeURIComponent(x.Id)).then(function () {
                  row.remove();
                  toast('Đã xóa.');
                  if (o.onDone) o.onDone();
                }, fail);
              }, 'danger', 'trash')
            ]);
            list.appendChild(row);
          });
          bodyEl.appendChild(list);
        }
      }
    }, fail);
  }
  if (o.machineId) { openFor(o.machineId); return; }
  api('GET', '/api/runitem?' + qs({ itemCode: o.itemCode, t: o.t })).then(function (r) {
    var ms = (r && r.machines) || [];
    if (!ms.length) { toast('Không máy nào đang lắp khuôn của mã ' + o.itemCode + '.', true); return; }
    if (ms.length === 1) { openFor(ms[0].MachineId); return; }
    dialog('Chọn máy', [{
      name: 'm', label: 'Máy', type: 'select',
      options: ms.map(function (m) { return { id: m.MachineId, name: m.Machine + ' · ' + m.MoldName }; }),
      value: ms[0].MachineId
    }], function (v) { openFor(v.m); });
  }, fail);
}
function progressMatch(box, q0) {
  var ST = {
    todo: ['Chưa ghép', 'var(--alarm)'],
    auto: ['Tự ghép', 'var(--idle)'],
    manual: ['Đã xác nhận', 'var(--run)'],
    none: ['Không phải hàng đúc', 'var(--faint)']
  };
  var cols = [
    { key: 'ItemCode', label: 'Code' },
    { key: 'Vendor', label: 'Vendor' },
    { key: 'Model', label: 'Model' },
    { key: 'Item', label: 'Item' },
    { key: 'Color', label: 'Màu' },
    {
      key: 'State', label: 'Trạng thái',
      fmt: function (v) {
        var s = ST[v] || [v || '', 'var(--faint)'];
        return h('span', { class: 'badge', style: 'background:' + s[1], text: s[0] });
      },
      csv: function (v) { return (ST[v] || [v])[0]; }
    },
    { key: 'Molds', label: 'Khuôn', wrap: true },
    {
      key: 'ShiftPlanQty', label: 'KH ca này', num: true,
      fmt: function (v) { return v > 0 ? num(v, 0) : ''; }
    },
    { key: 'MountedMachines', label: 'Máy đang lắp', wrap: true },
    {
      key: 'Suggest', label: 'Gợi ý',
      fmt: function (v, r) {
        return r.Suggest && r.Suggest.length ? r.Suggest[0].Code + ' (' + Math.round(r.Suggest[0].Score * 100) + '%)' : '';
      }
    }
  ];
  function openDlg(r) {
    var sel = (r.MoldIds || []).slice();
    var molds = (state.lookups && state.lookups.molds) || [], byId = {}, sugPct = {};
    molds.forEach(function (m) { byId[m.id] = m; });
    (r.Suggest || []).forEach(function (s) { sugPct[s.MoldId] = Math.round(s.Score * 100); });
    var mq = h('input', { type: 'search', placeholder: 'Tìm khuôn theo mã, model, item…', style: 'width:100%;box-sizing:border-box;margin-bottom:8px' });
    var listEl = h('div', { class: 'acc-ulist', style: 'display:flex;flex-direction:column;gap:4px' });
    var noneChk = h('input', {
      type: 'checkbox', checked: r.State === 'none',
      onchange: function () { if (noneChk.checked) sel.length = 0; renderList(); }
    });
    function renderList() {
      clear(listEl);
      var ws = words(mq.value), items = [], seen = {};
      if (!ws.length) {
        (r.Suggest || []).forEach(function (s) {
          seen[s.MoldId] = 1;
          items.push({ id: s.MoldId, Code: s.Code || '', Model: s.Model || '', Item: s.Item || '', pct: Math.round(s.Score * 100) });
        });
        sel.forEach(function (id) {
          if (seen[id]) return;
          seen[id] = 1;
          var m = byId[id];
          items.push({ id: id, Code: m ? (m.Code || m.name || '') : String(id), Model: m ? (m.Model || '') : '', Item: m ? (m.Item || '') : '', pct: sugPct[id] });
        });
      } else {
        molds.filter(function (m) {
          return hasWords((m.Code || '') + ' ' + (m.Model || '') + ' ' + (m.Item || ''), ws);
        }).slice(0, 50).forEach(function (m) {
          items.push({ id: m.id, Code: m.Code || m.name || '', Model: m.Model || '', Item: m.Item || '', pct: sugPct[m.id] });
        });
      }
      if (!items.length) {
        listEl.appendChild(h('div', { class: 'empty', text: ws.length ? 'Không có khuôn phù hợp.' : 'Chưa có gợi ý.' }));
        return;
      }
      items.forEach(function (it) {
        var cb = h('input', {
          type: 'checkbox',
          checked: sel.indexOf(it.id) >= 0,
          disabled: noneChk.checked,
          onchange: function () {
            var idx = sel.indexOf(it.id);
            if (cb.checked && idx < 0) sel.push(it.id);
            else if (!cb.checked && idx >= 0) sel.splice(idx, 1);
          }
        });
        var txt = it.Code + ' · ' + it.Model + ' / ' + it.Item + (it.pct !== undefined ? ' · ' + it.pct + '%' : '');
        listEl.appendChild(h('label', { class: 'chk', style: 'display:flex;align-items:center;gap:6px' }, [cb, h('span', { text: txt })]));
      });
    }
    mq.addEventListener('input', renderList);
    renderList();
    var ov;
    function close() { ov.remove(); document.removeEventListener('keydown', onKey); }
    function onKey(e) { if (e.key === 'Escape') close(); }
    var sub = [r.Vendor, r.Model, r.Item, r.Color].filter(Boolean).join(' · ');
    var runInfo = [
      r.ShiftPlanQty > 0 ? ('KH ca này: ' + num(r.ShiftPlanQty, 0)) : '',
      r.MountedMachines ? ('Máy đang lắp: ' + r.MountedMachines) : ''
    ].filter(Boolean).join(' · ');
    var footBtns = [btn('Hủy', close)];
    if (r.MountedMachineCount > 0) {
      footBtns.push(btn('Đổi mã chạy trên máy', function () {
        close();
        runItemDialog({ itemCode: r.ItemCode, onDone: load });
      }));
    }
    footBtns.push(
      btn('Bỏ ghép', function () {
        api('POST', '/api/plan/match', { itemCode: r.ItemCode, moldIds: [], none: false }).then(function () {
          close(); toast('Đã bỏ ghép khuôn.'); load();
        }, fail);
      }),
      btn('Lưu', function () {
        api('POST', '/api/plan/match', { itemCode: r.ItemCode, moldIds: sel, none: noneChk.checked }).then(function () {
          close(); toast('Đã lưu ghép khuôn.'); load();
        }, fail);
      }, 'primary')
    );
    ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) close(); } },
      h('div', { class: 'dialog ocrdlg' }, [
        h('h3', { text: 'Ghép khuôn – ' + r.ItemCode }),
        h('div', { class: 'body' }, [
          sub ? h('div', { class: 'hint', style: 'margin-bottom:6px', text: sub }) : null,
          runInfo ? h('div', { class: 'hint', style: 'margin-bottom:8px;color:var(--text)', text: runInfo }) : null,
          mq,
          listEl,
          h('label', { class: 'chk', style: 'display:flex;align-items:center;gap:6px;margin-top:8px' }, [noneChk, h('span', { text: 'Không phải hàng đúc (không có khuôn)' })])
        ]),
        h('div', { class: 'foot' }, footBtns)
      ]));
    document.addEventListener('keydown', onKey);
    document.body.appendChild(ov);
  }
  var F = navSearchPage(box, {
    placeholder: 'Tìm mã hàng, model, item, khuôn…',
    q0: q0 || '',
    unit: 'mã',
    tools: [btn('Tải', load, 'primary', 'refresh')],
    chips: ['Chưa ghép'],
    groups: function () {
      return [['todo', 'Chưa ghép', 'alert-circle'], ['auto', 'Tự ghép', 'circle-dot'], ['manual', 'Đã xác nhận', 'check'], ['none', 'Không phải hàng đúc', 'circle-x']]
        .map(function (g) { return { id: g[0], label: g[1], icon: g[2] }; });
    },
    groupOf: function (r) { return r.State; },
    text: function (r) {
      var s = ST[r.State];
      return [r.ItemCode, r.Vendor, r.Model, r.Item, r.Color, r.Molds, r.MountedMachines, s ? s[0] : ''].join(' ');
    },
    draw: function (rows, b) {
      b.appendChild(grid(rows, cols, {
        sortId: 'progress-match',
        onRow: canEdit('progress') ? openDlg : null,
        mobile: function (r) {
          var s = ST[r.State];
          return mline(r.ItemCode + ' · ' + (r.Item || ''), [r.Model, r.Molds || (s ? s[0] : ''), r.MountedMachines].filter(Boolean).join(' · '), null);
        }
      }));
    }
  });
  function load() { api('GET', '/api/plan/match').then(function (rows) { F.setRows(rows); }, fail); }
  load();
}

/* Shot theo giờ (25/11/2026): bảng máy × giờ trong 1 ngày sản xuất (từ giờ vào ca đầu), mỗi ô = số shot, màu theo A×P của giờ đó;
   bấm 1 máy → bảng chi tiết từng giờ (khuôn, chu kỳ TB / chuẩn, phút chạy / dừng / lỗi / mất kết nối, A, P). Dữ liệu: dbo.ShotHour (SQL 34). */
function pageShotHour(page, params, ctx) {
  var L = state.lookups, machine = sel(L.machines, null, true), day = h('input', { type: 'date' }), last = null;
  var curSh = '', mode = 'shots', curDetCode = null;   // curSh: '' = cả ngày hoặc ShiftId; mode: 'shots' | 'parts'
  var info = h('div', { class: 'hint' }), mat = h('div', { class: 'shmat' }), det = h('div', { class: 'shmat' });
  var mins = function (v) { return v ? num(v / 60, 0) : ''; };
  var ap = function (r) { return r.Availability === null || r.Performance === null ? null : r.Availability * r.Performance; };
  var apBadge = function (v) { return v === null || v === undefined ? '' : h('span', { class: 'badge', style: 'background:' + (['var(--alarm)', 'var(--idle)', 'var(--run)'][oeeLvl(v)]), text: pct(v) }); };
  function mi(s) { var p = String(s || '').split(':'); return Number(p[0]) * 60 + Number(p[1] || 0); }
  function shiftObj() { return curSh ? (L.shifts || []).filter(function (x) { return String(x.id) === curSh; })[0] || null : null; }
  function hourInShift(hh) {
    var sh = shiftObj(); if (!sh || !sh.s || !sh.e) return true;
    var m = Number(hh) * 60, a = mi(sh.s), b = mi(sh.e);
    return a < b ? (m >= a && m < b) : (m >= a || m < b);
  }
  function filteredRows() {
    if (!last) return [];
    return curSh ? last.rows.filter(function (r) { return hourInShift(r.HourStart.slice(11, 13)); }) : last.rows;
  }
  var cols = [{ key: 'HourStart', label: 'Giờ', fmt: function (v, r) { return r && r._foot ? (curSh ? 'Tổng ca' : 'Tổng ngày') : v.slice(11, 13) + ':00 ' + v.slice(8, 10) + '/' + v.slice(5, 7); } },
    { key: 'MachineCode', label: 'Máy' }, { key: 'Mold', label: 'Khuôn' }, { key: 'AssetNo', label: 'Asset No' }, { key: 'Customer', label: 'Khách hàng' },
    { key: 'Shots', label: 'Shot', num: true }, { key: 'Parts', label: 'Sản phẩm', num: true },
    { key: 'AvgCycleSec', label: 'Chu kỳ TB (giây)', num: true, fmt: function (v) { return v === null ? '' : num(v, 1); } },
    { key: 'StdCycleSec', label: 'Chu kỳ chuẩn (giây)', num: true },
    { key: 'RunSec', label: 'Chạy (phút)', num: true, fmt: mins, csv: mins }, { key: 'IdleSec', label: 'Dừng (phút)', num: true, fmt: mins, csv: mins },
    { key: 'AlarmSec', label: 'Lỗi (phút)', num: true, fmt: mins, csv: mins }, { key: 'OfflineSec', label: 'Mất KN (phút)', num: true, fmt: mins, csv: mins },
    { key: 'Availability', label: 'HS thời gian', num: true, fmt: pct, hint: 'Thời gian chạy / thời gian kế hoạch (trừ giờ nghỉ và dừng có kế hoạch)' },
    { key: 'Performance', label: 'HS tính năng', num: true, fmt: pct, hint: 'Shot × chu kỳ chuẩn / thời gian chạy' },
    { key: 'AP', label: 'HS tổng hợp', num: true, fmt: apBadge, csv: function (v) { return v === null ? '' : v; }, hint: 'Hiệu suất tổng hợp của giờ (HS thời gian × HS tính năng, chưa trừ phế phẩm)' }];
  page.appendChild(h('div', { class: 'bar anabar' }, [h('div', { class: 'af afm' }, mfield(machine)), h('div', { class: 'af afd' }, field('Ngày sản xuất', day)),
    btn('Xem', load, 'primary', 'refresh'), btn('CSV', function () {
      if (!last) return;
      var sh = shiftObj();
      exportCsv('ShotTheoGio_' + last.date + (sh ? '_' + sh.name.replace(/\s+/g, '') : ''), filteredRows(), cols);
    }, '', 'file-spreadsheet'), dateChips(day, null, load)]));
  // 04/12/2026: bộ lọc nhanh Cả ngày / Ca 1 / Ca 2 + nút gạt xem Shot / Sản phẩm
  var shSeg = h('div', { class: 'csseg' }), shBtns = [];
  [{ id: '', name: 'Cả ngày' }].concat(L.shifts || []).forEach(function (s) {
    var sid = String(s.id);
    var b = h('button', { type: 'button', class: sid === curSh ? 'on' : '', text: s.name, onclick: function () {
      curSh = sid; shBtns.forEach(function (x) { x.el.classList.toggle('on', x.id === curSh); }); draw();
    } });
    shBtns.push({ id: sid, el: b }); shSeg.appendChild(b);
  });
  var mdSeg = h('div', { class: 'csseg' }), mdBtns = [];
  [['shots', 'Shot'], ['parts', 'Sản phẩm']].forEach(function (m) {
    var b = h('button', { type: 'button', class: m[0] === mode ? 'on' : '', text: m[1], onclick: function () {
      mode = m[0]; mdBtns.forEach(function (x) { x.el.classList.toggle('on', x.id === mode); }); draw();
    } });
    mdBtns.push({ id: m[0], el: b }); mdSeg.appendChild(b);
  });
  page.appendChild(h('div', { class: 'shctrl' }, [shSeg, mdSeg]));
  // chú giải màu (gọn hơn dòng chữ dài, 26/11/2026)
  var legend = h('div', { class: 'shleg' }, [['var(--ok-mid)', 'HS tổng hợp ≥ 85%'], ['var(--warn-line)', '≥ 60%'], ['var(--err-line)', '< 60%'], ['var(--head)', 'mất KN / không KH']].map(function (x) {
    return h('span', null, [h('i', { style: 'background:' + x[0] }), x[1]]); }).concat([h('span', { class: 'shtip', text: 'Bấm tên máy để xem từng giờ.' })]));
  page.appendChild(info); page.appendChild(legend); page.appendChild(mat); page.appendChild(det);
  function cellColor(r) {
    if (r.PlannedSec <= 0) return 'var(--bg)';
    if (r.OfflineSec >= r.ElapsedSec * 0.9) return 'var(--head)';
    var v = ap(r); if (v === null) v = r.Availability;
    return v === null ? 'var(--bg)' : ['var(--err-line)', 'var(--warn-line)', 'var(--ok-mid)'][oeeLvl(v)];
  }
  function tip(r) {
    return r.MachineCode + ' · ' + r.HourStart.slice(11, 13) + ':00–' + pad((+r.HourStart.slice(11, 13) + 1) % 24) + ':00' + (r.Mold ? '\nKhuôn: ' + r.Mold : '') +
      '\nShot: ' + num(r.Shots) + ' · SP: ' + num(r.Parts || 0) + (r.AvgCycleSec !== null ? ' · chu kỳ TB ' + num(r.AvgCycleSec, 1) + ' s' : '') + (r.StdCycleSec ? ' (chuẩn ' + num(r.StdCycleSec) + ' s)' : '') +
      '\nChạy ' + mins(r.RunSec || 0) + ' · Dừng ' + mins(r.IdleSec || 0) + ' · Lỗi ' + mins(r.AlarmSec || 0) + ' · Mất KN ' + mins(r.OfflineSec || 0) + ' phút' +
      '\nHS thời gian ' + (pct(r.Availability) || '–') + ' · HS tính năng ' + (pct(r.Performance) || '–') + ' · HS tổng hợp ' + (pct(ap(r)) || '–');
  }
  function draw() {
    if (!last) return;
    var d = last, rows = filteredRows(), sh = shiftObj();
    var hours = [], t = new Date(d.from.slice(0, 19)), end = new Date(d.to.slice(0, 19));
    for (; t < end; t = new Date(t.getTime() + 3600000)) { var hh = pad(t.getHours()); if (hourInShift(hh)) hours.push(hh); }
    var by = {}, order = [];
    rows.forEach(function (r) { if (!by[r.MachineCode]) { by[r.MachineCode] = {}; order.push(r.MachineCode); } by[r.MachineCode][r.HourStart.slice(11, 13)] = r; });
    clear(mat); clear(det);
    if (!order.length) { info.textContent = 'Không có dữ liệu ngày ' + d.date.split('-').reverse().join('/') + (sh ? ' (' + sh.name + ')' : '') + '.'; return; }
    var tb = h('table', { class: 'grid shgrid keept' }), hr = h('tr', null, [h('th', { text: 'Máy' })]);   // keept: điện thoại vẫn là bảng (cuộn ngang)
    hours.forEach(function (x) { hr.appendChild(h('th', { class: 'num', text: x })); });
    ['Tổng shot', 'Tổng SP', 'HS thời gian', 'HS tính năng', 'HS tổng hợp'].forEach(function (x) { hr.appendChild(h('th', { class: 'num', text: x })); });
    tb.appendChild(h('thead', null, hr));
    var body = h('tbody'), tot = 0, totParts = 0, sumRun = 0, sumPl = 0, sumStd = 0, sumRunP = 0, hourTot = {};
    order.forEach(function (code) {
      var m = by[code], s = 0, pt = 0, run = 0, pl = 0, std = 0, runP = 0;
      var tr = h('tr', { class: 'click', title: 'Bấm để xem chi tiết từng giờ của ' + code, onclick: function () { showDetail(code); } }, [h('td', null, h('b', { text: code }))]);
      hours.forEach(function (x) {
        var r = m[x];
        if (!r) { tr.appendChild(h('td')); return; }
        s += r.Shots || 0; pt += r.Parts || 0; run += r.RunSec || 0; pl += r.PlannedSec || 0;
        if (r.Performance !== null) { std += r.Performance * (r.RunSec || 0); runP += r.RunSec || 0; }
        var cellVal = mode === 'parts' ? (r.Parts || 0) : (r.Shots || 0);
        hourTot[x] = (hourTot[x] || 0) + cellVal;
        tr.appendChild(h('td', { class: 'num shcell', style: 'background:' + cellColor(r), title: tip(r), text: cellVal ? num(cellVal) : '' }));
      });
      var A = pl ? Math.min(1, run / pl) : null, P = runP ? std / runP : null;
      tot += s; totParts += pt; sumRun += run; sumPl += pl; sumStd += std; sumRunP += runP;
      tr.appendChild(h('td', { class: 'num', text: num(s) }));
      tr.appendChild(h('td', { class: 'num', text: num(pt) }));
      tr.appendChild(h('td', { class: 'num', text: pct(A) }));
      tr.appendChild(h('td', { class: 'num', text: pct(P) }));
      tr.appendChild(h('td', { class: 'num' }, apBadge(A !== null && P !== null ? A * P : null)));
      body.appendChild(tr);
    });
    tb.appendChild(body);
    var A = sumPl ? Math.min(1, sumRun / sumPl) : null, P = sumRunP ? sumStd / sumRunP : null;
    var ftr = h('tr', { class: 'gridfoot' }, [h('td', { text: 'Tổng', title: 'Tổng ' + order.length + ' máy' })]);
    hours.forEach(function (x) { ftr.appendChild(h('td', { class: 'num shcell', text: hourTot[x] ? num(hourTot[x]) : '' })); });
    ftr.appendChild(h('td', { class: 'num', text: num(tot) }));
    ftr.appendChild(h('td', { class: 'num', text: num(totParts) }));
    ftr.appendChild(h('td', { class: 'num', text: pct(A) }));
    ftr.appendChild(h('td', { class: 'num', text: pct(P) }));
    ftr.appendChild(h('td', { class: 'num' }, apBadge(A !== null && P !== null ? A * P : null)));
    tb.appendChild(h('tfoot', null, ftr));
    mat.appendChild(h('div', { class: 'tablewrap' }, tb));
    info.textContent = 'Ngày ' + d.date.split('-').reverse().join('/') + (sh ? ' · ' + sh.name + ' (' + sh.s + '–' + sh.e + ')' : ' (' + fmtDT(d.from).slice(11, 16) + ' → ' + fmtDT(d.to).slice(11, 16) + ' hôm sau)') +
      ' · ' + num(tot) + ' shot · ' + num(totParts) + ' sp · HS thời gian ' + (pct(A) || '–') + ' · HS tính năng ' + (pct(P) || '–') + ' · HS tổng hợp ' + (A !== null && P !== null ? pct(A * P) : '–') + '.';
    if (order.length === 1) showDetail(order[0], true);
    else if (curDetCode && by[curDetCode]) showDetail(curDetCode, true);
  }
  function load() {
    info.textContent = 'Đang tải…';
    ctx.api('GET', '/api/shothour?' + qs({ date: day.value, machine: machine.value }), undefined, 'sh').then(function (d) {
      d.rows.forEach(function (r) { r.AP = ap(r); });
      last = d; if (!day.value) { day.value = d.date; day.dispatchEvent(new Event('input')); }
      draw();
    }, function (e) { info.textContent = 'Không tải được: ' + e.message; });
  }
  function showDetail(code, noScroll) {
    curDetCode = code;
    clear(det);
    var rows = filteredRows().filter(function (r) { return r.MachineCode === code; }), sh = shiftObj();
    var shots = 0, parts = 0, run = 0, idle = 0, alarm = 0, off = 0, pl = 0, stdP = 0, runP = 0, cycW = 0, cycS = 0;
    var molds = [], stdVal, stdDiff = false;
    rows.forEach(function (r) {
      shots += r.Shots || 0; parts += r.Parts || 0;
      run += r.RunSec || 0; idle += r.IdleSec || 0; alarm += r.AlarmSec || 0; off += r.OfflineSec || 0;
      pl += r.PlannedSec || 0;
      if (r.Performance !== null && r.Performance !== undefined) { stdP += r.Performance * (r.RunSec || 0); runP += r.RunSec || 0; }
      if (r.AvgCycleSec !== null && r.AvgCycleSec !== undefined && (r.Shots || 0) > 0) { cycW += r.AvgCycleSec * r.Shots; cycS += r.Shots; }
      if (r.Mold && molds.indexOf(r.Mold) < 0) molds.push(r.Mold);
      if (r.StdCycleSec !== null && r.StdCycleSec !== undefined && r.StdCycleSec !== '') {
        if (stdVal === undefined) stdVal = r.StdCycleSec;
        else if (stdVal !== r.StdCycleSec) stdDiff = true;
      }
    });
    var A = pl > 0 ? Math.min(1, run / pl) : null, P = runP > 0 ? stdP / runP : null;
    var foot = {
      _foot: true, HourStart: curSh ? 'Tổng ca' : 'Tổng ngày', MachineCode: code,
      Mold: molds.length > 1 ? molds.length + ' khuôn' : '', Customer: '',
      Shots: shots, Parts: parts,
      AvgCycleSec: cycS > 0 ? cycW / cycS : null,
      StdCycleSec: stdDiff || stdVal === undefined ? null : stdVal,
      RunSec: run, IdleSec: idle, AlarmSec: alarm, OfflineSec: off,
      Availability: A, Performance: P, AP: A !== null && P !== null ? A * P : null
    };
    det.appendChild(h('h3', { class: 'subhead', text: 'Chi tiết từng giờ – ' + code + (sh ? ' (' + sh.name + ')' : '') }));
    det.appendChild(grid(rows, cols, { sortId: 'shothour', foot: foot, mobile: function (r) {
      return mline((r._foot ? (curSh ? 'Tổng ca' : 'Tổng ngày') : r.HourStart.slice(11, 13) + ':00') + ' · ' + num(r.Shots) + ' shot · ' + num(r.Parts || 0) + ' sp', (r.AvgCycleSec !== null ? 'chu kỳ ' + num(r.AvgCycleSec, 1) + (r.StdCycleSec ? '/' + num(r.StdCycleSec) : '') + ' s · ' : '') +
        'chạy ' + (mins(r.RunSec) || 0) + ' · dừng ' + (mins(r.IdleSec) || 0) + ' · lỗi ' + (mins(r.AlarmSec) || 0) + ' ph', apBadge(r.AP) || null);
    } }));
    if (!noScroll) det.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
  machine.addEventListener('change', load); day.addEventListener('change', load);
  load();
}

function machineProdHistory(m) {
  if (!m) return;
  var RANGES = [
    { id: 'today', label: 'Hôm nay', from: function (to) { return new Date(to.getFullYear(), to.getMonth(), to.getDate()); } },
    { id: '24h', label: '24 giờ', from: function (to) { return new Date(to.getTime() - 24 * 3600e3); } },
    { id: '7d', label: '7 ngày', from: function (to) { return new Date(to.getTime() - 7 * 864e5); } },
    { id: '30d', label: '30 ngày', from: function (to) { return new Date(to.getTime() - 30 * 864e5); } }
  ];
  var curRange = RANGES[2], seq = 0, curData = null;
  var chipBar = h('div', { class: 'datechips', style: 'flex:none' });
  var resBox = h('div', { style: 'flex:1 1 auto;display:flex;flex-direction:column;min-height:0' });
  var chipBtns = RANGES.map(function (rg) {
    var b = h('button', { type: 'button', class: 'dchip' + (rg === curRange ? ' on' : ''), text: rg.label, onclick: function () {
      curRange = rg;
      chipBtns.forEach(function (x) { x.classList.toggle('on', x === b); });
      load();
    } });
    chipBar.appendChild(b);
    return b;
  });
  function close() {
    seq++;
    ov.remove();
    document.removeEventListener('keydown', onEsc);
  }
  function onEsc(e) {
    if (e.key === 'Escape') {
      var all = document.querySelectorAll('.overlay');
      if (!all.length || all[all.length - 1] === ov) { e.preventDefault(); close(); }
    }
  }
  function xuat() {
    if (!curData || !curData.shifts.length) { toast('Chưa có dữ liệu để xuất.', true); return; }
    var H = function (a) { return a.map(function (x) { return { v: x, s: 4 }; }); };
    var C = function (a) { return a.map(function (x) { return { v: x === undefined ? null : x, s: 6 }; }); };
    var rgTxt = fmtDT(localInput(curData.from)).slice(0, 16) + ' → ' + fmtDT(localInput(curData.to)).slice(0, 16);
    var rows = [
      [{ v: 'Lịch sử sản xuất – ' + m.MachineCode + ' (' + rgTxt + ')', s: 3 }],
      H(['Ngày · Ca', 'Khuôn / mã hàng', 'Shot', 'SP', 'NG', 'CK TB (s)', 'Giờ chạy', 'OEE (%)'])
    ];
    curData.all.forEach(function (r) {
      var ck = r.Shots > 0 ? Math.round((r.RunSec || 0) / r.Shots * 10) / 10 : null;
      var hrs = Math.round((r.RunSec || 0) / 360) / 10;
      var oee = r.OEE === null || r.OEE === undefined ? null : Math.round(r.OEE * 1000) / 10;
      rows.push(C([r._label, r._mold || '', r.Shots || 0, r.TotalParts || 0, r.RejectParts || 0, ck, hrs, oee]));
    });
    var d = curData.to, ymd = '' + d.getFullYear() + pad(d.getMonth() + 1) + pad(d.getDate());
    download(makeXlsx('LichSuSX', rows, [22, 32, 10, 12, 10, 12, 12, 11], { plain: true, stylesXml: CS_XLS_STYLES, hdr: 1 }),
      'LichSuSX_' + m.MachineCode + '_' + ymd + '.xlsx');
  }
  var dlg = h('div', { class: 'dialog wide prodhist', role: 'dialog', 'aria-modal': 'true' }, [
    h('div', { class: 'dlghead' }, [
      h('h3', { text: 'Lịch sử sản xuất – ' + m.MachineCode }),
      h('button', { type: 'button', class: 'dlgx', 'aria-label': 'Đóng', title: 'Đóng (Esc)', onclick: close }, '✕')
    ]),
    h('div', { class: 'body' }, [chipBar, resBox]),
    h('div', { class: 'foot' }, [btn('Xuất Excel', xuat, '', 'file-spreadsheet'), btn('Đóng', close)])
  ]);
  var ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) close(); } }, dlg);
  document.addEventListener('keydown', onEsc);
  document.body.appendChild(ov);

  var cols = [
    { key: '_label', label: 'Ngày · Ca' },
    { key: '_mold', label: 'Khuôn / mã hàng', wrap: true },
    { key: 'Shots', label: 'Shot', num: true },
    { key: 'TotalParts', label: 'SP', num: true },
    { key: 'RejectParts', label: 'NG', num: true },
    { key: '_ck', label: 'CK TB (s)', num: true, fmt: function (v) { return v === null ? '–' : num(v, 1); } },
    { key: 'RunSec', label: 'Giờ chạy', num: true, fmt: function (v) { return num((v || 0) / 3600, 1); } },
    {
      key: 'OEE', label: 'OEE', num: true,
      fmt: function (v) { return v === null || v === undefined ? '–' : pct(v); },
      cls: function (v) { return v === null || v === undefined ? '' : (v >= 0.75 ? 'good' : v >= 0.5 ? 'warn' : 'bad'); }
    }
  ];

  function load() {
    var my = ++seq, to = new Date(), from = curRange.from(to), rgLabel = curRange.label;
    curData = null;
    clear(resBox).appendChild(h('div', { class: 'hint', text: 'Đang tải…' }));
    Promise.all([
      api('GET', '/api/oee?' + qs({ machine: m.MachineId, from: localInput(from), to: localInput(to) })),
      api('GET', '/api/moldchanges?' + qs({ machine: m.MachineId, from: localInput(new Date(from.getTime() - 60 * 864e5)) })).catch(function () { return []; })
    ]).then(function (res) {
      if (my !== seq || !ov.isConnected) return;
      var shifts = (res[0] || []).slice().sort(function (a, b) {
        var sa = String(a.ShiftStart || ''), sb = String(b.ShiftStart || '');
        return sb > sa ? 1 : sb < sa ? -1 : 0;
      });
      var changes = res[1] || [];
      clear(resBox);
      if (!shifts.length) {
        curData = { shifts: [], all: [], from: from, to: to };
        resBox.appendChild(h('div', { class: 'hint', text: 'Không có dữ liệu trong khoảng này.' }));
        return;
      }
      var totShots = 0, totParts = 0, totRej = 0, totRun = 0, oeeW = 0, oeePl = 0, oeeSum = 0, oeeCnt = 0;
      var rows = shifts.map(function (r) {
        var ss = new Date(r.ShiftStart).getTime(), se = new Date(r.ShiftEnd).getTime();
        var matched = changes.filter(function (c) {
          if (!c || !c.Mold || !c.StartTime) return false;
          var cs = new Date(c.StartTime).getTime(), ce = c.EndTime ? new Date(c.EndTime).getTime() : Infinity;
          return cs < se && ce > ss;
        }).sort(function (a, b) { return new Date(a.StartTime).getTime() - new Date(b.StartTime).getTime(); });
        var names = [];
        matched.forEach(function (c) {
          var nm = (c.Model || c.Mold) + (c.Item ? ' / ' + c.Item : '');
          if (!names.length || names[names.length - 1] !== nm) names.push(nm);
        });
        var shots = r.Shots || 0, run = r.RunSec || 0, parts = r.TotalParts || 0, rej = r.RejectParts || 0;
        totShots += shots; totParts += parts; totRej += rej; totRun += run;
        if (r.OEE !== null && r.OEE !== undefined) {
          var pl = r.PlannedSec || 0;
          if (pl > 0) { oeeW += r.OEE * pl; oeePl += pl; }
          oeeSum += r.OEE; oeeCnt += 1;
        }
        return {
          _label: fmtD(r.ShiftDate).slice(0, 5) + ' · ' + (r.ShiftName || ''),
          _mold: names.length ? names.join(' → ') : 'Không lắp khuôn',
          Shots: shots, TotalParts: parts, RejectParts: rej,
          _ck: shots > 0 ? run / shots : null,
          RunSec: run,
          OEE: r.OEE === undefined ? null : r.OEE
        };
      });
      var totRow = {
        _tot: true,
        _label: 'Tổng ' + rgLabel,
        _mold: '',
        Shots: totShots, TotalParts: totParts, RejectParts: totRej,
        _ck: totShots > 0 ? totRun / totShots : null,
        RunSec: totRun,
        OEE: oeePl > 0 ? oeeW / oeePl : (oeeCnt > 0 ? oeeSum / oeeCnt : null)
      };
      var allRows = [totRow].concat(rows);
      curData = { shifts: rows, all: allRows, from: from, to: to };
      var tw = grid(allRows, cols, { noSort: true, rowClass: function (r) { return r._tot ? 'tot' : ''; } });
      var tbl = tw.querySelector('table.grid');
      if (tbl) tbl.classList.add('keept');
      resBox.appendChild(tw);
    }, function (e) {
      if (my !== seq || !ov.isConnected) return;
      curData = null;
      clear(resBox).appendChild(h('div', { class: 'hint', text: (e && e.message) || String(e) }));
    });
  }
  load();
}

