// Kịch bản: form Nhập liệu thay khuôn gọn (Máy + Khuôn + QR 1 hàng) + Lịch sử nhập shot (số shot to) – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const moTab = (t) => `(function(){ var b=[...document.querySelectorAll('button')].find(x=>x.textContent.trim().endsWith('${t}')); if(b){b.click(); return true;} return false; })()`;
  const form = `JSON.stringify((function(){
    var r1 = document.querySelector('.mform-r1'), r2 = document.querySelector('.mform-r2'), q = document.querySelector('.mform-q');
    var top = el => el && el.offsetParent ? Math.round(el.getBoundingClientRect().top) : null;
    var kids = r1 ? [...r1.children].map(c => top(c)) : [];
    return { r1: kids, motHangR1: kids.filter(x => x !== null).every(x => Math.abs(x - kids[0]) < 30),
      r2: r2 ? [...r2.children].map(c => top(c)) : [], oTim: top(q), soQr: document.querySelectorAll('.mform .qrbtn, .mform button[title^="QR"]').length,
      cao: document.querySelector('.mform') ? Math.round(document.querySelector('.mform').getBoundingClientRect().height) : null,
      cuonNgang: document.scrollingElement.scrollWidth > innerWidth };
  })())`;
  const logDoc = `JSON.stringify({ dong: [...document.querySelectorAll('.mslog')].filter(r=>r.offsetParent).slice(0,4).map(r => { var s=r.querySelector('.mslog-shot'); return s.textContent + (s.scrollWidth > s.clientWidth ? ' [CAT]' : '') + ' | ' + r.querySelector('.mslog-mold').textContent; }),
    oCot: [...document.querySelectorAll('.mslog-cval')].filter(x=>x.offsetParent).slice(0,3).map(x=>x.textContent), cuonNgang: document.scrollingElement.scrollWidth > innerWidth })`;
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#molds', 5000);
    log(w, 'form lap', await ev(form), await shot('tkform_' + w));
    await ev(`(function(){ var s=[...document.querySelectorAll('.mform select')].find(s=>[...s.options].some(o=>o.value==='unmount')); s.value='unmount'; s.dispatchEvent(new Event('change')); })()`); await sleep(800);
    log(w, 'form thao', await ev(form));
    await go('#moldshot', 5000); await ev(moTab('Lịch sử nhập')); await sleep(4000);
    log(w, 'log shot', await ev(logDoc), await shot('shotlog_' + w));
  }
  log('loi JS', JSON.stringify(errors()));
}
