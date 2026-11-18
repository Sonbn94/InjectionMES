#Requires -RunAsAdministrator
# KIỂM TRA CỔNG HTTPS 8443 của web MES (CHỈ ĐỌC – không thay đổi gì trên máy).
# Kiểm tra: dịch vụ MesWeb, http.sys (URL đăng ký, gắn chứng chỉ, iplisten), chứng chỉ, cổng LISTEN, tường lửa,
#           thử kết nối + bắt tay TLS qua TỪNG IP của server (không chỉ localhost), log lỗi HTTPERR của http.sys.
# Kết quả: C:\InjectionMES\KetQua\KiemTraHttps_ketqua.txt
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\KiemTraHttps_ketqua.txt"
Set-Content $Out "KIỂM TRA HTTPS 8443 – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
function WB($lines) { foreach ($l in ($lines | Out-String -Width 220) -split "`r?`n") { if ($l.Trim()) { W "   $l" } } }
$Port = 8443
$Loi = New-Object System.Collections.ArrayList

$ips = @(Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | Select-Object -ExpandProperty IPAddress)
W "IP server: $($ips -join ', ')"

# ---- 1. dịch vụ + cấu hình
W ''
W '1. DỊCH VỤ MesWeb'
$svc = Get-Service MesWeb -ErrorAction SilentlyContinue
if ($svc) { W "   Trạng thái: $($svc.Status)" } else { W '   [LỖI] Không thấy dịch vụ MesWeb'; [void]$Loi.Add('Không có dịch vụ MesWeb') }
if ($svc -and $svc.Status -ne 'Running') { [void]$Loi.Add('Dịch vụ MesWeb không chạy') }
$cfg = "$R\Web\MesWeb.exe.config"
if (Test-Path $cfg) {
    $up = ([xml](Get-Content $cfg -Raw)).configuration.appSettings.add | Where-Object { $_.key -eq 'UrlPrefix' } | Select-Object -ExpandProperty value
    W "   UrlPrefix = $up"
    if ($up -notmatch 'https://\+:8443/') { [void]$Loi.Add('UrlPrefix chưa có https://+:8443/') }
}
$log = Get-ChildItem "$R\Web\Logs\web_*.log" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
if ($log) { W "   10 dòng cuối $($log.Name):"; Get-Content $log.FullName -Tail 10 -Encoding UTF8 | ForEach-Object { W "     $_" } }

# ---- 2. http.sys
W ''
W '2. HTTP.SYS'
W '   URL đang được nghe (servicestate):'
$ss = netsh http show servicestate view=requestq verbose=no 2>&1 | Select-String -Pattern ':8080|:8443' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique
if ($ss) { $ss | ForEach-Object { W "     $_" } } else { W '     (không thấy URL 8080/8443 nào được đăng ký)' }
if (-not ($ss -match '8443')) { [void]$Loi.Add('http.sys không có URL nào đăng ký cổng 8443 (MesWeb chưa nghe 8443)') }
W '   iplisten (trống = nghe mọi IP – đúng):'
$il = netsh http show iplisten 2>&1 | Where-Object { $_ -match '\d+\.\d+|::' }
if ($il) { $il | ForEach-Object { W "     $($_.Trim())" }; [void]$Loi.Add('http.sys có danh sách iplisten – chỉ nghe các IP trong danh sách') } else { W '     (trống)' }
W '   Gắn chứng chỉ (sslcert) cho cổng 8443:'
$sc = netsh http show sslcert 2>&1
$blk = @(); $in = $false
foreach ($l in $sc) {
    if ($l -match '(IP:port|Hostname:port)\s*:\s*(\S+)') { $in = ($Matches[2] -match ":$Port$") }
    if ($in -and $l.Trim()) { $blk += $l.Trim() }
}
if ($blk) { $blk | ForEach-Object { W "     $_" } } else { W '     [LỖI] Không có chứng chỉ nào gắn vào cổng 8443'; [void]$Loi.Add('Chưa gắn chứng chỉ vào cổng 8443 (chạy lại CongCu\CAI_HTTPS.bat)') }
$hash = ($blk | Where-Object { $_ -match 'Certificate Hash' }) -replace '.*:\s*', ''
if ($hash) {
    $c = Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Thumbprint -eq $hash.Trim().ToUpper() }
    if (-not $c) { W "     [LỖI] Chứng chỉ $hash KHÔNG còn trong LocalMachine\My"; [void]$Loi.Add('Chứng chỉ gắn vào 8443 đã bị xóa') }
    else {
        $san = ($c.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' } | ForEach-Object { $_.Format($false) })
        W "     Chứng chỉ: $($c.Subject) · khóa riêng: $($c.HasPrivateKey) · hết hạn $($c.NotAfter.ToString('dd/MM/yyyy'))"
        W "     SAN: $san"
        if (-not $c.HasPrivateKey) { [void]$Loi.Add('Chứng chỉ 8443 không có khóa riêng') }
        if ($c.NotAfter -lt (Get-Date)) { [void]$Loi.Add('Chứng chỉ 8443 đã hết hạn') }
        foreach ($ip in $ips) { if ($san -notmatch [regex]::Escape($ip)) { W "     [CẢNH BÁO] SAN thiếu IP $ip – điện thoại vào bằng IP này sẽ báo chứng chỉ sai" } }
    }
}

