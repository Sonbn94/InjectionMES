// Kịch bản: Tiến độ – mã PO SX < 50% ca nhưng KHSX có xếp máy → nhãn "PO < ½ ca" + số PO SX (16/12/2026).
export default async function ({ go, ev, shot, size, log, errors, DO_TRAN }) {
  for (const [w, h, mob] of [[1366, 768, false], [1280, 768, false], [375, 812, true]]) {
    await size(w, h, mob);
    await go('#analysis?tab=prog', 7000);
    const r = await ev(`(function () {
      var b = [].filter.call(document.querySelectorAll('.pgday .badge'), function (x) { return x.offsetWidth && /PO < ½ ca/.test(x.textContent); });
      if (b[0]) b[0].scrollIntoView({ block: 'center' });
      return { nhan: b.length, dong: b.map(function (x) { return x.closest('tr').innerText.replace(/\\s+/g, ' '); }), cuonNgang: document.documentElement.scrollWidth > innerWidth + 1 };
    })()`);
    log(w, r.nhan > 0 && !r.cuonNgang ? 'DAT' : 'LOI', JSON.stringify(r), await ev(DO_TRAN), await shot('ponho_' + w));
  }
  log('loi JS', JSON.stringify(errors()));
}
