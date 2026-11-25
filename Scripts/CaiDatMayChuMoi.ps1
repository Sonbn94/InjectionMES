#Requires -RunAsAdministrator
# CÀI InjectionMES LÊN MÁY CHỦ MỚI (19/11/2026) – chạy bằng CAI_DAT_MAY_CHU_MOI.bat (Run as administrator). Chạy lại được.
# Cần sẵn: thư mục C:\InjectionMES (git clone / chép nguyên thư mục), SQL Server 2025 Express instance SQLEXPRESS01,
#          MatKhau.txt đã điền 3 mật khẩu. Hướng dẫn đầy đủ: TaiLieu\HUONG_DAN_CAI_DAT.md
# Các bước:
#   1. Kiểm tra: quyền admin, thư mục, MatKhau.txt, sqlcmd, SQL Server, ổ E: (sao lưu + ảnh bộ đếm)
#   2. Database MES: đã có → nâng cấp; chưa có → KHÔI PHỤC từ file sao lưu .bak (chuyển máy) hoặc TẠO MỚI (trống, tùy chọn nạp danh sách khuôn)
#      rồi chạy mọi script trong Database\THU_TU_CAI_DAT.txt (chạy lại không sao) + gắn lại tài khoản SQL
#   3. SQL Server: bật đăng nhập Mixed + TCP cổng 14330 (Scripts\SuaSQL2025.ps1) – dịch vụ đăng nhập bằng tài khoản SQL
#   4. Cài / khởi động 2 dịch vụ InjectionCollector + MesWeb (chạy thẳng từ Collector\ và Web\), mở tường lửa 80 / 8080
#   5. HTTPS 8443 cho điện thoại (CaiHttps.ps1) · sao lưu tự động 02:00 (CaiSaoLuu.ps1) · Grafana (hỏi, cần Internet)
#   6. Đánh dấu mọi gói CapNhat\ hiện có là đã cài (bản mới đã gồm sẵn)
#   7. Kiểm tra: dịch vụ chạy, web trả lời, 99_SelfTest
# Tham số (bỏ trống = hỏi trên màn hình): -Db KhoiPhuc|Moi|NangCap  -Bak <file .bak>  -NapKhuon Y|N  -Grafana Y|N
param([string]$Db = '', [string]$Bak = '', [string]$NapKhuon = '', [string]$Grafana = '',
      [string]$DbName = 'MES', [string]$DbDir = '', [string]$TenTk = 'mes', [string]$MkFile = '', [switch]$ChiDb)   # 5 tham số cuối: chỉ để thử trên DB khác, không dùng khi cài thật
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'; $Inst = 'SQLEXPRESS01'; $Srv = ".\$Inst"
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\CaiDatMoi_ketqua.txt"
Set-Content $Out "CÀI MÁY CHỦ MỚI – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t, $c = '') { if ($c) { Write-Host $t -ForegroundColor $c } else { Write-Host $t }; Add-Content $Out $t -Encoding UTF8 }
function Stop-All($t) { W "[DỪNG] $t" Red; W "Kết quả: $Out"; exit 1 }
function Ask($q, $def) { $a = Read-Host "$q [$def]"; if ([string]::IsNullOrWhiteSpace($a)) { $def } else { $a.Trim() } }
$loi = 0

