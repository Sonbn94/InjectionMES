# Thành phần & Hàm dùng chung (`app.js` & `app.css`)

> **Quy tắc chung:** Trước khi sửa bất kỳ hàm dùng chung nào dưới đây, kiểm tra toàn bộ **Các trang đang gọi** để tránh vỡ trang khác.

---

## 1. Tạo DOM an toàn: `h`, `clear`
- **Chữ ký:** `h(tag, attrs, kids)` (`app.js:48`), `clear(e)` (`app.js:93`). Hỗ trợ `class`, `text` (`textContent` chống XSS), `on*`, `style`, `value`, `checked`/`disabled`/`selected`, các attr khác qua `setAttribute`.
- **Ví dụ thật (`app.js:97`):**
  ```js
  var d = h('div', { class: isErr ? 'err' : '', text: msg });
  ```
- **Các trang đang gọi:** Tất cả 33 trang/route trong `PAGES`, `shellBuild`, `loginForm`, `dialog`, `grid` và mọi thành phần dùng chung.
- **Lớp CSS liên quan:** Toàn bộ `app.css`.

## 2. Ô nhập số: `numInput`, `cleanNum`, `numVal`
- **Chữ ký:** `numInput(kind, attrs)` (`app.js:78`), `cleanNum(s, kind)` (`app.js:69`), `numVal(s, kind)` (`app.js:77`). `kind`: `'count'` (chia nhóm `1.234.567`), `'int'` (số nguyên), `'num'` (số thập phân, nhận âm ở `cleanNum`). Dùng `<input type="text" inputmode="...">`, không dùng `type="number"`.
- **Ví dụ thật (`app.js:4115`):**
  ```js
  var val = numInput('count', { placeholder: 'Số đếm shot trên khuôn', style: 'width:170px' });
  ```
- **Các trang đang gọi:** `dialog` (`app.js:563`, dùng bởi `#molds`, `#moldshot`, `#shotreport`, `#catalog`, `#users`, `#checksheetcfg`), `#downtime` (`3115`), `#molds` & `#moldshot` qua `counterBox` (`4115`), `#rejects` (`4625`), `openMoldTagDialog` ở `#catalog` (`5965-5971`), `#syscfg` (`6959`), `#backup` (`7130,7144,7158`), `#notify` (`7411,7413`), `#checksheet` (`8364`), `#checksheetcfg` (`8816,8846,8909`).
- **Lớp CSS liên quan:** `input[type=text]` (`app.css:33,245`), `.rjnum` (`665`), `.sysinp input[type=text]` (`1057,1072,1078`).

## 3. Thông báo nổi: `toast`, `fail`
- **Chữ ký:** `toast(msg, isErr)` (`app.js:96`, tự đóng sau 3.5 s hoặc 7 s nếu `isErr`), `fail(e)` (`app.js:126`, gọi `toast(e.message || String(e), true)`).
- **Ví dụ thật (`app.js:126, 2625`):**
  ```js
  toast('Đã ghi mã đang chạy.');
  ```
- **Các trang đang gọi:** Hầu hết mọi trang và hàm dùng chung (`boot`/`onUnauthorized`, `shell`, `listPage`, `exportCsv`, `cameraFile`, `assignQr`, `#lookup`, `#changes`, `#cond`, `#oee`, `#shothour`, `#analysis`, `#downtime`, `#molds`, `#moldshot`, `#rejects`, `#catalog`, `#upload`, `#users`, `#access`, `#audit`, `#vpn`, `#menucfg`, `#syscfg`, `#backup`, `#notify`, `#shotreport`, `#checksheet`, `#checksheetcfg`, `#comm`, `#bugs`).
- **Lớp CSS liên quan:** `#toast`, `#toast div`, `#toast div.err` (`app.css:134-136,273`).

## 4. Nút bấm: `btn`, `setBtn`
- **Chữ ký:** `btn(text, onclick, cls, icon)` (`app.js:366`), `setBtn(b, text, icon)` (`app.js:355`, tự đổi ký tự đầu trong `GLYPH_TI` hoặc tham số `icon` sang SVG Tabler `.ti`).
- **Ví dụ thật (`app.js:2500`):**
  ```js
  btn('Tải', load, 'primary', 'refresh')
  ```
