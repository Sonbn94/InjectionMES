#Requires -RunAsAdministrator
# XUẤT GÓI CHUYỂN MÁY CHỦ (24/11/2026) – chạy trên MÁY CHỦ CŨ bằng CHUYEN_MAY_1_XUAT_GOI.bat (Run as administrator).
# Tạo thư mục <Đích>\MES_ChuyenMay_yyyyMMdd_HHmm\ gồm:
#   CAI_DAT_SERVER_MOI.bat   ★ file DUY NHẤT chạy trên máy mới (chuột phải → Run as administrator)
#   InjectionMES\            chương trình + git + MatKhau.txt + cấu hình (bỏ log, bản build, sao lưu cũ, .claude)
#   PhanMem\                 SQL Server 2025 Express (bộ cài offline C:\SQL2025\Express_ENU), Git, Grafana .msi
#   DuLieu\                  MES.bak (sao lưu mới, COPY_ONLY), ảnh bộ đếm / lỗi / check sheet, báo cáo shot khách hàng,
#                            Grafana (grafana.db + custom.ini), chứng chỉ gốc HTTPS (.pfx – điện thoại KHÔNG phải cài lại), ThongTin.txt
# Gói chứa MẬT KHẨU (MatKhau.txt, .pfx) → chép bằng USB / ổ mạng nội bộ, xóa sau khi cài xong.
# Tham số: -Dich <thư mục>  -ChinhThuc Y|N (Y = dừng MES trên máy cũ trước khi sao lưu, để không mất dữ liệu sau thời điểm sao lưu)
param([string]$Dich = '', [string]$ChinhThuc = '')
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$R = 'C:\InjectionMES'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\XuatChuyenMay_ketqua.txt"
Set-Content $Out "XUẤT GÓI CHUYỂN MÁY – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t, $c = '') { if ($c) { Write-Host $t -ForegroundColor $c } else { Write-Host $t }; Add-Content $Out $t -Encoding UTF8 }
function Stop-All($t) { W "[DỪNG] $t" Red; W "Kết quả: $Out"; exit 1 }
function Ask($q, $def) { $a = Read-Host "$q [$def]"; if ([string]::IsNullOrWhiteSpace($a)) { $def } else { $a.Trim() } }
function MB($p) { $s = (Get-ChildItem -LiteralPath $p -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum; [math]::Round(($(if ($s) { $s } else { 0 })) / 1MB, 1) }
function Copy-Dir($src, $dst, [string[]]$xd = @(), [string[]]$xf = @()) {
  $a = @($src, $dst, '/E', '/R:1', '/W:1', '/NFL', '/NDL', '/NJH', '/NJS', '/NP')
  if ($xd) { $a += '/XD'; $a += $xd }; if ($xf) { $a += '/XF'; $a += $xf }
  & robocopy @a | Out-Null; return ($LASTEXITCODE -lt 8)
}
$loi = 0
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
function Q($sql) { $o = & $sq -S '.\SQLEXPRESS01' -E -C -b -W -h -1 -f 65001 -Q "SET NOCOUNT ON; $sql" 2>&1 | ForEach-Object { "$_" }; $script:qe = $LASTEXITCODE; ($o -join "`n").Trim() }

# ------------------------------------------------------------------ 0. chọn nơi lưu
if (-not $Dich) { $Dich = Ask 'Thư mục lưu gói (ổ USB / ổ mạng, cần ~2 GB trống)' 'E:\MES_ChuyenMay' }
if (-not $ChinhThuc) {
  W 'Lần chuyển CHÍNH THỨC: dừng MesWeb + InjectionCollector trên máy này trước khi sao lưu (không mất dữ liệu sau thời điểm sao lưu).'
  W 'Lần THỬ (máy cũ vẫn chạy): chọn N.'
  $ChinhThuc = Ask 'Chuyển chính thức? Y/N' 'N'
}
$G = Join-Path $Dich ('MES_ChuyenMay_' + (Get-Date -Format 'yyyyMMdd_HHmm'))
New-Item "$G\PhanMem", "$G\DuLieu" -ItemType Directory -Force | Out-Null
$free = (Get-PSDrive ($G.Substring(0, 1)) -ErrorAction SilentlyContinue).Free
W "Gói: $G  (ổ còn trống $([math]::Round($free / 1GB, 1)) GB)"
if ($free -and $free -lt 2.5GB) { W '[CHÚ Ý] Ổ đích còn dưới 2,5 GB – có thể không đủ chỗ.' Yellow }

# ------------------------------------------------------------------ 1. dừng dịch vụ (chính thức)
if ($ChinhThuc -match '^[Yy]') {
  W ''; W '1. DỪNG MES TRÊN MÁY CŨ' Cyan
  foreach ($s in 'InjectionCollector', 'MesWeb') {
    if (Get-Service $s -ErrorAction SilentlyContinue) { Stop-Service $s -Force -ErrorAction SilentlyContinue; Set-Service $s -StartupType Manual; W "   $s : $((Get-Service $s).Status), khởi động = Thủ công (chạy lại: services.msc → Start)" }
  }
} else { W ''; W '1. Lần THỬ – máy cũ vẫn chạy bình thường.' Cyan }

# ------------------------------------------------------------------ 2. sao lưu database
W ''; W '2. SAO LƯU DATABASE MES' Cyan
$dd = [string](& "$R\Scripts\OLuuTru.ps1")   # ổ cứng cố định (E: → D: → ổ khác → C:), không dùng USB
$bakTmp = "$dd\MES_Backup\MES_ChuyenMay_$(Get-Date -Format 'yyyyMMdd_HHmm').bak"
if (-not (Test-Path "$dd\MES_Backup")) { $bakTmp = "C:\MES_SaoLuu\MES_ChuyenMay_$(Get-Date -Format 'yyyyMMdd_HHmm').bak"; New-Item (Split-Path $bakTmp) -ItemType Directory -Force | Out-Null; icacls (Split-Path $bakTmp) /grant 'NT Service\MSSQL$SQLEXPRESS01:(OI)(CI)M' | Out-Null }
$o = Q "BACKUP DATABASE MES TO DISK = N'$bakTmp' WITH COPY_ONLY, INIT, CHECKSUM"     # bản Express không nén được
if ($qe -ne 0) { Stop-All "Sao lưu lỗi: $o" }
$o = Q "RESTORE VERIFYONLY FROM DISK = N'$bakTmp' WITH CHECKSUM"
if ($qe -ne 0) { Stop-All "File sao lưu không đọc lại được: $o" }
Move-Item $bakTmp "$G\DuLieu\MES.bak" -Force
W ("   MES.bak: {0:N1} MB – đã kiểm tra đọc lại được (sao lưu COPY_ONLY, không ảnh hưởng lịch sao lưu 02:00)" -f ((Get-Item "$G\DuLieu\MES.bak").Length / 1MB)) Green
$shot = Q "SELECT CONVERT(varchar(19), MAX(Ts), 120) FROM MES.dbo.Shot"
W "   Shot mới nhất trong bản sao lưu: $shot"

# ------------------------------------------------------------------ 3. chương trình
W ''; W '3. CHƯƠNG TRÌNH C:\InjectionMES' Cyan
$ok = Copy-Dir $R "$G\InjectionMES" @("$R\.claude", "$R\.vs", "$R\bin", "$R\Backup", "$R\Web\Logs", "$R\Collector\Logs", "$R\src\MesWeb\obj", "$R\src\InjectionCollector\obj", "$R\src\MesWeb\bin", "$R\src\InjectionCollector\bin") @('*.bak_*', 'Grafana_msi.log')
if (-not $ok) { $loi++; W '   [LỖI] Chép chương trình lỗi (robocopy).' Red }
if (-not (Test-Path "$G\InjectionMES\MatKhau.txt")) { $loi++; W '   [LỖI] Thiếu MatKhau.txt trong gói.' Red }
Copy-Item "$R\Scripts\ChuyenMay_CAI_DAT_SERVER_MOI.bat" "$G\CAI_DAT_SERVER_MOI.bat" -Force
W "   InjectionMES: $(MB "$G\InjectionMES") MB (gồm git, MatKhau.txt, Web\ + Collector\ đang chạy và cấu hình)"

# ------------------------------------------------------------------ 4. dữ liệu ngoài database
W ''; W '4. ẢNH + BÁO CÁO + GRAFANA + CHỨNG CHỈ' Cyan
[xml]$wc = Get-Content "$R\Web\MesWeb.exe.config" -Encoding UTF8
function Cfg($k) { ($wc.configuration.appSettings.add | Where-Object { $_.key -eq $k }).value }
# thư mục ảnh = AnhDir; chưa ghi thì như PhotoStore.Root: MES_Anh cùng chỗ với PhotoDir cũ, hoặc <ổ dữ liệu>\MES_Anh
$photo = Cfg 'AnhDir'; $old = Cfg 'PhotoDir'
if (-not $photo) { $photo = if ($old) { Join-Path (Split-Path $old -Parent) 'MES_Anh' } elseif ($dd -ne 'C:') { "$dd\MES_Anh" } else { "$R\Data\Anh" } }
$rep = Cfg 'ShotReportDir'; if (-not $rep) { $rep = if ($dd -ne 'C:') { "$dd\MES_BaoCaoShot" } else { "$R\Data\BaoCaoShot" } }
foreach ($x in @(@($photo, 'Anh', 'Ảnh (bộ đếm / check sheet / lỗi đúc…)'), @($rep, 'BaoCaoShot', 'Báo cáo shot khách hàng'))) {
  if (Test-Path $x[0]) { if (Copy-Dir $x[0] "$G\DuLieu\$($x[1])") { W "   $($x[2]): $($x[0]) → DuLieu\$($x[1]) ($(MB "$G\DuLieu\$($x[1])") MB)" } else { $loi++; W "   [LỖI] chép $($x[0])" Red } }
  else { W "   $($x[2]): chưa có thư mục $($x[0]) – bỏ qua" }
}
$gf = Join-Path $env:ProgramFiles 'GrafanaLabs\grafana'
if (Test-Path "$gf\data\grafana.db") {
  New-Item "$G\DuLieu\Grafana" -ItemType Directory -Force | Out-Null
  $gs = Get-Service Grafana -ErrorAction SilentlyContinue
  if ($gs -and $gs.Status -eq 'Running') { Stop-Service Grafana -Force; Start-Sleep 2 }
  Copy-Item "$gf\data\grafana.db" "$G\DuLieu\Grafana\grafana.db" -Force
  if (Test-Path "$gf\conf\custom.ini") { Copy-Item "$gf\conf\custom.ini" "$G\DuLieu\Grafana\custom.ini" -Force }
  if ($gs) { Start-Service Grafana -ErrorAction SilentlyContinue }
  W '   Grafana: grafana.db (dashboard, tài khoản, playlist) + custom.ini'
} else { W '   Grafana: máy này chưa cài – bỏ qua' }
$ca = Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Subject -like 'CN=InjectionMES Local CA*' -and $_.HasPrivateKey } | Sort-Object NotAfter -Descending | Select-Object -First 1
if ($ca) {
  $pw = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 20 | ForEach-Object { [char]$_ })
  New-Item "$G\DuLieu\ChungChi" -ItemType Directory -Force | Out-Null
  try {
    Export-PfxCertificate -Cert $ca -FilePath "$G\DuLieu\ChungChi\InjectionMES-CA.pfx" -Password (ConvertTo-SecureString $pw -AsPlainText -Force) -ErrorAction Stop | Out-Null
    Set-Content "$G\DuLieu\ChungChi\MatKhauPfx.txt" $pw -Encoding ASCII
    W "   Chứng chỉ gốc HTTPS (hết hạn $($ca.NotAfter.ToString('dd/MM/yyyy'))) → điện thoại đã cài chứng chỉ KHÔNG phải cài lại"
  } catch { $loi++; W "   [LỖI] xuất chứng chỉ gốc: $($_.Exception.Message) – máy mới sẽ tạo chứng chỉ mới, điện thoại phải cài lại" Yellow }
} else { W '   Chứng chỉ gốc HTTPS: chưa có – máy mới tự tạo' }

