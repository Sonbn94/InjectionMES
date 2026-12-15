<#
.SYNOPSIS
    Công cụ quản lý MÁY CHỦ THỬ của InjectionMES (chạy song song bản thật).

.DESCRIPTION
    Mục đích: Khởi chạy, dừng, đồng bộ file thực thi/cấu hình, phục hồi dữ liệu thử và kiểm tra
    trạng thái cho môi trường thử nghiệm độc lập của InjectionMES.

    Cách dùng:
        powershell -ExecutionPolicy Bypass -File CongCu\MayChuThu\MayChuThu.ps1 Bat|Tat|DongBo|LamMoiDuLieu|TrangThai

    CẢNH BÁO AN TOÀN:
        Công cụ này CHỈ thao tác trên cơ sở dữ liệu MES_THU, thư mục C:\InjectionMES\bin\ThuWeb,
        C:\InjectionMES\bin\ThuData và cổng HTTP 8099. Tuyệt đối KHÔNG đụng tới DB MES thật,
        thư mục C:\InjectionMES\Web hay các Windows Services production.
#>

param(
    [ValidateSet('Bat', 'Tat', 'DongBo', 'LamMoiDuLieu', 'TrangThai')]
    [string]$Lenh = 'TrangThai'
)

$ErrorActionPreference = 'Stop'

$Goc = 'C:\InjectionMES'
$Nguon = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)   # mã nguồn + bản build: thư mục repo chứa script (worktree agent-fix/* thử được bản của nó, 15/12/2026)
$Thu = "$Goc\bin\ThuWeb"
$ThuData = "$Goc\bin\ThuData"
$Port = 8099
$Url = "http://localhost:$Port/"
$Sql = '.\SQLEXPRESS01'
$Db = 'MES_THU'
$BakDir = 'D:\MES_Backup'
$ThuDbDir = 'D:\MES_THU_Data'
$TaiKhoan = 'claude_thu'
$FileTK = "$Thu\TAI_KHOAN_THU.txt"
$PidFile = "$Thu\mesweb_thu.pid"

function Invoke-SqlThu {
    param(
        [Parameter(Mandatory = $true)][string]$q,
        [string]$Database = 'master'
    )

    $prevErrAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & sqlcmd -S $Sql -E -C -b -d $Database -f 65001 -h -1 -W -Q $q 2>&1
    } finally {
        $ErrorActionPreference = $prevErrAction
    }
    if ($LASTEXITCODE -ne 0) {
        $msg = ($out | ForEach-Object { $_.ToString() }) -join ' '
        throw "Lỗi sqlcmd (mã thoát $LASTEXITCODE): $msg"
    }

    [string[]]$lines = @($out | ForEach-Object { $_.ToString() } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    return ,$lines
}

function Test-DbThu {
    $rows = Invoke-SqlThu "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name = N'MES_THU'"
    return ($rows.Count -gt 0 -and [int]$rows[0].Trim() -eq 1)
}

