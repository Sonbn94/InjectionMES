# ĐẶC TẢ GIAO THỨC TRUYỀN THÔNG FANUC MOLD 24i (TCP PORT 9100) — BẢN ĐÍNH CHÍNH v2

*Nguồn dịch ngược: `CE-MOLD24_MIPS.exe` (v14.0.0.0), `CE-MOLD24UP_MIPS.exe`, `CE-SHOT_MIPS.exe`, `CE-SHOTLIB_MIPS.dll` và `CE-SHOTSCRN_MIPS.dll` (Windows CE MIPS32 Little-Endian).*

> **ĐÍNH CHÍNH THEO THỰC TẾ (đo máy A-03, S-2000i 300B, CE-MOLD24 v14.0.0.0, ngày 10/12/2026 bằng `CongCu/Mold24/ThuMold24.exe`).** Chỗ nào tài liệu khác dữ liệu thật thì **lấy theo mục này**.
>
> | # | Tài liệu v2 ghi | Thực tế đo trên A-03 |
> | :--- | :--- | :--- |
> | 1 | Byte `[23]` handshake: `0` = máy đổi °F→°C, `1` = "giữ nguyên °C×10"; khuyên gửi `1` | Gửi `1` → ASCII ra **°F×10** (6080 = 608.0 °F). Gửi **`0`** → ASCII ra **°C×10** (3200 = 320.0 °C, đúng công thức `(6080-320)*10/18`). **Dùng `0`.** Bản nhị phân `actual.dat` **luôn là °F×10** bất kể cờ; chuỗi Promoni **theo cờ** (cờ 0 → °C, ví dụ 320.0). |
> | 2 | `Promoni.mmf` (byte `4100..8111`) là struct nhị phân `_MONITORDATA`, cần dò offset | Là **4 byte `UInt32` độ dài (=4000) + 8 byte (`00 00 00 01 00 00 00 00`) + 1 dòng chữ CSV ASCII 4000 byte**, đệm `0x00`. Mỗi shot đổi đúng 1 lần. Đầu dòng: `yyMMdd,HHmmss,trạng thái,chu kỳ s,TG phun s,…,bộ đếm shot,…`, nhiệt độ trong dòng theo cờ đơn vị (cờ 1 → 608.0 °F, cờ 0 → 320.0 °C). Dòng Promoni của shot N xuất hiện **~8,5 s sau** khi bộ đếm FOCAS (D8232) tăng lên N (máy ghi cuối chu kỳ) – bộ đếm FOCAS = cột 10 Promoni = ASCII `38..45`. Ví dụ: `261210,142118,02,  23.85,  0.682,   3.01,   9.19,  55.00,  2708,   18669,   17041,    1628,…`. Tên cột: đối chiếu màn hình HMI (chưa làm). |
> | 3 | ASCII `384..389` (6 ký tự) = `actual+284` | Trường thật dài **8 ký tự `384..391`** (`" 5774465"` = `actual+284` Int32 5774465). |
> | 4 | ASCII `396..401` = `actual+128` (giữ nguyên) | ASCII = **`actual+128` / 10 làm tròn** (`397` ↔ 3972) dù đã gửi Ver 2.12. |
> | 5 | ASCII `192..197` = `actual+36` / `+54` | ASCII `0` trong khi `actual+36` (UInt16) = 65534 → nguồn chưa xác định, không dùng. |
> | 6 | Vùng 1, 2 (`84..95`) = vòi phun / vùng 1–2 | Trên A-03 rỗng; vùng có số: `96..101` (320.0), `108..113` (315.8), `114..119` (315.0), `120..125` (285.0), `138..143` (119.0 °C, khớp nhị phân `+548`). Tên vùng thật phải đối chiếu màn hình nhiệt HMI. |
>
> **Khớp đúng** (ASCII = nhị phân): `0..1` trạng thái (`02` khi đang chạy tự động), `2..7` chu kỳ ms (23850), `8..13` (682 = TG phun 0.682 s), `14..37`, bộ đếm `38..69`, `74..79`, `144..149`, `154..169`, `282..311`, `378..383`, `408..413`; mọi trường nhiệt khớp `actual+offset` theo bảng (nhị phân là °F×10). `2048..2051` = `00 00 00 0E` (Client 14.0.0.0 ✔). Vùng dự phòng `1024..2047`, `3076..4099`, `8112..9999` toàn `0x00` ✔. Máy đẩy `0x10000` mỗi 20 s ✔, `0x0002` alarm ✔ (ACK 24 byte đủ). Đồng hồ máy chậm hơn máy chủ ~4 phút (giờ trong Promoni).

---

## Tóm tắt các điểm đính chính & phát hiện mới so với bản v1

