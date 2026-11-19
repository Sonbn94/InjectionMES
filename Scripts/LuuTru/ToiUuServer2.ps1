#Requires -RunAsAdministrator
<#
  TỐI ƯU SERVER ĐỢT 2 (18/11/2026) – dựa trên KetQua\QuetHeThong_ketqua.txt
  Máy chỉ làm server thu thập dữ liệu. GIỮ: MES (SQLEXPRESS01, Collector, MesWeb, Grafana), SQL 2005 Wise Eye/bảo vệ (SQLEXPRESS + SQLBrowser),
  IIS (phần mềm bảo vệ ra/vào cổng 8090), MISA, UniKey, EvnSigner, LocalServiceControl (chữ ký số), UltraViewer, RDP, Defender, Claude.
  GỠ (anh Sơn chọn "xóa hết"): FortiClient, driver đầu đọc vân tay FPSensor (DpHost/iZHost), máy in EPSON L1800, Nmap + Npcap.
  TẮT: dịch vụ cập nhật nền (Foxit, Google, Edge), NVIDIA/Intel đồ họa thừa, CEIP SQL, MSMQ, WIA, CDP, thông báo đẩy, chẩn đoán…
       mục khởi động OneDriveSetup/Edge/USB Display, tác vụ OneDrive/Edge/Google/Lightshot/EPSON/Npcap,
       13 plugin datasource Grafana không dùng (chỉ giữ MSSQL).
  Tự kiểm tra MES/Grafana/IIS sau khi sửa; MSMQ làm hỏng web bảo vệ thì tự bật lại.
  Kết quả: KetQua\ToiUu2_ketqua.txt · Quay lại: KetQua\ToiUu2_KhoiPhuc.ps1 (Run as administrator)
#>
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Goc = 'C:\InjectionMES'
$Out = "$Goc\KetQua\ToiUu2_ketqua.txt"
$KhoiPhuc = "$Goc\KetQua\ToiUu2_KhoiPhuc.ps1"
$Ts = Get-Date -Format 'yyyyMMdd_HHmmss'
Set-Content $Out "TỐI ƯU SERVER ĐỢT 2 – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t, $c = 'Gray') { Write-Host $t -ForegroundColor $c; Add-Content $Out $t -Encoding UTF8 }
$kp = New-Object System.Collections.ArrayList
[void]$kp.Add("#Requires -RunAsAdministrator")
[void]$kp.Add("# Quay lại tối ưu đợt 2 ($Ts). Phần mềm đã GỠ không tự cài lại được.")
$script:Loi = 0

