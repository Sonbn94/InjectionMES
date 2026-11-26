#Requires -RunAsAdministrator
# CÀI TRỌN GÓI MÁY CHỦ MỚI TỪ GÓI CHUYỂN MÁY (24/11/2026) – gọi từ CAI_DAT_SERVER_MOI.bat ở gốc gói (tạo bằng CHUYEN_MAY_1_XUAT_GOI.bat trên máy cũ).
# Không hỏi gì; chạy lại được (đã cài thì bỏ qua, DB đã có thì chỉ nâng cấp).
#   1. Kiểm tra gói, Windows, .NET 4.8, IP · tắt chế độ ngủ, múi giờ như máy cũ
#   2. Chép chương trình → C:\InjectionMES
#   3. Cài SQL Server 2025 Express (instance SQLEXPRESS01) + Git (bộ cài trong PhanMem\)
#   4. Khôi phục ảnh / báo cáo shot / file .bak vào ổ dữ liệu (E:, không có E: thì C:\MES_Data)
#   5. Nạp chứng chỉ gốc HTTPS cũ (điện thoại không phải cài lại)
#   6. CaiDatMayChuMoi.ps1: khôi phục DB MES + nâng cấp, SQL Mixed/TCP 14330, 2 dịch vụ, tường lửa, HTTPS 8443, sao lưu 02:00, Grafana
#   7. Grafana: dashboard / tài khoản cũ · cổng web như máy cũ · tác vụ cập nhật mẫu virus
#   8. Kiểm tra cuối
param([Parameter(Mandatory = $true)][string]$Goi)
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Goi = (Resolve-Path $Goi).Path.TrimEnd('\')
$R = 'C:\InjectionMES'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\CaiServerMoi_ketqua.txt"
Set-Content $Out "CÀI MÁY CHỦ MỚI TỪ GÓI CHUYỂN MÁY – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – gói $Goi" -Encoding UTF8
function W($t, $c = '') { if ($c) { Write-Host $t -ForegroundColor $c } else { Write-Host $t }; Add-Content $Out $t -Encoding UTF8 }
function Stop-All($t) { W "[DỪNG] $t" Red; W "Sửa xong chạy lại CAI_DAT_SERVER_MOI.bat (chạy lại không sao). Kết quả: $Out"; exit 1 }
function Copy-Dir($src, $dst) { & robocopy $src $dst /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null; return ($LASTEXITCODE -lt 8) }
function Set-Cfg($file, $key, $val) {
  [xml]$x = Get-Content $file -Encoding UTF8
  $n = $x.configuration.appSettings.add | Where-Object { $_.key -eq $key }
  if (-not $n) { $n = $x.CreateElement('add'); $n.SetAttribute('key', $key); [void]$x.configuration.appSettings.AppendChild($n) }
  $n.SetAttribute('value', $val); $x.Save($file)
}
$loi = 0
$D = "$Goi\DuLieu"; $P = "$Goi\PhanMem"

# ------------------------------------------------------------------ 1. kiểm tra
W '1. KIỂM TRA' Cyan
foreach ($f in "$Goi\InjectionMES\Scripts\CaiDatMayChuMoi.ps1", "$Goi\InjectionMES\MatKhau.txt", "$D\MES.bak") { if (-not (Test-Path $f)) { Stop-All "Gói thiếu $f – chép lại NGUYÊN thư mục gói từ máy cũ." } }
$os = Get-CimInstance Win32_OperatingSystem
W "   Máy mới: $env:COMPUTERNAME · $($os.Caption) $($os.OSArchitecture)"
if ($os.OSArchitecture -notmatch '64') { Stop-All 'Cần Windows 64 bit (SQL Server 2025).' }
$net = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if ($net -lt 528040) { Stop-All ".NET Framework 4.8 chưa có (Release = $net). Chạy Windows Update hoặc cài 'NET Framework 4.8 Runtime' rồi chạy lại." }
W "   .NET Framework 4.8: có (Release $net)"
$info = if (Test-Path "$D\ThongTin.txt") { Get-Content "$D\ThongTin.txt" -Encoding UTF8 } else { @() }
$info | Select-Object -First 3 | ForEach-Object { W "   (máy cũ) $_" }
$ips = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254*' } | Select-Object -ExpandProperty IPAddress)
W "   IP máy mới: $($ips -join ', ')"
$ipOk = $ips -contains '192.168.70.250'
if (-not $ipOk) { W '   [CHÚ Ý] Chưa có IP 192.168.70.250 (máy tính / điện thoại / TV dùng IP này). Vẫn cài tiếp – xem hướng dẫn cuối.' Yellow }
if (-not ($ips | Where-Object { $_ -like '192.168.10.*' })) { W '   [CHÚ Ý] Chưa có card mạng máy đúc 192.168.10.x – Collector chưa đọc được máy (xem IP máy cũ trong DuLieu\ThongTin.txt).' Yellow }
# không ngủ, múi giờ như máy cũ
powercfg /change standby-timeout-ac 0 | Out-Null; powercfg /change hibernate-timeout-ac 0 | Out-Null; powercfg /hibernate off 2>&1 | Out-Null
W '   Nguồn điện: tắt chế độ ngủ / ngủ đông'
$tz = ($info | Where-Object { $_ -match 'múi giờ: (.+?)\s*$' } | ForEach-Object { $Matches[1] } | Select-Object -First 1); if (-not $tz) { $tz = 'SE Asia Standard Time' }
if ((Get-TimeZone).Id -ne $tz) { try { Set-TimeZone -Id $tz -ErrorAction Stop; W "   Múi giờ: đổi thành $tz" } catch { W "   [CHÚ Ý] Không đổi được múi giờ $tz" Yellow } } else { W "   Múi giờ: $tz" }
W "   Giờ máy: $(Get-Date -Format 'dd/MM/yyyy HH:mm:ss') – kiểm tra đúng giờ thật (OEE / ca làm việc theo giờ máy chủ)"

# ------------------------------------------------------------------ 2. chương trình
W ''; W '2. CHƯƠNG TRÌNH → C:\InjectionMES' Cyan
foreach ($s in 'InjectionCollector', 'MesWeb') { if (Get-Service $s -ErrorAction SilentlyContinue) { Stop-Service $s -Force -ErrorAction SilentlyContinue } }
if ($Goi -ieq $R -or $Goi -like "$R\*") { Stop-All 'Không đặt gói bên trong C:\InjectionMES – để ở ổ USB / D:\ / E:\ rồi chạy lại.' }
if (-not (Copy-Dir "$Goi\InjectionMES" $R)) { Stop-All 'Chép chương trình lỗi (robocopy) – xem ổ C: còn trống không.' }
W '   Đã chép chương trình, cấu hình, MatKhau.txt.'

# ------------------------------------------------------------------ 3. phần mềm
W ''; W '3. PHẦN MỀM' Cyan
$inst = 'SQLEXPRESS01'
if (Get-Service "MSSQL`$$inst" -ErrorAction SilentlyContinue) { W "   SQL Server instance $inst : đã có" }
else {
  $setup = "$P\SQL2025_Express\SETUP.EXE"
  if (-not (Test-Path $setup)) { Stop-All "Chưa có SQL Server và gói thiếu bộ cài $setup. Cài SQL Server 2025 Express (tên instance $inst) rồi chạy lại." }
  W '   Cài SQL Server 2025 Express (instance SQLEXPRESS01) – khoảng 5–15 phút...'
  $a = "/Q /ACTION=Install /FEATURES=SQLENGINE /INSTANCENAME=$inst /SQLSYSADMINACCOUNTS=`"BUILTIN\Administrators`" /SQLSVCSTARTUPTYPE=Automatic /TCPENABLED=1 /UPDATEENABLED=False /IACCEPTSQLSERVERLICENSETERMS"
  $p = Start-Process $setup -ArgumentList $a -Wait -PassThru
  W "   Mã thoát cài SQL: $($p.ExitCode) (0 / 3010 = thành công)"
  if (-not (Get-Service "MSSQL`$$inst" -ErrorAction SilentlyContinue)) { Stop-All "Cài SQL Server lỗi – xem C:\Program Files\Microsoft SQL Server\170\Setup Bootstrap\Log\Summary.txt" }
  if ($p.ExitCode -eq 3010) { W '   [CHÚ Ý] SQL cần khởi động lại Windows – sau khi cài xong hãy Restart máy 1 lần.' Yellow }
}
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
if (-not (Test-Path $sq) -and -not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
  $odbc = Get-ChildItem "$P\SQL2025_Express" -Recurse -Filter 'msodbcsql*.msi' -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match 'x64' } | Select-Object -First 1
  if ($odbc) { Start-Process msiexec.exe -ArgumentList "/i `"$($odbc.FullName)`" /qn IACCEPTMSODBCSQLLICENSETERMS=YES" -Wait }
  if (-not (Test-Path $sq) -and -not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) { Stop-All 'Không có sqlcmd sau khi cài SQL. Cài "Microsoft Command Line Utilities for SQL Server" rồi chạy lại.' }
}
W '   sqlcmd: có'
$gitExe = (Get-Command git -ErrorAction SilentlyContinue).Source
if (-not $gitExe -and (Test-Path 'C:\Program Files\Git\cmd\git.exe')) { $gitExe = 'C:\Program Files\Git\cmd\git.exe' }
if (-not $gitExe) {
  $gi = Get-ChildItem $P -Filter 'Git-*-64-bit.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($gi) {
    W "   Cài $($gi.Name)..."
    Start-Process $gi.FullName -ArgumentList '/VERYSILENT /NORESTART /NOCANCEL /SP- /SUPPRESSMSGBOXES' -Wait
    $gitExe = 'C:\Program Files\Git\cmd\git.exe'
  }
}
if (Test-Path "$gitExe") {
  & $gitExe config --system --add safe.directory C:/InjectionMES 2>&1 | Out-Null
  W "   Git: $((& $gitExe --version) -join '')"
} else { $loi++; W '   [LỖI] Chưa có Git – CAP_NHAT.bat không kéo được bản mới. Cài Git for Windows.' Red }

# ------------------------------------------------------------------ 4. dữ liệu
W ''; W '4. DỮ LIỆU (ảnh, báo cáo, sao lưu)' Cyan
$dd = [string](& "$R\Scripts\OLuuTru.ps1")   # ổ cứng cố định để lưu dữ liệu: E: → D: → ổ khác → C: (bỏ qua USB / CD)
W "   Ổ lưu dữ liệu: $dd"
$web = "$R\Web\MesWeb.exe.config"
if ($dd -ne 'C:') {
  $photo = "$dd\MES_Anh"; $rep = "$dd\MES_BaoCaoShot"; $bkDir = "$dd\MES_Backup"
  Set-Cfg $web 'AnhDir' $photo; Set-Cfg $web 'ShotReportDir' $rep
  W "   Ảnh / báo cáo / sao lưu → $dd\MES_* (đã ghi AnhDir, ShotReportDir vào MesWeb.exe.config)"
}
else {
  $photo = 'C:\MES_Data\Anh'; $rep = 'C:\MES_Data\BaoCaoShot'; $bkDir = 'C:\MES_Backup'
  Set-Cfg $web 'AnhDir' $photo; Set-Cfg $web 'ShotReportDir' $rep
  W '   Không có ổ E: → ảnh / báo cáo ở C:\MES_Data, sao lưu ở C:\MES_Backup (đã ghi AnhDir, ShotReportDir vào MesWeb.exe.config)' Yellow
}
# ảnh: gói mới = DuLieu\Anh (Mục\năm\tháng); gói cũ = DuLieu\AnhBoDem (MesWeb tự xếp lại khi khởi động – PhotoStore.MigrateOld)
foreach ($x in @(@("$D\Anh", $photo, 'Ảnh (bộ đếm / check sheet / lỗi đúc…)'), @("$D\AnhBoDem", $photo, 'Ảnh (gói cũ)'), @("$D\BaoCaoShot", $rep, 'Báo cáo shot khách hàng'))) {
  New-Item $x[1] -ItemType Directory -Force | Out-Null
  if (Test-Path $x[0]) { if (Copy-Dir $x[0] $x[1]) { W "   $($x[2]) → $($x[1]) ($((Get-ChildItem $x[1] -Recurse -File).Count) file)" } else { $loi++; W "   [LỖI] chép $($x[2])" Red } }
}
New-Item $bkDir -ItemType Directory -Force | Out-Null
$bak = Join-Path $bkDir 'MES_ChuyenMay.bak'
Copy-Item "$D\MES.bak" $bak -Force
icacls $bkDir /grant "NT Service\MSSQL`$${inst}:(OI)(CI)M" 2>&1 | Out-Null
W "   File sao lưu → $bak"

# ------------------------------------------------------------------ 5. chứng chỉ
W ''; W '5. CHỨNG CHỈ GỐC HTTPS' Cyan
if (Test-Path "$D\ChungChi\InjectionMES-CA.pfx") {
  try {
    $pw = ConvertTo-SecureString ((Get-Content "$D\ChungChi\MatKhauPfx.txt" -TotalCount 1).Trim()) -AsPlainText -Force
    $c = Import-PfxCertificate -FilePath "$D\ChungChi\InjectionMES-CA.pfx" -CertStoreLocation Cert:\LocalMachine\My -Password $pw -Exportable -ErrorAction Stop
    if (-not (Get-ChildItem Cert:\LocalMachine\Root | Where-Object { $_.Thumbprint -eq $c.Thumbprint })) { Import-PfxCertificate -FilePath "$D\ChungChi\InjectionMES-CA.pfx" -CertStoreLocation Cert:\LocalMachine\Root -Password $pw -ErrorAction Stop | Out-Null }
    W "   Đã nạp chứng chỉ gốc cũ (hết hạn $($c.NotAfter.ToString('dd/MM/yyyy'))) – điện thoại đã cài chứng chỉ dùng tiếp được."
  } catch { $loi++; W "   [LỖI] nạp chứng chỉ: $($_.Exception.Message) – sẽ tạo chứng chỉ mới, điện thoại phải cài lại" Yellow }
} else { W '   Gói không có chứng chỉ – tạo mới (điện thoại phải cài lại chứng chỉ).' }

# ------------------------------------------------------------------ 6. cài MES
$grafana = (Test-Path "$D\Grafana\grafana.db") -or [bool](Get-ChildItem $P -Filter 'grafana*.msi' -ErrorAction SilentlyContinue)
$gm = Get-ChildItem $P -Filter 'grafana*.msi' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($gm) { Copy-Item $gm.FullName (Join-Path $env:TEMP $gm.Name) -Force }     # CaiGrafana.ps1 tìm file cài trong %TEMP%
W ''; W '6. CÀI MES (CaiDatMayChuMoi.ps1: DB, SQL, dịch vụ, tường lửa, HTTPS, sao lưu, Grafana)' Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\CaiDatMayChuMoi.ps1" -Db KhoiPhuc -Bak $bak -Grafana $(if ($grafana) { 'Y' } else { 'N' })
$rc = $LASTEXITCODE
W "   CaiDatMayChuMoi: mã thoát $rc (0 = thành công, 2 = có mục cần xem) – chi tiết KetQua\CaiDatMoi_ketqua.txt" $(if ($rc -eq 0) { 'Green' } elseif ($rc -eq 2) { 'Yellow' } else { 'Red' })
if ($rc -eq 1) { Stop-All 'Cài MES dừng giữa chừng – đọc dòng [DỪNG] trong KetQua\CaiDatMoi_ketqua.txt.' }
if ($rc -ne 0) { $loi++ }

# ------------------------------------------------------------------ 7. Grafana cũ, cổng web, tác vụ
W ''; W '7. GRAFANA CŨ · CỔNG WEB · TÁC VỤ' Cyan
$gf = Join-Path $env:ProgramFiles 'GrafanaLabs\grafana'
if ((Test-Path "$D\Grafana\grafana.db") -and (Test-Path "$gf\data")) {
  Stop-Service Grafana -Force -ErrorAction SilentlyContinue; Start-Sleep 2
  Copy-Item "$gf\data\grafana.db" "$gf\data\grafana.db.moi_$(Get-Date -Format yyyyMMdd_HHmmss)" -Force -ErrorAction SilentlyContinue
  Copy-Item "$D\Grafana\grafana.db" "$gf\data\grafana.db" -Force
  if (Test-Path "$D\Grafana\custom.ini") { Copy-Item "$D\Grafana\custom.ini" "$gf\conf\custom.ini" -Force }
  Start-Service Grafana -ErrorAction SilentlyContinue; Start-Sleep 8
  try { $r = Invoke-WebRequest 'http://localhost:3000/api/health' -UseBasicParsing -TimeoutSec 20; W "   Grafana: dữ liệu cũ (dashboard, tài khoản, playlist) – http://localhost:3000 → $($r.StatusCode)" Green }
  catch { $loi++; W "   [LỖI] Grafana không trả lời: $($_.Exception.Message)" Red }
} elseif (Test-Path "$D\Grafana\grafana.db") { $loi++; W '   [LỖI] Grafana chưa cài được – chạy CongCu\CAI_GRAFANA.bat (cần Internet) rồi chạy lại file này.' Red }
# cổng như máy cũ (CaiHttps chỉ đặt 8080 + 8443; máy cũ có thể có thêm cổng 80)
$old = ($info | Where-Object { $_ -match '^UrlPrefix MesWeb: (\S+)' } | ForEach-Object { $Matches[1] } | Select-Object -First 1)
[xml]$wx = Get-Content $web -Encoding UTF8; $cur = ($wx.configuration.appSettings.add | Where-Object { $_.key -eq 'UrlPrefix' }).value
if ($old -and $old -ne $cur) {
  Set-Cfg $web 'UrlPrefix' $old; Restart-Service MesWeb -Force -ErrorAction SilentlyContinue; Start-Sleep 6
  $okWeb = $true; try { Invoke-WebRequest 'http://localhost:8080/' -UseBasicParsing -TimeoutSec 15 | Out-Null } catch { $okWeb = $false }
  if ((Get-Service MesWeb).Status -eq 'Running' -and $okWeb) { W "   Cổng web như máy cũ: $old" }
  else { Set-Cfg $web 'UrlPrefix' $cur; Restart-Service MesWeb -Force -ErrorAction SilentlyContinue; W "   [CHÚ Ý] Không mở được $old (cổng 80 bị chiếm?) → giữ $cur. Cần cổng 80: chạy CongCu\MES_CONG_80.bat" Yellow }
} else { W "   Cổng web: $cur" }
schtasks /Create /TN 'MES_CapNhatMauVirus' /TR 'powershell.exe -NoProfile -WindowStyle Hidden -Command "Update-MpSignature -UpdateSource MMPC"' /SC DAILY /ST 03:30 /RU SYSTEM /RL HIGHEST /F 2>&1 | Out-Null
W '   Tác vụ cập nhật mẫu virus Defender 03:30 hằng ngày (như máy cũ)'

# ------------------------------------------------------------------ 8. kiểm tra cuối
W ''; W '8. KIỂM TRA CUỐI' Cyan
Start-Sleep 5
foreach ($s in "MSSQL`$$inst", 'InjectionCollector', 'MesWeb', 'Grafana') {
  $sv = Get-Service $s -ErrorAction SilentlyContinue; if (-not $sv) { if ($s -ne 'Grafana') { $loi++; W "   [LỖI] Thiếu dịch vụ $s" Red }; continue }
  W "   Dịch vụ $s : $($sv.Status) ($($sv.StartType))" $(if ($sv.Status -eq 'Running') { 'Green' } else { 'Red' }); if ($sv.Status -ne 'Running') { $loi++ }
}
$sqx = if (Test-Path $sq) { $sq } else { (Get-Command sqlcmd).Source }
$o = & $sqx -S ".\$inst" -E -C -W -h -1 -Q "SET NOCOUNT ON; SELECT CONCAT('Máy bật thu thập: ', (SELECT COUNT(*) FROM MES.dbo.Machine WHERE Enabled = 1), ' · shot mới nhất: ', CONVERT(varchar(19), (SELECT MAX(Ts) FROM MES.dbo.Shot), 120), ' · tài khoản web: ', (SELECT COUNT(*) FROM MES.dbo.AppUser))" 2>&1
W "   Dữ liệu: $(($o | ForEach-Object { "$_" }) -join ' ')"
Copy-Item $Out "$Goi\DuLieu\CaiServerMoi_ketqua.txt" -Force -ErrorAction SilentlyContinue
W ''
W $(if ($loi) { "KẾT QUẢ: XONG, CÓ $loi MỤC CẦN XEM (dòng [LỖI] / [CHÚ Ý] ở trên)" } else { 'KẾT QUẢ: THÀNH CÔNG' }) $(if ($loi) { 'Yellow' } else { 'Green' })
W 'VIỆC CÒN LẠI (làm tay):'
if (-not $ipOk) { W '  • Tắt máy cũ (tránh trùng IP) → đặt IP tĩnh 192.168.70.250 (card văn phòng) + 192.168.10.x (card máy đúc) như DuLieu\ThongTin.txt → chạy CongCu\CAI_HTTPS.bat' }
W '  • Mở http://localhost:8080, đăng nhập tài khoản cũ; Tổng quan: máy hiện Chạy / Dừng sau ~1 phút.'
W '  • GitHub (CAP_NHAT.bat): repo riêng tư → lần đầu chạy CAP_NHAT.bat đăng nhập GitHub 1 lần trong cửa sổ hiện ra.'
W '  • Xóa thư mục gói trên USB (có mật khẩu). Máy cũ: giữ tắt; KHÔNG bật lại cùng lúc với máy mới.'
W "Kết quả: $Out"
exit $(if ($loi) { 2 } else { 0 })
