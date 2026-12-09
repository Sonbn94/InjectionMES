# kakao_export.ps1 - Tu dong xuat chat 1 phong KakaoTalk PC (Ctrl+S) ra file .txt
# Yeu cau:
#   - KakaoTalk PC dang chay, da dang nhap, giao dien English
#   - KakaoTalk PC dang chay (co the o khay he thong); phong chat neu chua mo se tu mo, tieu de = $RoomName
#   - May khong bi khoa man hinh (SendKeys khong chay khi khoa)
# Tra ve exit code 0 neu xuat thanh cong, in duong dan file ra stdout.

param(
    [string]$RoomName = "INJECTION & QC TEAM",
    [string]$OutDir   = "E:\KakaoQC\_kakao_export",
    [int]$KeepDays    = 7,
    [string]$DoneDialogTitle = "Export Chats",
    [switch]$NoAutoOpen,
    [string]$MainTitle = "KakaoTalk",
    [string]$ChatTabKeys = "^2",
    [string]$SearchKeys = "^f"
)

$ErrorActionPreference = "Stop"
$ScriptVer = "2026-12-09d"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class W32 {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
}
"@

function Log($msg) {
    $now = Get-Date
    [Console]::Error.WriteLine(("[{0}] {1}" -f $now.ToString("HH:mm:ss"), $msg))  # stderr -> run.log; stdout chi co duong dan file
    try {
        if ($PSScriptRoot) {
            $logFile = Join-Path $PSScriptRoot "kakao_export.log"
            $oldLog  = Join-Path $PSScriptRoot "kakao_export.old.log"
            if ((Test-Path $logFile) -and ((Get-Item $logFile).Length -gt 1MB)) {
                Move-Item -Path $logFile -Destination $oldLog -Force
            }
            $line = "[{0}] {1}" -f $now.ToString("yyyy-MM-dd HH:mm:ss"), $msg
            [System.IO.File]::AppendAllText($logFile, $line + "`r`n", [System.Text.Encoding]::UTF8)
        }
    } catch {}
}

