// Thử chip gợi ý lý do "Khác" trong dtQuick (không bấm Lưu).
export default async function ({ go, size, ev, shot, sleep, log, DO_TRAN, errors }) {
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#downtime', 6000);
    await ev(`(()=>{const c=[...document.querySelectorAll('input[type=checkbox]')].find(x=>x.checked);if(c)c.click();const d=document.querySelector('input[type=date]');d.value='2026-11-01';d.dispatchEvent(new Event('change',{bubbles:true}));const t=[...document.querySelectorAll('button')].find(b=>b.textContent.trim()==='Tải');if(t)t.click()})()`);
    await sleep(3500);
    log(w, 'rows', await ev(`document.querySelectorAll('tbody tr').length`), 'rbtn', await ev(`document.querySelectorAll('button.rbtn').length`), 'need', await ev(`document.querySelectorAll('button.rbtn.need').length`));
    const sel = `(document.querySelector('button.rbtn.need')||document.querySelector('td button.rbtn, .rbtn'))`;
    await ev(`${sel}.click()`);
    await sleep(800);
    log('dialog', await ev(`!!document.querySelector('.overlay.dtq')`));
    await ev(`(()=>{const i=document.querySelector('.overlay.dtq .note-box input, .overlay.dtq input[type=text]');i.value='vệ sinh khuôn';i.dispatchEvent(new Event('input',{bubbles:true}));return 1})()`);
    await ev(`document.querySelector('.overlay.dtq .rchip[data-id="KHAC"]').click()`);
    await sleep(600);
    const info = () => ev(`(()=>{const o=document.querySelector('.overlay.dtq'),d=o.querySelector('.dialog'),s=o.querySelector('.dtq-sug');
      const chips=[...o.querySelectorAll('.dtq-sugchip')];const dr=d.getBoundingClientRect();
      return {sugShown:!!s&&s.style.display!=='none',n:chips.length,first:chips[0]&&chips[0].textContent,
       minH:Math.min(...chips.map(c=>c.getBoundingClientRect().height)).toFixed(1),
       overflowChips:chips.filter(c=>{const r=c.getBoundingClientRect();return r.right>dr.right+1||r.left<dr.left-1}).length,
       hscroll:document.documentElement.scrollWidth>innerWidth, dlgScrollW:d.scrollWidth-d.clientWidth,
       on:(o.querySelector('.rchip.on')||{}).dataset&&o.querySelector('.rchip.on').dataset.id,
       l2on:[...o.querySelectorAll('.l2chip.on')].map(x=>x.textContent),
       note:o.querySelector('input[type=text]').value}})()`);
    log(w, 'TRUOC', await info());
    await shot('khac_' + w + '_truoc');
    const clicked = await ev(`(()=>{const c=[...document.querySelectorAll('.overlay.dtq .dtq-sugchip')].find(x=>/^Vệ sinh khuôn/.test(x.textContent));if(!c)return false;c.scrollIntoView({block:'center'});c.click();return true})()`);
    log('bam chip', clicked);
    await sleep(600);
    log(w, 'SAU', await info());
    await shot('khac_' + w + '_sau');
    await ev(`document.querySelector('.overlay.dtq .dlgx').click()`);
    await sleep(300);
  }
  const kwCheck = await ev(`(() => {
    const r1 = dtGuessReasons('stop 5h', false);
    const r2 = dtGuessReasons('sửa jic khoan gết', false);
    const r3 = dtGuessReasons('đứt gét', false);
    const r4 = dtGuessReasons('tét khuôn', false);
    const r5 = dtGuessReasons('đã xử lý xong', false); const r6 = dtGuessReasons('tẩy nòng làm sạch trục vít', false);
    return {
      ok: (r1[0] && r1[0].code) === 'KHONGKH'
        && (r2[0] && r2[0].code) === 'MAYHONG'
        && (r3[0] && r3[0].code) === 'KHUON'
        && (r4[0] && r4[0].code) === 'THUKHUON' && (r6[0] && r6[0].code) === 'CHATLUONG'
        && r5.length === 0,
      r1: r1[0], r2: r2[0], r3: r3[0], r4: r4[0], n5: r5.length
    };
  })()`);
  log('kwCheck', JSON.stringify(kwCheck));
  if (!kwCheck.ok) throw new Error('dtGuessReasons sai: ' + JSON.stringify(kwCheck));
  log("loi JS", JSON.stringify(errors()));
}
