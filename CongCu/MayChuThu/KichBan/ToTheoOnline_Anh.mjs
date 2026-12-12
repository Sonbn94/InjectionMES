// Chụp ảnh các chỗ giao diện đã sửa (gói 2026-12-08k_to_theo_online) – khoanh đỏ cột "Tổ", ô lọc tổ, dòng "Ca hiện tại".
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/ToTheoOnline_Anh.mjs <thư mục ảnh>
export default async function ({ go, ev, shot, size, log }) {
  const mark = `(() => {
    let n = 0;
    document.querySelectorAll('th').forEach(th => { if (th.textContent.trim() === 'Tổ') { th.style.outline = '3px solid #e11d48'; th.style.outlineOffset = '-3px'; n++; } });
    document.querySelectorAll('select').forEach(s => { if ([...s.options].some(o => /Tất cả tổ/.test(o.textContent))) { s.style.outline = '3px solid #e11d48'; n++; } });
    document.querySelectorAll('.bar').forEach(b => { if (/Ca hiện tại/.test(b.textContent)) { b.style.outline = '3px solid #e11d48'; n++; } });
    return n;
  })()`;
  const pages = [
    ['#oee', 'oee'],
    ['#downtime', 'dt_nhap'],
    ['#downtime?tab=shift', 'dt_chuagan'],
    ['#downtime?tab=log', 'dt_nhatky'],
    ['#analysis?tab=stop', 'phantich_dung'],
    ['#catalog?tab=crewroster', 'lich_chuyen_ca'],
  ];
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    for (const [hash, name] of pages) {
      await go(hash, 7000);
      log(name + ' ' + w, 'danh dau: ' + await ev(mark), await shot(name + '_' + w));
    }
  }
}