function Ram { $o = Get-CimInstance Win32_OperatingSystem; [math]::Round(($o.TotalVisibleMemorySize - $o.FreePhysicalMemory)/1MB, 2) }
function Web($url) {
    try { $r1 = Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 15 -MaximumRedirection 5 -ErrorAction Stop; return [int]$r1.StatusCode }
    catch { if ($_.Exception.Response) { return [int]$_.Exception.Response.StatusCode } else { return 0 } }
}
function TatDV($ten) {
    foreach ($dv in @(Get-Service -Name $ten -ErrorAction SilentlyContinue)) {
        $n = $dv.Name
        $cu = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$n" -Name Start -ErrorAction SilentlyContinue).Start
        if ($cu -eq 4) { continue }
        [void]$kp.Add("Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\$n' -Name Start -Value $cu; Start-Service '$n' -ErrorAction SilentlyContinue")
        Stop-Service -Name $n -Force -ErrorAction SilentlyContinue
        try { Set-Service -Name $n -StartupType Disabled -ErrorAction Stop }
        catch { Set-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$n" -Name Start -Value 4 -ErrorAction SilentlyContinue }
        $st = (Get-Service -Name $n).Status
        W ("   Tắt {0,-38} {1}  (trước: Start={2}, giờ: {3})" -f $n, $dv.DisplayName, $cu, $st)
    }
}
function TatMau($ten) {   # dịch vụ mẫu theo người dùng (CDPUserSvc_xxxxx…)
    $k = "HKLM:\SYSTEM\CurrentControlSet\Services\$ten"
    if (Test-Path $k) {
        $cu = (Get-ItemProperty $k -Name Start).Start
        if ($cu -ne 4) { [void]$kp.Add("Set-ItemProperty '$k' -Name Start -Value $cu"); Set-ItemProperty $k -Name Start -Value 4; W "   Tắt mẫu $ten (có hiệu lực sau khi khởi động lại)" }
    }
    Get-Service "$($ten)_*" -ErrorAction SilentlyContinue | ForEach-Object { Stop-Service $_.Name -Force -ErrorAction SilentlyContinue }
}
function TatTask($tp, $tn) {
    foreach ($t in @(Get-ScheduledTask -TaskPath $tp -ErrorAction SilentlyContinue | Where-Object { $_.TaskName -like $tn })) {
        if ($t.State -eq 'Disabled') { continue }
        Disable-ScheduledTask -TaskPath $t.TaskPath -TaskName $t.TaskName -ErrorAction SilentlyContinue | Out-Null
        [void]$kp.Add("Enable-ScheduledTask -TaskPath '$($t.TaskPath)' -TaskName '$($t.TaskName)' | Out-Null")
        W "   Tắt tác vụ $($t.TaskPath)$($t.TaskName)"
    }
}
function Go($ten, $exe, $args0, $timeout = 300) {
    if (-not (Test-Path $exe)) { W "   $ten : không thấy trình gỡ ($exe) – bỏ qua"; return $false }
    W "   Đang gỡ $ten ..."
    $p = Start-Process -FilePath $exe -ArgumentList $args0 -PassThru -WindowStyle Hidden
    if (-not $p.WaitForExit($timeout * 1000)) { try { $p.Kill() } catch {}; W "   [!] $ten : trình gỡ chạy quá $timeout s – đã dừng" 'Yellow'; return $false }
    W "   $ten : mã thoát $($p.ExitCode)"
    return ($p.ExitCode -in 0, 1641, 3010)
}

# ---------------------------------------------------------------------------
W ''; W '0. TRƯỚC KHI SỬA' 'Cyan'
$ramTruoc = Ram; $pcTruoc = (Get-Process).Count
$webTruoc = @{ 'MES :80' = (Web 'http://localhost/'); 'MES :8080' = (Web 'http://localhost:8080/'); 'Bảo vệ IIS :8090' = (Web 'http://localhost:8090/'); 'Grafana :3000' = (Web 'http://localhost:3000/api/health') }
W "   RAM dùng $ramTruoc GB · $pcTruoc tiến trình"
$webTruoc.GetEnumerator() | Sort-Object Name | ForEach-Object { W ("   {0,-18} HTTP {1}" -f $_.Name, $_.Value) }
try {
    New-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore' -Name SystemRestorePointCreationFrequency -Value 0 -PropertyType DWord -Force | Out-Null
    Enable-ComputerRestore -Drive 'C:\' -ErrorAction SilentlyContinue
    Checkpoint-Computer -Description "Truoc ToiUu2 $Ts" -RestorePointType MODIFY_SETTINGS -ErrorAction Stop
    W "   Đã tạo điểm khôi phục 'Truoc ToiUu2 $Ts'."
} catch { W "   [!] Không tạo được điểm khôi phục: $($_.Exception.Message)" 'Yellow' }

# ---------------------------------------------------------------------------
W ''; W '1. GỠ PHẦN MỀM KHÔNG DÙNG' 'Cyan'
# FortiClient
Stop-Process -Name FortiTray, FortiClient, FCDBLog, FortiProxy, FortiSettings -Force -ErrorAction SilentlyContinue
$fc = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like 'FortiClient*' } | Select-Object -First 1
if ($fc) {
    $ok = Go 'FortiClient' 'msiexec.exe' "/x $($fc.PSChildName) /qn /norestart" 600
    if (-not $ok) { W '   FortiClient không gỡ được tự động → tắt dịch vụ thay thế (gỡ tay: Settings > Apps > FortiClient).' 'Yellow' }
} else { W '   FortiClient: không còn.' }
TatDV 'FA_Scheduler'; TatDV 'FortiClient*'; TatDV 'fortishield'; TatDV 'FortiSslvpnDaemon'
# Đầu đọc vân tay (ZKTeco FPSensor: DpHost, iZHost)
Stop-Service DpHost, iZHost -Force -ErrorAction SilentlyContinue
$okFP = Go 'Fingerprint Reader Driver (FPSensor)' 'C:\Program Files (x86)\FPSensor\unins000.exe' '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' 300
TatDV 'DpHost'; TatDV 'iZHost'
# Nmap + Npcap
Go 'Nmap' 'C:\Program Files (x86)\Nmap\uninstall.exe' '/S' 180 | Out-Null
Start-Sleep 10
Go 'Npcap' 'C:\Program Files\Npcap\uninstall.exe' '/S' 180 | Out-Null
Start-Sleep 10
TatTask '\' 'npcapwatchdog'
if (Test-Path 'C:\Program Files\Npcap\uninstall.exe') { TatDV 'npcap'; W '   [!] Npcap bản miễn phí có thể không gỡ im lặng được – đã tắt driver; gỡ tay: Settings > Apps > Npcap.' 'Yellow' }
# Máy in EPSON L1800 (Spooler đang tắt → bật tạm để gỡ máy in + driver)
$spCu = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\Spooler' -Name Start).Start
Set-Service Spooler -StartupType Manual; Start-Service Spooler -ErrorAction SilentlyContinue; Start-Sleep 3
Get-Printer -ErrorAction SilentlyContinue | Where-Object { $_.DriverName -like '*EPSON*' -or $_.Name -like '*EPSON*' } | ForEach-Object { Remove-Printer -Name $_.Name -ErrorAction SilentlyContinue; W "   Gỡ máy in $($_.Name)" }
Start-Sleep 2
Get-PrinterDriver -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '*EPSON*' } | ForEach-Object { Remove-PrinterDriver -Name $_.Name -RemoveFromDriverStore -ErrorAction SilentlyContinue; W "   Gỡ driver $($_.Name)" }
Stop-Service Spooler -Force -ErrorAction SilentlyContinue; Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\Spooler' -Name Start -Value $spCu
TatDV 'EPSON_PM_RPCV4_*'
TatTask '\' 'EPSON*'

