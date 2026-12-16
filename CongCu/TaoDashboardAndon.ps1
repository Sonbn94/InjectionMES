# TẠO DASHBOARD GRAFANA "ANDON TV" (24/11/2026) -> Grafana\dashboards\05-andon-tv.json
# Bố cục 03/12/2026: TV 1920x1080 giữa xưởng (đọc xa 5-15m), FullHD tiến độ ca + PO tuần, 10 panel / 3 tầng (h=27 không cuộn), màu trạng thái khớp app.css.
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
function Fmt($expr) {
  "(CASE WHEN $expr IS NULL THEN N'0' WHEN $expr >= 1000000 THEN FORMAT($expr / 1000000.0, '0.##', 'vi-VN') + N'tr' WHEN $expr >= 10000 THEN FORMAT($expr / 1000.0, '0', 'vi-VN') + N'k' WHEN $expr >= 1000 THEN FORMAT($expr / 1000.0, '0.#', 'vi-VN') + N'k' ELSE FORMAT($expr, '#,0', 'vi-VN') END)"
}
function TextEl($name, $field, $top, $bottom, $left, $right, $size, $colorCfg, $bgColor, $isFixed = $false) {
  $txt = if ($isFixed) { [ordered]@{ mode = 'fixed'; fixed = $field } } else { [ordered]@{ mode = 'field'; field = $field; fixed = '' } }
  $bgCfg = if ($bgColor -is [string]) { [ordered]@{ fixed = $bgColor } } else { $bgColor }
  [ordered]@{
    name = $name; type = 'metric-value'; constraint = [ordered]@{ horizontal = 'scale'; vertical = 'scale' }
    placement = [ordered]@{ top = $top; bottom = $bottom; left = $left; right = $right }
    background = [ordered]@{ color = $bgCfg }
    config = [ordered]@{ align = 'center'; valign = 'middle'; size = $size; color = $colorCfg; text = $txt }
  }
}
function BuildTopPlanPanel {
  $script:id++
  $caSlFmt = Fmt 'CaSl'; $caKhFmt = Fmt 'CaKh'; $tSlFmt = Fmt 'TSl'; $tPoFmt = Fmt 'TPo'
  $sql = @"
WITH s AS (SELECT * FROM dbo.PlanNowSnap WHERE UpdatedAt >= DATEADD(minute, -10, SYSDATETIME())),
a AS (
  SELECT SUM(CAST(ShiftProduced AS float)) AS CaSl, SUM(CAST(CASE WHEN ShiftPlan > 0 THEN ShiftPlan END AS float)) AS CaKh,
         SUM(CASE WHEN PoWeek > 0 THEN CAST(CASE WHEN WeekProduced > PoWeek THEN PoWeek ELSE WeekProduced END AS float) END) AS TSl,
         SUM(CAST(CASE WHEN PoWeek > 0 THEN PoWeek END AS float)) AS TPo,
         MAX(ShiftFrac) AS Sf, MAX(WeekFrac) AS Wf
  FROM s)
SELECT CASE WHEN ISNULL(CaKh, 0) <= 0 THEN N'—' ELSE CAST(CAST(ROUND(100.0 * ISNULL(CaSl, 0) / CaKh, 0) AS int) AS nvarchar(10)) + N'%' END AS [ca_p],
       $caSlFmt + N' / ' + $caKhFmt AS [ca_s],
       CASE WHEN ISNULL(CaKh, 0) <= 0 OR Sf IS NULL OR Sf < 0.02 THEN -1
            ELSE 100.0 * ISNULL(CaSl, 0) / (CaKh * CASE WHEN Sf > 1 THEN 1.0 ELSE Sf END) END AS [ca_g],
       CASE WHEN ISNULL(TPo, 0) <= 0 THEN N'—' ELSE CAST(CAST(ROUND(100.0 * ISNULL(TSl, 0) / TPo, 0) AS int) AS nvarchar(10)) + N'%' END AS [t_p],
       $tSlFmt + N' / ' + $tPoFmt AS [t_s],
       CASE WHEN ISNULL(TPo, 0) <= 0 OR Wf IS NULL OR Wf < 0.005 THEN -1
            ELSE 100.0 * ISNULL(TSl, 0) / (TPo * CASE WHEN Wf > 1 THEN 1.0 ELSE Wf END) END AS [t_g]
FROM a
"@
  $sql = $sql -replace "`r`n", "`n"
  $boxes = @(@{ prefix = 'ca'; label = 'TIẾN ĐỘ CA'; left = 0; right = 50.5 }, @{ prefix = 't'; label = 'PO SX'; left = 50.5; right = 0 })
  $els = New-Object System.Collections.Generic.List[object]
  foreach ($b in $boxes) {
    $pr = $b.prefix
    $els.Add([ordered]@{ name = "${pr}_bg"; type = 'rectangle'; constraint = [ordered]@{ horizontal = 'scale'; vertical = 'scale' }
      placement = [ordered]@{ top = 0; bottom = 0; left = $b.left; right = $b.right }
      background = [ordered]@{ color = [ordered]@{ fixed = '#1f2937' } }
      border = [ordered]@{ width = 6; radius = 6; color = [ordered]@{ field = "${pr}_g"; fixed = '#6b7280' } }; config = [ordered]@{} })
    $els.Add((TextEl "${pr}_lbl" $b.label  0  74 $b.left $b.right 34  ([ordered]@{ fixed = '#ffffff' }) 'transparent' $true))
    $els.Add((TextEl "${pr}_p"   "${pr}_p" 24 30 $b.left $b.right 88  ([ordered]@{ field = "${pr}_g"; fixed = '#ffffff' }) 'transparent'))
    $els.Add((TextEl "${pr}_s"   "${pr}_s" 72 4  $b.left $b.right 40  ([ordered]@{ fixed = '#e5e7eb' }) 'transparent'))
  }
  [ordered]@{
    id = $script:id; type = 'canvas'; title = ''; gridPos = [ordered]@{ x = 0; y = 0; w = 24; h = 6 }; datasource = $ds
    targets = @([ordered]@{ refId = 'A'; datasource = $ds; format = 'table'; rawQuery = $true; editorMode = 'code'; rawSql = $sql })
    fieldConfig = [ordered]@{
      defaults = [ordered]@{ color = [ordered]@{ fixedColor = '#6b7280'; mode = 'fixed' }; mappings = @(); thresholds = [ordered]@{ mode = 'absolute'; steps = @([ordered]@{ color = '#6b7280'; value = $null }) } }
      overrides = @(@{ matcher = [ordered]@{ id = 'byRegexp'; options = '/_g$/' }
        properties = @(
          [ordered]@{ id = 'color'; value = [ordered]@{ mode = 'thresholds' } },
          [ordered]@{ id = 'thresholds'; value = [ordered]@{ mode = 'absolute'; steps = @([ordered]@{ color = '#dc2626'; value = $null }, [ordered]@{ color = '#d97706'; value = 75 }, [ordered]@{ color = '#16a34a'; value = 90 }) } },
          [ordered]@{ id = 'mappings'; value = @([ordered]@{ type = 'value'; options = [ordered]@{ '-1' = [ordered]@{ color = '#6b7280'; index = 0 } } }) }
        ) })
    }
    options = [ordered]@{ inlineEditing = $false; showAdvancedTypes = $true; panZoom = $false; infinitePan = $false
      root = [ordered]@{ type = 'frame'; name = 'root'; background = [ordered]@{ color = [ordered]@{ fixed = 'transparent' } }; elements = @($els.ToArray()) } }
    pluginVersion = '13.3.1'
  }
}
$sqlTienDo = @'
WITH cfg AS (
  SELECT ISNULL(
    (SELECT TOP (1) CASE WHEN ISJSON(Value) = 1 THEN TRY_CAST(JSON_VALUE(Value, '$.poSxMinShiftPct') AS float) END
     FROM dbo.WebSetting
     WHERE Name = N'System' AND ISJSON(Value) = 1),
    50.0) AS pct
), s AS (
  SELECT WeekStart, ItemCode, ShiftPlan, ShiftProduced, WeekProduced, PoWeek, ShiftFrac, WeekFrac
  FROM dbo.PlanNowSnap
  WHERE UpdatedAt >= DATEADD(minute, -10, SYSDATETIME()) AND (ShiftPlan > 0 OR PoWeek > 0)
), c AS (
  SELECT s.*,
         CASE WHEN ISNULL(s.ShiftPlan, 0) <= 0 OR s.ShiftFrac IS NULL OR s.ShiftFrac < 0.02 THEN NULL
              ELSE 100.0 * CAST(ISNULL(s.ShiftProduced, 0) AS float) / (s.ShiftPlan * CASE WHEN s.ShiftFrac > 1 THEN 1.0 ELSE s.ShiftFrac END) END AS gc,
         CASE WHEN ISNULL(s.PoWeek, 0) <= 0 OR s.WeekFrac IS NULL OR s.WeekFrac < 0.005 THEN NULL
              ELSE 100.0 * CAST(ISNULL(s.WeekProduced, 0) AS float) / (s.PoWeek * CASE WHEN s.WeekFrac > 1 THEN 1.0 ELSE s.WeekFrac END) END AS gt
  FROM s
)
SELECT c.ItemCode + CASE WHEN cfg.pct > 0 AND w.PoProdQty > 0 AND w.DayCapacity > 0 AND w.PoProdQty < cfg.pct / 100.0 * w.DayCapacity / 2.0 THEN N' · PO < ½ ca' ELSE N'' END AS [Mã hàng],
       ISNULL(mi.Model, N'—') AS [Model], ISNULL(mi.Item, N'—') AS [Item],
       ISNULL((
         SELECT STRING_AGG(d.MachineCode, N', ') WITHIN GROUP (ORDER BY d.MachineCode)
         FROM (
           SELECT DISTINCT mo.MachineCode
           FROM dbo.vw_MachineOverview mo
           JOIN dbo.Mold m ON m.Code = mo.MoldCode
           JOIN dbo.PlanItemMold pim ON pim.MoldId = m.MoldId
           WHERE pim.ItemCode = c.ItemCode AND mo.MachineCode IS NOT NULL
         ) d
       ), N'—') AS [Máy],
       CASE WHEN ISNULL(c.ShiftPlan, 0) <= 0 THEN N'—'
            ELSE FORMAT(ISNULL(c.ShiftProduced, 0), '#,0', 'vi-VN') + N' / ' + FORMAT(c.ShiftPlan, '#,0', 'vi-VN') END AS [Ca SL / KH],
       CASE WHEN ISNULL(c.ShiftPlan, 0) <= 0 THEN N'—'
            ELSE CAST(CAST(ROUND(100.0 * ISNULL(c.ShiftProduced, 0) / c.ShiftPlan, 0) AS int) AS nvarchar(10)) + N'%'
                 + CASE WHEN c.gc IS NULL THEN N'' WHEN c.gc >= 90 THEN NCHAR(8203) WHEN c.gc >= 75 THEN NCHAR(8204) ELSE NCHAR(8205) END
       END AS [% ca],
       CASE WHEN ISNULL(c.PoWeek, 0) <= 0 THEN N'—'
            ELSE FORMAT(ISNULL(c.WeekProduced, 0), '#,0', 'vi-VN') + N' / ' + FORMAT(c.PoWeek, '#,0', 'vi-VN') END AS [Tuần SL / PO SX],
       CASE WHEN ISNULL(c.PoWeek, 0) <= 0 THEN N'—'
            ELSE CAST(CAST(ROUND(100.0 * ISNULL(c.WeekProduced, 0) / c.PoWeek, 0) AS int) AS nvarchar(10)) + N'%'
                 + CASE WHEN c.gt IS NULL THEN N'' WHEN c.gt >= 90 THEN NCHAR(8203) WHEN c.gt >= 75 THEN NCHAR(8204) ELSE NCHAR(8205) END
       END AS [% tuần]
