// Kịch bản: Lý do dừng → tab Lịch sử nhập (khung navSearchPage: tìm kiếm + chip Nhập tay / Tự động + nhóm trái theo lý do).
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/LyDoDung_LichSu.mjs <thu_muc_anh>
export default async function ({ go, ev, shot, size, sleep, log, DO_TRAN }) {
  const doc = `JSON.stringify({ tim: (document.querySelector('input[type=search]') || {}).value,
    chipOn: [...document.querySelectorAll('.syshchip.on')].map(b => b.textContent).join(','),
    nhom: [...document.querySelectorAll('.sysnav button, .sysnav a, .sysgroups button')].map(b => b.innerText.replace(/\\s+/g,' ')).slice(0, 6),
    dong: [...document.querySelectorAll('tbody tr')].filter(r => r.innerText.trim()).length,
    tuDong: [...document.querySelectorAll('tbody tr')].filter(r => /Tự động/.test(r.innerText)).length })`;
  const bam = t => `[...document.querySelectorAll('.syshchip')].find(b => b.textContent === '${t}').click()`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#downtime?tab=log', 6000);
    log(w + ' mac dinh', await ev(doc), await ev(DO_TRAN), await shot('lichsu_' + w + '_macdinh'));
    await ev(bam('Nhập tay')); await sleep(1200);
    log(w + ' bo chip (tat ca)', await ev(doc), await shot('lichsu_' + w + '_tatca'));
    await ev(bam('Tự động')); await sleep(1200);
    log(w + ' chip Tu dong', await ev(doc));
  }
}
