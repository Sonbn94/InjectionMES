// Kịch bản mẫu cho ThuTay.mjs: Tổng quan xưởng ở 3 cỡ màn hình – đo tràn ô, cuộn ngang, chiều cao thẻ, chụp ảnh.
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/VD_TongQuan.mjs
export default async function ({ go, ev, shot, size, log, DO_TRAN }) {
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#overview', 7000);
    log(w + 'x' + h, await ev(DO_TRAN), await shot('tongquan_' + w));
  }
}
