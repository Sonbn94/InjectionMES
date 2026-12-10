# -*- coding: utf-8 -*-
"""
Giao việc cho Gemini 4 Hydrogen CHẠY NỀN (30/11/2026) – Kỹ sư trưởng (Claude) làm việc khác song song trong lúc Hydrogen viết code.

Dùng chung đúng hàm delegate_to_hydrogen / rollback_hydrogen_changes của MCP (C:\\Tools\\mcp-servers\\hydrogen_coder_mcp.py):
cùng snapshot, cùng khóa 1 lượt / repo, cùng MSBuild + node --check, cùng báo cáo + git diff.

  GiaoViec.bat giao <dac_ta.json>   → ghi báo cáo vào <dac_ta>.ketqua.txt (và in ra màn hình)
  GiaoViec.bat hoantac              → hoàn tác lượt gần nhất (từ snapshot, KHÔNG dùng git reset)
  GiaoViec.bat hoi <hoi.json>       → hỏi Hydrogen CHỈ ĐỌC (khảo sát / tìm vị trí sửa / review diff), trả lời ở <hoi>.traloi.txt
                                      – không khóa, chạy song song được với lượt "giao" (01/12/2026)

dac_ta.json: {"task_spec": "...", hoặc "task_spec_file": "duong_dan.md",
              "target_files": ["src/..."], "context_files": [...], "model": "gemini-4-hydrogen-medium"}
"""
import json
import sys
import time
from pathlib import Path

sys.path.insert(0, r"C:\Tools\mcp-servers")
import hydrogen_coder_mcp as hc  # noqa: E402

REPO = r"C:\InjectionMES"


def giao(spec_path: Path) -> int:
    spec = json.loads(spec_path.read_text(encoding="utf-8-sig"))
    task = spec.get("task_spec") or ""
    if spec.get("task_spec_file"):
        f = Path(spec["task_spec_file"])
        if not f.is_absolute():
            f = spec_path.parent / f
        task = f.read_text(encoding="utf-8-sig")
    if not task.strip() or not spec.get("target_files"):
        print("Thiếu task_spec / target_files trong " + str(spec_path))
        return 2
    t0 = time.time()
    rep = hc.delegate_to_hydrogen(REPO, task, spec["target_files"], spec.get("context_files"), spec.get("model"))
    if rep.startswith("Tu choi"):   # bị khóa / chặn bảo mật: KHÔNG ghi đè báo cáo của lượt đang chạy
        print(rep)
        return 1
    rep +="\n\n[GiaoViec.py] Tổng thời gian chạy nền: %.0fs" % (time.time() - t0)
    out = spec_path.with_suffix(".ketqua.txt")
    out.write_text(rep, encoding="utf-8")
    print(rep)
    print("\nĐã ghi: " + str(out))
    return 0 if "[LOI]" not in rep and "Tu choi" not in rep and "Loi khi chay" not in rep else 1


HOI_PROMPT = (
    "Ban la **Ky su phan tich (Gemini 4 Hydrogen)** tro giup Ky su truong (Claude) cua he thong InjectionMES (C# .NET 4.8, SQL Server, Vanilla JS app.js rat lon).\n"
    "CHE DO CHI DOC: TUYET DOI KHONG sua / tao / xoa file nao, KHONG chay lenh shell/terminal (bi tu choi). Chi dung cong cu xem file theo khoang dong va tim kiem.\n"
    "Khong doc, khong nhac noi dung file mat khau cua du an.\n"
    "TRA LOI: tieng Viet, ngan gon, dung trong tam cau hoi, toi da {max_dong} dong. Moi khang dinh ve code PHAI kem `duong/dan/file:so_dong` "
    "dang text tron (KHONG dung link markdown, KHONG file:///), va khi de xuat sua thi trich 1-3 dong code goc lam moc (de Claude dung lam old_string). Khong chep lai doan code dai, khong lap lai cau hoi. "
    "Chua chac thi ghi 'can kiem'.\n\n"
    "FILE NEN DOC (theo khoang dong neu file lon):\n{files}\n\n"
    "CAU HOI / VIEC CAN PHAN TICH:\n{cau_hoi}\n"
)