# ------------------------------------------------------------------ 5. bộ cài phần mềm
W ''; W '5. BỘ CÀI PHẦN MỀM (offline)' Cyan
if (Test-Path 'C:\SQL2025\Express_ENU\SETUP.EXE') {
  if (Copy-Dir 'C:\SQL2025\Express_ENU' "$G\PhanMem\SQL2025_Express") { W "   SQL Server 2025 Express: $(MB "$G\PhanMem\SQL2025_Express") MB" } else { $loi++; W '   [LỖI] chép bộ cài SQL' Red }
} else {
  $ssei = Get-ChildItem "$env:USERPROFILE\Downloads", 'E:\IT-SETUP' -Recurse -Filter 'SQL2025-SSEI-Expr.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($ssei) {
    W '   Tải bộ cài SQL 2025 Express offline (~800 MB)...'
    Start-Process $ssei.FullName -ArgumentList "/ACTION=Download /MEDIAPATH=`"$G\PhanMem\_sql`" /MEDIATYPE=Express /QUIET" -Wait
    $ex = Get-ChildItem "$G\PhanMem\_sql" -Filter 'SQLEXPR*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($ex) { Start-Process $ex.FullName -ArgumentList "/q /x:`"$G\PhanMem\SQL2025_Express`"" -Wait; Remove-Item "$G\PhanMem\_sql" -Recurse -Force; W '   SQL Server 2025 Express: đã tải' }
    else { $loi++; W '   [LỖI] Không tải được bộ cài SQL – máy mới phải tự cài SQL 2025 Express, instance SQLEXPRESS01' Red }
  } else { $loi++; W '   [LỖI] Không có bộ cài SQL 2025 Express (C:\SQL2025\Express_ENU) – máy mới phải tự cài, instance SQLEXPRESS01' Red }
}
$git = Get-ChildItem "$env:USERPROFILE\Downloads", 'E:\IT-SETUP', 'E:\Claude' -Recurse -Filter 'Git-*-64-bit.exe' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $git) {
  try {
    $rel = Invoke-RestMethod 'https://api.github.com/repos/git-for-windows/git/releases/latest' -TimeoutSec 30
    $as = $rel.assets | Where-Object { $_.name -match '^Git-[\d.]+-64-bit\.exe$' } | Select-Object -First 1
    Invoke-WebRequest $as.browser_download_url -OutFile "$G\PhanMem\$($as.name)" -UseBasicParsing -TimeoutSec 600
    $git = Get-Item "$G\PhanMem\$($as.name)"
  } catch { W "   [CHÚ Ý] Không tải được Git: $($_.Exception.Message)" Yellow }
}
if ($git) { if ($git.DirectoryName -ne "$G\PhanMem") { Copy-Item $git.FullName "$G\PhanMem\" -Force }; W "   Git: $($git.Name)" } else { $loi++; W '   [LỖI] Thiếu bộ cài Git – máy mới cài tay (cần cho CAP_NHAT.bat)' Red }
$gm = Get-ChildItem "$R\Grafana", $env:TEMP, 'E:\Claude' -Filter 'grafana*.msi' -ErrorAction SilentlyContinue | Where-Object { $_.Length -gt 100MB } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $gm -and (Test-Path "$gf\bin\grafana.exe")) {
  $url = ((Get-Content "$R\Scripts\CaiGrafana.ps1" -Encoding UTF8) -match '^\$Url\s*=' | Select-Object -First 1) -replace "^.*'(https[^']+)'.*$", '$1'
  try { W '   Tải Grafana .msi...'; Invoke-WebRequest $url -OutFile "$G\PhanMem\grafana_windows_amd64.msi" -UseBasicParsing -TimeoutSec 1200; $gm = Get-Item "$G\PhanMem\grafana_windows_amd64.msi" } catch { W "   [CHÚ Ý] Không tải được Grafana: $($_.Exception.Message)" Yellow }
}
if ($gm) { if ($gm.DirectoryName -ne "$G\PhanMem") { Copy-Item $gm.FullName "$G\PhanMem\$($gm.Name)" -Force }; W "   Grafana: $($gm.Name)" }
elseif (Test-Path "$gf\bin\grafana.exe") { W '   [CHÚ Ý] Thiếu bộ cài Grafana – máy mới sẽ tải từ Internet' Yellow }

# ------------------------------------------------------------------ 6. thông tin máy cũ
W ''; W '6. THÔNG TIN MÁY CŨ' Cyan
$nics = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254*' }
$info = @("Máy cũ: $env:COMPUTERNAME · xuất lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') · chính thức: $ChinhThuc",
  "Windows: $((Get-CimInstance Win32_OperatingSystem).Caption) · múi giờ: $((Get-TimeZone).Id)",
  "SQL: $(Q "SELECT CAST(SERVERPROPERTY('ProductVersion') AS varchar(20))") · shot mới nhất: $shot",
  'Card mạng (máy mới cần đặt IP tĩnh giống hệt – TẮT máy cũ trước để không trùng IP):')
foreach ($n in $nics) { $info += "   $($n.InterfaceAlias): $($n.IPAddress)/$($n.PrefixLength)  gateway: $((Get-NetIPConfiguration -InterfaceIndex $n.InterfaceIndex -ErrorAction SilentlyContinue).IPv4DefaultGateway.NextHop)" }
$info += "UrlPrefix MesWeb: $(Cfg 'UrlPrefix')"
$info | Set-Content "$G\DuLieu\ThongTin.txt" -Encoding UTF8
$info | ForEach-Object { W "   $_" }

# ------------------------------------------------------------------ kết quả
W ''
W "Tổng dung lượng gói: $(MB $G) MB"
W $(if ($loi) { "KẾT QUẢ: XONG, CÓ $loi MỤC CẦN XEM (dòng [LỖI] ở trên)" } else { 'KẾT QUẢ: THÀNH CÔNG' }) $(if ($loi) { 'Yellow' } else { 'Green' })
W "Bước tiếp: chép NGUYÊN thư mục $G sang máy mới (USB / ổ mạng) → chuột phải CAI_DAT_SERVER_MOI.bat → Run as administrator."
W 'Gói có mật khẩu (MatKhau.txt, chứng chỉ) – xóa bản trên USB sau khi cài xong.'
Copy-Item $Out "$G\DuLieu\XuatChuyenMay_ketqua.txt" -Force
exit $(if ($loi) { 2 } else { 0 })
