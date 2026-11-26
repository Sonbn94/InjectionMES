# XUẤT BỘ DỮ LIỆU HUẤN LUYỆN đọc số bộ đếm khuôn (19/11/2026)
# Lấy mọi lần ghi số đếm có ảnh (view dbo.vw_OcrDataset – Database\23_DuLieuOcr.sql) → thư mục:
#   <Dich>\DuLieuOCR_<ngày giờ>\anh\    ảnh gốc (1600 px)
#                              \vungso\  ảnh cắt vùng màn số (384 px, đã nắn thẳng) – mẫu chính để huấn luyện
#                              \nhan.csv nhãn: file ảnh, file vùng số, số đếm (nhãn), nhãn tin cậy, serial bộ đếm, lóa, độ nét, tọa độ…
# Chỉ ĐỌC dữ liệu MES, không sửa gì. Chạy trên server:  powershell -ExecutionPolicy Bypass -File CongCu\XuatDuLieuOCR.ps1 [-Dich E:\MES_DuLieuOCR] [-TuNgay 2026-11-01]
param([string]$Dich = 'E:\MES_DuLieuOCR', [string]$TuNgay = '2000-01-01', [string]$Server = 'localhost\SQLEXPRESS01', [string]$Db = 'MES', [string]$AnhDir = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# thư mục ảnh (gốc, đường dẫn trong DB là BoDemShot\yyyy\MM\…): AnhDir trong Web\MesWeb.exe.config;
# chưa ghi thì MES_Anh cùng chỗ với PhotoDir cũ, mặc định D:\MES_Anh
$photoDir = 'D:\MES_Anh'
$cfg = Join-Path $root 'Web\MesWeb.exe.config'
if ($AnhDir) { $photoDir = $AnhDir } elseif (Test-Path $cfg) {
  $x = [xml](Get-Content $cfg -Raw -Encoding UTF8); $a = $x.configuration.appSettings.add
  $n = $a | Where-Object { $_.key -eq 'AnhDir' }; $o = $a | Where-Object { $_.key -eq 'PhotoDir' }
  if ($n -and $n.value) { $photoDir = $n.value } elseif ($o -and $o.value) { $photoDir = Join-Path (Split-Path $o.value -Parent) 'MES_Anh' } }

$cn = New-Object System.Data.SqlClient.SqlConnection "Data Source=$Server;Initial Catalog=$Db;Integrated Security=True;Application Name=XuatDuLieuOCR"
$cn.Open()
$cmd = $cn.CreateCommand()
$cmd.CommandText = "SELECT * FROM dbo.vw_OcrDataset WHERE ReadAt >= @f ORDER BY ReadAt, Id"
[void]$cmd.Parameters.AddWithValue('@f', [datetime]$TuNgay)
$t = New-Object System.Data.DataTable; (New-Object System.Data.SqlClient.SqlDataAdapter $cmd).Fill($t) | Out-Null; $cn.Close()

$out = Join-Path $Dich ('DuLieuOCR_' + (Get-Date -Format 'yyyyMMdd_HHmm'))
New-Item -ItemType Directory -Force (Join-Path $out 'anh'), (Join-Path $out 'vungso') | Out-Null
function Csv($v) { if ($v -is [DBNull] -or $null -eq $v) { return '' }; $s = [string]$v; if ($v -is [datetime]) { $s = $v.ToString('yyyy-MM-dd HH:mm') }; if ($v -is [decimal]) { $s = $v.ToString([Globalization.CultureInfo]::InvariantCulture) }; '"' + $s.Replace('"', '""') + '"' }
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('id,anh,vungso,nhan,nhan_tin_cay,bo_dem_ve_0,du_kien,trang_thai,serial_bo_dem,loa,do_net,khuon,ma_tai_san,loai,luc,nguoi_ghi,toa_do')
$nAnh = 0; $nCrop = 0; $thieu = 0
foreach ($r in $t.Rows) {
  $anh = ''; $crop = ''
  $src = Join-Path $photoDir $r.PhotoFile
  if (Test-Path $src) { $anh = 'anh/' + $r.Id + '.jpg'; Copy-Item $src (Join-Path $out $anh); $nAnh++ } else { $thieu++ }
  if (-not ($r.CropFile -is [DBNull])) { $cs = Join-Path $photoDir $r.CropFile; if (Test-Path $cs) { $crop = 'vungso/' + $r.Id + '.jpg'; Copy-Item $cs (Join-Path $out $crop); $nCrop++ } }
  $lines.Add((@($r.Id, $anh, $crop, $r.Label, $r.NhanTinCay, [int][bool]$r.IsReset, $r.ExpectedValue, $r.Status, $r.CounterSerial, $r.Glare, $r.Sharp, $r.MoldCode, $r.AssetCode, $r.Kind, $r.ReadAt, $r.CreatedBy, $r.Geo) | ForEach-Object { Csv $_ }) -join ',')
}
[IO.File]::WriteAllLines((Join-Path $out 'nhan.csv'), $lines, (New-Object Text.UTF8Encoding $true))
@"
Bộ dữ liệu huấn luyện đọc số bộ đếm khuôn – xuất $(Get-Date -Format 'dd/MM/yyyy HH:mm') từ MES ($Db).
Số mẫu: $($t.Rows.Count) · có ảnh gốc: $nAnh · có ảnh vùng số: $nCrop · ảnh đã bị xóa / thiếu: $thieu
nhan.csv: nhan = số người nhập; nhan_tin_cay = 1 khi trạng thái OK / Đã xác nhận (0 = lệch chờ xác nhận – kiểm tra trước khi dùng);
loa > 0.02 = vùng số bị lóa; toa_do = JSON góc tem QR + vùng số trong ảnh gốc (để cắt lại).
Dùng vungso/*.jpg + cột nhan để huấn luyện; ảnh gốc để cắt lại khi cần.
"@ | Set-Content (Join-Path $out 'DOC_TOI.txt') -Encoding UTF8
"Đã xuất $($t.Rows.Count) mẫu ($nCrop ảnh vùng số) vào $out"
