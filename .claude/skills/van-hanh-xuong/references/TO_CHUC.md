# Tổ chức & phân quyền InjectionMES

Nguồn đối chiếu: `src/MesWeb/Access.cs`, `TaiLieu/TINH_NANG.md`, `.claude/skills/sua-giao-dien/references/BAN_DO_TRANG.md`.

## 1. Bảng quyền MES mặc định theo Role (`Access.cs`)

> Ghi chú: Quản trị có thể bật/tắt chức năng và điều chỉnh quyền xem/sửa theo Role hoặc riêng từng tài khoản (`viewUsers` / `editUsers`) tại trang **Phân quyền & tính năng** (`#access`, lưu ở `dbo.WebSetting` dòng `Access`). Bỏ bật một chức năng sẽ ẩn và chặn API với mọi vai trò (kể cả `Admin`).

| Role (mã hệ thống) | Tên hiển thị | Mức | Được xem trang nào | Được sửa / thao tác gì |
| --- | --- | :---: | --- | --- |
| `Viewer` | Chỉ xem | 0 | `#overview` (Tổng quan xưởng), `#machine` (Hoạt động máy), `#lookup` (Tra cứu thông số), `#changes` (Thay đổi thông số), `#cond` (Điều kiện đúc), `#alarms` (Cảnh báo máy), `#oee` (OEE theo ca), `#shothour` (Shot theo giờ), `#analysis` (Phân tích sản xuất), `#progress` (Tiến độ sản xuất), `#moldshot` (Shot khuôn), `#checksheet` (Check sheet), `#bugs` (Báo lỗi / góp ý), `#install` (Cài app lên điện thoại), `#guide` (Hướng dẫn sử dụng) | `#bugs`: gửi báo lỗi / góp ý kèm ảnh chụp màn hình; tự đổi mật khẩu, tự bật/tắt thông báo đẩy của thiết bị mình |
| `Supervisor` | Tổ trưởng | 1 | Toàn bộ quyền xem của `Viewer` **+** `#downtime` (Lý do dừng), `#dtshift` (Chưa gán lý do theo ca), `#molds` (Thay khuôn), `#shotreport` (Báo cáo shot khách hàng), `#rejects` (Sản phẩm lỗi), `#comm` (Giám sát truyền thông — trừ tab *Máy chủ*) | Toàn bộ quyền sửa của `Viewer` **+** `#progress` / `#analysis?tab=prog` (thêm/sửa/xóa KHSX, đọc lại Excel, khai mã chạy), `#downtime` (nhập lý do dừng), `#molds` (ghi lắp/tháo khuôn, xóa), `#moldshot` (đọc bộ đếm, ghi bảo dưỡng, xác nhận số lệch), `#checksheet` (điền phiếu, đánh dấu Không áp dụng, xác nhận phiếu theo cấu hình mẫu), `#shotreport` (tạo/tải báo cáo, sửa phần cộng trước bộ đếm), `#rejects` (nhập/xóa sản phẩm lỗi), `#catalog` (gán QR tem chưa gán cho khuôn theo quyền thao tác xưởng) |
| `Engineer` | Kỹ thuật | 2 | Toàn bộ quyền xem của `Supervisor` **+** `#catalog` (Danh mục), tab *Máy chủ* trong `#comm` (Giám sát truyền thông) | Toàn bộ quyền sửa của `Supervisor` **+** `#cond` (lưu điều kiện đúc thủ công, đặt chuẩn `IsStd`, ghi chú), `#catalog` (thêm/sửa/xóa/sao chép/nhập Excel danh mục, chụp/đọc tag khuôn OCR, ghép KHSX–khuôn, gán/in tem QR), `#checksheet` (xác nhận cột theo mặc định `ConfirmRole = Engineer`, giao/hủy/mở lại việc xử lý bất thường) |
| `Admin` | Quản trị | 3 | Mọi chức năng đang BẬT **+** toàn bộ nhóm Hệ thống (`ADMIN_PAGES` không tắt được): `#syshome`, `#users`, `#access`, `#audit`, `#notify`, `#backup`, `#upload`, `#menucfg`, `#vpn`, `#syscfg`, `#checksheetcfg` | Toàn bộ quyền sửa của `Engineer` **+** quản trị người dùng & cờ VPN (`#users`), phân quyền & bật/tắt chức năng (`#access`), xem nhật ký thao tác (`#audit`), cấu hình thông báo đẩy (`#notify`), sao lưu & khôi phục thử (`#backup`), tải file lên server (`#upload`), tùy biến menu (`#menucfg`), cấu hình VPN (`#vpn`), cài đặt hệ thống (`#syscfg`), quản lý mẫu check sheet (`#checksheetcfg`), duyệt/từ chối/đóng báo lỗi (`#bugs`), mở khóa cột check sheet đã xác nhận (`#checksheet`), nạp file gốc & cài đặt báo cáo shot (`#shotreport`), chỉnh ngưỡng Lý do dừng (`#downtime`), xuất dataset OCR (`#moldshot`) |