FROM c
CROSS JOIN cfg
OUTER APPLY (SELECT TOP (1) w.PoProdQty, w.DayCapacity FROM dbo.PlanWeekPo w WHERE w.WeekStart = c.WeekStart AND w.ItemCode = c.ItemCode) w
OUTER APPLY (SELECT TOP 1 x.Model, x.Item FROM (SELECT p.Model, p.Item, p.ShiftDate AS d FROM dbo.PlanShift p WHERE p.ItemCode = c.ItemCode AND ISNULL(p.Item, N'') <> N'' UNION ALL SELECT w.Model, w.Item, '19000101' FROM dbo.PlanWeekPo w WHERE w.ItemCode = c.ItemCode AND ISNULL(w.Item, N'') <> N'') x ORDER BY x.d DESC) mi
ORDER BY CASE WHEN ISNULL(c.ShiftPlan, 0) > 0 THEN 0 ELSE 1 END,
         CASE WHEN COALESCE(c.gc, c.gt) IS NULL THEN 1 ELSE 0 END,
         COALESCE(c.gc, c.gt) ASC,
         c.ItemCode
'@ -replace "`r`n", "`n"
$mauTienDo = @(
  @{ type = 'regex'; options = @{ pattern = '.*\u200B'; result = @{ color = '#16a34a'; index = 0 } } },
  @{ type = 'regex'; options = @{ pattern = '.*\u200C'; result = @{ color = '#d97706'; index = 1 } } },
  @{ type = 'regex'; options = @{ pattern = '.*\u200D'; result = @{ color = '#dc2626'; index = 2 } } })
