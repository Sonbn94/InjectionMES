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
# bản trong app MES (Menu → Hướng dẫn sử dụng): src\MesWeb\wwwroot\huongdan.html + Web\wwwroot\huongdan.html (bản chạy).
# Lên server: đóng gói CapNhat\<gói>\Web\wwwroot\huongdan.html như mọi file web khác.
$repo = Split-Path -Parent (Split-Path -Parent $dir)
foreach ($w in @('src\MesWeb\wwwroot', 'Web\wwwroot')) {
  $t = Join-Path $repo $w
  if (Test-Path $t) { Copy-Item $out (Join-Path $t 'huongdan.html') -Force; Write-Host ('Đã chép vào ' + $t + '\huongdan.html') }
}
