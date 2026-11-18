SET NOCOUNT ON;
SELECT MachineCode AS May, MoldCode AS MaKhuon, MoldModel AS Model, MoldItem AS Item, MoldNo AS SoKhuon,
       CONVERT(varchar(16), ItemStart, 120) AS ItemTu, ItemShots AS ShotItem, ShiftShots AS ShotCa
FROM dbo.vw_MachineOverview ORDER BY SortOrder, MachineCode;
SELECT COUNT(*) AS SoKhuon, SUM(CASE WHEN Model IS NULL OR Item IS NULL OR MoldNo IS NULL THEN 1 ELSE 0 END) AS ChuaKhaiBaoModelItem FROM dbo.Mold;
