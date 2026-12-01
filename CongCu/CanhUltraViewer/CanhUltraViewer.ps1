# CANH ULTRAVIEWER – tự khởi động lại UltraViewer khi bị treo / mất kết nối, để luôn remote vào được.
# Chép cả thư mục CongCu\CanhUltraViewer sang máy cần cài (USB/mạng) rồi chạy CAI_DAT.bat (quyền Admin).
#
# Cài 2 tác vụ chạy mỗi 2 phút:
#  1. "CanhUltraViewer - He thong" (SYSTEM):
#     - Dịch vụ UltraViewService dừng -> bật lại.
#     - Có người đăng nhập mà UltraViewer không chạy 2 lần liền (~4 phút) -> khởi động lại.
#     - UltraViewer không có kết nối tới máy chủ UltraViewer 3 lần liền (~6 phút) trong khi vẫn có Internet -> khởi động lại.
#     - Có báo "cửa sổ treo" từ tác vụ 2 -> khởi động lại.
#     Khởi động lại = dừng dịch vụ, tắt hết tiến trình UltraViewer, bật lại dịch vụ (dịch vụ tự mở lại UltraViewer).
#     Giữa 2 lần khởi động lại cách nhau tối thiểu 5 phút.
#  2. "CanhUltraViewer - Nguoi dung" (chạy ẩn trong phiên người đang đăng nhập):
#     - Gửi thử tin nhắn tới cửa sổ UltraViewer; không phản hồi 2 lần cách 20 giây -> ghi báo treo cho tác vụ 1.
#     (Windows chỉ cho kiểm tra "Not Responding" từ trong phiên người dùng, nên phải tách thành tác vụ riêng.)
#
# Nhật ký: C:\ProgramData\CanhUltraViewer\nhatky.txt
param([ValidateSet('CaiDat', 'GoCai', 'HeThong', 'NguoiDung', 'ThuNghiem')][string]$CheDo = 'ThuNghiem')
$ErrorActionPreference = 'Continue'

$ThuMucChay = Join-Path $env:ProgramFiles 'CanhUltraViewer'      # chỉ Admin sửa được (SYSTEM chạy script từ đây)
$ThuMucDL   = Join-Path $env:ProgramData 'CanhUltraViewer'
$ThuMucBao  = Join-Path $ThuMucDL 'BaoTreo'                       # người dùng thường được ghi vào đây
$NhatKy     = Join-Path $ThuMucDL 'nhatky.txt'
$FileTT     = Join-Path $ThuMucDL 'trangthai.json'
$TenDichVu  = 'UltraViewService'
$TacVuHT    = 'CanhUltraViewer - He thong'
$TacVuND    = 'CanhUltraViewer - Nguoi dung'
$ThuNghiem  = ($CheDo -eq 'ThuNghiem')
$UVDir = @("${env:ProgramFiles(x86)}\UltraViewer", "$env:ProgramFiles\UltraViewer") |
    Where-Object { $_ -and (Test-Path "$_\UltraViewer_Desktop.exe") } | Select-Object -First 1

function Ghi($t) {
    $dong = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  [$CheDo] $t"
    if ($ThuNghiem -or $CheDo -in 'CaiDat', 'GoCai') { Write-Host $t }
    if ($ThuNghiem) { return }
    try {
        New-Item $ThuMucDL -ItemType Directory -Force | Out-Null
        if ((Test-Path $NhatKy) -and (Get-Item $NhatKy).Length -gt 1MB) {
            $giu = Get-Content $NhatKy -Tail 2000 -Encoding UTF8
            Set-Content $NhatKy $giu -Encoding UTF8
        }
        Add-Content $NhatKy $dong -Encoding UTF8
    } catch {}
}

