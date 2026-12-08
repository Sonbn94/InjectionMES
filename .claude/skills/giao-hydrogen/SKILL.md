---
name: giao-hydrogen
description: Dùng Gemini 4 Hydrogen tối đa để tiết kiệm token Claude trong InjectionMES – Hydrogen khảo sát code (chỉ đọc), sửa code, review diff, viết tài liệu; Claude chỉ điều phối + quyết định. Dùng cho MỌI việc sửa code / SQL / tài liệu, khi cần tìm hiểu code, khi review, hoặc khi người dùng nói "giao Hydrogen".
---

# Hydrogen trước – Claude điều phối (anh Sơn 01/12/2026: hạn mức Hydrogen còn rất nhiều, token Claude phải giảm)

Nguyên tắc: **việc gì Hydrogen làm được thì giao Hydrogen**. Claude KHÔNG tự đọc file lớn, KHÔNG tự viết code dài, KHÔNG tự review dòng-từng-dòng. Claude: hiểu yêu cầu anh Sơn → hỏi Hydrogen → viết đặc tả ngắn → giao → đọc báo cáo ngắn → kiểm thử → báo cáo. Chi tiết lịch sử: `.agents/skills/tech-lead-coder/SKILL.md`, `CongCu/Hydrogen/README.md`.

## Hai lệnh
| Lệnh | Việc | Khóa | Kết quả |
|---|---|---|---|
| `GiaoViec.bat hoi <hoi.json>` | CHỈ ĐỌC (`agy --mode plan`): khảo sát, tìm vị trí sửa + dòng neo, chẩn đoán, review diff, so đặc tả | không – chạy song song được | `<hoi>.traloi.txt` |
| `GiaoViec.bat giao <giao.json>` | SỬA / TẠO file trong `target_files` + MSBuild + `node --check` + diff | 1 lượt / repo | `<giao>.ketqua.txt` |

Chạy bằng Bash `run_in_background`: `cmd //c "C:\\InjectionMES\\CongCu\\Hydrogen\\GiaoViec.bat hoi|giao <đường dẫn json>"`. Thời gian đo 01/12: `hoi` ~55 s, `giao` 1–6 phút. Trong lúc chờ: chạy `hoi` khác, chuẩn bị kịch bản thử, SQL lên MES_THU… Không đoán kết quả – chờ thông báo.

`hoi.json` (viết bằng **Write tool**, đường dẫn `/`):
```json
{ "cau_hoi": "…" ,  "files": ["src/MesWeb/wwwroot/app.js", "src/MesWeb/X.cs"], "model": "gemini-4-hydrogen-high", "max_dong": 15 }
```
(câu hỏi dài → `"cau_hoi_file": "….md"`; có thể thêm `"effort": "high"`). Câu trả lời luôn kèm `file:dòng` + dòng code neo.

`giao.json`: `{ "task_spec_file": "…_spec.md", "target_files": [...], "context_files": [".claude/skills/giao-hydrogen/references/QUY_TAC_GON.md", ...], "model": "gemini-4-hydrogen-high|medium" }`.

**Quy tắc sửa gọn (anh Sơn duyệt giữ 02/12/2026):** mỗi lượt `giao` luôn đính `references/QUY_TAC_GON.md` (thang chọn cách làm, không bao giờ cắt, kiểm tra kèm, 3 dòng cuối báo cáo). Kết quả thử: `references/DO_GON.md`.

**Cấm trong cả hai**: nhắc tên file mật khẩu (GiaoViec từ chối cả lượt). JSON viết bằng Write tool (heredoc bash làm hỏng `\\`).

