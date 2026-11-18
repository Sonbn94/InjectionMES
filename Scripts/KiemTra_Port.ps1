#Requires -RunAsAdministrator
# KIỂM TRA CỔNG MẠNG ĐANG MỞ trên server (CHỈ ĐỌC – không thay đổi gì). Kết quả: C:\InjectionMES\KetQua\Port_ketqua.txt
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\Port_ketqua.txt"
Set-Content $Out "KIỂM TRA CỔNG MẠNG – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
function T($obj) { ($obj | Format-Table -AutoSize | Out-String -Width 400).TrimEnd() -split "`r?`n" | ForEach-Object { W "   $_" } }

# tiến trình + dịch vụ
$procs = @{}; Get-Process -IncludeUserName -ErrorAction SilentlyContinue | ForEach-Object { $procs[$_.Id] = $_ }
if ($procs.Count -eq 0) { Get-Process | ForEach-Object { $procs[$_.Id] = $_ } }
$svcs = @{}; Get-CimInstance Win32_Service | Where-Object { $_.ProcessId -gt 0 } | ForEach-Object { if ($svcs[[int]$_.ProcessId]) { $svcs[[int]$_.ProcessId] += ',' + $_.Name } else { $svcs[[int]$_.ProcessId] = $_.Name } }
function PInfo($id) { $p = $procs[[int]$id]; [pscustomobject]@{ Name = $(if ($p) { $p.ProcessName } else { '?' }); Svc = $svcs[[int]$id]; Path = $(if ($p) { $p.Path } else { '' }) } }