## 2. Vai trò thực tế dự kiến ở xưởng

> Cột **Xác nhận** để trống `(chưa xác nhận)` cho tới khi đối chiếu thực tế với anh Sơn.

| Vai trò thực tế | Việc liên quan MES (suy từ tính năng) | Trang MES sử dụng (`#hash`) | Role MES nên cấp | Thiết bị chính | Xác nhận |
| --- | --- | --- | --- | --- | --- |
| Quản lý xưởng | Theo dõi trạng thái máy, OEE ca, shot theo giờ, phân tích lỗi/dừng/SMED, tiến độ KHSX, việc check sheet tồn đọng | `#overview`, `#oee`, `#shothour`, `#analysis`, `#checksheet`, `#comm`, `#bugs` | `Viewer` (hoặc `Supervisor`/`Engineer` nếu cần sửa/duyệt) | PC văn phòng / Điện thoại PWA / TV Andon | (chưa xác nhận) |
| Trưởng ca | Giám sát toàn ca, xác nhận số đếm khuôn bị lệch, rà lý do dừng chưa gán cuối ca, điều phối thay khuôn & KHSX ca | `#overview`, `#machine`, `#downtime`, `#dtshift`, `#molds`, `#moldshot`, `#checksheet`, `#rejects`, `#analysis`, `#oee`, `#shotreport` | `Supervisor` | Điện thoại PWA / Tablet / PC | (chưa xác nhận) |
| Tổ trưởng | Gán lý do dừng, ghi lắp/tháo khuôn, chụp số shot khuôn, điền check sheet, nhập sản phẩm lỗi, khai mã hàng đang chạy | `#overview`, `#machine`, `#downtime`, `#molds`, `#moldshot`, `#checksheet`, `#rejects`, `#analysis?tab=prog`, `#bugs` | `Supervisor` | Điện thoại PWA / Tablet tại máy | (chưa xác nhận) |
| Kỹ thuật khuôn / điều kiện đúc | Lưu & duyệt chuẩn điều kiện đúc, tra thông số & lịch sử đổi setpoint, xác nhận check sheet & xử lý việc NG, quản lý danh mục khuôn/máy/tag QR | `#cond`, `#lookup`, `#changes`, `#alarms`, `#checksheet`, `#catalog`, `#moldshot`, `#molds`, `#comm`, `#bugs` | `Engineer` | PC / Tablet / Điện thoại PWA | (chưa xác nhận) |
| Công nhân đứng máy | Xem trạng thái máy mình phụ trách, đọc hướng dẫn; nếu được phân công nhập tại máy: gán lý do dừng, chụp bộ đếm, điền check sheet, báo lỗi | `#overview`, `#machine`, `#guide`, `#install`, `#bugs` *(nếu cho nhập liệu: `#downtime`, `#moldshot`, `#checksheet`, `#rejects` — cấp riêng hoặc theo Role)* | `Viewer` *(hoặc `Supervisor` / cấp quyền riêng theo tài khoản ở `#access`)* | Điện thoại PWA / Tablet tại máy / TV Andon | (chưa xác nhận) |
| QC | Kiểm tra chất lượng, đối chiếu điều kiện đúc chuẩn, theo dõi Pareto lỗi đúc, điền/xác nhận check sheet chất lượng & xử lý việc NG; nhập sản phẩm lỗi (nếu bật) | `#overview`, `#cond`, `#checksheet`, `#rejects`, `#analysis`, `#oee`, `#bugs` | `(chưa rõ – hỏi anh Sơn)` *(tối thiểu `Viewer`; nếu nhập lỗi hoặc điền/xác nhận check sheet cần `Supervisor`/`Engineer` hoặc cấp riêng ở `#access`)* | Tablet / Điện thoại PWA / PC | (chưa xác nhận) |
| Kho / Kế hoạch | Đưa/cập nhật file KHSX Excel, kiểm tra tiến độ ca & PO tuần, ghép khuôn với mã hàng, xuất báo cáo shot gửi khách hàng | `#analysis?tab=prog`, `#progress`, `#shotreport`, `#catalog` (tab *Ghép khuôn* / *Khuôn*), `#oee` | `(chưa rõ – hỏi anh Sơn)` *(xem & tạo báo cáo/sửa KHSX cần `Supervisor`; ghép khuôn ở `#catalog` cần `Engineer` hoặc cấp riêng ở `#access`)* | PC văn phòng | (chưa xác nhận) |
| Admin IT | Quản trị tài khoản, phân quyền, cài đặt hệ thống, mẫu check sheet, thông báo đẩy, sao lưu/khôi phục thử, VPN, giám sát máy chủ, xử lý báo lỗi | `#syshome`, `#users`, `#access`, `#syscfg`, `#notify`, `#backup`, `#vpn`, `#comm`, `#audit`, `#upload`, `#menucfg`, `#checksheetcfg`, `#bugs` | `Admin` | PC văn phòng / Điện thoại PWA | (chưa xác nhận) |

