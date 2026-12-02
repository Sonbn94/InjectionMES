// Kịch bản: quy tắc thông báo MOLD_DAY (Khuôn vượt shot / 24 giờ) – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  await size(1366, 768, false);
  await go('#notify', 4000);
  const rowInfo = await ev(`JSON.stringify((function(){
    var tr = [...document.querySelectorAll('table.grid tbody tr')].find(r => r.textContent.indexOf('Khuôn vượt shot / 24 giờ') >= 0);
    if (!tr) return { thayDong: false };
    var cells = [...tr.querySelectorAll('td')].map(td => td.textContent.trim());
    return {
      thayDong: true,
      ten: cells[0] || '',
      nguong: cells[2] || '',
      co4000: /4[.,]?000/.test(cells[2] || ''),
      viDu: cells[7] || ''
    };
  })())`);
  log('notify_row', rowInfo, await shot('notify_mold_day_list'));

  const opened = await ev(`(function(){
    var tr = [...document.querySelectorAll('table.grid tbody tr')].find(r => r.textContent.indexOf('Khuôn vượt shot / 24 giờ') >= 0);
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
      daThayBien: pvTxt.indexOf('{') < 0 && pvTxt.indexOf('4.250') >= 0 && pvTxt.indexOf('4.000') >= 0,
      coInput: !!inp
    };
  })())`);
  log('notify_edit', 'opened=' + opened, dlgInfo, await shot('notify_mold_day_edit'));

  await ev(`(function(){
    var b = [...document.querySelectorAll('.overlay .dialog .foot button')].find(x => x.textContent.trim() === 'Hủy');
    if (b) b.click();
  })()`);
  log('loi JS', JSON.stringify(errors()));
}