* **Đính chính vùng ASCII `312..353` trong gói `0x0020` (`M24ACTUALDATA2`):** Đây là **dữ liệu nhiệt độ thiết bị phụ trợ** (máy sấy, máy lạnh, bộ điều nhiệt khuôn — có quy đổi °F→°C), **không phải điện năng**. Hàm `SetM24ActualData2` (`0x0015d954` trong `CE-SHOTLIB_MIPS.dll`) ghi 6 kênh cờ trạng thái (`byte[0..5]`) và 6 cặp `Int16` tại offset `8..31` vào bộ nhớ chia sẻ `M24ACTUALDATA2` (`1028` byte).
* **Đính chính lệnh `0x0800`:** Là lệnh đọc **dạng sóng ép (`OscilloWave.mmf`)**, đi cặp với lệnh `0x0080 / SubCmd = 1081` (`WaveSet.mmf`).
* **Bổ sung cấu trúc `CeShotElecPower.mmf` (`480` byte, lệnh `0x0080 / SubCmd = 1101`):** Xác nhận từ `CElectricPowerData::MakeElectricPowerData` (`0x0013abb4` trong `CE-SHOTLIB_MIPS.dll`) gồm **6 bản ghi `_ELECPOWER_RECORD` × 80 byte** (Phút, 30 Phút, Giờ, Ngày, Tháng, Năm).
* **Bổ sung cấu trúc nội bộ `_PROMONI` / `_MONITORDATA` (`Promoni.mmf`, `4012` byte trong gói `0x0020`):** Xác nhận từ `CDataItem::GetPromoniAddress` (`0x001041b0`) và `CDataItem::GetMonitordataValue` (`0x00116a74`) về cơ chế bước nhảy bản ghi (`2048` byte/shot trong `PromoniData.mmf`), vùng bit cờ phán định OK/NG và cơ chế ánh xạ động theo bảng `CDataItem` (bước nhảy `0x6C` = `108` byte).
* **Bổ sung byte `2048..2051` trong gói `0x0020`:** Là 4 byte `ClientVersion` ghép thành `UInt32` đứng ngay trước bản sao nhị phân `\actual.dat` (`2052..3075`).
* **Bổ sung cơ chế nguồn dữ liệu của `CE-SHOT`:** `CE-SHOTLIB_MIPS.dll` đọc dữ liệu trực tiếp từ bộ nhớ CNC nội bộ qua các hàm FOCAS2 cục bộ (`cnc_rdcncmem`, `cnc_rdfbusmem`, `pmc_rdpmcrng`, `cnc_rdmacror`) rồi ghi vào các vùng Memory-Mapped File (`Actual.mmf`, `Promoni.mmf`, `NormalData.mmf`, `OscilloWave.mmf`, `CeShotElecPower.mmf`, `M24ACTUALDATA2`, `M24FRSCURRINFO`) để `CE-MOLD24_MIPS.exe` truyền qua TCP Port `9100`.

---

## 1. Kiến trúc phiên kết nối TCP

* **Mô hình mạng:** Máy ép nhựa FANUC là **TCP Client**, PC thu thập dữ liệu (MES) là **TCP Server** lắng nghe tại **TCP Port `9100`** (cấu hình trong `\Storage Card\FData\CE-MOLD24\CE-MOLD24.ini`: `Id`, `Host`, `Port=9100`).
* **Lớp vận chuyển:** TCP thuần (Winsock), **không mã hóa TLS/SSL**, không nén. Toàn bộ trường số nguyên trong header là **32-bit Little-Endian**.
* **Vòng lặp & Watchdog (`0x119bc`):**
  * Chu kỳ quét gửi/nhận: `10 ms`.
  * **Timeout nhận (Watchdog):** `0x493E0` = **`300.000 ms` (5 phút)**. Quá 5 phút không nhận gói nào từ Server, máy đúc tự đóng socket và kết nối lại.
* **Điều kiện kích hoạt phiên (`0x16590`):**
  * Khi vừa kết nối TCP, cờ `is_handshaked` (`this+17576`) = `0`. Máy đúc đứng ở trạng thái `2: Chờ server` và **không tự gửi bất kỳ gói nào**.
  * **Server bắt buộc gửi trước gói Handshake `0x0100`** với `EnableFlag != 0`. Máy đúc trả về `52` byte thông tin máy và kích hoạt toàn bộ luồng trao đổi dữ liệu.

---

## 2. Cấu trúc khung truyền (Framing Layer)

*Trích xuất từ `0x12498` (Send) và `0x12804` (Recv) của `CE-MOLD24_MIPS.exe`.*

### 2.1. Outer Header (24 byte cố định)

| Offset | Kích thước | Kiểu (LE) | Tên trường | Giá trị & Quy tắc |
| :--- | :--- | :--- | :--- | :--- |
| `0..3` | 4 byte | `UInt32` | `TotalPacketLength` | Tổng kích thước gói = `24 + Σ(BlockTotalLen)`. Hợp lệ: `24` đến tối đa **`0x4E000` (319.488 byte)**. Phía nhận đọc trước 4 byte này, rồi đọc tiếp `TotalPacketLength - 4` byte. |
| `4..7` | 4 byte | `Int32` | `MsgType` | **`1`** = Request / Push (Yêu cầu hoặc Máy tự đẩy), **`2`** = Response / ACK (Phản hồi). |
| `8..11` | 4 byte | `UInt32` | `CommandId` | Mã lệnh dạng bitmask (Mục 3). |
| `12..15` | 4 byte | `Int32` | `Status` | `0` = OK; `512` (`0x0200`) hoặc `1024` (`0x0400`) = Lỗi / Không sẵn sàng. |
| `16..19` | 4 byte | `UInt32` | `BlockCount` | Số lượng Data Block theo sau Header. Hợp lệ **`0..5`** (`>= 6` bị từ chối với mã lỗi `-204`/`-205`). |
| `20..23` | 4 byte | `byte[4]` | `Delimiter` | Chuỗi cố định **`3B 3B 3B 3B`** (ASCII **`";;;;"`**). |

### 2.2. Data Block (Lặp lại `BlockCount` lần, bắt đầu tại offset `24`)

| Offset cục bộ | Kích thước | Kiểu (LE) | Tên trường | Giá trị & Quy tắc |
| :--- | :--- | :--- | :--- | :--- |
| `+0..+3` | 4 byte | `UInt32` | `BlockTotalLen` | Tổng độ dài block = **`DataLen + 20`** (`16` byte block header + `DataLen` byte payload + `4` byte `";;;;"`). Phía nhận tính `DataLen = BlockTotalLen - 20`. |
| `+4..+7` | 4 byte | `UInt32` | `BlockCmd` | Lặp lại `CommandId`. |
| `+8..+11` | 4 byte | `UInt32` | `SubCmd` | `0` với lệnh cơ bản; `1001..1113` với `0x0080`; `1..91` với `0x0400`. |
| `+12..+15` | 4 byte | `Int32` | `BlockStatus` | `0` = OK; khác `0` = Lỗi. |
| `+16..+(15+DataLen)` | `DataLen` byte | `byte[]` | `Payload` | Dữ liệu nghiệp vụ. |
| `+(16+DataLen)..+(19+DataLen)` | 4 byte | `byte[4]` | `BlockDelimiter` | Chuỗi cố định **`3B 3B 3B 3B`** (ASCII **`";;;;"`**). |

