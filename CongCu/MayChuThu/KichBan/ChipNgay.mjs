// Kịch bản: chip chọn nhanh khoảng ngày (Hôm nay / Hôm qua / Hôm kia / 7 ngày / 30 ngày / Tháng này) – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const doc = `JSON.stringify((function(){
    var c = [...document.querySelectorAll('.datechips')].filter(x=>x.offsetParent)[0];
    var d = [...document.querySelectorAll('input[type=date]')].filter(x=>x.offsetParent).map(x=>x.value);
    return { chip: c ? [...c.children].map(b=>b.textContent + (b.classList.contains('on')?'*':'')).join(',') : null, ngay: d,
      chipCuonNgang: c ? c.scrollWidth > c.clientWidth + 2 : null, trangCuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`;
  const bam = (t) => `(function(){ window.__api=0; var b=[...document.querySelectorAll('.datechips .dchip')].find(x=>x.offsetParent&&x.textContent==='${t}'); if(!b) return 'khong thay'; b.click(); return 'ok'; })()`;
  // đếm số lần gọi API sau khi bấm chip (phát hiện tải 2 lần)
  const dem = `(function(){ if(!window.__wrap){ window.__wrap=1; var f=window.fetch; window.fetch=function(){ window.__api=(window.__api||0)+1; return f.apply(this, arguments); }; } return 1; })()`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    for (const p of ['#analysis?tab=mold', '#oee', '#alarms', '#rejects']) {
      await go(p, 5000);
      if (p === '#rejects') { await ev(`(function(){ var b=[...document.querySelectorAll('button')].find(x=>/Lịch sử/.test(x.textContent)); if(b) b.click(); })()`); await sleep(1500); }
      await ev(dem);
      log(w, p, await ev(doc));
      log(w, p, 'bam Hom qua', await ev(bam('Hôm qua'))); await sleep(2500);
      log(w, p, 'sau', await ev(doc), 'api', await ev('window.__api'));
      if (p === '#analysis?tab=mold') await shot('chip_' + w);
    }
  }
  log('loi JS', JSON.stringify(errors()));
}