# ------------------------------------------------------------------ 1. kiểm tra
W '1. KIỂM TRA MÔI TRƯỜNG' Cyan
if ($PSScriptRoot -ne "$R\Scripts") { Stop-All "Thư mục chương trình phải là $R (đang ở $(Split-Path $PSScriptRoot)). Chép / clone lại đúng chỗ." }
$mkFile = if ($MkFile) { $MkFile } else { "$R\MatKhau.txt" }; $MK = @{}
if (-not (Test-Path $mkFile)) {
  if ($mkFile -eq "$R\MatKhau.txt" -and (Test-Path "$R\MatKhau.mau.txt")) {   # ($MkFile và $mkFile là CÙNG biến trong PowerShell)
    Copy-Item "$R\MatKhau.mau.txt" $mkFile
    Stop-All "Đã tạo $mkFile từ mẫu (MatKhau.txt không nằm trong git). Chép MatKhau.txt từ máy cũ đè lên, hoặc điền 3 dòng COLLECTOR=, APP=, GRAFANA= rồi chạy lại."
  }
  Stop-All "Chưa có $mkFile (3 dòng COLLECTOR=, APP=, GRAFANA=)."
}
Get-Content $mkFile -Encoding UTF8 | Where-Object { $_ -match '^\s*(COLLECTOR|APP|GRAFANA)\s*=\s*(\S+)\s*$' } | ForEach-Object { $MK[$Matches[1]] = $Matches[2] }
foreach ($k in 'COLLECTOR', 'APP', 'GRAFANA') {
  if (-not $MK[$k]) { Stop-All "MatKhau.txt thiếu dòng $k=..." }
  if ($MK[$k] -cnotmatch '^[A-Za-z0-9@#_.\-]{8,64}$') { Stop-All "Mật khẩu dòng $k không hợp lệ (8–64 ký tự: chữ không dấu, số, @ # _ . -)." }
}
W '   MatKhau.txt: đủ 3 mật khẩu hợp lệ.'
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'; $sqo = @('-C')
if (-not (Test-Path $sq)) { $c = Get-Command sqlcmd -ErrorAction SilentlyContinue; if (-not $c) { Stop-All 'Không tìm thấy sqlcmd (cài cùng SQL Server 2025 / gói "Microsoft Command Line Utilities for SQL Server").' }; $sq = $c.Source; $sqo = @() }
$svcSql = Get-Service "MSSQL`$$Inst" -ErrorAction SilentlyContinue
if (-not $svcSql) {
  $have = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL' -ErrorAction SilentlyContinue).PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { $_.Name }
  Stop-All "Chưa có SQL Server instance $Inst. Cài SQL Server 2025 Express, đặt tên instance = $Inst (đang có: $($have -join ', '))."
}
if ($svcSql.Status -ne 'Running') { Start-Service $svcSql.Name -ErrorAction SilentlyContinue; Start-Sleep 5 }
W "   SQL Server $Inst : $((Get-Service $svcSql.Name).Status)"
function Q($sql, $db = 'master') { $o = & $sq @sqo -S $Srv -E -b -W -h -1 -f 65001 -d $db -Q "SET NOCOUNT ON; $sql" 2>&1 | ForEach-Object { "$_" }; $script:qe = $LASTEXITCODE; ($o -join "`n").Trim() }
$ver = Q "SELECT CAST(SERVERPROPERTY('ProductVersion') AS varchar(20))"
if ($qe -ne 0) { Stop-All "Không kết nối được SQL $Srv bằng tài khoản Windows: $ver" }
W "   Phiên bản SQL: $ver"
$dd = [string](& "$R\Scripts\OLuuTru.ps1")
if ($dd -eq 'C:') { W '   [CHÚ Ý] Máy không có ổ cứng dữ liệu thứ 2 → sao lưu ở C:\MES_Backup (cùng ổ với hệ điều hành).' Yellow }
else { W "   Ổ lưu dữ liệu (sao lưu, ảnh, báo cáo): $dd  (USB / CD không được dùng)" }

