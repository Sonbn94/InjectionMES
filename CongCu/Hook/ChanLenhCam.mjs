// Hook PreToolUse (01/12/2026, anh Sơn duyệt): chặn cứng các điều CẤM trong CLAUDE.md
//  - mọi thao tác với file mật khẩu MatKhau.txt (cho phép MatKhau.mau.txt)
//  - git stash / git reset --hard / git rebase
// Trả mã 2 + thông báo stderr → Claude Code chặn lệnh và báo lại cho Claude.
import fs from 'node:fs';
let raw = '';
try { raw = fs.readFileSync(0, 'utf8'); } catch { process.exit(0); }
let j; try { j = JSON.parse(raw); } catch { process.exit(0); }
const ti = j.tool_input || {};
// Bash/Read/Edit/Write: chỉ xét lệnh + đường dẫn (nội dung ghi ra file được phép nhắc tên file trong tài liệu).
// Grep/Glob/MCP (vd delegate_to_hydrogen context_files): xét toàn bộ tham số.
const full = /^(Bash|PowerShell|Read|Edit|Write|NotebookEdit)$/.test(j.tool_name || '') ? '' : JSON.stringify(ti);
const text = [ti.command, ti.file_path, ti.path, ti.notebook_path, full].filter(Boolean).join('\n');
if (!text) process.exit(0);
// git chỉ tính khi ở VỊ TRÍ LỆNH (đầu dòng hoặc sau ; & | ( ), không tính khi nằm trong chuỗi / tài liệu (vd `git stash` trong heredoc).
const G = String.raw`(?:^|[;&|(]|\n)\s*(?:\S*[\\/])?git(?:\.exe)?\b[^\n|;&\x60"']*`;
const rules = [
  [/(?<!XEM_FILE_)MatKhau(?!\.mau)\.txt/i, 'CLAUDE.md cấm đọc / in / sửa / commit MatKhau.txt (chỉ dùng MatKhau.mau.txt hoặc placeholder XEM_FILE_MatKhau.txt).', true],
  [new RegExp(G + String.raw`\bstash\b`, 'i'), 'CLAUDE.md cấm git stash trên server.'],
  [new RegExp(G + String.raw`\breset\b[^\n|;&]*--hard\b`, 'i'), 'CLAUDE.md cấm git reset --hard trên server.'],
  [new RegExp(G + String.raw`\brebase\b`, 'i'), 'CLAUDE.md cấm git rebase trên server.'],
];
// Bỏ thân heredoc (<<'EOF' … EOF) – đó là dữ liệu ghi ra file, không phải lệnh
const cmdOnly = String(ti.command || '').replace(/<<-?\s*(['"]?)(\w+)\1[^\n]*\n[\s\S]*?\n\s*\2\s*(?=\n|$)/g, '<<heredoc');
for (const [re, msg, anyField] of rules) {
  if (re.test(anyField ? text : cmdOnly)) { process.stderr.write('BỊ CHẶN bởi hook dự án InjectionMES: ' + msg + '\n'); process.exit(2); }
}
process.exit(0);
