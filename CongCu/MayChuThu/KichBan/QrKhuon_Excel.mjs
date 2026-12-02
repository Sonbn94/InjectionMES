// Kịch bản: thử tạo ảnh tem QR cho mọi khuôn như khi xuất Excel Danh mục → Khuôn (02/12/2026) – tìm khuôn bị lỗi ảnh.
export default async function ({ go, ev, sleep, log, errors }) {
  await go('#catalog', 6000);
  const kq = await ev(`(async function(){
    var meta = await api('GET', '/api/catalog/mold'), loi = [];
    meta.rows.forEach(function (r) {
      var v = r.AssetCode; if (!v) { loi.push({ id: r.MoldId, ly: 'khong co AssetCode' }); return; }
      try { var lab = machineLabel(v, [r.Model, r.Item].filter(Boolean).join(' / ') + (r.MoldNo ? ' #' + r.MoldNo : ''), 4, String(r.ProductName || '').split('|')[0].trim()); canvasPng(lab); }
      catch (e) { loi.push({ id: r.MoldId, asset: v, bytes: new TextEncoder().encode(String(v)).length, ly: String(e && e.message || e) }); }
    });
    return JSON.stringify({ tong: meta.rows.length, loi: loi.length, chiTiet: loi.slice(0, 40) });
  })()`);
  log(kq);
  log('loi JS', JSON.stringify(errors()));
}
