# Kế hoạch: Check sheet thiết bị hằng ngày (SPEC-MES-CS-001)

Trạng thái: anh Sơn duyệt 16/12/2026; đã làm và thử trên MES_THU, **đã cài 16/12/2026 10:49** (gói 2026-12-16d, mẫu đang tắt).

## Đã chốt (anh Sơn 16/12/2026)
1. Mở rộng phân hệ Check sheet đang có, không làm phân hệ riêng.
2. Thêm nhãn **bộ phận** cho tài khoản (Thiết bị / Kỹ thuật…), giữ nguyên các vai trò hiện có.
3. Mỗi ca kiểm **đủ 37 máy + 2 khu vực ngoài xưởng**, kể cả máy dừng. **Đổi 16/12/2026 (gói 16g):** máy dừng không bắt buộc kiểm, chỉ máy có shot trong ca + 2 khu vực ngoài xưởng.
4. Báo lỗi qua chuông + thông báo đẩy MES trước; Zalo làm sau.

## Đối chiếu đặc tả
| Yêu cầu | Hiện có | Việc làm |
|---|---|---|
| OK / NG, ảnh + mô tả bắt buộc khi NG, Tất cả OK, quét QR | Có | Thêm: mô tả ≥ 5 ký tự, chọn nhóm lỗi Thiết bị / 5S |
| 37 máy + 2 khu vực, hạng mục khác nhau | Mẫu chỉ nhận một loại đối tượng | Cho mẫu loại Máy thêm khu vực; hạng mục có phạm vi áp dụng (khí nén / nước / máy / máy mẫu) |
| Phiên kiểm tra theo ca, Hoàn tất ca (BR-03) | Chưa | Bảng phiên ca; chỉ hoàn tất khi đủ 39 điểm |
| Quá 60 phút báo đỏ (BR-02) | Có `CHECK_LATE` theo từng phiếu | Gộp 1 thông báo / ca, đỏ trên màn tổng hợp |
| Xử lý NG có ảnh trước / sau | Có: Mới → Đang xử lý → Đã xử lý | Thêm **Chờ duyệt → Đóng**, Trả lại |
| 5S hạn 24 giờ (BR-05) | Có cột `DueAt`, chưa dùng | Tự đặt hạn, quá hạn báo quản lý |
| Máy mẫu + bàn giao | Chưa | Cờ máy mẫu + phiếu bàn giao (Thiết bị tạo, Kỹ thuật xác nhận) |
| Lưới trạng thái, dashboard, lịch sử máy | Một phần trong Báo cáo | Thẻ **Thiết bị** |
| Excel | Có theo bảng tháng | Thêm Excel theo ca + danh sách lỗi; PDF dùng In có sẵn |

## Mặc định đề xuất
- Mã máy dùng mã thật A-01…B-14, không đổi sang M01–M37.
- Hai mốc hạn mỗi ca, xem mục Thời gian. Ca nghỉ theo Lịch sản xuất thì không mở phiên.
- Cả nhóm Thiết bị dùng chung một phiên ca; mỗi dòng ghi đúng người kiểm.
- Robot: mọi máy. Hot runner, jig gate, máy sấy, camera thay đổi theo máy: chọn **Không có**, ca sau phiếu tự nhớ.
- Người duyệt đóng: người bộ phận Thiết bị hoặc Quản trị, không phải người vừa xử lý.
- Điện thoại: mở camera trực tiếp và đóng dấu giờ lên ảnh; không có nút chọn ảnh từ thư viện. Trình duyệt không chặn được tuyệt đối.
- Mẫu cũ `CS_THIETBI` (12 hạng mục, đang tắt) giữ nguyên, không bật.

## Hạng mục kiểm tra (anh Sơn duyệt 16/12/2026)
Căn cứ: `StatusEvent` 17/11–16/12/2026 (gần 1 tháng). Giờ dừng phân nhóm theo từ khóa trong ghi chú của lý do hỏng máy + khác; nhiều lần dừng không ghi chú nên số thật có thể cao hơn. Tổng lý do hỏng máy: 71 giờ.

| Nhóm hỏng | Giờ dừng | Số máy | SPEC gốc |
|---|---:|---:|---|
| Jig / body cắt, dập, khoan gate | 21,9 | 6 | **Chưa có** |
| Máy sấy nhựa (ghi ở lý do vật liệu) | 21,0 | – | **Chưa có** |
| Robot, tay gắp, giác hút | 19,2 | 15 | Chỉ có nguồn + cảm ứng |
| Nước, ống nước, máy nước | 6,3 | 10 | Có |
| Nhiệt, hot runner, sensor nhiệt | 3,5 | 4 | Có |
| Dầu, mỡ | 2,0 | 2 | **Chưa có** |
| Camera | 1,7 | 6 | **Chưa có** |
| Cảm biến, cửa an toàn | 0,3 | 1 | **Chưa có** (giữ vì an toàn) |
| Khí nén | 0,1 | 1 | Có |

