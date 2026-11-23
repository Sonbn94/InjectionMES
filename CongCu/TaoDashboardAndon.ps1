# TẠO DASHBOARD GRAFANA "ANDON TV" (24/11/2026) -> Grafana\dashboards\05-andon-tv.json
# Màn hình TV xưởng: số máy theo trạng thái, OEE, shot ca, việc check sheet đang mở, NG 24 giờ, khuôn chờ nhập số / quá hạn BD, bảng máy cần chú ý.
# Chữ lớn, làm mới 10 giây. Mở bằng: http://<server>:3000/d/mes-andon?kiosk  (xem không cần đăng nhập; kiosk = ẩn thanh menu)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ds = @{ type = 'mssql'; uid = 'mes-mssql' }
$script:id = 0
function Target($sql) { @(@{ refId = 'A'; datasource = $ds; format = 'table'; rawQuery = $true; editorMode = 'code'; rawSql = $sql }) }
function Stat($title, $x, $y, $w, $h, $sql, $color, $unit = '', $decimals = 0) {
  $script:id++
  [ordered]@{ id = $script:id; type = 'stat'; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds; targets = (Target $sql)
    fieldConfig = @{ defaults = @{ color = @{ mode = 'fixed'; fixedColor = $color }; unit = $unit; decimals = $decimals; noValue = '0' }; overrides = @() }
    options = @{ colorMode = 'background'; graphMode = 'none'; justifyMode = 'center'; textMode = 'value'; reduceOptions = @{ calcs = @('lastNotNull'); fields = ''; values = $false }; text = @{ titleSize = 28; valueSize = 84 } } }
}
function Table($title, $x, $y, $w, $h, $sql, $overrides = @()) {
  $script:id++
  [ordered]@{ id = $script:id; type = 'table'; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds; targets = (Target $sql)
    fieldConfig = @{ defaults = @{ custom = @{ align = 'left'; cellOptions = @{ type = 'auto' }; fontSize = 'lg' } }; overrides = $overrides }
    options = @{ showHeader = $true; cellHeight = 'lg'; footer = @{ show = $false } } }
}
$colorByText = @(@{ matcher = @{ id = 'byName'; options = 'Trạng thái' }
    properties = @(@{ id = 'mappings'; value = @(@{ type = 'value'; options = @{ 'Dừng' = @{ color = 'orange'; index = 0 }; 'Lỗi' = @{ color = 'red'; index = 1 }; 'Mất kết nối' = @{ color = 'dark-gray'; index = 2 } } }) },
                   @{ id = 'custom.cellOptions'; value = @{ type = 'color-background' } }) })
$panels = @(
  (Stat 'ĐANG CHẠY' 0 0 4 5 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 1' 'green'),
  (Stat 'DỪNG' 4 0 4 5 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 2' 'orange'),
  (Stat 'LỖI' 8 0 4 5 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 3' 'red'),
  (Stat 'MẤT KẾT NỐI' 12 0 4 5 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 0' 'dark-gray'),
  (Stat 'OEE CA HIỆN TẠI' 16 0 4 5 'SELECT CAST(AVG(OEE) * 100 AS decimal(5,1)) AS v FROM dbo.vw_MachineOverview WHERE OEE IS NOT NULL' 'blue' 'percent' 1),
  (Stat 'SHOT CA HIỆN TẠI' 20 0 4 5 'SELECT ISNULL(SUM(ShiftShots), 0) AS v FROM dbo.vw_MachineOverview' 'dark-blue'),
  (Stat 'VIỆC CHECK SHEET ĐANG MỞ' 0 5 6 4 "SELECT COUNT(*) AS v FROM dbo.vw_CsActionFlat WHERE Status IN ('New','Doing')" 'red'),
  (Stat 'MỤC NG (24 GIỜ)' 6 5 6 4 "SELECT COUNT(*) AS v FROM dbo.vw_CsResultFlat WHERE Status = 'NG' AND FilledAt >= DATEADD(hour, -24, SYSDATETIME())" 'orange'),
  (Stat 'KHUÔN CHỜ NHẬP SỐ SHOT' 12 5 6 4 'SELECT ISNULL(SUM(MissingCount), 0) AS v FROM dbo.vw_MoldShotStatus WHERE Active = 1' 'yellow'),
  (Stat 'KHUÔN QUÁ HẠN BẢO DƯỠNG' 18 5 6 4 'SELECT COUNT(*) AS v FROM dbo.vw_MoldShotStatus WHERE Active = 1 AND MaintLevel = 2' 'red'),
  (Table 'MÁY CẦN CHÚ Ý (dừng / lỗi / mất kết nối)' 0 9 12 10 "SELECT MachineCode AS [Máy], CASE Status WHEN 2 THEN N'Dừng' WHEN 3 THEN N'Lỗi' ELSE N'Mất kết nối' END AS [Trạng thái], StatusMinutes AS [Phút], COALESCE(AlarmText, LastError, N'') AS [Ghi chú] FROM dbo.vw_MachineOverview WHERE Status <> 1 ORDER BY Status DESC, StatusMinutes DESC" $colorByText),
  (Table 'VIỆC CHECK SHEET ĐANG MỞ' 12 9 12 10 "SELECT Target AS [Đối tượng], Title AS [Nội dung], Status AS [Trạng thái], ISNULL(AssignedTo, N'-') AS [Người nhận], HoursOpen AS [Giờ mở] FROM dbo.vw_CsActionFlat WHERE Status IN ('New','Doing') ORDER BY CreatedAt")
)
$dash = [ordered]@{ uid = 'mes-andon'; title = '5. Andon TV'; tags = @('InjectionMES', 'TV'); timezone = 'browser'; refresh = '10s'; schemaVersion = 41; version = 1; editable = $true; graphTooltip = 0
  time = @{ from = 'now-1h'; to = 'now' }; timepicker = @{ hidden = $true }; templating = @{ list = @() }; annotations = @{ list = @() }
  links = @(@{ title = 'Dashboard InjectionMES'; type = 'dashboards'; tags = @('InjectionMES'); asDropdown = $true; includeVars = $false; keepTime = $true })
  panels = $panels }
$json = $dash | ConvertTo-Json -Depth 20
$out = Join-Path $root 'Grafana\dashboards\05-andon-tv.json'
[IO.File]::WriteAllText($out, $json, (New-Object Text.UTF8Encoding($false)))
"Đã ghi $out ($($panels.Count) panel)"
