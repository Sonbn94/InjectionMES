#Requires -RunAsAdministrator
# CÀI PHẦN CÒN LẠI SAU KHI CHUYỂN MÁY: Git, Grafana, kiểm tra RAID của ổ D:.
# Kết quả: C:\InjectionMES\KetQua\CaiPhanConLai_ketqua.txt
$ErrorActionPreference = 'Continue'
$R = 'C:\InjectionMES'
$Out = "$R\KetQua\CaiPhanConLai_ketqua.txt"
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
Set-Content $Out "CÀI PHẦN CÒN LẠI – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }

W ''; W '1. KIỂM TRA RAID Ổ D: (diskpart)'
$dp = Join-Path $env:TEMP 'dp_mes.txt'
Set-Content $dp "list disk`r`nlist volume" -Encoding ASCII
(& diskpart /s $dp) | ForEach-Object { W "   $_" }
Remove-Item $dp -Force -ErrorAction SilentlyContinue

W ''; W '2. GIT FOR WINDOWS'
if (Get-Command git -ErrorAction SilentlyContinue) { W "   Đã có: $(git --version)" }
else {
  $w = Get-Command winget -ErrorAction SilentlyContinue
  if ($w) {
    W '   Cài bằng winget...'
    (& winget install --id Git.Git -e --silent --accept-package-agreements --accept-source-agreements 2>&1) | ForEach-Object { W "   $_" }
  } else { W '   [LỖI] Không có winget – tải Git for Windows từ https://git-scm.com/download/win rồi cài tay.' }
  $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
  if (Get-Command git -ErrorAction SilentlyContinue) {
    W "   Xong: $(git --version)"
    git config --system --add safe.directory C:/InjectionMES
  } else { W '   [LỖI] Chưa thấy git sau khi cài.' }
}

W ''; W '3. GRAFANA'
if (Get-Service Grafana -ErrorAction SilentlyContinue) { W "   Đã có dịch vụ Grafana: $((Get-Service Grafana).Status)" }
else {
  W '   Chạy Scripts\CaiGrafana.ps1 (cần Internet, tải khoảng 100+ MB)...'
  & powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\CaiGrafana.ps1" 2>&1 | ForEach-Object { W "   $_" }
  W "   Dịch vụ Grafana: $((Get-Service Grafana -ErrorAction SilentlyContinue).Status)"
}
W ''; W 'XONG – báo Claude đọc KetQua\CaiPhanConLai_ketqua.txt'
