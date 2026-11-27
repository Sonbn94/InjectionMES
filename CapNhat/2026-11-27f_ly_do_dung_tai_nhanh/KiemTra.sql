-- Kiểm tra gói 2026-11-27f (không có thay đổi database): thời gian các truy vấn Lý do dừng sau khi mở trang vài lần
USE MES;
SELECT GETDATE() AS ThoiGian;
SELECT TOP 5 qs.execution_count AS SoLan, qs.total_elapsed_time / qs.execution_count / 1000 AS TB_ms, qs.max_elapsed_time / 1000 AS Max_ms,
       LEFT(SUBSTRING(st.text, (qs.statement_start_offset / 2) + 1, 120), 120) AS TruyVan
FROM sys.dm_exec_query_stats qs CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
WHERE st.text LIKE '%PARTITION BY MachineId, Grp%' AND st.text NOT LIKE '%dm_exec_query_stats%' AND st.text NOT LIKE '%#old%' AND st.text NOT LIKE '%#new%'
ORDER BY qs.last_execution_time DESC;
