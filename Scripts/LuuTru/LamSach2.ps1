#Requires -RunAsAdministrator
# LÀM SẠCH BƯỚC 2 (18/11/2026): xóa các file mã độc còn sót trong C:\Windows phát hiện ở KetQua\LamSach_ketqua.txt mục 6.
# Kết quả: C:\InjectionMES\KetQua\LamSach2_ketqua.txt
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$R = 'C:\InjectionMES'; $Ts = Get-Date -Format 'yyyyMMdd_HHmmss'
$Out = "$R\KetQua\LamSach2_ketqua.txt"
Set-Content $Out "LÀM SẠCH BƯỚC 2 – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
# Cùng ngày/cùng tên với bộ công cụ trong C:\Windows\dell (25/03 và 31/07/2026), không có chữ ký
$Bad = @('C:\Windows\rdpcIip.exe', 'C:\Windows\ssldata2_old.dll', 'C:\Windows\mshlpda32.dll', 'C:\Windows\7z.exe', 'C:\Windows\7z.dll')
$Names = $Bad | ForEach-Object { [IO.Path]::GetFileName($_) }
$Rx = ($Names | ForEach-Object { [regex]::Escape($_) }) -join '|'
# KHÔNG đụng: SysWOW64\dp*.dll, zk*.dll, FPCom.dll, fpslib*.dll, match*.dll, C:\Windows\dpdrv… = bộ thư viện máy chấm công vân tay ZKTeco (14/07/2026)

W '1. CHƯƠNG TRÌNH ĐANG NẠP CÁC FILE NÀY'
$hit = @()
foreach ($p in Get-Process -ErrorAction SilentlyContinue) {
    try { $m = $p.Modules | Where-Object { $Bad -contains $_.FileName }; if ($m -or ($Bad -contains $p.Path)) { $hit += $p; W "   PID $($p.Id) $($p.ProcessName) ($($p.Path)) nạp: $(($m | ForEach-Object FileName) -join ', ')" } } catch {}
}
if (-not $hit) { W '   Không có.' }

W ''; W '2. REGISTRY TRỎ TỚI CÁC FILE NÀY (dịch vụ, Winlogon, AppInit, Run…)'
$keys = @('HKLM:\SYSTEM\CurrentControlSet\Services', 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon', 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows',
          'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Windows', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run',
          'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options', 'HKLM:\SYSTEM\CurrentControlSet\Control\Lsa', 'HKLM:\SYSTEM\CurrentControlSet\Control\Print\Monitors',
          'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager')
$refs = @()
foreach ($k in $keys) {
    foreach ($item in @(Get-Item $k -ErrorAction SilentlyContinue) + @(Get-ChildItem $k -Recurse -ErrorAction SilentlyContinue)) {
        foreach ($n in $item.GetValueNames()) { $v = $item.GetValue($n, $null, 'DoNotExpandEnvironmentNames'); $s = ($v | ForEach-Object { "$_" }) -join ' '
            if ($s -match $Rx) { $refs += [pscustomobject]@{ Key = $item.Name; Name = $n; Value = $s }; W "   $($item.Name) \ $n = $s" } } }
}
if (-not $refs) { W '   Không có.' }

