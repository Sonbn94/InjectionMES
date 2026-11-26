# Tạo bộ icon Tabler (https://tabler.io/icons, giấy phép MIT) cho MES – 26/11/2026.
#  1. NAMES (icon giao diện dùng thường xuyên) → nhúng vào src\MesWeb\wwwroot\app.js (khối giữa 2 dòng đánh dấu).
#  2. Bộ icon để CHỌN trong Danh mục (lý do dừng, lỗi đúc…): ~1100 icon theo nhóm phù hợp nhà máy → src\MesWeb\wwwroot\tabler-icons.json
#     (web chỉ tải file này khi mở bảng chọn icon hoặc gặp icon chưa có trong app.js).
# Thêm icon giao diện: ghi tên (đúng tên trên tabler.io/icons, kiểu outline) vào NAMES rồi chạy:  python -I Scripts\TaoIconTabler.py
# Script tải 2 file JSON của @tabler/icons (cố định phiên bản) từ unpkg.
import io, os, re, sys, json, urllib.request
sys.stdout.reconfigure(encoding='utf-8')

VER = '3.19.0'
NAMES = '''
layout-dashboard search arrows-diff adjustments-horizontal alert-triangle chart-pie clock-hour-4 chart-line player-pause replace
numbers clipboard-check file-export circle-x list-details access-point users lock history speakerphone puzzle device-mobile-down
book gauge pencil chart-bar settings help-circle menu-2 bell key logout camera bulb x arrow-up arrow-down arrow-left check
hourglass tool star qrcode file-spreadsheet printer shield-check user-off calendar-off dots calendar-event tools alert-octagon
package circle-dot device-floppy refresh plus trash edit crop note hand-click icons plug-off alert-circle alarm copy chevron-down chevron-right list-check
'''.split()
# nhóm icon đưa vào bảng chọn
CATS = {'System', 'Devices', 'Document', 'Charts', 'Health', 'Database', 'Electrical', 'Symbols', 'Buildings', 'Vehicles', 'Gestures', 'Mood',
        'Weather', 'Communication', 'Design', 'Math', 'Computers', 'Development', 'E-commerce', 'Map', 'Food', 'Nature', 'Animals', 'Sport',
        'Badges', 'Photography'}
# bỏ các biến thể (…-off, …-2, …-plus…) cho bảng chọn gọn; icon trong NAMES luôn có
VARIANT = r'-(off|\d+|plus|minus|check|x|search|share|star|up|down|heart|question|exclamation|code|bolt|cog|dollar|pause|pin|cancel|edit|spark|play|stop|lock|shield|filled|left|right|alt|dot|dots|circle|square)$'

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WWW = os.path.join(ROOT, 'src', 'MesWeb', 'wwwroot')
APP = os.path.join(WWW, 'app.js')
BEGIN, END = '// <TABLER-ICONS> (tự sinh bằng Scripts\\TaoIconTabler.py – không sửa tay)', '// </TABLER-ICONS>'

def get(f):
    return json.loads(urllib.request.urlopen('https://unpkg.com/@tabler/icons@%s/%s' % (VER, f), timeout=120).read().decode('utf-8'))
nodes, meta = get('tabler-nodes-outline.json'), get('icons.json')

def body(n):
    if n not in nodes: sys.exit('Không có icon "%s" trong Tabler %s' % (n, VER))
    return ''.join('<%s %s/>' % (t, ' '.join('%s="%s"' % (k, v) for k, v in a.items())) for t, a in nodes[n])

core = {n: body(n) for n in NAMES}
pick = sorted(k for k, v in meta.items() if k in nodes and (v.get('category') in CATS and not re.search(VARIANT, k) or k in core))
full = {'v': VER, 'icons': {k: body(k) for k in pick},
        'tags': {k: ' '.join([meta[k].get('category') or ''] + [str(t) for t in meta[k].get('tags') or []]).lower().strip() for k in pick}}

block = BEGIN + '\nvar TI = ' + json.dumps(core, ensure_ascii=False, separators=(',', ':')).replace('","', '",\n  "') + ';\n' + END
s = io.open(APP, encoding='utf-8').read()
if BEGIN not in s: sys.exit('Chưa có dòng đánh dấu ' + BEGIN + ' trong app.js')
s = s[:s.index(BEGIN)] + block + s[s.index(END) + len(END):]
io.open(APP, 'w', encoding='utf-8', newline='\n').write(s)
io.open(os.path.join(WWW, 'tabler-icons.json'), 'w', encoding='utf-8', newline='\n').write(json.dumps(full, ensure_ascii=False, separators=(',', ':')))
print('Đã ghi %d icon vào app.js, %d icon vào tabler-icons.json' % (len(core), len(pick)))
