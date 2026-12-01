// Kịch bản: Thay khuôn → Lịch sử thay khuôn và Shot khuôn → Lịch sử nhập (khung chip, không ô tìm, bảng không cuộn ngang).
// Chạy: node CongCu/MayChuThu/ThuTay.mjs CongCu/MayChuThu/KichBan/LichSu_Khuon.mjs <thu_muc_anh>
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const doTab = t => `(function(){ var b=[...document.querySelectorAll('button, .tabs button, a')].find(x=>x.textContent.trim().endsWith('${t}')); if(b){b.click(); return true;} return false; })()`;
  const doc = `JSON.stringify({
    oTim: [...document.querySelectorAll('input[type=search]')].filter(i => i.offsetParent).length,
    chip: [...document.querySelectorAll('.syshchip')].filter(b => b.offsetParent).map(b => b.textContent + (b.classList.contains('on') ? '*' : '')).join(','),
    nhom: [...document.querySelectorAll('.sysnav button, .sysnav a')].filter(b => b.offsetParent).slice(0, 4).map(b => b.innerText.replace(/\\s+/g,' ')),
    cot: [...document.querySelectorAll('thead th')].filter(t => t.offsetParent).map(t => t.innerText.trim()).join('|'),
    dong: [...document.querySelectorAll('tbody tr')].filter(r => r.offsetParent && r.innerText.trim()).length,
    bangCuonNgang: [...document.querySelectorAll('table')].filter(t => t.offsetParent).some(t => { var p = t.parentElement; return p.scrollWidth > p.clientWidth + 2; }),
    trangCuonNgang: document.scrollingElement.scrollWidth > innerWidth,
    ngayCungHang: (function(){ var d=[...document.querySelectorAll('input[type=date]')].filter(i => i.offsetParent); return d.length >= 2 ? Math.abs(d[0].getBoundingClientRect().top - d[1].getBoundingClientRect().top) < 4 : null; })()
  })`;
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#molds', 5000);
    log(w, 'thay khuon tab:', await ev(doTab('Lịch sử thay khuôn'))); await sleep(4000);
    log(w, 'thay khuon', await ev(doc), await shot('lsthaykhuon_' + w));
    await go('#moldshot', 5000);
    log(w, 'shot tab:', await ev(doTab('Lịch sử nhập'))); await sleep(4000);
    log(w, 'shot khuon', await ev(doc), await shot('lsshot_' + w));
  }
  log('loi JS', JSON.stringify(errors()));
}
