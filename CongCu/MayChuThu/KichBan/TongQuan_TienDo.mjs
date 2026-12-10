// Kịch bản thử ThuTay.mjs: thẻ chia đôi "Tiến độ ca | PO tuần" trên Tổng quan (10/12/2026).
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/TongQuan_TienDo.mjs
export default async function ({ go, ev, shot, size, log, DO_TRAN }) {
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#overview', 7000);
    const r = await ev(`(function () {
      var d = document.querySelectorAll('.sbox.dual');
      var halves = d.length ? d[0].querySelectorAll('.half') : [];
      var t = [], v = [];
      for (var i = 0; i < halves.length; i++) {
        var te = halves[i].querySelector('.t'), ve = halves[i].querySelector('.v');
        t.push(te ? te.textContent : ''); v.push(ve ? ve.textContent : '');
      }
      var s = document.querySelector('.summary');
      var db = d.length ? d[0].getBoundingClientRect() : null;
      var sb = s ? s.getBoundingClientRect() : null;
      var de = document.documentElement;
      return {
        dual: d.length, halves: halves.length, t: t, v: v,
        okNhan: t[0] === 'Ca' && t[1] === 'PO tuần',
        okV: v.length === 2 && v[0] !== '' && v[1] !== '',
        cuonNgang: de.scrollWidth > de.clientWidth + 1,
        rongThe: db ? Math.round(db.width) : null, rongSummary: sb ? Math.round(sb.width) : null,
        gon: !!(db && sb && db.width <= sb.width + 1)
      };
    })()`);
    const ok = r && r.dual === 1 && r.halves === 2 && r.okNhan && r.okV && !r.cuonNgang && r.gon;
    log(w + 'x' + h, ok ? 'DAT' : 'LOI', JSON.stringify(r), await ev(DO_TRAN), await shot('tiendo_' + w));
  }
}