# ------------------------------------------------------------------ 2. database
W ''; W '2. DATABASE MES' Cyan
if (-not $DbDir) { $DbDir = "$R\Database" }
$has = (Q "SELECT COUNT(*) FROM sys.databases WHERE name = '$DbName'") -eq '1'
if ($has) { $Db = 'NangCap'; W '   Đã có database MES → nâng cấp lên bản mới nhất (giữ nguyên dữ liệu).' }
elseif (-not $Db) {
  W '   Chưa có database MES. Chọn:'
  W '     1 = KHÔI PHỤC từ file sao lưu .bak của máy chủ cũ (chuyển máy – giữ toàn bộ dữ liệu)'
  W '     2 = TẠO MỚI database trống (máy mẫu IM-01…IM-20 đang tắt, 2 ca 12 giờ, lý do dừng)'
  $Db = if ((Ask 'Chọn 1 hoặc 2' '1') -eq '2') { 'Moi' } else { 'KhoiPhuc' }
}
$fresh = $false
if ($Db -eq 'KhoiPhuc') {
  if (-not $Bak) {
    $cand = @('E:\MES_Backup', "$R\Backup", 'D:\MES_Backup') | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem $_ -Filter *.bak -ErrorAction SilentlyContinue } | Sort-Object LastWriteTime | Select-Object -Last 1
    $Bak = Ask 'Đường dẫn file .bak (chép từ E:\MES_Backup của máy cũ)' $(if ($cand) { $cand.FullName } else { '' })
  }
  if (-not (Test-Path $Bak)) { Stop-All "Không thấy file sao lưu: $Bak" }
  # SQL Server phải đọc được file: cấp quyền đọc cho tài khoản dịch vụ SQL
  icacls (Split-Path $Bak) /grant "NT Service\MSSQL`$${Inst}:(OI)(CI)RX" 2>&1 | Out-Null
  $fl = & $sq @sqo -S $Srv -E -b -W -s '|' -h -1 -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$Bak'" 2>&1 | ForEach-Object { "$_" }
  if ($LASTEXITCODE -ne 0) { Stop-All "Không đọc được file sao lưu: $($fl -join ' ')" }
  $dataDir = Q "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(260))"; $logDir = Q "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(260))"
  $moves = @(); foreach ($l in $fl) { $p = $l -split '\|'; if ($p.Count -lt 3) { continue }
    $dir = if ($p[2].Trim() -eq 'L') { $logDir } else { $dataDir }; $ext = if ($p[2].Trim() -eq 'L') { '_log.ldf' } else { '.mdf' }
    $moves += "MOVE N'$($p[0].Trim())' TO N'$(Join-Path $dir ($DbName + $ext))'" }
  W "   Khôi phục từ $Bak ..."
  $o = Q "RESTORE DATABASE [$DbName] FROM DISK = N'$Bak' WITH $($moves -join ', '), RECOVERY, STATS = 25"
  if ($qe -ne 0) { Stop-All "Khôi phục lỗi: $o" }
  W '   Đã khôi phục database MES.' Green
}
elseif ($Db -eq 'Moi') {
  $fresh = $true
  if (-not $NapKhuon) { $NapKhuon = Ask 'Nạp danh sách 185 khuôn của xưởng (Database\11_DanhSachKhuon.sql + mã tài sản)? Y/N' 'Y' }
}
# chạy danh sách script (đã có thì bỏ qua – chạy lại không sao)
$list = Get-Content "$R\Database\THU_TU_CAI_DAT.txt" -Encoding UTF8 | Where-Object { $_ -match '^\d' } | ForEach-Object { $p = $_ -split '\s+'; [pscustomobject]@{ F = $p[0]; S = $p[1] } }
foreach ($x in $list) {
  if ($x.S -eq 'moi' -and -not ($fresh -and $NapKhuon -match '^[Yy]')) { continue }
  $o = & $sq @sqo -S $Srv -E -b -f 65001 -i "$DbDir\$($x.F)" -v MK_COLLECTOR="$($MK.COLLECTOR)" MK_APP="$($MK.APP)" MK_GRAFANA="$($MK.GRAFANA)" 2>&1 | ForEach-Object { "$_" }
  if ($LASTEXITCODE -ne 0) { W "   [LỖI] $($x.F): $(($o | Select-Object -Last 4) -join ' | ')" Red; Stop-All "Script $($x.F) lỗi – database chưa đầy đủ." }
  W "   OK  $($x.F)"
}
# DB khôi phục từ máy khác: người dùng trong DB chưa gắn với tài khoản SQL mới tạo trên máy này → gắn lại
foreach ($u in 'collector', 'app', 'grafana') { $u = "${TenTk}_$u"; $o = Q "IF USER_ID('$u') IS NOT NULL ALTER USER [$u] WITH LOGIN = [$u];" $DbName; if ($qe -ne 0) { W "   [LỖI] gắn tài khoản $u : $o" Red; $loi++ } }
W '   Đã gắn tài khoản SQL mes_collector / mes_app / mes_grafana với database.'
if ($ChiDb) { W "KẾT QUẢ (chỉ DB): $(if ($loi) { "$loi lỗi" } else { 'OK' })"; exit $loi }

