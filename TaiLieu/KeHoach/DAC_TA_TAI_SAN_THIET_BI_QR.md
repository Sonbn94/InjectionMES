# Đặc tả: Tem QR tài sản, báo hỏng, sửa chữa và bảo trì thiết bị

Ngày ghi: 16/12/2026 · Trạng thái: **ĐỂ LÀM SAU – chưa duyệt làm, chưa sửa code, chưa có mẫu màn hình.**
Nguồn: trao đổi với anh Sơn 16/12/2026. Mục nào là đề xuất của Claude thì ghi rõ "(đề xuất)".
Liên quan: `KE_HOACH_CHECKSHEET_THIET_BI.md`, `PHUONG_AN_KPI_THIET_BI_3_NAM.md`, `.claude\skills\van-hanh-xuong\references\TO_CHUC.md`.

## 1. Mục tiêu
1. Mỗi thiết bị phụ trợ có mã và tem QR riêng; quét tem ra hồ sơ và lịch sử sửa chữa, bảo trì.
2. Trưởng ca, kỹ thuật chụp ảnh báo hỏng được ngay tại máy.
3. Một lỗi theo dõi từ lúc báo tới lúc xong, không sinh việc trùng mỗi ca.
4. Biết thiết bị nào hỏng nhiều, chờ sửa bao lâu.

## 2. Hiện trạng (đo 16/12/2026, 17:40)
| Việc | Số liệu |
|---|---|
| Phiếu check sheet thiết bị ca ngày 16/12 | 34 phiếu, tất cả do tài khoản Quản trị điền |
| Tài khoản bộ phận TB | 3, chưa đăng nhập lần nào |
| Lỗi đang mở | 13, chưa ai nhận; 10 lỗi là thiếu máy nước (máy nước hỏng chờ sửa) |
| Không quét QR / điền quá nhanh | 12 / 11 trên 34 phiếu |
| Thông báo `CHECK_NG`, `CHECK_LATE` | Đang tắt |

Điểm lệch trong code hiện tại:
- Chỉ bộ phận TB (từ Tổ trưởng) và Quản trị điền được phiếu thiết bị, nên người khác không có chỗ chụp ảnh báo hỏng: `CheckSheet.cs` `CanFill`.
- Duyệt đóng chỉ cho TB và Quản trị, không có trưởng ca: `CheckSheet.AdminStats.cs` `ActionUpdate` (`approve`, `reject`). MES không có vai trò hay nhãn nào phân biệt trưởng ca.
- Việc NG chỉ chống trùng trong cùng phiếu + ca + hạng mục: `CheckSheet.AdminStats.cs` `SyncActions`. Ca sau chấm NG lại thì sinh việc mới và bắt chụp ảnh lại.
- Không có trạng thái chờ sửa; lỗi `EQUIPMENT` không có hạn, chỉ `5S_TECH` có (`csFix5sHours`).
- Hạng mục "Máy nước nóng / lạnh" chỉ có OK / NG.

Đã có sẵn, phải dùng lại:
- In tem QR máy ép và khuôn: `js/catalog-qrgen.js` (`machineLabel`, `tapeLabel`, `printQr`).
- Đọc QR: `Qr.cs` `GET /api/qr/resolve` (hiện trả `machine` hoặc `mold`); nút quét chung: `js/moldshot-qr.js` `quickScan`.
- Nhật ký hỏng máy ép: `dbo.EquipBreakdownLog`, `KpiEquip.cs`, tab "Nhật ký Hỏng hóc & LK". Tự ghi lần dừng `MAYHONG` / `MAYHONG2` trên 1 giờ.
- Ảnh: `PhotoStore.Save()`, hộp chụp `camera()`, `csPickPhoto`.

