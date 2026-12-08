#Requires -RunAsAdministrator
# SƠ ĐỒ XƯỞNG TRÊN TV: tạo view vw_FloorStatus, bật Grafana xem không cần đăng nhập, đặt sơ đồ làm trang chủ.
# Kết quả: C:\InjectionMES\KetQua\SoDoXuong_ketqua.txt
$ErrorActionPreference = 'Continue'
$Out = 'C:\InjectionMES\KetQua\SoDoXuong_ketqua.txt'
New-Item 'C:\InjectionMES\KetQua' -ItemType Directory -Force | Out-Null
Set-Content $Out "SƠ ĐỒ XƯỞNG – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
$GF = Join-Path $env:ProgramFiles 'GrafanaLabs\grafana'

W '1. Tạo view dbo.vw_FloorStatus (07_FloorMap.sql):'
$o = & $sq -S '.\SQLEXPRESS01' -E -C -b -f 65001 -i 'C:\InjectionMES\Database\07_FloorMap.sql' 2>&1 | ForEach-Object { "$_" }
W ($o -join "`r`n"); if ($LASTEXITCODE -ne 0) { W '[LỖI] Không tạo được view – dừng.'; exit 1 }
$tmp = Join-Path $env:TEMP 'floor.txt'
& $sq -S '.\SQLEXPRESS01' -E -C -d MES -f 'o:65001' -W -s ' | ' -o $tmp -Q 'SET NOCOUNT ON; SELECT MachineCode, Pos, Kind, Txt FROM dbo.vw_FloorStatus WHERE Kind <> 9 ORDER BY Pos'
W '   Trạng thái các máy đang thu thập:'
if (Test-Path $tmp) { Get-Content $tmp -Encoding UTF8 | ForEach-Object { W "   $_" }; Remove-Item $tmp }

W '2. Grafana custom.ini: xem không cần đăng nhập (Viewer) + trang chủ = Sơ đồ xưởng'
$ini = "$GF\conf\custom.ini"
if (Test-Path $ini) { Copy-Item $ini "$ini.bak_$(Get-Date -Format yyyyMMdd_HHmmss)" }
@'
# InjectionMES - cau hinh rieng (ghi de defaults.ini). Tao boi Scripts\CaiSoDoXuong.ps1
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

# Server chi dung datasource MSSQL - khong nap plugin khac (them 18/11/2026, ToiUuServer2.ps1)
[plugins]
disable_plugins = cloudwatch,stackdriver,elasticsearch,influxdb,grafana-postgresql-datasource,jaeger,loki,mysql,opentsdb,prometheus,grafana-pyroscope-datasource,tempo,zipkin,grafana-azure-monitor-datasource,graphite,parca,grafana-testdata-datasource
'@ | Set-Content $ini -Encoding ASCII

W '3. Khởi động lại Grafana...'
Restart-Service Grafana -Force
$ok = $false
for ($i = 0; $i -lt 30; $i++) { Start-Sleep 3; try { Invoke-RestMethod 'http://localhost:3000/api/health' -TimeoutSec 5 | Out-Null; $ok = $true; break } catch {} }
if (-not $ok) { W '[LỖI] Grafana không chạy lại được – xem C:\Program Files\GrafanaLabs\grafana\data\log\grafana.log'; exit 1 }
Start-Sleep 5
try {
    $d = Invoke-RestMethod 'http://localhost:3000/api/dashboards/uid/mes-floor' -TimeoutSec 15   # KHÔNG gửi mật khẩu
    W "   Xem không cần đăng nhập: OK – mở được dashboard '$($d.dashboard.title)' ($($d.dashboard.panels.Count) ô)"
} catch { W "   [LỖI] Truy cập không đăng nhập thất bại: $($_.Exception.Message)" }

$ips = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -like '192.168.*' }).IPAddress
W ''
W 'ĐỊA CHỈ CHO TV (chế độ toàn màn hình, không thanh menu):'
foreach ($ip in $ips) { W "   http://${ip}:3000/d/mes-floor?orgId=1&kiosk" }
W 'TV nối mạng văn phòng (Wi-Fi 192.168.70.x) dùng http://192.168.70.250:3000/d/mes-floor?orgId=1&kiosk (IP cố định của server); TV nối mạng máy (192.168.10.x) dùng 192.168.10.10.'
W "Đã lưu: $Out"
