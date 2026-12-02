// Kịch bản: Tiến độ → Phân tích sản xuất (tab Tiến độ), Ghép khuôn → Danh mục, bỏ Danh sách KHSX (02/12/2026).
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const doc = `JSON.stringify({
    hash: location.hash,
    tabs: [...document.querySelectorAll('.tabs button')].filter(b => b.offsetParent).map(b => b.textContent.trim() + (b.classList.contains('on') ? '*' : '')).join(','),
    menuTienDo: [...document.querySelectorAll('nav a, nav button, .menu a')].some(a => /Tiến độ sản xuất/.test(a.textContent)),
    cot: [...document.querySelectorAll('thead th')].filter(t => t.offsetParent).map(t => t.innerText.trim()).slice(0, 12).join('|'),
    dong: [...document.querySelectorAll('tbody tr')].filter(r => r.offsetParent && r.innerText.trim()).length,
    thanhLoc: !!(document.querySelector('.anabar') && document.querySelector('.anabar').offsetParent),
    trangCuonNgang: document.scrollingElement.scrollWidth > innerWidth })`;
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#analysis?tab=prog', 6000);
    log(w, 'prog', await ev(doc), await shot('tiendo_' + w));
    await go('#catalog?tab=planmatch', 6000);
    log(w, 'ghep', await ev(doc), await shot('ghep_' + w));
  }
  await size(1366, 768, false);
  await go('#progress', 6000);
  log('chuyen #progress', await ev(doc));
  await ev(`[...document.querySelectorAll('.anatabs button')].find(b => b.textContent.trim() === 'Lỗi đúc').click()`); await sleep(3000);
  log('sang Loi duc', await ev(doc));
  await ev(`[...document.querySelectorAll('.anatabs button')].find(b => b.textContent.trim() === 'Tiến độ').click()`); await sleep(3000);
  log('lai Tien do', await ev(doc));
  await go('#catalog?tab=planmatch', 5000);
  await ev(`[...document.querySelectorAll('.tabs button')].find(b => b.textContent.trim() === 'Khuôn').click()`); await sleep(3000);
  log('catalog sang Khuon', await ev(doc));
  log('loi JS', JSON.stringify(errors()));
}
