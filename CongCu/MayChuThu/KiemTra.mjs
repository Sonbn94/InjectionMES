// Script tự động kiểm tra giao diện web InjectionMES trên MÁY CHỦ THỬ qua Microsoft Edge headless (CDP).
// Yêu cầu: máy chủ thử đang chạy (powershell -ExecutionPolicy Bypass -File CongCu\MayChuThu\MayChuThu.ps1 Bat)
//          và đã có tài khoản thử tại bin\ThuWeb\TAI_KHOAN_THU.txt.
// Cách chạy:
//   node CongCu\MayChuThu\KiemTra.mjs [--url=http://localhost:8099/] [--trang=oee,users] [--co=1366x768,768x1024,375x812] [--anh] [--giu]

import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { spawn, spawnSync } from 'node:child_process';

const GOC = 'C:\\InjectionMES';
const FILE_TK = GOC + '\\bin\\ThuWeb\\TAI_KHOAN_THU.txt';
const FILE_KT = GOC + '\\CongCu\\KiemTraGiaoDien.js';
const FILE_KQ = GOC + '\\bin\\ThuData\\KetQuaKiemTra.json';
const EDGE = 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe';
let PORT_CDP = 0;   // cổng Edge tự chọn (--remote-debugging-port=0), đọc từ <profile>\DevToolsActivePort

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function parseArgs(argv) {
  const opts = {
    url: 'http://localhost:8099/',
    trang: null,
    co: ['1366x768', '768x1024', '375x812'],
    anh: false,
    giu: false
  };
  for (const arg of argv) {
    if (arg === '--anh') {
      opts.anh = true;
    } else if (arg === '--giu') {
      opts.giu = true;
    } else if (arg.startsWith('--url=')) {
      const v = arg.slice('--url='.length).trim();
      if (v) opts.url = v;
    } else if (arg.startsWith('--trang=')) {
      const ds = arg.slice('--trang='.length).split(',').map((s) => s.trim()).filter(Boolean);
      opts.trang = ds.length ? ds : null;
    } else if (arg.startsWith('--co=')) {
      const ds = arg.slice('--co='.length).split(',').map((s) => s.trim()).filter(Boolean);
      if (ds.length) opts.co = ds;
    }
  }
  return opts;
}

function docTaiKhoanThu() {
  if (!fs.existsSync(FILE_TK)) return null;
  const text = fs.readFileSync(FILE_TK, 'utf8').replace(/^\uFEFF/, '');
  let user = '';
  let pw = '';
  for (const dong of text.split(/\r?\n/)) {
    if (dong.startsWith('UserName=')) {
      user = dong.slice('UserName='.length).trim();
    } else if (dong.startsWith('Password=')) {
      pw = dong.slice('Password='.length).trim();
    }
  }
  if (!user || !pw) return null;
  return { user, pw };
}

function taoTenThuMucAnh() {
  const d = new Date();
  const p = (n) => String(n).padStart(2, '0');
  const stamp = `${d.getFullYear()}${p(d.getMonth() + 1)}${p(d.getDate())}_${p(d.getHours())}${p(d.getMinutes())}`;
  return path.join(GOC, 'bin', 'ThuData', 'AnhKiemTra', stamp);
}

function parseKichThuoc(coStr) {
  const m = /^(\d+)x(\d+)$/i.exec(coStr);
  if (!m) throw new Error(`Cỡ màn hình không hợp lệ: ${coStr}`);
  return { label: `${m[1]}x${m[2]}`, width: Number(m[1]), height: Number(m[2]) };
}

async function choCdpSanSang(timeoutMs, profile) {
  const han = Date.now() + timeoutMs;
  while (Date.now() < han) {
    if (!PORT_CDP) {
      try {
        PORT_CDP = Number(fs.readFileSync(path.join(profile, 'DevToolsActivePort'), 'utf8').split(/\r?\n/)[0]) || 0;
      } catch {
        // Edge chưa ghi file cổng
      }
      if (!PORT_CDP) {
        await sleep(250);
        continue;
      }
    }
    try {
      const res = await fetch(`http://127.0.0.1:${PORT_CDP}/json/version`);
      if (res.ok) return;
    } catch {
      // Edge chưa mở cổng CDP, thử lại
    }
    await sleep(300);
  }
  throw new Error(`Hết thời gian chờ Edge CDP (${timeoutMs / 1000}s)`);
}

async function layWsUrlTrang(timeoutMs) {
  const han = Date.now() + timeoutMs;
  while (Date.now() < han) {
    try {
      const res = await fetch(`http://127.0.0.1:${PORT_CDP}/json/list`);
      if (res.ok) {
        const list = await res.json();
        const page = Array.isArray(list) ? list.find((t) => t.type === 'page' && t.webSocketDebuggerUrl) : null;
        if (page) return page.webSocketDebuggerUrl;
      }
    } catch {
      // Thử lại
    }
    await sleep(200);
  }
  throw new Error('Không tìm thấy target type=page từ Edge CDP');
}

