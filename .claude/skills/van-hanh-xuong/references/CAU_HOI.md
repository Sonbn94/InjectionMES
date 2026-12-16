# Bảng câu hỏi vận hành – hỏi dần anh Sơn (3–5 câu / lần)

`[~]` = trả lời một phần. Đánh `[x]` khi đã trả lời + ghi file đã cập nhật (vd `→ TO_CHUC.md`). Câu có tên người → trả lời ghi vào `RiengTu\NHAN_SU.md`.
Ưu tiên: **A** = ảnh hưởng thiết kế MES ngay · **B** = nên biết · **C** = bổ sung.

## 1. Tổ chức chung
- [x] (A) Xưởng có những vai trò nào? → kỹ thuật = 3 loại đúc / khuôn / nhựa, đều Engineer (02/12); mỗi ca 5–8 kỹ thuật, 20–40 công nhân; + leader line, tổ trưởng, QC, văn phòng, bảo trì, kế hoạch; không còn vai trò khác (02/12) (quản lý xưởng, trưởng ca, tổ trưởng, kỹ thuật khuôn, kỹ thuật máy / điều kiện đúc, công nhân đứng máy, QC, kho, kế hoạch, bảo trì…) Mỗi vai trò mấy người, mỗi ca mấy người?
- [x] (A) Ai báo cáo cho ai (sơ đồ tổ chức)? Ai là người quyết định khi máy dừng lâu / hàng NG nhiều? → trưởng ca + kỹ thuật phụ trách quyết định (02/12); CN → leader line → tổ trưởng → trưởng ca → quản lý xưởng (02/12)
- [x] (B) Ca ngày 08–20, ca đêm 20–08 có đúng cho mọi bộ phận không? Có đảo ca theo tuần không? Ngày nghỉ của xưởng? → đảo ca 2 tuần, nghỉ Chủ nhật (02/12); VP hành chính, QC theo ca (02/12)
- [x] (B) Một công nhân đứng mấy máy? Có khu vực / dãy máy cố định theo người không? → linh hoạt theo KHSX từng ca (02/12)

## 2. Công nhân đứng máy
- [x] (A) Công nhân dùng MES bằng gì: điện thoại cá nhân, tablet gắn máy, hay không dùng (tổ trưởng nhập hộ)? → điện thoại cá nhân (02/12, TO_CHUC.md)
- [x] (A) Có đeo găng khi thao tác màn hình không? Đọc tiếng Việt có dấu tốt không, có cần chữ to / biểu tượng hơn? → tháo găng khi bấm, chữ ổn (02/12)
- [x] (A) Ai nhập lý do dừng máy: công nhân tại máy hay tổ trưởng cuối ca? Thường nhập trễ bao lâu? → kỹ thuật nhập tại máy (02/12); ngay / dưới 15 phút (02/12)
- [x] (A) Ai đếm và nhập hàng NG, lúc nào (từng lần hay cuối ca)? → hiện ghi giấy tại máy (02/12); leader line / QC / công nhân nhập ERP Ecount; muốn kết nối API sau (02/12)
- [x] (B) Công nhân có cần xem kế hoạch / tiến độ ca trên MES không? → không, trưởng ca phân công miệng (02/12)

## 3. Tổ trưởng / trưởng ca
- [x] (A) Đầu ca và cuối ca tổ trưởng làm gì trên MES (check sheet, xác nhận, giao ca)? → chưa có việc cố định (02/12)
- [x] (A) Check sheet: ai điền, ai ký xác nhận, ai xử lý hạng mục NG? → chính thức vẫn giấy, MES đang thử (02/12); công nhân ghi giấy, tổ trưởng / leader line nhập hệ thống (02/12)
- [x] (B) Giao ca giữa 2 ca có biên bản giấy không? Có muốn đưa vào MES không? → gửi qua KakaoTalk / Zalo, muốn cải tiến (02/12, HIEN_TRANG mục 3)
- [x] (B) Tổ trưởng có dùng màn hình TV Andon để điều phối không? → chưa; sắp lắp TV giữa xưởng (02/12)

