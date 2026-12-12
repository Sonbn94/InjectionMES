// Kiem tra smoke API backend InjectionMES tren MAY CHU THU (MES_THU, cong 8099) - chi goi GET doc du lieu.
// Chay: node CongCu\MayChuThu\KiemTraApi.mjs [--url=http://localhost:8099]

import fs from 'node:fs';

const GOC = 'C:\\InjectionMES';
const FILE_TK = GOC + '\\bin\\ThuWeb\\TAI_KHOAN_THU.txt';

let baseUrl = 'http://localhost:8099';
for (const arg of process.argv.slice(2)) {
  if (arg.startsWith('--url=')) baseUrl = arg.slice(6).replace(/\/+$/, '');
}

function docTaiKhoanThu() {
  if (!fs.existsSync(FILE_TK)) return null;
  const text = fs.readFileSync(FILE_TK, 'utf8').replace(/^\uFEFF/, '');
  let user = '', pw = '';
  for (const dong of text.split(/\r?\n/)) {
    if (dong.startsWith('UserName=')) user = dong.slice(9).trim();
    else if (dong.startsWith('Password=')) pw = dong.slice(9).trim();
  }
  return user && pw ? { user, pw } : null;
}

function extractCookies(res) {
  const list = typeof res.headers.getSetCookie === 'function'
    ? res.headers.getSetCookie()
    : (res.headers.get('set-cookie') ? [res.headers.get('set-cookie')] : []);
  return list.map((c) => c.split(';')[0]).filter(Boolean).join('; ');
}

const ENDPOINTS = [
  '/api/session',
  '/api/lookups',
  '/api/overview',
  '/api/users',
  '/api/access',
  '/api/audit',
  '/api/oee',
  '/api/alarms',
  '/api/downtime',
  '/api/downtime/groups',
  '/api/downtime/pending',
  '/api/downtime/unassigned',
  '/api/moldchanges',
  '/api/moldchanges/techs',
  '/api/molds/mounted',
  '/api/catalog/Machine',
  '/api/catalog/Mold',
  '/api/crew/current',
  '/api/molds/ocr-config',
  '/api/moldshot',
  '/api/moldshot/log',
  '/api/moldcounter/summary',
  '/api/moldcounter/needread',
  '/api/checksheet/templates',
  '/api/checksheet/summary'
];

async function main() {
  const tk = docTaiKhoanThu();
  if (!tk) {
    console.error('[LOI] Khong tim thay tai khoan thu tai: ' + FILE_TK);
    process.exit(2);
  }

  const t0 = Date.now();
  const loginRes = await fetch(baseUrl + '/api/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-MES': '1' },
    body: JSON.stringify({ username: tk.user, password: tk.pw })
  });
  if (!loginRes.ok) {
    const errBody = await loginRes.text().catch(() => '');
    console.error('[LOI] Dang nhap API that bai: HTTP ' + loginRes.status + (errBody ? ' (' + errBody.slice(0, 120) + ')' : ''));
    process.exit(1);
  }
  const cookie = extractCookies(loginRes);
  if (!cookie) {
    console.error('[LOI] Khong nhan duoc cookie phien tu /api/login');
    process.exit(1);
  }

  let fail = 0;
  let skipped = 0;
  for (const ep of ENDPOINTS) {
    const s0 = Date.now();
    try {
      const res = await fetch(baseUrl + ep, { headers: { Cookie: cookie } });
      const body = await res.text();
      const ms = Date.now() - s0;
      if (res.status === 403) {
        let parsed = null;
        try { parsed = JSON.parse(body); } catch (_) {}
        if (parsed && typeof parsed.error === 'string' && parsed.error.indexOf('Chức năng này đang tắt') >= 0) {
          skipped++;
          console.log('  [TAT] ' + ep + ' (' + ms + 'ms - tinh nang dang tat trong Phan quyen)');
          continue;
        }
      }
      if (res.status !== 200) {
        console.error('  [LOI] ' + ep + ' -> HTTP ' + res.status + ' (' + body.slice(0, 120) + ')');
        fail++;
        continue;
      }
      JSON.parse(body);
      console.log('  [OK]  ' + ep + ' (' + ms + 'ms)');
    } catch (err) {
      console.error('  [LOI] ' + ep + ' -> ' + (err && err.message ? err.message : String(err)));
      fail++;
    }
  }

  try {
    await fetch(baseUrl + '/api/logout', { method: 'POST', headers: { Cookie: cookie, 'X-MES': '1' } });
  } catch (_) {}

  const totalMs = Date.now() - t0;
  const skipNote = skipped > 0 ? ', ' + skipped + ' tinh nang dang tat' : '';
  console.log('TONG API SMOKE: ' + ENDPOINTS.length + ' endpoint - ' + fail + ' loi' + skipNote + ' (' + totalMs + 'ms)');
  process.exit(fail > 0 ? 1 : 0);
}

main().catch((err) => {
  console.error('[LOI] KiemTraApi:', err && err.message ? err.message : String(err));
  process.exit(1);
});
