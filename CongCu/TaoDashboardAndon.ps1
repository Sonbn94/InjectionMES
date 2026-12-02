# TẠO DASHBOARD GRAFANA "ANDON TV" (24/11/2026) -> Grafana\dashboards\05-andon-tv.json
# Bố cục 02/12/2026: TV 1920x1080 giữa xưởng (đọc xa 5-15m), 8 panel / 3 hàng (h=27 không cuộn), màu trạng thái khớp app.css.
# Chữ lớn, làm mới 10 giây. Mở bằng: http://<server>:3000/d/mes-andon?kiosk  (xem không cần đăng nhập; kiosk = ẩn thanh menu)
param(
  [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Out)) { $Out = Join-Path $root 'Grafana\dashboards\05-andon-tv.json' }
$ds = @{ type = 'mssql'; uid = 'mes-mssql' }
$script:id = 0
function Target($sql) { @(@{ refId = 'A'; datasource = $ds; format = 'table'; rawQuery = $true; editorMode = 'code'; rawSql = $sql }) }
function Stat($title, $x, $y, $w, $h, $sql, $color, $unit = '', $decimals = 0, $titleSize = 36, $valueSize = 130) {
  $script:id++
  [ordered]@{ id = $script:id; type = 'stat'; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds; targets = @(Target $sql)
    fieldConfig = @{ defaults = @{ color = @{ mode = 'fixed'; fixedColor = $color }; unit = $unit; decimals = $decimals; noValue = '0' }; overrides = @() }
    options = @{ colorMode = 'background'; graphMode = 'none'; justifyMode = 'center'; textMode = 'value'; reduceOptions = @{ calcs = @('lastNotNull'); fields = ''; values = $false }; text = @{ titleSize = $titleSize; valueSize = $valueSize } } }
}
function Table($title, $x, $y, $w, $h, $sql, $overrides = @()) {
  $script:id++
  [ordered]@{ id = $script:id; type = 'table'; title = $title; gridPos = @{ x = $x; y = $y; w = $w; h = $h }; datasource = $ds; targets = @(Target $sql)
    fieldConfig = @{ defaults = @{ custom = @{ align = 'left'; cellOptions = @{ type = 'auto' }; fontSize = 'lg' } }; overrides = $overrides }
    options = @{ showHeader = $true; cellHeight = 'lg'; footer = @{ show = $false } } }
}
$colorByText = @(@{ matcher = @{ id = 'byName'; options = 'Trạng thái' }
    properties = @(@{ id = 'mappings'; value = @(@{ type = 'value'; options = @{ 'Chạy' = @{ color = '#16a34a'; index = 0 }; 'Dừng' = @{ color = '#d97706'; index = 1 }; 'Lỗi' = @{ color = '#dc2626'; index = 2 }; 'Mất kết nối' = @{ color = '#6b7280'; index = 3 } } }) },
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
$sqlOee = @'
WITH s AS (
  SELECT SUM(CAST(RunSec AS float)) AS R, SUM(CAST(PlannedSec AS float)) AS Pl,
         SUM(StdRunSec) AS SR, SUM(CASE WHEN StdRunSec IS NOT NULL THEN CAST(RunSec AS float) END) AS RP,
         SUM(CAST(ShiftParts AS float)) AS Pt, SUM(CAST(RejectParts AS float)) AS Rj
  FROM dbo.vw_MachineOverview
), k AS (
  SELECT CASE WHEN Pl > 0 THEN CASE WHEN R / Pl > 1 THEN 1.0 ELSE R / Pl END END AS A,
         CASE WHEN RP > 0 THEN CASE WHEN SR / RP > 1 THEN 1.0 ELSE SR / RP END END AS P,
         CASE WHEN Pt > 0 THEN CASE WHEN Rj >= Pt THEN 0.0 ELSE (Pt - Rj) / Pt END END AS Q,
         R, Pl FROM s
)
SELECT CAST(CASE WHEN Pl IS NULL OR Pl <= 0 THEN NULL WHEN R <= 0 THEN 0.0 ELSE 100.0 * A * ISNULL(P, 1.0) * ISNULL(Q, 1.0) END AS decimal(5,1)) AS v FROM k
'@
$script:id = 0
$khuon = Stat 'KHUÔN QUÁ HẠN BẢO DƯỠNG' 16 8 8 6 'SELECT COUNT(*) AS v FROM dbo.vw_MoldShotStatus WHERE Active = 1 AND MaintLevel = 2' '#16a34a' '' 0 32 100
$khuon.fieldConfig.defaults.color = @{ mode = 'thresholds' }
$khuon.fieldConfig.defaults.thresholds = @{ mode = 'absolute'; steps = @(@{ color = '#16a34a'; value = $null }, @{ color = '#dc2626'; value = 1 }) }
$panels = @(
  (Stat 'ĐANG CHẠY' 0 0 6 8 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 1' '#16a34a' '' 0 36 130),
  (Stat 'DỪNG' 6 0 6 8 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 2' '#d97706' '' 0 36 130),
  (Stat 'LỖI' 12 0 6 8 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 3' '#dc2626' '' 0 36 130),
  (Stat 'MẤT KẾT NỐI' 18 0 6 8 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 0' '#6b7280' '' 0 36 130),
  (Stat 'OEE CA HIỆN TẠI' 0 8 8 6 $sqlOee 'blue' 'percent' 1 32 100),
  (Stat 'SHOT CA HIỆN TẠI' 8 8 8 6 'SELECT ISNULL(SUM(ShiftShots), 0) AS v FROM dbo.vw_MachineOverview' 'dark-blue' '' 0 32 100),
  $khuon,
  (Table 'MÁY CẦN CHÚ Ý (dừng / lỗi / mất kết nối)' 0 14 24 13 "SELECT MachineCode AS [Máy], CASE Status WHEN 2 THEN N'Dừng' WHEN 3 THEN N'Lỗi' ELSE N'Mất kết nối' END AS [Trạng thái], StatusMinutes AS [Phút] FROM dbo.vw_MachineOverview WHERE Status <> 1 ORDER BY Status DESC, StatusMinutes DESC" $colorByText)
)
$dash = [ordered]@{ uid = 'mes-andon'; title = '5. Andon TV'; tags = @('InjectionMES', 'TV'); timezone = 'browser'; refresh = '10s'; schemaVersion = 41; version = 1; editable = $false; graphTooltip = 0
  time = @{ from = 'now-1h'; to = 'now' }; timepicker = @{ hidden = $true }; templating = @{ list = @() }; annotations = @{ list = @() }
  panels = $panels }
$json = $dash | ConvertTo-Json -Depth 20
$outDir = Split-Path -Parent $Out
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
[IO.File]::WriteAllText($Out, $json, (New-Object Text.UTF8Encoding($false)))
"Đã ghi $Out ($($panels.Count) panel)"
