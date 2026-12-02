# Hiện trạng dùng MES (đo từ DB, không tên người)

Đo bằng `sqlcmd -S localhost,14330 -E -C -d MES -W -s"|" -i CongCu\VanHanh\DoHienTrang.sql`. Lần đo mới → THÊM cột ngày, giữ cột cũ để so xu hướng. Nhận định có "(cần anh Sơn xác nhận)" là suy luận từ số liệu.

## 1. Số liệu
| Chỉ số | 02/12/2026 (7 ngày) | 02/12/2026 (30 ngày) |
|---|---|---|
| Tài khoản: Admin / Engineer / Viewer / Supervisor | 1 / 17 / 3 / **0** | – |
| Tài khoản đăng nhập trong 7 ngày | 19 / 21 (Engineer 15/17) | 19 / 21 |
| Máy có dữ liệu 24 h / có shot 24 h | 37 / 27 (của 37) | – |
| Sự kiện dừng / tỷ lệ đã gán lý do (theo sự kiện) | 9.663 / **88,8 %** | 15.373 / 71,6 % |
| Phút dừng đã gán lý do | **97,3 %** | 93,7 % |
| Check sheet: số phiếu / tỷ lệ ô đã điền / số cột đã xác nhận | 17 / 96,6 % / **0** | 17 / 96,6 % / 0 |
| Thay khuôn ghi nhận (lắp / tháo) | 37 (35 / 2) | 55 (51 / 4) |
| Lần nhập số shot khuôn (kiểm tra định kỳ) / đang chờ nhập | 149 (100) / 2 | 178 (117) / 2 |
| Bản ghi hàng NG (`#rejects`) | **0** | **0** |
| Báo lỗi / góp ý trên web | 0 | 0 |
| Dòng KHSX ca / số ngày có KH | 289 / 10 | 786 / 30 |

Thao tác ghi 7 ngày theo Role: Admin – thay khuôn 18, ghi shot 28, xác nhận shot 22, điều kiện đúc tay 31, check sheet 18 ô; Engineer – lý do dừng 47, thay khuôn 20, ghi shot 93, xác nhận shot 32, check sheet 2 ô; hệ thống tự ghi shot 29.

