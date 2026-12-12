#Requires -RunAsAdministrator
# CẬP NHẬT TỰ ĐỘNG InjectionMES – cài gói mới nhất trong C:\InjectionMES\CapNhat\<tên gói>\ chưa có DA_CAI.txt
# Gói có thể chứa: LyDo.txt (lý do), Database\*.sql (chạy theo thứ tự tên), Web\ (chép vào C:\InjectionMES\Web),
#                  Collector\ (chép vào C:\InjectionMES\Collector), Grafana\ (chép vào C:\InjectionMES\Grafana + khởi động lại Grafana),
#                  KiemTra.sql (truy vấn kiểm tra sau khi cài).
# Trước khi chép: sao lưu file cũ vào C:\InjectionMES\Backup\<tên gói>_<giờ>\ ; chép lỗi thì tự trả lại bản cũ.
# Kết quả: C:\InjectionMES\KetQua\CapNhat_ketqua.txt  –  ghi thêm vào LICH_SU_CAP_NHAT.md mục "Đã cài".
param([string]$Pkg = '')
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8     # sqlcmd -f 65001 in UTF-8 -> doc dung chu co dau
$Root = 'C:\InjectionMES'
$Out  = "$Root\KetQua\CapNhat_ketqua.txt"
New-Item "$Root\KetQua" -ItemType Directory -Force | Out-Null
Set-Content $Out "CẬP NHẬT – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
if (-not (Test-Path $sq)) { $sq = 'sqlcmd' }
$Inst = '.\SQLEXPRESS01'

if ($Pkg -eq '') {
    $d = Get-ChildItem "$Root\CapNhat" -Directory -ErrorAction SilentlyContinue | Where-Object { -not (Test-Path (Join-Path $_.FullName 'DA_CAI.txt')) } | Sort-Object Name
    if (-not $d) { W 'Không có gói cập nhật mới (mọi gói trong CapNhat\ đã cài).'; exit 0 }
    $Pkg = @($d)[-1].FullName
    if (@($d).Count -gt 1) { W "Lưu ý: còn $(@($d).Count - 1) gói cũ hơn chưa cài: $((@($d)[0..(@($d).Count-2)] | ForEach-Object Name) -join ', ') – chạy lại CAP_NHAT.bat sau gói này nếu cần." }
}
$Name = Split-Path $Pkg -Leaf
# Thư mục gói rỗng (19/11/2026: gói cũ đã chuyển sang LuuTru\GoiCapNhat_2026-11, máy kéo bản mới còn sót thư mục trống) → đánh dấu bỏ qua
if (-not (Get-ChildItem $Pkg -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'DA_CAI.txt' })) {
    Set-Content "$Pkg\DA_CAI.txt" "Đã cài $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – BỎ QUA – thư mục trống (gói đã chuyển vào LuuTru)" -Encoding UTF8
    W "Gói $Name : thư mục trống – bỏ qua."; exit 0
}
$Ts = Get-Date -Format 'yyyyMMdd_HHmmss'
$Bak = "$Root\Backup\${Name}_$Ts"
W "Gói: $Name"
if (Test-Path "$Pkg\LyDo.txt") { W 'Lý do / nội dung:'; Get-Content "$Pkg\LyDo.txt" -Encoding UTF8 | ForEach-Object { W "   $_" } }
$ok = $true

# ---------------------------------------------------------------- 1. Database
$sqls = Get-ChildItem "$Pkg\Database" -Filter *.sql -ErrorAction SilentlyContinue | Sort-Object Name
foreach ($f in $sqls) {
    W "1. Chạy $($f.Name) ..."
    $o = & $sq -S $Inst -E -C -b -f 65001 -i $f.FullName 2>&1 | ForEach-Object { "$_" }
    W ('   ' + ($o -join "`r`n   "))
    if ($LASTEXITCODE -ne 0) { W "[LỖI] $($f.Name) chạy không được – DỪNG, chưa thay chương trình."; exit 1 }
    Copy-Item $f.FullName "$Root\Database\" -Force          # lưu script vào thư mục Database để cài lại về sau
}

