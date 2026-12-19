'use strict';
function isEquipTpl(t) { return !!(t && (t.groupCode === 'EQUIP' || t.groupCode === 'EQUIPW')); }
function localIsoSec(d) { return localInput(d) + ':' + pad(d.getSeconds()); }

function pageCheckSheet(page, params, ctx) {
  params = params || {};
  var S = { tpls: [], molds: [], tpl: null, target: '', date: '', ym: '', tab: 'fill', data: null, slot: null, vals: {}, month: null, inflight: {}, ctx: ctx,
    fromEquip: false, viaQr: false, equipDate: '', equipSlot: '', actInit: null, reloadEquip: null, hasEquip: false }, gone = false;
  var tplSel = h('select', { class: 'cstpl' }), tgtBox = h('span', { class: 'cstgt' }), dateIn = h('input', { type: 'date', class: 'csdate' });
  var bar = h('div', { class: 'bar csbar' }, [tplSel, tgtBox, dateIn]), tabs = h('div', { class: 'tabs' }), body = h('div', { class: 'csbody' });
  function buildTabs(hasEquip) {
    clear(tabs);
    var hideFill = hasEquip && !fillTpls().length;
    var list = (hasEquip ? [['equip', 'Thiết bị']] : []).concat(hideFill ? [] : [['fill', 'Điền phiếu']])
      .concat([['act', 'Việc cần xử lý'], ['month', 'Bảng tháng'], ['report', 'Báo cáo'], ['photos', 'Ảnh']]);
    list.forEach(function (t) {
      var bd = t[0] === 'act' ? badgeEl('cs:act') : (t[0] === 'fill' || (t[0] === 'equip' && hideFill)) ? badgeEl('cs:fill') : null;
      tabs.appendChild(h('button', { 'data-id': t[0], class: t[0] === S.tab ? 'on' : '', onclick: function () {
        if (draftDue) { clearTimeout(draftTimer); draftWrite(); }
        if (t[0] === 'equip') { S.fromEquip = false; S.viaQr = false; }
        else { S.fromEquip = false; S.viaQr = false; }
        S.tab = t[0]; markTabs(); switchTab();
      } },
        [h('span', { text: t[1] }), bd]));   // số đỏ đúng tab (ẩn Điền phiếu → gắn sang Thiết bị, 16/12/2026)
    });
  }
  buildTabs(false);
  function markTabs() { [].forEach.call(tabs.children, function (b) { b.classList.toggle('on', b.getAttribute('data-id') === S.tab); }); if (S.tab !== 'fill') todo.style.display = 'none'; }
  var qbar = h('div', { class: 'csqbar', style: 'display:none' });
  // "Cần làm" (26/11/2026): số đỏ trên menu là gì – liệt kê mẫu quá hạn / máy chưa kiểm sau thay khuôn / việc đang mở, bấm là mở đúng phiếu
  var todo = h('div', { class: 'cstodo', style: 'display:none' });
  function drawTodo(sm) {
    if (!todo.isConnected && todo.parentNode) return;
    if (S.tab !== 'fill') { todo.style.display = 'none'; return; }
    clear(todo); var groups = {}, order = [], n = 0;
    function grp(key, icon, cls, title, sub) { if (!groups[key]) { groups[key] = { icon: icon, cls: cls, title: title, sub: sub, chips: [] }; order.push(key); } return groups[key]; }
    // gom theo mẫu: 1 dòng tên mẫu + nút từng máy / đối tượng (bấm là mở đúng phiếu)
    (sm.lateList || []).forEach(function (x) {
      n++;
      grp('L' + x.templateId + x.date, 'alarm', 'late', x.template, 'Quá hạn chưa điền · ngày ' + x.date.slice(8, 10) + '/' + x.date.slice(5, 7)).chips.push(h('a', {
        href: '#checksheet?template=' + x.templateId + '&target=' + encodeURIComponent(x.targetId) + '&date=' + x.date + '&_=' + Date.now(),
        title: x.count + ' cột quá hạn: ' + x.cols + ' (hạn ' + x.due + ')', text: x.target + (x.count > 1 ? ' (' + x.count + ')' : '') }));
    });
    (sm.moldList || []).forEach(function (x) {
      n++;
      grp('M' + x.templateId, 'replace', 'mold', x.template, 'Chưa kiểm sau thay khuôn').chips.push(h('a', {
        href: '#checksheet?template=' + x.templateId + '&target=' + x.machineId + '&_=' + Date.now(),
        title: 'Khuôn ' + x.mold + ' – lắp ' + fmtDT(x.since).slice(0, 16), text: x.machine }));
    });
    if (sm.actions) { n += sm.actions; grp('A', 'tool', 'act', sm.actions + ' việc cần xử lý', 'Mục NG chưa xử lý xong').chips.push(h('a', { href: '#checksheet?tab=act&_=' + Date.now(), text: 'Mở' })); }
    todo.style.display = n ? '' : 'none';
    if (!n) return;
    // thu gọn / mở (nhớ trên máy); mặc định gọn khi nhiều việc để không che chỗ điền
    var pref = lsGet('mes.cs.todoOpen'), open = pref === null ? n <= 12 : pref === '1';
    todo.classList.toggle('closed', !open);
    todo.appendChild(h('button', { type: 'button', class: 'cstodoh', onclick: function () { lsSet('mes.cs.todoOpen', open ? '0' : '1'); drawTodo(sm); } },
      [tiIcon(open ? 'chevron-down' : 'chevron-right'), h('span', { text: 'Cần làm (' + n + ')' }),
       h('small', { text: open ? 'bấm máy để mở đúng phiếu' : order.map(function (k) { return groups[k].title + ' (' + groups[k].chips.length + ')'; }).join(' · ') })]));
    if (!open) return;
    order.forEach(function (k) {
      var g = groups[k];
      todo.appendChild(h('div', { class: 'cstodog ' + g.cls }, [tiIcon(g.icon), h('div', { class: 'cstodot' }, [h('b', { text: g.title }), h('small', { text: g.sub })]),
        h('div', { class: 'cstodoc' }, g.chips)]));
    });
  }
  state.csTodo = drawTodo;
  state.csQr = function (r) {
    if (gone || !body.isConnected || S.tab !== 'equip' || !S.equipLast || !S.equipLast.canFill) return false;
    var pt = (S.equipLast.points || []).filter(function (p) { return String(p.target) === String(r.id) && p.area !== 'OUT'; })[0];
    if (!pt) return false;
    equipNav.open(pt.templateId, pt.target, S.equipLast.date, S.equipLast.slot, true);
    return true;
  };
  if (state.csSum) drawTodo(state.csSum);
  refreshCsBadge();
page.appendChild(tabs); page.appendChild(qbar); page.appendChild(todo); page.appendChild(bar); page.appendChild(body);

  function tplOf(id) { return S.tpls.filter(function (t) { return String(t.id) === String(id); })[0]; }
  function fillTpls() { return S.tpls.filter(function (t) { return !isEquipTpl(t); }); }
  function syncTplSel(list) {
    clear(tplSel);
    list.forEach(function (t) { tplSel.appendChild(h('option', { value: t.id, text: t.name + (t.docCode ? ' – ' + t.docCode : '') })); });
  }
  function switchTab() {
    if (S.tab === 'equip') {
      bar.style.display = 'none'; todo.style.display = 'none';
      if (S.fromEquip) refresh(); else draw();
      return;
    }
    if (state.csSum) drawTodo(state.csSum);
    var list = S.tab === 'month' ? S.tpls : fillTpls();
    if (S.tab === 'fill' || S.tab === 'month') {
      syncTplSel(list);
      if (!list.length) { bar.style.display = 'none'; S.tpl = null; clear(body).appendChild(h('div', { class: 'empty', text: 'Chưa có mẫu check sheet nào đang bật.' })); return; }
      bar.style.display = '';
      var ok = S.tpl && list.some(function (t) { return String(t.id) === String(S.tpl.id); });
      if (!ok) {
        var saved = lsGet('mes.cs.tpl');
        var pick = list.some(function (t) { return String(t.id) === String(saved); }) ? saved : list[0].id;
        tplSel.value = pick; pickTemplate(pick);
        return;
      }
      tplSel.value = S.tpl.id;
      if (!S.target || !S.data) pickTemplate(S.tpl.id, S.target);
      else if (S.tab === 'fill' && S.data && !isEquipTpl(S.tpl)) draw();
      else refresh();
      return;
    }
    bar.style.display = S.tab === 'report' && tplSel.options.length ? '' : 'none';
    draw();
  }
  function load() {
    return api('GET', '/api/checksheet/templates').then(function (r) {
      S.tpls = r.templates || []; S.molds = r.molds || [];
      S.hasEquip = S.tpls.some(function (t) { return t.groupCode === 'EQUIP'; });
      if (params.tab === 'equip' && S.hasEquip) S.tab = 'equip';
      else if (['act', 'photos', 'report', 'month'].indexOf(params.tab) >= 0) S.tab = params.tab;
      else if (S.hasEquip && !params.template && !params.sheet &&
        ((state.user && state.user.dept === 'TB' && !params.tab) || ((!params.tab || params.tab === 'fill') && !fillTpls().length))) S.tab = 'equip';
      buildTabs(S.hasEquip); markTabs();
      if (!S.tpls.length) { bar.style.display = 'none'; clear(body).appendChild(h('div', { class: 'empty', text: 'Chưa có mẫu check sheet nào đang bật.' })); return; }
      if (params.sheet) return api('GET', '/api/checksheet/sheet?sheet=' + encodeURIComponent(params.sheet)).then(function (d) {
        if (isEquipTpl(d.template) && S.hasEquip) {
          S.tab = 'equip'; S.fromEquip = true; bar.style.display = 'none'; todo.style.display = 'none'; markTabs();
          S.date = d.sheet.workDate; pickTemplate(d.template.id, d.sheet.target); return;
        }
        syncTplSel(S.tab === 'month' ? S.tpls : fillTpls()); bar.style.display = '';
        tplSel.value = d.template.id; S.date = d.sheet.workDate; pickTemplate(d.template.id, d.sheet.target);
      }, function (e) { fail(e); switchTab(); });
      if (params.date) S.date = params.date;                                    // mở từ "Cần làm" (ngày quá hạn)
      var pt = params.template ? tplOf(params.template) : null;
      if (pt && isEquipTpl(pt) && S.hasEquip) {
        S.tab = 'equip'; markTabs();
        if (params.target) { S.fromEquip = true; bar.style.display = 'none'; todo.style.display = 'none'; pickTemplate(pt.id, params.target); return; }
        S.fromEquip = false;
      }
      if (S.tab === 'equip') { bar.style.display = 'none'; todo.style.display = 'none'; draw(); return; }
      if (S.tab === 'act' || S.tab === 'photos') { switchTab(); return; }
      var list = S.tab === 'month' ? S.tpls : fillTpls();
      syncTplSel(list);
      if (!list.length) { bar.style.display = 'none'; clear(body).appendChild(h('div', { class: 'empty', text: 'Chưa có mẫu check sheet nào đang bật.' })); return; }
      bar.style.display = '';
      var want = params.template || lsGet('mes.cs.tpl'); if (!list.some(function (t) { return String(t.id) === String(want); })) want = list[0].id;
      tplSel.value = want; pickTemplate(want, params.target);
    }, fail);
  }
  function pickTemplate(id, target, slot, viaQr) {
    S.tpl = tplOf(id); if (!isEquipTpl(S.tpl)) lsSet('mes.cs.tpl', id); S.data = null; S.slot = slot || null; S.viaQr = !!viaQr;
    S.date = S.date || S.tpl.defaultDate; dateIn.value = S.date;
    if (S.tab === 'equip' && S.fromEquip) { S.target = String(target || ''); refresh(); return; }
    clear(tgtBox);
    var t = S.tpl, saved = target || lsGet('mes.cs.tg.' + t.id), s;
    if (t.kind === 'Machine') {
      s = sel((t.targets || []).map(function (x) { return { id: x.id, name: x.label }; }), null);
      tgtBox.appendChild(s); tgtBox.appendChild(machineQrBtn(s));
    } else if (t.kind === 'Mold') {
      var q = h('input', { type: 'search', placeholder: 'Tìm khuôn', style: 'width:150px' });
      s = h('select', { class: 'csmold' });
      var fill = function () { var k = q.value.trim().toLowerCase(), cur = s.value; clear(s);
        S.molds.filter(function (m) { return !k || m.label.toLowerCase().indexOf(k) >= 0; }).slice(0, 300).forEach(function (m) { s.appendChild(h('option', { value: m.id, text: m.label })); });
        if (cur) s.value = cur; };
      q.addEventListener('input', function () { fill(); s.dispatchEvent(new Event('change')); });
      fill(); tgtBox.appendChild(q); tgtBox.appendChild(s); tgtBox.appendChild(qrFindBtn(q, 'mold', function (r) { q.value = ''; fill(); s.value = String(r.id); s.dispatchEvent(new Event('change')); }));
    } else {
      s = sel((t.targets || []).map(function (x) { return { id: x, name: x }; }), null); tgtBox.appendChild(s);
    }
    if (saved && [].some.call(s.options, function (o) { return o.value === String(saved); })) s.value = String(saved);
    S.target = s.value;
    s.addEventListener('change', function () { S.target = s.value; lsSet('mes.cs.tg.' + t.id, S.target); S.slot = null; refresh(); });
    refresh();
  }
  function refresh() {
    if (S.tab === 'equip' && !S.fromEquip) { bar.style.display = 'none'; todo.style.display = 'none'; drawEquip(); return Promise.resolve(); }
    if (S.tab === 'act') return drawAct();
    if (S.tab === 'photos') return drawPhotos();
    if (!S.tpl || !S.target) { clear(body).appendChild(h('div', { class: 'empty', text: 'Chọn đối tượng.' })); return Promise.resolve(); }
    if (S.tab === 'month') return drawMonth();
    if (S.tab === 'report') return drawReport();
    var want = S.tpl.id + '|' + S.target + '|' + S.date;
    return api('GET', '/api/checksheet/sheet?' + qs({ template: S.tpl.id, target: S.target, date: S.date })).then(function (d) {
      if (!S.tpl || want !== S.tpl.id + '|' + S.target + '|' + S.date) return;   // đã đổi mẫu / đối tượng / ngày: bỏ kết quả cũ (không lưu nhầm sang máy khác) – 24/11/2026
      S.data = d;
      if (!S.slot || !d.def.slots.some(function (x) { return x.key === S.slot; })) S.slot = defaultSlot(d);
      initVals(); draw();
    }, function (e) { fail(e); clear(body); });
  }
  function slotState(d, k) {
    var s = d.slots[k]; if (s) return s.confirmedAt ? 'conf' : s.na ? 'na' : s.late ? 'bu' : 'done';
    return d.info[k].state;
  }
  function defaultSlot(d) {
    var order = d.def.slots.slice();
    var opens = order.filter(function (s) { return slotState(d, s.key) === 'open'; }), lates = order.filter(function (s) { return slotState(d, s.key) === 'late'; });
    if (opens.length) return opens[0].key;
    if (lates.length) return lates[lates.length - 1].key;
    var un = order.filter(function (s) { return !d.slots[s.key]; });
    return (un[0] || order[0]).key;
  }
  function initVals() {
    S.vals = {};
    var d = S.data, isEq = isEquipTpl(d.template);
    d.def.items.forEach(function (it) {
      var r = d.results[S.slot + '|' + it.key] || {};
      S.vals[it.key] = { symbol: r.symbol || '', num: r.num === null || r.num === undefined ? '' : csFmtNum(r.num), text: r.text || '', note: r.note || '',
        issue: r.issue || '', photos: (r.photos || []).map(function (p) { return p.id; }), local: [] };
    });
    if (isEq && !d.slots[S.slot] && !draftAll()[draftId()] && d.presets) {
      d.def.items.forEach(function (it) {
        var pc = d.presets[it.key];
        if (it.type === 'sym' && pc && !S.vals[it.key].symbol) S.vals[it.key].symbol = pc;
      });
    }
    draftApply();
  }
  // nháp tự lưu trên máy (24 giờ): mất mạng / đóng nhầm trang vẫn còn
  var DRAFT_KEY = 'mes.cs.drafts', draftTimer = null, draftDue = false;
  function draftId() { return [S.tpl && S.tpl.id, S.target, S.date, S.slot].join('|'); }
  function draftAll() { try { return JSON.parse(lsGet(DRAFT_KEY) || '{}'); } catch (e) { return {}; } }
  function draftWrite() {
    draftDue = false;
    if (!S.data || !S.slot || !S.tpl) return; var all = draftAll(), o = {}, loc = {}, anyLoc = false, any = false, now = Date.now(), did = draftId(), keepRestore = !!(all[did] && all[did].restore);
    S.data.def.items.forEach(function (it) {
      var v = S.vals[it.key]; if (!v) return;
      if (v.local.length) { loc[it.key] = v.local.slice(); anyLoc = true; }      // ảnh chụp lúc mất mạng (E2.1): localStorage không đủ chỗ → IndexedDB
      if (csHas(it, v) || v.note || v.issue || v.photos.length || v.local.length) { any = true; o[it.key] = { symbol: v.symbol, num: v.num, text: v.text, note: v.note, issue: v.issue || '', photos: v.photos }; }
    });
    if (any) all[did] = keepRestore ? { at: now, restore: true, v: o } : { at: now, v: o }; else delete all[did];
    Object.keys(all).forEach(function (k) { if (now - all[k].at > 864e5) delete all[k]; });
    lsSet(DRAFT_KEY, JSON.stringify(all));
    csQ('readwrite', function (st) {
      st.getAll().onsuccess = function (ev) { (ev.target.result || []).forEach(function (r) { if (now - r.at > 864e5) st.delete(r.id); }); };   // ảnh nháp quá 24 giờ thì bỏ
      return anyLoc ? st.put(keepRestore ? { id: did, at: now, restore: true, local: loc } : { id: did, at: now, local: loc }) : st.delete(did);
    }, 'drafts').catch(function () { });
  }
  function draftSaveEntry(entry, did) {
    if (!entry || !entry.body) return Promise.resolve();
    var b = entry.body;
    did = did || [b.template, b.target, b.date, b.slot].join('|');
    var all = draftAll(), o = {}, loc = {}, anyLoc = false, any = false, now = Date.now();
    (b.items || []).forEach(function (x) {
      var ph = (x.photos || []).slice();
      if (x.symbol || (x.num !== '' && x.num !== null && x.num !== undefined) || x.text || x.note || x.issue || ph.length) {
        any = true;
        o[x.key] = { symbol: x.symbol || '', num: x.num === null || x.num === undefined ? '' : String(x.num), text: x.text || '', note: x.note || '', issue: x.issue || '', photos: ph };
      }
    });
    (entry.uploads || []).forEach(function (u) {
      if (!u || !u.item) return;
      if (u.id) {
        any = true;
        if (!o[u.item]) o[u.item] = { symbol: '', num: '', text: '', note: '', issue: '', photos: [] };
        if (o[u.item].photos.indexOf(u.id) < 0) o[u.item].photos.push(u.id);
      } else if (u.data) {
        any = true; anyLoc = true;
        if (!o[u.item]) o[u.item] = { symbol: '', num: '', text: '', note: '', issue: '', photos: [] };
        if (!loc[u.item]) loc[u.item] = [];
        if (loc[u.item].indexOf(u.data) < 0) loc[u.item].push(u.data);
      }
    });
    if (any) all[did] = { at: now, restore: true, v: o }; else delete all[did];
    Object.keys(all).forEach(function (k) { if (now - all[k].at > 864e5) delete all[k]; });
    lsSet(DRAFT_KEY, JSON.stringify(all));
    return csQ('readwrite', function (st) {
      return anyLoc ? st.put({ id: did, at: now, restore: true, local: loc }) : st.delete(did);
    }, 'drafts').catch(function () { });
  }
  function draftSave() { clearTimeout(draftTimer); draftDue = true; draftTimer = setTimeout(draftWrite, 500); }
  function draftClear(id) {
    id = id || draftId(); clearTimeout(draftTimer); draftDue = false;
    var all = draftAll(); delete all[id]; lsSet(DRAFT_KEY, JSON.stringify(all));
    csQ('readwrite', function (st) { return st.delete(id); }, 'drafts').catch(function () { });
  }
  function draftApply() {
    var did = draftId(), d = draftAll()[did], allowSaved = !!(d && d.restore && Date.now() - d.at <= 864e5);
    if (S.data.slots[S.slot] && !allowSaved) return; var any = false;
    if (d && Date.now() - d.at <= 864e5) {
      Object.keys(d.v).forEach(function (k) { var v = S.vals[k]; if (!v) return; var x = d.v[k]; v.symbol = x.symbol || ''; v.num = x.num || ''; v.text = x.text || ''; v.note = x.note || ''; v.issue = x.issue || ''; v.photos = (x.photos || []).slice(); any = true; });
      if (any) toast('Đã khôi phục bản nháp chưa lưu.');
    }
    // ảnh chưa gửi lưu ở IndexedDB: nạp bất đồng bộ rồi vẽ lại
    csQ('readonly', function (st) { return st.get(did); }, 'drafts').then(function (rec) {
      if (!rec || Date.now() - rec.at > 864e5 || did !== draftId() || !S.data || (S.data.slots[S.slot] && !rec.restore && !allowSaved)) return;
      var n = 0;
      Object.keys(rec.local || {}).forEach(function (k) { var v = S.vals[k]; if (!v) return; rec.local[k].forEach(function (u) { if (v.local.indexOf(u) < 0) { v.local.push(u); n++; } }); });
      if (n) { toast('Đã khôi phục ' + n + ' ảnh chưa gửi.'); if ((S.tab === 'fill' || (S.tab === 'equip' && S.fromEquip)) && !gone) keepScroll(body, drawFill); }
    }, function () { });
  }
  function draw() { markTabs(); if (S.tab === 'equip') { if (S.fromEquip) drawFill(); else drawEquip(); return; } if (S.tab === 'month') { drawMonth(); return; } if (S.tab === 'report') { drawReport(); return; } if (S.tab === 'act') { drawAct(); return; } if (S.tab === 'photos') { drawPhotos(); return; } drawFill(); }
  var equipNav = {
    open: function (tplId, target, date, slot, viaQr) {
      if (draftDue) { clearTimeout(draftTimer); draftWrite(); }
      S.tab = 'equip'; S.fromEquip = true; S.equipDate = date; S.equipSlot = slot; S.date = date;
      bar.style.display = 'none'; todo.style.display = 'none'; markTabs();
      pickTemplate(tplId, target, slot, viaQr);
    },
    openAct: function (opts) {
      if (draftDue) { clearTimeout(draftTimer); draftWrite(); }
      S.fromEquip = false; S.viaQr = false; S.actInit = opts || {}; S.tab = 'act';
      markTabs(); switchTab();
    }
  };
  function drawEquip() { clear(body); csEquipView(body, S, equipNav); }
  function drawAct() { var init = S.actInit || { machine: params.machine, group: params.group, status: params.status }; S.actInit = null; clear(body); csActionsView(body, S, init); }
  function drawPhotos() { clear(body); if (S.tpls.length) csPhotosView(body, S); }
  function drawReport() { clear(body); if (!S.tpl && S.tpls.length) S.tpl = S.tpls[0]; if (S.tpl) csReport(body, S); }

  // ------------------------------------------------------------ điền phiếu
  function drawFill() {
    clear(body); var d = S.data; if (!d) return;
    var isEq = isEquipTpl(d.template);
    var key = S.slot, info = d.info[key], sl = d.slots[key] || null, locked = !!(sl && sl.confirmedAt), na = !!(sl && sl.na);
    if (S.fromEquip) {
      var slotDef = d.def.slots.filter(function (x) { return x.key === key; })[0] || {};
      var dueStr = info && info.due ? fmtDT(info.due).slice(11, 16) : '';
      body.appendChild(h('div', { class: 'bar eq-hd' }, [
        btn('', function () {
          if (draftDue) { clearTimeout(draftTimer); draftWrite(); }
          S.fromEquip = false; S.viaQr = false; draw();
        }, 'eq-back', 'arrow-left'),
        h('b', { style: 'font-size:18px', text: d.sheet.targetLabel }),
        h('span', { class: 'hint', style: 'margin-left:auto', text: (slotDef.label || key) + ' ' + fmtD(S.date).slice(0, 5) + (dueStr ? ' · hạn ' + dueStr : '') })
      ]));
    } else {
      var chips = h('div', { class: 'cschips' });
      d.def.slots.forEach(function (s) {
        var st = slotState(d, s.key), lbl = { conf: '✔', na: '–', bu: 'bù', done: '✓', late: '!', open: '', future: '', closed: '✗' }[st] || '';
        chips.appendChild(h('button', { type: 'button', class: 'cschip ' + st + (S.slot === s.key ? ' on' : ''), onclick: function () { S.slot = s.key; initVals(); keepScroll(body, drawFill); } },
          [h('span', { text: s.label }), lbl ? h('b', { text: lbl }) : null]));
      });
      body.appendChild(chips);
    }
    var canFill = d.template.canFill && d.template.active !== false, future = info.state === 'future';
    var editable = canFill && !locked && !na && !future;
    var status = h('div', { class: 'csstat' });
    if (sl && !na) status.appendChild(h('span', { text: 'Điền: ' + (sl.filledBy || '') + ' ' + fmtDT(sl.filledAt) + (sl.late ? ' (bù' + (sl.lateReason ? ': ' + sl.lateReason : '') + ')' : '') }));
    if (locked) status.appendChild(h('span', { class: 'good', text: 'Xác nhận: ' + sl.confirmedBy + ' ' + fmtDT(sl.confirmedAt) }));
    if (na) status.appendChild(h('span', { class: 'warn', text: 'Không áp dụng: ' + (sl.naReason || '') + ' (' + (sl.filledBy || '') + ')' }));
    if (!sl && !d.def.trigger && !S.fromEquip) status.appendChild(h('span', { class: info.state === 'late' || info.state === 'closed' ? 'bad' : '', text: (future ? 'Mở từ ' : 'Hạn ') + fmtDT(future ? info.openFrom : info.due).slice(0, 16) }));
    var slotLbl = ((d.def.slots.filter(function (x) { return x.key === key; })[0] || {}).label || key);
    if (sl && d.sheet.id && state.user && state.user.role === 'Admin') status.appendChild(btn('Xóa phiếu', function () {
      api('GET', '/api/checksheet-admin/slot/delete-info?sheetId=' + encodeURIComponent(d.sheet.id) + '&slot=' + encodeURIComponent(key)).then(function (inf) {
        dialog('Xóa phiếu ' + d.sheet.targetLabel + ' – ' + slotLbl + ' ' + fmtD(d.sheet.workDate || S.date).slice(0, 5),
          [{ name: 'reason', label: 'Lý do xóa *' }],
          function (v) {
            return api('POST', '/api/checksheet-admin/slot/delete', { sheetId: d.sheet.id, slot: key, reason: v.reason }).then(function () {
              draftClear();
              toast('Đã xóa phiếu.');
              if (typeof refreshCsBadge === 'function') refreshCsBadge();
              refresh();
            });
          },
          { note: 'Kèm theo: ' + (inf.results || 0) + ' kết quả · ' + (inf.actions || 0) + ' việc xử lý · ' + (inf.photos || 0) + ' ảnh', okText: 'Xóa phiếu', okCls: 'danger', okIcon: 'trash', busyText: 'Đang xóa…' });
      }, fail);
    }, 'danger csdel', 'trash'));
    if (status.childNodes.length) body.appendChild(status);
    // tiến độ (26/11/2026): đã điền x/y mục bắt buộc + nút tới mục còn thiếu
    var progBar = h('div', { class: 'csprog' }), progFill = h('i'), progTxt = h('span');
    progBar.appendChild(h('div', { class: 'csprogtrack' }, progFill)); progBar.appendChild(progTxt);
    if (editable) progBar.appendChild(btn('Mục còn thiếu', function () { gotoMissing(true); }, 'csgomiss', 'arrow-down'));
    S.prog = function () {
      var req = d.def.items.filter(function (it) { return !it.optional; }), done = req.filter(function (it) { return csHas(it, S.vals[it.key]); }).length;
      progFill.style.width = (req.length ? Math.round(done * 100 / req.length) : 100) + '%';
      progTxt.textContent = 'Đã điền ' + done + ' / ' + req.length + ' mục' + (done < req.length ? ' – còn ' + (req.length - done) : ' ✓');
      progBar.classList.toggle('done', done >= req.length);
      var gm = progBar.querySelector('.csgomiss'); if (gm) gm.style.display = done < req.length ? '' : 'none';
    };
    if (editable) body.appendChild(progBar);
    var form = h('div', { class: 'csform' }), group = null;
    d.def.items.forEach(function (it) {
      if (it.group && it.group !== group) { group = it.group; form.appendChild(h('div', { class: 'csgroup', text: group })); }
      form.appendChild(itemCard(it, editable));
    });
    body.appendChild(form);
    var foot = h('div', { class: 'csfoot' + (S.fromEquip ? ' eqfoot' : '') });
    if (editable) {
      foot.appendChild(btn('Tất cả OK', function () {
        d.def.items.forEach(function (it) {
          var v = S.vals[it.key];
          if (it.type === 'sym' && !v.symbol) {
            var ok = (it.symbols || []).filter(function (x) { return x.code === 'OK'; })[0] || (it.symbols || []).filter(function (x) { return !x.abnormal; })[0];
            if (ok) v.symbol = ok.code;
          }
        });
        keepScroll(body, drawFill); draftSave();
      }, '', 'check'));
      foot.appendChild(btn(isEq ? 'Lưu' : (sl && !na ? 'Lưu thay đổi' : 'Lưu cột'), function () { if (gotoMissing(false)) saveSlot(); }, 'primary', 'device-floppy'));
      if (!isEq && !sl && canEdit('checksheet')) foot.appendChild(btn('Không áp dụng', function () { naDialog(); }));
    }
    if (!isEq && canFill && canEdit('checksheet') && na && !locked) foot.appendChild(btn('Bỏ không áp dụng', function () { api('POST', '/api/checksheet/slot/na', slotBody({ undo: 'true' })).then(function () { toast('Đã bỏ đánh dấu.'); refresh(); }, fail); }));
    if (!isEq && sl && !na && !locked && d.template.canConfirm) foot.appendChild(btn('Xác nhận cột', function () {
      api('POST', '/api/checksheet/slot/confirm', { sheetId: d.sheet.id, slot: key }).then(function () { toast('Đã xác nhận.'); refresh(); }, fail); }, 'good'));
    if (locked && state.user.role === 'Admin') foot.appendChild(btn('Mở khóa', function () {
      dialog('Mở khóa cột', [{ name: 'reason', label: 'Lý do' }], function (v) {
        return api('POST', '/api/checksheet-admin/slot/unlock', { sheetId: d.sheet.id, slot: key, reason: v.reason }).then(function () { toast('Đã mở khóa.'); refresh(); }); }, { okText: 'Mở khóa' }); }));
    body.appendChild(foot);
    if (S.prog) S.prog();
  }
  /** Kiểm tra trước khi lưu (giống máy chủ): thiếu giá trị bắt buộc / ảnh / ghi chú khi bất thường → tô đỏ, cuộn tới mục đầu.
      onlyScroll = true: chỉ cuộn tới mục chưa điền (nút "Mục còn thiếu"). Trả true nếu đủ. */
  function gotoMissing(onlyScroll) {
    var d = S.data, isEq = isEquipTpl(d.template), first = null, n = 0;
    d.def.items.forEach(function (it) {
      var v = S.vals[it.key], card = body.querySelector('.csitem[data-k="' + it.key + '"]'), why = '';
      if (!csHas(it, v)) { if (!it.optional) why = 'Chưa điền'; }
      else if (!onlyScroll) {
        var isNg = csIsNg(it, v);
        if (isEq && isNg) {
          if (!v.issue) why = 'Chọn nhóm lỗi';
          else if (String(v.note || '').trim().length < 5) why = 'Mô tả ít nhất 5 ký tự';
          else if (!(v.photos.length + v.local.length)) why = 'Cần chụp ảnh';
        } else if (csNeedPhoto(it, v) && !(v.photos.length + v.local.length)) why = 'Cần chụp ảnh';
        else if (it.note === 'abnormal' && isNg && !String(v.note || '').trim()) why = 'Cần ghi chú bất thường';
      }
      if (card) { card.classList.toggle('miss', !!why); var m = card.querySelector('.csmiss'); if (m) m.textContent = why; }
      if (why) { n++; if (!first) first = card; }
    });
    if (first) { first.scrollIntoView({ block: 'center', behavior: 'smooth' }); if (!onlyScroll) toast('Còn ' + n + ' mục chưa đủ – đã tô đỏ.', true); }
    return !first;
  }
  function slotBody(extra) {
    var o = { template: S.tpl.id, target: S.target, date: S.date, slot: S.slot };
    Object.keys(extra || {}).forEach(function (k) { o[k] = extra[k]; }); return o;
  }
  function naDialog() {
    dialog('Không áp dụng cột này', [{ name: 'reason', label: 'Lý do', value: 'Máy nghỉ' }], function (v) {
      return api('POST', '/api/checksheet/slot/na', slotBody({ reason: v.reason })).then(function () { toast('Đã đánh dấu không áp dụng.'); refresh(); }); }, { okText: 'Đánh dấu' });
  }
  function itemCard(it, editable) {
    var isEq = isEquipTpl(S.data.template);
    var v = S.vals[it.key], ng = csIsNg(it, v), card = h('div', { class: 'csitem' + (ng ? ' ng' : '') + (csHas(it, v) ? ' has' : ''), 'data-k': it.key });
    card.appendChild(h('div', { class: 'cstext' }, [h('span', { text: it.text }), it.std || it.method ? h('small', { text: [it.std, it.method].filter(Boolean).join(' · ') }) : null,
      h('b', { class: 'csmiss' })]));
    function changed() { card.classList.remove('miss'); if (S.prog) S.prog(); }
    var ctl = h('div', { class: 'csctl' });
    if (it.type === 'sym') {
      var symBtns = [];
      (it.symbols || []).forEach(function (s) {
        var isOffSym = isEq && (s.code === 'KC' || s.code === 'MD');
        var kids;
        if (isEq) kids = isOffSym ? [h('span', { text: s.label || s.code })] : [h('b', { text: s.code })];
        else kids = [h('b', { text: s.code }), s.label && s.label !== s.code ? h('small', { text: s.label }) : null];   // chữ giải thích dưới ký hiệu (26/11/2026)
        var b = h('button', { type: 'button', disabled: !editable, class: 'cssym' + (v.symbol === s.code ? ' on' : '') + (s.abnormal ? ' abn' : '') + (isOffSym ? ' eqoff' : ''), title: s.label, onclick: function () {
          v.symbol = v.symbol === s.code ? '' : s.code;
          var nowNg = csIsNg(it, v);
          if (isEq && nowNg && it.key === 'i10' && !v.issue) v.issue = '5S_TECH';
          symBtns.forEach(function (x) { x.b.classList.toggle('on', v.symbol === x.code); });
          card.classList.toggle('ng', nowNg); card.classList.toggle('has', csHas(it, v)); photoRow(); draftSave(); changed(); } },
          kids);
        symBtns.push({ b: b, code: s.code }); ctl.appendChild(b);
      });
    } else if (it.type === 'num') {
      var inp = numInput('num', { value: v.num, disabled: !editable, style: 'width:110px' });
      inp.addEventListener('input', function () { v.num = inp.value; var n = csIsNg(it, v); if (isEq && n && it.key === 'i10' && !v.issue) v.issue = '5S_TECH'; draftSave(); card.classList.toggle('ng', n); card.classList.toggle('has', csHas(it, v)); badge.textContent = n ? 'NG' : (csHas(it, v) ? 'OK' : ''); badge.className = 'csbadge ' + (n ? 'bad' : 'good'); photoRow(); changed(); });
      var badge = h('span', { class: 'csbadge ' + (ng ? 'bad' : 'good'), text: ng ? 'NG' : (csHas(it, v) ? 'OK' : '') });
      ctl.appendChild(inp); ctl.appendChild(h('span', { class: 'csunit', text: it.unit || '' })); ctl.appendChild(badge);
    } else {
      var tx = h('input', { type: 'text', value: v.text, disabled: !editable, maxlength: 300, style: 'min-width:200px;flex:1' }); tx.addEventListener('input', function () { v.text = tx.value; draftSave(); card.classList.toggle('has', csHas(it, v)); changed(); });
      ctl.appendChild(tx);
    }
    var camSlot = h('span', { class: 'cscam' }); ctl.appendChild(camSlot);          // nút chụp cùng hàng khi chưa có ảnh (26/11/2026)
    card.appendChild(ctl);
    var extra = h('div', { class: 'csextra' }); card.appendChild(extra);
    function photoRow() {
      clear(extra); clear(camSlot);
      var ngNow = csIsNg(it, v), nPh = v.photos.length + v.local.length;
      if (isEq && ngNow) {
        if (it.key === 'i10' && !v.issue) v.issue = '5S_TECH';
        var bEq, b5s;
        function pickIssue(val) {
          if (!editable) return;
          v.issue = val;
          bEq.classList.toggle('on', v.issue === 'EQUIPMENT');
          b5s.classList.toggle('on', v.issue === '5S_TECH');
          card.classList.remove('miss'); draftSave();
        }
        bEq = h('button', { type: 'button', disabled: !editable, class: v.issue === 'EQUIPMENT' ? 'on' : '', text: 'Lỗi thiết bị', onclick: function () { pickIssue('EQUIPMENT'); } });
        b5s = h('button', { type: 'button', disabled: !editable, class: v.issue === '5S_TECH' ? 'on' : '', text: 'Lỗi 5S / Kỹ thuật', onclick: function () { pickIssue('5S_TECH'); } });
        extra.appendChild(h('div', { class: 'eq-seg', style: 'width:100%' }, [bEq, b5s]));
        var ta = h('textarea', { rows: 2, disabled: !editable, maxlength: 300, placeholder: 'Mô tả lỗi (tối thiểu 5 ký tự) *', style: 'width:100%' });
        ta.value = v.note || '';
        ta.addEventListener('input', function () { v.note = ta.value; draftSave(); card.classList.remove('miss'); });
        extra.appendChild(ta);
        var rowEq = h('div', { class: 'csph' });
        v.photos.forEach(function (id, i) {
          rowEq.appendChild(h('img', { class: 'cthumb', src: '/api/checksheet/photo/' + id, alt: 'ảnh', onclick: function () { csViewPhotos(v.photos, i); } }));
          if (editable) rowEq.appendChild(h('button', { type: 'button', class: 'csx', text: '✕', onclick: function () { v.photos.splice(i, 1); photoRow(); } }));
        });
        v.local.forEach(function (dataUrl, i) {
          rowEq.appendChild(h('img', { class: 'cthumb', src: dataUrl, alt: 'ảnh chờ gửi', title: 'Ảnh chờ gửi (chưa có mạng)', style: 'outline:2px dashed var(--idle)' }));
          if (editable) rowEq.appendChild(h('button', { type: 'button', class: 'csx', text: '✕', onclick: function () { v.local.splice(i, 1); photoRow(); draftSave(); } }));
        });
        if (editable && nPh < 3) rowEq.appendChild(btn(nPh ? 'Thêm ảnh' : 'Chụp ảnh *', function () { takePhoto(it, v, photoRow); }, nPh ? '' : 'danger', 'camera'));
        extra.appendChild(rowEq);
        return;
      }
      var need = csNeedPhoto(it, v);
      if (!nPh && it.photo !== 'none') { if (editable) camSlot.appendChild(btn(need ? '*' : '', function () { takePhoto(it, v, photoRow); }, need ? 'danger' : '', 'camera')); }
      else if (it.photo !== 'none' || nPh) {
        var row = h('span', { class: 'csph' });
        v.photos.forEach(function (id, i) {
          var t = h('img', { class: 'cthumb', src: '/api/checksheet/photo/' + id, alt: 'ảnh', onclick: function () { csViewPhotos(v.photos, i); } });
          row.appendChild(t); if (editable) row.appendChild(h('button', { type: 'button', class: 'csx', text: '✕', onclick: function () { v.photos.splice(i, 1); photoRow(); } }));
        });
        v.local.forEach(function (dataUrl, i) {
          row.appendChild(h('img', { class: 'cthumb', src: dataUrl, alt: 'ảnh chờ gửi', title: 'Ảnh chờ gửi (chưa có mạng)', style: 'outline:2px dashed var(--idle)' }));
          if (editable) row.appendChild(h('button', { type: 'button', class: 'csx', text: '✕', onclick: function () { v.local.splice(i, 1); photoRow(); draftSave(); } }));
        });
        if (editable && nPh < 3) row.appendChild(btn('📷' + (need && !nPh ? ' *' : ''), function () { takePhoto(it, v, photoRow); }, need && !nPh ? 'danger' : ''));
        extra.appendChild(row);
      }
      if (it.note === 'abnormal' && ngNow || v.note) {
        var nt = h('input', { type: 'text', value: v.note, disabled: !editable, maxlength: 300, placeholder: 'Ghi chú' + (it.note === 'abnormal' && ngNow ? ' *' : ''), style: 'flex:1;min-width:160px' });
        nt.addEventListener('input', function () { v.note = nt.value; draftSave(); card.classList.remove('miss'); }); extra.appendChild(nt);
      }
    }
    photoRow();
    return card;
  }
  function takePhoto(it, v, redraw) {
    camera({ mode: 'photo', title: it.text, noGuide: true }).then(function (dataUrl) {
      toast('Đang tải ảnh…');
      return api('POST', '/api/checksheet/photo', slotBody({ item: it.key, photo: dataUrl })).then(function (r) { v.photos.push(r.id); redraw(); toast('Đã tải ảnh.'); draftSave(); var cd = body.querySelector('.csitem[data-k="' + it.key + '"]'); if (cd) cd.classList.remove('miss'); }, function (e) {
        if (/Không kết nối/.test(e.message)) { v.local.push(dataUrl); redraw(); toast('Không có mạng – ảnh giữ trên máy, sẽ gửi khi có mạng.', true); draftSave(); } else throw e;
      });
    }).catch(function (e) { if (e) fail(e); });
  }
  function reopenFromEntry(entry) {
    if (draftDue) { clearTimeout(draftTimer); draftWrite(); }
    if (!entry || !entry.body) return;
    var b = entry.body;
    if (entry.fromEquip) {
      S.tab = 'equip'; S.fromEquip = true; S.equipDate = b.date; S.equipSlot = b.slot;
      bar.style.display = 'none'; todo.style.display = 'none';
    } else {
      S.tab = 'fill'; S.fromEquip = false;
      syncTplSel(fillTpls()); bar.style.display = ''; tplSel.value = b.template;
    }
    markTabs(); S.date = b.date;
    pickTemplate(b.template, b.target, b.slot, b.viaQr === 'true');
  }
  function saveSlot(force, lateReason) {
    var did = draftId();
    if (S.saving) return;                                       // bấm Lưu 2 lần: không gửi 2 lần (ảnh trùng, báo xung đột với chính mình) – 24/11/2026
    if (S.inflight[did]) { toast('Cột này đang chờ gửi – đợi gửi xong rồi lưu tiếp.', true); return; }
    var d = S.data, isEq = isEquipTpl(S.tpl);
    var items = d.def.items.map(function (it) {
      var v = S.vals[it.key], o = { key: it.key, symbol: v.symbol, num: v.num, text: v.text, note: v.note, photos: v.photos };
      if (isEq) o.issue = csIsNg(it, v) ? (v.issue || '') : '';
      return o;
    });
    var info = d.info[S.slot], sl = d.slots[S.slot];
    if (info.state === 'closed' && !lateReason && !(sl && sl.late)) {
      dialog('Điền bù quá hạn', [{ name: 'reason', label: 'Lý do điền bù' }], function (v) { saveSlot(force, v.reason); }, { okText: 'Tiếp tục' }); return;
    }
    var b = slotBody({ items: items, since: sl ? sl.filledAt : '', force: force ? 'true' : 'false' });
    if (lateReason) b.lateReason = lateReason;
    if (isEq) { b.viaQr = S.viaQr ? 'true' : 'false'; b.clientAt = localIsoSec(new Date()); }
    var uploads = []; d.def.items.forEach(function (it) { S.vals[it.key].local.forEach(function (u) { uploads.push({ item: it.key, data: u }); }); });
    var slotLabel = (d.def.slots.filter(function (x) { return x.key === S.slot; })[0] || {}).label || S.slot;
    // 02/12/2026 (E2.3): ghi hàng đợi IndexedDB TRƯỚC (mỗi mục có id duy nhất), báo "đã lưu trên máy" ngay, rồi mới gửi; gửi 2xx thì xóa khỏi hàng đợi
    var entry = { id: Date.now() + '_' + Math.random().toString(36).slice(2, 7), label: S.tpl.name + ' · ' + d.sheet.targetLabel + ' · ' + S.date + ' · ' + slotLabel,
      targetLabel: d.sheet.targetLabel, fromEquip: !!S.fromEquip, body: b, uploads: uploads, forceOk: !!force, at: Date.now() };
    S.saving = true; S.inflight[did] = true;
    csQPut(entry).then(function () {
      S.saving = false; draftClear(did); csQueuePaint(); refreshQueue();
      if (S.fromEquip) { S.fromEquip = false; S.viaQr = false; draw(); }
      toast('Đã lưu trên máy – đang gửi…');
      return flushEntry(entry, did);
    }, function (x) { S.saving = false; delete S.inflight[did]; fail(x); });
  }
  function flushEntry(entry, did) {
    return csSyncWait().then(function () { return csQAll(); }).then(function (list) {
      var left = list.filter(function (x) { return x.id === entry.id; })[0], same = draftId() === did && !gone && (!entry.fromEquip || S.fromEquip);
      if (!left) {                                                // đã gửi xong
        delete S.inflight[did];
        var r = csSent[entry.id] || {}; delete csSent[entry.id];
        toast(r.ng ? 'Đã lưu – ' + r.ng + ' mục bất thường.' : 'Đã lưu.'); refreshCsBadge(); csQueuePaint(); refreshQueue();   // 07/12: vẽ lại khung "phiếu chờ gửi" sau khi gửi xong
        if (!gone) {
          if (S.tab === 'equip' && !S.fromEquip) { if (S.reloadEquip) S.reloadEquip(); }
          else refresh();
        }
        return;
      }
      if (left.conflict) {                                        // người khác vừa sửa cột này: hỏi có đè không
        if (gone) { delete S.inflight[did]; return; }
        var pfx = entry.targetLabel ? entry.targetLabel + ': ' : '';
        if (confirmBox(pfx + left.error + '\nLưu đè giá trị của bạn?')) { left.forceOk = true; left.error = ''; left.conflict = false; return csQPut(left).then(function () { return flushEntry(left, did); }); }
        var prep = (!same && left.fromEquip) ? draftSaveEntry(left, did) : Promise.resolve();
        return prep.then(function () { return csQDel(left.id); }).then(function () {
          delete S.inflight[did]; csQueuePaint(); refreshQueue();
          if (!same && left.fromEquip) reopenFromEntry(left);
          else if (S.tab === 'equip' && !S.fromEquip) { if (S.reloadEquip) S.reloadEquip(); }
          else refresh();
        });
      }
      if (left.error) {                                           // lỗi nghiệp vụ: gỡ khỏi hàng đợi, trả lại biểu mẫu để sửa (ảnh đã tải thì giữ id)
        delete S.inflight[did];
        if (gone) return;
        return draftSaveEntry(left, did).then(function () { return csQDel(left.id); }).then(function () {
          csQueuePaint(); refreshQueue();
          var msg = (entry.targetLabel ? entry.targetLabel + ': ' : '') + left.error;
          if (same) {
            (left.uploads || []).forEach(function (u) {
              if (!u.id) return; var v = S.vals[u.item]; if (!v) return;
              if (v.photos.indexOf(u.id) < 0) v.photos.push(u.id);
              var i = v.local.indexOf(u.data); if (i >= 0) v.local.splice(i, 1);
            });
            draftSave(); fail(new Error(msg));
            return;
          }
          fail(new Error(msg));
          reopenFromEntry(left);
        });
      }
      delete S.inflight[did];                                     // còn mất mạng: phiếu nằm lại hàng đợi, tự gửi khi có mạng
      toast('Không có mạng – phiếu được giữ trên máy, sẽ tự gửi khi có mạng.', true);
      csQueuePaint(); refreshQueue();
      if (same) S.slot = null;
      else if (!gone && S.tab === 'equip' && !S.fromEquip && S.reloadEquip) S.reloadEquip();
    });
  }

  // ------------------------------------------------------------ bảng tháng
  function drawMonth() {
    clear(body); if (!S.tpl || !S.target) return;
    var ym = S.ym || S.date.slice(0, 7), mi = h('input', { type: 'month', value: ym, onchange: function (e) { S.ym = e.target.value; drawMonth(); } });
    body.appendChild(h('div', { class: 'bar' }, [h('label', { text: 'Tháng' }), mi,
      btn('Xuất Excel', function () { if (S.month) download(csMonthXlsx(S.month), 'CheckSheet_' + String(S.month.template.name).replace(/[^\w]+/g, '_') + '_' + String(S.month.target.label).replace(/[^\w]+/g, '_') + '_' + S.month.ym + '.xlsx'); }),
      btn('In A4', function () { if (S.month) csPrintMonth(S.month); })]));
    var box = h('div', { class: 'csmonth' }); body.appendChild(box);
    ctx.api('GET', '/api/checksheet/month?' + qs({ template: S.tpl.id, target: S.target, ym: ym }), undefined, 'month').then(function (m) {
      S.month = m;
      var days = {}; m.days.forEach(function (x) { days[x.date] = x; });
      var y = Number(ym.slice(0, 4)), mo = Number(ym.slice(5, 7)), nd = new Date(y, mo, 0).getDate(), tb = h('table', { class: 'csgrid' }), hd = h('tr'), hd2 = h('tr');
      hd.appendChild(h('th', { rowspan: 2, class: 'csfirst', text: 'Hạng mục' }));
      for (var i = 1; i <= nd; i++) hd.appendChild(h('th', { colspan: m.slots.length, class: 'csday' + (ym + '-' + (i < 10 ? '0' : '') + i === String(m.today).slice(0, 10) ? ' today' : ''), text: i }));
      m.slots.forEach(function () { }); for (var j = 1; j <= nd; j++) m.slots.forEach(function (s) { hd2.appendChild(h('th', { class: 'csslot', text: s.label.slice(0, 7), title: s.label })); });
      tb.appendChild(h('thead', null, [hd, hd2]));
      var tbody = h('tbody'), group = null, todayS = String(m.today).slice(0, 10);
      m.items.forEach(function (it) {
        if (it.group && it.group !== group) { group = it.group; tbody.appendChild(h('tr', { class: 'csgrp' }, [h('td', { class: 'csfirst', text: group }), h('td', { colspan: nd * m.slots.length })])); }
        var tr = h('tr', { class: it.removed ? 'csgone' : '' }); tr.appendChild(h('td', { class: 'csfirst', text: it.text, title: it.std || '' }));
        for (var dd = 1; dd <= nd; dd++) {
          var ds = ym + '-' + (dd < 10 ? '0' : '') + dd, day = days[ds];
          m.slots.forEach(function (s) {
            var td = h('td', { class: 'cscell' }), sl = day && day.slots[s.key], r = day && day.results[s.key + '|' + it.key];
            if (sl && sl.na) { td.textContent = '–'; td.className += ' na'; }
            else if (r) {
              td.textContent = it.type === 'sym' ? r.symbol : it.type === 'num' ? csFmtNum(r.num) : '✎';
              td.className += (r.status === 'NG' ? ' ng' : ' ok') + (sl && sl.late ? ' bu' : '') + (r.photos && r.photos.length ? ' ph' : '');
              td.onclick = function () { cellInfo(ds, s, it, r, sl); };
            } else if (ds < todayS) { td.className += ' miss'; td.textContent = day || !it.removed ? '·' : ''; }
            tr.appendChild(td);
          });
        }
        tbody.appendChild(tr);
      });
      var cf = h('tr', { class: 'csconf' }); cf.appendChild(h('td', { class: 'csfirst', text: 'Xác nhận' }));
      for (var d2 = 1; d2 <= nd; d2++) { var ds2 = ym + '-' + (d2 < 10 ? '0' : '') + d2, day2 = days[ds2];
        m.slots.forEach(function (s) { var sl = day2 && day2.slots[s.key]; var td = h('td', { class: 'cscell', text: sl && sl.confirmedBy ? '✔' : '', title: sl && sl.confirmedBy ? sl.confirmedBy + ' ' + fmtDT(sl.confirmedAt) : '' });
          if (day2) td.onclick = function () { S.date = ds2; S.tab = 'fill'; dateIn.value = ds2; S.slot = s.key; refresh(); }; cf.appendChild(td); }); }
      tbody.appendChild(cf); tb.appendChild(tbody); clear(box).appendChild(tb);
      var td0 = tb.querySelector('.csday.today'); if (td0) box.scrollLeft = Math.max(0, td0.offsetLeft + td0.offsetWidth - box.clientWidth + 30);
    }, fail);
  }
  function cellInfo(ds, slot, it, r, sl) {
    var ov = h('div', { class: 'overlay', onclick: function (e) { if (e.target === ov) ov.remove(); } }, h('div', { class: 'dialog' }, [
      h('h3', { text: it.text }),
      h('div', { class: 'body' }, [
        h('div', { text: ds.slice(8, 10) + '/' + ds.slice(5, 7) + ' · ' + slot.label + (sl && sl.late ? ' · điền bù' : '') }),
        h('div', { class: r.status === 'NG' ? 'bad' : 'good', text: (it.type === 'sym' ? r.symbol : it.type === 'num' ? csFmtNum(r.num) + ' ' + (it.unit || '') : r.text || '') + ' · ' + (r.status === 'NG' ? 'Bất thường' : 'OK') }),
        h('div', { text: (r.by || '') + ' · ' + fmtDT(r.at) }),
        h('div', { class: 'csph' }, (r.photos || []).map(function (id, i) { return h('img', { class: 'cthumb big', src: '/api/checksheet/photo/' + id, alt: 'ảnh', onclick: function () { csViewPhotos(r.photos, i); } }); }))]),
      h('div', { class: 'foot' }, [btn('Mở phiếu ngày này', function () { ov.remove(); S.date = ds; dateIn.value = ds; S.tab = 'fill'; S.slot = slot.key; refresh(); }), btn('Đóng', function () { ov.remove(); }, 'primary')])]));
    document.body.appendChild(ov);
  }

  tplSel.addEventListener('change', function () { S.date = ''; S.slot = null; pickTemplate(tplSel.value); });
  dateIn.addEventListener('change', function () { S.date = dateIn.value; S.slot = null; refresh(); });
  function refreshQueue() {
    csQAll().then(function (list) {
      clear(qbar); if (!list.length) { qbar.style.display = 'none'; return; }
      qbar.style.display = '';
      qbar.appendChild(h('b', { text: '⏳ ' + list.length + ' phiếu chờ gửi' }));
      qbar.appendChild(btn('Gửi ngay', function () { syncNow(true); }, 'primary'));
      list.forEach(function (e) {
        qbar.appendChild(h('div', { class: 'csqrow' }, [h('span', { text: e.label }), e.error ? h('span', { class: 'bad', text: ' – ' + e.error }) : null,
          e.conflict ? btn('Gửi đè', function () { if (confirmBox('Lưu đè giá trị người khác vừa nhập cho cột này?')) { e.forceOk = true; e.error = ''; e.conflict = false; csQPut(e).then(function () { syncNow(true); }); } }) : null,
          btn('✕', function () { if (confirmBox('Bỏ phiếu chờ này (chưa gửi)?')) csQDel(e.id).then(refreshQueue); })]));
      });
    }, function () { });
  }
  function syncNow(manual) { csQueueSync(manual); }               // vòng gửi bù tự động chạy ở khung (csQueueStart); nút "Gửi ngay" dùng chung hàm đó
  ctx.on(window, 'mes-csq', function (ev) {
    refreshQueue();
    if (ev.detail && ev.detail.sent > 0 && S.tab === 'fill' && !S.saving && !Object.keys(S.inflight).length) refresh();
  });
  load(); refreshQueue();
  return function () {
    gone = true; state.csTodo = null; state.csQr = null;
    if (draftDue) { clearTimeout(draftTimer); draftWrite(); }      // lưu nháp còn chờ trước khi rời trang (không mất chữ vừa gõ)
  };
}

