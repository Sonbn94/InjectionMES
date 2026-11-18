#Requires -RunAsAdministrator
<#
  QUÉT HỆ THỐNG PC SERVER InjectionMES (CHỈ ĐỌC – không sửa gì)
  Thu thập: tiến trình đang chạy, dịch vụ, khởi động cùng Windows, tác vụ lập lịch,
  ứng dụng đã cài, SQL Server (database + ai đang kết nối), IIS, cổng đang mở, tính năng Windows.
  Kiểm tra chữ ký số các file đang chạy/tự khởi động (phát hiện mã độc còn sót sau vụ 18/11).
  Kết quả: C:\InjectionMES\KetQua\QuetHeThong_ketqua.txt + thư mục KetQua\QuetHeThong\ (CSV chi tiết)
  Chạy bằng CongCu\QUET_HE_THONG.bat.
#>
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Goc    = 'C:\InjectionMES'
$OutDir = "$Goc\KetQua\QuetHeThong"
if (Test-Path $OutDir) { Remove-Item "$OutDir\*" -Force -Recurse }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$Sum = "$Goc\KetQua\QuetHeThong_ketqua.txt"
Set-Content -Path $Sum -Value '' -Encoding UTF8
$script:SigCache = @{}
function ChuKy($path) {
    if (-not $path -or -not (Test-Path -LiteralPath $path)) { return '' }
    if ($script:SigCache.ContainsKey($path)) { return $script:SigCache[$path] }
    $sg = Get-AuthenticodeSignature -LiteralPath $path
    $r1 = if ($sg.Status -eq 'Valid') { 'OK: ' + ($sg.SignerCertificate.Subject -replace '^CN=("?)([^,"]+).*','$2') } else { "KHÔNG KÝ ($($sg.Status))" }
    $script:SigCache[$path] = $r1; return $r1
}
function W($m, $c = 'Gray') { Write-Host $m -ForegroundColor $c; Add-Content -Path $Sum -Value $m -Encoding UTF8 }
function Csv($data, $name) { $data | Export-Csv -Path (Join-Path $OutDir $name) -NoTypeInformation -Encoding UTF8 }
function Cty($path) {
    if (-not $path) { return '' }
    try { return (Get-Item -LiteralPath $path -ErrorAction Stop).VersionInfo.CompanyName } catch { return '' }
}
function ExeTu($cmd) {
    if (-not $cmd) { return $null }
    $c = [Environment]::ExpandEnvironmentVariables($cmd.Trim())
    if ($c.StartsWith('"')) { return $c.Substring(1, $c.IndexOf('"', 1) - 1) }
    $m = [regex]::Match($c, '^(.+?\.(exe|dll|com|bat|cmd))', 'IgnoreCase')
    if ($m.Success) { return $m.Groups[1].Value }
    return $c.Split(' ')[0]
}