---

## 3. Danh mục đầy đủ mã lệnh (Command Catalog)

### 3.1. Lệnh Server gửi xuống Máy đúc (`MsgType = 1` → Máy trả `MsgType = 2`)

| `CommandId` (Hex / Dec) | `SubCmd` | Chức năng | Nguồn dữ liệu / Ghi chú |
| :--- | :--- | :--- | :--- |
| **`0x0100`** (`256`) | `0` | **Handshake & Thông tin máy** | **Bắt buộc gửi đầu tiên.** Payload gửi `28` byte; máy trả `52` byte từ `\CE-MOLD24\McInfo.dat` & `SftOrd_*.txt`. |
| **`0x0020`** (`32`) | `0` | **Đọc dữ liệu thực tế (Nhiệt độ + Bộ đếm + Shot)** | **Lệnh poll chính (500–1000 ms).** Gửi gói `24` byte (`BlockCount = 0`); máy trả **`10.000` byte**. |
| **`0x0800`** (`2048`) | `0` | **Đọc dạng sóng ép (OscilloWave)** | Đọc từ `OscilloWave.mmf` (hàm `0x1fee8`). Gửi payload `>= 4` byte tham số yêu cầu. |
| `0x1000` (`4096`) | `0` | Yêu cầu đọc file khuôn từ máy | Payload gửi `>= 528` byte (tên/đường dẫn file khuôn). |
| `0x2000` (`8192`) | `0` | Yêu cầu ghi file khuôn xuống máy | Payload gửi `>= 580` byte (`0x1aae0`, `0x1b83c`). |
| `0x0080` (`128`) | `1001` | `CURRMFIO` — Điều khiển I/O khuôn hiện tại | Payload gửi `>= 4` byte; máy trả 8 byte `"CURRMFIO"`. |
| `0x0080` (`128`) | `1002` | Lấy danh sách file khuôn (`MfList.Dat`) | Hàm `0x1ae30`, `0x1b1c4`. |
| `0x0080` (`128`) | `1011` | `SCHEDULE` — Ghi lịch sản xuất | Payload gửi `>= 556` byte → `\M24Scdl.Dat`; máy trả `"SCHEDULE"`. |
| `0x0080` (`128`) | `1012` | `MCREPORT` — Yêu cầu báo cáo máy | Máy trả `"MCREPORT"` rồi đẩy `\M24McRep.Dat` qua `0x0400/12`. |
| `0x0080` (`128`) | `1013` | Đọc dữ liệu phế phẩm (`\M24Reject.Dat`) | Hàm `0x1fd84`. |
| `0x0080` (`128`) | `1081` | `WAVEINFO` — Cấu hình dạng sóng (`WaveSet.mmf`) | Hàm `0x20330`; máy trả 8 byte `"WAVEINFO"`. |
| `0x0080` (`128`) | `1091` | `NORMDATA` — Kích hoạt đẩy `NormalData.mmf` | Máy trả 8 byte `"NORMDATA"`, sau đó đẩy dữ liệu qua `0x0400/91`. |
| **`0x0080`** (`128`) | **`1101`** | **Đọc dữ liệu điện năng (`CeShotElecPower.mmf`)** | Payload gửi `>= 32` byte mốc thời gian; máy đọc `480` byte bảng ring buffer (`0x1d330`). |
| `0x0080` (`128`) | `1111..1113` | Điều khiển AirShot / tiện ích mở rộng | Payload gửi: `532` byte (`1111`), `12` byte (`1112`), `4` byte (`1113`). |

### 3.2. Gói Máy đúc tự đẩy lên Server (`MsgType = 1` → Server phải trả ACK `MsgType = 2`)

