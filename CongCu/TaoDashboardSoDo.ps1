# TẠO / CẬP NHẬT DASHBOARD GRAFANA "0. Sơ đồ xưởng" -> Grafana\dashboards\00-so-do-xuong.json
# Trang 0 nay sinh bằng script này (panel 3 tiến độ ca/PO tuần + 6 panel khu máy dùng canvas, các panel khác giữ nguyên).
# Muốn đổi khu / máy thì sửa bảng $khus bên dưới rồi chạy lại script.
param(
  [string]$In = '',
  [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$def = Join-Path $repo 'Grafana\dashboards\00-so-do-xuong.json'
if ([string]::IsNullOrWhiteSpace($In)) { $In = $def }
if ([string]::IsNullOrWhiteSpace($Out)) { $Out = $In }

$ds = [ordered]@{ type = 'mssql'; uid = 'mes-mssql' }

# Bảng khu máy trên trang 0 (giữ nguyên id, title, gridPos từ 00-so-do-xuong.json)
$khus = @(
  [ordered]@{ id = 7;  title = 'KHU A';  gridPos = [ordered]@{ h = 5; w = 11; x = 0;  y = 3  }; pos = @('A01','A02','A03','A04','A05','A06','A07') },
  [ordered]@{ id = 15; title = 'KHU A';  gridPos = [ordered]@{ h = 5; w = 8;  x = 15; y = 3  }; pos = @('A08','A09','A10','A11','A12') },
  [ordered]@{ id = 4;  title = 'KHU A '; gridPos = [ordered]@{ h = 5; w = 9;  x = 0;  y = 10 }; pos = @('A13','A14','A15','A16','A17','A18') },
  [ordered]@{ id = 14; title = 'KHU A '; gridPos = [ordered]@{ h = 5; w = 7;  x = 11; y = 10 }; pos = @('A21','A22','A23','A24','A25') },
  [ordered]@{ id = 13; title = 'KHU B '; gridPos = [ordered]@{ h = 5; w = 16; x = 0;  y = 15 }; pos = @('B01','B02','B03','B04','B05','B06','B07','B08','B09','B10','B11') },
  [ordered]@{ id = 9;  title = 'KHU B';  gridPos = [ordered]@{ h = 4; w = 5;  x = 0;  y = 22 }; pos = @('B12','B13','B14') }
)
$khuMap = @{}
foreach ($k in $khus) { $khuMap[[int]$k.id] = $k }

function Fmt($expr) {
  "(CASE WHEN $expr IS NULL THEN N'0' WHEN $expr >= 1000000 THEN FORMAT($expr / 1000000.0, '0.##', 'vi-VN') + N'tr' WHEN $expr >= 10000 THEN FORMAT($expr / 1000.0, '0', 'vi-VN') + N'k' WHEN $expr >= 1000 THEN FORMAT($expr / 1000.0, '0.#', 'vi-VN') + N'k' ELSE FORMAT($expr, '#,0', 'vi-VN') END)"
}

function ThresholdOverride($regexp) {
  [ordered]@{
    matcher = [ordered]@{ id = 'byRegexp'; options = $regexp }
    properties = @(
      [ordered]@{ id = 'color'; value = [ordered]@{ mode = 'thresholds' } }
      [ordered]@{ id = 'thresholds'; value = [ordered]@{
        mode = 'absolute'
        steps = @(
          [ordered]@{ color = '#fb923c'; value = $null },
          [ordered]@{ color = '#facc15'; value = 75 },
          [ordered]@{ color = '#4ade80'; value = 90 }
        )
      } }
      [ordered]@{ id = 'mappings'; value = @([ordered]@{
        type = 'value'
        options = [ordered]@{
          '-1' = [ordered]@{ color = '#d1d5db'; index = 0 }
        }
      }) }
    )
  }
}

function BuildSql([string[]]$posList) {
  $inList = ($posList | ForEach-Object { "'$_'" }) -join ', '
  $selLines = New-Object System.Collections.Generic.List[string]
  foreach ($p in $posList) {
    $selLines.Add("  ISNULL(MAX(CASE WHEN Pos='$p' THEN Kind END), -1) AS [${p}_k],")
    $selLines.Add("  N'$p' AS [${p}_n],")
    $selLines.Add("  ISNULL(MAX(CASE WHEN Pos='$p' THEN Txt END), N'CHƯA CÀI') AS [${p}_t],")
    $selLines.Add("  ISNULL(MAX(CASE WHEN Pos='$p' THEN M END), N' ') AS [${p}_m],")
    $selLines.Add("  ISNULL(MAX(CASE WHEN Pos='$p' THEN CP END), N' ') AS [${p}_cp],")
    $selLines.Add("  ISNULL(MAX(CASE WHEN Pos='$p' THEN CG END), -1) AS [${p}_cg]")
  }
  # Nối dấu phẩy giữa các nhóm cột (trừ dòng cuối)
  for ($i = 5; $i -lt $selLines.Count - 1; $i += 6) {
    $selLines[$i] = $selLines[$i] + ','
  }
  $cols = $selLines -join "`n"
  $sql = @"
WITH snap AS (
  SELECT * FROM dbo.PlanNowSnap WHERE UpdatedAt >= DATEADD(minute, -10, SYSDATETIME())
), c AS (
  SELECT f.Pos, f.Kind, f.Txt,
         mo.MoldCode, mo.MoldModel, mo.MoldNo, mo.MoldItem, mo.Performance, mo.ShiftParts,
         k.ShiftPlan, k.ShiftProduced, k.WeekProduced, k.PoWeek, k.ShiftFrac, k.WeekFrac
  FROM dbo.vw_FloorStatus f
  LEFT JOIN dbo.vw_MachineOverview mo ON mo.MachineId = f.MachineId
  OUTER APPLY (SELECT TOP 1 s.*
               FROM dbo.Mold m JOIN dbo.PlanItemMold pim ON pim.MoldId = m.MoldId
               JOIN snap s ON s.ItemCode = pim.ItemCode
               WHERE m.Code = mo.MoldCode
               ORDER BY s.ShiftPlan DESC, s.PoWeek DESC) k
  WHERE f.Pos IN ($inList)
), v AS (
  SELECT Pos, Kind, Txt,
    CASE WHEN LEN(s0.m_raw) > 13 THEN LEFT(s0.m_raw, 12) + N'…' ELSE s0.m_raw END AS M,
    CASE WHEN Kind = 9 THEN N' '
         WHEN ISNULL(ShiftPlan, 0) <= 0 THEN N'Ca —'
         ELSE N'Ca ' + CAST(CAST(ROUND(100.0 * ShiftProduced / ShiftPlan, 0) AS int) AS nvarchar(10)) + N'%' END AS CP,
    CASE WHEN Kind = 9 OR ISNULL(ShiftPlan, 0) <= 0 OR ShiftFrac IS NULL OR ShiftFrac < 0.02 THEN -1
         ELSE 100.0 * CAST(ShiftProduced AS float) / (ShiftPlan * CASE WHEN ShiftFrac > 1 THEN 1.0 ELSE ShiftFrac END) END AS CG
  FROM c
  CROSS APPLY (SELECT
    CASE WHEN Kind = 9 THEN N' '
         WHEN MoldCode IS NULL THEN N'—'
         WHEN NULLIF(LTRIM(RTRIM(MoldNo)), N'') IS NULL THEN ISNULL(MoldModel, N'')
         ELSE ISNULL(MoldModel, N'') + N' #' + CAST(MoldNo AS nvarchar(10)) END AS m_raw
  ) s0
)
SELECT
$cols
FROM v
"@
  return ($sql -replace "`r`n", "`n")
}

function TextEl($name, $field, $top, $bottom, $left, $right, $size, $colorCfg, $bgColor, $isFixed = $false, $border = $null) {
  $txt = if ($isFixed) { [ordered]@{ mode = 'fixed'; fixed = $field } } else { [ordered]@{ mode = 'field'; field = $field; fixed = '' } }
  $bgCfg = if ($bgColor -is [string]) { [ordered]@{ fixed = $bgColor } } else { $bgColor }
  $el = [ordered]@{
    name = $name
    type = 'metric-value'
    constraint = [ordered]@{ horizontal = 'scale'; vertical = 'scale' }
    placement = [ordered]@{ top = $top; bottom = $bottom; left = $left; right = $right }
    background = [ordered]@{ color = $bgCfg }
    config = [ordered]@{
      align = 'center'
      valign = 'middle'
      size = $size
      color = $colorCfg
      text = $txt
    }
  }
  if ($null -ne $border) { $el.border = $border }
  $el
}

function BuildCanvasPanel($khu) {
  $posList = $khu.pos
  $n = $posList.Count
  $gap = 0.6
  $cardW = (100.0 - ($n - 1) * $gap) / $n
  $scale = if ($khu.id -eq 9) { 0.85 } elseif ($khu.id -eq 14) { 0.9 } else { 1.0 }   # 14: khu A21–A25 thẻ hẹp nhất
  $szN = [int][Math]::Round(22 * $scale)
  $szT = [int][Math]::Round(16 * $scale)
  $szM = [int][Math]::Round(14 * $scale)
  $szC = [int][Math]::Round(18 * $scale)

  $chipBorder = [ordered]@{ width = 1; color = [ordered]@{ fixed = '#ffffff40' }; radius = 8 }
  $els = New-Object System.Collections.Generic.List[object]
  for ($i = 0; $i -lt $n; $i++) {
    $pos = $posList[$i]
    $x0 = $i * ($cardW + $gap)
    $x1 = if ($i -eq ($n - 1)) { 100.0 } else { $x0 + $cardW }
    $cLeft = [Math]::Round($x0, 2)
    $cRight = [Math]::Round(100.0 - $x1, 2)
    $chipLeft  = [Math]::Round($x0 + 0.06 * $cardW, 2)
    $chipRight = [Math]::Round(100.0 - ($x1 - 0.06 * $cardW), 2)

    $els.Add([ordered]@{
      name = "${pos}_bg"
      type = 'rectangle'
      constraint = [ordered]@{ horizontal = 'scale'; vertical = 'scale' }
      placement = [ordered]@{ top = 0; bottom = 0; left = $cLeft; right = $cRight }
      background = [ordered]@{ color = [ordered]@{ field = "${pos}_k"; fixed = '#1C1C1C' } }
      border = [ordered]@{ width = 0; radius = 6 }
      config = [ordered]@{}
    })
    $els.Add((TextEl "${pos}_n"  "${pos}_n"  0  74 $cLeft    $cRight    $szN ([ordered]@{ fixed = '#ffffff' }) 'transparent'))
    $els.Add((TextEl "${pos}_t"  "${pos}_t"  25 52 $cLeft    $cRight    $szT ([ordered]@{ fixed = '#ffffff' }) 'transparent'))
    $els.Add((TextEl "${pos}_m"  "${pos}_m"  48 31 $cLeft    $cRight    $szM ([ordered]@{ fixed = '#ffffff' }) 'transparent'))
    $els.Add((TextEl "${pos}_cp" "${pos}_cp" 70 4  $chipLeft $chipRight $szC ([ordered]@{ field = "${pos}_cg"; fixed = '#d1d5db' }) '#000000CC' $false $chipBorder))
  }

  $sql = BuildSql $posList
  [ordered]@{
    datasource = $ds
    fieldConfig = [ordered]@{
      defaults = [ordered]@{
        color = [ordered]@{ fixedColor = '#1C1C1C'; mode = 'fixed' }
        mappings = @()
        thresholds = [ordered]@{
          mode = 'absolute'
          steps = @([ordered]@{ color = '#1C1C1C'; value = $null })
        }
      }
      overrides = @(
        [ordered]@{
          matcher = [ordered]@{ id = 'byRegexp'; options = '/_k$/' }
          properties = @(
            [ordered]@{ id = 'color'; value = [ordered]@{ mode = 'fixed'; fixedColor = '#1C1C1C' } }
            [ordered]@{ id = 'mappings'; value = @([ordered]@{
              type = 'value'
              options = [ordered]@{
                '1'  = [ordered]@{ color = '#16a34a'; index = 0 }
                '2'  = [ordered]@{ color = '#d97706'; index = 1 }
                '3'  = [ordered]@{ color = '#dc2626'; index = 2 }
                '0'  = [ordered]@{ color = '#6b7280'; index = 3 }
                '9'  = [ordered]@{ color = '#3A3A3A'; index = 4 }
                '-1' = [ordered]@{ color = '#1C1C1C'; index = 5 }
              }
            }) }
          )
        },
        (ThresholdOverride '/_cg$/')
      )
    }
    gridPos = $khu.gridPos
    id = $khu.id
    options = [ordered]@{
      inlineEditing = $false
      showAdvancedTypes = $true
      panZoom = $false
      infinitePan = $false
      root = [ordered]@{
        type = 'frame'
        name = 'root'
        background = [ordered]@{ color = [ordered]@{ fixed = 'transparent' } }
        elements = @($els.ToArray())
      }
    }
    pluginVersion = '13.3.1'
    targets = @([ordered]@{
      datasource = $ds
      editorMode = 'code'
      format = 'table'
      rawQuery = $true
      rawSql = $sql
      refId = 'A'
    })
    title = ''
    type = 'canvas'
  }
}

function BuildTopPlanPanel {
  $caSlFmt = Fmt 'CaSl'
  $caKhFmt = Fmt 'CaKh'
  $tSlFmt  = Fmt 'TSl'
  $tPoFmt  = Fmt 'TPo'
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
  $boxes = @(
    @{ prefix = 'ca'; label = 'Tiến độ ca'; left = 0;    right = 50.5 },
    @{ prefix = 't';  label = 'PO tuần';    left = 50.5; right = 0    }
  )
  $els = New-Object System.Collections.Generic.List[object]
  foreach ($b in $boxes) {
    $pr = $b.prefix
    $els.Add([ordered]@{
      name = "${pr}_bg"
      type = 'rectangle'
      constraint = [ordered]@{ horizontal = 'scale'; vertical = 'scale' }
      placement = [ordered]@{ top = 0; bottom = 0; left = $b.left; right = $b.right }
      background = [ordered]@{ color = [ordered]@{ fixed = '#2C3235' } }
      border = [ordered]@{ width = 0; radius = 6 }
      config = [ordered]@{}
    })
    $els.Add((TextEl "${pr}_lbl" $b.label  0  70 $b.left $b.right 15 ([ordered]@{ fixed = '#ffffff' }) 'transparent' $true))
    $els.Add((TextEl "${pr}_p"   "${pr}_p" 28 25 $b.left $b.right 34 ([ordered]@{ field = "${pr}_g"; fixed = '#d1d5db' }) 'transparent'))
    $els.Add((TextEl "${pr}_s"   "${pr}_s" 72 0  $b.left $b.right 14 ([ordered]@{ fixed = '#ffffff' }) 'transparent'))
  }
  [ordered]@{
    datasource = $ds
    fieldConfig = [ordered]@{
      defaults = [ordered]@{
        color = [ordered]@{ fixedColor = '#d1d5db'; mode = 'fixed' }
        mappings = @()
        thresholds = [ordered]@{
          mode = 'absolute'
          steps = @([ordered]@{ color = '#d1d5db'; value = $null })
        }
      }
      overrides = @((ThresholdOverride '/_g$/'))
    }
    gridPos = [ordered]@{ h = 3; w = 5; x = 19; y = 0 }
    id = 3
    options = [ordered]@{
      inlineEditing = $false
      showAdvancedTypes = $true
      panZoom = $false
      infinitePan = $false
      root = [ordered]@{
        type = 'frame'
        name = 'root'
        background = [ordered]@{ color = [ordered]@{ fixed = 'transparent' } }
        elements = @($els.ToArray())
      }
    }
    pluginVersion = '13.3.1'
    targets = @([ordered]@{
      datasource = $ds
      editorMode = 'code'
      format = 'table'
      rawQuery = $true
      rawSql = $sql
      refId = 'A'
    })
    title = ''
    type = 'canvas'
  }
}

function BuildAttentionPanel($p) {
  $sql = @'
SELECT MachineCode AS [Máy],
       CASE Kind WHEN 3 THEN N'ALARM' WHEN 2 THEN N'DỪNG' ELSE N'MẤT KẾT NỐI' END AS [Trạng thái],
       CASE WHEN Mins < 60 THEN CAST(Mins AS nvarchar(10)) + N''''
            WHEN Mins >= 1440 THEN CAST(Mins / 1440 AS nvarchar(10)) + N' ngày'
            ELSE CAST(Mins / 60 AS nvarchar(10)) + N'h' + RIGHT(N'0' + CAST(Mins % 60 AS nvarchar(2)), 2) END AS [Bao lâu],
       ISNULL(AlarmText, N'') AS [Alarm]
FROM dbo.vw_FloorStatus
WHERE Kind IN (0, 2, 3)
ORDER BY CASE Kind WHEN 3 THEN 0 WHEN 2 THEN 1 ELSE 2 END, Mins DESC
'@
  $sql = $sql -replace "`r`n", "`n"
  $p.title = 'Máy cần chú ý (alarm → dừng lâu nhất → mất kết nối)'
  $p.gridPos.h = 16
  $p.targets[0].rawSql = $sql
  $p.fieldConfig.overrides = @(
    [ordered]@{
      matcher = [ordered]@{ id = 'byName'; options = 'Trạng thái' }
      properties = @(
        [ordered]@{ id = 'custom.cellOptions'; value = [ordered]@{ type = 'color-background' } }
        [ordered]@{ id = 'custom.width'; value = 150 }
      )
    },
    [ordered]@{
      matcher = [ordered]@{ id = 'byName'; options = 'Máy' }
      properties = @(
        [ordered]@{ id = 'custom.width'; value = 70 }
      )
    },
    [ordered]@{
      matcher = [ordered]@{ id = 'byName'; options = 'Bao lâu' }
      properties = @(
        [ordered]@{ id = 'custom.width'; value = 80 }
      )
    }
  )
  $p.options.cellHeight = 'lg'
  $p.options.showHeader = $true
  $p
}

function BuildClockPanel {
  $sql = @'
DECLARE @n datetime2(0) = SYSDATETIME();
DECLARE @t time(0) = CAST(@n AS time(0));
SELECT CASE DATEDIFF(day, '19000101', CAST(@n AS date)) % 7 WHEN 0 THEN N'Thứ 2' WHEN 1 THEN N'Thứ 3' WHEN 2 THEN N'Thứ 4'
         WHEN 3 THEN N'Thứ 5' WHEN 4 THEN N'Thứ 6' WHEN 5 THEN N'Thứ 7' ELSE N'Chủ nhật' END
       + N' ' + FORMAT(@n, 'dd/MM') + N'   ' + FORMAT(@n, 'HH:mm') + N'   '
       + ISNULL((SELECT TOP 1 Name FROM dbo.Shift WHERE Active = 1
                 AND ((StartTime < EndTime AND @t >= StartTime AND @t < EndTime)
                   OR (EndTime <= StartTime AND (@t >= StartTime OR @t < EndTime)))
                 ORDER BY ShiftId), N'') AS [Bây giờ]
'@
  $sql = $sql -replace "`r`n", "`n"
  [ordered]@{
    datasource = $ds
    fieldConfig = [ordered]@{
      defaults = [ordered]@{
        color = [ordered]@{ mode = 'fixed'; fixedColor = '#2C3235' }
        mappings = @()
      }
      overrides = @()
    }
    gridPos = [ordered]@{ h = 4; w = 13; x = 5; y = 22 }
    id = 17
    options = [ordered]@{
      colorMode = 'background'
      graphMode = 'none'
      justifyMode = 'center'
      textMode = 'value'
      orientation = 'auto'
      wideLayout = $true
      showPercentChange = $false
      reduceOptions = [ordered]@{
        calcs = @('lastNotNull')
        fields = '/.*/'
        values = $true
      }
      text = [ordered]@{ valueSize = 44 }
    }
    pluginVersion = '13.3.1'
    targets = @([ordered]@{
      datasource = $ds
      editorMode = 'code'
      format = 'table'
      rawQuery = $true
      rawSql = $sql
      refId = 'A'
    })
    title = ''
    type = 'stat'
  }
}

$raw = [IO.File]::ReadAllText($In, [Text.Encoding]::UTF8)
$dash = $raw | ConvertFrom-Json
$newPanels = New-Object System.Collections.Generic.List[object]
foreach ($p in $dash.panels) {
  $panelId = [int]$p.id
  if ($panelId -eq 3) {
    $newPanels.Add((BuildTopPlanPanel))
  } elseif ($panelId -eq 10) {
    $newPanels.Add((BuildAttentionPanel $p))
  } elseif ($panelId -eq 5) {
    $p.gridPos.w = 18
    $newPanels.Add($p)
  } elseif ($panelId -eq 1) {
    # Ô Alarm: 0 = nền tối, >= 1 mới tô đỏ (đỏ chỉ khi thật sự có sự cố)
    $ov = $p.fieldConfig.overrides | Where-Object { $_.matcher.options -eq 'Alarm' }
    if ($ov) { $ov.properties = @([ordered]@{ id = 'color'; value = [ordered]@{ mode = 'thresholds' } }, [ordered]@{ id = 'thresholds'; value = [ordered]@{ mode = 'absolute'; steps = @([ordered]@{ color = '#2C3235'; value = $null }, [ordered]@{ color = '#dc2626'; value = 1 }) } }) }
    $newPanels.Add($p)
  } elseif ($panelId -eq 2) {
    $p.options.colorMode = 'value'
    $p.fieldConfig.defaults.color = [ordered]@{ mode = 'thresholds' }
    $p.fieldConfig.defaults.thresholds.steps = @(
      [ordered]@{ color = '#fb923c'; value = $null },
      [ordered]@{ color = '#facc15'; value = 60 },
      [ordered]@{ color = '#4ade80'; value = 85 }
    )
    $newPanels.Add($p)
  } elseif ($panelId -eq 17) {
    continue
  } elseif ($khuMap.ContainsKey($panelId)) {
    $newPanels.Add((BuildCanvasPanel $khuMap[$panelId]))
  } else {
    $newPanels.Add($p)
  }
}
$newPanels.Add((BuildClockPanel))
$dash.panels = @($newPanels.ToArray())

$jsonOut = $dash | ConvertTo-Json -Depth 30
$outDir = Split-Path -Parent $Out
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
[IO.File]::WriteAllText($Out, $jsonOut, (New-Object Text.UTF8Encoding($false)))
"Đã ghi $Out ($($dash.panels.Count) panel)"
