# TẠO DASHBOARD GRAFANA "TRUYỀN THÔNG" (24/11/2026) -> Grafana\dashboards\06-truyen-thong.json
# Cần Database\32_GiamSatTruyenThong.sql (vw_CommStatFlat, vw_SysStatFlat, vw_CommOutage). Grafana tự nạp file trong ≤ 60 giây.
param([string]$Out)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ds = @{ type = 'mssql'; uid = 'mes-mssql' }
$script:id = 0
function Panel($type, $title, $x, $y, $w, $h, $sql, $format = 'table', $extra = $null) {
  $script:id++
  $p = [ordered]@{ id = $script:id; type = $type; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds
    targets = @(@{ refId = 'A'; datasource = $ds; format = $format; rawQuery = $true; editorMode = 'code'; rawSql = $sql }); fieldConfig = @{ defaults = @{}; overrides = @() }; options = @{} }
  if ($extra) { foreach ($k in $extra.Keys) { $p[$k] = $extra[$k] } }
  $p
}
$ts = @{ fieldConfig = @{ defaults = @{ custom = @{ lineWidth = 1; showPoints = 'never'; spanNulls = $true } }; overrides = @() }; options = @{ legend = @{ displayMode = 'list'; placement = 'bottom' } } }
$panels = @(
  (Panel 'stat' 'Máy đang mất kết nối' 0 0 6 4 "SELECT COUNT(*) AS [Máy] FROM dbo.vw_MachineOverview WHERE Status = 0"),
  (Panel 'stat' 'Lần mất kết nối trong khoảng đã chọn' 6 0 6 4 "SELECT COUNT(*) AS [Lần] FROM dbo.vw_CommOutage WHERE Status = 0 AND StartTime >= dbo.fn_ToLocal(`$__timeFrom()) AND StartTime < dbo.fn_ToLocal(`$__timeTo())"),
  (Panel 'stat' 'Độ trễ đọc trung bình (ms)' 12 0 6 4 "SELECT CAST(SUM(CAST(ReadAvgMs AS bigint) * Polls) * 1.0 / NULLIF(SUM(Polls), 0) AS decimal(9,0)) AS [ms] FROM dbo.vw_CommStatFlat WHERE ReadAvgMs IS NOT NULL AND At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo())"),
  (Panel 'stat' 'Mất gói ping trung bình (%)' 18 0 6 4 "SELECT CAST(AVG(CAST(PingLossPct AS float)) AS decimal(5,1)) AS [%] FROM dbo.vw_CommStatFlat WHERE At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo())"),
  (Panel 'timeseries' 'Độ trễ đọc trung bình theo máy (ms)' 0 4 12 8 "SELECT dbo.fn_ToUtc(At) AS time, Machine AS metric, ReadAvgMs AS [ms] FROM dbo.vw_CommStatFlat WHERE ReadAvgMs IS NOT NULL AND At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'timeseries' 'Ping tới máy (ms)' 12 4 12 8 "SELECT dbo.fn_ToUtc(At) AS time, Machine AS metric, PingMs AS [ms] FROM dbo.vw_CommStatFlat WHERE PingMs IS NOT NULL AND At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'timeseries' 'Mất gói ping (%)' 0 12 12 7 "SELECT dbo.fn_ToUtc(At) AS time, Machine AS metric, PingLossPct AS [%] FROM dbo.vw_CommStatFlat WHERE PingLossPct IS NOT NULL AND At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'timeseries' 'Lỗi đọc (%)' 12 12 12 7 "SELECT dbo.fn_ToUtc(At) AS time, Machine AS metric, FailPct AS [%] FROM dbo.vw_CommStatFlat WHERE FailPct IS NOT NULL AND At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'timeseries' 'Máy chủ: CPU, RAM (%)' 0 19 12 7 "SELECT dbo.fn_ToUtc(At) AS time, CpuPct AS [CPU %], MemPct AS [RAM %] FROM dbo.vw_SysStatFlat WHERE At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'timeseries' 'Máy chủ: SQL, web trả lời (ms)' 12 19 12 7 "SELECT dbo.fn_ToUtc(At) AS time, SqlPingMs AS [SQL ms], WebAvgMs AS [Web ms] FROM dbo.vw_SysStatFlat WHERE At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'timeseries' 'Ổ đĩa còn trống (GB)' 0 26 12 7 "SELECT dbo.fn_ToUtc(At) AS time, DiskCFreeGB AS [Ổ C], DiskEFreeGB AS [Ổ E] FROM dbo.vw_SysStatFlat WHERE At >= dbo.fn_ToLocal(`$__timeFrom()) AND At < dbo.fn_ToLocal(`$__timeTo()) ORDER BY At" 'time_series' $ts),
  (Panel 'table' 'Mất kết nối gần đây' 12 26 12 7 "SELECT TOP 50 Machine AS [Máy], dbo.fn_ToUtc(StartTime) AS [Bắt đầu], dbo.fn_ToUtc(EndTime) AS [Kết thúc], CAST(Minutes AS decimal(9,1)) AS [Phút] FROM dbo.vw_CommOutage WHERE Status = 0 ORDER BY StartTime DESC")
)
$dash = [ordered]@{ uid = 'mes-comm'; title = '6. Truyền thông'; tags = @('InjectionMES'); timezone = 'browser'; refresh = '1m'; schemaVersion = 41; version = 1; editable = $true; graphTooltip = 1
  time = @{ from = 'now-24h'; to = 'now' }; templating = @{ list = @() }; annotations = @{ list = @() }
  links = @(@{ title = 'Dashboard InjectionMES'; type = 'dashboards'; tags = @('InjectionMES'); asDropdown = $true; includeVars = $false; keepTime = $true })
  panels = $panels }
$out = if ($Out) { $Out } else { Join-Path $root 'Grafana\dashboards\06-truyen-thong.json' }
[IO.File]::WriteAllText($out, ($dash | ConvertTo-Json -Depth 20), (New-Object Text.UTF8Encoding($false)))
"Đã ghi $out ($($panels.Count) panel)"
