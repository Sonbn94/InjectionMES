# BÀN GIAO – Đọc dữ liệu máy ép SUMITOMO qua giao thức iii-System (21/11/2026)

Người dùng: anh Sơn (KB Tech), trả lời tiếng Việt, ngắn gọn. Dự án chung: **InjectionMES** (thu thập dữ liệu ~30 máy ép, SQL Server Express + MesWeb + Grafana, C# .NET Framework 4.7, không NuGet). GĐ1 FANUC Roboshot xong; đây là **GĐ2 – máy Sumitomo**.

Kèm theo file này: `SumitomoProbe_v1.1.zip` (công cụ test, mã nguồn `src/Program.cs`), `Sumitomo_ConfigJson.json` (bản đồ dữ liệu).

---

## 1. Nguồn phân tích
Reverse từ file của máy (Windows CE x86, SHI/NEC "iii-System" v3.40): `pIjCom.exe`, `CsInfoModCli.dll` (Start_CsCli, SetSyncData_CsCli, SetAsyncData_CsCli…), `CsSyncModCli.dll`, `CsAsyncSndCli.dll`, `CsDtpModCli.dll`.

## 2. Kiến trúc
- **Máy ép = TCP CLIENT**, PC = **SERVER**. IP server cài trong máy: registry `iiiServerIPAddress` hoặc `\pIjComInit.txt` `[pIjCom] ServerIP` (mặc định 192.168.1.10). Máy kết nối lại mỗi 5 s.
- Cổng: **8501** Sync (shot, PC hỏi vòng, mã kênh 0x10) · **8502** Async (máy tự đẩy sự kiện, 0x11) · **8504** Dtp OutSock (máy gửi yêu cầu điều kiện ép) · **8505** Dtp InSock (PC gửi yêu cầu; 0x12 upload, 0x13 download). Máy chỉ mở 8505 sau khi 8504 handshake xong.

## 3. Khung truyền (little-endian)
Header 16 byte:
| Off | Kiểu | Nội dung |
|---|---|---|
| 0 | u8 | seq (ACK phải echo) |
| 1 | u8 | mã kênh 0x10/0x11/0x12/0x13/0x14 (bên nhận kiểm tra) |
| 2 | u8 | station = 0 (async: máy echo byte 4 của server) |
| 3–B | | 0 |
| C | u16 | số record (máy gửi) / code (server gửi – **phải ≠ 0** ở 8501 và Dtp, nếu không máy bỏ qua) |
| E | u16 | độ dài data |
| 10 | … | data |

- **Handshake**: ngay khi accept, PC gửi seq=0, mã kênh, C=1, len=2, data `00 00`. Thiếu bước này máy không làm việc.
- **ACK**: header + data u16: `0000` OK, `FFFC` lỗi DB, khác = lỗi (>5 lỗi liên tiếp máy ngắt).
- Giới hạn bộ đệm nhận của máy: 8501 400 byte, 8502 100 byte (len đọc 1 byte có dấu), Dtp 0xA400.
- **Dtp**: máy gửi thừa 30 byte sau phần data (len+0x2E) → server phải đọc theo len rồi bỏ phần dư. Data Dtp có sub-header 22 byte: +0 loại (0x10/0x11 điều kiện ép, 0x40/0x41, 0x50), +1 tham số, +2 trạng thái (1 yêu cầu, 2 trả lời), +4 u32 id, +8 u16 kết quả (0 OK, FFFC lỗi, FFFB không có handler, FFFE không hỗ trợ), +0x0A..0x15 = 0, sau đó chuỗi UTF-16 phân cách dấu phẩy.

Trình tự:
- **8501**: PC poll `[seq N, 0x10, C=1, data 01 00]` (01 = CS_DATA_SHOT) → máy trả `[seq N, C=số record, records]` (rỗng nếu chưa có shot) → PC ACK seq N. Máy chờ poll tối đa ~65 s. Record nằm trong hàng đợi máy tới khi được ACK (mất kết nối vẫn giữ, gửi bù sau).
- **8502**: máy gửi `[seq 1..255, 0x11, records]` → PC ACK cùng seq (máy chờ 60 s). Heartbeat mỗi 3 s.

## 4. Record (8501/8502), kích thước = 0x26 + len chuỗi
| Off | Nội dung |
|---|---|
| 0x00 u8 | **loại** |
| 0x01 u8 | B (thường 0; 0xFF ở heartbeat) |
| 0x02 6×i32 | msi: Msi1 = số thứ tự record của máy; Msi2–6 rác |
| 0x1A u16 | năm; 0x1C–0x20 tháng, ngày, giờ, phút, giây (giờ máy – đang nhanh hơn PC ~4 phút) |
| 0x21 u8 | A (số unit) |
| 0x22 u16 | 0 |
| 0x24 | chuỗi UTF-16LE CSV, kết thúc `00 00` |

Loại record đã thấy (máy 192.168.6.44):
| Loại | Cổng | Mẫu | Ý nghĩa |
|---|---|---|---|
| 1 | 8501 | `2139422,  53.2, 3.659, …, 0, 1, 1` | **SHOT** – 100 giá trị CSV |
| 5 | 8502 | `C300,T300,T301,…,NON,III3,III2,III1` | **Danh sách mã cột** của SHOT (gửi khi kết nối) |
| 9 | 8502 | `1,A73,OPERATE` | trạng thái vận hành (suy luận) |
| 11 | 8502 | `CLOCK3 9/3` | tên điều kiện ép/khuôn (suy luận) |
| 6 | 8502 | `UNIT,1,X975,1,X976,1,X977,0,X978,0,X979,0` | bit trạng thái unit (chưa rõ) |
| 4 | 8502 | `115` | chưa rõ (số máy / mã SP?) |
| 2 | 8502 | `0001,01001,A0001` | giá trị mặc định trong pIjCom (mã lô?) |
| 3 | 8502 | `1` | chưa rõ (chế độ?) |
| 10 | 8502 | rỗng | reset khi kết nối |
| 255/B=255 | 8502 | rỗng | heartbeat 3 s |

## 5. Bản đồ dữ liệu SHOT (ghép theo record loại 5 – ánh xạ theo MÃ, không theo vị trí)
| Mã | Mẫu | Ý nghĩa | Tin cậy |
|---|---|---|---|
| C300 | 2139422 | bộ đếm shot | ✅ tăng 1/shot |
| T300 | 53.2 | chu kỳ (s) | ✅ khớp khoảng cách shot |
| T301 | 3.659 | thời gian phun (s) | suy luận |
| T302 | 27.51 | thời gian định lượng (s) | suy luận |
| T306 | 3.66 | thời gian tới V-P/áp đỉnh | suy luận |
| T307 | 0.00 | ? | chưa biết |
| S303 / S304 | 3.35 / 3.35 | đệm nhỏ nhất / đệm cuối giữ áp (mm) | suy luận |
| S302 | 22.00 | vị trí kết thúc định lượng (mm) | suy luận |
| S301 | 160.00 | vị trí/hành trình (mở khuôn?) | chưa chắc |
| P300 | 236.25 | áp phun đỉnh (MPa?) | suy luận |
| H301/H302/H304/H305 | 270/275/290/290 | nhiệt thực vùng xi lanh (sau → trước) | suy luận |
| H306 | 0.0 | vùng tắt | suy luận |
| H307 | 53.6 | cổ nạp liệu / nhiệt dầu | chưa chắc |
| III1/III2/III3 | 1/1/0 | cờ iii (đánh giá tốt/xấu?) | chưa biết |

Khác FANUC: Sumitomo gửi **giá trị đo thực tế mỗi shot** → mọi tag là `Kind: Process`. Chi tiết: `Sumitomo_ConfigJson.json`.

### 5b. Đã chốt bằng màn hình máy B-09 (SE450HDZ, 27/11/2026 12:47 giờ máy ≈ 12:43 giờ PC)
Đối chiếu ảnh Z-INJ + TEMP với shot 2145454 / 2145455 (gói 2026-11-27g, SQL 44 – chỉ đổi nhãn, giữ tên thông số):
| Mã | Tên MES (giữ) | Màn hình máy | Ghi chú |
|---|---|---|---|
| T300 | CycleTime_s | Cycle time 51.1 | ✅ |
| T301 | InjTime_s | Fill time 3.576 | ✅ |
| T302 | ChargeTime_s | Plast time 22.39 | ✅ – là lần định lượng CHUẨN BỊ cho shot đó (làm sau shot trước), nên nằm ở record shot kế tiếp so với áp / đệm đang hiện |
| T306 | VpTime_s | – | 3.58 ≈ Fill time (2 số lẻ), suy luận |
| S303 | Cushion_mm | Cushion pos 2.57 | ✅ |
| S304 | CushionEnd_mm | Hold end pos 2.57 | ✅ |
| S302 | ChargeEnd_mm | **V-P switch pos 23.50** | ✅ – không phải vị trí kết thúc định lượng |
| S301 | S301_mm | **Fill start pos 160.00** | ✅ (= vị trí kết thúc định lượng, cài 160) |
| P300 | InjPressPeak | Fill peak pres 2162 kgf/cm² | ✅ máy gửi **MPa** (212.03); từ gói 27g Scale 10.19716 → MES lưu **kgf/cm²** như màn hình (dữ liệu cũ đã đổi) |
| H301/H302 | TempH301/302 | Vùng 1 (270) / vùng 2 (275) | ✅ |
| H304/H305 | TempH304/305 | Vùng 4 / 5 (290) | theo số thứ tự (vùng 3/4/5 cùng 290) – **vùng 3 (H303) máy không gửi** |
| H306 | TempH306 | – | 0.0, vùng không dùng |
| H307 | TempH307 | **Water 51.8** (nước họng liệu, cài 60) | ✅ |
Máy chỉ gửi 17 mã thật (83 ô còn lại là NON). Màn hình có mà MES chưa nhận: áp giữ (Pack pres 1200), lực kẹp (Clamp force 384 / peak 397 / hold end 385 tf), Plast start pos 16.64, nhiệt vùng 3 – muốn có phải chọn thêm mục xuất dữ liệu iii trên máy.
Giờ máy B-09 nhanh hơn PC ~4 phút.

## 6. Công cụ SumitomoProbe (v1.1) – `E:\DATA DQS\Inno\Fanuc Robotshot\SumitomoProbe\`
- `src/Program.cs` (C# 5, .NET 4.0+, 1 file): Server 4 cổng (handshake, poll 8501, ACK 8502, 8504 trả lời upload OK / từ chối download FFFC – CHỈ ĐỌC, 8505 chỉ handshake), tách record, log hex `KetQua\Sumitomo_PC_<giờ>.txt` + `_records.csv`. `--gia-lap-may <ip>`, `--tu-kiem-tra`, `--poll ms`, `--khong-dtp`, `--heartbeat`.
- `build.bat` (csc.exe Windows), `CHAY_DOC_MAY.bat` (tự xin admin, mở tường lửa 8501,8502,8504,8505 LocalSubnet), `TU_KIEM_TRA.bat`, `HUONG_DAN.txt`, `LICH_SU_CAP_NHAT.md`.
- v1.0 lỗi `MissingMethodException` trên Windows (build Mono gọi `StringBuilder.Append(StringBuilder)`, `String.TrimEnd(char)`) → v1.1 sửa, **build bằng reference assemblies .NET 4.0**: `mcs -langversion:5 -nostdlib -r:/usr/lib/mono/4.0-api/{mscorlib,System,System.Core}.dll` (cài `mono-devel`). Quy tắc: luôn build theo 4.0-api để bắt API thiếu.

## 7. Đã kiểm tra với máy thật
- 21/11 15:34: máy 192.168.1.50 ↔ PC 192.168.1.111 – kết nối OK (lỗi v1.0).
- 21/11 15:52: máy **192.168.6.44** ↔ PC 192.168.6.10, v1.1: cả 4 cổng handshake OK, nhận 5 shot (C300 2139422→2139426, chu kỳ 53.2 s), 55 heartbeat, các record 2/3/4/5/6/9/10/11. 15:55:29 4 kết nối cùng đóng phía PC (nhiều khả năng đóng chương trình).

## 8. Việc tiếp theo
1. Anh chụp màn hình **Monitor/giám sát shot** + màn hình nhiệt độ của máy → chốt nghĩa T306/T307/S301/S303/S304/P300 (đơn vị), H301–H307, III1–3, X975–X979, loại 2/3/4/9/11.
2. Viết driver **`SumitomoIII`** cho InjectionCollector (`src\InjectionCollector\Drivers`, đăng ký `MachineRunner.CreateDriver`): khác FOCAS ở chỗ collector là SERVER nhận nhiều máy → 1 listener chung cho 4 cổng, phân máy theo IP nguồn (`Machine.IpAddress`), ShotCounterTag = C300, CycleTimeTag = T300, giá trị shot → `Shot.Params`; trạng thái từ loại 9 (OPERATE…) + có/không có shot; tên điều kiện (loại 11) → nhật ký. Mở tường lửa 4 cổng; server MES phải có IP trên mạng máy Sumitomo và máy cài ServerIP = IP đó. Không chạy song song với server iii-System thật cùng IP.
3. Thêm `"Protocol": "SumitomoIII"` vào danh mục Máy (MesWeb) + ConfigJson theo `Sumitomo_ConfigJson.json`.
4. Quy tắc dự án: mỗi bản cập nhật ghi `LICH_SU_CAP_NHAT.md` (lý do, file thay đổi, đã/chưa kiểm tra, cách quay lại); file .cs/.sql/.ps1 UTF-8 BOM, .bat CRLF.

---

## 9. Driver SumitomoIII trong InjectionCollector (26/11/2026 – gói 2026-11-26m)
- Mã: `src\InjectionCollector\Drivers\SumitomoDriver.cs` (`SumitomoDriver` + `SumitomoServer` dùng chung). Đăng ký `MachineRunner.CreateDriver` → `"sumitomoiii"`.
- Collector mở 4 cổng 8501/8502/8504/8505 khi có máy SumitomoIII đầu tiên đang bật (máy chủ không có máy Sumitomo thì không mở cổng).
- Phân máy theo IP nguồn = `Machine.IpAddress` (IP của MÁY ÉP). IP chưa khai báo / đang tắt thu thập: đóng kết nối, KHÔNG handshake, KHÔNG ACK → máy giữ shot trong hàng đợi.
- 8501: hỏi shot mỗi `SyncPollMs` (1000 ms); shot nhận vào bộ nhớ rồi ACK; MachineRunner đọc lần lượt từng shot (cũ nhất trước) → mỗi shot 1 dòng `dbo.Shot`, thời điểm = lúc máy chủ nhận (`Reading.ShotTime`). Máy ngắt kết nối mà còn shot chưa ghi → vẫn ghi hết.
- 8502: ACK mọi record; loại 5 (danh sách mã cột) dùng giải mã shot; loại 9 / 11 / 4 / 6 … ghi nhật ký Collector khi đổi (để chốt nghĩa).
- 8504: máy gửi điều kiện ép lên → trả OK; máy xin tải xuống → từ chối FFFC (CHỈ ĐỌC). 8505: chỉ handshake.
- Mất kết nối khi quá `OfflineAfterSec` (20 s) không nhận gì (heartbeat 3 s); Collector kiểm tra lại mỗi 5 s.
- Trạng thái: Chạy / Dừng theo shot (như FANUC); chưa dùng loại 9 (OPERATE…) vì chưa chốt nghĩa.
- Cấu hình: mẫu `SUMITOMO-III` (SQL 38) – Tags `{Name, Code, Scale?, Offset?, Unit, Desc}`; `IncludeUnmapped: true` = lưu cả các mã cột chưa khai báo (tên = mã).
- Thêm máy: web → Danh mục → Máy: Địa chỉ IP = IP máy ép, Mẫu cấu hình `SUMITOMO-III` (giao thức SumitomoIII lấy theo mẫu – SQL 39), Bật thu thập.
  Trên máy ép: ServerIP = IP máy chủ MES trên mạng của máy (máy chủ phải có card mạng cùng dải). Tường lửa 4 cổng mở bởi gói (LocalSubnet).
- Đã thử: máy giả lập (`FakeSumi`, giống log máy 192.168.6.44) ↔ Collector thử trên MES_THU: handshake 4 cổng, ACK, 12/12 shot ghi đúng giá trị + thời điểm, máy IP lạ bị từ chối. CHƯA thử máy thật.

## 10. Bảng mã SSDPM.h + thêm 72 mã (27/11/2026 – gói 2026-11-27h)
- Bảng mã đầy đủ của máy (8481 mã, tên Nhật / Anh, cột giá trị thực / bị cấm / đề xuất): `TaiLieu\Sumitomo_BangMa\Sumitomo_BangMa_SSDPM.csv`; đề xuất cấu hình: `Sumitomo_ConfigJson_v2.json` (anh Sơn gửi). Xác nhận nghĩa mục 5b: T307 = thời gian trục vít dịch chuyển trong giữ áp, T306 = Filling time 1, H306 = Z15, H305 = Z5.
- SQL 45: mẫu SUMITOMO-III thêm 22 mã đo thực tế (H303 H308–H311, P303 P305 P306 P220, S305 S306 S365, N306 N307, T303 T304 T274 T340 T350 T360 T333 T320) + 50 mã cài đặt (V0–V5, S0–S10, S110, P0–P4, P6–P10, T0–T4, T31 T32 T39 T40, N6–N9, H1–H9). Tên giữ cũ cho 20 tag đã có; tag mới: đo thực tế tên tiếng Anh, cài đặt tiền tố `Set…`. Áp suất Scale 10.19716 (kgf/cm²), P306 (lực kẹp) để nguyên, đơn vị "tf?" – kiểm tra với màn hình (384 tf).
- Collector: `"Kind":"Setpoint"` → `Reading.Setpoints` → ParamCurrent (Kind Setpoint) + ParamChange (lịch sử thay đổi, cần 2 lần đọc giống nhau), không ghi vào Shot.Params / Sample.
- **Máy chỉ gửi mã có trong danh sách xuất (record loại 5, hiện 17 mã + NON).** Đổi danh sách: Collector gửi xuống máy – mục 11.
- Chưa thử Collector mới bằng FakeSumi: Collector thật đang giữ cổng 8501–8505.

## 11. Gửi danh sách mã cột xuống máy (dịch ngược 27/11/2026 – pIjCom.exe + CsDtpModCli.dll, file máy anh Sơn gửi)
Phân tích tĩnh bằng `dumpbin /disasm` (không chạy file của máy):
- `pIjCom` gọi `EntryIcndDataProc_CsCli(0x119AD, 0x124BF)` (0x12FD6): callback 1 = **upload** (máy điền chuỗi gửi PC; loại 0x10 0x11 0x20 0x21 0x40 0x50 0x60 0x72), callback 2 = **download** (PC gửi xuống; loại **5**, 0x10, 0x11, 0x20, 0x21, 0x30, 0x60, 0x70, 0x71). Callback `(char thamSo, char loai, void* data)`; tham số > 0 → lỗi; cờ `[+3E84B4]` = máy đã khởi động xong.
- `CsDtpModCli`: socket yêu cầu (8505) nhận khung: header byte 1 phải là 0x12 hoặc 0x13 → chép data (len) vào bộ đệm. **0x13 → download**: `callback2(sub[1], sub[0], data + 0x16)`; callback trả 0 → kết quả 0, khác → FFFC; không có callback → FFFB. Trả lời: sub-header 22 byte [0] loại [1] tham số [2]=0 [4] id [8] u16 kết quả, phần còn lại 0 (máy gửi thừa ~30 byte – đọc bỏ). 0x12 → upload (callback 1 điền chuỗi).
- **Loại 5 trong pIjCom (0x12A2D)**: chuỗi UTF-16 tách theo dấu phẩy, đếm theo wcslen; token 0 BỎ QUA (ô 0 giữ C300), token i (phải có dấu phẩy sau) → tra bảng SSDPM (mã không hợp lệ → NON) → ô i của mảng 100 ô `[+3E8168]`; ô sau token cuối giữ nguyên. Không giới hạn số token → PHẢI ≤ 99 (Collector giới hạn 96). Sau đó ghi 400 byte (100 ô × 4) ra `\DOM2\LogID.bin` (0x14AE9 – giữ sau khi tắt máy, đọc lại ở `LoadLogIDDat`) và xếp sự kiện gửi lại.
- Khung PC gửi: header `[seq, 0x13, 0, …, C=1, len]` + data `[05 00 01 00 | id u32 | 00 00 | 0×12] + "X,T300,…,H9," + 00 00`.
- Collector (`SumitomoServer.DtpIn` / `SendItemList`, `Station.WantPush`): mẫu `"ItemList": [...]`, `"PushItemList": ["B-09"]` hoặc `true`. Chỉ gửi khi danh sách máy báo (loại 5) khác ItemList ở ô 1..N; gửi 1 lần mỗi danh sách / lần chạy Collector; lỗi → 60 phút sau thử lại; máy OK mà danh sách vẫn khác → ghi cảnh báo các mã máy không nhận, không gửi lại. Kiểm tra mã `^[A-Z]{1,3}[0-9]{1,4}$`, chặn K100–K599.
- Đã thử: `CongCu\SumitomoGiaLap\FakeSumi.cs` (thêm `--cong-goc 18500`, giả lập loại 5 giống pIjCom) ↔ Collector thử trên MES_THU cổng 185xx: gửi 1 lần, OK, máy báo lại danh sách mới, giải mã đúng ô (giá trị = 100 + số ô), 50 Setpoint vào ParamCurrent. **Chưa thử máy thật** – lần đầu: B-09.

## 12. Thử thật B-09 (27/11/2026) + bài học
- 13:47 cài 27h → Collector khởi động lại → **cả 4 máy không gửi lại record loại 5** (máy chỉ gửi lúc kết nối lần đầu sau khi bật máy) → shot bị giữ, không ghi (13:47–13:51 mất ~4 phút shot của 4 máy). Sửa gói 27i: Collector lưu danh sách mỗi máy vào `Collector\SumitomoItems.txt` (ghi mỗi khi máy báo loại 5), khởi động lại thì nạp. **Không xoá file này.**
- 13:51:16 Collector gửi danh sách 88 mã xuống B-09 → 13:51:17 máy trả OK → 0.4 s sau máy gửi lại loại 5 có đủ 88 mã. Shot 13:51:41 có đủ giá trị mới.
- Giá trị CÀI ĐẶT khớp màn hình Z-INJ: áp giữ P1/P2 1450/1300 (MPa × 10.19716 → kgf/cm² đúng), thời gian giữ áp 2.2/3.2, tốc độ phun V0–V4 28/45/45/35/30 = cột 1st/2nd/3rd/4th/V-P, vị trí S0–S4 135/95/45/35/23.5, áp phun tối đa P10 2800, áp lưng P9 80, tốc độ trục vít N9 100, hút lui S5 2.0, làm nguội T39 25, nghỉ T40 0.1, nhiệt H1–H5 270/275/290/290/290, nước H7 60. Ô OFF → máy gửi -0.01.
- Giá trị ĐO: H303 = vùng 3 (290.2); P306 lực kẹp máy gửi **kN** (3796) → Scale 0.101972 = tf (gói 27j); T350 = phun + giữ áp (9.0 = 3.576+2.2+3.2); T303/T304 đóng/mở khuôn 4.29/5.71; T274 đẩy 3.39; N307 mô-men 14 %; P305 79 ≈ áp lưng. Bằng 0 trên B-09: H308–H311 (máy điện, không gắn), P220, S305 (màn hình Plast start pos 16.64!), S306, S365, N306, T360, T333. T320 = 4.29 (bằng đóng khuôn) – chưa rõ.
- Sau khi Collector khởi động lại, cổng 8504/8505 của máy đóng/mở lại mỗi 30 s (máy chưa nhận yêu cầu nào ở 8505); B-09 hết sau khi nhận yêu cầu. Không ảnh hưởng dữ liệu – còn theo dõi. 02/12/2026: hiện tượng xảy ra thường xuyên trên mọi máy (đóng/mở mỗi 30 s); Collector không ghi từng lần nữa mà ghi 1 dòng tóm tắt mỗi 60 phút / máy ("máy tự đóng/mở lại kênh điều kiện ép N lần trong M phút").
- Mở rộng: sửa `"PushItemList"` trong mẫu SUMITOMO-III thành `["B-09","B-06","B-08","B-10"]` hoặc `true`.

## 13. Tên chung FANUC + màn hình máy trên web (27/11/2026 – gói 2026-11-27k, SQL 48)
- Mẫu SUMITOMO-III dựng lại bằng `Scripts\TaoSql48_SumitomoTenFanuc.py` (sửa danh sách tag ở file này rồi sinh lại SQL). Mô tả chỉ tiếng Việt (bảng mã gốc có tên Nhật vẫn ở `TaiLieu\Sumitomo_BangMa\`).
- Giá trị CÀI ĐẶT dùng tên FANUC cùng nghĩa, cùng đơn vị: V0–V4 → InjSpeed1–5 (1st…4th, cuối), S0–S3 → InjPos1–4, S4 → VPPos, P10 → InjPressMax, P1–P4 → HoldPress1–4, T1–T4 → HoldTime1–4, V5 → HoldSpeedMax, T39 → CoolTime, T0 → InjDelay, T31 → InjTimeMax, S6–S8 → RecPos1–3, S9 → RecStroke, P6–P9 → BackPress1–4, N6–N9 → ScrewRpm1–4, S5 → Decompress, H6 (vùng 15) → TempNozzle, H5 → TempN1, H4 → TempN2, H3 → TempN3, H7 (nước) → TempHopper. Riêng Sumitomo: P0 VPPress, T40 IntervalTime, T32 RecDelay, S10 Decompress2, S110 DecompAfterRec, H2 TempN4, H1 TempN5, H8/H9 TempMoldSet1/2. Giá trị ĐO giữ tên cũ (FANUC không có).
- `PushItemList: true` – 15:46 B-06/B-07/B-08/B-10 nhận danh sách 88 mã (OK, gửi lại loại 5).
- Web (gói 27l): `sumiScreen(d, onTab)` trong app.js – Thông số máy → Tra cứu thông số → tab "Giá trị hiện tại (mọi thông số)", cùng chỗ `fanucScreen` (máy có `TempH301` = Sumitomo; `isFanucSet` loại máy Sumitomo vì từ 27k Sumitomo cũng có HoldPress1 / InjSpeed1 / TempN1). 4 nút Z-INJ. / TEMP. / CLAMP / TẤT CẢ THÔNG SỐ, ô đổi trong 24 giờ tô cam, bảng shot gần nhất, làm mới 15 s. (27k đặt ở trang Hoạt động máy – đã bỏ.) Ô OFF (máy gửi -0.01) hiện "OFF"; vùng nhiệt không dùng (cài 0, thực 0) bỏ.
- Lưu ý khi đổi tên tag: Collector nạp mẫu mới sau ≤ 60 s – trong lúc đó vẫn ghi tên cũ vào ParamCurrent → xoá dòng tên cũ sau khi Collector nạp lại (đã làm 15:46).
- Còn lệch: Plast. cột 2nd trên màn hình máy hiện áp lưng 80 / tốc độ 100 nhưng máy gửi P8 = 0, N8 = 0 (cột Plast. P9 = 80, N9 = 100 khớp) – web hiện đúng giá trị máy gửi.
