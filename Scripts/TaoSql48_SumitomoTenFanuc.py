# Sinh Database\48_SumitomoTenFanuc.sql (27/11/2026): mẫu SUMITOMO-III – tên thông số cài đặt theo FANUC, mô tả chỉ tiếng Việt.
# Chạy: python -I Scripts\TaoSql48_SumitomoTenFanuc.py   (từ C:\InjectionMES)
import json, os

K = 10.19716   # MPa -> kgf/cm2
T = 0.101972   # kN -> tf
# (mã, tên, kind, đơn vị, scale, nhóm, nhãn tiếng Việt, tên cũ nếu đổi)
TAGS = [
 # ---- đo thực tế mỗi shot (giữ tên cũ – dữ liệu đã ghi)
 ('C300','ShotCount','Process','shot',None,'Khác','Bộ đếm shot của máy',None),
 ('T300','CycleTime_s','Process','s',None,'Khác','Chu kỳ (s)',None),
 ('T301','InjTime_s','Process','s',None,'Phun','Thời gian phun – Filling (s)',None),
 ('T302','ChargeTime_s','Process','s',None,'Lấy nhựa / làm nguội','Thời gian định lượng – Plast (s)',None),
 ('T306','VpTime_s','Process','s',None,'Phun','Thời gian phun 1 (s)',None),
 ('T307','T307_s','Process','s',None,'Giữ áp','Thời gian trục vít dịch chuyển khi giữ áp (s)',None),
 ('S303','Cushion_mm','Process','mm',None,'Phun','Đệm nhỏ nhất – Cushion (mm)',None),
 ('S304','CushionEnd_mm','Process','mm',None,'Giữ áp','Vị trí cuối giữ áp – Hold end (mm)',None),
 ('S302','ChargeEnd_mm','Process','mm',None,'Phun','Vị trí chuyển V-P thực tế – V-P switch (mm)',None),
 ('S301','S301_mm','Process','mm',None,'Phun','Vị trí bắt đầu phun – Fill start (mm)',None),
 ('P300','InjPressPeak','Process','kgf/cm²',K,'Phun','Áp phun đỉnh – Fill peak (kgf/cm²)',None),
 ('H306','TempH306','Process','°C',None,'Nhiệt độ','Nhiệt thực vùng 15',None),
 ('H305','TempH305','Process','°C',None,'Nhiệt độ','Nhiệt thực vùng 5 (trước)',None),
 ('H304','TempH304','Process','°C',None,'Nhiệt độ','Nhiệt thực vùng 4',None),
 ('H302','TempH302','Process','°C',None,'Nhiệt độ','Nhiệt thực vùng 2',None),
 ('H301','TempH301','Process','°C',None,'Nhiệt độ','Nhiệt thực vùng 1 (sau, gần phễu)',None),
 ('H307','TempH307','Process','°C',None,'Nhiệt độ','Nhiệt thực nước họng liệu – Water',None),
 ('H303','TempH303','Process','°C',None,'Nhiệt độ','Nhiệt thực vùng 3',None),
 ('H308','TempMold1','Process','°C',None,'Nhiệt độ','Nhiệt thực khuôn 1',None),
 ('H309','TempMold2','Process','°C',None,'Nhiệt độ','Nhiệt thực khuôn 2',None),
 ('H310','TempResin','Process','°C',None,'Nhiệt độ','Nhiệt thực nhựa',None),
 ('H311','TempOil','Process','°C',None,'Nhiệt độ','Nhiệt thực dầu thủy lực',None),
 ('P303','HoldPressPeak','Process','kgf/cm²',K,'Giữ áp','Áp giữ đỉnh – Pack prs (kgf/cm²)',None),
 ('P305','PlastStartPress','Process','kgf/cm²',K,'Lấy nhựa / làm nguội','Áp trước định lượng (kgf/cm²)',None),
 ('P306','ClampForceAct','Process','tf',T,'Khuôn / kẹp','Lực kẹp khuôn thực tế (tf)',None),
 ('P220','CyclePeakPress','Process','kgf/cm²',K,'Phun','Áp đỉnh cả chu kỳ – All peak (kgf/cm²)',None),
 ('S305','PlastStartPos_mm','Process','mm',None,'Lấy nhựa / làm nguội','Vị trí trước định lượng – Plast start (mm)',None),
 ('S306','MaxPressPos_mm','Process','mm',None,'Phun','Vị trí trục vít lúc áp lớn nhất (mm)',None),
 ('S365','MoldSpacePos_mm','Process','mm',None,'Khuôn / kẹp','Bề dày khuôn – Mold space (mm)',None),
 ('N306','ScrewRpmAct','Process','rpm',None,'Lấy nhựa / làm nguội','Tốc độ quay trục vít thực tế (rpm)',None),
 ('N307','ScrewTorqueAct','Process','%',None,'Lấy nhựa / làm nguội','Mô-men trục vít thực tế (%)',None),
 ('T303','MoldCloseTime_s','Process','s',None,'Khuôn / kẹp','Thời gian đóng khuôn (s)',None),
 ('T304','MoldOpenTime_s','Process','s',None,'Khuôn / kẹp','Thời gian mở khuôn (s)',None),
 ('T274','EjectTotalTime_s','Process','s',None,'Đẩy','Tổng thời gian đẩy (s)',None),
 ('T340','NozzleTouchTime_s','Process','s',None,'Khác','Thời gian chạm vòi phun (s)',None),
 ('T350','FillHoldTime_s','Process','s',None,'Giữ áp','Thời gian phun + giữ áp (s)',None),
 ('T360','IntervalAct_s','Process','s',None,'Khác','Thời gian nghỉ thực tế (s)',None),
 ('T333','DecompTime_s','Process','s',None,'Lấy nhựa / làm nguội','Thời gian xả áp (s)',None),
 ('T320','CycleTimeAct_s','Process','s',None,'Khác','T320 (s) – chưa rõ',None),
 ('III3','III3','Process','',None,'Khác','Cờ iii 3',None),
 ('III2','III2','Process','',None,'Khác','Cờ iii 2',None),
 ('III1','III1','Process','',None,'Khác','Cờ iii 1',None),
 # ---- giá trị cài đặt – TÊN THEO FANUC (cùng nghĩa, cùng đơn vị) ; tên mới (không có ở FANUC) có nhãn riêng
 ('V0','InjSpeed1','Setpoint','mm/s',None,None,None,'SetFillSpeed3'),
 ('V1','InjSpeed2','Setpoint','mm/s',None,None,None,'SetFillSpeed4'),
 ('V2','InjSpeed3','Setpoint','mm/s',None,None,None,'SetFillSpeed5'),
 ('V3','InjSpeed4','Setpoint','mm/s',None,None,None,'SetFillSpeed6'),
 ('V4','InjSpeed5','Setpoint','mm/s',None,None,None,'SetFillSpeed7'),
 ('S0','InjPos1','Setpoint','mm',None,None,None,'SetFillPos3'),
 ('S1','InjPos2','Setpoint','mm',None,None,None,'SetFillPos4'),
 ('S2','InjPos3','Setpoint','mm',None,None,None,'SetFillPos5'),
 ('S3','InjPos4','Setpoint','mm',None,None,None,'SetFillPos6'),
 ('S4','VPPos','Setpoint','mm',None,None,None,'SetFillPos7'),
 ('P10','InjPressMax','Setpoint','kgf/cm²',K,None,None,'SetFillPressMax'),
 ('P0','VPPress','Setpoint','kgf/cm²',K,'Phun','Áp chuyển V-P','SetVPPress'),
 ('P1','HoldPress1','Setpoint','kgf/cm²',K,None,None,'SetHoldPress1'),
 ('P2','HoldPress2','Setpoint','kgf/cm²',K,None,None,'SetHoldPress2'),
 ('P3','HoldPress3','Setpoint','kgf/cm²',K,None,None,'SetHoldPress3'),
 ('P4','HoldPress4','Setpoint','kgf/cm²',K,None,None,'SetHoldPress4'),
 ('T1','HoldTime1','Setpoint','s',None,None,None,'SetHoldTime1'),
 ('T2','HoldTime2','Setpoint','s',None,None,None,'SetHoldTime2'),
 ('T3','HoldTime3','Setpoint','s',None,None,None,'SetHoldTime3'),
 ('T4','HoldTime4','Setpoint','s',None,None,None,'SetHoldTime4'),
 ('V5','HoldSpeedMax','Setpoint','mm/s',None,None,None,'SetHoldSpeed'),
 ('T39','CoolTime','Setpoint','s',None,None,None,'SetCoolTime'),
 ('T40','IntervalTime','Setpoint','s',None,'Khuôn / kẹp','Thời gian nghỉ (Interval)','SetIntervalTime'),
 ('T0','InjDelay','Setpoint','s',None,None,None,'SetFillDelay'),
 ('T32','RecDelay','Setpoint','s',None,'Lấy nhựa / làm nguội','Trễ lấy nhựa','SetPlastDelay'),
 ('T31','InjTimeMax','Setpoint','s',None,None,None,'SetInjTime'),
 ('S6','RecPos1','Setpoint','mm',None,None,None,'SetPlastPos1'),
 ('S7','RecPos2','Setpoint','mm',None,None,None,'SetPlastPos2'),
 ('S8','RecPos3','Setpoint','mm',None,None,None,'SetPlastPos3'),
 ('S9','RecStroke','Setpoint','mm',None,None,None,'SetPlastEndPos'),
 ('P6','BackPress1','Setpoint','kgf/cm²',K,None,None,'SetBackPress1'),
 ('P7','BackPress2','Setpoint','kgf/cm²',K,None,None,'SetBackPress2'),
 ('P8','BackPress3','Setpoint','kgf/cm²',K,None,None,'SetBackPress3'),
 ('P9','BackPress4','Setpoint','kgf/cm²',K,None,None,'SetBackPressEnd'),
 ('N6','ScrewRpm1','Setpoint','rpm',None,None,None,'SetScrewRpm1'),
 ('N7','ScrewRpm2','Setpoint','rpm',None,None,None,'SetScrewRpm2'),
 ('N8','ScrewRpm3','Setpoint','rpm',None,None,None,'SetScrewRpm3'),
 ('N9','ScrewRpm4','Setpoint','rpm',None,None,None,'SetScrewRpmEnd'),
 ('S5','Decompress','Setpoint','mm',None,None,None,'SetPullBackS5'),
 ('S10','Decompress2','Setpoint','mm',None,'Lấy nhựa / làm nguội','Hút lui 2','SetPullBackS10'),
 ('S110','DecompAfterRec','Setpoint','mm',None,'Lấy nhựa / làm nguội','Hút lui sau lấy nhựa','SetPullBackAfter'),
 ('H6','TempNozzle','Setpoint','°C',None,None,None,'SetTempZ15'),
 ('H5','TempN1','Setpoint','°C',None,None,None,'SetTempZ5'),
 ('H4','TempN2','Setpoint','°C',None,None,None,'SetTempZ4'),
 ('H3','TempN3','Setpoint','°C',None,None,None,'SetTempZ3'),
 ('H2','TempN4','Setpoint','°C',None,'Nhiệt độ','Nhiệt độ xi lanh N4','SetTempZ2'),
 ('H1','TempN5','Setpoint','°C',None,'Nhiệt độ','Nhiệt độ xi lanh N5 (sau, gần phễu)','SetTempZ1'),
 ('H7','TempHopper','Setpoint','°C',None,None,None,'SetTempCooling'),
 ('H8','TempMoldSet1','Setpoint','°C',None,'Nhiệt độ','Nhiệt khuôn 1 (cài đặt)','SetTempMold1'),
 ('H9','TempMoldSet2','Setpoint','°C',None,'Nhiệt độ','Nhiệt khuôn 2 (cài đặt)','SetTempMold2'),
]
# nghĩa trên máy Sumitomo (mô tả trong mẫu, chỉ tiếng Việt)
FAN = {  # tên FANUC -> mô tả nghĩa trên máy Sumitomo
 'InjSpeed1':'Tốc độ phun 1st','InjSpeed2':'Tốc độ phun 2nd','InjSpeed3':'Tốc độ phun 3rd','InjSpeed4':'Tốc độ phun 4th','InjSpeed5':'Tốc độ phun cuối (tới V-P)',
 'InjPos1':'Vị trí phun 1st','InjPos2':'Vị trí phun 2nd','InjPos3':'Vị trí phun 3rd','InjPos4':'Vị trí phun 4th','VPPos':'Vị trí chuyển V-P',
 'InjPressMax':'Áp phun tối đa (Filling Pres.)','HoldPress1':'Áp giữ 1st','HoldPress2':'Áp giữ 2nd','HoldPress3':'Áp giữ 3rd','HoldPress4':'Áp giữ 4th',
 'HoldTime1':'Thời gian giữ áp 1st','HoldTime2':'Thời gian giữ áp 2nd','HoldTime3':'Thời gian giữ áp 3rd','HoldTime4':'Thời gian giữ áp 4th',
 'HoldSpeedMax':'Tốc độ giữ áp (Hold Pres. mm/s)','CoolTime':'Thời gian làm nguội','InjDelay':'Trễ phun','InjTimeMax':'Thời gian phun (giới hạn)',
 'RecPos1':'Vị trí định lượng 0','RecPos2':'Vị trí định lượng 1st','RecPos3':'Vị trí định lượng 2nd','RecStroke':'Vị trí kết thúc định lượng (Plast.)',
 'BackPress1':'Áp lưng 0','BackPress2':'Áp lưng 1st','BackPress3':'Áp lưng 2nd','BackPress4':'Áp lưng tại vị trí kết thúc (Plast.)',
 'ScrewRpm1':'Tốc độ trục vít 0','ScrewRpm2':'Tốc độ trục vít 1st','ScrewRpm3':'Tốc độ trục vít 2nd','ScrewRpm4':'Tốc độ trục vít tại vị trí kết thúc (Plast.)',
 'Decompress':'Hút lui (Pull back)','TempNozzle':'Nhiệt cài đặt vùng 15','TempN1':'Nhiệt cài đặt vùng 5 (trước)','TempN2':'Nhiệt cài đặt vùng 4',
 'TempN3':'Nhiệt cài đặt vùng 3','TempHopper':'Nhiệt cài đặt nước họng liệu (Water)',
}
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