## 3. Quyết định anh Sơn đã xác nhận
| # | Nội dung |
|---|---|
| 1 | Nhóm Thiết bị chính là đội bảo trì: vừa kiểm vừa sửa. Ca đêm có người trực sửa |
| 2 | Đội Thiết bị tự sửa hết: máy nước, jig, hot runner, 5S, phụ trợ; kể cả khi máy ép vẫn chạy |
| 3 | Thiết bị sửa máy hỏng không chạy được (mất nguồn, hỏng cảm ứng…). Máy chạy bình thường rồi thì kỹ thuật đúc setup và vận hành |
| 4 | Máy ép chạy ổn định lại thì MES tự đóng lỗi, trưởng ca chỉ xem |
| 5 | Thiết bị phụ trợ: trưởng ca duyệt đóng |
| 6 | Thiếu máy nước: lấy từ máy ép đang dừng sang, hoặc chạy với 1 máy nước |
| 7 | Khoảng 70 máy nước; các loại khác mỗi loại khoảng 40 cái |
| 8 | Chưa có mã tài sản, chưa có file danh sách (phải kiểm kê), chưa có lịch bảo trì định kỳ |

## 4. Luồng xử lý
| Bước | Máy ép | Thiết bị phụ trợ |
|---|---|---|
| Báo hỏng kèm ảnh | Trưởng ca, kỹ thuật, đội Thiết bị | Như máy ép |
| Nhận việc, sửa | Đội Thiết bị | Đội Thiết bị |
| Chưa xong | Chờ sửa / chờ linh kiện, kèm lý do và ngày hẹn | Như máy ép |
| Báo xong | Nguyên nhân, cách sửa, ảnh sau sửa | Như máy ép |
| Đóng | MES tự đóng khi chạy ổn định | Trưởng ca duyệt hoặc trả lại |

Trạng thái: `Mới → Đang sửa → Chờ sửa → Đang sửa → Chờ duyệt → Đóng`; có `Trả lại` và `Hủy` (ghi lý do).

Quy tắc tự đóng máy ép (đề xuất):
- Đóng khi máy ra shot đều trong 30 phút; số phút là cài đặt trong `SysSettings.Defs`, không ghi cứng.
- Dừng lại trong 30 phút đó thì tính lại từ đầu, vẫn là một lần hỏng. Lý do: ngày 15/12 B-02 bị tách thành 4 bản ghi nối tiếp (03:06 – 09:40).
- Trước khi đóng vẫn cần đội Thiết bị ghi nguyên nhân và cách sửa; chưa ghi thì hiện "Máy đã chạy, thiếu nội dung sửa".
- Máy hỏng mà vẫn chạy được (hết mỡ, rò nước nhẹ): không tự đóng theo shot, trưởng ca duyệt.
- Mất kết nối không được coi là đã chạy. B-11, B-14 chưa có shot nào trên MES: trưởng ca duyệt.
- MES chỉ xác nhận máy đã chạy, không xác nhận hàng đạt.

## 5. Giai đoạn 1 – Danh mục, tem QR, kiểm kê
**Mã tem** (đề xuất): `<loại>-<3 số>`, cố định suốt đời, không chứa mã máy ép, không dùng lại mã của máy đã thanh lý. `MN` máy nước, `MS` máy sấy, `RB` robot, `HR` hot runner. Loại khai báo trong danh mục, không ghi cứng.

**Hồ sơ**: mã, loại, tên, hãng, model, số seri, năm, ảnh máy, ảnh nhãn máy, vị trí (máy ép hoặc kho / khu sửa), tình trạng, ghi chú. Bắt buộc khi kiểm kê: loại, vị trí, tình trạng, một ảnh. Phần còn lại bổ sung sau.

**Tình trạng**: Đang dùng · Dự phòng · Hỏng · Đang sửa · Chờ linh kiện · Thanh lý. Không xóa thiết bị đã có lịch sử.

**Cách kiểm kê** (in tem trước, khai báo sau):
1. Quản trị chọn loại và số lượng → MES tạo sẵn mã trống và in tem hàng loạt.
2. Đội Thiết bị dán tem, quét bằng điện thoại.
3. Mã trống → mở form khai báo; mã đã khai → mở hồ sơ.
4. Màn hình tiến độ: đã dán / tổng, theo loại.

Thứ tự: máy nước đang hỏng chờ sửa → máy nước còn lại → loại khác.
Mất mạng khi kiểm kê: giữ trên máy rồi gửi lại, theo cách check sheet đang làm.

