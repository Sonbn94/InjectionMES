# CHỌN Ổ LƯU DỮ LIỆU (ảnh, báo cáo, sao lưu) – in ra chữ ổ, ví dụ "D:".
# Chỉ lấy ổ cứng CỐ ĐỊNH (DriveType 3) – bỏ qua USB / CD / ổ mạng, để sao lưu không ghi nhầm ra USB.
# Thứ tự ưu tiên: E: → D: → ổ khác (lớn nhất) → C: (không có ổ nào khác).
$d = Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' |
    Where-Object { $_.DeviceID -ne 'C:' } |
    Sort-Object @{ Expression = { if ($_.DeviceID -eq 'E:') { 0 } elseif ($_.DeviceID -eq 'D:') { 1 } else { 2 } } }, @{ Expression = 'Size'; Descending = $true } |
    Select-Object -First 1
if ($d) { $d.DeviceID } else { 'C:' }
