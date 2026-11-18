#Requires -RunAsAdministrator
# LÀM SẠCH SERVER SAU XÂM NHẬP (18/11/2026) – chạy bằng CongCu\LAM_SACH.bat (Run as administrator)
# Kết quả: C:\InjectionMES\KetQua\LamSach_ketqua.txt · Mẫu mã độc nén lại (không chạy được) ở C:\CachLy\ để IT phân tích.
# Các bước: 1 sao lưu DB MES · 2 diệt tiến trình · 3 xóa dịch vụ giả · 4 xóa tự khởi động · 5 cách ly + xóa file
#           6 tìm thêm dấu vết · 7 tường lửa (hỏi trước) · 8 quét virus · 9 kiểm tra lại
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'; $Ts = Get-Date -Format 'yyyyMMdd_HHmmss'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\LamSach_ketqua.txt"
Set-Content $Out "LÀM SẠCH SERVER – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }

# ---- dấu hiệu nhận biết (từ KetQua\NghiVan_ketqua.txt)
$BadDir   = 'C:\Windows\dell'
$BadFiles = @('C:\Windows\sqhost.exe')
$BadSvc   = @('UPlugPlay', 'SmartCard')                              # dịch vụ giả (thật là PlugPlay, SCardSvr – KHÔNG đụng)
$BadNames = @('sqhost', 'smcard', 'miWalk', 'miWalk32', 'rdpcIip', 'windrlver', 'svhost', 'tor-gencert')
$BadRx    = 'sqhost|smcard|\\windows\\dell\\|miwalk|rdpciip|windrlver|\\svhost\.exe|netwalker|walker_updater|torrc'
$TorIPs   = @('164.132.64.24', '91.214.191.60', '192.42.116.57')
$Quar = 'C:\CachLy'

W 'CẢNH BÁO: làm sạch tay không chắc chắn loại bỏ hết cửa hậu. Sau khi chạy: đổi mọi mật khẩu từ máy khác, theo dõi, và nên cài lại Windows khi có thể.'
$ans = Read-Host 'Gõ Y rồi Enter để bắt đầu làm sạch (phím khác = hủy)'
if ($ans -ne 'Y' -and $ans -ne 'y') { W 'ĐÃ HỦY.'; exit 0 }

# ---------------- 1. sao lưu database MES trước khi đụng vào máy
W ''; W '1. SAO LƯU DATABASE MES'
$bk = 'C:\MES_SaoLuu'; New-Item $bk -ItemType Directory -Force | Out-Null
& icacls $bk /grant 'NT SERVICE\MSSQL$SQLEXPRESS01:(OI)(CI)M' 2>&1 | Out-Null
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'; if (-not (Test-Path $sq)) { $sq = 'sqlcmd' }
$o = & $sq -S '.\SQLEXPRESS01' -E -C -b -Q "BACKUP DATABASE MES TO DISK = N'$bk\MES_$Ts.bak' WITH COPY_ONLY, INIT, CHECKSUM" 2>&1
if ($LASTEXITCODE -eq 0) { W "   OK: $bk\MES_$Ts.bak ($([math]::Round((Get-Item "$bk\MES_$Ts.bak").Length / 1MB, 1)) MB) – CHÉP RA USB rồi rút USB ra." }
else { W "   [LỖI] sao lưu: $($o -join ' ')"; if ((Read-Host 'Sao lưu lỗi. Vẫn tiếp tục làm sạch? (Y/N)') -notmatch '^[Yy]$') { W 'Dừng.'; exit 1 } }

# ---------------- 2. chặn và diệt tiến trình
W ''; W '2. DIỆT TIẾN TRÌNH MÃ ĐỘC'
foreach ($s in $BadSvc) {
    $c = Get-CimInstance Win32_Service -Filter "Name='$s'" -ErrorAction SilentlyContinue
    if ($c -and $c.PathName -match $BadRx) { & sc.exe config $s start= disabled 2>&1 | Out-Null; & sc.exe failure $s reset= 0 actions= '' 2>&1 | Out-Null; W "   Tắt tự chạy dịch vụ $s" }
    elseif ($c) { W "   [BỎ QUA] dịch vụ $s trỏ tới $($c.PathName) – không khớp dấu hiệu, không đụng" }
}
for ($i = 0; $i -lt 5; $i++) {
    $ps = Get-CimInstance Win32_Process | Where-Object { ($BadNames -contains [IO.Path]::GetFileNameWithoutExtension($_.Name)) -or ($_.ExecutablePath -match $BadRx) }
    if (-not $ps) { break }
    foreach ($p in $ps) { try { Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop; W "   Đã diệt PID $($p.ProcessId) $($p.ExecutablePath)" } catch { W "   [LỖI] không diệt được PID $($p.ProcessId): $($_.Exception.Message)" } }
    Start-Sleep 2
}