W '0. CARD MẠNG / IP'
T (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' } | Select-Object InterfaceAlias, IPAddress, PrefixLength, PrefixOrigin)
T (Get-NetConnectionProfile | Select-Object InterfaceAlias, Name, NetworkCategory)

W ''; W '1. CỔNG TCP ĐANG MỞ (LISTEN)'
$tcp = Get-NetTCPConnection -State Listen | Sort-Object LocalPort, LocalAddress -Unique | ForEach-Object {
    $i = PInfo $_.OwningProcess
    [pscustomobject]@{ Port = $_.LocalPort; Address = $_.LocalAddress; PID = $_.OwningProcess; Process = $i.Name; Service = $i.Svc; Path = $i.Path } }
T $tcp

W ''; W '2. CỔNG UDP (trừ cổng tạm > 49151)'
$udp = Get-NetUDPEndpoint | Where-Object { $_.LocalPort -le 49151 } | Sort-Object LocalPort, LocalAddress -Unique | ForEach-Object {
    $i = PInfo $_.OwningProcess
    [pscustomobject]@{ Port = $_.LocalPort; Address = $_.LocalAddress; PID = $_.OwningProcess; Process = $i.Name; Service = $i.Svc } }
T $udp

W ''; W '3. CHUYỂN HƯỚNG CỔNG (netsh portproxy) – điều hướng cổng sang máy/cổng khác'
$pp = & netsh interface portproxy show all 2>&1
if (($pp | Where-Object { $_ -match '\d+\.\d+\.\d+\.\d+|\*' }).Count -eq 0) { W '   (không có)' } else { $pp | ForEach-Object { W "   $_" } }

W ''; W '4. NAT / ĐỊNH TUYẾN / CHIA SẺ INTERNET'
try { $nat = Get-NetNat -ErrorAction Stop; if ($nat) { T ($nat | Select-Object Name, InternalIPInterfaceAddressPrefix, Active) } else { W '   Get-NetNat: không có' } } catch { W '   Get-NetNat: không có' }
try { $sm = Get-NetNatStaticMapping -ErrorAction Stop; if ($sm) { W '   Ánh xạ cổng NAT:'; T ($sm | Select-Object NatName, Protocol, ExternalIPAddress, ExternalPort, InternalIPAddress, InternalPort) } } catch {}
$rt = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters' -ErrorAction SilentlyContinue).IPEnableRouter
W "   Định tuyến IP (IPEnableRouter): $(if ($rt -eq 1) { 'BẬT – máy đang làm router' } else { 'tắt' })"
T (Get-NetIPInterface -AddressFamily IPv4 | Where-Object { $_.Forwarding -eq 'Enabled' } | Select-Object InterfaceAlias, Forwarding)
foreach ($s in 'RemoteAccess', 'SharedAccess', 'iphlpsvc', 'W3SVC', 'TermService', 'WinRM', 'FTPSVC', 'LanmanServer', 'SSDPSRV', 'upnphost', 'MSSQL$SQLEXPRESS', 'MSSQL$SQLEXPRESS01', 'SQLBrowser', 'Grafana', 'MesWeb', 'InjectionCollector') {
    $g = Get-Service $s -ErrorAction SilentlyContinue
    if ($g) { W ("   Dịch vụ {0,-22} {1,-8} khởi động: {2}" -f $s, $g.Status, $g.StartType) } }

W ''; W '5. ĐỊA CHỈ WEB ĐĂNG KÝ VỚI WINDOWS (http.sys)'
& netsh http show urlacl 2>&1 | Where-Object { $_ -match 'URL|Reserved|Đặt trước|User|Người' } | ForEach-Object { W "   $_" }
& netsh http show sslcert 2>&1 | Where-Object { $_ -match 'IP:port|Hostname|Certificate Hash|Application ID' } | ForEach-Object { W "   $_" }
W "   Proxy hệ thống: $((& netsh winhttp show proxy 2>&1) -join ' ' -replace '\s+', ' ')"

W ''; W '6. TƯỜNG LỬA – LUẬT CHO PHÉP VÀO (đang bật, có chỉ định cổng hoặc chương trình ngoài Windows)'
try {
    $prof = Get-NetFirewallProfile | Select-Object Name, Enabled, DefaultInboundAction
    T $prof
    $rules = Get-NetFirewallRule -Direction Inbound -Action Allow -Enabled True -ErrorAction Stop
    $pf = @{}; Get-NetFirewallPortFilter -All | ForEach-Object { $pf[$_.InstanceID] = $_ }
    $af = @{}; Get-NetFirewallAddressFilter -All | ForEach-Object { $af[$_.InstanceID] = $_ }
    $ap = @{}; Get-NetFirewallApplicationFilter -All | ForEach-Object { $ap[$_.InstanceID] = $_ }
    $list = foreach ($r in $rules) {
        $p = $pf[$r.Name]; $prg = $ap[$r.Name].Program
        $anyPort = (-not $p) -or ($p.LocalPort -contains 'Any')
        $sysPrg = (-not $prg) -or $prg -eq 'Any' -or $prg -eq 'System' -or $prg -like '%SystemRoot%*' -or $prg -like 'C:\Windows\*'
        if ($anyPort -and $sysPrg) { continue }                 # bỏ luật mặc định của Windows không gắn cổng
        [pscustomobject]@{ Rule = $r.DisplayName; Profile = $r.Profile; Proto = $p.Protocol; Port = ($p.LocalPort -join ','); Remote = ($af[$r.Name].RemoteAddress -join ','); Program = $ap[$r.Name].Program }
    }
    T ($list | Sort-Object { [int](($_.Port -split '[,-]')[0] -replace '\D', '0') }, Rule)
} catch { W "   [LỖI] đọc tường lửa: $($_.Exception.Message)" }

W ''; W '7. KẾT NỐI ĐANG MỞ TỪ MÁY KHÁC VÀO (ESTABLISHED, cổng nghe của máy này)'
$lp = @($tcp | Select-Object -ExpandProperty Port)
$est = Get-NetTCPConnection -State Established | Where-Object { $lp -contains $_.LocalPort -and $_.RemoteAddress -notmatch '^(127\.|::1)' } |
    Group-Object LocalPort, RemoteAddress | ForEach-Object { $c = $_.Group[0]; [pscustomobject]@{ Port = $c.LocalPort; From = $c.RemoteAddress; Count = $_.Count; Process = (PInfo $c.OwningProcess).Name } }
if ($est) { T ($est | Sort-Object Port, From) } else { W '   (không có)' }
W ''; W "Đã lưu: $Out"