# ---- 3. cổng LISTEN
W ''
W '3. CỔNG ĐANG NGHE'
$ls = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in 8080, 8443 } | Select-Object LocalAddress, LocalPort, OwningProcess
if ($ls) { WB ($ls | Format-Table -AutoSize) } else { W '   (không có)' }
if (-not ($ls | Where-Object { $_.LocalPort -eq 8443 })) { [void]$Loi.Add('Không có tiến trình nào nghe cổng 8443') }

# ---- 4. tường lửa
W ''
W '4. TƯỜNG LỬA'
WB (Get-NetConnectionProfile | Select-Object InterfaceAlias, Name, NetworkCategory | Format-Table -AutoSize)
WB (Get-NetFirewallProfile | Select-Object Name, Enabled, DefaultInboundAction | Format-Table -AutoSize)
$fr = Get-NetFirewallRule -Direction Inbound -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like 'InjectionMES*' -or $_.DisplayName -like 'MES*' }
foreach ($r in $fr) {
    $pf = $r | Get-NetFirewallPortFilter; $af = $r | Get-NetFirewallAddressFilter
    W ("   Luật: {0} · bật={1} · {2} · cổng {3} · từ {4} · profile {5}" -f $r.DisplayName, $r.Enabled, $r.Action, $pf.LocalPort, ($af.RemoteAddress -join ','), $r.Profile)
}
$blkRules = Get-NetFirewallRule -Direction Inbound -Action Block -Enabled True -ErrorAction SilentlyContinue | Where-Object { ($_ | Get-NetFirewallPortFilter).LocalPort -match '8443|Any' }
if ($blkRules) { W '   Luật CHẶN có thể ảnh hưởng 8443:'; $blkRules | ForEach-Object { W "     $($_.DisplayName) ($($_.Profile))" } }
W '   Dịch vụ FortiClient:'
Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like '*Forti*' } | ForEach-Object { W "     $($_.DisplayName): $($_.Status)" }

