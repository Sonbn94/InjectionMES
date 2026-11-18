#Requires -RunAsAdministrator
<#
  KIỂM TRA MÔI TRƯỜNG SERVER CHO InjectionMES + chạy thử cài database lên SQL Server 2025.
  Kết quả: C:\InjectionMES\KetQua\KiemTra_MoiTruong.txt  (không ghi mật khẩu)
  -KhongCaiDat : chỉ kiểm tra, không chạy các file .sql
#>
param([switch]$KhongCaiDat)
$ErrorActionPreference = 'Continue'
$Out = 'C:\InjectionMES\KetQua\KiemTra_MoiTruong.txt'
New-Item 'C:\InjectionMES\KetQua' -ItemType Directory -Force | Out-Null
Set-Content -Path $Out -Value "KIỂM TRA MÔI TRƯỜNG – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content -Path $Out -Value $t -Encoding UTF8 }
function H($t) { W ''; W "==== $t ====" }
function Run($exe, [string[]]$a) { try { (& $exe @a 2>&1 | Out-String).TrimEnd() } catch { "EXCEPTION: $($_.Exception.Message)" } }

H '1. WINDOWS / .NET'
$os = Get-CimInstance Win32_OperatingSystem
W "$($os.Caption) build $($os.BuildNumber), RAM $([math]::Round($os.TotalVisibleMemorySize/1MB,1)) GB"
$rel = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
W ".NET Framework 4 Release = $rel  ->  $(if ($rel -ge 460798) { 'OK (>= 4.7)' } else { 'THIẾU .NET 4.7' })"
Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object { W ("Ổ {0} trống {1:N1} GB / {2:N0} GB" -f $_.DeviceID, ($_.FreeSpace/1GB), ($_.Size/1GB)) }

