#Requires -RunAsAdministrator
# CÀI SAO LƯU TỰ ĐỘNG DATABASE MES – 02:00 mỗi đêm ra E:\MES_Backup, chạy thử 1 lần ngay.
# Kết quả: C:\InjectionMES\KetQua\SaoLuu_ketqua.txt
$ErrorActionPreference = 'Continue'
$Out = 'C:\InjectionMES\KetQua\SaoLuu_ketqua.txt'
New-Item 'C:\InjectionMES\KetQua' -ItemType Directory -Force | Out-Null
Set-Content $Out "CÀI SAO LƯU – $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
function W($t) { Write-Host $t; Add-Content $Out $t -Encoding UTF8 }
$sq = 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE'
function Q($sql) { $o = & $sq -S '.\SQLEXPRESS01' -E -C -W -s ' | ' -Q "SET NOCOUNT ON; $sql" 2>&1 | ForEach-Object { "$_" }; ($o -join "`r`n").TrimEnd() }
$dd = [string](& "$PSScriptRoot\OLuuTru.ps1")   # ổ cứng cố định: E: → D: → ổ khác → C: (không dùng USB)
$Dir = "$dd\MES_Backup"

W '1. Nơi lưu dữ liệu MES:'
W (Q "SELECT name AS TenFile, type_desc AS Loai, physical_name AS DuongDan, CAST(size*8/1024.0 AS decimal(10,1)) AS MB FROM sys.master_files WHERE database_id = DB_ID('MES')")

W '2. Cho tác vụ sao lưu (chạy bằng tài khoản SYSTEM) quyền sao lưu + dọn dữ liệu cũ của database MES:'
W (Q "IF SUSER_ID(N'NT AUTHORITY\SYSTEM') IS NULL CREATE LOGIN [NT AUTHORITY\SYSTEM] FROM WINDOWS; USE MES; IF USER_ID(N'NT AUTHORITY\SYSTEM') IS NULL CREATE USER [NT AUTHORITY\SYSTEM] FOR LOGIN [NT AUTHORITY\SYSTEM]; ALTER ROLE db_owner ADD MEMBER [NT AUTHORITY\SYSTEM]; SELECT 'OK: SYSTEM la db_owner cua MES (chi database MES)'")

W "3. Thư mục $Dir + quyền ghi cho dịch vụ SQL Server 2025:"
New-Item -ItemType Directory -Force $Dir | Out-Null
W ((icacls $Dir /grant 'NT Service\MSSQL$SQLEXPRESS01:(OI)(CI)M' 2>&1) -join ' ')

W '4. Đặt lịch 02:00 mỗi đêm:'
W ((schtasks /Create /TN 'InjectionMES Backup' /TR '"C:\InjectionMES\Database\backup_database.bat"' /SC DAILY /ST 02:00 /RU SYSTEM /RL HIGHEST /F 2>&1) -join ' ')

W '5. Chạy thử ngay...'
$t0 = Get-Date
schtasks /Run /TN 'InjectionMES Backup' | Out-Null
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep 3
    $ti = Get-ScheduledTaskInfo -TaskName 'InjectionMES Backup'
    if ((Get-ScheduledTask -TaskName 'InjectionMES Backup').State -ne 'Running' -and $ti.LastRunTime -ge $t0.AddSeconds(-5)) { break }
}
W "   Kết quả tác vụ: $($ti.LastTaskResult) (0 = thành công), chạy lúc $($ti.LastRunTime), lần tới $($ti.NextRunTime)"
$bak = Get-ChildItem $Dir -Filter 'MES_*.bak' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($bak -and $bak.LastWriteTime -ge $t0.AddSeconds(-5)) {
    W ("   File sao lưu: {0} ({1:N1} MB)" -f $bak.FullName, ($bak.Length / 1MB))
    W ('   Kiểm tra file đọc lại được: ' + (Q "RESTORE VERIFYONLY FROM DISK = N'$($bak.FullName)'"))
} else { W "[LỖI] Không thấy file sao lưu mới trong $Dir." }
W ''
W 'Lịch sử sao lưu (5 lần gần nhất):'
W (Q "SELECT TOP 5 CONVERT(varchar(19), backup_finish_date, 120) AS Luc, CAST(backup_size/1048576.0 AS decimal(10,1)) AS MB, physical_device_name AS DuongDan FROM msdb.dbo.backupset b JOIN msdb.dbo.backupmediafamily f ON f.media_set_id = b.media_set_id WHERE database_name = 'MES' ORDER BY backup_finish_date DESC")
W ''
W "Đã lưu: $Out"
