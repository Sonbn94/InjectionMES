// Kịch bản: cột / lọc Tổ ở OEE, nhật ký dừng máy, dòng "Ca hiện tại" ở Lịch chuyển ca (gói 2026-12-08k_to_theo_online).
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/ToTheoOnline.mjs <thư mục ảnh>
export default async function ({ go, ev, shot, size, log, DO_TRAN }) {
  const coTo = `(() => { const th = [...document.querySelectorAll('th')].map(x => x.textContent.trim()); const sel = [...document.querySelectorAll('select')].some(s => [...s.options].some(o => /Tất cả tổ/.test(o.textContent))); return { cotTo: th.filter(t => t === 'Tổ').length, chonTo: sel }; })()`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#oee', 7000);
    log('oee ' + w, JSON.stringify(await ev(coTo)), await ev(DO_TRAN), await shot('oee_' + w));
    await go('#downtime?tab=log', 7000);
    log('dtlog ' + w, JSON.stringify(await ev(coTo)), await shot('dtlog_' + w));
    await go('#catalog?tab=crewroster', 6000);
    log('lich ' + w, await ev(`(() => { const b = [...document.querySelectorAll('.bar')].find(x => /Ca hiện tại/.test(x.textContent)); return b ? b.textContent : 'KHONG THAY'; })()`), await shot('lich_' + w));
  }
}
