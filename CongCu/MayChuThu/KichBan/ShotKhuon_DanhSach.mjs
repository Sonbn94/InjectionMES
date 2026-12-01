// Kịch bản: Shot khuôn → tab Danh sách (khung chip). 3 cỡ màn hình, bấm chip, link Tổng quan ?only=wait|warn.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const moTab = `(function(){ var b=[...document.querySelectorAll('button')].find(x=>x.textContent.trim().endsWith('Danh sách')); if(b){b.click(); return b.textContent.trim();} return 'khong thay'; })()`;
  const doc = `JSON.stringify({
    tabs: [...document.querySelectorAll('.tabs button, .etabs button, button')].map(b=>b.textContent.trim()).filter(t=>/Danh sách|Lịch sử|Nhập liệu/.test(t)).slice(0,4),
    oTim: [...document.querySelectorAll('input[type=search]')].filter(i => i.offsetParent).map(i=>i.value),
    chip: [...document.querySelectorAll('.syshchip')].filter(b => b.offsetParent).map(b => b.textContent + (b.classList.contains('on') ? '*' : '')).join(','),
    nhom: [...document.querySelectorAll('.sysnav button, .sysnav a')].filter(b => b.offsetParent).slice(0, 4).map(b => b.innerText.replace(/\\s+/g,' ')),
    cot: [...document.querySelectorAll('thead th')].filter(t => t.offsetParent).map(t => t.innerText.trim()).join('|'),
    dong: [...document.querySelectorAll('tbody tr, .mline')].filter(r => r.offsetParent && r.innerText.trim()).length,
    bangCuonNgang: [...document.querySelectorAll('table')].filter(t => t.offsetParent).some(t => { var p = t.parentElement; return p.scrollWidth > p.clientWidth + 2; }),
    trangCuonNgang: document.scrollingElement.scrollWidth > innerWidth })`;
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#moldshot', 5000);
    log(w, 'tab', await ev(moTab)); await sleep(4000);
    log(w, await ev(doc), await shot('dsshot_' + w));
  }
  await size(1366, 768, false);
  await go('#moldshot', 5000); await ev(moTab); await sleep(4000);
  for (const c of ['Quá hạn BD', 'Sắp đến hạn', 'Chờ nhập số', 'Chờ xác nhận', 'Đang lắp', 'Chưa có QR']) {
    const ok = await ev(`(function(){ var b=[...document.querySelectorAll('.syshchip')].find(b => b.textContent === '${c}'); if(!b) return false; b.click(); return true; })()`); await sleep(700);
    log('chip ' + c, ok, await ev(`[...document.querySelectorAll('tbody tr')].filter(r=>r.offsetParent&&r.innerText.trim()).length`));
    if (ok) { await ev(`[...document.querySelectorAll('.syshchip')].find(b => b.textContent === '${c}').click()`); await sleep(500); }
  }
  for (const o of ['wait', 'warn']) {
    await go('#moldshot?only=' + o, 7000);
    log('link only=' + o, await ev(doc));
  }
  log('loi JS', JSON.stringify(errors()));
}