- **Các trang đang gọi:** Mọi trang trong `PAGES`, `shellBuild` (`setBtn` `1018-1020,1043`), `iconInput` (`345`), `dialog` (`578`), `listPage` (`2066`), `navSearchPage` (`6435`), `sectionNav` (`6452`), `photoPicker` (`4060,4080`), `#downtime` (`3195`), `#syscfg` (`7053`).
- **Lớp CSS liên quan:** `.btn`, `.btn.primary`, `.btn.danger`, `.btn.hasti`, `.btn.qr`, `.btn.ib`, `.btn.rbtn`, `.acts .btn` (`app.css:36-41,155,319-322,723-725,879-882`).

## 5. Bảng dữ liệu: `grid`, `mline`, `oeeBadge`, `shortLabel`, `keepScroll`
- **Chữ ký:** `grid(rows, cols, opts)` (`app.js:434`), `mline(title, sub, right)` (`430`), `oeeBadge(v)` (`433`), `shortLabel(s)` (`417`), `keepScroll(el, fn)` (`420`).
- **Cấu hình `cols[i]`:** `{ key, label, num, pv, pn, wrap, fmt(v, r), cls(v, r), csv(v, r), sort (false để tắt), sortBy(v, r), hint }`.
- **Mọi `opts` hỗ trợ (`app.js:435-525`):**
  - `opts.limit` (mặc định `2000`): giới hạn số dòng vẽ ra DOM (`wrap.note` nhắc xuất CSV nếu vượt).
  - `opts.select` (`bool`): thêm cột checkbox chọn nhiều dòng (`tr.sel`, bấm dòng để chọn).
  - `opts.preselect(row)`: giữ checkbox đã chọn khi tải lại dữ liệu.
  - `opts.onSelect(selectedArray)`: callback khi danh sách dòng chọn thay đổi.
  - `opts.mobile(row)`: hàm trả về DOM (thường dùng `mline(...)`) cho cột `.mrow` trên điện thoại; chạm dòng tự bật/tắt `.open` (trừ khi có `onRow`/`select`).
  - `opts.sortId`: khóa lưu trạng thái sắp xếp hiện tại trong `SORTS`.
  - `opts.noSort` (`bool`): tắt sắp xếp ở mọi cột.
  - `opts.rowClass(row)`: trả class thêm cho `<tr>` (vd. `'sel'`, `'mark'`, `'rowbad'`, `'flash'`).
  - `opts.onRow(row)`: hàm xử lý khi bấm vào dòng (thêm class `'click'`).
  - `opts.foot`: object dữ liệu cho 1 dòng tổng cố định ở `<tfoot>` (`tr.gridfoot`, gắn `.gridfoot` cho `.mline` nếu có `opts.mobile`).
  - `opts.empty`: câu thông báo khi `rows.length === 0`.
  - **Thuộc tính trả về trên `.tablewrap`:** `wrap.selected()`, `wrap.clearSel()`, `wrap.note`.
- **Ví dụ thật (`app.js:2908-2911`):**
  ```js
  det.appendChild(grid(rows, cols, { sortId: 'shothour', foot: foot, mobile: function (r) {
    return mline((r._foot ? 'Tổng ngày' : r.HourStart.slice(11, 13) + ':00') + ' · ' + num(r.Shots) + ' shot', '...', apBadge(r.AP) || null);
  } }));
  ```
- **Các trang đang gọi:** `#lookup`, `#changes`, `#cond`, `#alarms`, `#machine`, `#oee`, `#shothour`, `#analysis`, `#downtime`, `#molds`, `#moldshot`, `#rejects`, `#catalog`, `#users`, `#audit`, `#backup`, `#notify`, `#shotreport`, `#checksheet`, `#comm`, `#checksheetcfg`, `#bugs`. *(Lưu ý: `#upload` và `#access` tự dựng `<table>` riêng không qua `grid`).*
- **Lớp CSS liên quan:** `.tablewrap`, `table.grid`, `table.grid.hasm`, `table.grid.keept`, `tr.sel`, `tr.mark`, `tr.rowbad`, `tr.flash`, `tr.click`, `tfoot tr.gridfoot`, `.mline` (`.mmain`, `.mright`), `.badge` (`app.css:49-60,100-103,247-257,289,351,801-837`).

