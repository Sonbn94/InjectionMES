# IN PDF HƯỚNG DẪN (21/11/2026): HuongDan\HUONG_DAN_KY_THUAT_VIEN.html → HuongDan\HUONG_DAN_KY_THUAT_VIEN.pdf
# Chrome headless qua CDP: Page.printToPDF khổ A4, in cả nền màu (printBackground) – giống bản PDF đã gửi.
# Chạy sau TaoFileGuiDi.ps1:  powershell -ExecutionPolicy Bypass -File CongCu\InPdfHuongDan.ps1
param([string]$Chrome = 'C:\Program Files\Google\Chrome\Application\chrome.exe', [int]$Port = 9334)
$ErrorActionPreference = 'Stop'
$h = Join-Path (Split-Path -Parent $PSScriptRoot) 'HuongDan'
$src = Join-Path $h 'HUONG_DAN_KY_THUAT_VIEN.html'; $dst = Join-Path $h 'HUONG_DAN_KY_THUAT_VIEN.pdf'
$prof = Join-Path $env:TEMP ('pdf_hd_' + [guid]::NewGuid().ToString('N'))
$proc = Start-Process $Chrome -PassThru -ArgumentList @('--headless=new', "--remote-debugging-port=$Port", "--user-data-dir=$prof", '--no-first-run', 'about:blank')
try {
  $tab = $null
  for ($i = 0; $i -lt 40 -and -not $tab; $i++) { Start-Sleep -Milliseconds 250; try { $tab = (Invoke-RestMethod "http://127.0.0.1:$Port/json") | Where-Object { $_.type -eq 'page' } | Select-Object -First 1 } catch { } }
  if (-not $tab) { throw 'Không mở được Chrome headless.' }
  $ws = New-Object System.Net.WebSockets.ClientWebSocket
  $ws.ConnectAsync([Uri]$tab.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
  $script:id = 0
  function Cdp([string]$method, $params = @{}) {
    $script:id++
    $b = [Text.Encoding]::UTF8.GetBytes((@{ id = $script:id; method = $method; params = $params } | ConvertTo-Json -Depth 10 -Compress))
    $ws.SendAsync((New-Object ArraySegment[byte] (, $b)), 'Text', $true, [Threading.CancellationToken]::None).Wait()
    while ($true) {
      $ms = New-Object IO.MemoryStream; $buf = New-Object byte[] 1048576
      do { $r = $ws.ReceiveAsync((New-Object ArraySegment[byte] (, $buf)), [Threading.CancellationToken]::None); $r.Wait(); $ms.Write($buf, 0, $r.Result.Count) } while (-not $r.Result.EndOfMessage)
      $o = [Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json
      if ($o.id -eq $script:id) { if ($o.error) { throw "$method : $($o.error.message)" }; return $o.result }
    }
  }
  Cdp 'Page.enable' | Out-Null
  Cdp 'Page.navigate' @{ url = ('file:///' + $src.Replace('\', '/')) } | Out-Null
  Start-Sleep 4
  $pdf = Cdp 'Page.printToPDF' @{ paperWidth = 8.27; paperHeight = 11.69; printBackground = $true; marginTop = 0.4; marginBottom = 0.4; marginLeft = 0.4; marginRight = 0.4; preferCSSPageSize = $true }
  [IO.File]::WriteAllBytes($dst, [Convert]::FromBase64String($pdf.data))
  Write-Host ('Đã in ' + $dst + ' (' + [math]::Round((Get-Item $dst).Length / 1KB) + ' KB)')
} finally {
  if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
  Start-Sleep 1; Remove-Item -Recurse -Force $prof -ErrorAction SilentlyContinue
}
