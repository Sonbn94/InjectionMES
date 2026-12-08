USE MES;
GO
SET NOCOUNT ON;
SELECT Code, Protocol,
       JSON_VALUE(ConfigJson, '$.PollIntervalMs') AS PollIntervalMs,
       JSON_VALUE(ConfigJson, '$.InjectInput')    AS InjectInput,
       JSON_VALUE(ConfigJson, '$.HoldPressInput') AS HoldPressInput,
       JSON_VALUE(ConfigJson, '$.ChargeInput')    AS ChargeInput,
       JSON_VALUE(ConfigJson, '$.MoldOpenInput')  AS MoldOpenInput,
       JSON_VALUE(ConfigJson, '$.RunInput')       AS RunInput_PhaiNull
FROM dbo.MachineTemplate
WHERE Code = N'MOXA-E2210';

SELECT ParamName, GroupName, Label FROM dbo.ParamLabel WHERE ParamName = N'HoldTime_s';
GO