## 3. Đã xác nhận với anh Sơn
| Ngày | Nội dung |
| --- | --- |
| 02/12/2026 | **Kỹ thuật chia 3 loại theo nhiệm vụ: kỹ thuật đúc, kỹ thuật khuôn, kỹ thuật nhựa.** Việc nhập liệu (lý do dừng, thay khuôn, shot khuôn, check sheet…) **kỹ thuật nào cũng được nhập** → giữ Role `Engineer` cho mọi kỹ thuật, KHÔNG tách Supervisor. |
| 02/12/2026 | **Công nhân đứng máy dùng MES bằng điện thoại cá nhân** (PWA) → thiết kế màn công nhân ưu tiên 375 px, nút ≥ 44 px, dùng được 1 tay; phụ thuộc Wi-Fi xưởng. |
| 02/12/2026 | **Hàng NG đang ghi giấy tại máy**, chưa nhập MES (`#rejects` 0 bản ghi). |
| 02/12/2026 | **Lý do dừng: kỹ thuật nhập tại máy** khi xử lý (ngoài phần hệ thống tự gán). |
| 02/12/2026 | **Check sheet chính thức vẫn ghi giấy**, check sheet trên MES đang thử. |
| 02/12/2026 | **Máy dừng lâu / NG nhiều: trưởng ca + kỹ thuật phụ trách (đúc / khuôn / nhựa theo loại sự cố) quyết định xử lý.** Có vai trò trưởng ca (chưa có Role riêng trên MES). |
| 02/12/2026 | **Quản lý dùng số liệu**: theo dõi trực tiếp trên TV Andon + báo cáo tuần / tháng; nhìn chung chưa dùng thường xuyên. |
| 02/12/2026 | **Thay khuôn: kỹ thuật khuôn thay và tự ghi nhận trên MES** (`#molds`). |
| 02/12/2026 | **Số shot khuôn: kỹ thuật nào cũng nhập, theo nhắc số đỏ trên menu** (`#moldshot`) → số đỏ là cơ chế điều phối chính, phải luôn đúng. |
| 02/12/2026 | **KHSX Excel: phòng kế hoạch lập và cập nhật hằng ngày** → có vai trò "phòng kế hoạch" (chưa có tài khoản riêng?). |
| 02/12/2026 | **Khó khăn chính khi dùng MES: nhập mất thời gian / nhiều bước; chưa quen, cần đào tạo thêm** → ưu tiên rút bớt bước nhập, mặc định thông minh, hướng dẫn ngắn. |
| 02/12/2026 | **Chỉ kỹ thuật đúc được đặt điều kiện đúc chuẩn và sửa setpoint.** (MES hiện cho mọi Engineer sửa `#cond` – lệch quy định, xem HIEN_TRANG mục 3.) |
| 02/12/2026 | **Sửa setpoint phải có lý do – anh Sơn muốn ghi lý do trên MES** (MES đã tự bắt thay đổi setpoint ở `#changes`). |
| 02/12/2026 | **Giao ca: trưởng ca đang gửi qua KakaoTalk và Zalo**, muốn cải tiến tốt hơn. |
| 02/12/2026 | **Nhập liệu hay bỏ sót / trễ nhất: lý do dừng và số shot khuôn.** |
| 02/12/2026 | **Thao tác điện thoại: tháo găng khi bấm, cỡ chữ hiện tại ổn** → giữ chuẩn nút ≥ 44 px, không cần phóng chữ. |
| 02/12/2026 | **Chỉ số quản lý quan tâm nhất: OEE và sản lượng so kế hoạch.** |
| 02/12/2026 | **Mỗi ca khoảng 5–8 kỹ thuật, 20–40 công nhân.** |
| 02/12/2026 | **Đầu / cuối ca: trưởng ca và kỹ thuật chưa có việc cố định trên MES.** |
| 02/12/2026 | **Chưa họp giao ban bằng số liệu MES.** |
| 02/12/2026 | **Bảo dưỡng khuôn (PM): nhân viên văn phòng thống kê shot bằng Excel**, cảnh báo trên nhóm chat các khuôn cần PM / sắp tới kỳ PM; khuôn cần sản xuất gấp thì báo kỹ thuật "rút shot chờ PM" (nguyên văn anh Sơn – cần hỏi lại nghĩa). **Khuôn PM xong phải chụp ảnh gửi khách hàng xác nhận trước khi đưa lại vào sản xuất.** → có vai trò "nhân viên văn phòng thống kê shot / PM". |
| 02/12/2026 | **Mục tiêu 3–6 tháng: bỏ giấy (NG, check sheet, giao ca); nâng OEE / sản lượng theo KH; báo cáo tự động cho khách hàng / ban giám đốc.** |
| 02/12/2026 | **Quy định PM khuôn: 30.000 shot / lần PM; đạt 80 % (24.000 shot) phải cảnh báo PM; mỗi ngày không chạy quá 4.000 shot sản xuất** (cần hỏi lại: 4.000 shot / khuôn / ngày?). |
| 02/12/2026 | **"Rút shot chờ PM" = tháo bộ đếm (counter) để chạy hàng gấp, chạy xong hạ khuôn đi PM** → khi đó bộ đếm cơ khí không đếm, số shot thật lấy từ máy (MES). |
| 02/12/2026 | **PM: kỹ thuật khuôn làm, nhân viên văn phòng gửi ảnh cho khách xác nhận.** |
| 02/12/2026 | **Có QC riêng, kiểm tra tại máy.** |
| 02/12/2026 | **Thông báo điện thoại mong muốn:** kỹ thuật – máy dừng / lỗi lâu; KT khuôn + văn phòng – khuôn sắp / quá kỳ PM; trưởng ca – sản lượng chậm so KH; quản lý – tóm tắt cuối ca. |
| 02/12/2026 | **4.000 shot = mỗi khuôn trong 24 giờ chỉ được ghi nhận tối đa 4.000 shot; cần chạy gấp quá 4.000 thì phải tháo shot counter.** |
| 02/12/2026 | **Ca: đảo ca 2 tuần một lần** (mỗi ca làm 2 tuần rồi đổi), **nghỉ Chủ nhật**. |
| 02/12/2026 | **Công nhân đứng máy linh hoạt theo KHSX từng ca**, không cố định máy / dãy. |
| 02/12/2026 | **Xác nhận số shot khuôn bị lệch: nhân viên văn phòng (người thống kê PM).** → nhân viên VP cần tài khoản MES có quyền xác nhận ở `#moldshot` (≥ Supervisor) – chưa rõ đã có chưa. |
| 02/12/2026 | **Báo cáo shot cho khách hàng: hằng ngày, đầu buổi sáng, theo form khách yêu cầu** (`#shotreport`; người làm chưa nói rõ – nhiều khả năng văn phòng). |
| 02/12/2026 | **Wi-Fi ổn định toàn xưởng.** |
| 02/12/2026 | **KHSX hay đổi giữa ca; file ở `D:\MES_KHSX`** (đúng thư mục MES đang đọc). |
| 02/12/2026 | **Nhân viên văn phòng CHƯA có tài khoản MES** → cần tạo (anh Sơn tạo ở `#users`, Role ≥ Supervisor để xác nhận shot lệch + `#shotreport`). |
| 02/12/2026 | **Bảo trì máy: có đội bảo trì riêng, muốn ghi trên MES** (MES chưa có chức năng bảo trì máy). |
| 16/12/2026 | **Nhóm Thiết bị (điền check sheet thiết bị) chính là đội bảo trì máy**: cùng một đội vừa kiểm vừa sửa. |
| 16/12/2026 | **Ca đêm có người của đội Thiết bị / bảo trì trực để sửa.** |
| 16/12/2026 | **Duyệt đóng lỗi thiết bị sau khi sửa: trưởng ca.** (MES hiện chỉ cho bộ phận TB và Quản trị duyệt – lệch, chưa sửa.) |
| 16/12/2026 | **Đội Thiết bị tự sửa hết lỗi trong check sheet thiết bị**, gồm máy nước, jig, hot runner, 5S; không gửi ngoài máy nước. |
| 16/12/2026 | **Ranh giới Thiết bị – kỹ thuật đúc:** Thiết bị sửa máy hỏng không chạy được (mất nguồn, hỏng cảm ứng…); máy chạy lại bình thường thì kỹ thuật đúc setup và vận hành. |
| 16/12/2026 | **Máy nước nóng / lạnh chưa có mã / tem riêng.** |
| 16/12/2026 | **Thiếu máy nước: lấy máy nước từ máy ép đang dừng sang, hoặc cho máy ép chạy với 1 máy nước.** Xưởng có khoảng 70 máy nước. |
| 16/12/2026 | **Thiết bị phụ trợ hỏng mà máy ép vẫn chạy được: vẫn giao đội Thiết bị sửa.** |
| 16/12/2026 | **Muốn dán tem QR tài sản cho toàn bộ thiết bị phụ trợ (máy nước, máy sấy nhựa…)** để quét và lưu lịch sử sửa chữa, bảo trì trên MES. |
| 16/12/2026 | **Máy ép chạy ổn định lại thì MES tự đóng lỗi, trưởng ca chỉ xem**; thiết bị phụ trợ vẫn do trưởng ca duyệt đóng. (Phương án, chưa làm.) |
| 16/12/2026 | **Thiết bị phụ trợ ngoài máy nước: mỗi loại khoảng 40 cái** (chưa chốt danh sách loại). Chưa có mã tài sản / file danh sách, phải kiểm kê; chưa có lịch bảo trì định kỳ. |
| 02/12/2026 | **Công nhân không cần xem KHSX trên điện thoại** – trưởng ca phân công miệng. |
| 02/12/2026 | **Báo lỗi / góp ý trên web: anh Sơn duyệt.** |
| 02/12/2026 | **Có thêm vai trò "leader line" và "tổ trưởng"** (ngoài kỹ thuật, công nhân, QC, văn phòng, bảo trì, kế hoạch – không còn vai trò nào khác liên quan MES). |
| 02/12/2026 | **NG: leader line, QC, công nhân nhập lên ERP Ecount** (không chỉ giấy). Ecount có API – anh Sơn muốn kết nối MES ↔ Ecount sau này. |
| 02/12/2026 | **Check sheet: công nhân ghi giấy; tổ trưởng / leader line nhập lên hệ thống.** |
| 02/12/2026 | **TV Andon: trưởng ca hiện chưa xem; sắp lắp TV giữa xưởng để ai cũng xem được.** |
| 02/12/2026 | **Sơ đồ báo cáo sản xuất: công nhân → leader line → tổ trưởng → trưởng ca → quản lý xưởng**; kỹ thuật, QC, bảo trì báo cáo trưởng bộ phận riêng. |
| 02/12/2026 | **Văn phòng làm giờ hành chính; QC chia ca ngày / đêm như sản xuất.** |
| 02/12/2026 | **Kỹ thuật nhập lý do dừng ngay / dưới 15 phút** sau khi máy dừng (theo anh Sơn; có thể đo lại từ DB). |
| 02/12/2026 | **Báo cáo shot hằng ngày cho khách: văn phòng làm.** |
| 02/12/2026 | **Hai ca dùng MES như nhau.** Còn ghi giấy / Excel song song với MES: **thay khuôn + shot khuôn**, **phiếu sản lượng ca** (ngoài NG và check sheet chỉ ghi giấy). |