# ---------------- 3. xóa dịch vụ giả + mọi dịch vụ trỏ vào file mã độc
W ''; W '3. XÓA DỊCH VỤ GIẢ'
Get-CimInstance Win32_Service | Where-Object { $_.PathName -match $BadRx } | ForEach-Object {
    $o = & sc.exe delete $_.Name 2>&1; W "   Xóa dịch vụ $($_.Name) ($($_.PathName)): $($o -join ' ')" }

# ---------------- 4. tự khởi động: Run, Scheduled Task, WMI, IFEO (cửa hậu phím tắt)
W ''; W '4. XÓA MỤC TỰ KHỞI ĐỘNG'
$runKeys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce',
           'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce'
Get-ChildItem 'Registry::HKEY_USERS' | Where-Object { $_.Name -match 'S-1-5-21-[\d-]+$' } | ForEach-Object { $runKeys += "Registry::$($_.Name)\Software\Microsoft\Windows\CurrentVersion\Run"; $runKeys += "Registry::$($_.Name)\Software\Microsoft\Windows\CurrentVersion\RunOnce" }
foreach ($k in $runKeys) { $p = Get-ItemProperty $k -ErrorAction SilentlyContinue; if (-not $p) { continue }
    $p.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' -and "$($_.Value)" -match $BadRx } | ForEach-Object { Remove-ItemProperty $k -Name $_.Name -Force; W "   Xóa Run: $k \ $($_.Name) = $($_.Value)" } }
Get-ScheduledTask -ErrorAction SilentlyContinue | ForEach-Object { $t = $_
    if (($t.Actions | ForEach-Object { "$($_.Execute) $($_.Arguments)" }) -join ' ' -match $BadRx) { Unregister-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath -Confirm:$false; W "   Xóa tác vụ hẹn giờ $($t.TaskPath)$($t.TaskName)" } }
foreach ($c in Get-CimInstance -Namespace root\subscription -ClassName CommandLineEventConsumer -ErrorAction SilentlyContinue) {
    if ("$($c.CommandLineTemplate) $($c.ExecutablePath)" -match $BadRx) {
        Get-CimInstance -Namespace root\subscription -ClassName __FilterToConsumerBinding | Where-Object { $_.Consumer.Name -eq $c.Name } | Remove-CimInstance
        $c | Remove-CimInstance; W "   Xóa WMI consumer $($c.Name): $($c.CommandLineTemplate)" } }
$ifeo = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options'
foreach ($e in 'sethc.exe', 'utilman.exe', 'osk.exe', 'magnify.exe', 'narrator.exe', 'displayswitch.exe', 'atbroker.exe') {
    $d = (Get-ItemProperty "$ifeo\$e" -ErrorAction SilentlyContinue).Debugger
    if ($d) { Remove-ItemProperty "$ifeo\$e" -Name Debugger -Force; W "   Xóa cửa hậu màn hình đăng nhập: $e → $d" } }
W '   (xong)'

# ---------------- 5. cách ly (nén mẫu) + xóa file
W ''; W '5. CÁCH LY VÀ XÓA FILE'
New-Item $Quar -ItemType Directory -Force | Out-Null
$list = @($BadFiles | Where-Object { Test-Path $_ })
if (Test-Path $BadDir) { $list += $BadDir }
if ($list) {
    Get-ChildItem $list -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { "{0}`t{1}`t{2}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash, $_.Length, $_.FullName } | Set-Content "$Quar\DanhSach_$Ts.txt" -Encoding UTF8
    try { Compress-Archive -Path $list -DestinationPath "$Quar\MauMaDoc_$Ts.zip" -Force -ErrorAction Stop; W "   Đã nén mẫu (không chạy được) vào $Quar\MauMaDoc_$Ts.zip + danh sách SHA256 – để IT phân tích, KHÔNG giải nén trên máy này." }
    catch { W "   (không nén được mẫu – có thể Defender đã chặn: $($_.Exception.Message))" }
    foreach ($f in $list) {
        & takeown /F $f /R /D Y 2>&1 | Out-Null; & icacls $f /grant 'Administrators:F' /T /C 2>&1 | Out-Null
        try { Remove-Item $f -Recurse -Force -ErrorAction Stop; W "   Đã xóa $f" } catch { W "   [LỖI] chưa xóa được $f : $($_.Exception.Message) – khởi động lại máy rồi chạy lại script" }
    }
} else { W '   Không còn file nào ở các vị trí đã biết.' }

# ---------------- 6. tìm thêm dấu vết (chỉ báo cáo)
W ''; W '6. TÌM THÊM DẤU VẾT (chỉ báo cáo, không xóa)'
$since = Get-Date '2026-03-01'
$cand = Get-ChildItem 'C:\Windows', 'C:\Windows\System32', 'C:\Windows\SysWOW64', 'C:\ProgramData', 'C:\Windows\Temp', 'C:\Users\Public' -File -Force -ErrorAction SilentlyContinue |
    Where-Object { $_.Extension -in '.exe', '.dll', '.cmd', '.bat', '.ps1', '.vbs' -and $_.CreationTime -gt $since }
$n = 0
foreach ($f in $cand) { $s = Get-AuthenticodeSignature $f.FullName -ErrorAction SilentlyContinue
    if ($s.Status -ne 'Valid') { $n++; W ("   Chưa ký: {0}  (tạo {1:dd/MM/yyyy})" -f $f.FullName, $f.CreationTime) } }
Get-ChildItem 'C:\Windows\*' -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.CreationTime -gt $since -and $_.Name -notmatch '^(Logs|Temp|Prefetch|SoftwareDistribution|WinSxS|servicing|Installer|System32|SysWOW64|assembly|Microsoft\.NET|Panther|INF|CbsTemp|LiveKernelReports)$' } |
    ForEach-Object { W ("   Thư mục mới trong C:\Windows: {0} (tạo {1:dd/MM/yyyy})" -f $_.FullName, $_.CreationTime) }
if ($n -eq 0) { W '   Không thấy file chương trình chưa ký mới ở các thư mục hệ thống.' }
W '   Tài khoản trên máy (kiểm tra tài khoản lạ):'
Get-LocalUser | ForEach-Object { W ("      {0,-22} bật={1,-5} đăng nhập cuối={2} · đổi mật khẩu={3}" -f $_.Name, $_.Enabled, $_.LastLogon, $_.PasswordLastSet) }
W "   Nhóm Administrators: $((Get-LocalGroupMember Administrators -ErrorAction SilentlyContinue | ForEach-Object Name) -join ', ')"
W "   Nhóm Remote Desktop Users: $((Get-LocalGroupMember 'Remote Desktop Users' -ErrorAction SilentlyContinue | ForEach-Object Name) -join ', ')"
$tc = Get-NetTCPConnection -State Established -ErrorAction SilentlyContinue | Where-Object { $TorIPs -contains $_.RemoteAddress -or $_.RemotePort -in 9001, 9030, 9050, 9150, 9200 }
if ($tc) { $tc | ForEach-Object { W "   [CẢNH BÁO] còn kết nối nghi Tor: $($_.RemoteAddress):$($_.RemotePort) PID $($_.OwningProcess)" } } else { W '   Không còn kết nối Tor.' }

# ---------------- 7. tường lửa
W ''; W '7. TƯỜNG LỬA'
if (-not (Get-NetFirewallRule -DisplayName 'CHAN - ma doc cong 89' -ErrorAction SilentlyContinue)) { New-NetFirewallRule -DisplayName 'CHAN - ma doc cong 89' -Direction Inbound -Action Block -Protocol TCP -LocalPort 89 | Out-Null }
if (-not (Get-NetFirewallRule -DisplayName 'CHAN - Tor relay da thay' -ErrorAction SilentlyContinue)) { New-NetFirewallRule -DisplayName 'CHAN - Tor relay da thay' -Direction Outbound -Action Block -RemoteAddress $TorIPs | Out-Null }
W '   Đã thêm luật chặn cổng 89 và các địa chỉ Tor đã thấy (chỉ có tác dụng khi tường lửa bật).'
$prof = Get-NetFirewallProfile | Where-Object { -not $_.Enabled }
if ($prof) {
    W "   Hồ sơ đang TẮT: $(($prof | ForEach-Object Name) -join ', ')"
    W '   Bật tường lửa sẽ CHẶN mọi kết nối vào trừ: MES (8080, 8443, 3000), Remote Desktop, chia sẻ file trong mạng nội bộ,'
    W '   và (thêm mới) SQL chấm công 1433/1434 + Paradise HRM 6900/7900 chỉ trong mạng nội bộ.'
    if ((Read-Host 'Bật tường lửa ngay? (Y/N)') -match '^[Yy]$') {
        foreach ($r in @(@('MES - SQL cham cong 1433', 'TCP', 1433), @('MES - SQL Browser 1434', 'UDP', 1434), @('MES - Paradise HRM 6900', 'TCP', 6900), @('MES - Paradise HRM 7900', 'TCP', 7900))) {
            if (-not (Get-NetFirewallRule -DisplayName $r[0] -ErrorAction SilentlyContinue)) {
                New-NetFirewallRule -DisplayName $r[0] -Direction Inbound -Action Allow -Protocol $r[1] -LocalPort $r[2] -RemoteAddress LocalSubnet | Out-Null } }
        Set-NetFirewallProfile -Profile Domain, Private, Public -Enabled True -DefaultInboundAction Block -DefaultOutboundAction Allow
        W '   ĐÃ BẬT tường lửa cả 3 hồ sơ. Nếu phần mềm nào trên máy khác mất kết nối, báo Claude để thêm luật.'
        W '   Tắt lại (khẩn cấp): Set-NetFirewallProfile -Profile Private,Public -Enabled False'
    } else { W '   Chưa bật tường lửa (theo lựa chọn).' }
} else { W '   Tường lửa đã bật đủ 3 hồ sơ.' }

# ---------------- 8. quét virus
W ''; W '8. QUÉT VIRUS (Windows Defender)'
try {
    Update-MpSignature -ErrorAction Stop; W '   Đã cập nhật mẫu virus.'
    Start-MpScan -ScanType QuickScan -ErrorAction Stop; W '   Quét nhanh xong.'
    Get-MpThreatDetection -ErrorAction SilentlyContinue | Where-Object { $_.InitialDetectionTime -gt (Get-Date).AddHours(-2) } | ForEach-Object { W "   Phát hiện: $($_.Resources -join '; ')" }
    Start-Process "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -ArgumentList '-Scan', '-ScanType', '2' -WindowStyle Hidden; W '   Đã bắt đầu QUÉT TOÀN BỘ chạy nền (mất vài giờ) – kết quả xem trong Windows Security → Protection history.'
} catch { W "   [LỖI] Defender: $($_.Exception.Message) – hãy quét toàn bộ bằng FortiClient." }

# ---------------- 9. kiểm tra lại
W ''; W '9. KIỂM TRA LẠI'
W "   Cổng 89: $(if (Get-NetTCPConnection -LocalPort 89 -State Listen -ErrorAction SilentlyContinue) { 'VẪN MỞ – chưa sạch' } else { 'đã đóng' })"
W "   Cổng 5053: $(if (Get-NetTCPConnection -LocalPort 5053 -State Listen -ErrorAction SilentlyContinue) { 'VẪN MỞ – chưa sạch' } else { 'đã đóng' })"
W "   Thư mục $BadDir : $(if (Test-Path $BadDir) { 'VẪN CÒN' } else { 'đã xóa' })"
W "   Dịch vụ MES: MesWeb=$((Get-Service MesWeb -ErrorAction SilentlyContinue).Status) · InjectionCollector=$((Get-Service InjectionCollector -ErrorAction SilentlyContinue).Status) · SQL=$((Get-Service 'MSSQL$SQLEXPRESS01' -ErrorAction SilentlyContinue).Status)"
W ''
W 'VIỆC TIẾP THEO: 1) chép C:\MES_SaoLuu ra USB · 2) khởi động lại máy rồi chạy CongCu\KIEM_TRA_NGHI_VAN.bat để xác nhận không tái nhiễm'
W '               3) từ máy khác: đổi mật khẩu Windows (Administrator, Huong-NguyenThi…), email, MatKhau.txt (Scripts\doi_mat_khau.bat), Grafana, web MES'
W '               4) báo IT kiểm tra máy 192.168.1.83 và các máy trong 192.168.70.x / 192.168.10.x'
Add-Content "$R\LICH_SU_CAP_NHAT.md" "`r`n> **Đã chạy làm sạch server** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – xem KetQua\LamSach_ketqua.txt." -Encoding UTF8
W "Đã lưu: $Out"
