# 📱 Báo cáo Kiểm toán Hiệu năng Baseline (`mobile-app/`)

> **Ngày kiểm toán:** 2026-12-26 (baseline `v3.2.0+15`, trước tối ưu)  
> **Mục tiêu:** Đánh giá toàn diện dung lượng APK, vòng đời, pin, Firestore reads/writes và cấu trúc UI của `mobile-app/` trước khi thực hiện các bước tối ưu.

---

## 1. Các tệp đã kiểm tra (Files Inspected)
- `mobile-app/pubspec.yaml`, `mobile-app/android/app/build.gradle.kts`, `mobile-app/android/app/src/main/AndroidManifest.xml`
- `mobile-app/lib/main.dart`, `mobile-app/lib/screens/home_shell.dart`
- `mobile-app/lib/screens/devices_screen.dart`, `mobile-app/lib/screens/blocked_logs_screen.dart`, `mobile-app/lib/screens/device_detail_screen.dart`, `mobile-app/lib/screens/rules_screen.dart`, `mobile-app/lib/screens/settings_screen.dart`
- `mobile-app/lib/services/firestore_service.dart`, `mobile-app/lib/services/fcm_service.dart`, `mobile-app/lib/services/firebase_config_service.dart`, `mobile-app/lib/services/update_check_service.dart`, `mobile-app/lib/widgets/app_lock_gate.dart`
- `mobile-app/lib/theme/app_theme.dart`, `mobile-app/lib/widgets/pro_ui_widgets.dart`

---

## 2. Kết quả đo kích thước APK Baseline (`--analyze-size`)

- **Universal APK (`KidGuard-Parent-Public.apk`):** **`73.49 MB`** (73.5 MB)
- **ARM64 single-target (`flutter build apk --release --analyze-size --target-platform=android-arm64`):** **`37.5 MB`** (37 MB nén)
  - `lib/arm64-v8a`: **23 MB** (trong đó Dart AOT `libapp.so`: **7 MB**, còn lại `libflutter.so` + MLKit native từ `mobile_scanner`)
  - `lib/x86_64`: **6 MB** *(bị đóng gói thừa vào APK ARM64 khi chưa dùng `--split-per-abi`)*
  - `lib/armeabi-v7a`: **3 MB** *(bị đóng gói thừa vào APK ARM64)*
  - `classes.dex` + `classes2.dex`: **3.08 MB** *(R8 `isMinifyEnabled` và `isShrinkResources` đang tắt trong `build.gradle.kts`)*
  - `assets/mlkit_barcode_models`: **860 KB**
  - `assets/flutter_assets`: **262 KB** (`MaterialIcons-Regular.otf` sau tree-shake: 24.9 KB; `CupertinoIcons.ttf`: 844 B)
  - `resources.arsc` + `res/`: **~800 KB**

---

## 3. Các vấn đề hiệu năng & UX đã xác nhận (Confirmed Issues)

1. **Phụ thuộc dư thừa / không cần thiết (`pubspec.yaml`):**
   - `cupertino_icons: ^1.0.8`: **0 lần sử dụng** trong `lib/` và `test/`, nhưng vẫn đóng gói font `CupertinoIcons.ttf`.
   - `shimmer: ^4.0.0`: chỉ dùng cho 3 khung skeleton trong `pro_ui_widgets.dart` (có thể thay bằng widget nhẹ ~25 dòng không cần package ngoài).
   - `google_fonts: ^9.0.0`: chỉ dùng trong `app_theme.dart`, phát sinh tải font qua mạng lúc mở app (có thể dùng font hệ thống Roboto + `tabularFigures()` để khởi động nhanh hơn).
2. **APK chưa tối ưu R8 & Split-per-ABI (`android/app/build.gradle.kts`):**
   - Thiếu `isMinifyEnabled = true` và `isShrinkResources = true` ở `buildTypes.release`.
   - Chưa xuất `--split-per-abi`, khiến người dùng ARM64 phải tải cả phần thừa `x86_64` + `armeabi-v7a` (~9 MB) hoặc bản Universal `73.5 MB`.
3. **Stream Firestore tạo lại trong `build()` & trùng lặp listener (`devices_screen.dart`):**
   - `devices_screen.dart:438` (`watchGlobalConfig()`), `444` (`watchDevices()`), và `1534` (`watchBlockedLogs(limit: 100)`) đều gọi trực tiếp trong `build()`.
   - `DevicesScreen` có `_uiTickTimer` gọi `setState()` mỗi 15 giây (hoặc 1 giây khi có hẹn tắt máy), gây hủy và gắn lại listener liên tục + tốn lượt đọc Firestore.
   - `watchBlockedLogs(limit: 100)` bị gắn **trùng** ở cả Tab 1 (`_HeroBanner`) và Tab 2 (`BlockedLogsScreen`).
4. **Truy vấn Firestore chưa phân trang / không giới hạn (`firestore_service.dart`):**
   - `watchBlockedLogs` mặc định `limit: 100` thay vì phân trang ban đầu 20 dòng.
   - `deleteOldBlockedLogs` và `deleteFilteredBlockedLogs` gọi `.get()` không giới hạn.
5. **Thiếu quản lý vòng đời (Lifecycle) cho Timer & Stream khi app xuống nền:**
   - Chỉ có `AppLockGate` dùng `WidgetsBindingObserver`; `DevicesScreen`, `DeviceDetailScreen` (`Timer.periodic` 1s), và `SettingsScreen` (`_totpTickTimer` 1s) vẫn chạy timer khi app ở chế độ nền (`paused` / `hidden`).
6. **Điều hướng 4 Tab còn rườm rà cho phụ huynh phổ thông:**
   - Tab `Lịch sử` tách riêng ở thanh điều hướng chính dù có thể gộp gọn vào luồng xem chi tiết / Quy định, và các mục kỹ thuật (Firebase JSON, chẩn đoán FCM) đang lộ ở màn Cài đặt chính.
7. **Quyền Android (`AndroidManifest.xml`):**
   - Các quyền hiện có (`INTERNET`, `POST_NOTIFICATIONS`, `VIBRATE`, `RECEIVE_BOOT_COMPLETED`, `USE_BIOMETRIC`, `CAMERA` cho QR, `REQUEST_INSTALL_PACKAGES` cho OTA) đều có mục đích rõ ràng, không có quyền thừa như Location/Contacts/Storage.