# ------------------------------------------------------------------ 3. SQL Server: Mixed + TCP 14330
W ''; W '3. SQL SERVER: đăng nhập Mixed + TCP 14330' Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\SuaSQL2025.ps1" | Out-Null
if (Test-Path "$R\KetQua\SuaSQL_ketqua.txt") { Get-Content "$R\KetQua\SuaSQL_ketqua.txt" -Encoding UTF8 | Select-Object -Last 6 | ForEach-Object { W "   $_" } }

# ------------------------------------------------------------------ 4. dịch vụ
W ''; W '4. DỊCH VỤ InjectionCollector + MesWeb' Cyan
$svcs = @(@{ N = 'InjectionCollector'; Exe = "$R\Collector\InjectionCollector.exe"; D = 'InjectionMES Collector'; M = 'Thu thap du lieu may duc (FOCAS / Euromap 63 / Modbus) vao SQL Server' },
          @{ N = 'MesWeb'; Exe = "$R\Web\MesWeb.exe"; D = 'InjectionMES Web'; M = 'Giao dien web InjectionMES (http://server:8080)' })
foreach ($s in $svcs) {
  if (-not (Test-Path $s.Exe)) { W "   [LỖI] Thiếu $($s.Exe) – chép đủ thư mục / chạy Scripts\build.bat + install_service.bat." Red; $loi++; continue }
  if (-not (Get-Service $s.N -ErrorAction SilentlyContinue)) {
    sc.exe create $s.N binPath= "`"$($s.Exe)`"" start= delayed-auto DisplayName= "$($s.D)" | Out-Null
    sc.exe description $s.N "$($s.M)" | Out-Null
    sc.exe failure $s.N reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
    W "   Đã tạo dịch vụ $($s.N)."
  }
  Restart-Service $s.N -Force -ErrorAction SilentlyContinue; if ((Get-Service $s.N).Status -ne 'Running') { Start-Service $s.N -ErrorAction SilentlyContinue }
}
foreach ($port in 80, 8080) {
  netsh advfirewall firewall delete rule name="InjectionMES Web $port" | Out-Null
  netsh advfirewall firewall add rule name="InjectionMES Web $port" dir=in action=allow protocol=TCP localport=$port remoteip=LocalSubnet | Out-Null
}
W '   Tường lửa: mở cổng 80, 8080 cho mạng nội bộ.'

# ------------------------------------------------------------------ 5. HTTPS, sao lưu, Grafana
W ''; W '5. HTTPS 8443 · SAO LƯU TỰ ĐỘNG · GRAFANA' Cyan
foreach ($t in @(@('CaiHttps.ps1', 'Https_ketqua.txt', 'HTTPS'), @('CaiSaoLuu.ps1', 'SaoLuu_ketqua.txt', 'Sao lưu'))) {
  & powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\$($t[0])" | Out-Null
  W "   $($t[2]): xong – chi tiết KetQua\$($t[1])"
}
if (-not $Grafana) { $Grafana = Ask 'Cài Grafana (TV sơ đồ xưởng / dashboard – cần Internet)? Y/N' 'N' }
if ($Grafana -match '^[Yy]') {
  & powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\CaiGrafana.ps1" | Out-Null
  & powershell -NoProfile -ExecutionPolicy Bypass -File "$R\Scripts\CaiSoDoXuong.ps1" | Out-Null
  W '   Grafana: xong – chi tiết KetQua\Grafana_ketqua.txt, KetQua\SoDoXuong_ketqua.txt'
} else { W '   Bỏ qua Grafana (cài sau bằng CongCu\CAI_GRAFANA.bat + CAI_SO_DO_XUONG.bat).' }

# ------------------------------------------------------------------ 6. gói cập nhật cũ
W ''; W '6. GÓI CẬP NHẬT' Cyan
$n = 0
Get-ChildItem "$R\CapNhat" -Directory -ErrorAction SilentlyContinue | Where-Object { -not (Test-Path (Join-Path $_.FullName 'DA_CAI.txt')) } | ForEach-Object {
  Set-Content (Join-Path $_.FullName 'DA_CAI.txt') "Đã cài $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – THÀNH CÔNG – có sẵn trong bản cài máy chủ mới (CAI_DAT_MAY_CHU_MOI)" -Encoding UTF8; $n++ }
W "   Đánh dấu $n gói trong CapNhat\ là đã cài (bản cài mới đã gồm sẵn). Lần cập nhật sau dùng CAP_NHAT.bat như bình thường."

# ------------------------------------------------------------------ 7. kiểm tra
W ''; W '7. KIỂM TRA' Cyan
Start-Sleep 8
foreach ($s in 'InjectionCollector', 'MesWeb') { $st = (Get-Service $s -ErrorAction SilentlyContinue).Status; W "   Dịch vụ $s : $st" $(if ($st -eq 'Running') { 'Green' } else { 'Red' }); if ($st -ne 'Running') { $loi++ } }
try { $r = Invoke-WebRequest 'http://localhost:8080/' -UseBasicParsing -TimeoutSec 15; W "   Web http://localhost:8080 : $($r.StatusCode)" Green } catch { W "   [LỖI] Web không trả lời: $($_.Exception.Message) – xem $R\Web\Logs" Red; $loi++ }
$st = & $sq @sqo -S $Srv -E -f 65001 -i "$R\Database\99_SelfTest.sql" 2>&1 | ForEach-Object { "$_" }
$last = ($st | Where-Object { $_ -match 'ĐÚNG|SAI|LỖI' } | Select-Object -Last 1)
W "   99_SelfTest: $last" $(if ($last -match 'TẤT CẢ ĐỀU ĐÚNG') { 'Green' } else { 'Red' }); if ($last -notmatch 'TẤT CẢ ĐỀU ĐÚNG') { $loi++ }
$ip = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254*' } | Select-Object -ExpandProperty IPAddress) -join ', '
W ''
W $(if ($loi) { "KẾT QUẢ: XONG, CÓ $loi MỤC CẦN XEM (dòng [LỖI] / [CHÚ Ý] ở trên)" } else { 'KẾT QUẢ: THÀNH CÔNG' }) $(if ($loi) { 'Yellow' } else { 'Green' })
W "Mở web: http://localhost:8080  ·  máy khác: http://<IP server>:8080 (IP máy này: $ip) · điện thoại: https://<IP>:8443"
if ($Db -eq 'Moi') { W 'DB mới: lần đầu mở web sẽ yêu cầu tạo tài khoản Quản trị; khai báo máy thật ở Danh mục → Máy (máy mẫu IM-xx đang tắt).' }
W 'Nếu IP server khác 192.168.70.250: sửa SERVER_IP đầu file Web\wwwroot\app.js và chạy lại CongCu\CAI_HTTPS.bat.'
W "Kết quả: $Out"
exit $(if ($loi) { 2 } else { 0 })