# ------------------------------------------------------------------ kiểm tra cửa sổ treo (phiên người dùng)
function KiemTraCuaSo {
    if (-not ('UVWin' -as [type])) {
        Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class UVWin {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr res);
    // -1: không có cửa sổ, 0: treo, 1: bình thường
    public static int Check(uint pid) {
        var ds = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) ds.Add(h); return true; }, IntPtr.Zero);
        if (ds.Count == 0) return -1;
        int n = 0;
        foreach (var h in ds) {
            IntPtr r;
            if (SendMessageTimeout(h, 0 /*WM_NULL*/, IntPtr.Zero, IntPtr.Zero, 0x0002 /*ABORTIFHUNG*/, 5000, out r) != IntPtr.Zero) return 1;
            if (++n >= 8) break;
        }
        return 0;
    }
}
'@
    }
    $phien = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $kq = @()
    foreach ($p in @(Get-Process UltraViewer_Desktop -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $phien })) {
        $kq += [pscustomobject]@{ Pid = $p.Id; KetQua = [UVWin]::Check([uint32]$p.Id) }
    }
    $kq
}

function CheDoNguoiDung {
    $lan1 = @(KiemTraCuaSo)
    if ($ThuNghiem) {
        if (-not $lan1) { Ghi 'Cửa sổ: không có UltraViewer_Desktop trong phiên này.' }
        foreach ($k in $lan1) { Ghi ("Cửa sổ: PID {0} -> {1}" -f $k.Pid, @{ -1 = 'không có cửa sổ'; 0 = 'TREO (Not Responding)'; 1 = 'bình thường' }[[int]$k.KetQua]) }
    }
    $treo1 = @($lan1 | Where-Object { $_.KetQua -eq 0 } | ForEach-Object Pid)
    if (-not $treo1) { return }
    Start-Sleep -Seconds 20
    $treo2 = @(KiemTraCuaSo | Where-Object { $_.KetQua -eq 0 -and $treo1 -contains $_.Pid } | ForEach-Object Pid)
    if (-not $treo2) { return }
    if ($ThuNghiem) { Ghi "=> Sẽ báo treo (PID $($treo2 -join ','))"; return }
    try {
        Set-Content (Join-Path $ThuMucBao "$env:USERNAME.txt") "$(Get-Date -Format 'o') PID $($treo2 -join ',')" -Encoding UTF8
    } catch {}
}

# ------------------------------------------------------------------ kiểm tra dịch vụ / kết nối (SYSTEM)
function CoInternet {
    try { $c = New-Object Net.Sockets.TcpClient; $ok = $c.ConnectAsync('ultraviewer.net', 443).Wait(4000); $c.Close(); $ok } catch { $false }
}