W "QUÉT HỆ THỐNG – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" 'Green'
$os  = Get-CimInstance Win32_OperatingSystem
$cpu = (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average
$up  = (Get-Date) - $os.LastBootUpTime
$tot = [math]::Round($os.TotalVisibleMemorySize/1MB,1); $free = [math]::Round($os.FreePhysicalMemory/1MB,1)
W ("Windows: {0} build {1} | Chạy liên tục: {2} ngày {3} giờ" -f $os.Caption, $os.BuildNumber, $up.Days, $up.Hours)
W ("CPU {0}% | RAM dùng {1}/{2} GB | Commit {3}/{4} GB" -f $cpu, ($tot-$free), $tot, [math]::Round(($os.TotalVirtualMemorySize-$os.FreeVirtualMemory)/1MB,1), [math]::Round($os.TotalVirtualMemorySize/1MB,1))
Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object { W ("Ổ {0} trống {1:N1}/{2:N0} GB" -f $_.DeviceID, ($_.FreeSpace/1GB), ($_.Size/1GB)) }

# 1. Tiến trình
W ''; W '=== 1. Tiến trình (RAM nhiều nhất) ===' 'Cyan'
$svcAll = Get-CimInstance Win32_Service
$procCim = Get-CimInstance Win32_Process
$procs = Get-Process | ForEach-Object {
    $p = $_; $pid0 = $p.Id
    $svcs = ($svcAll | Where-Object { $_.ProcessId -eq $pid0 -and $pid0 -ne 0 } | Select-Object -ExpandProperty Name) -join ','
    $cim = $procCim | Where-Object { $_.ProcessId -eq $pid0 } | Select-Object -First 1
    [pscustomobject]@{
        Name = $p.ProcessName; PID = $pid0; RAM_MB = [math]::Round($p.WorkingSet64/1MB,1)
        Private_MB = [math]::Round($p.PrivateMemorySize64/1MB,1); CPU_s = [math]::Round($p.CPU,0)
        Session = $p.SessionId; Company = $p.Company; ChuKy = (ChuKy $p.Path); Path = $p.Path; Services = $svcs
        CommandLine = if ($cim) { $cim.CommandLine } else { '' }
    }
} | Sort-Object RAM_MB -Descending
Csv $procs '01_TienTrinh.csv'
$procs | Group-Object Name | ForEach-Object {
    [pscustomobject]@{ Name=$_.Name; SoLuong=$_.Count; RAM_MB=[math]::Round(($_.Group | Measure-Object RAM_MB -Sum).Sum,0); Company=($_.Group[0].Company) }
} | Sort-Object RAM_MB -Descending | Select-Object -First 25 | ForEach-Object {
    W ("  {0,7} MB  x{1,-2} {2}  [{3}]" -f $_.RAM_MB, $_.SoLuong, $_.Name, $_.Company)
}
tasklist /svc /fo csv | Out-File (Join-Path $OutDir '01b_TienTrinh_DichVu.csv') -Encoding UTF8

# 2. Dịch vụ
W ''; W '=== 2. Dịch vụ không phải Microsoft / đang chạy ===' 'Cyan'
$svc = $svcAll | ForEach-Object {
    $exe = ExeTu $_.PathName
    $co = Cty $exe
    [pscustomobject]@{
        Name=$_.Name; DisplayName=$_.DisplayName; State=$_.State; StartMode=$_.StartMode; DelayedStart=$_.DelayedAutoStart
        Account=$_.StartName; PID=$_.ProcessId; Company=$co; ChuKy=(ChuKy $exe); Path=$_.PathName; Description=$_.Description
    }
}
Csv ($svc | Sort-Object Company, Name) '02_DichVu.csv'
$svc | Where-Object { $_.Company -notmatch 'Microsoft' -and ($_.State -eq 'Running' -or $_.StartMode -eq 'Auto') } |
    Sort-Object Company | ForEach-Object { W ("  {0,-8} {1,-6} {2}  ({3})  [{4}] {5}" -f $_.State, $_.StartMode, $_.Name, $_.DisplayName, $_.Company, $_.ChuKy) }
W ("  Tổng: {0} dịch vụ đang chạy, {1} Automatic." -f ($svc | Where-Object State -eq 'Running').Count, ($svc | Where-Object StartMode -eq 'Auto').Count)

# 3. Khởi động cùng Windows
W ''; W '=== 3. Khởi động cùng Windows (Run / Startup folder) ===' 'Cyan'
function Approved($loc, $name) {
    $base = if ($loc -like 'HKLM*') { 'HKLM:' } else { 'HKCU:' }
    foreach ($k in 'Run','Run32','StartupFolder') {
        $v = (Get-ItemProperty "$base\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\$k" -Name $name -ErrorAction SilentlyContinue).$name
        if ($v) { if ($v[0] -eq 3) { return 'Đã tắt (Task Manager)' } else { return 'Bật' } }
    }
    return 'Bật'
}
$st = Get-CimInstance Win32_StartupCommand | ForEach-Object {
    [pscustomobject]@{ Name=$_.Name; User=$_.User; Location=$_.Location; Command=$_.Command; TrangThai=(Approved $_.Location $_.Name); Company=(Cty (ExeTu $_.Command)); ChuKy=(ChuKy (ExeTu $_.Command)) }
}
Csv $st '03_KhoiDong.csv'
$st | ForEach-Object { W ("  [{0}] {1}  <{2}>  {3}  | {4}" -f $_.TrangThai, $_.Name, $_.User, $_.Command, $_.ChuKy) }

# 4. Tác vụ lập lịch (ngoài \Microsoft\)
W ''; W '=== 4. Tác vụ lập lịch không phải của Windows ===' 'Cyan'
$tasks = Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\Microsoft\*' } | ForEach-Object {
    $i = $_ | Get-ScheduledTaskInfo
    [pscustomobject]@{
        Path=$_.TaskPath; Name=$_.TaskName; State=$_.State; RunAs=$_.Principal.UserId
        Triggers=(($_.Triggers | ForEach-Object { $_.CimClass.CimClassName -replace 'MSFT_Task','' -replace 'Trigger','' }) -join ',')
        Action=(($_.Actions | ForEach-Object { "$($_.Execute) $($_.Arguments)" }) -join ' ; ')
        ChuKy=(ChuKy (ExeTu "$(@($_.Actions)[0].Execute)"))
        LastRun=$i.LastRunTime; LastResult=$i.LastTaskResult; NextRun=$i.NextRunTime
    }
}
Csv $tasks '04_TacVuLapLich.csv'
$tasks | ForEach-Object { W ("  {0,-8} {1}{2}  [{3}]  -> {4}  | {5}" -f $_.State, $_.Path, $_.Name, $_.Triggers, $_.Action, $_.ChuKy) }
Get-ScheduledTask | Where-Object { $_.TaskPath -like '\Microsoft\*' -and $_.State -ne 'Disabled' } |
    Select-Object TaskPath, TaskName, State | Export-Csv (Join-Path $OutDir '04b_TacVu_Microsoft_DangBat.csv') -NoTypeInformation -Encoding UTF8