## 6. Chip chọn nhanh khoảng ngày: `dateChips`
- **Chữ ký:** `dateChips(from, to, onPick)` (`app.js:376`) — gắn 6 nút (`Hôm nay`, `Hôm qua`, `Hôm kia`, `7 ngày`, `30 ngày`, `Tháng này`) cho cặp `<input type="date">`, tự đồng bộ trạng thái `.on` khi đổi ngày.
- **Ví dụ thật (`app.js:1750`):**
  ```js
  [btn('Tải', load, 'primary'), btn('Xuất CSV', function () { exportCsv('ThayDoiThongSo', rows, cols); }), dateChips(from, to, load)]
  ```
- **Các trang đang gọi:** `#changes` (`1750`), `#cond` (`2039`), `#alarms` (`2110`), `#oee` (`2352`), `#downtime` (`2954`), `#rejects` (`4686`), `#analysis` (`4718`), `#checksheet` (`7768,7889`).
- **Lớp CSS liên quan:** `.datechips`, `.bar.anabar .datechips`, `.dchip`, `.dchip.on` (`app.css:1340-1349`).

## 7. Modal / hộp thoại: `dialog`, `confirmBox`, modal `.overlay`
- **Chữ ký:**
  - `dialog(title, fields, onOk, opts)` (`app.js:552`) — `fields`: `{ name, label, type ('text'|'password'|'select'|'icon'|'bool'|'json'|'count'|'int'|'num'|'date'|'datetime-local'|'time'), value, options, note, hint, placeholder, readonly, check, tags, autocomplete }`; `opts`: `{ note, okText, noCancel, onCancel, wide, inline, parent, form }`. Trả `{ close, inputs }`.
  - `confirmBox(text)` (`app.js:600`) — bọc `window.confirm(text)`.
- **Ví dụ thật (`app.js:1857-1864`):**
  ```js
  dialog('Lưu điều kiện đúc – máy ' + machineName, [{ name: 'note', label: 'Ghi chú', value: '' },
    { name: 'std', label: 'Đặt làm điều kiện CHUẨN', type: 'bool', value: false }],
    function (v) { return api('POST', '/api/cond/snapshot', { machineId: machineId, note: v.note, std: v.std }); }, { okText: 'Lưu' });
  ```
- **Các trang đang gọi:**
  - `dialog`: `loginForm`, `setupForm`, `passwordDialog`, `#cond`, `#analysis` (`runItemDialog`), `#downtime`, `#molds` (`askReasons`), `#moldshot`, `#catalog`, `#users`, `#shotreport`, `#checksheet`, `#checksheetcfg`.
  - Modal `.overlay` dựng tay: `iconPick` (`316`), `guideOverlay` (`848`), `#bugs` (`1347`), `#catalog` tab ghép khuôn (`2750`), `#downtime` (`dtQuick` `3274`), `cameraFile` (`3676`), `#moldshot` (`4468`), `tagEditor` (`5246`), `importDlg` (`5402`), `bulkEdit` (`5473`), `openMoldOcrCfgDialog` (`5910`), `openMoldTagDialog` (`6096`), `#access` (`6568`), `bellDialog` (`7300`), `noticeDialog` (`7345`), `#notify` (`7439`), `#checksheet` (`8481`), `#checksheetcfg` (`8994`), xem ảnh `.photoview` (`1324, 4476, 4602, 5554, 5937, 6195, 7599, 7910`).
- **Lớp CSS liên quan:** `.overlay`, `.dialog`, `.dialog.wide`, `.dialog.xwide`, `.dialog.csdlg`, `.dialog.tagdlg`, `.dialog.ocrdlg`, `.dialog.tipickd`, `.dtq .dialog`, `.loginwrap`, `.photoview` (`app.css:111-133,265-271,290-303,514-543,731-736,1239-1271`).

