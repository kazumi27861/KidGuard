# Báo cáo Rà soát & Hoàn thiện KidGuard v3.2.7 Release Candidate

> **Phạm vi:** Rà soát và xử lý các điểm tồn đọng sau commit `9046586` trên `mobile-app/`, `.github/workflows/build-release.yml` và `scripts/`.  
> **Trạng thái phát hành:** Chỉ hoàn thiện mã nguồn & build thử nghiệm cục bộ (`releases/v3.2.7-rc-public/`). **Chưa** tạo tag chính thức và **chưa** phát hành GitHub Release Stable.

---

## 1. Các lỗi đã xác nhận & đã khắc phục

| Mã | Mức độ | Bằng chứng trước khi sửa | Giải pháp đã triển khai | Tệp thay đổi |
| :--- | :---: | :--- | :--- | :--- |
| **P1-01** | **P1** | `UpdateCheckService.checkForUpdate()` gọi `normalizeVersion(rawTag)` (cắt mất `+build`) rồi so sánh `isNewerVersion(latestVersion, currentVersion)` (cắt mất `+17`/`+18`), khiến bản dựng mới cùng semver (`3.2.6+17 -> 3.2.6+18`) bị bỏ qua. | Tách rõ `displayVersion` (`3.2.7`) và `comparisonVersion` (`3.2.7+19`), bổ sung `extractComparisonVersion()` đọc `+build` từ `tag_name` hoặc release metadata (`name`/`body`), và tách `evaluateReleaseJson()` để test end-to-end từ GitHub Release JSON. Sửa thêm lỗi `unawaited_return_in_try_block` trước khi `client.close()`. | `mobile-app/lib/services/update_check_service.dart` |
| **P1-02** | **P1** | Bộ cập nhật `v3.2.4` chỉ tìm `KidGuard-Parent-Public.apk` rồi lấy `.apk` đầu tiên; `v3.2.5` tìm `-arm64.apk` / `KidGuard-Parent-Public.apk` rồi lấy `.apk` đầu tiên. Nếu Release chỉ đăng tên có phiên bản, máy cũ có thể tải nhầm gói ARM64 cho máy 32-bit. | Cập nhật `.github/workflows/build-release.yml` chỉ build 2 APK Public ký chính thức (`-v{ver}-arm64.apk` và `-v{ver}-universal.apk`), sao chép nguyên vẹn thành 2 alias (`KidGuard-Parent-Public-arm64.apk` & `KidGuard-Parent-Public.apk`), xác minh SHA-256 từng cặp giống hệt nhau và cấm lộ APK nội bộ trong thư mục Public. | `.github/workflows/build-release.yml` |
| **P2-01** | **P2** | Khi người dùng đã tải 40 bản ghi lịch sử (20 realtime + 20 cũ hơn), nếu có 1/5/20 bản ghi mới chèn lên đầu, bản ghi cũ ở đuôi trang 1 bị đẩy khỏi cửa sổ realtime nhưng trang 2 vẫn bắt đầu từ mục #21 → mất bản ghi ở ranh giới trang. | Bổ sung `BlockedLogsPaginationTracker` bảo toàn bản ghi bị đẩy quá đuôi cửa sổ realtime khi cửa sổ đầy (`nextLivePage.length >= pageSize`), đồng thời phân biệt chính xác bản ghi biến mất bên trong cửa sổ (do bị xóa trên server) để loại bỏ triệt để, khử trùng theo `id`, sắp xếp ổn định `(timestamp desc, id desc)`, và hủy truy vấn cũ bằng `generation` khi đổi bộ lọc/tài khoản. Reset `_olderLogs` sau mọi thao tác xóa. | `mobile-app/lib/services/firestore_service.dart`, `mobile-app/lib/screens/blocked_logs_screen.dart` |
| **P2-02** | **P2** | Cả 3 màn hình `DevicesScreen`, `RulesScreen`, `SettingsScreen` đều đăng ký `watchGlobalConfig()`; riêng `RulesScreen` và `SettingsScreen` còn gọi trực tiếp trong `build()`, tạo lại stream Firestore mỗi lần `setState()`. | Triển khai luồng chia sẻ `watchGlobalConfig()` theo phiên gia đình (`sessionKey = appGen|mode|uid|docPath`) dùng đúng **1 upstream Firestore listener** cho mọi màn hình đang mở, tự hủy khi hết listener (`onCancel`), và gọi `resetSessionStreams()` khi đăng xuất/chuyển tài khoản trong `main.dart` để không bao giờ rò cache giữa 2 tài khoản. Cache `_configStream` trong State của `RulesScreen` & `SettingsScreen`. | `mobile-app/lib/services/firestore_service.dart`, `mobile-app/lib/screens/rules_screen.dart`, `mobile-app/lib/screens/settings_screen.dart`, `mobile-app/lib/main.dart` |
| **P2-03** | **P2** | `HomeShell` khởi tạo cùng lúc cả 3 tab trong `IndexedStack` lúc mở app; `_uiTickTimer` của `DevicesScreen` vẫn chạy 1 giây/lần khi người dùng đã chuyển sang tab Quy định/Cài đặt. | Khởi tạo trễ (`_initializedTabs = {0}`) cho Tab `Quy định` và Tab `Cài đặt` (chỉ mount lần đầu khi người dùng mở hoặc được định tuyến tới, sau đó giữ nguyên trạng thái trong `IndexedStack`). Tạm dừng `_uiTickTimer` ở `DevicesScreen` và `_totpTickTimer` ở `SettingsScreen` ngay khi tab bị ẩn hoặc app xuống nền. | `mobile-app/lib/screens/home_shell.dart`, `mobile-app/lib/screens/devices_screen.dart`, `mobile-app/lib/screens/settings_screen.dart` |

