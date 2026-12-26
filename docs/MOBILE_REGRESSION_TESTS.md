# Báo cáo Kiểm thử & Hồi quy KidGuard Parent (Android)

Tài liệu ghi nhận kết quả phân tích tĩnh và unit test thực tế sau khi hoàn tất tối ưu hiệu năng, thu gọn điều hướng 3 tab và phân tầng thông báo cho `mobile-app/`.

---

## 1. Kết quả chạy kiểm thử thực tế

| Công cụ / Lệnh | Phạm vi | Kết quả | Ghi chú |
| :--- | :--- | :--- | :--- |
| `flutter analyze` | Toàn bộ `mobile-app/` | **PASS (0 issues, 5.5s)** | Không còn warning hay error |
| `flutter test` | Toàn bộ `mobile-app/test/` (9 tệp) | **PASS 69/69 (100%)** | 62 test cũ giữ nguyên + 7 test hồi quy mới trong `performance_and_ux_regression_test.dart` |
| `flutter build apk --release --split-per-abi --dart-define=KIDGUARD_PUBLIC_BUILD=true` | Build 3 bản APK theo ABI | **PASS (158.0s)** | Sinh đủ `arm64`, `armv7`, `x86_64` với R8 minify + resource shrink |
| `flutter build apk --release --dart-define=KIDGUARD_PUBLIC_BUILD=true` | Build Universal fallback | **PASS (91.4s)** | Sinh `KidGuard-Parent-Public.apk` (73.38 MB) |

---

## 2. Phạm vi bao phủ hồi quy (Automated Tests)

Các nhóm kiểm thử đang chạy tự động trong `mobile-app/test/`:
1. **Điều hướng 3 Tab & định tuyến FCM (`performance_and_ux_regression_test.dart`):**
   - Ánh xạ đúng `TIME_LIMIT`, `EXTRA_TIME_REQUEST`, `APPROVAL_REQUEST`, `AGREEMENT_REQUEST`, `CURFEW_SHUTDOWN`, `WEEKLY_DIGEST` về Tab 0 (`Trang chủ`).
   - Ánh xạ `BLOCKED_WEB`, `TAMPER_ALERT` về Tab 1 (`Quy định` + mở `BlockedLogsPage`).
   - Kiểm tra phân tầng ưu tiên (`isHighPriorityNotification`) và loại bỏ thông báo đồng bộ nền (`isRoutineSyncNotification`).
2. **Chọn APK OTA theo ABI (`performance_and_ux_regression_test.dart`):**
   - Khớp đúng `arm64-v8a` → `-arm64.apk`, `armeabi-v7a` → `-armv7.apk`, `x86_64` → `-x86_64.apk`, và fallback Universal khi không có tệp ABI riêng.
   - Hỗ trợ cả bản Public (`KidGuard-Parent-Public*`) và bản nội bộ (`KidGuard-Parent*`).
3. **Tương thích ngược & tính năng cốt lõi (`v22_core_test.dart`, `v30_cloud_test.dart`, `v31_features_test.dart`, `auth_error_and_mode_test.dart`, `agreement_mode_test.dart`, `agreement_approval_card_test.dart`, `shutdown_registry_test.dart`):**
   - Chế độ `cloud_shared` / `self_hosted` và lưu/khôi phục cấu hình.
   - PIN phụ huynh, khóa TOTP RFC 6238, `ShutdownRegistry` qua restart, và cờ thử nghiệm giữ nguyên `false`.

---

## 3. Các hạng mục cần kiểm thử thêm trên thiết bị thật
1. Quét mã QR ghép đôi bằng camera (`mobile_scanner`) sau khi bật R8 minify (`isMinifyEnabled = true`).
2. Xác thực sinh trắc học (`local_auth`) và mở khóa bằng PIN khi chuyển từ nền lên foreground.
3. Chuyển trạng thái nền/tiền cảnh (Background ↔ Foreground) và mất mạng ↔ có mạng trên thiết bị Android thực tế để xác nhận `WidgetsBindingObserver` tạm dừng/khởi động lại bộ đếm mượt mà.
4. Nhận thông báo FCM ở trạng thái app bị đóng hoàn toàn và chạm thông báo để mở thẳng `BlockedLogsPage` / `DeviceDetailScreen`.