## 8. Form & khung bố cục trang: `sel`, `field`, `listPage`, `entryTabs`, `navSearchPage`, `sectionNav`, `bkFormSections`
- **Chữ ký:**
  - `sel(items, value, withAll)` (`app.js:367`) — tạo `<select>` từ `[{id, name}]`.
  - `field(label, input)` (`app.js:374`) — trả mảng `[<label>, input]`.
  - `listPage(page, o)` (`app.js:2053`) — thanh lọc `.bar` + nút Tải/Xuất CSV + khung bảng + `.info`; tự tải lại khi nhận sự kiện `qrpick`.
  - `entryTabs(page, canIn, histTitle, extra, badges)` (`app.js:2075`) — tách tab `Nhập liệu` và `Lịch sử` (chỉ tải lịch sử khi mở tab), hỗ trợ tab phụ và badge số đỏ.
  - `navSearchPage(page, o)` (`app.js:6383`) — khung tìm kiếm + chip lọc `.syshchip` + cột mục trái `.sysnav` có số đếm + khung phải `.bkbox.syscfg`.
  - `sectionNav(page, o)` (`app.js:6441`) & `bkFormSections(form, icons)` (`app.js:6479`) — khung biểu mẫu nhiều phần có tìm kiếm từng dòng và menu phần bên trái.
- **Ví dụ thật (`app.js:2066, 6523`):**
  ```js
  var F = navSearchPage(page, { placeholder: 'Tìm tên đăng nhập…', unit: 'tài khoản',
    tools: [btn('Thêm người dùng', function () { edit(null); }, 'primary', 'user-plus')],
    chips: ['Đã khóa', 'VPN'], groups: function () { ... }, groupOf: function (r) { return r.Role; }, text: ..., draw: ... });
  ```
- **Các trang đang gọi:**
  - `sel` / `field`: Mọi trang có bộ lọc hoặc form.
  - `listPage`: `#alarms`, `#oee`, `#downtime` (`dtShiftTab`, `dtEntryTab`), `#rejects`, `#bugs`.
  - `entryTabs`: `#bugs`, `#molds`, `#moldshot`, `#rejects`.
  - `navSearchPage`: `#analysis` (`progressDay`), `#catalog` (`progressMatch`), `#downtime` (`dtLogTab`), `#molds` (tab lịch sử), `#moldshot` (Danh sách & Lịch sử nhập), `#upload`, `#users`, `#access`, `#audit`, `#backup` (tab Lịch sử), `#notify`, `#comm` (tab Máy đúc & Mất kết nối), `#checksheetcfg`.
  - `sectionNav` / `bkFormSections`: `#vpn`, `#menucfg`, `#backup` (tab Cài đặt & Khôi phục).
- **Lớp CSS liên quan:** `.bar`, `.bar.anabar`, `.bar.sysbar`, `.tabs`, `.syslayout`, `.sysnav`, `.syscfg`, `.sysqchips`, `.syshchip`, `.bkbox`, `.bkform`, `.bkrow`, `.bksec` (`app.css:30-45,648-650,1002-1079`).

## 9. Ô chọn máy / khuôn & tìm kiếm: `mfield`, `machineQrBtn`, `qrFindBtn`, `moldText`, `moldLabel`, `words`, `hasWords`, `fold`
- **Chữ ký:**
  - `mfield(selEl, label)` (`app.js:3778`) — trả `[label, selEl, machineQrBtn(selEl)]`.
  - `machineQrBtn(selEl)` (`app.js:3765`) — nút QR chọn máy, phát sự kiện `change` và `qrpick`.
  - `qrFindBtn(input, want, after)` (`app.js:3780`) — nút QR điền mã vào ô tìm kiếm (`want`: `'mold'` | `'machine'`).
  - `moldText(m)` (`app.js:188`), `MOLD_Q` (`189`), `moldLabel(r)` (`4168`), `fold(t)` (`183`), `words(q)` (`185`), `hasWords(text, ws)` (`186`).