$pctProps = @(
  @{ id = 'mappings'; value = $mauTienDo },
  @{ id = 'custom.cellOptions'; value = @{ type = 'color-background'; mode = 'basic' } },
  @{ id = 'color'; value = @{ mode = 'thresholds' } },
  @{ id = 'thresholds'; value = @{ mode = 'absolute'; steps = @(@{ color = 'transparent'; value = $null }) } },
  @{ id = 'custom.align'; value = 'center' },
  @{ id = 'custom.width'; value = 130 })
$script:id = 0
$topPlan = BuildTopPlanPanel
$pRun  = Stat 'ĐANG CHẠY' 0 6 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 1' '#16a34a' '' 0 24 64
$pStop = Stat 'DỪNG' 4 6 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 2' '#d97706' '' 0 24 64
$pErr  = Stat 'LỖI' 8 6 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 3' '#dc2626' '' 0 24 64
$pDisc = Stat 'MẤT KẾT NỐI' 12 6 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MachineOverview WHERE Status = 0' '#6b7280' '' 0 24 64
$pOee  = Stat 'OEE CA' 16 6 4 4 $sqlOee 'blue' 'percent' 1 24 64
$khuon = Stat 'KHUÔN QUÁ HẠN PM' 20 6 4 4 'SELECT COUNT(*) AS v FROM dbo.vw_MoldShotStatus WHERE Active = 1 AND MaintLevel = 2' '#16a34a' '' 0 24 64
$khuon.fieldConfig.defaults.color = @{ mode = 'thresholds' }
$khuon.fieldConfig.defaults.thresholds = @{ mode = 'absolute'; steps = @(@{ color = '#16a34a'; value = $null }, @{ color = '#dc2626'; value = 1 }) }
$pErr.fieldConfig.defaults.color = @{ mode = 'thresholds' }
$pErr.fieldConfig.defaults.thresholds = @{ mode = 'absolute'; steps = @(@{ color = '#2C3235'; value = $null }, @{ color = '#dc2626'; value = 1 }) }
$tienDo = Table 'TIẾN ĐỘ THEO MÃ HÀNG' 0 10 17 17 $sqlTienDo @(
  @{ matcher = @{ id = 'byName'; options = 'Mã hàng' }; properties = @(
    @{ id = 'mappings'; value = @(@{ type = 'regex'; options = @{ pattern = '.*PO < ½ ca'; result = @{ color = '#ea580c'; index = 0 } } }) },
    @{ id = 'custom.cellOptions'; value = @{ type = 'color-text' } },
    @{ id = 'color'; value = @{ mode = 'thresholds' } },
    @{ id = 'thresholds'; value = @{ mode = 'absolute'; steps = @(@{ color = '#d8d9da'; value = $null }) } },
    @{ id = 'custom.width'; value = 250 }) },
  @{ matcher = @{ id = 'byName'; options = 'Model' }; properties = @(@{ id = 'custom.width'; value = 130 }) },
  @{ matcher = @{ id = 'byName'; options = 'Ca SL / KH' }; properties = @(@{ id = 'custom.align'; value = 'center' }) },
  @{ matcher = @{ id = 'byName'; options = '% ca' }; properties = $pctProps },
  @{ matcher = @{ id = 'byName'; options = 'Tuần SL / PO SX' }; properties = @(@{ id = 'custom.align'; value = 'center' }) },
  @{ matcher = @{ id = 'byName'; options = '% tuần' }; properties = $pctProps })
