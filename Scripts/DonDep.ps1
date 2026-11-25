#Requires -RunAsAdministrator
# DỌN DẸP C:\InjectionMES – bản 2 (18/11/2026). Liệt kê trước, gõ Y mới thực hiện. Kết quả: C:\InjectionMES\KetQua\DonDep_ketqua.txt
#  1. XÓA : file chương trình (Web\, Collector\, Grafana\) trong các gói CapNhat\ đã cài (giữ LyDo.txt, DA_CAI.txt, *.sql làm hồ sơ);
#           bản sao lưu cũ trong Backup\ (giữ 2 lần gần nhất + lần gần nhất có Web / Collector / Grafana); thư mục sao lưu rỗng;
#           log > 60 ngày trong Web\Logs, Collector\Logs; file rác (*.tmp, Thumbs.db, ~$*).
#  2. CHUYỂN: Web\MesWeb.exe.config.bak_* → Backup\CauHinh_Web\ ; kết quả công cụ đã chạy → KetQua\LuuTru\ ;
#           file của gói hoãn 2026-11-18c (DanhSachKhuon_DaNap.csv, TongHop_Khuon_DienCavityCycle.xlsx) → Data\LuuTru\.
#  3. ĐỒNG BỘ bin\Release = bản đang chạy (Web: exe + config + wwwroot; Collector: exe + config + dll) để install_service.bat không cài bản cũ.
# KHÔNG đụng: MatKhau.txt, README.md, LICH_SU_CAP_NHAT.md, CAP_NHAT.bat, DON_DEP.bat, Web\ + Collector\ đang chạy, Database\, Scripts\,
#             CongCu\, src\, Grafana\ (gồm BanXuat), Data\ (trừ 2 file trên), KetQua\ToiUu2_KhoiPhuc.ps1, KetQua\InjectionMES-CA.cer.
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Root = 'C:\InjectionMES'
New-Item "$Root\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$Root\KetQua\DonDep_ketqua.txt"
Set-Content $Out "DỌN DẸP C:\InjectionMES (bản 2) – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
function SizeOf($p) {
    if (-not (Test-Path -LiteralPath $p)) { return 0 }
    $it = Get-Item -LiteralPath $p -Force
    if ($it.PSIsContainer) { $s = (Get-ChildItem -LiteralPath $p -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum; if ($s) { return $s } else { return 0 } }
    return $it.Length
}
function Rel($p) { $p.Substring($Root.Length + 1) }
$before = SizeOf $Root

# ================================================================ 1. danh sách XÓA
$del = New-Object System.Collections.ArrayList
# 1a. gói cập nhật đã cài: bỏ file chương trình
Get-ChildItem "$Root\CapNhat" -Directory -ErrorAction SilentlyContinue | Where-Object { Test-Path (Join-Path $_.FullName 'DA_CAI.txt') } | ForEach-Object {
    foreach ($sub in 'Web', 'Collector', 'Grafana') { $p = Join-Path $_.FullName $sub; if (Test-Path $p) { [void]$del.Add($p) } } }
# 1b. sao lưu: giữ 2 lần gần nhất + lần gần nhất có từng loại
$bk = @(Get-ChildItem "$Root\Backup" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'CauHinh_Web' } | Sort-Object CreationTime -Descending)
$keep = @{}
$bk | Select-Object -First 2 | ForEach-Object { $keep[$_.FullName] = 1 }
foreach ($kind in 'Web', 'Collector', 'Grafana') {
    $k = $bk | Where-Object { Test-Path (Join-Path $_.FullName $kind) } | Select-Object -First 1
    if ($k) { $keep[$k.FullName] = 1 }
}
foreach ($b in $bk) {
    $empty = -not (Get-ChildItem -LiteralPath $b.FullName -Recurse -File -Force -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($empty -or -not $keep.ContainsKey($b.FullName)) { [void]$del.Add($b.FullName) }
}
# 1c. log cũ + file rác
$limit = (Get-Date).AddDays(-60)
foreach ($lg in "$Root\Web\Logs", "$Root\Collector\Logs") {
    Get-ChildItem $lg -File -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt $limit } | ForEach-Object { [void]$del.Add($_.FullName) } }
Get-ChildItem $Root -Recurse -File -Force -Include '*.tmp', 'Thumbs.db', '~$*' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notlike "$Root\src\*" } | ForEach-Object { [void]$del.Add($_.FullName) }

# ================================================================ 2. danh sách CHUYỂN
$mv = New-Object System.Collections.ArrayList     # mỗi phần tử: @(nguồn, thư mục đích)
Get-ChildItem "$Root\Web" -File -Filter 'MesWeb.exe.config.bak_*' -ErrorAction SilentlyContinue | ForEach-Object { [void]$mv.Add(@($_.FullName, "$Root\Backup\CauHinh_Web")) }
$kqKeep = 'CapNhat_ketqua.txt', 'DonDep_ketqua.txt', 'ToiUu2_KhoiPhuc.ps1', 'InjectionMES-CA.cer'
Get-ChildItem "$Root\KetQua" -File -ErrorAction SilentlyContinue | Where-Object { $kqKeep -notcontains $_.Name } | ForEach-Object { [void]$mv.Add(@($_.FullName, "$Root\KetQua\LuuTru")) }
if (Test-Path "$Root\KetQua\QuetHeThong") { [void]$mv.Add(@("$Root\KetQua\QuetHeThong", "$Root\KetQua\LuuTru")) }
foreach ($f in 'DanhSachKhuon_DaNap.csv', 'TongHop_Khuon_DienCavityCycle.xlsx') { if (Test-Path "$Root\Data\$f") { [void]$mv.Add(@("$Root\Data\$f", "$Root\Data\LuuTru")) } }

