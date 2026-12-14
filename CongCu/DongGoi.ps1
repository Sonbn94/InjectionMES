# InjectionMES – Đóng gói cập nhật (và cài nếu có -Cai)  (01/12/2026)
# Ví dụ:
#   powershell -NoProfile -File CongCu\DongGoi.ps1 -Ten po_tuan -Web -Js -Css -Hdsd -Sql 60_PoTuan.sql -LyDo "Ngày...`r`nLý do: ...`r`nThay đổi: ..." -Cai
# Quy ước gói: CapNhat\<yyyy-MM-dd><chữ>_<ten>\ – chữ cái a..z tự chọn, KHÔNG trùng gói đã có trong ngày (kể cả gói của phiên khác).
#   -Web  : Web\MesWeb.exe từ bin\Release\Web\MesWeb.exe (build MSBuild Release|x86 trước)
#   -Js/-Css/-Hdsd : Web\wwwroot\app.js / app.css / huongdan.html từ src\MesWeb\wwwroot
#   -Shell : Web\wwwroot\sw.js, index.html, manifest.webmanifest, tabler-icons.json, jsQR.js (khung PWA). Khi gói có app.js/app.css/sw.js/index.html,
#            chuỗi __VER__ trong BẢN COPY sw.js + index.html được thay bằng 8 ký tự đầu SHA-256 của app.js+app.css (file nguồn giữ nguyên __VER__).
#            Đổi app.js/app.css thì nên đi kèm -Shell để index.html + tên cache đổi mã theo.
#   -Collector : Collector\MesCollector.exe (DỪNG dịch vụ MesCollector khi cài → phải hỏi anh Sơn trước)
#   -Sql  : tên file trong Database\ (nhiều file cách nhau dấu phẩy) → gói có SQL: phải được anh Sơn duyệt trước khi -Cai
#   -LyDo : nội dung LyDo.txt (ghi UTF-8 có BOM)
#   -Cai  : chạy Scripts\CapNhatTatCa.ps1 nogit (không treo ở "Press any key"), in dòng kết quả
param(
    [Parameter(Mandatory = $true)][string]$Ten,
    [string]$LyDo = '', [string]$LyDoFile = '',   # gọi từ Bash: viết LyDo ra file UTF-8 rồi -LyDoFile (bash làm hỏng `r`n)
    [switch]$Web, [switch]$Js, [switch]$Css, [switch]$Hdsd, [switch]$Shell, [switch]$Collector,
    [string]$Sql = '',
    [switch]$Cai
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8   # đọc đúng tiếng Việt từ script con (PS 5.1)
$Root = Split-Path -Parent $PSScriptRoot
if ($Ten -notmatch '^[a-z0-9_]+$') { throw "Tên gói chỉ dùng a-z, 0-9, _ (không dấu): $Ten" }
if (-not ($Web -or $Js -or $Css -or $Hdsd -or $Shell -or $Collector -or $Sql)) { throw 'Chưa chọn file nào cho gói.' }

# 1. Chọn chữ cái chưa dùng trong ngày
$day = Get-Date -Format 'yyyy-MM-dd'
$used = @(Get-ChildItem "$Root\CapNhat" -Directory -ErrorAction SilentlyContinue | ForEach-Object { if ($_.Name -cmatch "^$day([a-z])_") { [int][char]$Matches[1] } })
$next = if ($used.Count) { [int](($used | Measure-Object -Maximum).Maximum) + 1 } else { 97 }   # chữ lớn nhất + 1 (đúng thứ tự cài)
if ($next -gt 122) { throw "Hết chữ cái a..z cho ngày $day" }
$name = "$day$([char][int]$next)" + "_$Ten"
$final = "$Root\CapNhat\$name"
if (Test-Path $final) { throw "Đã có gói $name (phiên khác vừa tạo?) – chạy lại." }
# Dựng gói ở _donggoi_tmp rồi mới chuyển vào CapNhat → phiên khác chạy CAP_NHAT giữa chừng không cài gói dở dang
$tmpRoot = "$Root\_donggoi_tmp"
$pkg = Join-Path $tmpRoot $name
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
try {
    New-Item -ItemType Directory -Force -Path $pkg | Out-Null

    function Copy-ToPkg($src, $rel) {
        if (-not (Test-Path $src)) { throw "Không thấy file nguồn: $src" }
        $dst = Join-Path $pkg $rel
        New-Item -ItemType Directory -Force -Path (Split-Path $dst) | Out-Null
        Copy-Item $src $dst -Force
        "  + $rel"
    }

    "Gói: $name"
    if ($Web)       { Copy-ToPkg "$Root\bin\Release\Web\MesWeb.exe" 'Web\MesWeb.exe' }
    if ($Js) {
        Copy-ToPkg "$Root\src\MesWeb\wwwroot\app.js" 'Web\wwwroot\app.js'
        if (Test-Path "$Root\src\MesWeb\wwwroot\js") {
            Get-ChildItem "$Root\src\MesWeb\wwwroot\js\*.js" | Sort-Object Name | ForEach-Object { Copy-ToPkg $_.FullName "Web\wwwroot\js\$($_.Name)" }
        }
    }
    if ($Css)       { Copy-ToPkg "$Root\src\MesWeb\wwwroot\app.css" 'Web\wwwroot\app.css' }
    if ($Hdsd) {
        Copy-ToPkg "$Root\src\MesWeb\wwwroot\huongdan.html" 'Web\wwwroot\huongdan.html'
        if (Test-Path "$Root\src\MesWeb\wwwroot\huongdan-img") {
            Get-ChildItem "$Root\src\MesWeb\wwwroot\huongdan-img" -File | Sort-Object Name | ForEach-Object { Copy-ToPkg $_.FullName "Web\wwwroot\huongdan-img\$($_.Name)" }
        }
    }
    if ($Shell) {
        foreach ($f in 'sw.js', 'index.html', 'manifest.webmanifest', 'tabler-icons.json', 'jsQR.js', 'favicon.ico', 'icon-192.png', 'icon-512.png', 'icon-maskable-512.png', 'apple-touch-icon.png') { Copy-ToPkg "$Root\src\MesWeb\wwwroot\$f" "Web\wwwroot\$f" }
    }
    if ($Js -or $Css -or $Shell) {
        # E1.4: mã phiên bản giao diện = SHA-256 ngắn của app.js + app.css (nguồn) → thay __VER__ trong bản copy của gói
        $sha = [Security.Cryptography.SHA256]::Create()
        $bytes = [IO.File]::ReadAllBytes("$Root\src\MesWeb\wwwroot\app.js") + [IO.File]::ReadAllBytes("$Root\src\MesWeb\wwwroot\app.css")
        if (Test-Path "$Root\src\MesWeb\wwwroot\js") {
            Get-ChildItem "$Root\src\MesWeb\wwwroot\js\*.js" | Sort-Object Name | ForEach-Object { $bytes += [IO.File]::ReadAllBytes($_.FullName) }
        }
        $ver = (($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) -join '').Substring(0, 8)
        $nSub = 0
        foreach ($f in 'sw.js', 'index.html') {
            $pf = Join-Path $pkg "Web\wwwroot\$f"
            if (Test-Path $pf) {
                $txt = [IO.File]::ReadAllText($pf, [Text.Encoding]::UTF8)
                [IO.File]::WriteAllText($pf, $txt.Replace('__VER__', $ver), (New-Object Text.UTF8Encoding $false))
                $nSub++
            }
        }
        if ($nSub) { "  mã phiên bản giao diện: $ver ($nSub file)" }
        elseif ($Js -or $Css) { "  CẢNH BÁO: gói có app.js/app.css nhưng không có -Shell → index.html/sw.js trên máy chủ giữ mã ?v cũ (vẫn chạy đúng: máy chủ no-cache, SW network-first)." }
    }
    if ($Collector) { Copy-ToPkg "$Root\bin\Release\Collector\MesCollector.exe" 'Collector\MesCollector.exe' }
    foreach ($s in ($Sql -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
        $src = "$Root\Database\$s"
        if (-not (Test-Path $src)) { throw "Không thấy file SQL: $src" }
        $b = [IO.File]::ReadAllBytes($src)
        if ($b.Length -ge 6 -and $b[3] -eq 0xEF -and $b[4] -eq 0xBB -and $b[5] -eq 0xBF) { throw "$s có BOM KÉP (Hydrogen hay gây) – sửa file gốc trước khi đóng gói." }
        if (-not ($b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF)) { throw "$s thiếu BOM UTF-8." }
        Copy-ToPkg $src "Database\$s"
    }
    if ($LyDoFile) { $LyDo = [IO.File]::ReadAllText($LyDoFile, [Text.Encoding]::UTF8).TrimStart([char]0xFEFF) }
    if (-not $LyDo.Trim()) { throw 'Thiếu -LyDo hoặc -LyDoFile.' }
    [IO.File]::WriteAllText("$pkg\LyDo.txt", $LyDo.Trim() + "`r`n", (New-Object Text.UTF8Encoding $true))
    "  + LyDo.txt"
    if ($Cai) {
        # CapNhatTatCa cài MỌI gói chưa có DA_CAI.txt → không cài khi còn gói khác đang chờ (có thể của phiên khác, chưa được duyệt)
        $pending = @(Get-ChildItem "$Root\CapNhat" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne $name -and -not (Test-Path (Join-Path $_.FullName 'DA_CAI.txt')) -and (Get-ChildItem $_.FullName -Recurse -File | Measure-Object).Count -gt 0 })
        if ($pending.Count) {
            "KHÔNG CÀI: còn gói khác chưa cài: " + (($pending | ForEach-Object Name) -join ', ') + " – hỏi phiên / anh Sơn trước."
            exit 1
        }
    }
    if (Test-Path $final) { throw "Đã có gói $name" }
    if (-not (Test-Path "$Root\CapNhat")) { New-Item -ItemType Directory -Force -Path "$Root\CapNhat" | Out-Null }
    [IO.Directory]::Move($pkg, $final)
    $pkg = $final
} finally {
    if ($pkg -and $pkg -ne $final -and (Test-Path $pkg)) { Remove-Item $pkg -Recurse -Force }
    if ((Test-Path $tmpRoot) -and @(Get-ChildItem $tmpRoot -Force).Count -eq 0) { Remove-Item $tmpRoot -Force }
}

if (-not $Cai) { "Chưa cài (thêm -Cai để cài)."; exit 0 }

# 2. Cài: gọi thẳng script cài (không qua CAP_NHAT.bat → không treo ở pause). Cần quyền admin.
$ErrorActionPreference = 'Continue'
$out = & powershell -NoProfile -ExecutionPolicy Bypass -File "$Root\Scripts\CapNhatTatCa.ps1" nogit 2>&1 | Out-String
$exitCode = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
$out -split "`r?`n" | Where-Object { $_ -match 'THÀNH CÔNG|LỖI|Lỗi|Sao lưu|Chạy .*\.sql|Quay lại' } | ForEach-Object { $_.TrimEnd() }
$daCaiPath = "$pkg\DA_CAI.txt"
$daCaiOk = $false
if (($exitCode -eq 0) -and (Test-Path $daCaiPath) -and ((Get-Item $daCaiPath).Length -gt 0)) {
    $daCaiNoiDung = Get-Content $daCaiPath -Raw -Encoding UTF8
    $daCaiOk = (-not [string]::IsNullOrEmpty($daCaiNoiDung)) -and ($daCaiNoiDung -notmatch 'CÓ LỖI')
}
if ($daCaiOk) { "DA_CAI.txt: có – gói $name đã cài." } else { "CÀI LỖI – đọc $Root\KetQua\CapNhat_ketqua.txt"; exit 1 }