# ---------------------------------------------------------------- 2. Chương trình (dịch vụ)
function Deploy($sub, $svc) {
    $src = "$Pkg\$sub"; $dst = "$Root\$sub"
    if (-not (Test-Path $src)) { return $true }
    W "2. Cập nhật $sub (dịch vụ $svc)"
    $files = Get-ChildItem $src -Recurse -File
    foreach ($f in $files) {                                   # sao lưu đúng các file sắp bị thay
        $rel = $f.FullName.Substring($src.Length + 1); $old = Join-Path $dst $rel
        if (Test-Path $old) { $b = Join-Path "$Bak\$sub" $rel; New-Item (Split-Path $b) -ItemType Directory -Force | Out-Null; Copy-Item $old $b -Force }
    }
    W "   Sao lưu bản cũ: $Bak\$sub"
    Stop-Service $svc -Force -ErrorAction SilentlyContinue
    try { (Get-Service $svc).WaitForStatus('Stopped', '00:00:40') } catch { W "   [CẢNH BÁO] $svc chưa dừng hẳn: $($_.Exception.Message)" }
    Start-Sleep 2
    $err = $null
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($src.Length + 1); $t = Join-Path $dst $rel
        New-Item (Split-Path $t) -ItemType Directory -Force | Out-Null
        try { Copy-Item $f.FullName $t -Force -ErrorAction Stop; W "   + $rel" } catch { $err = "$rel : $($_.Exception.Message)"; break }
    }
    if ($err) {
        W "   [LỖI] Chép không được $err – TRẢ LẠI BẢN CŨ"
        if (Test-Path "$Bak\$sub") { Copy-Item "$Bak\$sub\*" $dst -Recurse -Force }
    }
    if (-not $err) {                                           # bin\Release luôn là bản đang chạy (install_service.bat chép từ đây)
        foreach ($f in $files) { $rel = $f.FullName.Substring($src.Length + 1); $b2 = Join-Path "$Root\bin\Release\$sub" $rel
            New-Item (Split-Path $b2) -ItemType Directory -Force | Out-Null; Copy-Item $f.FullName $b2 -Force -ErrorAction SilentlyContinue }
    }
    Start-Service $svc -ErrorAction SilentlyContinue
    Start-Sleep 4
    $st = (Get-Service $svc).Status
    W "   Dịch vụ ${svc}: $st"
    return (-not $err) -and ($st -eq 'Running')
}
if (-not (Deploy 'Web' 'MesWeb')) { $ok = $false }
if (-not (Deploy 'Collector' 'MesCollector')) { $ok = $false }

# ---------------------------------------------------------------- 2b. Grafana (dashboard/provisioning) – không cần dừng dịch vụ MES
$gSrc = "$Pkg\Grafana"
if (Test-Path $gSrc) {
    W '2b. Cập nhật Grafana'
    $gFiles = Get-ChildItem $gSrc -Recurse -File
    foreach ($f in $gFiles) {
        $rel = $f.FullName.Substring($gSrc.Length + 1); $t = Join-Path "$Root\Grafana" $rel
        if (Test-Path $t) { $b = Join-Path "$Bak\Grafana" $rel; New-Item (Split-Path $b) -ItemType Directory -Force | Out-Null; Copy-Item $t $b -Force }
        New-Item (Split-Path $t) -ItemType Directory -Force | Out-Null
        try { Copy-Item $f.FullName $t -Force -ErrorAction Stop; W "   + Grafana\$rel" } catch { W "   [LỖI] Grafana\$rel : $($_.Exception.Message)"; $ok = $false }
    }
    # File xuất từ giao diện Grafana (vd "0. Sơ đồ xưởng-1794967721690.json") nằm trong thư mục provisioning sẽ bị nạp thành dashboard trùng -> chuyển ra BanXuat\
    $gDash = "$Root\Grafana\dashboards"
    Get-ChildItem $gDash -Filter *.json -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch '^\d\d-[a-z0-9-]+\.json$' } | ForEach-Object {
        New-Item "$Root\Grafana\BanXuat" -ItemType Directory -Force | Out-Null
        Move-Item $_.FullName (Join-Path "$Root\Grafana\BanXuat" $_.Name) -Force
        W "   Chuyển file xuất tay ra Grafana\BanXuat\$($_.Name)"
    }
    if (Get-Service Grafana -ErrorAction SilentlyContinue) {
        Restart-Service Grafana -Force -ErrorAction SilentlyContinue
        $gOk = $false
        for ($i = 0; $i -lt 30; $i++) { Start-Sleep 3; try { Invoke-RestMethod 'http://localhost:3000/api/health' -TimeoutSec 5 | Out-Null; $gOk = $true; break } catch {} }
        if ($gOk) {
            Start-Sleep 5
            foreach ($f in (Get-ChildItem "$gSrc\dashboards" -Filter *.json -File -ErrorAction SilentlyContinue)) {
                try {
                    $uid = (Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json).uid
                    $gd = Invoke-RestMethod "http://localhost:3000/api/dashboards/uid/$uid" -TimeoutSec 15
                    W "   Grafana đã nạp '$($gd.dashboard.title)' (uid $uid, $($gd.dashboard.panels.Count) ô)"
                } catch { W "   [LỖI] Grafana chưa mở được dashboard $($f.Name): $($_.Exception.Message)"; $ok = $false }
            }
        } else { W '   [LỖI] Grafana không chạy lại được – xem C:\Program Files\GrafanaLabs\grafana\data\log\grafana.log'; $ok = $false }
    } else { W '   [CẢNH BÁO] Không thấy dịch vụ Grafana.' }
}