**Mỗi ca – mọi máy**
| Mã | Hạng mục | Đạt khi | Máy dừng |
|---|---|---|---|
| CI-03 | Khí nén tại máy | Không xì ở khớp nối, van | Có |
| CI-04 | Máy nước, ống nước | Chạy ổn định, ống không phồng / rò | Chỉ xem rò |
| CI-06 | Robot và tay gắp | Giác hút, kẹp gate chắc; dây, ốc không lỏng | Không |
| CI-08 *(mới)* | Cửa an toàn, cảm biến cửa | Đủ, không bị nối tắt, dây không đứt | Có |
| CI-09 *(mới)* | Dầu mỡ, tiếng ồn, rung | Không rò dầu, không tiếng lạ | Chỉ xem rò |

**Mỗi ca – chỉ máy có thiết bị**: CI-05 Hot runner · CI-10 *(mới)* Jig / body gate · CI-11 *(mới)* Máy sấy nhựa tại máy · CI-12 *(mới)* Camera kiểm hàng · CI-07 5S máy mẫu.

**Ngoài xưởng**: khí nén và nước nhập **số đo** (áp suất, nhiệt độ nước, mức nước) thay cho chỉ OK / NG, để thấy xu hướng. Giới hạn (anh Sơn 16/12): khí 6–8, nước 4–7 kg/cm².

**Mỗi tuần** (ca ngày, chia ~6–7 máy / ngày, sau giờ đầu ca): nút dừng khẩn (thử lúc máy dừng), interlock robot, lọc quạt tủ điện, lọc máy nước, mức dầu máy thủy lực, đèn báo.

**Không đưa vào**: pin yếu, alarm, nhiệt độ xi lanh – MES đã tự đọc từ máy. 5S con người / line – thuộc mẫu 3D5S của sản xuất.

## Thời gian (tính lại 16/12/2026)
Ước tính chưa bấm giờ thực tế: máy chạy 95 giây (mở phiếu 10, đi 15, khoảng 7 mục × 10); máy dừng 45 giây; ngoài xưởng 8 phút; 3 lỗi NG × 1,5 phút; cộng 10 % dự phòng. Số máy có shot mỗi ca từ 07/12 đến 16/12 (bỏ Chủ nhật): 13–24, thường 16–21.

| Trường hợp | 1 người | 2 người (chia A / B) |
|---|---:|---:|
| 20 máy chạy – ngoài xưởng + máy chạy | 49 phút | ~25 phút |
| 20 máy chạy – đủ 39 điểm | 63 phút | ~32 phút |
| 24 máy chạy – ngoài xưởng + máy chạy | 56 phút | ~28 phút |
| 24 máy chạy – đủ 39 điểm | 66 phút | ~33 phút |

Đề xuất **2 mốc**, chỉnh được ở Cài đặt hệ thống:
- **Mốc 1 – 60 phút** (09:00 / 21:00): ngoài xưởng + máy đang chạy. Trễ thì báo đỏ.
- **Mốc 2 – 120 phút** (10:00 / 22:00): đủ 39 điểm, bấm Hoàn tất ca.
- Sau 1 tuần dùng thật, lấy giờ lưu phiếu để chỉnh lại.

## Chống chấm khống
Ngày 26/11/2026 có 9 phiếu thiết bị lưu liên tiếp, cách nhau 4–6 giây. Đề xuất: phải quét QR tại máy mới mở được phiếu (mở bằng danh sách thì ghi dấu **Không quét QR**); hai phiếu cách nhau dưới 20 giây thì đánh dấu cho quản lý xem.

## Các bước
1. **SQL 117** (chỉ thêm cột / bảng, không xóa dữ liệu): bộ phận tài khoản, cờ máy mẫu, nhóm lỗi + trạng thái chờ duyệt của việc, phiên ca, phiếu bàn giao; thiết bị đi kèm từng máy, nạp hạng mục ở mục dưới. Số 117 kiểm lại lúc làm vì có phiên khác chạy song song.
2. **Máy chủ web**: kiểm quyền theo bộ phận, lưu phiếu, phiên ca, duyệt đóng, thông báo, Excel.
3. **Giao diện**: thẻ Thiết bị (lưới, phiếu, tổng hợp), Việc cần xử lý, bộ phận ở trang Người dùng.
4. **Kiểm thử trên MES_THU**: cả hai ca, qua nửa đêm, ngoại tuyến, hai người cùng điền, phân quyền, 3 cỡ màn hình.
5. Anh duyệt ảnh thật → cài (có SQL, xin duyệt lại) → gán bộ phận cho tài khoản → bật mẫu.

## Rủi ro chính
- Trạng thái việc xử lý đang ghi cứng ở nhiều chỗ (web, SQL, Grafana): phải sửa đồng bộ, nếu sót sẽ tạo việc trùng hoặc đếm sai.
- Hàng đợi ngoại tuyến: phiếu lưu khi mất mạng phải giữ được nhóm lỗi và báo lỗi đúng phiếu.
- Ca đêm mở phiếu sau nửa đêm phải thuộc ngày hôm trước.