# 5. Ứng dụng đã cài
W ''; W '=== 5. Ứng dụng đã cài (Win32) ===' 'Cyan'
$keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
$apps = Get-ItemProperty $keys | Where-Object { $_.DisplayName -and -not $_.SystemComponent -and $_.DisplayName -notmatch '^(Security )?Update for|^Definition Update' } |
    Select-Object DisplayName, DisplayVersion, Publisher, InstallDate, @{n='Size_MB';e={[math]::Round($_.EstimatedSize/1024,0)}}, InstallLocation, QuietUninstallString, UninstallString |
    Sort-Object DisplayName -Unique
Csv $apps '05_UngDung.csv'
W ("  {0} ứng dụng (đã bỏ các bản vá Office). Xem 05_UngDung.csv" -f $apps.Count)
Get-AppxPackage -AllUsers | Select-Object Name, Version, NonRemovable | Export-Csv (Join-Path $OutDir '05b_AppStore.csv') -NoTypeInformation -Encoding UTF8

# 6. SQL Server
W ''; W '=== 6. SQL Server: database, bộ nhớ, ai đang kết nối ===' 'Cyan'
$sqlcmds = @()
$sqlcmds += Get-ChildItem 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\*\Tools\Binn\SQLCMD.EXE' | Sort-Object FullName -Descending | Select-Object -ExpandProperty FullName
$sqlcmds += Get-ChildItem 'C:\Program Files\Microsoft SQL Server\*\Tools\Binn\SQLCMD.EXE','C:\Program Files (x86)\Microsoft SQL Server\*\Tools\Binn\SQLCMD.EXE' | Sort-Object FullName -Descending | Select-Object -ExpandProperty FullName
$inst = @()
foreach ($k in 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Microsoft SQL Server\Instance Names\SQL') {
    $p = Get-ItemProperty $k
    if ($p) { $p.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { $inst += [pscustomobject]@{ Inst=$_.Name; Id=$_.Value } } }
}
$q = @"
SET NOCOUNT ON;
PRINT '--- Phiên bản'; SELECT CAST(SERVERPROPERTY('ProductVersion') AS varchar(30)) + ' ' + CAST(SERVERPROPERTY('Edition') AS varchar(60));
PRINT '--- Database (MB)'; SELECT d.name, d.state_desc, (SELECT SUM(size)*8/1024 FROM sys.master_files mf WHERE mf.database_id=d.database_id) AS MB FROM sys.databases d WHERE d.database_id>4 ORDER BY d.name;
PRINT '--- Lần đọc/ghi gần nhất từ lúc SQL khởi động'; SELECT DB_NAME(database_id) AS db, MAX(last_user_seek) seek, MAX(last_user_scan) scan, MAX(last_user_update) upd FROM sys.dm_db_index_usage_stats WHERE database_id>4 GROUP BY database_id;
PRINT '--- Kết nối đang mở'; SELECT program_name, host_name, login_name, COUNT(*) n FROM sys.dm_exec_sessions WHERE is_user_process=1 GROUP BY program_name, host_name, login_name;
PRINT '--- max server memory (MB)'; SELECT value_in_use FROM sys.configurations WHERE name='max server memory (MB)';
PRINT '--- SQL khởi động lúc'; SELECT create_date FROM sys.databases WHERE name='tempdb';
"@
$qf = Join-Path $env:TEMP 'quet_sql.sql'; Set-Content -Path $qf -Value $q -Encoding UTF8
foreach ($i in $inst) {
    $svcName = if ($i.Inst -eq 'MSSQLSERVER') { 'MSSQLSERVER' } else { "MSSQL`$$($i.Inst)" }
    $s = $svc | Where-Object Name -eq $svcName
    $pr = $procs | Where-Object { $_.PID -eq $s.PID -and $s.PID -ne 0 } | Select-Object -First 1
    W ("  .\{0}  ({1}) dịch vụ {2}/{3}, RAM {4} MB" -f $i.Inst, $i.Id, $s.State, $s.StartMode, $pr.RAM_MB) 'Yellow'
    $f = Join-Path $OutDir ("06_SQL_{0}.txt" -f $i.Inst)
    if ($s.State -ne 'Running') { "Dịch vụ không chạy" | Out-File $f -Encoding UTF8; continue }
    $server = if ($i.Inst -eq 'MSSQLSERVER') { '.' } else { ".\$($i.Inst)" }
    $ok = $false
    foreach ($exe in $sqlcmds) {
        $args1 = @('-S', $server, '-E', '-W', '-s', '|', '-i', $qf, '-l', '10')
        if ($exe -match 'ODBC\\1[78]0') { $args1 += '-C' }
        $out = & $exe @args1 2>&1 | Out-String
        if ($LASTEXITCODE -eq 0 -and $out -match '--- Database') { $out | Out-File $f -Encoding UTF8; $ok = $true; break }
    }
    if ($ok) { Get-Content $f | Select-Object -First 40 | ForEach-Object { W ("      $_") } }
    else { "Không kết nối được bằng Windows auth: $out" | Out-File $f -Encoding UTF8; W '      (không kết nối được bằng Windows auth)' 'Red' }
}