H '2. CÁC INSTANCE SQL SERVER'
$inst = @()
foreach ($hive in 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Microsoft SQL Server') {
    $names = Get-ItemProperty "$hive\Instance Names\SQL" -ErrorAction SilentlyContinue
    if (-not $names) { continue }
    foreach ($p in $names.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }) {
        $id = $p.Value; $base = "$hive\$id"
        $setup = Get-ItemProperty "$base\Setup" -ErrorAction SilentlyContinue
        $mss = Get-ItemProperty "$base\MSSQLServer" -ErrorAction SilentlyContinue
        $tcp = Get-ItemProperty "$base\MSSQLServer\SuperSocketNetLib\Tcp" -ErrorAction SilentlyContinue
        $ipall = Get-ItemProperty "$base\MSSQLServer\SuperSocketNetLib\Tcp\IPAll" -ErrorAction SilentlyContinue
        $svcName = if ($p.Name -eq 'MSSQLSERVER') { 'MSSQLSERVER' } else { 'MSSQL$' + $p.Name }
        $svc = Get-Service -Name $svcName -ErrorAction SilentlyContinue
        $o = [pscustomobject]@{
            Name = $p.Name; Id = $id; Version = $setup.Version; Edition = $setup.Edition
            Major = if ($setup.Version) { [int]($setup.Version.Split('.')[0]) } else { 0 }
            LoginMode = $mss.LoginMode; TcpEnabled = $tcp.Enabled; TcpPort = $ipall.TcpPort; TcpDyn = $ipall.TcpDynamicPorts
            Service = $svcName; Status = $svc.Status; StartType = $svc.StartType; Data = $setup.SQLDataRoot
        }
        if (-not ($inst | Where-Object Name -eq $o.Name)) { $inst += $o }
    }
}
$ten = @{ 9 = '2005'; 10 = '2008'; 11 = '2012'; 12 = '2014'; 13 = '2016'; 14 = '2017'; 15 = '2019'; 16 = '2022'; 17 = '2025' }
foreach ($i in $inst) {
    W ("- .\{0}: SQL {1} ({2}) {3} | dịch vụ {4} {5}/{6} | Đăng nhập: {7} | TCP {8} port='{9}' dyn='{10}' | Data: {11}" -f `
        $i.Name, $ten[$i.Major], $i.Version, $i.Edition, $i.Service, $i.Status, $i.StartType,
        $(if ($i.LoginMode -eq 2) { 'Mixed (OK)' } else { 'CHỈ Windows (cần Mixed)' }),
        $(if ($i.TcpEnabled -eq 1) { 'bật' } else { 'TẮT' }), $i.TcpPort, $i.TcpDyn, $i.Data)
}
$sql25 = $inst | Where-Object { $_.Major -ge 16 } | Sort-Object Major -Descending | Select-Object -First 1
if ($sql25) { W ">>> Instance dùng cho MES: .\$($sql25.Name) (SQL $($ten[$sql25.Major]))" } else { W '>>> KHÔNG THẤY SQL Server 2022/2025 nào!' }

H '3. CỔNG 1433 ĐANG DO AI GIỮ'
$c = Get-NetTCPConnection -LocalPort 1433 -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($c) { $pr = Get-CimInstance Win32_Process -Filter "ProcessId=$($c.OwningProcess)"; W "1433 <- PID $($c.OwningProcess) $($pr.Name) $($pr.CommandLine)" } else { W '1433: chưa có ai mở' }
Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -in (Get-Process sqlservr -ErrorAction SilentlyContinue).Id } |
    ForEach-Object { $pr = Get-CimInstance Win32_Process -Filter "ProcessId=$($_.OwningProcess)"; W "sqlservr nghe cổng $($_.LocalPort): $($pr.CommandLine)" }

H '4. SQLCMD'
$cmds = @()
$cmds += Get-Command sqlcmd.exe -All -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
foreach ($r in "$env:ProgramFiles\Microsoft SQL Server", "${env:ProgramFiles(x86)}\Microsoft SQL Server", "$env:ProgramFiles\SqlCmd") {
    if (Test-Path $r) { $cmds += Get-ChildItem $r -Recurse -Filter sqlcmd.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName }
}
$cmds = $cmds | Select-Object -Unique
$first = (Get-Command sqlcmd.exe -ErrorAction SilentlyContinue).Source
$list = foreach ($s in $cmds) { $v = (Get-Item $s).VersionInfo; [pscustomobject]@{ Path = $s; Ver = $v.FileVersion; Major = $v.FileMajorPart } }
foreach ($s in $list) { W ("- {0}  v{1}{2}" -f $s.Path, $s.Ver, $(if ($s.Path -eq $first) { '   <== lệnh "sqlcmd" đang gọi file này' } else { '' })) }
$best = $list | Sort-Object Major -Descending | Select-Object -First 1
if ($best) { W ">>> sqlcmd tốt nhất: $($best.Path) (v$($best.Major))" } else { W '>>> KHÔNG CÓ sqlcmd – cần cài "sqlcmd" (ODBC) hoặc Microsoft Command Line Utilities' }

H '5. THỬ KẾT NỐI'
if ($sql25 -and $best) {
    $q = 'SET NOCOUNT ON; SELECT @@VERSION; SELECT ''DB: '' + name FROM sys.databases WHERE database_id > 4; SELECT ''IsMixed='' + CAST(1 - CAST(SERVERPROPERTY(''IsIntegratedSecurityOnly'') AS int) AS varchar)'
    foreach ($s in @($first, $best.Path) | Select-Object -Unique) {
        if (-not $s) { continue }
        W "--- $s -S .\$($sql25.Name) -E (mặc định)"
        W (Run $s @('-S', ".\$($sql25.Name)", '-E', '-l', '15', '-W', '-h', '-1', '-Q', $q))
        W "--- $s ... -C (tin chứng chỉ tự ký)"
        W (Run $s @('-S', ".\$($sql25.Name)", '-E', '-C', '-l', '15', '-W', '-h', '-1', '-Q', $q))
    }
}

H '6. CÁC THÀNH PHẦN KHÁC'
foreach ($n in 'InjectionCollector', 'MesWeb', 'Grafana', 'SQLBrowser') { $s = Get-Service $n -ErrorAction SilentlyContinue; W ("{0}: {1}" -f $n, $(if ($s) { "$($s.Status)/$($s.StartType)" } else { 'chưa cài' })) }
$mk = 'C:\InjectionMES\MatKhau.txt'; W ("MatKhau.txt: {0}" -f $(if (Test-Path $mk) { 'có' } else { 'THIẾU' }))
W ("E:\MES_Backup: {0}" -f $(if (Test-Path 'E:\MES_Backup') { 'có' } else { 'chưa có' }))

if (-not $KhongCaiDat -and $sql25 -and $best) {
    H "7. CHẠY CÀI DATABASE lên .\$($sql25.Name) bằng $($best.Path)"
    $mkv = @{}
    foreach ($l in Get-Content $mk) { if ($l -match '^\s*(COLLECTOR|APP|GRAFANA)\s*=\s*(\S+)\s*$') { $mkv[$Matches[1]] = $Matches[2] } }
    $extra = @(); if ($best.Major -ge 11) { $extra = @('-C') }
    Push-Location 'C:\InjectionMES\Database'
    foreach ($f in '01_Schema.sql', '02_Oee_Views.sql', '03_SeedData.sql', '04_Users.sql', '05_Upgrade_v2.sql', '06_Update_FanucConfig.sql') {
        W "=== $f"
        $a = @('-S', ".\$($sql25.Name)", '-E', '-b', '-f', '65001', '-i', $f) + $extra +
             @('-v', "MK_COLLECTOR=$($mkv.COLLECTOR)", "MK_APP=$($mkv.APP)", "MK_GRAFANA=$($mkv.GRAFANA)")
        $r = Run $best.Path $a
        W $r
        if ($LASTEXITCODE -ne 0) { W "!!! LỖI ở $f (mã $LASTEXITCODE) – dừng."; break }
    }
    Pop-Location
    if ($LASTEXITCODE -eq 0) { W '>>> CÀI DATABASE THÀNH CÔNG' }
}
W ''; W "Đã lưu: $Out"
