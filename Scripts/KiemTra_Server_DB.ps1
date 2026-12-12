# KIỂM TRA THÔNG SỐ SERVER + DATABASE MES (chỉ đọc). Kết quả: C:\InjectionMES\KetQua\KiemTra_Server_DB.txt
$Out = 'C:\InjectionMES\KetQua\KiemTra_Server_DB.txt'
New-Item 'C:\InjectionMES\KetQua' -ItemType Directory -Force | Out-Null
Set-Content $Out "KIỂM TRA SERVER + DATABASE – $env:COMPUTERNAME – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
W '==== PHẦN CỨNG'
$cs = Get-CimInstance Win32_ComputerSystem; $os = Get-CimInstance Win32_OperatingSystem; $bios = Get-CimInstance Win32_BIOS
foreach ($c in Get-CimInstance Win32_Processor) { W "CPU: $($c.Name.Trim()) – $($c.NumberOfCores) nhân / $($c.NumberOfLogicalProcessors) luồng, tải $($c.LoadPercentage)%" }
W ("RAM: {0:N1} GB, đang dùng {1:N1} GB | Máy: {2} {3} | BIOS {4}" -f ($cs.TotalPhysicalMemory/1GB), (($os.TotalVisibleMemorySize-$os.FreePhysicalMemory)/1MB), $cs.Manufacturer, $cs.Model, $bios.SMBIOSBIOSVersion)
W ("Windows: {0} {1} build {2} | Khởi động lúc {3:yyyy-MM-dd HH:mm}" -f $os.Caption, $os.OSArchitecture, $os.BuildNumber, $os.LastBootUpTime)
Get-PhysicalDisk -ErrorAction SilentlyContinue | ForEach-Object { W ("Ổ vật lý: {0} {1} {2:N0} GB – {3}" -f $_.FriendlyName, $_.MediaType, ($_.Size/1GB), $_.HealthStatus) }
Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object { W ("Ổ {0} ({1}): trống {2:N1} / {3:N0} GB" -f $_.DeviceID, $_.VolumeName, ($_.FreeSpace/1GB), ($_.Size/1GB)) }
Get-NetAdapter -Physical -ErrorAction SilentlyContinue | ForEach-Object {
  $ip = (Get-NetIPAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).IPAddress -join ','
  W ("Mạng: {0} [{1}] {2} {3} IP={4}" -f $_.Name, $_.InterfaceDescription, $_.Status, $_.LinkSpeed, $ip) }
W ("Nguồn: {0}" -f ((powercfg -getactivescheme) -join ' '))
W ("Múi giờ: {0}" -f (Get-TimeZone).Id)
W ''
W '==== DỊCH VỤ'
Get-Service | Where-Object { $_.Name -match 'SQL|Grafana|MesCollector|InjectionCollector|MesWeb' } | Sort-Object Name | ForEach-Object { W ("{0,-28} {1,-10} {2}" -f $_.Name, $_.Status, $_.StartType) }
W ''
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
$tmp = Join-Path $env:TEMP 'kt_db.txt'
& $sq -S '.\SQLEXPRESS01' -E -C -f 'i:65001,o:65001' -W -s ' | ' -i 'C:\InjectionMES\Scripts\KiemTra_DB.sql' -o $tmp
if (Test-Path $tmp) { Get-Content $tmp -Encoding UTF8 | ForEach-Object { W $_ }; Remove-Item $tmp } else { W "[LỖI] sqlcmd không chạy được (mã $LASTEXITCODE)" }
W ''
W "Đã lưu: $Out"
