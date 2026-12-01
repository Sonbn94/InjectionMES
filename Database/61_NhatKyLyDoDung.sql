USE MES;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.DowntimeReasonLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DowntimeReasonLog (
      Id          bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_DowntimeReasonLog PRIMARY KEY,
      Ts          datetime2(0)  NOT NULL CONSTRAINT DF_DowntimeReasonLog_Ts DEFAULT (SYSDATETIME()),
      UserName    nvarchar(100) NOT NULL,
      Source      varchar(10)   NOT NULL,
      MachineId   int           NOT NULL,
      StartTime   datetime2(0)  NOT NULL,
      EndTime     datetime2(0)  NULL,
      StopSec     int           NULL,
      Events      int           NOT NULL,
      OldReason   varchar(10)   NULL,
      OldMixed    bit           NOT NULL CONSTRAINT DF_DowntimeReasonLog_Mixed DEFAULT (0),
      NewReason   varchar(10)   NOT NULL,
      Note        nvarchar(400) NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.DowntimeReasonLog') AND name = N'IX_DowntimeReasonLog_Ts')
BEGIN
    CREATE INDEX IX_DowntimeReasonLog_Ts ON dbo.DowntimeReasonLog (Ts DESC) INCLUDE (MachineId, Source);
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT ON dbo.DowntimeReasonLog TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.DowntimeReasonLog TO mes_grafana;
GO
