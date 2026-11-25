#Requires -RunAsAdministrator
# CẬP NHẬT 1 LẦN: (1) kéo bản mới từ GitHub an toàn  (2) cài LẦN LƯỢT mọi gói mới trong CapNhat\ (gói mới nhất trước, như CAP_NHAT cũ).
# Gọi từ CAP_NHAT.bat.  "CAP_NHAT.bat nogit" = bỏ bước 1.
#
# Bước 1 KHÔNG dùng "git pull"/"git stash" cho cả thư mục (18/11/2026: stash đã trả Web\wwwroot\app.js về bản cũ):
#   - File CAP_NHAT tự ghi (LICH_SU_CAP_NHAT.md, KetQua\*) : cất riêng rồi trả lại sau khi cập nhật.
#   - File chương trình đang chạy (Collector\*.exe, Web\...) đã đổi trên server:
#       giống hệt bản GitHub mới  -> giữ nguyên, không ghi lại (exe đang chạy bị khóa)
#       khác bản GitHub mới       -> DỪNG, không ghi đè, báo Claude.
#   - Còn lại: chỉ ghi các file thay đổi giữa bản cũ và bản mới.
#   - File riêng của server ($KeepLocal, vd MatKhau.txt): đã có trên server thì KHÔNG BAO GIỜ ghi đè / xóa,
#     kể cả khi GitHub đổi hoặc gỡ file đó khỏi git (19/11/2026, chuẩn bị đưa MatKhau.txt ra khỏi git).
# Kết quả: C:\InjectionMES\KetQua\CapNhat_TatCa_ketqua.txt (gồm cả kết quả từng gói).
param([string]$Mode = '', [string]$Root = 'C:\InjectionMES', [switch]$SkipInstall)
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Out = "$Root\KetQua\CapNhat_TatCa_ketqua.txt"
New-Item "$Root\KetQua" -ItemType Directory -Force | Out-Null
Set-Content $Out "CẬP NHẬT TẤT CẢ – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }

$KeepLocal = @('MatKhau.txt')   # file riêng của server: có rồi thì không ghi đè / xóa

$script:gitExit = 0
function G {
    $o = & git -c 'safe.directory=*' -c core.quotepath=off -C $Root @args 2>&1 | ForEach-Object { "$_" }
    $script:gitExit = $LASTEXITCODE
    return $o
}

function Update-FromGit {
    W '1. Kéo bản mới từ GitHub'
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { W '   [LỖI] Không tìm thấy git trên server.'; return $false }
    $o = G fetch origin
    if ($gitExit -ne 0) { W "   [LỖI] git fetch: $($o -join ' | ')"; return $false }
    $old = "$(G rev-parse HEAD)".Trim()
    $new = "$(G rev-parse origin/master)".Trim()
    if ($old -eq $new) { W "   Đã là bản mới nhất ($($old.Substring(0,7)))."; return $true }
    G merge-base --is-ancestor $old $new | Out-Null
    if ($gitExit -ne 0) { W "   [LỖI] Bản trên server có commit riêng / lệch nhánh với GitHub – không tự cập nhật. Báo Claude."; return $false }

    $changed = @(G diff --name-only $old $new | Where-Object { $_ -ne '' })
    $dirty = @(G status --porcelain --untracked-files=no | Where-Object { $_.Length -gt 3 } | ForEach-Object { $_.Substring(3).Trim('"') })
    $isLog = { param($p) $p -eq 'LICH_SU_CAP_NHAT.md' -or $p -eq 'TaiLieu/LICH_SU_CAP_NHAT.md' -or $p -like 'KetQua/*' }
    $same = @(); $bad = @(); $logs = @()
    foreach ($d in $dirty) {
        if ($changed -notcontains $d) { continue }                         # bản mới không đụng file này -> giữ nguyên thay đổi trên server
        if ($KeepLocal -contains $d) { continue }                          # file riêng của server -> giữ, không tính là xung đột
        if (& $isLog $d) { $logs += $d; continue }
        $mine = "$(G hash-object -- $d)".Trim()
        $theirs = "$(G rev-parse "${new}:$d")".Trim()
        if ($gitExit -eq 0 -and $mine -eq $theirs) { $same += $d } else { $bad += $d }
    }
    if ($bad.Count -gt 0) {
        W '   [DỪNG] Các file sau trên server khác cả bản cũ lẫn bản GitHub mới – không ghi đè chương trình đang chạy:'
        $bad | ForEach-Object { W "     - $_" }
        W '   Báo Claude danh sách này. Chưa thay đổi gì.'
        return $false
    }
    $stashed = $false
    if ($logs.Count -gt 0) {
        $o = G stash push -m 'capnhat-log' -- @logs
        if ($gitExit -ne 0) { W "   [LỖI] Không cất được file nhật ký: $($o -join ' | ')"; return $false }
        $stashed = $true
        W "   Cất tạm file nhật ký: $($logs -join ', ')"
    }
    G reset -q --mixed $new | Out-Null                                    # HEAD + index = bản mới; chưa đụng file nào
    $n = 0
    foreach ($f in $changed) {
        if ($same -contains $f) { continue }                              # đã đúng bản mới (vd exe đang chạy)
        if ($KeepLocal -contains $f -and (Test-Path (Join-Path $Root $f))) { W "   Giữ nguyên file riêng của server: $f"; continue }
        G cat-file -e "${new}:$f" | Out-Null
        if ($gitExit -eq 0) {
            $o = G checkout -- $f
            if ($gitExit -ne 0) { W "   [LỖI] Không ghi được $f : $($o -join ' | ')" } else { $n++ }
        }
        elseif (Test-Path (Join-Path $Root $f)) { Remove-Item (Join-Path $Root $f) -Force; $n++ }
    }
    if ($stashed) {
        $o = G stash pop
        if ($gitExit -ne 0) {
            foreach ($l in $logs) { G checkout HEAD -- $l | Out-Null }
            W '   [CHÚ Ý] Không ghép lại được file nhật ký – đã lấy bản GitHub; dòng "Đã cài" cũ vẫn còn trong "git stash list" (không ảnh hưởng chương trình).'
        }
        else { W '   Đã trả lại file nhật ký.' }
    }
    W "   Đã cập nhật $($old.Substring(0,7)) -> $($new.Substring(0,7)): ghi $n file, giữ $($same.Count) file đã đúng bản mới."
    G log --oneline "$old..$new" | ForEach-Object { W "     $_" }
    return $true
}

