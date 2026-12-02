// So sánh computed style màu sắc giữa 2 bản mau.json (trước và sau chuẩn hóa CSS).
// Chạy: node CongCu/MayChuThu/SoSanhMau.mjs <truoc/mau.json> <sau/mau.json> [--chi-tiet]
import fs from 'node:fs';
import path from 'node:path';

const args = process.argv.slice(2);
const chiTiet = args.includes('--chi-tiet');
const files = args.filter(a => a !== '--chi-tiet');

if (files.length < 2) {
  console.error('Cach dung: node CongCu/MayChuThu/SoSanhMau.mjs <truoc/mau.json> <sau/mau.json> [--chi-tiet]');
  process.exit(2);
}

let truoc, sau;
try {
  truoc = JSON.parse(fs.readFileSync(path.resolve(files[0]), 'utf8'));
  sau = JSON.parse(fs.readFileSync(path.resolve(files[1]), 'utf8'));
} catch (e) {
  console.error('Loi doc file JSON:', e.message);
  process.exit(2);
}

let chiCoTruoc = 0;
let chiCoSau = 0;
const nhom = new Map();
const phanTuKhac = new Set();

const trangTruoc = Object.keys(truoc);
const trangSau = new Set(Object.keys(sau));

for (const trang of trangTruoc) {
  const mapT = truoc[trang] || {};
  if (!trangSau.has(trang)) {
    chiCoTruoc += Object.keys(mapT).length;
    continue;
  }
  const mapS = sau[trang] || {};
  const khoaTruoc = Object.keys(mapT);
  const khoaSauSet = new Set(Object.keys(mapS));

  for (const khoa of khoaTruoc) {
    if (!khoaSauSet.has(khoa)) {
      chiCoTruoc++;
      continue;
    }
    const pT = mapT[khoa] || {};
    const pS = mapS[khoa] || {};
    const allProps = new Set([...Object.keys(pT), ...Object.keys(pS)]);

    for (const prop of allProps) {
      const vT = pT[prop] !== undefined ? pT[prop] : '(khong co)';
      const vS = pS[prop] !== undefined ? pS[prop] : '(khong co)';
      if (vT !== vS) {
        const capKey = `${prop}\0${vT}\0${vS}`;
        let g = nhom.get(capKey);
        if (!g) {
          g = { prop, vT, vS, viDu: [] };
          nhom.set(capKey, g);
        }
        g.viDu.push({ trang, khoa });
        phanTuKhac.add(`${trang}\0${khoa}`);
      }
    }
  }

  for (const khoa of khoaSauSet) {
    if (!(khoa in mapT)) chiCoSau++;
  }
}

for (const trang of trangSau) {
  if (!(trang in truoc)) {
    chiCoSau += Object.keys(sau[trang] || {}).length;
  }
}

console.log(`Khoa chi co o 1 ban (bo qua): ${chiCoTruoc + chiCoSau} (truoc: ${chiCoTruoc}, sau: ${chiCoSau})`);

if (nhom.size === 0) {
  console.log('GIỐNG HỆT: 0 khác biệt');
  process.exit(0);
}

const danhSach = [...nhom.values()].sort((a, b) => b.viDu.length - a.viDu.length);
for (const g of danhSach) {
  console.log(`\n[${g.viDu.length}x] ${g.prop}: ${g.vT} -> ${g.vS}`);
  const gioiHan = chiTiet ? g.viDu.length : Math.min(3, g.viDu.length);
  for (let i = 0; i < gioiHan; i++) {
    console.log(`  ${g.viDu[i].trang}  ${g.viDu[i].khoa}`);
  }
  if (!chiTiet && g.viDu.length > 3) {
    console.log(`  ... (+${g.viDu.length - 3} vi du khac, dung --chi-tiet de xem het)`);
  }
}

console.log(`\nKHÁC BIỆT: ${nhom.size} cặp màu, ${phanTuKhac.size} phần tử`);
process.exit(1);