function Restore-DbThu {
    # 30/11/2026: lấy bản sao lưu TỨC THỜI COPY_ONLY của MES (chỉ đọc, không ảnh hưởng chuỗi sao lưu / tác vụ 02:00) để MES_THU
    # luôn khớp schema + dữ liệu bản thật (bản 02:00 có thể thiếu cột của gói cài trong ngày). Lỗi → dùng bản .bak mới nhất ở $BakDir.
    # 02/12/2026: chuyển dữ liệu MES_THU và file sao lưu tạm sang ổ D: ($ThuDbDir) để tránh đầy ổ C:.
    if (-not (Test-Path $ThuDbDir)) {
        New-Item -ItemType Directory -Path $ThuDbDir -Force | Out-Null
    }
    try {
        $prevErr = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $aclOut = & icacls $ThuDbDir /grant 'NT Service\MSSQL$SQLEXPRESS01:(OI)(CI)M' 2>&1
            if ($LASTEXITCODE -ne 0) {
                Write-Host ("Cảnh báo icacls cho $ThuDbDir (mã $LASTEXITCODE): " + (($aclOut | ForEach-Object { $_.ToString() }) -join ' ')) -ForegroundColor Yellow
            }
        } finally {
            $ErrorActionPreference = $prevErr
        }
    } catch {
        Write-Host ("Cảnh báo icacls cho ${ThuDbDir}: " + $_.Exception.Message) -ForegroundColor Yellow
    }

    $bak = $null
    $isTmpBak = $false
    $tmpBak = "$ThuDbDir\MES_THU_copy_tmp.bak"
    try {
        Invoke-SqlThu ("BACKUP DATABASE [MES] TO DISK = N'" + $tmpBak.Replace("'", "''") + "' WITH COPY_ONLY, INIT, FORMAT") | Out-Null
        $bak = New-Object PSObject -Property @{ FullName = $tmpBak; Name = 'MES (COPY_ONLY tức thời)' }
        $isTmpBak = $true
    } catch {
        Write-Host ("Không sao lưu tức thời được (" + $_.Exception.Message + ") – dùng bản .bak mới nhất.") -ForegroundColor Yellow
    }
    if ($null -eq $bak) {
        if (-not (Test-Path $BakDir)) { throw "Không tìm thấy thư mục backup: $BakDir" }
        $bak = Get-ChildItem -Path "$BakDir\MES_*.bak" -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($null -eq $bak) { throw "Không tìm thấy file backup nào khớp $BakDir\MES_*.bak" }
    }

    $dataDir = "$ThuDbDir\"

    if (Test-DbThu) {
        if ($Db -ceq 'MES_THU') {
            Invoke-SqlThu "ALTER DATABASE [MES_THU] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [MES_THU];" | Out-Null
        } else {
            throw "Từ chối xóa DB không phải MES_THU: $Db"
        }
    }

    $bakSql = $bak.FullName.Replace("'", "''")
    $mdfSql = ($dataDir + 'MES_THU.mdf').Replace("'", "''")
    $ldfSql = ($dataDir + 'MES_THU_log.ldf').Replace("'", "''")

    $sqlRestore = "RESTORE DATABASE [MES_THU] FROM DISK = N'$bakSql' WITH MOVE 'MES' TO N'$mdfSql', MOVE 'MES_log' TO N'$ldfSql', REPLACE, RECOVERY"
    Invoke-SqlThu $sqlRestore | Out-Null

    if ($isTmpBak) {
        try {
            Invoke-SqlThu ("EXEC master.sys.xp_delete_file 0, N'" + $tmpBak.Replace("'", "''") + "'") | Out-Null
        } catch {
            Write-Host ("Cảnh báo: không xóa được file sao lưu tạm ${tmpBak}: " + $_.Exception.Message) -ForegroundColor Yellow
        }
    }

    Write-Host "Đã phục hồi $Db từ file backup: $($bak.Name)"
}

function New-TaiKhoanThu {
    if (-not (Test-Path $Thu)) {
        New-Item -ItemType Directory -Path $Thu -Force | Out-Null
    }

    $chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $pwBytes = New-Object byte[] 16
        $rng.GetBytes($pwBytes)
        $mid = -join ($pwBytes | ForEach-Object { $chars[$_ % $chars.Length] })
        $pw = 'Thu' + $mid + '9a'

        $salt = New-Object byte[] 16
        $rng.GetBytes($salt)
    } finally {
        $rng.Dispose()
    }

    $pbkdf2 = New-Object System.Security.Cryptography.Rfc2898DeriveBytes($pw, $salt, 10000)
    try {
        $hash = $pbkdf2.GetBytes(32)
    } finally {
        $pbkdf2.Dispose()
    }

    $hashHex = '0x' + ([System.BitConverter]::ToString($hash) -replace '-', '')
    $saltHex = '0x' + ([System.BitConverter]::ToString($salt) -replace '-', '')

    $sqlTk = "SET NOCOUNT ON; IF DB_NAME() <> 'MES_THU' THROW 50000, 'Sai DB', 1; DELETE dbo.AppUser WHERE UserName = 'claude_thu'; INSERT INTO dbo.AppUser (UserName, FullName, Role, PasswordHash, Salt, Iterations, MustChangePassword, Active) VALUES ('claude_thu', N'Claude kiểm thử (chỉ MES_THU)', 'Admin', $hashHex, $saltHex, 10000, 0, 1);"
    Invoke-SqlThu $sqlTk $Db | Out-Null

    $lines = @(
        "Tài khoản thử – CHỈ có trong DB MES_THU (máy chủ thử http://localhost:8099). Tạo $(Get-Date -Format 'yyyy-MM-dd HH:mm').",
        "UserName=$TaiKhoan",
        "Password=$pw"
    )
    Set-Content -Path $FileTK -Value $lines -Encoding UTF8

    Write-Host "Đã tạo tài khoản thử $TaiKhoan (lưu thông tin tại $FileTK)."
}

