-- Kiểm tra gói 2026-11-27m
﻿USE MES;
﻿SELECT COUNT(*) AS SoBaoLoi FROM dbo.BugReport;
﻿SELECT name FROM sys.tables WHERE name = N'BugReport';
