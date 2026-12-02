// Kịch bản cho ThuTay.mjs: kiểm tra hộp nhắc bật thông báo 1 chạm trên #overview ở 1366×768 và 375×812.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/ThongBao_NhacBat.mjs
export default async function ({ go, ev, shot, size, log, ...extra }) {
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#overview', 7000);
    await ev('(' + (() => {
      try { localStorage.removeItem('mes.pushNudgeUntil'); } catch (e) {}
      setTimeout(() => location.reload(), 50);
      return true;
    }).toString() + ')()');
    await wait(3500);
    const step1 = await ev('(' + (() => {
      const h3 = document.querySelector('.overlay .dialog h3');
      const title = h3 ? h3.textContent.trim() : null;
      return { ok: !!title && title.indexOf('Bật thông báo MES') >= 0, hasOverlay: !!document.querySelector('.overlay'), title };
    }).toString() + ')()');
    const png = await shot('nhac_' + w);
    const step2 = await ev('(' + (() => {
      const now = Date.now();
      const b = Array.from(document.querySelectorAll('.overlay .dialog .foot button')).find((x) => x.textContent.trim() === 'Để sau');
      if (!b) return { ok: false, err: 'missing_btn_de_sau' };
      b.click();
      let until = 0;
      try { until = Number(localStorage['mes.pushNudgeUntil'] || 0); } catch (e) {}
      const closed = !document.querySelector('.overlay');
      return { ok: closed && until > now, closed, until, now };
    }).toString() + ')()');
    await ev('(' + (() => { setTimeout(() => location.reload(), 50); return true; }).toString() + ')()');
    await wait(3500);
    const step3 = await ev('(' + (() => {
      const hasOverlay = !!document.querySelector('.overlay');
      return { ok: !hasOverlay, hasOverlay };
    }).toString() + ')()');
    log(w + 'x' + h, { step1, png, step2, step3, jsErrors: extra.errors || [] });
  }
}
