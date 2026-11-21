# CHỤP ẢNH HƯỚNG DẪN (21/11/2026) – chụp màn hình app MES cỡ điện thoại 390×844 (ảnh 600×1298) bằng Chrome headless (CDP).
# Dùng với BẢN THỬ (MES_THU + bin\ThuWeb cổng 8099), KHÔNG chụp trên web thật.
# Ví dụ:
#   powershell -ExecutionPolicy Bypass -File CongCu\ChupAnhHuongDan.ps1 -User thu.totruong -Pass ... -Shots @(
#     @{ File = '06_tong_quan.jpg'; Hash = '#overview' },
#     @{ File = '07_menu.jpg'; Hash = '#overview'; Js = "document.querySelector('.menutab').click()" })
#   Mỗi ảnh: File (tên trong HuongDan\KyThuatVien\anh\), Hash (trang), Js (tùy chọn, chạy trước khi chụp), Wait (giây, mặc định 2.5),
#   Login = $false để chụp màn đăng nhập (đăng xuất trước).
param(
  [string]$Base = 'http://localhost:8099',
  [string]$User, [string]$Pass,
  [object[]]$Shots,
  [string]$OutDir = (Join-Path (Split-Path -Parent $PSScriptRoot) 'HuongDan\KyThuatVien\anh'),
  [string]$Chrome = 'C:\Program Files\Google\Chrome\Application\chrome.exe',
  [int]$Port = 9333
)
$ErrorActionPreference = 'Stop'
$prof = Join-Path $env:TEMP ('chup_hd_' + [guid]::NewGuid().ToString('N'))
$proc = Start-Process $Chrome -PassThru -ArgumentList @('--headless=new', "--remote-debugging-port=$Port", "--user-data-dir=$prof", '--no-first-run', '--hide-scrollbars', '--lang=vi', 'about:blank')
try {
  $tab = $null
  for ($i = 0; $i -lt 40 -and -not $tab; $i++) {
    Start-Sleep -Milliseconds 250
    try { $tab = (Invoke-RestMethod "http://127.0.0.1:$Port/json") | Where-Object { $_.type -eq 'page' } | Select-Object -First 1 } catch { }
  }
  if (-not $tab) { throw 'Không mở được Chrome headless.' }
  $ws = New-Object System.Net.WebSockets.ClientWebSocket
  $ws.Options.KeepAliveInterval = [TimeSpan]::FromSeconds(30)
  $ws.ConnectAsync([Uri]$tab.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
  $script:id = 0
  function Cdp([string]$method, $params = @{}) {
    $script:id++
    $msg = @{ id = $script:id; method = $method; params = $params } | ConvertTo-Json -Depth 10 -Compress
    $b = [Text.Encoding]::UTF8.GetBytes($msg)
    $ws.SendAsync((New-Object ArraySegment[byte] (, $b)), 'Text', $true, [Threading.CancellationToken]::None).Wait()
    while ($true) {
      $ms = New-Object IO.MemoryStream; $buf = New-Object byte[] 65536
      do {
        $r = $ws.ReceiveAsync((New-Object ArraySegment[byte] (, $buf)), [Threading.CancellationToken]::None); $r.Wait()
        $ms.Write($buf, 0, $r.Result.Count)
      } while (-not $r.Result.EndOfMessage)
      $o = [Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json
      if ($o.id -eq $script:id) { if ($o.error) { throw "$method : $($o.error.message)" }; return $o.result }
    }
  }
  function Js([string]$code) { (Cdp 'Runtime.evaluate' @{ expression = $code; awaitPromise = $true; returnByValue = $true }).result.value }
  Cdp 'Emulation.setDeviceMetricsOverride' @{ width = 390; height = 844; deviceScaleFactor = (600 / 390); mobile = $true } | Out-Null
  Cdp 'Emulation.setTouchEmulationEnabled' @{ enabled = $true; maxTouchPoints = 5 } | Out-Null
  Cdp 'Emulation.setUserAgentOverride' @{ userAgent = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36' } | Out-Null
  Cdp 'Page.enable' | Out-Null
  Cdp 'Page.navigate' @{ url = "$Base/" } | Out-Null; Start-Sleep 2
  $loggedIn = $false
  foreach ($s in $Shots) {
    $wantLogin = -not ($s.ContainsKey('Login') -and -not $s.Login)
    if ($wantLogin -and -not $loggedIn) {
      $body = (@{ userName = $User; password = $Pass; remember = $false } | ConvertTo-Json -Compress).Replace("'", "\'")
      $st = Js "fetch('/api/login',{method:'POST',headers:{'X-MES':'1','Content-Type':'application/json'},body:'$body'}).then(r=>r.status)"
      if ($st -ne 200) { throw "Đăng nhập thử thất bại ($st)" }
      $loggedIn = $true
    }
    if (-not $wantLogin -and $loggedIn) { Js "fetch('/api/logout',{method:'POST',headers:{'X-MES':'1'}}).then(r=>r.status)" | Out-Null; $loggedIn = $false }
    Cdp 'Page.navigate' @{ url = "$Base/?chup=$([guid]::NewGuid().ToString('N'))$($s.Hash)" } | Out-Null
    Start-Sleep -Milliseconds 2500
    if ($s.Js) { Js $s.Js | Out-Null }
    $w = if ($s.Wait) { $s.Wait } else { 1.2 }; Start-Sleep -Milliseconds ([int]($w * 1000))
    $img = Cdp 'Page.captureScreenshot' @{ format = 'jpeg'; quality = 82 }
    $out = Join-Path $OutDir $s.File
    [IO.File]::WriteAllBytes($out, [Convert]::FromBase64String($img.data))
    Write-Host ("Đã chụp " + $s.File)
  }
  Js "fetch('/api/logout',{method:'POST',headers:{'X-MES':'1'}}).then(r=>r.status)" | Out-Null
} finally {
  if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
  Get-Process chrome -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -like "*$prof*" } | Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep 1; Remove-Item -Recurse -Force $prof -ErrorAction SilentlyContinue
}
