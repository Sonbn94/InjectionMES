#Requires -RunAsAdministrator
# CÀI GRAFANA OSS + nạp nguồn dữ liệu MES (SQL 2025 cổng 14330) + 3 dashboard InjectionMES
# Kết quả: C:\InjectionMES\KetQua\Grafana_ketqua.txt (không ghi mật khẩu). Chạy lại được.
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$Out = 'C:\InjectionMES\KetQua\Grafana_ketqua.txt'
New-Item 'C:\InjectionMES\KetQua' -ItemType Directory -Force | Out-Null
Set-Content $Out "CÀI GRAFANA – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }

$GF  = Join-Path $env:ProgramFiles 'GrafanaLabs\grafana'
$Url = 'https://dl.grafana.com/grafana/release/13.3.1/grafana_13.3.1_42849527790_windows_amd64.msi'

# ---- 1. Cài đặt
if (Test-Path "$GF\bin\grafana.exe") {
    W "1. Grafana đã có tại $GF – bỏ qua bước cài."
} else {
    $msi = Get-ChildItem 'C:\InjectionMES\Grafana', 'E:\Claude', $env:TEMP -Filter 'grafana*.msi' -ErrorAction SilentlyContinue | Where-Object { $_.Length -gt 100MB } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($msi) { $msi = $msi.FullName; W "1. Dùng file cài có sẵn: $msi" }
    else {
        $msi = Join-Path $env:TEMP 'grafana_13.3.1_windows_amd64.msi'
        W "1. Tải Grafana OSS 13.3.1 ($Url) ..."
        try { Invoke-WebRequest -Uri $Url -OutFile $msi -UseBasicParsing -TimeoutSec 900 }
        catch { W "[LỖI] Không tải được: $($_.Exception.Message)"; W 'Cách khác: tải file .msi (Windows Installer, OSS) ở https://grafana.com/grafana/download?platform=windows&edition=oss bằng trình duyệt, chép vào C:\InjectionMES\Grafana\ rồi chạy lại.'; exit 1 }
        W ("   Đã tải {0:N0} MB" -f ((Get-Item $msi).Length / 1MB))
    }
    W "   SHA256: $((Get-FileHash $msi -Algorithm SHA256).Hash)"
    $sig = Get-AuthenticodeSignature $msi
    W "   Chữ ký số: $($sig.Status) $($sig.SignerCertificate.Subject)"
    # Bộ cài MSI của Grafana không ký số (NotSigned) -> kiểm tra thông tin trong gói MSI thay thế.
    # Chữ ký có nhưng SAI (HashMismatch...) = file bị sửa -> dừng.
    if ($sig.Status -ne 'Valid' -and $sig.Status -ne 'NotSigned') { W '[LỖI] Chữ ký số của file cài bị hỏng – dừng.'; exit 1 }
    $wi = New-Object -ComObject WindowsInstaller.Installer
    $db = $wi.GetType().InvokeMember('OpenDatabase', 'InvokeMethod', $null, $wi, @($msi, 0))
    $prop = @{}
    foreach ($n in 'Manufacturer', 'ProductName', 'ProductVersion') {
        $v = $db.GetType().InvokeMember('OpenView', 'InvokeMethod', $null, $db, @("SELECT Value FROM Property WHERE Property='$n'"))
        $v.GetType().InvokeMember('Execute', 'InvokeMethod', $null, $v, $null) | Out-Null
        $r = $v.GetType().InvokeMember('Fetch', 'InvokeMethod', $null, $v, $null)
        if ($r) { $prop[$n] = $r.GetType().InvokeMember('StringData', 'GetProperty', $null, $r, 1); [void][Runtime.InteropServices.Marshal]::ReleaseComObject($r) }
        $v.GetType().InvokeMember('Close', 'InvokeMethod', $null, $v, $null) | Out-Null
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($v)
    }
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($db); [void][Runtime.InteropServices.Marshal]::ReleaseComObject($wi)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    W "   Gói MSI: $($prop.ProductName) $($prop.ProductVersion) – nhà sản xuất: $($prop.Manufacturer)"
    if ($prop.Manufacturer -notmatch 'Grafana') { W '[LỖI] File cài không phải của Grafana Labs – dừng.'; exit 1 }
    $log = 'C:\InjectionMES\Grafana_msi.log'
    $p = Start-Process msiexec.exe -ArgumentList "/i `"$msi`" /qn /norestart /l*v `"$log`"" -Wait -PassThru
    W "   msiexec mã thoát: $($p.ExitCode) (0 hoặc 3010 = thành công)"
    if ($p.ExitCode -notin 0, 3010) { W "[LỖI] Cài thất bại, xem $log"; exit 1 }
}
$svc = Get-Service Grafana -ErrorAction SilentlyContinue
if (-not $svc) { W '[LỖI] Không thấy dịch vụ Grafana sau khi cài.'; exit 1 }
Set-Service Grafana -StartupType Automatic
sc.exe failure Grafana reset= 86400 actions= restart/30000/restart/60000/restart/120000 | Out-Null