function Get-KakaoWindows {
    $kakaoPids = @(Get-Process -Name "KakaoTalk" -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    if ($kakaoPids.Count -eq 0) { return @() }
    $script:kWins = New-Object System.Collections.ArrayList
    [W32]::EnumWindows({
        param($h, $p)
        if ([W32]::IsWindowVisible($h)) {
            [uint32]$procId = 0
            [void][W32]::GetWindowThreadProcessId($h, [ref]$procId)
            if ($kakaoPids -contains [int]$procId) {
                $sbT = New-Object System.Text.StringBuilder 512
                [void][W32]::GetWindowText($h, $sbT, 512)
                $sbC = New-Object System.Text.StringBuilder 256
                [void][W32]::GetClassName($h, $sbC, 256)
                $rect = New-Object W32+RECT
                [void][W32]::GetWindowRect($h, [ref]$rect)
                [void]$script:kWins.Add([PSCustomObject]@{
                    Handle = $h
                    Title  = $sbT.ToString()
                    Class  = $sbC.ToString()
                    W      = ($rect.Right - $rect.Left)
                    H      = ($rect.Bottom - $rect.Top)
                })
            }
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:kWins.ToArray()
}

function Find-RoomWindow($title) {
    $kakaoPids = @(Get-Process -Name "KakaoTalk" -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    if ($kakaoPids.Count -eq 0) { return [IntPtr]::Zero }
    $script:found = [IntPtr]::Zero
    [W32]::EnumWindows({
        param($h, $p)
        $sb = New-Object System.Text.StringBuilder 512
        [void][W32]::GetWindowText($h, $sb, 512)
        [uint32]$procId = 0; [void][W32]::GetWindowThreadProcessId($h, [ref]$procId)
        if ($sb.ToString() -eq $title -and $kakaoPids -contains [int]$procId) { $script:found = $h; return $false }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    return $script:found
}

function Find-MainWindow($kakaoPids, $title) {
    $script:mainCandVis = [IntPtr]::Zero
    $script:mainCandAny = [IntPtr]::Zero
    [W32]::EnumWindows({
        param($h, $p)
        [uint32]$procId = 0
        [void][W32]::GetWindowThreadProcessId($h, [ref]$procId)
        if ($kakaoPids -contains [int]$procId) {
            $sb = New-Object System.Text.StringBuilder 512
            [void][W32]::GetWindowText($h, $sb, 512)
            if ($sb.ToString() -eq $title) {
                if ([W32]::IsWindowVisible($h)) {
                    $script:mainCandVis = $h
                    return $false
                }
                if ($script:mainCandAny -eq [IntPtr]::Zero) {
                    $script:mainCandAny = $h
                }
            }
        }
        return $true
    }, [IntPtr]::Zero) | Out-Null
    if ($script:mainCandVis -ne [IntPtr]::Zero) { return $script:mainCandVis }
    return $script:mainCandAny
}

function Open-RoomWindow {
    $procs = @(Get-Process -Name "KakaoTalk" -ErrorAction SilentlyContinue)
    if ($procs.Count -eq 0) {
        Log "LOI: KakaoTalk PC chua chay."
        return [IntPtr]::Zero
    }
    $proc = $procs[0]
    $kakaoPids = @($procs | ForEach-Object { $_.Id })
    $mh = Find-MainWindow $kakaoPids $MainTitle
    $script:mainWasVisible = ($mh -ne [IntPtr]::Zero) -and [W32]::IsWindowVisible($mh)
    if (-not $script:mainWasVisible) {
        Log "mo cua so chinh"
        if ([string]::IsNullOrWhiteSpace($proc.Path)) {
            Log "LOI: khong xac dinh duoc duong dan KakaoTalk."
            return [IntPtr]::Zero
        }
        Start-Process -FilePath $proc.Path
        $mh = [IntPtr]::Zero
        for ($i = 0; $i -lt 20; $i++) {
            Start-Sleep -Milliseconds 250
            $cand = Find-MainWindow $kakaoPids $MainTitle
            if ($cand -ne [IntPtr]::Zero -and [W32]::IsWindowVisible($cand)) {
                $mh = $cand
                break
            }
        }
    }
    $script:mainHandle = $mh
    if ($script:mainHandle -eq [IntPtr]::Zero -or -not [W32]::IsWindowVisible($script:mainHandle)) {
        Log "LOI: khong mo duoc cua so chinh KakaoTalk."
        return [IntPtr]::Zero
    }
    if (-not (Focus-Window $script:mainHandle)) {
        Log "LOI: khong focus duoc cua so chinh KakaoTalk."
        return [IntPtr]::Zero
    }
    Log "chuyen tab chat"
    [System.Windows.Forms.SendKeys]::SendWait($ChatTabKeys)
    Start-Sleep -Milliseconds 400
    Log "tim phong"
    [System.Windows.Forms.SendKeys]::SendWait($SearchKeys)
    Start-Sleep -Milliseconds 400
    $oldClip = $null
    try { $oldClip = [System.Windows.Forms.Clipboard]::GetText() } catch {}
    [System.Windows.Forms.Clipboard]::SetText($RoomName)
    [System.Windows.Forms.SendKeys]::SendWait("^a")
    [System.Windows.Forms.SendKeys]::SendWait("^v")
    Start-Sleep -Milliseconds 600
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    if ($oldClip) { try { [System.Windows.Forms.Clipboard]::SetText($oldClip) } catch {} }
    for ($i = 0; $i -lt 34; $i++) {
        Start-Sleep -Milliseconds 300
        $rh = Find-RoomWindow $RoomName
        if ($rh -ne [IntPtr]::Zero) {
            Log "Da tu mo phong chat."
            return $rh
        }
    }
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
    Log "LOI: khong tu mo duoc phong chat (kiem tra phim tat ChatTabKeys/SearchKeys)."
    return [IntPtr]::Zero
}

function Focus-Window($h) {
    if ([W32]::IsIconic($h)) { [void][W32]::ShowWindow($h, 9) }   # SW_RESTORE
    # Meo Alt: cho phep SetForegroundWindow tu tien trinh nen
    [W32]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
    [W32]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
    [void][W32]::SetForegroundWindow($h)
    Start-Sleep -Milliseconds 600
    return ([W32]::GetForegroundWindow() -eq $h)
}

function Close-ExportDialog($title = $DoneDialogTitle, $before = @(), $roomHandle = [IntPtr]::Zero) {
    try {
        for ($i = 0; $i -lt 20; $i++) {
            $wins = @(Get-KakaoWindows)
            if ($i -eq 0) {
                foreach ($w in $wins) {
                    Log ("cua so: 0x{0:X} '{1}' class={2} {3}x{4}" -f $w.Handle.ToInt64(), $w.Title, $w.Class, $w.W, $w.H)
                }
            }
            $cands = @($wins | Where-Object {
                ($_.Title -eq $title) -or (
                    ($before -notcontains $_.Handle) -and
                    ($_.Handle -ne $roomHandle) -and
                    ($_.Handle -ne $script:mainHandle) -and
                    ($_.W -ge 150 -and $_.W -le 900) -and
                    ($_.H -ge 100 -and $_.H -le 700)
                )
            })
            $closedAny = $false
            foreach ($c in $cands) {
                $hex = "0x{0:X}" -f $c.Handle.ToInt64()
                Log ("thu dong: {0} '{1}' class={2} {3}x{4}" -f $hex, $c.Title, $c.Class, $c.W, $c.H)
                [void][W32]::PostMessage($c.Handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
                Start-Sleep -Milliseconds 500
                if ([W32]::IsWindow($c.Handle) -and [W32]::IsWindowVisible($c.Handle)) {
                    [void](Focus-Window $c.Handle)
                    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
                    Start-Sleep -Milliseconds 500
                    if ([W32]::IsWindow($c.Handle) -and [W32]::IsWindowVisible($c.Handle)) {
                        [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
                        Start-Sleep -Milliseconds 300
                    }
                }
                if ([W32]::IsWindow($c.Handle) -and [W32]::IsWindowVisible($c.Handle)) {
                    Log ("van con: {0}" -f $hex)
                } else {
                    Log ("da dong: {0}" -f $hex)
                    $closedAny = $true
                }
            }
            if ($closedAny) { return $true }
            Start-Sleep -Milliseconds 500
        }
        Log "Khong thay hop thoai xuat xong"
        return $false
    } catch {
        Log ("Loi khi dong hop thoai {0}: {1}" -f $title, $_.Exception.Message)
        return $false
    }
}

# ---------------------------------------------------------------
Log "kakao_export.ps1 $ScriptVer bat dau"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$outFile = Join-Path $OutDir ("KakaoTalk_{0}_auto.txt" -f (Get-Date -Format "yyyyMMdd_HHmmss"))

$script:mainHandle = [IntPtr]::Zero
$script:mainWasVisible = $false
$h = Find-RoomWindow $RoomName
$openedByScript = $false
if ($h -eq [IntPtr]::Zero -and -not $NoAutoOpen) {
    $h = Open-RoomWindow
    if ($h -ne [IntPtr]::Zero) { $openedByScript = $true }
}
if ($h -eq [IntPtr]::Zero) {
    Log "LOI: khong thay cua so phong '$RoomName'. Hay mo phong chat nay tren KakaoTalk PC (co the thu nho)."
    exit 2
}
if (-not (Focus-Window $h)) { Log "LOI: khong dua duoc cua so phong chat len truoc."; exit 3 }

# Ctrl+S -> hop thoai Save As
$before = @(Get-KakaoWindows | ForEach-Object { $_.Handle })
[System.Windows.Forms.SendKeys]::SendWait("^s")
$dlg = [IntPtr]::Zero
for ($i = 0; $i -lt 40; $i++) {
    Start-Sleep -Milliseconds 250
    $fg = [W32]::GetForegroundWindow()
    if ($fg -ne $h -and $fg -ne [IntPtr]::Zero) { $dlg = $fg; break }
}
if ($dlg -eq [IntPtr]::Zero) { Log "LOI: Ctrl+S khong mo hop thoai luu."; exit 4 }
Start-Sleep -Milliseconds 500

# Dan duong dan bang clipboard (tranh Unikey/IME lam sai ky tu khi go phim)
$oldClip = $null
try { $oldClip = [System.Windows.Forms.Clipboard]::GetText() } catch {}
[System.Windows.Forms.Clipboard]::SetText($outFile)
[System.Windows.Forms.SendKeys]::SendWait("%n")      # Alt+N: o File name (hop thoai Windows chuan)
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("^a")
[System.Windows.Forms.SendKeys]::SendWait("^v")
Start-Sleep -Milliseconds 300
[System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
if ($oldClip) { try { [System.Windows.Forms.Clipboard]::SetText($oldClip) } catch {} }

# Cho file duoc ghi xong (kich thuoc khong doi trong 1 giay)
$ok = $false; $last = -1
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 500
    if (Test-Path $outFile) {
        $size = (Get-Item $outFile).Length
        if ($size -gt 0 -and $size -eq $last) { $ok = $true; break }
        $last = $size
    }
}
Close-ExportDialog -before $before -roomHandle $h | Out-Null
if ($openedByScript) {
    [void][W32]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)   # dong phong chat do script mo
    if (-not $script:mainWasVisible -and $script:mainHandle -ne [IntPtr]::Zero) {
        [void][W32]::ShowWindow($script:mainHandle, 6)   # thu nho cua so chinh
    }
} else {
    [void][W32]::ShowWindow($h, 6)   # thu nho lai phong chat
}

if (-not $ok) { Log "LOI: khong thay file $outFile sau 30 giay."; exit 5 }
Log ("Da xuat: {0} ({1:N0} bytes)" -f $outFile, (Get-Item $outFile).Length)

# Don file xuat cu
Get-ChildItem $OutDir -Filter "KakaoTalk_*_auto.txt" |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) } |
    Remove-Item -Force -ErrorAction SilentlyContinue

Write-Output $outFile
exit 0