function CheDoHeThong {
    $st = $null
    try { $st = Get-Content $FileTT -Raw -ErrorAction Stop | ConvertFrom-Json } catch {}
    if (-not $st) { $st = [pscustomobject]@{ KhongChay = 0; KhongKetNoi = 0; LanCuoi = '2000-01-01T00:00:00' } }
    $script:daKhoiDong = $false

    function KhoiDongLai($lyDo) {
        $lan = [datetime]$st.LanCuoi
        if (((Get-Date) - $lan).TotalMinutes -lt 5) { Ghi "Bỏ qua khởi động lại ($lyDo): vừa khởi động lại lúc $($lan.ToString('HH:mm:ss'))"; return }
        Ghi "KHỞI ĐỘNG LẠI UltraViewer – lý do: $lyDo"
        if ($ThuNghiem) { Ghi '   (thử nghiệm: không làm thật)'; return }
        Stop-Service $TenDichVu -Force -ErrorAction SilentlyContinue
        Get-Process UltraViewer_Desktop, uv_x64, UltraViewer_Service -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 3
        Start-Service $TenDichVu -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
        Ghi "   Dịch vụ: $((Get-Service $TenDichVu).Status)"
        $st.LanCuoi = (Get-Date).ToString('o'); $st.KhongChay = 0; $st.KhongKetNoi = 0
        $script:daKhoiDong = $true
    }

    $dv = Get-Service $TenDichVu -ErrorAction SilentlyContinue
    if (-not $dv) { Ghi "Không thấy dịch vụ $TenDichVu – máy chưa cài UltraViewer?"; return }
    if ($ThuNghiem) { Ghi "Dịch vụ $TenDichVu`: $($dv.Status) / $($dv.StartType)" }
    if ($dv.StartType -eq 'Disabled' -and -not $ThuNghiem) { Set-Service $TenDichVu -StartupType Automatic; Ghi 'Dịch vụ đang Disabled -> đặt lại Automatic' }
    if ($dv.Status -ne 'Running') {
        Ghi "Dịch vụ đang $($dv.Status) -> bật lại"
        if (-not $ThuNghiem) { Start-Service $TenDichVu -ErrorAction SilentlyContinue; Start-Sleep -Seconds 5 }
    }

    # 1. báo treo từ phiên người dùng (chỉ tính báo trong 10 phút gần đây)
    $bao = @(Get-ChildItem $ThuMucBao -Filter *.txt -ErrorAction SilentlyContinue)
    $baoMoi = @($bao | Where-Object { $_.LastWriteTime -gt (Get-Date).AddMinutes(-10) })
    if ($baoMoi) { KhoiDongLai "cửa sổ UltraViewer Not Responding (báo từ $($baoMoi.BaseName -join ', '))" }
    if (-not $ThuNghiem) { $bao | Remove-Item -Force -ErrorAction SilentlyContinue }

    # 2. UltraViewer có chạy không / có kết nối tới máy chủ UltraViewer không
    if (-not $script:daKhoiDong) {
        $coNguoi = [bool](Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" -ErrorAction SilentlyContinue)
        $chinh = @(Get-CimInstance Win32_Process -Filter "Name='UltraViewer_Desktop.exe'" -ErrorAction SilentlyContinue |
                   Where-Object { $_.CommandLine -notmatch '-pid:' })
        if ($ThuNghiem) { Ghi "Có người đăng nhập: $coNguoi · UltraViewer chính: $(if ($chinh) { 'PID ' + ($chinh.ProcessId -join ',') } else { 'KHÔNG CHẠY' })" }

        if (-not $chinh) {
            if ($coNguoi) { $st.KhongChay++ ; Ghi "UltraViewer không chạy (lần $($st.KhongChay))" }
            if ($st.KhongChay -ge 2) { KhoiDongLai 'UltraViewer không chạy' }
        } else {
            $st.KhongChay = 0
            $kn = @(Get-NetTCPConnection -State Established -ErrorAction SilentlyContinue |
                    Where-Object { $chinh.ProcessId -contains $_.OwningProcess })
            if ($ThuNghiem) { Ghi "Kết nối tới máy chủ UltraViewer: $(if ($kn) { ($kn | ForEach-Object { "$($_.RemoteAddress):$($_.RemotePort)" }) -join ', ' } else { 'KHÔNG CÓ' })" }
            if ($kn) { $st.KhongKetNoi = 0 }
            elseif (CoInternet) {
                $st.KhongKetNoi++
                Ghi "Có Internet nhưng UltraViewer không kết nối máy chủ (lần $($st.KhongKetNoi))"
                if ($st.KhongKetNoi -ge 3) { KhoiDongLai 'mất kết nối tới máy chủ UltraViewer' }
            } else {
                $st.KhongKetNoi = 0
                Ghi 'Mất Internet – chưa khởi động lại UltraViewer (chờ có mạng).'
            }
        }
    }
    if (-not $ThuNghiem) { try { $st | ConvertTo-Json | Set-Content $FileTT -Encoding UTF8 } catch {} }
}

# ------------------------------------------------------------------ cài / gỡ
function LaAdmin { ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) }

