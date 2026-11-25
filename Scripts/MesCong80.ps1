#Requires -RunAsAdministrator
# MỞ MES BẰNG ĐỊA CHỈ http://192.168.70.250 (cổng 80) – 18/11/2026
#  1. Liệt kê site IIS đang giữ cổng 80 (trang /login hiện ra khi vào IP) – không đổi gì.
#  2. Hỏi Y: chuyển site IIS đó sang cổng 8090 (vẫn dùng được: http://IP:8090) và cho MesWeb nhận cổng 80.
# Kết quả: C:\InjectionMES\KetQua\Cong80_ketqua.txt
# Sửa 18/11 09:15: biến $R (thư mục gốc) bị $r (kết quả web) ghi đè – PowerShell không phân biệt hoa thường → đổi thành $Root.
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Root = 'C:\InjectionMES'; $Ts = Get-Date -Format 'yyyyMMdd_HHmmss'
New-Item "$Root\KetQua" -ItemType Directory -Force | Out-Null
$Out = "$Root\KetQua\Cong80_ketqua.txt"
Set-Content $Out "MES TRÊN CỔNG 80 – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
$appcmd = "$env:SystemRoot\System32\inetsrv\appcmd.exe"
$NewPort = 8090

W '1. AI ĐANG TRẢ LỜI http://localhost/ (cổng 80)'
try { $resp = Invoke-WebRequest 'http://localhost/' -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 10 -ErrorAction Stop; W "   $($resp.StatusCode) · tiêu đề: $(if ($resp.Content -match '<title>(.*?)</title>') { $Matches[1] })" }
catch { $er = $_.Exception.Response; if ($er) { W "   $([int]$er.StatusCode) → chuyển tới: $($er.Headers['Location']) · máy chủ: $($er.Headers['Server'])" } else { W "   $($_.Exception.Message)" } }
try { $resp = Invoke-WebRequest 'http://localhost/' -UseBasicParsing -TimeoutSec 10 -ErrorAction Stop; W "   Sau chuyển hướng: $($resp.BaseResponse.ResponseUri) · tiêu đề: $(if ($resp.Content -match '<title>(.*?)</title>') { $Matches[1] })" } catch {}

W ''; W '2. SITE IIS'
$sites80 = @()
if (Test-Path $appcmd) {
    & $appcmd list site 2>&1 | ForEach-Object { W "   $_" }
    & $appcmd list app 2>&1 | ForEach-Object { W "   $_" }
    & $appcmd list vdir 2>&1 | ForEach-Object { W "   $_" }
    foreach ($l in (& $appcmd list site /xml 2>$null) -join "`n" | Select-String -Pattern 'SITE.NAME="([^"]+)"[^>]*bindings="([^"]*)"' -AllMatches | ForEach-Object { $_.Matches }) {
        $name = $l.Groups[1].Value; $b = $l.Groups[2].Value
        if ($b -match 'http/[^,]*:80:') { $sites80 += [pscustomobject]@{ Name = $name; Bindings = $b } }
    }
    W "   Site giữ cổng 80: $(if ($sites80) { ($sites80 | ForEach-Object { "$($_.Name) [$($_.Bindings)]" }) -join '; ' } else { 'không có' })"
} else { W '   Không có IIS (appcmd).' }
W "   http.sys đang nghe:"; & netsh http show servicestate view=requestq 2>&1 | Where-Object { $_ -match 'HTTP.?://' } | Sort-Object -Unique | ForEach-Object { W "     $($_.Trim())" }

Write-Host ''
Write-Host "Nếu đồng ý: site IIS ở trên chuyển sang cổng $NewPort (vào bằng http://192.168.70.250:$NewPort), cổng 80 dành cho MES."
$ans = Read-Host 'Gõ Y rồi Enter để thực hiện (phím khác = chỉ xem, không đổi gì)'
if ($ans -ne 'Y' -and $ans -ne 'y') { W ''; W 'CHỈ XEM – không thay đổi gì.'; W "Đã lưu: $Out"; exit 0 }

