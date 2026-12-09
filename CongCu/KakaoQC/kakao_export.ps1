# kakao_export.ps1 - Tu dong xuat chat 1 phong KakaoTalk PC (Ctrl+S) ra file .txt
# Yeu cau:
#   - KakaoTalk PC dang chay, da dang nhap, giao dien English
#   - Cua so phong chat dang MO (co the thu nho), tieu de = $RoomName
#   - May khong bi khoa man hinh (SendKeys khong chay khi khoa)
# Tra ve exit code 0 neu xuat thanh cong, in duong dan file ra stdout.

param(
    [string]$RoomName = "INJECTION & QC TEAM",
    [string]$OutDir   = "E:\KakaoQC\_kakao_export",
    [int]$KeepDays    = 7,
    [string]$DoneDialogTitle = "Export Chats"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class W32 {
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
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

function Log($msg) { [Console]::Error.WriteLine(("[{0}] {1}" -f (Get-Date -Format "HH:mm:ss"), $msg)) }  # stderr -> run.log; stdout chi co duong dan file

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

function Focus-Window($h) {
    if ([W32]::IsIconic($h)) { [void][W32]::ShowWindow($h, 9) }   # SW_RESTORE
    # Meo Alt: cho phep SetForegroundWindow tu tien trinh nen
    [W32]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
    [W32]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
    [void][W32]::SetForegroundWindow($h)
    Start-Sleep -Milliseconds 600
    return ([W32]::GetForegroundWindow() -eq $h)
}

function Close-ExportDialog($title = $DoneDialogTitle) {
    try {
        $kakaoPids = @(Get-Process -Name "KakaoTalk" -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
        if ($kakaoPids.Count -eq 0) {
            Log "Khong thay hop thoai $title (bo qua)."
            return $false
        }
        for ($i = 0; $i -lt 15; $i++) {
            $script:dlgFound = [IntPtr]::Zero
            [W32]::EnumWindows({
                param($h, $p)
                if ([W32]::IsWindowVisible($h)) {
                    $sb = New-Object System.Text.StringBuilder 512
                    [void][W32]::GetWindowText($h, $sb, 512)
                    [uint32]$procId = 0
                    [void][W32]::GetWindowThreadProcessId($h, [ref]$procId)
                    if ($sb.ToString() -eq $title -and $kakaoPids -contains [int]$procId) {
                        $script:dlgFound = $h
                        return $false
                    }
                }
                return $true
            }, [IntPtr]::Zero) | Out-Null
            if ($script:dlgFound -ne [IntPtr]::Zero) {
                [void][W32]::PostMessage($script:dlgFound, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
                Start-Sleep -Milliseconds 300
                Log "Da dong hop thoai $title."
                return $true
            }
            Start-Sleep -Milliseconds 500
        }
        Log "Khong thay hop thoai $title (bo qua)."
        return $false
    } catch {
        Log ("Loi khi dong hop thoai {0}: {1}" -f $title, $_.Exception.Message)
        return $false
    }
}

# ---------------------------------------------------------------
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$outFile = Join-Path $OutDir ("KakaoTalk_{0}_auto.txt" -f (Get-Date -Format "yyyyMMdd_HHmmss"))

$h = Find-RoomWindow $RoomName
if ($h -eq [IntPtr]::Zero) {
    Log "LOI: khong thay cua so phong '$RoomName'. Hay mo phong chat nay tren KakaoTalk PC (co the thu nho)."
    exit 2
}
if (-not (Focus-Window $h)) { Log "LOI: khong dua duoc cua so phong chat len truoc."; exit 3 }

# Ctrl+S -> hop thoai Save As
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
Close-ExportDialog | Out-Null
[void][W32]::ShowWindow($h, 6)   # thu nho lai phong chat

if (-not $ok) { Log "LOI: khong thay file $outFile sau 30 giay."; exit 5 }
Log ("Da xuat: {0} ({1:N0} bytes)" -f $outFile, (Get-Item $outFile).Length)

# Don file xuat cu
Get-ChildItem $OutDir -Filter "KakaoTalk_*_auto.txt" |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) } |
    Remove-Item -Force -ErrorAction SilentlyContinue

Write-Output $outFile
exit 0