# ================================================================ in danh sách
W 'SẼ XÓA:'
$tot = 0
foreach ($p in $del) { $s = SizeOf $p; $tot += $s; W ("   {0,10:N0} KB  {1}" -f ($s / 1KB), (Rel $p)) }
if ($del.Count -eq 0) { W '   (không có)' }
W ("   Tổng: {0:N1} MB" -f ($tot / 1MB))
W 'SẼ CHUYỂN:'
foreach ($m in $mv) { W "   $(Rel $m[0])  →  $(Rel $m[1])\" }
if ($mv.Count -eq 0) { W '   (không có)' }
W 'SẼ ĐỒNG BỘ bin\Release = bản đang chạy (Web: MesWeb.exe, MesWeb.exe.config, wwwroot\ ; Collector: exe, config, *.dll)'
W 'GIỮ BACKUP:'; foreach ($k in $keep.Keys) { W "   $(Rel $k)" }
W 'GIỮ NGUYÊN: MatKhau.txt, README.md, LICH_SU_CAP_NHAT.md, CAP_NHAT.bat, Web\ + Collector\ đang chạy, Database\, Scripts\, CongCu\, src\, Grafana\, Data\ (trừ 2 file trên), ToiUu2_KhoiPhuc.ps1, InjectionMES-CA.cer.'
Write-Host ''
$ans = Read-Host 'Gõ Y rồi Enter để thực hiện (phím khác = hủy)'
if ($ans -ne 'Y' -and $ans -ne 'y') { W 'ĐÃ HỦY – không thay đổi gì.'; exit 0 }

# ================================================================ thực hiện
$ok = $true
foreach ($p in $del) {
    try { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction Stop; W "   - đã xóa $(Rel $p)" }
    catch { $ok = $false; W "   [LỖI] không xóa được $(Rel $p) : $($_.Exception.Message)" }
}
foreach ($m in $mv) {
    try {
        New-Item $m[1] -ItemType Directory -Force | Out-Null
        $dst = Join-Path $m[1] (Split-Path $m[0] -Leaf)
        if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Recurse -Force -ErrorAction Stop }
        Move-Item -LiteralPath $m[0] $m[1] -Force -ErrorAction Stop
        W "   > $(Rel $m[0]) → $(Rel $m[1])\"
    } catch { $ok = $false; W "   [LỖI] không chuyển được $(Rel $m[0]) : $($_.Exception.Message)" }
}
try {
    New-Item "$Root\bin\Release\Web\wwwroot" -ItemType Directory -Force | Out-Null
    New-Item "$Root\bin\Release\Collector" -ItemType Directory -Force | Out-Null
    Copy-Item "$Root\Web\MesWeb.exe", "$Root\Web\MesWeb.exe.config" "$Root\bin\Release\Web\" -Force -ErrorAction Stop
    Copy-Item "$Root\Web\wwwroot\*" "$Root\bin\Release\Web\wwwroot\" -Recurse -Force -ErrorAction Stop
    Copy-Item "$Root\Collector\InjectionCollector.exe", "$Root\Collector\InjectionCollector.exe.config" "$Root\bin\Release\Collector\" -Force -ErrorAction Stop
    Copy-Item "$Root\Collector\*.dll" "$Root\bin\Release\Collector\" -Force -ErrorAction Stop
    W '   bin\Release đã đồng bộ với bản đang chạy.'
} catch { $ok = $false; W "   [LỖI] đồng bộ bin\Release: $($_.Exception.Message)" }

# ================================================================ kiểm tra dịch vụ vẫn chạy
foreach ($svc in 'MesWeb', 'InjectionCollector', 'Grafana') {
    $s = Get-Service $svc -ErrorAction SilentlyContinue
    if ($s) { W "   Dịch vụ ${svc}: $($s.Status)"; if ($s.Status -ne 'Running') { $ok = $false } }
}
try { $resp = Invoke-WebRequest 'http://localhost:8080/' -UseBasicParsing -TimeoutSec 10; W "   Web :8080 trả lời $($resp.StatusCode)" }
catch { $ok = $false; W "   [LỖI] Web :8080 không trả lời: $($_.Exception.Message)" }

$after = SizeOf $Root
$kq = if ($ok) { 'THÀNH CÔNG' } else { 'CÓ LỖI – xem KetQua\DonDep_ketqua.txt' }
W ("   Dung lượng C:\InjectionMES: {0:N1} MB → {1:N1} MB" -f ($before / 1MB), ($after / 1MB))
Add-Content "$Root\TaiLieu\LICH_SU_CAP_NHAT.md" "`r`n> **Đã dọn dẹp C:\InjectionMES (bản 2)** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – $kq (xóa $([math]::Round($tot / 1MB, 1)) MB, chuyển $($mv.Count) mục vào LuuTru)." -Encoding UTF8
W ''; W "KẾT QUẢ: $kq"; W "Đã lưu: $Out"
