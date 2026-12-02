// Kịch bản cho ThuTay.mjs: thu thập computed style màu sắc của mọi trang và tab ra <thu_muc_ra>/mau.json.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/MauDump.mjs <thu_muc_ra>
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const TRANG = [
  '#overview', '#lookup', '#changes', '#cond', '#alarms', '#oee', '#shothour',
  '#analysis', '#downtime', '#molds', '#moldshot', '#checksheet', '#shotreport',
  '#rejects', '#catalog', '#comm', '#syshome', '#users', '#backup', '#upload',
  '#menucfg', '#vpn', '#syscfg', '#checksheetcfg', '#bugs', '#install', '#guide'
];

const THU_THAP_JS = `(function () {
  var PROPS = [
    'color', 'background-color',
    'border-top-color', 'border-right-color', 'border-bottom-color', 'border-left-color',
    'outline-color', 'box-shadow', 'fill', 'stroke',
    'text-decoration-color', 'background-image'
  ];
  var BORDER_W = {
    'border-top-color': 'border-top-width',
    'border-right-color': 'border-right-width',
    'border-bottom-color': 'border-bottom-width',
    'border-left-color': 'border-left-width'
  };
  var BORDER_S = {
    'border-top-color': 'border-top-style',
    'border-right-color': 'border-right-style',
    'border-bottom-color': 'border-bottom-style',
    'border-left-color': 'border-left-style'
  };

  var tbodyCache = new WeakMap();
  function isRowOverLimit(el) {
    var tr = el.closest('tbody > tr');
    if (!tr || !tr.parentElement || tr.parentElement.tagName !== 'TBODY') return false;
    var tbody = tr.parentElement;
    var map = tbodyCache.get(tbody);
    if (!map) {
      map = new WeakMap();
      var rows = tbody.children;
      for (var i = 0; i < rows.length; i++) map.set(rows[i], i);
      tbodyCache.set(tbody, map);
    }
    var idx = map.get(tr);
    return typeof idx === 'number' && idx >= 30;
  }

  function cssPath(el) {
    var parts = [];
    var cur = el;
    while (cur && cur !== document.body && cur.nodeType === 1 && parts.length < 12) {
      var tag = cur.tagName.toLowerCase();
      var cls = '';
      if (cur.classList && cur.classList.length) {
        var arr = [];
        for (var i = 0; i < cur.classList.length; i++) {
          if (cur.classList[i]) arr.push(cur.classList[i]);
        }
        if (arr.length) cls = '.' + arr.join('.');
      }
      var nth = 1;
      var prev = cur.previousElementSibling;
      while (prev) {
        if (prev.tagName === cur.tagName) nth++;
        prev = prev.previousElementSibling;
      }
      parts.unshift(tag + cls + ':nth-of-type(' + nth + ')');
      cur = cur.parentElement;
    }
    return parts.join(' > ');
  }

  function pickColors(cs, isSvg, isPseudo) {
    var out = {};
    for (var i = 0; i < PROPS.length; i++) {
      var p = PROPS[i];
      if ((p === 'fill' || p === 'stroke') && !isSvg && !isPseudo) continue;
      var v = cs.getPropertyValue(p);
      if (!v || v === 'none') continue;
      if (p === 'background-color' && (v === 'rgba(0, 0, 0, 0)' || v === 'transparent')) continue;
      if (BORDER_W[p]) {
        var bw = cs.getPropertyValue(BORDER_W[p]);
        var bs = cs.getPropertyValue(BORDER_S[p]);
        if (bw === '0px' || bs === 'none' || v === 'rgba(0, 0, 0, 0)') continue;
      }
      if (p === 'outline-color') {
        var ow = cs.getPropertyValue('outline-width');
        var os = cs.getPropertyValue('outline-style');
        if (ow === '0px' || os === 'none' || v === 'rgba(0, 0, 0, 0)') continue;
      }
      out[p] = v;
    }
    return out;
  }

  var result = {};
  var count = 0;
  var all = document.querySelectorAll('body *');
  for (var i = 0; i < all.length; i++) {
    if (count >= 4000) break;
    var el = all[i];
    if (el.closest('.fanuc, .sumi')) continue;
    if (isRowOverLimit(el)) continue;

    var cs = getComputedStyle(el);
    if (cs.display === 'none') continue;
    var rect = el.getBoundingClientRect();
    if (rect.width === 0 && rect.height === 0) continue;

    var key = cssPath(el);
    if (!key) continue;

    var isSvg = typeof SVGElement !== 'undefined' && el instanceof SVGElement;
    var props = pickColors(cs, isSvg, false);
    if (Object.keys(props).length > 0) {
      result[key] = props;
      count++;
    }

    var pseudos = ['::before', '::after'];
    for (var j = 0; j < pseudos.length && count < 4000; j++) {
      var pcs = getComputedStyle(el, pseudos[j]);
      var content = pcs.getPropertyValue('content');
      if (content && content !== 'none' && content !== 'normal') {
        var pProps = pickColors(pcs, false, true);
        if (Object.keys(pProps).length > 0) {
          result[key + pseudos[j]] = pProps;
          count++;
        }
      }
    }
  }
  return { count: count, data: result };
})()`;