function Test-TaiKhoanThu {
    if (-not (Test-Path $FileTK)) {
        return $false
    }

    try {
        if (-not (Test-DbThu)) {
            return $false
        }
        $rows = Invoke-SqlThu "SET NOCOUNT ON; SELECT COUNT(*) FROM dbo.AppUser WHERE UserName='claude_thu' AND Active=1" $Db
        return ($rows.Count -gt 0 -and [int]$rows[0].Trim() -eq 1)
    } catch {
        return $false
    }
}

function Sync-WebThu {
    foreach ($dir in @($Thu, "$ThuData\Anh", "$ThuData\BaoCao")) {
        if (-not (Test-Path $dir)) {
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
        }
    }

    $relExe = "$Nguon\bin\Release\Web\MesWeb.exe"
    $prodExe = "$Goc\Web\MesWeb.exe"
    $hasRel = Test-Path $relExe
    $hasProd = (Test-Path $prodExe) -and ($Nguon -eq $Goc)   # worktree: chỉ dùng bản build của worktree

    if ($hasRel -and $hasProd) {
        $relInfo = Get-Item $relExe
        $prodInfo = Get-Item $prodExe
        if ($relInfo.LastWriteTime -ge $prodInfo.LastWriteTime) {
            $srcExe = $relExe
        } else {
            $srcExe = $prodExe
        }
    } elseif ($hasRel) {
        $srcExe = $relExe
    } elseif ($hasProd) {
        $srcExe = $prodExe
    } else {
        throw "Không tìm thấy MesWeb.exe nguồn ở $relExe hoặc $prodExe"
    }

    # E5.6 (03/12/2026): cảnh báo nếu mã nguồn MesWeb (.cs) mới hơn exe được chọn → quên build, máy chủ thử sẽ chạy bản cũ
    $srcExeTime = (Get-Item $srcExe).LastWriteTime
    $csMoi = @(Get-ChildItem "$Nguon\src\MesWeb" -Filter *.cs -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' -and $_.LastWriteTime -gt $srcExeTime })
    if ($csMoi.Count -gt 0) {
        Write-Host "CẢNH BÁO: có $($csMoi.Count) file src\MesWeb\*.cs mới hơn $srcExe (ví dụ $($csMoi[0].Name)) – chưa build MSBuild nên máy chủ thử sẽ chạy MesWeb.exe CŨ. Build trước (ChuTrinh.ps1 -Build MesWeb)." -ForegroundColor Yellow
    }

    $dstExe = "$Thu\MesWeb.exe"
    if ((Test-Path $dstExe) -and (Get-FileHash $srcExe).Hash -eq (Get-FileHash $dstExe).Hash) {
        Write-Host "MesWeb.exe không đổi (nguồn: $srcExe)"
    } else {
        Write-Host "Đang đồng bộ MesWeb.exe từ: $srcExe"
        Copy-Item -Path $srcExe -Destination $dstExe -Force
    }

    $dstWww = "$Thu\wwwroot"
    if (Test-Path $dstWww) {
        Remove-Item -Path $dstWww -Recurse -Force
    }
    Copy-Item -Path "$Nguon\src\MesWeb\wwwroot" -Destination $dstWww -Recurse -Force

    $cfgSrc = "$Goc\Web\MesWeb.exe.config"
    if (-not (Test-Path $cfgSrc)) {
        throw "Không tìm thấy file cấu hình nguồn: $cfgSrc"
    }
    $cfg = [IO.File]::ReadAllText($cfgSrc, [System.Text.Encoding]::UTF8)

    $cfg = [regex]::Replace($cfg, 'key="UrlPrefix" value="[^"]*"', 'key="UrlPrefix" value="http://localhost:8099/"')
    $cfg = [regex]::Replace($cfg, 'key="PhotoDir" value="[^"]*"', 'key="PhotoDir" value="C:\InjectionMES\bin\ThuData\Anh"')
    $cfg = [regex]::Replace($cfg, 'key="ShotReportDir" value="[^"]*"', 'key="ShotReportDir" value="C:\InjectionMES\bin\ThuData\BaoCao"')
    $cfg = [regex]::Replace($cfg, 'Initial Catalog=MES;', 'Initial Catalog=MES_THU;')
    $cfg = [regex]::Replace($cfg, 'Application Name=MesWeb;', 'Application Name=MesWebThu;')

    if (-not ($cfg.Contains('Initial Catalog=MES_THU;') -and $cfg.Contains('localhost:8099'))) {
        throw 'Cấu hình sau thay thế không hợp lệ (phải chứa Initial Catalog=MES_THU; và localhost:8099).'
    }

    [IO.File]::WriteAllText("$Thu\MesWeb.exe.config", $cfg, (New-Object System.Text.UTF8Encoding $true))
}

function Get-ProcThu {
    $expectedPath = "$Thu\MesWeb.exe"

    if (Test-Path $PidFile) {
        $rawPid = (Get-Content -Path $PidFile -ErrorAction SilentlyContinue | Select-Object -First 1)
        $procId = 0
        if ($null -ne $rawPid -and [int]::TryParse($rawPid.Trim(), [ref]$procId)) {
            $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
            if ($null -ne $p -and $p.Path -eq $expectedPath) {
                return $p
            }
        }
    }

    $fallback = Get-Process MesWeb -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $expectedPath } | Select-Object -First 1
    if ($null -ne $fallback) {
        return $fallback
    }

    return $null
}