## Tăng tốc (đo 02/12/2026 – thời gian gần hết nằm ở agy dò code, build / kiểm tra 0–1 s)
- Câu hỏi hẹp (1 file + tên hàm) 21–24 s; câu rộng (cả thư mục) 116–146 s; model high ≈ medium; `--effort` xung đột với model có hậu tố → không dùng.
- **Bỏ `hoi`** khi Claude tìm được vị trí bằng 1–2 lệnh `grep -n` (tên hàm, chuỗi hiển thị, mã lý do…). Chỉ `hoi` khi chưa biết code nằm đâu / cần hiểu luồng nhiều file.
- **Đặc tả có neo**: file:dòng (~), tên hàm, dòng code neo nguyên văn → Hydrogen sửa thẳng, không dò. `files` / `context_files` chỉ file cần, KHÔNG đưa thư mục.
- **Song song**: trong lúc `giao` chạy → chụp ảnh trước, DongBo, viết LyDo, chuẩn bị kịch bản.
- Không nhắc tên file mật khẩu trong đặc tả / lệnh (GiaoViec + hook chặn cả lượt) – viết "file bí mật".

## Quy trình mỗi yêu cầu
1. **Khảo sát = `hoi`** (thay cho Claude grep/sed đọc code): "chức năng X nằm ở đâu, dữ liệu từ API/bảng nào, muốn làm Y thì sửa những chỗ nào (file:dòng + neo), rủi ro / edge-case gì". Nhiều câu độc lập → nhiều `hoi` chạy song song. Claude chỉ tự `grep -n` 1 lần khi cần xác minh 1 neo.
2. **Đặc tả** (`scratchpad/<viec>_spec.md`, ngắn): yêu cầu nghiệp vụ + quyết định của anh Sơn + vị trí lấy từ câu trả lời `hoi` + ràng buộc (C# 7.3 / .NET 4.8 / 0 NuGet; SQL tham số hóa; JS `h()`/`numInput`/`min-height:0`/không chữ hướng dẫn) + edge-case + **giao luôn phần tài liệu**: HDSD `huongdan.html`, mục mới đầu `TaiLieu/LICH_SU_CAP_NHAT.md` (theo mẫu skill `dong-goi-cai-dat`), kịch bản thử `CongCu/MayChuThu/KichBan/<viec>.mjs` cho `ThuTay.mjs`. SQL mới: số kế tiếp, `USE MES;`, idempotent, GRANT, dòng trong `THU_TU_CAI_DAT.txt`.
3. **Giao** (`giao`). `medium` cho sửa theo mẫu ≤ 40 dòng; `high` cho logic mới. Sửa file lớn (app.js) ≤ ~80 dòng / lượt – việc lớn chia lượt, lượt sau chạy ngay khi lượt trước xong.
4. **Review = `hoi`**: Claude lưu diff `git diff -- <files> > scratchpad/<viec>.diff`, rồi `hoi` với `files: [đường dẫn .diff, file đặc tả, file nguồn]` + câu hỏi "diff có đúng đặc tả không, lỗi C# 7.3 / SQL / quyền / JS / edge-case nào (file:dòng)". Claude chỉ đọc `[OK] MSBUILD`/`[OK] JAVASCRIPT` + `head` báo cáo + câu trả lời review – KHÔNG đọc cả diff dài. Kiểm BOM file mới (`head -c 6 | od -An -tx1`).
5. **Sửa lỗi review = `giao` lần nữa** (đặc tả = danh sách lỗi từ review), tối đa 3 vòng; sai hướng → `GiaoViec.bat hoantac`.
6. Kiểm thử (skill `thu-may-chu-thu`) → đóng gói (skill `dong-goi-cai-dat`).

## Khi nào Claude tự sửa
Chỉ ≤ 5 dòng hiển nhiên (CLAUDE.md). Hydrogen hết hạn mức (agy báo quota / rate limit) → giao subagent `general-purpose` `model: sonnet` cùng đặc tả (cấm commit/cài/dừng service), Claude review. Ghi rõ trong báo cáo phần nào Claude / Sonnet sửa và vì sao.

## Đo hiệu quả
Mỗi lượt có dòng thời gian trong báo cáo. Lượt `giao` > 6 phút hoặc `hoi` trả lời sai neo → đặc tả / câu hỏi thiếu phạm vi (thêm khoảng dòng, tên hàm).
