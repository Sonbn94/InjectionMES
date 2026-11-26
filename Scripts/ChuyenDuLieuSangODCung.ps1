#Requires -RunAsAdministrator
# CHUYỂN ẢNH + BÁO CÁO + SAO LƯU sang ổ cứng dữ liệu (D:) và đặt lại lịch sao lưu 02:00.
# Dùng khi bộ cài đã đặt dữ liệu ở C:\MES_Data / C:\MES_Backup (hoặc nhầm ra USB E:) vì lúc đó chưa nhận ổ D:.
# KHÔNG xóa gì: bản cũ ở C: giữ nguyên, tự xóa tay sau khi kiểm tra.
# Kết quả: C:\InjectionMES\KetQua\ChuyenODCung_ketqua.txt
$ErrorActionPreference = 'Continue'
$R = 'C:\InjectionMES'
$Out = "$R\KetQua\ChuyenODCung_ketqua.txt"
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
Set-Content $Out "CHUYỂN DỮ LIỆU SANG Ổ CỨNG – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
function Copy-Dir($src, $dst) { & robocopy $src $dst /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null; return ($LASTEXITCODE -lt 8) }
function Set-Cfg($file, $key, $val) {
  [xml]$x = Get-Content $file -Encoding UTF8
  $n = $x.configuration.appSettings.add | Where-Object { $_.key -eq $key }
  if (-not $n) { $n = $x.CreateElement('add'); $n.SetAttribute('key', $key); [void]$x.configuration.appSettings.AppendChild($n) }
  $n.SetAttribute('value', $val); $x.Save($file)
}

$dd = [string](& "$R\Scripts\OLuuTru.ps1")
if ($dd -eq 'C:') { W '[DỪNG] Không thấy ổ cứng dữ liệu nào ngoài C:. Kiểm tra ổ D: trong Disk Management (đã Online, đã Format?).'; return }
W "Ổ dữ liệu: $dd"

$web = "$R\Web\MesWeb.exe.config"
$map = @(
  @{ Ten = 'Ảnh (bộ đếm / check sheet / lỗi đúc…)'; Key = 'AnhDir'; Moi = "$dd\MES_Anh"; Cu = @('C:\MES_Data\Anh', 'E:\MES_Anh', 'C:\MES_Data\AnhBoDem', 'E:\MES_AnhBoDem') },   # thư mục cũ (AnhBoDem): MesWeb tự xếp lại
  @{ Ten = 'Báo cáo shot khách hàng';        Key = 'ShotReportDir'; Moi = "$dd\MES_BaoCaoShot"; Cu = @('C:\MES_Data\BaoCaoShot', 'E:\MES_BaoCaoShot') }
)
W ''; W '1. Dừng MesWeb, chép dữ liệu, đổi cấu hình'
Stop-Service MesWeb -ErrorAction SilentlyContinue
foreach ($m in $map) {
  New-Item $m.Moi -ItemType Directory -Force | Out-Null
  foreach ($c in $m.Cu) {
    if (Test-Path $c) {
      $ok = Copy-Dir $c $m.Moi
      $n1 = (Get-ChildItem $c -Recurse -File -ErrorAction SilentlyContinue).Count; $n2 = (Get-ChildItem $m.Moi -Recurse -File -ErrorAction SilentlyContinue).Count
      W ("   {0}: {1} → {2}  ({3} → {4} file) {5}" -f $m.Ten, $c, $m.Moi, $n1, $n2, $(if ($ok -and $n2 -ge $n1) { 'OK' } else { '[LỖI] thiếu file – KHÔNG xóa bản cũ' }))
    }
  }
  Set-Cfg $web $m.Key $m.Moi
}
Start-Service MesWeb -ErrorAction SilentlyContinue
Start-Sleep 3
W "   MesWeb: $((Get-Service MesWeb).Status) – AnhDir / ShotReportDir đã trỏ sang $dd"

W ''; W '2. Chép các file sao lưu cũ sang ổ cứng'
New-Item "$dd\MES_Backup" -ItemType Directory -Force | Out-Null
foreach ($c in 'C:\MES_Backup', 'E:\MES_Backup') {
  if (Test-Path $c) { Get-ChildItem $c -Filter *.bak -ErrorAction SilentlyContinue | ForEach-Object { Copy-Item $_.FullName "$dd\MES_Backup" -Force; W "   $($_.FullName) → $dd\MES_Backup" } }
}

W ''; W "3. Đặt lại lịch sao lưu 02:00 → $dd\MES_Backup"
& powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\CaiSaoLuu.ps1" | Out-Null
Get-Content "$R\KetQua\SaoLuu_ketqua.txt" | ForEach-Object { W "   $_" }

W ''; W 'XONG. Bản cũ ở C:\MES_Data, C:\MES_Backup, E:\MES_Backup (USB) vẫn còn – kiểm tra web (ảnh, báo cáo shot) bình thường rồi xóa tay.'
