# TẠO SCRIPT NẠP MẪU CHECK SHEET CÓ SẴN (23/11/2026) -> Database\29_CheckSheetMau.sql
# Nguồn: file CHECK_SHEET_KIỂM_TRA_THIẾT_BỊ_HẰNG_NGÀY.xls (23 trang tính) đã rà soát: bỏ trang trùng / mục thừa, sửa chính tả, thêm mục cần thiết.
# Chạy: powershell -ExecutionPolicy Bypass -File CongCu\TaoMauCheckSheet.ps1   (ghi Database\29_CheckSheetMau.sql, UTF-8 BOM, CRLF)
# JSON mẫu sinh ra GIỐNG HỆT dạng chuẩn của máy chủ (CheckSheet.cs NormalizeDef) nên mở ra bấm Lưu không tạo phiên bản mới.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'Database\29_CheckSheetMau.sql'

function JStr([string]$s) {
  if ($null -eq $s) { return 'null' }
  $sb = New-Object Text.StringBuilder; [void]$sb.Append('"')
  foreach ($c in $s.ToCharArray()) {
    switch ($c) {
      '"' { [void]$sb.Append('\"') } '\' { [void]$sb.Append('\\') } "`n" { [void]$sb.Append('\n') } "`r" { [void]$sb.Append('\r') } "`t" { [void]$sb.Append('\t') }
      default { if ([int]$c -lt 32 -or $c -eq '<' -or $c -eq '>' -or $c -eq '&' -or [int]$c -eq 0x2028 -or [int]$c -eq 0x2029) { [void]$sb.Append('\u' + ([int]$c).ToString('x4')) } else { [void]$sb.Append($c) } }
    }
  }
  [void]$sb.Append('"'); $sb.ToString()
}
function JNum($v) { if ($null -eq $v) { 'null' } else { ([double]$v).ToString('R', [Globalization.CultureInfo]::InvariantCulture) } }
function JBool($b) { if ($b) { 'true' } else { 'false' } }

# ---- cột
function Slot($label, $due, $next = $false, $grace = 60, $open = 120) { [pscustomobject]@{ label = $label; due = $due; next = $next; grace = $grace; open = $open } }
# ---- ký hiệu
function Sym($code, $label, $abn = $false) { [pscustomobject]@{ code = $code; label = $label; abn = $abn } }
$SYM_OXDI = @((Sym 'O' 'OK'), (Sym 'Δ' 'Chú ý'), (Sym 'X' 'Hỏng' $true), (Sym 'I' 'Máy dừng'))
$SYM_OX = @((Sym 'O' 'Đạt'), (Sym 'X' 'Không đạt' $true))
$SYM_OKNG = @((Sym 'O' 'OK'), (Sym 'X' 'NG' $true))
$SYM_BQ = @((Sym 'O' 'Tốt'), (Sym 'Δ' 'Chưa đầy đủ'), (Sym 'X' 'Lỗi' $true))
$SYM_PM = @((Sym 'O' 'Đạt'), (Sym 'Δ' 'Chú ý'), (Sym 'X' 'Chưa tiến hành' $true), (Sym 'I' 'Máy dừng'))
$SYM_GATE = @((Sym 'O' 'Bình thường'), (Sym 'X' 'Cần kiểm tra' $true), (Sym 'I' 'Máy dừng'))
$SYM_HOPPER = @((Sym 'D' 'Đủ'), (Sym 'S' 'Sắp hết' $true), (Sym 'H' 'Hết' $true))
# ---- hạng mục
function Item($group, $text, $std = '', $method = '', $type = 'sym', $syms = $null, $unit = '', $min = $null, $max = $null, $photo = 'none', $note = 'none', $opt = $false) {
  [pscustomobject]@{ group = $group; text = $text; std = $std; method = $method; type = $type; syms = $syms; unit = $unit; min = $min; max = $max; photo = $photo; note = $note; opt = $opt }
}
function SItem($group, $text, $std, $method, $syms, $opt = $false) { Item $group $text $std $method 'sym' $syms '' $null $null 'abnormal' 'abnormal' $opt }
function NItem($group, $text, $std, $unit, $min, $max, $photo = 'abnormal') { Item $group $text $std 'Đo bằng thiết bị' 'num' $null $unit $min $max $photo 'abnormal' }
function TItem($group, $text, $opt = $true) { Item $group $text '' '' 'text' $null '' $null $null 'none' 'none' $opt }

