# InjectionMES – Tổng hợp tính năng

Cập nhật 24/11/2026. Xưởng đúc nhựa KB Tech.
- Cài máy chủ mới: [HUONG_DAN_CAI_DAT.md](HUONG_DAN_CAI_DAT.md).
- Chi tiết từng lần sửa: [LICH_SU_CAP_NHAT.md](LICH_SU_CAP_NHAT.md).
- Hướng dẫn bằng hình cho kỹ thuật viên (đăng nhập → cài app → nhập liệu hằng ngày): [HuongDan/HUONG_DAN_KY_THUAT_VIEN.html](../HuongDan/HUONG_DAN_KY_THUAT_VIEN.html).

## 1. Tổng quan hệ thống

| Thành phần | Vai trò |
|---|---|
| **InjectionCollector** (dịch vụ Windows) | Đọc máy đúc mỗi giây: FANUC ROBOSHOT qua FOCAS2, Euromap 63, module I/O Modbus. Phát hiện shot, trạng thái chạy / dừng / lỗi / mất kết nối, thông số cài đặt và theo dõi, cảnh báo máy. Ghi SQL Server; tính OEE theo ca mỗi 5 phút |
| **SQL Server 2025 Express** – DB `MES` | Lưu danh mục, shot, thông số, trạng thái, OEE, khuôn, số đếm khuôn, người dùng, nhật ký. Sao lưu tự động 02:00 mỗi đêm (giữ 30 ngày), dữ liệu shot / trạng thái / cảnh báo / nhật ký giữ 2 năm (dọn theo lô nhỏ). Bật READ_COMMITTED_SNAPSHOT: báo cáo, Grafana không chặn ghi shot (26/11/2026) |
| **MesWeb** (dịch vụ Windows, không cần IIS) | Web cho máy tính và điện thoại: `http://192.168.70.250:8080` (hoặc cổng 80), HTTPS `:8443` để cài app trên điện thoại |
| **Grafana** (cổng 3000, xem không cần đăng nhập) | TV sơ đồ xưởng, dashboard Tổng quan / OEE / Chi tiết máy / **Check sheet** / **Andon TV** (24/11/2026: chữ lớn, 10 giây, kiosk); playlist tự xoay bằng `ScriptsTaoPlaylistGrafana.ps1` – xem `HUONG_DAN_TV.md` |

**Vai trò người dùng:** Chỉ xem · Tổ trưởng · Kỹ thuật · Quản trị. Quyền xem / sửa từng chức năng và bật / tắt chức năng chỉnh ở trang **Phân quyền & tính năng**.

## 2. Các trang web

