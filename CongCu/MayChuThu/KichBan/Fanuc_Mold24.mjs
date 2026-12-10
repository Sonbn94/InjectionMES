// Kịch bản: màn hình FANUC ở Tra cứu thông số → Giá trị hiện tại – nhiệt thực "H.tại", khối "1 CHU KÌ", bảng shot cột MOLD24 (gói 2026-12-10f_mold24_ten_sumi).
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/Fanuc_Mold24.mjs <thư mục ảnh>
export default async function ({ go, ev, shot, size, log, DO_TRAN }) {
  const bam = t => ev(`(() => { const b = [...document.querySelectorAll('button')].find(x => x.textContent.replace(/\\s+/g, ' ').trim().startsWith(${JSON.stringify(t)})); if (b) b.click(); return !!b; })()`);
  const cho = ms => new Promise(r => setTimeout(r, ms));
  const doc = `(() => {
    const k = [...document.querySelectorAll('.fside .fkv')].map(x => x.textContent.replace(/\\s+/g, ' ').trim());
    const th = [...document.querySelectorAll('.fshots th')].map(x => x.textContent.trim());
    const r1 = [...(document.querySelector('.fshots tbody tr') || { children: [] }).children].map(x => x.textContent.trim());
    return JSON.stringify({ k, th, r1 });
  })()`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#lookup?machine=3', 7000);
    log('tab ' + w, await bam('Giá trị hiện tại')); await cho(5000);
    log('phun ' + w, await ev(doc), await ev(DO_TRAN), await shot('fanuc_phun_' + w));
    log('nhiet ' + w, await bam('NHIỆT ĐỘ')); await cho(1500);
    log('hTai ' + w, await ev(`[...document.querySelectorAll('.fgrid')].map(g => g.textContent.replace(/\\s+/g, ' ')).find(t => t.includes('H.tại')) || 'KHONG THAY'`),
      await ev(DO_TRAN), await shot('fanuc_nhiet_' + w));
  }
}
