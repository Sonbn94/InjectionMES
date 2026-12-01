// Hook Stop (01/12/2026, anh Sơn duyệt): cuối mỗi lượt làm việc tự dọn Edge headless + profile tạm của kiểm thử giao diện
// (%TEMP%\mesthu-*) KHÔNG ĐỤNG TỚI > 30 PHÚT – không đụng lượt kiểm thử đang chạy của phiên khác.
// Lý do: 01/12/2026 sót 424 tiến trình Edge (~20 GB RAM) + 22 GB thư mục tạm.
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { spawnSync } from 'node:child_process';
try { fs.readFileSync(0); } catch { }
const tmp = os.tmpdir(), cut = Date.now() - 30 * 60 * 1000;   // không đụng tới 30 phút (mtime) – ChayKiemTra toàn bộ chạy tới ~10 phút
let old = [];
try {
  old = fs.readdirSync(tmp, { withFileTypes: true })
    .filter(d => d.isDirectory() && d.name.startsWith('mesthu-'))
    .map(d => path.join(tmp, d.name))
    .filter(p => { try { return fs.statSync(p).mtimeMs < cut; } catch { return false; } });
} catch { process.exit(0); }
if (!old.length) process.exit(0);   // thường không có gì → thoát ngay, không mở PowerShell
const names = old.map(p => "'*" + path.basename(p) + "*'").join(',');
spawnSync('powershell', ['-NoProfile', '-Command',
  "$n=@(" + names + "); Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object { $c=$_.CommandLine; $n | Where-Object { $c -like $_ } } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"],
  { stdio: 'ignore', timeout: 30000 });
for (const p of old) { try { fs.rmSync(p, { recursive: true, force: true, maxRetries: 5, retryDelay: 300 }); } catch { } }
process.exit(0);
