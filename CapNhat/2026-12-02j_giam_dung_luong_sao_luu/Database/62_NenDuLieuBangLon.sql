/* =====================================================================
   InjectionMES – 62_NenDuLieuBangLon.sql   (02/12/2026)
   Nén dữ liệu PAGE cho các bảng lớn nhằm giảm ~27% dung lượng DB và file .bak
   (theo sp_estimate_data_compression_savings 02/12/2026:
    Shot -16%, Sample -30%, CommStat -51%; kèm SysStat).
   Lưu ý:
     - SQL Server Express >= 2016 SP1 hỗ trợ DATA_COMPRESSION.
     - Lệnh REBUILD chạy offline, khóa bảng vài giây (Collector sẽ tự chờ);
       nên chạy ngoài giờ đổi ca.
     - Script idempotent (chạy lại nhiều lần không lỗi; bảng đã nén PAGE hết sẽ bỏ qua).
     - Không tạo object mới -> không cần cấp GRANT cho mes_app / mes_grafana.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

DECLARE @Tables TABLE (Seq int IDENTITY(1,1) NOT NULL, Name sysname NOT NULL);
INSERT INTO @Tables (Name) VALUES (N'Shot'), (N'Sample'), (N'CommStat'), (N'SysStat');

DECLARE @i int = 1,
        @max int = (SELECT COUNT(*) FROM @Tables),
        @tbl sysname,
        @objId int,
        @sql nvarchar(500),
        @mbBefore decimal(12,2),
        @mbAfter decimal(12,2);

WHILE @i <= @max
BEGIN
    SELECT @tbl = Name FROM @Tables WHERE Seq = @i;
    SET @objId = OBJECT_ID(N'dbo.' + QUOTENAME(@tbl), N'U');

    IF @objId IS NULL
    BEGIN
        PRINT N'dbo.' + @tbl + N': không tồn tại bảng, bỏ qua.';
    END
    ELSE IF NOT EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = @objId AND data_compression_desc <> N'PAGE')
    BEGIN
        PRINT N'dbo.' + @tbl + N': đã nén, bỏ qua.';
    END
    ELSE
    BEGIN
        SELECT @mbBefore = CAST(ISNULL(SUM(au.used_pages), 0) * 8.0 / 1024.0 AS decimal(12,2))
        FROM sys.partitions p
        INNER JOIN sys.allocation_units au
            ON (au.type IN (1, 3) AND au.container_id = p.hobt_id)
            OR (au.type = 2 AND au.container_id = p.partition_id)
        WHERE p.object_id = @objId;

        IF EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = @objId AND index_id = 0)
        BEGIN
            SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@tbl) + N' REBUILD WITH (DATA_COMPRESSION = PAGE);';
            EXEC sys.sp_executesql @sql;
        END

        IF EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = @objId AND index_id >= 1)
        BEGIN
            SET @sql = N'ALTER INDEX ALL ON dbo.' + QUOTENAME(@tbl) + N' REBUILD WITH (DATA_COMPRESSION = PAGE);';
            EXEC sys.sp_executesql @sql;
        END

        SELECT @mbAfter = CAST(ISNULL(SUM(au.used_pages), 0) * 8.0 / 1024.0 AS decimal(12,2))
        FROM sys.partitions p
        INNER JOIN sys.allocation_units au
            ON (au.type IN (1, 3) AND au.container_id = p.hobt_id)
            OR (au.type = 2 AND au.container_id = p.partition_id)
        WHERE p.object_id = @objId;

        PRINT N'dbo.' + @tbl + N': đã nén PAGE (' + CAST(@mbBefore AS nvarchar(20)) + N' MB -> ' + CAST(@mbAfter AS nvarchar(20)) + N' MB).';
    END

    SET @i += 1;
END
GO
