// Khung "bấm thử tay" headless Edge trên máy chủ thử 8099 (01/12/2026).
// Dùng: node CongCu/MayChuThu/ThuTay.mjs <kich_ban.mjs> [thu_muc_anh]
// Kịch bản là module ES: export default async function ({ go, ev, shot, size, sleep, log }) { ... }
//   go('#overview')           – mở trang (đã đăng nhập tài khoản thử, chờ tải)
//   size(375, 812, true)      – đổi cỡ màn hình (mobile = true cho điện thoại)
//   ev(`biểu thức JS`)        – chạy JS trong trang, trả giá trị (JSON được)
//   shot('ten')               – chụp ảnh PNG vào thư mục ảnh (mặc định %TEMP%)
//   ev(ThuTay.DO) / log(...)  – xem các hàm đo sẵn bên dưới (DO_TRAN, DO_CUON_NGANG)
// Luôn tắt Edge THEO TÊN PROFILE + xóa profile (proc.kill / taskkill theo PID vẫn sót tiến trình con – 01/12/2026: 424 tiến trình, ~20 GB RAM).
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { spawn, spawnSync } from 'node:child_process'; import { pathToFileURL } from 'node:url';
const sleep = ms => new Promise(r => setTimeout(r, ms));
const [scenarioPath, outDir = os.tmpdir()] = process.argv.slice(2);
if (!scenarioPath) { console.error('Thiếu đường dẫn kịch bản'); process.exit(2); }
const tk = Object.fromEntries(fs.readFileSync('C:/InjectionMES/bin/ThuWeb/TAI_KHOAN_THU.txt', 'utf8').split(/\r?\n/).filter(l => l.includes('=')).map(l => [l.split('=')[0].replace(/^\uFEFF/, ''), l.slice(l.indexOf('=') + 1)]));
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'mesthu-tay-'));
// Cổng debug = 0 → Edge tự chọn cổng trống, ghi vào <profile>\DevToolsActivePort (không va chạm phiên khác)
const p = spawn('C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', ['--headless=new', '--disable-gpu', '--remote-debugging-port=0', '--user-data-dir=' + prof, 'about:blank'], { stdio: 'ignore' });
p.on('error', e => console.error('Không mở được Edge:', e.message));
const TONG_MS = Number(process.env.THUTAY_TIMEOUT_MS || 300000);   // treo quá 5 phút → dọn và thoát
const guard = setTimeout(() => { console.error('LỖI: quá thời gian ' + TONG_MS / 1000 + ' s – dọn Edge và thoát'); cleanup().then(() => process.exit(1)); }, TONG_MS);
let ws, id = 0; const pend = new Map(); const errs = [];
const cdp = (m, pa = {}) => new Promise((res, rej) => { const i = ++id; pend.set(i, { res, rej }); ws.send(JSON.stringify({ id: i, method: m, params: pa })); });
const ev = async e => { const r = await cdp('Runtime.evaluate', { expression: e, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description); return r.result.value; };
let n = 0;
const api = {
  sleep, ev, cdp, log: (...a) => console.log(...a), errors: () => errs.slice(),
  size: (w, h, mobile = false) => cdp('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 1, mobile }),
  go: async (hash, waitMs = 6000) => { await cdp('Page.navigate', { url: 'http://localhost:8099/?r=' + (++n) + hash }); await sleep(waitMs); },
  shot: async name => { const s = await cdp('Page.captureScreenshot', { format: 'png' }); const f = path.join(outDir, 'thutay_' + name + '.png'); fs.writeFileSync(f, Buffer.from(s.data, 'base64')); return f; },
  // Đo sẵn: số ô bảng/ thẻ bị tràn chữ, nhãn xuống dòng, trang cuộn ngang
  DO_TRAN: `JSON.stringify({ tran: [...document.querySelectorAll('.tile .cells > div, td')].filter(d => d.scrollWidth > d.clientWidth + 1).length, cuonNgang: document.scrollingElement.scrollWidth > innerWidth, caoThe: [...new Set([...document.querySelectorAll('.tile')].map(t => t.offsetHeight))] })`,
};
let code = 0;
try {
  let port = 0;
  for (let i = 0; i < 60 && !port; i++) { try { port = Number(fs.readFileSync(path.join(prof, 'DevToolsActivePort'), 'utf8').split(/\r?\n/)[0]) || 0; } catch { } if (!port) await sleep(250); }
  if (!port) throw new Error('Edge không mở cổng debug');
  for (let i = 0; i < 50; i++) { try { if ((await fetch('http://127.0.0.1:' + port + '/json/version')).ok) break; } catch { } await sleep(300); }
  const t =(await (await fetch('http://127.0.0.1:' + port + '/json/list')).json()).find(x => x.type === 'page');
  ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise(r => ws.onopen = r);
  ws.onmessage = m => { const d = JSON.parse(m.data); if (d.method === 'Runtime.exceptionThrown') errs.push(d.params.exceptionDetails.exception?.description?.slice(0, 200)); if (d.id && pend.has(d.id)) { d.error ? pend.get(d.id).rej(new Error(d.error.message)) : pend.get(d.id).res(d.result); pend.delete(d.id); } };
  await cdp('Runtime.enable');
  await api.size(1366, 768);
  await cdp('Page.navigate', { url: 'http://localhost:8099/' }); await sleep(2500);
  const st = await ev(`fetch('/api/login',{method:'POST',headers:{'Content-Type':'application/json','X-MES':'1'},body:JSON.stringify({userName:${JSON.stringify(tk.UserName)},password:${JSON.stringify(tk.Password)}})}).then(r=>r.status)`);
  if (st !== 200) throw new Error('Đăng nhập tài khoản thử lỗi HTTP ' + st);
  await ev(`localStorage.setItem('mes.pushNudgeUntil', String(Date.now() + 365 * 86400000)); 1`);   // tắt hộp 'Bật thông báo MES' để không che ảnh chụp (anh Sơn 10/12/2026)
  const mod = await import(pathToFileURL(path.resolve(scenarioPath)).href);
  await mod.default(api);
  if (errs.length) console.log('LỖI JS trong trang:', JSON.stringify(errs));
} catch (e) { console.error('LỖI:', e.message); code = 1; }
finally { await cleanup(); }
clearTimeout(guard);
process.exit(code);
async function cleanup() {
  if (cleanup.done) return; cleanup.done = true;
  try { ws?.close(); } catch { }
  if (p.pid) spawnSync('taskkill', ['/PID', String(p.pid), '/T', '/F'], { stdio: 'ignore' });
  spawnSync('powershell', ['-NoProfile', '-Command', "Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object { $_.CommandLine -like '*" + path.basename(prof) + "*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"], { stdio: 'ignore', timeout: 20000 });
  await sleep(800);
  try { fs.rmSync(prof, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 }); } catch { }
}
