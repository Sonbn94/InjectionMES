// Kịch bản: tạo tem QR cho mọi khuôn rồi đọc lại bằng jsQR – nội dung đọc phải đúng mã tài sản (02/12/2026).
export default async function ({ go, ev, log, errors }) {
  await go('#catalog', 6000);
  log(await ev(`(async function(){
    var meta = await api('GET', '/api/catalog/mold'), jsQR = await loadJsQR(), sai = [], ok = 0;
    meta.rows.forEach(function (r) {
      var v = r.AssetCode; if (!v) return;
      var lab = machineLabel(v, 'x', 6, ''), x = lab.getContext('2d').getImageData(0, 0, lab.width, lab.height);
      var d = jsQR(x.data, lab.width, lab.height);
      if (d && d.data === v) ok++; else sai.push(v + ' -> ' + (d ? d.data : 'khong doc duoc'));
    });
    return JSON.stringify({ dung: ok, sai: sai.length, vd: sai.slice(0, 10) });
  })()`));
  log('loi JS', JSON.stringify(errors()));
}
