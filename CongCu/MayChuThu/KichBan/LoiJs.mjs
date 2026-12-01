// Kịch bản chung: mở trang (biến môi trường TRANG) và in lỗi JS + console.error của trang.
export default async function ({ go, ev, cdp, log, errors }) {
  await cdp('Log.enable').catch(() => { });
  await ev(`window.__loi = []; window.addEventListener('error', e => __loi.push(String(e.message) + ' @' + e.lineno)); window.addEventListener('unhandledrejection', e => __loi.push('promise: ' + (e.reason && e.reason.message || e.reason)))`);
  await go(process.env.TRANG || '#overview', 6000);
  log('loi JS:', JSON.stringify(errors()), await ev(`JSON.stringify((document.querySelector('.main, main, #page') || document.body).innerText.slice(0, 300))`));
}
