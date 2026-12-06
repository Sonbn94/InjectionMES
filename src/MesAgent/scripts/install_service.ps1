<#
.SYNOPSIS
    Mẫu cài đặt Windows Task Scheduler cho Always-on MES Agent (Worker 24/7 + Dreaming 02:30 sáng).
    CHỈ CHẠY KHI ANH SƠN ĐÃ DUYỆT TRIỂN KHAI PRODUCTION VÀ ĐÃ TẠO C:\mes_agent\config.json + BIẾN MÔI TRƯỜNG.
#>
[CmdletBinding()]
param(
    [string]$CodeDir = 'C:\InjectionMES\src\MesAgent',
    [string]$DataDir = 'C:\InjectionMES\MesAgent',
    [string]$ConfigPath = 'C:\InjectionMES\MesAgent\config.json',
    [switch]$WhatIfOnly
)

$ErrorActionPreference = 'Stop'
$py = Join-Path $DataDir '.venv\Scripts\python.exe'
if (-not (Test-Path $py)) { throw "Chưa thấy Python venv: $py" }
if (-not (Test-Path (Join-Path $CodeDir 'worker.py'))) { throw "Chưa thấy mã nguồn Agent: $CodeDir\worker.py" }
if (-not (Test-Path $ConfigPath)) { throw "Chưa thấy tệp cấu hình: $ConfigPath (chép từ config.example.json)" }

$workerAct = New-ScheduledTaskAction -Execute $py -Argument "`"$CodeDir\worker.py`" --config `"$ConfigPath`"" -WorkingDirectory $CodeDir
$workerTrg = New-ScheduledTaskTrigger -AtStartup
$workerSet = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Days 0) -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 2)

$dreamAct = New-ScheduledTaskAction -Execute $py -Argument "`"$CodeDir\dreaming_job.py`" --config `"$ConfigPath`"" -WorkingDirectory $CodeDir
$dreamTrg = New-ScheduledTaskTrigger -Daily -At '02:30'
$dreamSet = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 30)

if ($WhatIfOnly) {
    Write-Output "[WhatIf] Sẽ đăng ký Task 'InjectionMES_AgentWorker' (AtStartup) và 'InjectionMES_AgentDreaming' (02:30 hàng ngày)."
    exit 0
}

Register-ScheduledTask -TaskName 'InjectionMES_AgentWorker' -Action $workerAct -Trigger $workerTrg -Settings $workerSet -User 'SYSTEM' -RunLevel Highest -Force | Out-Null
Register-ScheduledTask -TaskName 'InjectionMES_AgentDreaming' -Action $dreamAct -Trigger $dreamTrg -Settings $dreamSet -User 'SYSTEM' -RunLevel Highest -Force | Out-Null
Write-Output 'Đã đăng ký xong 2 tác vụ nền InjectionMES_AgentWorker và InjectionMES_AgentDreaming (02:30).'
