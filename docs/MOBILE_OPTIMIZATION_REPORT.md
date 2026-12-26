# Báo cáo Tối ưu Hiệu năng & Dung lượng KidGuard Parent (Android)

Tài liệu tổng hợp kết quả thực thi 6 giai đoạn tối ưu cho ứng dụng **KidGuard Parent Android** (`mobile-app/`, package `com.kidguard.parent`) mà không tạo ứng dụng Lite riêng và không phá vỡ tương thích ngược.

---

## 1. Các tệp đã kiểm tra & chỉnh sửa

### Dependencies & Theme / UI nội bộ
- `mobile-app/pubspec.yaml`: Gỡ bỏ 3 gói không cần thiết (`cupertino_icons`, `google_fonts`, `shimmer`), giữ nguyên `mobile_scanner` cho tính năng quét mã QR ghép đôi.
- `mobile-app/lib/theme/app_theme.dart`: Thay `GoogleFonts.beVietnamProTextTheme` bằng `baseTextTheme.apply(...)` sử dụng font hệ thống Android.
- `mobile-app/lib/widgets/pro_ui_widgets.dart`: Thay `Shimmer.fromColors` bằng `_LightweightPulse` (`FadeTransition` thuần Flutter, 0 dependency ngoài).

### Android Gradle, R8 & Cập nhật OTA theo kiến trúc CPU (ABI)
- `mobile-app/android/app/proguard-rules.pro`: Bổ sung quy tắc giữ lớp Flutter, `com.kidguard.parent` và `-dontwarn` cho MLKit, GMS, Firebase, Play Core.
- `mobile-app/android/app/build.gradle.kts`: Bật `isMinifyEnabled = true`, `isShrinkResources = true` và `proguardFiles(...)` cho bản `release` (giữ nguyên cấu hình ký `key.properties`).
- `mobile-app/android/app/src/main/kotlin/com/kidguard/parent/MainActivity.kt`: Thêm kênh `getSupportedAbis` trả về `Build.SUPPORTED_ABIS.toList()`.
- `mobile-app/lib/services/update_check_service.dart`: Bổ sung `resolveSupportedAbis()`, `abiAssetSuffixFor()`, và `selectApkAsset(..., preferredAbis: ...)` ưu tiên `KidGuard-Parent-Public-{arm64|armv7|x86_64}.apk` (hoặc `KidGuard-Parent-{abi}.apk`) và fallback về bản Universal khi thiếu tệp theo ABI.

### Vòng đời (Lifecycle), Streams & Phân trang Firestore
- `mobile-app/lib/services/firestore_service.dart`: Giảm `limit` mặc định của `watchBlockedLogs` & `refreshBlockedLogs` từ `100` xuống `20`; bổ sung `.limit(500)` cho `deleteOldBlockedLogs` và `deleteFilteredBlockedLogs`.
- `mobile-app/lib/screens/devices_screen.dart`: Gắn `WidgetsBindingObserver` tạm dừng `_uiTickTimer` khi app xuống nền; cache `_configStream` & `_devicesStream` trong State (chỉ rebind khi `appGenerationNotifier` đổi); xóa `watchBlockedLogs(limit: 100)` dư thừa ở `_HeroBanner`.
- `mobile-app/lib/screens/blocked_logs_screen.dart`: Cache `_logsStream` và phân trang 20 bản ghi (`_pageSize = 20`, `_loadMoreLogs()`, nút `"Tải thêm 20 mục cũ hơn"`), đồng thời bọc `BlockedLogsPage` độc lập cho luồng điều hướng 3 tab.
- `mobile-app/lib/screens/device_detail_screen.dart`: Gắn `WidgetsBindingObserver` tạm dừng `_uiTickTimer` khi vào nền.
- `mobile-app/lib/screens/settings_screen.dart`: Gắn `WidgetsBindingObserver` tạm dừng `_totpTickTimer` khi vào nền và giảm tần suất làm mới TOTP từ `1s` xuống `5s` chỉ khi đang mở sheet `'security'`.

---

## 2. Gói đã gỡ bỏ & lý do
| Gói | Lý do gỡ bỏ | Thay thế |
| :--- | :--- | :--- |
| `cupertino_icons` | Ứng dụng sử dụng Material 3 Icons (`Icons.*`), không dùng icon iOS | Không cần thay thế |
| `google_fonts` | Tải/đóng gói font ngoài không cần thiết cho màn hình điều khiển | `TextTheme.apply()` dùng font hệ thống |
| `shimmer` | Hiệu ứng khung chờ đơn giản có thể tự dựng nhẹ bằng `FadeTransition` | `_LightweightPulse` trong `pro_ui_widgets.dart` |

---

## 3. Dung lượng APK trước & sau tối ưu (Bản Public `--dart-define=KIDGUARD_PUBLIC_BUILD=true`)

| Biến thể APK | Trước tối ưu | Sau tối ưu (Split ABI + R8) | Thay đổi |
| :--- | :--- | :--- | :--- |
| **ARM64 (`KidGuard-Parent-Public-arm64.apk`)** | 37.5 MB (`--analyze-size` ARM64) / 73.49 MB (Universal) | **28.45 MB** (`29,835,200` bytes) | Đạt mục tiêu 25–35 MB (-24.1% so với 37.5 MB, -61.3% so với Universal) |
| **ARMv7 (`KidGuard-Parent-Public-armv7.apk`)** | — (chỉ có Universal 73.49 MB) | **24.78 MB** (`25,983,542` bytes) | Giảm 66.3% so với Universal |
| **x86_64 (`KidGuard-Parent-Public-x86_64.apk`)** | — (chỉ có Universal 73.49 MB) | **30.64 MB** (`32,128,959` bytes) | Giảm 58.3% so với Universal |
| **Universal (`KidGuard-Parent-Public.apk`)** | **73.49 MB** | **73.38 MB** (`76,940,321` bytes) | Giữ làm bản fallback tương thích mọi máy |

---

## 4. Tác động đọc/ghi Firestore
- **Màn hình Trang chủ (`DevicesScreen`):** Loại bỏ hoàn toàn 1 listener `watchBlockedLogs(limit: 100)` chạy song song ở `_HeroBanner` (giảm từ tối đa 100 document reads mỗi lần mở/rebuild về **0 read** cho banner).
- **Lịch sử chặn (`BlockedLogsScreen`):** Giảm lượt đọc mặc định từ `100` bản ghi xuống **20 bản ghi/trang**, chỉ tải thêm 20 bản ghi khi phụ huynh bấm `"Tải thêm 20 mục cũ hơn"`.
- **Dọn dẹp lịch sử (`deleteOldBlockedLogs`, `deleteFilteredBlockedLogs`):** Giới hạn lô xóa tối đa `500` bản ghi/lần tránh query không giới hạn.
- **Stream caching:** `_configStream`, `_devicesStream`, và `_logsStream` được giữ cố định trong State thay vì tạo lại mỗi lần `build()`.

---

## 5. Các mục chưa đo trực tiếp (Cần kiểm chứng trên thiết bị thật)
- **Thời gian khởi động lạnh (Cold startup < 2s)** và **RAM khi chạy nền/nhàn rỗi (< 120 MB):** Chưa đo bằng Android Profiler trên máy thật trong phiên làm việc không có thiết bị Android vật lý gắn kèm.
- **Kiểm thử thông báo đẩy thực tế khi đóng hẳn app (killed state)** và **cài đè nâng cấp APK qua OTA trên thiết bị Android thật**.