const LAY_TABS_JS = `(function () {
  var btns = document.querySelectorAll('.tabs button, .tabs [role="tab"], .tabs .tab, .tabs a');
  var out = [];
  for (var i = 0; i < btns.length && out.length < 8; i++) {
    var b = btns[i];
    var cs = getComputedStyle(b);
    if (cs.display === 'none') continue;
    var r = b.getBoundingClientRect();
    if (r.width === 0 && r.height === 0) continue;
    out.push({ idx: i, text: (b.textContent || '').trim().replace(/\\s+/g, ' ') || ('tab' + (i + 1)) });
  }
  return out;
})()`;

export default async function ({ go, ev, size, sleep, log }) {
  const outDir = process.argv[3] || os.tmpdir();
  fs.mkdirSync(outDir, { recursive: true });

  await size(1366, 768, false);

  const ketQua = {};
  let soTrang = 0;
  let tongPhanTu = 0;

  for (const hash of TRANG) {
    try {
      await go(hash, 6000);
      const curHash = await ev(`(location.hash || '').split('?')[0]`);
      if (curHash && curHash !== hash && hash !== '#overview') {
        log('Bo qua (chuyen huong):', hash, '->', curHash);
        continue;
      }

      const mainDump = await ev(THU_THAP_JS);
      if (!mainDump || mainDump.count === 0) {
        log('Bo qua (trong/khong co quyen):', hash);
        continue;
      }

      ketQua[hash] = mainDump.data;
      soTrang++;
      tongPhanTu += mainDump.count;
      log(hash, mainDump.count, 'phan tu');

      const tabs = await ev(LAY_TABS_JS);
      const daDungTen = new Map();
      for (const tab of tabs) {
        const demTen = (daDungTen.get(tab.text) || 0) + 1;
        daDungTen.set(tab.text, demTen);
        const tenTab = demTen > 1 ? `${tab.text}#${demTen}` : tab.text;
        const pageKey = `${hash}|${tenTab}`;

        const clicked = await ev(`(function () {
          var btns = document.querySelectorAll('.tabs button, .tabs [role="tab"], .tabs .tab, .tabs a');
          var b = btns[${tab.idx}];
          if (!b) return false;
          b.click();
          return true;
        })()`);
        if (!clicked) continue;

        await sleep(1500);
        const tabDump = await ev(THU_THAP_JS);
        if (tabDump && tabDump.count > 0) {
          ketQua[pageKey] = tabDump.data;
          soTrang++;
          tongPhanTu += tabDump.count;
          log(' ', pageKey, tabDump.count, 'phan tu');
        }
      }
    } catch (e) {
      log('Bo qua loi trang', hash + ':', e.message);
    }
  }

  const outFile = path.join(outDir, 'mau.json');
  fs.writeFileSync(outFile, JSON.stringify(ketQua), 'utf8');
  log(`Hoan tat: ${soTrang} trang/tab, ${tongPhanTu} phan tu -> ${outFile}`);
}