## 6. Giai đoạn 2 – Báo hỏng, sửa chữa, chuyển vị trí
**Quét tem thiết bị** ra hồ sơ: tình trạng, vị trí, lỗi đang mở, lịch sử, và các nút theo quyền.

| Nút | Ai bấm |
|---|---|
| Báo hỏng | Trưởng ca, kỹ thuật, đội Thiết bị |
| Nhận sửa · Chờ sửa · Đã sửa xong | Đội Thiết bị |
| Duyệt đóng · Trả lại | Trưởng ca, Quản trị |
| Chuyển vị trí | Đội Thiết bị, kỹ thuật, trưởng ca (đề xuất) |
| Sửa hồ sơ, in lại tem | Đội Thiết bị, Quản trị (đề xuất) |

**Báo hỏng**: quét QR (hoặc chọn từ danh sách) → chụp ảnh (1–3) → chọn "Không chạy được" hoặc "Vẫn chạy được" → ghi mô tả ≥ 5 ký tự → gửi. Thiết bị đã có lỗi đang mở: hiện lỗi đó, cho thêm ảnh và ghi chú, không tạo việc mới.
Với máy ép (đề xuất): chọn "Máy chạy được, cần chỉnh" thì báo kỹ thuật đúc, không vào việc của đội Thiết bị.

**Chuyển vị trí**: quét thiết bị → quét máy ép nhận (hoặc chọn kho / khu sửa). Lưu từ đâu, đến đâu, lúc nào, ai chuyển. Một máy ép gắn được nhiều máy nước.

**Đã sửa xong**: nguyên nhân, cách sửa, linh kiện thay, chi phí (không bắt buộc), ảnh sau sửa (bắt buộc).

**Nối với KPI Thiết bị**: hỏng máy ép vẫn ghi vào `EquipBreakdownLog`, gắn mã với việc báo hỏng; không tạo nhật ký thứ hai, không đếm đôi MTBF / MTTR. Hỏng thiết bị phụ trợ không tính vào MTBF máy ép, trừ khi làm máy ép dừng.

**Thông báo**: lỗi mới → đội Thiết bị; chờ duyệt → trưởng ca; quá ngày hẹn → đội Thiết bị và quản lý. Cần chọn người nhận theo bộ phận / nhãn trưởng ca, vì hiện chỉ chọn theo vai trò hoặc từng người.

**Trưởng ca**: thêm nhãn cho tài khoản (cùng kiểu `AppUser.Dept`), không thêm vai trò mới.

## 7. Giai đoạn 3 – Nối check sheet
- Chấm NG hạng mục thiết bị phụ trợ: chọn đúng thiết bị hỏng trong các thiết bị đang gắn ở máy ép đó.
- Lỗi đang mở từ ca trước: phiếu điền sẵn "Vẫn còn lỗi", người kiểm chỉ xác nhận; không bắt chụp lại, không sinh việc mới.
- Hạng mục máy nước thêm lựa chọn "Chạy 1 máy nước", không tính bất thường.
- Xử lý 13 việc đang mở: gắn sang thiết bị tương ứng hoặc đóng, không xóa.
- Sau khi hết trùng mới bật `CHECK_NG`. Bật sớm sẽ báo lại lỗi cũ mỗi ca.

## 8. Giai đoạn 4 – Bảo trì định kỳ
- Kế hoạch theo loại thiết bị: hạng mục, chu kỳ, người làm; đến hạn thì nhắc, làm xong ghi kèm ảnh vào lịch sử.
- Bắt đầu với máy nước và máy sấy (đề xuất): vệ sinh lọc, kiểm tra rò rỉ, kiểm tra nhiệt độ.
- **Chu kỳ chưa có số.** Đội Thiết bị đề xuất theo tài liệu hãng, anh Sơn duyệt. Không tự điền số.
- Sau vài tháng có lịch sử hỏng thì chỉnh lại.

## 9. Dữ liệu dự kiến
Tên bảng chốt lúc làm; phải xin anh Sơn duyệt SQL trước khi cài.

