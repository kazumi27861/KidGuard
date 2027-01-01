# Báo cáo Tương thích Nâng cấp & Đóng gói KidGuard v3.2.7 RC

## 1. Danh sách 4 tệp Public APK & Xác minh SHA-256 thực tế (`releases/v3.2.7-rc-public/`)

Chỉ thực hiện đúng **2 lần build ký chính thức** (`--split-per-abi` ARM64 và Universal, đều đặt `KIDGUARD_PUBLIC_BUILD=1`), sau đó **sao chép nguyên vẹn** sang 2 alias tương thích cho bộ cập nhật cũ:

| Tệp APK | Loại | Dung lượng | `versionName` / `versionCode` (`aapt2`) | SHA-256 | Khớp cặp Alias | Lộ `projectId` riêng |
| :--- | :--- | :---: | :---: | :--- | :---: | :---: |
| `KidGuard-Parent-Public-v3.2.7-arm64.apk` | Build ARM64 chính thức | 28.51 MB | `3.2.7` / `2019` | `aeb4e1af55b2b7681febae305258175aff915b786856cbc2f67827f5ea396604` | ✅ Giống hệt alias | ❌ `False` |
| `KidGuard-Parent-Public-arm64.apk` | Alias tương thích `v3.2.5` | 28.51 MB | `3.2.7` / `2019` | `aeb4e1af55b2b7681febae305258175aff915b786856cbc2f67827f5ea396604` | ✅ Giống hệt bản có version | ❌ `False` |
| `KidGuard-Parent-Public-v3.2.7-universal.apk` | Build Universal chính thức | 73.64 MB | `3.2.7` / `19` | `425c9a6213a9d8000d788d1c73dd34c53c81cfbaeb5d694df6ef87bb62ddf949` | ✅ Giống hệt alias | ❌ `False` |
| `KidGuard-Parent-Public.apk` | Alias tương thích `v3.2.4` / `v3.2.5` | 73.64 MB | `3.2.7` / `19` | `425c9a6213a9d8000d788d1c73dd34c53c81cfbaeb5d694df6ef87bb62ddf949` | ✅ Giống hệt bản có version | ❌ `False` |
| `KidGuard_Setup_Public_v3.2.7.exe` | Bộ cài PC Windows Public | ~69.4 MB | `3.2.7` | `38191ae4297112102db1f77e1e7c14ce95207a3eaf820d40dd0c63bc75f59d82` | — | ❌ Không nhúng khóa riêng |

> **Xác nhận bảo mật:** Không có bất kỳ APK nội bộ (`KidGuard-Parent.apk`, `KidGuard-Parent-v*.apk`) hay cấu hình `<private-firebase-project>` nào tồn tại trong đầu ra Public.

---

## 2. Ma trận chọn APK theo phiên bản Updater & Kiến trúc CPU (đã kiểm thử tự động trong `v327_rc_regression_test.dart`, cả thứ tự xuôi và đảo ngược)

| Bản app đang cài | Máy ARM64 (`arm64-v8a`) | Máy ARMv7 (`armeabi-v7a`) | Máy x86_64 (`x86_64`) | Kết luận an toàn |
| :--- | :--- | :--- | :--- | :--- |
| **`v3.2.4`** | `KidGuard-Parent-Public.apk` (Universal, `vc=19 > 15`) | `KidGuard-Parent-Public.apk` (Universal, `vc=19 > 15`) | `KidGuard-Parent-Public.apk` (Universal, `vc=19 > 15`) | ✅ Không bao giờ tải nhầm ARM64 |
| **`v3.2.5`** | `KidGuard-Parent-Public-arm64.apk` (ARM64, `vc=2019 > 2016`) | `KidGuard-Parent-Public.apk` (Universal, `vc=19`) | `KidGuard-Parent-Public.apk` (Universal, `vc=19`) | ✅ Máy ARM64 lên thẳng ARM64 (`2019 > 2016`); ARMv7/x86_64 dùng Universal |
| **`v3.2.6` / `v3.2.7`** | `KidGuard-Parent-Public-v3.2.7-arm64.apk` (`vc=2019 > 2018`) | `KidGuard-Parent-Public-v3.2.7-universal.apk` (`vc=19`) | `KidGuard-Parent-Public-v3.2.7-universal.apk` (`vc=19`) | ✅ Khớp chặt CPU & kênh, không rò chéo Public ↔ Private |

---

## 3. Lưu ý kỹ thuật quan trọng về `versionCode` (đo từ `aapt2`)
- Do Flutter Gradle `--split-per-abi` cộng thêm offset ABI (`+2000` cho `arm64-v8a`), bản `arm64` mang `versionCode = 2019`, còn bản Universal mang `versionCode = 19`.
- **Hệ quả:**
  - Nâng cấp **Universal → Universal** (`15 → 19`), **Universal → ARM64** (`15 → 2019`), và **ARM64 → ARM64** (`2016/2017/2018 → 2019`) đều **cài đè giữ nguyên dữ liệu** (tài khoản, PIN, TOTP, liên kết PC).
  - Không thể cài bản Universal (`19`) đè lên máy đang cài bản split ARM64 (`2016/2018`) vì Android chặn hạ `versionCode`. Việc giữ alias `KidGuard-Parent-Public-arm64.apk` đảm bảo các máy `v3.2.5` ARM64 luôn nhận đúng bản ARM64 (`2019`).
- **Tương thích `PC Agent`:** Khi phát hành `v3.2.7` Stable chính thức trên GitHub, cần đồng bộ `PC Agent` lên `3.2.7` và đính kèm `KidGuard_Setup_Public_v3.2.7.exe` để tránh `AutoUpdateService` trên PC `3.2.6` báo lặp cập nhật.