# ---- 5. thử kết nối qua từng IP
W ''
W '5. THỬ KẾT NỐI TỪ CHÍNH SERVER QUA TỪNG IP'
# Không gán ServerCertificateValidationCallback bằng scriptblock: HttpWebRequest gọi nó ở luồng khác không có runspace
# → lỗi giả "unexpected error occurred on a send" (bản 18/11 08:47 bị lỗi này). Chứng chỉ gốc đã nằm trong Root nên GET kiểm tra bình thường.
foreach ($ip in (@('localhost') + $ips)) {
    # TCP
    $tcp = New-Object Net.Sockets.TcpClient
    $ok = $false
    try { $ar = $tcp.BeginConnect($ip, $Port, $null, $null); $ok = $ar.AsyncWaitHandle.WaitOne(3000) -and $tcp.Connected } catch {}
    if (-not $ok) { W "   $ip`:$Port  TCP: KHÔNG kết nối được"; [void]$Loi.Add("TCP $ip`:$Port không kết nối được"); $tcp.Close(); continue }
    # TLS
    $tls = ''
    try {
        $ssl = New-Object Net.Security.SslStream($tcp.GetStream(), $false, ({ param($s, $cert, $chain, $err) $script:sslErr = $err; $true }))
        $ssl.ReadTimeout = 5000
        $ssl.AuthenticateAsClient($ip)
        $rc = New-Object Security.Cryptography.X509Certificates.X509Certificate2($ssl.RemoteCertificate)
        $tls = "TLS OK ($($ssl.SslProtocol)) · cert $($rc.Subject) · lỗi xác thực: $script:sslErr"
        $ssl.Close()
    } catch { $tls = "TLS LỖI: $($_.Exception.InnerException.Message) $($_.Exception.Message)"; [void]$Loi.Add("Bắt tay TLS qua $ip thất bại") }
    $tcp.Close()
    # HTTP
    $code = ''
    try { $resp = Invoke-WebRequest "https://$ip`:$Port/" -UseBasicParsing -TimeoutSec 8; $code = $resp.StatusCode } catch { $code = "LỖI $($_.Exception.Message)" }
    W "   $ip`:$Port  TCP: mở · $tls · GET / → $code"
}
foreach ($ip in $ips) {
    try { $c8080 = (Invoke-WebRequest "http://$ip`:8080/" -UseBasicParsing -TimeoutSec 8).StatusCode } catch { $c8080 = "LỖI $($_.Exception.Message)" }
    W "   http://$ip`:8080/ → $c8080"
}

# ---- 6. log lỗi http.sys
W ''
W '6. LOG LỖI HTTP.SYS (HTTPERR) – 25 dòng gần nhất có 8443'
$he = Get-ChildItem "$env:windir\System32\LogFiles\HTTPERR\httperr*.log" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 2
$hl = @(); foreach ($f in $he) { $hl += Get-Content $f.FullName | Where-Object { $_ -match ' 8443 ' } }
if ($hl) { $hl | Select-Object -Last 25 | ForEach-Object { W "   $_" } } else { W '   (không có dòng nào – không máy nào gặp lỗi TLS/HTTP ở 8443; log này chỉ ghi lỗi, không ghi lượt vào thành công)' }
W '   Kết nối 8443 đang có (máy nào đã tới được):'
$est = Get-NetTCPConnection -LocalPort $Port -ErrorAction SilentlyContinue | Where-Object { $_.State -ne 'Listen' } | Select-Object RemoteAddress, State -Unique
if ($est) { WB ($est | Format-Table -AutoSize) } else { W '   (không có)' }

# ---- 7. kết luận
W ''
W '7. KẾT LUẬN'
if ($Loi.Count -eq 0) {
    W '   PHÍA SERVER BÌNH THƯỜNG: MesWeb nghe 8443, chứng chỉ gắn đúng, TLS trả lời qua mọi IP của server.'
    W '   Nếu điện thoại/máy khác vẫn không vào được → nguyên nhân nằm ở MẠNG hoặc ở THIẾT BỊ:'
    W '   - Gõ đúng https:// (không phải http://) và đúng IP mạng văn phòng 192.168.70.250 (192.168.10.10 là mạng máy, điện thoại không tới được).'
    W '   - Điện thoại phải cùng Wi-Fi văn phòng; Wi-Fi/FortiGate có thể bật "cách ly client" hoặc chỉ cho phép một số cổng.'
    W '   - Báo "không an toàn / NET::ERR_CERT_AUTHORITY_INVALID" = cổng ĐÃ MỞ, chỉ là chưa cài chứng chỉ ca.cer trên điện thoại.'
} else { W '   CÓ LỖI PHÍA SERVER:'; $Loi | Select-Object -Unique | ForEach-Object { W "   - $_" } }
W ''
W "Đã lưu: $Out"
