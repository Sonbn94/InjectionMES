#Requires -RunAsAdministrator
# Hoàn tác phần Web về bản sao lưu gần nhất của 1 gói đã cài (C:\InjectionMES\Backup\<Goi>_*).
# Lưu ý: file MỚI do gói thêm vào không bị xóa vì thư mục sao lưu chỉ chứa các file cũ bị ghi đè.
param(
    [Parameter(Mandatory = $true)][string]$Goi,
    [switch]$ThuKhongChep
)

$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Root = 'C:\InjectionMES'
$Out  = "$Root\KetQua\QuayLai_ketqua.txt"
New-Item "$Root\KetQua" -ItemType Directory -Force | Out-Null
Set-Content $Out "QUAY LẠI GÓI – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }

$baks = Get-ChildItem "$Root\Backup" -Directory -Filter "${Goi}_*" -ErrorAction SilentlyContinue | Sort-Object Name
if (-not $baks) {
    W "KẾT QUẢ: LỖI – Không tìm thấy thư mục sao lưu khớp $Root\Backup\${Goi}_*"
    exit 2
}
$Bak = @($baks)[-1].FullName
$BakWeb = Join-Path $Bak 'Web'
if (-not (Test-Path $BakWeb)) {
    W "KẾT QUẢ: LỖI – Không có thư mục con Web trong $Bak"
    exit 2
}

$files = @(Get-ChildItem $BakWeb -Recurse -File -ErrorAction SilentlyContinue)
W "Gói: $Goi"
W "Bản sao lưu: $Bak"

if ($ThuKhongChep) {
    W 'Chế độ thử (-ThuKhongChep) – danh sách file sẽ hoàn tác:'
    foreach ($f in $files) {
        W ('   ' + $f.FullName.Substring($BakWeb.Length + 1))
    }
    W 'KẾT QUẢ: ĐẠT'
    exit 0
}

# Dừng MesWeb, chép trả về Web\ và bin\Release\Web\, rồi khởi động lại
Stop-Service MesWeb -Force -ErrorAction SilentlyContinue
try { (Get-Service MesWeb -ErrorAction Stop).WaitForStatus('Stopped', '00:00:40') } catch { W "   [CẢNH BÁO] MesWeb chưa dừng hẳn: $($_.Exception.Message)" }
Start-Sleep 2

$err = $null
foreach ($f in $files) {
    $rel = $f.FullName.Substring($BakWeb.Length + 1)
    $t1 = Join-Path "$Root\Web" $rel
    $t2 = Join-Path "$Root\bin\Release\Web" $rel
    try {
        New-Item (Split-Path $t1) -ItemType Directory -Force | Out-Null
        Copy-Item $f.FullName $t1 -Force -ErrorAction Stop
        New-Item (Split-Path $t2) -ItemType Directory -Force | Out-Null
        Copy-Item $f.FullName $t2 -Force -ErrorAction Stop
        W "   + $rel"
    } catch {
        $err = "$rel : $($_.Exception.Message)"
        W "   [LỖI] Chép không được $err"
        break
    }
}

Start-Service MesWeb -ErrorAction SilentlyContinue
Start-Sleep 4
$st = (Get-Service MesWeb -ErrorAction SilentlyContinue).Status
W "   Dịch vụ MesWeb: $st"
$ok = (-not $err) -and ($st -eq 'Running')
$lyDo = if ($err) { $err } elseif ($st -ne 'Running') { "Dịch vụ MesWeb trạng thái $st" } else { '' }

# Kiểm tra HTTP từ UrlPrefix trong MesWeb.exe.config (bỏ qua nếu lỗi đọc config hoặc không có http://)
if ($ok) {
    $testUrl = $null
    $cfgPath = "$Root\Web\MesWeb.exe.config"
    try {
        if (-not (Test-Path $cfgPath)) { throw "Không thấy $cfgPath" }
        [xml]$xml = Get-Content $cfgPath -Raw -Encoding UTF8
        $node = $xml.configuration.appSettings.add | Where-Object { $_.key -eq 'UrlPrefix' } | Select-Object -First 1
        $rawPrefix = if ($node) { $node.value } else { '' }
        $httpUrl = ($rawPrefix -split '[;,]' | ForEach-Object { $_.Trim() } | Where-Object { $_ -like 'http://*' } | Select-Object -First 1)
        if ($httpUrl) {
            $testUrl = $httpUrl -replace '^(http://)[+*](?=[:/]|$)', '$1localhost'
        } else {
            W '   [BỎ QUA HTTP] Không có tiền tố http:// trong UrlPrefix.'
        }
    } catch {
        W "   [BỎ QUA HTTP] Lỗi đọc cấu hình: $($_.Exception.Message)"
    }

    if ($testUrl) {
        try {
            $resp = Invoke-WebRequest -Uri $testUrl -UseBasicParsing -TimeoutSec 15 -ErrorAction Stop
            if ($resp.StatusCode -eq 200) {
                W "   [HTTP ĐẠT] $testUrl -> 200"
            } else {
                $ok = $false
                $lyDo = "HTTP $testUrl trả mã $($resp.StatusCode)"
                W "   [LỖI HTTP] $lyDo"
            }
        } catch {
            $ok = $false
            $lyDo = "HTTP $testUrl : $($_.Exception.Message)"
            W "   [LỖI HTTP] $lyDo"
        }
    }
}

$pkgDir = "$Root\CapNhat\$Goi"
if (Test-Path $pkgDir) {
    $tt = if ($ok) { 'ĐẠT' } else { 'LỖI' }
    Set-Content "$pkgDir\DA_HOAN_TAC.txt" "Đã hoàn tác $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – từ $Bak – $tt" -Encoding UTF8
}

if ($ok) {
    W 'KẾT QUẢ: ĐẠT'
    exit 0
} else {
    W "KẾT QUẢ: LỖI – $lyDo"
    exit 1
}