function ketNoiCdp(wsUrl) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(wsUrl);
    let nextId = 1;
    const pending = new Map();
    let daMo = false;

    const donPending = (err) => {
      for (const [id, entry] of pending.entries()) {
        clearTimeout(entry.timer);
        entry.reject(err);
        pending.delete(id);
      }
    };

    ws.addEventListener('open', () => {
      daMo = true;
      const cdp = (method, params = {}) => {
        if (ws.readyState !== WebSocket.OPEN) {
          return Promise.reject(new Error(`WebSocket không ở trạng thái OPEN khi gọi ${method}`));
        }
        const id = nextId++;
        return new Promise((res, rej) => {
          const timer = setTimeout(() => {
            pending.delete(id);
            rej(new Error(`CDP timeout (60s): ${method}`));
          }, 60000);
          pending.set(id, { resolve: res, reject: rej, timer });
          ws.send(JSON.stringify({ id, method, params }));
        });
      };
      resolve({ ws, cdp });
    });

    ws.addEventListener('message', (ev) => {
      let msg;
      try {
        msg = JSON.parse(typeof ev.data === 'string' ? ev.data : String(ev.data));
      } catch {
        return;
      }
      if (msg.id === undefined) return;
      const entry = pending.get(msg.id);
      if (!entry) return;
      clearTimeout(entry.timer);
      pending.delete(msg.id);
      if (msg.error) {
        entry.reject(new Error(msg.error.message || JSON.stringify(msg.error)));
      } else {
        entry.resolve(msg.result);
      }
    });

    ws.addEventListener('error', (ev) => {
      const err = new Error(ev?.message || 'Lỗi kết nối WebSocket CDP');
      if (!daMo) reject(err);
      donPending(err);
    });

    ws.addEventListener('close', () => {
      donPending(new Error('Kết nối WebSocket CDP đã đóng'));
    });
  });
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));

  // 1. Đọc tài khoản thử (tuyệt đối không in mật khẩu)
  const tk = docTaiKhoanThu();
  if (!tk) {
    console.error('Chưa có tài khoản thử – chạy: MayChuThu.ps1 Bat');
    process.exit(2);
  }

  // 2. Kiểm tra máy chủ thử
  try {
    const res = await fetch(opts.url);
    if (res.status !== 200) {
      console.error('Máy chủ thử chưa chạy – chạy: powershell -ExecutionPolicy Bypass -File CongCu\\MayChuThu\\MayChuThu.ps1 Bat');
      process.exit(2);
    }
  } catch {
    console.error('Máy chủ thử chưa chạy – chạy: powershell -ExecutionPolicy Bypass -File CongCu\\MayChuThu\\MayChuThu.ps1 Bat');
    process.exit(2);
  }

  // 3. Đọc script kiểm tra giao diện
  const noiDungKt = fs.readFileSync(FILE_KT, 'utf8').replace(/^\uFEFF/, '');
  const danhSachCo = opts.co.map(parseKichThuoc);

  let proc = null;
  let profile = null;
  let ws = null;

  try {
    // 4. Khởi Edge headless
    profile = fs.mkdtempSync(path.join(os.tmpdir(), 'mesthu-edge-'));
    proc = spawn(
      EDGE,
      [
        '--headless=new',
        '--disable-gpu',
        '--no-first-run',
        '--no-default-browser-check',
        '--remote-debugging-port=0',
        '--user-data-dir=' + profile,
        'about:blank'
      ],
      { stdio: 'ignore', detached: opts.giu }
    );
    let spawnErr = null;
    proc.on('error', (e) => {
      spawnErr = e;
    });

    await choCdpSanSang(20000, profile);
    if (spawnErr) throw spawnErr;

    // 5. Kết nối CDP tới target page
    const wsUrl = await layWsUrlTrang(5000);
    const conn = await ketNoiCdp(wsUrl);
    ws = conn.ws;
    const cdp = conn.cdp;

    // 6. Helper evalJs
    const evalJs = async (expression) => {
      const r = await cdp('Runtime.evaluate', {
        expression,
        awaitPromise: true,
        returnByValue: true
      });
      if (r?.exceptionDetails) {
        const msg = r.exceptionDetails.exception?.description || r.exceptionDetails.text || 'Lỗi thực thi JavaScript';
        throw new Error(msg);
      }
      return r?.result?.value;
    };

    // 8. Đăng nhập tài khoản thử
    await cdp('Page.enable');
    await cdp('Runtime.enable');
    await cdp('Page.navigate', { url: opts.url });
    await sleep(2500);

    const loginStatus = await evalJs(
      `fetch('/api/login', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-MES': '1' }, body: JSON.stringify({ userName: ${JSON.stringify(tk.user)}, password: ${JSON.stringify(tk.pw)} }) }).then(r => r.status)`
    );
    if (loginStatus !== 200) {
      console.error(`Đăng nhập tài khoản thử thất bại (HTTP ${loginStatus})`);
      process.exitCode = 2;
      return;
    }

    await cdp('Page.navigate', { url: opts.url });
    await sleep(3000);

    // 9. Chạy kiểm tra theo từng cỡ màn hình
    const thuMucAnh = opts.anh ? taoTenThuMucAnh() : null;
    const ketQuaCo = {};
    let tongLoi = 0;
    let soTrang = 0;

    for (const co of danhSachCo) {
      await cdp('Emulation.setDeviceMetricsOverride', {
        width: co.width,
        height: co.height,
        deviceScaleFactor: 1,
        mobile: co.width < 768
      });
      await cdp('Emulation.setTouchEmulationEnabled', { enabled: co.width < 768 });
      await cdp('Page.reload', {});
      await sleep(3000);

      await evalJs(noiDungKt + '\n;true');

      const ids = opts.trang || (await evalJs('window.__ids'));
      if (!Array.isArray(ids)) {
        throw new Error('Không lấy được danh sách trang để kiểm tra');
      }
      soTrang = ids.length;

      let out = {};
      if (!opts.anh) {
        await evalJs(`__start(${JSON.stringify(ids)}); true`);
        const han = Date.now() + 600000;
        while (true) {
          const xong = await evalJs('window.__done === true');
          if (xong) break;
          if (Date.now() > han) {
            throw new Error(`Quá thời gian chờ kiểm tra cỡ ${co.label} (600s)`);
          }
          await sleep(2000);
        }
        out = (await evalJs('window.__out')) || {};
      } else {
        fs.mkdirSync(thuMucAnh, { recursive: true });
        for (const id of ids) {
          await evalJs(`window.__out1 = null; (async () => { window.__out1 = await __runAudit(${JSON.stringify([id])}); })(); true`);
          const han1 = Date.now() + 120000;
          while (true) {
            const xong1 = await evalJs('window.__out1 !== null');
            if (xong1) break;
            if (Date.now() > han1) {
              throw new Error(`Quá thời gian chờ kiểm tra trang ${id} ở cỡ ${co.label} (120s)`);
            }
            await sleep(1000);
          }
          const out1 = (await evalJs('window.__out1')) || {};
          Object.assign(out, out1);

          const shot = await cdp('Page.captureScreenshot', { format: 'png' });
          const safeId = String(id).replace(/[^a-zA-Z0-9_-]/g, '_');
          const fileAnh = path.join(thuMucAnh, `${co.label}_${safeId}.png`);
          fs.writeFileSync(fileAnh, Buffer.from(shot.data, 'base64'));
        }
      }

      ketQuaCo[co.label] = out;
      const keys = Object.keys(out);
      console.log(`== Cỡ ${co.label}: ${ids.length} trang ==`);
      if (keys.length === 0) {
        console.log('  OK – không lỗi');
      } else {
        for (const k of keys) {
          const dsLoi = Array.isArray(out[k]) ? out[k] : [String(out[k])];
          tongLoi += dsLoi.length;
          console.log(`  ✗ ${k}: ${dsLoi.join(' | ')}`);
        }
      }
    }

    // 10. Tổng kết & lưu JSON kết quả
    const dongTong = `TỔNG: ${soTrang} trang × ${danhSachCo.length} cỡ – ${tongLoi} lỗi` + (opts.anh ? ` (ảnh: ${thuMucAnh})` : '');
    console.log(dongTong);

    fs.mkdirSync(path.dirname(FILE_KQ), { recursive: true });
    fs.writeFileSync(
      FILE_KQ,
      JSON.stringify(
        {
          thoiGian: new Date().toISOString(),
          url: opts.url,
          co: ketQuaCo
        },
        null,
        2
      ),
      'utf8'
    );

    process.exitCode = tongLoi > 0 ? 1 : 0;
  } catch (err) {
    console.error('LỖI: ' + (err?.message || String(err)));
    if (!process.exitCode) process.exitCode = 3;
  } finally {
    if (ws && (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING)) {
      try {
        ws.close();
      } catch {
        // Bỏ qua lỗi khi đóng WebSocket
      }
    }
    if (!opts.giu) {
      if (proc) {
        try {
          // 01/12/2026: proc.kill() / taskkill /T theo PID vẫn để sót Edge con (đã gặp 424 tiến trình, ~20 GB RAM)
          // → tắt mọi msedge có thư mục profile tạm này trong dòng lệnh.
          spawnSync('taskkill', ['/PID', String(proc.pid), '/T', '/F'], { stdio: 'ignore' });
          if (profile) {
            const ten = path.basename(profile).replace(/'/g, '');
            spawnSync('powershell', ['-NoProfile', '-Command',
              "Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object { $_.CommandLine -like '*" + ten + "*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"],
              { stdio: 'ignore', timeout: 20000 });
          }
        } catch {
          // Bỏ qua lỗi khi tắt Edge
        }
      }
      if (profile) {
        await sleep(800);
        try {
          fs.rmSync(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 });
        } catch {
          // Bỏ qua lỗi khi xóa profile tạm
        }
      }
    } else if (proc) {
      proc.unref();
    }
  }
}

main();