W ''; W "3. CHUYỂN SITE IIS SANG CỔNG $NewPort"
if ($sites80) {
    Copy-Item "$env:SystemRoot\System32\inetsrv\config\applicationHost.config" "$Root\KetQua\applicationHost_$Ts.config.bak" -ErrorAction SilentlyContinue
    W "   Sao lưu cấu hình IIS: KetQua\applicationHost_$Ts.config.bak"
    foreach ($s in $sites80) {
        $nb = ($s.Bindings -split ',' | ForEach-Object { if ($_ -match '^http/(.*):80:(.*)$') { "http/$($Matches[1]):${NewPort}:$($Matches[2])" } else { $_ } }) -join ','
        $o = & $appcmd set site "/site.name:$($s.Name)" "/bindings:$nb" 2>&1
        W "   $($s.Name): $($s.Bindings) → $nb · $($o -join ' ')"
    }
    if (-not (Get-NetFirewallRule -DisplayName "IIS cu $NewPort" -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName "IIS cu $NewPort" -Direction Inbound -Action Allow -Protocol TCP -LocalPort $NewPort -RemoteAddress LocalSubnet | Out-Null }
    W "   Tường lửa: mở $NewPort cho mạng nội bộ"
} else { W '   Không có site IIS nào ở cổng 80.' }

W ''; W '4. MesWeb NHẬN THÊM CỔNG 80'
$cfg = "$Root\Web\MesWeb.exe.config"
if (-not (Test-Path $cfg)) { W "   [LỖI] không thấy $cfg – dừng."; exit 1 }
Copy-Item $cfg "$cfg.bak_$Ts"
[xml]$x = Get-Content $cfg -Encoding UTF8
$n = $x.configuration.appSettings.add | Where-Object { $_.key -eq 'UrlPrefix' }
$list = @($n.value -split ';' | Where-Object { $_ })
if ($list -notcontains 'http://+:80/') { $list = @('http://+:80/') + $list }
$n.value = $list -join ';'
$x.Save($cfg)
W "   UrlPrefix = $($n.value)  (bản cũ: MesWeb.exe.config.bak_$Ts)"
if (-not (Get-NetFirewallRule -DisplayName 'InjectionMES Web 80' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName 'InjectionMES Web 80' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 80 -RemoteAddress LocalSubnet | Out-Null }
Restart-Service MesWeb -Force; Start-Sleep 4
W "   Dịch vụ MesWeb: $((Get-Service MesWeb).Status)"

W ''; W '5. KIỂM TRA'
foreach ($u in 'http://localhost/', 'http://localhost:8080/', "http://localhost:$NewPort/") {
    try { $resp = Invoke-WebRequest $u -UseBasicParsing -TimeoutSec 10 -ErrorAction Stop; W ("   {0,-26} → {1} · {2}" -f $u, $resp.StatusCode, $(if ($resp.Content -match '<title>(.*?)</title>') { $Matches[1] })) }
    catch { W ("   {0,-26} → {1}" -f $u, $_.Exception.Message) } }
Get-ChildItem "$Root\Web\Logs" -Filter 'web_*.log' | Sort-Object LastWriteTime | Select-Object -Last 1 | ForEach-Object { Get-Content $_.FullName -Tail 3 -Encoding UTF8 | ForEach-Object { W "   log: $_" } }
W ''
W 'ĐỊA CHỈ MES: http://192.168.70.250  (vẫn dùng được :8080 và https://192.168.70.250:8443)'
W "Trang /login cũ (IIS): http://192.168.70.250:$NewPort"
W "Quay lại: chép MesWeb.exe.config.bak_$Ts thành MesWeb.exe.config + khởi động lại MesWeb; IIS: chép KetQua\applicationHost_$Ts.config.bak về C:\Windows\System32\inetsrv\config\applicationHost.config"
Add-Content "$Root\TaiLieu\LICH_SU_CAP_NHAT.md" "`r`n> **MES nhận cổng 80** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – xem KetQua\Cong80_ketqua.txt." -Encoding UTF8
W "Đã lưu: $Out"