# ---- 2. Nguồn dữ liệu MES (thay mật khẩu từ MatKhau.txt)
$mk = $null
foreach ($l in Get-Content 'C:\InjectionMES\MatKhau.txt') { if ($l -match '^\s*GRAFANA\s*=\s*(\S+)\s*$') { $mk = $Matches[1] } }
if (-not $mk) { W '[LỖI] MatKhau.txt thiếu dòng GRAFANA='; exit 1 }
$dsDir = "$GF\conf\provisioning\datasources"; $dbDir = "$GF\conf\provisioning\dashboards"
New-Item -ItemType Directory -Force $dsDir, $dbDir | Out-Null
$t = [IO.File]::ReadAllText('C:\InjectionMES\Grafana\provisioning\datasources\mes-mssql.yaml', [Text.Encoding]::UTF8).Replace('__MK_GRAFANA__', $mk)
[IO.File]::WriteAllText("$dsDir\mes-mssql.yaml", $t, (New-Object Text.UTF8Encoding $false))
Copy-Item 'C:\InjectionMES\Grafana\provisioning\dashboards\injectionmes.yaml' $dbDir -Force
W "2. Đã ghi nguồn dữ liệu MES (localhost:14330, user mes_grafana) và nạp dashboard từ C:\InjectionMES\Grafana\dashboards"

# ---- 3. custom.ini: giờ VN, không gửi dữ liệu thống kê, không kiểm tra cập nhật
$ini = "$GF\conf\custom.ini"
if (Test-Path $ini) { Copy-Item $ini "$ini.bak_$(Get-Date -Format yyyyMMdd_HHmmss)" }   # luôn ghi lại bản chuẩn, giữ bản cũ để quay lại
@'
# InjectionMES - cau hinh rieng (ghi de defaults.ini). Tao boi Scripts\CaiGrafana.ps1 (giong CaiSoDoXuong.ps1)
[server]
http_port = 3000

[analytics]
reporting_enabled = false
check_for_updates = false
check_for_plugin_updates = false

[users]
default_theme = dark
allow_sign_up = false
allow_org_create = false

[date_formats]
default_timezone = browser

# TV xuong / may khac xem KHONG CAN DANG NHAP, chi duoc xem (Viewer). Sua dashboard: dang nhap admin.
# Muon tat: doi enabled = false roi khoi dong lai dich vu Grafana.
[auth.anonymous]
enabled = true
org_name = Main Org.
org_role = Viewer
hide_version = true

# Mo http://server:3000 la vao thang so do xuong
[dashboards]
default_home_dashboard_path = C:/InjectionMES/Grafana/dashboards/00-so-do-xuong.json

# Bao mat: Grafana chi dung trong LAN + Tailscale (firewall LocalSubnet), khong mo ra Internet
[security]
disable_gravatar = true
cookie_samesite = strict

[snapshots]
external_enabled = false

[public_dashboards]
enabled = false

# Server chi dung datasource MSSQL - khong nap plugin khac
[plugins]
disable_plugins = cloudwatch,stackdriver,elasticsearch,influxdb,grafana-postgresql-datasource,jaeger,loki,mysql,opentsdb,prometheus,grafana-pyroscope-datasource,tempo,zipkin,grafana-azure-monitor-datasource,graphite,parca,grafana-testdata-datasource
'@ | Set-Content $ini -Encoding ASCII
W '3. Đã ghi custom.ini: cổng 3000, xem không cần đăng nhập (Viewer), trang chủ = Sơ đồ xưởng, tắt gửi thống kê.'

# ---- 4. Tường lửa: cổng 3000 chỉ cho mạng LAN
netsh advfirewall firewall delete rule name="Grafana 3000" | Out-Null
netsh advfirewall firewall add rule name="Grafana 3000" dir=in action=allow protocol=TCP localport=3000 remoteip=LocalSubnet | Out-Null
W '4. Tường lửa: mở cổng 3000 cho mạng LAN.'

# ---- 5. Khởi động lại và kiểm tra
Restart-Service Grafana -Force
W '5. Khởi động lại Grafana, chờ tối đa 90 giây...'
$ok = $false
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep 3
    try { $h = Invoke-RestMethod 'http://localhost:3000/api/health' -TimeoutSec 5; $ok = $true; break } catch {}
}
if ($ok) { W "   Grafana chạy: phiên bản $($h.version), database $($h.database)" } else { W '[LỖI] Grafana không trả lời ở cổng 3000. Xem C:\Program Files\GrafanaLabs\grafana\data\log\grafana.log' }
if ($ok) {
    $auth = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('admin:admin')) }
    try {
        $r = Invoke-RestMethod 'http://localhost:3000/api/datasources/uid/mes-mssql/health' -Headers $auth -TimeoutSec 30
        W "   Kiểm tra nguồn dữ liệu MES: $($r.status) – $($r.message)"
    } catch { W "   Kiểm tra nguồn dữ liệu MES: $($_.Exception.Message) (nếu đã đổi mật khẩu admin thì bỏ qua, kiểm tra trong giao diện)" }
    try {
        $d = Invoke-RestMethod 'http://localhost:3000/api/search?type=dash-db' -Headers $auth -TimeoutSec 15
        W "   Dashboard đã nạp: $(($d | ForEach-Object { $_.title }) -join ' | ')"
    } catch {}
}
$ip = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -like '192.168.*' }).IPAddress -join ' / '
W ''
W "Mở trình duyệt: http://localhost:3000  (máy khác: http://<IP>:3000, IP server: $ip)"
W 'Lần đầu đăng nhập admin / admin rồi ĐỔI MẬT KHẨU NGAY.'
W "Đã lưu: $Out"
