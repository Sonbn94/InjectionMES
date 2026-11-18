#Requires -RunAsAdministrator
# Quay lại tối ưu đợt 2 (20261118_102135). Phần mềm đã GỠ không tự cài lại được.
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\igfxCUIService2.0.0.0' -Name Start -Value 2; Start-Service 'igfxCUIService2.0.0.0' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\TabletInputService' -Name Start -Value 3; Start-Service 'TabletInputService' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\SSDPSRV' -Name Start -Value 3; Start-Service 'SSDPSRV' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\FDResPub' -Name Start -Value 3; Start-Service 'FDResPub' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\fdPHost' -Name Start -Value 3; Start-Service 'fdPHost' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\PcaSvc' -Name Start -Value 3; Start-Service 'PcaSvc' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\DPS' -Name Start -Value 2; Start-Service 'DPS' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\WdiServiceHost' -Name Start -Value 3; Start-Service 'WdiServiceHost' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\WdiSystemHost' -Name Start -Value 3; Start-Service 'WdiSystemHost' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\MSMQ' -Name Start -Value 2; Start-Service 'MSMQ' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\NetTcpPortSharing' -Name Start -Value 2; Start-Service 'NetTcpPortSharing' -ErrorAction SilentlyContinue
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\CDPUserSvc' -Name Start -Value 2
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\WpnUserService' -Name Start -Value 2
New-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'flvga_tray' -Value 'C:\Program Files\Fresco Logic\Fresco Logic USB Display Driver\FL2000\x64\flvga_tray.exe i' -PropertyType String -Force | Out-Null
New-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'Windows Usb Display' -Value 'C:\Program Files\USB Display\WinUsbDisplay.exe' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\.DEFAULT\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'MicrosoftEdgeAutoLaunch_04190EB8CDB66006882B01DBA33F6172' -Value '"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" --no-startup-window --win-session-start' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-19\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-20\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-21-1249610326-895052804-806800756-500\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'MicrosoftEdgeAutoLaunch_98769996E24836F99EC8617644423B4C' -Value '"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" --win-session-start' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-80-1421082958-2220363263-3887300755-450899232-919288563\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-80-3167104152-538753850-3740562306-3444611804-2930262530\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-80-3404462892-1987791245-2451609587-3755554482-3689831200\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-80-3575018351-2371077539-2092805764-3459875447-3459532471\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-80-663494318-1253572787-242506873-826177433-4241614374\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-80-684135558-66954648-645343295-865517114-2956913369\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
New-ItemProperty 'Registry::HKEY_USERS\S-1-5-82-3006700770-424185619-1745488364-794895919-4004696415\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDriveSetup' -Value 'C:\Windows\SysWOW64\OneDriveSetup.exe /thfirstsetup' -PropertyType String -Force | Out-Null
Remove-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' -Name StartupBoostEnabled, BackgroundModeEnabled -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search' -Name AllowCortana, ConnectedSearchUseWeb, DisableWebSearch -ErrorAction SilentlyContinue
Enable-ScheduledTask -TaskPath '\' -TaskName 'OneDrive Reporting Task-S-1-5-21-1249610326-895052804-806800756-1002' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'OneDrive Reporting Task-S-1-5-21-1249610326-895052804-806800756-500' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'OneDrive Standalone Update Task-S-1-5-21-1249610326-895052804-806800756-1001' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'OneDrive Standalone Update Task-S-1-5-21-1249610326-895052804-806800756-1002' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'OneDrive Startup Task-S-1-5-21-1249610326-895052804-806800756-1002' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'OneDrive Startup Task-S-1-5-21-1249610326-895052804-806800756-500' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'MicrosoftEdgeUpdateTaskMachineCore' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'MicrosoftEdgeUpdateTaskMachineUA' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'PlatformExperiencesHelper_Daily' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'PlatformExperiencesHelper_Metrics' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'PlatformExperiencesHelper_OnUnlock' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'update-S-1-5-21-1249610326-895052804-806800756-500' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'update-sys' | Out-Null
Enable-ScheduledTask -TaskPath '\' -TaskName 'User_Feed_Synchronization-{6927D9F3-7A5A-423C-A8C4-527662432439}' | Out-Null
Enable-ScheduledTask -TaskPath '\GoogleSystem\GoogleUpdater\' -TaskName 'GoogleUpdaterTaskSystem159.0.8140.0{5F1E6BFE-1A7E-4F81-A104-7F44C06C7F45}' | Out-Null
Enable-ScheduledTask -TaskPath '\GoogleUserPEH\' -TaskName 'RunPlatformExperienceHelper_Daily' | Out-Null
Copy-Item 'C:\Program Files\GrafanaLabs\grafana\conf\custom.ini.bak_20261118_102135' 'C:\Program Files\GrafanaLabs\grafana\conf\custom.ini' -Force; Restart-Service Grafana -Force
