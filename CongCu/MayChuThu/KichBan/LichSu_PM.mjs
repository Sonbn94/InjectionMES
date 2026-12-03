// Kịch bản: Shot khuôn → tab "🔧 Lịch sử PM" (#moldshot?tab=pm), kiểm tra tab đang chọn, bảng/empty, không cuộn ngang, API pmlog.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/LichSu_PM.mjs <thu_muc_anh>
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const measure = `JSON.stringify({
    tabDangChon: [...document.querySelectorAll('.tabs button.on')].map(b => b.textContent.trim()).includes('🔧 Lịch sử PM'),
    oTim: [...document.querySelectorAll('input[type=search]')].filter(i => i.offsetParent).length,
    bangHien: [...document.querySelectorAll('table.grid, .empty')].some(e => e.offsetParent !== null),
    cot: [...document.querySelectorAll('thead th')].filter(t => t.offsetParent).map(t => t.innerText.trim()).join('|'),
    dong: [...document.querySelectorAll('tbody tr')].filter(r => r.offsetParent && r.innerText.trim()).length,
    trangCuonNgang: document.scrollingElement.scrollWidth > innerWidth
  })`;
  const waitGrid = async () => {
    for (let i = 0; i < 20; i++) {
      const ok = await ev(`[...document.querySelectorAll('table.grid, .empty')].some(e => e.offsetParent !== null)`);
      if (ok) return;
      await sleep(300);
    }
  };
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#moldshot?tab=pm', 5000);
    await waitGrid();
    log(w, 'lich su PM', await ev(measure), await shot('lichsupm_' + w));
  }
  const apiRes = await ev(`(async function(){
    const r = await fetch('/api/moldshot/pmlog?days=365');
    const j = await r.json();
    return JSON.stringify({ status: r.status, hasRows: Array.isArray(j.rows), count: j.rows ? j.rows.length : -1 });
  })()`);
  log('api pmlog:', apiRes);
  log('loi JS', JSON.stringify(errors()));
}
