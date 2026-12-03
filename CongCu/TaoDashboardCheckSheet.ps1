# TẠO DASHBOARD GRAFANA CHECK SHEET (24/11/2026) -> Grafana\dashboards\04-check-sheet.json
# Cần Database\31_CheckSheetViews.sql (view vw_CsSlotFlat, vw_CsResultFlat, vw_CsActionFlat). Grafana tự nạp file này (xem Grafana\provisioning\dashboards).
param([string]$Out)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ds = @{ type = 'mssql'; uid = 'mes-mssql' }
$script:id = 0
function Panel($type, $title, $x, $y, $w, $h, $sql, $format = 'table', $opts = $null) {
  $script:id++
  $p = [ordered]@{ id = $script:id; type = $type; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds
    targets = @(@{ refId = 'A'; datasource = $ds; format = $format; rawQuery = $true; editorMode = 'code'; rawSql = $sql })
    fieldConfig = @{ defaults = @{}; overrides = @() }; options = @{} }
  if ($opts) { foreach ($k in $opts.Keys) { $p[$k] = $opts[$k] } }
  $p
}
$panels = @(
  (Panel 'stat' 'Mục NG trong khoảng đã chọn' 0 0 6 4 "SELECT COUNT(*) AS [Mục NG] FROM dbo.vw_CsResultFlat WHERE Status = 'NG' AND FilledAt >= dbo.fn_ToLocal(`$__timeFrom()) AND FilledAt < dbo.fn_ToLocal(`$__timeTo())"),
  (Panel 'stat' 'Việc cần xử lý đang mở' 6 0 6 4 "SELECT COUNT(*) AS [Đang mở] FROM dbo.vw_CsActionFlat WHERE Status IN ('New','Doing')"),
  (Panel 'stat' 'Điền đúng hạn %' 12 0 6 4 "SELECT CAST(100.0 * SUM(CASE WHEN OnTime = 1 THEN 1 ELSE 0 END) / NULLIF(SUM(CASE WHEN NotApplicable = 0 THEN 1 ELSE 0 END), 0) AS decimal(5,1)) AS [Đúng hạn %] FROM dbo.vw_CsSlotFlat WHERE FilledAt >= dbo.fn_ToLocal(`$__timeFrom()) AND FilledAt < dbo.fn_ToLocal(`$__timeTo())"),
  (Panel 'stat' 'Thời gian xử lý trung bình (giờ)' 18 0 6 4 "SELECT CAST(AVG(HoursOpen) AS decimal(9,1)) AS [Giờ] FROM dbo.vw_CsActionFlat WHERE Status = 'Done' AND DoneAt >= dbo.fn_ToLocal(`$__timeFrom()) AND DoneAt < dbo.fn_ToLocal(`$__timeTo())"),
  (Panel 'timeseries' 'Số mục NG theo ngày' 0 4 12 8 "SELECT dbo.fn_ToUtc(CAST(WorkDate AS datetime2(3))) AS time, COUNT(*) AS [NG] FROM dbo.vw_CsResultFlat WHERE Status = 'NG' AND FilledAt >= dbo.fn_ToLocal(`$__timeFrom()) AND FilledAt < dbo.fn_ToLocal(`$__timeTo()) GROUP BY WorkDate ORDER BY WorkDate" 'time_series'),
  (Panel 'barchart' 'Hạng mục hay NG nhất' 12 4 12 8 "SELECT TOP 10 LEFT(Item, 50) AS [Hạng mục], COUNT(*) AS [NG] FROM dbo.vw_CsResultFlat WHERE Status = 'NG' AND FilledAt >= dbo.fn_ToLocal(`$__timeFrom()) AND FilledAt < dbo.fn_ToLocal(`$__timeTo()) GROUP BY Item ORDER BY COUNT(*) DESC" 'table' @{ options = @{ orientation = 'horizontal'; xField = 'Hạng mục' } }),
  (Panel 'barchart' 'Máy / đối tượng hay NG nhất' 0 12 12 8 "SELECT TOP 10 Target AS [Đối tượng], COUNT(*) AS [NG] FROM dbo.vw_CsResultFlat WHERE Status = 'NG' AND FilledAt >= dbo.fn_ToLocal(`$__timeFrom()) AND FilledAt < dbo.fn_ToLocal(`$__timeTo()) GROUP BY Target ORDER BY COUNT(*) DESC" 'table' @{ options = @{ orientation = 'horizontal'; xField = 'Đối tượng' } }),
  (Panel 'table' 'Điền đúng hạn theo người' 12 12 12 8 "SELECT FilledBy AS [Người điền], COUNT(*) AS [Đã điền], SUM(CASE WHEN OnTime = 1 THEN 1 ELSE 0 END) AS [Đúng hạn], SUM(CASE WHEN OnTime = 0 THEN 1 ELSE 0 END) AS [Điền bù] FROM dbo.vw_CsSlotFlat WHERE NotApplicable = 0 AND FilledAt >= dbo.fn_ToLocal(`$__timeFrom()) AND FilledAt < dbo.fn_ToLocal(`$__timeTo()) GROUP BY FilledBy ORDER BY COUNT(*) DESC"),
  (Panel 'table' 'Việc cần xử lý đang mở' 0 20 24 9 "SELECT Id, dbo.fn_ToUtc(CreatedAt) AS [Phát hiện], Target AS [Đối tượng], Title AS [Nội dung], Status AS [Trạng thái], AssignedTo AS [Người nhận], HoursOpen AS [Giờ đã mở] FROM dbo.vw_CsActionFlat WHERE Status IN ('New','Doing') ORDER BY CreatedAt")
)
$dash = [ordered]@{ uid = 'mes-checksheet'; title = '4. Check sheet'; tags = @('InjectionMES'); timezone = 'browser'; refresh = '1m'; schemaVersion = 41; version = 1; editable = $true; graphTooltip = 0
  time = @{ from = 'now-30d'; to = 'now' }; templating = @{ list = @() }; annotations = @{ list = @() }
  links = @(@{ title = 'Dashboard InjectionMES'; type = 'dashboards'; tags = @('InjectionMES'); asDropdown = $true; includeVars = $false; keepTime = $true })
  panels = $panels }
$json = $dash | ConvertTo-Json -Depth 20
$out = if ($Out) { $Out } else { Join-Path $root 'Grafana\dashboards\04-check-sheet.json' }
[IO.File]::WriteAllText($out, $json, (New-Object Text.UTF8Encoding($false)))
"Đã ghi $out ($($panels.Count) panel)"
