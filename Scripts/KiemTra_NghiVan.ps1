#Requires -RunAsAdministrator
# KIỂM TRA CHƯƠNG TRÌNH NGHI VẤN (CHỈ ĐỌC – không xóa/dừng gì). Kết quả: C:\InjectionMES\KetQua\NghiVan_ketqua.txt
# Gửi kèm mã SHA256 để tra trên virustotal.com nếu cần.
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\NghiVan_ketqua.txt"
Set-Content $Out "KIỂM TRA CHƯƠNG TRÌNH NGHI VẤN – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
function T($obj) { ($obj | Format-List | Out-String -Width 300).TrimEnd() -split "`r?`n" | Where-Object { $_ -match '\S' } | ForEach-Object { W "   $_" } }

$files = @('C:\Windows\sqhost.exe', 'C:\Windows\dell\smcard.exe', 'C:\Program Files (x86)\LocalServiceComponents\LocalServiceControl.exe')
$names = @('sqhost', 'smcard', 'LocalServiceControl')

W '1. DỊCH VỤ LIÊN QUAN'
$sv = Get-CimInstance Win32_Service | Where-Object { $_.Name -in 'UPlugPlay', 'SmartCard', 'PlugPlay', 'SCardSvr' -or $_.PathName -match 'sqhost|smcard|LocalServiceControl|\\windows\\dell\\' }
foreach ($s in $sv) { T ($s | Select-Object Name, DisplayName, State, StartMode, StartName, PathName, Description, ProcessId) ; W '' }

W '2. FILE'
foreach ($f in $files + @(Get-ChildItem 'C:\Windows\dell' -File -Recurse -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName)) {
    if (-not (Test-Path $f)) { W "   $f : không có"; continue }
    $i = Get-Item $f -Force; $v = $i.VersionInfo; $sig = Get-AuthenticodeSignature $f
    W "   $f"
    W "      Kích thước $($i.Length) byte · tạo $($i.CreationTime) · sửa $($i.LastWriteTime)"
    W "      Công ty: '$($v.CompanyName)' · Sản phẩm: '$($v.ProductName)' · Mô tả: '$($v.FileDescription)' · Tên gốc: '$($v.OriginalFilename)'"
    W "      Chữ ký số: $($sig.Status) $(if ($sig.SignerCertificate) { '– ' + $sig.SignerCertificate.Subject })"
    W "      SHA256: $((Get-FileHash $f -Algorithm SHA256).Hash)"
}

W ''; W '3. TIẾN TRÌNH + KẾT NỐI RA NGOÀI'
$ps = Get-CimInstance Win32_Process | Where-Object { $names -contains [IO.Path]::GetFileNameWithoutExtension($_.Name) }
foreach ($p in $ps) {
    $par = Get-CimInstance Win32_Process -Filter "ProcessId=$($p.ParentProcessId)" -ErrorAction SilentlyContinue
    W "   PID $($p.ProcessId) $($p.Name) · bắt đầu $($p.CreationDate) · cha: $($par.Name) ($($p.ParentProcessId))"
    W "      Lệnh: $($p.CommandLine)"
    Get-NetTCPConnection -OwningProcess $p.ProcessId -ErrorAction SilentlyContinue | Where-Object { $_.State -in 'Listen', 'Established', 'SynSent' } |
        ForEach-Object { W ("      TCP {0,-11} {1}:{2} → {3}:{4}" -f $_.State, $_.LocalAddress, $_.LocalPort, $_.RemoteAddress, $_.RemotePort) }
    Get-NetUDPEndpoint -OwningProcess $p.ProcessId -ErrorAction SilentlyContinue | ForEach-Object { W "      UDP $($_.LocalAddress):$($_.LocalPort)" }
}
W '   Cổng 23882 (services.exe):'
Get-NetTCPConnection -LocalPort 23882 -ErrorAction SilentlyContinue | ForEach-Object { W "      $($_.State) $($_.LocalAddress):$($_.LocalPort) → $($_.RemoteAddress):$($_.RemotePort)" }
$rpc = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Rpc\Internet' -ErrorAction SilentlyContinue
W "      Cấu hình dải cổng RPC: $(if ($rpc) { ($rpc.Ports -join ',') } else { 'mặc định' })"

W ''; W '4. TỰ KHỞI ĐỘNG (Run, Scheduled Task) có liên quan'
foreach ($k in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run') {
    $p = Get-ItemProperty $k -ErrorAction SilentlyContinue
    if ($p) { $p.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { W "   [$($k.Split(':')[0])] $($_.Name) = $($_.Value)" } }
}
Get-ScheduledTask -ErrorAction SilentlyContinue | ForEach-Object {
    $t = $_; foreach ($a in $t.Actions) { if ("$($a.Execute) $($a.Arguments)" -match 'sqhost|smcard|\\windows\\dell|LocalServiceControl|powershell.*-enc|\\temp\\|appdata\\.*\.exe') {
        W "   Task $($t.TaskPath)$($t.TaskName) [$($t.State)] → $($a.Execute) $($a.Arguments)" } } }

W ''; W '5. ĐIỀU HƯỚNG (DNS / hosts / proxy)'
Get-DnsClientServerAddress -AddressFamily IPv4 | Where-Object { $_.ServerAddresses } | ForEach-Object { W "   DNS $($_.InterfaceAlias): $($_.ServerAddresses -join ', ')" }
$h = Get-Content "$env:SystemRoot\System32\drivers\etc\hosts" -ErrorAction SilentlyContinue | Where-Object { $_ -match '^\s*[^#\s]' }
if ($h) { W '   File hosts (dòng có hiệu lực):'; $h | ForEach-Object { W "      $_" } } else { W '   File hosts: không có dòng nào (bình thường)' }
Get-ChildItem 'Registry::HKEY_USERS' -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'S-1-5-21-\d+-\d+-\d+-\d+$' } | ForEach-Object {
    $ie = Get-ItemProperty "Registry::$($_.Name)\Software\Microsoft\Windows\CurrentVersion\Internet Settings" -ErrorAction SilentlyContinue
    if ($ie -and ($ie.ProxyEnable -eq 1 -or $ie.AutoConfigURL)) { W "   Proxy người dùng $($_.PSChildName): bật=$($ie.ProxyEnable) server=$($ie.ProxyServer) PAC=$($ie.AutoConfigURL)" } }
W "   WinHTTP: $((& netsh winhttp show proxy 2>&1) -join ' ' -replace '\s+', ' ')"

W ''; W '6. PHẦN MỀM DIỆT VIRUS'
try { $m = Get-MpComputerStatus -ErrorAction Stop
    W "   Defender: bật=$($m.AntivirusEnabled) · bảo vệ thời gian thực=$($m.RealTimeProtectionEnabled) · quét nhanh gần nhất $($m.QuickScanEndTime) · quét toàn bộ gần nhất $($m.FullScanEndTime) · mẫu virus $($m.AntivirusSignatureLastUpdated)"
    Get-MpThreatDetection -ErrorAction SilentlyContinue | Sort-Object InitialDetectionTime -Descending | Select-Object -First 15 | ForEach-Object { W "   Phát hiện $($_.InitialDetectionTime): $($_.Resources -join '; ')" }
} catch { W "   Defender không chạy (có thể do FortiClient quản lý): $($_.Exception.Message)" }
Get-CimInstance -Namespace root\SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction SilentlyContinue | ForEach-Object { W "   Đăng ký với Windows: $($_.displayName)" }
W ''; W "Đã lưu: $Out"