def q(s): return "N'" + s.replace("'", "''") + "'"

tags = []
for code, name, kind, unit, scale, grp, lab, old in TAGS:
    if kind == 'Setpoint': desc = (FAN[name] + ' – cài đặt, tên chung với FANUC') if name in FAN else (lab + ' – cài đặt')
    else: desc = lab
    t = {'Name': name, 'Code': code}
    if scale: t['Scale'] = scale
    if unit: t['Unit'] = unit
    t['Kind'] = kind
    t['Desc'] = desc + ' (mã ' + code + ')'
    tags.append(t)
tags_json = json.dumps(tags, ensure_ascii=False, indent=1)
assert len(tags) == 92, len(tags)
assert len({t['Name'] for t in tags}) == 92 and len({t['Code'] for t in tags}) == 92

ren = [(old, name) for code, name, kind, unit, scale, grp, lab, old in TAGS if old]
newlab = [(name, grp, lab) for code, name, kind, unit, scale, grp, lab, old in TAGS if kind == 'Setpoint' and grp]
proc = [(name, grp, lab) for code, name, kind, unit, scale, grp, lab, old in TAGS if kind == 'Process']

L = []
L.append("/* 48_SumitomoTenFanuc.sql - (27/11/2026) Mẫu SUMITOMO-III: giá trị CÀI ĐẶT dùng TÊN CHUNG với FANUC (cùng nghĩa, cùng đơn vị:")
L.append("   áp kgf/cm², tốc độ mm/s, vị trí mm, thời gian s, nhiệt °C) – so sánh / tra cứu / điều kiện đúc dùng chung cho mọi máy.")
L.append("   - Dựng lại toàn bộ Tags (92 tag, sinh bằng Scripts\\TaoSql48_SumitomoTenFanuc.py): mô tả chỉ tiếng Việt (bỏ chữ Nhật), giữ mã cột, Scale, Kind.")
L.append("   - Đổi tên dữ liệu đã ghi (ParamCurrent / ParamChange) của máy Sumitomo: SetHoldPress1 → HoldPress1 …; xoá nhãn Set… không dùng nữa.")
L.append("   - Tên chỉ Sumitomo có: VPPress, IntervalTime, RecDelay, Decompress2, DecompAfterRec, TempN4, TempN5, TempMoldSet1/2 (thêm nhãn).")
L.append("   - Giá trị đo thực tế (Process) giữ tên cũ (FANUC không có) – chỉ sửa nhãn.")
L.append("   - \"PushItemList\": true → gửi danh sách 88 mã cho MỌI máy dùng mẫu (B-09 đã thử 27/11 13:51 OK).")
L.append("   Chạy lại nhiều lần không sao. */")
L.append("USE MES;")
L.append("GO")
L.append("SET XACT_ABORT ON;")
L.append("BEGIN TRAN;")
L.append("DECLARE @R TABLE (OldName NVARCHAR(100), NewName NVARCHAR(100));")
L.append("INSERT INTO @R VALUES " + ",\n ".join("(" + q(o) + ", " + q(n) + ")" for o, n in ren) + ";")
L.append("DECLARE @m TABLE (MachineId INT PRIMARY KEY);")
L.append("INSERT INTO @m SELECT MachineId FROM dbo.Machine WHERE TemplateCode = N'SUMITOMO-III';")
L.append("-- giá trị hiện tại: đổi tên (tên mới đã có thì bỏ dòng cũ)")
L.append("DELETE p FROM dbo.ParamCurrent p JOIN @m m ON m.MachineId = p.MachineId JOIN @R r ON r.OldName = p.ParamName")
L.append(" WHERE EXISTS (SELECT 1 FROM dbo.ParamCurrent x WHERE x.MachineId = p.MachineId AND x.ParamName = r.NewName);")
L.append("UPDATE p SET ParamName = r.NewName FROM dbo.ParamCurrent p JOIN @m m ON m.MachineId = p.MachineId JOIN @R r ON r.OldName = p.ParamName;")
L.append("PRINT N'ParamCurrent: đổi tên ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';")
L.append("UPDATE p SET ParamName = r.NewName FROM dbo.ParamChange p JOIN @m m ON m.MachineId = p.MachineId JOIN @R r ON r.OldName = p.ParamName;")
L.append("PRINT N'ParamChange: đổi tên ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';")
L.append("-- nhãn: bỏ nhãn Set… (chỉ Sumitomo dùng), thêm nhãn tên mới, sửa nhãn giá trị đo")
L.append("DELETE l FROM dbo.ParamLabel l JOIN @R r ON r.OldName = l.ParamName WHERE r.OldName LIKE N'Set%';")
L.append("PRINT N'ParamLabel: xoá ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn Set….';")
L.append("DECLARE @N TABLE (ParamName NVARCHAR(100), GroupName NVARCHAR(100), Label NVARCHAR(200));")
L.append("INSERT INTO @N VALUES " + ",\n ".join("(" + q(n) + ", " + q(g) + ", " + q(l) + ")" for n, g, l in newlab + proc) + ";")
L.append("UPDATE p SET p.GroupName = n.GroupName, p.Label = n.Label FROM dbo.ParamLabel p JOIN @N n ON n.ParamName = p.ParamName")
L.append(" WHERE p.GroupName <> n.GroupName OR p.Label <> n.Label;")
L.append("PRINT N'ParamLabel: sửa ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn.';")
L.append("INSERT INTO dbo.ParamLabel (ParamName, GroupName, Label, SortOrder)")
L.append("SELECT n.ParamName, n.GroupName, n.Label, 1250 + ROW_NUMBER() OVER (ORDER BY n.ParamName) FROM @N n")
L.append(" WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamLabel p WHERE p.ParamName = n.ParamName);")
L.append("PRINT N'ParamLabel: thêm ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' nhãn.';")
L.append("-- mẫu: Tags mới + gửi danh sách mã cho mọi máy")
L.append("UPDATE dbo.MachineTemplate SET ConfigJson = JSON_MODIFY(JSON_MODIFY(ConfigJson, '$.Tags', JSON_QUERY(" + q(tags_json) + ")), '$.PushItemList', CAST(1 AS BIT))")
L.append(" WHERE Code = N'SUMITOMO-III' AND ISJSON(ConfigJson) = 1 AND (NOT EXISTS (SELECT 1 FROM OPENJSON(ConfigJson, '$.Tags') j WHERE JSON_VALUE(j.[value], '$.Name') = N'HoldPress1')"
     " OR ISNULL(JSON_VALUE(ConfigJson, '$.PushItemList'), '') <> 'true');")
L.append("PRINT N'Mẫu SUMITOMO-III: cập nhật ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';")
L.append("COMMIT;")
L.append("GO")
out = os.path.join(ROOT, 'Database', '48_SumitomoTenFanuc.sql')
with open(out, 'w', encoding='utf-8-sig', newline='\r\n') as f: f.write('\n'.join(L) + '\n')
print('ok', out, len(tags), 'tag,', len(ren), 'doi ten,', len(newlab), 'nhan moi')
