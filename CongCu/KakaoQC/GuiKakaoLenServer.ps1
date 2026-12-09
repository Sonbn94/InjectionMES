# GuiKakaoLenServer.ps1 - Xuat chat KakaoTalk phong QC va day len server MES qua HTTPS

param(
    [string]$ServerUrl = "https://MES-SERVER:8443",
    [string]$KeyFile   = "$PSScriptRoot\khoa_tai_len.txt",
    [string]$RoomName  = "INJECTION & QC TEAM",
    [string]$OutDir    = "E:\KakaoQC\_kakao_export",
    [string]$File      = "",
    [int]$IdleMin      = 5,
    [int]$RetryMin     = 10,
    [string]$Deadline  = "10:00"
)

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class IdleW32 {
    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO {
        public uint cbSize;
        public uint dwTime;
    }
    [DllImport("user32.dll")]
    public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
}
"@

function Get-IdleMinutes {
    $lii = New-Object IdleW32+LASTINPUTINFO
    $lii.cbSize = [uint32][System.Runtime.InteropServices.Marshal]::SizeOf($lii)
    if (-not [IdleW32]::GetLastInputInfo([ref]$lii)) { return [double]$IdleMin }
    $tick = [uint32]([Environment]::TickCount -band 0xFFFFFFFFL)
    $diff = [uint32](([int64]$tick - [int64]$lii.dwTime) -band 0xFFFFFFFFL)
    return ([double]$diff / 60000.0)
}

$ErrorActionPreference = "Stop"
$logPath = Join-Path $PSScriptRoot "run.log"
$oldLog  = Join-Path $PSScriptRoot "run.old.log"

function Write-Log([string]$msg) {
    try {
        if (Test-Path -LiteralPath $logPath) {
            if ((Get-Item -LiteralPath $logPath).Length -gt 1048576) {
                if (Test-Path -LiteralPath $oldLog) { Remove-Item -LiteralPath $oldLog -Force -ErrorAction SilentlyContinue }
                Rename-Item -LiteralPath $logPath -NewName "run.old.log" -Force -ErrorAction SilentlyContinue
            }
        }
        $line = "[{0}] {1}" -f (Get-Date -Format "yyyy-MM-dd HH:mm:ss"), $msg
        Add-Content -LiteralPath $logPath -Value $line -Encoding UTF8
    } catch {}
}

# B1: Xuat file log chat hoac dung file chi dinh san
$targetFile = ""
if ([string]::IsNullOrWhiteSpace($File)) {
    $deadlineDt = (Get-Date).Date
    try { $deadlineDt = $deadlineDt.Add([TimeSpan]::Parse($Deadline)) } catch { $deadlineDt = $deadlineDt.AddHours(10) }
    while ($true) {
        $idle = Get-IdleMinutes
        $idleFloor = [int][math]::Floor($idle)
        if ($idle -ge $IdleMin) {
            Write-Log ("May ranh {0} phut - bat dau xuat." -f $idleFloor)
            break
        }
        if ((Get-Date) -ge $deadlineDt) {
            Write-Log ("Qua han {0} - xuat du nguoi dung dang dung may." -f $Deadline)
            break
        }
        Write-Log ("Nguoi dung dang dung may (ranh {0} phut) - thu lai sau {1} phut." -f $idleFloor, $RetryMin)
        Start-Sleep -Seconds ($RetryMin * 60)
    }

    $global:LASTEXITCODE = 0
    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        $outLines = @(& powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\kakao_export.ps1" -RoomName $RoomName -OutDir $OutDir 2>&1)
        $expCode = $LASTEXITCODE
    } catch {
        Write-Log ("Loi chay kakao_export.ps1: {0}" -f $_.Exception.Message)
        exit 5
    } finally {
        $ErrorActionPreference = $prevEap
    }
    foreach ($item in $outLines) {
        $isErr = $item -is [System.Management.Automation.ErrorRecord]
        $line = $(if ($isErr) { $item.Exception.Message } else { [string]$item })
        $line = ([string]$line).Trim()
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if (-not $isErr -and (Test-Path -LiteralPath $line -PathType Leaf)) {
            $targetFile = $line
        } else {
            Write-Log ("kakao_export: {0}" -f $line)
        }
    }
    if ($expCode -ne 0) {
        Write-Log ("Loi xuat chat KakaoTalk (exit {0})." -f $expCode)
        exit $expCode
    }
} else {
    $targetFile = $File.Trim()
}