- **Ví dụ thật (`app.js:1749`):**
  ```js
  body.appendChild(h('div', { class: 'bar' }, [].concat(mfield(machine), field('Từ ngày', from), field('Đến ngày', to))));
  ```
- **Các trang đang gọi:**
  - `mfield`: `#lookup`, `#changes`, `#cond`, `#alarms`, `#machine`, `#oee`, `#shothour`, `#downtime` (`dtShiftTab`), `#rejects`, `#analysis`.
  - `machineQrBtn` trực tiếp: `#downtime` (`dtEntryTab` `3157`), `#checksheet` (`8192`).
  - `qrFindBtn`: `#cond` (`1996,2038`), `#moldshot` (`4318`), `#catalog` (`5596`), `#checksheet` (`8200`).
  - `moldText` / `moldLabel`: `#cond`, `#molds`, `#moldshot`, `#catalog`.
  - `words` / `hasWords`: `#cond`, `#molds`, `#moldshot`, `#catalog`, `#syshome`, `#syscfg`, `#access`, `navSearchPage`, `sectionNav`.
- **Lớp CSS liên quan:** `.bar > .btn.qr`, `.cstgt`, `.mform-r1`, `.anabar .afm` (`app.css:769,945-958,1319-1326`).

## 10. Camera & Quét QR (`jsQR`): `camera`, `scanQr`, `decodeQR`, `findQRs`, `qrIcon`, `qrVerifier`, `quickScan`, `QRGEN`
- **Chữ ký:**
  - `loadJsQR()` (`app.js:3591`), `qrDetector()` (`3601`), `decodeQR(cv, thorough)` (`3606`), `findQRs(cv)` (`3840`) — dùng `BarcodeDetector` trước, dự phòng nạp động `jsQR.js`.
  - `camera(opts)` (`app.js:3641`) — `opts: { mode: 'qr'|'photo', title, noGuide }`; HTTPS dùng `cameraLive` (`3682`), HTTP hoặc thiếu quyền dùng `cameraFile` (`3653`).
  - `scanQr(want, title)` (`app.js:3759`) — quét QR rồi gọi `GET /api/qr/resolve`.
  - `qrIcon(text, onclick, cls)` (`app.js:3805`), `assignQr(r, moldId, moldName, oldAsset)` (`3811`), `quickScan()` (`3796`, nút giữa `.bottomnav`), `qrVerifier()` (`4087`), `QRGEN` (`4875`, tạo mã QR không thư viện) + `machineLabel` (`4957`).
- **Ví dụ thật (`app.js:3760-3762`):**
  ```js
  return camera({ mode: 'qr', title: title }).then(function (text) {
    return api('GET', '/api/qr/resolve?' + qs({ text: text, want: want }));
  });
  ```
- **Các trang đang gọi:** Thanh dưới mobile (`quickScan`), `#bugs`, `#molds`, `#moldshot`, `#rejects`, `#checksheet`, `#catalog` (`qrFindBtn`, `QRGEN`/`machineLabel`), mọi trang dùng `mfield` / `qrFindBtn` (`#lookup`, `#changes`, `#cond`, `#alarms`, `#machine`, `#oee`, `#shothour`, `#downtime`, `#analysis`).
- **Lớp CSS liên quan:** `.camera`, `.camview`, `.camguide` (`.sq`, `.rect`), `.cammsg`, `.cambar`, `.btn.qr`, `.qrver`, `.qrmark` (`.ok`, `.bad`), `.bottomnav button.qrnav`, `.printsheet` (`app.css:332-349,368-374,423-425`).

## 11. Icon Tabler: `TI`, `tiIcon`, `tiAll`, `tiFill`, `iconPick`, `iconInput`, `GLYPH_TI`
- **Chữ ký:**
  - `TI` (`app.js:200-275`): từ điển SVG path nhúng sẵn (do `Scripts\TaoIconTabler.py` sinh, không sửa tay).
  - `tiIcon(name, cls)` (`app.js:279`): tạo `<svg class="ti ...">`; icon chưa có trong `TI` tự gắn `data-ti`, tải `tabler-icons.json` 1 lần qua `tiAll()` (`289`) rồi vẽ bằng `tiFill()` (`294`).
  - `iconPick(cur)` (`app.js:310`), `iconInput(value)` (`343`), `GLYPH_TI` (`351`), `iconCell(v)` (`5169`).
