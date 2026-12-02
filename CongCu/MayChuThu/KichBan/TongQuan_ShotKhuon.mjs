// Kịch bản cho ThuTay.mjs: kiểm tra cảnh báo "khuôn chưa cập nhật shot" trên #overview ở 3 cỡ màn hình.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/TongQuan_ShotKhuon.mjs
export default async function ({ go, ev, shot, size, log, DO_TRAN, ...extra }) {
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#overview', 7000);
    const check = await ev('(' + (() => {
      if (typeof window.__drawNeedRead !== 'function') return { ok: false, err: 'missing __drawNeedRead' };
      const tiles = Array.from(document.querySelectorAll('.tiles .tile[data-mid]'));
      const pick = (i, fbId, fbCode) => {
        const t = tiles[i];
        return t ? { id: Number(t.getAttribute('data-mid')) || fbId, code: (t.querySelector('.code') && t.querySelector('.code').textContent.trim()) || fbCode } : { id: fbId, code: fbCode };
      };
      const m0 = pick(0, 1, 'T01'), m1 = pick(1, 2, 'T02'), m2 = pick(2, 3, 'T03');
      window.__drawNeedRead([
        { moldId: 901, machineId: m0.id, machine: m0.code, name: 'SM-F971U / BRACKET_CTC PLATE SUB #13', kind: 'shot', shots: 18288, limit: 4000, pct: 457, fromAt: '08:00 02/12', night: true },
        { moldId: 902, machineId: m1.id, machine: m1.code, name: 'A56 / COVER REAR #2', kind: 'shot', shots: 3800, limit: 4000, pct: 95, fromAt: '10:30 02/12' },
        { moldId: 903, machineId: m2.id, machine: m2.code, name: 'S25 / HOUSING SUB #4', kind: 'night', shots: null, limit: null, pct: null, fromAt: null }
      ]);
      const flags = Array.from(document.querySelectorAll('.tiles .tile .msflag'));
      const flagOut = flags.filter((f) => {
        const t = f.closest('.tile');
        if (!t) return true;
        const fr = f.getBoundingClientRect(), tr = t.getBoundingClientRect();
        return fr.width <= 0 || fr.left < tr.left - 1 || fr.right > tr.right + 1 || fr.top < tr.top - 1 || fr.bottom > tr.bottom + 1;
      }).length;
      const nrBox = Array.from(document.querySelectorAll('.summary .sbox.xbox')).find((b) => {
        const t = b.querySelector('.t');
        return t && t.textContent.trim() === 'Chưa chụp shot';
      });
      const nrBoxCount = nrBox && nrBox.querySelector('.v') ? nrBox.querySelector('.v').textContent.trim() : null;
      const flagTiles = tiles.filter((t) => t.querySelector('.msflag'));
      const plainTiles = tiles.filter((t) => !t.querySelector('.msflag'));
      const heightSame = flagTiles.every((ft) => {
        const fr = ft.getBoundingClientRect();
        const peer = plainTiles.find((pt) => Math.abs(pt.getBoundingClientRect().top - fr.top) < 2);
        return !peer || Math.abs(peer.getBoundingClientRect().height - fr.height) <= 1;
      });
      const boxes = Array.from(document.querySelectorAll('.summary .sbox')).filter((b) => {
        const r = b.getBoundingClientRect();
        return r.width > 0 && r.height > 0;
      });
      const b0r = boxes[0] ? boxes[0].getBoundingClientRect() : null;
      const boxSame = !b0r || boxes.every((b) => {
        const r = b.getBoundingClientRect();
        return Math.abs(r.width - b0r.width) <= 1 && Math.abs(r.height - b0r.height) <= 1;
      });
      return {
        ok: true,
        nrBoxCount,
        boxSame,
        flags: flags.length,
        flagOut,
        heightSame,
        scrollW: document.documentElement.scrollWidth,
        clientW: document.documentElement.clientWidth,
        horizOverflow: document.documentElement.scrollWidth > document.documentElement.clientWidth
      };
    }).toString() + ')()');
    const tran = await ev(DO_TRAN);
    const png = await shot('tq_shot_' + w);
    log(w + 'x' + h, { check, tran, png, jsErrors: extra.errors || [] });
  }
}