$tienDo.options.cellHeight = 'md'
$mayChuY = Table 'MÁY CẦN CHÚ Ý' 17 10 7 17 "SELECT TOP 11 MachineCode AS [Máy], CASE Status WHEN 2 THEN N'Dừng' WHEN 3 THEN N'Lỗi' ELSE N'Mất kết nối' END AS [Trạng thái], CASE WHEN StatusMinutes IS NULL THEN N'—' WHEN CAST(StatusMinutes AS int) < 60 THEN CAST(CAST(StatusMinutes AS int) AS nvarchar(10)) + N'''' WHEN CAST(StatusMinutes AS int) >= 1440 THEN CAST(CAST(StatusMinutes AS int) / 1440 AS nvarchar(10)) + N' ngày' ELSE CAST(CAST(StatusMinutes AS int) / 60 AS nvarchar(10)) + N'h' + RIGHT(N'0' + CAST(CAST(StatusMinutes AS int) % 60 AS nvarchar(2)), 2) END AS [Bao lâu] FROM dbo.vw_MachineOverview WHERE Status <> 1 ORDER BY Status DESC, StatusMinutes DESC" $colorByText
$panels = @($topPlan, $pRun, $pStop, $pErr, $pDisc, $pOee, $khuon, $tienDo, $mayChuY)
$dash = [ordered]@{ uid = 'mes-andon'; title = '5. Andon TV'; tags = @('InjectionMES', 'TV'); timezone = 'browser'; refresh = '10s'; schemaVersion = 41; version = 1; editable = $false; graphTooltip = 0
  time = @{ from = 'now-1h'; to = 'now' }; timepicker = @{ hidden = $true }; templating = @{ list = @() }; annotations = @{ list = @() }
  panels = $panels }
$json = $dash | ConvertTo-Json -Depth 20
$outDir = Split-Path -Parent $Out
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
[IO.File]::WriteAllText($Out, $json, (New-Object Text.UTF8Encoding($false)))
"Đã ghi $Out ($($panels.Count) panel)"
