// Kịch bản: trang Người dùng (#users) thu gọn trên điện thoại (≤ 760 px), giữ nguyên trên PC – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log, errors, cdp }) {
  await cdp('Log.enable').catch(() => { });
  await ev(`localStorage['mes.pushNudgeUntil'] = String(Date.now() + 864e5)`);

  async function waitRows() {
    for (let i = 0; i < 15; i++) {
      const n = await ev(`document.querySelectorAll('table.grid tbody tr').length`);
      if (n > 0) return n;
      await sleep(400);
    }
    throw new Error('Khong tai duoc bang nguoi dung');
  }

  // 1) Điện thoại 375x812
  await size(375, 812, true);
  await go('#users', 5000);
  await waitRows();

  const thu = JSON.parse(await ev(`JSON.stringify((function(){
    var trs = [...document.querySelectorAll('table.grid tbody tr')];
    var mrows = [...document.querySelectorAll('table.grid tbody td.mrow')];
    var firstH = trs[0] ? Math.round(trs[0].getBoundingClientRect().height) : 0;
    return { rows: trs.length, mrows: mrows.length, firstH: firstH, cuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`));
  log('375 thu:', JSON.stringify(thu));
  await shot('users_375_thu');
  if (!thu.rows || thu.mrows !== thu.rows || thu.firstH >= 90 || thu.cuonNgang) {
    throw new Error('Kiem tra 375 thu gon that bai: ' + JSON.stringify(thu));
  }

  // Chạm dòng đầu -> mở rộng
  await ev(`document.querySelector('table.grid tbody tr td.mrow').click()`);
  await sleep(250);
  const mo = JSON.parse(await ev(`JSON.stringify((function(){
    var tr = document.querySelector('table.grid tbody tr');
    var sb = [...tr.querySelectorAll('button')].find(b => b.textContent.trim() === 'Sửa' && b.offsetParent !== null);
    return { open: tr.classList.contains('open'), hasSua: !!sb, cuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`));
  log('375 mo:', JSON.stringify(mo));
  await shot('users_375_mo');
  if (!mo.open || !mo.hasSua || mo.cuonNgang) {
    throw new Error('Kiem tra 375 mo rong that bai: ' + JSON.stringify(mo));
  }

  // Bấm nút Sửa -> mở hộp thoại rồi đóng lại
  await ev(`[...document.querySelector('table.grid tbody tr').querySelectorAll('button')].find(b => b.textContent.trim() === 'Sửa').click()`);
  await sleep(300);
  const dlg375 = await ev(`(function(){ var d = document.querySelector('.overlay .dialog'); var t = d && d.querySelector('h3') ? d.querySelector('h3').textContent : ''; var c = d && [...d.querySelectorAll('.foot button')].find(b => b.textContent.trim() === 'Hủy'); if (c) c.click(); return t; })()`);
  log('375 dialog:', dlg375);
  if (!dlg375) throw new Error('Bam nut Sua o 375 khong mo hop thoai');
  await sleep(200);

  // Chạm lại dòng -> thu gọn
  await ev(`document.querySelector('table.grid tbody tr td.mrow').click()`);
  await sleep(200);
  const dong = await ev(`document.querySelector('table.grid tbody tr').classList.contains('open')`);
  if (dong) throw new Error('Cham lai dong o 375 khong thu gon');

  // 2) Máy tính 1366x768
  await size(1366, 768, false);
  await go('#users', 5000);
  await waitRows();

  const pc = JSON.parse(await ev(`JSON.stringify((function(){
    var mVis = [...document.querySelectorAll('table.grid td.mrow')].filter(x => x.offsetParent !== null).length;
    var sBtns = [...document.querySelectorAll('table.grid tbody button')].filter(b => b.textContent.trim() === 'Sửa').length;
    return { mVis: mVis, sBtns: sBtns, cuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`));
  log('1366:', JSON.stringify(pc));
  await shot('users_1366');
  if (pc.mVis !== 0 || pc.sBtns !== 0 || pc.cuonNgang) {
    throw new Error('Kiem tra 1366 that bai: ' + JSON.stringify(pc));
  }

  // Bấm dòng đầu trên 1366 -> mở hộp sửa rồi đóng
  await ev(`document.querySelector('table.grid tbody tr').click()`);
  await sleep(300);
  const dlg1366 = await ev(`(function(){ var d = document.querySelector('.overlay .dialog'); var t = d && d.querySelector('h3') ? d.querySelector('h3').textContent : ''; var c = d && [...d.querySelectorAll('.foot button')].find(b => b.textContent.trim() === 'Hủy'); if (c) c.click(); return t; })()`);
  log('1366 dialog:', dlg1366);
  if (!dlg1366) throw new Error('Bam dong dau o 1366 khong mo hop sua');

  log('loi JS:', JSON.stringify(errors()));
}