## 2. Các điểm review không tái hiện được hoặc không cần thay đổi
- **Khả năng rò dữ liệu `BlockedLogs` khi chưa mở màn hình Lịch sử:** Do `BlockedLogsPage` đã tách khỏi `HomeShell` (từ `v3.2.5`, chỉ được `Navigator.push` khi người dùng bấm thẻ trong Tab `Quy định` hoặc chạm thông báo `BLOCKED_WEB`/`TAMPER_ALERT`), lịch sử chặn vốn không bị tải khi mở app.
- **Tương thích `firestore.rules`:** Không cần thay đổi `firestore.rules` và không chạm vào dữ liệu Firebase production.

## 3. Kết quả kiểm thử tự động thực tế (4/4 nền tảng — **342/342 PASS**)

| Thành phần | Lệnh thực thi | Kết quả |
| :--- | :--- | :--- |
| **PC Agent (.NET 8)** | `dotnet test` | **PASS 171/171** (`772 ms`) |
| **Android Parent (Flutter)** | `flutter analyze` + `flutter test` | **PASS 0 issues (`6.6s`) • 92/92 tests (`15s`)** *(+13 bài mới trong `v327_rc_regression_test.dart`)* |
| **Web App PWA (React/TS)** | `npm test` + `npm run build` | **PASS 58/58 (`1.43s`) • `vite build` 0 lỗi (`3.08s`)** |
| **Cloud Relay (Cloudflare Worker)** | `node --test test/*.mjs` | **PASS 21/21 (`1.10s`, đủ 3 tệp)** |

## 4. Đánh giá điều kiện phát hành Stable
- **Chưa đủ điều kiện phát hành Stable ngay lập tức** vì **thiếu số đo & kiểm thử nâng cấp trên thiết bị Android thật** (máy phát triển hiện không có `adb`/điện thoại gắn kèm — xem chi tiết tại `docs/V327_DEVICE_TEST_RESULTS.md`).
- **Đủ điều kiện để bạn tải bản RC nội bộ (`releases/v3.2.7-rc-public/`) chạy script benchmark trên điện thoại thật** trước khi quyết định gắn tag & xuất bản `v3.2.7` Stable.