# ---------------------------------------------------------------------------
W ''; W '2. TẮT DỊCH VỤ KHÔNG CẦN CHO SERVER' 'Cyan'
'FoxitReaderUpdateService', 'GoogleUpdaterService*', 'GoogleUpdaterInternalService*', 'edgeupdate', 'edgeupdatem', 'wuauserv',
'NVDisplay.ContainerLocalSystem', 'cplspcon', 'cphs', 'igfxCUIService*', 'jhi_service',
'SQLTELEMETRY*', 'stisvc', 'CDPSvc', 'WpnService', 'TabletInputService', 'SSDPSRV', 'FDResPub', 'fdPHost',
'PcaSvc', 'DPS', 'WdiServiceHost', 'WdiSystemHost', 'MSMQ', 'NetTcpPortSharing' | ForEach-Object { TatDV $_ }
TatMau 'CDPUserSvc'; TatMau 'WpnUserService'

# ---------------------------------------------------------------------------
W ''; W '3. KHỞI ĐỘNG CÙNG WINDOWS' 'Cyan'
$runKeys = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run')
$runKeys += Get-ChildItem 'Registry::HKEY_USERS' -ErrorAction SilentlyContinue | ForEach-Object { "Registry::$($_.Name)\Software\Microsoft\Windows\CurrentVersion\Run" }
foreach ($k in $runKeys) {
    $vals = Get-ItemProperty $k -ErrorAction SilentlyContinue
    if (-not $vals) { continue }
    foreach ($pr in $vals.PSObject.Properties) {
        if ($pr.Name -like 'PS*') { continue }
        if ($pr.Name -like 'OneDriveSetup' -or $pr.Name -like 'OneDrive' -or $pr.Name -like 'MicrosoftEdgeAutoLaunch_*' -or $pr.Name -in 'flvga_tray', 'Windows Usb Display') {
            $v = "$($pr.Value)" -replace "'", "''"
            [void]$kp.Add("New-ItemProperty '$k' -Name '$($pr.Name)' -Value '$v' -PropertyType String -Force | Out-Null")
            Remove-ItemProperty $k -Name $pr.Name -ErrorAction SilentlyContinue
            W "   Bỏ $($pr.Name)  ($($k -replace 'Registry::',''))"
        }
    }
}
Stop-Process -Name WinUsbDisplay, flvga_tray -Force -ErrorAction SilentlyContinue
W '   Dừng WinUsbDisplay (đã ngốn ~1600 s CPU, máy không có màn hình USB nào).'
# Edge không chạy nền / không tự khởi động
$ep = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'
if (-not (Test-Path $ep)) { New-Item $ep -Force | Out-Null }
'StartupBoostEnabled', 'BackgroundModeEnabled' | ForEach-Object { New-ItemProperty $ep -Name $_ -Value 0 -PropertyType DWord -Force | Out-Null }
[void]$kp.Add("Remove-ItemProperty '$ep' -Name StartupBoostEnabled, BackgroundModeEnabled -ErrorAction SilentlyContinue")
W '   Edge: tắt Startup Boost và chạy nền (chính sách máy).'
# Ô tìm kiếm không gọi Bing/web (SearchApp nhẹ hơn)
$sp = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search'
if (-not (Test-Path $sp)) { New-Item $sp -Force | Out-Null }
'AllowCortana', 'ConnectedSearchUseWeb', 'DisableWebSearch' | ForEach-Object { $val = if ($_ -eq 'DisableWebSearch') { 1 } else { 0 }; New-ItemProperty $sp -Name $_ -Value $val -PropertyType DWord -Force | Out-Null }
[void]$kp.Add("Remove-ItemProperty '$sp' -Name AllowCortana, ConnectedSearchUseWeb, DisableWebSearch -ErrorAction SilentlyContinue")
W '   Tìm kiếm Start: tắt Cortana/Bing.'

