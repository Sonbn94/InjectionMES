// Kịch bản: Báo lỗi → hồ sơ Agent "Chờ đồng ý cài" → hộp xem có khối Đề xuất sửa + nút Đồng ý cài / Từ chối đề xuất (15/12/2026).
// Cần trước: 1 dòng BugReport Status='ChoCai' có FixPlan trên MES_THU.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/BaoLoi_DeXuatSua.mjs <thu_muc_anh>
export default async function ({ go, ev, shot, size, sleep, log, DO_TRAN }) {
  const mo = `(() => { const tr = [...document.querySelectorAll('tbody tr')].find(r => /Chờ đồng ý cài/.test(r.innerText)); if (!tr) return 'khong co dong ChoCai';
    const b = [...tr.querySelectorAll('button')].find(x => /Xử lý/.test(x.textContent)); b.click(); return 'mo'; })()`;
  const doc = `JSON.stringify((() => { const d = document.querySelector('.overlay .dialog'); if (!d) return { hop: false };
    const fp = d.querySelector('.fixplan'), r = d.getBoundingClientRect();
    return { hop: true, fixplan: !!fp, fpCao: fp ? Math.round(fp.getBoundingClientRect().height) : 0, fpCuonNgang: fp ? fp.scrollWidth > fp.clientWidth + 1 : null,
      nut: [...d.querySelectorAll('.foot button')].map(b => b.textContent.trim()), hopRong: Math.round(r.width), vuotManHinh: r.right > innerWidth + 1 }; })())`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#bugs', 4000);
    await ev("document.querySelector('.tabs [data-id=hist]').click()"); await sleep(2500);
    log(w + ' mo hop', await ev(mo)); await sleep(1200);
    log(w + ' hop de xuat', await ev(doc), await ev(DO_TRAN), await shot('baoloi_dexuat_' + w));
  }
}