$gitOk = $true
if ($Mode -ne 'nogit') { $gitOk = Update-FromGit } else { W '1. Bỏ qua bước kéo GitHub (nogit).' }
if (-not $gitOk) { W ''; W 'KẾT QUẢ: DỪNG ở bước kéo GitHub – chưa cài gói nào.'; exit 1 }
if ($SkipInstall) { W 'KẾT QUẢ: chỉ kéo GitHub (SkipInstall).'; exit 0 }

# ---------------------------------------------------------------- 2. Cài mọi gói mới
W ''
W '2. Cài gói cập nhật mới'
$ps = "$Root\Scripts\CapNhat.ps1"
$done = 0
# dọn thư mục gói chỉ còn DA_CAI.txt / rỗng (gói cũ đã chuyển vào LuuTru\GoiCapNhat_*, git không xóa thư mục trống)
Get-ChildItem "$Root\CapNhat" -Directory -ErrorAction SilentlyContinue | Where-Object { -not (Get-ChildItem $_.FullName -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'DA_CAI.txt' }) } |
    ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue; W "   Dọn thư mục gói trống: $($_.Name)" }
for ($i = 0; $i -lt 50; $i++) {
    $pend = @(Get-ChildItem "$Root\CapNhat" -Directory -ErrorAction SilentlyContinue |
              Where-Object { -not (Test-Path (Join-Path $_.FullName 'DA_CAI.txt')) } | Sort-Object Name)
    if ($pend.Count -eq 0) { if ($done -eq 0) { W '   Không có gói mới (mọi gói đã cài).' }; break }
    $p = $pend[-1]                                                         # mới nhất trước (giống CAP_NHAT cũ)
    W ''
    W "===== Gói $($p.Name) (còn $($pend.Count) gói) ====="
    & powershell -NoProfile -ExecutionPolicy Bypass -File $ps -Pkg $p.FullName
    $code = $LASTEXITCODE
    if (Test-Path "$Root\KetQua\CapNhat_ketqua.txt") { Get-Content "$Root\KetQua\CapNhat_ketqua.txt" -Encoding UTF8 | ForEach-Object { Add-Content $Out "   $_" -Encoding UTF8 } }
    $da = Join-Path $p.FullName 'DA_CAI.txt'
    if ($code -ne 0 -or -not (Test-Path $da)) { W "[LỖI] Gói $($p.Name) chưa cài được – DỪNG, các gói còn lại chưa cài."; exit 1 }
    if ((Get-Content $da -Raw -Encoding UTF8) -match 'CÓ LỖI') { W "[LỖI] Gói $($p.Name) cài có lỗi – DỪNG, các gói còn lại chưa cài."; exit 1 }
    W "   Gói $($p.Name): THÀNH CÔNG"
    $done++
}
W ''
W "KẾT QUẢ: THÀNH CÔNG – đã cài $done gói."
W "Đã lưu: $Out"
