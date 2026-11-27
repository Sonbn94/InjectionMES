#Requires -RunAsAdministrator
# BẬT HTTPS cho web MES (cổng 8443) để cài app lên điện thoại Android chạy toàn màn hình (iPhone dùng được cả HTTP).
#  - Tạo chứng chỉ gốc "InjectionMES Local CA" (10 năm, dùng lại nếu đã có) + chứng chỉ server (800 ngày, ghi IP/tên máy).
#  - Gắn chứng chỉ vào cổng 8443 (http.sys), mở tường lửa 8443 cho mạng nội bộ, MesWeb nghe cả 8080 (HTTP) và 8443 (HTTPS).
#  - Xuất chứng chỉ gốc ra Web\wwwroot\ca.cer để điện thoại tải về cài (trang "Cài app lên điện thoại").
# Chạy lại được (VD khi đổi IP server hoặc chứng chỉ server sắp hết hạn). Kết quả: C:\InjectionMES\KetQua\Https_ketqua.txt
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'
New-Item "$R\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$R\KetQua\Https_ketqua.txt"
Set-Content $Out "BẬT HTTPS – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
$Port = 8443
$AppId = '{6f1d2c3a-8e4b-4f5a-9c1d-1a2b3c4d5e6f}'

$ips = @(Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | Select-Object -ExpandProperty IPAddress)
$hn = $env:COMPUTERNAME
W "Máy chủ: $hn  ·  IP: $($ips -join ', ')"
$Fixed = '192.168.70.250'                                   # IP cố định của server trong mạng văn phòng (18/11/2026)
if ($ips -notcontains $Fixed) { W "[CẢNH BÁO] Server chưa có IP $Fixed – đặt IP tĩnh cho card mạng văn phòng trước rồi chạy lại script này (chứng chỉ phải ghi đúng IP)." }

