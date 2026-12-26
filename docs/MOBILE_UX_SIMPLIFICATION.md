# Báo cáo Đơn giản hóa Giao diện & Thông báo KidGuard Parent (Android)

Tài liệu này mô tả các thay đổi kiến trúc giao diện (Phase 4) và đơn giản hóa thông báo (Phase 5) trên ứng dụng **KidGuard Parent Android** (`mobile-app/`) nhằm giúp phụ huynh Việt Nam phổ thông thao tác nhanh, rõ ràng, không bị ngợp bởi các thông số kỹ thuật.

---

## 1. Tái cấu trúc điều hướng: Từ 4 Tab xuống 3 Tab chính

### Trước khi tối ưu (4 Tab)
1. **Tổng quan** (`DevicesScreen`)
2. **Lịch sử** (`BlockedLogsScreen`)
3. **Quy tắc** (`RulesScreen`)
4. **Cài đặt** (`SettingsScreen`)

### Sau khi tối ưu (3 Tab) — `HomeShell` (`lib/screens/home_shell.dart`)
1. **Trang chủ** (`DevicesScreen`):
   - Tập trung theo dõi thiết bị đang chọn, trạng thái Trực tuyến / Ngoại tuyến, thời gian đồng bộ gần nhất, thời gian giải trí còn lại / đang nghỉ, chế độ bảo vệ hiện tại.
   - Các nút thao tác nhanh ngay trên thẻ máy: Thêm giờ (`+5/+15/+30/+60 phút`), Nhắn tin, Khóa / Mở khóa máy, Tắt máy, Chế độ Mùa thi / Học tập, Mã truy cập 1 lần (TOTP).
   - Tự động ẩn các khối trống và bỏ hoàn toàn thẻ đếm dư thừa gọi lại `watchBlockedLogs` ở `_HeroBanner`.
2. **Quy định** (`RulesScreen`):
   - Gom toàn bộ quy định kiểm soát gia đình: Chặn nhanh dịch vụ, Từ khóa lọc web, Ngoại lệ, Ứng dụng & Học tập, Lịch biểu, Chế độ Thỏa thuận gia đình.
   - Bổ sung thẻ **Lịch sử chặn & Cảnh báo bảo mật** ngay đầu trang và nút biểu tượng khiên trên AppBar để mở trang độc lập `BlockedLogsPage` (đầy đủ bộ lọc và dọn dẹp lịch sử).
3. **Cài đặt** (`SettingsScreen`):
   - Giữ gọn các mục thiết yếu với ngôn ngữ tiếng Việt thuần: Tài khoản gia đình, Bảo mật (PIN & Sinh trắc học), Hạn mức & Sao lưu, Cập nhật & Giới thiệu.
   - **Ẩn toàn bộ chi tiết kỹ thuật** (Chế độ Cloud / Tự chủ Firebase riêng kèm `projectId`, chuyển đổi JSON/Cloud, chẩn đoán token FCM và nút đồng bộ lại FCM) vào mục thu gọn mặc định **"Cài đặt nâng cao & Chẩn đoán kỹ thuật"**.

---

## 2. Đơn giản hóa & Phân tầng Thông báo Đẩy (`FcmService`)

Trong `lib/services/fcm_service.dart`:
- **Loại bỏ thông báo nhiễu nền:** Tự động bỏ qua các thông báo đồng bộ kỹ thuật định kỳ (`SYNC_OK`, `HEARTBEAT`, `BACKGROUND_SYNC`, `CONFIG_SYNCED`) khi ở foreground (`isRoutineSyncNotification`).
- **Ưu tiên cảnh báo quan trọng (`isHighPriorityNotification`):** Các loại `APPROVAL_REQUEST`, `EXTRA_TIME_REQUEST`, `AGREEMENT_REQUEST`, `TAMPER_ALERT`, `TIME_LIMIT`, `CURFEW_SHUTDOWN` giữ mức ưu tiên tối đa (`Importance.max`, `Priority.max`, âm thanh + rung).
- **Gom nhóm cảnh báo lặp lại:** Các thông báo `BLOCKED_WEB` liên tiếp dùng chung ID (`2001`) và `groupKey: 'kidguard_blocked_web_group'`, mức `Importance.defaultImportance` để không làm tràn thanh thông báo.
- **Điều hướng chính xác theo 3 Tab:**
  - Chạm `TIME_LIMIT`, `EXTRA_TIME_REQUEST`, `APPROVAL_REQUEST`, `AGREEMENT_REQUEST`, `CURFEW_SHUTDOWN`, `WEEKLY_DIGEST` → mở Tab **Trang chủ** (`0`) (kèm mở `DeviceDetailScreen` nếu có `deviceId`).
  - Chạm `BLOCKED_WEB` hoặc `TAMPER_ALERT` → chuyển Tab **Quy định** (`1`) và tự động đẩy thẳng màn hình `BlockedLogsPage` (`requestedOpenBlockedLogs`) kèm bộ lọc tương ứng.

---

## 3. Tương thích ngược
- Giữ nguyên toàn bộ `com.kidguard.parent`, chữ ký phát hành, tài khoản đăng nhập, liên kết thiết bị, mã PIN, khóa TOTP và toàn bộ dữ liệu Firestore hiện có.
- Không xóa bỏ tính năng kỹ thuật (Cloud/Self-hosted, JSON import/export, chẩn đoán FCM), chỉ đưa vào lớp **Cài đặt nâng cao** để phụ huynh có kinh nghiệm vẫn truy cập được khi cần.