W ''; W '3. CÁCH LY + XÓA'
$ex = @($Bad | Where-Object { Test-Path $_ })
if (-not $ex) { W '   Không còn file nào.' } else {
    New-Item 'C:\CachLy' -ItemType Directory -Force | Out-Null
    $ex | ForEach-Object { "{0}`t{1}`t{2:yyyy-MM-dd}`t{3}" -f (Get-FileHash $_ -Algorithm SHA256).Hash, (Get-Item $_).Length, (Get-Item $_).CreationTime, $_ } | Set-Content "C:\CachLy\DanhSach2_$Ts.txt" -Encoding UTF8
    try { Compress-Archive -Path $ex -DestinationPath "C:\CachLy\MauMaDoc2_$Ts.zip" -Force -ErrorAction Stop; W "   Nén mẫu: C:\CachLy\MauMaDoc2_$Ts.zip" } catch { W "   (không nén được: $($_.Exception.Message))" }
    # tiến trình KHÔNG phải của Windows đang nạp file → diệt; tiến trình hệ thống → xóa khi khởi động lại
    foreach ($p in $hit) { if ($p.Path -and $p.Path -notlike 'C:\Windows\System32\*' -and $p.Path -notlike 'C:\Windows\SysWOW64\*') { try { Stop-Process -Id $p.Id -Force -ErrorAction Stop; W "   Diệt PID $($p.Id) $($p.Path)" } catch {} } }
    Add-Type -Namespace W32 -Name K -MemberDefinition '[DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] public static extern bool MoveFileEx(string a, string b, int f);' -ErrorAction SilentlyContinue
    foreach ($f in $ex) {
        & takeown /F $f 2>&1 | Out-Null; & icacls $f /grant 'Administrators:F' 2>&1 | Out-Null
        try { Remove-Item $f -Force -ErrorAction Stop; W "   Đã xóa $f" }
        catch { if ([W32.K]::MoveFileEx($f, $null, 4)) { W "   $f đang bị khóa → sẽ tự xóa khi KHỞI ĐỘNG LẠI máy" } else { W "   [LỖI] không xóa được $f" } }
    }
}
W '   Mục registry ở bước 2 (nếu có) KHÔNG tự xóa – gửi Claude xem trước để không làm hỏng Windows.'

W ''; W '4. THƯ MỤC MỚI KHÁC TRONG C:\Windows (chỉ liệt kê)'
foreach ($d in 'C:\Windows\PCHEALTH', 'C:\Windows\SHELLNEW', 'C:\Windows\dpdrv') {
    if (Test-Path $d) { W "   $d"; Get-ChildItem $d -Recurse -File -Force -ErrorAction SilentlyContinue | Select-Object -First 15 | ForEach-Object {
        $s = Get-AuthenticodeSignature $_.FullName -ErrorAction SilentlyContinue; W ("      {0} · {1:N0} byte · tạo {2:dd/MM/yyyy} · ký: {3}" -f $_.FullName.Substring($d.Length + 1), $_.Length, $_.CreationTime, $s.Status) } } }

W ''; W '5. TRẠNG THÁI'
W "   Tường lửa: $((Get-NetFirewallProfile | ForEach-Object { "$($_.Name)=$($_.Enabled)" }) -join ' · ')"
try { $m = Get-MpComputerStatus; W "   Defender: quét toàn bộ gần nhất $($m.FullScanEndTime) · đang quét: $(if ($m.FullScanStartTime -gt $m.FullScanEndTime) { 'CÓ (đang chạy)' } else { 'không' })"
      Get-MpThreatDetection -ErrorAction SilentlyContinue | Where-Object { $_.InitialDetectionTime -gt (Get-Date).AddDays(-1) } | ForEach-Object { W "   Defender phát hiện $($_.InitialDetectionTime): $($_.Resources -join '; ')" } } catch {}
W "   Cổng 89: $(if (Get-NetTCPConnection -LocalPort 89 -State Listen -ErrorAction SilentlyContinue) { 'MỞ – TÁI NHIỄM' } else { 'đóng' }) · thư mục C:\Windows\dell: $(if (Test-Path 'C:\Windows\dell') { 'CÓ LẠI – TÁI NHIỄM' } else { 'không có' })"
Add-Content "$R\LICH_SU_CAP_NHAT.md" "`r`n> **Đã chạy làm sạch bước 2** lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') – xem KetQua\LamSach2_ketqua.txt." -Encoding UTF8
W ''; W 'TIẾP THEO: khởi động lại máy → chạy CongCu\KIEM_TRA_NGHI_VAN.bat → báo Claude.'
W "Đã lưu: $Out"
