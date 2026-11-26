# TẠO DASHBOARD GRAFANA "ANDON TV" (24/11/2026) -> Grafana\dashboards\05-andon-tv.json
# Màn hình TV xưởng: số máy theo trạng thái, OEE, shot ca, việc check sheet đang mở, NG 24 giờ, khuôn chờ nhập số / quá hạn BD, bảng máy cần chú ý.
# 25/11/2026: thêm bảng SẢN LƯỢNG THEO GIỜ (ca hiện tại, sản phẩm = shot × cavity, từ vw_ShotHour); targets bọc @() để luôn là mảng
#   (PowerShell bung mảng 1 phần tử khi hàm trả về -> Grafana không chạy truy vấn nào).
# Bố cục theo bản anh Sơn sắp trên Grafana 25/11/2026 17:14: bảng sản lượng bên phải, 2 bảng nhỏ chồng bên trái.
# Chữ lớn, làm mới 10 giây. Mở bằng: http://<server>:3000/d/mes-andon?kiosk  (xem không cần đăng nhập; kiosk = ẩn thanh menu)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ds = @{ type = 'mssql'; uid = 'mes-mssql' }
$script:id = 0
function Target($sql) { @(@{ refId = 'A'; datasource = $ds; format = 'table'; rawQuery = $true; editorMode = 'code'; rawSql = $sql }) }
function Stat($title, $x, $y, $w, $h, $sql, $color, $unit = '', $decimals = 0) {
  $script:id++
  [ordered]@{ id = $script:id; type = 'stat'; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds; targets = @(Target $sql)
    fieldConfig = @{ defaults = @{ color = @{ mode = 'fixed'; fixedColor = $color }; unit = $unit; decimals = $decimals; noValue = '0' }; overrides = @() }
    options = @{ colorMode = 'background'; graphMode = 'none'; justifyMode = 'center'; textMode = 'value'; reduceOptions = @{ calcs = @('lastNotNull'); fields = ''; values = $false }; text = @{ titleSize = 28; valueSize = 84 } } }
}
function Table($title, $x, $y, $w, $h, $sql, $overrides = @()) {
  $script:id++
  [ordered]@{ id = $script:id; type = 'table'; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds; targets = @(Target $sql)
    fieldConfig = @{ defaults = @{ custom = @{ align = 'left'; cellOptions = @{ type = 'auto' }; fontSize = 'lg' } }; overrides = $overrides }
    options = @{ showHeader = $true; cellHeight = 'lg'; footer = @{ show = $false } } }
}
$colorByText = @(@{ matcher = @{ id = 'byName'; options = 'Trạng thái' }
    properties = @(@{ id = 'mappings'; value = @(@{ type = 'value'; options = @{ 'Dừng' = @{ color = 'orange'; index = 0 }; 'Lỗi' = @{ color = 'red'; index = 1 }; 'Mất kết nối' = @{ color = 'dark-gray'; index = 2 } } }) },
                   @{ id = 'custom.cellOptions'; value = @{ type = 'color-background' } }) })
# Sản lượng theo giờ: SQL trả dạng dài (Máy, Giờ, SP), Grafana xoay thành bảng Máy × Giờ (groupingToMatrix). 12 giờ gần nhất tính đến giờ hiện tại (cuốn chiếu).
$sqlGio = @'
WITH h0 AS (
  SELECT CAST(DATEADD(hour, DATEDIFF(hour, 0, SYSDATETIME()), 0) AS datetime2(0)) AS T),
gio AS (
  SELECT DATEADD(hour, -n.n, h0.T) AS HourStart FROM h0
  CROSS JOIN (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11)) n(n)),
v AS (
  SELECT m.Code, m.SortOrder, g.HourStart, ISNULL(x.Parts, 0) AS SP,
         CASE WHEN x.PlannedSec >= 300 THEN CAST(ISNULL(x.StdRunSec, x.RunSec) AS float) / x.PlannedSec END AS R
  FROM dbo.Machine m CROSS JOIN gio g
  LEFT JOIN dbo.vw_ShotHour x ON x.MachineId = m.MachineId AND x.HourStart = g.HourStart
  WHERE m.Enabled = 1),