# ---------------------------------------------------------------------------
W ''; W '4. TÁC VỤ LẬP LỊCH THỪA' 'Cyan'
TatTask '\' 'OneDrive*'
TatTask '\' 'MicrosoftEdgeUpdateTask*'
TatTask '\' 'PlatformExperiencesHelper*'
TatTask '\' 'update-S-*'; TatTask '\' 'update-sys'
TatTask '\' 'User_Feed_Synchronization*'
TatTask '\GoogleSystem\GoogleUpdater\' '*'
TatTask '\GoogleUserPEH\' '*'
W '   Giữ: InjectionMES Backup, MES_CapNhatMauVirus, Intel PTT.'

# ---------------------------------------------------------------------------
W ''; W '5. GRAFANA: CHỈ NẠP PLUGIN MSSQL (bỏ 13 plugin datasource không dùng)' 'Cyan'
$ini = "$env:ProgramFiles\GrafanaLabs\grafana\conf\custom.ini"
$dis = 'cloudwatch,stackdriver,elasticsearch,influxdb,grafana-postgresql-datasource,jaeger,loki,mysql,opentsdb,prometheus,grafana-pyroscope-datasource,tempo,zipkin,grafana-azure-monitor-datasource,graphite,parca,grafana-testdata-datasource'
if (Test-Path $ini) {
    $bak = "$ini.bak_$Ts"; Copy-Item $ini $bak
    [void]$kp.Add("Copy-Item '$bak' '$ini' -Force; Restart-Service Grafana -Force")
    $txt = Get-Content $ini -Raw
    if ($txt -notmatch '(?m)^\s*disable_plugins\s*=') {
        if ($txt -match '(?m)^\[plugins\]') { $txt = $txt -replace '(?m)^\[plugins\]\s*$', "[plugins]`r`ndisable_plugins = $dis" }
        else { $txt = $txt.TrimEnd() + "`r`n`r`n# Server chi dung datasource MSSQL - khong nap plugin khac (moi plugin la 1 tien trinh ~20 MB)`r`n[plugins]`r`ndisable_plugins = $dis`r`n" }
        Set-Content $ini $txt -Encoding ASCII
    }
    $gpx0 = @(Get-Process gpx_* -ErrorAction SilentlyContinue).Count
    $dash0 = Web 'http://localhost:3000/api/dashboards/uid/mes-floor'
    Restart-Service Grafana -Force
    $okG = $false
    for ($i = 0; $i -lt 40; $i++) { Start-Sleep 3; if ((Web 'http://localhost:3000/api/health') -eq 200) { $okG = $true; break } }
    Start-Sleep 8
    $dash = Web 'http://localhost:3000/api/dashboards/uid/mes-floor'
    $gpx1 = @(Get-Process gpx_* -ErrorAction SilentlyContinue)
    $mssql = @($gpx1 | Where-Object { $_.Name -like '*mssql*' }).Count
    if (-not $okG -or ($dash0 -eq 200 -and $dash -ne 200) -or $mssql -eq 0) {
        W "   [LỖI] Grafana sau khi sửa: health=$okG, sơ đồ xưởng HTTP $dash, plugin mssql=$mssql → TRẢ LẠI cấu hình cũ" 'Red'
        Copy-Item $bak $ini -Force; Restart-Service Grafana -Force; $script:Loi++
    } else { W "   OK: Grafana chạy, sơ đồ xưởng HTTP 200, plugin MSSQL chạy. Tiến trình plugin: $gpx0 → $($gpx1.Count)" }
} else { W "   Không thấy $ini – bỏ qua." }