## 2. Nhận định (02/12/2026)
1. **Lý do dừng dùng tốt**: 97 % thời gian dừng đã có lý do trong 7 ngày (tăng từ 94 % / 30 ngày) – phần lớn do tự gán; chỉ 47 lần gán tay. Gán tay do kỹ thuật nhập tại máy (xác nhận 02/12).
2. **Shot khuôn và thay khuôn đang chạy thật**: 149 lần nhập shot / 7 ngày, chủ yếu do tài khoản Engineer; chỉ 2 khuôn chờ nhập.
3. **Hàng NG chưa dùng trên MES**: 0 bản ghi trong 30 ngày → NG ghi giấy tại máy rồi leader line / QC / công nhân nhập lên **ERP Ecount** (xác nhận 02/12).
4. **Check sheet trên MES đang thử** (xác nhận 02/12: chính thức vẫn ghi giấy): 17 phiếu, chưa cột nào xác nhận.
5. **Không dùng Role Supervisor**: đã xác nhận 02/12 – kỹ thuật chia 3 loại (đúc / khuôn / nhựa), ai cũng được nhập liệu → giữ Engineer có chủ đích.
6. **Thao tác của Admin là thử nghiệm / đào tạo** (xác nhận 02/12) → khi đo mức dùng thật, chỉ tính Engineer / Viewer / hệ thống; check sheet thật hiện gần như chưa dùng (Engineer 2 ô / 7 ngày).
7. **Báo lỗi trên web không ai dùng** trong 30 ngày.
8. 10 / 37 máy không có shot 24 h (có thể không có kế hoạch / đang dừng) – đối chiếu KHSX.
9. **Hai ca dùng MES như nhau** (02/12). Còn ghi giấy / Excel song song: thay khuôn + shot khuôn, phiếu sản lượng ca → nhập 2 lần (ý tưởng #12, #13).

## 3. Ý tưởng cải tiến rút ra từ trả lời (chưa duyệt làm – hỏi anh Sơn trước khi đặc tả)
| # | Ý tưởng | Căn cứ (02/12/2026) |
|---|---|---|
| 1 | **Ghi lý do khi đổi setpoint**: tại `#changes`, kỹ thuật bấm vào thay đổi để chọn / ghi lý do; số đỏ nhắc thay đổi chưa có lý do | Anh muốn ghi lý do trên MES; MES đã bắt được thay đổi |
| 2 | **Giao ca trên MES** thay KakaoTalk / Zalo: tóm tắt ca tự động (máy dừng, NG, khuôn thay, việc tồn) + ghi chú trưởng ca, ca sau xác nhận đã đọc | Giao ca đang qua chat |
| 3 | **Giới hạn sửa điều kiện đúc cho kỹ thuật đúc** (nhóm kỹ thuật trong tài khoản hoặc quyền riêng tài khoản ở `#access`) | Chỉ kỹ thuật đúc được sửa; MES cho mọi Engineer |
| 4 | **Rút bước nhập lý do dừng / shot khuôn** (gợi ý lý do hay dùng, nhập nhanh từ thông báo) | 2 việc hay bỏ sót nhất; phàn nàn "nhiều bước" |
| 5 | **Nhập NG trên điện thoại** thay giấy (màn `#rejects` tối ưu 1 tay) | NG ghi giấy; công nhân dùng điện thoại cá nhân |
| 6 | Hướng dẫn ngắn / đào tạo theo vai trò | "Chưa quen, cần đào tạo" |
| 7 | **Quy trình PM khuôn trên MES**: MES đã có shot khuôn → tự cảnh báo khuôn sắp / quá kỳ PM (thay Excel + nhóm chat của văn phòng); bước PM có chụp ảnh, gửi / lưu xác nhận của khách trước khi cho khuôn chạy lại | VP thống kê PM bằng Excel; khách phải xác nhận ảnh PM (02/12) |
| 8 | **Tóm tắt ca / giao ban 1 trang** (OEE, sản lượng so KH, dừng chính, NG) dùng chung cho giao ca (#2) và báo cáo tự động cho khách / ban giám đốc | Mục tiêu 3–6 tháng; chưa họp bằng số liệu MES |
| 9 | **Bảo trì máy trên MES**: đội bảo trì ghi sự cố / bảo trì định kỳ theo máy, nối với lý do dừng | Đội bảo trì riêng muốn ghi MES (02/12) |
| 10 | **Kết nối ERP Ecount (API)**: lấy NG (và có thể sản lượng / lệnh SX) từ Ecount về MES thay vì nhập 2 lần; tính OEE chất lượng | NG đang nhập Ecount, Ecount có API, anh muốn kết nối sau này (02/12) |
| 11 | **TV giữa xưởng**: dùng Andon TV (Grafana `mes-andon` kiosk) – rà bố cục cho xem từ xa trước khi lắp | Sắp lắp TV giữa xưởng (02/12) |
| 12 | **Bỏ phiếu sản lượng ca giấy**: MES đã đếm shot × cavity theo máy / ca → màn / bản in sản lượng ca để tổ trưởng xác nhận thay phiếu giấy | Sản lượng ca còn ghi giấy song song (02/12) |
| 13 | **Bỏ sổ thay khuôn / shot khuôn song song**: rà xem sổ giấy / Excel còn cột nào MES chưa có, bổ sung để bỏ sổ | Thay khuôn + shot khuôn còn ghi song song (02/12) |

**Mục tiêu 3–6 tháng (anh Sơn, 02/12/2026):** bỏ giấy (NG, check sheet, giao ca) · nâng OEE / sản lượng theo KH · báo cáo tự động cho khách hàng / ban giám đốc.

**Thứ tự ưu tiên (anh Sơn duyệt 02/12/2026, bắt đầu đợt 1):**
- Đợt 1 (nhỏ): #11 bố cục TV (gộp gói B Grafana) · #14 cảnh báo khuôn > 4.000 shot / 24 h · #3 quyền sửa điều kiện đúc · #13 (chờ anh gửi mẫu sổ) · #7a tài khoản VP nhận MOLD_DUE / MOLD_OVER (chờ anh tạo tài khoản)
- Đợt 2 (bỏ giấy): #12 sản lượng ca → #4 rút bước nhập → #8 tóm tắt ca
- Đợt 3: #7b PM khuôn có ảnh + xác nhận khách · #1 lý do đổi setpoint · #2 giao ca
- Để sau: #10 Ecount API · #9 bảo trì máy · #6 đào tạo kèm mỗi đợt · **#5 bỏ** (NG đã nhập Ecount, dùng #10 thay)

## 4. Lệch giữa quy định và cấu hình MES (đo 02/12/2026)
| Quy định (anh Sơn) | MES hiện tại | Đề xuất |
|---|---|---|
| PM 30.000 shot / lần | 233 khuôn đặt `Mold.MaintIntervalShots = 30000`; 25 khuôn để trống → dùng `WebSetting System.moldDefaultMaint` = **30000** (đã cài 01/12; 50000 chỉ là mặc định trong code) | ĐÚNG – không cần sửa (anh Sơn chọn mặc định 30.000, đã đúng sẵn) |
| Cảnh báo ở 80 % | Quy tắc thông báo `MOLD_DUE` ngưỡng **90 %**, chỉ gửi Role Engineer; `MOLD_OVER` 100 % → Engineer + Admin. `vw_MoldShotStatus` (Sắp hạn) dùng cùng ngưỡng | **ĐÃ SỬA 02/12/2026** (anh Sơn duyệt): `MOLD_DUE` 90 → 80 % (SQL `JSON_MODIFY` WebSetting Notify; khôi phục = đặt lại 90). Kiểm tra: `vw_MoldShotStatus` 2 khuôn Sắp hạn (83–91 %). Văn phòng (người thống kê PM) chưa có tài khoản / Role riêng để nhận |
| Mỗi khuôn ≤ 4.000 shot / 24 h (quá thì phải tháo counter) | Chưa có cảnh báo | Ý tưởng: cảnh báo khuôn > 4.000 shot / 24 h (nhắc tháo counter) |
| Thông báo theo vai trò (4 loại) | Có: STOP_LONG 15 phút (Supervisor + Engineer), ALARM 5, OFFLINE 10 (Admin), MOLD_DUE / MOLD_OVER, SYSTEM. Chưa có: sản lượng chậm so KH (trưởng ca), tóm tắt cuối ca (quản lý) | Ý tưởng #8 + quy tắc mới |
| Chỉ kỹ thuật đúc sửa điều kiện đúc | Mọi Engineer sửa được `#cond` | Ý tưởng #3 |
| Nhân viên văn phòng xác nhận số shot lệch + làm báo cáo shot khách hằng ngày | Xác nhận shot cần Role ≥ Supervisor; chưa rõ VP có tài khoản riêng | Kiểm tra / tạo tài khoản VP (Supervisor) – hỏi anh |
| KHSX hay đổi giữa ca | MES đọc `D:\MES_KHSX` định kỳ | Kiểm tra chu kỳ đọc lại KHSX đủ nhanh khi đổi giữa ca |
| Văn phòng thống kê PM / xác nhận shot / báo cáo khách | **Chưa có tài khoản MES** (02/12) | Anh Sơn tạo tài khoản VP (Supervisor), thêm vào quy tắc thông báo MOLD_DUE / MOLD_OVER |
| Đội bảo trì máy muốn ghi trên MES | Chưa có chức năng bảo trì máy | Ý tưởng #9 |