$T = New-Object Collections.Generic.List[object]
function Tpl($code, $name, $doc, $kind, $targets, $slots, $items, $sort, $fill = 'Supervisor', $confirm = 'Engineer', $trigger = '') {
  $T.Add([pscustomobject]@{ code = $code; name = $name; doc = $doc; kind = $kind; targets = $targets; slots = $slots; items = $items; sort = $sort; fill = $fill; confirm = $confirm; trigger = $trigger })
}
function Hours($list, $grace = 30, $open = 30) { $r = @(); foreach ($h in $list) { $hh = [int]($h -split ':')[0]; $next = ($h -like '*+'); $d = ($h -replace '\+', ''); $lbl = ('{0}h' -f $hh); $r += (Slot $lbl $d $next $grace $open) }; $r }

# 1. 3D5S ---------------------------------------------------------------------------------------------------------------
Tpl 'CS_3D5S' '3D5S – Kiểm tra 5S hằng ngày' '' 'Other' @('Xưởng ép phun') @((Slot 'Ca ngày' '08:30' $false 90 90), (Slot 'Ca đêm' '20:30' $false 90 90)) @(
  (SItem 'Con người' 'Thực hiện đúng đồng phục công ty quy định; không để móng tay dài, đeo nhẫn hoặc đồng hồ khi làm việc' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Con người' 'Không có vật dụng cá nhân tại vị trí làm việc' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Vệ sinh' 'Đã vệ sinh chỗ làm việc trước khi làm việc' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Vệ sinh' 'Đã vệ sinh thiết bị tại các vị trí công đoạn đầu ca' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Vệ sinh' 'Mặt nền xưởng sạch, không dầu, nước, rác' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Vệ sinh' 'Rác thải, phế liệu được phân loại và bỏ đúng nơi quy định' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Thiết bị' 'Máy móc và Jig đúng kỹ thuật (không cong, vênh, biến dạng)' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Sắp xếp' 'Không còn nguyên vật liệu tồn của ca làm việc trước' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Sắp xếp' 'Sản phẩm sắp xếp đúng vị trí layout tại line (giỏ đựng, miếng xốp...)' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Sắp xếp' 'Dụng cụ vệ sinh để đúng vị trí layout' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'Sắp xếp' 'Bảng hướng dẫn, quy trình làm việc treo đúng vị trí' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (SItem 'An toàn' 'Lối đi, thiết bị chữa cháy và tủ điện không bị cản trở' '' 'Kiểm tra bằng mắt' $SYM_OX),
  (TItem 'Ghi nhận' 'Vấn đề phát sinh')) 10

# 2. Kiểm tra thiết bị hằng ngày – máy phun ép ----------------------------------------------------------------------------
$tb = 'Kiểm tra bằng mắt'
Tpl 'CS_THIETBI' 'Kiểm tra thiết bị hằng ngày – Máy phun ép' 'PD-PR-010-IJ-003' 'Machine' @() @((Slot 'Trong ngày' '10:00' $false 180 120)) @(
  (SItem 'An toàn' 'Nút dừng khẩn cấp hoạt động' 'Hoạt động' 'Bấm thử' $SYM_OXDI),
  (SItem 'An toàn' 'Các cửa an toàn phía bảng thao tác hoạt động' 'Hoạt động' 'Mở / đóng thử' $SYM_OXDI),
  (SItem 'An toàn' 'Interlock của máy gắp sản phẩm (robot) hoạt động' 'Hoạt động' 'Thử' $SYM_OXDI),
  (SItem 'Cơ khí' 'Số lượng sensor đang sử dụng đầy đủ' 'Đầy đủ' $tb $SYM_OXDI),
  (SItem 'Cơ khí' 'Đường ống nước làm mát, hose và dây điện' 'Tốt' $tb $SYM_OXDI),
  (SItem 'Cơ khí' 'Máy không phát ra âm thanh lạ, không rung' 'Tốt' 'Nghe, quan sát' $SYM_OXDI),
  (SItem 'Cơ khí' 'Unit van giảm áp của máy gắp sản phẩm không bị ô nhiễm' 'Không bị' $tb $SYM_OXDI),
  (SItem 'Cơ khí' 'Động tác của Clamper Lever (cần kẹp khuôn) khi thay khuôn' 'Hoạt động' 'Thử' $SYM_OXDI $true),
  (NItem 'Làm mát' 'Áp lực nước ở máy điều nhiệt khuôn' '5 – 8 kg/cm²' 'kg/cm²' 5 8),
  (SItem 'Cảnh báo' 'Đèn cảnh báo hoạt động khi phát hiện sản phẩm lỗi' 'Hoạt động' 'Thử' $SYM_OXDI),
  (SItem 'Thủy lực – khí nén' 'Mức dầu thủy lực đủ, không rò rỉ dầu quanh máy' 'Đủ, không rò' $tb $SYM_OXDI),
  (SItem 'Thủy lực – khí nén' 'Không rò rỉ khí nén, nước làm mát quanh máy' 'Không rò' 'Nghe, quan sát' $SYM_OXDI)) 20

# 3. Tràn nhựa đầu Nozzle ----------------------------------------------------------------------------------------------------
Tpl 'CS_NOZZLE' 'Kiểm tra tràn nhựa ở đầu Nozzle' 'PD-PR-010-IJ-003' 'Machine' @() @((Slot '9h' '09:30' $false 30 30), (Slot '15h30' '16:00' $false 30 30), (Slot '21h' '21:30' $false 30 30), (Slot '3h30' '04:00' $true 30 30)) @(
  (SItem 'Nozzle' 'Đầu Nozzle không bị tràn nhựa' 'Không tràn' $tb $SYM_OKNG)) 21

# 4. Bảo quản khuôn hằng ngày ---------------------------------------------------------------------------------------------------
Tpl 'CS_BAOQUAN' 'Bảo quản khuôn hằng ngày' 'PD-PR-010-IJ-001' 'Machine' @() (Hours @('09:00', '11:00', '13:00', '15:00', '17:00', '19:00', '21:00', '23:00', '01:00+', '03:00+', '05:00+', '07:00+') 60 30) @(
  (SItem 'Đầu ca' 'Tẩy ố bẩn bề mặt khuôn bằng nước rửa khuôn trước khi làm việc' 'Sạch' 'Kiểm tra bằng mắt' $SYM_BQ $true),
  (SItem 'Đầu ca' 'Máy điều chỉnh nhiệt độ khuôn hoạt động bình thường' 'Hoạt động' 'Kiểm tra bằng mắt' $SYM_BQ $true),
  (SItem 'Khuôn' 'Ma sát của 4 khóa khuôn (urethane): thay khi mòn, hư' 'Không mòn' 'Kiểm tra bằng mắt, tay' $SYM_BQ),
  (SItem 'Khuôn' 'Thanh đẩy hàng (ejector) hoạt động tốt, không có tiếng ồn bất thường' 'Êm' 'Nghe, quan sát' $SYM_BQ),
  (SItem 'Khuôn' 'Bộ phận định vị khuôn sạch, hoạt động êm; chỗ hư thì rửa và bôi mỡ bò' 'Sạch, đủ mỡ' 'Kiểm tra bằng mắt' $SYM_BQ)) 30

# 5. PM khuôn theo giờ --------------------------------------------------------------------------------------------------------------
Tpl 'CS_PMKHUON' 'PM khuôn – Kiểm tra, vệ sinh theo giờ' 'PD-PR-010-IJ-003' 'Machine' @() (Hours @('08:00', '09:00', '10:00', '11:00', '12:00', '13:00', '14:00', '15:00', '16:00', '17:00', '18:00', '19:00', '20:00', '21:00', '22:00', '23:00', '00:00+', '01:00+', '02:00+', '03:00+', '04:00+', '05:00+', '06:00+', '07:00+') 30 30) @(
  (SItem 'PM khuôn' 'Kiểm tra PM, vệ sinh khuôn' 'Hoạt động' 'Kiểm tra bằng mắt' $SYM_PM)) 31

# 6. Máy cắt / khoan gate -------------------------------------------------------------------------------------------------------------
$slotDay = @((Slot 'Trong ngày' '10:00' $false 180 120))
Tpl 'CS_GATE' 'Máy cắt / khoan gate' 'PD-PR-010-IJ-005' 'Other' @('Máy cắt gate') $slotDay @(
  (SItem 'Cơ khí' 'Liên kết với phần kết nối chắc chắn' '' $tb $SYM_GATE),
  (SItem 'Cơ khí' 'Cố định chắc chắn (bắt chặt)' '' $tb $SYM_GATE),
  (SItem 'Cơ khí' 'Sensor tác động bình thường (đèn đỏ sáng là bình thường)' '' $tb $SYM_GATE),
  (SItem 'Cơ khí' 'Không có âm thanh lạ, chấn động ở bộ phận truyền lực khi chạy' '' 'Nghe, quan sát' $SYM_GATE),
  (NItem 'Khí nén' 'Áp suất khí nén' '7 ± 3 kgf/cm² (0,4 – 1,0 MPa)' 'kgf/cm²' 4 10),
  (SItem 'Khí nén' 'Không rò rỉ khí' '' 'Nghe' $SYM_GATE),
  (SItem 'Dao cắt' 'Độ lệch của dao trên máy cắt gate không bất thường' '' 'Thử bằng tay' $SYM_GATE),
  (SItem 'Dao cắt' 'Tiếp xúc giữa sản phẩm và Jig đúng' '' $tb $SYM_GATE),
  (NItem 'Dao cắt' 'Số shot dao đã dùng' 'Thay dao mới khi đạt 500.000 shot' 'shot' 0 499999)) 40

# 7. Jig kiểm tra insert ---------------------------------------------------------------------------------------------------------------
Tpl 'CS_JIG' 'Jig kiểm tra insert' 'PD-PR-010-IJ-004' 'Other' @('Jig kiểm tra insert') $slotDay @(
  (SItem 'Cơ khí' 'Liên kết với phần kết nối chắc chắn' '' $tb $SYM_GATE),
  (SItem 'Cơ khí' 'Cố định chắc chắn (bắt chặt)' '' $tb $SYM_GATE),
  (SItem 'Cơ khí' 'Sensor tác động bình thường (đèn đỏ sáng là bình thường)' '' $tb $SYM_GATE),
  (SItem 'Cơ khí' 'Không có âm thanh lạ, chấn động ở bộ phận truyền lực khi chạy' '' 'Nghe, quan sát' $SYM_GATE),
  (SItem 'Khí nén' 'Áp suất không khí đủ' '' $tb $SYM_GATE),
  (SItem 'Khí nén' 'Không rò rỉ khí' '' 'Nghe' $SYM_GATE),
  (SItem 'Vận hành' 'Công tắc máy hoạt động' '' 'Thử bằng tay' $SYM_GATE)) 41

# 8. Máy sanding --------------------------------------------------------------------------------------------------------------------------
Tpl 'CS_SANDING' 'Máy sanding' '' 'Other' @('Máy sanding') $slotDay @(
  (SItem 'An toàn' 'Nút dừng khẩn cấp hoạt động' 'Hoạt động' 'Bấm thử' $SYM_OXDI),
  (SItem 'An toàn' 'Các cửa an toàn phía bảng thao tác đóng kín' 'Đóng kín' $tb $SYM_OXDI),
  (SItem 'Cơ khí' 'Đường ống hơi, hose và dây điện' 'Tốt' $tb $SYM_OXDI),
  (SItem 'Cơ khí' 'Máy không phát ra âm thanh lạ, không rung' 'Tốt' 'Nghe, quan sát' $SYM_OXDI),
  (SItem 'Cơ khí' 'Rail băng tải hoạt động' 'Tốt' $tb $SYM_OXDI),
  (NItem 'Sanding' 'Áp lực sanding' '1 – 5 kg/cm²' 'kg/cm²' 1 5),
  (SItem 'Sanding' 'Motor kết nối vòi phun' 'Tốt' $tb $SYM_OXDI),
  (SItem 'Sanding' 'Động tác của vòi phun sanding' 'Hoạt động tốt' $tb $SYM_OXDI),
  (SItem 'Sanding' 'Hệ thống hút bụi hoạt động, không tồn bụi' 'Tốt' $tb $SYM_OXDI)) 42

# 9-10. Nhiệt độ bracket W2019 / A600 ---------------------------------------------------------------------------------------------
$brSlots = @((Slot '9h' '09:00' $false 60 60), (Slot '15h' '15:00' $false 60 60), (Slot '21h' '21:00' $false 60 60), (Slot '3h' '03:00' $true 60 60))
Tpl 'CS_BRK_W2019' 'Nhiệt độ bracket W2019 (Upper Insert)' 'PD-PR-010-IJ-008' 'Other' @('CVT1', 'CVT2') $brSlots @(
  (NItem 'Nhiệt độ' 'Nhiệt độ bracket ở khuôn sau khi Robot xong' '150 °C ± 10 °C' '°C' 140 160)) 50
Tpl 'CS_BRK_A600' 'Nhiệt độ bracket A600P (Rear)' 'PD-PR-010-IJ-008' 'Other' @('CVT1', 'CVT2') $brSlots @(
  (NItem 'Nhiệt độ' 'Nhiệt độ bracket ở khuôn sau khi Robot xong' '140 °C ± 10 °C' '°C' 130 150)) 51

# 12. Mức nhựa tồn trên hopper -------------------------------------------------------------------------------------------------------
Tpl 'CS_HOPPER' 'Mức nhựa tồn trên hopper' 'PD-PR-010-IJ-011' 'Machine' @() @((Slot '9h' '09:00' $false 60 60), (Slot '13h' '13:00' $false 60 60), (Slot '18h' '18:00' $false 60 60), (Slot '21h' '21:00' $false 60 60), (Slot '1h' '01:00' $true 60 60), (Slot '6h' '06:00' $true 60 60)) @(
  (TItem 'Nhựa' 'Loại nhựa'), (TItem 'Nhựa' 'Tên nhựa'), (TItem 'Nhựa' 'Màu sắc'),
  (Item 'Hopper' 'Mức nhựa tồn trên hopper' 'Đủ nhựa, tránh để hết' 'Kiểm tra bằng mắt' 'sym' $SYM_HOPPER '' $null $null 'none' 'abnormal'),
  (TItem 'Ghi nhận' 'Hạng mục phát sinh')) 60

# 13. Sấy nhựa hằng ngày -----------------------------------------------------------------------------------------------------------------
$stdT = 'PC+GF 100–120; PC 100–120; PC+ABS 90–110; PMMA 80–100; TPEE 80–100; PBT+GF 90–100; MPPO 100–120; Urethane 70–90; PS 70–90; PC121R-11012 100–120 (°C)'
$stdH = 'PC+GF 4–5; PC 4–5; PC+ABS 4–5; PMMA ≥ 8; TPEE 3–4; PBT+GF 3–5; MPPO 3–4; Urethane 2–3 (giờ)'
Tpl 'CS_SAY' 'Sấy nhựa hằng ngày (máy hút ẩm)' 'PD-PR-010-IJ-015' 'Other' @('Máy sấy 1', 'Máy sấy 2', 'Máy sấy 3', 'Máy sấy 4') @((Slot '10h' '10:00' $false 120 120)) @(
  (TItem 'Nhựa' 'Loại nhựa đang sấy' $false),
  (Item 'Nhiệt độ' 'Nhiệt độ sấy cài đặt' $stdT 'Đọc trên máy sấy' 'num' $null '°C' $null $null 'none' 'none'),
  (Item 'Nhiệt độ' 'Nhiệt độ sấy hiện tại' $stdT 'Đọc trên máy sấy' 'num' $null '°C' $null $null 'none' 'none'),
  (TItem 'Thời gian' 'Giờ bắt đầu sấy' $false),
  (TItem 'Thời gian' 'Giờ bắt đầu chạy' $false),
  (Item 'Đánh giá' 'Đạt tiêu chuẩn nhiệt độ và thời gian sấy của loại nhựa' $stdH 'So với tiêu chuẩn' 'sym' $SYM_OX '' $null $null 'abnormal' 'abnormal')) 61

# 14. Nhiệt độ xi lanh (CTQ) ----------------------------------------------------------------------------------------------------------
$xl = @(); 1..7 | % { $xl += (Item 'Vị trí' ('Vị trí ' + $_ + ' – cài đặt') '' 'Đọc trên màn hình máy' 'num' $null '°C' $null $null 'none' 'none') ; $xl += (Item 'Vị trí' ('Vị trí ' + $_ + ' – thực tế') '' 'Đọc trên màn hình máy' 'num' $null '°C' $null $null 'none' 'none') }
Tpl 'CS_XILANH' 'Nhiệt độ xi lanh hằng ngày (CTQ)' '' 'Machine' @() @((Slot 'Ca ngày' '10:00' $false 120 120), (Slot 'Ca đêm' '22:00' $false 120 120)) $xl 62

# 15. Kiểm tra sau thay khuôn (bắt buộc sau khi lắp khuôn; điền bất kỳ lúc nào, không tính quá hạn theo giờ) ----------------------------
Tpl 'CS_SAUTHAYKHUON' 'Kiểm tra sau thay khuôn' '' 'Machine' @() @((Slot 'Sau thay khuôn' '00:00' $false 0 1440)) @(
  (SItem 'Lắp khuôn' 'Khuôn lắp chắc, đúng vị trí, kẹp khuôn đủ lực' '' $tb $SYM_OXDI),
  (SItem 'Lắp khuôn' 'Đường nước làm mát khuôn nối đúng, không rò rỉ' '' $tb $SYM_OXDI),
  (SItem 'Lắp khuôn' 'Đường dầu / khí và sensor của khuôn nối đúng' '' $tb $SYM_OXDI),
  (SItem 'Khuôn' 'Bề mặt khuôn sạch, đã bôi mỡ / chống gỉ đủ' '' $tb $SYM_OXDI),
  (SItem 'Điều kiện' 'Đã nạp điều kiện đúc đúng theo khuôn này (so với bản chuẩn)' '' 'Đối chiếu màn hình máy' $SYM_OXDI),
  (NItem 'Điều kiện' 'Nhiệt độ khuôn đạt trước khi chạy' '' '°C' $null $null 'none'),
  (Item 'Sản phẩm mẫu' 'Sản phẩm mẫu đầu đạt (ngoại quan, kích thước)' '' 'Kiểm tra bằng mắt, dưỡng' 'sym' $SYM_OXDI '' $null $null 'always' 'abnormal')) 70 'Supervisor' 'Engineer' 'moldchange'

# ---- sinh SQL ---------------------------------------------------------------------------------------------------------------------------
function DefJson($t) {
  $slots = @(); $i = 0
  foreach ($s in $t.slots) { $i++; $slots += ('{"key":' + (JStr "s$i") + ',"label":' + (JStr $s.label) + ',"due":' + (JStr $s.due) + ',"nextDay":' + (JBool $s.next) + ',"grace":' + $s.grace + ',"openBefore":' + $s.open + '}') }
  $items = @(); $i = 0
  foreach ($it in $t.items) {
    $i++; $syms = @()
    if ($it.type -eq 'sym') { foreach ($y in $it.syms) { $syms += ('{"code":' + (JStr $y.code) + ',"label":' + (JStr $y.label) + ',"abnormal":' + (JBool $y.abn) + '}') } }
    $items += ('{"key":' + (JStr "i$i") + ',"group":' + (JStr $it.group) + ',"text":' + (JStr $it.text) + ',"std":' + (JStr $it.std) + ',"method":' + (JStr $it.method) + ',"type":' + (JStr $it.type) + ',"symbols":[' + ($syms -join ',') + '],"unit":' + (JStr $it.unit) + ',"min":' + (JNum $it.min) + ',"max":' + (JNum $it.max) + ',"photo":' + (JStr $it.photo) + ',"note":' + (JStr $it.note) + ',"optional":' + (JBool $it.opt) + '}')
  }
  '{"slots":[' + ($slots -join ',') + '],"items":[' + ($items -join ',') + '],"notify":{"onAbnormal":true,"onLate":true}' + $(if ($t.trigger) { ',"trigger":' + (JStr $t.trigger) } else { '' }) + '}'
}
function Q([string]$s) { "N'" + $s.Replace("'", "''") + "'" }

$sql = New-Object Text.StringBuilder
[void]$sql.AppendLine('/* 29_CheckSheetMau.sql – (23/11/2026) Nạp các mẫu check sheet đang dùng (rà soát từ file CHECK_SHEET_KIỂM_TRA_THIẾT_BỊ_HẰNG_NGÀY.xls).')
[void]$sql.AppendLine('   Mỗi mẫu được nạp ở trạng thái TẮT; chỉ nạp nếu chưa có mã đó (chạy lại nhiều lần không sao, không ghi đè mẫu đã sửa).')
[void]$sql.AppendLine('   Bật từng mẫu ở Quản trị -> Mẫu check sheet khi bắt đầu dùng; chỉnh danh sách máy / line, giờ hạn nếu khác thực tế.')
[void]$sql.AppendLine('   Sinh bởi CongCu\TaoMauCheckSheet.ps1 – sửa nội dung ở đó rồi chạy lại, không sửa tay file này. */')
[void]$sql.AppendLine('USE MES;')
[void]$sql.AppendLine('GO')
foreach ($t in $T) {
  $tl = if ($t.targets.Count -gt 0) { '[' + (($t.targets | % { JStr $_ }) -join ',') + ']' } else { $null }
  $tlSql = if ($tl) { Q $tl } else { 'NULL' }
  $doc = if ($t.doc) { Q $t.doc } else { 'NULL' }
  [void]$sql.AppendLine("IF OBJECT_ID(N'dbo.CsTemplate') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.CsTemplate WHERE Code = $(Q $t.code))")
  [void]$sql.AppendLine('BEGIN')
  [void]$sql.AppendLine('    DECLARE @t int, @v int;')
  [void]$sql.AppendLine("    INSERT dbo.CsTemplate (Code, Name, DocCode, TargetKind, TargetList, FillRole, ConfirmRole, Active, Sort, CreatedBy) VALUES ($(Q $t.code), $(Q $t.name), $doc, '$($t.kind)', $tlSql, '$($t.fill)', '$($t.confirm)', 0, $($t.sort), N'seed');")
  [void]$sql.AppendLine('    SET @t = SCOPE_IDENTITY();')
  [void]$sql.AppendLine("    INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) VALUES (@t, 1, $(Q (DefJson $t)), N'seed');")
  [void]$sql.AppendLine('    SET @v = SCOPE_IDENTITY();')
  [void]$sql.AppendLine('    UPDATE dbo.CsTemplate SET CurrentVerId = @v WHERE Id = @t;')
  [void]$sql.AppendLine('END')
  [void]$sql.AppendLine('GO')
}
[void]$sql.AppendLine("PRINT N'29_CheckSheetMau: xong ($($T.Count) mẫu)';")
[void]$sql.AppendLine('GO')
$text = ($sql.ToString() -replace "`r?`n", "`r`n")
[IO.File]::WriteAllText($out, $text, (New-Object Text.UTF8Encoding($true)))
"Đã ghi $out ($($T.Count) mẫu, $([Math]::Round($text.Length / 1KB)) KB)"
