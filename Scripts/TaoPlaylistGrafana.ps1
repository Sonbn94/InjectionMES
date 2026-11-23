# TẠO PLAYLIST "TV xưởng" TRONG GRAFANA (24/11/2026) – tự xoay các dashboard trên màn hình TV.
# Playlist lưu trong cơ sở dữ liệu của Grafana nên phải tạo bằng tài khoản Quản trị Grafana (không nạp được bằng file).
# Chạy: powershell -ExecutionPolicy Bypass -File Scripts\TaoPlaylistGrafana.ps1   (hỏi mật khẩu admin Grafana; không lưu ở đâu)
# Chạy lại được: playlist cùng tên sẽ được cập nhật.
param(
  [string]$Url = 'http://localhost:3000', [string]$User = 'admin', [int]$GiayMoiMan = 30,
  [string[]]$Dashboards = @('mes-andon', 'mes-floor', 'mes-overview', 'mes-checksheet'), [string]$Ten = 'TV xưởng'
)
$ErrorActionPreference = 'Stop'
$sec = Read-Host "Mật khẩu Grafana của '$User'" -AsSecureString
$pw = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec))
$h = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("${User}:$pw")) }
$body = @{ name = $Ten; interval = "${GiayMoiMan}s"; items = @($Dashboards | ForEach-Object { @{ type = 'dashboard_by_uid'; value = $_ } }) } | ConvertTo-Json -Depth 5
$utf8 = [Text.Encoding]::UTF8.GetBytes($body)
$old = Invoke-RestMethod "$Url/api/playlists" -Headers $h | Where-Object { $_.name -eq $Ten } | Select-Object -First 1
if ($old) { $r = Invoke-RestMethod "$Url/api/playlists/$($old.uid)" -Method Put -Headers $h -ContentType 'application/json; charset=utf-8' -Body $utf8; $uid = $old.uid; 'Đã cập nhật playlist.' }
else { $r = Invoke-RestMethod "$Url/api/playlists" -Method Post -Headers $h -ContentType 'application/json; charset=utf-8' -Body $utf8; $uid = $r.uid; 'Đã tạo playlist.' }
$ip = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -like '192.168.*' } | Select-Object -First 1).IPAddress
""
"Mở trên TV (không cần đăng nhập, chế độ kiosk):"
"  http://${ip}:3000/playlists/play/${uid}?kiosk"
"Chỉ một màn Andon:"
"  http://${ip}:3000/d/mes-andon?kiosk"
