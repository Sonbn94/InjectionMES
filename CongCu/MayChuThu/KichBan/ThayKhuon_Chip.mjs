// Kịch bản: Thay khuôn → Lịch sử thay khuôn – bấm từng chip, đếm dòng + kiểm cột Thao tác / Thời gian khớp chip.
export default async function ({ go, ev, sleep, log, errors }) {
  await go('#molds', 5000);
  await ev(`[...document.querySelectorAll('button')].find(x => x.textContent.trim().endsWith('Lịch sử thay khuôn')).click()`); await sleep(4000);
  const dem = `JSON.stringify((function(){ var rs=[...document.querySelectorAll('tbody tr')].filter(r=>r.offsetParent&&r.innerText.trim());
    return { dong: rs.length, thaoTac: [...new Set(rs.map(r=>r.cells[1]&&r.cells[1].innerText.trim()))].slice(0,4), dangLap: rs.filter(r=>/đang lắp/.test(r.innerText)).length,
      nutXoa: rs.filter(r=>r.querySelector('button')).length }; })())`;
  log('tat ca', await ev(dem));
  for (const c of ['Lắp khuôn', 'Tháo khuôn', 'Đang lắp']) {
    await ev(`[...document.querySelectorAll('.syshchip')].find(b => b.textContent === '${c}').click()`); await sleep(1000);
    log(c, await ev(dem));
    await ev(`[...document.querySelectorAll('.syshchip')].find(b => b.textContent === '${c}').click()`); await sleep(800);
  }
  log('loi JS', JSON.stringify(errors()));
}