| Bảng | Nội dung |
|---|---|
| `AssetType` | Mã loại, tên, tiền tố tem |
| `Asset` | Mã tem (duy nhất), loại, hồ sơ, tình trạng, máy ép đang gắn |
| `AssetMove` | Lịch sử chuyển vị trí |
| `AssetTicket` | Việc báo hỏng: thiết bị hoặc máy ép, trạng thái, người báo / sửa / duyệt, ngày hẹn, nguyên nhân, cách sửa, linh kiện, chi phí, mã `EquipBreakdownLog`, mã `CsAction` |
| `AssetPhoto` | Ảnh hồ sơ, ảnh trước / sau |
| `AssetPlan`, `AssetPm` | Giai đoạn 4 |

- Mỗi thiết bị tối đa một việc hỏng đang mở: chặn bằng unique index có lọc, không chỉ kiểm ở web.
- Script chạy lại nhiều lần không đổi gì, UTF-8 đúng 1 BOM, thêm vào `THU_TU_CAI_DAT.txt`, `GRANT` cho `mes_app` / `mes_grafana`. Lấy số script tiếp theo lúc làm.
- `GET /api/qr/resolve` thêm loại `asset`, tìm khớp nguyên mã. Không áp quy tắc bỏ số tem ở cuối của khuôn (`qrMoldSuffix`). Mã mới không được trùng `Mold.AssetCode` hoặc `Machine.Code`.
- Trang và API mới: cập nhật `Access.Pages`, `Access.RouteMap`; kiểm CSRF như các API hiện có.
- Đổi cách tính KPI thì cập nhật `TaiLieu\KienTruc\LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md` trong cùng gói.

## 10. Tiêu chí nghiệm thu
- Tạo và in 70 mã máy nước; quét mã trống ra form, quét mã đã khai ra hồ sơ.
- Khai báo một máy bằng điện thoại, gồm một ảnh, không cần bàn phím máy tính.
- Trưởng ca báo hỏng được dù không thuộc bộ phận TB; không điền được phiếu check sheet thiết bị.
- Hai người cùng báo một thiết bị: chỉ có một việc đang mở.
- Đội Thiết bị không duyệt đóng được việc thiết bị phụ trợ; trưởng ca duyệt được.
- Máy ép chạy 10 phút rồi dừng: không đóng. Chạy đủ thời gian cài đặt: tự đóng. Mất kết nối: không đóng.
- Chuyển máy nước giữa hai máy ép: hồ sơ và lịch sử đúng cả hai bên.
- Lỗi chưa sửa qua 3 ca liên tiếp: vẫn một việc.
- Số lần hỏng trong KPI Thiết bị không bị đếm đôi.
- Trang liên quan 0 lỗi ở 3 cỡ màn hình trên MES_THU; quét tem thật bằng điện thoại thật.

## 11. Còn phải hỏi anh Sơn trước khi làm
1. "Mỗi loại khoảng 40" gồm những loại nào? Claude đang hiểu là máy sấy, robot, hot runner (cùng máy nước khoảng 190 tem).
2. Đã có máy in tem chưa, khổ tem bao nhiêu? Tem máy nước phải chịu nước và nhiệt.
3. Chạy với 1 máy nước hoặc thiếu máy nước: ai quyết định cho chạy? Hiện chưa có quy định. Đề xuất: kỹ thuật đúc đánh giá, trưởng ca quyết.
4. Thời gian chạy ổn định để tự đóng: 30 phút có hợp lý không?
5. Tài khoản nào là trưởng ca?
6. Ai chịu trách nhiệm kiểm kê?
7. Các mục ghi "(đề xuất)" ở trên có đồng ý không?

## 12. Trình tự khi bắt đầu
1. Đo lại mục 2: đội Thiết bị đã đăng nhập và điền phiếu chưa. Chưa dùng thì giải quyết việc này trước.
2. Hỏi mục 11.
3. Dựng mẫu màn hình giai đoạn 1 và 2 (điện thoại 375 + máy tính), anh duyệt.
4. Làm từng giai đoạn, mỗi giai đoạn một gói; dùng ổn mới sang giai đoạn sau.
