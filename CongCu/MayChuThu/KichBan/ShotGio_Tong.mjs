// Kịch bản: Shot theo giờ – dòng Tổng ngày dưới bảng chi tiết (02/12/2026). Bấm máy đầu tiên, sắp xếp cột Shot, kiểm tra dòng tổng vẫn ở cuối.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const doc = `JSON.stringify((function(){
    var f = document.querySelector('tfoot tr.gridfoot'), rows = [...document.querySelectorAll('.shmat table.grid:not(.shgrid) tbody tr')].filter(r=>r.offsetParent);
    var mf = [...document.querySelectorAll('.mline.gridfoot')].filter(x=>x.offsetParent);
    return { foot: f && f.offsetParent ? f.innerText.replace(/\\s+/g,' ').slice(0,160) : (mf.length ? 'mobile: ' + mf[0].innerText.replace(/\\s+/g,' ') : null),
      footCuoi: f ? f.parentElement === f.closest('table').lastElementChild : null, soGio: rows.length,
      tongShotGio: rows.reduce((s,r)=>{ var c=[...r.children].find(td=>td.dataset.label==='Shot'); return s + (c ? +c.textContent.replace(/\\./g,'')||0 : 0); },0),
      cuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`;
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#shothour', 6000);
    await ev(`(function(){ var d=document.querySelector('.anabar input[type=date]'); d.value='2026-12-01'; d.dispatchEvent(new Event('change')); })()`); await sleep(4000);
    await ev(`document.querySelector('.shgrid tbody tr.click').click()`); await sleep(1500);
    log(w, await ev(doc));
    await ev(`(function(){ var th=[...document.querySelectorAll('.shmat table.grid:not(.shgrid) thead th')].find(t=>t.textContent.trim()==='Shot'); if(th) th.click(); })()`); await sleep(800);
    log(w, 'sau sap xep', await ev(doc), await shot('shgio_' + w));
  }
  log('loi JS', JSON.stringify(errors()));
}