-- Sản lượng chuẩn / giờ = 3600 / chu kỳ chuẩn x số cavity của khuôn đang lắp.
cs AS (
  SELECT m.Code, m.SortOrder, CAST(ROUND(3600.0 / NULLIF(o.StdCycleSec, 0) * ISNULL(NULLIF(o.Cavity, 0), 1), 0) AS int) AS Chuan
  FROM dbo.Machine m LEFT JOIN dbo.vw_MachineOverview o ON o.MachineId = m.MachineId
  WHERE m.Enabled = 1)
-- Ký tự ẩn cuối số để Grafana tô màu (mức đạt R = shot x chu kỳ chuẩn / thời gian kế hoạch):
-- U+200B xanh (>= 85%), U+200C vàng (60-85%), U+200D đỏ (< 60%); không có = giờ nghỉ / chưa đủ 5 phút.
SELECT [Máy], [Giờ], [SP] FROM (
  SELECT Code AS [Máy], RIGHT('0' + CAST(DATEPART(hour, HourStart) AS varchar(2)), 2) + 'h' AS [Giờ],
         CAST(SP AS nvarchar(12)) + CASE WHEN R >= 0.85 THEN NCHAR(8203) WHEN R >= 0.6 THEN NCHAR(8204) WHEN R IS NOT NULL THEN NCHAR(8205) ELSE N'' END AS [SP],
         HourStart AS hs, 0 AS r, SortOrder AS so, Code AS c FROM v
  UNION ALL SELECT Code, N'Chuẩn/h', ISNULL(CAST(Chuan AS nvarchar(12)), N'–'), '1900-01-01', 0, SortOrder, Code FROM cs
  UNION ALL SELECT N'TỔNG', N'Chuẩn/h', CAST(SUM(Chuan) AS nvarchar(12)), '1900-01-01', 1, 0, N'' FROM cs
  UNION ALL SELECT N'TỔNG', RIGHT('0' + CAST(DATEPART(hour, HourStart) AS varchar(2)), 2) + 'h', CAST(SUM(SP) AS nvarchar(12)), HourStart, 1, 0, N'' FROM v GROUP BY HourStart
  UNION ALL SELECT Code, N'Tổng 12h', CAST(SUM(SP) AS nvarchar(12)), '9999-12-31', 0, SortOrder, Code FROM v GROUP BY Code, SortOrder
  UNION ALL SELECT N'TỔNG', N'Tổng 12h', CAST(SUM(SP) AS nvarchar(12)), '9999-12-31', 1, 0, N'' FROM v
) t ORDER BY hs, r, so, c
'@
# Màu nền từng ô theo ký tự ẩn SQL gắn cuối số (mapping regex); ô không có ký tự (TỔNG, Máy, Chuẩn/h, Tổng 12h) giữ nền trong suốt.
$mauGio = @(
  @{ type = 'regex'; options = @{ pattern = '.*\u200B'; result = @{ color = '#1F9D3A'; index = 0 } } },
  @{ type = 'regex'; options = @{ pattern = '.*\u200C'; result = @{ color = '#E0B400'; index = 1 } } },
  @{ type = 'regex'; options = @{ pattern = '.*\u200D'; result = @{ color = '#D8263C'; index = 2 } } })
$gio = Table 'SẢN LƯỢNG THEO GIỜ – 12 GIỜ GẦN NHẤT (sản phẩm)   ■ xanh ≥ 85% chuẩn   ■ vàng 60–85%   ■ đỏ < 60%' 9 8 15 15 $sqlGio @(
  @{ matcher = @{ id = 'byName'; options = 'Tổng 12h' }; properties = @(@{ id = 'custom.cellOptions'; value = @{ type = 'color-text' } }, @{ id = 'color'; value = @{ mode = 'fixed'; fixedColor = '#73BF69' } }, @{ id = 'custom.width'; value = 90 }) },
  @{ matcher = @{ id = 'byName'; options = 'Chuẩn/h' }; properties = @(@{ id = 'custom.cellOptions'; value = @{ type = 'color-text' } }, @{ id = 'color'; value = @{ mode = 'fixed'; fixedColor = '#5794F2' } }, @{ id = 'custom.width'; value = 80 }) },
  @{ matcher = @{ id = 'byName'; options = 'Máy\Giờ' }; properties = @(@{ id = 'custom.width'; value = 90 }) })