def hoi(spec_path: Path) -> int:
    """Hỏi Hydrogen CHỈ ĐỌC (agy --mode plan): khảo sát code, tìm vị trí sửa, review diff… (01/12/2026).
    Không sửa file → KHÔNG dùng khóa running.lock, chạy song song được với lượt 'giao' đang sửa code.
    spec: {"cau_hoi" | "cau_hoi_file", "files": [...], "model", "effort", "max_dong"}  → trả lời ghi vào <spec>.traloi.txt"""
    spec = json.loads(spec_path.read_text(encoding="utf-8-sig"))
    q = spec.get("cau_hoi") or ""
    if spec.get("cau_hoi_file"):
        f = Path(spec["cau_hoi_file"])
        if not f.is_absolute():
            f = spec_path.parent / f
        q = f.read_text(encoding="utf-8-sig")
    if not q.strip():
        print("Thiếu cau_hoi / cau_hoi_file trong " + str(spec_path))
        return 2
    files = [p for p in (spec.get("files") or []) if not hc.is_blocked_path(p)]
    if "matkhau.txt" in q.lower().replace("xem_file_matkhau.txt", ""):
        print("Tu choi bao mat: cau hoi nhac toi file mat khau.")
        return 1
    agy = hc.get_agy_bin()
    if not agy:
        print("Khong tim thay agy CLI")
        return 1
    prompt = HOI_PROMPT.format(max_dong=int(spec.get("max_dong") or 25),
                               files="\n".join("- " + p for p in files) or "- (tu tim theo cau hoi)", cau_hoi=q)
    m = spec.get("model") or "gemini-4-hydrogen-high"
    # 10/12/2026: model Claude/GPT trong agy bị chặn ở --mode plan (đòi quyền "command") → dùng accept-edits, prompt cấm sửa, so git status bên dưới
    cmd = [agy, "--model", m, "--mode", "accept-edits" if m.startswith(("claude-", "gpt-")) else "plan"] + (["--disable-slash-commands"] if m.startswith(("claude-", "gpt-")) else []) + [   # Gemini: KHÔNG thêm --disable-slash-commands (agy báo --mode plan mất tác dụng); Claude/GPT: cần cờ này mới đọc file được
           "--output-format", "text", "--print-timeout", "600s", "--add-dir", str(spec_path.parent)]
    if spec.get("effort"):
        cmd += ["--effort", str(spec["effort"])]
    cmd += ["-p", prompt]
    before = hc.get_git_status_files(REPO)
    t0 = time.time()
    code, out = hc.run_cmd(cmd, REPO, timeout=630)
    after = hc.get_git_status_files(REPO)
    canh_bao = ""
    if after != before:   # chế độ plan không được sửa – nếu có thay đổi (có thể do phiên khác) thì báo để Claude kiểm
        diff = sorted(set(after.items()) ^ set(before.items()))
        canh_bao = "\n[CANH BAO] git status thay doi trong luc hoi (kiem tra, co the do phien khac): " + ", ".join(p for p, _ in diff)[:400]
    rep = "%s\n\n[GiaoViec.py hoi] exit=%s, %.0fs, model=%s%s" % (out.strip(), code, time.time() - t0, spec.get("model") or "gemini-4-hydrogen-high", canh_bao)
    outp = spec_path.with_suffix(".traloi.txt")
    outp.write_text(rep, encoding="utf-8")
    print(rep)
    print("\nĐã ghi: " + str(outp))
    return 0 if code == 0 else 1


def main() -> int:
    if len(sys.argv) >= 3 and sys.argv[1] == "giao":
        return giao(Path(sys.argv[2]).resolve())
    if len(sys.argv) >= 3 and sys.argv[1] == "hoi":
        return hoi(Path(sys.argv[2]).resolve())
    if len(sys.argv) >= 2 and sys.argv[1] == "hoantac":
        print(hc.rollback_hydrogen_changes(REPO))
        return 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main())
