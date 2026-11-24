/* 31_CheckSheetViews.sql – (24/11/2026) View phẳng cho Grafana / báo cáo ngoài (CHỈ ĐỌC): giải JSON mẫu check sheet thành cột.
   - vw_CsSlotFlat   : mỗi cột đã điền / không áp dụng: mẫu, đối tượng, ngày làm việc, tên cột, giờ hạn, người điền, đúng hạn / bù, xác nhận.
   - vw_CsResultFlat : mỗi ô kết quả: hạng mục, tiêu chuẩn (min / max), ký hiệu / số đo, OK / NG, ghi chú, số ảnh.
   - vw_CsActionFlat : việc cần xử lý: trạng thái, người nhận, thời gian xử lý (giờ).
   Chạy lại nhiều lần không sao. Cấp SELECT cho mes_grafana. */
USE MES;
GO
CREATE OR ALTER VIEW dbo.vw_CsSlotFlat AS
SELECT k.SheetId, s.TemplateId, t.Name AS Template, s.TargetLabel AS Target, s.MachineIdX, s.WorkDate, k.SlotKey, sl.Label AS Slot,
       DATEADD(minute, DATEDIFF(minute, 0, TRY_CAST(sl.Due AS time(0))), CAST(DATEADD(day, CASE WHEN sl.NextDay = 1 THEN 1 ELSE 0 END, CAST(s.WorkDate AS datetime2(0))) AS datetime2(0))) AS DueAt,
       sl.Grace AS GraceMin, k.FilledBy, k.FilledAt, k.IsLate, k.NotApplicable, k.NaReason, k.ConfirmedBy, k.ConfirmedAt,
       CASE WHEN k.NotApplicable = 1 THEN NULL
            WHEN k.IsLate = 0 AND k.FilledAt <= DATEADD(minute, sl.Grace, DATEADD(minute, DATEDIFF(minute, 0, TRY_CAST(sl.Due AS time(0))), CAST(DATEADD(day, CASE WHEN sl.NextDay = 1 THEN 1 ELSE 0 END, CAST(s.WorkDate AS datetime2(0))) AS datetime2(0)))) THEN 1 ELSE 0 END AS OnTime
FROM dbo.CsSlot k
JOIN (SELECT s0.Id, s0.TemplateId, s0.VerId, s0.TargetLabel, s0.WorkDate, CASE WHEN s0.TargetKey LIKE 'M%' THEN s0.TargetId END AS MachineIdX FROM dbo.CsSheet s0) s ON s.Id = k.SheetId
JOIN dbo.CsTemplate t ON t.Id = s.TemplateId
JOIN dbo.CsTemplateVer v ON v.Id = s.VerId
CROSS APPLY OPENJSON(v.Definition, '$.slots') WITH (SlotKey varchar(20) '$.key', Label nvarchar(40) '$.label', Due varchar(5) '$.due', NextDay bit '$.nextDay', Grace int '$.grace') sl
WHERE sl.SlotKey = k.SlotKey;
GO
CREATE OR ALTER VIEW dbo.vw_CsResultFlat AS
SELECT r.Id AS ResultId, r.SheetId, s.TemplateId, t.Name AS Template, s.TargetLabel AS Target, s.WorkDate, r.SlotKey, sl.Label AS Slot, r.ItemKey,
       it.ItemGroup, it.Text AS Item, it.Std AS Standard, it.Unit, it.MinVal, it.MaxVal,
       r.Symbol, r.NumValue, r.TextValue, r.Status, r.Note, r.FilledBy, r.FilledAt,
       (SELECT COUNT(*) FROM dbo.CsPhoto p WHERE p.SheetId = r.SheetId AND p.SlotKey = r.SlotKey AND p.ItemKey = r.ItemKey AND p.Attached = 1) AS Photos
FROM dbo.CsResult r
JOIN dbo.CsSheet s ON s.Id = r.SheetId
JOIN dbo.CsTemplate t ON t.Id = s.TemplateId
JOIN dbo.CsTemplateVer v ON v.Id = s.VerId
OUTER APPLY (SELECT x.Label FROM OPENJSON(v.Definition, '$.slots') WITH (SlotKey varchar(20) '$.key', Label nvarchar(40) '$.label') x WHERE x.SlotKey = r.SlotKey) sl
OUTER APPLY (SELECT y.ItemGroup, y.Text, y.Std, y.Unit, y.MinVal, y.MaxVal FROM OPENJSON(v.Definition, '$.items')
             WITH (ItemKey varchar(20) '$.key', ItemGroup nvarchar(60) '$.group', Text nvarchar(300) '$.text', Std nvarchar(300) '$.std', Unit nvarchar(12) '$.unit', MinVal float '$.min', MaxVal float '$.max') y WHERE y.ItemKey = r.ItemKey) it;
GO
CREATE OR ALTER VIEW dbo.vw_CsActionFlat AS
SELECT a.Id, a.CreatedAt, a.CreatedBy, t.Name AS Template, a.TargetLabel AS Target, a.MachineId, a.Title, a.Detail, a.Status, a.AssignedTo, a.StartedAt, a.DoneAt, a.DoneBy, a.DoneNote,
       CAST(DATEDIFF(minute, a.CreatedAt, ISNULL(a.DoneAt, SYSDATETIME())) / 60.0 AS decimal(9,1)) AS HoursOpen,
       CASE WHEN a.PhotoBefore IS NULL THEN 0 ELSE 1 END AS HasPhotoBefore, CASE WHEN a.PhotoAfter IS NULL THEN 0 ELSE 1 END AS HasPhotoAfter
FROM dbo.CsAction a JOIN dbo.CsTemplate t ON t.Id = a.TemplateId;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_CsSlotFlat TO mes_grafana;
    GRANT SELECT ON dbo.vw_CsResultFlat TO mes_grafana;
    GRANT SELECT ON dbo.vw_CsActionFlat TO mes_grafana;
END
GO
PRINT N'31_CheckSheetViews: xong';
GO
