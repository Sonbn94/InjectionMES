// Kiem tra smoke API & bao mat backend InjectionMES tren MAY CHU THU (MES_THU, cong 8099) - chi goi GET doc du lieu.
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
  // Core & Auth & System
  '/api/session',
  '/api/lookups',
  '/api/overview',
  '/api/users',
  '/api/access',
  '/api/audit',
  '/api/menu',
  '/api/system/ui',
  '/api/system/settings',
  '/api/vpn',
  '/api/bugs',
  '/api/upload/files',
  // OEE, Alarms, Downtime, Shots
  '/api/oee',
  '/api/alarms',
  '/api/downtime',
  '/api/downtime/groups',
  '/api/downtime/pending',
  '/api/downtime/unassigned',
  '/api/downtime/log',
  // Analysis & Rejects
  '/api/rejects',
  '/api/analysis/defects',
  '/api/analysis/stops',
  '/api/analysis/molds',
  '/api/analysis/changeovers',
  // Mold changes, Catalog, Crew, Conditions
  '/api/moldchanges',
  '/api/moldchanges/techs',
  '/api/molds/mounted',
  '/api/catalog/Machine',
  '/api/catalog/Mold',
  '/api/crew/current',
  '/api/cond/molds',
  // MoldShot, OCR, MoldCounter, ShotReport
  '/api/molds/ocr-config',
  '/api/moldshot',
  '/api/moldshot/log',
  '/api/moldcounter/summary',
  '/api/moldcounter/needread',
  '/api/moldcounter/overshot',
  '/api/shotreport/list',
  // CheckSheet
  '/api/checksheet/templates',
  '/api/checksheet/summary',
  '/api/checksheet/actions',
  '/api/checksheet/machine-flags',
  '/api/checksheet/photos',
  '/api/checksheet-admin/templates',
  // Plan (KHSX)
  '/api/plan/progress',
  '/api/plan/import',
  '/api/plan/changes',
  '/api/plan/shift',
  '/api/plan/match',
  '/api/overview/plan',
  '/api/oee/plan',
  // Backup, CommMonitor, Notify
  '/api/backup/settings',
  '/api/backup/runs',
  '/api/backup/files',
  '/api/comm/overview',
  '/api/comm/system',
  '/api/comm/outages',
  '/api/notify/me',
  '/api/notify/settings',
  '/api/notify/log',
  '/api/notify/subs'
];

async function kiemTraBaoMat() {
  let secFail = 0;

  // 1. Chua dang nhap goi /api/overview -> bat buoc 401
  const r1 = await fetch(baseUrl + '/api/overview');
  if (r1.status === 401) console.log('  [OK]  SEC: /api/overview (chua dang nhap) -> 401');
  else { console.error('  [LOI] SEC: /api/overview (chua dang nhap) -> HTTP ' + r1.status + ' (ky vong 401)'); secFail++; }

  // 2. Chua dang nhap goi /api/users -> bat buoc 401
  const r2 = await fetch(baseUrl + '/api/users');
  if (r2.status === 401) console.log('  [OK]  SEC: /api/users (chua dang nhap) -> 401');
  else { console.error('  [LOI] SEC: /api/users (chua dang nhap) -> HTTP ' + r2.status + ' (ky vong 401)'); secFail++; }

  // 3. POST khong co header X-MES: 1 -> bat buoc 403 (chong CSRF)
  const r3 = await fetch(baseUrl + '/api/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ username: 'x', password: 'y' })
  });
  if (r3.status === 403) console.log('  [OK]  SEC: POST /api/login (thieu X-MES) -> 403');
  else { console.error('  [LOI] SEC: POST /api/login (thieu X-MES) -> HTTP ' + r3.status + ' (ky vong 403)'); secFail++; }

  // 4. Health check /api/health (khong can dang nhap -> 200, web=ok, db=ok)
  const rh = await fetch(baseUrl + '/api/health');
  let hOk = false;
  try {
    const hj = await rh.json();
    hOk = rh.status === 200 && hj && hj.status === 'ok' && hj.web === 'ok' && hj.db === 'ok';
    if (hOk) console.log('  [OK]  SEC: /api/health -> 200 (dbMs=' + hj.dbMs + 'ms, collector=' + hj.collector + ')');
  } catch (_) {}
  if (!hOk) { console.error('  [LOI] SEC: /api/health -> HTTP ' + rh.status); secFail++; }

  // 5. Header bao mat co ban tren /api/session
  const r4 = await fetch(baseUrl + '/api/session');
  const nosniff = (r4.headers.get('x-content-type-options') || '').toLowerCase() === 'nosniff';
  const xfo = (r4.headers.get('x-frame-options') || '').toUpperCase() === 'DENY';
  if (nosniff && xfo) console.log('  [OK]  SEC: headers X-Content-Type-Options=nosniff, X-Frame-Options=DENY');
  else { console.error('  [LOI] SEC: thieu security header (nosniff=' + nosniff + ', xfo=' + xfo + ')'); secFail++; }

  return secFail;
}

async function main() {
  const tk = docTaiKhoanThu();
  if (!tk) {
    console.error('[LOI] Khong tim thay tai khoan thu tai: ' + FILE_TK);
    process.exit(2);
  }

  const t0 = Date.now();
  let fail = await kiemTraBaoMat();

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
  console.log('TONG API SMOKE: ' + ENDPOINTS.length + ' endpoint + 5 kiem thu he thong/bao mat - ' + fail + ' loi' + skipNote + ' (' + totalMs + 'ms)');
  process.exit(fail > 0 ? 1 : 0);
}

main().catch((err) => {
  console.error('[LOI] KiemTraApi:', err && err.message ? err.message : String(err));
  process.exit(1);
});