### THEO DÕI
| Trang | Tính năng |
|---|---|
| **Tổng quan xưởng** | Ô từng máy: trạng thái và số phút, khuôn đang lắp (Model / Item #số), shot ca, sản phẩm, chu kỳ so với chuẩn, OEE ca; **Shot item** (shot từ lần đổi sang item khác); cảnh báo bảo dưỡng khuôn; ô *Khuôn chờ nhập số shot* / *Số đếm khuôn chờ xác nhận*. Bấm ô máy để mở **Hoạt động máy** |
| **Tra cứu thông số** | Biểu đồ và bảng theo shot hoặc theo phút, chọn theo khoảng giờ hoặc theo lần lắp khuôn; thống kê; xuất CSV. Tab *Giá trị hiện tại* hiển thị **giống màn hình FANUC ROBOSHOT** (trang PHUN / NHIỆT ĐỘ / KHUÔN…; ô vừa đổi trong 24 giờ có viền cam) |
| **Thay đổi thông số** | Lịch sử đổi giá trị cài đặt (cũ → mới, thời điểm) theo máy / ngày / tên thông số; giá trị tại một thời điểm |
| **Điều kiện đúc** | Tự lưu bộ thông số cài đặt theo **cặp khuôn + máy** khi lắp khuôn hoặc đổi thông số. Kỹ sư **duyệt chuẩn**. 3 tab: *Hiện tại so với chuẩn*, *Theo khuôn* (các phiên bản, so sánh với bản trước / chuẩn / giữa các máy), *Lịch sử thay đổi theo khuôn / máy* |
| **Cảnh báo máy** | Mã và nội dung cảnh báo FANUC, số phút, cảnh báo xuất hiện nhiều nhất (đang tắt ở Phân quyền & tính năng) |
| **OEE theo ca** | A / P / Q / OEE từng máy từng ca, giờ kế hoạch / **dừng có KH** / chạy / dừng / lỗi / mất kết nối, xuất CSV. Dừng có kế hoạch (`KHONGKH`, `BAOTRI`, `KHUONKH`…) trừ phần không trùng giờ nghỉ ca; dừng có KH cả ca thì `OEE = –` (không kéo tụt OEE xưởng). OEE ca hiện tại ở Tổng quan & Grafana dùng chung công thức trọng số (kẹp A, P, Q ≤ 100%) |
| **Shot theo giờ** (25/11/2026) | Bảng máy × 24 giờ của 1 ngày sản xuất (từ giờ vào ca đầu, 08:00 → 08:00): ô = số shot của giờ, màu theo A×P (xanh ≥ 85 %, vàng ≥ 60 %, đỏ, xám = mất kết nối / không kế hoạch), rê chuột xem khuôn, chu kỳ TB / chuẩn, phút chạy / dừng / lỗi / mất KN; bấm máy → bảng chi tiết từng giờ; Xuất CSV. Bảng `ShotHour` lưu lâu dài (kể cả khi bảng Shot dọn sau 2 năm), MesWeb tính mỗi 5 phút; view `vw_ShotHour` cho Grafana. `Database_ShotTheoGio_KhachHang.sql` |
| **Phân tích sản xuất** (24/11/2026, mọi vai trò xem) | 4 tab, chọn ngày + máy, **Xuất Excel**: *Lỗi đúc* – Pareto loại lỗi (lũy kế %), sản phẩm / lỗi / phế khởi động / **PPM** / Q theo khuôn và theo máy (sản phẩm = shot × cavity của khuôn lắp lúc bắn); *Dừng máy* – Pareto lý do theo giờ (lần dừng đã gộp như Lý do dừng; *Chưa có lý do*, *Dừng ngắn* dưới ngưỡng, *Nhiều lý do*; không tính mất kết nối), bảng theo máy; *Theo khuôn* – chu kỳ chuẩn / **chu kỳ thực** (TB shot liền mạch: ShotDelta = 1, chu kỳ ≤ 3 × chuẩn), giờ chạy, **giờ mất do chạy chậm** (Σ phần chu kỳ vượt chuẩn), P, lỗi, Q, PPM; *Thay khuôn (SMED)* – mỗi lần lắp khuôn tự tìm shot cuối khuôn trước → shot đầu khuôn mới (khoảng dừng dài nhất quanh lúc ghi tháo / lắp ± 60 phút, vì giờ ghi có thể trễ) → **chạy ổn định** (5 shot liền chu kỳ ≤ max(1,2 × chuẩn, 1,1 × trung vị chu kỳ thực), cách nhau ≤ 2 × ngưỡng + 5 s; tìm trong 8 giờ); *Dừng thay*, *Chỉnh máy*, *Tổng*, *Shot chỉnh máy*, TB theo khuôn. API `/api/analysis/defects|stops|molds|changeovers` (`Analysis.cs`) |
| **Hoạt động máy** (mở bằng Quét QR máy hoặc bấm ô máy ở Tổng quan) | Trạng thái hiện tại, **dải màu chạy / dừng / lỗi** 8 giờ – 7 ngày, tổng giờ, các lần dừng, cảnh báo, lắp / tháo khuôn gần đây; nút Thay khuôn / Nhập shot khuôn (chọn sẵn khuôn đang lắp) / Lý do dừng / SP lỗi / Tra cứu – chọn sẵn máy |
| **Menu & tiêu đề** (27/11/2026, Hệ thống) | Quản trị tự đổi tên nhóm / trang, biểu tượng, thứ tự, chuyển trang sang nhóm khác, tạo nhóm menu mới – không sửa code; Trả về mặc định. Quyền xem vẫn ở Phân quyền & tính năng |
| **VPN / truy cập từ ngoài** (27/11/2026, Người dùng) | Vào MES bằng 4G qua Tailscale (không mở cổng router). Mỗi tài khoản có ô "Cho dùng VPN": ngoài mạng công ty chỉ tài khoản được tick đăng nhập được, phiên đang mở cũng bị cắt khi sang mạng ngoài. Bật / tắt giới hạn và thêm dải nội bộ: Cài đặt hệ thống → Đăng nhập & bảo mật. Trang **Hệ thống → VPN truy cập từ ngoài**: chọn loại VPN, tài khoản, khoá xác thực, Kết nối / Ngắt / Thử kết nối. Hướng dẫn: `HUONG_DAN_VPN_TAILSCALE.md` |
| **Cài đặt hệ thống** (27/11/2026, Quản trị – Hệ thống) | Mọi tuỳ chọn trước nằm trong code / file config, chia nhóm: *Thu thập dữ liệu máy* (cửa sổ Chạy, mở cửa lấy hàng, tự nhận máy mở cửa, bù shot, chu kỳ OEE), *Lưu trữ dữ liệu* (shot, mẫu, sự kiện, thông báo, ảnh, giám sát, log, báo cáo khách), *Ngưỡng & chỉ tiêu* (màu OEE, thay khuôn, chu kỳ chậm, lệch số đếm khuôn, chu kỳ BD mặc định, sao lưu quá hạn, tự làm mới Tổng quan), *Ngưỡng màu truyền thông / máy chủ*, *Đăng nhập & bảo mật* (giờ phiên, ghi nhớ, khoá khi sai mật khẩu, độ mạnh mật khẩu), *Chung* (IP server). Ô trống = mặc định, có ô tìm, đánh dấu mục đã đổi, nhật ký thao tác ghi thay đổi. Collector áp dụng trong ~1 phút |
| **Sao lưu dữ liệu** (26/11/2026, Quản trị – Hệ thống) | 3 tab: *Cài đặt* (lịch tự động trên web – mặc định tắt, tác vụ Windows 02:00 vẫn chạy làm dự phòng; thư mục + số ngày giữ; chép thêm sang ổ / NAS, kèm ảnh mới; **mật khẩu mã hóa** 7z AES-256; nơi lưu ngoài: Thư mục mạng / NAS, Email SMTP, Drive iNET (mail.kbtech.biz, gói 26s); giữ N ngày + N bản đầu tháng; thử lại khi lỗi; nút *Thử kết nối*, *Sao lưu ngay*), *Lịch sử* (mỗi lần: dung lượng, đã chép / lên nơi lưu ngoài, lỗi; xuất CSV), *Khôi phục* (tải về .7z, *Khôi phục thử* vào DB tạm rồi xóa). Mật khẩu lưu mã hóa DPAPI, không bao giờ hiện lại trên web. Lỗi sao lưu / nơi lưu ngoài quá hạn → thông báo *Sự cố hệ thống MES* |
| **Giám sát truyền thông** (24/11/2026, Tổ trưởng trở lên; tab Máy chủ chỉ Kỹ sư trở lên) | 3 tab: *Máy đúc* (sức khỏe, kết nối 24 giờ / 7 ngày, số lần + phút mất kết nối, độ trễ đọc trung bình / p95 / lớn nhất, tỉ lệ lỗi đọc, ping và mất gói; bấm máy xem biểu đồ), *Máy chủ* (CPU, RAM, ổ C / ổ dữ liệu – ổ chứa ảnh, **sao lưu gần nhất** (đỏ khi quá 26 giờ), SQL, web trả lời, tuổi dữ liệu Collector), *Mất kết nối* (từng lần, lọc, xuất Excel). Số liệu mỗi phút, giữ 45 ngày (bảng CommStat, SysStat). Thông báo COMM_SLOW, COMM_FLAP, SYS_DISK; SYSTEM báo thêm "Sao lưu dữ liệu quá hạn" (26/11/2026). Dashboard Grafana *6. Truyền thông* |

### NHẬP LIỆU (mỗi trang có tab **✎ Nhập liệu** chỉ gồm ô cần nhập và tab **☰ Lịch sử** riêng)
| Trang | Tính năng |
|---|---|
| **Lý do dừng** | **Lần dừng đã gộp** (dừng / lỗi và tắt máy / mất kết nối khi bật `dtIncludeOffline`, chạy lại dưới 2 phút không tách); chỉ lần từ **5 phút** cần lý do, dừng ngắn chỉ thống kê; **tự nối lý do** tự động cả ban đêm (qua `dbo.usp_InheritStopReason`, tối đa `dtInheritMaxDays` = 30 ngày, ngắt tự nối khi máy chạy tích lũy đủ ngưỡng); gán lý do tính lại OEE ca & Shot theo giờ ngay lập tức; máy tắt nguồn đã gán lý do có kế hoạch (`KHONGKH`…) không báo cảnh báo Mất kết nối; **gợi ý lý do** (thay khuôn, không có kế hoạch); **số đỏ** cạnh menu = lần dừng 24 giờ qua chưa có lý do; ô *Từng sự kiện* = bảng chi tiết cũ; Quản trị chỉnh ngưỡng (⚙). Chi tiết: [PHUONG_AN_LY_DO_DUNG.md](PHUONG_AN_LY_DO_DUNG.md) |
| **Thay khuôn** | Lắp / tháo khuôn: quét **QR máy**, rồi camera tự mở quét **QR khuôn**. Chặn lắp một khuôn trên 2 máy. **Số đếm shot khuôn + ảnh bộ đếm**: bắt buộc với khuôn tháo ra, nên có với khuôn lắp vào. Web tính số dự kiến và hỏi lý do khi lệch. Giờ ghi lấy lúc bấm Ghi |
| **Shot khuôn** | Ghi *Đọc kiểm tra* / *Bảo dưỡng* (số + ảnh + xác nhận QR); bảng mọi khuôn: số đọc gần nhất, ước tính hiện tại, **shot từ lần bảo dưỡng / chu kỳ** (mặc định 50 000), cảnh báo sắp đến hạn / quá hạn; trưởng ca **xác nhận số lệch**; **danh sách khuôn chờ nhập số shot** (lắp / tháo thiếu số – bấm khuôn để nhập, nhập xong tự hết chờ); lịch sử đọc, ảnh, các lần lắp |
| **Báo cáo shot khách hàng** (21/11/2026, Tổ trưởng trở lên) | MES điền số đọc bộ đếm vào **chính file Excel của khách** (giữ bố cục, công thức, logo, ảnh): **Samkwang** – thêm sheet *SHOT MM (DD)* mỗi ngày, Shot hôm qua = Shot hiện tại cũ, ảnh cắt số bộ đếm ở cột NOTE, bảo dưỡng → Shot PM + PM Date; **Seowon** – ô *Shot ngày* của ngày trong sheet tháng (= số đọc − cộng dồn hôm trước), sang tháng tự thêm sheet; **UIL** – cột *Counter* của ngày cho dòng Location = KB. Chọn khách + ngày → *Tạo báo cáo* → *Tải về*; **tự tạo mỗi ngày** sau giờ chốt; danh sách **Lưu ý** (khuôn chưa có trong MES, số không khớp → nhập *Phần cộng trước*). Quản trị: *Nạp file khách* (file gốc), *Cài đặt* (giờ chốt, tự tạo). Khớp khuôn theo **Asset No = mã tài sản** |
| **Check sheet** (23/11/2026) | Check sheet điện tử thay tờ giấy. **Điền phiếu** (Tổ trưởng trở lên, chỉnh ở Phân quyền): chọn mẫu + máy / khuôn / line (QR máy), điền theo **cột** (ngày / ca / khung giờ; ca đêm sau nửa đêm thuộc ngày hôm trước): ký hiệu O/Δ/X/I hoặc OK/NG, **số đo** tự đánh giá NG ngoài tiêu chuẩn, văn bản; hạng mục cấu hình **ảnh luôn cần / khi bất thường** (tối đa 3 ảnh, ảnh có dấu ngày giờ · họ tên · mẫu · đối tượng · hạng mục) và **ghi chú bắt buộc khi bất thường**; *Tất cả OK*; lưu cả cột hoặc không; *Không áp dụng* (kèm lý do). Điền trễ đến hết ngày hôm sau (đánh dấu *bù*), quá nữa phải ghi lý do. **Bảng tháng** (hạng mục × ngày × cột; ô OK / NG / bù / chưa điền / không áp dụng; bấm ô xem ảnh, người, giờ). **Xác nhận** từng cột (vai trò xác nhận theo mẫu, mặc định Kỹ thuật; người điền không tự xác nhận; cột xác nhận bị khóa, Quản trị mở khóa kèm lý do). Hai người sửa cùng cột: báo xung đột. Thông báo `CHECK_NG` / `CHECK_LATE` (cài ở Thông báo). **Xuất Excel** (.xlsx đúng dáng tờ giấy: hạng mục × ngày × cột, màu OK / NG / bù / chưa điền, người điền, xác nhận, chú giải) và **In A4 ngang** (lưu PDF, chỗ ký) từ Bảng tháng. Tab **Báo cáo** (24/11/2026): *Điền đúng giờ* (mẫu × đối tượng: đúng hạn / bù / bỏ trống / tỉ lệ; theo cột; theo người điền), *Pareto hạng mục NG* (theo hạng mục và đối tượng, tỉ lệ, lũy kế), *Xu hướng số đo* (đường theo thời gian, vùng tiêu chuẩn, điểm NG đỏ); mỗi báo cáo có **Xuất Excel**. **Số đỏ cạnh mục Check sheet trên menu** = mẫu quá hạn chưa điền + mục NG chưa xác nhận (24 giờ), làm mới 2 phút / lần (API `/api/checksheet/summary`). **Việc cần xử lý** (25/11/2026): mục X / NG tự tạo việc (kèm ảnh lúc phát hiện) – Nhận việc → Đã xử lý (cách xử lý + ảnh sau); Kỹ thuật trở lên giao / hủy / mở lại; sửa mục thành OK thì việc tự hủy; chấm 🛠 trên ô máy Tổng quan, ô *Check sheet cần xử lý*. **Sau thay khuôn**: mẫu kiểu *Bắt buộc sau thay khuôn* – máy vừa lắp khuôn hiện ⏳ cho tới khi có phiếu (Tổng quan, Hoạt động máy). **Thư viện ảnh** (tab Ảnh, ảnh NG / tất cả, lọc, tải ảnh, xuất Excel; ảnh nhỏ `?w=`). **Ngoại tuyến**: mất mạng thì phiếu + ảnh giữ trong IndexedDB, tự gửi khi có mạng; nháp 24 giờ. Thông báo thêm `CHECK_DUE` (nhắc trước hạn, mặc định 10 phút) và `CHECK_MOLD`. Bảng `CsAction` (`30_CheckSheetViec.sql`); view Grafana `vw_CsSlotFlat` / `vw_CsResultFlat` / `vw_CsActionFlat` (`31_CheckSheetViews.sql`) + dashboard `Grafanadashboards-check-sheet.json` |
| **Mẫu check sheet** (Quản trị) | **13 mẫu có sẵn** (nạp tắt bởi `29_CheckSheetMau.sql`, rà soát từ file Excel: 3D5S, thiết bị máy ép, tràn nhựa Nozzle, bảo quản khuôn, PM khuôn, cắt gate, jig insert, sanding, nhiệt độ bracket W2019 / A600, nhựa tồn hopper, sấy nhựa, nhiệt độ xi lanh; chi tiết `specs-electronic-checksheetmau-co-san.md`). Tối đa 24 cột / 120 hạng mục mỗi mẫu. Dựng / sửa / sao chép / bật-tắt các loại check sheet: tên, mã tài liệu, đối tượng (Máy / Khuôn / Line / Khác), vai trò điền + xác nhận, cột (giờ hạn, sang ngày sau, cho trễ, mở trước), hạng mục (nhóm, nội dung, tiêu chuẩn, phương pháp, kiểu kết quả, giới hạn, ảnh, ghi chú, không bắt buộc), *Dán nhiều dòng*. Màn soạn có **khung xem trước** cập nhật khi gõ: *Tờ giấy* (hạng mục × ngày × cột như bản in A4) / *Điện thoại* (màn điền); màn ≤ 1100 px chuyển *Soạn* / *Xem trước* (24/11/2026). **Form Excel chung** (24/11/2026): *Tải form Excel* → `Form_CheckSheet.xlsx` 4 sheet (Thông tin / Cột / Hạng mục / Hướng dẫn, ô chọn sẵn); *Tạo từ Excel* (mẫu mới) hoặc *Nạp từ Excel* trong màn soạn (phiên bản mới) đổ file vào trình soạn + báo dòng sai, chỉ lưu khi bấm Lưu; nút *Excel* trên dòng mẫu / *Tải Excel* xuất mẫu ra đúng form (giữ cột Mã để báo cáo nối phiên bản). Ký hiệu dạng `O=OK; X=NG!` (`!` = bất thường). Đọc / ghi xlsx ngay trên trình duyệt (`makeXlsx` có `extraSheets` + `validations`, `readXlsx(buf, true)` đọc mọi sheet), không đổi CSDL / API. Mỗi lần lưu = **phiên bản mới** (phiếu cũ giữ nguyên); mẫu đã có phiếu chỉ tắt, không xóa, không đổi loại đối tượng. Dữ liệu: bảng `CsTemplate`, `CsTemplateVer`, `CsSheet`, `CsSlot`, `CsResult`, `CsPhoto`, `CsHistory` (`Database\28_CheckSheet.sql`); ảnh ở `MES_Anh\CheckSheet\yyyy\MM`, ảnh xử lý bất thường ở `MES_Anh\XuLyBatThuong\yyyy\MM` (3 năm) |
| **Sản phẩm lỗi** (nâng cấp 24/11/2026; chức năng đang TẮT ở Phân quyền – bật để dùng) | Nhập nhanh theo **máy + khuôn** (khuôn đang lắp lúc cuối ca tự điền, đổi được) + ngày / ca (tự chọn theo giờ): ô từng **loại lỗi đúc** (bấm tên = +1, −1 / +10, gõ số; nhiều loại một lần), kiểu **Lỗi sản phẩm / Phế khởi động – chỉnh máy**, ghi chú, **ảnh lỗi** (dấu ngày giờ · người · máy · khuôn · lỗi; `MES_Anh\LoiDuc\yyyy\MM`). Tổng lỗi của ca ≤ số sản phẩm máy làm ra (shot × cavity), ca chưa bắt đầu không nhập được. Cả lỗi lẫn phế khởi động trừ vào **Q** của OEE (tính lại trong 5 phút). Lịch sử lọc ngày / máy, xem ảnh, xóa, CSV. Danh mục lỗi: **Danh mục → Loại lỗi đúc** (bảng `DefectType`, 13 lỗi nạp sẵn: bavia, thiếu liệu, co ngót / lõm, cong vênh, bọt khí, vệt dòng chảy, cháy, vệt bạc, trầy xước, tạp chất, sai màu, sai kích thước, khác). `Database\33_LoiDucPhanTich.sql` |

### QUẢN TRỊ
| Trang | Tính năng |
|---|---|
| **Danh mục** | Máy, Khuôn, Ca, Giờ nghỉ, Lý do dừng. Tên cột ngắn gọn, ghi chú cách nhập chỉ có ở **file mẫu** (dòng tiêu đề, trong ngoặc) và gợi ý trong ô nhập; cột **Khách hàng** của khuôn (trước là *Sản phẩm*, 25/11/2026). Thêm / sửa / **sao chép**; **chọn nhiều dòng** để sửa / xóa cùng lúc; nhập nhiều dòng từ Excel / CSV / dán; file mẫu; **xuất Excel**. Khuôn quản lý theo Model / Item / Số # / mã tài sản; khuôn không có bộ đếm; chu kỳ bảo dưỡng. **Tem QR**: xuất Excel kèm ảnh tem và nút **In tem QR** (3–8 cm) cho máy và khuôn |
| **Người dùng** | Tài khoản, vai trò, đặt lại mật khẩu |
| **Phân quyền & tính năng** | Vai trò nào được xem / sửa từng chức năng; bật / tắt chức năng |
| **Nhật ký thao tác** | Ai làm gì, lúc nào, từ máy nào (tìm theo mọi thông tin) |
| **Thông báo** | Công tắc gửi thông báo đẩy, Liên hệ, giờ yên lặng; từng loại (máy dừng lâu, lỗi, mất kết nối, khuôn sắp / quá hạn bảo dưỡng, sự cố hệ thống): bật, ngưỡng, gửi cho vai trò / từng người, máy áp dụng, nhắc lại, mức khẩn, **mẫu tin có biến** + xem trước; tab *Nhật ký gửi*, *Thiết bị đã bật*. Chi tiết: [PHUONG_AN_THONG_BAO.md](PHUONG_AN_THONG_BAO.md) |

**Chuông 🔔** (mọi trang, mọi người): thông báo 7 ngày của mình, số chưa đọc; bấm thông báo → mở đúng trang xử lý.

**Quy tắc / ý nghĩa trên màn hình** (trước đây ghi trên giao diện, chuyển về đây 21/11/2026):
- *Điều kiện đúc*: thông số cài đặt đọc từ máy qua FOCAS; điều kiện chuẩn lưu riêng cho từng cặp khuôn + máy. **Tô vàng** = khác điều kiện chuẩn (tab Hiện tại), khác bản trước hoặc khác chuẩn (tab Theo khuôn), các máy khác nhau (so sánh giữa máy – mỗi máy lấy bản CHUẨN ★, chưa có chuẩn thì bản mới nhất). Khuôn chưa có chuẩn trên máy: vào *Theo khuôn* chọn 1 phiên bản → *Đặt làm chuẩn*. Nút *Lưu điều kiện hiện tại*: lưu bộ thông số đang cài trên máy cho khuôn đang lắp (hệ thống cũng tự lưu khi lắp khuôn / đổi thông số, máy chạy ổn định ≥ 3 shot).
- *OEE* = A × P × Q (mỗi hệ số kẹp ≤ 100%); P trống khi máy chưa khai báo khuôn. Dừng có kế hoạch (`IsPlanned = 1`, VD `KHONGKH`) chỉ trừ phần ngoài giờ nghỉ ca (`ShiftBreak`), tránh trừ kép; dừng có kế hoạch cả ca thì `PlannedSec = 0` và `OEE = –`. Gán lý do dừng, nhập/xóa lỗi hoặc đổi cờ Có kế hoạch tự tính lại OEE ca và Shot theo giờ ngay lập tức.
- *Lý do dừng – ngưỡng (⚙)*: lần dừng ngắn hơn ngưỡng không cần lý do (vẫn thống kê); hai lần dừng cách nhau đoạn chạy ngắn hơn số giây cài đặt được gộp làm một. Mặc định 5 phút / 120 giây. Tùy chọn `dtIncludeOffline` (mặc định bật) và `dtInheritMaxDays` (mặc định 30 ngày) chỉnh ở *Cài đặt hệ thống*.
- *Thay khuôn*: Shot item đếm lại khi lắp khuôn khác Model/Item hoặc khi tháo khuôn; 1 khuôn không thể lắp trên 2 máy cùng lúc; OEE hôm qua và hôm nay tự tính lại trong 5 phút.
- *Shot khuôn*: số dự kiến = lần đọc trước + shot máy đếm từ đó; *Ghi bảo dưỡng* → shot tính bảo dưỡng bắt đầu lại từ 0.
- *Báo cáo shot khách hàng*: số của ngày D = lần đọc bộ đếm mới nhất trong khoảng (giờ chốt ngày D−1, giờ chốt ngày D] (mặc định 08:00); khuôn không được đọc trong khoảng đó giữ số hôm trước. Shot hiện tại = **phần cộng trước bộ đếm** + số trên bộ đếm (`Mold.ShotOffset`): lần đầu MES tự tìm từ ô Shot hiện tại trong file khách (VD *=49880+204297+148970* → phần cộng trước 198 850), số đọc *Bộ đếm đã thay / về 0* thì cộng dồn tiếp. File gốc để tạo ngày D = file mới nhất (MES đã tạo hoặc Quản trị nạp) có ngày ≤ D – sửa tay file đã tải thì phải *Nạp file khách* lại. File mở ra Excel tự tính lại công thức.
- *Danh mục*: tích ô đầu dòng (ô trên cùng = chọn tất cả) rồi Sửa / Sao chép / Xóa; bấm vào dòng = sửa dòng đó. Máy: bật *Bật thu thập* sau khi nhập đúng IP và ConfigJson. Khuôn: chu kỳ chuẩn và số cavity dùng tính OEE. Ca qua đêm: giờ kết thúc nhỏ hơn giờ bắt đầu. *Nhập nhiều dòng*: file Excel / CSV theo file mẫu hoặc dán từ Excel; chỉ THÊM MỚI – dòng trùng mã bị BỎ QUA (sửa dòng đã có: bấm Sửa). *Tem QR*: tem máy = QR + mã máy; tem khuôn = QR (mã tài sản) + mã tài sản + Model / Item #số, khuôn chưa có mã tài sản thì không có tem; nên in giấy decal / ép plastic.
- *Người dùng – vai trò*: Chỉ xem: xem & tra cứu · Tổ trưởng: + lý do dừng, thay khuôn, nhập lỗi · Kỹ thuật: + danh mục · Quản trị: + người dùng, nhật ký, phân quyền. Quyền chi tiết ở *Phân quyền & tính năng*.
- *Phân quyền & tính năng*: bỏ "Bật" = ẩn chức năng với mọi người (kể cả Quản trị) và máy chủ chặn luôn API của nó; Quản trị luôn xem / sửa được mọi chức năng đang bật; Người dùng, Nhật ký thao tác, Phân quyền: chỉ Quản trị.
- *Thông báo (Quản trị)*: công tắc Tắt = chỉ hiện ở chuông 🔔, không gửi tới điện thoại ("Gửi thử cho tôi" vẫn gửi được). Liên hệ: email thật (mailto:…) hoặc trang web (https://…) của công ty – bắt buộc khi bật gửi, Apple từ chối nếu sai. Giờ yên lặng: loại không khẩn chỉ hiện chuông, hết giờ mới nhắc lại; bỏ chọn *Theo giờ yên lặng* = loại đó gửi cả đêm. *Khẩn*: rung mạnh, giữ trên màn hình tới khi bấm, gửi cả giờ yên lặng.

## 3. Trên điện thoại

- **Ghi nhớ đăng nhập** (tích sẵn ở màn đăng nhập): mở app là vào thẳng, kể cả sau khi cài gói cập nhật; giữ 30 ngày kể từ lần dùng gần nhất; mỗi lần tự đăng nhập đổi mã mới (26/11/2026). Vào bằng HTTPS thì cookie có cờ Secure (tên `__Secure-mes_sid` / `__Secure-mes_rem`). Không lưu mật khẩu trên máy (chỉ mã ghi nhớ trong cookie HttpOnly, DB lưu SHA-256 – bảng `LoginToken`). Đăng xuất / đổi mật khẩu / quản trị khóa hoặc đặt lại mật khẩu → phải đăng nhập lại. Máy dùng chung thì bỏ tích. Chrome / Safari cũng đề nghị lưu và tự điền mật khẩu.
- **Cài như app**: Menu → ô *Cài app*. Mở HTTPS `:8443` (cài chứng chỉ theo hướng dẫn) để chạy toàn màn hình, dùng camera có khung quét và nhận thông báo. Cài từ địa chỉ http: không có khung quét QR, không nhận thông báo, Android chỉ tạo lối tắt. Trình duyệt báo "Kết nối không riêng tư" = chứng chỉ chưa cài xong (không bấm bỏ qua).
- **Thông báo đẩy**: Menu → nút 🔔 ở dòng tài khoản (*Thông báo trên máy này*) → Bật → Gửi thử. Android: Chrome; iPhone: iOS ≥ 16.4 và phải *Thêm vào MH chính*. Tin đến cả khi không mở app; bấm tin mở đúng chỗ cần xử lý; mỗi thiết bị bật riêng.
- **Thanh dưới (21/11/2026):** Tổng quan · Lý do dừng · **▣ Quét QR** (nút tròn nổi giữa) · Shot khuôn · Menu. Thay khuôn: bấm ô máy ở Tổng quan / quét QR máy → *Hoạt động máy*, hoặc Menu.
- **Menu gọn (25/11/2026)**: máy tính – thanh bên 8 mục: Tổng quan xưởng · Thông số máy (Tra cứu, Thay đổi thông số, Điều kiện đúc, Cảnh báo) · Nhập liệu sản xuất (Lý do dừng, Thay khuôn, Shot khuôn, Sản phẩm lỗi) · Check sheet · Hiệu suất & báo cáo (OEE theo ca, Shot theo giờ, Phân tích, Báo cáo KH) · Danh mục · Hệ thống (Người dùng, Phân quyền, Thông báo, Mẫu check sheet, Truyền thông, Nhật ký) · Trợ giúp (Hướng dẫn, Cài app); trang con là thẻ phía trên trang. Thêm trang mới: thêm vào `PAGES` + 1 mục trong `HUBS` (app.js). Tên cột bảng không hiện phần trong ngoặc (`shortLabel` trong `grid()`), đầy đủ khi rê chuột / xuất file.
- **Menu điện thoại = bảng ô trượt từ dưới lên**: chức năng xếp ô 3 cột theo nhóm (CHUNG + các mục ở trên – chỉ hiện chức năng được phép), ô đang mở tô xanh, số đỏ trên ô Lý do dừng; dòng cuối: tên + vai trò, 🔔 thông báo trên máy này, 🔑 đổi mật khẩu, Đăng xuất. Đóng: vuốt xuống, bấm vùng tối, Esc hoặc chọn 1 ô. Máy tính giữ menu bên trái như cũ; màn 761–820 px (tablet) menu nằm trên.
- **Giao diện không có dòng chữ hướng dẫn** (21/11/2026): giải thích nằm trong tài liệu này và *Hướng dẫn sử dụng*; trên màn hình chỉ còn số liệu, trạng thái, lỗi và cảnh báo sự cố.
- **Quét QR nhanh:**
  - tem khuôn → mở lịch sử lắp / tháo + shot của khuôn, khuôn được chọn sẵn để nhập shot;
  - tem máy → mở màn *Hoạt động máy*.
- **Nút QR cạnh mọi ô tìm khuôn / máy**: Tra cứu, Thay đổi thông số, Điều kiện đúc, OEE, Cảnh báo, Lý do dừng, Thay khuôn, Shot khuôn, Sản phẩm lỗi, Danh mục.
- **Ô nhập số** (số shot, số lượng, ô số trong danh mục):
  - chỉ nhận chữ số, hiện bàn phím số;
  - số shot tự chia nhóm 1.234.567;
  - chạm vào ô là chọn hết để gõ đè.
- **Chụp bộ đếm:**
  - web tự tìm tem QR bộ đếm (ShotLine, Samsung), cắt và phóng to vùng số để dễ đọc, cảnh báo ảnh lóa;
  - bộ đếm cơ thì bấm "Khoanh vùng số";
  - chụp xong con trỏ nhảy vào ô số.
- **Dấu thời gian trên ảnh** (23/11/2026): mọi ảnh bộ đếm (đọc kiểm tra, bảo dưỡng, thay khuôn) khi lưu được MES **in 1 dòng vào góc dưới trái ảnh** làm bằng chứng: `dd/MM/yyyy HH:mm:ss · Họ tên · Máy A-02 · Khuôn …`.
  - giờ lấy từ **máy chủ MES** lúc nhận ảnh (không phụ thuộc đồng hồ điện thoại); họ tên lấy từ tài khoản đang đăng nhập;
  - máy / khuôn không có thì bỏ phần đó; chữ trắng viền đen, tự co theo cỡ ảnh, quá dài thì xuống 2 dòng;
  - dấu vẽ thẳng vào ảnh (tải về / gửi khách vẫn còn); chỉ lưu bản có dấu, không giữ bản gốc; **ảnh cũ giữ nguyên**;
  - ảnh cắt vùng số `_so.jpg` (huấn luyện OCR) **không đóng dấu**, vẫn giữ mãi; nhận QR / phân tích số chạy trên ảnh chưa dấu;
  - đóng dấu lỗi thì **vẫn lưu ảnh gốc** (không dấu) và ghi nhật ký `Logs/web_*.log` ("không đóng dấu được ảnh…"); mọi chức năng tải ảnh mới **phải lưu bằng `SavePhoto`** (`MoldShot.cs`) để tự có dấu.

## 4. Mã QR

| Tem | Nội dung QR | Tạo ở |
|---|---|---|
| Máy đúc | Mã máy (A-01…) | Danh mục → Máy → In tem QR / Xuất Excel |
| Khuôn | Mã tài sản (VD R2459277). Tem cũ có thêm "01" ở cuối vẫn nhận đúng | Danh mục → Khuôn → In tem QR / Xuất Excel; file sẵn `TemQR\TemQR_Khuon_20261119.pdf` (184 khuôn) |

Quét tem chưa gán cho khuôn nào thì web hỏi có gán cho khuôn đang chọn không.

## 5. Tìm kiếm

Mọi ô tìm kiếm tìm theo **toàn bộ thông tin** của mục:
- khuôn: Model, Item, số #, mã khuôn, sản phẩm, khách hàng, mã tài sản, máy đang lắp;
- không cần gõ dấu; nhiều từ thì phải có đủ các từ.

## 6. Dữ liệu và lưu trữ

| Dữ liệu | Nơi lưu | Giữ |
|---|---|---|
| Shot + thông số từng shot, mẫu mỗi phút | DB `MES` | 2 năm |
| Trạng thái máy (StatusEvent), cảnh báo (AlarmLog), nhật ký thao tác (AuditLog) | DB `MES` | 2 năm (26/11/2026) |
| Thông báo (chuông / đẩy) đã hết sự cố | DB `MES` | 90 ngày |
| Thay đổi cài đặt, OEE, thay khuôn, điều kiện đúc, số đếm khuôn, check sheet | DB `MES` | Lâu dài |
| Mọi ảnh (có dấu ngày giờ từ 23/11/2026) | `D:\MES_Anh\<Mục>\yyyy\MM` – `BoDemShot`, `CheckSheet`, `XuLyBatThuong`, `LoiDuc`; mục mới chỉ cần gọi `PhotoStore.Save("TenMuc", …)` (26/11/2026) | 3 năm (ảnh cắt vùng số `_so.jpg`, không dấu, giữ mãi) |
| Báo cáo shot khách hàng | `E:\MES_BaoCaoShot\<Khách>\yyyy-MM-dd\` (MES tạo), `…\Goc\` (file khách nạp lên) | 90 ngày (luôn giữ bản mới nhất); file nạp lên giữ mãi |
| Sao lưu DB | `<ổ dữ liệu>\MES_Backup\MES_*.bak` (server: `D:`) – lên cloud: `PHUONG_AN_SAO_LUU_CLOUD.md` (chưa làm) | 30 ngày |
| Dữ liệu huấn luyện đọc số | `CongCu\XUAT_DU_LIEU_OCR.bat` → `E:\MES_DuLieuOCR` | Khi cần |

## 7. Thu thập dữ liệu máy FANUC ROBOSHOT

- 105 tag PMC đã đối chiếu với màn hình máy: áp suất, tốc độ, vị trí, thời gian, nhiệt độ đặt, lực kẹp (Ton), lực đẩy %, dừng trước phun (T66)…
- **Bù áp suất theo đường kính trục vít** (`ScrewDiameter`; máy D32 nhân 1,2656).
- Làm tròn áp suất và % về số nguyên.
- Đọc gộp: 11 lần đọc cho 88 tag mỗi chu kỳ. Thay đổi cài đặt chỉ ghi khi đọc được 2 lần liên tiếp (lọc nhiễu).
- **Không mất dữ liệu** (24/11/2026): SQL bận / quá thời gian chờ / deadlock thì giữ hàng đợi và ghi lại; mất kết nối hoặc dịch vụ tắt mà máy vẫn chạy thì **bù shot** khi bước nhảy bộ đếm hợp lý với thời gian gián đoạn (≤ thời gian ÷ max(5 s, 0,8 × chu kỳ chuẩn), tối đa 20 000; dòng bù không có chu kỳ, nhật ký *bù N shot*), bước nhảy vô lý thì lấy làm mốc mới. Hết shot → **Dừng tính từ shot cuối + 1 chu kỳ chuẩn**. Dừng dịch vụ → mọi máy ghi Mất kết nối. Sửa cấu hình máy: bộ đọc mới nhận bộ đếm của bộ đọc cũ, không đếm trùng. Bộ đếm Modbus 16 bit quay vòng không mất shot.
- `src\FanucMatcher`: app đối chiếu / dò địa chỉ PMC mới (chỉ đọc).

## 8. Kế hoạch / để sau

- **Đọc số bộ đếm tự động (OCR)**: đang thu thập ảnh + số làm dữ liệu huấn luyện. Phương án: `PHUONG_AN_OCR_BO_DEM.md`.
- Mở rộng máy Euromap 63 / Modbus và các việc khác: `KE_HOACH_MO_RONG.md`.