if ([string]::IsNullOrWhiteSpace($targetFile) -or -not (Test-Path -LiteralPath $targetFile -PathType Leaf)) {
    Write-Log ("Khong tim thay file log de gui: {0}" -f $targetFile)
    exit 5
}

# B2: Doc khoa tai len
if (-not (Test-Path -LiteralPath $KeyFile -PathType Leaf)) {
    Write-Log ("Chưa có file khóa ({0})." -f $KeyFile)
    exit 10
}
$key = (Get-Content -LiteralPath $KeyFile -Raw -Encoding UTF8).Trim()
if ([string]::IsNullOrWhiteSpace($key)) {
    Write-Log "Chưa có file khóa (file khóa rỗng)."
    exit 10
}

# B3: Day file len MesWeb (thu lai toi da 3 lan, cach nhau 60 giay)
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$fileName = [System.IO.Path]::GetFileName($targetFile)
$fileSize = (Get-Item -LiteralPath $targetFile).Length
$uri = "{0}/api/qc-kakao/upload?name={1}" -f $ServerUrl.TrimEnd('/'), [Uri]::EscapeDataString($fileName)
$headers = @{ "X-MES" = "1"; "X-Upload-Key" = $key }

for ($attempt = 1; $attempt -le 3; $attempt++) {
    try {
        $resp = Invoke-WebRequest -Method Post -Uri $uri -InFile $targetFile -ContentType "text/plain; charset=utf-8" -Headers $headers -UseBasicParsing -TimeoutSec 300
        Write-Log ("Gui thanh cong {0} ({1:N0} bytes) - HTTP {2}." -f $fileName, $fileSize, $resp.StatusCode)
        exit 0
    } catch {
        $statusCode = 0
        $respBody = ""
        if ($_.Exception -is [System.Net.WebException] -and $null -ne $_.Exception.Response) {
            $httpResp = $_.Exception.Response -as [System.Net.HttpWebResponse]
            if ($null -ne $httpResp) { $statusCode = [int]$httpResp.StatusCode }
            try {
                $sr = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream(), [System.Text.Encoding]::UTF8)
                $respBody = $sr.ReadToEnd().Trim()
                $sr.Dispose()
            } catch {}
        }
        if ($statusCode -ge 400 -and $statusCode -lt 500) {
            $msg = if ([string]::IsNullOrWhiteSpace($respBody)) { $_.Exception.Message } else { $respBody }
            Write-Log ("Server tu choi ({0}) - HTTP {1}: {2}" -f $fileName, $statusCode, $msg)
            exit 12
        }
        $errDetail = $_.Exception.ToString()
        $isCertErr = $false
        if ($_.Exception -is [System.Net.WebException] -and $_.Exception.Status -eq [System.Net.WebExceptionStatus]::TrustFailure) {
            $isCertErr = $true
        } elseif ($errDetail -match "TrustFailure|AuthenticationException|certificate|SSL/TLS") {
            $isCertErr = $true
        }
        if ($isCertErr) {
            Write-Log ("Lan {0}/3 loi chung chi HTTPS: {1}. Goi y: Cài chứng chỉ InjectionMES Local CA vào Trusted Root của laptop." -f $attempt, $_.Exception.Message)
        } elseif ($statusCode -ge 500) {
            $msg = if ([string]::IsNullOrWhiteSpace($respBody)) { $_.Exception.Message } else { $respBody }
            Write-Log ("Lan {0}/3 loi server HTTP {1} ({2}): {3}" -f $attempt, $statusCode, $fileName, $msg)
        } else {
            Write-Log ("Lan {0}/3 gui that bai ({1}): {2}" -f $attempt, $fileName, $_.Exception.Message)
        }
        if ($attempt -lt 3) { Start-Sleep -Seconds 60 }
    }
}

Write-Log ("Het 3 lan thu gui {0}, dung voi ma 11." -f $fileName)
exit 11