| `CommandId` (Hex / Dec) | `SubCmd` | Dữ liệu Máy gửi lên | Quy tắc ACK của Server |
| :--- | :--- | :--- | :--- |
| **`0x0002`** (`2`) | `0` | **Lịch sử báo lỗi (Alarm)** | Đọc từ `\CE-SHOT\A.dat`, lưu vị trí đồng bộ ở `AlmHstInf.dat` (`0x14488`, chuỗi thời gian `"%04d%02d%02d%02d%02d%02d "`). Trả ACK 24 byte (`MsgType=2, Cmd=0x0002, Status=0`) để máy xóa cờ bận `17732`. |
| **`0x0004`** (`4`) | `0` | **Lịch sử thay đổi thông số (Condition Log)** | Đọc từ `\CE-SHOT\C.dat`, lưu vị trí ở `CondHstInf.dat` (`0x1c410`). Trả ACK 24 byte (`MsgType=2, Cmd=0x0004, Status=0`). |
| **`0x0040`** (`64`) | `0` | **Trạng thái hiện thời (`M24FRSCURRINFO`, `512` byte)** | Được `SetFrsCurrInfoM24Data` / `SetFrsCurrInfoAlarmData` cập nhật (`0x1d120`). Trả ACK 24 byte (`MsgType=2, Cmd=0x0040, Status=0`). |
| `0x4000` (`16384`) | `0` | Truyền từng gói (chunk) file khuôn tải lên | Hàm `0x19cbc`. Trả ACK `MsgType=2, Cmd=0x4000`. |
| `0x8000` (`32768`) | `0` | Truyền từng gói (chunk) file khuôn tải xuống | Hàm `0x19d78`. Trả ACK `MsgType=2, Cmd=0x8000`. |
| `0x0400` (`1024`) | `1, 2, 3` | Trạng thái / danh sách truyền file khuôn | Trả ACK `MsgType=2, Cmd=0x0400, SubCmd=<giữ nguyên>`. |
| `0x0400` (`1024`) | `11, 12, 21, 81` | Dữ liệu báo cáo (`\M24McRep.Dat`), AirShot, trạng thái | Trả ACK `MsgType=2, Cmd=0x0400, SubCmd=<giữ nguyên>`. |
| **`0x0400`** (`1024`) | **`71`** | **`-PCDATE-`** (8 byte): Xin đồng bộ đồng hồ CNC | Kích hoạt khi `ServerVer >= 2.13.0.10`. Server trả `MsgType=2, Cmd=0x0400, SubCmd=71`, `Status=0`, Data **12 byte nhị phân = 6 `UInt16` LE: năm, tháng, ngày, giờ, phút, giây**, trong vòng **2 s** sau khi máy hỏi (đính chính 14/12/2026 theo `CE-MOLD24_MIPS.exe` `0x18c7c` → `0x1dd38`: `memcpy` 12 byte → `SetLocalTime` (đồng hồ màn hình CE) + `cnc_settimer` ngày/giờ). Chuỗi ASCII 15 byte bị máy bỏ qua. |
| **`0x0400`** (`1024`) | **`91`** | **Dữ liệu thường trực (`NormalData.mmf`)** | Hàm `0x1cf30`: đọc kích thước động `size` tại offset `+4` của `NormalData.mmf` rồi gửi nguyên khối `size` byte. Server trả ACK `MsgType=2, Cmd=0x0400, SubCmd=91`. |
| **`0x10000`** (`65536`) | `0` | **Keep-Alive Heartbeat** (`"-DUMMY1-"`, 8 byte) | Trả ACK 24 byte (`MsgType=2, Cmd=0x10000, Status=0, BlockCount=0`). |

---

## 4. Đặc tả chi tiết gói Handshake (`CommandId = 0x0100`)

### 4.1. Server → Máy đúc (`TotalPacketLength = 72` byte)

* **Outer Header (24 byte):** `TotalLen = 72`, `MsgType = 1`, `CommandId = 0x0100`, `Status = 0`, `BlockCount = 1`, `Delim = ";;;;"`.
* **Block 0 Header (16 byte):** `BlockTotalLen = 48` (`28 + 20`), `BlockCmd = 0x0100`, `SubCmd = 0`, `BlockStatus = 0`.
* **Payload (28 byte, xử lý tại `0x17ba4..0x17cc0`):**

| Offset | Kích thước | Kiểu | Ý nghĩa & Giá trị khuyên dùng |
| :--- | :--- | :--- | :--- |
| `0..3` | 4 byte | `UInt32` | `ServerVerMajor` (ví dụ `2`). |
| `4..7` | 4 byte | `UInt32` | `ServerVerMinor` (ví dụ `12` để giữ nguyên độ phân giải không chia 10 làm tròn ở `0x0020`; Collector dùng `13` + Rev `10` = **2.13.0.10** khi bật `mold24PcDateSync` để mở `-PCDATE-`; vẫn dưới mốc 2.15 nên không đổi cách làm tròn — xem bảng mốc phiên bản ở mục 4.3). |
| `8..11` | 4 byte | `UInt32` | `ServerVerBuild` (ví dụ `0`). |
| `12..15` | 4 byte | `UInt32` | `ServerVerRev` (ví dụ `0`). Máy ghép `ServerVer = (v0<<24)\|(v1<<16)\|(v2<<8)\|v3`. |
| **`16..19`** | 4 byte | `Int32` | **`EnableFlag` — BẮT BUỘC KHÁC `0` (gửi `1`)**. Nếu gửi `0`, máy bật cờ khóa `this+17580 = 1` và từ chối gửi toàn bộ dữ liệu. |
| `20..27` | 8 byte | `byte[8]` | 8 byte cấu hình ghi xuống `\CE-MOLD24\McInfo.dat[8..15]`. **Byte `[23]` (tương ứng `McInfo.dat[11]`, lưu vào `this+17748`) là cờ đơn vị nhiệt độ:** `0` = máy tự áp công thức đổi độ F×10 sang độ C×10 `(val - 320) * 10 / 18`; **khác `0` (gửi `1`) = giữ nguyên giá trị độ C×10**. ⚠ *Thực tế A-03: ngược lại — xem bảng đính chính #1, dùng `0`.* |