$gio.transformations = @(@{ id = 'groupingToMatrix'; options = @{ columnField = 'Giờ'; rowField = 'Máy'; valueField = 'SP'; emptyValue = 'zero' } })
$gio.description = 'Mức đạt = shot × chu kỳ chuẩn ÷ thời gian kế hoạch trong giờ (trừ giờ nghỉ, dừng kế hoạch). Ô không màu: giờ nghỉ hoặc giờ mới chạy < 5 phút.'
$gd = $gio.fieldConfig.defaults
$gd.custom.align = 'center'; $gd.custom.minWidth = 50; $gd.custom.cellOptions = @{ type = 'color-background'; mode = 'basic' }
$gd.mappings = $mauGio
$gd.color = @{ mode = 'thresholds' }; $gd.thresholds = @{ mode = 'absolute'; steps = @(@{ color = 'transparent'; value = $null }) }
$gio.options.cellHeight = 'sm'
$panels = @(
  (Stat 'ĐANG CHẠY' 0 0 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 1' 'green'),
  (Stat 'DỪNG' 4 0 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 2' 'orange'),
  (Stat 'LỖI' 8 0 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 3' 'red'),
  (Stat 'MẤT KẾT NỐI' 12 0 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 0' 'dark-gray'),
  (Stat 'OEE CA HIỆN TẠI' 16 0 4 4 'SELECT CAST(AVG(OEE) * 100 AS decimal(5,1)) AS v FROM dbo.vw_MachineOverview WHERE OEE IS NOT NULL' 'blue' 'percent' 1),
  (Stat 'SHOT CA HIỆN TẠI' 20 0 4 4 'SELECT ISNULL(SUM(ShiftShots), 0) AS v FROM dbo.vw_MachineOverview' 'dark-blue'),
  (Stat 'VIỆC CHECK SHEET ĐANG MỞ' 0 4 6 4 "SELECT COUNT(*) AS v FROM dbo.vw_CsActionFlat WHERE Status IN ('New','Doing')" 'red'),
  (Stat 'MỤC NG (24 GIỜ)' 6 4 6 4 "SELECT COUNT(*) AS v FROM dbo.vw_CsResultFlat WHERE Status = 'NG' AND FilledAt >= DATEADD(hour, -24, SYSDATETIME())" 'orange'),
  (Stat 'KHUÔN CHỜ NHẬP SỐ SHOT' 12 4 6 4 'SELECT ISNULL(SUM(MissingCount), 0) AS v FROM dbo.vw_MoldShotStatus WHERE Active = 1' 'yellow'),
  (Stat 'KHUÔN QUÁ HẠN BẢO DƯỠNG' 18 4 6 4 'SELECT COUNT(*) AS v FROM dbo.vw_MoldShotStatus WHERE Active = 1 AND MaintLevel = 2' 'red'),
  (Table 'MÁY CẦN CHÚ Ý (dừng / lỗi / mất kết nối)' 0 8 9 7 "SELECT MachineCode AS [Máy], CASE Status WHEN 2 THEN N'Dừng' WHEN 3 THEN N'Lỗi' ELSE N'Mất kết nối' END AS [Trạng thái], StatusMinutes AS [Phút], COALESCE(AlarmText, LastError, N'') AS [Ghi chú] FROM dbo.vw_MachineOverview WHERE Status <> 1 ORDER BY Status DESC, StatusMinutes DESC" $colorByText),
  (Table 'VIỆC CHECK SHEET ĐANG MỞ' 0 15 9 7 "SELECT Target AS [Đối tượng], Title AS [Nội dung], Status AS [Trạng thái], ISNULL(AssignedTo, N'-') AS [Người nhận], HoursOpen AS [Giờ mở] FROM dbo.vw_CsActionFlat WHERE Status IN ('New','Doing') ORDER BY CreatedAt"),
  $gio
)
$dash = [ordered]@{ uid = 'mes-andon'; title = '5. Andon TV'; tags = @('InjectionMES', 'TV'); timezone = 'browser'; refresh = '10s'; schemaVersion = 41; version = 1; editable = $true; graphTooltip = 0
  time = @{ from = 'now-1h'; to = 'now' }; timepicker = @{ hidden = $true }; templating = @{ list = @() }; annotations = @{ list = @() }
  links = @(@{ title = 'Dashboard InjectionMES'; type = 'dashboards'; tags = @('InjectionMES'); asDropdown = $true; includeVars = $false; keepTime = $true })
  panels = $panels }
$json = $dash | ConvertTo-Json -Depth 20
$out = Join-Path $root 'Grafana\dashboards\05-andon-tv.json'
[IO.File]::WriteAllText($out, $json, (New-Object Text.UTF8Encoding($false)))
"Đã ghi $out ($($panels.Count) panel)"