function Stop-WebThu {
    $expectedPath = "$Thu\MesWeb.exe"
    $p = Get-ProcThu
    if ($null -ne $p) {
        if ($p.Path -ne $expectedPath) {
            throw "Từ chối dừng process không phải máy chủ thử: $($p.Path)"
        }
        Stop-Process -Id $p.Id -Force
        Wait-Process -Id $p.Id -Timeout 10 -ErrorAction SilentlyContinue
    }

    if (Test-Path $PidFile) {
        Remove-Item -Path $PidFile -Force -ErrorAction SilentlyContinue
    }
}

function Start-WebThu {
    Stop-WebThu

    if (-not (Test-DbThu)) {
        Restore-DbThu
    }

    Sync-WebThu

    if (-not (Test-TaiKhoanThu)) {
        New-TaiKhoanThu
    }

    $p = Start-Process -FilePath "$Thu\MesWeb.exe" -ArgumentList '/console', '/nojobs' -WorkingDirectory $Thu -WindowStyle Hidden -PassThru
    Set-Content -Path $PidFile -Value $p.Id -Encoding ASCII

    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        if ($p.HasExited) {
            throw "MesWeb thử đã thoát sớm với mã $($p.ExitCode)."
        }

        try {
            $resp = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 3
            if ($resp.StatusCode -eq 200) {
                $ready = $true
                break
            }
        } catch {
            # Chưa sẵn sàng, tiếp tục chờ
        }

        Start-Sleep -Seconds 1
    }

    if (-not $ready) {
        throw "Hết thời gian chờ (30 giây) máy chủ thử phản hồi tại $Url"
    }

    Write-Host "Máy chủ thử đang chạy: http://localhost:8099/ (PID $($p.Id))"
}

function Reset-DuLieuThu {
    Stop-WebThu
    Restore-DbThu
    New-TaiKhoanThu
    Write-Host 'Đã làm mới dữ liệu MES_THU. Chạy lại: MayChuThu.ps1 Bat'
}

function Show-TrangThaiThu {
    $dbCo = if (Test-DbThu) { 'có' } else { 'không' }
    $tkCo = if (Test-TaiKhoanThu) { 'có' } else { 'không' }

    $p = Get-ProcThu
    $procText = if ($null -ne $p) { "PID $($p.Id)" } else { 'đang tắt' }

    $urlText = 'không trả lời'
    try {
        $resp = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 3
        $urlText = "HTTP $($resp.StatusCode)"
    } catch {
        $urlText = 'không trả lời'
    }

    Write-Host "DB MES_THU: $dbCo"
    Write-Host "Tài khoản thử ($TaiKhoan): $tkCo"
    Write-Host "Process thử: $procText"
    Write-Host "URL ($Url): $urlText"
}

try {
    switch ($Lenh) {
        'Bat'          { Start-WebThu }
        'Tat'          { Stop-WebThu }
        'DongBo'       { if ($null -ne (Get-ProcThu)) { Start-WebThu } else { Sync-WebThu } }   # đang chạy: tắt → đồng bộ → bật lại (exe bị khoá khi chạy)
        'LamMoiDuLieu' { Reset-DuLieuThu }
        'TrangThai'    { Show-TrangThaiThu }
    }
    exit 0
} catch {
    Write-Host ('LỖI: ' + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
