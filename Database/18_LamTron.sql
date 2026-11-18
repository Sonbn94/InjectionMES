/* 18_LamTron.sql – (18/11/2026) Làm tròn số nguyên: lực đẩy MAX % (EjectForceMax / EjectForceMax2).
   Anh Sơn: áp suất và giá trị % chỉ có số nguyên. Áp suất: collector mới tự làm tròn (tag áp suất, không cần sửa ConfigJson).
   Lực đẩy %: thêm "Round": 0 vào tag (collector cũ bỏ qua khóa này – cài trước hay sau collector mới đều được).
   Chạy lại nhiều lần không sao. */
USE MES;
GO
SET NOCOUNT ON;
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
        WHERE JSON_VALUE(value, '$.Name') IN (N'EjectForceMax', N'EjectForceMax2') AND JSON_VALUE(value, '$.Round') IS NULL;
        IF @k IS NULL BREAK;
        SET @cfg = JSON_MODIFY(@cfg, '$.Tags[' + @k + '].Round', 0);
        SET @n += 1;
    END
    IF @n > 0 UPDATE dbo.Machine SET ConfigJson = @cfg WHERE MachineId = @id;
    INSERT @log VALUES (@code, @n);
    FETCH NEXT FROM c INTO @id, @code, @cfg;
END
CLOSE c; DEALLOCATE c;

DECLARE @tong int = (SELECT SUM(SoTagSua) FROM @log);
PRINT N'18_LamTron: đã thêm "Round": 0 cho ' + CAST(ISNULL(@tong, 0) AS nvarchar(10)) + N' tag lực đẩy';
SELECT Code AS May, SoTagSua FROM @log ORDER BY Code;
GO
