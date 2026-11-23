# Mô hình dữ liệu: Check sheet điện tử

Script: `Database\28_CheckSheet.sql` (chạy lại nhiều lần không lỗi; cấp quyền cho `mes_app`). DB đang cài đặt nên được tự do tạo bảng.

## CsTemplate – loại check sheet
Id, Code (ngắn, duy nhất), Name, DocCode (mã tài liệu, ví dụ PD-PR-010-IJ-003), TargetKind (`Machine` | `Mold` | `Line` | `Other`), TargetList (JSON: danh sách máy chọn hoặc tên line / đối tượng; rỗng = tất cả máy), FillRole, ConfirmRole (`Viewer` / `Supervisor` / `Engineer` / `Admin`; mặc định Supervisor / Engineer), Active, CurrentVerId, Sort, CreatedAt/By.

## CsTemplateVer – phiên bản bất biến
Id, TemplateId, Ver (1, 2, …), Definition (JSON), CreatedAt/By.

```
Definition = {
  slots: [ { key, label, shiftId|null, due: "HH:mm", graceMin: 60 } ],
  items: [ { key, group, text, std, method, type: "sym|num|text",
             symbols: [ { code, label, abnormal } ],      // type = sym; ví dụ O / Δ / X / I
             unit, min|null, max|null,                     // type = num
             photo: "none|always|abnormal", note: "none|abnormal", sort } ],
  notify: { onAbnormal: true, onLate: true }
}
```

Sửa mẫu = thêm một `CsTemplateVer`, đổi `CurrentVerId`. `key` của cột / hạng mục không đổi giữa các phiên bản.

## CsSheet – phiếu
Id, TemplateId, VerId, TargetKind, TargetId (máy / khuôn, null nếu line / khác), TargetLabel (tên tại thời điểm điền), MoldId (khuôn đang lắp lúc điền, tùy chọn), WorkDate, CreatedAt/By. Duy nhất theo (TemplateId, TargetKind, TargetId hoặc TargetLabel, WorkDate).

## CsSlot – một cột của phiếu
SheetId, SlotKey, FilledBy, FilledAt, IsLate (bù), NotApplicable, NaReason, ConfirmedBy, ConfirmedAt, LateReason. Khóa chính (SheetId, SlotKey). Có `ConfirmedAt` = cột bị khóa.

## CsResult – một ô
Id, SheetId, SlotKey, ItemKey, Symbol (null nếu số / văn bản), NumValue, TextValue, Status (`OK` / `NG` / `WARN` / `NA`), Note, FilledBy, FilledAt. Duy nhất (SheetId, SlotKey, ItemKey).

## CsPhoto
Id, ResultId, FileName (tương đối trong PhotoDir\CS), CreatedAt/By. Tối đa 3 ảnh mỗi ô (kiểm ở API).

## CsHistory
Id, At, By, Action (`Edit` | `Unlock` | `Confirm` | `NA` | `Template`), SheetId, SlotKey, ItemKey, OldValue, NewValue, Reason.

## Quan hệ và quy tắc
- Bảng tháng = ghép `CsSheet` + `CsSlot` + `CsResult` của một mẫu / đối tượng trong tháng, nối theo `ItemKey` / `SlotKey` qua các phiên bản.
- Ô trống sau hạn bù = "Không điền" (tính khi hiển thị, không lưu).
- Xóa mẫu: chỉ khi chưa có `CsSheet`; còn lại chỉ tắt.
- Dọn ảnh sau 3 năm: bộ dọn hiện có; `CsPhoto` giữ bản ghi, hiện "ảnh đã dọn".
- Thông báo: sự cố nhận diện bằng khóa `CHK:{SheetId}:{SlotKey}:{ItemKey}` (bất thường) và `LATE:{SheetId}:{SlotKey}` (quá hạn).
