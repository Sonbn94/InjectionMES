# Kế hoạch 005
1. SQL `Database\32_GiamSatTruyenThong.sql` (CommStat, SysStat, 3 view, quyền mes_app / mes_grafana).
2. Collector: `MachineRunner` đo bằng Stopwatch, gộp theo phút, `Db.EnqueueComm`.
3. MesWeb `CommMonitor.cs`: ping, lấy mẫu máy chủ, API `/api/comm/*` (Engineer), 3 detector thông báo, dọn > 45 ngày.
4. UI `pageComm` + CSS; Grafana `06-truyen-thong.json`.
5. Tài liệu: hướng dẫn mục 12, TINH_NANG, LICH_SU, TIEP_TUC. Gói `CapNhat\2026-11-25b_giam_sat_truyen_thong`.
