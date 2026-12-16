# Nhật ký vận hành xưởng InjectionMES

| Ngày | Thay đổi | Nguồn |
| --- | --- | --- |
| 02/12/2026 | Tạo skill van-hanh-xuong | anh Sơn |
| 02/12/2026 | Xác nhận: kỹ thuật 3 loại (đúc / khuôn / nhựa), ai cũng nhập liệu được → giữ Engineer; công nhân dùng điện thoại cá nhân; NG ghi giấy tại máy; dữ liệu Admin là thử nghiệm / đào tạo | anh Sơn |
| 02/12/2026 | Xác nhận: kỹ thuật nhập lý do dừng tại máy; check sheet chính thức vẫn giấy (MES đang thử); trưởng ca + kỹ thuật phụ trách quyết định khi dừng lâu / NG nhiều; quản lý xem TV Andon + báo cáo tuần/tháng, chưa thường xuyên | anh Sơn |
| 02/12/2026 | Xác nhận: kỹ thuật khuôn thay + ghi thay khuôn; shot khuôn ai cũng nhập theo số đỏ; phòng kế hoạch cập nhật KHSX hằng ngày; khó khăn: nhập nhiều bước, chưa quen | anh Sơn |
| 02/12/2026 | Xác nhận: chỉ kỹ thuật đúc sửa điều kiện đúc/setpoint; muốn ghi lý do đổi setpoint trên MES; giao ca qua KakaoTalk/Zalo, muốn cải tiến; hay bỏ sót lý do dừng + shot khuôn. Thêm danh sách ý tưởng cải tiến vào HIEN_TRANG | anh Sơn |
| 02/12/2026 | Xác nhận: tháo găng khi bấm, chữ ổn; chỉ số quan trọng OEE + sản lượng so KH; mỗi ca 5–8 kỹ thuật, 20–40 công nhân | anh Sơn |
| 02/12/2026 | Xác nhận: đầu/cuối ca chưa có việc cố định trên MES; chưa giao ban bằng số liệu MES; PM khuôn do VP thống kê Excel + nhóm chat, khuôn PM phải chụp ảnh cho khách xác nhận; mục tiêu 3–6 tháng: bỏ giấy, nâng OEE/sản lượng, báo cáo tự động | anh Sơn |
| 02/12/2026 | Xác nhận: PM 30k shot, cảnh báo 80%, ≤ 4.000 shot/ngày; "rút shot" = tháo counter chạy gấp rồi hạ khuôn PM; KT khuôn làm PM, VP gửi ảnh khách; QC riêng kiểm tại máy; 4 loại thông báo theo vai trò. Thêm bảng lệch quy định ↔ MES vào HIEN_TRANG | anh Sơn |
| 02/12/2026 | Xác nhận: 4.000 shot/khuôn/24h (quá thì tháo counter); đảo ca 2 tuần, nghỉ Chủ nhật; công nhân linh hoạt theo KHSX. Đính chính: moldDefaultMaint trong DB đã = 30000; lệch thật là MOLD_DUE 90% (quy định 80%) | anh Sơn + đo DB |
| 02/12/2026 | Đổi ngưỡng thông báo Sắp hạn PM `MOLD_DUE` 90% → 80% theo quy định (WebSetting Notify); 2 khuôn chuyển sang Sắp hạn | anh Sơn duyệt |
| 02/12/2026 | Xác nhận: VP xác nhận số shot lệch; báo cáo shot khách hằng ngày đầu buổi sáng theo form khách; Wi-Fi ổn; KHSX hay đổi giữa ca, file ở D:\MES_KHSX | anh Sơn |
| 02/12/2026 | Xác nhận: VP chưa có tài khoản MES (cần tạo); đội bảo trì máy riêng muốn ghi MES; công nhân không cần xem KHSX; anh Sơn duyệt báo lỗi | anh Sơn |
| 02/12/2026 | Xác nhận: có leader line + tổ trưởng; NG nhập ERP Ecount (có API, muốn kết nối); check sheet CN ghi giấy, tổ trưởng/leader line nhập hệ thống; sắp lắp TV giữa xưởng; không còn vai trò khác | anh Sơn |
| 02/12/2026 | Xác nhận: sơ đồ CN → leader line → tổ trưởng → trưởng ca → quản lý; VP hành chính, QC theo ca; lý do dừng nhập < 15 phút; VP làm báo cáo shot khách | anh Sơn |
| 02/12/2026 | Xác nhận: 2 ca dùng MES như nhau; còn ghi song song thay khuôn/shot khuôn + phiếu sản lượng ca (ý tưởng #12, #13); bảng câu hỏi đã trả lời hết | anh Sơn |
| 08/12/2026 | Thêm: 2 tổ (mỗi tổ 1 trưởng ca) luân phiên 2 tuần ngày / 2 tuần đêm, có lúc kéo dài / hoãn; 1 kỹ sư đã nghỉ việc, xóa tài khoản | anh Sơn |
| 16/12/2026 | Xác nhận: nhóm Thiết bị = đội bảo trì máy, ca đêm có người trực sửa, trưởng ca duyệt đóng lỗi; máy nước nóng / lạnh thiếu ở 10 máy ép (theo check sheet 16/12) là do máy nước hỏng đang chờ sửa | anh Sơn |
| 16/12/2026 | Xác nhận: đội Thiết bị tự sửa hết (máy nước, jig, hot runner, 5S); máy nước chưa có mã; chưa quy định ai quyết định khi máy ép thiếu máy nước mà vẫn chạy | anh Sơn |
| 16/12/2026 | Làm rõ: Thiết bị sửa phần hỏng để máy chạy được; kỹ thuật đúc setup và vận hành khi máy đã chạy bình thường | anh Sơn |
| 16/12/2026 | Xác nhận: ~70 máy nước; thiếu thì lấy từ máy dừng hoặc chạy 1 máy nước; phụ trợ hỏng vẫn giao Thiết bị; muốn tem QR tài sản + lịch sử sửa / bảo trì | anh Sơn |
| 16/12/2026 | Xác nhận: máy ép chạy lại thì MES tự đóng lỗi; phụ trợ mỗi loại ~40 cái, chưa có danh sách tài sản, chưa có lịch bảo trì định kỳ | anh Sơn |
