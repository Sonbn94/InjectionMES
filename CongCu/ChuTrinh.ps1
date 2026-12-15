# InjectionMES – 1 lệnh: build -> thử -> (đóng gói -> cài), chỉ in vài dòng ĐẠT / LỖI (02/12/2026)
# Mục đích: Gộp MSBuild, node --check, MayChuThu DongBo, ThuTay.mjs, KiemTra.mjs, DongGoi.ps1 và kiểm tra dịch vụ; ghi log đầy đủ ra %TEMP%\chutrinh_<yyyyMMdd_HHmmss>\.
# Ví dụ:
#   powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Trang users -KichBan NguoiDung_ThuGon.mjs
#   powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Build MesWeb -TatCa -Anh bin\ThuData\AnhThu
#   powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Build MesWeb -Trang oee -Ten sua_oee -LyDoFile C:\temp\lydo.txt -Web -Js -Cai
param(
    [ValidateSet('', 'MesWeb', 'Collector', 'Ca2')][string]$Build = '',   # '' = không build C#
    [string]$Trang = '',          # danh sách trang cho KiemTra.mjs --trang=, vd 'users,oee'
    [switch]$TatCa,               # chạy KiemTra.mjs toàn bộ (bỏ --trang)
    [string]$KichBan = '',        # tên file trong CongCu/MayChuThu/KichBan, cách nhau dấu phẩy
    [string]$Anh = '',            # thư mục ảnh cho ThuTay.mjs (mặc định: thư mục log)
    [string]$Ten = '',            # có -> đóng gói bằng CongCu/DongGoi.ps1
    [string]$LyDoFile = '',
    [switch]$Web, [switch]$Js, [switch]$Css, [switch]$Hdsd, [switch]$Collector, [string]$Sql = '',
    [switch]$Cai,
    [switch]$DaThuSql             # Claude chính đã chạy SQL + 99_SelfTest đạt trên MES_THU -> bỏ bước 2b
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$OutputEncoding = [Text.Encoding]::UTF8

if ($PSBoundParameters.Count -eq 0) {
    Write-Host 'Cách dùng CongCu/ChuTrinh.ps1 (1 lệnh: build -> thử -> đóng gói/cài):'
    Write-Host '  powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Trang users -KichBan NguoiDung_ThuGon.mjs'
    Write-Host '  powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Build MesWeb -TatCa'
    Write-Host '  powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Build MesWeb -Trang oee -Ten sua_oee -LyDoFile C:\temp\lydo.txt -Web -Js -Cai'
    exit 0
}

$Root = Split-Path -Parent $PSScriptRoot
$MsBuildExe = 'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe'   # dự phòng
# E5.5: ưu tiên vswhere để tìm MSBuild (đường dẫn cũ chỉ là dự phòng)
$vsWhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path $vsWhere) {
    $found = @(& $vsWhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null | Where-Object { $_ -and (Test-Path $_) })
    if ($found.Count -gt 0) { $MsBuildExe = $found[0] }
}
$Utf8Bom = New-Object System.Text.UTF8Encoding $true

$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$logDir = Join-Path ([IO.Path]::GetTempPath()) "chutrinh_$stamp"
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

$tongSw = [System.Diagnostics.Stopwatch]::StartNew()
$buocSo = 0

function Format-ThoiGian([TimeSpan]$ts) {
    $tong = [int][Math]::Floor($ts.TotalSeconds)
    if ($tong -ge 60) {
        $phut = [int][Math]::Floor($tong / 60)
        $giay = $tong % 60
        return "$phut phút $giay s"
    }
    return "$tong s"
}

function Invoke-Lenh([string]$Exe, [string[]]$CmdArgs) {
    $prevErr = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $raw = & $Exe @CmdArgs 2>&1
        $code = $LASTEXITCODE
        if ($null -eq $code) { $code = 0 }
        [string[]]$lines = @($raw | ForEach-Object { $_.ToString() })
        return @{ Code = $code; Lines = $lines }
    } finally {
        $ErrorActionPreference = $prevErr
    }
}

function Write-Log([string]$Path, [string[]]$Lines) {
    [IO.File]::WriteAllLines($Path, [string[]]@($Lines), $Utf8Bom)
}

function Stop-Loi([string]$Buoc, [string]$LogFile) {
    Write-Host "KẾT QUẢ: LỖI ở bước $Buoc – log: $LogFile"
    exit 1
}

