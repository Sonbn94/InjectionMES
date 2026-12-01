param([string]$Path = '/api/downtime/pending', [string]$Post = $null)
# (01/12/2026) Ví dụ: powershell -NoProfile -File CongCu\MayChuThu\GoiApi.ps1 -Path "/api/overview/plan"  (Git Bash: đặt export MSYS_NO_PATHCONV=1 trước)
# Gọi API máy chủ thử 8099 bằng tài khoản thử (không in mật khẩu). -Post '<json>' để gửi POST.
$tk = @{}; Get-Content C:\InjectionMES\bin\ThuWeb\TAI_KHOAN_THU.txt -Encoding UTF8 | Where-Object { $_ -match '^(UserName|Password)=' } | ForEach-Object { $k, $v = $_ -split '=', 2; $tk[$k] = $v }
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$body = @{ userName = $tk.UserName; password = $tk.Password } | ConvertTo-Json
$null = Invoke-WebRequest http://localhost:8099/api/login -Method POST -Body $body -ContentType 'application/json' -Headers @{ 'X-MES' = '1' } -WebSession $s -UseBasicParsing
$sw = [Diagnostics.Stopwatch]::StartNew()
try {
  if ($Post) { $r = Invoke-WebRequest ("http://localhost:8099" + $Path) -Method POST -Body ([Text.Encoding]::UTF8.GetBytes($Post)) -ContentType 'application/json; charset=utf-8' -Headers @{ 'X-MES' = '1' } -WebSession $s -UseBasicParsing }
  else { $r = Invoke-WebRequest ("http://localhost:8099" + $Path) -WebSession $s -UseBasicParsing }
  "$Path ($($sw.ElapsedMilliseconds) ms): " + [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray())
} catch {
  $resp = $_.Exception.Response; $txt = ''
  if ($resp) { $txt = (New-Object IO.StreamReader($resp.GetResponseStream(), [Text.Encoding]::UTF8)).ReadToEnd() }
  "$Path LỖI HTTP $([int]$resp.StatusCode): $txt"
}
