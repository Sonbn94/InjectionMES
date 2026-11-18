/* 15_LucDay_DaoNguoc.sql – (18/11/2026) sửa công thức Lực đẩy MAX (D3068 / D3070) trong ConfigJson các máy FANUC.
   Máy lưu PHẦN CÒN LẠI: raw = (100 − %) × 65536 / 100  =>  % = 100 − raw × 100 / 65536
   (xác minh máy 192.168.10.11: màn hình 11 % = 58326, 10 % = 58982).
   Gói 14 bản đầu ghi "Scale": 0.00152587890625 không có Offset (ra 89 % thay vì 11 %).
   Script thay tag EjectForceMax / EjectForceMax2 CHƯA có "Offset" bằng định nghĩa đúng. Chạy lại nhiều lần không sao. */
USE MES;
GO
SET NOCOUNT ON;
DECLARE @t1 nvarchar(400) = N'{ "Name": "EjectForceMax", "Source": "Pmc", "Area": "D", "Address": 3068, "DataType": "UWord", "Scale": -0.00152587890625, "Offset": 100, "Round": 0, "Kind": "Setpoint" }';
DECLARE @t2 nvarchar(400) = N'{ "Name": "EjectForceMax2", "Source": "Pmc", "Area": "D", "Address": 3070, "DataType": "UWord", "Scale": -0.00152587890625, "Offset": 100, "Round": 0, "Kind": "Setpoint" }';
DECLARE @log TABLE (Code nvarchar(20), SoTagSua int);
DECLARE @id int, @code nvarchar(20), @cfg nvarchar(max), @k nvarchar(10), @name nvarchar(64), @n int;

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
        SELECT TOP (1) @k = [key], @name = JSON_VALUE(value, '$.Name') FROM OPENJSON(@cfg, '$.Tags')
        WHERE JSON_VALUE(value, '$.Name') IN (N'EjectForceMax', N'EjectForceMax2') AND JSON_VALUE(value, '$.Offset') IS NULL;
        IF @k IS NULL BREAK;
        SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @k + ']', JSON_QUERY(CASE WHEN @name = N'EjectForceMax' THEN @t1 ELSE @t2 END));
        SET @n += 1;
    END
    IF @n > 0 UPDATE dbo.Machine SET ConfigJson = @cfg WHERE MachineId = @id;
    INSERT @log VALUES (@code, @n);
    FETCH NEXT FROM c INTO @id, @code, @cfg;
END
CLOSE c; DEALLOCATE c;

DECLARE @tong int = (SELECT SUM(SoTagSua) FROM @log);
PRINT N'15_LucDay_DaoNguoc: đã sửa ' + CAST(ISNULL(@tong, 0) AS nvarchar(10)) + N' tag lực đẩy';
SELECT Code AS May, SoTagSua FROM @log ORDER BY Code;
GO
