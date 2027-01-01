# KidGuard v3.3.0 — Bảo toàn dữ liệu lịch sử (P0 & P1 Hardened)

> Cập nhật cho đợt vá hoàn thiện `fix/v3.3.0-final-audit` (đối chiếu từ commit `0b0e66f`).
> Không chứa thông tin cá nhân, PIN, token, khóa hoặc dữ liệu gia đình thật.

---

## 1. 6 nguyên nhân gốc gây mất lịch sử ở bản `<= 3.2.7` & 2 lỗ hổng bổ sung đã vá trong Final Audit

| Mã | Nguyên nhân | Trạng thái xử lý |
|---|---|---|
| **RC1** | `setup-actions.ps1` dừng Service trước rồi mới đóng/ép tắt Tray; Tray không flush lịch sử khi thoát. | Đã sửa: `PreInstall` gửi `Global\KidGuardTray_GracefulFlush` **khi Service còn chạy** (chờ tối đa 5s nhận Ack), rồi mới dừng Service và chụp backup. |
| **RC2** | `DailyStatsManager.LoadFromDisk` reset `_weeklyHistory` rỗng khi JSON lỗi -> `FirebaseBridge` ghi đè trắng Cloud. | Đã sửa: cách ly tệp hỏng vào `quarantine/`, nạp backup `.bak`/`.tmp`/kho bền vững, từ chối đẩy map rỗng đè Cloud (`MergeWeeklyHistoryNonDestructively` trả `null`). |
| **RC3** | Quyền NTFS cũ (`Users:RX,W`) làm `File.Move(..., overwrite: true)` của Tray thất bại âm thầm; bản nháp v3.3.0 ban đầu cấp `Users:M` làm trẻ Standard User xóa được lịch sử. | **Đã khắc phục triệt để ở P1-05:** `KidGuard.Tray` gửi ghi lịch sử qua Named Pipe `FirebasePipeOp.PersistProtectedHistory` để **`KidGuard.Service` (`SYSTEM`)** xác thực biên độ, chống hạ thấp bộ đếm trái phép và ghi nguyên tử. Toàn bộ `DataDir`, `history/` và `daily_stats.json*` khóa về **`Users:RX` (chỉ đọc)**; `KidGuard_Backups` khóa chỉ **`SYSTEM + Administrators:F`**. |
| **RC4** | Cắt ngắn cứng `7/14` ngày & `12` ứng dụng, không có kho bền vững. | Đã sửa: tách `DurableDailyHistoryStore` (`C:\ProgramData\KidGuard\history\{familyScope}\{deviceId}\{yyyy-MM-dd}.json`) + Cloud `devices/{deviceId}/dailyStats/{date}` (không cắt 7/14 ngày, không giới hạn 12 app). |
| **RC5** | `setup-actions.ps1` tự sinh `DeviceId` mới khi `local_config.json` lỗi parse. | Đã sửa: không bao giờ tự sinh `DeviceId` mới khi tệp hỏng; chỉ phục hồi từ bản sao lưu **đã xác minh `completed = true` và khớp 100% SHA-256**; nếu không có backup hợp lệ thì dừng an toàn (`exit 11`). |
| **RC6** | Thiếu hydrate từ Cloud trước nhịp đẩy đầu tiên. | Đã sửa: `HydrateFromCloud` chạy trước heartbeat đầu tiên; ghi bền vững hàng đợi offline, chỉ đánh dấu đồng bộ sau khi server xác nhận. |
| **AUDIT-P0-01** | `KidGuard_Setup.iss` bỏ qua Boolean của `Exec`, chỉ kiểm tra `ResultCode = 10` và có nhánh `except` fallback ép tắt tiến trình rồi cài đè không có backup. | **Đã vá:** kiểm tra cả `ExecOk` và `ResultCode <> 0`; xóa hoàn toàn nhánh fallback; tự khôi phục Service/Tray nếu `PreInstall` hủy; hiện thông báo tiếng Việt chuẩn. |
| **AUDIT-P0-02** | Sao lưu trước nâng cấp thiếu danh sách nguồn đối chiếu 100%, thiếu `backup_manifest.json` `completed: true`, tên thư mục trùng khi nâng cấp liên tiếp (`yyyyMMdd_HHmmss`). | **Đã vá:** thư mục `pre_upgrade_yyyyMMdd_HHmmss_fff`, liệt kê nguồn không dùng `SilentlyContinue`, xác minh 100% số lượng + kích thước + SHA-256, loại trừ tuyệt đối credential Firebase/DPAPI, ghi `backup_manifest.json` (`completed: true`) sau khi đọc kiểm chứng lại. |

---

## 2. Cơ chế đồng bộ, chống xung đột & đặt lại bộ đếm hợp lệ

- **Đơn vị lưu trữ:** Mỗi ngày địa phương (`yyyy-MM-dd` kèm `timeZoneId`) là 1 tệp độc lập ghi nguyên tử (`WriteThrough` -> `.tmp` -> đọc kiểm chứng -> `File.Replace` giữ `.bak`) và 1 tài liệu Firestore `dailyStats/{date}`.
- **Chống cộng đôi & chống hạ điểm:** Dùng `revision` tăng đơn điệu và `authoritativeSource`. Đồng bộ lặp lại 100 lần cho kết quả bất biến (`KG-330-18`). Service IPC từ chối mọi yêu cầu hạ thấp `ActiveSeconds` hoặc `BlockedCount` nếu không có cờ đặt lại hợp lệ từ phụ huynh (`isAuthorizedParentReset = true`).
- **Đặt lại bộ đếm hợp lệ từ phụ huynh:** Chỉ tác động phiên/ngày hiện tại, **không bao giờ xóa hay thay đổi lịch sử các ngày trước** (`KG-330-34`), và không dùng phép `MAX` máy móc ghi đè thao tác xóa/tombstone (`deletedAtUtc`) có chủ đích của phụ huynh.
- **Migration idempotent:** `RunIdempotentMigration` có điểm tiếp tục, chạy lại nhiều lần không nhân đôi số giây hay phút thưởng, bảo toàn trường tương lai (`ExtraFields`) khi rollback.
- **Sao lưu tách biệt:** `Sao lưu cấu hình` không bao giờ chạm kho lịch sử; `Sao lưu lịch sử` có xem trước, kiểm tra phạm vi gia đình/máy/ngày và khóa cách ly tuyệt đối giữa hai gia đình.

---

## 3. Khôi phục & Giới hạn minh bạch

- **Dữ liệu đã mất trắng trước khi lên v3.3.0 (không còn trên đĩa, Cloud lẫn sao lưu):** KidGuard không dựng số liệu giả và không gán `0` cho ngày không có nguồn dữ liệu.
- **Hướng dẫn xác minh & phục hồi chi tiết:** Xem `docs/V330_UPGRADE_ROLLBACK.md` (các lệnh `setup-actions.ps1 -Action VerifyBackup / RestoreBackup / PostUpgradeVerify`).
