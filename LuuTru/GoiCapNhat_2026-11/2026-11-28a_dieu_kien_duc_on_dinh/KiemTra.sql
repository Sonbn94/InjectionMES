USE MES;
-- So phien ban dieu kien duc theo khuon + may (sau khi cai se tang cham hon)
SELECT COUNT(*) AS SoPhienBan, MAX(Ts) AS MoiNhat FROM dbo.MoldCondition;
SELECT TOP 5 Value FROM dbo.WebSetting WHERE Name = N'System';
