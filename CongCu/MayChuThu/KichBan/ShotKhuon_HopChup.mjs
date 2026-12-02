// Kịch bản: hộp Đọc kiểm tra bộ đếm / Ghi PM khuôn – nút chụp to lên đầu, bỏ tự focus ô số (02/12/2026).
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  await size(375, 812, true);
  await go('#moldshot', 4000);

  await ev(`(function(){
    var b = [...document.querySelectorAll('.overlay .dialog button, button')].find(x => x.textContent.trim() === 'Để sau');
    if (b) b.click();
  })()`);
  await sleep(300);

  await ev(`(function(){
    var b = [...document.querySelectorAll('.tabs button')].find(x => x.textContent.indexOf('Danh sách') >= 0);
    if (b) b.click();
  })()`);
  await sleep(500);

  const openedDetail = await ev(`(function(){
    var tr = [...document.querySelectorAll('table.grid tbody tr')].find(r => r.textContent.indexOf('không có bộ đếm') < 0);
    if (!tr) return false;
    tr.click();
    return true;
  })()`);
  await sleep(600);
  log('mo_chi_tiet', openedDetail);

  const openedCheck = await ev(`(function(){
    var b = [...document.querySelectorAll('.overlay .dialog .foot button')].find(x => x.textContent.trim() === 'Đọc kiểm tra');
    if (!b) return false;
    b.click();
    return true;
  })()`);
  await sleep(400);

  const checkInfo = await ev(`JSON.stringify((function(){
    var dlgs = document.querySelectorAll('.overlay .dialog');
    var dlg = dlgs[dlgs.length - 1];
    if (!dlg) return { ok: false };
    var btn = dlg.querySelector('.cpick button');
    var inp = dlg.querySelector('input[inputmode="numeric"]');
    var br = btn ? btn.getBoundingClientRect() : null;
    var ir = inp ? inp.getBoundingClientRect() : null;
    return {
      ok: true,
      activeTag: document.activeElement ? document.activeElement.tagName : '',
      btnTop: br ? Math.round(br.top) : null,
      inpTop: ir ? Math.round(ir.top) : null,
      btnOben: !!(br && ir && br.top < ir.top),
      btnHeight: br ? Math.round(br.height) : null,
      btnWidth: br ? Math.round(br.width) : null
    };
  })())`);
  log('doc_kiem_tra', 'opened=' + openedCheck, checkInfo, await shot('hop_doc_kiem_tra'));

  await ev(`(function(){
    var dlgs = document.querySelectorAll('.overlay .dialog');
    var dlg = dlgs[dlgs.length - 1];
    if (!dlg) return;
    var b = [...dlg.querySelectorAll('.foot button')].find(x => x.textContent.trim() === 'Hủy');
    if (b) b.click();
  })()`);
  await sleep(300);

  const openedMaint = await ev(`(function(){
    var b = [...document.querySelectorAll('.overlay .dialog .foot button')].find(x => x.textContent.trim() === 'Ghi PM');
    if (!b) return false;
    b.click();
    return true;
  })()`);
  await sleep(400);
  log('ghi_pm_mobile', 'opened=' + openedMaint, await shot('hop_ghi_pm'));

  await size(1366, 768, false);
  await sleep(400);
  log('ghi_pm_desktop', await shot('hop_ghi_pm_1366'));

  log('loi JS', JSON.stringify(errors()));
}
