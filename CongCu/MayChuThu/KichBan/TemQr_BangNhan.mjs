// Kịch bản: tem QR băng nhãn 36 mm (iPrint&Label) – tạo tem cho mọi khuôn + máy, đọc lại bằng jsQR, đo kích thước; lưu 3 ảnh mẫu (02/12/2026).
import fs from 'node:fs';
import path from 'node:path';
export default async function ({ go, ev, log, errors }) {
  await go('#catalog', 6000);
  const kq = JSON.parse(await ev(`(async function(){
    var jsQR = await loadJsQR(), out = { tong: 0, dung: 0, sai: [], loi: [], rongMax: 0, cao: {}, mau: [] };
    var ds = [['mold', function (r) { return r.AssetCode; }, function (r) { return [r.Model, r.Item].filter(Boolean).join(' / ') + (r.MoldNo ? ' #' + r.MoldNo : ''); }, function (r) { return String(r.ProductName || '').split('|')[0].trim(); }],
              ['machine', function (r) { return r.Code; }, function (r) { return r.Name; }, function () { return ''; }]];
    for (var k = 0; k < ds.length; k++) {
      var d = ds[k], meta = await api('GET', '/api/catalog/' + d[0]);
      meta.rows.forEach(function (r) {
        var v = d[1](r); if (!v) return; out.tong++;
        try {
          var c = tapeLabel(v, d[2](r), d[3](r)), x = c.getContext('2d').getImageData(0, 0, c.width, c.height), q = jsQR(x.data, c.width, c.height);
          if (q && q.data === v) out.dung++; else out.sai.push(v);
          out.rongMax = Math.max(out.rongMax, c.width); out.cao[c.height] = (out.cao[c.height] || 0) + 1;
          if (out.mau.length < 3 && (out.mau.length === 0 || d[0] === 'machine' && out.mau.length === 1 || out.mau.length === 2 && String(d[3](r)).length > 20)) out.mau.push(c.toDataURL('image/png'));
        } catch (e) { out.loi.push(v + ': ' + (e && e.message || e)); }
      });
    }
    out.sai = out.sai.slice(0, 10); out.loi = out.loi.slice(0, 10);
    return JSON.stringify(out);
  })()`));
  const dir = path.join(process.env.TEMP, 'cc_temqr');
  fs.mkdirSync(dir, { recursive: true });
  kq.mau.forEach((u, i) => fs.writeFileSync(path.join(dir, 'tem_mau_' + (i + 1) + '.png'), Buffer.from(u.split(',')[1], 'base64')));
  const so = kq.mau.length; delete kq.mau;
  log(JSON.stringify(kq), 'anh mau:', so);
  // dialog: mặc định "Máy in nhãn" ở cỡ điện thoại
  log('shareTape co:', await ev(`typeof tapeLabel === 'function'`));
  log('loi JS', JSON.stringify(errors()));
}