## 4. Khuôn & kỹ thuật
- [x] (A) Ai thay khuôn (đội riêng hay công nhân + kỹ thuật)? Ai bấm ghi nhận thay khuôn trên MES? → kỹ thuật khuôn thay + tự ghi (02/12, TO_CHUC.md)
- [x] (A) Ai chụp / nhập số shot khuôn (bộ đếm cơ khí), bao lâu một lần? Ai xác nhận số lệch? → kỹ thuật nào cũng nhập, theo số đỏ menu (02/12); VP xác nhận số lệch (02/12)
- [x] (A) Ai được đặt điều kiện đúc chuẩn và sửa setpoint trên máy? Có quy định phải ghi chú khi đổi thông số không? → chỉ kỹ thuật đúc; muốn ghi lý do trên MES (02/12, TO_CHUC.md)
- [x] (B) Bảo dưỡng khuôn (BD) theo shot: ai lên lịch, ai làm, ghi ở đâu ngoài MES? → VP thống kê Excel + nhóm chat; ảnh PM gửi khách xác nhận (02/12); PM 30k shot, cảnh báo 80%, KT khuôn làm, VP gửi ảnh (02/12, TO_CHUC.md)
- [x] (C) Bảo trì máy (không phải khuôn): ai phụ trách, có muốn ghi trên MES không? → đội bảo trì riêng, muốn ghi MES (02/12, ý tưởng #9); = nhóm Thiết bị, ca đêm có trực, trưởng ca duyệt đóng (16/12, TO_CHUC.md)

## 5. Kế hoạch – kho – QC
- [x] (A) Ai lập file Excel KHSX, cập nhật lúc nào, để ở đâu? Có đổi kế hoạch giữa ca không? → phòng kế hoạch, hằng ngày (02/12); hay đổi giữa ca, file D:MES_KHSX (02/12)
- [x] (B) QC kiểm tra ở đâu (tại máy / khu QC)? NG do QC phát hiện có nhập MES không? → QC riêng, kiểm tại máy (02/12); NG ghi giấy rồi nhập ERP Ecount, không nhập MES (02/12)
- [x] (B) Báo cáo shot cho khách hàng: ai làm, gửi khách nào, bao lâu một lần? → hằng ngày đầu buổi sáng theo form khách (02/12); văn phòng làm (02/12)
- [x] (C) Kho nguyên liệu / thành phẩm có liên quan MES không (sấy hạt, xuất kho theo lệnh)? → không (02/12)

## 6. Quản lý & sử dụng số liệu
- [x] (A) Quản lý xem MES / Grafana lúc nào, chỉ số nào quan trọng nhất (OEE, sản lượng, NG, dừng máy)? → TV Andon + báo cáo tuần/tháng; OEE + sản lượng so KH (02/12)
- [x] (A) Có họp giao ban hằng ngày / tuần dùng số liệu MES không? Cần báo cáo dạng gì? → chưa họp bằng số liệu MES (02/12)
- [x] (B) Thông báo (chuông / điện thoại): ai cần nhận loại thông báo nào? → 4 loại theo vai trò (02/12, TO_CHUC.md)
- [x] (B) Ai duyệt báo lỗi / góp ý trên web? → anh Sơn (02/12)

## 7. Hiện trạng & khó khăn
- [x] (A) Bộ phận / ca nào dùng MES tốt, chỗ nào còn ghi giấy song song? → 2 ca như nhau; song song: thay khuôn / shot khuôn, sản lượng ca (02/12)
- [x] (A) 3 việc nhập liệu bị bỏ sót / trễ nhiều nhất hiện nay? → lý do dừng, số shot khuôn (02/12)
- [x] (A) Phàn nàn thường gặp của công nhân / tổ trưởng về MES? → nhập mất thời gian / nhiều bước; chưa quen, cần đào tạo (02/12, TO_CHUC.md)
- [x] (B) Wi-Fi xưởng có chỗ nào yếu / mất sóng không (ảnh hưởng điện thoại, tablet)? → ổn định toàn xưởng (02/12)
- [x] (C) Mục tiêu 3–6 tháng tới với MES (giấy → 0, OEE mục tiêu, mở rộng máy…)? → bỏ giấy, nâng OEE/sản lượng, báo cáo tự động (02/12, HIEN_TRANG)