# ---------------------------------------------------------------------------
W ''; W '6. KIỂM TRA SAU KHI SỬA' 'Cyan'
Start-Sleep 5
$web8090 = Web 'http://localhost:8090/'
if ($webTruoc['Bảo vệ IIS :8090'] -eq 200 -and $web8090 -ne 200) {
    W "   [!] Web bảo vệ :8090 trả HTTP $web8090 sau khi tắt MSMQ → bật lại MSMQ + Net.Tcp" 'Yellow'
    'MSMQ', 'NetTcpPortSharing' | ForEach-Object { Set-Service $_ -StartupType Automatic; Start-Service $_ -ErrorAction SilentlyContinue }
    iisreset /restart | Out-Null; Start-Sleep 5
}
$webSau = @{ 'MES :80' = (Web 'http://localhost/'); 'MES :8080' = (Web 'http://localhost:8080/'); 'Bảo vệ IIS :8090' = (Web 'http://localhost:8090/'); 'Grafana :3000' = (Web 'http://localhost:3000/api/health') }
foreach ($e in ($webSau.GetEnumerator() | Sort-Object Name)) {
    $tr = $webTruoc[$e.Name]; $okW = ($e.Value -eq $tr) -or ($e.Value -eq 200)
    if (-not $okW) { $script:Loi++ }
    W ("   {0} {1,-18} HTTP trước {2} → sau {3}" -f $(if ($okW) { '[OK]  ' } else { '[LỖI]' }), $e.Name, $tr, $e.Value) $(if ($okW) { 'Gray' } else { 'Red' })
}
foreach ($n in 'MSSQL$SQLEXPRESS01', 'MSSQL$SQLEXPRESS', 'SQLBrowser', 'InjectionCollector', 'MesWeb', 'Grafana', 'W3SVC', 'TermService', 'UltraViewService', 'LanmanServer', 'WinDefend', 'W32Time', 'Schedule') {
    $s1 = Get-Service $n -ErrorAction SilentlyContinue
    if (-not $s1) { W "   [--]   $n chưa cài"; continue }
    $okS = $s1.Status -eq 'Running'; if (-not $okS) { $script:Loi++; Start-Service $n -ErrorAction SilentlyContinue }
    W ("   {0} {1} ({2}, {3})" -f $(if ($okS) { '[OK]  ' } else { '[LỖI]' }), $n, $s1.Status, $s1.StartType) $(if ($okS) { 'Gray' } else { 'Red' })
}
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
if (Test-Path $sq) {
    $m = & $sq -S '.\SQLEXPRESS01' -E -C -d MES -h -1 -W -Q "SET NOCOUNT ON; SELECT CAST(SUM(CASE WHEN Kind IN (1,2,3) THEN 1 ELSE 0 END) AS varchar) + ' máy đang gửi dữ liệu / ' + CAST(COUNT(*) AS varchar) + ' máy trong sơ đồ' FROM dbo.vw_FloorStatus" 2>&1 | Out-String
    W "   Thu thập dữ liệu: $($m.Trim())"
}
$ramSau = Ram; $pcSau = (Get-Process).Count
W ''; W ("   RAM dùng: {0} GB → {1} GB · tiến trình: {2} → {3}" -f $ramTruoc, $ramSau, $pcTruoc, $pcSau) 'Green'
W '   (Giảm thêm sau khi KHỞI ĐỘNG LẠI máy: dịch vụ mẫu theo người dùng, driver đã gỡ.)'

$kp | Set-Content $KhoiPhuc -Encoding UTF8
W ''
if ($script:Loi -eq 0) { W 'HOÀN TẤT – KHÔNG LỖI. Nên khởi động lại máy lúc tiện, rồi chạy CongCu\QUET_HE_THONG.bat để đối chiếu.' 'Green' }
else { W "HOÀN TẤT – CÓ $($script:Loi) LỖI (xem các dòng [LỖI]) – báo Claude." 'Red' }
W "Quay lại: chuột phải $KhoiPhuc → Run with PowerShell (quyền admin), hoặc System Restore 'Truoc ToiUu2 $Ts'."
W "Đã lưu: $Out"
Add-Content "$Goc\LICH_SU_CAP_NHAT.md" "`r`n> **Đã chạy tối ưu server đợt 2** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – $(if ($script:Loi -eq 0) { 'KHÔNG LỖI' } else { "$($script:Loi) LỖI" }), RAM $ramTruoc → $ramSau GB – xem KetQua\ToiUu2_ketqua.txt." -Encoding UTF8