# ---------------------------------------------------------------- 2c. Tường lửa (26/11/2026)
# TuongLua.txt trong gói: mỗi dòng "Tên rule | cổng,cổng" – mở cổng TCP chiều vào cho máy trong cùng mạng LAN (LocalSubnet).
if (Test-Path "$Pkg\TuongLua.txt") {
    W '2c. Mở cổng tường lửa'
    foreach ($ln in (Get-Content "$Pkg\TuongLua.txt" -Encoding UTF8)) {
        if ($ln -notmatch '^\s*([^|#]+?)\s*\|\s*([\d,\s]+?)\s*$') { continue }
        $rn = $Matches[1]; $ports = $Matches[2] -replace '\s', ''
        & netsh advfirewall firewall delete rule name="$rn" 2>&1 | Out-Null
        $o = & netsh advfirewall firewall add rule name="$rn" dir=in action=allow protocol=TCP localport=$ports remoteip=LocalSubnet 2>&1
        if ($LASTEXITCODE -eq 0) { W "   + $rn (TCP $ports, LocalSubnet)" } else { W "   [LỖI] $rn : $o"; $ok = $false }
    }
}

# dọn bản sửa tạm của lần trước (đã gộp vào gói này)
foreach ($x in "$Root\Web\MesWeb_new.exe", "$Root\CAP_NHAT_WEB.bat") { if (Test-Path $x) { Remove-Item $x -Force; W "   Đã xóa file tạm cũ: $x" } }

# ---------------------------------------------------------------- 3. Kiểm tra
W '3. Kiểm tra'
try { $r = Invoke-WebRequest 'http://localhost:8080/' -UseBasicParsing -TimeoutSec 10; W "   Web http://localhost:8080 trả lời: $($r.StatusCode)" }
catch { W "   [LỖI] Web không trả lời: $($_.Exception.Message)"; $ok = $false }
try { $h = Invoke-RestMethod 'http://localhost:8080/api/health' -TimeoutSec 10; W "   Health: DB=$($h.db) ($($h.dbMs)ms), MesCollector=$($h.collector) (lag $($h.collectorLagSec)s)" }
catch { W "   [CẢNH BÁO] /api/health chưa trả lời: $($_.Exception.Message)" }
$wl = Get-ChildItem "$Root\Web\Logs" -Filter 'web_*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
if ($wl) { W "   5 dòng cuối $($wl.Name):"; Get-Content $wl.FullName -Tail 5 -Encoding UTF8 | ForEach-Object { W "     $_" } }
if (Test-Path "$Pkg\KiemTra.sql") {
    $tmp = Join-Path $env:TEMP 'capnhat_kt.txt'
    & $sq -S $Inst -E -C -d MES -f 'i:65001,o:65001' -W -s ' | ' -o $tmp -i "$Pkg\KiemTra.sql"
    if (Test-Path $tmp) { Get-Content $tmp -Encoding UTF8 | ForEach-Object { W "   $_" }; Remove-Item $tmp }
}

# ---------------------------------------------------------------- 4. Ghi lịch sử
$kq = if ($ok) { 'THÀNH CÔNG' } else { 'CÓ LỖI – xem CapNhat_ketqua.txt' }
Set-Content "$Pkg\DA_CAI.txt" "Đã cài $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – $kq – sao lưu: $Bak" -Encoding UTF8
Add-Content "$Root\TaiLieu\LICH_SU_CAP_NHAT.md" "`r`n> **Đã cài gói $Name** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – $kq. Sao lưu bản cũ: ``$Bak``" -Encoding UTF8
W ''
W "KẾT QUẢ: $kq"
W "Quay lại bản cũ: chép nội dung $Bak\Web vào $Root\Web (dừng dịch vụ MesWeb trước)."
if (Test-Path "$Bak\Grafana") { W "Grafana: chép $Bak\Grafana\* vào $Root\Grafana rồi khởi động lại dịch vụ Grafana." }
W "Đã lưu: $Out"
