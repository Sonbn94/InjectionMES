/* 17_T66_0_1s.sql – (18/11/2026) "Dừng trước phun" T66 (tag InjDelay): hệ số đúng ×0.0001 (đơn vị 0.1 ms).
   Anh Sơn xác nhận: raw 1000 = 0.1 s trên màn hình máy. Các bản trước: ×0.008 (gói 14 đầu, ra 8 s), ×0.001 (gói j, ra 1 s) – đều sai.
   Thay tag InjDelay ở T66 có Scale 0.008 hoặc 0.001 bằng định nghĩa đúng. Chạy lại nhiều lần không sao. */
USE MES;
GO
SET NOCOUNT ON;
DECLARE @t nvarchar(400) = N'{ "Name": "InjDelay", "Source": "Pmc", "Area": "T", "Address": 66, "DataType": "Word", "Scale": 0.0001, "Kind": "Setpoint" }';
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
          AND JSON_VALUE(value, '$.Address') = N'66' AND JSON_VALUE(value, '$.Scale') IN (N'0.008', N'0.001');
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
PRINT N'17_T66_0_1s: đã sửa ' + CAST(ISNULL(@tong, 0) AS nvarchar(10)) + N' máy';
SELECT Code AS May, SoTagSua FROM @log ORDER BY Code;
GO
