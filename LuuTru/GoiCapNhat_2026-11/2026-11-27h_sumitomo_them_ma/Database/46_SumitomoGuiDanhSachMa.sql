/* 46_SumitomoGuiDanhSachMa.sql - (27/11/2026) Gửi danh sách mã cột xuống máy Sumitomo (Collector gói 2026-11-27h).
   - Mẫu SUMITOMO-III: "ItemList" = 88 mã muốn máy gửi mỗi shot (16 mã cũ giữ thứ tự + 22 đo thực tế + 50 cài đặt – đề xuất Sumitomo_ConfigJson_v2.json).
     Ô 0 (C300) máy giữ cố định; tối đa 96 mã. Sửa danh sách: web → Danh mục → Mẫu cấu hình máy → SUMITOMO-III.
   - "PushItemList": ["B-09"] = chỉ máy B-09 được gửi (thử trước). B-09 chạy đúng → sửa thành ["B-09","B-10",…] hoặc true (mọi máy) trên web.
   - Collector chỉ gửi khi danh sách trên máy khác ItemList; gửi 1 lần, lỗi thì 60 phút sau thử lại. Không bao giờ gửi điều kiện ép.
   Chạy lại nhiều lần không sao (ItemList đã có thì giữ – có thể anh đã sửa). */
USE MES;
GO
UPDATE dbo.MachineTemplate SET ConfigJson = JSON_MODIFY(ConfigJson, '$.ItemList', JSON_QUERY(N'["T300", "T301", "T302", "T307", "T306", "S303", "S304", "S302", "S301", "P300", "H306", "H305", "H304", "H302", "H301", "H307", "H303", "H308", "H309", "H310", "H311", "P303", "P305", "P306", "P220", "S305", "S306", "S365", "N306", "N307", "T303", "T304", "T274", "T340", "T350", "T360", "T333", "T320", "V0", "V1", "V2", "V3", "V4", "S0", "S1", "S2", "S3", "S4", "P10", "P0", "P1", "P2", "P3", "P4", "T1", "T2", "T3", "T4", "V5", "T39", "T40", "T0", "T32", "T31", "S6", "S7", "S8", "S9", "P6", "P7", "P8", "P9", "N6", "N7", "N8", "N9", "S5", "S10", "S110", "H1", "H2", "H3", "H4", "H5", "H6", "H7", "H8", "H9"]'))
WHERE Code = N'SUMITOMO-III' AND ISJSON(ConfigJson) = 1 AND JSON_QUERY(ConfigJson, '$.ItemList') IS NULL;
PRINT N'Mẫu SUMITOMO-III: thêm ItemList ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';
GO
UPDATE dbo.MachineTemplate SET ConfigJson = JSON_MODIFY(ConfigJson, '$.PushItemList', JSON_QUERY(N'["B-09"]'))
WHERE Code = N'SUMITOMO-III' AND ISJSON(ConfigJson) = 1 AND JSON_QUERY(ConfigJson, '$.PushItemList') IS NULL AND JSON_VALUE(ConfigJson, '$.PushItemList') IS NULL;
PRINT N'Mẫu SUMITOMO-III: PushItemList = ["B-09"] ' + CAST(@@ROWCOUNT AS NVARCHAR(10)) + N' dòng.';
GO
