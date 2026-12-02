// Kịch bản: số đỏ Shot khuôn (02/12/2026) – so số đỏ với khung "Khuôn chờ nhập số shot (N)" trong tab Nhập liệu.
export default async function ({ go, ev, shot, size, sleep, log, errors }) {
  const doc = `JSON.stringify({
    soDo: [...document.querySelectorAll('.navcount[data-b]')].filter(b => b.offsetParent && b.textContent).map(b => b.getAttribute('data-b') + '=' + b.textContent).join(','),
    khungCho: ([...document.querySelectorAll('*')].map(e => e.childNodes.length === 1 && /Khuôn chờ nhập số shot \\(\\d+\\)/.test(e.textContent) ? e.textContent : null).filter(Boolean)[0]) || null,
    tabs: [...document.querySelectorAll('.etabs button, .tabs button')].filter(b => b.offsetParent).map(b => b.innerText.replace(/\\s+/g, ' ')).slice(0, 4).join(' | '),
    cuonNgang: document.scrollingElement.scrollWidth > innerWidth })`;
  for (const [w, h, mob] of [[1366, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#moldshot', 7000);
    log(w, await ev(doc), await shot('sodo_' + w));
  }
  log('loi JS', JSON.stringify(errors()));
}
