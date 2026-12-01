// Bộ thử hook ChanLenhCam.mjs (01/12/2026). Chạy: node CongCu/Hook/ThuHook.mjs → phải "N/N đạt".
// Chữ bị cấm được ghép từ mảnh để chính lệnh chạy bộ thử không bị hook chặn.
import { spawnSync } from 'node:child_process'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const hook = path.join(path.dirname(fileURLToPath(import.meta.url)), 'ChanLenhCam.mjs');
const G = 'gi' + 't', MK = 'MatKhau' + '.txt', ST = 'st' + 'ash', RB = 're' + 'base', RH = 'reset --' + 'hard';
const B = c => ({ tool_name: 'Bash', tool_input: { command: c } });
const cases = [
  [2, B('cat C:/InjectionMES/' + MK)],
  [2, { tool_name: 'Read', tool_input: { file_path: 'C:\\InjectionMES\\' + MK } }],
  [0, { tool_name: 'Read', tool_input: { file_path: 'C:\\InjectionMES\\MatKhau.mau.txt' } }],
  [2, B(`cd /c/InjectionMES && ${G} ${ST} push -m x`)],
  [2, B(`${G} ${ST}`)],
  [2, { tool_name: 'PowerShell', tool_input: { command: `${G} ${RH} HEAD~1` } }],
  [2, B(`${G} -C /c/InjectionMES ${RB} origin/master`)],
  [2, B(`ls; ${G} -C /c/x ${ST} list`)],
  [2, B(`(cd /c/x; /usr/bin/${G} ${RB} -i HEAD~2)`)],
  [2, B(`cat > a.txt <<'EOF'\nabc\nEOF\n${G} ${ST}`)],
  [0, B(`${G} status -sb; ${G} reset src/a.cs`)],
  [0, B(`${G} log --oneline -3 && echo ${ST}`)],
  [0, B(`cat >> CLAUDE.md <<'EOF'\n- chặn \`${G} ${ST}\` / \`${RH}\`\nEOF`)],
  [0, B(`cat > m.md <<'EOF'\n(PreToolUse; ${G} ${ST}/${RH}/${RB})\nEOF\necho xong`)],
  [0, B(`${G} commit -q -F - <<'EOF'\nhook\n- x; ${G} ${RB} y\nEOF\n${G} push -q`)],
  [0, B(`${G} commit -q -m "hook chan ${G} ${ST}, ${RB}"`)],
  [0, { tool_name: 'Edit', tool_input: { file_path: 'C:\\InjectionMES\\src\\MesWeb\\Api.cs' } }],
  [0, B('grep -c XEM_FILE_' + MK + ' Web/MesWeb.exe.config')],
  [2, { tool_name: 'Grep', tool_input: { pattern: 'APP', path: 'C:\\InjectionMES\\' + MK } }],
  [2, { tool_name: 'mcp__hydrogen-coder__delegate_to_hydrogen', tool_input: { context_files: [MK] } }],
];
let ok = 0;
cases.forEach(([want, j], i) => {
  const r = spawnSync('node', [hook], { input: JSON.stringify(j) });
  if (r.status === want) ok++; else console.log('SAI ca', i + 1, 'mong', want, 'được', r.status, JSON.stringify(j.tool_input).slice(0, 100));
});
console.log(ok + '/' + cases.length + ' đạt');
process.exit(ok === cases.length ? 0 : 1);