- **Ví dụ thật (`app.js:1004`):**
  ```js
  var menuBtn = h('button', { class: 'menubtn', type: 'button', 'aria-label': 'Menu', onclick: ... }, tiIcon('menu-2'));
  ```
- **Các trang đang gọi:** `shellBuild` (nav, hubbar, bottomnav, sheet, bell), `setBtn`/`btn`, `navSearchPage`, `sectionNav`, `#downtime` (`reasonPad`), `#rejects` (`defectIcon`), `#analysis` (`.anatabs`), `#syshome`, `#syscfg`, `#upload`, `#menucfg` (`iconPick`), `#catalog` (`iconInput` trong `dialog`/`bulkEdit`, `iconCell`), `#checksheet` (`drawTodo`), `#checksheetcfg`.
- **Lớp CSS liên quan:** `svg.ti`, `.btn.hasti`, `.nav a svg.ti`, `.hubbar a svg.ti`, `.userbox button svg.ti`, `.menubtn svg.ti`, `.bellbtn svg.ti`, `.rchip svg.ti`, `.icell`, `.tipick`, `.tipickd`, `.micon` (`app.css:315-331,710,740-753`).

## 12. Định dạng số & ngày giờ: `num`, `pnum`, `pct`, `fmtDT`, `fmtD`, `localInput`, `dateInput`, `msFmt`, `curShift`
- **Chữ ký:**
  - Số: `num(v, digits)` (`app.js:171`, locale `'vi-VN'`), `pDec(name)` (`180`), `pnum(name, v)` (`181`, áp suất & lực đẩy `%` làm tròn số nguyên), `pct(v)` (`190`, nhân 100 + `%`), `csFmtNum(n)` (`7604`).
  - Ngày/giờ (giữ nguyên chuỗi giờ xưởng UTC+7 từ server, không đổi múi giờ): `fmtDT(s)` (`144` → `dd/MM/yyyy HH:mm:ss`), `fmtD(s)` (`145` → `dd/MM/yyyy`), `localInput(d)` (`146` → `yyyy-MM-ddTHH:mm`), `dateInput(d)` (`147` → `yyyy-MM-dd`), `msFmt(ms, f)` (`164`, dùng cho biểu đồ), `hoursAgo(n)` (`162`), `curShift(shifts, now)` (`151`), `pad(n)` (`94`).
- **Ví dụ thật (`app.js:1680`):**
  ```js
  { key: 'value', label: 'Giá trị', num: true, pv: true }, { key: 'updatedAt', label: 'Cập nhật lúc', fmt: fmtDT }
  ```
- **Các trang đang gọi:** Hầu hết mọi trang, `grid()`, `chart()`, `exportCsv()`, `dateChips()`.
- **Lớp CSS liên quan:** `table.grid td.num, table.grid th.num` (`app.css:56`), `.pgday table.grid` (`1287`), `.mslog-cval` (`1309`).

## 13. Gọi API & Xuất/nhập file: `api`, `qs`, `exportCsv`, `makeXlsx`, `readXlsx`, `download`
- **Chữ ký:**
  - `api(method, url, body)` (`app.js:103`): dùng `fetch(url, { method, credentials: 'same-origin', headers })`; tự thêm header `'X-MES': '1'` khi `method !== 'GET'` (chống CSRF), `Content-Type: application/json`; có `AbortController` timeout (60 s, hoặc 180 s nếu `body.length > 200000`); gọi `onUnauthorized()` khi HTTP 401; lỗi mạng ném `Error` chứa chuỗi `"Không kết nối"`.
  - `qs(o)` (`app.js:122`): tạo query string, bỏ qua `null` / `undefined` / `''`.
  - `exportCsv(name, rows, cols)` (`529`), `download(blob, fileName)` (`5051`), `makeXlsx(sheetName, rows, widths, opts)` (`5006`), `readXlsx(buf, all)` (`5057`).
  - *Ngoại lệ gọi trực tiếp không qua `api()`*: `pageShotReport` (`fetch` tải file `7504` và POST binary kèm `'X-MES': '1'` `7557`), `pageUpload` (`XMLHttpRequest` POST kèm `xhr.setRequestHeader('X-MES', '1')` `6235-6237`).
