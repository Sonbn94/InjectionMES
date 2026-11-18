/* 16_T66_DungTruocPhun.sql – (18/11/2026) sửa hệ số "Dừng trước phun" T66 (tag InjDelay): ×0.008 -> ×0.001.
   T66 lưu ms (xác minh máy 192.168.10.11: raw 1000 = màn hình 1.000 s). Gói 14 bản đầu ghi Scale 0.008 (ra 8.00 s – sai).
   Thay tag InjDelay ở T66 có Scale 0.008 bằng định nghĩa đúng. Chạy lại nhiều lần không sao. */
USE MES;
GO
SET NOCOUNT ON;
DECLARE @t nvarchar(400) = N'{ "Name": "InjDelay", "Source": "Pmc", "Area": "T", "Address": 66, "DataType": "Word", "Scale": 0.001, "Kind": "Setpoint" }';
DECLARE @log TABLE (Code nvarchar(20), SoTagSua int);
DECLARE @id int, @code nvarchar(20), @cfg nvarchar(max), @k nvarchar(10), @n int;

DECLARE c CURSOR LOCAL FAST_FORWARD FOR
    SELECT MachineId, Code, ConfigJson FROM dbo.Machine
    WHERE Protocol = 'Focas' AND ConfigJson IS NOT NULL AND ISJSON(ConfigJson) = 1;
OPEN c;
FETCH NEXT FROM c INTO @id, @code, @cfg;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @n = 0;
    WHILE 1 = 1
    BEGIN
        SET @k = NULL;
        SELECT TOP (1) @k = [key] FROM OPENJSON(@cfg, '$.Tags')
        WHERE JSON_VALUE(value, '$.Name') = N'InjDelay' AND JSON_VALUE(value, '$.Area') = N'T'
          AND JSON_VALUE(value, '$.Address') = N'66' AND JSON_VALUE(value, '$.Scale') = N'0.008';
        IF @k IS NULL BREAK;
        SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @k + ']', JSON_QUERY(@t));
        SET @n += 1;
    END
    IF @n > 0 UPDATE dbo.Machine SET ConfigJson = @cfg WHERE MachineId = @id;
    INSERT @log VALUES (@code, @n);
    FETCH NEXT FROM c INTO @id, @code, @cfg;
END
CLOSE c; DEALLOCATE c;

DECLARE @tong int = (SELECT SUM(SoTagSua) FROM @log);
PRINT N'16_T66_DungTruocPhun: đã sửa ' + CAST(ISNULL(@tong, 0) AS nvarchar(10)) + N' máy';
SELECT Code AS May, SoTagSua FROM @log ORDER BY Code;
GO
