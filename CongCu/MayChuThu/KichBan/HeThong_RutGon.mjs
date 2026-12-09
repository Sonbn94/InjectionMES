// Kịch bản thử ThuTay.mjs cho trang Cài đặt hệ thống (#syscfg) sau khi rút gọn:
// kiểm tra tắt/bật Nâng cao, tìm kiếm 'srvCpu' khi tắt Nâng cao, dòng gộp >= 2 .syssub, không tràn ngang ở 1366 & 375, không bấm Lưu.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/HeThong_RutGon.mjs
export default async function ({ go, ev, shot, size, sleep, log, errors, DO_TRAN }) {
  const countVis = `[...document.querySelectorAll('.sysitem')].filter(e => getComputedStyle(e).display !== 'none').length`;

  await size(1366, 768, false);
  await go('#syscfg', 7000);
  await ev(`localStorage.removeItem('mes.sysAdv')`);
  await go('#syscfg', 7000);

  const visOff = await ev(countVis);
  const maxSubs = await ev(`Math.max(0, ...[...document.querySelectorAll('.sysitem')].map(e => e.querySelectorAll('.syssub').length))`);
  if (maxSubs < 2) throw new Error('Không tìm thấy dòng gộp có >= 2 .syssub (max=' + maxSubs + ')');

  const tran1366 = JSON.parse(await ev(DO_TRAN));
  if (tran1366.cuonNgang) throw new Error('Cuộn ngang ở 1366px');
  await shot('syscfg_1366_thuong');

  await ev(`[...document.querySelectorAll('.sysbar button')].find(b => b.textContent.trim().startsWith('Nâng cao')).click()`);
  await sleep(300);
  const visOn = await ev(countVis);
  if (visOn <= visOff) throw new Error('Bật Nâng cao không tăng số dòng: ' + visOff + ' -> ' + visOn);

  // Tắt lại Nâng cao rồi tìm 'srvCpu'
  await ev(`[...document.querySelectorAll('.sysbar button')].find(b => b.textContent.trim().startsWith('Nâng cao')).click()`);
  await sleep(300);
  await ev(`(() => { const q = document.querySelector('.sysbar input[type="search"]'); q.value = 'srvCpu'; q.dispatchEvent(new Event('input', { bubbles: true })); })()`);
  await sleep(300);
  const visSearch = await ev(countVis);
  if (visSearch < 1) throw new Error('Tìm srvCpu khi tắt Nâng cao không ra dòng nào: ' + visSearch);

  await ev(`(() => { const q = document.querySelector('.sysbar input[type="search"]'); q.value = ''; q.dispatchEvent(new Event('input', { bubbles: true })); })()`);
  await sleep(200);

  await size(375, 812, true);
  await sleep(400);
  const tran375 = JSON.parse(await ev(DO_TRAN));
  if (tran375.cuonNgang) throw new Error('Cuộn ngang ở 375px');
  await shot('syscfg_375');

  const jsErrs = errors();
  if (jsErrs.length) throw new Error('Có lỗi JS: ' + JSON.stringify(jsErrs));
  log('OK', { visOff, visOn, visSearch, maxSubs, cuon1366: tran1366.cuonNgang, cuon375: tran375.cuonNgang });
}