function CheDoCaiDat {
    if (-not (LaAdmin)) { Ghi '[LỖI] Cần chạy bằng quyền Administrator (chạy CAI_DAT.bat).'; exit 1 }
    if (-not (Get-Service $TenDichVu -ErrorAction SilentlyContinue)) { Ghi "[LỖI] Máy này chưa cài UltraViewer (không thấy dịch vụ $TenDichVu)."; exit 1 }
    Ghi "UltraViewer: $UVDir"

    New-Item $ThuMucChay, $ThuMucDL, $ThuMucBao -ItemType Directory -Force | Out-Null
    $ps1 = Join-Path $ThuMucChay 'CanhUltraViewer.ps1'
    Copy-Item $PSCommandPath $ps1 -Force
    $vbs = Join-Path $ThuMucChay 'chay_an.vbs'
    Set-Content $vbs ('CreateObject("WScript.Shell").Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""' + $ps1 + '"" -CheDo NguoiDung", 0, False') -Encoding ASCII
    & icacls $ThuMucBao /grant '*S-1-5-32-545:(OI)(CI)M' | Out-Null          # nhóm Users được ghi báo treo
    Ghi "1. Đã chép script vào $ThuMucChay"

    $lap = New-TimeSpan -Minutes 2
    $caiDat = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 5) `
        -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable

    $tg1 = @((New-ScheduledTaskTrigger -AtStartup), (New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval $lap))
    $hd1 = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$ps1`" -CheDo HeThong"
    $nd1 = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
    Register-ScheduledTask -TaskName $TacVuHT -Trigger $tg1 -Action $hd1 -Principal $nd1 -Settings $caiDat -Force `
        -Description 'Tự khởi động lại UltraViewer khi dịch vụ dừng, mất kết nối hoặc bị treo (InjectionMES).' | Out-Null
    Ghi "2. Đã tạo tác vụ '$TacVuHT' (SYSTEM, mỗi 2 phút)"

    $tg2 = @((New-ScheduledTaskTrigger -AtLogOn), (New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval $lap))
    $hd2 = New-ScheduledTaskAction -Execute 'wscript.exe' -Argument "`"$vbs`""
    $nd2 = New-ScheduledTaskPrincipal -GroupId 'S-1-5-32-545' -RunLevel Limited
    Register-ScheduledTask -TaskName $TacVuND -Trigger $tg2 -Action $hd2 -Principal $nd2 -Settings $caiDat -Force `
        -Description 'Kiểm tra cửa sổ UltraViewer có bị Not Responding không (InjectionMES).' | Out-Null
    Ghi "3. Đã tạo tác vụ '$TacVuND' (người đang đăng nhập, chạy ẩn, mỗi 2 phút)"

    Start-ScheduledTask -TaskName $TacVuHT
    Ghi "XONG. Nhật ký: $NhatKy"
}

function CheDoGoCai {
    if (-not (LaAdmin)) { Ghi '[LỖI] Cần chạy bằng quyền Administrator.'; exit 1 }
    foreach ($t in $TacVuHT, $TacVuND) { Unregister-ScheduledTask -TaskName $t -Confirm:$false -ErrorAction SilentlyContinue }
    Remove-Item $ThuMucChay -Recurse -Force -ErrorAction SilentlyContinue
    Ghi "Đã gỡ 2 tác vụ và thư mục $ThuMucChay (giữ nhật ký ở $ThuMucDL)."
}

switch ($CheDo) {
    'CaiDat'    { CheDoCaiDat }
    'GoCai'     { CheDoGoCai }
    'HeThong'   { CheDoHeThong }
    'NguoiDung' { CheDoNguoiDung }
    'ThuNghiem' {
        Write-Host '=== THỬ NGHIỆM (chỉ kiểm tra, không khởi động lại gì) ==='
        CheDoHeThong
        CheDoNguoiDung
        $t = Get-ScheduledTask -TaskName $TacVuHT -ErrorAction SilentlyContinue
        Write-Host "Tác vụ canh: $(if ($t) { 'ĐÃ CÀI (' + $t.State + ')' } else { 'chưa cài' })"
        if (Test-Path $NhatKy) { Write-Host "`n--- 10 dòng nhật ký gần nhất ---"; Get-Content $NhatKy -Tail 10 -Encoding UTF8 }
    }
}
