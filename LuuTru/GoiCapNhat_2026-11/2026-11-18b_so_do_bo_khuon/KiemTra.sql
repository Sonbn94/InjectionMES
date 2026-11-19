SET NOCOUNT ON;
SELECT CASE WHEN OBJECT_ID(N'dbo.vw_FloorCell') IS NULL THEN N'vw_FloorCell: đã xóa' ELSE N'vw_FloorCell: CÒN' END AS KiemTra;
SELECT MachineCode AS May, Pos, Txt AS TrangThai FROM dbo.vw_FloorStatus WHERE Kind <> 9 ORDER BY Pos;
