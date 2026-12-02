// Kịch bản: kiểm tra chữ "PM" thay "bảo dưỡng" trên trang Shot khuôn – 02/12/2026.
export default async function ({ go, ev, shot, size, sleep, log }) {
  await size(1366, 768, false);
  await go('#moldshot', 4000);
  await ev(`(function(){ var b=[...document.querySelectorAll('button')].find(x=>x.textContent.trim()==='Để sau'); if(b) b.click(); return 1; })()`);
  await ev(`(function(){ var t=[...document.querySelectorAll('button,a,.tab')].find(x=>/Danh sách/.test(x.textContent)); if(t) t.click(); return 1; })()`);
  await sleep(2500);
  const con = await ev(`JSON.stringify({ baoDuong: (document.body.innerText.match(/bảo dưỡng|hạn BD/gi)||[]).length, pm: (document.body.innerText.match(/PM/g)||[]).length })`);
  log('moldshot_list', con, await shot('pm_khuon_danh_sach'));
}
