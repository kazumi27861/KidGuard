# KidGuard v3.3.0 — Báo cáo Kiểm thử & Bằng chứng Xác minh

> Báo cáo trung thực kết quả kiểm thử tự động, đóng gói cục bộ (`releases/v3.3.0-test/`), xác minh phiên bản nhị phân thực tế và danh sách rõ ràng các hạng mục **chưa chạy trên thiết bị thật / Emulator**.
> Không có bất kỳ số liệu hiệu năng hay kết quả kiểm thử máy thật nào được tự bịa.

---

## 1. Thông tin phiên bản đã xác minh

- **Nguồn phiên bản thống nhất:** `version.json` (`productVersion = "3.3.0"`, `assemblyVersion = "3.3.0.0"`, `androidBuildNumber = 20`, `dataSchemaVersion = 2`).
- **Kiểm tra đồng bộ 9 tệp cấu hình:** `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\sync-version.ps1 -Check` -> **PASS (`EXIT = 0`)**:
  - `pc-agent\KidGuard.Shared\KidGuard.Shared.csproj`
  - `pc-agent\KidGuard.Service\KidGuard.Service.csproj`
  - `pc-agent\KidGuard.Tray\KidGuard.Tray.csproj`
  - `pc-agent\KidGuard.Shared\Constants\KidGuardConstants.cs`
  - `pc-agent\installer\KidGuard_Setup.iss`
  - `mobile-app\pubspec.yaml`
  - `mobile-app\lib\services\update_check_service.dart`
  - `web-app\package.json`
  - `web-app\package-lock.json`

---

## 2. Kết quả kiểm thử tự động (Automated Suites)

| Bộ kiểm thử | Lệnh đã chạy | PASS | FAIL | SKIP | Trạng thái |
|---|---|---:|---:|---:|---|
| **PC Agent — PUBLIC** | `dotnet test pc-agent\KidGuard.sln -c Release -p:KidGuardInternalOnly=false` | **186** | 0 | 0 | **PASS** |
| **PC Agent — INTERNAL** | `dotnet test pc-agent\KidGuard.sln -c Release -p:KidGuardInternalOnly=true` | **186** | 0 | 0 | **PASS** |
| **Android — Static Analysis** | `flutter analyze --no-pub` (trong `mobile-app/`) | **0 issues** | 0 | 0 | **PASS** |
| **Android — Unit & Widget Tests** | `flutter test` (trong `mobile-app/`) | **97** | 0 | 0 | **PASS** |
| **Web PWA — Unit Tests** | `npm.cmd test` (trong `web-app/`, 9 test files) | **60** | 0 | 0 | **PASS** |
| **Web PWA — TypeScript & Production Build** | `npm.cmd run build` (`tsc -b && vite build`) | **OK** | 0 | 0 | **PASS** |
| **Cloudflare Worker FCM Relay** | `node --test cloud-relay/test/*.mjs` | **21** | 0 | 0 | **PASS** |
| **Version Sync Check** | `scripts\sync-version.ps1 -Check` | **9/9 tệp** | 0 | 0 | **PASS** |
| **Firestore Security Rules (Emulator)** | *(Chưa có cấu hình Firebase Emulator cục bộ trong workspace)* | 0 | 0 | 0 | **NOT RUN** |

> **Tổng cộng đã chạy tự động:** **550/550 bài kiểm thử đơn vị & tích hợp mô phỏng đạt (`0 FAIL`, `0 SKIP`)** trên PC Public, PC Internal, Android, Web PWA và Cloud Relay (bao gồm 6 kịch bản P0 bảo toàn lịch sử 2 gia đình × 3 máy × 365 ngày trong `pc-agent/KidGuard.Tests/V330DataPreservationTests.cs`, kiểm thử tương đương trên `mobile-app/test/v330_parity_and_history_test.dart` và `web-app/src/__tests__/v330.test.ts`).

---

## 3. Xác minh nhị phân thực tế, chữ ký số & SHA-256 (`releases/v3.3.0-test/`)

### 3.1 Kiểm tra phiên bản nhị phân thực tế (không dựa vào chuỗi mã nguồn)
- **PC Public (`KidGuardInternalOnly=false`):**
  - `KidGuard.Service.exe` -> `FileVersion = 3.3.0.0`
  - `KidGuard.Tray.exe` -> `FileVersion = 3.3.0.0`
  - `KidGuard_Setup_Public_v3.3.0.exe` -> `ProductVersion = 3.3.0` (không nhúng `firebase-admin.json`, không biên dịch `KidStudy`)
- **PC Internal (`KidGuardInternalOnly=true`):**
  - `KidGuard.Service.exe` -> `FileVersion = 3.3.0.0`
  - `KidGuard.Tray.exe` -> `FileVersion = 3.3.0.0`
  - `KidGuard_Setup_v3.3.0.exe` -> `ProductVersion = 3.3.0`
- **Android Public ARM64 (`aapt2 dump badging` & `apksigner verify`):**
  - `package: name='com.kidguard.parent' versionCode='20002' versionName='3.3.0'`
  - `native-code: 'arm64-v8a'`
  - Dung lượng: **28.63 MB** (nằm trong mục tiêu 25–35 MB)
  - Chữ ký phát hành chính thức (không phải debug): `CN=KidGuard Parent, OU=KidGuard, O=KidGuard, L=Hanoi, ST=Hanoi, C=VN` (`SHA-256 cert: c171fcb23e3a79c40f71ab06452ead47a11e1b461b176d6224e63409dd50a7db`)
