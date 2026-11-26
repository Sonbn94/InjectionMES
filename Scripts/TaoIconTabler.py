# Tạo bộ icon Tabler (https://tabler.io/icons, giấy phép MIT) nhúng vào src\MesWeb\wwwroot\app.js – 26/11/2026.
# Thêm icon: ghi tên (đúng tên trên tabler.io/icons, kiểu outline) vào NAMES rồi chạy:  python -I Scripts\TaoIconTabler.py
# Script tải SVG từ unpkg (@tabler/icons cố định phiên bản), lấy phần <path…> và thay khối giữa 2 dòng đánh dấu trong app.js.
import io, os, re, sys, json, urllib.request
sys.stdout.reconfigure(encoding='utf-8')

VER = '3.19.0'
NAMES = '''
layout-dashboard search arrows-diff adjustments-horizontal alert-triangle chart-pie clock-hour-4 chart-line player-pause replace
numbers clipboard-check file-export circle-x list-details access-point users lock history speakerphone puzzle device-mobile-down
book gauge pencil chart-bar settings help-circle menu-2 bell key logout camera bulb x arrow-up arrow-down arrow-left check
hourglass tool star qrcode file-spreadsheet printer shield-check user-off calendar-off dots calendar-event tools alert-octagon
package circle-dot device-floppy refresh plus trash edit crop note hand-click
'''.split()

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
APP = os.path.join(ROOT, 'src', 'MesWeb', 'wwwroot', 'app.js')
BEGIN, END = '// <TABLER-ICONS> (tự sinh bằng Scripts\\TaoIconTabler.py – không sửa tay)', '// </TABLER-ICONS>'

out = {}
for n in NAMES:
    url = 'https://unpkg.com/@tabler/icons@%s/icons/outline/%s.svg' % (VER, n)
    svg = urllib.request.urlopen(url, timeout=30).read().decode('utf-8')
    body = ''.join(re.findall(r'<(?:path|circle|rect|line|polyline|polygon|ellipse)\b[^>]*/>', svg))
    body = re.sub(r'<path stroke="none" d="M0 0h24v24H0z" fill="none"\s*/>', '', body)
    body = re.sub(r'\s+/>', '/>', re.sub(r'\s+', ' ', body))
    if not body: sys.exit('Không đọc được icon ' + n)
    out[n] = body

block = BEGIN + '\nvar TI = ' + json.dumps(out, ensure_ascii=False, separators=(',', ':')).replace('","', '",\n  "') + ';\n' + END
s = io.open(APP, encoding='utf-8').read()
if BEGIN in s:
    s = s[:s.index(BEGIN)] + block + s[s.index(END) + len(END):]
else:
    sys.exit('Chưa có dòng đánh dấu ' + BEGIN + ' trong app.js')
io.open(APP, 'w', encoding='utf-8', newline='\n').write(s)
print('Đã ghi %d icon vào app.js' % len(out))