* **Chuỗi 72 byte Hex chuẩn (Version `2.12.0.0`, `Enable = 1`, `TempUnit = 1` — trên A-03 cờ 1 cho ra °F, xem đính chính #1):**
```text
48 00 00 00  01 00 00 00  00 01 00 00  00 00 00 00  01 00 00 00  3B 3B 3B 3B
30 00 00 00  00 01 00 00  00 00 00 00  00 00 00 00
02 00 00 00  0C 00 00 00  00 00 00 00  00 00 00 00  01 00 00 00  00 00 00 01  00 00 00 00
3B 3B 3B 3B
```

### 4.2. Máy đúc → Server (`TotalPacketLength = 96` byte, `Payload = 52` byte, hàm `0x1e0b4`)

| Offset Payload | Kích thước | Kiểu | Ý nghĩa |
| :--- | :--- | :--- | :--- |
| `0..3` | 4 byte | `UInt32` | **Machine ID** (Mã máy cài trên HMI, ví dụ `18`). |
| `4..7` | 4 byte | `UInt32` | Trường định danh từ `McInfo.dat[4..7]`. |
| `8..15` | 8 byte | `byte[8]` | 8 byte từ `McInfo.dat[8..15]` (byte `[11]` = cờ đơn vị nhiệt độ). |
| `16..31` | 16 byte | `UInt32[4]` | Phiên bản `CE-MOLD24` Client (ví dụ `14, 0, 0, 0`). |
| `32..47` | 16 byte | `ASCII` | Mã đặt hàng phần mềm từ `\FData\INSTALL\FACTORY\SftOrd_*.txt`. |
| `48..51` | 4 byte | `UInt32` | Hằng số `480` (`0x01E0`). |

---


### 4.3. Mốc phiên bản `ServerVer` máy kiểm (dịch ngược `CE-MOLD24_MIPS.exe` v14.0.0.0, 14/12/2026)

Máy lưu `ServerVer` ở `this+17740` (`0x454c`) và so sánh `sltu` với các hằng sau. Không có mốc nào dưới 2.13.0.0, nên 2.12.0.0 và 2.13.0.x chỉ khác ở 2 dòng đầu.

| Mốc | Địa chỉ so sánh | Tác dụng đã xác minh |
| :--- | :--- | :--- |
| `2.13.0.0` (`0x020D0000`) | `0x222b8`, `0x1e790` | Máy tự đẩy gói `0x0040` (trạng thái hiện thời) mỗi **8 s** (bộ đếm × chu kỳ ≥ 8000 ms). Collector chỉ ACK. |
| `2.13.0.10` (`0x020D000A`) | `0x17ca4` (lúc bắt tay), `0x22374` | Bật cờ `this+17672` → xin giờ `-PCDATE-` ngay sau bắt tay và **lặp lại mỗi 30 phút** (`0x1B7740` = 1.800.000 ms). |
| `2.15.0.0`, `2.17.0.3`, `2.18.0.0`, `2.20.0.0` | `0x16a0c`, `0x1c670`, `0x1c898`, `0x167c0`, `0x1d5d0`, `0x144b8`… | Chưa phân tích; Collector không vượt các mốc này. |

**Xử lý trả lời `-PCDATE-` (`0x18c7c`):** bỏ qua nếu block `Status ≠ 0`, nếu trả lời tới sau **2000 ms** kể từ lúc máy hỏi (`GetTickCount`), hoặc Data < 12 byte. Sau đó `memcpy` 12 byte (6 `UInt16` LE: năm, tháng, ngày, giờ, phút, giây) → hàm `0x1dd38`: nếu khác giờ hiện tại thì gọi `SetLocalTime` (COREDLL #24 — **đồng hồ màn hình HMI Windows CE**), thành công mới gọi `cnc_settimer` cho ngày rồi giờ (đồng hồ CNC). Hai đồng hồ này độc lập: ghi CNC qua FOCAS **không** đổi giờ màn hình, kể cả sau khi tắt/bật máy (đo A-03, A-23 ngày 14/12).

## 5. Đặc tả chi tiết gói Dữ liệu Thời gian thực (`CommandId = 0x0020`)

### 5.1. Gói yêu cầu Server → Máy đúc (`24` byte cố định)

```text
18 00 00 00  01 00 00 00  20 00 00 00  00 00 00 00  00 00 00 00  3B 3B 3B 3B
```

### 5.2. Bố cục tổng thể `10.000` byte Payload Máy đúc trả về (`TotalPacketLength = 10.044` byte)

| Vùng Payload | Kích thước | Nguồn dữ liệu | Mô tả |
| :--- | :--- | :--- | :--- |
| **`0 .. 1023`** | `1.024` byte | Bảng ASCII định dạng cố định (`0x1e724`) | Dùng khoảng trắng `0x20` làm padding; sử dụng thực tế từ byte `0` đến byte `437`. |
| `1024 .. 2047` | `1.024` byte | Dự phòng | Không ghi dữ liệu ở bản v14.0.0.0. |
| **`2048 .. 2051`** | `4` byte | `ClientVersion` (`UInt32` LE) | 4 phần phiên bản Client ghép thành 1 `UInt32` (`(v0<<24)\|(v1<<16)\|(v2<<8)\|v3`). |
| **`2052 .. 3075`** | `1.024` byte | **Bản sao nhị phân nguyên gốc `\actual.dat` (`_ACTUALMONITOR`)** | Cấu trúc nhị phân gốc trên máy, có thể đọc trực tiếp `Int16`/`Int32` thay cho vùng ASCII. |
| `3076 .. 4099` | `1.024` byte | Dự phòng | Không ghi dữ liệu. |
| **`4100 .. 8111`** | `4.012` byte | **Bản sao nhị phân nguyên gốc `Promoni.mmf` (`_PROMONI`)** | Dữ liệu Process Monitor (thông số từng shot: `SỐ SHOT`, `TG phun`, `TG đùn`, `Vị trí V-P`, `Áp V-P`, `Đệm MIN`, `B.đầu đùn`, `Áp đỉnh`, `Dòng ngược`, `TGchky`...). |
| `8112 .. 9999` | `1.888` byte | Dự phòng | Đệm cuối gói. |

### 5.3. Bảng ánh xạ đầy đủ vùng ASCII (`0 .. 437`) và nhị phân `\actual.dat` (`2052 .. 3075`) & `M24ACTUALDATA2`

*Quy ước: Offset `\actual.dat` tính từ byte `2052` của Payload `0x0020`. Nhãn `Ver>=2.13: /10` nghĩa là nếu Server gửi phiên bản `>= 2.13.0.0` trong Handshake `0x0100`, Client tự làm tròn chia `10` `(val + 5) / 10` trước khi xuất ASCII (còn bản nhị phân tại `2052..3075` luôn giữ nguyên giá trị gốc). Nhiệt độ có độ phân giải **`0.1°C`**.*

| Offset ASCII | Độ dài | Nguồn nhị phân | Kiểu gốc | Ý nghĩa & Quy tắc chuyển đổi |
| :--- | :--- | :--- | :--- | :--- |
| **`0..1`** | 2 | `actual+264` (`& 0x7F`) | `UInt8` | **Trạng thái vận hành máy** (Chạy tự động / Bán tự động / Thủ công / Dừng / Alarm). |
| `2..7` | 6 | `actual+0` | `Int32` | Thông số quá trình 1 *(Ver>=2.13: /10)*. |
| `8..13` | 6 | `actual+4` | `Int32` | Thông số quá trình 2 *(giữ nguyên)*. |
| `14..19` | 6 | `actual+116` | `Int32` | Thông số quá trình 3 *(Ver>=2.13: /10)*. |
| `20..25` | 6 | `actual+12` | `Int32` | Thông số quá trình 4 *(Ver>=2.13: /10)*. |
| `26..31` | 6 | `actual+8` | `Int32` | Thông số quá trình 5 *(Ver>=2.13: /10)*. |
| `32..37` | 6 | `actual+52` | `UInt16` | Thông số phụ 1 (`%6d`). |
| **`38..45`** | 8 | `actual+288` | `Int32` | **Bộ đếm Shot / Sản phẩm 1** (8 chữ số). |
| **`46..53`** | 8 | `actual+292` | `Int32` | **Bộ đếm Shot / Sản phẩm 2** (8 chữ số). |
| **`54..61`** | 8 | `actual+296` | `Int32` | **Bộ đếm Shot / Sản phẩm 3** (8 chữ số). |
| **`62..69`** | 8 | `actual+316` | `Int32` | **Bộ đếm Shot / Sản phẩm 4** (8 chữ số). |
| `74..79` | 6 | `actual+28` | `Int32` | Thông số quá trình 6 *(Ver>=2.13: /10)*. |
| **`84..89`** | 6 | `actual+576` *(hoặc `+194`)* | `Int16` | **Nhiệt độ thực tế Vùng 1 (Nozzle / Zone 1)** — đơn vị `0.1°C`. |
| **`90..95`** | 6 | `actual+580` *(hoặc `+190`)* | `Int16` | **Nhiệt độ thực tế Vùng 2** — đơn vị `0.1°C`. |
| **`96..101`** | 6 | `actual+512` | `Int16` | **Nhiệt độ thực tế Vùng 3** — đơn vị `0.1°C`. |
| **`102..107`** | 6 | `actual+516` | `Int16` | **Nhiệt độ thực tế Vùng 4** — đơn vị `0.1°C`. |
| **`108..113`** | 6 | `actual+524` | `Int16` | **Nhiệt độ thực tế Vùng 5** — đơn vị `0.1°C`. |
| **`114..119`** | 6 | `actual+528` | `Int16` | **Nhiệt độ thực tế Vùng 6** — đơn vị `0.1°C`. |
| **`120..125`** | 6 | `actual+532` | `Int16` | **Nhiệt độ thực tế Vùng 7** — đơn vị `0.1°C`. |
| **`126..131`** | 6 | `actual+536` | `Int16` | **Nhiệt độ thực tế Vùng 8** — đơn vị `0.1°C`. |
| **`132..137`** | 6 | `actual+540` | `Int16` | **Nhiệt độ thực tế Vùng 9** — đơn vị `0.1°C`. |
| **`138..143`** | 6 | `actual+548` | `Int16` | **Nhiệt độ thực tế Vùng 10** — đơn vị `0.1°C`. |
| `144..149` | 6 | `actual+16` | `Int32` | Thông số quá trình 7 *(Ver>=2.13: /10)*. |
| `154..161` | 8 | `actual+312` | `Int32` | Bộ đếm mở rộng 5 (8 chữ số). |
| `162..169` | 8 | `actual+304` | `Int32` | Bộ đếm mở rộng 6 (8 chữ số). |
| `180..185` | 6 | `actual+514` *(hoặc `+84`)* | `Int16` | Tỷ lệ gia nhiệt (`HeatRate`) / thông số phụ vùng 1. |
| `186..191` | 6 | `actual+518` *(hoặc `+86`)* | `Int16` | Tỷ lệ gia nhiệt / thông số phụ vùng 2. |
| `192..197` | 6 | `actual+36` / `+54` | `UInt16` | Thông số quá trình mở rộng (`%6d`). |
| `198..203` | 6 | `actual+522` *(hoặc `+88`)* | `Int16` | Tỷ lệ gia nhiệt / thông số phụ vùng 3. |
| `204..209` | 6 | `actual+526` *(hoặc `+90`)* | `Int16` | Tỷ lệ gia nhiệt / thông số phụ vùng 4. |
| `210..215` | 6 | `actual+56` | `UInt16` | Thông số phụ (`%6d`). |
| `216..221` | 6 | `actual+530` *(hoặc `+92`)* | `Int16` | Tỷ lệ gia nhiệt / thông số phụ vùng 5. |
| `222..227` | 6 | `actual+534` *(hoặc `+94`)* | `Int16` | Tỷ lệ gia nhiệt / thông số phụ vùng 6. |
| `228..233` | 6 | `actual+58` | `UInt16` | Thông số phụ (`%6d`). |
| **`234..239`** | 6 | `actual+584` *(hoặc `+192`)* | `Int16` | **Nhiệt độ thực tế Vùng 11** — đơn vị `0.1°C`. |
| **`240..245`** | 6 | `actual+588` *(hoặc `+188`)* | `Int16` | **Nhiệt độ thực tế Vùng 12** — đơn vị `0.1°C`. |
| `246..251` | 6 | `actual+60` | `UInt16` | Thông số phụ (`%6d`). |
| `252..253` | 2 | `actual+265` | `UInt8` | Cờ trạng thái mở rộng (2 ký tự). |
| `264..269` | 6 | `actual+62` | `UInt16` | Thông số phụ (`%6d`). |
| `282..287` | 6 | `actual+40` | `Int32` | Thông số quá trình 8. |
| `288..293` | 6 | `actual+44` | `Int32` | Thông số quá trình 9 *(Ver>=2.13: /10)*. |
| `294..299` | 6 | `actual+180` | `Int16` | Thông số phụ (`%6d`). |
| `300..305` | 6 | `actual+148` | `Int32` | Thông số quá trình 10. |
| `306..311` | 6 | `actual+164` | `Int32` | Thông số quá trình 11 *(Ver>=2.13: /10)*. |
| **`312..317`** | 6 | `M24ACTUALDATA2+8` *(nếu flag `+0 == 1`)* | `Int16` | **Nhiệt độ Thiết bị phụ trợ 1** (Máy sấy / Bộ điều nhiệt 1) — `0.1°C`. |
| **`318..329`** | 12 | `M24ACTUALDATA2+12, +14` *(nếu flag `+1 == 1`)* | `Int16[2]` | **Nhiệt độ Thiết bị phụ trợ 2** (2 kênh × 6 ký tự) — `0.1°C`. |
| **`330..341`** | 12 | `M24ACTUALDATA2+16, +18` *(nếu flag `+2 == 1`)* | `Int16[2]` | **Nhiệt độ Thiết bị phụ trợ 3** (2 kênh × 6 ký tự) — `0.1°C`. |
| **`342..353`** | 12 | `M24ACTUALDATA2+20, +22` *(nếu flag `+3 == 1`)* | `Int16[2]` | **Nhiệt độ Thiết bị phụ trợ 4** (2 kênh × 6 ký tự) — `0.1°C`. |
| `378..383` | 6 | `actual+322` | `Int16` | Thông số phụ trợ / cờ (`actual+322`). |
| `384..389` | 6 | `actual+284` | `Int32` | Thông số chu kỳ / bộ đếm phụ (`actual+284`). |
| `396..401` | 6 | `actual+128` | `Int32` | Thông số quá trình 12. |
| `408..413` | 6 | `actual+38` | `UInt16` | Thông số phụ (`%6d`). |
| **`426..431`** | 6 | `actual+592` | `Int16` | **Nhiệt độ thực tế Vùng 13** — đơn vị `0.1°C`. |
| **`432..437`** | 6 | `actual+596` | `Int16` | **Nhiệt độ thực tế Vùng 14** — đơn vị `0.1°C`. |

*Lưu ý về vùng `actual+190/194/188/192` vs `actual+576/580/584/588`:* `CE-MOLD24_MIPS.exe` chọn nguồn đọc theo cờ `this+29632` (được bật = `1` nếu file `\FData\CE-SHOT\SoftSeries.txt` chứa mã series `49PB`).

---

## 6. Cấu trúc các khối dữ liệu nhị phân chuyên sâu (Bổ sung từ `CE-SHOT`)

### 6.1. Dữ liệu theo từng Shot — `Promoni.mmf` (`0x0020`, byte `4100..8111`, `4012` byte)

* **Kiến trúc bên trong `CE-SHOTLIB_MIPS.dll` (`GetPromoniAddress` `0x001041b0`, `GetMonitordataValue` `0x00116a74`):**
  * Trong bộ nhớ chia sẻ `PromoniData.mmf`, mỗi bản ghi shot (`_MONITORDATA`) có kích thước cố định **`2.048` byte** (`index << 11`).
  * Bên trong mỗi bản ghi `2.048` byte, các vùng **bit phán định giới hạn trên/dưới (Upper/Lower Alarm & Warning)** được lưu dưới dạng mảng `UInt16` tại các offset cục bộ:
    * `+240..+247` (`4 × UInt16`) và `+248..+255` (`4 × UInt16`): Cờ giới hạn nhóm mục `0..63`.
    * `+488..+495` và `+496..+503`: Cờ giới hạn nhóm mục `>= 64`.
    * `+1248..+1263` và `+1264..+1279`: Cờ cảnh báo (Warning) mức 2.
  * Vị trí byte cụ thể của từng cột đo (`SỐ SHOT`, `TG phun`, `TG đùn`, `Vị trí V-P`, `Áp V-P`, `Đệm MIN`, `B.đầu đùn`, `Áp đỉnh`, `Dòng ngược`, `TGchky`) được quản lý động theo mảng đối tượng `CDataItem` (`stride = 0x6C` byte, trong đó `item+56` là offset byte vào `_MONITORDATA`, `item+44` là mô tả kiểu dữ liệu/hệ số nhân, `item+32` là chỉ số bit cờ NG). Do bảng `CDataItem` này được nạp từ tệp cấu hình ngoài trên thẻ nhớ (không ghi cứng tên cột trong mã máy `.dll`/`.exe`), cách khóa chính xác 100% offset từng cột trên máy `S-2000i 300B` là chụp 2 gói `0x0020` của 2 shot liên tiếp (`byte[4100..8111]`) rồi đối chiếu trực tiếp với bảng 10 cột trên màn hình HMI.

### 6.2. Dữ liệu Điện năng — `CeShotElecPower.mmf` (`480` byte, `CommandId = 0x0080, SubCmd = 1101`)

* **Cấu trúc 480 byte tổng thể (`CElectricPowerData::MakeElectricPowerData` `0x0013abb4`):** Gồm **6 cấu trúc `_ELECPOWER_RECORD` × `80` byte** nối tiếp nhau:
  * `+0..+79`: Chu kỳ **1 Phút (`RecordMin`)**
  * `+80..+159`: Chu kỳ **30 Phút (`Record30Min`)**
  * `+160..+239`: Chu kỳ **1 Giờ (`RecordHour`)**
  * `+240..+319`: Chu kỳ **1 Ngày (`RecordDay`)**
  * `+320..+399`: Chu kỳ **1 Tháng (`RecordMonth`)**
  * `+400..+479`: Chu kỳ **1 Năm (`RecordYear`)**
* **Các trường đã xác định trong mỗi `_ELECPOWER_RECORD` (80 byte):**
  * `+14..+15` (`UInt16`): Kích thước vòng đệm (`RingSize`).
  * `+52..+53` (`UInt16`): Năm (`Year`).
  * `+54..+55` (`UInt16`): Tháng (`Month`).
  * `+56..+57` (`UInt16`): Ngày (`Day`).
  * `+58..+59` (`UInt16`): Giờ (`Hour`).
  * `+60..+61` (`UInt16`): Phút (`Minute`).
  * `+66..+67` (`UInt16`): Con trỏ ghi hiện tại (`WriteIndex`).
* **Yêu cầu gửi từ Server (`SubCmd = 1101`):** Payload tối thiểu `32` byte chứa mốc thời gian cần đọc (`+4`: `UInt32` cờ, `+8..+17`: `5 × UInt16` gồm `Year, Month, Day, Hour, Minute`).

### 6.3. Dữ liệu Trạng thái hiện thời — `M24FRSCURRINFO` (`512` byte, `CommandId = 0x0040`)

* Do `SetFrsCurrInfoM24Data` (`0x0015ccec`) và `SetFrsCurrInfoAlarmData` (`0x0015c92c`) trong `CE-SHOTLIB_MIPS.dll` cập nhật.
* `CE-MOLD24_MIPS.exe` (`0x1d120`) copy nguyên `512` byte gửi lên Server khi có thay đổi trạng thái hoặc báo lỗi hiện hành; các trường `UInt16` trạng thái được ghi tại offset `+150` (`sp+254` trong stack frame `+104`) và `+152` (`sp+256`).

### 6.4. Lịch sử Báo lỗi (`0x0002`) & Đổi thông số (`0x0004`)

* **Báo lỗi (`0x0002`, hàm `0x14488`):** Đọc bản ghi mới từ `\Storage Card\FData\CE-SHOT\A.dat` so với con trỏ lưu trong `\CE-MOLD24\AlmHstInf.dat`, đóng gói kèm dấu thời gian ASCII 15 byte `"YYYYMMDDHHMMSS "` (`%04d%02d%02d%02d%02d%02d `) rồi đẩy lên Server.
  * Với `ServerVer < 2.14` (Collector báo `2.12` / `2.13`), mỗi bản ghi dài **36 byte** (`f.Blocks[0].Data` là `N × 36` byte; từ `ServerVer >= 2.14` dùng bản ghi **96 byte**):

| Offset | Kích thước | Kiểu (LE) | Ý nghĩa |
| :--- | :--- | :--- | :--- |
| `0..1` | 2 byte | `UInt16` | `1` = bản ghi lỗi mới; `0` = báo **giờ xóa** của lỗi đã gửi trước đó lúc còn đang mở. |
| `2..3` | 2 byte | `UInt16` | Mã lỗi ROBOSHOT (mã **`999`** = lỗi CNC `SV/DS/OT` – bỏ qua vì đã đọc chi tiết qua FOCAS). |
| `4..19` | 16 byte | `ASCII` | Giờ xuất hiện `"yyyyMMddHHmmss"` + khoảng trắng + `\0`. |
| `20..35` | 16 byte | `ASCII` | Giờ xóa cùng định dạng; toàn khoảng trắng nếu lỗi chưa xóa. |

* **Lịch sử đổi thông số (`0x0004`, hàm `0x1c410`):** Đọc bản ghi mới từ `\Storage Card\FData\CE-SHOT\C.dat` so với `\CE-MOLD24\CondHstInf.dat`, đóng gói kèm dấu thời gian 15 byte tương tự rồi đẩy lên Server.
* **Quy tắc bắt buộc:** Server phải gửi ngay gói ACK `24` byte (`MsgType = 2`, giữ nguyên `CommandId = 0x0002` hoặc `0x0004`, `Status = 0`, `BlockCount = 0`) sau mỗi gói nhận được; nếu không, cờ khóa `17732` của Client không được xóa và máy sẽ ngừng đẩy các sự kiện kế tiếp.

---

## 7. Trình tự vận hành chuẩn cho phần mềm MES Server

1. **Khởi tạo:** Mở TCP Listener trên cổng **`9100`**, chấp nhận nhiều máy đúc đồng thời (mỗi máy 1 luồng/Task độc lập).
2. **Handshake (bắt buộc):** Ngay khi `Accept` kết nối TCP từ máy đúc, Server **chủ động gửi trước** gói `0x0100` (`72` byte, `EnableFlag = 1`, `TempUnit = 0` — đính chính #1). Chờ nhận gói phản hồi `MsgType = 2, CommandId = 0x0100` (`96` byte) để đọc `MachineID` và đánh dấu phiên sẵn sàng.
3. **Vòng lặp nhận & ACK:** Luôn chạy vòng lặp đọc theo khung `TotalPacketLength` (`4` byte đầu) → đọc nốt `TotalPacketLength - 4` byte. Mọi gói có `MsgType = 1` do máy đẩy lên (`0x0002`, `0x0004`, `0x0040`, `0x0400`, `0x10000`) đều phải trả ACK `MsgType = 2` ngay lập tức (riêng `0x0400 / SubCmd = 71` trả kèm giờ hiện tại 12 byte nhị phân = 6 `UInt16` năm/tháng/ngày/giờ/phút/giây, trong 2 s).
4. **Thu thập chu kỳ (Polling):** Khi đã Handshake xong, định kỳ mỗi **`500–1000 ms`** gửi gói `0x0020` (`24` byte) để nhận trọn `10.000` byte gồm trạng thái máy, bộ đếm shot, nhiệt độ thực tế các vùng nòng nhựa, nhiệt độ thiết bị phụ trợ, bản nhị phân `\actual.dat` và khối `Promoni.mmf` `4.012` byte. Đồng thời giữ chu kỳ gửi `< 5` phút để không bao giờ chạm Watchdog `300.000 ms` của máy đúc.