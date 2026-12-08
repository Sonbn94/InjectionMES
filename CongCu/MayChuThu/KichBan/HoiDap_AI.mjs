// Kịch bản cho ThuTay.mjs: kiểm tra nút nổi & khung Hỏi Trợ lý AI ở 1366×768, 768×1024 và 375×812.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/HoiDap_AI.mjs
export default async function ({ go, ev, shot, size, log, sleep, errors }) {
  const wait = sleep || ((ms) => new Promise((r) => setTimeout(r, ms)));

  await size(1366, 768, false);
  await go('#overview', 7000);
  await wait(800);

  // Đóng hộp nhắc bật thông báo nếu xuất hiện
  await ev('(' + (() => {
    const b = Array.from(document.querySelectorAll('.overlay .dialog .foot button')).find((x) => x.textContent.trim() === 'Để sau');
    if (b) b.click();
    return true;
  }).toString() + ')()');

  const stepFab = await ev('(' + (() => {
    const fab = document.querySelector('.aichat-fab');
    const r = fab ? fab.getBoundingClientRect() : null;
    return { ok: !!(fab && r && r.width > 0 && r.height > 0), rect: r ? { x: r.left, y: r.top, w: r.width, h: r.height } : null };
  }).toString() + ')()');

  const stepOpen = await ev('(' + (() => {
    const fab = document.querySelector('.aichat-fab');
    if (!fab) return { ok: false, err: 'missing_fab' };
    fab.click();
    const p = document.querySelector('.aichat-panel.open');
    return { ok: !!p };
  }).toString() + ')()');
  await wait(800);

  await ev('(' + (() => {
    const ta = document.querySelector('.aichat-panel.open .aichat-in');
    const btn = document.querySelector('.aichat-panel.open .aichat-send');
    if (!ta || !btn) return false;
    ta.value = 'OEE ca hôm nay thế nào?';
    btn.click();
    return true;
  }).toString() + ')()');
  await wait(600);

  const stepAsk = await ev('(' + (() => {
    const users = Array.from(document.querySelectorAll('.aichat-msg.user .aichat-bubble')).map((x) => x.textContent.trim());
    const bots = Array.from(document.querySelectorAll('.aichat-msg.bot .aichat-bubble')).map((x) => ({
      text: x.textContent.trim(),
      waiting: x.classList.contains('wait')
    }));
    const lastBot = bots[bots.length - 1] || null;
    const hasQ = users.some((t) => t.indexOf('OEE ca hôm nay thế nào?') >= 0);
    const hasWaitOrAns = !!lastBot && (lastBot.waiting || lastBot.text.length > 0);
    return { ok: hasQ && hasWaitOrAns, hasQ, lastBot };
  }).toString() + ')()');

  await go('#oee', 5000);
  await wait(400);
  const stepPersist = await ev('(' + (() => ({
    ok: !!document.querySelector('.aichat-panel.open'),
    hash: location.hash
  })).toString() + ')()');

  const viewports = {};
  for (const [w, h, mob] of [[1366, 768, false], [768, 1024, false], [375, 812, true]]) {
    await size(w, h, mob);
    await wait(350);
    const png = await shot('aichat_' + w);
    const meas = await ev('(' + (() => {
      const sw = document.documentElement.scrollWidth;
      const iw = window.innerWidth;
      const p = document.querySelector('.aichat-panel.open');
      const pr = p ? p.getBoundingClientRect() : null;
      const fab = document.querySelector('.aichat-fab');
      const fr = fab ? fab.getBoundingClientRect() : null;
      const bn = document.querySelector('.bottomnav');
      const br = bn ? bn.getBoundingClientRect() : null;
      const fabAboveNav = !br || !br.height || !fr || fr.bottom <= br.top + 2;
      const panelFits = !!(pr && pr.right <= iw + 1 && pr.left >= -1);
      return { ok: sw <= iw && panelFits && fabAboveNav, scrollWidth: sw, innerWidth: iw, panelFits, fabAboveNav };
    }).toString() + ')()');
    viewports[w + 'x' + h] = { meas, png };
  }

  log('HoiDap_AI', {
    stepFab,
    stepOpen,
    stepAsk,
    stepPersist,
    viewports,
    jsErrors: typeof errors === 'function' ? errors() : (errors || [])
  });
}
