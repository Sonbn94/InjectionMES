// Kịch bản: chip chọn nhanh khoảng ngày (Hôm nay / Hôm qua / Hôm kia / 7 ngày / 30 ngày / Tháng này) – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const doc = `JSON.stringify((function(){
    var c = [...document.querySelectorAll('.datechips')].filter(x=>x.offsetParent)[0];
    var d = [...document.querySelectorAll('input[type=date]')].filter(x=>x.offsetParent).map(x=>x.value);
    return { chip: c ? [...c.children].map(b=>b.textContent + (b.classList.contains('on')?'*':'')).join(',') : null, ngay: d,
      chipCuonNgang: c ? c.scrollWidth > c.clientWidth + 2 : null, trangCuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`;
  const bam = (t) => `(function(){ window.__api=0; window.__shothour=0; var b=[...document.querySelectorAll('.datechips .dchip')].find(x=>x.offsetParent&&x.textContent==='${t}'); if(!b) return 'khong thay'; b.click(); return 'ok'; })()`;
  // đếm số lần gọi API sau khi bấm chip (phát hiện tải 2 lần)
  const dem = `(function(){ if(!window.__wrap){ window.__wrap=1; var f=window.fetch; window.fetch=function(u){ window.__api=(window.__api||0)+1; var s=String(u&&u.url?u.url:u); if(s.indexOf('/api/shothour')>=0) window.__shothour=(window.__shothour||0)+1; return f.apply(this, arguments); }; } return 1; })()`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    for (const p of ['#analysis?tab=mold', '#oee', '#alarms', '#rejects', '#shothour']) {
      await go(p, 5000);
      if (p === '#rejects') { await ev(`(function(){ var b=[...document.querySelectorAll('button')].find(x=>/Lịch sử/.test(x.textContent)); if(b) b.click(); })()`); await sleep(1500); }
      if (p === '#shothour') {
        for (let i = 0; i < 10; i++) {
          const cur = JSON.parse(await ev(doc));
          if (cur.ngay && cur.ngay[0]) break;
          await sleep(500);
        }
      }
      await ev(dem);
      const truocStr = await ev(doc);
      log(w, p, truocStr);
      log(w, p, 'bam Hom qua', await ev(bam('Hôm qua'))); await sleep(2500);
      const sauStr = await ev(doc);
      const apiCount = await ev('window.__api');
      log(w, p, 'sau', sauStr, 'api', apiCount);
      if (p === '#shothour') {
        const truoc = JSON.parse(truocStr), sau = JSON.parse(sauStr);
        const shApi = await ev('window.__shothour');
        const yest = await ev(`(function(){ var d=new Date(); d.setDate(d.getDate()-1); return d.getFullYear()+'-'+String(d.getMonth()+1).padStart(2,'0')+'-'+String(d.getDate()).padStart(2,'0'); })()`);
        const ok = truoc.chip === 'Hôm nay*,Hôm qua,Hôm kia' && sau.ngay[0] === yest && sau.chip === 'Hôm nay,Hôm qua*,Hôm kia' && shApi === 1;
        log(w, p, 'kiemShothour', ok ? 'DAT' : 'KHONG_DAT', 'shothourApi', shApi, 'yest', yest);
        if (!ok) throw new Error('Kiem tra #shothour that bai o ' + w + ': truoc=' + truocStr + ', sau=' + sauStr + ', shApi=' + shApi);
      }
      if (p === '#analysis?tab=mold') await shot('chip_' + w);
    }
  }
  log('loi JS', JSON.stringify(errors()));
}
