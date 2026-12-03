# CHẠY / DỪNG GRAFANA THỬ NGHIỆM (cổng 3099, 127.0.0.1) — KHÔNG đụng dịch vụ Grafana production
param(
  [ValidateSet('chay', 'dung')][string]$Lenh = 'chay',
  [string]$Dir = '',
  [int]$Port = 3099
)
$ErrorActionPreference = 'Stop'

$gf = 'C:\Program Files\GrafanaLabs\grafana'
$exe = Join-Path $gf 'bin\grafana.exe'
$work = Join-Path $env:TEMP 'cc_grafana_thu'
$pidFile = Join-Path $work 'grafana.pid'

function DungBanThu {
  if (-not (Test-Path $pidFile)) { return }
  $rawPid = ([IO.File]::ReadAllText($pidFile, [Text.Encoding]::UTF8)).Trim()
  if ($rawPid -match '^\d+$') {
    $pidNum = [int]$rawPid
    # Chỉ dừng đúng PID đã lưu nếu vẫn là tiến trình grafana (không đụng service Grafana thật)
    $proc = Get-Process -Id $pidNum -ErrorAction SilentlyContinue
    if ($proc -and $proc.ProcessName -like 'grafana*') {
      & taskkill /PID $pidNum /T /F 2>$null | Out-Null
    }
  }
  Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

if ($Lenh -eq 'dung') {
  DungBanThu
  "KẾT QUẢ: Đã dừng Grafana thử"
  return
}

if ([string]::IsNullOrWhiteSpace($Dir) -or -not (Test-Path $Dir)) {
  throw "Thiếu hoặc không tìm thấy thư mục JSON (-Dir): '$Dir'"
}
if (-not (Test-Path $exe)) {
  throw "Không tìm thấy grafana.exe tại: $exe"
}

DungBanThu

$dirData = Join-Path $work 'data'
$dirLogs = Join-Path $work 'logs'
$dirPlug = Join-Path $work 'plugins'
$dirProv = Join-Path $work 'provisioning'
$dirDs   = Join-Path $dirProv 'datasources'
$dirDb   = Join-Path $dirProv 'dashboards'
foreach ($d in @($dirData, $dirLogs, $dirPlug, $dirDs, $dirDb)) {
  if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
}

$wData = $dirData.Replace('\', '/')
$wLogs = $dirLogs.Replace('\', '/')
$wPlug = $dirPlug.Replace('\', '/')
$wProv = $dirProv.Replace('\', '/')
$dirFwd = (Resolve-Path $Dir).Path.Replace('\', '/')

$ini = Join-Path $work 'thu.ini'
$iniText = @"
[server]
http_port = $Port
http_addr = 127.0.0.1

[paths]
data = $wData
logs = $wLogs
plugins = $wPlug
provisioning = $wProv

[auth.anonymous]
enabled = true
org_name = Main Org.
org_role = Viewer

[security]
allow_embedding = true

[analytics]
reporting_enabled = false
check_for_updates = false

[plugins]
disable_plugins = cloudwatch,stackdriver,elasticsearch,influxdb,grafana-postgresql-datasource,jaeger,loki,mysql,opentsdb,prometheus,grafana-pyroscope-datasource,tempo,zipkin,grafana-azure-monitor-datasource,graphite,parca,grafana-testdata-datasource
"@
[IO.File]::WriteAllText($ini, $iniText, (New-Object Text.UTF8Encoding($false)))

$dsYaml = @"
apiVersion: 1
datasources:
  - name: MES
    type: mssql
    uid: mes-mssql
    url: localhost:14330
    database: MES
    isDefault: true
    editable: false
    jsonData:
      database: MES
      authenticationType: "Windows Authentication"
      encrypt: "false"
"@
[IO.File]::WriteAllText((Join-Path $dirDs 'mes-mssql.yaml'), $dsYaml, (New-Object Text.UTF8Encoding($false)))

$dbYaml = @"
apiVersion: 1
providers:
  - name: Thu
    folder: Thu
    type: file
    disableDeletion: false
    allowUiUpdates: true
    updateIntervalSeconds: 10
    options:
      path: $dirFwd
"@
[IO.File]::WriteAllText((Join-Path $dirDb 'thu.yaml'), $dbYaml, (New-Object Text.UTF8Encoding($false)))

$p = Start-Process $exe -ArgumentList 'server', '--homepath', ('"' + $gf + '"'), '--config', ('"' + $ini + '"') -WorkingDirectory $gf -WindowStyle Hidden -PassThru
[IO.File]::WriteAllText($pidFile, [string]$p.Id, (New-Object Text.UTF8Encoding($false)))

$ok = $false
for ($i = 0; $i -lt 60; $i++) {
  if ($p.HasExited) {
    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
    throw "Grafana thử thoát sớm (mã $($p.ExitCode)). Xem $dirLogs\grafana.log"
  }
  Start-Sleep -Seconds 1
  try {
    $null = Invoke-RestMethod "http://127.0.0.1:$Port/api/health" -TimeoutSec 2
    $ok = $true
    break
  } catch {}
}
if (-not $ok) {
  DungBanThu
  throw "Hết 60 giây Grafana thử chưa phản hồi cổng $Port. Xem $dirLogs\grafana.log"
}

"KẾT QUẢ: Grafana thử chạy http://127.0.0.1:$Port"
