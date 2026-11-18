#Requires -RunAsAdministrator
# SỬA MÔI TRƯỜNG SQL SERVER 2025 (instance SQLEXPRESS01) CHO InjectionMES – 17/11/2026
#  1. Bật đăng nhập Mixed (SQL + Windows) – dịch vụ MES dùng tài khoản SQL mes_collector / mes_app
#  2. Bật TCP/IP, cổng cố định 14330 (1433 đã do SQL 2005 Wise Eye dùng) – cho Grafana
#  3. Khởi động lại SQL 2025, thử đăng nhập bằng tài khoản SQL, chạy 99_SelfTest
# Kết quả: C:\InjectionMES\KetQua\SuaSQL_ketqua.txt (không ghi mật khẩu)
$ErrorActionPreference = 'Continue'
$Out = 'C:\InjectionMES\KetQua\SuaSQL_ketqua.txt'
New-Item 'C:\InjectionMES\KetQua' -ItemType Directory -Force | Out-Null
Set-Content $Out "SỬA SQL 2025 – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
function Run($exe, [string[]]$a) { $o = & $exe @a 2>&1 | ForEach-Object { "$_" }; ($o -join "`r`n").TrimEnd() }

$inst = 'SQLEXPRESS01'; $svc = 'MSSQL$' + $inst; $port = '14330'
$id = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL').$inst
if (-not $id) { W "[LỖI] Không thấy instance $inst"; exit 1 }
$base = "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\$id\MSSQLServer"
W "Instance $inst = $id"

Set-ItemProperty $base -Name LoginMode -Value 2 -Type DWord
W '1. Đăng nhập: Mixed (SQL Server and Windows Authentication)'
Set-ItemProperty "$base\SuperSocketNetLib\Tcp" -Name Enabled -Value 1 -Type DWord
Set-ItemProperty "$base\SuperSocketNetLib\Tcp\IPAll" -Name TcpPort -Value $port
Set-ItemProperty "$base\SuperSocketNetLib\Tcp\IPAll" -Name TcpDynamicPorts -Value ''
W "2. TCP/IP: bật, cổng cố định $port (chỉ dùng trong máy, không mở tường lửa)"

W '3. Khởi động lại SQL Server 2025...'
Restart-Service $svc -Force
Start-Sleep -Seconds 8
W ("   {0}: {1}" -f $svc, (Get-Service $svc).Status)
$l = Get-NetTCPConnection -LocalPort ([int]$port) -State Listen -ErrorAction SilentlyContinue
W ("   Cổng {0}: {1}" -f $port, $(if ($l) { 'ĐANG NGHE (OK)' } else { 'CHƯA NGHE' }))

$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
$mk = @{}
foreach ($x in Get-Content 'C:\InjectionMES\MatKhau.txt') { if ($x -match '^\s*(COLLECTOR|APP|GRAFANA)\s*=\s*(\S+)\s*$') { $mk[$Matches[1]] = $Matches[2] } }
W '4. Thử đăng nhập bằng tài khoản SQL (như 2 dịch vụ và Grafana sẽ làm):'
foreach ($u in @(@('mes_collector', 'COLLECTOR', ".\$inst"), @('mes_app', 'APP', ".\$inst"), @('mes_grafana', 'GRAFANA', "tcp:localhost,$port"))) {
    $q = if ($u[0] -eq 'mes_grafana') { 'SET NOCOUNT ON; SELECT 1' } else { 'SET NOCOUNT ON; SELECT COUNT(*) FROM dbo.Machine' }
    $r = Run $sq @('-S', $u[2], '-U', $u[0], '-P', $mk[$u[1]], '-C', '-d', 'MES', '-l', '10', '-W', '-h', '-1', '-Q', $q)
    $ok = ($LASTEXITCODE -eq 0)
    W ("   {0} qua {1}: {2}" -f $u[0], $u[2], $(if ($ok) { "OK ($r)" } else { "LỖI: $r" }))
}

W '5. Tự kiểm tra database (99_SelfTest.sql):'
Push-Location 'C:\InjectionMES\Database'
W (Run $sq @('-S', ".\$inst", '-E', '-C', '-f', '65001', '-i', '99_SelfTest.sql'))
Pop-Location
W ''
W "Đã lưu: $Out"
