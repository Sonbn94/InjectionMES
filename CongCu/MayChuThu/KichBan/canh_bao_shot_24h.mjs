// Kịch bản: quy tắc thông báo MOLD_DAY (Khuôn sắp vượt shot chưa chụp) & MOLD_NIGHT_SOON (Sắp đến giờ chốt shot ca đêm) – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  await size(1366, 768, false);
  await go('#notify', 4000);

  const targets = [
    { ten: 'Khuôn sắp vượt shot chưa chụp', tag: 'mold_day', rx: '90' },
    { ten: 'Sắp đến giờ chốt shot ca đêm', tag: 'mold_night_soon', rx: '60' }
  ];

  const rowsInfo = await ev(`JSON.stringify(${JSON.stringify(targets)}.map(function(t){
    var tr = [...document.querySelectorAll('table.grid tbody tr')].find(r => r.textContent.indexOf(t.ten) >= 0);
    if (!tr) return { ten: t.ten, thayDong: false };
    var cells = [...tr.querySelectorAll('td')].map(td => td.textContent.trim());
    return {
      thayDong: true,
      ten: cells[0] || '',
      nguong: cells[2] || '',
      dungNguong: new RegExp(t.rx).test(cells[2] || ''),
      viDu: cells[7] || ''
    };
  }))`);
  log('notify_rows', rowsInfo, await shot('notify_mold_rules_list'));

  for (const t of targets) {
    const opened = await ev(`(function(){
      var tr = [...document.querySelectorAll('table.grid tbody tr')].find(r => r.textContent.indexOf(${JSON.stringify(t.ten)}) >= 0);
      if (!tr) return false;
      var b = tr.querySelector('button');
      if (b) { b.click(); return true; }
      tr.click();
      return true;
    })()`);
    await sleep(500);

    const dlgInfo = await ev(`JSON.stringify((function(){
      var dlg = document.querySelector('.overlay .dialog');
      if (!dlg) return { moHop: false };
      var h3 = dlg.querySelector('h3');
      var pv = dlg.querySelector('.notipv');
      var inp = dlg.querySelector('.body input[type="text"], .body input:not([type])');
      var pvTxt = pv ? pv.innerText.replace(/\\s+/g, ' ').trim() : '';
      return {
        moHop: true,
        tieuDe: h3 ? h3.textContent.trim() : '',
        xemTruoc: pvTxt,
        coInput: !!inp
      };
    })())`);
    log('notify_edit_' + t.tag, 'opened=' + opened, dlgInfo, await shot('notify_' + t.tag + '_edit'));

    await ev(`(function(){
      var b = [...document.querySelectorAll('.overlay .dialog .foot button')].find(x => x.textContent.trim() === 'Hủy');
      if (b) b.click();
    })()`);
    await sleep(300);
  }

  log('loi JS', JSON.stringify(errors()));
}
