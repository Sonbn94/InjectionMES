// Kịch bản chung: chụp 1 trang ở máy tính + điện thoại. Trang lấy từ biến môi trường TRANG (vd "#syscfg"), tên ảnh TEN.
// Chạy (PowerShell): $env:TRANG='#syscfg'; $env:TEN='syscfg'; node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/XemTrang.mjs <thu_muc_anh>
export default async function ({ go, ev, shot, size, log, DO_TRAN }) {
  const trang = process.env.TRANG || '#overview', ten = process.env.TEN || 'trang';
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go(trang, 6000);
    log(w, await ev(DO_TRAN), await shot(ten + '_' + w));
  }
}
