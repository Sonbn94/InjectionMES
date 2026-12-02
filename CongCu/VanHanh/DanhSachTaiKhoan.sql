/* =====================================================================
   InjectionMES – DanhSachTaiKhoan.sql
   CHÚ Ý: Kết quả truy vấn CHỈ ghi vào RiengTu\NHAN_SU.md, KHÔNG commit!
   (CHỈ SELECT – KHÔNG lấy PasswordHash / Salt / Iterations)
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

SELECT UserName,
       FullName,
       Role,
       Active,
       VpnAccess,
       CONVERT(varchar(16), LastLogin, 120) AS LastLogin,
       CONVERT(varchar(10), CreatedAt, 120) AS CreatedAt
FROM dbo.AppUser
ORDER BY Role, FullName;
GO