- **Ví dụ thật (`app.js:1861`):**
  ```js
  return api('POST', '/api/cond/snapshot', { machineId: machineId, note: v.note, std: v.std });
  ```
- **Các trang đang gọi:** Tất cả 33 trang đều dùng `api()` và/hoặc `qs()`; `exportCsv` dùng ở `#lookup`, `#changes`, `#cond`, `#alarms`, `#oee`, `#shothour`, `#downtime`, `#molds`, `#moldshot`, `#rejects`, `#audit`, `#backup`, `#notify`, `#bugs`; `makeXlsx`/`readXlsx` dùng ở `#analysis`, `#catalog`, `#comm`, `#checksheet`, `#checksheetcfg`.

---

## Breakpoint `@media` trong `src/MesWeb/wwwroot/app.css`

Tổng hợp đủ 52 khối `@media` trong `app.css` (50 khối theo chiều rộng màn hình + 2 khối in ấn `@media print`):

| Mốc `@media` | Số lần | Dòng trong `app.css` | Phạm vi áp dụng chính |
| --- | ---: | --- | --- |
| `(max-width: 600px)` | 2 | `1139, 1149` | Thu gọn màn hình máy Sumitomo (`.sumi .sa`, `.ss span`, đảo thứ tự `.stabs`) |
| `(max-width: 680px)` | 1 | `1261` | Hộp thoại chụp ảnh tag khuôn & cài đặt OCR (`.tagdlg`, `.ocrdlg`, `.taggrid`) |
| `(max-width: 700px)` | 4 | `732, 754, 1015, 1157` | Bảng chọn lý do dừng (`.rpad`, `.dtq`), `.tipick`, `.bkform`, thu gọn ô/thẻ `.summary`/`.tiles` Tổng quan trên điện thoại |
| `(max-width: 760px)` | 34 | `222, 357, 360, 361, 416, 420, 458, 521, 532, 574, 586, 635, 649, 678, 697, 702, 760, 808, 833, 842, 863, 907, 937, 939, 945, 962, 972, 985, 1014, 1074, 1105, 1215, 1332, 1345` | Giao diện điện thoại toàn hệ thống (ẩn `.side`, hiện `.bottomnav`/`.sheet`, bảng → thẻ, `.bar`/`.anabar`/`.mform`/`.datechips`/`.csbar`/`.upwrap`/`.acc-m`…) |
| `(min-width: 761px)` | 5 | `512, 639, 686, 700, 1013` | Bố cục desktop/tablet ngang (`.cscfg`, `.commbox`, `.anaout td.wrap`, `.shmat .tablewrap`, `.bkbox`) |
| `(min-width: 761px) and (max-width: 820px)` | 1 | `138` | Tablet dọc / màn hình trung bình: thanh menu `.side` chuyển lên trên thành hàng ngang |
| `(min-width: 761px) and (max-width: 1024px)` | 1 | `701` | Tablet trong trang Shot theo giờ: giới hạn `max-height` của `.shmat .tablewrap` |
| `(max-width: 960px)` | 1 | `1064` | Trang Cài đặt hệ thống & layout `.syslayout`: chuyển `.sysnav` lên trên thành dải cuộn ngang, `.sysitem` xếp dọc |
| `(max-width: 1100px)` | 1 | `565` | Trình soạn mẫu check sheet (`.csedwrap`): chuyển từ 2 cột song song sang nút chuyển `Soạn` / `Xem trước` |
| `print` | 2 | `369, 587` | In tem QR (`.printsheet`) và in bảng tháng Check sheet khổ A4 ngang (`#csprint`) |