# ---- 1. chứng chỉ gốc
$ca = Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Subject -like 'CN=InjectionMES Local CA*' -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddDays(30) } | Sort-Object NotAfter -Descending | Select-Object -First 1
if ($ca) { W "1. Dùng lại chứng chỉ gốc có sẵn (hết hạn $($ca.NotAfter.ToString('dd/MM/yyyy')))" }
else {
    $ca = New-SelfSignedCertificate -Subject 'CN=InjectionMES Local CA, O=KB Tech' -FriendlyName 'InjectionMES Local CA' `
        -KeyUsage CertSign, CRLSign, DigitalSignature -TextExtension @('2.5.29.19={critical}{text}ca=1&pathlength=0') `
        -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 -KeyExportPolicy Exportable `
        -NotAfter (Get-Date).AddYears(10) -CertStoreLocation Cert:\LocalMachine\My
    if (-not $ca) { W '[LỖI] Không tạo được chứng chỉ gốc.'; exit 1 }
    W "1. Đã tạo chứng chỉ gốc InjectionMES Local CA (hết hạn $($ca.NotAfter.ToString('dd/MM/yyyy')))"
}
$caFile = "$R\Web\wwwroot\ca.cer"
Export-Certificate -Cert $ca -FilePath $caFile -Type CERT | Out-Null
New-Item "$R\bin\Release\Web\wwwroot" -ItemType Directory -Force | Out-Null
Copy-Item $caFile "$R\bin\Release\Web\wwwroot\ca.cer" -Force
Copy-Item $caFile "$R\KetQua\InjectionMES-CA.cer" -Force
& "$PSScriptRoot\TaoBatChungChi.ps1" -CaFile $caFile | Out-Null            # file .bat cài chứng chỉ cho máy tính Windows (trang Cài app)
Copy-Item "$R\Web\wwwroot\CaiChungChi_MES.bat" "$R\KetQua\CaiChungChi_MES.bat" -Force
if (-not (Get-ChildItem Cert:\LocalMachine\Root | Where-Object { $_.Thumbprint -eq $ca.Thumbprint })) { Import-Certificate -FilePath $caFile -CertStoreLocation Cert:\LocalMachine\Root | Out-Null }
W "   Xuất ra $caFile (điện thoại tải tại http://<IP>:8080/ca.cer) và KetQua\InjectionMES-CA.cer; máy tính Windows: /CaiChungChi_MES.bat"

# ---- 2. chứng chỉ server (iOS: ≤ 825 ngày, có SAN, EKU serverAuth)
$san = @("DNS=$hn", 'DNS=localhost') + ($ips | ForEach-Object { "IPAddress=$_" })
$srv = New-SelfSignedCertificate -Subject "CN=$hn" -FriendlyName "InjectionMES Web $(Get-Date -Format yyyy-MM-dd)" -Signer $ca `
    -TextExtension @("2.5.29.17={text}$($san -join '&')", '2.5.29.37={text}1.3.6.1.5.5.7.3.1') `
    -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 -KeyUsage DigitalSignature, KeyEncipherment `
    -NotAfter (Get-Date).AddDays(800) -CertStoreLocation Cert:\LocalMachine\My
if (-not $srv) { W '[LỖI] Không tạo được chứng chỉ server.'; exit 1 }
W "2. Chứng chỉ server: $($san -join ', ') · hết hạn $($srv.NotAfter.ToString('dd/MM/yyyy')) (chạy lại script này trước ngày đó)"

# ---- 3. gắn vào cổng 8443
& netsh http delete sslcert ipport=0.0.0.0:$Port 2>&1 | Out-Null
$o = & netsh http add sslcert ipport=0.0.0.0:$Port certhash=$($srv.Thumbprint) appid=$AppId certstorename=MY 2>&1
W "3. Gắn chứng chỉ vào cổng ${Port}: $(($o | Where-Object { $_ -match '\S' }) -join ' ')"
& netsh advfirewall firewall delete rule name="InjectionMES Web $Port" 2>&1 | Out-Null
& netsh advfirewall firewall add rule name="InjectionMES Web $Port" dir=in action=allow protocol=TCP localport=$Port remoteip=LocalSubnet 2>&1 | Out-Null
W "   Tường lửa: mở cổng $Port cho mạng nội bộ"

# ---- 3b. Cổng chuẩn 80 (http) + 443 (https): gõ http://192.168.70.250 hoặc https://192.168.70.250 không cần ghi cổng.
# Máy đang chạy IIS (W3SVC) thì bỏ qua để khỏi tranh cổng – dùng CongCu\MES_CONG_80.bat.
$stdPorts = -not (Get-Service W3SVC -ErrorAction SilentlyContinue | Where-Object Status -eq 'Running')
if ($stdPorts) {
    & netsh http delete sslcert ipport=0.0.0.0:443 2>&1 | Out-Null
    $o = & netsh http add sslcert ipport=0.0.0.0:443 certhash=$($srv.Thumbprint) appid=$AppId certstorename=MY 2>&1
    W "   Gắn chứng chỉ vào cổng 443: $(($o | Where-Object { $_ -match '\S' }) -join ' ')"
    foreach ($fp in 80, 443) {
        & netsh advfirewall firewall delete rule name="InjectionMES Web $fp" 2>&1 | Out-Null
        & netsh advfirewall firewall add rule name="InjectionMES Web $fp" dir=in action=allow protocol=TCP localport=$fp remoteip=LocalSubnet 2>&1 | Out-Null
    }
    W '   Tường lửa: mở cổng 80, 443 cho mạng nội bộ'
} else { W '   IIS đang chạy → không dùng cổng 80/443 cho MES (chạy CongCu\MES_CONG_80.bat nếu muốn).' }

# ---- 4. MesWeb nghe cả HTTP và HTTPS
$cfg = "$R\Web\MesWeb.exe.config"
Copy-Item $cfg "$cfg.bak_$(Get-Date -Format yyyyMMdd_HHmmss)"
[xml]$x = Get-Content $cfg -Encoding UTF8
$n = $x.configuration.appSettings.add | Where-Object { $_.key -eq 'UrlPrefix' }
$n.value = if ($stdPorts) { "http://+:80/;http://+:8080/;https://+:443/;https://+:$Port/" } else { "http://+:8080/;https://+:$Port/" }
$x.Save($cfg)
W "4. MesWeb.exe.config: UrlPrefix = $($n.value)"
Restart-Service MesWeb -Force
Start-Sleep 4
W "   Dịch vụ MesWeb: $((Get-Service MesWeb).Status)"

# ---- 5. kiểm tra
foreach ($u in @("http://localhost:8080/", "https://localhost:$Port/") + $(if ($stdPorts) { 'http://localhost/', 'https://localhost/' })) {
    try { $resp = Invoke-WebRequest $u -UseBasicParsing -TimeoutSec 10; W "5. $u → $($resp.StatusCode)" } catch { W "5. [LỖI] $u → $($_.Exception.Message)" }
}
$wl = Get-ChildItem "$R\Web\Logs" -Filter 'web_*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
if ($wl) { Get-Content $wl.FullName -Tail 3 -Encoding UTF8 | ForEach-Object { W "   log: $_" } }
W ''
W 'ĐỊA CHỈ CHO ĐIỆN THOẠI:'
foreach ($ip in ($ips | Where-Object { $_ -like '192.168.*' })) { W "   https://${ip}:$Port/   (cài chứng chỉ trước: http://${ip}:8080/ca.cer)" }
W 'Hướng dẫn từng bước: mở web → menu "Cài app lên điện thoại".'
Add-Content "$R\TaiLieu\LICH_SU_CAP_NHAT.md" "`r`n> **Đã bật HTTPS cổng $Port** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – chứng chỉ server hết hạn $($srv.NotAfter.ToString('dd/MM/yyyy'))." -Encoding UTF8
W "Đã lưu: $Out"
