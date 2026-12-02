# Đo thử quy tắc "sửa gọn" (QUY_TAC_GON.md)

Mục tiêu: sau 3 việc thật có đính `QUY_TAC_GON.md`, so với các lượt trước để quyết định giữ / chỉnh / bỏ (báo anh Sơn).

Mốc so sánh (trước khi áp dụng): gói 2026-12-02i giảm log Sumitomo – đặc tả 4 điểm, Hydrogen medium, 34 s, +32/−3 dòng `SumitomoDriver.cs`, 1 vòng, review không lỗi.

| Ngày | Việc / gói | Model | Thời gian `giao` | Dòng +/− | Số vòng sửa | Lỗi review | Có kiểm tra kèm? | Ghi chú (làm thừa / thiếu?) |
|---|---|---|---|---|---|---|---|---|
| 02/12 | Dừng ngắn gán cho lần dừng dài (DowntimeAuto.cs) | high | 61 s | +15/−4 (+ LICH_SU 8) | 1 + Claude tự sửa 3 dòng | 1: `continue` chặn luật 0 khi người dùng tự chọn DUNGNGAN → vòng gán/gỡ (Hydrogen TỰ nêu ở dòng Rủi ro) | Không (spec không đòi kịch bản; Claude thử bằng API + SQL MES_THU) | Không làm thừa; tự bỏ `DowntimeLog.Write` vì hàm chặn mã null và ghi rõ. 3 dòng cuối báo cáo đủ, có ích. |
| 02/12 | Chip ngày cho #shothour (dateChips chế độ 1 ngày) | high | 169 s | app.js +11/−8, ChipNgay.mjs +23/−5 | 1, 0 lỗi review | 0 | Có – mở rộng `ChipNgay.mjs` cho #shothour (đạt, chỉ 1 lần gọi API) | Diff tối thiểu, giữ nguyên nhánh 2 ô; tự nêu rủi ro chip "Hôm nay" lệch trước giờ vào ca; không sửa huongdan vì không có mục Shot theo giờ (đúng) nhưng không nói rõ trong báo cáo. |
| 02/12 | #users thu gọn trên điện thoại (mobile + nút Sửa) | high | 134 s | app.js +14/−1, kịch bản mới 84 dòng | 1, 0 lỗi review | 0 | Có – `NguoiDung_ThuGon.mjs` (375 thu/mở/Sửa, 1366 giữ nguyên, lỗi JS) – đạt ngay lần đầu | Không sửa hàm dùng chung `grid()`; máy tính giữ nguyên; huongdan không sửa nhưng không nói lý do. |

Kết luận (02/12/2026, sau 3 việc):
- Diff nhỏ, đúng phạm vi, không làm thừa ở cả 3 việc; không thêm hàm / tùy chọn / thư viện.
- Dòng "Rủi ro" ở cuối báo cáo có ích (việc 1 Hydrogen tự nêu đúng lỗi Claude phải sửa).
- Có kiểm tra kèm khi đặc tả đòi (việc 2, 3) – kịch bản chạy đạt ngay; việc 1 (C#) không có vì đặc tả không đòi → lần sau đặc tả C# nên đòi `GoiApi.ps1` / SQL kiểm.
- Thiếu: 2/3 lượt không nói rõ vì sao bỏ qua phần tài liệu → đã đủ trong mục 6 (Bỏ qua / chưa kiểm), cần nhắc trong đặc tả.
- Không có lượt so sánh "không đính quy tắc" cùng việc → chỉ so với mốc gói 02i: số dòng tương đương, chất lượng báo cáo tốt hơn. Đề xuất: GIỮ.