# 7. IIS
W ''; W '=== 7. IIS (web server Windows) ===' 'Cyan'
$appcmd = "$env:windir\system32\inetsrv\appcmd.exe"
if (Test-Path $appcmd) {
    $iis = @(); $iis += '--- Sites'; $iis += & $appcmd list site; $iis += '--- Apps'; $iis += & $appcmd list app
    $iis += '--- AppPools'; $iis += & $appcmd list apppool; $iis += '--- Worker process'; $iis += & $appcmd list wp
    $iis | Out-File (Join-Path $OutDir '07_IIS.txt') -Encoding UTF8
    $iis | ForEach-Object { W "  $_" }
    $logDir = "$env:SystemDrive\inetpub\logs\LogFiles"
    if (Test-Path $logDir) {
        Get-ChildItem $logDir -Recurse -File | Sort-Object LastWriteTime -Descending | Select-Object -First 5 |
            ForEach-Object { W ("  log: {0}  {1:yyyy-MM-dd HH:mm}  {2:N0} KB" -f $_.FullName, $_.LastWriteTime, ($_.Length/1KB)) }
    }
} else { W '  Không có IIS.' }

# 8. Cổng đang mở
W ''; W '=== 8. Cổng TCP đang lắng nghe ===' 'Cyan'
$ports = Get-NetTCPConnection -State Listen | Sort-Object LocalPort -Unique | ForEach-Object {
    $pp = $procs | Where-Object PID -eq $_.OwningProcess | Select-Object -First 1
    [pscustomobject]@{ Port=$_.LocalPort; Address=$_.LocalAddress; PID=$_.OwningProcess; Process=$pp.Name; Services=$pp.Services }
}
Csv $ports '08_Cong.csv'
$ports | Where-Object { $_.Port -lt 49152 } | ForEach-Object { W ("  {0,-6} {1,-15} {2} {3}" -f $_.Port, $_.Address, $_.Process, $_.Services) }
$est = Get-NetTCPConnection -State Established | Where-Object { $_.RemoteAddress -notmatch '^(127\.|::1)' } | ForEach-Object {
    $pp = $procs | Where-Object PID -eq $_.OwningProcess | Select-Object -First 1
    [pscustomobject]@{ Local="$($_.LocalAddress):$($_.LocalPort)"; Remote="$($_.RemoteAddress):$($_.RemotePort)"; Process=$pp.Name; Services=$pp.Services }
}
Csv $est '08b_KetNoiDangMo.csv'