- **Android Public Universal (`aapt2 dump badging` & `apksigner verify`):**
  - `package: name='com.kidguard.parent' versionCode='20000' versionName='3.3.0'`
  - `native-code: 'arm64-v8a' 'armeabi-v7a' 'x86_64'`
  - Dung lượng: **74.03 MB**
  - Cùng chữ ký phát hành chính thức (`c171fcb23e3a79c40f71ab06452ead47a11e1b461b176d6224e63409dd50a7db`)
  - Công thức `versionCode = buildNumber * 1000 + abiOffset` đảm bảo nâng cấp đơn điệu từ mọi APK `v3.2.7` đã phát hành (`19` -> `20000`/`20002`, `2019` -> `20000`/`20002`, `4019` -> `20000`/`20002`).
- **Web PWA (`web-app/dist/assets/*.js`):**
  - Xác nhận bundle đã build chứa `"3.3.0"` (`WEB_HAS_330=True`) và **không còn** chuỗi hardcode `"v3.2.0"` (`WEB_HAS_V320=False`).

### 3.2 Bảng tệp bàn giao thử nghiệm & SHA-256 (`releases/v3.3.0-test/SHA256SUMS.txt`)

| Tệp | Dung lượng | SHA-256 | Ghi chú |
|---|---:|---|---|
| `KidGuard_Setup_Public_v3.3.0.exe` | 69.47 MB | `ce14d8bfd2cc0a4db844ea2c54ca0d3e9f572e9cf76e03ff75b95076597e7935` | PC Public (không có KidStudy/key nội bộ) |
| `KidGuard_Setup_v3.3.0.exe` | 69.47 MB | `c63f5828dc79f171539348f04e23643c50ffca9432cba862c969db369c1ea913` | PC Internal gia đình (`KIDGUARD_INTERNAL_ONLY`) |
| `KidGuard-Parent-Public-v3.3.0-arm64.apk` | 28.63 MB | `bf2a54eca9d3bb9ab4b2f5fa660660e5d9f3820ee543e89524fd10856d4e8692` | Android Public ARM64 (`versionCode=20002`) |
| `KidGuard-Parent-Public-arm64.apk` | 28.63 MB | `bf2a54eca9d3bb9ab4b2f5fa660660e5d9f3820ee543e89524fd10856d4e8692` | Compatibility alias (trùng byte 100%) |
| `KidGuard-Parent-Public-v3.3.0-universal.apk` | 74.03 MB | `948c388d5a10d170970d9ba08edad2ed448aab07e4de7f9ff106a4a1a0f12ee0` | Android Public Universal (`versionCode=20000`) |
| `KidGuard-Parent-Public.apk` | 74.03 MB | `948c388d5a10d170970d9ba08edad2ed448aab07e4de7f9ff106a4a1a0f12ee0` | Compatibility alias (trùng byte 100%) |

---

## 4. Các hạng mục CHƯA xác minh (Bắt buộc hoàn tất trước khi đề nghị Stable)

Do ràng buộc an toàn (không cài đè máy gia đình, không sửa dữ liệu Firebase production, chưa kết nối điện thoại Android & chưa cấu hình Firebase Emulator trong phiên này), các hạng mục sau được ghi nhận **CHƯA CHẠY (`NOT TESTED ON LIVE HARDWARE`)**:

1. **Firestore Security Rules trên Firebase Emulator:** Đã cập nhật `firestore.rules` qua chuyên gia `firestore-rules-author`, nhưng chưa chạy test thực thi bằng Firebase Emulator cho cả 2 chế độ (`self_hosted`, `cloud_shared`) và cách ly giữa 2 tài khoản gia đình.
2. **Nâng cấp Windows thực tế tại chỗ từ `3.2.5 / 3.2.6 / 3.2.7` -> `3.3.0`:** Cần chạy trên 1 máy Windows thử nghiệm tách biệt (có dữ liệu giả) để xác minh thực tế `Global\KidGuardTray_GracefulFlush`, thư mục backup chỉ đọc `C:\ProgramData\KidGuard_Backups\pre_upgrade_*`, phân quyền NTFS với tài khoản Standard User và giữ dữ liệu qua đổi ngày thật.
3. **Kiểm thử & Benchmark trên điện thoại Android thật (`scripts/benchmark-android-device.ps1`):** Chưa đo thực tế 10 lần mở nguội, 10 lần mở lại, RAM PSS sau 50 lần chuyển tab, cài đè từ `v3.2.7` (`2019 -> 20002`), quét QR, sinh trắc học và nhận FCM nền.
4. **Kiểm thử giao diện trực quan & chụp ảnh trên thiết bị thật / Safari iPhone PWA:** Chưa kiểm tra trực quan sáng/tối, cỡ chữ lớn, xoay màn hình và cập nhật Service Worker thực tế trên Safari iOS + trình duyệt Desktop.
5. **Đồng bộ hai chiều live end-to-end (Web <-> Android <-> PC thật + 1 PC cũ `3.2.7`):** Đã kiểm thử hợp đồng dữ liệu bằng unit/widget test, nhưng chưa chạy luồng mạng thật đồng thời trên Firebase dự án thử nghiệm.