// ------------------------------------------------------------ Form Excel chung của mẫu check sheet (24/11/2026)
// File .xlsx 4 sheet: "Thông tin" (mục – giá trị), "Cột" (ngày / ca / khung giờ), "Hạng mục", "Hướng dẫn" (không đọc khi nạp).
// Nạp lên → đổ vào trình soạn để xem lại (không lưu thẳng); máy chủ kiểm tra lần cuối khi bấm Lưu.
var CSX = {
  KIND: [['Machine', 'Máy'], ['Mold', 'Khuôn'], ['Line', 'Line'], ['Other', 'Khác']],
  ROLE: [['Supervisor', 'Tổ trưởng'], ['Engineer', 'Kỹ thuật'], ['Admin', 'Quản trị']],
  TRIG: [['', 'Theo cột giờ / ca'], ['moldchange', 'Bắt buộc sau thay khuôn']],
  TYPE: [['sym', 'Ký hiệu'], ['num', 'Số đo'], ['text', 'Văn bản']],
  PHOTO: [['none', 'Không'], ['always', 'Luôn cần'], ['abnormal', 'Khi bất thường']],
  NOTE: [['none', 'Không'], ['abnormal', 'Khi bất thường']],
  INFO: ['Tên mẫu *', 'Mã tài liệu', 'Đối tượng *', 'Áp dụng cho', 'Kiểu điền', 'Vai trò điền', 'Vai trò xác nhận', 'Thứ tự', 'Báo khi bất thường', 'Báo khi quá hạn'],
  SLOT: ['Tên cột *', 'Giờ hạn *', 'Sang ngày sau', 'Cho trễ (phút)', 'Mở trước (phút)', 'Mã'],
  ITEM: ['STT', 'Nhóm', 'Nội dung kiểm tra *', 'Tiêu chuẩn', 'Phương pháp', 'Kiểu kết quả', 'Ký hiệu', 'Từ', 'Đến', 'Đơn vị', 'Ảnh', 'Ghi chú', 'Bắt buộc', 'Mã']
};
function csxNorm(s) { return String(s === null || s === undefined ? '' : s).normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').replace(/\*/g, '').replace(/\s+/g, ' ').trim().toLowerCase(); }
function csxLabel(map, id) { var x = map.filter(function (m) { return m[0] === id; })[0]; return x ? x[1] : ''; }
function csxPick(map, v, def) {
  var n = csxNorm(v); if (!n) return { v: def };
  var x = map.filter(function (m) { return csxNorm(m[1]) === n || m[0].toLowerCase() === n; })[0];
  return x ? { v: x[0] } : { v: def, bad: true };
}
function csxYes(v, def) {
  var n = csxNorm(v); if (!n) return { v: def };
  if (['co', 'x', '1', 'yes', 'true', 'v', 'ok'].indexOf(n) >= 0) return { v: true };
  if (['khong', '0', 'no', 'false', '-'].indexOf(n) >= 0) return { v: false };
  return { v: def, bad: true };
}
function csxTime(v) {
  if (typeof v === 'number' && isFinite(v)) { var m = Math.round((v % 1) * 1440); return ('0' + Math.floor(m / 60) % 24).slice(-2) + ':' + ('0' + m % 60).slice(-2); }
  var r = /^(\d{1,2})\s*[:hg.]\s*(\d{0,2})/i.exec(String(v || '').trim());
  if (!r || +r[1] > 23 || (r[2] && +r[2] > 59)) return null;
  return ('0' + r[1]).slice(-2) + ':' + ('0' + (r[2] || '0')).slice(-2);
}
function csxSyms(list) { return (list || []).map(function (s) { return s.code + (s.label && s.label !== s.code ? '=' + s.label : '') + (s.abnormal ? '!' : ''); }).join('; '); }
function csxParseSyms(v) {
  return String(v || '').split(/[;\n]+/).map(function (x) { return x.trim(); }).filter(Boolean).map(function (x) {
    var ab = /!\s*$/.test(x); x = x.replace(/!\s*$/, '').trim();
    var i = x.indexOf('='), code = (i >= 0 ? x.slice(0, i) : x).trim(), label = (i >= 0 ? x.slice(i + 1) : '').trim();
    return { code: code, label: label || code, abnormal: ab };
  });
}

/** Mẫu (dạng trong trình soạn) → file .xlsx form chung. T = null → form trống có ví dụ. */
function csxBook(T, machines) {
  var blank = !T;
  if (blank) T = { name: '', docCode: '', kind: 'Machine', targetList: [], fillRole: 'Supervisor', confirmRole: 'Engineer', sort: 100,
    def: { slots: [{ key: '', label: 'Ngày', due: '17:00', nextDay: false, grace: 60, openBefore: 120 }],
      items: [{ key: '', group: 'Máy', text: 'Vệ sinh máy, không rò dầu', std: 'Sạch, không rò', method: 'Mắt', type: 'sym', symbols: [{ code: 'O', label: 'OK' }, { code: 'X', label: 'NG', abnormal: true }], photo: 'abnormal', note: 'abnormal' },
              { key: '', group: 'Máy', text: 'Nhiệt độ dầu thủy lực', std: '30–55 °C', method: 'Đồng hồ', type: 'num', unit: '°C', min: 30, max: 55, photo: 'none', note: 'abnormal' },
              { key: '', group: 'Khác', text: 'Ghi chú ca', type: 'text', photo: 'none', note: 'none', optional: true }],
      notify: { onAbnormal: true, onLate: true } } };
  var D = T.def, nt = D.notify || {}, YN = function (b) { return b ? 'Có' : 'Không'; };
  var tgt = T.kind === 'Machine' ? (T.targetList || []).map(function (id) { var m = machines.filter(function (x) { return x.id === id; })[0]; return m ? m.label : ''; }).filter(Boolean).join(', ')
    : T.kind === 'Mold' ? '' : (T.targetList || []).join(', ');
  var info = [['Mục', 'Giá trị'], [CSX.INFO[0], T.name || ''], [CSX.INFO[1], T.docCode || ''], [CSX.INFO[2], csxLabel(CSX.KIND, T.kind)], [CSX.INFO[3], tgt],
    [CSX.INFO[4], csxLabel(CSX.TRIG, D.trigger || '')], [CSX.INFO[5], csxLabel(CSX.ROLE, T.fillRole)], [CSX.INFO[6], csxLabel(CSX.ROLE, T.confirmRole)],
    [CSX.INFO[7], Number(T.sort) || 100], [CSX.INFO[8], YN(nt.onAbnormal !== false)], [CSX.INFO[9], YN(nt.onLate !== false)]];
  var slots = [CSX.SLOT].concat(D.slots.map(function (s) { return [s.label || '', s.due || '', YN(s.nextDay), s.grace, s.openBefore, s.key || '']; }));
  var items = [CSX.ITEM].concat(D.items.map(function (it, i) {
    return [i + 1, it.group || '', it.text || '', it.std || '', it.method || '', csxLabel(CSX.TYPE, it.type), it.type === 'sym' ? csxSyms(it.symbols) : '',
      it.type === 'num' && it.min !== null && it.min !== undefined ? it.min : '', it.type === 'num' && it.max !== null && it.max !== undefined ? it.max : '', it.type === 'num' ? it.unit || '' : '',
      csxLabel(CSX.PHOTO, it.photo || 'none'), csxLabel(CSX.NOTE, it.note || 'none'), YN(!it.optional), it.key || ''];
  }));
  var lst = function (m) { return m.map(function (x) { return x[1]; }); }, yn = ['Có', 'Không'];
  var guide = [['Cách điền form check sheet'],
    ['Sheet "Thông tin": điền cột Giá trị. Dòng có * là bắt buộc.'],
    ['Đối tượng: Máy / Khuôn / Line / Khác. Áp dụng cho: Máy → mã máy cách nhau dấu phẩy (để trống = tất cả máy); Line / Khác → tên, cách nhau dấu phẩy; Khuôn → để trống.'],
    ['Kiểu điền "Bắt buộc sau thay khuôn" chỉ dùng cho Đối tượng = Máy.'],
    ['Sheet "Cột": mỗi dòng là một cột của phiếu (ngày / ca / khung giờ). Giờ hạn dạng HH:mm, ví dụ 08:00. Cho trễ / Mở trước tính bằng phút.'],
    ['Sheet "Hạng mục": mỗi dòng một hạng mục; Nhóm giống nhau liền nhau sẽ gom thành một nhóm.'],
    ['Kiểu kết quả: Ký hiệu (chọn O / X …), Số đo (ghi Từ – Đến, Đơn vị), Văn bản (ghi chữ).'],
    ['Ký hiệu: dạng Mã=Tên, cách nhau dấu chấm phẩy; thêm ! ở cuối để đánh dấu là bất thường. Ví dụ: O=OK; Δ=Chú ý; X=Hỏng!; I=Máy dừng. Để trống = O=OK; X=NG!'],
    ['Ảnh: Không / Luôn cần / Khi bất thường. Ghi chú: Không / Khi bất thường. Bắt buộc: Có / Không.'],
    ['Cột Mã (sheet Cột và Hạng mục): giữ nguyên khi sửa mẫu đang dùng để báo cáo nối liền giữa các phiên bản; dòng mới để trống.'],
    ['Lưu file rồi vào MES → Quản trị → Mẫu check sheet → Tạo từ Excel (mẫu mới) hoặc mở mẫu → Nạp từ Excel (phiên bản mới). Xem lại khung Xem trước rồi bấm Lưu.']];
  return makeXlsx('Thông tin', info, [24, 60], {
    validations: [{ sqref: 'B4', list: lst(CSX.KIND) }, { sqref: 'B6', list: lst(CSX.TRIG) }, { sqref: 'B7:B8', list: lst(CSX.ROLE) }, { sqref: 'B10:B11', list: yn }],
    extraSheets: [
      { name: 'Cột', rows: slots, widths: [18, 12, 14, 14, 15, 8], opts: { validations: [{ sqref: 'C2:C50', list: yn }] } },
      { name: 'Hạng mục', rows: items, widths: [5, 16, 44, 22, 14, 13, 26, 8, 8, 8, 15, 15, 10, 8],
        opts: { validations: [{ sqref: 'F2:F300', list: lst(CSX.TYPE) }, { sqref: 'K2:K300', list: lst(CSX.PHOTO) }, { sqref: 'L2:L300', list: lst(CSX.NOTE) }, { sqref: 'M2:M300', list: yn }] } },
      { name: 'Hướng dẫn', rows: guide, widths: [130] }]
  });
}

/** Các sheet đọc từ file → { tpl: {name, docCode, kind, targetList, fillRole, confirmRole, sort, def}, errors: [] }. */
function csxParse(book, machines) {
  var errs = [], find = function (names, idx) {
    var s = book.filter(function (b) { return names.indexOf(csxNorm(b.name)) >= 0; })[0];
    return s || (book.length >= 3 ? book[idx] : null);
  };
  var shInfo = find(['thong tin'], 0), shSlot = find(['cot'], 1), shItem = find(['hang muc'], 2);
  if (!shInfo || !shSlot || !shItem) return { errors: ['File không đúng form check sheet: cần 3 sheet "Thông tin", "Cột", "Hạng mục". Hãy bấm "Tải form Excel" để lấy form chung.'] };
  var empty = function (r) { return !r || !r.some(function (x) { return String(x).trim() !== ''; }); };
  function cols(rows, heads) {   // vị trí cột theo tiêu đề (dòng 1); không thấy thì theo thứ tự form
    var hd = (rows[0] || []).map(csxNorm), idx = {};
    heads.forEach(function (h0, i) { var j = hd.indexOf(csxNorm(h0)); idx[i] = j >= 0 ? j : i; });
    return function (r, i) { var v = r[idx[i]]; return v === undefined || v === null ? '' : v; };
  }
  // ---- Thông tin
  var kv = {};
  shInfo.rows.forEach(function (r) { if (r && r[0] !== undefined) kv[csxNorm(r[0])] = r[1] === undefined ? '' : r[1]; });
  var g = function (i) { return kv[csxNorm(CSX.INFO[i])] === undefined ? '' : kv[csxNorm(CSX.INFO[i])]; };
  var bad = function (what, v) { errs.push('Thông tin: "' + what + '" không hợp lệ: ' + v); };
  var name = String(g(0)).trim(); if (!name) errs.push('Thông tin: thiếu Tên mẫu.');
  var kind = csxPick(CSX.KIND, g(2), 'Machine'); if (kind.bad) bad('Đối tượng', g(2));
  var trig = csxPick(CSX.TRIG, g(4), ''); if (trig.bad) bad('Kiểu điền', g(4));
  if (trig.v && kind.v !== 'Machine') { errs.push('Thông tin: "Bắt buộc sau thay khuôn" chỉ dùng cho Đối tượng = Máy.'); trig.v = ''; }
  var fr = csxPick(CSX.ROLE, g(5), 'Supervisor'), cr = csxPick(CSX.ROLE, g(6), 'Engineer'); if (fr.bad) bad('Vai trò điền', g(5)); if (cr.bad) bad('Vai trò xác nhận', g(6));
  var na = csxYes(g(8), true), nl = csxYes(g(9), true); if (na.bad) bad('Báo khi bất thường', g(8)); if (nl.bad) bad('Báo khi quá hạn', g(9));
  var sort = Number(g(7)); if (g(7) !== '' && !isFinite(sort)) bad('Thứ tự', g(7));
  var toks = String(g(3)).split(/[,;\n]+/).map(function (x) { return x.trim(); }).filter(Boolean), targetList = [];
  if (kind.v === 'Machine') {
    var unk = [];
    toks.forEach(function (t) { var m = machines.filter(function (x) { return csxNorm(x.label) === csxNorm(t); })[0]; if (m) { if (targetList.indexOf(m.id) < 0) targetList.push(m.id); } else unk.push(t); });
    if (unk.length) errs.push('Thông tin: không có máy ' + unk.join(', ') + ' (ghi đúng mã máy như trong Danh mục).');
  } else if (kind.v !== 'Mold') targetList = toks;
  // ---- Cột
  var sc = cols(shSlot.rows, CSX.SLOT), slots = [];
  shSlot.rows.slice(1).forEach(function (r, k) {
    if (empty(r)) return; var at = 'Cột dòng ' + (k + 2) + ': ';
    var label = String(sc(r, 0)).trim(), due = csxTime(sc(r, 1)), nx = csxYes(sc(r, 2), false), gr = sc(r, 3), ob = sc(r, 4);
    if (!label) errs.push(at + 'thiếu Tên cột.');
    if (!due) errs.push(at + 'Giờ hạn "' + sc(r, 1) + '" phải dạng HH:mm.');
    if (nx.bad) errs.push(at + 'Sang ngày sau ghi Có / Không.');
    gr = gr === '' ? 60 : Number(gr); ob = ob === '' ? 120 : Number(ob);
    if (!isFinite(gr) || gr < 0) { errs.push(at + 'Cho trễ phải là số phút.'); gr = 60; }
    if (!isFinite(ob) || ob < 0) { errs.push(at + 'Mở trước phải là số phút.'); ob = 120; }
    slots.push({ key: String(sc(r, 5)).trim(), label: label, due: due || '08:00', nextDay: nx.v, grace: Math.round(gr), openBefore: Math.round(ob) });
  });
  if (!slots.length) errs.push('Cột: cần ít nhất 1 dòng (ví dụ Ngày – 17:00).');
  // ---- Hạng mục
  var ic = cols(shItem.rows, CSX.ITEM), items = [];
  shItem.rows.slice(1).forEach(function (r, k) {
    if (empty(r)) return; var at = 'Hạng mục dòng ' + (k + 2) + ': ';
    var text = String(ic(r, 2)).trim(); if (!text) { errs.push(at + 'thiếu Nội dung kiểm tra.'); return; }
    var type = csxPick(CSX.TYPE, ic(r, 5), 'sym'); if (type.bad) errs.push(at + 'Kiểu kết quả "' + ic(r, 5) + '" – chọn Ký hiệu / Số đo / Văn bản.');
    var ph = csxPick(CSX.PHOTO, ic(r, 10), 'none'), no = csxPick(CSX.NOTE, ic(r, 11), 'none'), req = csxYes(ic(r, 12), true);
    if (ph.bad) errs.push(at + 'Ảnh "' + ic(r, 10) + '" – chọn Không / Luôn cần / Khi bất thường.');
    if (no.bad) errs.push(at + 'Ghi chú "' + ic(r, 11) + '" – chọn Không / Khi bất thường.');
    if (req.bad) errs.push(at + 'Bắt buộc ghi Có / Không.');
    var it = { key: String(ic(r, 13)).trim(), group: String(ic(r, 1)).trim(), text: text, std: String(ic(r, 3)).trim(), method: String(ic(r, 4)).trim(), type: type.v,
      symbols: [], unit: '', min: null, max: null, photo: ph.v, note: no.v, optional: !req.v };
    if (it.type === 'sym') {
      it.symbols = csxParseSyms(ic(r, 6)); if (!it.symbols.length) it.symbols = [{ code: 'O', label: 'OK', abnormal: false }, { code: 'X', label: 'NG', abnormal: true }];
      var seen = {}; it.symbols.forEach(function (s) { if (!s.code || s.code.length > 4) errs.push(at + 'ký hiệu "' + s.code + '" phải dài 1–4 ký tự.'); if (seen[s.code]) errs.push(at + 'ký hiệu "' + s.code + '" bị trùng.'); seen[s.code] = 1; });
    }
    if (it.type === 'num') {
      var num = function (v, w) { if (v === '' || v === null) return null; var n = typeof v === 'number' ? v : Number(String(v).replace(',', '.')); if (!isFinite(n)) { errs.push(at + w + ' "' + v + '" không phải số.'); return null; } return n; };
      it.min = num(ic(r, 7), 'Từ'); it.max = num(ic(r, 8), 'Đến'); it.unit = String(ic(r, 9)).trim();
      if (it.min !== null && it.max !== null && it.min > it.max) errs.push(at + 'Từ lớn hơn Đến.');
    }
    items.push(it);
  });
  if (!items.length) errs.push('Hạng mục: cần ít nhất 1 dòng.');
  return { errors: errs, tpl: { name: name, docCode: String(g(1)).trim(), kind: kind.v, targetList: targetList, fillRole: fr.v, confirmRole: cr.v, sort: isFinite(sort) && g(7) !== '' ? sort : 100,
    def: { slots: slots, items: items, trigger: trig.v, notify: { onAbnormal: na.v, onLate: nl.v } } } };
}
/** Chọn file .xlsx → csxParse. */
function csxPickFile(machines, done) {
  var f = h('input', { type: 'file', accept: '.xlsx', style: 'display:none' });
  f.onchange = function () {
    var file = f.files[0]; f.remove(); if (!file) return;
    file.arrayBuffer().then(function (b) { return readXlsx(b, true); }).then(function (book) { done(csxParse(book, machines)); }, function (e) { toast(e.message, true); });
  };
  document.body.appendChild(f); f.click();
}

/** Xem trước mẫu: 'paper' = tờ giấy (hạng mục × ngày × cột), 'phone' = màn điền trên điện thoại. */
function csxPreview(box, T, mode) {
  clear(box);
  var D = T.def, items = D.items.filter(function (it) { return String(it.text || '').trim(); }), slots = D.slots;
  var KIND = { Machine: 'Máy', Mold: 'Khuôn', Line: 'Line', Other: 'Khác' };
  if (mode === 'phone') {
    var ph = h('div', { class: 'csxphone' });
    ph.appendChild(h('div', { class: 'csxphead' }, [h('b', { text: T.name || '(chưa đặt tên)' }), h('small', { text: (KIND[T.kind] || '') + (T.docCode ? ' · ' + T.docCode : '') })]));
    var chips = h('div', { class: 'cschips' });
    if (D.trigger === 'moldchange') chips.appendChild(h('span', { class: 'cschip on open', text: 'Sau thay khuôn' }));
    else slots.forEach(function (s, i) { chips.appendChild(h('span', { class: 'cschip' + (i === 0 ? ' on open' : ''), text: (s.label || '…') + ' · ' + (s.due || '') })); });
    ph.appendChild(chips);
    var form = h('div', { class: 'csform' }), group = null;
    items.forEach(function (it) {
      if (it.group && it.group !== group) { group = it.group; form.appendChild(h('div', { class: 'csgroup', text: group })); }
      var card = h('div', { class: 'csitem' }), ctl = h('div', { class: 'csctl' });
      card.appendChild(h('div', { class: 'cstext' }, [h('span', { text: it.text }), it.std || it.method ? h('small', { text: [it.std, it.method].filter(Boolean).join(' · ') }) : null]));
      if (it.type === 'sym') (it.symbols || []).forEach(function (s) { ctl.appendChild(h('button', { type: 'button', class: 'cssym' + (s.abnormal ? ' abn' : ''), title: s.label, tabindex: -1 }, [h('b', { text: s.code || '?' })])); });
      else if (it.type === 'num') { ctl.appendChild(h('input', { type: 'text', readonly: true, tabindex: -1, style: 'width:110px', placeholder: it.min !== null && it.min !== undefined || it.max !== null && it.max !== undefined ? csFmtNum(it.min) + ' – ' + csFmtNum(it.max) : '' })); ctl.appendChild(h('span', { class: 'csunit', text: it.unit || '' })); }
      else ctl.appendChild(h('input', { type: 'text', readonly: true, tabindex: -1, style: 'min-width:160px;flex:1' }));
      card.appendChild(ctl);
      if (it.photo === 'always') card.appendChild(h('div', { class: 'csextra' }, [h('span', { class: 'btn danger', text: '📷 *' })]));
      form.appendChild(card);
    });
    if (!items.length) form.appendChild(h('div', { class: 'muted', text: 'Chưa có hạng mục.' }));
    ph.appendChild(form);
    ph.appendChild(h('div', { class: 'csxpfoot' }, [h('span', { class: 'btn', text: 'Tất cả OK' }), h('span', { class: 'btn primary', text: 'Lưu cột' })]));
    box.appendChild(ph);
    return;
  }
  var ND = 3, ns = Math.max(1, slots.length), t = h('table', { class: 'csgrid csxpaper' }), th1 = h('tr'), th2 = h('tr');
  th1.appendChild(h('th', { rowspan: 2, class: 'csfirst', text: 'Hạng mục' })); th1.appendChild(h('th', { rowspan: 2, text: 'Tiêu chuẩn' }));
  for (var d = 1; d <= ND; d++) th1.appendChild(h('th', { colspan: ns, class: 'csday', text: d }));
  th1.appendChild(h('th', { rowspan: 2, text: '…' }));
  for (var d2 = 1; d2 <= ND; d2++) (slots.length ? slots : [{ label: '' }]).forEach(function (s) { th2.appendChild(h('th', { class: 'csslot', text: s.label || '…' })); });
  t.appendChild(h('thead', null, [th1, th2]));
  var tb = h('tbody'), group = null, nc = ND * ns, legend = {};
  var cells = function (tr, txt) { for (var i = 0; i < nc; i++) tr.appendChild(h('td', { class: 'cscell', text: txt || '' })); tr.appendChild(h('td')); };
  items.forEach(function (it) {
    if (it.group && it.group !== group) { group = it.group; tb.appendChild(h('tr', { class: 'csgrp' }, h('td', { colspan: 3 + nc, text: group }))); }
    var std = it.std || (it.type === 'num' && (it.min !== null && it.min !== undefined || it.max !== null && it.max !== undefined) ? csFmtNum(it.min) + '–' + csFmtNum(it.max) + ' ' + (it.unit || '') : '');
    var tr = h('tr'); tr.appendChild(h('td', { class: 'csfirst', text: it.text })); tr.appendChild(h('td', { class: 'csxstd', text: std || '' })); cells(tr); tb.appendChild(tr);
    if (it.type === 'sym') (it.symbols || []).forEach(function (s) { if (s.code) legend[s.code] = s.label || s.code; });
  });
  [['Người điền'], ['Xác nhận']].forEach(function (x) { var tr = h('tr', { class: 'csxsig' }); tr.appendChild(h('td', { class: 'csfirst', text: x[0] })); tr.appendChild(h('td')); cells(tr); tb.appendChild(tr); });
  t.appendChild(tb);
  var tgt = T.kind === 'Mold' ? 'Khuôn đang lắp' : (T.targetList || []).length ? (T.kind === 'Machine' ? (T.targetList.length + ' máy') : T.targetList.join(', ')) : (T.kind === 'Machine' ? 'Tất cả máy' : KIND[T.kind]);
  var paper = h('div', { class: 'csxsheet' }, [
    h('div', { class: 'csxshead' }, [h('b', { text: T.name || '(chưa đặt tên)' }), h('span', { text: 'Mã tài liệu: ' + (T.docCode || '–') + ' · Đối tượng: ' + tgt + ' · Tháng …' })]),
    h('div', { class: 'csxscroll' }, t),
    h('div', { class: 'csxleg', text: Object.keys(legend).map(function (k) { return k + ' = ' + legend[k]; }).join('   ·   ') }),
    h('div', { class: 'csxsign' }, [h('span', { text: 'Người lập' }), h('span', { text: 'Kiểm tra' }), h('span', { text: 'Phê duyệt' })])]);
  box.appendChild(paper);
}

// ------------------------------------------------------------ Quản trị → Mẫu check sheet
function pageCheckSheetCfg(page) {
  var S = { list: [], machines: [] }, F = null;
  var KIND = { Machine: 'Máy', Mold: 'Khuôn', Line: 'Line', Other: 'Khác' }, ROLES = [['Supervisor', 'Tổ trưởng'], ['Engineer', 'Kỹ thuật'], ['Admin', 'Quản trị']];
  var cols = [
    { key: 'name', label: 'Tên mẫu' }, { key: 'docCode', label: 'Mã tài liệu' },
    { key: 'kind', label: 'Đối tượng', fmt: function (v, x) { return KIND[x.kind] + (x.targetList && x.targetList.length ? ' (' + x.targetList.length + ')' : ''); } },
    { key: 'slots', label: 'Cột', num: true, fmt: function (v, x) { return x.def ? x.def.slots.length : 0; } },
    { key: 'items', label: 'Hạng mục', num: true, fmt: function (v, x) { return x.def ? x.def.items.length : 0; } },
    { key: 'ver', label: 'Phiên bản', num: true }, { key: 'sheets', label: 'Phiếu', num: true },
    { key: 'active', label: 'Bật', fmt: function (v) { return v ? '✓' : '–'; }, cls: function (v) { return v ? 'good' : ''; } },
    { key: 'x', label: '', sort: false, fmt: function (v, x) { return h('span', { class: 'csrowbtns' }, [
      btn('Sửa', function () { edit(x); }), btn('Excel', function () { download(csxBook(x, S.machines), 'CheckSheet_' + csAscii(x.name || x.code || 'Mau') + '.xlsx'); }), btn('Sao chép', function () { api('POST', '/api/checksheet-admin/templates/' + x.id + '/copy').then(function () { toast('Đã sao chép (đang tắt).'); load(); }, fail); }),
      btn(x.active ? 'Tắt' : 'Bật', function () { api('POST', '/api/checksheet-admin/templates/' + x.id + '/active', { active: !x.active }).then(load, fail); }),
      x.sheets ? null : btn('Xóa', function () { if (confirmBox('Xóa mẫu "' + x.name + '"?')) api('DELETE', '/api/checksheet-admin/templates/' + x.id).then(load, fail); }, 'danger')]); } }];
  F = navSearchPage(page, { placeholder: 'Tìm tên mẫu, mã tài liệu, đối tượng…', unit: 'mẫu',
    tools: [btn('+ Thêm mẫu', function () { edit(null); }, 'primary'),
      btn('Tải form Excel', function () { download(csxBook(null, S.machines), 'Form_CheckSheet.xlsx'); }),
      btn('Tạo từ Excel', function () { csxPickFile(S.machines, function (r) { edit(null, r); }); }), btn('Tải lại', function () { load(); })],
    chips: ['Đang bật', 'Đang tắt', 'Có phiếu'],
    groups: function () { return [{ id: 'Machine', label: KIND.Machine, icon: 'building-factory-2' }, { id: 'Mold', label: KIND.Mold, icon: 'box' }, { id: 'Line', label: KIND.Line, icon: 'route' }, { id: 'Other', label: KIND.Other, icon: 'dots' }]; },
    groupOf: function (x) { return x.kind; },
    text: function (x) { return [x.name, x.docCode, x.code, KIND[x.kind], x.active ? 'đang bật' : 'đang tắt', x.sheets ? 'có phiếu' : ''].join(' '); },
    draw: function (rows, b) { b.appendChild(grid(rows, cols, { noSort: true, onRow: function (x) { edit(x); } })); } });
  function load() {
    api('GET', '/api/checksheet-admin/templates').then(function (r) { S.list = r.templates; S.machines = r.machines; draw(); }, fail);
  }
  function draw() { F.setRows(S.list); }

  function edit(t, imp) {
    if (imp && !imp.tpl) { toast(imp.errors.join(' '), true); return; }
    var T = t ? JSON.parse(JSON.stringify(t)) : { id: 0, name: '', docCode: '', kind: 'Machine', targetList: [], fillRole: 'Supervisor', confirmRole: 'Engineer', sort: 100, sheets: 0,
      def: { slots: [{ key: '', label: 'Ngày', due: '17:00', nextDay: false, grace: 60, openBefore: 120 }], items: [], notify: { onAbnormal: true, onLate: true } } };
    var ov, err = h('div', { class: 'err' }), body = h('div', { class: 'cseditor' }), pv = h('div', { class: 'csxpv' }), pvMode = 'paper', pvTimer = 0;
    var D = T.def; D.notify = D.notify || { onAbnormal: true, onLate: true };
    function close(force) {
      if (!force && dirty && !confirmBox('Đóng mà không lưu? Các thay đổi trên mẫu sẽ mất.')) return;
      ov.remove(); document.removeEventListener('keydown', onKey);
    }
    function onKey(e) { if (e.key !== 'Escape') return; var all = document.querySelectorAll('.overlay'); if (all[all.length - 1] === ov) close(); }   // Esc của hộp thoại con không đóng trình soạn
    document.addEventListener('keydown', onKey);
    function applyImport(r) {   // nạp file Excel vào trình soạn (chưa lưu)
      if (!r.tpl) { err.textContent = r.errors.join('\n'); return; }
      var x = r.tpl, errs = r.errors.slice();
      if (T.sheets && x.kind !== T.kind) { errs.push('Mẫu đã có phiếu nên giữ nguyên Đối tượng "' + csxLabel(CSX.KIND, T.kind) + '" (file ghi "' + csxLabel(CSX.KIND, x.kind) + '").'); x.targetList = T.targetList; x.kind = T.kind; }
      var oldTrig = D && D.trigger, onlyByKey = {};
      ((D && D.items) || []).forEach(function (it) { if (it.key && it.only) onlyByKey[it.key] = it.only; });
      if (oldTrig === 'weekly' && !x.def.trigger && x.kind === 'Machine') x.def.trigger = 'weekly';
      (x.def.items || []).forEach(function (it) { if (it.key && onlyByKey[it.key]) it.only = onlyByKey[it.key]; });
      ['name', 'docCode', 'kind', 'targetList', 'fillRole', 'confirmRole', 'sort'].forEach(function (k) { T[k] = x[k]; });
      T.def = D = x.def;
      err.textContent = errs.length ? 'Đã nạp file, cần sửa ' + errs.length + ' chỗ:\n• ' + errs.join('\n• ') : '';
      if (!errs.length) toast('Đã nạp file Excel – xem lại rồi bấm Lưu.');
      dirty = true; drawBody();
    }
    function schedPreview() { clearTimeout(pvTimer); pvTimer = setTimeout(function () { csxPreview(pv, T, pvMode); }, 120); }
    body.addEventListener('input', schedPreview); body.addEventListener('change', schedPreview);
    var dirty = !!imp, OPEN = new WeakSet(), BAD = new WeakMap(), badHead = {};
    body.addEventListener('input', function () { dirty = true; }); body.addEventListener('change', function () { dirty = true; });
    function fld(label, el, cls) { return h('label', { class: 'csfld' + (cls ? ' ' + cls : '') }, [h('span', { text: label }), el]); }
    function ibtn(icon, title, fn, cls) { var b = btn('', fn, 'ib ' + (cls || ''), icon); b.title = title; b.setAttribute('aria-label', title); return b; }
    /** dựng lại khung soạn, giữ vị trí cuộn; focusItem = hạng mục cần cuộn tới + đặt con trỏ */
    function redraw(focusItem, typeIn) {
      dirty = true;
      keepScroll(body, drawBody);
      if (focusItem) setTimeout(function () {
        var c = body.querySelector('.csie[data-i="' + D.items.indexOf(focusItem) + '"]'); if (!c) return;
        c.scrollIntoView({ block: typeIn ? 'center' : 'nearest', behavior: 'smooth' });
        if (typeIn) { var t = c.querySelector('.csietext'); if (t) t.focus({ preventScroll: true }); }    // chỉ khi thêm mới (↑↓ không bật bàn phím)
      }, 80);
    }
    function drawBody() {
      clear(body);
      // ---- thông tin chung (2 cột)
      var name = h('input', { type: 'text', value: T.name, maxlength: 120, placeholder: 'Ví dụ: Kiểm tra thiết bị hằng ngày', oninput: function (e) { T.name = e.target.value; } });
      var doc = h('input', { type: 'text', value: T.docCode || '', maxlength: 60, placeholder: 'Không bắt buộc', oninput: function (e) { T.docCode = e.target.value; } });
      var kind = sel([{ id: 'Machine', name: 'Máy' }, { id: 'Mold', name: 'Khuôn' }, { id: 'Line', name: 'Line' }, { id: 'Other', name: 'Khác' }], T.kind);
      kind.disabled = !!T.sheets; kind.title = T.sheets ? 'Mẫu đã có phiếu – không đổi được đối tượng' : '';
      kind.onchange = function () { T.kind = kind.value; T.targetList = []; if (T.kind !== 'Machine') D.trigger = ''; redraw(); };
      var rr = ROLES.map(function (x) { return { id: x[0], name: x[1] }; }), fr = sel(rr, T.fillRole), cr = sel(rr, T.confirmRole);
      fr.onchange = function () { T.fillRole = fr.value; }; cr.onchange = function () { T.confirmRole = cr.value; };
      var so = numInput('int', { value: T.sort }); so.oninput = function () { T.sort = so.value; };
      if (badHead.name) name.classList.add('bad');
      body.appendChild(h('h4', { class: 'cssec', text: '1. Thông tin chung' }));
      var hd = h('div', { class: 'cshdr' }, [fld('Tên mẫu *', name, 'wide'), fld('Mã tài liệu', doc), fld('Đối tượng', kind)]);
      if (T.kind === 'Machine') {
        var trgOpts = [{ id: '', name: 'Theo cột giờ / ca' }, { id: 'moldchange', name: 'Bắt buộc sau thay khuôn' }];
        if (D.trigger === 'weekly') trgOpts.push({ id: 'weekly', name: 'Kiểm tuần' });
        var trg = sel(trgOpts, D.trigger || ''); trg.onchange = function () { D.trigger = trg.value; redraw(); }; hd.appendChild(fld('Kiểu điền', trg));
      }
      hd.appendChild(fld('Vai trò điền', fr)); hd.appendChild(fld('Vai trò xác nhận', cr)); hd.appendChild(fld('Thứ tự trên danh sách', so));
      hd.appendChild(h('div', { class: 'csfld wide' }, [h('span', { text: 'Thông báo' }), h('div', { class: 'cschkrow' }, [
        h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: D.notify.onAbnormal, onchange: function (e) { D.notify.onAbnormal = e.target.checked; } }), ' Khi bất thường']),
        h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: D.notify.onLate, onchange: function (e) { D.notify.onLate = e.target.checked; } }), ' Khi quá hạn'])])]));
      body.appendChild(hd);
      if (T.kind === 'Machine') {
        var allM = !T.targetList.length;
        body.appendChild(h('div', { class: 'csfld wide' }, [h('span', { text: 'Máy áp dụng ' + (allM ? '(không tích = tất cả máy)' : '(' + T.targetList.length + ' máy)') }),
          h('div', { class: 'chks scroll' }, S.machines.map(function (m) {
            return h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: T.targetList.indexOf(m.id) >= 0, onchange: function (e) {
              var i = T.targetList.indexOf(m.id); if (e.target.checked && i < 0) T.targetList.push(m.id); if (!e.target.checked && i >= 0) T.targetList.splice(i, 1); } }), ' ' + m.label]); }))]));
      } else if (T.kind !== 'Mold') {
        var ta = h('textarea', { rows: 3, style: 'width:100%;font:inherit', placeholder: 'Mỗi dòng một đối tượng (ví dụ Line 1, Line 2)', oninput: function (e) { T.targetList = e.target.value.split(/\r?\n/).map(function (x) { return x.trim(); }).filter(Boolean); } });
        ta.value = (T.targetList || []).join('\n'); body.appendChild(h('div', { class: 'csfld wide' }, [h('span', { text: 'Danh sách đối tượng' }), ta]));
      }
      // ---- cột
      if (D.trigger === 'moldchange') {
        body.appendChild(h('h4', { class: 'cssec', text: '2. Cột' }));
        body.appendChild(h('div', { class: 'hint', text: 'Kiểu "Bắt buộc sau thay khuôn": phiếu mở khi lắp khuôn, không theo giờ – giữ 1 cột.' }));
      } else body.appendChild(h('h4', { class: 'cssec', text: '2. Cột (ngày / ca / khung giờ) – ' + D.slots.length + ' cột' }));
      var sb = h('div', { class: 'csslots' });
      D.slots.forEach(function (s, i) {
        var lb = h('input', { type: 'text', value: s.label, maxlength: 40, placeholder: 'Ngày / Ca 1 / 9h', oninput: function (e) { s.label = e.target.value; } });
        var du = h('input', { type: 'time', value: s.due, onchange: function (e) { s.due = e.target.value; } });
        var nx = h('input', { type: 'checkbox', checked: s.nextDay, onchange: function (e) { s.nextDay = e.target.checked; } });
        var gr = numInput('int', { value: s.grace }); gr.oninput = function () { s.grace = Number(gr.value || 0); };
        var ob = numInput('int', { value: s.openBefore }); ob.oninput = function () { s.openBefore = Number(ob.value || 0); };
        var e = BAD.get(s); if (e) (e.f === 'due' ? du : lb).classList.add('bad');
        sb.appendChild(h('div', { class: 'csslotrow' + (e ? ' bad' : ''), 'data-s': i }, [h('b', { class: 'csno', text: (i + 1) + '.' }), fld('Tên cột *', lb), fld('Giờ hạn *', du),
          fld('Cho trễ (phút)', gr, 'sm'), fld('Mở trước (phút)', ob, 'sm'), h('label', { class: 'chk csnext' }, [nx, ' Sang ngày sau']),
          h('span', { class: 'csiebtns' }, [ibtn('arrow-up', 'Lên', function () { move(D.slots, i, -1); }), ibtn('arrow-down', 'Xuống', function () { move(D.slots, i, 1); }),
            ibtn('trash', 'Xóa cột', function () { if (D.slots.length < 2) { toast('Mẫu cần ít nhất 1 cột.', true); return; } D.slots.splice(i, 1); redraw(); }, 'danger')])]));
      });
      body.appendChild(sb);
      if (D.trigger !== 'moldchange') body.appendChild(h('div', { class: 'csbtnrow' }, [btn('Thêm cột', function () { D.slots.push({ key: '', label: '', due: '12:00', nextDay: false, grace: 60, openBefore: 120 }); redraw(); }, '', 'plus'),
        btn('Mẫu nhanh: 1 lần / ngày', function () { slotPreset('day'); }), btn('Mẫu nhanh: theo ca', function () { slotPreset('shift'); })]));
      // ---- hạng mục
      body.appendChild(h('h4', { class: 'cssec', text: '3. Hạng mục kiểm tra – ' + D.items.length + ' mục' }));
      var il = h('div', { class: 'csitems' });
      D.items.forEach(function (it, i) { il.appendChild(itemEditor(it, i)); });
      if (!D.items.length) il.appendChild(h('div', { class: 'empty', text: 'Chưa có hạng mục – bấm "Thêm hạng mục" hoặc "Dán nhiều dòng".' }));
      body.appendChild(il);
      body.appendChild(h('div', { class: 'csbtnrow' }, [btn('Thêm hạng mục', function () { var x = newItem(''); D.items.push(x); redraw(x, true); }, 'primary', 'plus'),
        btn('Dán nhiều dòng', pasteMany, '', 'list-check')]));
      schedPreview();
    }
    /** Cột mẫu nhanh: 'day' = 1 cột 17:00; 'shift' = mỗi ca trong Danh mục → Ca (hạn = giờ hết ca, mở từ đầu ca). */
    function slotPreset(k) {
      if (D.slots.some(function (x) { return x.key; }) && T.sheets && !confirmBox('Mẫu đã có phiếu – thay toàn bộ cột? (phiếu cũ vẫn giữ theo phiên bản cũ)')) return;
      if (k === 'day') D.slots = [{ key: '', label: 'Ngày', due: '17:00', nextDay: false, grace: 60, openBefore: 600 }];
      else {
        var sh = (state.lookups.shifts || []); if (!sh.length) { toast('Chưa có ca trong Danh mục → Ca.', true); return; }
        var m = function (t) { return +t.slice(0, 2) * 60 + +t.slice(3, 5); };
        D.slots = sh.map(function (x) { var len = (m(x.e) - m(x.s) + 1440) % 1440 || 1440; return { key: '', label: x.name, due: x.e, nextDay: m(x.e) <= m(x.s), grace: 60, openBefore: Math.min(1440, len) }; });
      }
      redraw();
    }
    function newItem(text) { var last = D.items[D.items.length - 1]; return { key: '', group: last ? last.group : '', text: text, std: '', method: '', type: 'sym', symbols: last && last.type === 'sym' ? JSON.parse(JSON.stringify(last.symbols)) : presetOkNg(), unit: '', min: null, max: null, photo: 'none', note: 'abnormal', optional: false }; }
    function presetOkNg() { return [{ code: 'O', label: 'OK', abnormal: false }, { code: 'X', label: 'NG', abnormal: true }]; }
    function presetOxdi() { return [{ code: 'O', label: 'OK', abnormal: false }, { code: 'Δ', label: 'Chú ý', abnormal: false }, { code: 'X', label: 'Hỏng', abnormal: true }, { code: 'I', label: 'Máy dừng', abnormal: false }]; }
    function symKind(it) { var c = (it.symbols || []).map(function (x) { return x.code + (x.abnormal ? '!' : ''); }).join(' '); return c === 'O X!' ? 'ox' : c === 'O Δ X! I' ? 'oxdi' : 'custom'; }
    function move(arr, i, d) { var j = i + d; if (j < 0 || j >= arr.length) return; var t = arr[i]; arr[i] = arr[j]; arr[j] = t; redraw(arr === D.items ? arr[j] : null); }
    function pasteMany() {
      dialog('Dán nhiều hạng mục', [{ name: 'txt', label: 'Mỗi dòng một hạng mục (chép từ Excel / Word). Số thứ tự đầu dòng tự bỏ.', type: 'json' }], function (v) {
        var add = v.txt.split(/\r?\n/).map(function (x) { return x.trim(); }).filter(Boolean), first = null;
        add.forEach(function (x) { var it = newItem(x.replace(/^\d+[\.\)]\s*/, '')); if (!first) first = it; D.items.push(it); });
        redraw(first); if (add.length) toast('Đã thêm ' + add.length + ' hạng mục.'); }, { okText: 'Thêm' });
    }
    function itemEditor(it, i) {
      var e = BAD.get(it), c = h('div', { class: 'csie' + (e ? ' bad' : ''), 'data-i': i });
      function inp(v, ph, fn, ml, cls) { return h('input', { type: 'text', value: v || '', placeholder: ph, class: cls || '', maxlength: ml || 300, oninput: function (ev) { fn(ev.target.value); } }); }
      var txt = inp(it.text, 'Nội dung kiểm tra *', function (v) { it.text = v; }, 300, 'csietext' + (e && e.f === 'text' ? ' bad' : ''));
      c.appendChild(h('div', { class: 'csiehead' }, [h('b', { class: 'csno', text: (i + 1) + '.' }), txt, h('span', { class: 'csiebtns' }, [
        ibtn('arrow-up', 'Lên', function () { move(D.items, i, -1); }), ibtn('arrow-down', 'Xuống', function () { move(D.items, i, 1); }),
        ibtn('copy', 'Nhân bản', function () { var x = JSON.parse(JSON.stringify(it)); x.key = ''; D.items.splice(i + 1, 0, x); redraw(x, true); }),
        ibtn('trash', 'Xóa hạng mục', function () { if (it.text && !confirmBox('Xóa hạng mục "' + it.text + '"?')) return; D.items.splice(i, 1); redraw(); }, 'danger')])]));
      if (e) c.appendChild(h('div', { class: 'csieerr', text: e.m }));
      // kết quả: 3 nút chọn kiểu + cấu hình ngay bên cạnh
      var res = h('div', { class: 'csieline' });
      var seg = h('span', { class: 'csseg' }, [['sym', 'Ký hiệu'], ['num', 'Số đo'], ['text', 'Văn bản']].map(function (x) {
        return h('button', { type: 'button', class: it.type === x[0] ? 'on' : '', text: x[1], onclick: function () {
          if (it.type === x[0]) return; it.type = x[0]; if (it.type === 'sym' && !(it.symbols && it.symbols.length)) it.symbols = presetOkNg(); redraw(); } }); }));
      res.appendChild(seg);
      if (it.type === 'sym') {
        var sk = symKind(it), ps = sel([{ id: 'ox', name: 'O / X (OK / NG)' }, { id: 'oxdi', name: 'O Δ X I (OK / Chú ý / Hỏng / Máy dừng)' }, { id: 'custom', name: 'Tùy chỉnh…' }], sk);
        ps.onchange = function () { if (ps.value === 'ox') it.symbols = presetOkNg(); else if (ps.value === 'oxdi') it.symbols = presetOxdi(); else OPEN.add(it.symbols || (it.symbols = [])); redraw(); };
        res.appendChild(ps);
      } else if (it.type === 'num') {
        var mn = numInput('num', { value: it.min === null || it.min === undefined ? '' : it.min, placeholder: 'Từ', class: e && e.f === 'min' ? 'bad' : '' }),
          mx = numInput('num', { value: it.max === null || it.max === undefined ? '' : it.max, placeholder: 'Đến', class: e && e.f === 'min' ? 'bad' : '' });
        mn.oninput = function () { it.min = mn.value === '' ? null : Number(mn.value.replace(',', '.')); }; mx.oninput = function () { it.max = mx.value === '' ? null : Number(mx.value.replace(',', '.')); };
        res.appendChild(h('span', { class: 'csrange' }, [mn, h('span', { text: '–' }), mx, inp(it.unit, 'Đơn vị', function (v) { it.unit = v; }, 12, 'csunitin')]));
      } else res.appendChild(h('span', { class: 'hint', text: 'Người điền ghi chữ tự do' }));
      c.appendChild(res);
      if (it.type === 'sym' && (symKind(it) === 'custom' || OPEN.has(it.symbols))) {
        var sl = h('div', { class: 'cssyms' });
        (it.symbols || []).forEach(function (s, k) {
          sl.appendChild(h('span', { class: 'cssymed' }, [inp(s.code, 'Mã', function (v) { s.code = v; }, 4, 'cssymcode'), inp(s.label, 'Tên (OK, NG…)', function (v) { s.label = v; }, 30),
            h('label', { class: 'chk' }, [h('input', { type: 'checkbox', checked: s.abnormal, onchange: function (ev) { s.abnormal = ev.target.checked; } }), ' Bất thường']),
            ibtn('x', 'Bỏ ký hiệu', function () { it.symbols.splice(k, 1); redraw(); })]));
        });
        if ((it.symbols || []).length < 8) sl.appendChild(btn('Ký hiệu', function () { it.symbols.push({ code: '', label: '', abnormal: false }); redraw(); }, '', 'plus'));
        c.appendChild(sl);
      }
      // chi tiết (gập): nhóm, tiêu chuẩn, phương pháp, ảnh, ghi chú, bắt buộc
      var PH = { none: '', always: 'ảnh luôn cần', abnormal: 'ảnh khi bất thường' }, NO = { none: '', abnormal: 'ghi chú khi bất thường' };
      var sum = [it.group && 'Nhóm: ' + it.group, it.std && 'TC: ' + it.std, PH[it.photo], NO[it.note], it.optional && 'không bắt buộc'].filter(Boolean).join(' · ');
      var open = OPEN.has(it);
      c.appendChild(h('button', { type: 'button', class: 'csmore', onclick: function () { if (open) OPEN.delete(it); else OPEN.add(it); redraw(); } },
        [tiIcon(open ? 'chevron-down' : 'chevron-right'), h('span', { text: 'Chi tiết' }), h('small', { text: sum || 'nhóm, tiêu chuẩn, ảnh, ghi chú…' })]));
      if (open) {
        var photo = sel([{ id: 'none', name: 'Không cần' }, { id: 'always', name: 'Luôn cần' }, { id: 'abnormal', name: 'Khi bất thường' }], it.photo); photo.onchange = function () { it.photo = photo.value; };
        var note = sel([{ id: 'none', name: 'Không cần' }, { id: 'abnormal', name: 'Bắt buộc khi bất thường' }], it.note); note.onchange = function () { it.note = note.value; };
        c.appendChild(h('div', { class: 'csiedet' }, [fld('Nhóm', inp(it.group, 'Ví dụ: An toàn', function (v) { it.group = v; }, 60)),
          fld('Tiêu chuẩn', inp(it.std, 'Ví dụ: Không rò rỉ', function (v) { it.std = v; })), fld('Phương pháp', inp(it.method, 'Ví dụ: Nhìn, bấm thử', function (v) { it.method = v; }, 100)),
          fld('Ảnh', photo), fld('Ghi chú', note),
          h('label', { class: 'chk csopt' }, [h('input', { type: 'checkbox', checked: it.optional, onchange: function (ev) { it.optional = ev.target.checked; } }), ' Không bắt buộc điền'])]));
      }
      return c;
    }
    /** Kiểm tra trước khi lưu – giống máy chủ; trả danh sách lỗi và đánh dấu ô / hạng mục / cột sai. */
    function validate() {
      var errs = []; BAD = new WeakMap(); badHead = {};
      if (!String(T.name || '').trim()) { badHead.name = 1; errs.push({ m: 'Chưa nhập tên mẫu.', go: '.cshdr' }); }
      if (T.kind !== 'Machine' && T.kind !== 'Mold' && !(T.targetList || []).length) errs.push({ m: 'Chưa nhập danh sách đối tượng.', go: '.cshdr' });
      var labels = {};
      D.slots.forEach(function (sl, i) {
        var m = !String(sl.label || '').trim() ? 'Cột ' + (i + 1) + ' chưa có tên.' : labels[sl.label.trim().toLowerCase()] ? 'Tên cột "' + sl.label + '" bị trùng.' : !/^\d\d:\d\d$/.test(sl.due || '') ? 'Cột "' + sl.label + '" chưa có giờ hạn.' : null;
        if (m) { BAD.set(sl, { m: m, f: /giờ/.test(m) ? 'due' : 'label' }); errs.push({ m: m, go: '.csslotrow[data-s="' + i + '"]' }); }
        if (sl.label) labels[sl.label.trim().toLowerCase()] = 1;
      });
      if (!D.items.length) errs.push({ m: 'Mẫu cần ít nhất 1 hạng mục.', go: '.csitems' });
      D.items.forEach(function (it, i) {
        var n = 'Hạng mục ' + (i + 1), m = null, f = '';
        if (!String(it.text || '').trim()) { m = n + ': chưa nhập nội dung kiểm tra.'; f = 'text'; }
        else if (it.type === 'sym') {
          var codes = {}, bad = (it.symbols || []).length < 1 ? 'chưa có ký hiệu' : null;
          (it.symbols || []).forEach(function (x) { var c2 = String(x.code || '').trim(); if (!c2) bad = 'có ký hiệu để trống mã'; else if (codes[c2]) bad = 'ký hiệu "' + c2 + '" bị trùng'; codes[c2] = 1; });
          if (bad) { m = n + ' "' + it.text + '": ' + bad + '.'; f = 'sym'; OPEN.add(it.symbols); }
        } else if (it.type === 'num' && it.min !== null && it.max !== null && it.min !== undefined && it.max !== undefined && (isNaN(it.min) || isNaN(it.max) || it.min > it.max)) {
          m = n + ' "' + it.text + '": giới hạn "Từ" phải nhỏ hơn hoặc bằng "Đến".'; f = 'min'; }
        if (m) { BAD.set(it, { m: m, f: f }); errs.push({ m: m, go: '.csie[data-i="' + i + '"]' }); }
      });
      return errs;
    }
    function showErrs(errs) {
      clear(err); if (!errs.length) return;
      err.appendChild(h('b', { text: 'Cần sửa ' + errs.length + ' chỗ (bấm để tới):' }));
      errs.slice(0, 12).forEach(function (x) { err.appendChild(h('a', { href: '#', class: 'cserrlink', text: '• ' + x.m, onclick: function (ev) { ev.preventDefault(); setMode('ed'); var t = body.querySelector(x.go); if (t) t.scrollIntoView({ block: 'center', behavior: 'smooth' }); } })); });
      setMode('ed'); setTimeout(function () { var t0 = body.querySelector(errs[0].go); if (t0) t0.scrollIntoView({ block: 'center', behavior: 'smooth' }); }, 120);   // sau khi keepScroll trả vị trí
    }
    var wrap = h('div', { class: 'body csedwrap mode-ed' });
    var tabs = h('div', { class: 'csxtabs' }), modes = h('div', { class: 'csxmodes' });
    function tabBtns(el, list, cur, fn) {
      clear(el); list.forEach(function (x) { el.appendChild(h('button', { type: 'button', class: 'btn' + (x[0] === cur ? ' primary' : ''), text: x[1], onclick: function () { fn(x[0]); } })); });
    }
    function setPv(m) { pvMode = m; tabBtns(tabs, [['paper', 'Tờ giấy'], ['phone', 'Điện thoại']], m, setPv); csxPreview(pv, T, m); }
    function setMode(m) { wrap.className = 'body csedwrap mode-' + m; tabBtns(modes, [['ed', 'Soạn'], ['pv', 'Xem trước']], m, setMode); }
    wrap.appendChild(body); wrap.appendChild(h('div', { class: 'csprev' }, [tabs, pv]));
    setPv('paper'); setMode('ed');
    drawBody();
    if (imp) applyImport(imp);
    var xbar = h('div', { class: 'csxbar' }, [
      btn('Tải Excel', function () { download(csxBook(T, S.machines), 'CheckSheet_' + csAscii(T.name || 'Mau') + '.xlsx'); }),
      btn('Nạp từ Excel', function () { csxPickFile(S.machines, applyImport); }), modes]);
    var okBtn = btn('Lưu (phiên bản mới)', function () {
      if (okBtn.disabled) return;
      var errs = validate(); keepScroll(body, drawBody);          // kiểm tra trước khi gửi, đánh dấu chỗ sai (26/11/2026)
      if (errs.length) { showErrs(errs); return; }
      err.textContent = ''; okBtn.disabled = true;                // bấm 2 lần: không tạo 2 mẫu / 2 phiên bản (24/11/2026)
      var b = { id: T.id, name: T.name, docCode: T.docCode, kind: T.kind, targetList: T.targetList, fillRole: T.fillRole, confirmRole: T.confirmRole, sort: T.sort, def: D };
      api('POST', '/api/checksheet-admin/templates', b).then(function (r) { toast(r.newVersion === false ? 'Không có thay đổi nội dung mẫu.' : 'Đã lưu.'); close(true); load(); }, function (e) { okBtn.disabled = false; err.textContent = e.message; });
    }, 'primary');
    var dlg = h('div', { class: 'dialog wide csdlg' }, [h('h3', { text: T.id ? 'Sửa mẫu: ' + T.name : 'Thêm mẫu check sheet' }), xbar, wrap, err, h('div', { class: 'foot' }, [btn('Hủy', function () { close(); }), okBtn])]);
    ov = h('div', { class: 'overlay' }, dlg); document.body.appendChild(ov);
  }
  load();
}