# 9. Tính năng Windows đang bật
W ''; W '=== 9. Tính năng Windows đang bật ===' 'Cyan'
$feat = Get-WindowsOptionalFeature -Online | Where-Object State -eq 'Enabled' | Select-Object FeatureName | Sort-Object FeatureName
Csv $feat '09_TinhNang.csv'
W ('  ' + (($feat.FeatureName) -join ', '))

# 10. Thiết bị hiển thị / phần cứng (để biết USB Display có đang dùng)
W ''; W '=== 10. Màn hình / thiết bị ===' 'Cyan'
Get-CimInstance Win32_VideoController | ForEach-Object { W ("  GPU: {0} | {1}x{2} | trạng thái {3}" -f $_.Name, $_.CurrentHorizontalResolution, $_.CurrentVerticalResolution, $_.Status) }
Get-CimInstance Win32_DesktopMonitor | ForEach-Object { W ("  Màn hình: {0} ({1})" -f $_.Name, $_.Status) }
Get-PnpDevice -PresentOnly | Where-Object { $_.Class -in 'Printer','Image','SmartCardReader','Biometric','Display','Monitor','AudioEndpoint' } |
    Select-Object Class, FriendlyName, Status | Export-Csv (Join-Path $OutDir '10_ThietBi.csv') -NoTypeInformation -Encoding UTF8

# 11. Tổng hợp file KHÔNG CHỮ KÝ đang chạy / tự khởi động
W ''; W '=== 11. File KHÔNG có chữ ký số đang chạy hoặc tự khởi động (cần xem kỹ) ===' 'Cyan'
$ns = @()
$ns += $procs | Where-Object { $_.ChuKy -like 'KHÔNG*' } | ForEach-Object { "  Tiến trình  $($_.Name) PID $($_.PID)  $($_.Path)" }
$ns += $svc   | Where-Object { $_.ChuKy -like 'KHÔNG*' } | ForEach-Object { "  Dịch vụ     $($_.Name) [$($_.State)/$($_.StartMode)]  $($_.Path)" }
$ns += $st    | Where-Object { $_.ChuKy -like 'KHÔNG*' } | ForEach-Object { "  Khởi động   $($_.Name)  $($_.Command)" }
$ns += $tasks | Where-Object { $_.ChuKy -like 'KHÔNG*' -and $_.State -ne 'Disabled' } | ForEach-Object { "  Tác vụ      $($_.Path)$($_.Name)  $($_.Action)" }
if ($ns) { $ns | Sort-Object -Unique | ForEach-Object { W $_ 'Yellow' } } else { W '  Không có.' }

W ''; W "XONG. Tóm tắt: $Sum | Chi tiết CSV: $OutDir" 'Green'
W 'Quay lại Claude, nhắn "đã quét xong" để nhận danh sách đề xuất tắt.' 'Green'
Add-Content "$Goc\LICH_SU_CAP_NHAT.md" "`r`n> **Đã quét hệ thống** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – xem KetQua\QuetHeThong_ketqua.txt." -Encoding UTF8
