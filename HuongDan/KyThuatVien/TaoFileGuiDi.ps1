# Gộp HuongDan.html + ảnh trong thư mục anh\ thành 1 file duy nhất (ảnh nhúng sẵn) để gửi Zalo / email / in.
# Chạy: chuột phải → Run with PowerShell, hoặc: powershell -ExecutionPolicy Bypass -File TaoFileGuiDi.ps1
# Kết quả: ..\HUONG_DAN_KY_THUAT_VIEN.html
# Sửa hướng dẫn: sửa HuongDan.html / thay ảnh trong anh\ (giữ tên file) rồi chạy lại script này.
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$html = [IO.File]::ReadAllText((Join-Path $dir 'HuongDan.html'), [Text.Encoding]::UTF8)
$html = [regex]::Replace($html, 'src="anh/([^"]+)"', {
  param($m)
  $p = Join-Path $dir ('anh\' + $m.Groups[1].Value)
  $mime = if ($p -like '*.png') { 'image/png' } else { 'image/jpeg' }
  'src="data:' + $mime + ';base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($p)) + '"'
})
$out = Join-Path (Split-Path -Parent $dir) 'HUONG_DAN_KY_THUAT_VIEN.html'
[IO.File]::WriteAllText($out, $html, (New-Object Text.UTF8Encoding $false))
Write-Host ('Đã tạo ' + $out + ' (' + [math]::Round((Get-Item $out).Length / 1KB) + ' KB)')
# bản trong app MES (Menu → Hướng dẫn sử dụng): tách ảnh tĩnh /huongdan-img/ + lazy-load để mở nhanh trên 4G/VPN.
# Lên server: đóng gói CapNhat\<gói>\Web\wwwroot\huongdan.html + huongdan-img\ như mọi file web khác.
$rawHtml = [IO.File]::ReadAllText((Join-Path $dir 'HuongDan.html'), [Text.Encoding]::UTF8)
$webHtml = [regex]::Replace($rawHtml, '<img\s+([^>]*?)src="anh/([^"]+)"([^>]*)>', {
  param($m)
  $before = $m.Groups[1].Value
  $file = $m.Groups[2].Value
  $after = $m.Groups[3].Value
  $extra = if (($before + $after) -match 'loading=') { '' } else { ' loading="lazy" decoding="async"' }
  '<img ' + $before + 'src="/huongdan-img/' + $file + '"' + $extra + $after + '>'
})
$anhSrc = Join-Path $dir 'anh'
$repo = Split-Path -Parent (Split-Path -Parent $dir)
foreach ($w in @('src\MesWeb\wwwroot')) {
  $t = Join-Path $repo $w
  if (Test-Path $t) {
    $imgDst = Join-Path $t 'huongdan-img'
    if (-not (Test-Path $imgDst)) { New-Item -ItemType Directory -Path $imgDst | Out-Null }
    Copy-Item (Join-Path $anhSrc '*') $imgDst -Force
    [IO.File]::WriteAllText((Join-Path $t 'huongdan.html'), $webHtml, (New-Object Text.UTF8Encoding $false))
    Write-Host ('Đã xuất bản web nhẹ ' + $t + '\huongdan.html (' + [math]::Round((Get-Item (Join-Path $t 'huongdan.html')).Length / 1KB, 1) + ' KB) + huongdan-img\')
  }
}