Push-Location $Root
try {
    # 1. Build C# (tùy chọn)
    if ($Build) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_build.log' -f $buocSo)
        if (-not (Test-Path $MsBuildExe)) {
            Write-Log $logFile @("Không tìm thấy MSBuild tại: $MsBuildExe")
            Write-Host "[LỖI] Build $Build (0 s)"
            Stop-Loi 'Build' $logFile
        }
        $targetArg = switch ($Build) {
            'MesWeb'    { '-t:MesWeb' }
            'Collector' { '-t:InjectionCollector' }
            'Ca2'       { '-t:MesWeb,InjectionCollector' }
        }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $res = Invoke-Lenh $MsBuildExe @("$Root\InjectionMES.sln", '-p:Configuration=Release', '-p:Platform=x86', '-v:m', '-nologo', $targetArg)
        $sw.Stop()
        Write-Log $logFile $res.Lines
        $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
        if ($res.Code -ne 0) {
            Write-Host "[LỖI] Build $Build ($sec s)"
            Stop-Loi 'Build' $logFile
        }
        Write-Host "[ĐẠT] Build $Build ($sec s)"
    }

    # 2. Luôn kiểm tra cú pháp app.js và sw.js
    foreach ($jsName in @('app.js', 'sw.js')) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_node_check_{1}.log' -f $buocSo, ($jsName -replace '\.js$', ''))
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $res = Invoke-Lenh 'node' @('--check', "$Root\src\MesWeb\wwwroot\$jsName")
        $sw.Stop()
        Write-Log $logFile $res.Lines
        $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
        if ($res.Code -ne 0) {
            Write-Host "[LỖI] node --check $jsName ($sec s)"
            Stop-Loi "node --check $jsName" $logFile
        }
        Write-Host "[ĐẠT] node --check $jsName ($sec s)"
    }

    # 2b. Gói có -Sql: chạy 99_SelfTest.sql trên MES_THU (ChaySqlThu.ps1 khóa cứng DB MES_THU, script tự ROLLBACK)
    if ($DaThuSql -and -not [string]::IsNullOrWhiteSpace($Sql)) { Write-Host '[BỎ QUA] SelfTest MES_THU (-DaThuSql: đã thử đạt trước)' }
    elseif (-not [string]::IsNullOrWhiteSpace($Sql)) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_selftest.log' -f $buocSo)
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $res = Invoke-Lenh 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$Root\CongCu\MayChuThu\ChaySqlThu.ps1", '-File', 'Database\99_SelfTest.sql')
        $sw.Stop()
        Write-Log $logFile $res.Lines
        $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
        $txt = $res.Lines -join "`n"
        $coDung = $txt -match 'TẤT CẢ ĐỀU ĐÚNG'
        $coSai = $txt -match '>>>'
        if ($res.Code -ne 0 -or -not $coDung -or $coSai) {
            Write-Host "[LỖI] SelfTest MES_THU ($sec s)"
            $sai = @($res.Lines | Where-Object { $_ -match '>>>' } | Select-Object -First 5)
            if ($sai.Count -eq 0) { $sai = @($res.Lines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last 5) }
            foreach ($t in $sai) { Write-Host "  $t" }
            Stop-Loi 'SelfTest' $logFile
        }
        Write-Host "[ĐẠT] SelfTest MES_THU ($sec s)"
    }

    # 3. Đồng bộ & bảo đảm máy chủ thử sẵn sàng khi có -Trang, -TatCa hoặc -KichBan
    $canMayChuThu = $TatCa -or (-not [string]::IsNullOrWhiteSpace($Trang)) -or (-not [string]::IsNullOrWhiteSpace($KichBan))
    if ($canMayChuThu) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_maychuthu.log' -f $buocSo)
        $mayChuPs1 = "$Root\CongCu\MayChuThu\MayChuThu.ps1"
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $allLines = New-Object System.Collections.Generic.List[string]

        $resDongBo = Invoke-Lenh 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $mayChuPs1, 'DongBo')
        $allLines.AddRange([string[]]$resDongBo.Lines)
        if ($resDongBo.Code -ne 0) {
            $sw.Stop()
            Write-Log $logFile $allLines.ToArray()
            Write-Host ("[LỖI] MayChuThu DongBo ({0} s)" -f [int][Math]::Round($sw.Elapsed.TotalSeconds))
            Stop-Loi 'MayChuThu' $logFile
        }

        # Kiểm tra TrangThai giống ChayKiemTra.bat (HTTP 200); nếu chưa chạy thì gọi Bat
        $resTT = Invoke-Lenh 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $mayChuPs1, 'TrangThai')
        $allLines.AddRange([string[]]$resTT.Lines)
        $isHttp200 = ($resTT.Code -eq 0) -and (($resTT.Lines -join "`n") -match 'HTTP 200')
        if (-not $isHttp200) {
            $resBat = Invoke-Lenh 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $mayChuPs1, 'Bat')
            $allLines.AddRange([string[]]$resBat.Lines)
            $batText = $resBat.Lines -join "`n"
            if ($resBat.Code -ne 0 -and ($batText -notmatch 'đang chạy|dang chay')) {
                $sw.Stop()
                Write-Log $logFile $allLines.ToArray()
                Write-Host ("[LỖI] MayChuThu Bat ({0} s)" -f [int][Math]::Round($sw.Elapsed.TotalSeconds))
                Stop-Loi 'MayChuThu' $logFile
            }
        }

        $sw.Stop()
        Write-Log $logFile $allLines.ToArray()
        $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
        Write-Host "[ĐẠT] MayChuThu DongBo ($sec s)"
    }

    # 4. Chạy từng kịch bản ThuTay.mjs
    if (-not [string]::IsNullOrWhiteSpace($KichBan)) {
        $anhDir = if ([string]::IsNullOrWhiteSpace($Anh)) { $logDir } else { $Anh }
        if (-not (Test-Path $anhDir)) { New-Item -ItemType Directory -Force -Path $anhDir | Out-Null }
        $dsKb = @($KichBan -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        foreach ($f in $dsKb) {
            $buocSo++
            $safeKb = ([IO.Path]::GetFileNameWithoutExtension($f) -replace '[^a-zA-Z0-9_-]', '_')
            $logFile = Join-Path $logDir ('{0:D2}_kichban_{1}.log' -f $buocSo, $safeKb)
            $kbPath = Join-Path $Root "CongCu\MayChuThu\KichBan\$f"
            if (-not (Test-Path $kbPath)) {
                Write-Log $logFile @("Không tìm thấy kịch bản: $kbPath")
                Write-Host "[LỖI] KichBan $f (0 s)"
                Write-Host "  Không tìm thấy kịch bản: $kbPath"
                Stop-Loi "KichBan $f" $logFile
            }
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            $res = Invoke-Lenh 'node' @("$Root\CongCu\MayChuThu\ThuTay.mjs", $kbPath, $anhDir)
            $sw.Stop()
            Write-Log $logFile $res.Lines
            $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)

            $hasBad = $false
            foreach ($line in $res.Lines) {
                if ($line -cmatch '(LỖI|KHONG DAT|KHÔNG ĐẠT|FAIL)' -or $line -match 'l[oỗ]i JS:\s*\[(?!\s*\])') {
                    $hasBad = $true
                    break
                }
            }

            if ($res.Code -ne 0 -or $hasBad) {
                Write-Host "[LỖI] KichBan $f ($sec s)"
                $tail = @($res.Lines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last 5)
                foreach ($t in $tail) { Write-Host "  $t" }
                Stop-Loi "KichBan $f" $logFile
            }
            Write-Host "[ĐẠT] KichBan $f ($sec s)"
        }
    }

    # 5. Kiểm tra giao diện KiemTra.mjs (-Trang hoặc -TatCa)
    if ($TatCa -or (-not [string]::IsNullOrWhiteSpace($Trang))) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_kiemtra.log' -f $buocSo)
        $ktArgs = @("$Root\CongCu\MayChuThu\KiemTra.mjs")
        if (-not $TatCa -and (-not [string]::IsNullOrWhiteSpace($Trang))) {
            $ktArgs += "--trang=$Trang"
        }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $res = Invoke-Lenh 'node' $ktArgs
        $sw.Stop()
        Write-Log $logFile $res.Lines
        $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
        $tongLine = $res.Lines | Where-Object { $_ -match '^TỔNG:' } | Select-Object -Last 1
        if ($res.Code -ne 0) {
            Write-Host "[LỖI] KiemTra ($sec s)"
            if ($tongLine) { Write-Host "  $tongLine" }
            Stop-Loi 'KiemTra' $logFile
        }
        if ($tongLine) {
            Write-Host "[ĐẠT] KiemTra ($sec s) – $tongLine"
        } else {
            Write-Host "[ĐẠT] KiemTra ($sec s)"
        }
    }

    # 6. Đóng gói (và cài nếu có -Cai)
    if (-not [string]::IsNullOrWhiteSpace($Ten)) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_donggoi.log' -f $buocSo)
        $dgArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$Root\CongCu\DongGoi.ps1", '-Ten', $Ten)
        if (-not [string]::IsNullOrWhiteSpace($LyDoFile)) { $dgArgs += @('-LyDoFile', $LyDoFile) }
        if ($Web)       { $dgArgs += '-Web' }
        if ($Js)        { $dgArgs += '-Js' }
        if ($Css)       { $dgArgs += '-Css' }
        if ($Hdsd)      { $dgArgs += '-Hdsd' }
        if ($Collector) { $dgArgs += '-Collector' }
        if (-not [string]::IsNullOrWhiteSpace($Sql)) { $dgArgs += @('-Sql', $Sql) }
        if ($Cai)       { $dgArgs += '-Cai' }

        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $res = Invoke-Lenh 'powershell' $dgArgs
        $sw.Stop()
        Write-Log $logFile $res.Lines
        $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
        if ($res.Code -ne 0) {
            Write-Host "[LỖI] DongGoi ($sec s)"
            $tail = @($res.Lines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last 5)
            foreach ($t in $tail) { Write-Host "  $t" }
            Stop-Loi 'DongGoi' $logFile
        }
        $goiLine = $res.Lines | Where-Object { $_ -match '^Gói:' } | Select-Object -First 1
        $daCaiLine = if ($Cai) { $res.Lines | Where-Object { $_ -match '^DA_CAI\.txt:' } | Select-Object -First 1 } else { $null }
        $info = @($goiLine, $daCaiLine) | Where-Object { $_ }
        $suffix = if ($info.Count) { ' – ' + ($info -join ' | ') } else { '' }
        Write-Host "[ĐẠT] DongGoi ($sec s)$suffix"
    }

    # 7. Kiểm tra dịch vụ + web sau -Cai
    if ($Cai -and ($Web -or $Js -or $Css -or $Hdsd -or $Collector)) {
        $buocSo++
        $logFile = Join-Path $logDir ('{0:D2}_dichvu.log' -f $buocSo)
        $dvLines = New-Object System.Collections.Generic.List[string]
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            if ($Web -or $Js -or $Css -or $Hdsd) {
                $svcWeb = Get-Service -Name 'MesWeb' -ErrorAction Stop
                $dvLines.Add("Service MesWeb: $($svcWeb.Status)")
                if ($svcWeb.Status -ne 'Running') {
                    throw "Dịch vụ MesWeb không ở trạng thái Running ($($svcWeb.Status))"
                }
                $resp = Invoke-WebRequest -Uri 'http://localhost:8080/' -UseBasicParsing -TimeoutSec 15
                $dvLines.Add("HTTP http://localhost:8080/: $($resp.StatusCode)")
                if ($resp.StatusCode -ne 200) {
                    throw "Web trả mã HTTP $($resp.StatusCode) (kỳ vọng 200)"
                }
            }
            if ($Collector) {
                $svcCol = Get-Service -Name 'MesCollector' -ErrorAction Stop
                $dvLines.Add("Service MesCollector: $($svcCol.Status)")
                if ($svcCol.Status -ne 'Running') {
                    throw "Dịch vụ MesCollector không ở trạng thái Running ($($svcCol.Status))"
                }
            }
            $sw.Stop()
            Write-Log $logFile $dvLines.ToArray()
            $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
            Write-Host "[ĐẠT] DichVu ($sec s)"
        } catch {
            $sw.Stop()
            $dvLines.Add("LỖI: $($_.Exception.Message)")
            Write-Log $logFile $dvLines.ToArray()
            $sec = [int][Math]::Round($sw.Elapsed.TotalSeconds)
            Write-Host "[LỖI] DichVu ($sec s) – $($_.Exception.Message)"
            Stop-Loi 'DichVu' $logFile
        }
    }

    $tongSw.Stop()
    Write-Host ("KẾT QUẢ: ĐẠT (tổng {0}) – log: {1}" -f (Format-ThoiGian $tongSw.Elapsed), $logDir)
    exit 0
} finally {
    Pop-Location
}
